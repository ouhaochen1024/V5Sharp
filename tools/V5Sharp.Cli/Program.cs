using System.Drawing;
using System.Globalization;
using V5Sharp.Cli;
using V5Sharp.Core;

/*
 * V5Sharp.Cli - 命令行入口（便于脚本化 / 自测）
 *   V5Sharp.Cli launch   --exe <path> [--args "..."] [--count N] [--no-log] [--wait SEC]
 *   V5Sharp.Cli kill     --pid <pid>[,<pid>...]
 *   V5Sharp.Cli windows  --pid <pid>[,<pid>...]
 *   V5Sharp.Cli arrange  --pid <pid>[,<pid>...] [--cols N] [--gap N] [--margin N] [--monitor N] [--title 模板] [--opacity N] [--wait MS]
 *   V5Sharp.Cli layout   --count N [--cols N] [--gap N] [--margin N] [--monitor N] [--workarea x,y,w,h]
 *   V5Sharp.Cli volume   --pid <pid> [--level 0..1] [--list]
 *   V5Sharp.Cli selftest
 */

try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { /* 忽略 */ }

if (args.Length == 0)
{
    Console.WriteLine(@"用法:
  V5Sharp.Cli launch   --exe <程序路径> [--args ""参数""] [--workdir 目录] [--protect 进程名] [--strong] [--global-hide] [--reg 关键字] [--count N] [--sequential] [--gap 毫秒] [--no-log] [--wait 秒]
  V5Sharp.Cli kill     --pid <pid>[,pid...]
  V5Sharp.Cli windows  --pid <pid>[,pid...]
  V5Sharp.Cli arrange  --pid <pid>[,pid...] [--cols N] [--gap N] [--margin N] [--monitor N] [--title 模板] [--opacity N] [--wait 毫秒]
  V5Sharp.Cli layout   --count N [--cols N] [--gap N] [--margin N] [--monitor N] [--workarea x,y,w,h]
  V5Sharp.Cli volume   --pid <pid> [--level 0..1] [--list]
  V5Sharp.Cli focus    --pid <pid>
  V5Sharp.Cli env      [--root 账号根目录] [--slot N [--docs] [--profile] [--extra-env ""K=V;...""]]
  V5Sharp.Cli login-anim --workdir 游戏目录 [--restore]   跳过登录动画：改写/恢复 clientconfig 的 launchVideoState
  V5Sharp.Cli yys      [--dir 游戏目录/Launch.exe]   识别阴阳师游戏目录并查看 clientconfig 登录动画状态
  V5Sharp.Cli move     --pid <pid> --x <x> --y <y> --w <宽> --h <高>   移动窗口可见外框（诊断）
  V5Sharp.Cli selftest");

    Console.WriteLine(@"  账号独立环境（launch 附加参数）: --account [--account-root 目录] [--account-docs] [--account-profile] [--account-no-temp] [--account-game-data] [--account-seed-roaming 子目录;..] [--account-seed-local 子目录;..] [--account-env ""K=V;K2=V2""]");
    Console.WriteLine(@"  窗口选项（launch/arrange 附加参数）: --high-dpi  --skip-login-animation  --record-start-time  --ratio 16:9  --disguise [--icon 路径]");
    return 1;
}

string cmd = args[0].ToLowerInvariant();
var opt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
for (int i = 1; i < args.Length; i++)
{
    if (!args[i].StartsWith("--")) continue;
    string token = args[i][2..];
    string key = token;
    string? inlineVal = null;
    int eq = token.IndexOf('=');
    if (eq > 0) { key = token[..eq]; inlineVal = token[(eq + 1)..]; }

    if (inlineVal is not null) { opt[key] = inlineVal; continue; }

    // --args / --title 的值本身可能以 -- 开头（例如 --args "--windowed --sound"），必须整段吃掉
    bool alwaysValue = key.Equals("args", StringComparison.OrdinalIgnoreCase) ||
                       key.Equals("title", StringComparison.OrdinalIgnoreCase);
    string val = (i + 1 < args.Length && (alwaysValue || !args[i + 1].StartsWith("--"))) ? args[++i] : "1";
    opt[key] = val;
}

int IntOpt(string key, int fallback) =>
    int.TryParse(opt.GetValueOrDefault(key, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

int[] PidList(string key) =>
    opt.GetValueOrDefault(key, "")
       .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
       .Select(s => int.TryParse(s, out int v) ? v : 0)
       .Where(v => v > 0)
       .ToArray();

switch (cmd)
{
    case "launch":
        {
            string exe = opt.GetValueOrDefault("exe", "");
            if (!File.Exists(exe)) { Console.Error.WriteLine("找不到 exe: " + exe); return 2; }

            AccountEnvSettings? acct = null;
            if (opt.ContainsKey("account") || opt.ContainsKey("account-root"))
            {
                acct = new AccountEnvSettings
                {
                    Enabled = true,
                    RootDir = opt.GetValueOrDefault("account-root", ""),
                    RedirectRoaming = !opt.ContainsKey("account-no-roaming"),
                    RedirectLocal = !opt.ContainsKey("account-no-local"),
                    RedirectLocalLow = !opt.ContainsKey("account-no-locallow"),
                    RedirectDocuments = opt.ContainsKey("account-docs"),
                    RedirectUserProfile = opt.ContainsKey("account-profile"),
                    RedirectTemp = !opt.ContainsKey("account-no-temp"),
                    SeedRoaming = opt.GetValueOrDefault("account-seed-roaming", ""),
                    SeedLocal = opt.GetValueOrDefault("account-seed-local", ""),
                    ExtraEnv = opt.GetValueOrDefault("account-env", ""),
                    IsolateGameData = opt.ContainsKey("account-game-data"),
                    SeedGameData = true
                };
                acct.SeedOnCreate = acct.SeedRoaming.Length > 0 || acct.SeedLocal.Length > 0;
            }

            var lo = new LaunchOptions
            {
                ExePath = exe,
                Arguments = opt.GetValueOrDefault("args", ""),
                WorkingDirectory = opt.TryGetValue("workdir", out string? wd) ? wd : null,
                HideProcessNames = opt.GetValueOrDefault("protect", opt.GetValueOrDefault("hide", "")),
                StrongMode = opt.ContainsKey("strong"),
                StrongSuffixes = opt.GetValueOrDefault("strong-sfx", ""),
                GlobalHide = opt.ContainsKey("global-hide"),
                RegFilter = opt.GetValueOrDefault("reg", ""),
                WriteHookLog = !opt.ContainsKey("no-log"),
                SequentialLaunch = opt.ContainsKey("sequential"),
                LaunchGapMs = IntOpt("gap", 600),
                AccountEnv = acct,
                HighDpiCompat = opt.ContainsKey("high-dpi"),
                RecordLaunchTime = opt.ContainsKey("record-start-time")
            };
            int count = IntOpt("count", 2);

            if (opt.ContainsKey("skip-login-animation"))
            {
                string animDir = lo.WorkingDirectory ?? Path.GetDirectoryName(lo.ExePath) ?? "";
                Console.WriteLine("跳过登录动画：" + LoginAnimationPatcher.Apply(animDir, acct).Message);
            }

            using var mgr = new InstanceManager();
            var started = mgr.LaunchMany(lo, count, Console.WriteLine);
            Console.WriteLine($"--- 成功启动 {started.Count} 个实例 ---");
            foreach (var i in started)
            {
                bool is32 = Injector.IsTarget32Bit(i.Pid);
                Console.WriteLine($"PID={i.Pid,-6} 组号={i.GroupId,-8} 序号={i.Ordinal,-3} 位宽={(is32 ? "x86" : "x64"),-4} 日志={i.HookLogPath}" +
                                  (i.AccountDir is null ? "" : $" 账号目录={i.AccountDir}"));
            }

            if (int.TryParse(opt.GetValueOrDefault("wait", "0"), out int wait) && wait > 0)
            {
                Thread.Sleep(wait * 1000);
                Console.WriteLine($"等待 {wait}s 后状态: 运行中 {mgr.RunningCount}/{started.Count}");
            }
            return started.Count == count ? 0 : 3;
        }

    case "kill":
        {
            int n = 0;
            foreach (int pid in PidList("pid"))
            {
                try
                {
                    using var p = System.Diagnostics.Process.GetProcessById(pid);
                    p.Kill();
                    n++;
                }
                catch (Exception ex) { Console.Error.WriteLine($"{pid}: {ex.Message}"); }
            }
            Console.WriteLine($"已结束 {n} 个进程");
            return 0;
        }

    case "modules":
        {
            // 诊断用：打印目标进程的 32/64 位模块列表
            int pid = IntOpt("pid", 0);
            int filter = IntOpt("filter", 1);
            int n = ProcModules.Dump(pid, filter);
            return n > 0 ? 0 : 4;
        }

    case "windows":
        {
            int[] pids = PidList("pid");
            if (pids.Length == 0) { Console.Error.WriteLine("请用 --pid 指定进程"); return 2; }
            bool all = opt.ContainsKey("all");
            if (all)
            {
                int nAll = 0;
                foreach (int pid in pids)
                {
                    foreach (IntPtr h in WindowManager.GetAllWindows(pid))
                    {
                        var wi = WindowManager.GetInfo(h);
                        if (wi is null) continue;
                        nAll++;
                        Console.WriteLine(
                            $"PID={wi.Pid} HWND=0x{wi.Handle.ToInt64():X} 标题=\"{wi.Title}\" " +
                            $"可见=({wi.VisibleBounds.X},{wi.VisibleBounds.Y},{wi.VisibleBounds.Width}x{wi.VisibleBounds.Height}) " +
                            $"窗口框=({wi.WindowRect.X},{wi.WindowRect.Y},{wi.WindowRect.Width}x{wi.WindowRect.Height}) " +
                            $"分层={wi.Layered} 未响应={wi.Hung} 最小化={wi.Minimized} 最大化={wi.Maximized}");
                    }
                }
                return nAll > 0 ? 0 : 4;
            }
            int found = 0;
            foreach (int pid in pids)
            {
                IntPtr hwnd = WindowManager.FindMainWindow(pid);
                if (hwnd == IntPtr.Zero)
                {
                    Console.WriteLine($"PID={pid} 没有找到主窗口");
                    continue;
                }
                var info = WindowManager.GetInfo(hwnd);
                if (info is null) { Console.WriteLine($"PID={pid} 窗口已失效"); continue; }
                found++;
                string alpha = info.Alpha >= 0 ? $" alpha={info.Alpha}" : "";
                string prio = "";
                try
                {
                    using var pr = System.Diagnostics.Process.GetProcessById(pid);
                    prio = $" 优先级={pr.PriorityClass}";
                }
                catch { /* 忽略 */ }
                Console.WriteLine(
                    $"PID={info.Pid} HWND=0x{info.Handle.ToInt64():X} 标题=\"{info.Title}\" " +
                    $"可见=({info.VisibleBounds.X},{info.VisibleBounds.Y},{info.VisibleBounds.Width}x{info.VisibleBounds.Height}) " +
                    $"窗口框=({info.WindowRect.X},{info.WindowRect.Y},{info.WindowRect.Width}x{info.WindowRect.Height}) " +
                    $"分层={info.Layered}{alpha} 未响应={info.Hung} 最小化={info.Minimized} 最大化={info.Maximized} " +
                    $"图标小=0x{info.IconSmall.ToInt64():X} 图标大=0x{info.IconBig.ToInt64():X}{prio}");
            }
            return found > 0 ? 0 : 4;
        }

    case "arrange":
        {
            int[] pids = PidList("pid");
            if (pids.Length == 0) { Console.Error.WriteLine("请用 --pid 指定至少一个进程"); return 2; }

            var targets = new List<LayoutTarget>();
            for (int i = 0; i < pids.Length; i++)
            {
                string stem = "";
                try
                {
                    using var p = System.Diagnostics.Process.GetProcessById(pids[i]);
                    stem = p.ProcessName;
                }
                catch { /* 进程可能已退出，交给布局引擎报跳过 */ }
                targets.Add(new LayoutTarget { Ordinal = i + 1, Pid = pids[i], ExeStem = stem });
            }

            var s = new WindowLayoutSettings
            {
                Columns = IntOpt("cols", 0),
                Gap = IntOpt("gap", 0),
                Margin = IntOpt("margin", 0),
                MonitorIndex = IntOpt("monitor", 0),
                TitleTemplate = opt.GetValueOrDefault("title", ""),
                Opacity = IntOpt("opacity", 100),
                FixedRatio = opt.GetValueOrDefault("ratio", ""),
                Disguise = opt.ContainsKey("disguise"),
                DisguiseIcon = opt.GetValueOrDefault("icon", "")
            };

            var report = WindowArranger.Arrange(targets, s, IntOpt("wait", 0), Console.WriteLine);
            foreach (string note in report.Notes) Console.WriteLine("· " + note);
            Console.WriteLine($"--- 已排列 {report.Arranged} 个窗口，跳过 {report.SkippedOrdinals.Count} 个 ---");
            return report.Arranged > 0 ? 0 : 3;
        }

    case "layout":
        {
            int count = Math.Max(1, IntOpt("count", 2));
            int cols = IntOpt("cols", 0);
            int gap = IntOpt("gap", 0);
            int margin = IntOpt("margin", 0);

            Rectangle area;
            string wa = opt.GetValueOrDefault("workarea", "");
            if (wa.Length > 0)
            {
                var parts = wa.Split(',');
                if (parts.Length == 4 &&
                    int.TryParse(parts[0], out int ax) && int.TryParse(parts[1], out int ay) &&
                    int.TryParse(parts[2], out int aw) && int.TryParse(parts[3], out int ah))
                    area = new Rectangle(ax, ay, aw, ah);
                else { Console.Error.WriteLine("--workarea 格式应为 x,y,w,h"); return 2; }
            }
            else
            {
                var mon = WindowManager.GetMonitor(IntOpt("monitor", 0));
                area = mon.WorkArea;
                Console.WriteLine($"显示器: {mon.Describe()}  工作区 ({area.X},{area.Y},{area.Width}x{area.Height})");
            }

            int resolved = WindowPlanner.ResolveColumns(count, cols);
            Console.WriteLine($"窗口数 {count} · 列数 {cols}（实际 {resolved}）· 间距 {gap} · 留白 {margin}");
            var rects = WindowPlanner.Grid(area, count, cols, gap, margin);
            for (int i = 0; i < rects.Length; i++)
                Console.WriteLine($"{i + 1,2}: ({rects[i].X},{rects[i].Y}) {rects[i].Width}x{rects[i].Height}");
            return 0;
        }

    case "volume":
        {
            int pid = IntOpt("pid", 0);
            if (opt.ContainsKey("list"))
            {
                foreach (var s in AudioMixer.ListSessions())
                    Console.WriteLine($"PID={s.Pid,-6} 音量={s.Volume * 100:0.#}% 静音={s.Muted}");
            }
            if (pid <= 0) { Console.Error.WriteLine("请用 --pid 指定进程"); return 2; }

            if (opt.TryGetValue("level", out string? lv) &&
                float.TryParse(lv, NumberStyles.Float, CultureInfo.InvariantCulture, out float level))
            {
                int n = AudioMixer.SetProcessVolume(pid, level);
                Console.WriteLine($"PID={pid} 写入 {n} 个音频会话 → {level * 100:0.#}%");
                if (n == 0) return 4;
            }

            if (AudioMixer.TryGetProcessVolume(pid, out float cur))
            {
                Console.WriteLine($"PID={pid} 当前音量 {cur * 100:0.#}%");
                return 0;
            }
            Console.WriteLine($"PID={pid} 暂无音频会话（进程还没出声，或没有可用的播放设备）");
            return 4;
        }

    case "focus":
        {
            int pid = IntOpt("pid", 0);
            IntPtr hwnd = WindowManager.FindMainWindow(pid);
            if (hwnd == IntPtr.Zero) { Console.Error.WriteLine($"PID={pid} 没有找到主窗口"); return 4; }
            bool ok = WindowManager.Activate(hwnd);
            Console.WriteLine(ok ? $"已激活 PID={pid} 的主窗口" : $"未能激活 PID={pid} 的主窗口");
            return ok ? 0 : 5;
        }

    case "env":
        {
            string root = opt.GetValueOrDefault("root", "");
            if (opt.ContainsKey("slot"))
            {
                int slot = Math.Max(1, IntOpt("slot", 1));
                var cfg = new AccountEnvSettings
                {
                    Enabled = true,
                    RootDir = root,
                    RedirectDocuments = opt.ContainsKey("docs"),
                    RedirectUserProfile = opt.ContainsKey("profile"),
                    ExtraEnv = opt.GetValueOrDefault("extra-env", ""),
                    IsolateGameData = opt.ContainsKey("game-data")
                };
                var env = AccountEnvironment.Prepare(cfg, slot, 0, workDir: opt.GetValueOrDefault("workdir", ""));
                Console.WriteLine($"账号 {slot:00} 目录: {env.SlotDir}");
                Console.WriteLine($"  Roaming={env.Roaming}");
                Console.WriteLine($"  Local={env.Local}");
                Console.WriteLine($"  LocalLow={env.LocalLow}");
                Console.WriteLine($"  Temp={env.Temp}");
                Console.WriteLine($"  重定向掩码={env.HookMask}");
                foreach (var kv in env.Vars.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                    Console.WriteLine($"  {kv.Key}={kv.Value}");
                foreach (string note in env.Notes) Console.WriteLine("  · " + note);
                return 0;
            }

            string listRoot = root.Length > 0 ? Path.GetFullPath(root) : AccountEnvironment.DefaultRoot;
            var slots = AccountEnvironment.ListSlots(listRoot);
            Console.WriteLine($"账号根目录: {listRoot}（{slots.Count} 个账号）");
            foreach (var s in slots)
                Console.WriteLine($"  账号 {s.Slot:00}  {s.Dir}  {(s.Seeded ? "已继承种子" : "空白/独立创建")}  修改于 {s.LastWriteTime:yyyy-MM-dd HH:mm}");
            return 0;
        }

    case "login-anim":
        {
            string wd = opt.GetValueOrDefault("workdir", "");
            bool restore = opt.ContainsKey("restore");
            var r = restore ? LoginAnimationPatcher.Restore(wd) : LoginAnimationPatcher.Apply(wd);
            Console.WriteLine($"found={r.Found} changed={r.Changed} already={r.AlreadySkipped} busy={r.Busy} backedUp={r.BackedUp}");
            Console.WriteLine(r.Message);
            return r.Found ? 0 : 4;
        }

    case "yys":
        {
            string hint = opt.GetValueOrDefault("dir", "");
            OnmyojiGame? g = hint.Length > 0 ? OnmyojiZone.Describe(hint, "手动指定") : null;
            if (g is null)
            {
                var found = hint.Length > 0
                    ? OnmyojiZone.Detect(hint)
                    : OnmyojiZone.Detect(opt.GetValueOrDefault("workdir", ""));
                g = found.Count > 0 ? found[0] : null;
            }
            if (g is null)
            {
                Console.WriteLine("未找到阴阳师游戏目录（可用 --dir 指定游戏目录或 Launch.exe）");
                return 4;
            }
            Console.WriteLine($"游戏目录: {g.Dir}（{g.Source}）");
            Console.WriteLine($"  Launch.exe: {(g.HasLaunch ? g.LaunchExe : "未找到")}");
            Console.WriteLine($"  onmyoji.exe: {(g.HasClient ? g.ClientExe : "未找到")}");
            Console.WriteLine($"  Documents: {g.DocumentsDir}（{(Directory.Exists(g.DocumentsDir) ? "存在" : "不存在")}）");
            Console.WriteLine($"  clientconfig: {(g.HasClientConfig ? g.ClientConfig : "未找到")}");
            Console.WriteLine($"  登录动画: {g.LoginStateText}");
            Console.WriteLine($"  推荐程序路径: {g.ExePath}");
            Console.WriteLine($"  受保护进程: {OnmyojiZone.ProcessName}");
            return 0;
        }

    case "move":
        {
            int pid = IntOpt("pid", 0);
            IntPtr hwnd = WindowManager.FindMainWindow(pid);
            if (hwnd == IntPtr.Zero) { Console.Error.WriteLine($"PID={pid} 没有找到主窗口"); return 4; }
            var cur = WindowManager.GetVisibleBounds(hwnd);
            int x = opt.ContainsKey("x") ? IntOpt("x", cur.X) : cur.X;
            int y = opt.ContainsKey("y") ? IntOpt("y", cur.Y) : cur.Y;
            int w = opt.ContainsKey("w") ? IntOpt("w", cur.Width) : cur.Width;
            int h = opt.ContainsKey("h") ? IntOpt("h", cur.Height) : cur.Height;
            bool ok = WindowManager.MoveVisible(hwnd, new Rectangle(x, y, w, h));
            Console.WriteLine(ok
                ? $"已移动 PID={pid} 到 ({x},{y}) {w}x{h}"
                : $"移动 PID={pid} 失败");
            return ok ? 0 : 3;
        }

    case "selftest":
        return SelfTest.Run();

    default:
        Console.Error.WriteLine("未知命令: " + cmd);
        return 1;
}
