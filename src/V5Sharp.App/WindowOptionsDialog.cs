using System.Diagnostics;
using System.Drawing.Drawing2D;
using V5Sharp.Core;

namespace V5Sharp.App;

/// <summary>
/// 「窗口选项」对话框：固定宽高比、高 DPI、跳过登录动画、省资源、记录启动时间、
/// 锁定窗口大小/位置、伪装模式（窗口图标）与排列复位快捷键。
/// </summary>
public sealed class WindowOptionsDialog : GlassForm
{
    private readonly WindowLayoutSettings _origin;
    private readonly string _workDir;
    private readonly AccountEnvSettings? _account;
    private readonly string[] _ratios;
    private int _ratioIndex;

    private string _iconPath;
    private string _hotkey;
    private bool _capturingHotkey;

    private readonly GlassPanel _cardView = new();
    private readonly GlassPanel _cardLock = new();
    private readonly GlassPanel _cardHotkey = new();

    private readonly Label _lblViewTitle = new();
    private readonly Label _lblRatio = new();
    private readonly Label _lblRatioHint = new();
    private readonly Label _lblHighDpi = new();
    private readonly Label _lblSkipAnim = new();
    private readonly Label _lblEco = new();
    private readonly Label _lblRecord = new();
    private readonly Label _lblViewHint = new();
    private readonly Label _lblRestoreAnimHint = new();

    private readonly Label _lblLockTitle = new();
    private readonly Label _lblLockSize = new();
    private readonly Label _lblLockPos = new();
    private readonly Label _lblDisguise = new();
    private readonly Label _lblIconPath = new();
    private readonly Label _lblLockHint = new();

    private readonly Label _lblHotkeyTitle = new();
    private readonly Label _lblHotkey = new();
    private readonly Label _lblHotkeyHint1 = new();
    private readonly Label _lblHotkeyHint2 = new();

    private readonly GlassToggle _tgRatio = new();
    private readonly GlassToggle _tgHighDpi = new();
    private readonly GlassToggle _tgSkipAnim = new();
    private readonly GlassToggle _tgEco = new();
    private readonly GlassToggle _tgRecord = new();
    private readonly GlassToggle _tgLockSize = new();
    private readonly GlassToggle _tgLockPos = new();
    private readonly GlassToggle _tgDisguise = new();

    private readonly GlassButton _btnRatio = new();
    private readonly GlassButton _btnRestoreAnim = new();
    private readonly GlassButton _btnPickIcon = new();
    private readonly GlassButton _btnClearIcon = new();
    private readonly GlassButton _btnHotkey = new();
    private readonly GlassButton _btnHotkeyClear = new();
    private readonly GlassButton _btnCancel = new();
    private readonly GlassButton _btnSave = new();

    private int _hView, _hLock, _hHotkey, _btnH;

    public WindowLayoutSettings? Result { get; private set; }

    public WindowOptionsDialog(WindowLayoutSettings current, string? workDir = null, AccountEnvSettings? account = null)
    {
        _origin = current.Clone();
        _workDir = workDir ?? "";
        _account = account?.Clone();
        _iconPath = _origin.DisguiseIcon;
        _hotkey = _origin.ResetHotkey;

        var ratios = new List<string> { "16:9", "16:10", "4:3" };
        string curRatio = WindowPlanner.NormalizeRatio(_origin.FixedRatio);
        if (curRatio.Length > 0 && !ratios.Contains(curRatio)) ratios.Insert(0, curRatio);
        _ratios = ratios.ToArray();
        _ratioIndex = curRatio.Length > 0 ? Array.IndexOf(_ratios, curRatio) : 0;

        TitleText = "窗口选项";
        ShowMinimizeButton = false;
        ShowPinButton = false;
        Resizable = false;
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        Icon = LoadIcon();

        BuildUi();
        LoadValues();

        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        int preferred = PreferredHeight();
        int maxH = wa.Height - S(40);
        ClientSize = new Size(S(620), Math.Min(preferred, Math.Max(S(480), maxH)));
        LayoutAll();
    }

    private static Icon? LoadIcon()
    {
        try
        {
            using Stream? s = typeof(WindowOptionsDialog).Assembly.GetManifestResourceStream("app.ico");
            return s is null ? null : new Icon(s);
        }
        catch { return null; }
    }

    // ============================== 构建界面 ==============================

    private void BuildUi()
    {
        _cardView.Radius = 14;
        _cardLock.Radius = 14;
        _cardHotkey.Radius = 14;

        Style(_lblViewTitle, "画面与启动", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblRatio, "固定宽高比", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblRatioHint, "开启后按所选比例把窗口放进网格并居中；点右侧按钮切换比例", Theme.FontSmall, Theme.TextMuted);
        Style(_lblHighDpi, "高 DPI 清晰显示", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblSkipAnim, "跳过登录动画", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblEco, "省资源模式", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblRecord, "记录启动时间", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblViewHint, "高DPI 给目标进程加 HIGHDPIAWARE；省资源把非前台实例降为 BelowNormal 优先级", Theme.FontSmall, Theme.TextMuted);
        Style(_lblRestoreAnimHint, "把阴阳师 clientconfig 还原为改动前的备份", Theme.FontSmall, Theme.TextMuted);

        Style(_lblLockTitle, "锁定与伪装", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblLockSize, "锁定窗口大小", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblLockPos, "锁定位置", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblDisguise, "伪装模式", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblIconPath, "", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblLockHint, "锁定后窗口被移动/缩放会自动还原；伪装只替换任务栏与 Alt-Tab 图标", Theme.FontSmall, Theme.TextMuted);

        Style(_lblHotkeyTitle, "排列复位快捷键", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblHotkey, "当前快捷键", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblHotkeyHint1, "点击按钮后直接按下组合键：需包含 Ctrl / Alt / Win 之一，支持字母、数字、F1–F12", Theme.FontSmall, Theme.TextMuted);
        Style(_lblHotkeyHint2, "全局生效：立即把运行中的实例重新按当前布局排列（未运行时忽略）", Theme.FontSmall, Theme.TextMuted);

        _btnRatio.Variant = GlassButton.Kind.Secondary;
        _btnRatio.Radius = 10f;
        _btnRatio.Font = Theme.FontSmallMedium;
        _btnRatio.Click += (_, _) =>
        {
            _ratioIndex = (_ratioIndex + 1) % _ratios.Length;
            UpdateRatioText();
        };

        _btnRestoreAnim.Text = "恢复登录动画设置";
        SetupButton(_btnRestoreAnim, GlassButton.Kind.Secondary, RestoreLoginAnimation);
        _btnPickIcon.Text = "选择图标…";
        SetupButton(_btnPickIcon, GlassButton.Kind.Secondary, PickIcon);
        _btnClearIcon.Text = "系统默认图标";
        SetupButton(_btnClearIcon, GlassButton.Kind.Ghost, () =>
        {
            _iconPath = "";
            UpdateIconLabel();
        });

        _btnHotkey.Variant = GlassButton.Kind.Secondary;
        _btnHotkey.Font = Theme.FontSmallMedium;
        _btnHotkey.Click += (_, _) => ToggleHotkeyCapture();
        _btnHotkeyClear.Text = "清除";
        SetupButton(_btnHotkeyClear, GlassButton.Kind.Ghost, () =>
        {
            _capturingHotkey = false;
            _hotkey = "";
            UpdateHotkeyText();
        });

        _btnCancel.Text = "取消";
        SetupButton(_btnCancel, GlassButton.Kind.Secondary, () => { DialogResult = DialogResult.Cancel; Close(); });
        _btnSave.Text = "保存";
        SetupButton(_btnSave, GlassButton.Kind.Primary, Commit);

        _cardView.Controls.AddRange(new Control[]
        {
            _lblViewTitle, _lblRatio, _tgRatio, _btnRatio, _lblRatioHint,
            _lblHighDpi, _tgHighDpi, _lblSkipAnim, _tgSkipAnim,
            _lblEco, _tgEco, _lblRecord, _tgRecord,
            _lblViewHint, _btnRestoreAnim, _lblRestoreAnimHint
        });
        _cardLock.Controls.AddRange(new Control[]
        {
            _lblLockTitle, _lblLockSize, _tgLockSize, _lblLockPos, _tgLockPos,
            _lblDisguise, _tgDisguise, _btnPickIcon, _lblIconPath, _btnClearIcon, _lblLockHint
        });
        _cardHotkey.Controls.AddRange(new Control[]
        {
            _lblHotkeyTitle, _lblHotkey, _btnHotkey, _btnHotkeyClear, _lblHotkeyHint1, _lblHotkeyHint2
        });

        Controls.AddRange(new Control[] { _cardView, _cardLock, _cardHotkey, _btnCancel, _btnSave });
    }

    private static void Style(Label label, string text, Font font, Color color)
    {
        label.Text = text;
        label.Font = font;
        label.ForeColor = color;
        label.BackColor = Color.Transparent;
        label.AutoSize = false;
        label.TextAlign = ContentAlignment.MiddleLeft;
    }

    private void SetupButton(GlassButton btn, GlassButton.Kind kind, Action onClick)
    {
        btn.Variant = kind;
        btn.Font = kind == GlassButton.Kind.Primary ? Theme.FontMedium : Theme.FontSmallMedium;
        btn.Click += (_, _) => onClick();
    }

    private void LoadValues()
    {
        _tgRatio.Checked = _origin.FixedRatio.Length > 0;
        _tgHighDpi.Checked = _origin.HighDpi;
        _tgSkipAnim.Checked = _origin.SkipLoginAnimation;
        _tgEco.Checked = _origin.EcoMode;
        _tgRecord.Checked = _origin.RecordLaunchTime;
        _tgLockSize.Checked = _origin.LockWindowSize;
        _tgLockPos.Checked = _origin.LockPosition;
        _tgDisguise.Checked = _origin.Disguise;
        UpdateRatioText();
        UpdateIconLabel();
        UpdateHotkeyText();
    }

    private void UpdateRatioText()
    {
        _btnRatio.Text = _ratios[Math.Clamp(_ratioIndex, 0, _ratios.Length - 1)];
    }

    private void UpdateIconLabel()
    {
        _lblIconPath.Text = _iconPath.Length == 0 ? "当前：系统默认图标" : "当前：" + _iconPath;
        _lblIconPath.ForeColor = _iconPath.Length == 0 ? Theme.TextMuted : Theme.TextSecondary;
        Invalidate();
    }

    private void UpdateHotkeyText()
    {
        if (_capturingHotkey)
        {
            _btnHotkey.Text = "请按下组合键…";
            return;
        }
        _btnHotkey.Text = _hotkey.Length == 0 ? "未设置（点击设置）" : _hotkey;
    }

    private void ToggleHotkeyCapture()
    {
        _capturingHotkey = !_capturingHotkey;
        UpdateHotkeyText();
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_capturingHotkey)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Escape)
            {
                _capturingHotkey = false;
                UpdateHotkeyText();
                return;
            }
            // 只按了修饰键：继续等待主键
            if (e.KeyCode is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey
                         or Keys.Menu or Keys.LMenu or Keys.RMenu
                         or Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey
                         or Keys.LWin or Keys.RWin) return;

            string chord = HotkeyParser.Compose(
                e.Control, e.Alt, e.Shift, e.Modifiers.HasFlag(Keys.LWin) || e.Modifiers.HasFlag(Keys.RWin),
                e.KeyValue);
            if (chord.Length == 0)
            {
                _btnHotkey.Text = "需要 Ctrl/Alt/Win + 按键";
                return;
            }
            _hotkey = chord;
            _capturingHotkey = false;
            UpdateHotkeyText();
            return;
        }
        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }
        base.OnKeyDown(e);
    }

    private void PickIcon()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "选择伪装图标（.ico / .exe / .dll）",
            Filter = "图标与程序 (*.ico;*.exe;*.dll)|*.ico;*.exe;*.dll|所有文件 (*.*)|*.*"
        };
        if (_iconPath.Length > 0 && File.Exists(_iconPath))
        {
            try { dlg.InitialDirectory = Path.GetDirectoryName(_iconPath); } catch { /* 忽略 */ }
        }
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _iconPath = dlg.FileName;
            _tgDisguise.Checked = true;
            UpdateIconLabel();
        }
    }

    private void RestoreLoginAnimation()
    {
        var r = LoginAnimationPatcher.Restore(_workDir, _account);
        MessageBox.Show(this, r.Message, "恢复登录动画设置", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ============================== 布局 ==============================

    private int PreferredHeight()
    {
        _hView = S(256);
        _hLock = S(196);
        _hHotkey = S(142);
        _btnH = S(38);
        return TitleBarHeight + S(10) + _hView + S(12) + _hLock + S(12) + _hHotkey +
               S(14) + _btnH + S(18);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        LayoutAll();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_cardView is null) return;
        LayoutAll();
    }

    private void LayoutAll()
    {
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        if (_hView == 0) PreferredHeight();

        int pad = S(18);
        int gap = S(10);
        int w = ClientSize.Width - pad * 2;
        int y = TitleBarHeight + S(10);

        _cardView.SetBounds(pad, y, w, _hView);
        LayoutViewCard();
        y += _hView + gap;

        _cardLock.SetBounds(pad, y, w, _hLock);
        LayoutLockCard();
        y += _hLock + gap;

        int btnY = ClientSize.Height - pad - _btnH;
        int hkH = Math.Max(S(120), btnY - S(14) - y);
        _cardHotkey.SetBounds(pad, y, w, hkH);
        LayoutHotkeyCard();

        int right = pad + w;
        _btnSave.SetBounds(right - FitWidth(_btnSave), btnY, FitWidth(_btnSave), _btnH);
        _btnCancel.SetBounds(right - FitWidth(_btnSave) - S(8) - FitWidth(_btnCancel), btnY, FitWidth(_btnCancel), _btnH);
    }

    private int FitWidth(GlassButton btn)
    {
        int tw = Theme.MeasureWidth(btn.Text, btn.Font);
        if (btn.Variant == GlassButton.Kind.Ghost) return Math.Max(S(40), tw + S(18));
        return Math.Max(S(64), tw + S(34));
    }

    private void LayoutPairStart(Label lbl, GlassToggle tg, int left, int y, int pairH)
    {
        int tgW = S(46), tgH = S(26);
        int lw = SizeOf(lbl).Width, lh = SizeOf(lbl).Height;
        lbl.SetBounds(left, y + (pairH - lh) / 2, lw, lh);
        tg.SetBounds(left + lw + S(10), y + (pairH - tgH) / 2, tgW, tgH);
    }

    private void LayoutPairEnd(Label lbl, GlassToggle tg, int right, int y, int pairH)
    {
        int tgW = S(46), tgH = S(26);
        int lw = SizeOf(lbl).Width, lh = SizeOf(lbl).Height;
        tg.SetBounds(right - tgW, y + (pairH - tgH) / 2, tgW, tgH);
        lbl.SetBounds(right - tgW - S(10) - lw, y + (pairH - lh) / 2, lw, lh);
    }

    private static Size SizeOf(Label l) => l.GetPreferredSize(Size.Empty);

    private void LayoutViewCard()
    {
        int p = S(18);
        int innerW = _cardView.Width - p * 2;
        int lblH = SizeOf(_lblRatio).Height;
        int y = S(14);
        int titleH = SizeOf(_lblViewTitle).Height;

        _lblViewTitle.SetBounds(p, y, innerW, titleH);
        y += titleH + S(8);

        // 固定宽高比：标签 + 开关 + 比例切换按钮
        int pairH = S(30);
        LayoutPairStart(_lblRatio, _tgRatio, p, y, pairH);
        int btnW = S(84);
        _btnRatio.SetBounds(p + innerW - btnW, y, btnW, S(32));
        y += S(32) + S(4);

        _lblRatioHint.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblRatioHint).Height));
        y += S(16) + S(8);

        // 两行两列开关
        int colGap = S(18);
        int colW = (innerW - colGap) / 2;
        int rowH = S(26);
        LayoutPairStart(_lblHighDpi, _tgHighDpi, p, y, rowH);
        LayoutPairStart(_lblSkipAnim, _tgSkipAnim, p + colW + colGap, y, rowH);
        y += rowH + S(6);
        LayoutPairStart(_lblEco, _tgEco, p, y, rowH);
        LayoutPairStart(_lblRecord, _tgRecord, p + colW + colGap, y, rowH);
        y += rowH + S(8);

        _lblViewHint.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblViewHint).Height));
        y += S(16) + S(8);

        int rw = FitWidth(_btnRestoreAnim);
        _btnRestoreAnim.SetBounds(p, y, rw, S(32));
        _lblRestoreAnimHint.SetBounds(p + rw + S(10), y, Math.Max(S(60), innerW - rw - S(10)), S(32));
    }

    private void LayoutLockCard()
    {
        int p = S(18);
        int innerW = _cardLock.Width - p * 2;
        int y = S(14);
        int titleH = SizeOf(_lblLockTitle).Height;

        _lblLockTitle.SetBounds(p, y, innerW, titleH);
        y += titleH + S(8);

        int rowH = S(26);
        LayoutPairStart(_lblDisguise, _tgDisguise, p, y, S(32));
        int pw = FitWidth(_btnPickIcon);
        _btnPickIcon.SetBounds(p + innerW - pw, y, pw, S(32));
        y += S(32) + S(6);

        _lblIconPath.SetBounds(p, y, Math.Max(S(60), innerW - FitWidth(_btnClearIcon) - S(10)), S(30));
        _btnClearIcon.SetBounds(p + innerW - FitWidth(_btnClearIcon), y, FitWidth(_btnClearIcon), S(30));
        y += S(30) + S(8);

        LayoutPairStart(_lblLockSize, _tgLockSize, p, y, rowH);
        LayoutPairStart(_lblLockPos, _tgLockPos, p + (innerW - S(18)) / 2 + S(18), y, rowH);
        y += rowH + S(8);

        _lblLockHint.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblLockHint).Height));
    }

    private void LayoutHotkeyCard()
    {
        int p = S(18);
        int innerW = _cardHotkey.Width - p * 2;
        int y = S(14);
        int titleH = SizeOf(_lblHotkeyTitle).Height;

        _lblHotkeyTitle.SetBounds(p, y, innerW, titleH);
        y += titleH + S(8);

        int lblW = SizeOf(_lblHotkey).Width;
        int lblH = SizeOf(_lblHotkey).Height;
        int btnH = S(32);
        _lblHotkey.SetBounds(p, y + (btnH - lblH) / 2, lblW, lblH);
        int hkW = S(190);
        _btnHotkey.SetBounds(p + lblW + S(12), y, hkW, btnH);
        _btnHotkeyClear.SetBounds(p + lblW + S(12) + hkW + S(8), y, FitWidth(_btnHotkeyClear), btnH);
        y += btnH + S(8);

        _lblHotkeyHint1.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblHotkeyHint1).Height));
        y += S(16) + S(4);
        _lblHotkeyHint2.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblHotkeyHint2).Height));
    }

    // ============================== 保存 ==============================

    private void Commit()
    {
        if (_capturingHotkey)
        {
            _capturingHotkey = false;
            UpdateHotkeyText();
        }
        if (_tgDisguise.Checked && _iconPath.Length > 0 && !File.Exists(_iconPath))
        {
            MessageBox.Show(this, "伪装图标文件不存在，请重新选择或恢复系统默认图标。", "窗口选项", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (_hotkey.Length > 0 && HotkeyParser.Normalize(_hotkey).Length == 0)
        {
            MessageBox.Show(this, "复位快捷键格式无效（需要 Ctrl / Alt / Win 之一 + 字母、数字或 F1–F12）。", "窗口选项", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var s = _origin.Clone();
        s.FixedRatio = _tgRatio.Checked ? _ratios[Math.Clamp(_ratioIndex, 0, _ratios.Length - 1)] : "";
        s.HighDpi = _tgHighDpi.Checked;
        s.SkipLoginAnimation = _tgSkipAnim.Checked;
        s.EcoMode = _tgEco.Checked;
        s.RecordLaunchTime = _tgRecord.Checked;
        s.LockWindowSize = _tgLockSize.Checked;
        s.LockPosition = _tgLockPos.Checked;
        s.Disguise = _tgDisguise.Checked;
        s.DisguiseIcon = _iconPath;
        s.ResetHotkey = _hotkey;
        s.Normalize();

        Result = s;
        DialogResult = DialogResult.OK;
        Close();
    }
}
