using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace V5Sharp.App;

/// <summary>
/// 无边框窗体：自绘浅色底 + 半透明液态玻璃外框、自绘标题栏、支持拖动/缩放/最大化。
/// 内部一律扁平化（Clash 风格），只有最外圈保留玻璃质感。
/// </summary>
public class GlassForm : Form
{
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_NCLBUTTONDOWN = 0x00A1;

    private const int HTCLIENT = 1;
    private const int HTCAPTION = 2;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;

    private const int ResizeBorder = 6;
    private const float FrameRadius = 12f;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private Bitmap? _wallpaper;
    /// <summary>当前背景位图对应的高度（背景只按高度变化，宽度靠横向拉伸）</summary>
    private int _wallpaperH = -1;
    private Rectangle _btnMin, _btnPin, _btnClose, _btnAction;
    private int _hoverButton = -1;
    private bool _hoverAction;

    /// <summary>左上角标识的字重：仅在内嵌图标取不到时兜底，缓存避免每帧 new Font 泄漏</summary>
    private static Font? _brandFont;
    private static Font BrandFont => _brandFont ??= new Font(Theme.FontUI.FontFamily, 8f, FontStyle.Bold);

    /// <summary>按目标像素尺寸缓存的应用图标帧，避免每帧解码 ico</summary>
    private static readonly Dictionary<int, Image?> _brandIcons = new();

    /// <summary>
    /// 取指定像素尺寸的图标帧。ico 里本来就有 16/20/24/32/40/48/64/128/256 各帧，
    /// 按目标尺寸挑对应的那一帧，绘制时就是 1:1，不会因为缩放发糊。
    /// </summary>
    private static Image? BrandIcon(int px)
    {
        if (_brandIcons.TryGetValue(px, out var cached)) return cached;

        Image? img = null;
        try
        {
            using Stream? s = typeof(GlassForm).Assembly.GetManifestResourceStream("app.ico");
            if (s is not null)
            {
                using var ico = new Icon(s, new Size(px, px));
                img = ico.ToBitmap();
            }
        }
        catch { /* 取不到就退回纯色方块 */ }

        _brandIcons[px] = img;
        return img;
    }

    private string _titleText = "V5Sharp";

    public string TitleText
    {
        get => _titleText;
        set { _titleText = value; Text = value; }   // 同步窗口标题，任务栏/Alt-Tab 才正常
    }

    public string SubtitleText { get; set; } = "";

    private int _titleBarHeight = -1;
    /// <summary>标题栏高度：不显式指定时按 DPI 缩放，与界面其余尺寸保持一致</summary>
    public int TitleBarHeight
    {
        get => _titleBarHeight > 0 ? _titleBarHeight : S(56);
        set => _titleBarHeight = value;
    }

    /// <summary>标题栏右侧的胶囊入口文字（如「官方」），为空则不显示</summary>
    public string TitleActionText { get; set; } = "";

    /// <summary>是否显示标题栏的最小化按钮（固定尺寸的对话框通常关掉）</summary>
    public bool ShowMinimizeButton { get; set; } = true;

    /// <summary>是否显示标题栏的置顶图钉（对话框通常关掉）</summary>
    public bool ShowPinButton { get; set; } = true;

    /// <summary>是否允许拖边框缩放、双击标题栏最大化（固定尺寸对话框关掉）</summary>
    public bool Resizable { get; set; } = true;

    /// <summary>标题栏胶囊被点击时触发</summary>
    public event EventHandler? TitleActionClicked;

    /// <summary>是否置顶：标题栏右上角的图钉按钮控制</summary>
    public bool Pinned
    {
        get => TopMost;
        set
        {
            if (TopMost == value) return;
            TopMost = value;
            PinChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>置顶状态变化后触发（用于写回配置）</summary>
    public event EventHandler? PinChanged;

    /// <summary>按显示器 DPI 缩放设计尺寸</summary>
    protected int S(int v) => (int)Math.Round(v * DeviceDpi / 96f);

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x20000;   // CS_DROPSHADOW
            return cp;
        }
    }

    public GlassForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.WindowTop;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw, true);
        Font = Theme.FontUI;
        Text = _titleText;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int round = 2;   // DWMWCP_ROUND
            DwmSetWindowAttribute(Handle, 33 /*DWMWA_WINDOW_CORNER_PREFERENCE*/, ref round, sizeof(int));
        }
        catch { /* Win10 不支持，忽略 */ }
        UpdateMaximizedBounds();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // 背景按高度缓存，宽度靠横向拉伸，所以纯横向缩放不需要重建
        UpdateMaximizedBounds();
        Invalidate();
    }

    private void UpdateMaximizedBounds()
    {
        var screen = Screen.FromControl(this);
        if (screen is not null) MaximizedBounds = screen.WorkingArea;
    }

    // ==================== 背景 ====================

    /// <summary>
    /// 纯浅灰底：和 Clash 一样几乎无色彩，只有极轻微的垂直明暗过渡，
    /// 让白色卡片浮得起来，又不会显得花。
    ///
    /// 缓存的是 1×高 的竖向渐变条，绘制时横向拉伸：竖向渐变每一行都是同色，
    /// 拉伸后与整幅位图完全等价，却把每次缩放要分配的 4MB 降到几 KB。
    /// </summary>
    private void EnsureWallpaper()
    {
        if (_wallpaper is not null && _wallpaperH == Height) return;
        if (Width <= 0 || Height <= 0) return;

        _wallpaper?.Dispose();
        var bmp = new Bitmap(1, Height);
        using (var g = Graphics.FromImage(bmp))
        using (var bg = new LinearGradientBrush(
                   new Rectangle(0, 0, 1, Height), Theme.WindowTop, Theme.WindowBottom, 90f))
            g.FillRectangle(bg, 0, 0, 1, Height);

        _wallpaper = bmp;
        _wallpaperH = Height;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        EnsureWallpaper();
        if (_wallpaper is null) { e.Graphics.Clear(BackColor); return; }

        // TileFlipXY：1px 宽的图横向放大时，边缘按镜像取样，不会在左右两侧留下渐变接缝
        using var attr = new ImageAttributes();
        attr.SetWrapMode(WrapMode.TileFlipXY);
        e.Graphics.DrawImage(_wallpaper, new Rectangle(0, 0, Width, Height),
                             0, 0, _wallpaper.Width, _wallpaper.Height, GraphicsUnit.Pixel, attr);
    }

    // ==================== 前景 ====================

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        LayoutTitleButtons();

        // 最外圈：半透明液态玻璃边框（唯一的玻璃元素）。
        // 这些效果只影响边缘一圈，把绘制裁剪到外框带内，GDI+ 不必为整窗（上百万像素）
        // 做路径渐变填充 —— 拖动缩放时的绘制开销能降到十分之一左右。
        var state = g.Save();
        using (var band = BuildFrameBand(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f)))
            g.SetClip(band, CombineMode.Intersect);

        Theme.PaintWindowFrame(g,
            new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), FrameRadius);

        g.Restore(state);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // 标题栏与应用标识：直接用程序图标，和 exe / 任务栏保持同一张
        int markSize = S(32);
        var mark = new Rectangle(S(20), (TitleBarHeight - markSize) / 2, markSize, markSize);
        var icon = BrandIcon(markSize);
        if (icon is not null)
        {
            if (icon.Width == mark.Width && icon.Height == mark.Height)
            {
                g.DrawImageUnscaled(icon, mark.Location);
            }
            else
            {
                var oldMode = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(icon, mark);
                g.InterpolationMode = oldMode;
            }
        }
        else
        {
            using (var p = Theme.RoundRect(mark, S(8)))
            using (var b = new SolidBrush(Theme.Accent))
                g.FillPath(b, p);
            Theme.DrawText(g, "V5", BrandFont, Color.White,
                           mark, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        int textX = mark.Right + S(10);
        // 标题宽度只让到右侧按钮/胶囊的实际左边界，不再按固定 220 预留：
        // 窄对话框（如通知框）里固定预留会把标题截断。
        int buttonsLeft = _btnClose.IsEmpty ? Width : _btnClose.Left;
        if (!_btnPin.IsEmpty) buttonsLeft = Math.Min(buttonsLeft, _btnPin.Left);
        if (!_btnMin.IsEmpty) buttonsLeft = Math.Min(buttonsLeft, _btnMin.Left);
        if (!_btnAction.IsEmpty) buttonsLeft = Math.Min(buttonsLeft, _btnAction.Left);
        int titleW = Math.Max(S(40), buttonsLeft - textX - S(12));
        bool hasSub = !string.IsNullOrEmpty(SubtitleText);
        // 只有一行标题时垂直居中，不然标题会贴着上沿、下面空一条
        int titleY = hasSub ? S(9) : (TitleBarHeight - S(22)) / 2;
        Theme.DrawText(g, TitleText, Theme.FontTitle, Theme.TextPrimary,
                       new Rectangle(textX, titleY, titleW, S(22)));
        if (hasSub)
            Theme.DrawText(g, SubtitleText, Theme.FontSmall, Theme.TextMuted,
                           new Rectangle(textX + 1, S(31), titleW, S(18)));

        DrawTitleAction(g);

        if (!_btnMin.IsEmpty) DrawChromeButton(g, _btnMin, 0);
        if (!_btnPin.IsEmpty) DrawChromeButton(g, _btnPin, 1);
        DrawChromeButton(g, _btnClose, 2);
    }

    /// <summary>
    /// 外框带：整窗矩形减去向内收 <see cref="FrameBand"/> 的矩形。
    /// 液态玻璃的透镜渐变、底部内阴影、描边全部落在这一圈里，带外像素本来就是全透明。
    /// </summary>
    private static Region BuildFrameBand(RectangleF full)
    {
        const float FrameBand = 72f;
        var band = new Region();
        band.MakeEmpty();
        band.Union(full);

        float inX = full.X + FrameBand;
        float inY = full.Y + FrameBand;
        float inW = full.Width - FrameBand * 2;
        float inH = full.Height - FrameBand * 2;
        if (inW > 0 && inH > 0)
            band.Exclude(new RectangleF(inX, inY, inW, inH));

        return band;
    }

    private void LayoutTitleButtons()
    {
        int size = S(30);
        int y = (TitleBarHeight - size) / 2;
        int right = Width - S(18);
        _btnClose = new Rectangle(right - size, y, size, size);
        int leftMost = _btnClose.Left;

        if (ShowPinButton)
        {
            _btnPin = new Rectangle(leftMost - size - S(6), y, size, size);
            leftMost = _btnPin.Left;
        }
        else _btnPin = Rectangle.Empty;

        if (ShowMinimizeButton)
        {
            _btnMin = new Rectangle(leftMost - size - S(6), y, size, size);
            leftMost = _btnMin.Left;
        }
        else _btnMin = Rectangle.Empty;

        // 标题栏胶囊入口：放在剩余按钮的左侧，宽度按文字自适应
        if (!string.IsNullOrEmpty(TitleActionText))
        {
            int textW = Theme.MeasureWidth(TitleActionText, Theme.FontSmall);
            int h = S(26);
            int w = textW + S(34);          // 文字 + 左侧图标 + 内边距
            int x = leftMost - S(16) - w;
            int cy = (TitleBarHeight - h) / 2;
            _btnAction = new Rectangle(x, cy, w, h);
        }
        else
        {
            _btnAction = Rectangle.Empty;
        }
    }

    /// <summary>绘制标题栏右侧的胶囊入口（默认「官方」）：浅蓝底 + 细蓝边</summary>
    private void DrawTitleAction(Graphics g)
    {
        if (_btnAction.IsEmpty || string.IsNullOrEmpty(TitleActionText)) return;

        var r = _btnAction;
        bool hover = _hoverAction;

        var fill = hover ? Color.FromArgb(219, 233, 255) : Theme.AccentSoft;

        // 纯 tinted 胶囊，不描边：Apple 的二次按钮靠底色区分层级，不靠一圈线
        using (var p = Theme.RoundRect(r, r.Height / 2f))
        using (var b = new SolidBrush(fill))
            g.FillPath(b, p);

        var fg = hover ? Theme.AccentPress : Theme.Accent;

        // 地球小图标
        float cx = r.Left + 15, cy = r.Y + r.Height / 2f, rad = 5.6f;
        using (var pen = new Pen(fg, 1.1f))
        {
            g.DrawEllipse(pen, cx - rad, cy - rad, rad * 2, rad * 2);
            g.DrawLine(pen, cx - rad, cy, cx + rad, cy);
            g.DrawEllipse(pen, cx - rad / 2.2f, cy - rad, rad / 1.1f, rad * 2);
        }

        Theme.DrawText(g, TitleActionText, Theme.FontSmall, fg,
                       new Rectangle(r.Left + 24, r.Y, r.Width - 24, r.Height),
                       TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private void DrawChromeButton(Graphics g, Rectangle r, int kind)
    {
        bool hover = _hoverButton == kind;
        bool close = kind == 2;
        bool pinOn = kind == 1 && TopMost;

        if (close || !pinOn)
        {
            if (hover)
            {
                using var p = Theme.RoundRect(r, 6);
                using var b = new SolidBrush(close ? Theme.Danger : Theme.ControlHover);
                g.FillPath(b, p);
            }
        }
        else if (hover)
        {
            // 置顶态：悬停时用淡蓝底，和"已激活"呼应
            using var p = Theme.RoundRect(r, 6);
            using var b = new SolidBrush(Theme.AccentSoft);
            g.FillPath(b, p);
        }

        var color = hover && close ? Color.White : Theme.TextSecondary;
        using var pen = new Pen(color, 1.2f);

        int cx = r.X + r.Width / 2;
        int cy = r.Y + r.Height / 2;

        switch (kind)
        {
            case 0:
                g.DrawLine(pen, cx - 5, cy, cx + 5, cy);
                break;
            case 1:
                DrawPin(g, cx, cy);
                break;
            default:
                g.DrawLine(pen, cx - 4, cy - 4, cx + 4, cy + 4);
                g.DrawLine(pen, cx + 4, cy - 4, cx - 4, cy + 4);
                break;
        }
    }

    /// <summary>
    /// 标题栏的「置顶」图钉：未置顶是灰色描边，置顶后帽子和针都填成强调色。
    /// </summary>
    private void DrawPin(Graphics g, int cx, int cy)
    {
        bool on = TopMost;
        var color = on ? Theme.Accent : Theme.TextSecondary;

        using var pen = new Pen(color, 1.2f);
        using var brush = new SolidBrush(color);

        if (on) g.FillRectangle(brush, cx - 4, cy - 5, 8, 6);

        g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy - 5);   // 帽顶
        g.DrawLine(pen, cx - 4, cy - 5, cx - 4, cy + 1);   // 左壁
        g.DrawLine(pen, cx + 4, cy - 5, cx + 4, cy + 1);   // 右壁
        g.DrawLine(pen, cx - 4, cy + 1, cx + 4, cy + 1);   // 底座
        g.DrawLine(pen, cx, cy + 1, cx, cy + 6);           // 针
    }

    // ==================== 鼠标交互 ====================

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int hover = -1;
        if (_btnClose.Contains(e.Location)) hover = 2;
        else if (!_btnPin.IsEmpty && _btnPin.Contains(e.Location)) hover = 1;
        else if (!_btnMin.IsEmpty && _btnMin.Contains(e.Location)) hover = 0;

        bool overAction = !_btnAction.IsEmpty && _btnAction.Contains(e.Location);
        if (overAction != _hoverAction)
        {
            _hoverAction = overAction;
            Invalidate(_btnAction.IsEmpty ? Rectangle.Empty :
                new Rectangle(_btnAction.X - 4, _btnAction.Y - 4, _btnAction.Width + 8, _btnAction.Height + 8));
        }

        if (hover != _hoverButton)
        {
            _hoverButton = hover;
            Cursor = hover >= 0 || overAction ? Cursors.Hand : Cursors.Default;
            Invalidate(new Rectangle(0, 0, Width, TitleBarHeight));
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hoverButton != -1 || _hoverAction)
        {
            _hoverButton = -1;
            _hoverAction = false;
            Cursor = Cursors.Default;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && e.Y < TitleBarHeight &&
            _hoverButton < 0 && (_btnAction.IsEmpty || !_btnAction.Contains(e.Location)))
        {
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, IntPtr.Zero);
            return;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (_btnClose.Contains(e.Location)) { Close(); return; }
            if (!_btnMin.IsEmpty && _btnMin.Contains(e.Location)) { OnMinimizeClicked(); return; }
            if (!_btnPin.IsEmpty && _btnPin.Contains(e.Location))
            {
                Pinned = !Pinned;
                Invalidate(new Rectangle(_btnPin.X - 4, _btnPin.Y - 4,
                                         _btnPin.Width + 8, _btnPin.Height + 8));
                return;
            }
            if (!_btnAction.IsEmpty && _btnAction.Contains(e.Location))
            {
                TitleActionClicked?.Invoke(this, EventArgs.Empty);
                return;
            }
        }
        base.OnMouseUp(e);
    }

    /// <summary>标题栏最小化按钮被点击。派生窗口可重写以改为最小化到托盘等自定义行为。</summary>
    protected virtual void OnMinimizeClicked() => WindowState = FormWindowState.Minimized;

    protected override void OnDoubleClick(EventArgs e)
    {
        if (Resizable && PointToClient(MousePosition).Y < TitleBarHeight)
        {
            WindowState = WindowState == FormWindowState.Maximized
                ? FormWindowState.Normal
                : FormWindowState.Maximized;
            return;
        }
        base.OnDoubleClick(e);
    }

    // ==================== 缩放 ====================

    protected override void WndProc(ref Message m)
    {
        if (Resizable && m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
        {
            base.WndProc(ref m);
            if ((int)m.Result != HTCLIENT) return;

            var p = PointToClient(new Point(
                (short)(m.LParam.ToInt64() & 0xFFFF),
                (short)((m.LParam.ToInt64() >> 16) & 0xFFFF)));

            bool left = p.X <= ResizeBorder;
            bool right = p.X >= ClientSize.Width - ResizeBorder;
            bool top = p.Y <= ResizeBorder;
            bool bottom = p.Y >= ClientSize.Height - ResizeBorder;

            int hit = -1;
            if (left && top) hit = HTTOPLEFT;
            else if (right && top) hit = HTTOPRIGHT;
            else if (left && bottom) hit = HTBOTTOMLEFT;
            else if (right && bottom) hit = HTBOTTOMRIGHT;
            else if (left) hit = HTLEFT;
            else if (right) hit = HTRIGHT;
            else if (top) hit = HTTOP;
            else if (bottom) hit = HTBOTTOM;

            if (hit != -1) { m.Result = hit; return; }
            return;
        }
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _wallpaper?.Dispose();
        base.Dispose(disposing);
    }
}
