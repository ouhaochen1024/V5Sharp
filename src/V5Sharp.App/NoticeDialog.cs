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
    private readonly GlassCheck? _chkOption;

    private readonly bool _hasCancel;
    private readonly bool _optionMode;
    private readonly bool _defaultConfirm;
    private readonly DialogResult _confirmResult;
    private readonly DialogResult _btnCancelResult;
    private readonly DialogResult _dismissResult;
    private readonly int _pad, _cardPad, _iconSize, _iconGap, _cardH, _btnH, _btnGap, _optionH;

    private NoticeDialog(string title, string message, NoticeKind kind,
                         string confirmText, string? cancelText, bool danger, bool defaultConfirm,
                         string? optionText = null, bool optionDefault = false)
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
        _optionH = S(24);
        _optionMode = optionText is not null;

        // 正文宽度按内容自适应：短句用窄框，长句/多行限制在 380 以内换行
        int natural = 0;
        foreach (string line in message.Replace("\r\n", "\n").Split('\n'))
            natural = Math.Max(natural, Theme.MeasureWidth(line, Theme.FontUI));
        int textW = Math.Clamp(natural + S(4), S(230), S(380));
        int textH = Math.Max(S(22), Theme.MeasureWrappedHeight(message, Theme.FontUI, textW));
        int contentH = Math.Max(_iconSize, textH);
        _cardH = _cardPad * 2 + contentH;

        int dialogW = _pad * 2 + _cardPad * 2 + _iconSize + _iconGap + textW;
        if (_optionMode)
        {
            int optionW = S(18) + S(8) + Theme.MeasureWidth(optionText!, Theme.FontSmall) + S(4);
            dialogW = Math.Max(dialogW, _pad * 2 + S(4) + optionW);
        }
        int buttonY = TitleBarHeight + S(10) + _cardH +
                      (_optionMode ? S(12) + _optionH + S(12) : S(14));
        ClientSize = new Size(dialogW, buttonY + _btnH + S(16));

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
        _btnCancelResult = _optionMode ? DialogResult.No : DialogResult.Cancel;
        _dismissResult = _hasCancel ? DialogResult.Cancel : DialogResult.OK;

        _btnPrimary.Text = confirmText;
        _btnPrimary.Variant = danger ? GlassButton.Kind.Danger : GlassButton.Kind.Primary;
        _btnPrimary.Font = danger ? Theme.FontSmallMedium : Theme.FontMedium;
        _btnPrimary.Click += (_, _) => Finish(_confirmResult);

        _btnCancel.Text = cancelText ?? "";
        _btnCancel.Variant = GlassButton.Kind.Secondary;
        _btnCancel.Font = Theme.FontSmallMedium;
        _btnCancel.Visible = _hasCancel;
        _btnCancel.Click += (_, _) => Finish(_btnCancelResult);

        _card.Controls.Add(_icon);
        _card.Controls.Add(_lblMessage);
        Controls.Add(_card);
        if (_optionMode)
        {
            _chkOption = new GlassCheck
            {
                Text = optionText!,
                Checked = optionDefault,
                BoxSize = S(18),
                Gap = S(8),
                Font = Theme.FontSmall,
                ForeColor = Theme.TextSecondary,
            };
            Controls.Add(_chkOption);
        }
        Controls.Add(_btnPrimary);
        Controls.Add(_btnCancel);
        LayoutAll();
    }

    /// <summary>带勾选项时，用户在关闭前最后看到的勾选状态。</summary>
    public bool OptionChecked => _chkOption?.Checked ?? false;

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

    /// <summary>
    /// 「是 / 否」确认框 + 一个默认勾选的记住选项；返回 Yes=是、No=否、Cancel=直接关闭/Esc
    /// （调用方据此保持原状，避免把"关掉弹窗"误当成"否"）。<paramref name="optionChecked"/>
    /// 返回用户最终是否勾选了记住选项。
    /// </summary>
    public static DialogResult YesNoWithOption(IWin32Window? owner, string title, string message,
                                               string optionText, bool optionDefault,
                                               out bool optionChecked, string yesText = "是", string noText = "否")
    {
        using var dlg = new NoticeDialog(title, message, NoticeKind.Question,
                                         yesText, noText, false, true, optionText, optionDefault);
        var r = owner is null ? dlg.ShowDialog() : dlg.ShowDialog(owner);
        optionChecked = dlg.OptionChecked;
        return r;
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

        if (_chkOption is not null)
        {
            int optY = cardY + _cardH + S(12);
            _chkOption.SetBounds(_pad + S(4), optY, Math.Max(S(60), ClientSize.Width - _pad * 2 - S(8)), _optionH);
        }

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
            Finish(_dismissResult);
            return;
        }
        if (e.KeyCode == Keys.Enter)
        {
            e.Handled = true;
            Finish(_hasCancel && !_defaultConfirm ? _btnCancelResult : _confirmResult);
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // 点标题栏关闭按钮时也要给出明确结果：单按钮 = 确定，双按钮 = 取消
        if (DialogResult == DialogResult.None)
            DialogResult = _dismissResult;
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

/// <summary>对话框里的自绘复选框：圆角方框 + 勾选标记 + 右侧文字，整行可点击。</summary>
internal sealed class GlassCheck : Control
{
    private bool _checked;

    public event EventHandler? CheckedChanged;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public int BoxSize { get; set; } = 18;
    public int Gap { get; set; } = 8;

    public GlassCheck()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        TabStop = false;
    }

    protected override void OnClick(EventArgs e)
    {
        Checked = !Checked;
        base.OnClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            Checked = !Checked;
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float box = Math.Min(BoxSize, Math.Max(8, Height - 2));
        float by = (Height - box) / 2f;
        var rect = new RectangleF(0.5f, by + 0.5f, box - 1f, box - 1f);
        float radius = Math.Max(3f, box * 0.24f);

        if (_checked)
        {
            using var path = Theme.RoundRect(rect, radius);
            using var fill = new SolidBrush(Theme.Accent);
            g.FillPath(fill, path);
        }
        else
        {
            using var path = Theme.RoundRect(rect, radius);
            using var fill = new SolidBrush(Theme.FieldFill);
            g.FillPath(fill, path);
            using var pen = new Pen(Theme.FieldBorder, 1f);
            g.DrawPath(pen, path);
        }

        if (_checked)
        {
            float cx = rect.X + rect.Width / 2f;
            float cy = rect.Y + rect.Height / 2f;
            float s = rect.Width / 18f;
            using var pen = new Pen(Color.White, 2f * s)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            g.DrawLines(pen, new[]
            {
                new PointF(cx - 4.6f * s, cy + 0.2f * s),
                new PointF(cx - 1.4f * s, cy + 3.6f * s),
                new PointF(cx + 4.8f * s, cy - 3.6f * s)
            });
        }

        int textX = (int)Math.Ceiling(box + Gap);
        Theme.DrawText(g, Text, Font, ForeColor,
            new Rectangle(textX, 0, Math.Max(0, Width - textX), Height),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
    }
}
