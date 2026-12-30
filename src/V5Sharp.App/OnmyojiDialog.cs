using System.Diagnostics;
using System.Drawing.Drawing2D;
using V5Sharp.Core;

namespace V5Sharp.App;

/// <summary>
/// 「阴阳师专区」：定位阴阳师桌面版目录、勾选一键配置的多开推荐配置、
/// 直接查看/切换登录动画（clientconfig 的 launchVideoState），并在「账号与数据」页
/// 管理独立账号环境（开关、详细设置入口、账号目录列表）。
/// </summary>
public sealed class OnmyojiDialog : GlassForm
{
    private readonly WindowLayoutSettings _layoutOrigin;
    private readonly AccountEnvSettings _accountOrigin;
    private AccountEnvSettings _accountDraft;
    private readonly string?[] _detectHints;

    private OnmyojiGame? _game;
    private string _dirText = "";
    private string? _animFeedback;
    private int _tab;
    private bool _syncingAccount;

    private readonly PillTabs _tabs = new();

    private readonly GlassPanel _cardDir = new();
    private readonly GlassPanel _cardPreset = new();
    private readonly GlassPanel _cardAnim = new();
    private readonly GlassPanel _cardAccount = new();
    private readonly GlassPanel _cardSlots = new();

    // ---- 推荐配置页 ----
    private readonly Label _lblDirTitle = new();
    private readonly Label _lblDirStatus = new();
    private readonly Label _lblDirDetail = new();
    private readonly Label _lblDirHint = new();

    private readonly Label _lblPresetTitle = new();
    private readonly Label _lblPresetHint = new();
    private readonly Label _lblPresetNote = new();
    private readonly Label _lblSkipAnim = new();
    private readonly Label _lblRatio = new();
    private readonly Label _lblHighDpi = new();
    private readonly Label _lblArrange = new();
    private readonly Label _lblAutoVolume = new();
    private readonly Label _lblSequential = new();
    private readonly Label _lblTitle = new();
    private readonly Label _lblEco = new();
    private readonly Label _lblRecord = new();

    private readonly Label _lblAnimTitle = new();
    private readonly Label _lblAnimStatus = new();
    private readonly Label _lblAnimHint = new();

    private readonly GlassToggle _tgSkipAnim = new();
    private readonly GlassToggle _tgRatio = new();
    private readonly GlassToggle _tgHighDpi = new();
    private readonly GlassToggle _tgArrange = new();
    private readonly GlassToggle _tgAutoVolume = new();
    private readonly GlassToggle _tgSequential = new();
    private readonly GlassToggle _tgTitle = new();
    private readonly GlassToggle _tgEco = new();
    private readonly GlassToggle _tgRecord = new();

    // ---- 账号与数据页 ----
    private readonly Label _lblAccountTitle = new();
    private readonly Label _lblEnableAccount = new();
    private readonly Label _lblGameData = new();
    private readonly Label _lblAccountRoot = new();
    private readonly Label _lblAccountHint1 = new();
    private readonly Label _lblAccountHint2 = new();

    private readonly Label _lblSlotsTitle = new();
    private readonly Label _lblSlotsHint = new();

    private readonly GlassToggle _tgEnableAccount = new();
    private readonly GlassToggle _tgGameData = new();

    private readonly GlassButton _btnAccountDetail = new();
    private readonly GlassButton _btnRefreshSlots = new();
    private readonly GlassButton _btnOpenRoot = new();
    private readonly GlassButton _btnDeleteSlot = new();

    private readonly AccountSlotList _slotList = new();

    private readonly GlassButton _btnDetect = new();
    private readonly GlassButton _btnPickDir = new();
    private readonly GlassButton _btnSkipAnimNow = new();
    private readonly GlassButton _btnRestoreAnim = new();
    private readonly GlassButton _btnCancel = new();
    private readonly GlassButton _btnApply = new();

    private int _hDir, _hPreset, _hAnim, _hAccount, _btnH;

    public OnmyojiApplyResult? Result { get; private set; }

    /// <param name="game">当前已定位到的游戏（可为 null）</param>
    /// <param name="layout">当前窗口布局设置（只取副本，不改调用方）</param>
    /// <param name="account">当前账号环境设置（只取副本）</param>
    /// <param name="detectHints">「自动查找」时优先参考的路径（当前配置、上次选择的游戏目录等）</param>
    public OnmyojiDialog(OnmyojiGame? game, WindowLayoutSettings layout, AccountEnvSettings account,
                         params string?[] detectHints)
    {
        _layoutOrigin = layout.Clone();
        _accountOrigin = account.Clone();
        _accountDraft = _accountOrigin.Clone();
        // 全新配置：专区默认推荐开启「独立账号环境 + 游戏 Documents 隔离」
        if (IsPristineAccount(_accountOrigin))
        {
            _accountDraft.Enabled = true;
            _accountDraft.IsolateGameData = true;
            _accountDraft.SeedGameData = true;
        }

        _detectHints = detectHints ?? Array.Empty<string?>();
        _game = game;
        _dirText = game?.Dir ?? "";

        TitleText = "阴阳师专区";
        ShowMinimizeButton = false;
        ShowPinButton = false;
        Resizable = false;
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        Icon = LoadIcon();

        BuildUi();
        UpdateDirUi();
        UpdateAnimUi();
        RefreshAccountUi();
        ApplyTabVisibility();

        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        int preferred = PreferredHeight();
        int maxH = wa.Height - S(40);
        ClientSize = new Size(S(640), Math.Min(preferred, Math.Max(S(560), maxH)));
        LayoutAll();
    }

    private static Icon? LoadIcon()
    {
        try
        {
            using Stream? s = typeof(OnmyojiDialog).Assembly.GetManifestResourceStream("app.ico");
            return s is null ? null : new Icon(s);
        }
        catch { return null; }
    }

    /// <summary>从未配置过账号环境（全是默认值）时返回 true</summary>
    private static bool IsPristineAccount(AccountEnvSettings a) =>
        !a.Enabled && !a.IsolateGameData && !a.SeedOnCreate &&
        string.IsNullOrWhiteSpace(a.RootDir) && string.IsNullOrWhiteSpace(a.ExtraEnv) &&
        string.IsNullOrWhiteSpace(a.SeedRoaming) && string.IsNullOrWhiteSpace(a.SeedLocal) &&
        !a.RedirectDocuments && !a.RedirectUserProfile;

    // ============================== 构建界面 ==============================

    private void BuildUi()
    {
        _cardDir.Radius = 14;
        _cardPreset.Radius = 14;
        _cardAnim.Radius = 14;
        _cardAccount.Radius = 14;
        _cardSlots.Radius = 14;

        _tabs.SetItems("推荐配置", "账号与数据");
        _tabs.SelectedIndexChanged += (_, _) => OnTabChanged();

        // ---- 推荐配置页 ----
        Style(_lblDirTitle, "游戏目录", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblDirStatus, "尚未定位阴阳师游戏目录", Theme.FontSmallMedium, Theme.TextMuted);
        Style(_lblDirDetail, "", Theme.FontSmall, Theme.TextMuted);
        Style(_lblDirHint, "「一键配置」会填入程序路径（Launch.exe）、工作目录与受保护进程 onmyoji.exe", Theme.FontSmall, Theme.TextMuted);
        _lblDirStatus.AutoEllipsis = true;
        _lblDirDetail.AutoEllipsis = true;

        Style(_lblPresetTitle, "多开推荐配置", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblPresetHint, "勾选要启用的项目；点「一键配置」后保存到主界面并立即生效", Theme.FontSmall, Theme.TextMuted);
        Style(_lblSkipAnim, "跳过登录动画", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblRatio, "固定 16:9 比例", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblHighDpi, "高 DPI 清晰显示", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblArrange, "自动排列窗口", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblAutoVolume, "自动音量（失焦 5%）", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblSequential, "顺序启动", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblTitle, "标题「阴阳师 01」", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblEco, "省资源模式", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblRecord, "记录启动时间", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblPresetNote, "推荐项只影响窗口与启动行为；账号独立环境在「账号与数据」页单独设置", Theme.FontSmall, Theme.TextMuted);
        _lblPresetNote.AutoEllipsis = true;

        // 推荐项默认勾选（省资源 / 记录启动时间默认不勾，需要时手动开）
        _tgSkipAnim.Checked = true;
        _tgRatio.Checked = true;
        _tgHighDpi.Checked = true;
        _tgArrange.Checked = true;
        _tgAutoVolume.Checked = true;
        _tgSequential.Checked = true;
        _tgTitle.Checked = true;

        Style(_lblAnimTitle, "登录动画（clientconfig）", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblAnimStatus, "当前：未定位游戏目录", Theme.FontSmall, Theme.TextSecondary);
        _lblAnimStatus.AutoEllipsis = true;
        Style(_lblAnimHint, "改写游戏目录 Documents\\clientconfig 的 launchVideoState；首次改写自动备份", Theme.FontSmall, Theme.TextMuted);
        _lblAnimHint.AutoEllipsis = true;

        SetupButton(_btnDetect, "自动查找", GlassButton.Kind.Secondary, DetectGame);
        SetupButton(_btnPickDir, "选择目录…", GlassButton.Kind.Secondary, PickDir);
        SetupButton(_btnSkipAnimNow, "立即跳过登录动画", GlassButton.Kind.Secondary, ApplyAnimNow);
        SetupButton(_btnRestoreAnim, "恢复原状", GlassButton.Kind.Ghost, RestoreAnimNow);

        // ---- 账号与数据页 ----
        Style(_lblAccountTitle, "独立账号环境", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblEnableAccount, "启用独立账号环境", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblGameData, "隔离游戏数据（阴阳师 Documents）", Theme.FontSmall, Theme.TextSecondary);
        Style(_lblAccountRoot, "", Theme.FontSmall, Theme.TextMuted);
        _lblAccountRoot.AutoEllipsis = true;
        Style(_lblAccountHint1, "每个实例使用独立槽位 account-01…；「详细设置…」可改隔离范围、根目录、继承与额外环境变量", Theme.FontSmall, Theme.TextMuted);
        Style(_lblAccountHint2, "开启游戏数据隔离后，游戏 Documents 下的 clientconfig、userdata 等配置按账号分开保存", Theme.FontSmall, Theme.TextMuted);
        _lblAccountHint1.AutoEllipsis = true;
        _lblAccountHint2.AutoEllipsis = true;

        Style(_lblSlotsTitle, "已有账号目录", Theme.FontTitle, Theme.TextPrimary);
        Style(_lblSlotsHint, "选中后可清除，下次启动重新创建", Theme.FontSmall, Theme.TextMuted);

        SetupButton(_btnAccountDetail, "详细设置…", GlassButton.Kind.Secondary, OpenAccountSettings);
        SetupButton(_btnRefreshSlots, "刷新", GlassButton.Kind.Secondary, () => { RefreshSlots(); UpdateAccountSummary(); });
        SetupButton(_btnOpenRoot, "打开根目录", GlassButton.Kind.Secondary, OpenRoot);
        SetupButton(_btnDeleteSlot, "清除所选账号", GlassButton.Kind.Danger, DeleteSelectedSlot);

        _tgEnableAccount.CheckedChanged += (_, _) =>
        {
            if (_syncingAccount) return;
            _accountDraft.Enabled = _tgEnableAccount.Checked;
            // 关掉独立账号环境时，游戏数据隔离也一并关掉（父开关关闭时它不生效，避免看着矛盾）
            if (!_tgEnableAccount.Checked && _tgGameData.Checked)
            {
                _syncingAccount = true;
                _tgGameData.Checked = false;
                _syncingAccount = false;
                _accountDraft.IsolateGameData = false;
            }
            UpdateAccountSummary();
        };
        _tgGameData.CheckedChanged += (_, _) =>
        {
            if (_syncingAccount) return;
            // 打开游戏数据隔离时自动启用独立账号环境（否则映射不生效）
            if (_tgGameData.Checked && !_tgEnableAccount.Checked)
                _tgEnableAccount.Checked = true;
            _accountDraft.IsolateGameData = _tgGameData.Checked;
            if (_tgGameData.Checked) _accountDraft.SeedGameData = true;
            UpdateAccountSummary();
        };
        _slotList.SelectionChanged += (_, _) => UpdateSlotButtons();

        SetupButton(_btnCancel, "取消", GlassButton.Kind.Secondary, () => { DialogResult = DialogResult.Cancel; Close(); });
        SetupButton(_btnApply, "一键配置", GlassButton.Kind.Primary, Commit);

        _cardDir.Controls.AddRange(new Control[]
        {
            _lblDirTitle, _lblDirStatus, _lblDirDetail, _btnDetect, _btnPickDir, _lblDirHint
        });
        _cardPreset.Controls.AddRange(new Control[]
        {
            _lblPresetTitle, _lblPresetHint,
            _lblSkipAnim, _tgSkipAnim, _lblRatio, _tgRatio,
            _lblHighDpi, _tgHighDpi, _lblArrange, _tgArrange,
            _lblAutoVolume, _tgAutoVolume, _lblSequential, _tgSequential,
            _lblTitle, _tgTitle, _lblEco, _tgEco,
            _lblRecord, _tgRecord,
            _lblPresetNote
        });
        _cardAnim.Controls.AddRange(new Control[]
        {
            _lblAnimTitle, _lblAnimStatus, _btnSkipAnimNow, _btnRestoreAnim, _lblAnimHint
        });
        _cardAccount.Controls.AddRange(new Control[]
        {
            _lblAccountTitle, _lblEnableAccount, _tgEnableAccount, _btnAccountDetail,
            _lblGameData, _tgGameData, _lblAccountRoot, _lblAccountHint1, _lblAccountHint2
        });
        _cardSlots.Controls.AddRange(new Control[]
        {
            _lblSlotsTitle, _lblSlotsHint, _slotList,
            _btnRefreshSlots, _btnOpenRoot, _btnDeleteSlot
        });

        Controls.AddRange(new Control[]
        {
            _tabs, _cardDir, _cardPreset, _cardAnim, _cardAccount, _cardSlots, _btnCancel, _btnApply
        });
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

    private void OnTabChanged()
    {
        _tab = _tabs.SelectedIndex;
        ApplyTabVisibility();
        if (_tab == 1) { UpdateAccountSummary(); RefreshSlots(); }
        LayoutAll();
        Invalidate();
    }

    private void ApplyTabVisibility()
    {
        bool p0 = _tab == 0;
        _cardDir.Visible = p0;
        _cardPreset.Visible = p0;
        _cardAnim.Visible = p0;
        _cardAccount.Visible = !p0;
        _cardSlots.Visible = !p0;
    }

    // ============================== 游戏目录 ==============================

    private void SetPath(string path, string source)
    {
        _dirText = path;
        _game = OnmyojiZone.Describe(path, source);
        _animFeedback = null;
        UpdateDirUi();
        UpdateAnimUi();
    }

    private void DetectGame()
    {
        Cursor = Cursors.WaitCursor;
        List<OnmyojiGame> found;
        try { found = OnmyojiZone.Detect(_detectHints); }
        finally { Cursor = Cursors.Default; }

        if (found.Count == 0)
        {
            _animFeedback = null;
            MessageBox.Show(this,
                "没有在常见位置找到阴阳师游戏目录。\n请点「选择目录…」手动指定游戏安装目录（里面要有 Launch.exe 或 bin\\onmyoji.exe）。",
                "阴阳师专区", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _dirText = found[0].Dir;
        _game = found[0];
        _animFeedback = null;
        UpdateDirUi();
        UpdateAnimUi();
        if (found.Count > 1)
            _lblDirDetail.Text = _game.DetailText + $" · 共找到 {found.Count} 个候选，可在「选择目录…」里切换";
    }

    private void PickDir()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "选择阴阳师游戏目录（包含 Launch.exe 或 bin\\onmyoji.exe）",
            UseDescriptionForTitle = true
        };
        string cur = _game?.Dir ?? _dirText;
        try { if (Directory.Exists(cur)) dlg.SelectedPath = cur; } catch { /* 忽略 */ }
        if (dlg.ShowDialog(this) == DialogResult.OK)
            SetPath(dlg.SelectedPath, "手动选择");
    }

    private void UpdateDirUi()
    {
        if (_game is not null)
        {
            _lblDirStatus.Text = "已定位：" + _game.Dir;
            _lblDirStatus.ForeColor = Theme.TextPrimary;
            string src = _game.Source.Length > 0 ? " · 来源：" + _game.Source : "";
            _lblDirDetail.Text = _game.DetailText + src;
            _lblDirDetail.ForeColor = Theme.TextSecondary;
            return;
        }

        if (_dirText.Length == 0)
        {
            _lblDirStatus.Text = "尚未定位阴阳师游戏目录";
            _lblDirStatus.ForeColor = Theme.TextMuted;
            _lblDirDetail.Text = "点「自动查找」，或点「选择目录…」指定游戏目录（包含 Launch.exe 或 bin\\onmyoji.exe）";
        }
        else
        {
            _lblDirStatus.Text = "不是阴阳师游戏目录：" + _dirText;
            _lblDirStatus.ForeColor = Theme.WarnText;
            _lblDirDetail.Text = "这个路径里没有找到 Launch.exe 或 bin\\onmyoji.exe，请重新选择";
        }
        _lblDirDetail.ForeColor = Theme.TextMuted;
        Invalidate();
    }

    // ============================== 登录动画 ==============================

    private void SyncAccountDraftFromUi()
    {
        _accountDraft.Enabled = _tgEnableAccount.Checked;
        _accountDraft.IsolateGameData = _tgGameData.Checked;
        if (_tgGameData.Checked) _accountDraft.SeedGameData = true;
    }

    private void ApplyAnimNow()
    {
        if (_game is null) return;
        SyncAccountDraftFromUi();
        var r = LoginAnimationPatcher.Apply(_game.Dir, _accountDraft);
        _animFeedback = r.Message;
        RefreshGame();
        UpdateAnimUi();
    }

    private void RestoreAnimNow()
    {
        if (_game is null) return;
        SyncAccountDraftFromUi();
        var r = LoginAnimationPatcher.Restore(_game.Dir, _accountDraft);
        _animFeedback = r.Message;
        RefreshGame();
        UpdateAnimUi();
    }

    /// <summary>重新读取游戏目录状态（登录动画状态/备份标记）</summary>
    private void RefreshGame()
    {
        if (_game is null) return;
        string dir = _game.Dir, source = _game.Source;
        _game = OnmyojiZone.Describe(dir, source);
        UpdateDirUi();
    }

    private void UpdateAnimUi()
    {
        bool can = _game is not null && _game.HasClientConfig;
        _btnSkipAnimNow.Enabled = can;
        _btnRestoreAnim.Enabled = can;

        if (_game is null)
        {
            _lblAnimStatus.Text = "当前：未定位游戏目录";
            _lblAnimStatus.ForeColor = Theme.TextMuted;
        }
        else if (!_game.HasClientConfig)
        {
            _lblAnimStatus.Text = "当前：未找到 clientconfig";
            _lblAnimStatus.ForeColor = Theme.WarnText;
        }
        else
        {
            _lblAnimStatus.Text = "当前：" + _game.LoginStateText;
            _lblAnimStatus.ForeColor = _game.LoginVideoSkipped == true ? Theme.SuccessText : Theme.WarnText;
        }

        if (_animFeedback is { Length: > 0 })
        {
            _lblAnimHint.Text = _animFeedback;
            _lblAnimHint.ForeColor = _animFeedback.Contains("占用") || _animFeedback.Contains("失败")
                ? Theme.WarnText : Theme.TextSecondary;
        }
        Invalidate();
    }

    // ============================== 账号与数据 ==============================

    private void RefreshAccountUi()
    {
        _syncingAccount = true;
        _tgEnableAccount.Checked = _accountDraft.Enabled;
        _tgGameData.Checked = _accountDraft.IsolateGameData;
        _syncingAccount = false;
        UpdateAccountSummary();
        RefreshSlots();
    }

    private void UpdateAccountSummary()
    {
        string root = "";
        int count = 0;
        try
        {
            root = AccountEnvironment.ResolveRoot(_accountDraft);
            if (Directory.Exists(root)) count = AccountEnvironment.ListSlots(root).Count;
        }
        catch { root = _accountDraft.RootDir; }

        _lblAccountRoot.Text = "账号根目录：" + (root.Length > 0 ? root : "（未设置）") + $" · {count} 个账号";
        _lblAccountRoot.ForeColor = _accountDraft.Enabled ? Theme.TextSecondary : Theme.TextMuted;
        Invalidate();
    }

    private string CurrentRoot()
    {
        try { return AccountEnvironment.ResolveRoot(_accountDraft); }
        catch { return ""; }
    }

    private void RefreshSlots()
    {
        List<AccountSlotInfo> slots;
        string root = CurrentRoot();
        try
        {
            slots = root.Length > 0 && Directory.Exists(root)
                ? AccountEnvironment.ListSlots(root)
                : new List<AccountSlotInfo>();
        }
        catch { slots = new List<AccountSlotInfo>(); }
        _slotList.SetItems(slots);
        UpdateSlotButtons();
    }

    private void UpdateSlotButtons()
    {
        _btnDeleteSlot.Enabled = _slotList.Selected is not null;
    }

    private void OpenAccountSettings()
    {
        using var dlg = new AccountDialog(_accountDraft.Clone());
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result is null) return;
        _accountDraft = dlg.Result;
        RefreshAccountUi();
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
            MessageBox.Show(this, "无法打开账号根目录：" + ex.Message, "阴阳师专区", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private void DeleteSelectedSlot()
    {
        var sel = _slotList.Selected;
        if (sel is null) return;
        var r = MessageBox.Show(this,
            $"确定要删除账号 {sel.Slot:00} 的整个数据目录吗？\r\n{sel.Dir}\r\n\r\n该账号里的配置、缓存与登录数据都会被删除，无法恢复。",
            "阴阳师专区", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (r != DialogResult.Yes) return;

        if (!AccountEnvironment.DeleteSlot(CurrentRoot(), sel.Slot, out string err))
        {
            MessageBox.Show(this, "删除失败：" + err + "\r\n（如果该账号的实例还在运行，请先结束它）",
                "阴阳师专区", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        RefreshSlots();
        UpdateAccountSummary();
    }

    // ============================== 套用 ==============================

    private void Commit()
    {
        if (_game is null)
        {
            MessageBox.Show(this,
                "请先定位或选择阴阳师游戏目录（目录里要有 Launch.exe 或 bin\\onmyoji.exe）。",
                "阴阳师专区", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        SyncAccountDraftFromUi();

        var opt = new OnmyojiOptions
        {
            SkipLoginAnimation = _tgSkipAnim.Checked,
            FixedRatio = _tgRatio.Checked,
            HighDpi = _tgHighDpi.Checked,
            AutoArrange = _tgArrange.Checked,
            AutoVolume = _tgAutoVolume.Checked,
            SequentialLaunch = _tgSequential.Checked,
            TitleTemplate = _tgTitle.Checked,
            EcoMode = _tgEco.Checked,
            RecordLaunchTime = _tgRecord.Checked,
            // 账号环境由「账号与数据」页的开关与详细设置决定，Build 只做克隆与归一化
            IsolateAccountData = false
        };

        var result = OnmyojiZone.Build(_game, _layoutOrigin, _accountDraft, opt);
        if (opt.SkipLoginAnimation)
        {
            var anim = LoginAnimationPatcher.Apply(_game.Dir, result.Account);
            result.Notes.Add("登录动画：" + anim.Message);
        }

        Result = result;
        DialogResult = DialogResult.OK;
        Close();
    }

    // ============================== 布局 ==============================

    private int PreferredHeight()
    {
        _hDir = S(158);
        _hPreset = S(260);
        _hAnim = S(128);
        _hAccount = S(190);
        _btnH = S(38);
        return TitleBarHeight + S(10) + S(32) + S(12) + _hDir + S(10) + _hPreset + S(10) + _hAnim +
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
        if (_cardDir is null) return;
        LayoutAll();
    }

    private void LayoutAll()
    {
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        if (_hDir == 0) PreferredHeight();

        int pad = S(18);
        int w = ClientSize.Width - pad * 2;
        int y = TitleBarHeight + S(10);

        _tabs.SetBounds(pad, y, S(232), S(32));
        y += S(32) + S(12);

        int btnY = ClientSize.Height - pad - _btnH;
        int contentBottom = btnY - S(14);

        // 推荐配置页
        _cardDir.SetBounds(pad, y, w, _hDir);
        LayoutDirCard();
        int presetY = y + _hDir + S(10);
        _cardPreset.SetBounds(pad, presetY, w, _hPreset);
        LayoutPresetCard();
        int animY = presetY + _hPreset + S(10);
        _cardAnim.SetBounds(pad, animY, w, Math.Max(S(114), contentBottom - animY));
        LayoutAnimCard();

        // 账号与数据页
        _cardAccount.SetBounds(pad, y, w, _hAccount);
        LayoutAccountCard();
        int slotsY = y + _hAccount + S(10);
        _cardSlots.SetBounds(pad, slotsY, w, Math.Max(S(200), contentBottom - slotsY));
        LayoutSlotsCard();

        int right = pad + w;
        _btnApply.SetBounds(right - FitWidth(_btnApply), btnY, FitWidth(_btnApply), _btnH);
        _btnCancel.SetBounds(right - FitWidth(_btnApply) - S(8) - FitWidth(_btnCancel), btnY,
                             FitWidth(_btnCancel), _btnH);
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

    private static Size SizeOf(Label l) => l.GetPreferredSize(Size.Empty);

    private void LayoutDirCard()
    {
        int p = S(18);
        int innerW = _cardDir.Width - p * 2;
        int titleH = SizeOf(_lblDirTitle).Height;
        int y = S(14);

        _lblDirTitle.SetBounds(p, y, innerW, titleH);
        y += titleH + S(6);

        _lblDirStatus.SetBounds(p, y, innerW, S(22));
        y += S(22) + S(2);

        _lblDirDetail.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblDirDetail).Height));
        y += S(16) + S(8);

        int wDetect = FitWidth(_btnDetect);
        int wPick = FitWidth(_btnPickDir);
        _btnDetect.SetBounds(p, y, wDetect, S(30));
        _btnPickDir.SetBounds(p + wDetect + S(8), y, wPick, S(30));
        y += S(30) + S(8);

        _lblDirHint.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblDirHint).Height));
    }

    private void LayoutPresetCard()
    {
        int p = S(18);
        int innerW = _cardPreset.Width - p * 2;
        int titleH = SizeOf(_lblPresetTitle).Height;
        int y = S(14);

        _lblPresetTitle.SetBounds(p, y, innerW, titleH);
        y += titleH + S(6);

        _lblPresetHint.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblPresetHint).Height));
        y += S(16) + S(10);

        int rowH = S(26);
        int rowStep = rowH + S(6);
        int colGap = S(18);
        int colW = (innerW - colGap) / 2;
        int right = p + colW + colGap;

        LayoutPairStart(_lblSkipAnim, _tgSkipAnim, p, y, rowH);
        LayoutPairStart(_lblRatio, _tgRatio, right, y, rowH);
        y += rowStep;
        LayoutPairStart(_lblHighDpi, _tgHighDpi, p, y, rowH);
        LayoutPairStart(_lblArrange, _tgArrange, right, y, rowH);
        y += rowStep;
        LayoutPairStart(_lblAutoVolume, _tgAutoVolume, p, y, rowH);
        LayoutPairStart(_lblSequential, _tgSequential, right, y, rowH);
        y += rowStep;
        LayoutPairStart(_lblTitle, _tgTitle, p, y, rowH);
        LayoutPairStart(_lblEco, _tgEco, right, y, rowH);
        y += rowStep;
        LayoutPairStart(_lblRecord, _tgRecord, p, y, rowH);
        y += rowStep + S(2);

        _lblPresetNote.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblPresetNote).Height));
    }

    private void LayoutAnimCard()
    {
        int p = S(18);
        int innerW = _cardAnim.Width - p * 2;
        int titleH = SizeOf(_lblAnimTitle).Height;
        int y = S(14);

        _lblAnimTitle.SetBounds(p, y, innerW, titleH);
        y += titleH + S(6);

        _lblAnimStatus.SetBounds(p, y, innerW, S(18));
        y += S(18) + S(10);

        int wSkip = FitWidth(_btnSkipAnimNow);
        int wRestore = FitWidth(_btnRestoreAnim);
        _btnSkipAnimNow.SetBounds(p, y, wSkip, S(30));
        _btnRestoreAnim.SetBounds(p + wSkip + S(8), y, wRestore, S(30));
        y += S(30) + S(8);

        _lblAnimHint.SetBounds(p, y, innerW, Math.Max(S(16), SizeOf(_lblAnimHint).Height));
    }

    private void LayoutAccountCard()
    {
        int p = S(18);
        int innerW = _cardAccount.Width - p * 2;
        int titleH = SizeOf(_lblAccountTitle).Height;
        int y = S(14);

        _lblAccountTitle.SetBounds(p, y, innerW, titleH);
        y += titleH + S(8);

        int rowH = S(32);
        LayoutPairStart(_lblEnableAccount, _tgEnableAccount, p, y, rowH);
        int bw = FitWidth(_btnAccountDetail);
        _btnAccountDetail.SetBounds(p + innerW - bw, y, bw, S(30));
        y += rowH + S(8);

        LayoutPairStart(_lblGameData, _tgGameData, p, y, S(26));
        y += S(26) + S(10);

        _lblAccountRoot.SetBounds(p, y, innerW, S(16));
        y += S(16) + S(6);
        _lblAccountHint1.SetBounds(p, y, innerW, S(16));
        y += S(16) + S(2);
        _lblAccountHint2.SetBounds(p, y, innerW, S(16));
    }

    private void LayoutSlotsCard()
    {
        int p = S(18);
        int innerW = _cardSlots.Width - p * 2;
        int titleH = SizeOf(_lblSlotsTitle).Height;
        int y = S(14);

        _lblSlotsTitle.SetBounds(p, y, S(116), titleH);
        _lblSlotsHint.SetBounds(p + S(124), y, innerW - S(124), titleH);
        y += titleH + S(8);

        int rowH = S(32);
        int listH = Math.Max(S(80), _cardSlots.Height - y - S(8) - rowH - S(12));
        _slotList.SetBounds(p, y, innerW, listH);
        y += listH + S(8);

        _btnRefreshSlots.SetBounds(p, y, FitWidth(_btnRefreshSlots), rowH);
        int x = p + FitWidth(_btnRefreshSlots) + S(8);
        _btnOpenRoot.SetBounds(x, y, FitWidth(_btnOpenRoot), rowH);
        _btnDeleteSlot.SetBounds(p + innerW - FitWidth(_btnDeleteSlot), y, FitWidth(_btnDeleteSlot), rowH);
    }
}

/// <summary>两段式胶囊标签栏：浅灰圆角槽 + 选中项白色小胶囊</summary>
internal sealed class PillTabs : Control
{
    private string[] _items = Array.Empty<string>();
    private int _selected;
    private int _hover = -1;

    public event EventHandler? SelectedIndexChanged;

    public PillTabs()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Font = Theme.FontSmallMedium;
        Cursor = Cursors.Hand;
    }

    public int SelectedIndex
    {
        get => _selected;
        set
        {
            int v = Math.Clamp(value, 0, Math.Max(0, _items.Length - 1));
            if (v == _selected) return;
            _selected = v;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetItems(params string[] items)
    {
        _items = items ?? Array.Empty<string>();
        _selected = Math.Clamp(_selected, 0, Math.Max(0, _items.Length - 1));
        Invalidate();
    }

    private int HitTest(Point p)
    {
        if (_items.Length == 0 || !ClientRectangle.Contains(p)) return -1;
        int w = Math.Max(1, Width / _items.Length);
        int idx = p.X / w;
        return Math.Clamp(idx, 0, _items.Length - 1);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h != _hover) { _hover = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hover != -1) { _hover = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int idx = HitTest(e.Location);
            if (idx >= 0) SelectedIndex = idx;
        }
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_items.Length == 0 || Width < 8 || Height < 8) return;

        var full = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        using (var bg = Theme.RoundRect(full, Height / 2f))
        using (var b = new SolidBrush(Theme.TintFill))
            g.FillPath(b, bg);

        int cellW = Width / _items.Length;
        for (int i = 0; i < _items.Length; i++)
        {
            var cell = new Rectangle(i * cellW, 0,
                                     i == _items.Length - 1 ? Width - i * cellW : cellW, Height);
            if (i == _selected)
            {
                var pill = new RectangleF(cell.X + 3f, 3f, cell.Width - 6f, Height - 6f);
                using var path = Theme.RoundRect(pill, pill.Height / 2f);
                using var fill = new SolidBrush(Color.White);
                g.FillPath(fill, path);
                using var pen = new Pen(Theme.CardBorder, 1f);
                g.DrawPath(pen, path);
            }
            else if (i == _hover)
            {
                var pill = new RectangleF(cell.X + 3f, 3f, cell.Width - 6f, Height - 6f);
                using var path = Theme.RoundRect(pill, pill.Height / 2f);
                using var fill = new SolidBrush(Color.FromArgb(120, 255, 255, 255));
                g.FillPath(fill, path);
            }

            Theme.DrawText(g, _items[i], Font,
                i == _selected ? Theme.TextPrimary : Theme.TextSecondary,
                cell, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
