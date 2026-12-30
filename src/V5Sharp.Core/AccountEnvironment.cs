using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace V5Sharp.Core;

/// <summary>
/// 账号独立环境设置（对应参考实现"账号独立环境/独立数据目录"）。
/// 每个实例使用独立子目录 account-01、account-02……：
///   - 环境变量 APPDATA / LOCALAPPDATA / TEMP / USERPROFILE 指向账号目录；
///   - 同时由注入模块在文件系统层把真实用户目录（Roaming / Local / LocalLow / Documents / 用户目录）
///     重定向到账号目录，这样即使用系统 API 取"已知文件夹"的程序也会落在自己的账号目录里。
/// </summary>
public sealed class AccountEnvSettings
{
    public bool Enabled { get; set; }

    /// <summary>账号根目录；留空 = %LOCALAPPDATA%\V5Sharp\accounts</summary>
    public string RootDir { get; set; } = "";

    public bool RedirectRoaming { get; set; } = true;
    public bool RedirectLocal { get; set; } = true;
    public bool RedirectLocalLow { get; set; } = true;
    public bool RedirectDocuments { get; set; }
    public bool RedirectUserProfile { get; set; }
    public bool RedirectTemp { get; set; } = true;

    /// <summary>账号目录首次创建时，从真实用户目录复制一份已有数据（继承登录/配置）</summary>
    public bool SeedOnCreate { get; set; }

    /// <summary>要继承的 %APPDATA% 子目录（; 分隔；* = 整个目录）</summary>
    public string SeedRoaming { get; set; } = "";

    /// <summary>要继承的 %LOCALAPPDATA% 子目录（; 分隔；* = 整个目录）</summary>
    public string SeedLocal { get; set; } = "";

    /// <summary>额外环境变量：每项 KEY=VALUE，用 ; 或换行分隔；支持 {root} {roaming} 等占位符</summary>
    public string ExtraEnv { get; set; } = "";

    /// <summary>
    /// 隔离游戏数据（阴阳师）：把游戏工作目录 Documents 下的账号配置
    /// （clientconfig / userdata 等）映射到各账号槽位目录的 GameData 下。
    /// 资源类大目录不受影响，仍共用游戏目录里的那份。
    /// </summary>
    public bool IsolateGameData { get; set; }

    /// <summary>账号槽位首次创建时从现有游戏 Documents 继承配置（clientconfig 等）</summary>
    public bool SeedGameData { get; set; } = true;

    public AccountEnvSettings Clone() => (AccountEnvSettings)MemberwiseClone();

    /// <summary>整体复制另一份设置的内容（保持当前对象引用不变）</summary>
    public void CopyFrom(AccountEnvSettings other)
    {
        Enabled = other.Enabled;
        RootDir = other.RootDir;
        RedirectRoaming = other.RedirectRoaming;
        RedirectLocal = other.RedirectLocal;
        RedirectLocalLow = other.RedirectLocalLow;
        RedirectDocuments = other.RedirectDocuments;
        RedirectUserProfile = other.RedirectUserProfile;
        RedirectTemp = other.RedirectTemp;
        SeedOnCreate = other.SeedOnCreate;
        SeedRoaming = other.SeedRoaming;
        SeedLocal = other.SeedLocal;
        ExtraEnv = other.ExtraEnv;
        IsolateGameData = other.IsolateGameData;
        SeedGameData = other.SeedGameData;
    }

    public void Normalize()
    {
        RootDir = (RootDir ?? "").Trim();
        SeedRoaming = (SeedRoaming ?? "").Trim();
        SeedLocal = (SeedLocal ?? "").Trim();
        ExtraEnv = (ExtraEnv ?? "").Trim();
    }

    /// <summary>当前勾选的隔离范围描述，例如 "Roaming、Local、LocalLow、TEMP"</summary>
    public string ScopeSummary()
    {
        var parts = new List<string>();
        if (RedirectRoaming) parts.Add("Roaming");
        if (RedirectLocal) parts.Add("Local");
        if (RedirectLocalLow) parts.Add("LocalLow");
        if (RedirectDocuments) parts.Add("文档");
        if (RedirectUserProfile) parts.Add("用户目录");
        if (RedirectTemp) parts.Add("TEMP");
        if (IsolateGameData) parts.Add("游戏数据");
        return parts.Count == 0 ? "仅独立目录（不重定向）" : string.Join("、", parts);
    }
}

/// <summary>一个已准备好的账号槽位环境</summary>
public sealed class PreparedAccountEnv
{
    public int Slot { get; init; }
    public string SlotDir { get; init; } = "";
    public string Roaming { get; init; } = "";
    public string Local { get; init; } = "";
    public string LocalLow { get; init; } = "";
    public string Temp { get; init; } = "";
    public string Documents { get; init; } = "";
    public string Profile { get; init; } = "";
    /// <summary>游戏数据隔离目录（account-NN\GameData）；未启用或未找到游戏 Documents 时为空</summary>
    public string GameData { get; init; } = "";

    /// <summary>要注入到目标进程的环境变量（APPDATA/TEMP… 以及给注入模块的 V5Acct* 配置）</summary>
    public Dictionary<string, string> Vars { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>准备过程说明（种子复制结果、失败项等），写进运行日志</summary>
    public List<string> Notes { get; } = new();

    /// <summary>重定向位掩码（与 native/V5Hook/v5hook.c 的 V5ACCT_BIT_* 对应）</summary>
    public int HookMask { get; init; }
}

/// <summary>账号根目录下的一个槽位目录（用于管理/清理）</summary>
public sealed class AccountSlotInfo
{
    public int Slot { get; init; }
    public string Name { get; init; } = "";
    public string Dir { get; init; } = "";
    public bool Seeded { get; init; }
    public DateTime LastWriteTime { get; init; }
}

public static class AccountEnvironment
{
    public const int BitRoaming = 1;
    public const int BitLocal = 2;
    public const int BitLocalLow = 4;
    public const int BitDocuments = 8;
    public const int BitProfile = 16;

    private const string SeedMarker = ".seeded";

    /// <summary>游戏 Documents 目录下按账号隔离的配置项（文件或子目录）：阴阳师客户端配置</summary>
    public static readonly string[] GameDataItems =
    {
        "clientconfig", "cloudconfig", "videoconfig", "featherconfig", "logoconfig", "userdata"
    };

    public static string DefaultRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "V5Sharp", "accounts");

    public static string ResolveRoot(AccountEnvSettings s)
    {
        string root = string.IsNullOrWhiteSpace(s.RootDir) ? DefaultRoot : s.RootDir.Trim();
        root = Environment.ExpandEnvironmentVariables(root);
        return Path.GetFullPath(root);
    }

    /// <summary>游戏数据目录：游戏工作目录下的 Documents（阴阳师桌面版把账号配置写在这里）</summary>
    public static string ResolveGameDocs(string? workDir)
    {
        if (string.IsNullOrWhiteSpace(workDir)) return "";
        try { return Path.Combine(Path.GetFullPath(workDir.Trim().Trim('"')), "Documents"); }
        catch { return ""; }
    }

    /// <summary>槽位目录名：account-01、account-02……</summary>
    public static string SlotName(int slot) => $"account-{slot:00}";

    /// <summary>
    /// 准备某个槽位的账号环境：建目录、首次继承、拼出环境变量。
    /// real* 参数用于测试时替换真实用户目录（默认取当前用户）。
    /// </summary>
    public static PreparedAccountEnv Prepare(AccountEnvSettings s, int slot, uint groupId,
        string? realRoaming = null, string? realLocal = null, string? realUserProfile = null,
        string? realDocuments = null, string? workDir = null)
    {
        s.Normalize();
        slot = Math.Max(1, slot);

        string userProfile = realUserProfile ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string roaming = realRoaming ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string local = realLocal ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string documents = realDocuments ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string localLow = Path.Combine(userProfile, "AppData", "LocalLow");

        string root = ResolveRoot(s);
        string slotDir = Path.Combine(root, SlotName(slot));
        string dirRoaming = Path.Combine(slotDir, "Roaming");
        string dirLocal = Path.Combine(slotDir, "Local");
        string dirLocalLow = Path.Combine(slotDir, "LocalLow");
        string dirTemp = Path.Combine(slotDir, "Temp");
        string dirDocs = Path.Combine(slotDir, "Documents");
        string dirProfile = Path.Combine(slotDir, "Profile");

        Directory.CreateDirectory(slotDir);

        // 无论是否重定向都建好标准目录：环境变量/占位符/种子复制都要用到
        Directory.CreateDirectory(dirRoaming);
        Directory.CreateDirectory(dirLocal);
        Directory.CreateDirectory(dirLocalLow);
        Directory.CreateDirectory(dirTemp);
        if (s.RedirectDocuments) Directory.CreateDirectory(dirDocs);
        if (s.RedirectUserProfile) Directory.CreateDirectory(dirProfile);

        // ---- 游戏数据目录隔离（阴阳师）：把游戏 Documents 下的账号配置映射到本槽位 GameData ----
        string dirGame = "";
        var gameMaps = new List<(string Src, string DstRel)>();
        var gameNotes = new List<string>();
        if (s.IsolateGameData)
        {
            string gameDocs = ResolveGameDocs(workDir);
            if (gameDocs.Length > 0 && Directory.Exists(gameDocs))
            {
                dirGame = Path.Combine(slotDir, "GameData");
                Directory.CreateDirectory(dirGame);

                foreach (string item in GameDataItems)
                    gameMaps.Add((Path.Combine(gameDocs, item), "GameData\\" + item));

                string marker = Path.Combine(dirGame, SeedMarker);
                if (s.SeedGameData && !File.Exists(marker))
                {
                    int copied = 0, failed = 0;
                    foreach (string item in GameDataItems)
                    {
                        string src = Path.Combine(gameDocs, item);
                        string dst = Path.Combine(dirGame, item);
                        if (File.Exists(src))
                        {
                            try
                            {
                                if (!File.Exists(dst)) { File.Copy(src, dst, false); copied++; }
                            }
                            catch { failed++; }
                        }
                        else if (Directory.Exists(src))
                        {
                            copied += CopyDir(src, dst, gameNotes);
                        }
                    }
                    gameNotes.Add($"游戏数据：已继承 {copied} 个配置项" + (failed > 0 ? $"（{failed} 个被占用/失败已跳过）" : ""));
                    try { File.WriteAllText(marker, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")); } catch { /* 忽略 */ }
                }
            }
            else
            {
                gameNotes.Add("游戏数据：未找到游戏目录下的 Documents，本次跳过游戏数据隔离");
            }
        }

        var env = new PreparedAccountEnv
        {
            Slot = slot,
            SlotDir = slotDir,
            Roaming = dirRoaming,
            Local = dirLocal,
            LocalLow = dirLocalLow,
            Temp = dirTemp,
            Documents = dirDocs,
            Profile = dirProfile,
            GameData = dirGame,
            HookMask = (s.RedirectRoaming ? BitRoaming : 0)
                     | (s.RedirectLocal ? BitLocal : 0)
                     | (s.RedirectLocalLow ? BitLocalLow : 0)
                     | (s.RedirectDocuments ? BitDocuments : 0)
                     | (s.RedirectUserProfile ? BitProfile : 0)
        };
        if (gameNotes.Count > 0) env.Notes.AddRange(gameNotes);

        // ---- 首次创建时的种子复制 ----
        if (s.SeedOnCreate)
        {
            string marker = Path.Combine(slotDir, SeedMarker);
            if (!File.Exists(marker))
            {
                env.Notes.Add($"账号 {slot:00} 首次创建，开始继承现有数据…");
                if (s.RedirectRoaming)
                    SeedCopy(roaming, dirRoaming, s.SeedRoaming, "Roaming", env.Notes);
                if (s.RedirectLocal)
                    SeedCopy(local, dirLocal, s.SeedLocal, "Local", env.Notes);
                try { File.WriteAllText(marker, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")); } catch { /* 忽略 */ }
            }
        }

        // ---- 环境变量 ----
        if (s.RedirectRoaming) env.Vars["APPDATA"] = dirRoaming;
        if (s.RedirectLocal) env.Vars["LOCALAPPDATA"] = dirLocal;
        if (s.RedirectTemp)
        {
            env.Vars["TEMP"] = dirTemp;
            env.Vars["TMP"] = dirTemp;
        }
        if (s.RedirectUserProfile) env.Vars["USERPROFILE"] = dirProfile;

        // 给注入模块的路径重定向配置（用户目录映射 + 游戏 Documents 配置的额外映射）
        if (env.HookMask != 0 || gameMaps.Count > 0)
        {
            env.Vars["V5Acct"] = "1";
            env.Vars["V5AcctRoot"] = slotDir;
            env.Vars["V5AcctMask"] = env.HookMask.ToString(CultureInfo.InvariantCulture);
            if (env.HookMask != 0)
            {
                env.Vars["V5AcctRealRoaming"] = roaming;
                env.Vars["V5AcctRealLocal"] = local;
                env.Vars["V5AcctRealLocalLow"] = localLow;
                env.Vars["V5AcctRealDocs"] = documents;
                env.Vars["V5AcctRealProfile"] = userProfile;
            }
            if (gameMaps.Count > 0)
                env.Vars["V5AcctExtra"] = string.Join(";", gameMaps.Select(m => m.Src + "=>" + m.DstRel));
        }

        // ---- 额外环境变量（支持占位符，可覆盖上面的默认值） ----
        foreach (string item in SplitList(s.ExtraEnv))
        {
            int eq = item.IndexOf('=');
            if (eq <= 0) continue;
            string key = item[..eq].Trim();
            string val = item[(eq + 1)..].Trim();
            if (key.Length == 0) continue;

            val = ExpandPlaceholders(val, slot, groupId, slotDir, dirRoaming, dirLocal, dirLocalLow,
                                     dirTemp, dirDocs, dirProfile, roaming, local, localLow, userProfile);
            env.Vars[key] = val;
        }

        return env;
    }

    /// <summary>展开环境变量值里的占位符（占位符大小写不敏感）</summary>
    public static string ExpandPlaceholders(string value, int slot, uint groupId, string slotDir,
        string roaming, string local, string localLow, string temp, string documents, string profile,
        string realRoaming, string realLocal, string realLocalLow, string realUserProfile)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var map = new (string Token, string Value)[]
        {
            ("{realUserProfile}", realUserProfile),
            ("{realLocalLow}", realLocalLow),
            ("{realRoaming}", realRoaming),
            ("{realLocal}", realLocal),
            ("{slot00}", slot.ToString("00", CultureInfo.InvariantCulture)),
            ("{roaming}", roaming),
            ("{localLow}", localLow),
            ("{local}", local),
            ("{profile}", profile),
            ("{slot}", slot.ToString(CultureInfo.InvariantCulture)),
            ("{root}", slotDir),
            ("{group}", groupId.ToString(CultureInfo.InvariantCulture)),
            ("{temp}", temp),
            ("{documents}", documents)
        };
        string s = value;
        foreach (var (token, v) in map)
            s = s.Replace(token, v ?? "", StringComparison.OrdinalIgnoreCase);
        return s;
    }

    /// <summary>列出现有账号槽位目录（按序号排序）</summary>
    public static List<AccountSlotInfo> ListSlots(string root)
    {
        var list = new List<AccountSlotInfo>();
        try
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return list;
            foreach (string dir in Directory.GetDirectories(root, "account-*"))
            {
                string name = Path.GetFileName(dir);
                if (!name.StartsWith("account-", StringComparison.OrdinalIgnoreCase)) continue;
                if (!int.TryParse(name["account-".Length..], out int slot) || slot <= 0) continue;
                list.Add(new AccountSlotInfo
                {
                    Slot = slot,
                    Name = name,
                    Dir = dir,
                    Seeded = File.Exists(Path.Combine(dir, SeedMarker)),
                    LastWriteTime = Directory.GetLastWriteTime(dir)
                });
            }
        }
        catch { /* 目录不可读时返回已拿到的部分 */ }
        list.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        return list;
    }

    /// <summary>删除一个账号槽位目录（仅限根目录下的 account-NN 目录，防止误删）</summary>
    public static bool DeleteSlot(string root, int slot, out string error)
    {
        error = "";
        if (slot <= 0)
        {
            error = "槽位号无效";
            return false;
        }
        try
        {
            string dir = Path.Combine(root, SlotName(slot));
            string parent = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(dir);
            if (!full.StartsWith(parent, StringComparison.OrdinalIgnoreCase))
            {
                error = "目录不在账号根目录下";
                return false;
            }
            if (!Directory.Exists(full)) return true;
            Directory.Delete(full, recursive: true);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    // ==================== 内部 ====================

    /// <summary>把 ; 或换行分隔的字符串拆成非空项</summary>
    private static IEnumerable<string> SplitList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) yield break;
        foreach (string part in raw.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string t = part.Trim();
            if (t.Length > 0) yield return t;
        }
    }

    private static void SeedCopy(string baseSrc, string baseDst, string list, string label, List<string> notes)
    {
        var items = SplitList(list).ToList();
        if (items.Count == 0)
        {
            notes.Add($"{label}：未指定要继承的子目录，跳过（保持空白账号环境）");
            return;
        }
        if (!Directory.Exists(baseSrc))
        {
            notes.Add($"{label}：源目录不存在（{baseSrc}），跳过");
            return;
        }

        foreach (string item in items)
        {
            if (item == "*")
            {
                int files = CopyDir(baseSrc, baseDst, notes);
                notes.Add($"{label}：已继承整个目录（复制 {files} 个文件）");
                continue;
            }

            // 只接受源目录下的相对子路径，拒绝绝对路径和 ..
            if (Path.IsPathRooted(item) || item.Split('\\', '/').Any(seg => seg == ".."))
            {
                notes.Add($"{label}：跳过无效子目录“{item}”");
                continue;
            }
            string rel = item.Replace('/', Path.DirectorySeparatorChar).Trim('\\');
            string src = Path.Combine(baseSrc, rel);
            string dst = Path.Combine(baseDst, rel);
            if (Directory.Exists(src))
            {
                int files = CopyDir(src, dst, notes);
                notes.Add($"{label}：已继承 {item}（复制 {files} 个文件）");
            }
            else if (File.Exists(src))
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst) ?? baseDst);
                    if (!File.Exists(dst)) File.Copy(src, dst, false);
                    notes.Add($"{label}：已继承文件 {item}");
                }
                catch (Exception ex)
                {
                    notes.Add($"{label}：复制 {item} 失败（{ex.Message}）");
                }
            }
            else
            {
                notes.Add($"{label}：未找到 {item}，跳过");
            }
        }
    }

    /// <summary>递归复制目录：目标已存在的文件不覆盖；跳过符号链接/目录联接避免绕圈</summary>
    private static int CopyDir(string src, string dst, List<string> notes)
    {
        int copied = 0;
        try
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.EnumerateFiles(src))
            {
                try
                {
                    var attr = File.GetAttributes(file);
                    if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                    string target = Path.Combine(dst, Path.GetFileName(file));
                    if (File.Exists(target)) continue;
                    File.Copy(file, target, false);
                    copied++;
                }
                catch (Exception ex)
                {
                    if (notes.Count < 24) notes.Add($"跳过文件 {Path.GetFileName(file)}：{ex.Message}");
                }
            }
            foreach (string dir in Directory.EnumerateDirectories(src))
            {
                try
                {
                    var attr = File.GetAttributes(dir);
                    if ((attr & FileAttributes.ReparsePoint) != 0) continue;   // 不跟随链接，避免死循环
                    copied += CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)), notes);
                }
                catch (Exception ex)
                {
                    if (notes.Count < 24) notes.Add($"跳过目录 {Path.GetFileName(dir)}：{ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            if (notes.Count < 24) notes.Add($"复制目录失败（{ex.Message}）");
        }
        return copied;
    }
}

/// <summary>v5sharp.account.json 的读写</summary>
public static class AccountStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "v5sharp.account.json");

    public static AccountEnvSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var cfg = JsonSerializer.Deserialize<AccountEnvSettings>(File.ReadAllText(path), JsonOpts);
                if (cfg is not null)
                {
                    cfg.Normalize();
                    return cfg;
                }
            }
        }
        catch { /* 配置损坏时退回默认值 */ }
        return new AccountEnvSettings();
    }

    public static void Save(string path, AccountEnvSettings cfg)
    {
        cfg.Normalize();
        string dir = Path.GetDirectoryName(path) ?? "";
        if (dir.Length > 0) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(cfg, JsonOpts));
    }
}
