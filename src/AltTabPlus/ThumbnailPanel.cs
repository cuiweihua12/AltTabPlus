using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AltTabPlus
{
    /// <summary>
    /// 切换面板：圆角卡片网格，卡片尺寸固定（缩略区按 16:9 取高），窗口多了换行、右侧细滚动条自由滚动。
    /// 卡片顶部为操作条（序号角标 / 关闭按钮），中部为窗口画面，底部为图标 + 标题(+应用名副标题)。
    /// 缩略图用 DWM 实时缩略图、最小化窗口用静态快照回退。所有尺寸按目标显示器 DPI 缩放。
    /// 视觉对齐《新界面设计稿》：面板 16 / 卡片 12 / 缩略区 8 圆角，选中态为 2px 亮色内描边 + 贴边内发光；
    /// 所有绘制严格落在卡片矩形内（不做外投影），保证局部重绘不留残影。
    /// </summary>
    internal sealed class ThumbnailPanel : Form
    {
        // ---- 布局基准（单位 DIP，96 DPI，取自设计稿）----
        private const int BasePad = 20;          // 面板内边距
        private const int BaseGap = 16;          // 卡片间距
        private const int ScrollBarW = 6;        // 右侧细滚动条宽度
        private const int MinCardW = 140;
        private const int BasePanelMaxW = 2000;
        private const int IconSize = 18;
        private const int RadiusPanel = 16;
        private const int RadiusCard = 12;
        private const int RadiusThumb = 8;
        private const int BaseCardPad = 8;       // 卡片内边距
        private const int BaseTopBarH = 24;      // 顶部操作条（放序号角标 / 关闭按钮）
        private const int BaseThumbTopGap = 6;   // 操作条与缩略区间距
        private const int BaseInfoGap = 8;       // 缩略区与信息条间距
        private const int BaseInfoStripH = 44;   // 底部信息条高度
        private const int BaseBadgeSize = 20;
        private const int BaseCloseSize = 20;

        // 三档卡片尺寸对应的基准最大宽度
        private static int CardBaseWidth(CardSizePreset p)
        {
            switch (p)
            {
                case CardSizePreset.Compact: return 268;
                case CardSizePreset.Large: return 520;
                default: return 392;
            }
        }

        private Palette _pal = Palette.Dark();
        private AppSettings _cfg;
        private bool _allMonitors;

        private List<WindowInfo> _items = new List<WindowInfo>();
        private int _sel;

        // 悬停装弹（沿用 v2）：弹出瞬间合成鼠标移动不能抢走键盘选择
        private const int HoverArmDIP = 8;
        private bool _hoverArmed;
        private Point _anchorMouse;

        private float _scale = 1f;
        private int _padX, _padY, _gap;
        private int _cardPad, _topBarH, _thumbTopGap, _thumbInfoGap;
        private int _cardW, _cardH, _thumbH, _infoStripH, _rowStep;
        private int _cols = 1, _rows = 1;
        private int _panelW, _panelH;
        private int _contentH, _viewH;
        private int _scroll;
        private int _maxScroll;

        // 静态快照后台预抓（供最小化 / 其他虚拟桌面窗口回退显示）。限流并发，避免弹出瞬间 CPU 飙高。
        private static readonly System.Threading.SemaphoreSlim _prefetchGate
            = new System.Threading.SemaphoreSlim(2, 2);
        private readonly HashSet<IntPtr> _prefetching = new HashSet<IntPtr>();

        private readonly Dictionary<IntPtr, IntPtr> _thumbs = new Dictionary<IntPtr, IntPtr>();
        private readonly Dictionary<IntPtr, Bitmap> _captures = new Dictionary<IntPtr, Bitmap>();
        private readonly Dictionary<IntPtr, Bitmap> _icons = new Dictionary<IntPtr, Bitmap>();

        private readonly Font _titleFont;
        private readonly Font _titleFontBold;
        private readonly Font _subFont;
        private readonly Font _badgeFont;

        public event Action<IntPtr> RowActivated;

        /// <summary>点击卡片右上角的关闭按钮时触发，参数为要关闭的窗口句柄。</summary>
        public event Action<IntPtr> CloseRequested;

        /// <summary>当前网格列数（供键盘按行/按页导航）。</summary>
        public int Cols { get { return _cols < 1 ? 1 : _cols; } }

        /// <summary>视口内可见的完整行数（供键盘按页导航）。</summary>
        public int VisibleRows
        {
            get
            {
                if (_rowStep <= 0) return 1;
                int r = _viewH / _rowStep;
                return r < 1 ? 1 : r;
            }
        }

        public ThumbnailPanel()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint
                     | ControlStyles.UserPaint
                     | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);

            _titleFont = new Font(PickFamily(), 10.5f, FontStyle.Regular, GraphicsUnit.Point);
            _titleFontBold = new Font(PickFamily(), 10.5f, FontStyle.Bold, GraphicsUnit.Point);
            _subFont = new Font(PickFamily(), 8.25f, FontStyle.Regular, GraphicsUnit.Point);
            _badgeFont = new Font(PickFamily(), 8.5f, FontStyle.Bold, GraphicsUnit.Point);
        }

        private static string PickFamily()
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

        private int S(int v) { return (int)Math.Round(v * _scale); }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_NOACTIVATE;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;   // 注意：绝不加 WS_EX_LAYERED，否则实时缩略图消失
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
        }

        // ==================== 对外接口 ====================

        public void Configure(AppSettings cfg, bool allMonitors)
        {
            _cfg = cfg;
            _allMonitors = allMonitors;
            _pal = (cfg != null && cfg.ResolveDark()) ? Palette.Dark() : Palette.Light();
            BackColor = _pal.PanelBack;
        }

        /// <summary>
        /// 显示面板。scopeMonitor=IntPtr.Zero 表示全部屏（以虚拟主屏工作区为定位基准）。
        /// </summary>
        public void ShowList(List<WindowInfo> items, int sel, Rectangle anchorWork, IntPtr scopeMonitor, bool allMonitors)
        {
            _allMonitors = allMonitors;
            _items = new List<WindowInfo>(items);
            _sel = sel;

            _scale = scopeMonitor != IntPtr.Zero
                ? Native.GetMonitorScale(scopeMonitor)
                : GetScaleAtPoint(new Point(anchorWork.Left + anchorWork.Width / 2, anchorWork.Top + anchorWork.Height / 2));
            if (_scale <= 0.01f) _scale = 1f;

            IntPtr h = Handle;

            bool layoutChanged = ComputeLayout(anchorWork, _items.Count);
            // 列数 / 是否可滚动 / 面板尺寸变化（如 Alt+V 增减窗口导致换行）时，
            // 旧的 DWM 缩略图句柄不能按新列复用，整体释放后按新布局重建，避免挂错卡片、黑块。
            if (layoutChanged) ResetThumbnailLayout();
            PruneCaches();

            ClientSize = new Size(_panelW, _panelH);
            ApplyRoundRegion();

            int x = anchorWork.Left + (anchorWork.Width - _panelW) / 2;
            int y = anchorWork.Top + (anchorWork.Height - _panelH) / 2;
            Location = new Point(x, y);

            UpdateThumbnails();

            _hoverArmed = false;
            _anchorMouse = Cursor.Position;

            Invalidate();
            if (!Visible) Show();

            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);

            // 三类窗口统一由 UpdateThumbnails 注册 DWM 实时缩略图；只有个别窗口 DWM 注册失败时，
            // 才会在那里按需后台抓 PrintWindow 静态快照兜底，不再一弹出就给跨桌面窗口统一预抓。
        }

        private static float GetScaleAtPoint(Point p)
        {
            var pt = new Native.POINT { X = p.X, Y = p.Y };
            IntPtr mon = Native.MonitorFromPoint(pt, Native.MONITOR_DEFAULTTONEAREST);
            float s = Native.GetMonitorScale(mon);
            return s <= 0.01f ? 1f : s;
        }

        /// <summary>
        /// 只失效单张卡片自身矩形，用于选中变化时局部重绘，避免整窗闪屏。
        /// 卡片的所有绘制（填充/描边/发光/角标）都必须严格落在 CardRect 内，
        /// 越界像素不产生，避免出现残留。所以这里绝不外扩。
        /// </summary>
        private void InvalidateCard(int i)
        {
            if (i < 0 || i >= _items.Count) return;
            var r = CardRect(i);
            if (r.IsEmpty) return;
            Invalidate(r);
        }

        /// <summary>
        /// 只失效“内容视口”并异步重绘：卡片绘制已裁剪到视口，视口外不承载任何卡片像素，
        /// 无需重绘整窗；也刻意不走 RDW_UPDATENOW（同步整窗重绘会造成切换/滚动闪屏）。
        /// </summary>
        private void InvalidateView()
        {
            if (!IsHandleCreated || ClientSize.Width <= 0) return;
            Invalidate(new Rectangle(0, ContentTop, ClientSize.Width, Math.Max(1, _viewH)));
        }

        /// <summary>
        /// 提交一帧滚动：先同步重绘 GDI 卡片层（双缓冲，一次性 Blt 上屏，不闪），
        /// 再在同一个消息处理内把 DWM 实时缩略图定位到新位置。两层在同一次屏幕合成前
        /// 都已到位，用户看到的只有最终态——既不错位，也不会出现滚动时缩略图忽大忽小。
        /// </summary>
        private void RefreshScrollFrame()
        {
            if (!IsHandleCreated) return;
            InvalidateView();       // 标记 GDI 卡片层脏
            Update();               // 同步重绘 GDI 层（双缓冲，不闪）
            UpdateThumbnails();     // 紧接同一消息内定位 DWM 层
        }

        /// <summary>
        /// 后台预抓某窗口的静态快照（供最小化 / 其他虚拟桌面窗口回退显示）。限流并发、按句柄去重，
        /// 抓完回到 UI 线程缓存并只失效对应那张卡片；抓不到就跳过，绝不阻塞 UI。
        /// </summary>
        private void QueuePrefetch(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            if (_captures.ContainsKey(hwnd)) return;
            if (_prefetching.Contains(hwnd)) return;
            _prefetching.Add(hwnd);

            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                Bitmap bmp = null;
                try
                {
                    _prefetchGate.Wait();
                    try
                    {
                        if (Native.IsWindow(hwnd)) bmp = WindowInfo.CaptureBitmap(hwnd, 960, 640);
                    }
                    finally { _prefetchGate.Release(); }
                }
                catch { bmp = null; }

                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        _prefetching.Remove(hwnd);
                        if (bmp == null) return;
                        // 面板已隐藏（一次选择已结束）时，这批后台抓的图已无用途，直接丢弃不缓存。
                        if (!IsHandleCreated || !Visible || !Native.IsWindow(hwnd) || _captures.ContainsKey(hwnd))
                        {
                            bmp.Dispose();
                            return;
                        }
                        _captures[hwnd] = bmp;
                        for (int k = 0; k < _items.Count; k++)
                        {
                            if (_items[k].Hwnd == hwnd) { InvalidateCard(k); break; }
                        }
                    }));
                }
                catch { if (bmp != null) bmp.Dispose(); }
            });
        }

        public void SelectIndex(int idx)
        {
            int old = _sel;
            _sel = idx;
            if (EnsureVisible(idx))
            {
                RefreshScrollFrame();
            }
            else
            {
                // 仅选中变化：只失效新旧两张卡片，局部重绘即可。
                InvalidateCard(old);
                InvalidateCard(idx);
            }
        }

        public void HidePanel()
        {
            if (Visible) Hide();
            ReleaseCaptures();
        }

        /// <summary>
        /// 面板隐藏、一次选择结束后立刻释放静态快照缓存：普通窗口本就靠 DWM 实时画面，
        /// 只有最小化 / 其他虚拟桌面窗口会用到快照，用完即还，不长期驻留内存。
        /// </summary>
        public void ReleaseCaptures()
        {
            if (_captures.Count == 0) return;
            foreach (var b in _captures.Values) if (b != null) b.Dispose();
            _captures.Clear();
        }

        // ==================== 布局 ====================

        // 返回 true 表示影响卡片网格排列的关键结构发生了变化（需要重建缩略图）。
        private bool ComputeLayout(Rectangle work, int n)
        {
            int oldCols = _cols;
            bool oldScrollable = _maxScroll > 0;
            int oldPW = _panelW, oldPH = _panelH;

            n = Math.Max(1, n);
            _padX = S(BasePad);
            _padY = S(BasePad);
            _gap = S(BaseGap);

            _cardPad = S(BaseCardPad);
            _topBarH = S(BaseTopBarH);
            _thumbTopGap = S(BaseThumbTopGap);
            _thumbInfoGap = S(BaseInfoGap);
            _infoStripH = S(BaseInfoStripH);

            var preset = _cfg != null ? _cfg.CardSize : CardSizePreset.Normal;
            int baseCardW = CardBaseWidth(preset);

            // 固定卡片尺寸：不再随窗口数量缩小，多了就换行。
            // 缩略区固定按 16:9 取高，卡片高 = 上下内边距 + 顶部操作条 + 缩略区间距 + 缩略区 + 信息条，
            // 与窗口数量、是否“所有屏幕”都无关，保证任何情况下卡片都是同一尺寸。
            _cardW = S(baseCardW);
            int innerW = Math.Max(1, _cardW - _cardPad * 2);
            _thumbH = Math.Max(1, (int)Math.Round(innerW * 9.0 / 16.0));
            _cardH = _cardPad * 2 + _topBarH + _thumbTopGap + _thumbH + _thumbInfoGap + _infoStripH;
            _rowStep = _cardH + _gap;

            // 面板上限
            int maxW = Math.Min(S(BasePanelMaxW), (int)Math.Round(work.Width * 0.94));
            maxW = Math.Max(maxW, S(400));
            int maxH = Math.Max(S(220), (int)Math.Round(work.Height * 0.82));

            // 可用内容宽（先按无滚动条估算，列数定下来后若超出高度再为滚动条让位）
            int availW = Math.Max(S(200), maxW - _padX * 2);
            int availH = Math.Max(S(120), maxH - _padY * 2);

            // 列数取“能排下的列数”与“实际卡片数”的较小值：窗口少时面板随之收窄，
            // 不再出现“只放 1~2 张卡片却撑满一屏、右侧空一大片”的情况。
            int maxCols = Math.Max(1, (availW + _gap) / (_cardW + _gap));
            _cols = Math.Min(maxCols, n);
            _rows = (n + _cols - 1) / _cols;
            _contentH = _rows * _cardH + (_rows - 1) * _gap;

            int sbW = S(ScrollBarW);
            if (_contentH > availH)
            {
                // 需要滚动：右侧让出滚动条，重新算列数（同样受实际卡片数上限约束，
                // 否则卡片多时这一步会把列数又放大回去）。
                int availW2 = Math.Max(S(200), maxW - _padX * 2 - sbW - S(6));
                int maxCols2 = Math.Max(1, (availW2 + _gap) / (_cardW + _gap));
                int cols2 = Math.Min(maxCols2, n);
                if (cols2 != _cols)
                {
                    _cols = cols2;
                    _rows = (n + _cols - 1) / _cols;
                    _contentH = _rows * _cardH + (_rows - 1) * _gap;
                }
            }

            int gridW = _cols * _cardW + (_cols - 1) * _gap;
            _viewH = Math.Min(_contentH, availH);

            // 面板最小宽 300：紧凑档单张卡片约 268 宽，若仍按下限 360 会被撑出两侧空白。
            _panelW = Math.Min(maxW, Math.Max(S(300), gridW + _padX * 2 + (_contentH > availH ? sbW + S(6) : 0)));
            _panelH = Math.Min(maxH, Math.Max(S(180), _viewH + _padY * 2));
            _maxScroll = Math.Max(0, _contentH - _viewH);
            _scroll = 0;

            bool scrollable = _maxScroll > 0;
            return _cols != oldCols || scrollable != oldScrollable
                || _panelW != oldPW || _panelH != oldPH;
        }

        /// <summary>
        /// 布局结构变化时调用：释放全部 DWM 实时缩略图（下一帧按新卡片位置重新注册）。
        /// 静态快照与面板布局无关，保留复用，避免 Alt+V 之后滚动时无快照可用。
        /// 图标缓存同理保留。
        /// </summary>
        private void ResetThumbnailLayout()
        {
            ReleaseAllThumbnails();
        }

        private int ContentTop { get { return _padY; } }

        private Rectangle CardRect(int i)
        {
            if (_cardW <= 0 || _cardH <= 0) return Rectangle.Empty;
            int r = i / _cols, c = i % _cols;
            // 所有行共用“完整 _cols 列”的网格宽作为居中基准，最后一行不满列时保持左对齐，
            // 不再按“本行实际张数”单独居中——否则滚到底时最后一行与上面的行错开，
            // 视觉上正是“滚动到底部就乱了”。
            int rowW = _cols * _cardW + (_cols - 1) * _gap;
            int centerW = _maxScroll > 0 ? ClientSize.Width - S(ScrollBarW) : ClientSize.Width;
            int x0 = (centerW - rowW) / 2;
            if (x0 < _padX) x0 = _padX;
            int x = x0 + c * (_cardW + _gap);
            int y = ContentTop + r * (_cardH + _gap) - _scroll;
            return new Rectangle(x, y, _cardW, _cardH);
        }

        /// <summary>缩略区（窗口画面）矩形：顶部让出操作条，底部让出信息条。</summary>
        private Rectangle CardThumbRect(int i)
        {
            var card = CardRect(i);
            int x = card.X + _cardPad;
            int y = card.Y + _cardPad + _topBarH + _thumbTopGap;
            return new Rectangle(x, y,
                Math.Max(1, card.Width - _cardPad * 2),
                Math.Max(1, _thumbH));
        }

        /// <summary>底部信息条矩形（图标 + 标题 + 副标题 + 最小化胶囊）。</summary>
        private Rectangle CardInfoRect(int i)
        {
            var card = CardRect(i);
            return new Rectangle(card.X + _cardPad, card.Bottom - _cardPad - _infoStripH,
                Math.Max(1, card.Width - _cardPad * 2), Math.Max(1, _infoStripH));
        }

        private int HitTest(Point p)
        {
            for (int i = 0; i < _items.Count; i++)
                if (CardRect(i).Contains(p)) return i;
            return -1;
        }

        /// <summary>卡片右上角关闭按钮的矩形。</summary>
        private Rectangle CloseButtonRect(int i)
        {
            var card = CardRect(i);
            int d = S(BaseCloseSize);
            int top = card.Y + _cardPad + Math.Max(0, (_topBarH - d) / 2);
            return new Rectangle(card.Right - _cardPad - d, top, d, d);
        }

        /// <summary>命中测试关闭按钮：返回卡片索引，未命中返回 -1。</summary>
        private int HitTestClose(Point p)
        {
            for (int i = 0; i < _items.Count; i++)
                if (CloseButtonRect(i).Contains(p)) return i;
            return -1;
        }

        private bool EnsureVisible(int idx)
        {
            if (_maxScroll <= 0 || _cardW <= 0 || _rowStep <= 0) return false;
            int r = idx / _cols;
            int old = _scroll;
            int top = r * _rowStep;
            int bottom = top + _cardH;
            if (top < _scroll)
                _scroll = Math.Max(0, top);
            else if (bottom > _scroll + _viewH)
                _scroll = bottom - _viewH;
            // 自由滚动，不做“行吸附取整”：否则当 maxScroll 不是 rowStep 整数倍时
            // 会被取整回退，最后一行的下半截永远滚不出来（表现为“最下边滚动不了”）。
            if (_scroll < 0) _scroll = 0;
            if (_scroll > _maxScroll) _scroll = _maxScroll;
            return _scroll != old;
        }

        private void ApplyRoundRegion()
        {
            try
            {
                using (var path = RoundedRect(new Rectangle(0, 0, Width, Height), S(RadiusPanel)))
                {
                    var old = Region;
                    Region = new System.Drawing.Region(path);
                    if (old != null) old.Dispose();
                }
            }
            catch { }
        }

        private static GraphicsPath RoundedRect(Rectangle r, int radius)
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

        // ==================== 缩略图池（沿用 v2） ====================

        private void PruneCaches()
        {
            var alive = new HashSet<IntPtr>();
            for (int i = 0; i < _items.Count; i++) alive.Add(_items[i].Hwnd);

            var dead = new List<IntPtr>();
            foreach (var kv in _thumbs) if (!alive.Contains(kv.Key)) dead.Add(kv.Key);
            foreach (var k in dead) { try { Native.DwmUnregisterThumbnail(_thumbs[k]); } catch { } _thumbs.Remove(k); }

            var deadCap = new List<IntPtr>();
            foreach (var k in _captures.Keys) if (!alive.Contains(k)) deadCap.Add(k);
            foreach (var k in deadCap) { var b = _captures[k]; _captures.Remove(k); if (b != null) b.Dispose(); }

            var deadIcon = new List<IntPtr>();
            foreach (var k in _icons.Keys) if (!alive.Contains(k)) deadIcon.Add(k);
            foreach (var k in deadIcon) { var b = _icons[k]; _icons.Remove(k); if (b != null) b.Dispose(); }
        }

        private void UpdateThumbnails()
        {
            Rectangle view = new Rectangle(0, ContentTop, ClientSize.Width, _viewH);
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                Rectangle cell = CardThumbRect(i);
                Rectangle tr = FitTarget(it, cell);
                // 只有“完整落在内容视口内”的卡片才显示 DWM 实时缩略图。DWM 缩略图是独立
                // 合成层，不受 GDI 裁剪约束；卡片若只露出一部分，其缩略图会画到视口外的
                // 边距上并永久残留（滚动时“漂浮”）。故部分越界宁可不显示，由 GDI 侧兜底。
                bool inView = view.Contains(cell);
                if (!inView && cell.Height > view.Height) inView = cell.IntersectsWith(view);

                // 普通 / 最小化 / 其他虚拟桌面(cloaked) 窗口统一走 DWM 实时缩略图。DWM 对这三类
                // 窗口都保留合成表面：最小化窗口给的是还原态缓存画面、跨桌面窗口仍是完整表面
                // （微软文档明确 cloaked 窗口“still composed by DWM”，原生 Alt+Tab、任务栏悬停
                // 都走这条路）。早年看到的“纯黑/空白框”其实是 UWP 幽灵窗口，被错套到真实窗口上。
                // 仅当下方 DwmRegisterThumbnail 失败，才退回 PrintWindow 静态快照 / 图标占位。

                IntPtr thumb;
                if (!_thumbs.TryGetValue(it.Hwnd, out thumb))
                {
                    int hr = Native.DwmRegisterThumbnail(Handle, it.Hwnd, out thumb);
                    if (hr == 0 && thumb != IntPtr.Zero)
                    {
                        _thumbs[it.Hwnd] = thumb;
                        Bitmap old;
                        if (_captures.TryGetValue(it.Hwnd, out old)) { _captures.Remove(it.Hwnd); if (old != null) old.Dispose(); }
                    }
                    else
                    {
                        thumb = IntPtr.Zero;
                        QueuePrefetch(it.Hwnd);
                    }
                }

                if (thumb != IntPtr.Zero)
                {
                    var props = new Native.DWM_THUMBNAIL_PROPERTIES();
                    props.dwFlags = Native.DWM_TNP_RECTDESTINATION | Native.DWM_TNP_VISIBLE | Native.DWM_TNP_OPACITY;
                    props.rcDestination = Native.ToRECT(tr);
                    props.opacity = 255;
                    props.fVisible = inView;   // 滚出视口的实时缩略图必须隐藏，否则停留在旧位置形成黑块
                    Native.DwmUpdateThumbnailProperties(thumb, ref props);
                }
            }
        }

        private void ReleaseAllThumbnails()
        {
            foreach (var kv in _thumbs) { try { Native.DwmUnregisterThumbnail(kv.Value); } catch { } }
            _thumbs.Clear();
        }

        // 该窗口当前是否持有有效的 DWM 实时缩略图（普通 / 最小化 / 跨桌面窗口都可能为 true）。
        private bool HasLiveThumb(IntPtr hwnd)
        {
            IntPtr t;
            return _thumbs.TryGetValue(hwnd, out t) && t != IntPtr.Zero;
        }

        private static Rectangle FitTarget(WindowInfo it, Rectangle cell)
        {
            double sw = it.Rect.Width, sh = it.Rect.Height;
            if (sw <= 0 || sh <= 0) return cell;
            double scale = Math.Min(cell.Width / sw, cell.Height / sh);
            int w = Math.Max(1, (int)(sw * scale));
            int h = Math.Max(1, (int)(sh * scale));
            return new Rectangle(cell.X + (cell.Width - w) / 2, cell.Y + (cell.Height - h) / 2, w, h);
        }

        // ==================== 绘制 ====================

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // 内容视口：整块面板里唯一允许承载卡片像素的区域。
            var view = new Rectangle(0, ContentTop, ClientSize.Width, Math.Max(1, _viewH));

            // 面板底：自上而下的极淡竖向渐变（设计稿的 linear-gradient），双缓冲整块绘制，滚动/切换都不闪。
            var panelRect = new Rectangle(0, 0, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height));
            using (var b = new LinearGradientBrush(panelRect, _pal.PanelBack, _pal.PanelBack2, LinearGradientMode.Vertical))
                g.FillRectangle(b, ClientRectangle);

            // 卡片绘制裁剪到内容视口，卡片不会画到面板上下边距上。
            var clipState = g.Save();
            g.SetClip(view, CombineMode.Intersect);
            for (int i = 0; i < _items.Count; i++)
                DrawCard(g, i);
            g.Restore(clipState);

            DrawScrollBar(g);

            using (var pen = new Pen(_pal.PanelBorder))
            using (var path = RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), S(RadiusPanel)))
                g.DrawPath(pen, path);
        }

        private void DrawScrollBar(Graphics g)
        {
            if (_maxScroll <= 0) return;
            int trackW = S(ScrollBarW);
            int trackX = ClientSize.Width - _padX + S(7);
            if (trackX + trackW > ClientSize.Width - S(3)) trackX = ClientSize.Width - S(3) - trackW;
            var track = new Rectangle(trackX, _padY, trackW, _viewH);

            using (var path = RoundedRect(track, Math.Max(1, trackW / 2)))
            using (var b = new SolidBrush(_pal.ScrollTrack))
                g.FillPath(b, path);

            int total = Math.Max(1, _contentH);
            int thumbH = Math.Max(S(24), _viewH * _viewH / total);
            int thumbY = _padY + (_viewH - thumbH) * _scroll / Math.Max(1, _maxScroll);

            var thumb = new Rectangle(trackX, thumbY, trackW, thumbH);
            using (var path = RoundedRect(thumb, Math.Max(1, trackW / 2)))
            using (var b = new SolidBrush(_pal.ScrollThumb))
                g.FillPath(b, path);
        }

        private void DrawCard(Graphics g, int i)
        {
            var it = _items[i];
            var card = CardRect(i);
            if (card.Bottom < ContentTop - 10 || card.Top > ClientSize.Height) return;

            bool sel = (i == _sel);

            // 卡片的一切绘制都严格限制在 card 矩形内，越界像素不产生，避免残影。
            using (var path = RoundedRect(card, S(RadiusCard)))
            {
                using (var b = new SolidBrush(sel ? _pal.SelCardBack : _pal.CardBack))
                    g.FillPath(b, path);
            }

            if (sel)
                DrawSelection(g, card);
            else
                DrawCardOutline(g, card, _pal.CardBorder, Math.Max(1f, 1f * _scale));

            var cell = CardThumbRect(i);

            // 缩略区底：圆角矩形 + 极淡描边，让窗口画面像“嵌在卡片里的一块屏”。
            using (var path = RoundedRect(cell, S(RadiusThumb)))
            {
                using (var b = new SolidBrush(_pal.ThumbBack))
                    g.FillPath(b, path);
            }

            // 静态快照统一按“位图自身比例”等比缩放并居中，再裁剪到缩略区内：无论位图尺寸/
            // 比例如何，都完整落在缩略区、不越界、不被非等比拉伸（根治“只显示一部分/被放大”）。
            // 已有 DWM 实时缩略图时，缩略区由 DWM 合成层覆盖，绝不再画静态快照/文字/图标，
            // 否则两层内容叠在一起。只有 DWM 不可用（live=false）才走下面的兜底绘制。
            bool live = HasLiveThumb(it.Hwnd);
            bool drawn = false;
            Bitmap cap;
            if (!live && _captures.TryGetValue(it.Hwnd, out cap) && cap != null)
            {
                var clip = g.Save();
                g.SetClip(cell, CombineMode.Intersect);
                var oldInterp = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(cap, FitInside(cap.Size, cell));
                g.InterpolationMode = oldInterp;
                g.Restore(clip);
                drawn = true;
            }

            if (!live && !drawn && it.IsOtherDesktop)
            {
                TextRenderer.DrawText(g, "位于其他虚拟桌面", _subFont, cell, _pal.SubTextColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                drawn = true;
            }

            // 仅当该窗口连 DWM 实时缩略图都拿不到时，最小化窗口才用放大的应用图标占位，避免一块纯黑。
            if (!live && !drawn && it.IsMinimized)
                DrawIconPlaceholder(g, it, cell);

            using (var pen = new Pen(_pal.ThumbBorder))
            using (var path = RoundedRect(new Rectangle(cell.X, cell.Y, cell.Width - 1, cell.Height - 1), S(RadiusThumb)))
                g.DrawPath(pen, path);

            // 序号角标 1..9
            if (_cfg == null || _cfg.ShowNumberBadges)
                DrawBadge(g, card, i, sel);

            // 卡片右上角关闭按钮（画在顶部操作条内，不会被 DWM 缩略图覆盖）
            DrawCloseButton(g, card, sel);

            // 底部信息条：图标 + 标题 (+ 应用名副标题) (+ 已最小化胶囊)
            DrawInfoStrip(g, it, card, sel);
        }

        /// <summary>底部信息条：应用图标 + 标题 +（可选）应用名副标题 +（可选）「已最小化」胶囊。</summary>
        private void DrawInfoStrip(Graphics g, WindowInfo it, Rectangle card, bool sel)
        {
            var strip = CardInfoRect(0);
            strip = new Rectangle(card.X + _cardPad, card.Bottom - _cardPad - _infoStripH,
                Math.Max(1, card.Width - _cardPad * 2), Math.Max(1, _infoStripH));

            int textX = strip.X + S(2);

            var icon = GetIcon(it.Hwnd);
            if (icon != null)
            {
                int isz = S(IconSize);
                int iconTop = strip.Y + (strip.Height - isz) / 2;
                g.DrawImage(icon, new Rectangle(textX, iconTop, isz, isz));
                textX += isz + S(8);
            }

            // 「已最小化」胶囊先量宽，正文区域据此让位，避免标题压到胶囊上。
            int tagW = 0;
            int tagH = S(18);
            if (it.IsMinimized)
            {
                var tagSz = TextRenderer.MeasureText(g, "已最小化", _subFont, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPrefix);
                tagW = tagSz.Width + S(7) * 2;
            }

            int textRight = strip.Right - S(2) - (tagW > 0 ? tagW + S(6) : 0);
            int titleW = Math.Max(S(20), textRight - textX);

            bool sub = _cfg != null && _cfg.ShowAppSubtitle;
            if (sub)
            {
                int titleH = S(17);
                int subH = S(14);
                int blockH = titleH + subH + S(1);
                int top = strip.Y + Math.Max(0, (strip.Height - blockH) / 2);

                var titleRect = new Rectangle(textX, top, titleW, titleH);
                TextRenderer.DrawText(g, it.Title, sel ? _titleFontBold : _titleFont, titleRect,
                    _pal.TextColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

                string app = string.IsNullOrEmpty(it.AppName) ? "" : it.AppName;
                var subRect = new Rectangle(textX, top + titleH + S(1), titleW, subH);
                TextRenderer.DrawText(g, app, _subFont, subRect, _pal.SubTextColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
            else
            {
                var titleRect = new Rectangle(textX, strip.Y, titleW, strip.Height);
                TextRenderer.DrawText(g, it.Title, sel ? _titleFontBold : _titleFont, titleRect,
                    _pal.TextColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
                    | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }

            if (it.IsMinimized && tagW > 0)
            {
                var tagRect = new Rectangle(strip.Right - S(2) - tagW, strip.Y + (strip.Height - tagH) / 2, tagW, tagH);
                using (var path = RoundedRect(tagRect, tagH / 2))
                using (var b = new SolidBrush(_pal.MinimizedTagBack))
                    g.FillPath(b, path);
                TextRenderer.DrawText(g, "已最小化", _subFont, tagRect, _pal.MinimizedTagText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        /// <summary>
        /// 最小化窗口无可用画面时的占位：居中放大的应用图标，看起来像一张卡而不是一块黑。
        /// </summary>
        private void DrawIconPlaceholder(Graphics g, WindowInfo it, Rectangle cell)
        {
            var icon = GetIcon(it.Hwnd);
            if (icon == null) return;
            int side = Math.Min(S(96), (int)(Math.Min(cell.Width, cell.Height) * 0.40));
            if (side < S(24)) side = S(24);
            int x = cell.X + (cell.Width - side) / 2;
            int y = cell.Y + (cell.Height - side) / 2;
            var oldInterp = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(icon, new Rectangle(x, y, side, side));
            g.InterpolationMode = oldInterp;
        }

        /// <summary>序号角标：圆角方块，半透明底；选中时转为强调色实底。</summary>
        private void DrawBadge(Graphics g, Rectangle card, int i, bool sel)
        {
            int n = _items.Count;
            // 只有一张卡片时「按 1 直选」没有意义，不画角标，只留关闭按钮。
            if (n <= 1 || i >= 9) return;
            string num = (i + 1).ToString();
            int d = S(BaseBadgeSize);
            int top = card.Y + _cardPad + Math.Max(0, (_topBarH - d) / 2);
            var box = new Rectangle(card.X + _cardPad, top, d, d);
            using (var path = RoundedRect(box, S(6)))
            using (var b = new SolidBrush(sel ? _pal.SelBadgeBack : _pal.BadgeBack))
                g.FillPath(b, path);
            TextRenderer.DrawText(g, num, _badgeFont, box,
                sel ? _pal.SelBadgeText : _pal.BadgeText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        /// <summary>
        /// 卡片右上角的关闭按钮：圆角底 + ×。选中卡片上底色为红、其余为半透明前景色，
        /// 深/浅两种主题下都能看清。
        /// </summary>
        private void DrawCloseButton(Graphics g, Rectangle card, bool sel)
        {
            var box = CloseButtonRect(0);
            box = new Rectangle(card.Right - _cardPad - S(BaseCloseSize),
                card.Y + _cardPad + Math.Max(0, (_topBarH - S(BaseCloseSize)) / 2),
                S(BaseCloseSize), S(BaseCloseSize));

            using (var path = RoundedRect(box, S(6)))
            using (var b = new SolidBrush(sel ? _pal.SelCloseBack : _pal.CloseBack))
                g.FillPath(b, path);

            Color penColor = sel ? _pal.SelCloseGlyph : _pal.CloseGlyph;
            float pw = Math.Max(1.5f, 1.5f * _scale);
            using (var pen = new Pen(penColor, pw))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                int cx = box.X + box.Width / 2;
                int cy = box.Y + box.Height / 2;
                int m = Math.Max(3, (int)(box.Width * 0.22));
                g.DrawLine(pen, cx - m, cy - m, cx + m, cy + m);
                g.DrawLine(pen, cx + m, cy - m, cx - m, cy + m);
            }
        }

        /// <summary>普通卡片描边：向内收边绘制，线宽完整落在卡片矩形内，不越界留残影。</summary>
        private void DrawCardOutline(Graphics g, Rectangle card, Color color, float width)
        {
            int inset = (int)Math.Ceiling(width / 2f) + 1;
            var r = Rectangle.Inflate(card, -inset, -inset);
            if (r.Width <= 0 || r.Height <= 0) r = card;
            int rad = Math.Max(1, S(RadiusCard) - inset);
            using (var path = RoundedRect(r, rad))
            using (var pen = new Pen(color, width))
                g.DrawPath(pen, path);
        }

        /// <summary>
        /// 选中态：贴边内发光 + 2px 亮色内描边，卡片底另由 DrawCard 换成蓝色调。
        /// 不再使用顶部高亮条——整圈描边已足够醒目，且观感更干净。
        /// 全部绘制都在 card 矩形内部完成，局部重绘时能被整块擦掉，不会残留描边。
        /// </summary>
        private void DrawSelection(Graphics g, Rectangle card)
        {
            // 1) 贴边内发光：由外向内数道渐隐描边，营造“发光”观感但不越界
            int glowMax = Math.Max(3, S(9));
            for (int k = glowMax; k >= 1; k--)
            {
                var r = Rectangle.Inflate(card, -k, -k);
                if (r.Width <= 2 || r.Height <= 2) break;
                double t = 1.0 - (double)k / (glowMax + 1);
                int a = (int)(175.0 * t * t);
                if (a <= 0) continue;
                var c = _pal.Glow;
                using (var path = RoundedRect(r, Math.Max(1, S(RadiusCard) - k)))
                using (var pen = new Pen(Color.FromArgb(a, c.R, c.G, c.B), Math.Max(1f, 1.5f * _scale)))
                    g.DrawPath(pen, path);
            }

            // 2) 亮色内描边（2px）
            DrawCardOutline(g, card, _pal.SelBorder, Math.Max(2f, 2f * _scale));
        }

        private static Rectangle FitInside(Size src, Rectangle dest)
        {
            if (src.Width <= 0 || src.Height <= 0) return dest;
            double scale = Math.Min((double)dest.Width / src.Width, (double)dest.Height / src.Height);
            int w = Math.Max(1, (int)(src.Width * scale));
            int h = Math.Max(1, (int)(src.Height * scale));
            return new Rectangle(dest.X + (dest.Width - w) / 2, dest.Y + (dest.Height - h) / 2, w, h);
        }

        private Bitmap GetIcon(IntPtr hwnd)
        {
            Bitmap cached;
            if (_icons.TryGetValue(hwnd, out cached)) return cached;
            Bitmap bmp = null;
            try
            {
                using (var ico = Native.GetWindowIcon(hwnd))
                {
                    if (ico != null) bmp = ico.ToBitmap();
                }
            }
            catch { bmp = null; }
            _icons[hwnd] = bmp;
            return bmp;
        }

        // ==================== 鼠标（沿用 v2） ====================

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_items.Count == 0) return;
            if (!_hoverArmed)
            {
                Point now = Cursor.Position;
                if (Math.Abs(now.X - _anchorMouse.X) < S(HoverArmDIP)
                    && Math.Abs(now.Y - _anchorMouse.Y) < S(HoverArmDIP))
                    return;
                _hoverArmed = true;
            }
            int i = HitTest(e.Location);
            if (i >= 0 && i != _sel)
            {
                int old = _sel;
                _sel = i;
                InvalidateCard(old);
                InvalidateCard(i);
                // 只做局部失效，交给消息泵合并重绘，避免同步重绘造成“切换时闪一下”。
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_maxScroll <= 0 || _rowStep <= 0) return;
            int old = _scroll;
            // 自由滚动：直接按行步进并夹到 [0, maxScroll]，保证能滚到最后一行。
            _scroll -= Math.Sign(e.Delta) * _rowStep;
            if (_scroll < 0) _scroll = 0;
            if (_scroll > _maxScroll) _scroll = _maxScroll;
            if (_scroll != old)
            {
                RefreshScrollFrame();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left || _items.Count == 0) return;

            // 先判关闭按钮：点它只关该窗口，既不触发切换、也不改变选中。
            int ci = HitTestClose(e.Location);
            if (ci >= 0)
            {
                if (CloseRequested != null) CloseRequested(_items[ci].Hwnd);
                return;
            }

            int i = HitTest(e.Location);
            if (i < 0) return;
            if (RowActivated != null) RowActivated(_items[i].Hwnd);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ReleaseAllThumbnails();
                foreach (var b in _captures.Values) if (b != null) b.Dispose();
                _captures.Clear();
                foreach (var b in _icons.Values) if (b != null) b.Dispose();
                _icons.Clear();
                _titleFont.Dispose();
                _titleFontBold.Dispose();
                _subFont.Dispose();
                _badgeFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
