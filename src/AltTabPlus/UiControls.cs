using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AltTabPlus
{
    /// <summary>自绘控件共用的绘制辅助与小工具。</summary>
    internal static class UiPaint
    {
        /// <summary>圆角矩形路径。</summary>
        public static GraphicsPath Rounded(Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            if (d <= 0 || r.Width <= 0 || r.Height <= 0) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRounded(Graphics g, Rectangle r, int radius, Color color)
        {
            using (var path = Rounded(r, radius))
            using (var b = new SolidBrush(color))
                g.FillPath(b, path);
        }

        public static void DrawRounded(Graphics g, Rectangle r, int radius, Color color, float width)
        {
            using (var path = Rounded(r, radius))
            using (var pen = new Pen(color, width))
                g.DrawPath(pen, path);
        }

        /// <summary>面板与设置页共用的字体族：优先 Win11 的 Segoe UI Variable，中文回退雅黑。</summary>
        public static string PickFamily()
        {
            foreach (var name in new[] { "Segoe UI Variable Text", "Segoe UI Variable", "Segoe UI", "Microsoft YaHei UI" })
            {
                try
                {
                    using (var f = new FontFamily(name))
                    {
                        if (f != null) return name;
                    }
                }
                catch { }
            }
            return "Arial";
        }

        public static Color Mix(Color a, Color b, double t)
        {
            t = t < 0 ? 0 : (t > 1 ? 1 : t);
            return Color.FromArgb(a.A,
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static Color Lighten(Color c, double t) { return Mix(c, Color.White, t); }
        public static Color Darken(Color c, double t) { return Mix(c, Color.Black, t); }
    }

    /// <summary>自绘开关（替代 CheckBox）：40×22 胶囊，左侧关、右侧开，滑块为圆点。</summary>
    internal sealed class UiSwitch : Control
    {
        private Palette _pal = Palette.Dark();
        private bool _checked;
        private bool _hot;

        public UiSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Size = new Size(40, 22);
            TabStop = false;
            BackColor = Color.Transparent;
        }

        public Palette Pal { get { return _pal; } set { _pal = value; Invalidate(); } }

        public bool Checked
        {
            get { return _checked; }
            set { if (_checked != value) { _checked = value; Invalidate(); } }
        }

        public event EventHandler CheckedChanged;

        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            _checked = !_checked;
            Invalidate();
            var h = CheckedChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var track = new Rectangle(0, 0, Width - 1, Height - 1);
            Color back = _checked ? _pal.SwitchOnBack : _pal.SwitchOffBack;
            if (_hot) back = _checked ? UiPaint.Lighten(back, 0.08) : UiPaint.Lighten(back, 0.06);
            UiPaint.FillRounded(g, track, track.Height / 2, back);
            UiPaint.DrawRounded(g, track, track.Height / 2, _pal.CtrlBorder, 1f);

            int kd = Height - 6;
            int kx = _checked ? Width - kd - 3 : 3;
            var knob = new Rectangle(kx, 3, kd, kd);
            UiPaint.FillRounded(g, knob, kd / 2, _checked ? Color.White : _pal.SwitchKnobOff);
        }
    }

    internal enum UiButtonKind
    {
        Primary = 0,
        Ghost = 1
    }

    /// <summary>自绘按钮：Primary 为强调色实底，Ghost 为描边按钮。</summary>
    internal sealed class UiButton : Control
    {
        private Palette _pal = Palette.Dark();
        private bool _hot, _down;

        public UiButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
            TabStop = false;
        }

        public Palette Pal { get { return _pal; } set { _pal = value; Invalidate(); } }
        public UiButtonKind Kind { get; set; }

        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color back, border, text;
            if (Kind == UiButtonKind.Primary)
            {
                back = _pal.Accent;
                if (_hot) back = UiPaint.Lighten(back, 0.10);
                if (_down) back = UiPaint.Darken(back, 0.14);
                border = back;
                text = _pal.AccentText;
            }
            else
            {
                back = _hwGhost();
                border = UiPaint.Mix(_pal.CtrlBorder, _pal.TextColor, _hot ? 0.28 : 0.06);
                text = _pal.CtrlText;
            }

            UiPaint.FillRounded(g, r, 8, back);
            UiPaint.DrawRounded(g, r, 8, border, 1f);

            TextRenderer.DrawText(g, Text, Font, r, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        private Color _hwGhost()
        {
            if (_down) return UiPaint.Mix(_pal.CtrlBack, _pal.TextColor, 0.14);
            if (_hot) return UiPaint.Mix(_pal.CtrlBack, _pal.TextColor, 0.08);
            return _pal.CtrlBack;
        }
    }

    /// <summary>切换面板与托盘菜单共用的下拉菜单渲染器：圆角项、悬停高亮、极淡分隔线。</summary>
    internal sealed class UiMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Palette _pal;

        public UiMenuRenderer(Palette pal) : base(new UiMenuColorTable(pal))
        {
            _pal = pal;
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(_pal.MenuBack);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var b = e.AffectedBounds;
            using (var pen = new Pen(_pal.MenuBorder))
                e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var item = e.Item;
            if (!item.Selected && !item.Pressed) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(1, 1, item.Width - 2, item.Height - 2);
            UiPaint.FillRounded(g, r, 7, _pal.MenuHover);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var g = e.Graphics;
            int y = e.Item.Height / 2;
            using (var pen = new Pen(_pal.MenuSeparator))
                g.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = (e.Item.ForeColor == Color.Empty) ? _pal.MenuText : e.Item.ForeColor;
            base.OnRenderItemText(e);
        }
    }

    internal sealed class UiMenuColorTable : ProfessionalColorTable
    {
        private readonly Palette _pal;

        public UiMenuColorTable(Palette pal)
        {
            _pal = pal;
            UseSystemColors = false;
        }

        public override Color ToolStripDropDownBackground { get { return _pal.MenuBack; } }
        public override Color MenuItemSelected { get { return Color.Transparent; } }
        public override Color MenuItemSelectedGradientBegin { get { return Color.Transparent; } }
        public override Color MenuItemSelectedGradientEnd { get { return Color.Transparent; } }
        public override Color MenuItemPressedGradientBegin { get { return Color.Transparent; } }
        public override Color MenuItemPressedGradientEnd { get { return Color.Transparent; } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuBorder { get { return Color.Transparent; } }
        public override Color ImageMarginGradientBegin { get { return _pal.MenuBack; } }
        public override Color ImageMarginGradientMiddle { get { return _pal.MenuBack; } }
        public override Color ImageMarginGradientEnd { get { return _pal.MenuBack; } }
        public override Color SeparatorDark { get { return _pal.MenuSeparator; } }
        public override Color SeparatorLight { get { return _pal.MenuSeparator; } }
    }

    /// <summary>
    /// 自绘下拉选择框：外观与设计稿一致（圆角底 + 当前项 + 右侧箭头），
    /// 点击弹出菜单列表（ToolStripDropDown 承载，复用同一套深/浅配色）。
    /// </summary>
    internal sealed class UiSelect : Control
    {
        private Palette _pal = Palette.Dark();
        private readonly List<string> _items = new List<string>();
        private int _sel;
        private bool _hot;
        private ToolStripDropDown _dd;

        public UiSelect()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
            TabStop = false;
        }

        public Palette Pal { get { return _pal; } set { _pal = value; Invalidate(); } }

        public void SetItems(IEnumerable<string> items)
        {
            _items.Clear();
            if (items != null) foreach (var s in items) _items.Add(s);
            if (_sel >= _items.Count) _sel = Math.Max(0, _items.Count - 1);
            Invalidate();
        }

        public int SelectedIndex
        {
            get { return _sel; }
            set
            {
                int v = value;
                if (v < 0) v = 0;
                if (_items.Count > 0 && v > _items.Count - 1) v = _items.Count - 1;
                if (_sel == v) return;
                _sel = v;
                Invalidate();
            }
        }

        public event EventHandler SelectedIndexChanged;

        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            OpenDrop();
        }

        public void CloseDrop()
        {
            if (_dd != null)
            {
                try { _dd.Close(); } catch { }
                try { _dd.Dispose(); } catch { }
                _dd = null;
            }
        }

        private void OpenDrop()
        {
            if (_items.Count == 0) return;
            CloseDrop();

            var dd = new ToolStripDropDown();
            dd.AutoSize = true;
            dd.Padding = new Padding(S(4));
            dd.Margin = Padding.Empty;
            dd.DropShadowEnabled = false;
            dd.BackColor = _pal.MenuBack;
            dd.Renderer = new UiMenuRenderer(_pal);
            dd.Font = Font;

            int itemW = Math.Max(S(60), Width - S(8));
            int itemH = S(30);
            for (int i = 0; i < _items.Count; i++)
            {
                var mi = new ToolStripMenuItem(_items[i]);
                mi.AutoSize = false;
                mi.Size = new Size(itemW, itemH);
                mi.Padding = new Padding(S(8), 0, S(8), 0);
                mi.TextAlign = ContentAlignment.MiddleLeft;
                mi.ForeColor = _pal.MenuText;
                if (i == _sel)
                {
                    try { mi.Font = new Font(Font, FontStyle.Bold); } catch { }
                }
                int idx = i;
                mi.Click += delegate { SetSel(idx); CloseDrop(); };
                // 兜底：万一点击回调因下拉关闭时序未触发，再用 MouseUp 写一次选中值（SetSel 幂等）
                mi.MouseUp += delegate { SetSel(idx); };
                dd.Items.Add(mi);
            }

            dd.Opened += delegate
            {
                try
                {
                    dd.Region = new Region(UiPaint.Rounded(
                        new Rectangle(0, 0, dd.Width, dd.Height), S(10)));
                }
                catch { }
            };
            dd.Closed += delegate
            {
                _dd = null;
                try { dd.Dispose(); } catch { }
            };

            _dd = dd;
            dd.Show(this, new Point(0, Height + S(2)));
        }

        private void SetSel(int idx)
        {
            if (idx < 0 || idx >= _items.Count) return;
            if (_sel != idx)
            {
                _sel = idx;
                Invalidate();
                var h = SelectedIndexChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        private int S(int v)
        {
            int dpi = 96;
            try { dpi = DeviceDpi; } catch { }
            return (int)Math.Round(v * dpi / 96.0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            UiPaint.FillRounded(g, r, 7, _hot ? UiPaint.Mix(_pal.CtrlBack, _pal.TextColor, 0.06) : _pal.CtrlBack);
            UiPaint.DrawRounded(g, r, 7, _pal.CtrlBorder, 1f);

            string text = (_sel >= 0 && _sel < _items.Count) ? _items[_sel] : "";
            int arrowW = S(16);
            var tr = new Rectangle(S(10), 0, Math.Max(1, Width - S(10) - arrowW - S(6)), Height);
            TextRenderer.DrawText(g, text, Font, tr, _pal.CtrlText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            // 右侧向下箭头
            int cx = Width - S(6) - arrowW / 2;
            int cy = Height / 2;
            int hw = S(5), hh = S(3);
            using (var pen = new Pen(_pal.CtrlText, Math.Max(1f, 1.4f * DeviceDpi / 96f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, cx - hw, cy - hh, cx, cy + hh);
                g.DrawLine(pen, cx, cy + hh, cx + hw, cy - hh);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) CloseDrop();
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// 快捷键录制框：点击后获得焦点，按下“修饰键 + 主键”的组合即回调。
    /// 行为与旧版设置页的录制 TextBox 完全一致：只按修饰键不生效、可与其它动作冲突时由调用方拒绝。
    /// </summary>
    internal sealed class UiKeycap : Control
    {
        private Palette _pal = Palette.Dark();
        private bool _hot;

        public UiKeycap()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
            TabStop = false;
        }

        public Palette Pal { get { return _pal; } set { _pal = value; Invalidate(); } }

        /// <summary>框内显示的文字（由调用方写入，形如 “Alt + Tab”）。</summary>
        public string Caption
        {
            get { return Text; }
            set { Text = value == null ? "" : value; Invalidate(); }
        }

        /// <summary>是否需要绘制提示红框（例如冲突、无效）。</summary>
        public bool Warn { get; set; }

        /// <summary>录制到组合键：(mods, vk)。mods 为 HotkeySpec.MOD_* 位组合。</summary>
        public event Action<int, int> HotkeyCaptured;

        public void FocusBox()
        {
            try { Focus(); } catch { }
        }

        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left) FocusBox();
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys keyData) { return true; }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            int vk = (int)e.KeyCode;
            if (HotkeySpec.IsModifierKey(vk)) return;   // 只按下了修饰键，继续等主键

            int mods = 0;
            if ((e.Modifiers & Keys.Control) != 0) mods |= HotkeySpec.MOD_CTRL;
            if ((e.Modifiers & Keys.Alt) != 0) mods |= HotkeySpec.MOD_ALT;
            if ((e.Modifiers & Keys.Shift) != 0) mods |= HotkeySpec.MOD_SHIFT;

            var h = HotkeyCaptured;
            if (h != null) h(mods, vk);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color border = Warn
                ? _pal.Danger
                : (Focused ? _pal.Accent : (_hot ? UiPaint.Mix(_pal.CtrlBorder, _pal.TextColor, 0.28) : _pal.CtrlBorder));
            UiPaint.FillRounded(g, r, 7, Focused
                ? UiPaint.Mix(_pal.CtrlBack, _pal.TextColor, 0.06)
                : _pal.CtrlBack);
            UiPaint.DrawRounded(g, r, 7, border, Focused ? 1.6f : 1f);

            TextRenderer.DrawText(g, Caption, Font, r, _pal.CtrlText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }
}
