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

        // ---- 固定宽高比 ----
        Check(WindowPlanner.ParseRatio("16:9") is double r169 && Math.Abs(r169 - 16.0 / 9) < 1e-6, "解析 16:9 比例");
        Check(WindowPlanner.ParseRatio("16：10") is not null && WindowPlanner.ParseRatio("4x3") is not null, "比例支持全角冒号与 x");
        Check(WindowPlanner.ParseRatio("0:9") is null && WindowPlanner.ParseRatio("abc") is null &&
              WindowPlanner.ParseRatio("10:1") is null, "非法/超范围比例返回 null");
        Eq(WindowPlanner.NormalizeRatio(" 16 : 9 "), "16:9", "规范化比例文本");
        Eq(WindowPlanner.NormalizeRatio("bad"), "", "非法比例规范化为空");
        var fit169 = WindowPlanner.FitRatio(new Rectangle(0, 0, 1000, 800), 16.0 / 9);
        Check(fit169.Width == 1000 && fit169.Height == 562 && fit169.X == 0 && fit169.Y == 119, "FitRatio 按宽度贴合且居中");
        var fitSmall = WindowPlanner.FitRatio(new Rectangle(10, 20, 300, 100), 16.0 / 9);
        Check(fitSmall.Height == 100 && fitSmall.Width == 178 && fitSmall.X == 71 && fitSmall.Y == 20, "FitRatio 高度受限时贴合高度并居中");
        Eq(WindowPlanner.FitRatio(new Rectangle(0, 0, 100, 100), 0), new Rectangle(0, 0, 100, 100), "无效比例不改动格子");

        // ---- 默认窗口大小上限：窗口少时不被网格撑满整屏 ----
        var wa1440 = new Rectangle(0, 0, 2560, 1380);
        var cell1 = WindowPlanner.Grid(wa1440, 1, 0, 8, 8)[0];
        var capped1 = WindowPlanner.CapToDefaultWindow(cell1, wa1440);
        Eq(capped1, new Rectangle(640, 310, 1280, 759), "单窗口默认大小上限：宽度 50%、高度 55% 并居中");
        Eq(WindowPlanner.FitRatio(capped1, 16.0 / 9), new Rectangle(640, 329, 1280, 720), "单窗口 16:9 默认 1280×720 居中");
        var cell2 = WindowPlanner.Grid(wa1440, 2, 0, 8, 8);
        var capped2 = WindowPlanner.CapToDefaultWindow(cell2[0], wa1440);
        Eq(WindowPlanner.FitRatio(capped2, 16.0 / 9), new Rectangle(8, 333, 1268, 713), "双窗口 16:9 保持并排铺满宽度");
        Eq(WindowPlanner.CapToDefaultWindow(new Rectangle(0, 0, 600, 300), new Rectangle(0, 0, 1920, 1080)),
           new Rectangle(0, 0, 600, 300), "小于上限的格子保持原样");
        Eq(WindowPlanner.CapToDefaultWindow(new Rectangle(0, 0, 0, 0), wa1440), new Rectangle(0, 0, 0, 0),
           "空格子不做处理");

        // ---- 复位快捷键 ----
        Check(HotkeyParser.TryParse("Ctrl+Alt+R", out uint hm, out uint hk) &&
              hm == (HotkeyParser.MOD_CONTROL | HotkeyParser.MOD_ALT) && hk == 'R', "解析 Ctrl+Alt+R");
        Eq(HotkeyParser.Normalize(" alt + ctrl + r "), "Ctrl+Alt+R", "快捷键规范化顺序");
        Eq(HotkeyParser.Normalize("ctrl+shift+F12"), "Ctrl+Shift+F12", "解析 F12 功能键");
        Check(!HotkeyParser.TryParse("Shift+A", out _, out _), "单 Shift 不能作为全局快捷键");
        Check(!HotkeyParser.TryParse("R", out _, out _), "缺少修饰键非法");
        Check(!HotkeyParser.TryParse("Ctrl+Alt+F13", out _, out _), "不支持 F13");
        Eq(HotkeyParser.Compose(true, true, false, false, 'R'), "Ctrl+Alt+R", "按键组合生成文本");
        Eq(HotkeyParser.Compose(false, false, false, false, 'R'), "", "无修饰键生成空串");

        // ---- 跳过登录动画（clientconfig） ----
        string animRoot = Path.Combine(Path.GetTempPath(), $"v5sharp_anim_test_{Environment.ProcessId}");
        try
        {
            string docs = Path.Combine(animRoot, "Documents");
            Directory.CreateDirectory(docs);
            string animCfg = Path.Combine(docs, "clientconfig");
            string originalJson = "{\"loginMode\":1,\"name\":\"\\u6d4b\\u8bd5\"}";
            byte[] originalBytes = LoginAnimationPatcher.Encode(originalJson, asHex: true);
            File.WriteAllBytes(animCfg, originalBytes);

            var r1 = LoginAnimationPatcher.Apply(animRoot);
            Check(r1.Found && r1.Changed && r1.BackedUp, "跳过登录动画：首次改写并备份");
            var dec = LoginAnimationPatcher.Decode(File.ReadAllBytes(animCfg));
            Check(dec is not null && dec.Value.IsHex && dec.Value.Json.Contains("\"launchVideoState\":true"),
                  "clientconfig 仍为十六进制 JSON 且 launchVideoState=true");
            Check(File.Exists(animCfg + ".v5sharp-orig"), "原配置已备份");

            var r2 = LoginAnimationPatcher.Apply(animRoot);
            Check(r2.AlreadySkipped && !r2.Changed, "已是关闭状态再次应用不重复改");

            var rr = LoginAnimationPatcher.Restore(animRoot);
            Check(rr.Changed && !File.Exists(animCfg + ".v5sharp-orig"), "按备份恢复并删除备份");
            Eq(System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(animCfg)),
               System.Text.Encoding.ASCII.GetString(originalBytes), "恢复后内容与原始一致");

            LoginAnimationPatcher.Apply(animRoot);
            File.Delete(animCfg + ".v5sharp-orig");
            var r3 = LoginAnimationPatcher.Restore(animRoot);
            var dec3 = LoginAnimationPatcher.Decode(File.ReadAllBytes(animCfg));
            Check(r3.Changed && dec3 is not null && dec3.Value.Json.Contains("\"launchVideoState\":false"),
                  "无备份恢复时把 launchVideoState 设回 false");

            using (var hold = new FileStream(animCfg, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var busy = LoginAnimationPatcher.Apply(animRoot);
                Check(busy.Busy && !busy.Changed && busy.Message.Contains("正被游戏使用"), "配置被占用时不改写并给出提示");
            }

            Check(!LoginAnimationPatcher.Apply(Path.Combine(animRoot, "nope")).Found, "找不到 clientconfig 返回未找到");
            File.WriteAllText(animCfg, "not-json");
            var bad = LoginAnimationPatcher.Apply(animRoot);
            Check(bad.Found && !bad.Changed && !bad.Busy, "坏配置不改写不崩溃");
            File.WriteAllText(animCfg, "{\"launchVideoState\":false}");
            var plainRes = LoginAnimationPatcher.Apply(animRoot);
            var decPlain = LoginAnimationPatcher.Decode(File.ReadAllBytes(animCfg));
            Check(plainRes.Changed && decPlain is not null && !decPlain.Value.IsHex &&
                  decPlain.Value.Json.Contains("\"launchVideoState\":true"), "普通 JSON 配置也能改写");
        }
        finally
        {
            try { Directory.Delete(animRoot, true); } catch { /* 忽略 */ }
        }

        // ---- 新窗口选项字段归一化 ----
        var optCfg = new WindowLayoutSettings
        {
            FixedRatio = "16：9", Disguise = true, DisguiseIcon = "  C:\\x.ico ", LockWindowSize = true,
            LockPosition = true, EcoMode = true, RecordLaunchTime = true, HighDpi = true,
            SkipLoginAnimation = true, ResetHotkey = "alt+ctrl+r"
        };
        optCfg.Normalize();
        Check(optCfg.FixedRatio == "16:9" && optCfg.DisguiseIcon == "C:\\x.ico" && optCfg.ResetHotkey == "Ctrl+Alt+R",
              "窗口选项字段归一化");
        var badKey = new WindowLayoutSettings { ResetHotkey = "Shift+X" };
        badKey.Normalize();
        Eq(badKey.ResetHotkey, "Ctrl+Alt+R", "非法快捷键退回默认");
        var emptyKey = new WindowLayoutSettings { ResetHotkey = "" };
        emptyKey.Normalize();
        Eq(emptyKey.ResetHotkey, "", "快捷键留空保持禁用");

        // ---- 阴阳师专区：识别 / 推荐配置 / 游戏数据隔离 ----
        string yysRoot = Path.Combine(Path.GetTempPath(), $"v5sharp_yys_test_{Environment.ProcessId}");
        try
        {
            string game = Path.Combine(yysRoot, "zmb", "yys");
            Directory.CreateDirectory(Path.Combine(game, "bin"));
            Directory.CreateDirectory(Path.Combine(game, "Documents", "userdata", "1001"));
            Directory.CreateDirectory(Path.Combine(game, "res"));
            File.WriteAllText(Path.Combine(game, "Launch.exe"), "fake");
            File.WriteAllText(Path.Combine(game, "bin", "onmyoji.exe"), "fake");
            File.WriteAllText(Path.Combine(game, "Documents", "userdata", "1001", "config"), "role");
            string yysCfg = Path.Combine(game, "Documents", "clientconfig");
            File.WriteAllBytes(yysCfg, LoginAnimationPatcher.Encode("{\"loginMode\":1}", asHex: true));

            Check(OnmyojiZone.IsGameDir(game), "阴阳师游戏目录识别");
            Check(!OnmyojiZone.IsGameDir(yysRoot), "非游戏目录不会误判");
            Eq(OnmyojiZone.FindGameDir(Path.Combine(game, "bin", "onmyoji.exe")), game, "从 bin\\onmyoji.exe 上溯回游戏根目录");
            Eq(OnmyojiZone.FindGameDir(Path.Combine(game, "bin")), game, "从 bin 子目录上溯回游戏根目录");

            var og = OnmyojiZone.Describe(game, "测试");
            Check(og is not null && og.HasLaunch && og.HasClient && og.HasClientConfig && og.LoginVideoSkipped == false,
                  "Describe 读出安装信息与登录动画状态（会播放）");
            LoginAnimationPatcher.Apply(game);
            var og2 = OnmyojiZone.Describe(game, "测试");
            Check(og2 is not null && og2.LoginVideoSkipped == true && og2.HasAnimBackup, "Describe 读到已跳过登录动画与备份标记");
            Check(og!.DetailText.Contains("Launch.exe") && og.LoginStateText.Contains("播放"), "游戏信息状态文案");

            // 推荐配置
            var preset = OnmyojiZone.Build(og2!, new WindowLayoutSettings(),
                                           new AccountEnvSettings(), new OnmyojiOptions());
            Check(preset.ExePath == Path.Combine(game, "Launch.exe") && preset.WorkingDir == game &&
                  preset.HideNames == "onmyoji.exe", "推荐配置填入 Launch.exe / 工作目录 / onmyoji.exe");
            Check(preset.Layout.AutoArrange && preset.Layout.FixedRatio == "16:9" && preset.Layout.HighDpi &&
                  preset.Layout.SkipLoginAnimation && preset.Layout.AutoVolume && preset.Layout.SequentialLaunch &&
                  preset.Layout.TitleTemplate == "阴阳师 {index:00}" && preset.Layout.Gap == 8 && preset.Layout.Margin == 8,
                  "推荐配置写入窗口布局项");
            Check(preset.Layout.Presets.Any(p => p.Name == "阴阳师多开"), "推荐配置附带「阴阳师多开」布局方案");
            Check(preset.Account.Enabled && preset.Account.IsolateGameData && preset.Account.RedirectRoaming &&
                  preset.Account.SeedGameData, "推荐配置开启独立账号数据与游戏数据隔离");
            Check(!preset.Layout.EcoMode && !preset.Layout.RecordLaunchTime, "省资源/记录启动时间默认不勾选");

            // 账号设置由调用方直接传入（「账号与数据」页）时，套用说明里同步体现
            var acctOn = new AccountEnvSettings { Enabled = true, IsolateGameData = true };
            var noItems = new OnmyojiOptions
            {
                SkipLoginAnimation = false, FixedRatio = false, HighDpi = false, AutoArrange = false,
                AutoVolume = false, SequentialLaunch = false, IsolateAccountData = false, TitleTemplate = false
            };
            var builtAcct = OnmyojiZone.Build(og2!, new WindowLayoutSettings(), acctOn, noItems);
            Check(builtAcct.Account.Enabled && builtAcct.Account.IsolateGameData &&
                  builtAcct.Applied.Any(x => x.Contains("独立账号环境")),
                  "传入的账号环境设置原样保留并写入套用说明");
            var builtNoAcct = OnmyojiZone.Build(og2!, new WindowLayoutSettings(), new AccountEnvSettings(), noItems);
            Check(!builtNoAcct.Account.Enabled && !builtNoAcct.Applied.Any(x => x.Contains("独立账号环境")),
                  "未启用账号环境时套用说明不含账号项");

            var baseLayout = new WindowLayoutSettings { Gap = 12, Margin = 6, FixedRatio = "4:3", TitleTemplate = "原样" };
            var none = new OnmyojiOptions
            {
                SkipLoginAnimation = false, FixedRatio = false, HighDpi = false, AutoArrange = false,
                AutoVolume = false, SequentialLaunch = false, IsolateAccountData = false, TitleTemplate = false
            };
            var plainBuilt = OnmyojiZone.Build(og2!, baseLayout, new AccountEnvSettings(), none);
            Check(plainBuilt.Layout.FixedRatio == "4:3" && plainBuilt.Layout.TitleTemplate == "原样" &&
                  plainBuilt.Layout.Gap == 12 && !plainBuilt.Layout.AutoArrange && !plainBuilt.Account.Enabled,
                  "不勾选时不改动原布局/账号设置");
            Eq(baseLayout.Gap, 12, "Build 不修改传入的设置对象");

            string yysJson = Path.Combine(yysRoot, "onmyoji.json");
            OnmyojiStore.Save(yysJson, new OnmyojiZoneSettings { GameDir = "  " + game + "  " });
            Eq(OnmyojiStore.Load(yysJson).GameDir, game, "阴阳师专区设置 JSON 往返");
            Eq(OnmyojiStore.Load(yysJson + ".missing").GameDir, "", "缺配置时专区设置默认为空");

            // 游戏数据隔离
            string acctRoot2 = Path.Combine(yysRoot, "accounts");
            var gcfg = new AccountEnvSettings { Enabled = true, RootDir = acctRoot2, IsolateGameData = true, SeedGameData = true };
            var genv = AccountEnvironment.Prepare(gcfg, 1, 77, workDir: game);
            Eq(genv.GameData, Path.Combine(acctRoot2, "account-01", "GameData"), "游戏数据目录指向 account-01\\GameData");
            Eq(genv.Vars.GetValueOrDefault("V5Acct", ""), "1", "仅游戏数据隔离也下发 V5Acct=1");
            string extra = genv.Vars.GetValueOrDefault("V5AcctExtra", "");
            Check(extra.Contains(Path.Combine(game, "Documents", "clientconfig") + "=>GameData\\clientconfig") &&
                  extra.Contains(Path.Combine(game, "Documents", "userdata") + "=>GameData\\userdata"),
                  "V5AcctExtra 列出游戏配置到 GameData 的映射");
            Check(File.Exists(Path.Combine(genv.GameData, "clientconfig")) &&
                  File.Exists(Path.Combine(genv.GameData, "userdata", "1001", "config")),
                  "首次创建继承现有游戏配置（含 userdata）");
            Check(genv.Notes.Any(n => n.Contains("游戏数据")), "游戏数据继承写入说明");

            File.WriteAllText(Path.Combine(genv.GameData, "clientconfig"), "slot1");
            var genv2 = AccountEnvironment.Prepare(gcfg, 1, 78, workDir: game);
            Eq(File.ReadAllText(Path.Combine(genv2.GameData, "clientconfig")), "slot1", "再次准备不覆盖已有游戏配置");
            var genvSlot2 = AccountEnvironment.Prepare(gcfg, 2, 79, workDir: game);
            Check(File.Exists(Path.Combine(genvSlot2.GameData, "clientconfig")) && genvSlot2.GameData != genv.GameData,
                  "第二个账号独立继承游戏配置");

            var missingGame = AccountEnvironment.Prepare(
                new AccountEnvSettings { Enabled = true, RootDir = acctRoot2, IsolateGameData = true },
                9, 1, workDir: yysRoot);
            Check(missingGame.GameData == "" && missingGame.Notes.Any(n => n.Contains("未找到")),
                  "工作目录没有 Documents 时跳过游戏数据隔离并说明");

            // 登录动画与账号槽位联动
            string slotCfg = Path.Combine(genv.GameData, "clientconfig");
            File.WriteAllBytes(slotCfg, LoginAnimationPatcher.Encode("{\"loginMode\":1}", asHex: true));
            LoginAnimationPatcher.Restore(game, gcfg);
            var restApply = LoginAnimationPatcher.Apply(game, gcfg);
            Check(restApply.Changed && restApply.Message.Contains("账号槽位配置"), "账号感知的跳过登录动画同步处理槽位配置");
            Check(LoginAnimationPatcher.ReadSkippedAt(slotCfg) == true && LoginAnimationPatcher.ReadSkipped(game) == true,
                  "主配置与槽位配置都变为已跳过");
            var restRestore = LoginAnimationPatcher.Restore(game, gcfg);
            Check(restRestore.Changed && LoginAnimationPatcher.ReadSkippedAt(slotCfg) != true, "账号感知的恢复同步还原槽位配置");
        }
        finally
        {
            try { Directory.Delete(yysRoot, true); } catch { /* 忽略 */ }
        }

        Console.WriteLine($"--- 自检完成：PASS {_pass} / FAIL {_fail} ---");
        return _fail == 0 ? 0 : 1;
    }
}
