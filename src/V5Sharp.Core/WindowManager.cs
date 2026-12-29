using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace V5Sharp.Core;

/// <summary>显示器信息（物理像素坐标）</summary>
public sealed class MonitorInfo
{
    public string DeviceName { get; init; } = "";
    public Rectangle Bounds { get; init; }
    public Rectangle WorkArea { get; init; }
    public bool Primary { get; init; }

    public string Describe() =>
        $"{(string.IsNullOrEmpty(DeviceName) ? "显示器" : DeviceName)}{(Primary ? "（主）" : "")}  {Bounds.Width}×{Bounds.Height}" +
        (WorkArea.Y > Bounds.Y ? $" · 工作区 {WorkArea.Width}×{WorkArea.Height}" : "");
}

/// <summary>一个目标窗口的当前状态（诊断/报告用）</summary>
public sealed class WindowInfo
{
    public IntPtr Handle { get; init; }
    public int Pid { get; init; }
    public string Title { get; init; } = "";
    public Rectangle WindowRect { get; init; }
    public Rectangle VisibleBounds { get; init; }
    public bool Hung { get; init; }
    public bool Minimized { get; init; }
    public bool Maximized { get; init; }
    public bool Layered { get; init; }
    /// <summary>LWA_ALPHA 生效时的 0-255 alpha；非分层窗口为 -1</summary>
    public int Alpha { get; init; }
}

/// <summary>
/// 外部进程窗口的枚举与控制（排列、标题、不透明度、置前、显示器枚举）。
/// 只操作顶层窗口；窗口句柄一律按 PID 现查，不长期缓存——启动器型目标接替后 PID 会变，
/// 窗口也可能被程序自己重建。
/// </summary>
public static class WindowManager
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const long WS_EX_LAYERED = 0x00080000L;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_NOOWNERZORDER = 0x0200;
    private const int SW_RESTORE = 9;
    private const uint LWA_ALPHA = 0x00000002;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int DWMWA_CLOAKED = 14;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsHungAppWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLengthW(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder sb, int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetWindowTextW(IntPtr hWnd, string text);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint key, byte alpha, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetLayeredWindowAttributes(IntPtr hWnd, out uint key, out byte alpha, out uint flags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int cmd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attr, out RECT rect, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attr, out int value, int size);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFOEX info);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    // ==================== 显示器 ====================

    /// <summary>枚举所有显示器（按系统顺序返回；主屏通常在最前）</summary>
    public static List<MonitorInfo> GetMonitors()
    {
        var list = new List<MonitorInfo>();
        try
        {
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, ref RECT monitorRect, IntPtr data) =>
            {
                var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
                if (GetMonitorInfoW(hMon, ref mi))
                {
                    list.Add(new MonitorInfo
                    {
                        DeviceName = mi.szDevice ?? "",
                        Bounds = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom),
                        WorkArea = Rectangle.FromLTRB(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom),
                        Primary = (mi.dwFlags & 1) != 0
                    });
                }
                return true;
            }, IntPtr.Zero);
        }
        catch { /* 枚举失败时退回主屏 */ }

        if (list.Count == 0)
        {
            // 极端兜底：拿不到显示器信息时按主屏尺寸估算
            int w = Math.Max(1, GetSystemMetrics(0));
            int h = Math.Max(1, GetSystemMetrics(1));
            var bounds = new Rectangle(0, 0, w, h);
            list.Add(new MonitorInfo { DeviceName = "PRIMARY", Bounds = bounds, WorkArea = bounds, Primary = true });
        }
        return list;
    }

    /// <summary>取指定序号的显示器；越界时退回第一个</summary>
    public static MonitorInfo GetMonitor(int index)
    {
        var list = GetMonitors();
        return list[Math.Clamp(index, 0, list.Count - 1)];
    }

    // ==================== 窗口发现 ====================

    private static bool IsCloaked(IntPtr hwnd)
    {
        try
        {
            if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0)
                return cloaked != 0;
        }
        catch { /* 旧系统无此属性 */ }
        return false;
    }

    private static string TitleOf(IntPtr hwnd)
    {
        int len = GetWindowTextLengthW(hwnd);
        if (len <= 0) return "";
        var sb = new StringBuilder(len + 2);
        int n = GetWindowTextW(hwnd, sb, sb.Capacity);
        return n > 0 ? sb.ToString(0, n) : "";
    }

    private static Rectangle WindowRectOf(IntPtr hwnd)
    {
        return GetWindowRect(hwnd, out RECT r)
            ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)
            : Rectangle.Empty;
    }

    private static IEnumerable<IntPtr> EnumProcessWindows(int pid)
    {
        var found = new List<IntPtr>();
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out uint p);
            if (p == (uint)pid) found.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>
    /// 找某个进程的"主窗口"：可见、无属主、非工具窗、未被 DWM 隐藏；
    /// 有标题的优先，再按窗口面积取最大。找不到返回 IntPtr.Zero。
    /// </summary>
    public static IntPtr FindMainWindow(int pid)
    {
        if (pid <= 0) return IntPtr.Zero;

        IntPtr best = IntPtr.Zero;
        int bestScore = int.MinValue;

        foreach (IntPtr hwnd in EnumProcessWindows(pid))
        {
            if (!IsWindow(hwnd) || !IsWindowVisible(hwnd)) continue;
            if (GetWindow(hwnd, 4 /*GW_OWNER*/) != IntPtr.Zero) continue;
            if (IsCloaked(hwnd)) continue;

            long ex = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
            if ((ex & WS_EX_TOOLWINDOW) != 0) continue;

            var rect = WindowRectOf(hwnd);
            long area = (long)Math.Max(0, rect.Width) * Math.Max(0, rect.Height);
            // 大面积优先；有标题额外加权重，避免把启动时的小型无标题浮窗当成主窗口
            int score = (int)Math.Min(int.MaxValue / 2, area / 16) + (TitleOf(hwnd).Length > 0 ? 1_000_000 : 0);

            if (score > bestScore)
            {
                bestScore = score;
                best = hwnd;
            }
        }
        return best;
    }

    /// <summary>枚举某进程的全部顶层窗口（诊断用，含不可见窗口）</summary>
    public static List<IntPtr> GetAllWindows(int pid) => EnumProcessWindows(pid).ToList();

    /// <summary>读取窗口当前状态；窗口已失效返回 null</summary>
    public static WindowInfo? GetInfo(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return null;

        GetWindowThreadProcessId(hwnd, out uint pid);
        long ex = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
        bool layered = (ex & WS_EX_LAYERED) != 0;
        int alpha = -1;
        if (layered && GetLayeredWindowAttributes(hwnd, out _, out byte a, out uint flags) && (flags & LWA_ALPHA) != 0)
            alpha = a;

        return new WindowInfo
        {
            Handle = hwnd,
            Pid = (int)pid,
            Title = TitleOf(hwnd),
            WindowRect = WindowRectOf(hwnd),
            VisibleBounds = GetVisibleBounds(hwnd),
            Hung = IsHungAppWindow(hwnd),
            Minimized = IsIconic(hwnd),
            Maximized = IsZoomed(hwnd),
            Layered = layered,
            Alpha = alpha
        };
    }

    /// <summary>窗口可见外框（去掉 Win10/11 窗口四周的透明缩放手柄区域）</summary>
    public static Rectangle GetVisibleBounds(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return Rectangle.Empty;
        try
        {
            if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT r, Marshal.SizeOf<RECT>()) == 0 &&
                r.Right > r.Left && r.Bottom > r.Top)
                return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        }
        catch { /* 非 DWM 环境走 GetWindowRect */ }
        return WindowRectOf(hwnd);
    }

    /// <summary>窗口是否处于可操作状态（存在、可见、未挂起）；未响应时返回 false</summary>
    public static bool IsResponsive(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd)) return false;
        return !IsHungAppWindow(hwnd);
    }

    public static string GetTitle(IntPtr hwnd) => hwnd == IntPtr.Zero ? "" : TitleOf(hwnd);

    // ==================== 窗口操作 ====================

    /// <summary>
    /// 把窗口的"可见外框"摆到 target。Win10/11 普通窗口的 GetWindowRect 比可见边界大一圈透明边，
    /// 直接按 target 调 SetWindowPos 会在每个格子之间留下缝隙，所以先量出这圈差值再反向补偿。
    /// </summary>
    public static bool MoveVisible(IntPtr hwnd, Rectangle target)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || target.Width <= 0 || target.Height <= 0) return false;

        if (IsIconic(hwnd) || IsZoomed(hwnd)) ShowWindow(hwnd, SW_RESTORE);

        var win = WindowRectOf(hwnd);
        var vis = GetVisibleBounds(hwnd);
        int inL = 0, inT = 0, inR = 0, inB = 0;
        if (!win.IsEmpty && !vis.IsEmpty && win.Width > 0 && win.Height > 0)
        {
            // 只接受合理范围内的差值；异常值（窗口刚还原、数据还没稳定）按 0 处理
            int l = vis.Left - win.Left, t = vis.Top - win.Top;
            int r = win.Right - vis.Right, b = win.Bottom - vis.Bottom;
            if (l is >= 0 and <= 64) inL = l;
            if (t is >= 0 and <= 64) inT = t;
            if (r is >= 0 and <= 64) inR = r;
            if (b is >= 0 and <= 64) inB = b;
        }

        int x = target.X - inL;
        int y = target.Y - inT;
        int w = target.Width + inL + inR;
        int h = target.Height + inT + inB;

        return SetWindowPos(hwnd, IntPtr.Zero /*HWND_TOP*/, x, y, w, h,
                            SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER);
    }

    /// <summary>修改顶层窗口标题（如"阴阳师 01"）</summary>
    public static bool SetTitle(IntPtr hwnd, string title)
    {
        if (hwnd == IntPtr.Zero || string.IsNullOrEmpty(title)) return false;
        return SetWindowTextW(hwnd, title);
    }

    /// <summary>
    /// 设置窗口不透明度（20-100）。100 表示恢复完全不透明。
    /// 通过 WS_EX_LAYERED + LWA_ALPHA 实现；对不支持分层的窗口（部分独占全屏程序）无效。
    /// </summary>
    public static bool SetOpacity(IntPtr hwnd, int percent)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
        percent = Math.Clamp(percent, 20, 100);

        long ex = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
        if (percent >= 100)
        {
            if ((ex & WS_EX_LAYERED) == 0) return true;   // 本来就不透明，无需处理
            return SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);
        }

        if ((ex & WS_EX_LAYERED) == 0)
        {
            SetWindowLongPtr64(hwnd, GWL_EXSTYLE, new IntPtr(ex | WS_EX_LAYERED));
        }
        byte alpha = (byte)Math.Round(percent * 255.0 / 100.0);
        return SetLayeredWindowAttributes(hwnd, 0, alpha, LWA_ALPHA);
    }

    /// <summary>把窗口还原并提到最前</summary>
    public static bool Activate(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;

        if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);

        if (SetForegroundWindow(hwnd)) return true;

        // 前台锁：把自己的输入队列临时接到当前前台线程上再请求
        try
        {
            IntPtr fg = GetForegroundWindow();
            uint fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0;
            uint cur = GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != cur && AttachThreadInput(cur, fgThread, true);
            try
            {
                BringWindowToTop(hwnd);
                return SetForegroundWindow(hwnd);
            }
            finally
            {
                if (attached) AttachThreadInput(cur, fgThread, false);
            }
        }
        catch { return false; }
    }

    /// <summary>当前前台窗口所属进程 PID；失败返回 0</summary>
    public static int GetForegroundPid()
    {
        try
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return 0;
            GetWindowThreadProcessId(fg, out uint pid);
            return (int)pid;
        }
        catch { return 0; }
    }
}
