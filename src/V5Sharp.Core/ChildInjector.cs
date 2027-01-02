using System.Diagnostics;

namespace V5Sharp.Core;

/// <summary>
/// 子进程注入器：启动器型目标（如 32 位 Launch.exe → 64 位 onmyoji.exe）的入口进程被注入后，
/// 它拉起的子进程默认不会自动带上 V5Hook；这里持续监视 Job / 进程树，发现后代进程就按位数
/// 注入 V5Hook32 / V5Hook64，让账号环境（文件层重定向）、命名对象隔离等真正作用到客户端。
///
/// 为什么需要宿主侧注入：V5Hook 只在被注入进程内 hook ntdll，没有 hook CreateProcess /
/// NtCreateUserProcess；入口进程自己退出后，客户端进程里没有任何 hook。之前只靠实例接替
/// 跟踪 PID，账号环境只对入口进程生效，游戏主进程仍读写真实目录。
/// </summary>
public sealed class ChildInjector : IDisposable
{
    private readonly int _rootPid;
    private readonly JobObject? _job;
    private readonly string _payloadDir;
    private readonly Action<string>? _notify;
    private readonly DateTime _notBefore;
    private readonly CancellationTokenSource _cts = new();
    private readonly Thread _thread;
    private readonly object _gate = new();

    /// <summary>当前仍存活、需要继续向其后代传播注入的 PID 集合（初始只有入口进程）</summary>
    private readonly HashSet<int> _tracked = new();
    /// <summary>已注入成功，或确认跳过（系统进程 / 已退出）的 PID，避免重复注入</summary>
    private readonly HashSet<int> _done = new();
    private readonly Dictionary<int, int> _fails = new();

    private readonly string _windowsDir;
    private readonly HashSet<string> _skipNames = new(StringComparer.OrdinalIgnoreCase)
    {
        // 启动器附带的环境检查/崩溃上报/闪屏等辅助程序：不是游戏主进程，注入 hook 反而可能
        // 影响它们自身的环境检查（实测阴阳师 DeviceCheck.exe 被注入后会导致 Launch.exe 放弃拉起 onmyoji）
        "conhost.exe", "WerFault.exe", "WerFaultSecure.exe", "smartscreen.exe",
        "UniCrashReporter.exe", "DeviceCheck.exe", "NEPSplash.exe", "Shortcut.exe",
    };

    private int _injected;
    private bool _disposed;

    /// <summary>已成功注入 V5Hook 的子进程数量（诊断/测试用）</summary>
    public int InjectedCount => Volatile.Read(ref _injected);

    internal ChildInjector(int rootPid, JobObject? job, string payloadDir, DateTime startTime,
                           Action<string>? notify)
    {
        _rootPid = rootPid;
        _job = job;
        _payloadDir = payloadDir;
        _notify = notify;
        _notBefore = startTime.AddSeconds(-2);
        _windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
                          .TrimEnd('\\') + "\\";
        _tracked.Add(rootPid);

        _thread = new Thread(Run)
        {
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
            Name = $"V5ChildInjector-{rootPid}",
        };
        _thread.Start();
    }

    private void Run()
    {
        long start = Environment.TickCount64;
        while (!_cts.IsCancellationRequested)
        {
            try { ScanOnce(); }
            catch { /* 单次扫描失败不能拖死注入线程，下一轮继续 */ }

            long elapsed = Environment.TickCount64 - start;
            int waitMs = elapsed < 4000 ? 5
                       : elapsed < 20000 ? 20
                       : elapsed < 60000 ? 100
                       : 400;
            if (_cts.Token.WaitHandle.WaitOne(waitMs)) break;
        }
    }

    /// <summary>扫描一次当前进程树 / Job 成员，给尚未注入的后代进程注入 hook。也供测试直接调用。</summary>
    internal void ScanOnce()
    {
        var snapshot = ProcTree.Snapshot();
        if (snapshot.Count == 0) return;

        var childrenByParent = new Dictionary<int, List<ProcEntry>>();
        var alive = new HashSet<int>();
        foreach (var e in snapshot)
        {
            alive.Add(e.Pid);
            if (!childrenByParent.TryGetValue(e.ParentPid, out var list))
                childrenByParent[e.ParentPid] = list = new List<ProcEntry>();
            list.Add(e);
        }

        // 从已跟踪的进程出发沿父 PID 找后代；Job 成员也并进来（防止入口进程已退出时漏掉子孙）
        var reach = new HashSet<int>();
        var queue = new Queue<int>();
        lock (_gate)
        {
            foreach (int pid in _tracked)
                if (reach.Add(pid)) queue.Enqueue(pid);
        }
        if (_job is { IsValid: true })
        {
            foreach (int pid in _job.ProcessIds())
                if (pid > 4 && reach.Add(pid)) queue.Enqueue(pid);
        }

        while (queue.Count > 0)
        {
            int parent = queue.Dequeue();
            if (!childrenByParent.TryGetValue(parent, out var kids)) continue;
            foreach (var kid in kids)
            {
                if (kid.Pid <= 4 || !reach.Add(kid.Pid)) continue;
                queue.Enqueue(kid.Pid);
            }
        }

        // 只保留仍存活的 PID：已退出的父进程，其后代已在 reach 里，不会丢；
        // 同时避免旧 PID 长期保留后遇到 PID 复用时误认。
        lock (_gate)
        {
            _tracked.Clear();
            foreach (int pid in reach)
                if (alive.Contains(pid)) _tracked.Add(pid);
        }

        foreach (var e in snapshot)
        {
            if (!reach.Contains(e.Pid) || e.Pid == _rootPid) continue;
            TryInject(e.Pid, e.Name ?? "");
        }
    }

    private void TryInject(int pid, string hintName)
    {
        lock (_gate)
        {
            if (_done.Contains(pid)) return;
        }

        // 先只申请查询权限，确认是新创建的目标进程并判断是否需要跳过
        IntPtr h = Win32.OpenProcess(Win32.PROCESS_QUERY_LIMITED_INFORMATION | Win32.SYNCHRONIZE, false, pid);
        if (h == IntPtr.Zero) return;

        string path;
        DateTime? created;
        try
        {
            created = ProcTree.CreatedAt(h);
            path = ProcTree.ImagePath(h) ?? "";
        }
        finally
        {
            Win32.CloseHandle(h);
        }

        string name = path.Length > 0 ? Path.GetFileName(path) : hintName;
        if (created is DateTime t && t < _notBefore)
        {
            lock (_gate) _done.Add(pid);
            return;
        }
        if (IsSkipped(path, name))
        {
            lock (_gate) _done.Add(pid);
            return;
        }

        bool is32;
        try { is32 = Injector.IsTarget32Bit(pid); }
        catch { return; }

        string dll = Path.Combine(_payloadDir, is32 ? Launcher.Payload32 : Launcher.Payload64);
        if (!File.Exists(dll))
        {
            lock (_gate) _done.Add(pid);
            _notify?.Invoke($"子进程注入失败：缺少 {Path.GetFileName(dll)}（PID={pid} {name}）");
            return;
        }

        try
        {
            Injector.Inject(pid, dll);
            lock (_gate)
            {
                _done.Add(pid);
                _fails.Remove(pid);
            }
            Interlocked.Increment(ref _injected);
            _notify?.Invoke($"子进程已注入 {Path.GetFileName(dll)}：PID={pid}（{name}）");
        }
        catch (Exception ex)
        {
            int attempts;
            lock (_gate)
            {
                attempts = _fails.TryGetValue(pid, out int n) ? n + 1 : 1;
                _fails[pid] = attempts;
                if (attempts >= 2)
                {
                    _done.Add(pid);
                    _fails.Remove(pid);
                }
            }
            if (attempts >= 2)
                _notify?.Invoke($"子进程注入失败，已跳过：PID={pid}（{name}）：{ex.Message}");
        }
    }

    private bool IsSkipped(string path, string name)
    {
        if (name.Length == 0) return true;
        if (_skipNames.Contains(name)) return true;
        return path.StartsWith(_windowsDir, StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch { /* 忽略 */ }
        // 不 Join：注入调用可能还在等远程 LoadLibrary；线程是后台线程，下一轮检查到取消就退出。
    }
}
