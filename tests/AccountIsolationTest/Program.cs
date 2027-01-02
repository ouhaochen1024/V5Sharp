using System.Text;
using System.Text.Json;
using V5Sharp.Core;

namespace AccountIsolationTest;

/// <summary>
/// 账号环境「启动器 → 子进程」集成测试：
/// 用 32 位 cmd.exe / 64 位 cmd.exe 模拟 Launch.exe 拉起 64 位客户端 ChildProbe.exe，
/// 验证宿主能尽快发现子进程并注入对应位数的 V5Hook，账号环境的文件层重定向随后生效。
/// </summary>
internal static class Program
{
    private static int _pass, _fail;
    private static string _repoRoot = "";
    private static string _probeExe = "";

    private static void Check(bool ok, string name, string? detail = null)
    {
        if (ok) { _pass++; Console.WriteLine("PASS  " + name); }
        else { _fail++; Console.WriteLine($"FAIL  {name}{(detail is null ? "" : "  → " + detail)}"); }
    }

    private static int Main()
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { /* 忽略 */ }

        _repoRoot = FindRepoRoot();
        _probeExe = FindProbeExe();
        string payloadDir = Path.Combine(_repoRoot, "dist", "payload");
        foreach (string file in new[] { "V5Hook32.dll", "V5Hook64.dll", "V5Inject32.exe" })
        {
            if (!File.Exists(Path.Combine(payloadDir, file)))
            {
                Console.Error.WriteLine($"缺少 {Path.Combine(payloadDir, file)}，请先运行 build\\build-native.ps1 和 dotnet build V5Sharp.sln -c Release");
                return 2;
            }
        }

        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string cmd32 = Path.Combine(win, "SysWOW64", "cmd.exe");
        string cmd64 = Path.Combine(win, "System32", "cmd.exe");
        if (!PeInfo.Is32Bit(cmd32)) throw new InvalidOperationException("SysWOW64\\cmd.exe 不是 32 位");
        if (PeInfo.Is32Bit(cmd64)) throw new InvalidOperationException("System32\\cmd.exe 不是 64 位");

        Console.WriteLine($"probe : {_probeExe}");
        Console.WriteLine($"payload: {payloadDir}");

        Scenario32LauncherTo64Child(cmd32);
        ScenarioTwoSlotsSequential(cmd32);
        Scenario64LauncherTo64Child(cmd64);
        ScenarioControlWithoutAccountEnv(cmd32);
        ScenarioHelperProcessSkipped(cmd32);

        Console.WriteLine();
        Console.WriteLine($"--- 账号隔离集成测试：PASS {_pass} / FAIL {_fail} ---");
        return _fail == 0 ? 0 : 1;
    }

    // ============================== 场景 ==============================

    private static void Scenario32LauncherTo64Child(string cmd32)
    {
        Console.WriteLine();
        Console.WriteLine("== 场景 1：32 位启动器(cmd32) → 64 位子进程，账号环境 + 游戏数据隔离 ==");
        var t = NewWorkspace();
        try
        {
            string tag = "s1";
            string report = Path.Combine(t.Reports, "probe.json");
            var opt = BuildOptions(cmd32, t, report, tag, accountEnabled: true);
            var (mgr, inst, notes) = LaunchOne(opt);
            using (mgr)
            try
            {
                var r = WaitReport(report, 15000);
                if (r is null) { Check(false, "子进程报告生成（启动器→客户端链路）"); return; }

                int probePid = GetInt(r.Value, "pid");
                string slot = Path.Combine(t.Accounts, "account-01");
                Check(GetBool(r.Value, "is64Bit"), "探针是 64 位进程");
                Check(GetBool(r.Value, "hasHook64"), "子进程已加载 V5Hook64.dll", $"pid={probePid} hook64={GetBool(r.Value, "hasHook64")} hook32={GetBool(r.Value, "hasHook32")}");
                Check(GetBool(r.Value, "hasV5Acct"), "子进程继承 V5Acct=1");
                Check(GetBool(r.Value, "hasV5AcctExtra"), "子进程继承 V5AcctExtra（游戏 Documents 映射）");
                Check(GetString(r.Value, "processGroup") == inst.GroupId.ToString(), "子进程继承 ProcessGroup 组号",
                    $"期望 {inst.GroupId}，实际 {GetString(r.Value, "processGroup")}");

                string slotConfig = Path.Combine(slot, "GameData", "clientconfig");
                string realConfig = Path.Combine(t.GameDir, "Documents", "clientconfig");
                Check(File.Exists(slotConfig) && File.ReadAllText(slotConfig).Contains($"PROBE|{tag}|{probePid}|relative"),
                    "Documents\\clientconfig 相对路径写入落到 account-01\\GameData", ReadOrMissing(slotConfig));
                Check(File.ReadAllText(realConfig) == "ORIGINAL",
                    "真实游戏 Documents\\clientconfig 未被覆盖", File.ReadAllText(realConfig));

                string slotRoam = Path.Combine(slot, "Roaming", t.ProbeFolder, "state.txt");
                string realRoam = Path.Combine(t.RealRoamingProbe, "state.txt");
                Check(File.Exists(slotRoam) && File.ReadAllText(slotRoam).Contains($"PROBE|{tag}|{probePid}|roaming"),
                    "KnownFolder(Roaming) 写入被文件层重定向到 account-01\\Roaming");
                Check(!File.Exists(realRoam), "真实 %APPDATA% 探针目录未产生文件", realRoam);

                string slotLocal = Path.Combine(slot, "Local", t.ProbeFolder, "env.txt");
                Check(File.Exists(slotLocal) && File.ReadAllText(slotLocal).Contains($"PROBE|{tag}|{probePid}|envlocal"),
                    "LOCALAPPDATA 环境变量写入落到 account-01\\Local（账号根位于 LOCALAPPDATA 下也不重复递归映射）",
                    ReadOrMissing(slotLocal));
                Check(string.Equals(Path.GetFullPath(GetString(r.Value, "localAppDataWrite")), Path.GetFullPath(slotLocal),
                        StringComparison.OrdinalIgnoreCase),
                    "探针报告的 LOCALAPPDATA 路径与槽位目录一致", GetString(r.Value, "localAppDataWrite"));

                Check(notes.Any(n => n.Contains($"PID={probePid}") && n.Contains("V5Hook64.dll")),
                    "运行日志记录了子进程注入事件", string.Join(" | ", notes));

                string log = Path.Combine(t.Logs, $"instance_{inst.GroupId}.log");
                Check(WaitLog(log, "ChildProbe.exe", "[acct]: enabled==extra", 3000),
                    "hook 日志出现子进程 [acct] enabled==extra 记录", log);
            }
            finally { SafeKill(inst); }
        }
        finally { Cleanup(t); }
    }

    private static void ScenarioTwoSlotsSequential(string cmd32)
    {
        Console.WriteLine();
        Console.WriteLine("== 场景 2：同一实例管理器启动两个实例，分别落到 account-01 / account-02 ==");
        var t = NewWorkspace();
        try
        {
            string report1 = Path.Combine(t.Reports, "probe1.json");
            string report2 = Path.Combine(t.Reports, "probe2.json");
            var opt1 = BuildOptions(cmd32, t, report1, "slot1", accountEnabled: true);
            var opt2 = BuildOptions(cmd32, t, report2, "slot2", accountEnabled: true);

            using var mgr = new InstanceManager();
            var notes = new List<string>();
            mgr.Notify += msg => { lock (notes) notes.Add(msg); };
            Instance i1 = mgr.LaunchOne(opt1);
            Instance i2 = mgr.LaunchOne(opt2);

            try
            {
                var r1 = WaitReport(report1, 15000);
                var r2 = WaitReport(report2, 15000);
                if (r1 is null || r2 is null)
                {
                    Check(false, "两个实例的子进程报告都生成", $"r1={r1 is not null} r2={r2 is not null}");
                    return;
                }

                int pid1 = GetInt(r1.Value, "pid");
                int pid2 = GetInt(r2.Value, "pid");
                Check(i1.Ordinal == 1 && i2.Ordinal == 2, "实例序号 1 / 2");
                Check(GetBool(r1.Value, "hasHook64") && GetBool(r2.Value, "hasHook64"), "两个子进程都加载了 V5Hook64.dll");

                string c1 = Path.Combine(t.Accounts, "account-01", "GameData", "clientconfig");
                string c2 = Path.Combine(t.Accounts, "account-02", "GameData", "clientconfig");
                Check(File.ReadAllText(c1).Contains($"PROBE|slot1|{pid1}|relative"), "实例 1 写入 account-01\\GameData", ReadOrMissing(c1));
                Check(File.ReadAllText(c2).Contains($"PROBE|slot2|{pid2}|relative"), "实例 2 写入 account-02\\GameData", ReadOrMissing(c2));
                Check(File.ReadAllText(Path.Combine(t.GameDir, "Documents", "clientconfig")) == "ORIGINAL",
                    "真实游戏 Documents\\clientconfig 仍为原始内容");

                string r1p = Path.Combine(t.Accounts, "account-01", "Roaming", t.ProbeFolder, "state.txt");
                string r2p = Path.Combine(t.Accounts, "account-02", "Roaming", t.ProbeFolder, "state.txt");
                Check(File.Exists(r1p) && File.ReadAllText(r1p).Contains($"PROBE|slot1|{pid1}|roaming"), "实例 1 KnownFolder Roaming 落到 account-01");
                Check(File.Exists(r2p) && File.ReadAllText(r2p).Contains($"PROBE|slot2|{pid2}|roaming"), "实例 2 KnownFolder Roaming 落到 account-02");
                Check(!Directory.Exists(t.RealRoamingProbe), "真实 %APPDATA% 探针目录不存在（双实例均被重定向）");
            }
            finally
            {
                SafeKill(i1);
                SafeKill(i2);
            }
        }
        finally { Cleanup(t); }
    }

    private static void Scenario64LauncherTo64Child(string cmd64)
    {
        Console.WriteLine();
        Console.WriteLine("== 场景 3：64 位启动器(cmd64) → 64 位子进程，注入与隔离 ==");
        var t = NewWorkspace();
        try
        {
            string report = Path.Combine(t.Reports, "probe.json");
            var opt = BuildOptions(cmd64, t, report, "x64", accountEnabled: true);
            var (mgr, inst, _) = LaunchOne(opt);
            using (mgr)
            try
            {
                var r = WaitReport(report, 15000);
                if (r is null) { Check(false, "64 位启动器子进程报告生成"); return; }
                int pid = GetInt(r.Value, "pid");
                string slot = Path.Combine(t.Accounts, "account-01");
                Check(GetBool(r.Value, "hasHook64"), "64 位启动器拉起的子进程加载了 V5Hook64.dll", $"pid={pid}");
                string c = Path.Combine(slot, "GameData", "clientconfig");
                Check(File.ReadAllText(c).Contains($"PROBE|x64|{pid}|relative"), "相对路径写入落到 account-01\\GameData", ReadOrMissing(c));
                Check(File.ReadAllText(Path.Combine(t.GameDir, "Documents", "clientconfig")) == "ORIGINAL",
                    "真实游戏 Documents\\clientconfig 未被覆盖");
                Check(File.Exists(Path.Combine(slot, "Roaming", t.ProbeFolder, "state.txt")),
                    "KnownFolder Roaming 写入落到 account-01\\Roaming");
            }
            finally { SafeKill(inst); }
        }
        finally { Cleanup(t); }
    }

    private static void ScenarioControlWithoutAccountEnv(string cmd32)
    {
        Console.WriteLine();
        Console.WriteLine("== 场景 4：对照组（不启用账号环境）——验证探针确实在写真实目录，不是测试假通过 ==");
        var t = NewWorkspace();
        try
        {
            string report = Path.Combine(t.Reports, "probe.json");
            var opt = BuildOptions(cmd32, t, report, "ctrl", accountEnabled: false);
            var (mgr, inst, _) = LaunchOne(opt);
            using (mgr)
            try
            {
                var r = WaitReport(report, 15000);
                if (r is null) { Check(false, "对照组子进程报告生成"); return; }
                int pid = GetInt(r.Value, "pid");
                Check(GetBool(r.Value, "hasHook64"), "未启用账号环境时子进程仍被注入 V5Hook64.dll");
                Check(!GetBool(r.Value, "hasV5Acct"), "未启用账号环境时子进程没有 V5Acct");
                string realConfig = Path.Combine(t.GameDir, "Documents", "clientconfig");
                Check(File.ReadAllText(realConfig).Contains($"PROBE|ctrl|{pid}|relative"),
                    "关闭账号环境时相对路径写入真实 Documents\\clientconfig", ReadOrMissing(realConfig));
                string realRoam = Path.Combine(t.RealRoamingProbe, "state.txt");
                Check(File.Exists(realRoam), "关闭账号环境时 KnownFolder 写入真实 %APPDATA%", realRoam);
                Check(!Directory.Exists(t.Accounts) || Directory.GetDirectories(t.Accounts).Length == 0,
                    "关闭账号环境时不创建账号槽位目录");
            }
            finally { SafeKill(inst); }
        }
        finally { Cleanup(t); }
    }

    private static void ScenarioHelperProcessSkipped(string cmd32)
    {
        Console.WriteLine();
        Console.WriteLine("== 场景 5：启动器辅助进程（DeviceCheck.exe 等）不注入，避免破坏其环境检查 ==");
        var t = NewWorkspace();
        try
        {
            string helperExe = CopyProbeAs(t, "DeviceCheck");
            string report = Path.Combine(t.Reports, "helper.json");
            var opt = BuildOptions(cmd32, t, report, "helper", accountEnabled: true, probeOverride: helperExe);
            var (mgr, inst, _) = LaunchOne(opt);
            using (mgr)
            try
            {
                var r = WaitReport(report, 15000);
                if (r is null) { Check(false, "辅助进程探针报告生成"); return; }
                int pid = GetInt(r.Value, "pid");
                string slot = Path.Combine(t.Accounts, "account-01");
                Check(!GetBool(r.Value, "hasHook64") && !GetBool(r.Value, "hasHook32"),
                    "DeviceCheck.exe 子进程未被注入 V5Hook", $"hook64={GetBool(r.Value, "hasHook64")}");
                Check(File.ReadAllText(Path.Combine(t.GameDir, "Documents", "clientconfig"))
                          .Contains($"PROBE|helper|{pid}|relative"),
                    "被跳过的辅助进程写入真实 Documents\\clientconfig");
                Check(File.ReadAllText(Path.Combine(slot, "GameData", "clientconfig")) == "ORIGINAL",
                    "被跳过的辅助进程不污染账号槽位 GameData");
                Check(File.Exists(Path.Combine(t.RealRoamingProbe, "state.txt")) &&
                      !Directory.Exists(Path.Combine(slot, "Roaming", t.ProbeFolder)),
                    "被跳过的辅助进程 KnownFolder 写入真实 %APPDATA%（未被账号 hook 改写）");
            }
            finally { SafeKill(inst); }
        }
        finally { Cleanup(t); }
    }

    // ============================== 工具 ==============================

    private sealed class Workspace
    {
        public string Root = "", GameDir = "", Accounts = "", Logs = "", Reports = "", RealRoamingProbe = "", ProbeFolder = "";
    }

    private static Workspace NewWorkspace()
    {
        string id = Guid.NewGuid().ToString("N")[..8];
        var t = new Workspace
        {
            // 测试工作区必须放在用户目录之外：放在 %TEMP% 下会被账号环境的 Local 重定向吞掉
            Root = Path.Combine(_repoRoot, "dist", "test-tmp", $"acct_it_{id}"),
            ProbeFolder = $"V5Probe_{id}",
        };
        t.GameDir = Path.Combine(t.Root, "game");
        // 模拟默认账号根位置（%LOCALAPPDATA%\V5Sharp\...），同时验证账号根在重定向前缀内时不会递归改写
        t.Accounts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                  "V5Sharp", $"it_accounts_{id}");
        t.Logs = Path.Combine(t.Root, "logs");
        t.Reports = Path.Combine(t.Root, "reports");
        t.RealRoamingProbe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), t.ProbeFolder);
        Directory.CreateDirectory(Path.Combine(t.GameDir, "Documents"));
        File.WriteAllText(Path.Combine(t.GameDir, "Documents", "clientconfig"), "ORIGINAL");
        Directory.CreateDirectory(t.Logs);
        Directory.CreateDirectory(t.Reports);
        if (Directory.Exists(t.RealRoamingProbe)) Directory.Delete(t.RealRoamingProbe, true);
        return t;
    }

    private static LaunchOptions BuildOptions(string rootCmd, Workspace t, string report, string tag, bool accountEnabled,
                                              string? probeOverride = null)
    {
        string probe = probeOverride ?? _probeExe;
        string args = $"/c start \"\" /b \"{probe}\" --report \"{report}\" --tag {tag} " +
                      $"--probe-folder {t.ProbeFolder} --delay 250 --stay 1200";
        var opt = new LaunchOptions
        {
            ExePath = rootCmd,
            Arguments = args,
            WorkingDirectory = t.GameDir,
            WriteHookLog = true,
            LogDirectory = t.Logs,
            HideProcessNames = "",
            StrongMode = false,
            GlobalHide = false,
            RegFilter = "",
        };
        if (accountEnabled)
        {
            opt.AccountEnv = new AccountEnvSettings
            {
                Enabled = true,
                RootDir = t.Accounts,
                RedirectRoaming = true,
                RedirectLocal = true,
                RedirectLocalLow = true,
                RedirectTemp = true,
                SeedOnCreate = false,
                IsolateGameData = true,
                SeedGameData = true,
            };
        }
        return opt;
    }

    private static (InstanceManager mgr, Instance inst, List<string> notes) LaunchOne(LaunchOptions opt)
    {
        var mgr = new InstanceManager();
        var notes = new List<string>();
        mgr.Notify += msg => { lock (notes) notes.Add(msg); };
        var inst = mgr.LaunchOne(opt);
        return (mgr, inst, notes);
    }

    private static string CopyProbeAs(Workspace t, string newName)
    {
        string dir = Path.Combine(t.Root, "helper");
        Directory.CreateDirectory(dir);
        string srcDir = Path.GetDirectoryName(_probeExe)!;
        string baseName = Path.GetFileNameWithoutExtension(_probeExe);
        // apphost 里写死了子程序集名 ChildProbe.dll，改名后的 exe 仍要靠原名的 dll / runtimeconfig
        foreach (string src in Directory.GetFiles(srcDir, baseName + ".*"))
            File.Copy(src, Path.Combine(dir, Path.GetFileName(src)), true);
        string renamed = Path.Combine(dir, newName + ".exe");
        File.Copy(_probeExe, renamed, true);
        return renamed;
    }

    private static JsonElement? WaitReport(string path, int timeoutMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(path))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(path));
                    return doc.RootElement.Clone();
                }
                catch (IOException) { /* 正在写入，重试 */ }
                catch (JsonException) { /* 写了一半，重试 */ }
            }
            Thread.Sleep(40);
        }
        return null;
    }

    private static bool WaitLog(string path, string needle1, string needle2, int timeoutMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(path))
            {
                try
                {
                    string text = File.ReadAllText(path, Encoding.Unicode);
                    if (text.Contains(needle1, StringComparison.Ordinal) && text.Contains(needle2, StringComparison.Ordinal))
                        return true;
                }
                catch (IOException) { /* 共享写中，重试 */ }
            }
            Thread.Sleep(60);
        }
        return false;
    }

    private static int GetInt(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.TryGetInt32(out int i) ? i : 0;
    private static bool GetBool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    private static string GetString(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static string ReadOrMissing(string path) =>
        File.Exists(path) ? File.ReadAllText(path) : "(文件不存在)";

    private static void SafeKill(Instance inst)
    {
        try { inst.Kill(); } catch { /* 忽略 */ }
        try { inst.Dispose(); } catch { /* 忽略 */ }
    }

    private static void Cleanup(Workspace t)
    {
        // 子进程被 Job 结束后，句柄/文件锁可能还要几百毫秒才完全释放，多给几次重试
        for (int i = 0; i < 6; i++)
        {
            try
            {
                if (Directory.Exists(t.RealRoamingProbe)) Directory.Delete(t.RealRoamingProbe, true);
                if (Directory.Exists(t.Accounts)) Directory.Delete(t.Accounts, true);
                if (Directory.Exists(t.Root)) Directory.Delete(t.Root, true);
                return;
            }
            catch { Thread.Sleep(300); }
        }
    }

    private static string FindRepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "V5Sharp.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("找不到 V5Sharp.sln");
    }

    private static string FindProbeExe()
    {
        string bin = Path.Combine(_repoRoot, "tests", "ChildProbe", "bin");
        if (Directory.Exists(bin))
        {
            foreach (string cfg in new[] { "Release", "Debug" })
            {
                string cand = Path.Combine(bin, cfg, "net8.0-windows", "ChildProbe.exe");
                if (File.Exists(cand)) return cand;
            }
        }
        throw new FileNotFoundException("找不到 ChildProbe.exe，请先 dotnet build V5Sharp.sln -c Release");
    }
}
