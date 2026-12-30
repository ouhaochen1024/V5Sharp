using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Win32;

namespace V5Sharp.Core;

/// <summary>识别到的阴阳师桌面版安装信息</summary>
public sealed class OnmyojiGame
{
    public string Dir { get; init; } = "";
    public string LaunchExe { get; init; } = "";
    public string ClientExe { get; init; } = "";
    public string DocumentsDir { get; init; } = "";
    public string ClientConfig { get; init; } = "";
    /// <summary>clientconfig 里 launchVideoState：true=已跳过登录动画，false=会播放，null=未找到/无法解析</summary>
    public bool? LoginVideoSkipped { get; init; }
    /// <summary>是否存在跳过登录动画前的备份文件</summary>
    public bool HasAnimBackup { get; init; }
    /// <summary>这个路径是怎么找到的（当前填写 / 注册表 / 常见路径 / 磁盘扫描 / 手动选择）</summary>
    public string Source { get; init; } = "";

    public string ExePath => LaunchExe.Length > 0 ? LaunchExe : ClientExe;
    public string WorkDir => Dir;
    public bool HasLaunch => LaunchExe.Length > 0;
    public bool HasClient => ClientExe.Length > 0;
    public bool HasClientConfig => ClientConfig.Length > 0;

    public string LoginStateText
    {
        get
        {
            if (!HasClientConfig) return "未找到 clientconfig";
            return LoginVideoSkipped switch
            {
                true => HasAnimBackup ? "已跳过登录动画（有原始备份可恢复）" : "已跳过登录动画",
                false => "会播放登录动画",
                null => "clientconfig 状态无法解析"
            };
        }
    }

    public string DetailText =>
        $"Launch.exe {(HasLaunch ? "✓" : "—")} · bin\\onmyoji.exe {(HasClient ? "✓" : "—")} · " +
        $"clientconfig {(HasClientConfig ? "✓" : "—")}";
}

/// <summary>「一键配置」时勾选的项目</summary>
public sealed class OnmyojiOptions
{
    public bool SkipLoginAnimation { get; set; } = true;
    public bool FixedRatio { get; set; } = true;
    public bool HighDpi { get; set; } = true;
    public bool AutoArrange { get; set; } = true;
    public bool AutoVolume { get; set; } = true;
    public bool SequentialLaunch { get; set; } = true;
    public bool IsolateAccountData { get; set; } = true;
    public bool TitleTemplate { get; set; } = true;
    public bool EcoMode { get; set; }
    public bool RecordLaunchTime { get; set; }
}

/// <summary>「阴阳师专区」一键配置后的结果：主界面程序配置 + 窗口布局 + 账号环境</summary>
public sealed class OnmyojiApplyResult
{
    public string GameDir { get; init; } = "";
    public string ExePath { get; init; } = "";
    public string WorkingDir { get; init; } = "";
    public string HideNames { get; init; } = "";
    public WindowLayoutSettings Layout { get; init; } = new();
    public AccountEnvSettings Account { get; init; } = new();
    /// <summary>已套用项目的简短说明（写进运行日志）</summary>
    public List<string> Applied { get; } = new();
    public List<string> Notes { get; } = new();
}

/// <summary>
/// 阴阳师专区：游戏目录识别、登录动画状态、多开推荐配置与设置读写。
/// 面向阴阳师桌面版（Launch.exe + bin\onmyoji.exe + Documents\clientconfig）。
/// </summary>
public static class OnmyojiZone
{
    public const string ProcessName = "onmyoji.exe";
    public const string DefaultTitleTemplate = "阴阳师 {index:00}";
    public const string PresetName = "阴阳师多开";

    /// <summary>路径是否是阴阳师游戏根目录</summary>
    public static bool IsGameDir(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return false;
        try
        {
            string d = Path.GetFullPath(Environment.ExpandEnvironmentVariables(dir.Trim().Trim('"')));
            if (!Directory.Exists(d)) return false;
            if (File.Exists(Path.Combine(d, "bin", "onmyoji.exe"))) return true;
            return File.Exists(Path.Combine(d, "Launch.exe")) &&
                   (Directory.Exists(Path.Combine(d, "Documents")) ||
                    File.Exists(Path.Combine(d, "neox.xml")) ||
                    Directory.Exists(Path.Combine(d, "res")));
        }
        catch { return false; }
    }

    /// <summary>
    /// 从任意提示路径（exe、子目录、游戏目录本身）上溯找到游戏根目录。
    /// 例如 …\yys\Launch.exe、…\yys\bin\onmyoji.exe、…\yys\Documents 都会回到 …\yys。
    /// </summary>
    public static string? FindGameDir(string? hint)
    {
        if (string.IsNullOrWhiteSpace(hint)) return null;
        try
        {
            string p = Environment.ExpandEnvironmentVariables(hint.Trim().Trim('"'));
            if (p.Length == 0) return null;
            if (File.Exists(p)) p = Path.GetDirectoryName(p) ?? "";
            if (p.Length == 0) return null;

            string dir = Path.GetFullPath(p);
            for (int i = 0; i < 5; i++)
            {
                if (IsGameDir(dir)) return dir;
                string? parent = Path.GetDirectoryName(dir);
                if (string.IsNullOrEmpty(parent) || parent == dir) break;
                dir = parent;
            }
        }
        catch { /* 路径无效按未找到处理 */ }
        return null;
    }

    /// <summary>解析某个路径对应的阴阳师安装信息；不是游戏目录返回 null</summary>
    public static OnmyojiGame? Describe(string? path, string source = "")
    {
        string? dir = FindGameDir(path);
        if (dir is null) return null;

        try
        {
            string launch = File.Exists(Path.Combine(dir, "Launch.exe")) ? Path.Combine(dir, "Launch.exe") : "";
            string client = File.Exists(Path.Combine(dir, "bin", "onmyoji.exe"))
                ? Path.Combine(dir, "bin", "onmyoji.exe") : "";
            string docs = Path.Combine(dir, "Documents");
            string? cfg = LoginAnimationPatcher.FindConfig(dir);
            bool? skipped = cfg is null ? null : LoginAnimationPatcher.ReadSkippedAt(cfg);
            bool backup = cfg is not null && File.Exists(cfg + LoginAnimationPatcher.BackupSuffix);

            return new OnmyojiGame
            {
                Dir = dir,
                LaunchExe = launch,
                ClientExe = client,
                DocumentsDir = docs,
                ClientConfig = cfg ?? "",
                LoginVideoSkipped = skipped,
                HasAnimBackup = backup,
                Source = source
            };
        }
        catch { return null; }
    }

    /// <summary>
    /// 自动查找阴阳师：先看提示路径（当前配置/上次选择），再看安装注册表与常见路径，
    /// 都没有时做一次有界的磁盘浅扫描（限时 1.5 秒、最多 1500 个目录）。
    /// </summary>
    public static List<OnmyojiGame> Detect(params string?[] hints)
    {
        var found = new List<OnmyojiGame>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Try(string? path, string source)
        {
            if (found.Count >= 8 || string.IsNullOrWhiteSpace(path)) return;
            string? dir = FindGameDir(path);
            if (dir is null || !seen.Add(dir)) return;
            var g = Describe(dir, source);
            if (g is not null) found.Add(g);
        }

        foreach (string? h in hints) Try(h, "当前填写");
        foreach (string p in RegistryCandidates()) Try(p, "安装注册表");
        foreach (string p in CommonCandidates()) Try(p, "常见路径");
        if (found.Count == 0)
            foreach (string p in QuickScan()) Try(p, "磁盘扫描");

        return found;
    }

    private static IEnumerable<string> RegistryCandidates()
    {
        var list = new List<string>();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\YysMuMu Game");
            if (key?.GetValue("InstallPath") is string s && s.Trim().Length > 0)
                list.Add(s.Replace('/', '\\'));
        }
        catch { /* 读不到注册表不影响其它查找方式 */ }
        return list;
    }

    private static IEnumerable<string> CommonCandidates()
    {
        var list = new List<string>();
        var roots = new List<string>();
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                try { if (d.DriveType == DriveType.Fixed && d.IsReady) roots.Add(d.RootDirectory.FullName); }
                catch { /* 跳过不可读驱动器 */ }
            }
        }
        catch { /* 忽略 */ }

        foreach (string root in roots)
        {
            list.Add(Path.Combine(root, "yys"));
            list.Add(Path.Combine(root, "games", "yys"));
            list.Add(Path.Combine(root, "Netease", "yys"));
            list.Add(Path.Combine(root, "Program Files", "yys"));
            list.Add(Path.Combine(root, "Program Files (x86)", "yys"));
            list.Add(Path.Combine(root, "Program Files", "Netease", "阴阳师"));
            list.Add(Path.Combine(root, "Program Files (x86)", "Netease", "阴阳师"));
        }
        try { list.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "yys")); }
        catch { /* 忽略 */ }
        return list;
    }

    /// <summary>有界浅扫描：在固定磁盘 4 层目录内找名为 yys / 阴阳师 / onmyoji 的目录</summary>
    private static IEnumerable<string> QuickScan()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "yys", "阴阳师", "onmyoji", "onmyoji-pc"
        };
        var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Windows", "ProgramData", "$Recycle.Bin", "System Volume Information", "$WinREAgent",
            "PerfLogs", "Recovery", "MSOCache", "node_modules", ".git", "AppData", "WinSxS"
        };

        var sw = Stopwatch.StartNew();
        int visited = 0;
        var drives = new List<string>();
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                try { if (d.DriveType == DriveType.Fixed && d.IsReady) drives.Add(d.RootDirectory.FullName); }
                catch { /* 忽略 */ }
            }
        }
        catch { yield break; }

        foreach (string root in drives)
        {
            var queue = new Queue<(string Dir, int Depth)>();
            queue.Enqueue((root, 0));
            while (queue.Count > 0 && visited < 1500 && sw.ElapsedMilliseconds < 1500)
            {
                var (dir, depth) = queue.Dequeue();
                if (depth >= 4) continue;

                string[] subs;
                try { subs = Directory.GetDirectories(dir); }
                catch { continue; }

                foreach (string sub in subs)
                {
                    visited++;
                    if (visited > 1500 || sw.ElapsedMilliseconds >= 1500) break;

                    string name = Path.GetFileName(sub);
                    if (skip.Contains(name)) continue;

                    if (names.Contains(name))
                    {
                        // 名字像阴阳师目录：再向下探 2 层（例如 …\yys\zmb\yys 这种嵌套结构）
                        string? hit = FindNestedGame(sub, 0, ref visited, sw);
                        if (hit is not null) yield return hit;
                    }

                    try
                    {
                        if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue;
                    }
                    catch { continue; }
                    queue.Enqueue((sub, depth + 1));
                }
            }
        }
    }

    private static string? FindNestedGame(string dir, int depth, ref int budget, Stopwatch sw)
    {
        if (budget <= 0 || sw.ElapsedMilliseconds >= 1500) return null;
        if (IsGameDir(dir)) return dir;
        if (depth >= 2) return null;

        string[] subs;
        try { subs = Directory.GetDirectories(dir); }
        catch { return null; }
        foreach (string s in subs)
        {
            budget--;
            string? found = FindNestedGame(s, depth + 1, ref budget, sw);
            if (found is not null) return found;
        }
        return null;
    }

    /// <summary>
    /// 生成「一键配置」结果：在现有设置副本上套用勾选的推荐项，不改动调用方的对象。
    /// </summary>
    public static OnmyojiApplyResult Build(OnmyojiGame game, WindowLayoutSettings layout,
                                           AccountEnvSettings account, OnmyojiOptions opt)
    {
        var l = layout.Clone();
        var a = account.Clone();
        var result = new OnmyojiApplyResult
        {
            GameDir = game.Dir,
            ExePath = game.ExePath,
            WorkingDir = game.WorkDir,
            HideNames = ProcessName,
            Layout = l,
            Account = a
        };

        if (opt.SkipLoginAnimation)
        {
            l.SkipLoginAnimation = true;
            result.Applied.Add("跳过登录动画");
        }
        if (opt.FixedRatio)
        {
            l.FixedRatio = "16:9";
            result.Applied.Add("固定 16:9");
        }
        if (opt.HighDpi)
        {
            l.HighDpi = true;
            result.Applied.Add("高 DPI");
        }
        if (opt.AutoArrange)
        {
            l.AutoArrange = true;
            if (l.Gap == 0 && l.Margin == 0) { l.Gap = 8; l.Margin = 8; }
            result.Applied.Add("自动网格排列");
        }
        if (opt.TitleTemplate)
        {
            l.TitleTemplate = DefaultTitleTemplate;
            result.Applied.Add($"标题“{DefaultTitleTemplate}”");
        }
        if (opt.AutoVolume)
        {
            l.AutoVolume = true;
            if (l.BackgroundVolume <= 0 || l.BackgroundVolume > 20) l.BackgroundVolume = 5;
            result.Applied.Add($"自动音量（失焦 {l.BackgroundVolume}%）");
        }
        if (opt.SequentialLaunch)
        {
            l.SequentialLaunch = true;
            result.Applied.Add("顺序启动");
        }
        if (opt.EcoMode)
        {
            l.EcoMode = true;
            result.Applied.Add("省资源");
        }
        if (opt.RecordLaunchTime)
        {
            l.RecordLaunchTime = true;
            result.Applied.Add("记录启动时间");
        }
        if (opt.IsolateAccountData)
        {
            a.Enabled = true;
            a.RedirectRoaming = true;
            a.RedirectLocal = true;
            a.RedirectLocalLow = true;
            a.RedirectTemp = true;
            a.IsolateGameData = true;
            a.SeedGameData = true;
        }
        if (a.Enabled)
            result.Applied.Add("独立账号环境" + (a.IsolateGameData ? "（隔离游戏 Documents 数据）" : ""));

        // 内置一套可复用的布局方案（已有同名方案时不覆盖用户的改动）
        if (l.Presets is null) l.Presets = new List<LayoutPreset>();
        if (!l.Presets.Any(p => string.Equals(p.Name, PresetName, StringComparison.Ordinal)))
        {
            var preset = LayoutPreset.Capture(l, PresetName);
            if (l.Presets.Count >= 20) l.Presets.RemoveAt(l.Presets.Count - 1);
            l.Presets.Insert(0, preset);
        }

        l.Normalize();
        a.Normalize();

        if (!Directory.Exists(Path.Combine(game.Dir, "Documents")))
            result.Notes.Add("未找到游戏 Documents 目录，游戏数据隔离本次不会生效");
        if (string.IsNullOrEmpty(game.LaunchExe) && string.IsNullOrEmpty(game.ClientExe))
            result.Notes.Add("游戏目录里没有可执行文件（Launch.exe / bin\\onmyoji.exe）");

        return result;
    }
}

/// <summary>阴阳师专区设置（目前只记住最近一次定位到的游戏目录）</summary>
public sealed class OnmyojiZoneSettings
{
    public string GameDir { get; set; } = "";

    public void Normalize() => GameDir = (GameDir ?? "").Trim();
}

/// <summary>v5sharp.onmyoji.json 的读写</summary>
public static class OnmyojiStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "v5sharp.onmyoji.json");

    public static OnmyojiZoneSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var cfg = JsonSerializer.Deserialize<OnmyojiZoneSettings>(File.ReadAllText(path), JsonOpts);
                if (cfg is not null) { cfg.Normalize(); return cfg; }
            }
        }
        catch { /* 配置损坏时退回默认值 */ }
        return new OnmyojiZoneSettings();
    }

    public static void Save(string path, OnmyojiZoneSettings cfg)
    {
        cfg.Normalize();
        string dir = Path.GetDirectoryName(path) ?? "";
        if (dir.Length > 0) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(cfg, JsonOpts));
    }
}
