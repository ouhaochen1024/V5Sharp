using System.Drawing;
using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;

namespace V5Sharp.Core;

/// <summary>
/// 多开窗口布局与外观设置（对应参考实现的 desktop-multi 配置）。
/// 单独存放在 exe 同目录的 v5sharp.layout.json，与启动配置 v5sharp.ini 互不干扰。
/// </summary>
public sealed class WindowLayoutSettings
{
    /// <summary>启动全部后自动排列窗口</summary>
    public bool AutoArrange { get; set; }

    /// <summary>网格列数；0 = 按窗口数自动（ceil(sqrt(n))）</summary>
    public int Columns { get; set; }

    /// <summary>窗口之间的间距（像素）</summary>
    public int Gap { get; set; }

    /// <summary>工作区四周留白（像素）</summary>
    public int Margin { get; set; }

    /// <summary>目标显示器序号（0 起，按系统枚举顺序，0 通常是主屏）</summary>
    public int MonitorIndex { get; set; }

    /// <summary>窗口标题模板，如 "{name} {index:00}"；留空 = 不改标题</summary>
    public string TitleTemplate { get; set; } = "";

    /// <summary>窗口不透明度（20-100，100 = 不处理）</summary>
    public int Opacity { get; set; } = 100;

    /// <summary>每个窗口的音量（0-100）</summary>
    public int Volume { get; set; } = 100;

    /// <summary>自动音量开启时，非焦点窗口的音量百分比（0-100）</summary>
    public int BackgroundVolume { get; set; } = 5;

    /// <summary>自动音量：只有当前激活的实例保持原音量，其余降到背景音量</summary>
    public bool AutoVolume { get; set; }

    /// <summary>只保留一个声音：只有当前激活的实例有声音，其余静音</summary>
    public bool KeepOneSound { get; set; }

    /// <summary>顺序启动：等上一个实例的窗口就绪后再启动下一个</summary>
    public bool SequentialLaunch { get; set; }

    /// <summary>固定宽高比（如 "16:9"；留空 = 不限制）</summary>
    public string FixedRatio { get; set; } = "";

    /// <summary>高 DPI 清晰显示：给目标进程加 HIGHDPIAWARE 兼容层</summary>
    public bool HighDpi { get; set; }

    /// <summary>跳过登录动画：启动前改写阴阳师 clientconfig 的 launchVideoState</summary>
    public bool SkipLoginAnimation { get; set; }

    /// <summary>伪装模式：把实例窗口图标换成普通程序图标</summary>
    public bool Disguise { get; set; }

    /// <summary>伪装图标文件（.ico/.exe/.dll；留空 = 系统默认文件夹图标）</summary>
    public string DisguiseIcon { get; set; } = "";

    /// <summary>锁定窗口大小（排列后窗口被缩放时自动还原）</summary>
    public bool LockWindowSize { get; set; }

    /// <summary>锁定窗口位置（排列后窗口被移动时自动还原）</summary>
    public bool LockPosition { get; set; }

    /// <summary>省资源模式：非前台实例自动降低进程优先级</summary>
    public bool EcoMode { get; set; }

    /// <summary>记录启动时间：启动时把精确时间写进运行日志</summary>
    public bool RecordLaunchTime { get; set; }

    /// <summary>复位快捷键（如 "Ctrl+Alt+R"，按下后重新排列窗口；留空 = 禁用）</summary>
    public string ResetHotkey { get; set; } = "Ctrl+Alt+R";

    /// <summary>布局方案（预设）</summary>
    public List<LayoutPreset> Presets { get; set; } = new();

    public WindowLayoutSettings Clone()
    {
        var copy = new WindowLayoutSettings();
        copy.CopyFrom(this);
        copy.Presets = Presets.Select(p => p.Clone()).ToList();
        return copy;
    }

    /// <summary>复制所有布局/外观字段（不含 Presets 列表本身，避免方案套用时改坏方案表）</summary>
    public void CopyFrom(WindowLayoutSettings other)
    {
        AutoArrange = other.AutoArrange;
        Columns = other.Columns;
        Gap = other.Gap;
        Margin = other.Margin;
        MonitorIndex = other.MonitorIndex;
        TitleTemplate = other.TitleTemplate;
        Opacity = other.Opacity;
        Volume = other.Volume;
        BackgroundVolume = other.BackgroundVolume;
        AutoVolume = other.AutoVolume;
        KeepOneSound = other.KeepOneSound;
        SequentialLaunch = other.SequentialLaunch;
        FixedRatio = other.FixedRatio;
        HighDpi = other.HighDpi;
        SkipLoginAnimation = other.SkipLoginAnimation;
        Disguise = other.Disguise;
        DisguiseIcon = other.DisguiseIcon;
        LockWindowSize = other.LockWindowSize;
        LockPosition = other.LockPosition;
        EcoMode = other.EcoMode;
        RecordLaunchTime = other.RecordLaunchTime;
        ResetHotkey = other.ResetHotkey;
    }

    /// <summary>把越界值夹回合法区间；返回是否做过修正</summary>
    public bool Normalize()
    {
        bool changed = false;

        int c = Math.Clamp(Columns, 0, 8);
        if (c != Columns) { Columns = c; changed = true; }

        int g = Math.Clamp(Gap, 0, 400);
        if (g != Gap) { Gap = g; changed = true; }

        int m = Math.Clamp(Margin, 0, 400);
        if (m != Margin) { Margin = m; changed = true; }

        if (MonitorIndex < 0) { MonitorIndex = 0; changed = true; }

        string tpl = (TitleTemplate ?? "").Trim();
        if (tpl.Length > 128) tpl = tpl[..128];
        if (!ReferenceEquals(tpl, TitleTemplate) && tpl != TitleTemplate) { TitleTemplate = tpl; changed = true; }

        if (Opacity != Math.Clamp(Opacity, 20, 100)) { Opacity = Math.Clamp(Opacity, 20, 100); changed = true; }
        if (Volume != Math.Clamp(Volume, 0, 100)) { Volume = Math.Clamp(Volume, 0, 100); changed = true; }
        if (BackgroundVolume != Math.Clamp(BackgroundVolume, 0, 100))
        {
            BackgroundVolume = Math.Clamp(BackgroundVolume, 0, 100);
            changed = true;
        }

        string ratio = WindowPlanner.NormalizeRatio(FixedRatio);
        if (ratio != FixedRatio) { FixedRatio = ratio; changed = true; }

        string icon = (DisguiseIcon ?? "").Trim();
        if (icon != DisguiseIcon) { DisguiseIcon = icon; changed = true; }

        string hotkey = HotkeyParser.Normalize(ResetHotkey);
        // 留空是合法的"禁用"；非空但非法时退回默认快捷键
        if (hotkey.Length == 0 && !string.IsNullOrWhiteSpace(ResetHotkey)) hotkey = "Ctrl+Alt+R";
        if (hotkey != ResetHotkey) { ResetHotkey = hotkey; changed = true; }

        Presets ??= new List<LayoutPreset>();
        if (Presets.Count > 20)
        {
            Presets.RemoveRange(20, Presets.Count - 20);
            changed = true;
        }
        foreach (var p in Presets)
        {
            p.Name = (p.Name ?? "").Trim();
            if (p.Name.Length == 0) p.Name = "未命名方案";
            if (p.Name.Length > 24) p.Name = p.Name[..24];
            p.TitleTemplate = (p.TitleTemplate ?? "").Trim();
            if (p.TitleTemplate.Length > 128) p.TitleTemplate = p.TitleTemplate[..128];
            p.Columns = Math.Clamp(p.Columns, 0, 8);
            p.Gap = Math.Clamp(p.Gap, 0, 400);
            p.Margin = Math.Clamp(p.Margin, 0, 400);
            if (p.MonitorIndex < 0) p.MonitorIndex = 0;
            p.Opacity = Math.Clamp(p.Opacity, 20, 100);
            p.Volume = Math.Clamp(p.Volume, 0, 100);
            p.BackgroundVolume = Math.Clamp(p.BackgroundVolume, 0, 100);
        }
        return changed;
    }

    /// <summary>一句话描述当前布局（写进运行日志 / 界面提示）</summary>
    public string Summary()
    {
        string cols = Columns > 0 ? $"{Columns} 列" : "自动列数";
        string sound = KeepOneSound ? "只保留一个声音"
                     : AutoVolume ? $"自动音量（背景 {BackgroundVolume}%）"
                     : $"音量 {Volume}%";
        string tpl = string.IsNullOrEmpty(TitleTemplate) ? "不改标题" : $"标题“{TitleTemplate}”";
        var extra = new List<string>();
        if (!string.IsNullOrEmpty(FixedRatio)) extra.Add($"比例 {FixedRatio}");
        if (HighDpi) extra.Add("高DPI");
        if (SkipLoginAnimation) extra.Add("跳过登录动画");
        if (Disguise) extra.Add("伪装图标");
        if (LockWindowSize) extra.Add("锁大小");
        if (LockPosition) extra.Add("锁位置");
        if (EcoMode) extra.Add("省资源");
        if (RecordLaunchTime) extra.Add("记时");
        return $"{cols} · 间距 {Gap} · 留白 {Margin} · 不透明度 {Opacity}% · {sound} · {tpl}" +
               (SequentialLaunch ? " · 顺序启动" : "") +
               (extra.Count > 0 ? " · " + string.Join(" · ", extra) : "");
    }

    public static List<LayoutPreset> DefaultPresets() => new()
    {
        new LayoutPreset { Name = "自动网格", Columns = 0, Gap = 0, Margin = 0, MonitorIndex = 0 },
        new LayoutPreset { Name = "左右平分", Columns = 2, Gap = 0, Margin = 0, MonitorIndex = 0 },
        new LayoutPreset { Name = "四宫格", Columns = 2, Gap = 8, Margin = 8, MonitorIndex = 0 }
    };
}

/// <summary>一套可复用的布局方案：网格参数 + 窗口外观/音量策略</summary>
public sealed class LayoutPreset
{
    public string Name { get; set; } = "";
    public int Columns { get; set; }
    public int Gap { get; set; }
    public int Margin { get; set; }
    public int MonitorIndex { get; set; }
    public string TitleTemplate { get; set; } = "";
    public int Opacity { get; set; } = 100;
    public int Volume { get; set; } = 100;
    public int BackgroundVolume { get; set; } = 5;
    public bool AutoVolume { get; set; }
    public bool KeepOneSound { get; set; }

    public static LayoutPreset Capture(WindowLayoutSettings s, string name) => new()
    {
        Name = name,
        Columns = s.Columns,
        Gap = s.Gap,
        Margin = s.Margin,
        MonitorIndex = s.MonitorIndex,
        TitleTemplate = s.TitleTemplate,
        Opacity = s.Opacity,
        Volume = s.Volume,
        BackgroundVolume = s.BackgroundVolume,
        AutoVolume = s.AutoVolume,
        KeepOneSound = s.KeepOneSound
    };

    public LayoutPreset Clone() => (LayoutPreset)MemberwiseClone();

    public void ApplyTo(WindowLayoutSettings s)
    {
        s.Columns = Columns;
        s.Gap = Gap;
        s.Margin = Margin;
        s.MonitorIndex = MonitorIndex;
        s.TitleTemplate = TitleTemplate;
        s.Opacity = Opacity;
        s.Volume = Volume;
        s.BackgroundVolume = BackgroundVolume;
        s.AutoVolume = AutoVolume;
        s.KeepOneSound = KeepOneSound;
    }

    public string Summary()
    {
        string cols = Columns > 0 ? $"{Columns} 列" : "自动列数";
        string title = string.IsNullOrEmpty(TitleTemplate) ? "不改标题" : $"标题“{TitleTemplate}”";
        string sound = KeepOneSound ? "只留一个声音"
                     : AutoVolume ? $"自动音量（背景 {BackgroundVolume}%）"
                     : $"音量 {Volume}%";
        return $"{cols} · 间距 {Gap} · 留白 {Margin} · 不透明度 {Opacity}% · {sound} · {title}";
    }
}

/// <summary>v5sharp.layout.json 的读写</summary>
public static class LayoutStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "v5sharp.layout.json");

    public static WindowLayoutSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var cfg = JsonSerializer.Deserialize<WindowLayoutSettings>(File.ReadAllText(path), JsonOpts);
                if (cfg is not null)
                {
                    if (cfg.Presets is null || cfg.Presets.Count == 0)
                        cfg.Presets = WindowLayoutSettings.DefaultPresets();
                    cfg.Normalize();
                    return cfg;
                }
            }
        }
        catch { /* 配置损坏时退回默认值，不阻塞启动 */ }

        var def = new WindowLayoutSettings();
        def.Presets = WindowLayoutSettings.DefaultPresets();
        return def;
    }

    public static void Save(string path, WindowLayoutSettings cfg)
    {
        cfg.Normalize();
        string dir = Path.GetDirectoryName(path) ?? "";
        if (dir.Length > 0) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(cfg, JsonOpts));
    }
}

/// <summary>网格布局计算：纯函数，便于单独验证</summary>
public static class WindowPlanner
{
    /// <summary>自动列数：ceil(sqrt(n))，2 个窗口 = 2 列，3-4 个 = 2 列，5-9 个 = 3 列</summary>
    public static int AutoColumns(int count)
    {
        if (count <= 1) return 1;
        int cols = (int)Math.Ceiling(Math.Sqrt(count));
        return Math.Max(1, cols);
    }

    public static int ResolveColumns(int count, int columns)
    {
        if (count <= 0) return 0;
        int cols = columns > 0 ? columns : AutoColumns(count);
        return Math.Clamp(cols, 1, count);
    }

    /// <summary>
    /// 在给定工作区内按网格切分 count 个窗口矩形。
    /// 末行不足时保持与上方同宽并左对齐；尺寸过小时按最小值兜底。
    /// </summary>
    public static Rectangle[] Grid(Rectangle workArea, int count, int columns, int gap, int margin)
    {
        if (count <= 0) return Array.Empty<Rectangle>();

        margin = Math.Max(0, margin);
        gap = Math.Max(0, gap);

        // 留白不能吃掉整个工作区：至少留下 1px 可用
        int mx = Math.Min(margin, Math.Max(0, (workArea.Width - 1) / 2));
        int my = Math.Min(margin, Math.Max(0, (workArea.Height - 1) / 2));

        var inner = new Rectangle(workArea.X + mx, workArea.Y + my,
                                  Math.Max(1, workArea.Width - mx * 2),
                                  Math.Max(1, workArea.Height - my * 2));

        int cols = ResolveColumns(count, columns);
        int rows = (int)Math.Ceiling(count / (double)cols);

        // 间距总和不能超过可用空间
        int gapX = cols > 1 ? Math.Min(gap, Math.Max(0, (inner.Width - cols) / (cols - 1))) : 0;
        int gapY = rows > 1 ? Math.Min(gap, Math.Max(0, (inner.Height - rows) / (rows - 1))) : 0;

        int cellW = Math.Max(1, (inner.Width - gapX * (cols - 1)) / cols);
        int cellH = Math.Max(1, (inner.Height - gapY * (rows - 1)) / rows);

        var rects = new Rectangle[count];
        for (int i = 0; i < count; i++)
        {
            int r = i / cols;
            int c = i % cols;
            rects[i] = new Rectangle(
                inner.X + c * (cellW + gapX),
                inner.Y + r * (cellH + gapY),
                cellW, cellH);
        }
        return rects;
    }

    /// <summary>
    /// 把网格格子收成"按屏幕算出的合适窗口大小"并居中：
    /// 单个窗口上限为工作区宽度的 50%、高度的 55%，避免窗口少（尤其 1 个）时被网格撑到整屏。
    /// 格子本身更小时原样返回。
    /// </summary>
    public static Rectangle CapToDefaultWindow(Rectangle cell, Rectangle workArea)
    {
        if (cell.Width <= 0 || cell.Height <= 0 || workArea.Width <= 0 || workArea.Height <= 0) return cell;
        int maxW = Math.Max(1, (int)Math.Round(workArea.Width * 0.50));
        int maxH = Math.Max(1, (int)Math.Round(workArea.Height * 0.55));
        int w = Math.Min(cell.Width, maxW);
        int h = Math.Min(cell.Height, maxH);
        if (w == cell.Width && h == cell.Height) return cell;
        return new Rectangle(cell.X + (cell.Width - w) / 2, cell.Y + (cell.Height - h) / 2, w, h);
    }

    /// <summary>
    /// 解析 "宽:高" 比例（如 "16:9"）；支持全角冒号、x、× 分隔。非法或超出 1:4~4:1 返回 null。
    /// </summary>
    public static double? ParseRatio(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string t = text.Trim().Replace('：', ':').Replace('x', ':').Replace('X', ':').Replace('×', ':');
        string[] parts = t.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2) return null;
        if (!double.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double w) ||
            !double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double h))
            return null;
        if (w <= 0 || h <= 0) return null;
        double ratio = w / h;
        if (ratio < 0.25 || ratio > 4.0) return null;
        return ratio;
    }

    /// <summary>规范化比例文本："16:9" / "16:10" / "4:3"；非法返回空串（视为不限制）</summary>
    public static string NormalizeRatio(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string t = text.Trim().Replace('：', ':').Replace('x', ':').Replace('X', ':').Replace('×', ':');
        string[] parts = t.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2) return "";
        if (!double.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double w) ||
            !double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double h))
            return "";
        if (w <= 0 || h <= 0) return "";
        double ratio = w / h;
        if (ratio < 0.25 || ratio > 4.0) return "";
        // 整数写法去掉小数尾巴
        string ws = w == Math.Floor(w) ? ((long)w).ToString() : parts[0].Trim();
        string hs = h == Math.Floor(h) ? ((long)h).ToString() : parts[1].Trim();
        return $"{ws}:{hs}";
    }

    /// <summary>
    /// 在给定格子里放一个指定宽高比的最大矩形并居中（固定比例用）。
    /// ratio 非法或格子非法时原样返回格子。
    /// </summary>
    public static Rectangle FitRatio(Rectangle cell, double ratio)
    {
        if (ratio <= 0 || cell.Width <= 0 || cell.Height <= 0) return cell;

        int w = cell.Width;
        int h = (int)Math.Round(cell.Width / ratio);
        if (h > cell.Height)
        {
            h = cell.Height;
            w = (int)Math.Round(cell.Height * ratio);
        }
        w = Math.Clamp(w, 1, cell.Width);
        h = Math.Clamp(h, 1, cell.Height);
        int x = cell.X + (cell.Width - w) / 2;
        int y = cell.Y + (cell.Height - h) / 2;
        return new Rectangle(x, y, w, h);
    }

    private static readonly Regex IndexToken = new(@"\{index(?::(0+))?\}", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// 展开标题模板：{name} = 程序名（不含扩展名），{index} / {index:00} = 实例序号。
    /// 模板为空时返回空串（调用方据此决定不改标题）。
    /// </summary>
    public static string FormatTitle(string? template, string exeStem, int index)
    {
        if (string.IsNullOrWhiteSpace(template)) return "";
        string s = template.Replace("{name}", exeStem ?? "", StringComparison.OrdinalIgnoreCase);
        s = IndexToken.Replace(s, m =>
        {
            string fmt = m.Groups[1].Success ? m.Groups[1].Value : "";
            return index.ToString(fmt);
        });
        return s.Trim();
    }
}
