using System.Drawing;
using V5Sharp.Core;

namespace V5Sharp.Cli;

/// <summary>纯逻辑自检：网格计算 / 标题模板 / 配置归一化 / 音量策略 / 方案持久化</summary>
internal static class SelfTest
{
    private static int _pass, _fail;

    private static void Check(bool ok, string name, string? detail = null)
    {
        if (ok) { _pass++; Console.WriteLine($"PASS  {name}"); }
        else { _fail++; Console.WriteLine($"FAIL  {name}{(detail is null ? "" : "  → " + detail)}"); }
    }

    private static void Eq<T>(T actual, T expected, string name)
        => Check(EqualityComparer<T>.Default.Equals(actual, expected), name, $"期望 {expected}，实际 {actual}");

    public static int Run()
    {
        _pass = _fail = 0;

        // ---- 列数 ----
        Eq(WindowPlanner.AutoColumns(1), 1, "1 个窗口自动 1 列");
        Eq(WindowPlanner.AutoColumns(2), 2, "2 个窗口自动 2 列");
        Eq(WindowPlanner.AutoColumns(3), 2, "3 个窗口自动 2 列");
        Eq(WindowPlanner.AutoColumns(4), 2, "4 个窗口自动 2 列");
        Eq(WindowPlanner.AutoColumns(5), 3, "5 个窗口自动 3 列");
        Eq(WindowPlanner.AutoColumns(10), 4, "10 个窗口自动 4 列");
        Eq(WindowPlanner.ResolveColumns(3, 5), 3, "指定列数超过窗口数时按窗口数算");
        Eq(WindowPlanner.ResolveColumns(4, 2), 2, "手动指定列数生效");

        // ---- 网格 ----
        var g4 = WindowPlanner.Grid(new Rectangle(0, 0, 1920, 1080), 4, 2, 0, 0);
        Eq(g4.Length, 4, "4 窗口网格数量");
        Eq(g4[0], new Rectangle(0, 0, 960, 540), "4 窗口第 1 格");
        Eq(g4[1], new Rectangle(960, 0, 960, 540), "4 窗口第 2 格");
        Eq(g4[2], new Rectangle(0, 540, 960, 540), "4 窗口第 3 格");
        Eq(g4[3], new Rectangle(960, 540, 960, 540), "4 窗口第 4 格");
        Check(g4[0].Right == g4[1].Left && g4[0].Bottom == g4[2].Top, "无间距时相邻窗口无缝衔接");

        var g2 = WindowPlanner.Grid(new Rectangle(0, 0, 1920, 1080), 2, 2, 10, 10);
        Eq(g2[0], new Rectangle(10, 10, 945, 1060), "带间距与留白第 1 格");
        Eq(g2[1], new Rectangle(965, 10, 945, 1060), "带间距与留白第 2 格");
        Check(g2[1].Right == 1910 && g2[0].Bottom == 1070, "右边距/底边距对齐工作区");

        var g3 = WindowPlanner.Grid(new Rectangle(100, 50, 1920, 1080), 3, 0, 0, 0);
        Eq(g3[2], new Rectangle(100, 590, 960, 540), "3 窗口末行左对齐");
        Eq(g3[0].X, 100, "工作区原点偏移被保留");

        var gTiny = WindowPlanner.Grid(new Rectangle(0, 0, 100, 80), 6, 4, 500, 499);
        Check(gTiny.All(r => r.Width >= 1 && r.Height >= 1), "极端间距/留白下矩形仍为正尺寸");
        var gSingle = WindowPlanner.Grid(new Rectangle(5, 6, 1000, 700), 1, 0, 20, 10);
        Eq(gSingle[0], new Rectangle(15, 16, 980, 680), "单窗口铺满留白内区域");

        // ---- 标题模板 ----
        Eq(WindowPlanner.FormatTitle("{name} {index:00}", "阴阳师", 3), "阴阳师 03", "标题模板：名称+补零序号");
        Eq(WindowPlanner.FormatTitle("窗口 {index}", "App", 7), "窗口 7", "标题模板：不补零序号");
        Eq(WindowPlanner.FormatTitle("{NAME}-{INDEX:000}", "Demo", 12), "Demo-012", "标题模板：占位符大小写不敏感");
        Eq(WindowPlanner.FormatTitle("", "Demo", 1), "", "空模板返回空串（不改标题）");
        Eq(WindowPlanner.FormatTitle("  ", "Demo", 1), "", "空白模板返回空串");

        // ---- 配置归一化 ----
        var cfg = new WindowLayoutSettings { Columns = 99, Gap = -5, Margin = 1000, Opacity = 5, Volume = 130, BackgroundVolume = -1, TitleTemplate = "  t  " };
        cfg.Normalize();
        Eq(cfg.Columns, 8, "Columns 夹到 8");
        Eq(cfg.Gap, 0, "Gap 夹到 0");
        Eq(cfg.Margin, 400, "Margin 夹到 400");
        Eq(cfg.Opacity, 20, "Opacity 夹到 20");
        Eq(cfg.Volume, 100, "Volume 夹到 100");
        Eq(cfg.BackgroundVolume, 0, "BackgroundVolume 夹到 0");
        Eq(cfg.TitleTemplate, "t", "模板去空白");

        // ---- 音量策略 ----
        var auto = new WindowLayoutSettings { Volume = 40, BackgroundVolume = 5, AutoVolume = true };
        Check(Math.Abs(AudioPolicy.EffectiveLevel(true, auto) - 0.40f) < 1e-4, "自动音量：焦点窗口保持原音量");
        Check(Math.Abs(AudioPolicy.EffectiveLevel(false, auto) - 0.02f) < 1e-4, "自动音量：失焦窗口降到 5% 背景");

        var one = new WindowLayoutSettings { Volume = 40, BackgroundVolume = 50, AutoVolume = true, KeepOneSound = true };
        Check(Math.Abs(AudioPolicy.EffectiveLevel(true, one) - 0.40f) < 1e-4, "只留一个声音：焦点窗口有声");
        Check(AudioPolicy.EffectiveLevel(false, one) == 0f, "只留一个声音：其余静音（优先于自动音量）");

        var plain = new WindowLayoutSettings { Volume = 70 };
        Check(Math.Abs(AudioPolicy.EffectiveLevel(false, plain) - 0.70f) < 1e-4, "普通模式：所有窗口统一音量");
        Check(!AudioPolicy.IsActive(new WindowLayoutSettings()), "默认 100% 且无策略时不干预音量");
        Check(AudioPolicy.IsActive(plain), "统一音量非 100% 时策略生效");

        // ---- 方案持久化 ----
        string tmp = Path.Combine(Path.GetTempPath(), $"v5sharp_layout_test_{Environment.ProcessId}.json");
        try
        {
            var src = new WindowLayoutSettings
            {
                AutoArrange = true, Columns = 3, Gap = 12, Margin = 6, MonitorIndex = 1,
                TitleTemplate = "{name} {index:00}", Opacity = 85, Volume = 60,
                BackgroundVolume = 10, AutoVolume = true, KeepOneSound = false, SequentialLaunch = true
            };
            src.Presets = WindowLayoutSettings.DefaultPresets();
            src.Presets.Add(new LayoutPreset { Name = "我的方案", Columns = 4, Gap = 4, Margin = 4, Opacity = 90, KeepOneSound = true });
            LayoutStore.Save(tmp, src);

            var back = LayoutStore.Load(tmp);
            Check(back.AutoArrange && back.Columns == 3 && back.Gap == 12 && back.Margin == 6 && back.MonitorIndex == 1,
                  "布局参数往返一致");
            Check(back.TitleTemplate == "{name} {index:00}" && back.Opacity == 85 && back.Volume == 60 &&
                  back.BackgroundVolume == 10 && back.AutoVolume && !back.KeepOneSound && back.SequentialLaunch,
                  "外观与音量策略往返一致");
            Check(back.Presets.Count == 4 && back.Presets[3].Name == "我的方案" && back.Presets[3].Columns == 4 &&
                  back.Presets[3].KeepOneSound,
                  "方案列表往返一致");

            // 方案套用
            back.Presets[1].ApplyTo(back);
            Check(back.Columns == 2 && back.TitleTemplate == "", "方案套用覆盖布局字段");

            // 缺文件与坏文件退回默认
            string missing = tmp + ".missing";
            var def = LayoutStore.Load(missing);
            Check(def.Presets.Count == 3 && def.Columns == 0 && def.Opacity == 100, "缺配置时得到默认值与默认方案");
            File.WriteAllText(tmp, "{ not json");
            var bad = LayoutStore.Load(tmp);
            Check(bad.Presets.Count == 3, "坏配置不抛异常并退回默认");
        }
        finally
        {
            try { File.Delete(tmp); } catch { /* 忽略 */ }
            try { File.Delete(tmp + ".missing"); } catch { /* 忽略 */ }
        }

        // ---- 账号独立环境 ----
        string acctRoot = Path.Combine(Path.GetTempPath(), $"v5sharp_acct_test_{Environment.ProcessId}");
        string fakeRoaming = Path.Combine(acctRoot, "_realRoaming");
        string fakeLocal = Path.Combine(acctRoot, "_realLocal");
        string fakeProfile = Path.Combine(acctRoot, "_realProfile");
        string fakeDocs = Path.Combine(fakeProfile, "Documents");
        try
        {
            Directory.CreateDirectory(Path.Combine(fakeRoaming, "DemoApp", "sub"));
            File.WriteAllText(Path.Combine(fakeRoaming, "DemoApp", "cfg.txt"), "hello");
            File.WriteAllText(Path.Combine(fakeRoaming, "DemoApp", "sub", "deep.txt"), "deep");
            Directory.CreateDirectory(Path.Combine(fakeLocal, "DemoApp"));
            File.WriteAllText(Path.Combine(fakeLocal, "DemoApp", "cache.bin"), "cache");
            Directory.CreateDirectory(fakeDocs);
            Directory.CreateDirectory(fakeProfile);

            string root = Path.Combine(acctRoot, "accounts");
            var acct = new AccountEnvSettings
            {
                Enabled = true, RootDir = root, SeedOnCreate = true,
                SeedRoaming = "DemoApp", SeedLocal = "DemoApp;Missing",
                ExtraEnv = "TEST_ACCOUNT_TAG={slot00}-{roaming}|{root};BADLINE;OTHER={slot}"
            };
            var env = AccountEnvironment.Prepare(acct, 2, 123456, fakeRoaming, fakeLocal, fakeProfile, fakeDocs);

            Eq(env.Slot, 2, "账号槽位号");
            Eq(Path.GetFileName(env.SlotDir), "account-02", "槽位目录名 account-02");
            Eq(env.Vars["APPDATA"], env.Roaming, "APPDATA 指向账号 Roaming");
            Eq(env.Vars["LOCALAPPDATA"], env.Local, "LOCALAPPDATA 指向账号 Local");
            Eq(env.Vars["TEMP"], env.Temp, "TEMP 指向账号 Temp");
            Eq(env.Vars["TMP"], env.Temp, "TMP 指向账号 Temp");
            Eq(env.Vars["V5Acct"], "1", "V5Acct 开关下发");
            Eq(env.Vars["V5AcctRoot"], env.SlotDir, "V5AcctRoot = 槽位目录");
            Eq(env.Vars["V5AcctMask"], "7", "默认重定向掩码 Roaming|Local|LocalLow = 7");
            Eq(env.Vars["V5AcctRealRoaming"], fakeRoaming, "真实 Roaming 前缀传给注入模块");
            Eq(env.Vars["V5AcctRealLocal"], fakeLocal, "真实 Local 前缀传给注入模块");
            Eq(env.Vars["V5AcctRealDocs"], fakeDocs, "真实文档前缀传给注入模块");
            Check(!env.Vars.ContainsKey("USERPROFILE"), "默认不改 USERPROFILE 环境变量");
            Check(File.Exists(Path.Combine(env.Roaming, "DemoApp", "cfg.txt")) &&
                  File.Exists(Path.Combine(env.Roaming, "DemoApp", "sub", "deep.txt")),
                  "首次创建继承 Roaming 子目录（含子目录）");
            Check(File.Exists(Path.Combine(env.Local, "DemoApp", "cache.bin")), "首次创建继承 Local 子目录");
            Check(env.Notes.Any(n => n.Contains("未找到 Missing")), "缺失的继承目录记录说明");
            Eq(env.Vars["TEST_ACCOUNT_TAG"], $"02-{env.Roaming}|{env.SlotDir}", "额外环境变量占位符展开");
            Eq(env.Vars["OTHER"], "2", "额外环境变量 {slot} 展开");
            Check(!env.Vars.ContainsKey("BADLINE"), "无等号的额外环境变量被忽略");

            File.WriteAllText(Path.Combine(fakeRoaming, "DemoApp", "cfg.txt"), "changed");
            File.WriteAllText(Path.Combine(fakeRoaming, "DemoApp", "new.txt"), "new");
            var env2 = AccountEnvironment.Prepare(acct, 2, 123456, fakeRoaming, fakeLocal, fakeProfile, fakeDocs);
            Eq(File.ReadAllText(Path.Combine(env2.Roaming, "DemoApp", "cfg.txt")), "hello", "再次准备不覆盖已有账号数据");
            Check(!File.Exists(Path.Combine(env2.Roaming, "DemoApp", "new.txt")), "已初始化账号不再做种子复制");
            Eq(env2.Vars["V5AcctMask"], "7", "再次准备掩码一致");

            var acct2 = new AccountEnvSettings { Enabled = true, RootDir = root, RedirectDocuments = true, RedirectUserProfile = true };
            var envDocs = AccountEnvironment.Prepare(acct2, 3, 1, fakeRoaming, fakeLocal, fakeProfile, fakeDocs);
            Eq(envDocs.Vars["V5AcctMask"], "31", "文档+用户目录掩码 = 31");
            Eq(envDocs.Vars["USERPROFILE"], envDocs.Profile, "开启后 USERPROFILE 指向账号 Profile");
            Check(Directory.Exists(envDocs.Documents) && Directory.Exists(envDocs.Profile), "文档/Profile 目录已创建");

            var slots = AccountEnvironment.ListSlots(root);
            Check(slots.Count == 2 && slots[0].Slot == 2 && slots[1].Slot == 3, "列出现有账号槽位");
            bool del = AccountEnvironment.DeleteSlot(root, 3, out _);
            Check(del && !Directory.Exists(Path.Combine(root, "account-03")), "删除账号槽位目录");
            Check(!AccountEnvironment.DeleteSlot(root, 0, out _), "非法槽位号不会误删");

            string cfgPath = Path.Combine(acctRoot, "account.json");
            var storeCfg = new AccountEnvSettings
            {
                Enabled = true, RootDir = root, RedirectDocuments = true, SeedOnCreate = true,
                SeedRoaming = "Netease;Demo", SeedLocal = "Netease",
                ExtraEnv = "CUSTOM_MPAY_DATA_PATH={roaming}\\Netease\\Mpay"
            };
            AccountStore.Save(cfgPath, storeCfg);
            var back = AccountStore.Load(cfgPath);
            Check(back.Enabled && back.RootDir == root && back.SeedOnCreate && back.SeedRoaming == "Netease;Demo" &&
                  back.ExtraEnv.StartsWith("CUSTOM_MPAY_DATA_PATH=") && back.RedirectDocuments && back.RedirectTemp &&
                  !back.RedirectUserProfile,
                  "账号环境配置 JSON 往返一致");
            var missingAcct = AccountStore.Load(cfgPath + ".missing");
            Check(!missingAcct.Enabled && missingAcct.RedirectRoaming && missingAcct.RedirectLocal && missingAcct.RedirectTemp,
                  "缺配置时账号环境默认关闭且默认隔离项正确");
        }
        finally
        {
            try { Directory.Delete(acctRoot, true); } catch { /* 忽略 */ }
        }

        Console.WriteLine($"--- 自检完成：PASS {_pass} / FAIL {_fail} ---");
        return _fail == 0 ? 0 : 1;
    }
}
