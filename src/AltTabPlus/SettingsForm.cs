using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AltTabPlus
{
    /// <summary>
    /// 设置窗口：无边框圆角版式，分组底 / 行分隔线 / 静态文字全部自绘，
    /// 交互件改用 UiControls 的自绘控件（开关 / 下拉 / 组合键录入 / 按钮）。
    /// 逻辑与旧版完全一致：读写 AppSettings、组合键冲突检测、开机自启开关，不新增功能。
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private const int HK_SWITCH = 0;
        private const int HK_CLOSE = 1;
        private const int HK_SCOPE = 2;
        private const int HK_VD = 3;

        private const int FORM_W = 720;      // 96 DPI 设计宽
        private const int PAD_X = 18;
        private const int HEAD_H = 54;
        private const int ROW_H = 32;
        private const int GROUP_HEAD = 24;
        private const int GROUP_PAD = 4;
        private const int GAP = 8;

        private static SettingsForm _open;

        private readonly AppSettings _settings;
        private readonly Action _onApplied;

        private Palette _pal;

        private Font _fontTitle, _fontSub, _fontGroup, _fontText, _fontHint;

        /// <summary>两个外观下拉的选项名（与面板/设置页文案一一对应）。</summary>
        private static readonly string[] CardSizeNames = { "紧凑", "标准", "大卡片" };
        private static readonly string[] ThemeNames = { "跟随系统", "深色", "浅色" };

        private UiSelect _cardSize, _theme;
        // 外观项（卡片大小 / 配色主题）改为「选中即生效」，故记录打开设置页时的原值，供「取消 / 关闭」回滚
        private readonly CardSizePreset _snapCardSize;
        private readonly ThemeMode _snapTheme;
        private bool _committed;
        private UiSwitch _badges, _subtitle, _scopeAll, _allVd, _startup;
        private readonly UiKeycap[] _hkBoxes = new UiKeycap[4];
        private UiButton _btnOk, _btnCancel, _btnApply, _btnReset, _btnClose;

        private readonly List<Group> _groups = new List<Group>();
        private int _footerLineY;
        private Rectangle _statusRect;
        private string _statusText = "";
        private bool _statusBad;

        private int _hkSwitchMods, _hkSwitchKey;
        private int _hkCloseMods, _hkCloseKey;
        private int _hkScopeMods, _hkScopeKey;
        private int _hkVdMods, _hkVdKey;

        private bool _dragging;
        private Point _dragCursor;
        private Point _dragForm;

        /// <summary>一个设置分组：标题、外框、若干行的标签与行矩形、可选提示行。</summary>
        private sealed class Group
        {
            public string Title;
            public Rectangle Rect;
            public string[] Labels;
            public Rectangle[] Rows;
            public string Hint;
            public Rectangle HintRect;
        }

        // ---------------------------------------------------------------- 打开入口

        public static void ShowOnce(AppSettings settings, Action onApplied)
        {
            if (_open != null && !_open.IsDisposed)
            {
                try
                {
                    if (_open.WindowState == FormWindowState.Minimized)
                        _open.WindowState = FormWindowState.Normal;
                    _open.BringToFront();
                    _open.Activate();
                }
                catch { }
                return;
            }

            SettingsForm form = null;
            try
            {
                form = new SettingsForm(settings, onApplied);
                // 先把窗口句柄显式建出来：一旦窗口类注册失败（Win32 1410「类已存在」），
                // 异常在这里就被捕获，不会给用户留一个半成品白窗。
                form.CreateControl();
                _open = form;
                form.Show();
            }
            catch (Exception ex)
            {
                try { if (form != null) form.Dispose(); } catch { }
                _open = null;
                ReportOpenFailure(ex);
            }
        }

        /// <summary>打开失败时：写日志 + 弹出真实原因（含错误码与本进程窗口类清单）。</summary>
        private static void ReportOpenFailure(Exception ex)
        {
            Program.LogException("Settings", ex);

            int code = 0;
            var w32 = ex as Win32Exception;
            if (w32 != null) code = w32.NativeErrorCode;

            string msg = "设置窗口打开失败：" + ex.Message
                + (code != 0 ? "\n\n错误码：" + code : "")
                + "\n\n诊断已写入日志：" + Program.LogPath
                + "\n\n当前进程的窗口类：\n" + Program.ClassDiagnostics();

            try
            {
                MessageBox.Show(msg, "AltTabPlus",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch { }
        }

        // ---------------------------------------------------------------- 构造

        private SettingsForm(AppSettings settings, Action onApplied)
        {
            _settings = settings;
            _onApplied = onApplied;

            _hkSwitchMods = settings.SwitchMods; _hkSwitchKey = settings.SwitchKey;
            _hkCloseMods = settings.CloseMods; _hkCloseKey = settings.CloseKey;
            _hkScopeMods = settings.ScopeMods; _hkScopeKey = settings.ScopeKey;
            _hkVdMods = settings.VdMods; _hkVdKey = settings.VdKey;

            _pal = settings.ResolveDark() ? Palette.Dark() : Palette.Light();

            Text = "AltTabPlus - 设置";
            Icon = AppResources.AppIcon;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font(UiPaint.PickFamily(), 9.5f);

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = _pal.PanelBack;

            // 透明子控件的重绘会走父窗口的 Paint 事件（不走 OnPaint 覆写），
            // 所以整套自绘都挂在 Paint 事件上，删掉 OnPaintBackground 的默认填充。
            Paint += Form_Paint;

            BuildFonts();
            BuildLayout();
            BuildControls();
            ApplyToControls(_settings);
            _startup.Checked = AppSettings.IsStartupEnabled();

            _snapCardSize = _settings.CardSize;
            _snapTheme = _settings.Theme;
        }

        private void BuildFonts()
        {
            var fam = Font.FontFamily;
            float b = Font.Size;
            _fontTitle = new Font(fam, b * 1.30f, FontStyle.Bold);
            _fontSub = new Font(fam, b * 0.92f, FontStyle.Regular);
            _fontGroup = new Font(fam, b * 1.00f, FontStyle.Bold);
            _fontText = new Font(fam, b * 1.00f, FontStyle.Regular);
            _fontHint = new Font(fam, b * 0.92f, FontStyle.Regular);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // 句柄建立后 AutoScale 已完成，字体基准可能被缩放，这里按最终字号重建自绘字体。
            BuildFonts();
            ApplyRoundRegion();
        }

        private void ApplyRoundRegion()
        {
            try
            {
                using (var p = UiPaint.Rounded(new Rectangle(0, 0, Width, Height), 16))
                    Region = new Region(p);
            }
            catch { }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // 背景统一在 Form_Paint 里画，这里留空避免与渐变底色打架。
        }

        // ---------------------------------------------------------------- 布局

        private void BuildLayout()
        {
            _groups.Clear();

            int w = FORM_W - PAD_X * 2;
            int y = HEAD_H;

            var appearance = new Group
            {
                Title = "外观",
                Labels = new[]
                {
                    "卡片大小",
                    "配色主题",
                    "卡片显示序号角标（按住 Alt 按数字键直选）",
                    "卡片底部显示应用名副标题"
                }
            };
            appearance.Rect = new Rectangle(PAD_X, y, w,
                GROUP_HEAD + appearance.Labels.Length * ROW_H + GROUP_PAD);
            appearance.Rows = SplitRows(appearance);
            _groups.Add(appearance);
            y = appearance.Rect.Bottom + GAP;

            var scope = new Group
            {
                Title = "切换范围",
                Labels = new[]
                {
                    "默认显示所有屏幕的窗口（关闭则只切鼠标所在屏）",
                    "显示其他虚拟桌面的窗口"
                }
            };
            scope.Rect = new Rectangle(PAD_X, y, w, GROUP_HEAD + 2 * ROW_H + 34 + GROUP_PAD);
            scope.Rows = SplitRows(scope);
            scope.Hint = "提示：面板打开时，按住 Alt 再按 `（Tab 上方）可临时切换「当前屏 / 全部屏」；"
                + "按住 Alt 再按 V 可临时切换是否包含其他虚拟桌面的窗口。";
            scope.HintRect = new Rectangle(scope.Rect.X + 14, scope.Rows[1].Bottom + 1,
                scope.Rect.Width - 28, 32);
            _groups.Add(scope);
            y = scope.Rect.Bottom + GAP;

            var hotkey = new Group
            {
                Title = "快捷键",
                Labels = new[]
                {
                    "打开 / 切换窗口",
                    "关闭选中窗口",
                    "切换显示范围",
                    "切换虚拟桌面范围"
                }
            };
            hotkey.Rect = new Rectangle(PAD_X, y, w,
                GROUP_HEAD + 4 * ROW_H + 20 + 18 + GROUP_PAD);
            hotkey.Rows = SplitRows(hotkey);
            hotkey.Hint = "点右侧方框，再按下要用的组合键即可录入（需含 Alt / Ctrl / Shift）。";
            hotkey.HintRect = new Rectangle(hotkey.Rect.X + 14, hotkey.Rows[3].Bottom + 1,
                hotkey.Rect.Width - 28, 18);
            _statusRect = new Rectangle(hotkey.Rect.X + 14, hotkey.HintRect.Bottom,
                hotkey.Rect.Width - 28, 18);
            _groups.Add(hotkey);
            y = hotkey.Rect.Bottom + GAP;

            var general = new Group
            {
                Title = "常规",
                Labels = new[] { "开机时自动启动" }
            };
            general.Rect = new Rectangle(PAD_X, y, w, GROUP_HEAD + ROW_H + GROUP_PAD);
            general.Rows = SplitRows(general);
            _groups.Add(general);

            _footerLineY = general.Rect.Bottom + GAP;
            ClientSize = new Size(FORM_W, _footerLineY + 12 + 32 + 12);
        }

        private static Rectangle[] SplitRows(Group g)
        {
            var rows = new Rectangle[g.Labels.Length];
            for (int i = 0; i < rows.Length; i++)
                rows[i] = new Rectangle(g.Rect.X, g.Rect.Y + GROUP_HEAD + i * ROW_H,
                    g.Rect.Width, ROW_H);
            return rows;
        }

        private void PlaceRight(Group g, int rowIndex, Control c, int cw, int ch)
        {
            var rr = g.Rows[rowIndex];
            c.Size = new Size(cw, ch);
            c.Location = new Point(rr.Right - 14 - cw, rr.Y + (rr.Height - ch) / 2);
        }

        // ---------------------------------------------------------------- 控件

        private void BuildControls()
        {
            int grLook = 0, grScope = 1, grHotkey = 2, grGeneral = 3;

            _cardSize = new UiSelect { Pal = _pal };
            _cardSize.SetItems(CardSizeNames);
            _cardSize.SelectedIndexChanged += delegate { ApplyLookLive(); };
            PlaceRight(_groups[grLook], 0, _cardSize, 150, 28);
            Controls.Add(_cardSize);

            _theme = new UiSelect { Pal = _pal };
            _theme.SetItems(ThemeNames);
            PlaceRight(_groups[grLook], 1, _theme, 150, 28);
            _theme.SelectedIndexChanged += delegate { RefreshPalette(); ApplyLookLive(); };
            Controls.Add(_theme);

            _badges = new UiSwitch { Pal = _pal };
            PlaceRight(_groups[grLook], 2, _badges, 40, 22);
            Controls.Add(_badges);

            _subtitle = new UiSwitch { Pal = _pal };
            PlaceRight(_groups[grLook], 3, _subtitle, 40, 22);
            Controls.Add(_subtitle);

            _scopeAll = new UiSwitch { Pal = _pal };
            PlaceRight(_groups[grScope], 0, _scopeAll, 40, 22);
            Controls.Add(_scopeAll);

            _allVd = new UiSwitch { Pal = _pal };
            PlaceRight(_groups[grScope], 1, _allVd, 40, 22);
            Controls.Add(_allVd);

            for (int i = 0; i < 4; i++)
            {
                int action = i;
                var box = new UiKeycap { Pal = _pal };
                box.HotkeyCaptured += delegate (int mods, int vk) { OnHotkeyCaptured(action, mods, vk); };
                PlaceRight(_groups[grHotkey], i, box, 170, 28);
                _hkBoxes[i] = box;
                Controls.Add(box);
            }

            _startup = new UiSwitch { Pal = _pal };
            PlaceRight(_groups[grGeneral], 0, _startup, 40, 22);
            Controls.Add(_startup);

            int btnTop = _footerLineY + 12;
            int btnH = 32;

            _btnReset = new UiButton { Pal = _pal, Kind = UiButtonKind.Ghost, Text = "恢复默认" };
            _btnReset.Size = new Size(104, btnH);
            _btnReset.Location = new Point(PAD_X, btnTop);
            _btnReset.Click += delegate { OnResetDefaults(); };
            Controls.Add(_btnReset);

            _btnOk = new UiButton { Pal = _pal, Kind = UiButtonKind.Primary, Text = "确定" };
            _btnOk.Size = new Size(96, btnH);
            _btnOk.Location = new Point(FORM_W - PAD_X - 96, btnTop);
            _btnOk.Click += delegate { if (Commit()) Close(); };
            Controls.Add(_btnOk);

            _btnCancel = new UiButton { Pal = _pal, Kind = UiButtonKind.Ghost, Text = "取消" };
            _btnCancel.Size = new Size(96, btnH);
            _btnCancel.Location = new Point(_btnOk.Left - 96 - 8, btnTop);
            _btnCancel.Click += delegate { Close(); };
            Controls.Add(_btnCancel);

            _btnApply = new UiButton { Pal = _pal, Kind = UiButtonKind.Ghost, Text = "应用" };
            _btnApply.Size = new Size(96, btnH);
            _btnApply.Location = new Point(_btnCancel.Left - 96 - 8, btnTop);
            _btnApply.Click += delegate { Commit(); };
            Controls.Add(_btnApply);

            _btnClose = new UiButton { Pal = _pal, Kind = UiButtonKind.Ghost, Text = "×" };
            _btnClose.Size = new Size(30, 30);
            _btnClose.Location = new Point(FORM_W - PAD_X - 30, 12);
            _btnClose.Click += delegate { Close(); };
            Controls.Add(_btnClose);

            // 下拉展开时，点设置页上任何其它控件都先收起下拉（与系统自带下拉的手感一致）
            foreach (Control c in Controls)
            {
                if (ReferenceEquals(c, _cardSize) || ReferenceEquals(c, _theme)) continue;
                c.MouseDown += delegate { CloseDrops(); };
            }
        }

        // ---------------------------------------------------------------- 绘制

        private void Form_Paint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var full = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
            using (var b = new LinearGradientBrush(full, _pal.PanelBack, _pal.PanelBack2,
                LinearGradientMode.Vertical))
                g.FillRectangle(b, full);

            UiPaint.DrawRounded(g, new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1),
                16, _pal.PanelBorder, 1f);

            TextRenderer.DrawText(g, "AltTabPlus 设置", _fontTitle,
                new Rectangle(PAD_X + 4, 13, 360, 24), _pal.TextColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "同屏窗口切换器 · 外观与行为", _fontSub,
                new Rectangle(PAD_X + 4, 35, 360, 18), _pal.HintText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            foreach (var gr in _groups)
            {
                UiPaint.FillRounded(g, gr.Rect, 12, _pal.GroupBack);
                UiPaint.DrawRounded(g, gr.Rect, 12, _pal.GroupBorder, 1f);

                TextRenderer.DrawText(g, gr.Title, _fontGroup,
                    new Rectangle(gr.Rect.X + 14, gr.Rect.Y + 5, gr.Rect.Width - 28, 18),
                    _pal.GroupTitle,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                for (int i = 0; i < gr.Rows.Length; i++)
                {
                    var rr = gr.Rows[i];
                    TextRenderer.DrawText(g, gr.Labels[i], _fontText,
                        new Rectangle(rr.X + 14, rr.Y, rr.Width - 28 - 190, rr.Height),
                        _pal.TextColor,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                    if (i < gr.Rows.Length - 1 || !string.IsNullOrEmpty(gr.Hint))
                    {
                        using (var p = new Pen(_pal.RowSeparator, 1f))
                            g.DrawLine(p, rr.X + 14, rr.Bottom - 1, rr.Right - 14, rr.Bottom - 1);
                    }
                }

                if (!string.IsNullOrEmpty(gr.Hint))
                    TextRenderer.DrawText(g, gr.Hint, _fontHint, gr.HintRect, _pal.HintText,
                        TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }

            if (!string.IsNullOrEmpty(_statusText))
                TextRenderer.DrawText(g, _statusText, _fontHint, _statusRect,
                    _statusBad ? _pal.Danger : _pal.HintText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            using (var p = new Pen(_pal.RowSeparator, 1f))
                g.DrawLine(p, PAD_X, _footerLineY, ClientSize.Width - PAD_X, _footerLineY);
        }

        // ---------------------------------------------------------------- 调色板切换

        private void RefreshPalette()
        {
          try
          {
            var probe = new AppSettings();
            probe.Theme = (ThemeMode)Math.Max(0, Math.Min(2, _theme.SelectedIndex));
            _pal = probe.ResolveDark() ? Palette.Dark() : Palette.Light();

            BackColor = _pal.PanelBack;
            foreach (Control c in Controls)
            {
                var sw = c as UiSwitch; if (sw != null) { sw.Pal = _pal; continue; }
                var se = c as UiSelect; if (se != null) { se.Pal = _pal; continue; }
                var kc = c as UiKeycap; if (kc != null) { kc.Pal = _pal; continue; }
                var bt = c as UiButton; if (bt != null) { bt.Pal = _pal; continue; }
            }

            Invalidate(true);
            Update();
          }
          catch (Exception ex) { Program.LogException("Palette", ex); }
        }

        /// <summary>两个外观下拉是否有一个正展开。</summary>
        private bool AnyDropOpen()
        {
            return (_cardSize != null && _cardSize.DropOpen)
                || (_theme != null && _theme.DropOpen);
        }

        /// <summary>收起两个外观下拉的弹层。</summary>
        private void CloseDrops()
        {
            if (_cardSize != null) _cardSize.CloseDrop();
            if (_theme != null) _theme.CloseDrop();
        }

        /// <summary>在页脚状态行提示一句（红色表示出错）。</summary>
        private void ShowStatus(string text, bool bad)
        {
            _statusText = text;
            _statusBad = bad;
            Invalidate();
        }

        // ---------------------------------------------------------------- 交互

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            CloseDrops();

            if (e.Button == MouseButtons.Left && e.Y <= HEAD_H)
            {
                _dragging = true;
                _dragCursor = Cursor.Position;
                _dragForm = Location;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;

            var now = Cursor.Position;
            Location = new Point(_dragForm.X + (now.X - _dragCursor.X),
                _dragForm.Y + (now.Y - _dragCursor.Y));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _dragging = false;
            base.OnMouseUp(e);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            CloseDrops();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                // 下拉正展开时，先收下拉；再按一次才关设置页
                if (AnyDropOpen()) { CloseDrops(); return true; }
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_open == this) _open = null;
            // 两个外观项是「选中即生效」的：未点过「确定 / 应用」就关窗时，回滚到打开设置页时的值
            if (!_committed) RevertLookLive();
            base.OnFormClosed(e);
        }

        // ---------------------------------------------------------------- 快捷键录入

        private void OnHotkeyCaptured(int action, int mods, int vk)
        {
            if (!HotkeySpec.IsValidMods(mods) || !HotkeySpec.IsValidKey(vk))
            {
                WarnHotkey(action, "快捷键需包含 Alt / Ctrl / Shift 等修饰键。");
                return;
            }

            if (HotkeyConflicts(action, mods, vk))
            {
                WarnHotkey(action, "该组合键已被其他动作占用，请换一个。");
                return;
            }

            SetHotkey(action, mods, vk);
            ClearHotkeyWarns();
            int m = mods, k = vk;
            SyncHotkeyBox(action, m, k);
        }

        private void SetHotkey(int action, int mods, int vk)
        {
            switch (action)
            {
                case HK_SWITCH: _hkSwitchMods = mods; _hkSwitchKey = vk; break;
                case HK_CLOSE: _hkCloseMods = mods; _hkCloseKey = vk; break;
                case HK_SCOPE: _hkScopeMods = mods; _hkScopeKey = vk; break;
                case HK_VD: _hkVdMods = mods; _hkVdKey = vk; break;
            }
        }

        private bool HotkeyConflicts(int action, int mods, int vk)
        {
            if (action != HK_SWITCH && mods == _hkSwitchMods && vk == _hkSwitchKey) return true;
            if (action != HK_CLOSE && mods == _hkCloseMods && vk == _hkCloseKey) return true;
            if (action != HK_SCOPE && mods == _hkScopeMods && vk == _hkScopeKey) return true;
            if (action != HK_VD && mods == _hkVdMods && vk == _hkVdKey) return true;
            return false;
        }

        private void WarnHotkey(int action, string msg)
        {
            ClearHotkeyWarns();
            if (action >= 0 && action < _hkBoxes.Length && _hkBoxes[action] != null)
                _hkBoxes[action].Warn = true;
            _statusText = msg;
            _statusBad = true;
            Invalidate();
        }

        private void ClearHotkeyWarns()
        {
            for (int i = 0; i < _hkBoxes.Length; i++)
                if (_hkBoxes[i] != null) _hkBoxes[i].Warn = false;

            _statusText = "";
            _statusBad = false;
            Invalidate();
        }

        private void SyncHotkeyBox(int action, int mods, int vk)
        {
            var box = _hkBoxes[action];
            if (box != null) box.Caption = HotkeySpec.Describe(mods, vk);
        }

        // ---------------------------------------------------------------- 读写设置

        /// <summary>把一份设置的值同步到界面控件（“恢复默认”时复用）。</summary>
        private void ApplyToControls(AppSettings s)
        {
            _cardSize.SelectedIndex = Math.Max(0, Math.Min(2, (int)s.CardSize));
            _theme.SelectedIndex = Math.Max(0, Math.Min(2, (int)s.Theme));
            _badges.Checked = s.ShowNumberBadges;
            _subtitle.Checked = s.ShowAppSubtitle;
            _scopeAll.Checked = s.ScopeAllMonitors;
            _allVd.Checked = s.ShowAllVirtualDesktops;
            _startup.Checked = s.RunAtStartup;

            _hkSwitchMods = s.SwitchMods; _hkSwitchKey = s.SwitchKey;
            _hkCloseMods = s.CloseMods; _hkCloseKey = s.CloseKey;
            _hkScopeMods = s.ScopeMods; _hkScopeKey = s.ScopeKey;
            _hkVdMods = s.VdMods; _hkVdKey = s.VdKey;

            SyncHotkeyBox(HK_SWITCH, _hkSwitchMods, _hkSwitchKey);
            SyncHotkeyBox(HK_CLOSE, _hkCloseMods, _hkCloseKey);
            SyncHotkeyBox(HK_SCOPE, _hkScopeMods, _hkScopeKey);
            SyncHotkeyBox(HK_VD, _hkVdMods, _hkVdKey);

            ClearHotkeyWarns();
        }

        /// <summary>
        /// 外观项（卡片大小 / 配色主题）「选中即生效」：写回设置、落盘并立即刷新面板。
        /// 这两项是纯外观设置，改完希望能马上看到效果，不必先点「确定」。
        /// </summary>
        private void ApplyLookLive()
        {
            try
            {
                _settings.CardSize = (CardSizePreset)Math.Max(0, Math.Min(2, _cardSize.SelectedIndex));
                _settings.Theme = (ThemeMode)Math.Max(0, Math.Min(2, _theme.SelectedIndex));
                _settings.Save();

                // 写配置失败时不再静默：页脚状态行直接说出来，并写日志
                if (!string.IsNullOrEmpty(_settings.LastSaveError))
                {
                    Program.LogException("ApplyLook.Save", new Exception(_settings.LastSaveError));
                    ShowStatus("外观已立即生效，但写入配置文件失败：" + _settings.LastSaveError, true);
                }
                else
                {
                    string cs = CardSizeNames[Math.Max(0, Math.Min(2, _cardSize.SelectedIndex))];
                    string th = ThemeNames[Math.Max(0, Math.Min(2, _theme.SelectedIndex))];
                    ShowStatus("外观已立即生效：卡片大小 " + cs + " · 配色主题 " + th, false);
                }

                if (_onApplied != null)
                {
                    try { _onApplied(); } catch (Exception ex) { Program.LogException("ApplyLook.Panel", ex); }
                }
            }
            catch (Exception ex)
            {
                Program.LogException("ApplyLook", ex);
                ShowStatus("外观设置没能生效：" + ex.Message, true);
            }
        }

        /// <summary>「取消 / 关闭」时把即时生效的外观项回滚为打开设置页时的值，保证取消语义一致。</summary>
        private void RevertLookLive()
        {
            try
            {
                _settings.CardSize = _snapCardSize;
                _settings.Theme = _snapTheme;
                _settings.Save();
                if (_onApplied != null)
                {
                    try { _onApplied(); } catch (Exception ex) { Program.LogException("RevertLook.Panel", ex); }
                }
            }
            catch (Exception ex) { Program.LogException("RevertLook", ex); }
        }

        /// <summary>「恢复默认」：确认后把全部设置恢复为程序默认值并立即保存生效。</summary>
        private void OnResetDefaults()
        {
            var dr = MessageBox.Show(this,
                "将把外观、切换范围、快捷键和常规设置全部恢复为默认值。\n"
                + "快捷键默认：切换窗口 Alt+Tab、关闭窗口 Alt+W、切换显示范围 Alt+`、切换虚拟桌面范围 Alt+V。\n\n"
                + "确定要恢复默认并立即生效吗？",
                "恢复默认设置", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (dr != DialogResult.OK) return;

            ApplyToControls(new AppSettings());
            Commit();
        }

        /// <summary>把控件值写回设置并持久化 / 应用。返回是否成功。</summary>
        private bool Commit()
        {
            string step = "读界面值";
            try
            {
                _settings.CardSize = (CardSizePreset)Math.Max(0, Math.Min(2, _cardSize.SelectedIndex));
                _settings.Theme = (ThemeMode)Math.Max(0, Math.Min(2, _theme.SelectedIndex));
                step = "写内存设置";
                _settings.ShowAllVirtualDesktops = _allVd.Checked;
                _settings.ScopeAllMonitors = _scopeAll.Checked;
                _settings.RunAtStartup = _startup.Checked;
                _settings.ShowNumberBadges = _badges.Checked;
                _settings.ShowAppSubtitle = _subtitle.Checked;

                step = "写快捷键";
                _settings.SwitchMods = _hkSwitchMods;
                _settings.SwitchKey = _hkSwitchKey;
                _settings.CloseMods = _hkCloseMods;
                _settings.CloseKey = _hkCloseKey;
                _settings.ScopeMods = _hkScopeMods;
                _settings.ScopeKey = _hkScopeKey;
                _settings.VdMods = _hkVdMods;
                _settings.VdKey = _hkVdKey;

                step = "写配置文件";
                _settings.Save();
                if (!string.IsNullOrEmpty(_settings.LastSaveError))
                    throw new InvalidOperationException("配置文件写入失败：" + _settings.LastSaveError);

                step = "写开机自启";
                AppSettings.SetStartup(_startup.Checked);

                _committed = true;
                step = "刷新面板";
                if (_onApplied != null)
                {
                    try { _onApplied(); } catch (Exception ex) { Program.LogException("Commit.Panel", ex); }
                }
                ClearHotkeyWarns();
                return true;
            }
            catch (Exception ex)
            {
                // 出错时说明卡在哪一步、原因是什么，并写日志，不再只给一句笼统提示
                Program.LogException("Commit", ex);
                ShowStatus("保存设置失败（" + step + "）：" + ex.Message, true);
                try
                {
                    MessageBox.Show(this,
                        "保存设置失败，出错步骤：" + step + "\n\n"
                        + ex.Message + "\n\n诊断日志：" + Program.LogPath,
                        "AltTabPlus", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch { }
                return false;
            }
        }
    }
}
