using System.Diagnostics;
using System.Drawing;

namespace V5Sharp.Core;

/// <summary>布局引擎的输入：一个运行中的实例（按序号决定标题里的 {index} 与网格位置）</summary>
public sealed class LayoutTarget
{
    /// <summary>实例序号（1 起，按启动先后）</summary>
    public int Ordinal { get; init; }
    public int Pid { get; init; }
    /// <summary>程序名（不含扩展名），用于标题模板的 {name}</summary>
    public string ExeStem { get; init; } = "";
}

/// <summary>排列后记录下来的窗口位置（锁定窗口大小/位置用）</summary>
public sealed class WindowLockTarget
{
    public int Ordinal { get; init; }
    public Rectangle Rect { get; init; }
}

/// <summary>一次排列的结果</summary>
public sealed class ArrangeReport
{
    /// <summary>成功摆好的窗口数</summary>
    public int Arranged { get; set; }
    /// <summary>因为窗口未出现 / 未响应而跳过的实例序号（之后可重试补排）</summary>
    public List<int> SkippedOrdinals { get; } = new();
    /// <summary>适合写进运行日志的说明</summary>
    public List<string> Notes { get; } = new();
    /// <summary>每个已排列窗口目标可见矩形（锁定大小/位置时用于还原）</summary>
    public List<WindowLockTarget> Locks { get; } = new();
}

/// <summary>
/// 多开窗口布局引擎：
/// 等待目标窗口就绪（跳过未响应/已退出的）→ 按网格计算位置 → 设置标题/不透明度 → 摆放窗口 → 激活第一个。
/// </summary>
public static class WindowArranger
{
    /// <summary>窗口至少达到这个可见尺寸才算"就绪"（太小的启动画面不算主窗口）</summary>
    private const int MinReadyWidth = 120;
    private const int MinReadyHeight = 80;

    public static bool IsProcessAlive(int pid)
    {
        if (pid <= 0) return false;
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch { return false; }
    }

    /// <summary>找某个 PID 已经就绪的主窗口；没有或不响应返回 IntPtr.Zero</summary>
    public static IntPtr FindReadyWindow(int pid)
    {
        IntPtr hwnd = WindowManager.FindMainWindow(pid);
        if (hwnd == IntPtr.Zero) return IntPtr.Zero;
        if (!WindowManager.IsResponsive(hwnd)) return IntPtr.Zero;

        var bounds = WindowManager.GetVisibleBounds(hwnd);
        if (bounds.Width < MinReadyWidth || bounds.Height < MinReadyHeight) return IntPtr.Zero;
        return hwnd;
    }

    /// <summary>
    /// 等某个 PID 的窗口就绪（顺序启动用）。进程退出会提前结束。
    /// 返回就绪窗口句柄，超时或进程退出返回 IntPtr.Zero。
    /// </summary>
    public static IntPtr WaitForWindow(int pid, int timeoutMs, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        while (!ct.IsCancellationRequested)
        {
            IntPtr hwnd = FindReadyWindow(pid);
            if (hwnd != IntPtr.Zero) return hwnd;
            if (!IsProcessAlive(pid)) return IntPtr.Zero;
            if (sw.ElapsedMilliseconds >= timeoutMs) return IntPtr.Zero;
            Thread.Sleep(200);
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// 排列这些实例的窗口。
    /// waitMs &gt; 0 时先等所有实例的窗口就绪（全部就绪、超时或取消为止）；
    /// 期间未就绪/未响应的窗口会被跳过，其余的就绪窗口照常排好，返回的 SkippedOrdinals 可用于事后补排。
    /// </summary>
    public static ArrangeReport Arrange(IReadOnlyList<LayoutTarget> targets, WindowLayoutSettings settings,
                                        int waitMs = 0, Action<string>? log = null,
                                        CancellationToken ct = default)
    {
        var report = new ArrangeReport();
        if (targets.Count == 0)
        {
            report.Notes.Add("没有可排列的运行中实例");
            return report;
        }

        var s = settings.Clone();
        s.Normalize();

        // 1) 等待窗口出现：全部就绪、全部进程退出、超时或取消即停
        var windows = new IntPtr[targets.Count];
        int remaining = targets.Count;
        var sw = Stopwatch.StartNew();
        while (true)
        {
            remaining = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                if (windows[i] != IntPtr.Zero && WindowManager.IsResponsive(windows[i])) continue;
                windows[i] = FindReadyWindow(targets[i].Pid);
                if (windows[i] == IntPtr.Zero && IsProcessAlive(targets[i].Pid)) remaining++;
            }
            if (remaining == 0) break;
            if (ct.IsCancellationRequested) break;
            if (sw.ElapsedMilliseconds >= Math.Max(0, waitMs)) break;
            Thread.Sleep(200);
        }

        // 2) 收集就绪窗口（跳过已退出 / 未响应）
        var ready = new List<(LayoutTarget Target, IntPtr Hwnd)>();
        for (int i = 0; i < targets.Count; i++)
        {
            IntPtr hwnd = windows[i] == IntPtr.Zero ? FindReadyWindow(targets[i].Pid) : windows[i];
            if (hwnd != IntPtr.Zero && WindowManager.IsResponsive(hwnd))
            {
                ready.Add((targets[i], hwnd));
            }
            else
            {
                report.SkippedOrdinals.Add(targets[i].Ordinal);
                bool alive = IsProcessAlive(targets[i].Pid);
                string why = alive ? "窗口尚未就绪或没有响应，已跳过" : "窗口已退出，已跳过";
                report.Notes.Add($"实例 #{targets[i].Ordinal}（PID={targets[i].Pid}）{why}");
            }
        }

        if (ready.Count == 0)
        {
            report.Notes.Add("没有可排列的运行中窗口");
            return report;
        }

        // 3) 计算网格（固定宽高比时，每个窗口在格子里按比例居中）
        var monitor = WindowManager.GetMonitor(s.MonitorIndex);
        var cells = WindowPlanner.Grid(monitor.WorkArea, ready.Count, s.Columns, s.Gap, s.Margin);
        double? ratio = WindowPlanner.ParseRatio(s.FixedRatio);
        int cols = WindowPlanner.ResolveColumns(ready.Count, s.Columns);
        report.Notes.Add($"按 {cols} 列 × {(ready.Count + cols - 1) / cols} 行排列 {ready.Count} 个窗口（{monitor.Describe()}）" +
                         (ratio is null ? "" : $"，固定比例 {s.FixedRatio}"));

        // 4) 逐个设置标题 / 不透明度 / 伪装图标并摆放
        for (int i = 0; i < ready.Count; i++)
        {
            var (t, hwnd) = ready[i];
            // 格子可能占满整屏：先按屏幕分辨率收成合适的默认窗口大小并居中，再套固定比例
            var rect = WindowPlanner.CapToDefaultWindow(cells[i], monitor.WorkArea);
            if (ratio is double r) rect = WindowPlanner.FitRatio(rect, r);
            var steps = new List<string>();

            string title = WindowPlanner.FormatTitle(s.TitleTemplate, t.ExeStem, t.Ordinal);
            if (title.Length > 0)
            {
                bool ok = WindowManager.SetTitle(hwnd, title);
                steps.Add(ok ? $"标题“{title}”" : $"标题设置失败（“{title}”）");
            }

            if (s.Opacity < 100)
            {
                bool ok = WindowManager.SetOpacity(hwnd, s.Opacity);
                steps.Add(ok ? $"不透明度 {s.Opacity}%" : $"不透明度设置失败（{s.Opacity}%）");
            }

            if (s.Disguise)
            {
                bool ok = WindowManager.SetWindowIcon(hwnd, s.DisguiseIcon, out string iconErr);
                steps.Add(ok ? "伪装图标" : $"伪装图标失败（{iconErr}）");
            }

            bool moved = WindowManager.MoveVisible(hwnd, rect);
            if (moved)
            {
                report.Arranged++;
                report.Locks.Add(new WindowLockTarget { Ordinal = t.Ordinal, Rect = rect });
                steps.Add($"位置 ({rect.X},{rect.Y}) 尺寸 {rect.Width}×{rect.Height}");
            }
            else
            {
                steps.Add("窗口位置/大小设置失败");
            }

            log?.Invoke($"实例 #{t.Ordinal}（PID={t.Pid}）：{string.Join(" · ", steps)}");
        }

        // 5) 排列完成后把第一个窗口提到最前
        if (report.Arranged > 0)
        {
            var first = ready[0];
            if (WindowManager.Activate(first.Hwnd))
                report.Notes.Add("已激活第一个窗口");
            else
                report.Notes.Add("已排列，但未能激活第一个窗口");
        }

        return report;
    }
}
