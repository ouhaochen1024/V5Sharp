/*
 * WindowTarget - 带主窗口的测试目标，用来验证多开器的窗口布局/标题/透明度/音量功能。
 *
 * 用法：
 *   WindowTarget.exe [--title 标题] [--width 800] [--height 600] [--x 0 --y 0]
 *                    [--sound] [--seconds N]
 *                    [--envprobe 报告.json [--envprobe-write] [--probe-docs]]
 *                    [--touch 相对路径]（写入 PID 探针，验证游戏数据目录重定向；可重复）
 *
 *   --sound          循环播放一段轻提示音，方便验证按进程调音量（会建立一条 WASAPI 音频会话）
 *   --seconds        到时间自动退出；不给则一直开着
 *   --envprobe       启动时把进程看到的用户目录/环境变量写到指定 JSON（验证账号独立环境）
 *   --envprobe-write 同时通过"已知文件夹"API 往 Roaming/Local（加 --probe-docs 还有文档）写探针文件
 */
using System.Media;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace WindowTarget;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        string title = "WindowTarget";
        int width = 800, height = 600, x = 60, y = 60;
        bool sound = false;
        int seconds = 0;
        string? envProbe = null;
        bool envProbeWrite = false, probeDocs = false;
        int showDelay = 0;
        var touches = new List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string Next() => i + 1 < args.Length ? args[++i] : "";
            switch (a)
            {
                case "--title": title = Next(); break;
                case "--width": width = int.TryParse(Next(), out int w) ? w : width; break;
                case "--height": height = int.TryParse(Next(), out int h) ? h : height; break;
                case "--x": x = int.TryParse(Next(), out int px) ? px : x; break;
                case "--y": y = int.TryParse(Next(), out int py) ? py : y; break;
                case "--sound": sound = true; break;
                case "--seconds": seconds = int.TryParse(Next(), out int s) ? s : 0; break;
                case "--envprobe": envProbe = Next(); break;
                case "--envprobe-write": envProbeWrite = true; break;
                case "--probe-docs": probeDocs = true; break;
                case "--touch": touches.Add(Next()); break;
                case "--show-delay": showDelay = int.TryParse(Next(), out int sd) ? sd : 0; break;
            }
        }

        // 探针：用相对路径往指定文件写一行内容（验证游戏数据目录重定向；相对路径基于工作目录）
        foreach (string rel in touches)
        {
            if (string.IsNullOrWhiteSpace(rel)) continue;
            try
            {
                string path = Path.IsPathRooted(rel) ? rel : Path.GetFullPath(rel);
                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, $"pid={Environment.ProcessId} time={DateTime.Now:HH:mm:ss.fff}");
            }
            catch { /* 探针失败不影响窗口显示 */ }
        }

        if (!string.IsNullOrWhiteSpace(envProbe))
        {
            try
            {
                // 给目录时按 PID 生成报告文件名，方便一次启动多个实例各写各的
                if (Directory.Exists(envProbe))
                    envProbe = Path.Combine(envProbe, $"probe_{Environment.ProcessId}.json");
                WriteEnvProbe(envProbe!, envProbeWrite, probeDocs);
            }
            catch { /* 探针失败不影响窗口显示 */ }
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetHighDpiMode(HighDpiMode.SystemAware);

        var form = new Form
        {
            Text = title,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(x, y),
            ClientSize = new Size(Math.Max(200, width), Math.Max(150, height)),
            BackColor = Color.FromArgb(247, 247, 249),
            MinimumSize = new Size(240, 160)
        };
        form.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Microsoft YaHei UI", 14f),
            ForeColor = Color.FromArgb(60, 60, 66),
            Text = $"{title}\r\nPID {Environment.ProcessId}"
        });

        SoundPlayer? player = null;
        if (sound)
        {
            try
            {
                string wav = Path.Combine(Path.GetTempPath(), $"v5windowtarget_{Environment.ProcessId}.wav");
                WriteBeepWav(wav);
                player = new SoundPlayer(wav);
                player.Load();
                form.Shown += (_, _) => { try { player.PlayLooping(); } catch { /* 无音频设备时忽略 */ } };
            }
            catch { /* 忽略 */ }
        }

        if (seconds > 0)
        {
            var timer = new System.Windows.Forms.Timer { Interval = seconds * 1000 };
            timer.Tick += (_, _) => { timer.Stop(); form.Close(); };
            timer.Start();
        }

        // 模拟游戏加载慢：延迟显示窗口（验证"未就绪窗口稍后就绪自动补排"）
        if (showDelay > 0) Thread.Sleep(showDelay * 1000);

        Application.Run(form);

        try { player?.Stop(); player?.Dispose(); } catch { /* 忽略 */ }
    }

    /// <summary>
    /// 验证账号独立环境：把进程看到的用户目录（环境变量 + 已知文件夹 API）和实际写入落点记下来。
    /// 已知文件夹 API 返回的是真实 C:\Users\... 路径，是否落进账号目录全靠注入模块的路径重定向。
    /// </summary>
    private static void WriteEnvProbe(string reportPath, bool write, bool withDocs)
    {
        var report = new Dictionary<string, object?>
        {
            ["pid"] = Environment.ProcessId,
            ["exePath"] = Environment.ProcessPath,
            ["currentDirectory"] = Environment.CurrentDirectory,
            ["envAppData"] = Environment.GetEnvironmentVariable("APPDATA"),
            ["envLocalAppData"] = Environment.GetEnvironmentVariable("LOCALAPPDATA"),
            ["envTemp"] = Environment.GetEnvironmentVariable("TEMP"),
            ["envTmp"] = Environment.GetEnvironmentVariable("TMP"),
            ["envUserProfile"] = Environment.GetEnvironmentVariable("USERPROFILE"),
            ["envCompatLayer"] = Environment.GetEnvironmentVariable("__COMPAT_LAYER"),
            ["envExtraTag"] = Environment.GetEnvironmentVariable("TEST_ACCOUNT_TAG"),
            ["v5AcctRoot"] = Environment.GetEnvironmentVariable("V5AcctRoot"),
            ["v5AcctMask"] = Environment.GetEnvironmentVariable("V5AcctMask")
        };

        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        report["folderRoaming"] = roaming;
        report["folderLocal"] = local;
        report["folderUserProfile"] = profile;
        report["folderDocuments"] = docs;

        if (write)
        {
            TryWrite(report, "wroteRoaming", Path.Combine(roaming, "WindowTarget", "state.txt"));
            TryWrite(report, "wroteLocal", Path.Combine(local, "WindowTarget", "local.txt"));
            TryWrite(report, "wroteLocalLow", Path.Combine(profile, "AppData", "LocalLow", "WindowTarget", "low.txt"));
            if (withDocs)
                TryWrite(report, "wroteDocs", Path.Combine(docs, "WindowTarget-docs.txt"));
        }

        string dir = Path.GetDirectoryName(reportPath) ?? "";
        if (dir.Length > 0) Directory.CreateDirectory(dir);
        var opts = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        File.WriteAllText(reportPath, JsonSerializer.Serialize(report, opts));
    }

    private static void TryWrite(Dictionary<string, object?> report, string key, string file)
    {
        try
        {
            string? dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(file, $"pid={Environment.ProcessId}\ntime={DateTime.Now:O}\n");
            report[key] = file;
        }
        catch (Exception ex)
        {
            report[key + "Error"] = ex.Message;
        }
    }

    /// <summary>生成一段 0.4 秒、441Hz 的柔和提示音（单声道 16 位 22050Hz）</summary>
    private static void WriteBeepWav(string path)
    {
        const int rate = 22050;
        const double freq = 441.0;
        const double seconds = 0.4;
        int samples = (int)(rate * seconds);
        double amp = 2200;   // 音量放小，循环起来不吵

        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs, Encoding.ASCII);
        int dataBytes = samples * 2;
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1);        // PCM
        bw.Write((short)1);        // mono
        bw.Write(rate);
        bw.Write(rate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);

        for (int i = 0; i < samples; i++)
        {
            // 起止做 20ms 淡入淡出，避免循环接缝处咔哒声
            double t = i / (double)rate;
            double env = Math.Min(1.0, Math.Min(t, seconds - t) / 0.02);
            short v = (short)(Math.Sin(2 * Math.PI * freq * t) * amp * env);
            bw.Write(v);
        }
    }
}
