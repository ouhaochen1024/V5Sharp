using System.Drawing.Drawing2D;

namespace V5Sharp.App;

/// <summary>通知框的语义类型，决定图标形状与配色。</summary>
public enum NoticeKind { Info, Success, Warning, Error, Question }

/// <summary>
/// 与主界面一致的自绘通知 / 确认框，替代系统 MessageBox：
/// 无边框圆角窗、应用图标标题栏、白卡片承载图标与正文、胶囊按钮。
/// </summary>
public sealed class NoticeDialog : GlassForm
{
    private readonly GlassPanel _card = new();
    private readonly NoticeIcon _icon = new();
    private readonly Label _lblMessage = new();
    private readonly GlassButton _btnPrimary = new();
    private readonly GlassButton _btnCancel = new();

    private readonly bool _hasCancel;
    private readonly bool _defaultConfirm;
    private readonly DialogResult _confirmResult;
    private readonly DialogResult _cancelResult;
    private readonly int _pad, _cardPad, _iconSize, _iconGap, _cardH, _btnH, _btnGap;

    private NoticeDialog(string title, string message, NoticeKind kind,
                         string confirmText, string? cancelText, bool danger, bool defaultConfirm)
    {
        TitleText = title;
        TitleBarHeight = S(46);
        ShowMinimizeButton = false;
        ShowPinButton = false;
        Resizable = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;

        _pad = S(18);
        _cardPad = S(16);
        _iconSize = S(36);
        _iconGap = S(12);
        _btnH = S(36);
        _btnGap = S(8);

        // 正文宽度按内容自适应：短句用窄框，长句/多行限制在 380 以内换行
        int natural = 0;
        foreach (string line in message.Replace("\r\n", "\n").Split('\n'))
            natural = Math.Max(natural, Theme.MeasureWidth(line, Theme.FontUI));
        int textW = Math.Clamp(natural + S(4), S(230), S(380));
        int textH = Math.Max(S(22), Theme.MeasureWrappedHeight(message, Theme.FontUI, textW));
        int contentH = Math.Max(_iconSize, textH);
        _cardH = _cardPad * 2 + contentH;

        ClientSize = new Size(_pad * 2 + _cardPad * 2 + _iconSize + _iconGap + textW,
                              TitleBarHeight + S(10) + _cardH + S(14) + _btnH + S(16));

        _card.Radius = 14;
        _icon.Kind = kind;

        _lblMessage.Text = message;
        _lblMessage.Font = Theme.FontUI;
        _lblMessage.ForeColor = Theme.TextPrimary;
        _lblMessage.BackColor = Color.Transparent;
        _lblMessage.AutoSize = false;
        _lblMessage.UseMnemonic = false;
        _lblMessage.TextAlign = ContentAlignment.MiddleLeft;

        _hasCancel = cancelText is not null;
        _defaultConfirm = defaultConfirm;
        _confirmResult = _hasCancel ? DialogResult.Yes : DialogResult.OK;
        _cancelResult = _hasCancel ? DialogResult.Cancel : DialogResult.OK;

        _btnPrimary.Text = confirmText;
        _btnPrimary.Variant = danger ? GlassButton.Kind.Danger : GlassButton.Kind.Primary;
        _btnPrimary.Font = danger ? Theme.FontSmallMedium : Theme.FontMedium;
        _btnPrimary.Click += (_, _) => Finish(_confirmResult);

        _btnCancel.Text = cancelText ?? "";
        _btnCancel.Variant = GlassButton.Kind.Secondary;
        _btnCancel.Font = Theme.FontSmallMedium;
        _btnCancel.Visible = _hasCancel;
        _btnCancel.Click += (_, _) => Finish(_cancelResult);

        _card.Controls.Add(_icon);
        _card.Controls.Add(_lblMessage);
        Controls.Add(_card);
        Controls.Add(_btnPrimary);
        Controls.Add(_btnCancel);
        LayoutAll();
    }

    // ============================== 静态入口 ==============================

    public static DialogResult Info(IWin32Window? owner, string title, string message)
        => ShowCore(owner, title, message, NoticeKind.Info, "确定", null, false, true);

    public static DialogResult Warn(IWin32Window? owner, string title, string message)
        => ShowCore(owner, title, message, NoticeKind.Warning, "确定", null, false, true);

    public static DialogResult Error(IWin32Window? owner, string title, string message)
        => ShowCore(owner, title, message, NoticeKind.Error, "确定", null, false, true);

    /// <summary>
    /// 确认框。默认焦点在「取消」时（如危险删除），Enter 也会走取消，避免误触。
    /// </summary>
    public static bool Confirm(IWin32Window? owner, string title, string message,
                               string confirmText = "确定", bool danger = false, bool defaultConfirm = true)
    {
        var r = ShowCore(owner, title, message,
                         danger ? NoticeKind.Warning : NoticeKind.Question,
                         confirmText, "取消", danger, defaultConfirm);
        return r == DialogResult.Yes;
    }

    private static DialogResult ShowCore(IWin32Window? owner, string title, string message,
                                         NoticeKind kind, string confirmText, string? cancelText,
                                         bool danger, bool defaultConfirm)
    {
        using var dlg = new NoticeDialog(title, message, kind, confirmText, cancelText, danger, defaultConfirm);
        return owner is null ? dlg.ShowDialog() : dlg.ShowDialog(owner);
    }

    // ============================== 布局与交互 ==============================

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_card is null) return;
        LayoutAll();
    }

    private void LayoutAll()
    {
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

        int cardW = ClientSize.Width - _pad * 2;
        int cardY = TitleBarHeight + S(10);
        _card.SetBounds(_pad, cardY, cardW, _cardH);

        int contentH = _cardH - _cardPad * 2;
        int iconY = _cardPad + Math.Max(0, (contentH - _iconSize) / 2);
        _icon.SetBounds(_cardPad, iconY, _iconSize, _iconSize);

        int textX = _cardPad + _iconSize + _iconGap;
        int textW = Math.Max(S(40), _card.Width - textX - _cardPad);
        _lblMessage.SetBounds(textX, _cardPad, textW, contentH);

        int btnY = ClientSize.Height - S(16) - _btnH;
        int right = ClientSize.Width - _pad;
        int pw = FitWidth(_btnPrimary);
        _btnPrimary.SetBounds(right - pw, btnY, pw, _btnH);
        if (_hasCancel)
        {
            int cw = FitWidth(_btnCancel);
            _btnCancel.SetBounds(right - pw - _btnGap - cw, btnY, cw, _btnH);
        }
    }

    private int FitWidth(GlassButton btn)
    {
        int tw = Theme.MeasureWidth(btn.Text, btn.Font);
        return Math.Max(S(76), tw + S(34));
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        var focus = _hasCancel && !_defaultConfirm ? _btnCancel : _btnPrimary;
        focus.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            Finish(_hasCancel ? _cancelResult : _confirmResult);
            return;
        }
        if (e.KeyCode == Keys.Enter)
        {
            e.Handled = true;
            Finish(_hasCancel && !_defaultConfirm ? _cancelResult : _confirmResult);
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // 点标题栏关闭按钮时也要给出明确结果：单按钮 = 确定，双按钮 = 取消
        if (DialogResult == DialogResult.None)
            DialogResult = _hasCancel ? _cancelResult : _confirmResult;
        base.OnFormClosing(e);
    }

    private void Finish(DialogResult result)
    {
        DialogResult = result;
        Close();
    }
}

/// <summary>
/// 通知图标：浅色圆形底 + 自绘矢量符号，不使用系统 MessageBox 的位图图标。
/// </summary>
internal sealed class NoticeIcon : Control
{
    private static readonly Font QuestionFont =
        new(Theme.FontUI.FontFamily, 12f, FontStyle.Bold, GraphicsUnit.Point);

    private NoticeKind _kind = NoticeKind.Info;

    public NoticeKind Kind
    {
        get => _kind;
        set { _kind = value; Invalidate(); }
    }

    public NoticeIcon()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        (Color bg, Color fg) = _kind switch
        {
            NoticeKind.Warning => (Color.FromArgb(255, 244, 229), Theme.WarnText),
            NoticeKind.Error => (Theme.DangerSoft, Theme.Danger),
            NoticeKind.Success => (Color.FromArgb(233, 248, 237), Theme.SuccessText),
            NoticeKind.Question => (Theme.AccentSoft, Theme.Accent),
            _ => (Theme.AccentSoft, Theme.Accent)
        };

        float d = Math.Min(Width, Height) - 1f;
        if (d <= 4f) return;
        var circle = new RectangleF((Width - d) / 2f, (Height - d) / 2f, d, d);
        using (var b = new SolidBrush(bg))
            g.FillEllipse(b, circle);

        float cx = Width / 2f;
        float cy = Height / 2f;
        float u = d / 36f;

        if (_kind == NoticeKind.Question)
        {
            Theme.DrawText(g, "?", QuestionFont, fg, ClientRectangle,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        using var pen = new Pen(fg, 2.6f * u)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        using var brush = new SolidBrush(fg);

        switch (_kind)
        {
            case NoticeKind.Warning:
                g.DrawLine(pen, cx, cy - 9f * u, cx, cy + 2f * u);
                g.FillEllipse(brush, cx - 1.9f * u, cy + 6.1f * u, 3.8f * u, 3.8f * u);
                break;

            case NoticeKind.Error:
                g.DrawLine(pen, cx - 6f * u, cy - 6f * u, cx + 6f * u, cy + 6f * u);
                g.DrawLine(pen, cx + 6f * u, cy - 6f * u, cx - 6f * u, cy + 6f * u);
                break;

            case NoticeKind.Success:
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - 7f * u, cy + 0.5f * u),
                    new PointF(cx - 2f * u, cy + 5.5f * u),
                    new PointF(cx + 7.5f * u, cy - 5f * u)
                });
                break;

            default:   // Info: i
                g.FillEllipse(brush, cx - 1.9f * u, cy - 9f * u, 3.8f * u, 3.8f * u);
                g.DrawLine(pen, cx, cy - 3f * u, cx, cy + 8f * u);
                break;
        }
    }
}
