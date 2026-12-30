using System.Text;
using System.Text.Json.Nodes;

namespace V5Sharp.Core;

/// <summary>一次登录动画配置操作的结果</summary>
public sealed class LoginAnimationResult
{
    public bool Found { get; init; }
    public bool Changed { get; init; }
    public bool AlreadySkipped { get; init; }
    public bool Busy { get; init; }
    public bool BackedUp { get; init; }
    public string Path { get; init; } = "";
    public string Message { get; init; } = "";
}

/// <summary>
/// 阴阳师桌面版「跳过登录动画」：启动前把游戏公共配置 Documents\clientconfig 里的
/// launchVideoState 设为 true（true = 不播放登录动画，false = 播放）。
///
/// 该文件是"十六进制编码的 UTF-8 JSON"（整份 JSON 转 hex 存盘），也兼容直接是 JSON 的情况。
/// 改写前会把原始文件备份为 clientconfig.v5sharp-orig（只在第一次改写时备份），
/// 支持一键按备份恢复。配置被运行中的游戏占用时（独占打开失败）不改写并明确提示；
/// 找不到 clientconfig（目标不是阴阳师桌面版/工作目录不对）时安静跳过。
/// </summary>
public static class LoginAnimationPatcher
{
    public const string Key = "launchVideoState";
    public const string BackupSuffix = ".v5sharp-orig";

    /// <summary>在工作目录下找 clientconfig：优先 Documents\clientconfig，其次根目录下的 clientconfig</summary>
    public static string? FindConfig(string? workDir)
    {
        if (string.IsNullOrWhiteSpace(workDir)) return null;
        try
        {
            string a = Path.Combine(workDir, "Documents", "clientconfig");
            if (File.Exists(a)) return a;
            string b = Path.Combine(workDir, "clientconfig");
            if (File.Exists(b)) return b;
        }
        catch { /* 路径无效按找不到处理 */ }
        return null;
    }

    /// <summary>读取当前是否已跳过登录动画：true=已跳过；false=会播放；null=未找到/无法解析</summary>
    public static bool? ReadSkipped(string? workDir)
    {
        string? path = FindConfig(workDir);
        return path is null ? null : ReadSkippedAt(path);
    }

    /// <summary>读取指定 clientconfig 的登录动画开关</summary>
    public static bool? ReadSkippedAt(string path)
    {
        try
        {
            var current = ReadConfig(path);
            if (current is null) return null;
            var root = JsonNode.Parse(current.Value.Json) as JsonObject;
            if (root is null) return null;
            if (root[Key] is JsonValue jv && jv.TryGetValue(out bool b)) return b;
            return false;   // 没有这个键 = 还没设置过，按会播放处理
        }
        catch { return null; }
    }

    /// <summary>
    /// 关闭登录动画（launchVideoState = true）。
    /// 开启「游戏数据隔离」时，同时处理已有账号槽位目录下的 GameData\clientconfig，
    /// 否则游戏进程读的是各自槽位的配置，只会改到主目录那份。
    /// </summary>
    public static LoginAnimationResult Apply(string? workDir, AccountEnvSettings? account)
    {
        var main = Apply(workDir);
        if (account is not { Enabled: true, IsolateGameData: true }) return main;
        return CombineWithSlots(main, skip: true, account);
    }

    /// <summary>恢复登录动画设置（含账号槽位里的 clientconfig）</summary>
    public static LoginAnimationResult Restore(string? workDir, AccountEnvSettings? account)
    {
        var main = Restore(workDir);
        if (account is not { Enabled: true, IsolateGameData: true }) return main;
        return CombineWithSlots(main, skip: false, account);
    }

    private static LoginAnimationResult CombineWithSlots(LoginAnimationResult main, bool skip, AccountEnvSettings account)
    {
        int total = 0, changed = 0, busy = 0, failed = 0;
        foreach (string path in SlotConfigs(account))
        {
            total++;
            var r = Patch(path, skip);
            if (r.Changed) changed++;
            else if (r.Busy) busy++;
            else if (r.Message.Contains("失败") || r.Message.Contains("无法解析") || r.Message.Contains("不是有效")) failed++;
        }
        if (total == 0) return main;

        string tail = $"；账号槽位配置 {total} 个：改写 {changed}" +
                      (busy > 0 ? $"，占用 {busy}" : "") +
                      (failed > 0 ? $"，失败 {failed}" : "");
        bool anyChanged = main.Changed || changed > 0;
        bool anyBusy = main.Busy || busy > 0;
        return new LoginAnimationResult
        {
            Found = main.Found || total > 0,
            Changed = anyChanged,
            Busy = anyBusy,
            AlreadySkipped = !anyChanged && !anyBusy && main.AlreadySkipped,
            BackedUp = main.BackedUp,
            Path = main.Path,
            Message = main.Message + tail
        };
    }

    /// <summary>已存在的账号槽位里的游戏配置文件（account-NN\GameData\clientconfig）</summary>
    private static IEnumerable<string> SlotConfigs(AccountEnvSettings account)
    {
        List<AccountSlotInfo> slots;
        try { slots = AccountEnvironment.ListSlots(AccountEnvironment.ResolveRoot(account)); }
        catch { yield break; }
        foreach (var slot in slots)
        {
            string p = Path.Combine(slot.Dir, "GameData", "clientconfig");
            if (File.Exists(p)) yield return p;
        }
    }

    /// <summary>关闭登录动画（launchVideoState = true）</summary>
    public static LoginAnimationResult Apply(string? workDir)
    {
        string? path = FindConfig(workDir);
        if (path is null)
            return new LoginAnimationResult
            {
                Message = "未找到 clientconfig（跳过登录动画仅适用于阴阳师桌面版，已忽略）"
            };
        return Patch(path, true);
    }

    /// <summary>恢复登录动画设置：有备份按备份还原，否则把 launchVideoState 设回 false</summary>
    public static LoginAnimationResult Restore(string? workDir)
    {
        string? path = FindConfig(workDir);
        if (path is null)
            return new LoginAnimationResult { Message = "未找到 clientconfig，无法恢复登录动画设置" };

        string backup = path + BackupSuffix;
        if (File.Exists(backup))
        {
            try
            {
                byte[] orig = File.ReadAllBytes(backup);
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None))
                {
                    fs.SetLength(0);
                    fs.Write(orig, 0, orig.Length);
                    fs.Flush(true);
                }
                try { File.Delete(backup); } catch { /* 保留备份也无妨 */ }
                return new LoginAnimationResult
                {
                    Found = true, Changed = true, Path = path,
                    Message = "已按备份恢复登录动画原始配置"
                };
            }
            catch (IOException)
            {
                return Busy(path);
            }
            catch (Exception ex)
            {
                return new LoginAnimationResult { Found = true, Path = path, Message = "恢复登录动画配置失败：" + ex.Message };
            }
        }
        return Patch(path, false);
    }

    private static LoginAnimationResult Busy(string path) => new()
    {
        Found = true, Busy = true, Path = path,
        Message = "公共配置正被游戏使用，本次不改写登录动画设置（关闭已打开的游戏后下次启动生效）"
    };

    private static LoginAnimationResult Patch(string path, bool skip)
    {
        (string Json, bool IsHex)? current;
        try
        {
            current = ReadConfig(path);
        }
        catch (IOException)
        {
            return Busy(path);
        }
        catch (Exception ex)
        {
            return new LoginAnimationResult { Found = true, Path = path, Message = "读取 clientconfig 失败：" + ex.Message };
        }

        if (current is null)
            return new LoginAnimationResult { Found = true, Path = path, Message = "clientconfig 格式无法解析，跳过登录动画已忽略" };

        JsonObject? root;
        try { root = JsonNode.Parse(current.Value.Json) as JsonObject; }
        catch { root = null; }
        if (root is null)
            return new LoginAnimationResult { Found = true, Path = path, Message = "clientconfig 不是有效 JSON，跳过登录动画已忽略" };

        bool already = root[Key] is JsonValue jv && jv.TryGetValue(out bool b) && b;
        if (already == skip)
        {
            return new LoginAnimationResult
            {
                Found = true, AlreadySkipped = skip, Path = path,
                Message = skip ? "登录动画已是关闭状态，无需修改" : "登录动画已是开启状态，无需恢复"
            };
        }

        bool backedUp = false;
        try
        {
            // 用 FileShare.None 独占打开：游戏正在使用该配置时会抛 IOException，不做任何修改
            using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            string backup = path + BackupSuffix;
            if (skip && !File.Exists(backup))
            {
                try
                {
                    fs.Position = 0;
                    using var bs = new FileStream(backup, FileMode.CreateNew, FileAccess.Write);
                    fs.CopyTo(bs);
                    backedUp = true;
                }
                catch { /* 备份失败不阻塞改写 */ }
            }

            root[Key] = skip;
            // 默认编码把非 ASCII 字符转义成 \uXXXX，解码后仍是纯 ASCII，贴近游戏原始文件格式
            string newJson = root.ToJsonString();
            byte[] bytes = Encode(newJson, current.Value.IsHex);

            fs.Position = 0;
            fs.SetLength(0);
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush(true);
        }
        catch (IOException)
        {
            return Busy(path);
        }
        catch (UnauthorizedAccessException)
        {
            return new LoginAnimationResult { Found = true, Path = path, Message = "没有权限写入 clientconfig（可尝试以管理员身份运行）" };
        }
        catch (Exception ex)
        {
            return new LoginAnimationResult { Found = true, Path = path, Message = "写入 clientconfig 失败：" + ex.Message };
        }

        return new LoginAnimationResult
        {
            Found = true,
            Changed = true,
            BackedUp = backedUp,
            Path = path,
            Message = skip
                ? "已关闭登录动画（launchVideoState=true）" + (backedUp ? "，原配置已备份" : "")
                : "已恢复登录动画（launchVideoState=false）"
        };
    }

    private static (string Json, bool IsHex)? ReadConfig(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return Decode(ms.ToArray());
    }

    /// <summary>解码配置：十六进制（hex of UTF-8 JSON）或直接 JSON 文本</summary>
    public static (string Json, bool IsHex)? Decode(byte[] raw)
    {
        if (raw.Length == 0) return null;
        string ascii = Encoding.ASCII.GetString(raw).Trim().TrimStart('\uFEFF');
        if (ascii.StartsWith('{'))
        {
            string json = Encoding.UTF8.GetString(raw).TrimStart('\uFEFF');
            return json.TrimStart().StartsWith('{') ? (json, false) : null;
        }

        // hex 文本：允许换行/空白
        var sb = new StringBuilder(ascii.Length);
        foreach (char ch in ascii)
        {
            if (Uri.IsHexDigit(ch)) sb.Append(ch);
            else if (char.IsWhiteSpace(ch)) continue;
            else return null;
        }
        if (sb.Length == 0 || sb.Length % 2 != 0) return null;
        try
        {
            byte[] bytes = Convert.FromHexString(sb.ToString());
            string json = Encoding.UTF8.GetString(bytes);
            return json.TrimStart().StartsWith('{') ? (json, true) : null;
        }
        catch { return null; }
    }

    public static byte[] Encode(string json, bool asHex)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(json);
        return asHex ? Encoding.ASCII.GetBytes(Convert.ToHexString(utf8).ToLowerInvariant()) : utf8;
    }
}
