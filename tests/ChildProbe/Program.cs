using System.Runtime.InteropServices;
using System.Text.Json;

namespace ChildProbe;

/// <summary>
/// 模拟"启动器拉起的游戏客户端"：延迟片刻（给启动器→子进程注入留出真实启动窗口）后，
/// 检查 V5Hook 是否已加载到本进程，再分别用相对路径、Known Folder API、环境变量
/// 向 Documents / Roaming / Local 写探针文件，并把结果写成 JSON 报告供集成测试断言。
/// </summary>
internal static class Program
{
    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string name);

    private static readonly Guid FolderRoamingAppData = new("3EB685DB-65F9-4CF6-A03A-E3EF65729F3D");

    private static string? KnownFolder(Guid id)
    {
        IntPtr p = IntPtr.Zero;
        try
        {
            if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out p) != 0 || p == IntPtr.Zero) return null;
            return Marshal.PtrToStringUni(p);
        }
        finally
        {
            if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p);
        }
    }

    private static int Main(string[] args)
    {
        string report = "";
        string tag = "tag";
        string probeFolder = "V5Probe";
        int delayMs = 200;
        int stayMs = 800;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string Next() => i + 1 < args.Length ? args[++i] : "";
            switch (a)
            {
                case "--report": report = Next(); break;
                case "--tag": tag = Next(); break;
                case "--probe-folder": probeFolder = Next(); break;
                case "--delay": int.TryParse(Next(), out delayMs); break;
                case "--stay": int.TryParse(Next(), out stayMs); break;
            }
        }

        if (delayMs > 0) Thread.Sleep(delayMs);

        int pid = Environment.ProcessId;
        var result = new Dictionary<string, object?>
        {
            ["pid"] = pid,
            ["tag"] = tag,
            ["is64Bit"] = Environment.Is64BitProcess,
            ["hasHook64"] = GetModuleHandleW("V5Hook64.dll") != IntPtr.Zero,
            ["hasHook32"] = GetModuleHandleW("V5Hook32.dll") != IntPtr.Zero,
            ["processGroup"] = Environment.GetEnvironmentVariable("ProcessGroup") ?? "",
            ["hasV5Acct"] = Environment.GetEnvironmentVariable("V5Acct") == "1",
            ["hasV5AcctExtra"] = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("V5AcctExtra")),
            ["appDataEnv"] = Environment.GetEnvironmentVariable("APPDATA") ?? "",
            ["localAppDataEnv"] = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "",
        };

        try
        {
            // 1) 相对路径（工作目录下的 Documents\clientconfig）：模拟游戏读写 Documents 配置
            string rel = Path.Combine("Documents", "clientconfig");
            File.WriteAllText(rel, $"PROBE|{tag}|{pid}|relative");
            result["relativeWrite"] = Path.GetFullPath(rel);

            // 2) Known Folder API 拿到的真实 Roaming 路径 + 写文件：只靠环境变量不会重定向到账号目录
            string? roaming = KnownFolder(FolderRoamingAppData);
            string knownWrite = Path.Combine(roaming ?? "", probeFolder, "state.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(knownWrite)!);
            File.WriteAllText(knownWrite, $"PROBE|{tag}|{pid}|roaming");
            result["knownRoaming"] = roaming ?? "";
            result["knownRoamingWrite"] = knownWrite;

            // 3) 环境变量 LOCALAPPDATA 下的文件
            string localBase = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
            string localWrite = Path.Combine(localBase, probeFolder, "env.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(localWrite)!);
            File.WriteAllText(localWrite, $"PROBE|{tag}|{pid}|envlocal");
            result["localAppDataWrite"] = localWrite;

            result["ok"] = true;
        }
        catch (Exception ex)
        {
            result["ok"] = false;
            result["error"] = ex.ToString();
        }

        if (report.Length > 0)
        {
            try
            {
                string? dir = Path.GetDirectoryName(report);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(report, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { /* 报告写不出来时退出码仍可表明结果 */ }
        }

        if (stayMs > 0) Thread.Sleep(stayMs);
        return result["ok"] is true ? 0 : 1;
    }
}
