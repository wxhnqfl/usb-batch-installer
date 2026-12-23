using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace BatchInstaller
{
    // ============================================================
    //  Theme.cs —— 统一视觉主题
    //  · 配色常量（主色蓝 #2C6EBB，卡片/页面/状态色）
    //  · Button() 扁平按钮工厂（auto/accent/danger/ghost，含悬停/按下态）
    //  · Grid()   表格统一样式（表头底色、行高、隔行色）
    //  · Tabs()   自绘圆角标签页（选中项主色填充）
    //  · AppIcon  运行时绘制应用图标（无需外部资源文件）
    //  · ToolTip  全控件 ToolTip 助手（悬停说明）
    //  · LogRich  日志着色 RichTextBox（成功绿/失败红/信息白）
    // ============================================================

    // ---------------- ToolTip 助手 ----------------
    internal static class Tip
    {
        private static ToolTip _tip;
        public static ToolTip Instance
        {
            get
            {
                if (_tip == null) _tip = new ToolTip();
                return _tip;
            }
        }
        public static void Add(Control c, string text)
        {
            if (c == null || string.IsNullOrEmpty(text)) return;
            try { Instance.SetToolTip(c, text); } catch { }
        }
    }
    internal static class Theme
    {
        // ---- 配色 ----
        public static readonly Color Accent = Color.FromArgb(0x2C, 0x6E, 0xBB);
        public static readonly Color AccentDark = Color.FromArgb(0x1E, 0x4E, 0x8C);
        public static readonly Color AccentLight = Color.FromArgb(0xE8, 0xF1, 0xFB);
        public static readonly Color Page = Color.FromArgb(0xF3, 0xF6, 0xFA);
        public static readonly Color Card = Color.White;
        public static readonly Color Line = Color.FromArgb(0xDF, 0xE7, 0xEF);
        public static readonly Color Ok = Color.FromArgb(0x1F, 0x8B, 0x4C);
        public static readonly Color Warn = Color.FromArgb(0xC2, 0x7A, 0x1E);
        public static readonly Color Danger = Color.FromArgb(0xC0, 0x39, 0x2B);
        public static readonly Color TextDark = Color.FromArgb(0x2A, 0x2F, 0x36);
        public static readonly Color TextGray = Color.FromArgb(0x69, 0x72, 0x7E);
        public static readonly Color HeadBack = Color.FromArgb(0xEA, 0xF1, 0xF8);
        public static readonly Color LogBack = Color.FromArgb(0x1E, 0x1E, 0x1E);

        // ---- 字体 ----
        public static readonly Font FontUi = new Font("Microsoft YaHei UI", 9F);
        public static readonly Font FontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        public static readonly Font FontTitle = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold);
        public static readonly Font FontMono = new Font("Consolas", 9F);

        private static Icon _appIcon;
        public static Icon AppIcon
        {
            get
            {
                if (_appIcon == null) _appIcon = MakeIcon();
                return _appIcon;
            }
        }

        // 生成应用图标（渐变底 + 白色卡片 + “装”字），无需外部资源
        public static Icon MakeIcon()
        {
            Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new Rectangle(0, 0, 32, 32);
                using (LinearGradientBrush br = new LinearGradientBrush(r, Accent, AccentDark, 60F))
                    g.FillRectangle(br, r);
                g.FillRectangle(Brushes.White, 5, 7, 22, 17);
                using (Font f = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("装", f, new SolidBrush(Accent), new RectangleF(5, 7, 22, 17), sf);
                }
            }
            IntPtr h = bmp.GetHicon();
            return Icon.FromHandle(h);
        }

        // ---- 按钮工厂 ----
        // kind: auto=默认白底 / accent=主操作蓝 / danger=危险红 / ghost=幽灵描边
        // tip: 悬停提示（可选）
        public static Button Button(string text, int w, string kind, string tip)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(w, 32);
            b.FlatStyle = FlatStyle.Flat;
            b.Font = FontUi;
            b.Cursor = Cursors.Hand;
            b.Margin = new Padding(4, 3, 4, 3);
            Color baseC = Color.White, hoverC = AccentLight, pressC = AccentLight, textC = TextDark, borderC = Line;
            if (kind == "accent")
            {
                baseC = Accent; hoverC = AccentDark; pressC = AccentDark; textC = Color.White; borderC = Accent;
            }
            else if (kind == "danger")
            {
                baseC = Danger; hoverC = Color.FromArgb(0xA9, 0x30, 0x25); pressC = Color.FromArgb(0x96, 0x2A, 0x20);
                textC = Color.White; borderC = Danger;
            }
            else if (kind == "ghost")
            {
                baseC = Color.White; hoverC = AccentLight; pressC = AccentLight; textC = Accent; borderC = Line;
            }
            b.BackColor = baseC;
            b.ForeColor = textC;
            b.FlatAppearance.BorderColor = borderC;
            b.FlatAppearance.MouseOverBackColor = hoverC;
            b.FlatAppearance.MouseDownBackColor = pressC;
            if (!string.IsNullOrEmpty(tip)) Tip.Add(b, tip);
            return b;
        }

        // 重载：无 tooltip
        public static Button Button(string text, int w, string kind)
        {
            return Button(text, w, kind, null);
        }

        // ---- 表格样式 ----
        public static void Grid(DataGridView g)
        {
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersDefaultCellStyle.BackColor = HeadBack;
            g.ColumnHeadersDefaultCellStyle.ForeColor = TextDark;
            g.ColumnHeadersDefaultCellStyle.Font = FontBold;
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = HeadBack;
            g.ColumnHeadersDefaultCellStyle.SelectionForeColor = TextDark;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            g.RowHeadersVisible = false;
            try { g.RowTemplate.Height = 24; } catch { }
            g.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            g.DefaultCellStyle.SelectionBackColor = AccentLight;
            g.DefaultCellStyle.SelectionForeColor = TextDark;
            g.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(0xF6, 0xF9, 0xFC) };
            g.BorderStyle = BorderStyle.None;
            g.BackgroundColor = Color.White;
            g.Font = FontUi;
        }

        // ---- 自绘标签页（圆角、选中主色）----
        public static void Tabs(TabControl tabs)
        {
            tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            tabs.SizeMode = TabSizeMode.Fixed;
            tabs.ItemSize = new Size(96, 34);
            tabs.Padding = new Point(10, 6);
            tabs.BackColor = Page;
            tabs.DrawItem += delegate(object s, DrawItemEventArgs e)
            {
                TabPage page = tabs.TabPages[e.Index];
                Graphics g = e.Graphics;
                Rectangle r = e.Bounds;
                r.Width -= 2;
                r.X += 1;
                bool sel = tabs.SelectedIndex == e.Index;
                Color fill = sel ? Accent : Color.FromArgb(0xE6, 0xEC, 0xF3);
                Color text = sel ? Color.White : TextDark;
                using (SolidBrush br = new SolidBrush(fill))
                using (GraphicsPath path = RoundedRect(r, 7))
                {
                    g.FillPath(br, path);
                }
                TextRenderer.DrawText(g, page.Text, sel ? FontBold : FontUi, r, text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            };
        }

        private static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // ---- 常用控件工厂 ----
        public static Label Title(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = FontTitle;
            l.ForeColor = TextDark;
            l.AutoSize = true;
            return l;
        }

        public static Label Caption(string text, int w)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = false;
            l.Size = new Size(w, 20);
            l.ForeColor = TextGray;
            l.Font = FontUi;
            return l;
        }

        // 卡片面板（白底 + 细边框）
        public static Panel CardPanel(int w, int h)
        {
            Panel p = new Panel();
            p.Size = new Size(w, h);
            p.BackColor = Card;
            p.BorderStyle = BorderStyle.FixedSingle;
            return p;
        }

        // 卡片 + 标题（便捷组合）
        public static Panel CardWithTitle(string title, int w, int h, out Label titleLabel)
        {
            Panel p = CardPanel(w, h);
            titleLabel = new Label();
            titleLabel.Text = title;
            titleLabel.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            titleLabel.AutoSize = true;
            titleLabel.Location = new Point(14, 8);
            titleLabel.ForeColor = TextDark;
            p.Controls.Add(titleLabel);
            return p;
        }

        // 区段标题（带下划线装饰）
        public static Label SectionHeader(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            l.ForeColor = Accent;
            l.AutoSize = true;
            return l;
        }

        // 状态徽章（圆角彩色标签）
        public static Label StatusBadge(string text, Color bgColor)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = FontBold;
            l.ForeColor = bgColor;
            l.AutoSize = false;
            l.Size = new Size(60, 20);
            l.TextAlign = ContentAlignment.MiddleCenter;
            l.BorderStyle = BorderStyle.FixedSingle;
            return l;
        }

        // 进度条主题
        public static ProgressBar ProgressBar()
        {
            ProgressBar p = new ProgressBar();
            p.BackColor = Color.FromArgb(0xE8, 0xEC, 0xF3);
            return p;
        }

        // ComboBox 主题
        public static ComboBox ComboBox(int w)
        {
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.Size = new Size(w, 24);
            c.Font = FontUi;
            return c;
        }

        // TextBox 主题
        public static TextBox TextBox(int w)
        {
            TextBox t = new TextBox();
            t.Size = new Size(w, 24);
            t.Font = FontUi;
            return t;
        }

        public static RichTextBox LogBox()
        {
            RichTextBox t = new RichTextBox();
            t.Dock = DockStyle.Fill;
            t.ReadOnly = true;
            t.BackColor = LogBack;
            t.ForeColor = Color.FromArgb(0xD5, 0xDD, 0xE5);
            t.Font = FontMono;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.WordWrap = true;
            t.ScrollBars = RichTextBoxScrollBars.Vertical;
            return t;
        }

        // 日志着色：按内容自动着色（成功绿/失败红/信息白/警告橙）
        public static void LogAppend(RichTextBox rtb, string msg)
        {
            if (rtb == null || rtb.IsDisposed) return;
            Color c = Color.FromArgb(0xD5, 0xDD, 0xE5);
            string lower = msg.ToLowerInvariant();
            if (msg.Contains("失败") || msg.Contains("错误") || msg.Contains("异常") || msg.Contains("出错") ||
                lower.Contains("error") || lower.Contains("fail") || lower.Contains("exception"))
                c = Danger;
            else if (msg.Contains("成功") || msg.Contains("完成") || msg.Contains("已安装") ||
                     msg.Contains("已卸载") || msg.Contains("已清理") || msg.Contains("创建成功"))
                c = Ok;
            else if (msg.Contains("警告") || msg.Contains("超时") || msg.Contains("跳过") || msg.Contains("需手动"))
                c = Warn;

            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + Environment.NewLine;
            rtb.SelectionStart = rtb.TextLength;
            rtb.SelectionLength = 0;
            rtb.SelectionColor = c;
            rtb.AppendText(line);
            rtb.SelectionColor = Color.FromArgb(0xD5, 0xDD, 0xE5);
            rtb.SelectionStart = rtb.TextLength;
            rtb.ScrollToCaret();
        }
    }
}
