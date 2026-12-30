using System.Drawing.Drawing2D;
using V5Sharp.Core;

namespace V5Sharp.App;

/// <summary>
/// 「窗口布局」对话框：网格排列参数、窗口标题/不透明度/音量策略、布局方案。
/// 保存后通过 <see cref="Result"/> 返回新的设置副本；<see cref="ApplyNow"/> 表示保存后立即排列一次。
/// </summary>
public sealed class LayoutDialog : GlassForm
{
    private readonly WindowLayoutSettings _origin;
    private readonly List<MonitorInfo> _monitors;
    private List<LayoutPreset> _presets;
    private int _monitorIndex;
    private readonly int _previewCount;

    private readonly LayoutPreview _preview = new();

    private readonly GlassPanel _cardGrid = new();
    private readonly GlassPanel _cardLook = new();
    private readonly GlassPanel _cardPreset = new();

    private readonly Label _lblGridTitle = new();
    private readonly Label _lblCols = new();
    private readonly Label _lblGap = new();
    private readonly Label _lblMargin = new();
    private readonly Label _lblMonitor = new();
    private readonly Label _lblGridHint = new();

    private readonly Label _lblLookTitle = new();
    private readonly Label _lblTitleTpl = new();
    private readonly Label _lblOpacity = new();
    private readonly Label _lblVolume = new();
    private readonly Label _lblAutoVolume = new();
    private readonly Label _lblKeepOne = new();
    private readonly Label _lblBgVolume = new();
    private readonly Label _lblSequential = new();
    private readonly Label _lblLookHint = new();
    private readonly Label _lblPct3 = new();

    private readonly Label _lblPresetTitle = new();
    private readonly Label _lblPresetHint = new();

    private readonly GlassInput _inCols = new();
    private readonly GlassInput _inGap = new();
    private readonly GlassInput _inMargin = new();
    private readonly GlassInput _inTitle = new();
    private readonly GlassInput _inOpacity = new();
    private readonly GlassInput _inVolume = new();
    private readonly GlassInput _inBgVolume = new();
    private readonly GlassInput _inPresetName = new();

    private readonly GlassToggle _tgAutoVolume = new();
    private readonly GlassToggle _tgKeepOne = new();
    private readonly GlassToggle _tgSequential = new();
    private readonly GlassToggle _tgAutoArrange = new();
    private readonly Label _lblAutoArrange = new();

    private readonly GlassButton _btnMonitor = new();
    private readonly GlassButton _btnSavePreset = new();
    private readonly GlassButton _btnApplyPreset = new();
    private readonly GlassButton _btnDeletePreset = new();
    private readonly GlassButton _btnPresetUp = new();
    private readonly GlassButton _btnPresetDown = new();
    private readonly GlassButton _btnPresetRename = new();
    private readonly GlassButton _btnPresetCopy = new();

    private readonly GlassButton _btnReset = new();
    private readonly GlassButton _btnCancel = new();
    private readonly GlassButton _btnSave = new();
    private readonly GlassButton _btnSaveApply = new();

    private readonly PresetList _list = new();

    private int _gridH, _lookH, _btnH;

    public WindowLayoutSettings? Result { get; private set; }
    public bool ApplyNow { get; private set; }

    public LayoutDialog(WindowLayoutSettings current, int previewCount = 2)
    {
        _origin = current.Clone();
        _monitors = WindowManager.GetMonitors();
        _monitorIndex = Math.Clamp(_origin.MonitorIndex, 0, Math.Max(0, _monitors.Count - 1));
        _presets = _origin.Presets.Select(p => p.Clone()).ToList();
        _previewCount = Math.Clamp(previewCount, 1, 32);

        TitleText = "窗口布局";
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
        ClientSize = new Size(S(620), Math.Min(preferred, Math.Max(S(420), maxH)));

        LayoutAll();
    }

    private static Icon? LoadIcon()
    {
        try
        {
            using Stream? s = typeof(LayoutDialog).Assembly.GetManifestResourceStream("app.ico");
            return s is null ? null : new Icon(s);
        }
        catch { return null; }
    }

    // ============================== 构建界面 ==============================

    private void BuildUi()
    {
        _cardGrid.Radius = 14;
        _cardLook.Radius = 14;
        _cardPreset.Radius = 14;

        Style(_lblGridTitle, "网格排列", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblAutoArrange, "启动后自动排列", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblLookTitle, "窗口外观与声音", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblPresetTitle, "布局方案", Theme.FontTitle, Theme.TextPrimary);

        Style(_lblCols, "列数", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblGap, "窗口间距 px", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblMargin, "屏幕边距 px", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblMonitor, "显示器", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblGridHint, "列数填 0 自动分列（2 个窗口 = 2 列，3~4 个 = 2 列，5~9 个 = 3 列）", Theme.FontSmall, Theme.TextMuted);

        Style(_lblTitleTpl, "窗口标题模板", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblOpacity, "窗口不透明度 %", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblVolume, "窗口音量 %", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblAutoVolume, "自动音量", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblKeepOne, "只保留一个声音", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblBgVolume, "背景音量 %", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblSequential, "顺序启动", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblLookHint, "自动音量：失焦窗口降到背景音量；只保留一个声音：其余窗口静音。", Theme.FontSmall, Theme.TextMuted);
        Style(_lblPct3, "%", Theme.FontSmall, Theme.TextMuted);

        Style(_lblPresetHint, "点选方案后应用/重命名/复制/上移下移/删除；「保存为方案」保存当前设置", Theme.FontSmall, Theme.TextMuted);

        _inCols.Placeholder = "0 自动";
        _inGap.Placeholder = "0";
        _inMargin.Placeholder = "0";
        _inTitle.Placeholder = "如 {name} {index:00}，留空不改标题";
        _inOpacity.Placeholder = "20-100";
        _inVolume.Placeholder = "0-100";
        _inBgVolume.Placeholder = "5";
        _inPresetName.Placeholder = "方案名称";

        foreach (var box in new[] { _inCols, _inGap, _inMargin, _inOpacity, _inVolume, _inBgVolume })
        {
            box.Inner.KeyPress += (_, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
            };
        }
        _inTitle.Inner.MaxLength = 128;
        _inPresetName.Inner.MaxLength = 24;
        _inPresetName.Inner.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SavePreset(); }
        };

        _btnMonitor.Variant = GlassButton.Kind.Secondary;
        _btnMonitor.Radius = 10f;
        _btnMonitor.Font = Theme.FontSmallMedium;
        _btnMonitor.Click += (_, _) => CycleMonitor();

        _btnSavePreset.Text = "保存为方案";
        SetupButton(_btnSavePreset, GlassButton.Kind.Secondary, () => SavePreset());
        _btnApplyPreset.Text = "应用";
        SetupButton(_btnApplyPreset, GlassButton.Kind.Soft, () => ApplySelectedPreset());
        _btnDeletePreset.Text = "删除";
        SetupButton(_btnDeletePreset, GlassButton.Kind.Danger, () => DeleteSelectedPreset());
        _btnPresetUp.Text = "上移";
        SetupButton(_btnPresetUp, GlassButton.Kind.Secondary, () => MovePreset(-1));
        _btnPresetDown.Text = "下移";
        SetupButton(_btnPresetDown, GlassButton.Kind.Secondary, () => MovePreset(1));
        _btnPresetRename.Text = "重命名";
        SetupButton(_btnPresetRename, GlassButton.Kind.Secondary, () => RenamePreset());
        _btnPresetCopy.Text = "复制";
        SetupButton(_btnPresetCopy, GlassButton.Kind.Secondary, () => CopyPreset());

        // 网格输入变化时实时刷新排列预览
        _inCols.ValueChanged += (_, _) => UpdatePreview();
        _inGap.ValueChanged += (_, _) => UpdatePreview();
        _inMargin.ValueChanged += (_, _) => UpdatePreview();

        _btnReset.Text = "恢复默认";
        SetupButton(_btnReset, GlassButton.Kind.Ghost, () => ResetDefaults());
        _btnCancel.Text = "取消";
        SetupButton(_btnCancel, GlassButton.Kind.Secondary, () => { DialogResult = DialogResult.Cancel; Close(); });
        _btnSave.Text = "保存";
        SetupButton(_btnSave, GlassButton.Kind.Secondary, () => Commit(false));
        _btnSaveApply.Text = "保存并立即排列";
        SetupButton(_btnSaveApply, GlassButton.Kind.Primary, () => Commit(true));

        _list.SelectionChanged += (_, _) =>
        {
            var sel = _list.Selected;
            if (sel is not null) _inPresetName.Text = sel.Name;
        };

        _cardGrid.Controls.AddRange(new Control[]
        {
            _lblGridTitle, _lblAutoArrange, _tgAutoArrange,
            _lblCols, _inCols, _lblGap, _inGap, _lblMargin, _inMargin,
            _lblMonitor, _btnMonitor, _lblGridHint, _preview
        });
        _cardLook.Controls.AddRange(new Control[]
        {
            _lblLookTitle, _lblTitleTpl, _inTitle, _lblOpacity, _inOpacity, _lblVolume, _inVolume,
            _lblAutoVolume, _tgAutoVolume, _lblKeepOne, _tgKeepOne, _lblBgVolume, _inBgVolume, _lblPct3,
            _lblSequential, _tgSequential, _lblLookHint
        });
        _cardPreset.Controls.AddRange(new Control[]
        {
            _lblPresetTitle, _lblPresetHint, _list, _inPresetName, _btnSavePreset,
            _btnPresetUp, _btnPresetDown, _btnPresetRename, _btnPresetCopy, _btnApplyPreset, _btnDeletePreset
        });

        Controls.AddRange(new Control[] { _cardGrid, _cardLook, _cardPreset, _btnReset, _btnCancel, _btnSave, _btnSaveApply });

        _list.SetItems(_presets);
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
        var s = _origin;
        _inCols.Text = s.Columns.ToString();
        _inGap.Text = s.Gap.ToString();
        _inMargin.Text = s.Margin.ToString();
        _inTitle.Text = s.TitleTemplate;
        _inOpacity.Text = s.Opacity.ToString();
        _inVolume.Text = s.Volume.ToString();
        _inBgVolume.Text = s.BackgroundVolume.ToString();
        _tgAutoVolume.Checked = s.AutoVolume;
        _tgKeepOne.Checked = s.KeepOneSound;
        _tgSequential.Checked = s.SequentialLaunch;
        _tgAutoArrange.Checked = s.AutoArrange;
        _inPresetName.Text = _presets.Count > 0 ? _presets[0].Name : "";
        _list.SelectedIndex = _presets.Count > 0 ? 0 : -1;
        UpdateMonitorText();
    }

    private void UpdateMonitorText()
    {
        if (_monitors.Count == 0) { _btnMonitor.Text = "未检测到显示器"; return; }
        var m = _monitors[Math.Clamp(_monitorIndex, 0, _monitors.Count - 1)];
        _btnMonitor.Text = $"显示器 {_monitorIndex + 1}{(m.Primary ? "（主）" : "")} · {m.Bounds.Width}×{m.Bounds.Height}";
    }

    private void CycleMonitor()
    {
        if (_monitors.Count <= 1)
        {
            UpdateMonitorText();
            return;
        }
        _monitorIndex = (_monitorIndex + 1) % _monitors.Count;
        UpdateMonitorText();
        UpdatePreview();
    }

    // ============================== 布局 ==============================

    private int PreferredHeight()
    {
        _gridH = S(224);
        _lookH = S(292);
        _btnH = S(38);
        int presetPreferred = S(276);
        return TitleBarHeight + S(10) + _gridH + S(12) + _lookH + S(12) + presetPreferred +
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
        if (_cardGrid is null) return;
        LayoutAll();
    }

    private void LayoutAll()
    {
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

        if (_gridH == 0) PreferredHeight();

        int pad = S(18);
        int gap = S(12);
        int w = ClientSize.Width - pad * 2;
        int y = TitleBarHeight + S(10);

        _cardGrid.SetBounds(pad, y, w, _gridH);
        LayoutGridCard();
        y += _gridH + gap;

        _cardLook.SetBounds(pad, y, w, _lookH);
        LayoutLookCard();
        y += _lookH + gap;

        int btnY = ClientSize.Height - pad - _btnH;
        int presetH = Math.Max(S(150), btnY - S(14) - y);
        _cardPreset.SetBounds(pad, y, w, presetH);
        LayoutPresetCard();

        // 底部按钮：左「恢复默认」，右侧「取消 / 保存 / 保存并立即排列」
        _btnReset.SetBounds(pad, btnY, FitWidth(_btnReset), _btnH);
        int right = pad + w;
        int x = right - FitWidth(_btnSaveApply);
        _btnSaveApply.SetBounds(x, btnY, FitWidth(_btnSaveApply), _btnH);
        x -= S(8) + FitWidth(_btnSave);
        _btnSave.SetBounds(x, btnY, FitWidth(_btnSave), _btnH);
        x -= S(8) + FitWidth(_btnCancel);
        _btnCancel.SetBounds(x, btnY, FitWidth(_btnCancel), _btnH);
    }

    private int FitWidth(GlassButton btn)
    {
        int tw = Theme.MeasureWidth(btn.Text, btn.Font);
        if (btn.Variant == GlassButton.Kind.Ghost) return Math.Max(S(40), tw + S(18));
        return Math.Max(S(64), tw + S(34));
    }

    private void LayoutGridCard()
    {
        int p = S(18);
        int innerW = _cardGrid.Width - p * 2;
        int y = S(14);
        int titleH = SizeOf(_lblGridTitle).Height;
        _lblGridTitle.SetBounds(p, y, innerW - S(170), titleH);
        LayoutPairEnd(_lblAutoArrange, _tgAutoArrange, p + innerW, y + (titleH - S(26)) / 2, S(26));
        y += titleH + S(8);

        int lblH = SizeOf(_lblCols).Height;
        int inputH = S(34);

        int cw = S(76);
        int x = p;
        _lblCols.SetBounds(x, y, cw, lblH);
        _inCols.SetBounds(x, y + lblH + S(3), cw, inputH);
        x += cw + S(10);

        _lblGap.SetBounds(x, y, cw, lblH);
        _inGap.SetBounds(x, y + lblH + S(3), cw, inputH);
        x += cw + S(10);

        _lblMargin.SetBounds(x, y, cw, lblH);
        _inMargin.SetBounds(x, y + lblH + S(3), cw, inputH);
        x += cw + S(10);

        int monW = Math.Max(S(120), p + innerW - x);
        _lblMonitor.SetBounds(x, y, monW, lblH);
        _btnMonitor.SetBounds(x, y + lblH + S(3), monW, inputH);

        y += lblH + S(3) + inputH + S(8);
        int hintH = Math.Max(S(16), SizeOf(_lblGridHint).Height);
        _lblGridHint.SetBounds(p, y, innerW, hintH);
        y += hintH + S(4);
        _preview.SetBounds(p, y, innerW, Math.Max(S(44), _gridH - y - S(12)));
        UpdatePreview();
    }

    private void LayoutLookCard()
    {
        int p = S(18);
        int innerW = _cardLook.Width - p * 2;
        int lblH = SizeOf(_lblTitleTpl).Height;
        int inputH = S(34);
        int y = S(14);

        int titleH = SizeOf(_lblLookTitle).Height;
        _lblLookTitle.SetBounds(p, y, innerW, titleH);
        y += titleH + S(8);

        // 标题模板
        _lblTitleTpl.SetBounds(p, y, innerW, lblH);
        y += lblH + S(3);
        _inTitle.SetBounds(p, y, innerW, inputH);
        y += inputH + S(10);

        // 不透明度 / 音量：两列
        int cw = (innerW - S(12)) / 2;
        _lblOpacity.SetBounds(p, y, cw, lblH);
        _lblVolume.SetBounds(p + cw + S(12), y, cw, lblH);
        y += lblH + S(3);
        _inOpacity.SetBounds(p, y, cw, inputH);
        _inVolume.SetBounds(p + cw + S(12), y, cw, inputH);
        y += inputH + S(10);

        // 自动音量（左） | 只保留一个声音（右）
        int pairH = S(26);
        LayoutPairStart(_lblAutoVolume, _tgAutoVolume, p, y, pairH);
        LayoutPairEnd(_lblKeepOne, _tgKeepOne, p + innerW, y, pairH);
        y += pairH + S(10);

        // 背景音量（左） | 顺序启动（右）
        int bgLblW = SizeOf(_lblBgVolume).Width;
        _lblBgVolume.SetBounds(p, y + (S(34) - lblH) / 2, bgLblW, lblH);
        int bgX = p + bgLblW + S(8);
        _inBgVolume.SetBounds(bgX, y, S(64), S(34));
        _lblPct3.SetBounds(bgX + S(64) + S(4), y, S(16), S(34));
        LayoutPairEnd(_lblSequential, _tgSequential, p + innerW, y + (S(34) - pairH) / 2, pairH);
        y += S(34) + S(8);

        _lblLookHint.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblLookHint).Height));
    }

    private void LayoutPresetCard()
    {
        int p = S(16);
        int innerW = _cardPreset.Width - p * 2;
        int y = S(12);

        int titleH = SizeOf(_lblPresetTitle).Height;
        _lblPresetTitle.SetBounds(p, y, S(120), titleH);
        _lblPresetHint.SetBounds(p + S(90), y, innerW - S(90), titleH);
        y += titleH + S(8);

        int rowH = S(34);
        int footer = S(8) + rowH + S(6) + rowH + S(12);
        int listH = Math.Max(S(44), _cardPreset.Height - y - footer);
        _list.SetBounds(p, y, innerW, listH);
        y += listH + S(8);

        // 第一行：方案名称 + 保存为方案
        int wSave = FitWidth(_btnSavePreset);
        int nameW = Math.Max(S(60), innerW - wSave - S(8));
        _inPresetName.SetBounds(p, y, nameW, rowH);
        _btnSavePreset.SetBounds(p + nameW + S(8), y, wSave, rowH);
        y += rowH + S(6);

        // 第二行：上移 / 下移 / 重命名 / 复制 / 应用 / 删除
        int x = p;
        foreach (var btn in new[] { _btnPresetUp, _btnPresetDown, _btnPresetRename, _btnPresetCopy, _btnApplyPreset, _btnDeletePreset })
        {
            int bw = FitWidth(btn);
            btn.SetBounds(x, y, bw, rowH);
            x += bw + S(6);
        }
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

    // ============================== 交互 ==============================

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }
        base.OnKeyDown(e);
    }

    private void ResetDefaults()
    {
        var def = new WindowLayoutSettings();
        _inCols.Text = def.Columns.ToString();
        _inGap.Text = def.Gap.ToString();
        _inMargin.Text = def.Margin.ToString();
        _inTitle.Text = def.TitleTemplate;
        _inOpacity.Text = def.Opacity.ToString();
        _inVolume.Text = def.Volume.ToString();
        _inBgVolume.Text = def.BackgroundVolume.ToString();
        _tgAutoVolume.Checked = def.AutoVolume;
        _tgKeepOne.Checked = def.KeepOneSound;
        _tgSequential.Checked = def.SequentialLaunch;
        _tgAutoArrange.Checked = def.AutoArrange;
        _monitorIndex = 0;
        UpdateMonitorText();
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (_preview is null) return;
        int cols = int.TryParse(_inCols.Text.Trim(), out int c) ? c : 0;
        int gap = int.TryParse(_inGap.Text.Trim(), out int g) ? g : 0;
        int margin = int.TryParse(_inMargin.Text.Trim(), out int m) ? m : 0;
        _preview.Update(_previewCount, Math.Clamp(cols, 0, 8), Math.Clamp(gap, 0, 400),
                        Math.Clamp(margin, 0, 400), _origin.FixedRatio);
    }

    private bool Validate(out WindowLayoutSettings result)
    {
        result = _origin.Clone();

        if (!TryNumber(_inCols, "列数", 0, 8, out int cols) ||
            !TryNumber(_inGap, "窗口间距", 0, 400, out int gap) ||
            !TryNumber(_inMargin, "屏幕边距", 0, 400, out int margin) ||
            !TryNumber(_inOpacity, "窗口不透明度", 20, 100, out int opacity) ||
            !TryNumber(_inVolume, "窗口音量", 0, 100, out int volume) ||
            !TryNumber(_inBgVolume, "背景音量", 0, 100, out int bg))
            return false;

        result.Columns = cols;
        result.Gap = gap;
        result.Margin = margin;
        result.MonitorIndex = _monitors.Count == 0 ? 0 : Math.Clamp(_monitorIndex, 0, _monitors.Count - 1);
        result.TitleTemplate = _inTitle.Text.Trim();
        result.Opacity = opacity;
        result.Volume = volume;
        result.BackgroundVolume = bg;
        result.AutoVolume = _tgAutoVolume.Checked;
        result.KeepOneSound = _tgKeepOne.Checked;
        result.SequentialLaunch = _tgSequential.Checked;
        result.AutoArrange = _tgAutoArrange.Checked;
        result.Presets = _presets.Select(pp => pp.Clone()).ToList();
        result.Normalize();
        return true;
    }

    private bool TryNumber(GlassInput input, string name, int min, int max, out int value)
    {
        if (!int.TryParse(input.Text.Trim(), out value))
        {
            MessageBox.Show(this, $"{name}需要填写 {min}–{max} 之间的整数。", "窗口布局", MessageBoxButtons.OK, MessageBoxIcon.Information);
            input.Inner.Focus();
            input.Inner.SelectAll();
            return false;
        }
        if (value < min || value > max)
        {
            MessageBox.Show(this, $"{name}需要在 {min}–{max} 之间。", "窗口布局", MessageBoxButtons.OK, MessageBoxIcon.Information);
            input.Inner.Focus();
            input.Inner.SelectAll();
            return false;
        }
        return true;
    }

    private void Commit(bool applyNow)
    {
        if (!Validate(out var s)) return;
        Result = s;
        ApplyNow = applyNow;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void SavePreset()
    {
        if (!Validate(out var current)) return;

        string name = _inPresetName.Text.Trim();
        var selected = _list.Selected;
        if (name.Length == 0)
        {
            if (selected is not null) name = selected.Name;
            else
            {
                int n = 1;
                while (_presets.Any(p => p.Name == $"方案 {n}")) n++;
                name = $"方案 {n}";
            }
        }

        var snap = LayoutPreset.Capture(current, name);
        int idx = _presets.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            _presets[idx] = snap;
            _list.SetItems(_presets);
            _list.SelectedIndex = idx;
        }
        else
        {
            if (_presets.Count >= 20)
            {
                MessageBox.Show(this, "最多保存 20 个方案，请先删除不用的方案。", "窗口布局", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _presets.Add(snap);
            _list.SetItems(_presets);
            _list.SelectedIndex = _presets.Count - 1;
        }
        _inPresetName.Text = name;
    }

    private void ApplySelectedPreset()
    {
        var p = _list.Selected;
        if (p is null)
        {
            MessageBox.Show(this, "请先在列表里选中一个方案。", "窗口布局", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _inCols.Text = p.Columns.ToString();
        _inGap.Text = p.Gap.ToString();
        _inMargin.Text = p.Margin.ToString();
        _monitorIndex = _monitors.Count == 0 ? 0 : Math.Clamp(p.MonitorIndex, 0, _monitors.Count - 1);
        UpdateMonitorText();
        _inTitle.Text = p.TitleTemplate;
        _inOpacity.Text = p.Opacity.ToString();
        _inVolume.Text = p.Volume.ToString();
        _inBgVolume.Text = p.BackgroundVolume.ToString();
        _tgAutoVolume.Checked = p.AutoVolume;
        _tgKeepOne.Checked = p.KeepOneSound;
        UpdatePreview();
    }

    private void MovePreset(int delta)
    {
        int idx = _list.SelectedIndex;
        int target = idx + delta;
        if (idx < 0 || target < 0 || target >= _presets.Count) return;
        (_presets[idx], _presets[target]) = (_presets[target], _presets[idx]);
        _list.SetItems(_presets);
        _list.SelectedIndex = target;
        _inPresetName.Text = _presets[target].Name;
    }

    private void RenamePreset()
    {
        var sel = _list.Selected;
        if (sel is null)
        {
            MessageBox.Show(this, "请先在列表里选中一个方案。", "窗口布局", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string name = _inPresetName.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show(this, "请先在方案名称输入框里填写新的名字。", "窗口布局", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _inPresetName.Inner.Focus();
            return;
        }
        if (name.Length > 24) name = name[..24];
        int idx = _list.SelectedIndex;
        if (_presets.Where((p, i) => i != idx).Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "已经有同名方案了，请换一个名字。", "窗口布局", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _presets[idx].Name = name;
        _list.SetItems(_presets);
        _list.SelectedIndex = idx;
        _inPresetName.Text = name;
    }

    private void CopyPreset()
    {
        var sel = _list.Selected;
        if (sel is null)
        {
            MessageBox.Show(this, "请先在列表里选中一个方案。", "窗口布局", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (_presets.Count >= 20)
        {
            MessageBox.Show(this, "最多保存 20 个方案，请先删除不用的方案。", "窗口布局", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string baseName = sel.Name + " 副本";
        string name = baseName;
        int n = 2;
        while (_presets.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            name = $"{baseName} {n++}";
        var copy = sel.Clone();
        copy.Name = name;
        int idx = _list.SelectedIndex + 1;
        _presets.Insert(idx, copy);
        _list.SetItems(_presets);
        _list.SelectedIndex = idx;
        _inPresetName.Text = name;
    }

    private void DeleteSelectedPreset()
    {
        int idx = _list.SelectedIndex;
        if (idx < 0 || idx >= _presets.Count) return;
        if (_presets.Count <= 1)
        {
            MessageBox.Show(this, "至少保留一个布局方案。", "窗口布局", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string name = _presets[idx].Name;
        _presets.RemoveAt(idx);
        _list.SetItems(_presets);
        _list.SelectedIndex = Math.Min(idx, _presets.Count - 1);
        if (string.Equals(_inPresetName.Text.Trim(), name, StringComparison.OrdinalIgnoreCase))
            _inPresetName.Text = _presets[_list.SelectedIndex].Name;
    }
}

/// <summary>方案列表：名称 + 摘要，两行一条，选中高亮，滚轮翻页</summary>
internal sealed class PresetList : Control
{
    private const int Pad = 6;          // 行左右留白
    private List<LayoutPreset> _items = new();
    private int _selected = -1;
    private int _hover = -1;
    private int _scroll;
    private readonly int _rowH;

    public event EventHandler? SelectionChanged;

    public PresetList()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Font = Theme.FontUI;
        Cursor = Cursors.Hand;
        _rowH = 44;
    }

    public LayoutPreset? Selected =>
        _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

    public int SelectedIndex
    {
        get => _selected;
        set
        {
            int v = _items.Count == 0 ? -1 : Math.Clamp(value, -1, _items.Count - 1);
            if (v == _selected) return;
            _selected = v;
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetItems(List<LayoutPreset> items)
    {
        _items = items;
        if (_selected >= _items.Count) _selected = _items.Count - 1;
        ClampScroll();
        Invalidate();
    }

    private int VisibleRows => Math.Max(1, Height / _rowH);

    private void ClampScroll()
    {
        int max = Math.Max(0, _items.Count - VisibleRows);
        _scroll = Math.Clamp(_scroll, 0, max);
    }

    private int RowAt(int y)
    {
        if (y < 0) return -1;
        int idx = _scroll + y / _rowH;
        return idx >= 0 && idx < _items.Count ? idx : -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int idx = RowAt(e.Y);
        if (idx != _hover) { _hover = idx; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hover != -1) { _hover = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int idx = RowAt(e.Y);
        if (idx >= 0) SelectedIndex = idx;
        base.OnMouseDown(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int max = Math.Max(0, _items.Count - VisibleRows);
        int next = Math.Clamp(_scroll - Math.Sign(e.Delta), 0, max);
        if (next != _scroll) { _scroll = next; _hover = -1; Invalidate(); }
        base.OnMouseWheel(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ClampScroll();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // 内嵌底：比卡片灰一档，和日志面板一致
        using (var bg = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 10f))
        using (var b = new SolidBrush(Theme.InsetFill))
            g.FillPath(b, bg);
        using (var pen = new Pen(Theme.CardBorder, 1f))
        using (var edge = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 10f))
            g.DrawPath(pen, edge);

        if (_items.Count == 0)
        {
            Theme.DrawText(g, "还没有保存的方案", Theme.FontSmall, Theme.TextMuted, ClientRectangle,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        int visible = VisibleRows;
        for (int i = 0; i < visible; i++)
        {
            int dataIdx = _scroll + i;
            if (dataIdx >= _items.Count) break;
            var p = _items[dataIdx];
            var row = new Rectangle(4, i * _rowH + 2, Width - 8, _rowH - 4);

            if (dataIdx == _selected)
            {
                using var path = Theme.RoundRect(row, 8);
                using var b = new SolidBrush(Theme.AccentSoft);
                g.FillPath(b, path);
            }
            else if (dataIdx == _hover)
            {
                using var path = Theme.RoundRect(row, 8);
                using var b = new SolidBrush(Theme.ControlHover);
                g.FillPath(b, path);
            }

            var nameColor = dataIdx == _selected ? Theme.AccentPress : Theme.TextPrimary;
            Theme.DrawTextEllipsis(g, p.Name, Theme.FontMedium, nameColor,
                new Rectangle(row.X + Pad + 2, row.Y + 4, row.Width - Pad * 2 - 4, row.Height / 2 - 2));
            Theme.DrawTextEllipsis(g, p.Summary(), Theme.FontSmall, Theme.TextMuted,
                new Rectangle(row.X + Pad + 2, row.Y + row.Height / 2 + 1, row.Width - Pad * 2 - 4, row.Height / 2 - 4));
        }

        // 滚动条（方案多于可见行时）
        if (_items.Count > visible)
        {
            int trackTop = 6, trackH = Height - 12;
            float ratio = visible / (float)_items.Count;
            int thumbH = Math.Max(20, (int)(trackH * ratio));
            int maxScroll = Math.Max(1, _items.Count - visible);
            int thumbY = trackTop + (int)((trackH - thumbH) * (_scroll / (float)maxScroll));
            using var sp = Theme.RoundRect(new RectangleF(Width - 8, thumbY, 4, thumbH), 2);
            using var sb = new SolidBrush(Color.FromArgb(64, 152, 161, 173));
            g.FillPath(sb, sp);
        }
    }
}

/// <summary>
/// 排列预览：按当前列数/间距/留白/固定比例，在一块 16:10 的小屏示意区里画出网格块。
/// 只用于直观确认参数效果，不做拖动编辑。
/// </summary>
internal sealed class LayoutPreview : Control
{
    private const int RefW = 2560;
    private const int RefH = 1440;

    private int _count = 2;
    private int _columns;
    private int _gap;
    private int _margin;
    private string _ratio = "";

    public LayoutPreview()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    public void Update(int count, int columns, int gap, int margin, string? fixedRatio)
    {
        _count = Math.Max(1, count);
        _columns = columns;
        _gap = gap;
        _margin = margin;
        _ratio = fixedRatio ?? "";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var outer = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        if (outer.Width < 8 || outer.Height < 8) return;
        using (var bg = Theme.RoundRect(outer, 10f))
        using (var b = new SolidBrush(Theme.InsetFill))
            g.FillPath(b, bg);
        using (var edge = Theme.RoundRect(outer, 10f))
        using (var pen = new Pen(Theme.CardBorder, 1f))
            g.DrawPath(pen, edge);

        // 16:10 的示意屏幕，四周留一点空
        int pad = 8;
        int availW = Math.Max(1, Width - pad * 2);
        int availH = Math.Max(1, Height - pad * 2);
        int sw = availW;
        int sh = (int)Math.Round(sw * RefH / (double)RefW);
        if (sh > availH)
        {
            sh = availH;
            sw = (int)Math.Round(sh * RefW / (double)RefH);
        }
        if (sw < 20 || sh < 10) return;
        var screen = new Rectangle((Width - sw) / 2, (Height - sh) / 2, sw, sh);

        using (var sp = Theme.RoundRect(screen, 4f))
        using (var sb = new SolidBrush(Color.FromArgb(255, 255, 255)))
            g.FillPath(sb, sp);
        using (var sp = Theme.RoundRect(screen, 4f))
        using (var pen = new Pen(Theme.FieldBorder, 1f))
            g.DrawPath(pen, sp);

        // 参考坐标系里切网格，再等比缩到示意屏幕内
        var refArea = new Rectangle(0, 0, RefW, RefH);
        var rects = WindowPlanner.Grid(refArea, _count, _columns, _gap, _margin);
        double ratio = WindowPlanner.ParseRatio(_ratio) ?? 0;
        double sx = sw / (double)RefW;
        double sy = sh / (double)RefH;

        for (int i = 0; i < rects.Length; i++)
        {
            var r = rects[i];
            if (ratio > 0) r = WindowPlanner.FitRatio(r, ratio);
            var block = new RectangleF(
                screen.X + (float)(r.X * sx),
                screen.Y + (float)(r.Y * sy),
                Math.Max(2f, (float)(r.Width * sx)),
                Math.Max(2f, (float)(r.Height * sy)));

            using (var path = Theme.RoundRect(block, 3f))
            using (var fill = new SolidBrush(Color.FromArgb(235, 243, 255)))
                g.FillPath(fill, path);
            using (var path = Theme.RoundRect(block, 3f))
            using (var pen = new Pen(Theme.AccentLine, 1f))
                g.DrawPath(pen, path);

            if (block.Width >= 16 && block.Height >= 12)
            {
                Theme.DrawText(g, (i + 1).ToString(), Theme.FontSmall, Theme.Accent,
                    new Rectangle((int)block.X, (int)block.Y, (int)block.Width, (int)block.Height),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }
}
