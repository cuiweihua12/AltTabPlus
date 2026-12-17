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
    /// 自绘下拉选择框：闭合态与设计稿一致（圆角底 + 当前项 + 右侧箭头）。
    /// 点击后弹出的是一个独立的“弹层小窗口”（见 UiSelectPopup），
    /// 内容与点击位置都由程序自己绘制与判定，不经过 ToolStrip 的下拉机制。
    /// </summary>
    internal sealed class UiSelect : Control
    {
        private Palette _pal = Palette.Dark();
        private readonly List<string> _items = new List<string>();
        private int _sel;
        private bool _hot;
        private UiSelectPopup _drop;

        public UiSelect()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
            TabStop = false;
        }

        public Palette Pal
        {
            get { return _pal; }
            set
            {
                _pal = value;
                if (_drop != null) _drop.Pal = value;
                Invalidate();
            }
        }

        /// <summary>弹层是否正在展开。</summary>
        public bool DropOpen { get { return _drop != null; } }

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

        // 展开 / 收起改在“按下”阶段完成：Click 事件依赖 MouseUp 送达，
        // 在无边框窗体上第一次按下往往被“激活窗体”的流程吃掉，表现为“第一次点不动、第二次才行”。
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (_drop != null) { CloseDrop(); return; }   // 再点一次即收起
            OpenDrop();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            // 展开 / 收起已在 OnMouseDown 完成；这里留空，避免同一次点击把刚展开的弹层又收掉。
            base.OnMouseClick(e);
        }

        /// <summary>收起弹层（点别处、设置页失活、控件销毁时调用）。</summary>
        public void CloseDrop()
        {
            var d = _drop;
            _drop = null;
            if (d == null) return;
            try { d.Hide(); } catch { }
            try { d.Dispose(); } catch { }
        }

        private void OpenDrop()
        {
            if (_items.Count == 0) return;
            var owner = FindForm();
            if (owner == null) return;

            UiSelectPopup pop = null;
            try
            {
                pop = new UiSelectPopup(_items, _pal, Font, _sel, Dpi());
                pop.Picked += OnPicked;
                pop.ShowFor(this, owner);
                _drop = pop;
            }
            catch (Exception ex)
            {
                if (pop != null) { try { pop.Dispose(); } catch { } }
                _drop = null;
                Program.LogException("UiSelect.Open", ex);
            }
        }

        /// <summary>弹层里点中某一项：立刻写回选中值，弹层的销毁推迟到下一轮消息循环。</summary>
        private void OnPicked(int idx)
        {
            SetSel(idx);

            bool deferred = false;
            var owner = FindForm();
            if (owner != null && !owner.IsDisposed)
            {
                try
                {
                    owner.BeginInvoke((MethodInvoker)delegate { CloseDrop(); });
                    deferred = true;
                }
                catch { deferred = false; }
            }
            if (!deferred) CloseDrop();
        }

        private void SetSel(int idx)
        {
            if (idx < 0 || idx >= _items.Count) return;
            if (_sel == idx) return;
            _sel = idx;
            Invalidate();
            var h = SelectedIndexChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private int Dpi()
        {
            try { return DeviceDpi; } catch { return 96; }
        }

        private int S(int v)
        {
            return (int)Math.Round(v * Dpi() / 96.0);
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

            int cx = Width - S(6) - arrowW / 2;
            int cy = Height / 2;
            int hw = S(5), hh = S(3);
            using (var pen = new Pen(_pal.CtrlText, Math.Max(1f, 1.4f * Dpi() / 96f)))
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
    /// 下拉弹层：一个独立的“不抢焦点”的小窗口，列表内容由本类自己绘制，点中哪一项也由本类按坐标自己判定。
    /// 不涉及 ToolStrip 的下拉机制，因此不会出现“点了没反应”；因为不激活，弹出的同时设置页不会失活。
    /// </summary>
    internal sealed class UiSelectPopup : Form
    {
        private const int WS_EX_NOACTIVATE = 0x08000000;   // 弹出但不抢焦点
        private const int WS_EX_TOOLWINDOW = 0x00000080;   // 不进任务栏 / 不参与 Alt+Tab

        private readonly List<string> _items = new List<string>();
        private readonly Font _font;
        private readonly Font _bold;
        private readonly int _sel;
        private readonly int _pad;
        private readonly int _itemH;
        private Palette _pal;
        private int _hot = -1;

        /// <summary>点中某项后的回调（参数为索引）。</summary>
        public event Action<int> Picked;

        public UiSelectPopup(List<string> items, Palette pal, Font font, int sel, int dpi)
        {
            if (items != null) foreach (var s in items) _items.Add(s);
            _pal = pal;
            _font = font;
            _sel = sel;
            if (dpi <= 0) dpi = 96;
            _pad = (int)Math.Round(4.0 * dpi / 96.0);
            _itemH = (int)Math.Round(30.0 * dpi / 96.0);

            Font bold = null;
            try { bold = new Font(font.FontFamily, font.Size, FontStyle.Bold); } catch { }
            _bold = bold != null ? bold : font;

            // 注意：不设置本窗口的 Font 属性，避免窗口销毁时把设置页共用的字体一起释放掉。
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = pal.MenuBack;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ClientSize = new Size(120, _pad * 2 + Math.Max(1, _items.Count) * _itemH);
        }

        public Palette Pal { get { return _pal; } set { _pal = value; BackColor = value.MenuBack; Invalidate(); } }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        /// <summary>在 anchor 控件正下方弹出；下方空间不足时翻到上方，并整体夹在屏幕工作区内。</summary>
        public void ShowFor(Control anchor, Form owner)
        {
            int w = Math.Max(anchor.Width, S(70));
            int h = _pad * 2 + Math.Max(1, _items.Count) * _itemH;
            ClientSize = new Size(w, h);

            Rectangle wa = Screen.FromControl(anchor).WorkingArea;
            Point topLeft = anchor.PointToScreen(new Point(0, 0));
            Point belowLeft = anchor.PointToScreen(new Point(0, anchor.Height));

            int x = belowLeft.X;
            int y = belowLeft.Y + S(2);
            if (y + h > wa.Bottom) y = topLeft.Y - h - S(2);
            if (y < wa.Top) y = wa.Top;
            if (x + w > wa.Right) x = wa.Right - w;
            if (x < wa.Left) x = wa.Left;

            Location = new Point(x, y);
            if (owner != null && !owner.IsDisposed) Owner = owner;
            ApplyShape();                  // 先按最终尺寸建立命中区域，避免出现“点不到”的窗口期
            Show();
            ApplyShape();                  // Show 之后再校准一次（个别情况下尺寸到此时才最终确定）
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyShape();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            ApplyShape();
        }

        private void ApplyShape()
        {
            try
            {
                using (var p = UiPaint.Rounded(new Rectangle(0, 0, Width, Height), S(8)))
                    Region = new Region(p);
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            UiPaint.FillRounded(g, new Rectangle(0, 0, Width, Height), S(8), _pal.MenuBack);
            UiPaint.DrawRounded(g, new Rectangle(0, 0, Width - 1, Height - 1), S(8), _pal.MenuBorder, 1f);

            for (int i = 0; i < _items.Count; i++)
            {
                var r = ItemRect(i);
                if (i == _hot)
                    UiPaint.FillRounded(g,
                        new Rectangle(r.X + S(2), r.Y + 1, Math.Max(1, r.Width - S(4)), Math.Max(1, r.Height - 2)),
                        S(6), _pal.MenuHover);

                bool cur = (i == _sel);
                TextRenderer.DrawText(g, _items[i], cur ? _bold : _font, r,
                    cur ? _pal.Accent : _pal.MenuText,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                    | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = Hit(e.Location);
            if (idx != _hot) { _hot = idx; Invalidate(); }
        }

        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 0x0003;

        /// <summary>
        /// 拦截 WM_MOUSEACTIVATE 并返回 MA_NOACTIVATE：告诉系统“不要因为这次点击去激活任何窗口，
        /// 直接把点击交给本窗口”。否则第一次点击会被用来激活窗口，本弹层被顺势收起，
        /// 表现为“第一次点不动、第二次才生效”。
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>
        /// 在“按下”阶段就判定并生效。若留到 MouseUp 再处理，第一次点击有较大概率在
        /// 激活流程中被吃掉；按下即生效也符合系统下拉的手感。
        /// </summary>
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = Hit(e.Location);
            if (idx < 0) return;
            _hot = -1;
            try { Hide(); } catch { }      // 先收起，视觉上立即生效
            var h = Picked;
            if (h != null) h(idx);         // 释放本窗口由 UiSelect 在下一轮消息循环里完成
        }

        private int Hit(Point p)
        {
            if (_itemH <= 0) return -1;
            if (p.X < 0 || p.X >= Width) return -1;
            int y = p.Y - _pad;
            if (y < 0) return -1;
            int idx = y / _itemH;
            if (idx < 0 || idx >= _items.Count) return -1;
            return idx;
        }

        private Rectangle ItemRect(int i)
        {
            return new Rectangle(_pad, _pad + i * _itemH, Math.Max(1, Width - _pad * 2), _itemH);
        }

        private int S(int v)
        {
            int dpi = 96;
            try { dpi = DeviceDpi; } catch { }
            return (int)Math.Round(v * dpi / 96.0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _bold != null && !ReferenceEquals(_bold, _font))
            {
                try { _bold.Dispose(); } catch { }
            }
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
