using System.Diagnostics;
using System.Drawing.Drawing2D;
using V5Sharp.Core;

namespace V5Sharp.App;

/// <summary>
/// 「账号独立环境」对话框：隔离范围、账号根目录、首次继承（种子）、额外环境变量、已有账号目录管理。
/// 保存后通过 <see cref="Result"/> 返回新的设置副本。
/// </summary>
public sealed class AccountDialog : GlassForm
{
    private AccountEnvSettings _work;

    private readonly GlassPanel _cardScope = new();
    private readonly GlassPanel _cardSeed = new();
    private readonly GlassPanel _cardSlots = new();

    private readonly Label _lblScopeTitle = new();
    private readonly Label _lblRoot = new();
    private readonly Label _lblRootHint = new();
    private readonly Label _lblToggleRoaming = new();
    private readonly Label _lblToggleLocal = new();
    private readonly Label _lblToggleLocalLow = new();
    private readonly Label _lblToggleDocs = new();
    private readonly Label _lblToggleProfile = new();
    private readonly Label _lblToggleTemp = new();
    private readonly Label _lblToggleGameData = new();
    private readonly Label _lblScopeHint = new();

    private readonly Label _lblSeedTitle = new();
    private readonly Label _lblSeedSwitch = new();
    private readonly Label _lblSeedRoaming = new();
    private readonly Label _lblSeedLocal = new();
    private readonly Label _lblExtraEnv = new();
    private readonly Label _lblSeedHint = new();

    private readonly Label _lblSlotsTitle = new();
    private readonly Label _lblSlotsHint = new();

    private readonly GlassInput _inRoot = new();
    private readonly GlassInput _inSeedRoaming = new();
    private readonly GlassInput _inSeedLocal = new();
    private readonly GlassInput _inExtraEnv = new();

    private readonly GlassToggle _tgRoaming = new();
    private readonly GlassToggle _tgLocal = new();
    private readonly GlassToggle _tgLocalLow = new();
    private readonly GlassToggle _tgDocs = new();
    private readonly GlassToggle _tgProfile = new();
    private readonly GlassToggle _tgTemp = new();
    private readonly GlassToggle _tgGameData = new();
    private readonly GlassToggle _tgSeed = new();

    private readonly GlassButton _btnBrowseRoot = new();
    private readonly GlassButton _btnRefreshSlots = new();
    private readonly GlassButton _btnOpenRoot = new();
    private readonly GlassButton _btnDeleteSlot = new();

    private readonly GlassButton _btnCancel = new();
    private readonly GlassButton _btnSave = new();

    private readonly AccountSlotList _slotList = new();

    private int _scopeH, _seedH, _btnH;

    public AccountEnvSettings? Result { get; private set; }

    public AccountDialog(AccountEnvSettings current)
    {
        _work = current.Clone();

        TitleText = "账号独立环境";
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
        ClientSize = new Size(S(640), Math.Min(preferred, Math.Max(S(520), maxH)));
        LayoutAll();
    }

    private static Icon? LoadIcon()
    {
        try
        {
            using Stream? s = typeof(AccountDialog).Assembly.GetManifestResourceStream("app.ico");
            return s is null ? null : new Icon(s);
        }
        catch { return null; }
    }

    // ============================== 构建界面 ==============================

    private void BuildUi()
    {
        _cardScope.Radius = 14;
        _cardSeed.Radius = 14;
        _cardSlots.Radius = 14;

        Style(_lblScopeTitle, "隔离范围", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblRoot, "账号根目录", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblRootHint, "每个实例使用独立子目录 account-01、account-02……；留空 = %LOCALAPPDATA%\\V5Sharp\\accounts", Theme.FontSmall, Theme.TextMuted);
        Style(_lblToggleRoaming, "Roaming 应用数据", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblToggleLocal, "Local 本地数据", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblToggleLocalLow, "LocalLow 游戏存档", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblToggleDocs, "我的文档 Documents", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblToggleProfile, "整个用户目录", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblToggleTemp, "临时目录 TEMP", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblToggleGameData, "游戏数据（阴阳师 Documents）", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblScopeHint, "重定向由注入模块在文件层完成：程序即使用系统 API 读真实用户目录，读写也会落到账号目录。", Theme.FontSmall, Theme.TextMuted);

        Style(_lblSeedTitle, "首次创建与附加环境变量", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblSeedSwitch, "首次创建时继承现有数据", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblSeedRoaming, "继承 Roaming 子目录", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblSeedLocal, "继承 Local 子目录", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblExtraEnv, "额外环境变量", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblSeedHint, "继承只在账号目录首次创建时复制一次（不覆盖已有文件）；分号分隔，* = 整个目录。", Theme.FontSmall, Theme.TextMuted);

        Style(_lblSlotsTitle, "已有账号目录", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblSlotsHint, "选中后可清除，下次启动重新创建", Theme.FontSmall, Theme.TextMuted);

        _inRoot.Placeholder = "留空 = %LOCALAPPDATA%\\V5Sharp\\accounts";
        _inSeedRoaming.Placeholder = "如 Netease;MyApp，* = 全部";
        _inSeedLocal.Placeholder = "如 Netease;MyApp，* = 全部";
        _inExtraEnv.Placeholder = "KEY=值;KEY2=值2（占位符 {root} {roaming} {local} {localLow} {temp} {documents} {slot} {slot00}）";
        _inRoot.Inner.MaxLength = 240;
        _inSeedRoaming.Inner.MaxLength = 240;
        _inSeedLocal.Inner.MaxLength = 240;
        _inExtraEnv.Inner.MaxLength = 1024;

        SetupButton(_btnBrowseRoot, "选择…", GlassButton.Kind.Soft, () => BrowseRoot());
        SetupButton(_btnRefreshSlots, "刷新", GlassButton.Kind.Secondary, () => RefreshSlots());
        SetupButton(_btnOpenRoot, "打开根目录", GlassButton.Kind.Secondary, () => OpenRoot());
        SetupButton(_btnDeleteSlot, "清除所选账号", GlassButton.Kind.Danger, () => DeleteSelectedSlot());
        SetupButton(_btnCancel, "取消", GlassButton.Kind.Secondary, () => { DialogResult = DialogResult.Cancel; Close(); });
        SetupButton(_btnSave, "保存", GlassButton.Kind.Primary, Commit);

        _slotList.SelectionChanged += (_, _) => UpdateSlotButtons();

        _cardScope.Controls.AddRange(new Control[]
        {
            _lblScopeTitle, _lblRoot, _inRoot, _btnBrowseRoot, _lblRootHint,
            _lblToggleRoaming, _tgRoaming, _lblToggleLocal, _tgLocal,
            _lblToggleLocalLow, _tgLocalLow, _lblToggleDocs, _tgDocs,
            _lblToggleProfile, _tgProfile, _lblToggleTemp, _tgTemp,
            _lblToggleGameData, _tgGameData,
            _lblScopeHint
        });
        _cardSeed.Controls.AddRange(new Control[]
        {
            _lblSeedTitle, _lblSeedSwitch, _tgSeed,
            _lblSeedRoaming, _inSeedRoaming, _lblSeedLocal, _inSeedLocal,
            _lblExtraEnv, _inExtraEnv, _lblSeedHint
        });
        _cardSlots.Controls.AddRange(new Control[]
        {
            _lblSlotsTitle, _lblSlotsHint, _slotList, _btnRefreshSlots, _btnOpenRoot, _btnDeleteSlot
        });

        Controls.AddRange(new Control[] { _cardScope, _cardSeed, _cardSlots, _btnCancel, _btnSave });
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

    private void SetupButton(GlassButton btn, string text, GlassButton.Kind kind, Action onClick)
    {
        btn.Text = text;
        btn.Variant = kind;
        btn.Font = kind == GlassButton.Kind.Primary ? Theme.FontMedium : Theme.FontSmallMedium;
        btn.Click += (_, _) => onClick();
    }

    private void LoadValues()
    {
        _inRoot.Text = _work.RootDir;
        _tgRoaming.Checked = _work.RedirectRoaming;
        _tgLocal.Checked = _work.RedirectLocal;
        _tgLocalLow.Checked = _work.RedirectLocalLow;
        _tgDocs.Checked = _work.RedirectDocuments;
        _tgProfile.Checked = _work.RedirectUserProfile;
        _tgTemp.Checked = _work.RedirectTemp;
        _tgGameData.Checked = _work.IsolateGameData;
        _tgSeed.Checked = _work.SeedOnCreate;
        _inSeedRoaming.Text = _work.SeedRoaming;
        _inSeedLocal.Text = _work.SeedLocal;
        _inExtraEnv.Text = _work.ExtraEnv;
        RefreshSlots();
    }

    private string CurrentRoot()
    {
        try { return AccountEnvironment.ResolveRoot(Collect(false)); }
        catch { return ""; }
    }

    private void RefreshSlots()
    {
        string root = CurrentRoot();
        var slots = root.Length == 0 ? new List<AccountSlotInfo>() : AccountEnvironment.ListSlots(root);
        _slotList.SetItems(slots);
        UpdateSlotButtons();
    }

    private void UpdateSlotButtons()
    {
        _btnDeleteSlot.Enabled = _slotList.Selected is not null;
    }

    private void BrowseRoot()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "选择账号根目录（每个实例会在其下创建 account-01、account-02……）",
            UseDescriptionForTitle = true
        };
        string cur = CurrentRoot();
        if (cur.Length > 0) dlg.SelectedPath = cur;
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _inRoot.Text = dlg.SelectedPath;
            RefreshSlots();
        }
    }

    private void OpenRoot()
    {
        try
        {
            string root = CurrentRoot();
            if (root.Length == 0) return;
            Directory.CreateDirectory(root);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{root}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "无法打开账号根目录：" + ex.Message, "账号独立环境", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private void DeleteSelectedSlot()
    {
        var sel = _slotList.Selected;
        if (sel is null) return;
        var r = MessageBox.Show(this,
            $"确定要删除账号 {sel.Slot:00} 的整个数据目录吗？\r\n{sel.Dir}\r\n\r\n该账号里的配置、缓存与登录数据都会被删除，无法恢复。",
            "账号独立环境", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (r != DialogResult.Yes) return;

        if (!AccountEnvironment.DeleteSlot(CurrentRoot(), sel.Slot, out string err))
        {
            MessageBox.Show(this, "删除失败：" + err + "\r\n（如果该账号的实例还在运行，请先结束它）",
                "账号独立环境", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        RefreshSlots();
    }

    // ============================== 布局 ==============================

    private int PreferredHeight()
    {
        _scopeH = S(300);
        _seedH = S(232);
        _btnH = S(38);
        int slotsPreferred = S(190);
        return TitleBarHeight + S(10) + _scopeH + S(12) + _seedH + S(12) + slotsPreferred +
               S(14) + _btnH + S(18);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RefreshSlots();
        LayoutAll();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_cardScope is null) return;
        LayoutAll();
    }

    private void LayoutAll()
    {
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        if (_scopeH == 0) PreferredHeight();

        int pad = S(18);
        int gap = S(12);
        int w = ClientSize.Width - pad * 2;
        int y = TitleBarHeight + S(10);

        _cardScope.SetBounds(pad, y, w, _scopeH);
        LayoutScopeCard();
        y += _scopeH + gap;

        _cardSeed.SetBounds(pad, y, w, _seedH);
        LayoutSeedCard();
        y += _seedH + gap;

        int btnY = ClientSize.Height - pad - _btnH;
        int slotH = Math.Max(S(150), btnY - S(14) - y);
        _cardSlots.SetBounds(pad, y, w, slotH);
        LayoutSlotsCard();

        int right = pad + w;
        _btnSave.SetBounds(right - FitWidth(_btnSave), btnY, FitWidth(_btnSave), _btnH);
        _btnCancel.SetBounds(right - FitWidth(_btnSave) - S(8) - FitWidth(_btnCancel), btnY, FitWidth(_btnCancel), _btnH);
    }

    private int FitWidth(GlassButton btn)
    {
        int tw = Theme.MeasureWidth(btn.Text, btn.Font);
        return Math.Max(S(64), tw + S(34));
    }

    private void LayoutScopeCard()
    {
        int p = S(18);
        int innerW = _cardScope.Width - p * 2;
        int y = S(14);
        int lblH = SizeOf(_lblRoot).Height;
        int titleH = SizeOf(_lblScopeTitle).Height;

        _lblScopeTitle.SetBounds(p, y, innerW, titleH);
        y += titleH + S(8);

        // 根目录：标签在上，输入框 + 选择按钮在下
        _lblRoot.SetBounds(p, y, innerW, lblH);
        y += lblH + S(3);
        int inputH = S(34);
        int bw = FitWidth(_btnBrowseRoot);
        _inRoot.SetBounds(p, y, Math.Max(S(80), innerW - bw - S(8)), inputH);
        _btnBrowseRoot.SetBounds(p + innerW - bw, y, bw, inputH);
        y += inputH + S(6);
        _lblRootHint.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblRootHint).Height));
        y += S(16) + S(8);

        // 六个开关：两列三行
        int colGap = S(18);
        int colW = (innerW - colGap) / 2;
        int pairH = S(26);
        int rowStep = pairH + S(6);
        LayoutPairStart(_lblToggleRoaming, _tgRoaming, p, y, pairH);
        LayoutPairStart(_lblToggleLocal, _tgLocal, p + colW + colGap, y, pairH);
        y += rowStep;
        LayoutPairStart(_lblToggleLocalLow, _tgLocalLow, p, y, pairH);
        LayoutPairStart(_lblToggleDocs, _tgDocs, p + colW + colGap, y, pairH);
        y += rowStep;
        LayoutPairStart(_lblToggleProfile, _tgProfile, p, y, pairH);
        LayoutPairStart(_lblToggleTemp, _tgTemp, p + colW + colGap, y, pairH);
        y += rowStep;
        LayoutPairStart(_lblToggleGameData, _tgGameData, p, y, pairH);
        y += rowStep + S(2);

        _lblScopeHint.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblScopeHint).Height));
    }

    private void LayoutSeedCard()
    {
        int p = S(18);
        int innerW = _cardSeed.Width - p * 2;
        int lblH = SizeOf(_lblSeedRoaming).Height;
        int inputH = S(34);
        int y = S(14);
        int titleH = SizeOf(_lblSeedTitle).Height;

        _lblSeedTitle.SetBounds(p, y, innerW, titleH);
        y += titleH + S(8);

        int pairH = S(26);
        LayoutPairStart(_lblSeedSwitch, _tgSeed, p, y, pairH);
        y += pairH + S(8);

        int colGap = S(12);
        int colW = (innerW - colGap) / 2;
        _lblSeedRoaming.SetBounds(p, y, colW, lblH);
        _lblSeedLocal.SetBounds(p + colW + colGap, y, colW, lblH);
        y += lblH + S(3);
        _inSeedRoaming.SetBounds(p, y, colW, inputH);
        _inSeedLocal.SetBounds(p + colW + colGap, y, colW, inputH);
        y += inputH + S(8);

        _lblExtraEnv.SetBounds(p, y, innerW, lblH);
        y += lblH + S(3);
        _inExtraEnv.SetBounds(p, y, innerW, inputH);
        y += inputH + S(6);

        _lblSeedHint.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblSeedHint).Height));
    }

    private void LayoutSlotsCard()
    {
        int p = S(16);
        int innerW = _cardSlots.Width - p * 2;
        int y = S(12);
        int titleH = SizeOf(_lblSlotsTitle).Height;

        _lblSlotsTitle.SetBounds(p, y, S(124), titleH);
        _lblSlotsHint.SetBounds(p + S(126), y, innerW - S(126), titleH);
        y += titleH + S(8);

        int rowH = S(32);
        int listH = Math.Max(S(42), _cardSlots.Height - y - S(8) - rowH - S(12));
        _slotList.SetBounds(p, y, innerW, listH);
        y += listH + S(8);

        _btnRefreshSlots.SetBounds(p, y, FitWidth(_btnRefreshSlots), rowH);
        int x = p + FitWidth(_btnRefreshSlots) + S(8);
        _btnOpenRoot.SetBounds(x, y, FitWidth(_btnOpenRoot), rowH);
        _btnDeleteSlot.SetBounds(p + innerW - FitWidth(_btnDeleteSlot), y, FitWidth(_btnDeleteSlot), rowH);
    }

    private void LayoutPairStart(Label lbl, GlassToggle tg, int left, int y, int pairH)
    {
        int tgW = S(46), tgH = S(26);
        int lw = SizeOf(lbl).Width, lh = SizeOf(lbl).Height;
        lbl.SetBounds(left, y + (pairH - lh) / 2, lw, lh);
        tg.SetBounds(left + lw + S(10), y + (pairH - tgH) / 2, tgW, tgH);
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

    private AccountEnvSettings Collect(bool normalized)
    {
        var s = _work.Clone();
        s.RootDir = _inRoot.Text.Trim();
        s.RedirectRoaming = _tgRoaming.Checked;
        s.RedirectLocal = _tgLocal.Checked;
        s.RedirectLocalLow = _tgLocalLow.Checked;
        s.RedirectDocuments = _tgDocs.Checked;
        s.RedirectUserProfile = _tgProfile.Checked;
        s.RedirectTemp = _tgTemp.Checked;
        s.SeedOnCreate = _tgSeed.Checked;
        s.SeedRoaming = _inSeedRoaming.Text.Trim();
        s.SeedLocal = _inSeedLocal.Text.Trim();
        s.ExtraEnv = _inExtraEnv.Text.Trim();
        s.IsolateGameData = _tgGameData.Checked;
        if (normalized) s.Normalize();
        return s;
    }

    private void Commit()
    {
        var s = Collect(true);

        // 根目录校验：能解析成绝对路径、不能是已有文件
        try
        {
            string root = AccountEnvironment.ResolveRoot(s);
            if (File.Exists(root))
            {
                MessageBox.Show(this, "账号根目录不能是一个文件，请重新选择。", "账号独立环境", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "账号根目录无效：" + ex.Message, "账号独立环境", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // 额外环境变量粗校验：至少有一项合法 KEY=VALUE
        if (s.ExtraEnv.Length > 0)
        {
            bool any = false;
            foreach (string part in s.ExtraEnv.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                if (eq > 0 && eq < part.Length - 0) { any = true; break; }
            }
            if (!any)
            {
                MessageBox.Show(this, "额外环境变量格式应为 KEY=值，多项用分号分隔。", "账号独立环境", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }

        Result = s;
        DialogResult = DialogResult.OK;
        Close();
    }
}

/// <summary>账号目录列表：账号序号 + 路径 + 状态，两行一条，选中高亮，滚轮翻页</summary>
internal sealed class AccountSlotList : Control
{
    private List<AccountSlotInfo> _items = new();
    private int _selected = -1;
    private int _hover = -1;
    private int _scroll;
    private readonly int _rowH = 42;

    public event EventHandler? SelectionChanged;

    public AccountSlotList()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Font = Theme.FontUI;
        Cursor = Cursors.Hand;
    }

    public AccountSlotInfo? Selected =>
        _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

    public void SetItems(List<AccountSlotInfo> items)
    {
        string? keepDir = Selected?.Dir;
        _items = items;
        _selected = keepDir is null ? -1 : _items.FindIndex(s => string.Equals(s.Dir, keepDir, StringComparison.OrdinalIgnoreCase));
        ClampScroll();
        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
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
        if (idx >= 0 && idx != _selected)
        {
            _selected = idx;
            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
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

        using (var bg = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 10f))
        using (var b = new SolidBrush(Theme.InsetFill))
            g.FillPath(b, bg);
        using (var edge = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 10f))
        using (var pen = new Pen(Theme.CardBorder, 1f))
            g.DrawPath(pen, edge);

        if (_items.Count == 0)
        {
            Theme.DrawText(g, "还没有账号目录 · 启用并启动一次后生成", Theme.FontSmall, Theme.TextMuted, ClientRectangle,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        int visible = VisibleRows;
        for (int i = 0; i < visible; i++)
        {
            int dataIdx = _scroll + i;
            if (dataIdx >= _items.Count) break;
            var slot = _items[dataIdx];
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
            string name = $"账号 {slot.Slot:00}";
            Theme.DrawText(g, name, Theme.FontMedium, nameColor,
                new Rectangle(row.X + 10, row.Y + 4, 92, row.Height / 2 - 2));

            string meta = slot.Seeded ? "已继承种子" : "独立创建";
            Theme.DrawText(g, meta, Theme.FontSmall, Theme.TextMuted,
                new Rectangle(row.Right - 100, row.Y + 4, 90, row.Height / 2 - 2),
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

            Theme.DrawTextEllipsis(g, slot.Dir, Theme.FontSmall, Theme.TextMuted,
                new Rectangle(row.X + 10, row.Y + row.Height / 2, row.Width - 20, row.Height / 2 - 3));
        }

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
