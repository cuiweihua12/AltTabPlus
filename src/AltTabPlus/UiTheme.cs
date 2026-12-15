using System;
using System.Drawing;

namespace AltTabPlus
{
    /// <summary>
    /// 全局配色板：切换面板、设置页、托盘菜单三处共用同一套色值，保证同一程序里观感一致。
    /// 深 / 浅两套，色值取自《新界面设计稿》（96 DPI 基准）。
    /// 半透明色一律用 alpha 通道表达，绘制时由 GDI+ 与原底色合成。
    /// </summary>
    internal sealed class Palette
    {
        /// <summary>是否深色主题（设置页 / 托盘菜单据此决定图标与阴影处理）。</summary>
        public bool IsDark;

        // ---- 面板 ----
        public Color PanelBack;        // 面板底（渐变上端）
        public Color PanelBack2;       // 面板底（渐变下端）
        public Color PanelBorder;

        // ---- 卡片 ----
        public Color CardBack;
        public Color CardBorder;
        public Color SelCardBack;
        public Color SelBorder;
        public Color Glow;

        // ---- 文字 ----
        public Color TextColor;        // 标题
        public Color SubTextColor;     // 应用名副标题
        public Color HintText;         // 提示 / 说明文字

        // ---- 序号角标 ----
        public Color BadgeBack;
        public Color BadgeText;
        public Color SelBadgeBack;
        public Color SelBadgeText;

        // ---- 缩略区 ----
        public Color ThumbBack;
        public Color ThumbBorder;

        // ---- 关闭按钮 ----
        public Color CloseBack;
        public Color CloseGlyph;
        public Color SelCloseBack;
        public Color SelCloseGlyph;

        // ---- 滚动条 ----
        public Color ScrollTrack;
        public Color ScrollThumb;

        // ---- 「已最小化」胶囊 ----
        public Color MinimizedTagBack;
        public Color MinimizedTagText;

        // ---- 强调色与通用控件（设置页 / 托盘菜单共用）----
        public Color Accent;           // 强调色（主按钮、开关打开态）
        public Color AccentText;       // 强调色上的文字
        public Color Danger;           // 危险项（退出）
        public Color CtrlBack;         // 下拉、快捷键框底
        public Color CtrlBorder;
        public Color CtrlText;
        public Color GroupBack;        // 设置页分组卡片底
        public Color GroupBorder;
        public Color GroupTitle;       // 分组标题（小号大写感）
        public Color RowSeparator;     // 行分隔线
        public Color SwitchOffBack;    // 开关关闭态底
        public Color SwitchKnobOff;    // 开关关闭态滑块
        public Color SwitchOnBack;     // 开关打开态底

        // ---- 托盘菜单 ----
        public Color MenuBack;
        public Color MenuBorder;
        public Color MenuText;
        public Color MenuHover;
        public Color MenuSeparator;

        /// <summary>深色配色。</summary>
        public static Palette Dark()
        {
            var p = new Palette();
            p.IsDark = true;

            p.PanelBack = Color.FromArgb(255, 32, 33, 38);      // #202126
            p.PanelBack2 = Color.FromArgb(255, 23, 24, 28);     // #17181C
            p.PanelBorder = Color.FromArgb(23, 255, 255, 255);  // rgba(255,255,255,.09)

            p.CardBack = Color.FromArgb(255, 38, 39, 44);       // #26272C
            p.CardBorder = Color.FromArgb(18, 255, 255, 255);   // rgba(255,255,255,.07)
            p.SelCardBack = Color.FromArgb(255, 23, 50, 63);    // #17323F
            p.SelBorder = Color.FromArgb(255, 76, 194, 255);    // #4CC2FF
            p.Glow = Color.FromArgb(255, 76, 194, 255);

            p.TextColor = Color.FromArgb(255, 242, 243, 245);   // #F2F3F5
            p.SubTextColor = Color.FromArgb(255, 154, 156, 163);// #9A9CA3
            p.HintText = Color.FromArgb(255, 134, 137, 147);    // #868993

            p.BadgeBack = Color.FromArgb(26, 255, 255, 255);    // rgba(255,255,255,.10)
            p.BadgeText = Color.FromArgb(255, 232, 233, 235);   // #E8E9EB
            p.SelBadgeBack = Color.FromArgb(255, 76, 194, 255); // #4CC2FF
            p.SelBadgeText = Color.FromArgb(255, 6, 40, 61);    // #06283D

            p.ThumbBack = Color.FromArgb(255, 14, 15, 18);      // #0E0F12
            p.ThumbBorder = Color.FromArgb(13, 255, 255, 255);  // rgba(255,255,255,.05)

            p.CloseBack = Color.FromArgb(20, 255, 255, 255);    // rgba(255,255,255,.08)
            p.CloseGlyph = Color.FromArgb(255, 216, 218, 222);  // #D8DADE
            p.SelCloseBack = Color.FromArgb(235, 230, 76, 76);  // rgba(230,76,76,.92)
            p.SelCloseGlyph = Color.FromArgb(255, 255, 255, 255);

            p.ScrollTrack = Color.FromArgb(15, 255, 255, 255);  // rgba(255,255,255,.06)
            p.ScrollThumb = Color.FromArgb(61, 255, 255, 255);  // rgba(255,255,255,.24)

            p.MinimizedTagBack = Color.FromArgb(20, 255, 255, 255);// rgba(255,255,255,.08)
            p.MinimizedTagText = Color.FromArgb(255, 199, 201, 207);// #C7C9CF

            p.Accent = Color.FromArgb(255, 46, 125, 209);       // #2E7DD1
            p.AccentText = Color.FromArgb(255, 255, 255, 255);
            p.Danger = Color.FromArgb(255, 255, 154, 154);      // #FF9A9A
            p.CtrlBack = Color.FromArgb(18, 255, 255, 255);     // rgba(255,255,255,.07)
            p.CtrlBorder = Color.FromArgb(23, 255, 255, 255);   // rgba(255,255,255,.09)
            p.CtrlText = Color.FromArgb(255, 215, 217, 222);    // #D7D9DE
            p.GroupBack = Color.FromArgb(9, 255, 255, 255);     // rgba(255,255,255,.035)
            p.GroupBorder = Color.FromArgb(14, 255, 255, 255);  // rgba(255,255,255,.055)
            p.GroupTitle = Color.FromArgb(255, 127, 151, 184);  // #7F97B8
            p.RowSeparator = Color.FromArgb(13, 255, 255, 255); // rgba(255,255,255,.05)
            p.SwitchOffBack = Color.FromArgb(33, 255, 255, 255); // rgba(255,255,255,.13)
            p.SwitchKnobOff = Color.FromArgb(255, 159, 162, 169); // #9FA2A9
            p.SwitchOnBack = Color.FromArgb(255, 46, 125, 209);  // #2E7DD1

            p.MenuBack = Color.FromArgb(255, 38, 39, 44);       // #26272C
            p.MenuBorder = Color.FromArgb(28, 255, 255, 255);   // rgba(255,255,255,.11)
            p.MenuText = Color.FromArgb(255, 230, 232, 236);    // #E6E8EC
            p.MenuHover = Color.FromArgb(23, 255, 255, 255);    // rgba(255,255,255,.09)
            p.MenuSeparator = Color.FromArgb(23, 255, 255, 255); // rgba(255,255,255,.09)
            return p;
        }

        /// <summary>浅色配色。</summary>
        public static Palette Light()
        {
            var p = new Palette();
            p.IsDark = false;

            p.PanelBack = Color.FromArgb(255, 255, 255, 255);   // #FFFFFF
            p.PanelBack2 = Color.FromArgb(255, 245, 246, 249);  // #F5F6F9
            p.PanelBorder = Color.FromArgb(26, 0, 0, 0);        // rgba(0,0,0,.10)

            p.CardBack = Color.FromArgb(255, 255, 255, 255);    // #FFFFFF
            p.CardBorder = Color.FromArgb(18, 0, 0, 0);         // rgba(0,0,0,.07)
            p.SelCardBack = Color.FromArgb(255, 230, 242, 254); // #E6F2FE
            p.SelBorder = Color.FromArgb(255, 10, 102, 194);    // #0A66C2
            p.Glow = Color.FromArgb(255, 10, 102, 194);

            p.TextColor = Color.FromArgb(255, 27, 29, 33);      // #1B1D21
            p.SubTextColor = Color.FromArgb(255, 107, 110, 118);// #6B6E76
            p.HintText = Color.FromArgb(255, 122, 126, 134);

            p.BadgeBack = Color.FromArgb(15, 0, 0, 0);          // rgba(0,0,0,.06)
            p.BadgeText = Color.FromArgb(255, 58, 61, 66);      // #3A3D42
            p.SelBadgeBack = Color.FromArgb(255, 10, 102, 194); // #0A66C2
            p.SelBadgeText = Color.FromArgb(255, 255, 255, 255);

            p.ThumbBack = Color.FromArgb(255, 235, 238, 242);   // #EBEEF2
            p.ThumbBorder = Color.FromArgb(15, 0, 0, 0);        // rgba(0,0,0,.06)

            p.CloseBack = Color.FromArgb(13, 0, 0, 0);          // rgba(0,0,0,.05)
            p.CloseGlyph = Color.FromArgb(255, 74, 78, 86);     // #4A4E56
            p.SelCloseBack = Color.FromArgb(235, 216, 62, 62);
            p.SelCloseGlyph = Color.FromArgb(255, 255, 255, 255);

            p.ScrollTrack = Color.FromArgb(15, 0, 0, 0);        // rgba(0,0,0,.06)
            p.ScrollThumb = Color.FromArgb(71, 0, 0, 0);        // rgba(0,0,0,.28)

            p.MinimizedTagBack = Color.FromArgb(13, 0, 0, 0);
            p.MinimizedTagText = Color.FromArgb(255, 91, 95, 103); // #5B5F67

            p.Accent = Color.FromArgb(255, 10, 102, 194);       // #0A66C2
            p.AccentText = Color.FromArgb(255, 255, 255, 255);
            p.Danger = Color.FromArgb(255, 196, 43, 28);        // #C42B1C
            p.CtrlBack = Color.FromArgb(255, 255, 255, 255);
            p.CtrlBorder = Color.FromArgb(31, 0, 0, 0);         // rgba(0,0,0,.12)
            p.CtrlText = Color.FromArgb(255, 58, 61, 66);
            p.GroupBack = Color.FromArgb(8, 0, 0, 0);           // rgba(0,0,0,.03)
            p.GroupBorder = Color.FromArgb(15, 0, 0, 0);        // rgba(0,0,0,.06)
            p.GroupTitle = Color.FromArgb(255, 74, 107, 150);   // #4A6B96
            p.RowSeparator = Color.FromArgb(15, 0, 0, 0);       // rgba(0,0,0,.06)
            p.SwitchOffBack = Color.FromArgb(41, 0, 0, 0);      // rgba(0,0,0,.16)
            p.SwitchKnobOff = Color.FromArgb(255, 255, 255, 255);
            p.SwitchOnBack = Color.FromArgb(255, 10, 102, 194);

            p.MenuBack = Color.FromArgb(255, 249, 250, 252);
            p.MenuBorder = Color.FromArgb(26, 0, 0, 0);
            p.MenuText = Color.FromArgb(255, 27, 29, 33);
            p.MenuHover = Color.FromArgb(15, 0, 0, 0);
            p.MenuSeparator = Color.FromArgb(20, 0, 0, 0);
            return p;
        }
    }
}
