using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Management;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BatchInstaller
{
    // 软件包类型
    internal enum PackageKind
    {
        Installer,  // 安装程序（exe/msi）
        Portable,   // 绿色单文件可执行程序
        Archive     // 压缩包（解压后使用）
    }

    // 扫描到的一个软件项
    internal class PackageItem
    {
        public bool Checked;
        public string Name = "";
        public string Category = "";
        public PackageKind Kind;
        public string FilePath = "";
        public long Size;
        public string Status = "待处理";
        public string InstallerType = ""; // NSIS / Inno / MSI / 7zSFX ...
        public override string ToString() { return Name; }
    }

    internal static class App
    {
        public const string Version = "v6.9";
        public const string AppName = "软件一键批量安装器";
        public const string Author = "一起去郊游";
        public const string QQ = "597406015";

        // 程序自身所在目录（U盘根目录）
        public static string BaseDir
        {
            get
            {
                try
                {
                    string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                    if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;
                    return dir.TrimEnd('\\');
                }
                catch { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'); }
            }
        }

        // 内置工具目录
        public static string ToolsDir
        {
            get { return Path.Combine(BaseDir, "Tools"); }
        }

        // 默认安装根目录：优先 D:\Program Files (x86)，无 D 盘回退系统盘
        public static string DefaultInstallRoot()
        {
            string preferred = "Program Files (x86)";
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                if (!d.IsReady) continue;
                if (d.DriveType == DriveType.Fixed && d.Name.StartsWith("D:", StringComparison.OrdinalIgnoreCase))
                {
                    string p = Path.Combine(d.Name, preferred);
                    EnsureDir(p);
                    return p;
                }
            }
            // 回退：系统盘（Windows 目录所在盘）而非 ProgramFiles（32 位进程会被重定向）
            string root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            string cp = Path.Combine(root, preferred);
            EnsureDir(cp);
            return cp;
        }

        public static void EnsureDir(string path)
        {
            try { if (!Directory.Exists(path)) Directory.CreateDirectory(path); }
            catch { }
        }

        // 全局日志（写文件）
        private static readonly object _logLock = new object();
        private static string _logFile;
        public static string LogFile
        {
            get
            {
                if (string.IsNullOrEmpty(_logFile))
                {
                    try
                    {
                        string logDir = Path.Combine(Path.GetTempPath(), "BatchInstaller");
                        EnsureDir(logDir);
                        _logFile = Path.Combine(logDir, "install_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log");
                    }
                    catch { _logFile = ""; }
                }
                return _logFile;
            }
        }

        public static void LogLine(string text)
        {
            try
            {
                lock (_logLock)
                {
                    string lf = LogFile;
                    if (!string.IsNullOrEmpty(lf))
                        File.AppendAllText(lf, DateTime.Now.ToString("HH:mm:ss") + " " + text + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }

        // 启动时清理 7 天前的旧日志，避免临时目录无限堆积
        public static void CleanOldLogs()
        {
            try
            {
                string logDir = Path.Combine(Path.GetTempPath(), "BatchInstaller");
                if (!Directory.Exists(logDir)) return;
                foreach (string f in Directory.GetFiles(logDir, "install_*.log"))
                {
                    try { if (File.GetCreationTime(f) < DateTime.Now.AddDays(-7)) File.Delete(f); } catch { }
                }
            }
            catch { }
        }
    }

    internal static class Program
    {
        public static bool NoElev;
        public static bool MasRequested;
        public static bool IsAdmin()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal p = new WindowsPrincipal(id);
                    return p.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        public static bool IsLuaOff()
        {
            // 检测 UAC 是否被完全关闭（EnableLUA=0）：此状态下 runas 提权会失败
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("EnableLUA");
                        if (v != null) return (Convert.ToInt32(v) == 0);
                    }
                }
            }
            catch { }
            return false;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            NoElev = args != null && Array.IndexOf(args, "-noelev") >= 0;
            MasRequested = args != null && Array.IndexOf(args, "-mas") >= 0;
            bool forceElev = args == null || Array.IndexOf(args, "-noelev") < 0;

            if (!IsAdmin() && forceElev)
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = Assembly.GetExecutingAssembly().Location;
                    string a = "-noelev";
                    if (MasRequested) a += " -mas";
                    psi.Arguments = a;
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    return;
                }
                catch
                {
                    // 用户拒绝提权 / UAC 关闭时提权被拒，以普通权限继续（部分功能不可用）
                }
            }

            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                try
                {
                    string crashFile = Path.Combine(Path.GetTempPath(), "BatchInstaller", "crash_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt");
                    App.EnsureDir(Path.GetDirectoryName(crashFile));
                    File.WriteAllText(crashFile, "时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n" +
                        "类型: UI线程异常\n" + e.Exception.ToString());
                }
                catch { }
                App.LogLine("UI异常: " + e.Exception);
                MessageBox.Show("发生错误：" + e.Exception.Message + "\n\n详细信息已写入日志文件。",
                    App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception;
                try
                {
                    string crashFile = Path.Combine(Path.GetTempPath(), "BatchInstaller", "crash_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt");
                    App.EnsureDir(Path.GetDirectoryName(crashFile));
                    File.WriteAllText(crashFile, "时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\n" +
                        "类型: 未处理异常\n" + (ex != null ? ex.ToString() : "未知异常"));
                }
                catch { }
                if (ex != null) App.LogLine("未处理异常: " + ex);
            };

            App.CleanOldLogs();
            Application.Run(new MainForm());
        }
    }

    partial class MainForm : Form
    {
        private TabControl tabs;
        private string installRoot;

        // 软件安装页
        private DataGridView grid;
        private readonly List<PackageItem> packages = new List<PackageItem>();
        private Label lblInstallDir;
        private Button btnChangeDir, btnScan, btnAll, btnNone, btnCatAll, btnCatNone, btnInstall;
        private ComboBox cmbCat, cmbKind;
        private CheckBox chkSilent, chkSkip, chkRestorePoint, chkRestartExplorer, chkHideInstalled, chkOpenDir, chkRestartPC;
        private ProgressBar prog;
        private Label lblProg;
        private RichTextBox txtLog;
        private volatile bool stopInstall;

        // 软件安装页增强：搜索 / 排序 / 清单导入导出 / 清空日志 / 失败重试
        private TextBox txtSearch;
        private Button btnExport, btnImport, btnClearLog, btnRetry, btnExportLog;
        private int sortCol = -1;
        private bool sortAsc = true;
        private readonly List<PackageItem> viewPackages = new List<PackageItem>();

        // 主窗体状态栏
        private StatusStrip statusStrip;
        private ToolStripStatusLabel statusLabel;

        // 软件下载页
        private ComboBox dlOfficeVer, dlOfficeBit, dlOfficeSuite;
        private TextBox dlOfficePid, dlWinKey;
        private Label dlActResult, dlStatus;
        private List<OfficeEdition> officeEditions;

        private class OfficeEdition
        {
            public string Label;
            public string ProductId;
            public string Channel;
            public OfficeEdition(string label, string pid, string channel)
            { Label = label; ProductId = pid; Channel = channel; }
        }

        private class GamePlatform
        {
            public string Name;
            public string Url;
            public string SaveAs;
            public bool OpenPage;
            public GamePlatform(string name, string url, string saveAs, bool openPage)
            { Name = name; Url = url; SaveAs = saveAs; OpenPage = openPage; }
        }

        // 颜色常量
        private static readonly Color ColorOk = Color.FromArgb(0x1F, 0x8B, 0x4C);
        private static readonly Color ColorSkip = Color.Gray;
        private static readonly Color ColorFail = Color.Firebrick;
        private static readonly Color ColorAccent = Theme.Accent;
        // 其余状态色统一取自 Theme（ColorOk/ColorSkip/ColorFail 保留局部语义）

        public MainForm()
        {
            // 恢复上次使用的安装目录（有效才采用），否则用默认规则
            string savedRoot = Prefs.Get("InstallRoot", "");
            installRoot = (!string.IsNullOrEmpty(savedRoot) && Directory.Exists(savedRoot))
                ? savedRoot : App.DefaultInstallRoot();
            Text = App.AppName + " " + App.Version + " — U盘装机工具箱";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(960, 700);
            Size = new Size(1080, 880);
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Theme.Page;
            Icon = Theme.AppIcon;

            // 恢复上次的窗口位置与大小（越界/过小则忽略）
            try
            {
                string b = Prefs.Get("WindowBounds", "");
                if (b.Length > 0)
                {
                    string[] parts = b.Split(',');
                    if (parts.Length == 4)
                    {
                        int x = int.Parse(parts[0]), y = int.Parse(parts[1]);
                        int w = int.Parse(parts[2]), h = int.Parse(parts[3]);
                        Rectangle v = SystemInformation.VirtualScreen;
                        if (w >= MinimumSize.Width && h >= MinimumSize.Height &&
                            x + w <= v.Right && y + h <= v.Bottom && x < v.Right && y < v.Bottom)
                            this.Bounds = new Rectangle(x, y, w, h);
                    }
                }
            }
            catch { }

            tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.Padding = new Point(14, 6);
            Theme.Tabs(tabs);
            Controls.Add(tabs);

            BuildInstallTab();
            BuildOptimizeTab();
            BuildCleanTab();
            BuildAppxTab();
            BuildSysInfoTab();
            BuildDriverTab();
            BuildRepairTab();
            BuildDownloadTab();
            BuildToolsTab();
            BuildAboutTab();

            // 为所有标签页中的按钮批量添加 ToolTip（悬停说明）
            foreach (TabPage tp in tabs.TabPages)
            {
                ApplyToolTips(tp);
            }

            KeyPreview = true;
            KeyDown += new KeyEventHandler(MainForm_KeyDown);

            Load += new EventHandler(MainForm_Load);
            Shown += new EventHandler(MainForm_Shown);
            FormClosing += new FormClosingEventHandler(MainForm_FormClosing);

            // 底部状态栏：左侧实时状态，右侧版本 + 打开日志目录
            statusStrip = new StatusStrip();
            statusLabel = new ToolStripStatusLabel();
            statusLabel.Text = "就绪";
            statusStrip.Items.Add(statusLabel);
            statusStrip.Items.Add(new ToolStripStatusLabel(""));
            ToolStripStatusLabel ver = new ToolStripStatusLabel(App.AppName + " " + App.Version + " · U盘装机工具箱");
            ver.Alignment = ToolStripItemAlignment.Right;
            ver.ForeColor = Color.FromArgb(0x8A, 0x93, 0x9E);
            statusStrip.Items.Add(ver);
            ToolStripButton btnOpenLog = new ToolStripButton("打开日志目录");
            btnOpenLog.Click += new EventHandler(delegate
            {
                try
                {
                    string dir = Path.GetDirectoryName(App.LogFile);
                    if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Path.GetTempPath(), "BatchInstaller");
                    App.EnsureDir(dir);
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\"");
                }
                catch (Exception ex) { Log("打开日志目录失败: " + ex.Message); }
            });
            statusStrip.Items.Add(btnOpenLog);
            Controls.Add(statusStrip);
        }

        private void SetGlobalStatus(string text)
        {
            try
            {
                if (statusLabel != null) statusLabel.Text = text;
            }
            catch { }
        }

        // 快捷键：F5 重新扫描、Ctrl+A 全选、Ctrl+I 导入清单、Ctrl+E 导出清单
        private void MainForm_KeyDown(object sender, KeyEventArgs e)
        {
            try
            {
                if (e.KeyCode == Keys.F5) { BeginScan(); e.Handled = true; }
                else if (e.KeyCode == Keys.A && e.Control) { SetCheckAll(true); e.Handled = true; }
                else if (e.KeyCode == Keys.I && e.Control) { ImportList_Click(null, null); e.Handled = true; }
                else if (e.KeyCode == Keys.E && e.Control) { ExportList_Click(null, null); e.Handled = true; }
            }
            catch { }
        }

        // 递归为控件树中所有按钮添加 ToolTip（按按钮文本匹配提示）
        private static readonly Dictionary<string, string> BtnTips = new Dictionary<string, string> {
            {"重新扫描","重新扫描当前文件夹下的安装包"},
            {"全选","勾选所有软件"},
            {"全不选","取消所有勾选"},
            {"选中该类","勾选当前分类下的所有软件"},
            {"不选该类","取消当前分类下的所有勾选"},
            {"开始安装","开始安装勾选的软件"},
            {"导出清单","导出当前勾选状态为 CSV 文件"},
            {"导入清单","从 CSV 文件导入勾选状态"},
            {"清空日志","清空下方日志面板"},
            {"重试失败项","重试所有安装失败的软件"},
            {"更改目录","修改软件安装根目录"},
            {"应用勾选","应用勾选的优化项（勾选=开启）"},
            {"还原勾选","还原勾选的优化项（取消勾选=还原）"},
            {"刷新状态","重新读取系统当前优化状态"},
            {"勾选推荐项","勾选系统推荐的安全优化项"},
            {"开始清理","开始清理勾选的垃圾文件"},
            {"推荐项","勾选推荐的安全清理项"},
            {"重新加载","重新读取已安装的 Appx 应用列表"},
            {"勾选推荐卸载","勾选推荐卸载的预装应用"},
            {"卸载勾选项","卸载勾选的 Appx 应用"},
            {"扫描第三方驱动","扫描系统中已安装的第三方驱动"},
            {"备份全部驱动","备份所有驱动到指定目录"},
            {"设备管理器","打开 Windows 设备管理器"},
            {"开源驱动 SDI","启动 Snappy Driver Installer（离线驱动安装）"},
            {"启动 Dism++","启动 Dism++（驱动/更新/系统清理）"},
            {"ODT 下载并安装","通过微软 ODT 下载并安装 Office"},
            {"直接在线安装","下载并运行 Office 在线安装引导器"},
            {"下载离线 IMG","下载 Office 离线安装镜像（约 2-4GB）"},
            {"查询 Windows","查询 Windows 激活状态"},
            {"查询 Office","查询 Office 激活状态"},
            {"安装并激活","使用输入的密钥安装并激活 Windows"},
            {"MAS 项目页","在浏览器打开 MAS 官网"},
            {"MAS 一键激活","以管理员身份运行 MAS 激活脚本"},
            {"一键安装/修复 VC++","安装 VC++ 2015-2022 运行库（x86+x64）"},
            {"一键安装/修复 DirectX","安装 DirectX 9.0c 及最新组件"},
            {"在线安装 .NET 4.8","打开 .NET Framework 4.8 官方下载页"},
        };

        private void ApplyToolTips(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is Button)
                {
                    string txt = c.Text ?? "";
                    if (BtnTips.ContainsKey(txt)) Tip.Add(c, BtnTips[txt]);
                }
                if (c.HasChildren) ApplyToolTips(c);
            }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            try
            {
                if (WindowState == FormWindowState.Normal)
                    Prefs.Set("WindowBounds", this.Left + "," + this.Top + "," + this.Width + "," + this.Height);
                Prefs.Set("InstallRoot", installRoot ?? "");
            }
            catch { }
        }

        private void MainForm_Shown(object sender, EventArgs e)
        {
            // 提权重启后自动继续执行 -mas 请求
            try
            {
                if (Program.MasRequested && Program.IsAdmin())
                {
                    Program.MasRequested = false;
                    RunMasActivationCore();
                }
            }
            catch (Exception ex) { Log("Shown 自动执行异常: " + ex.Message); }
            // 窗口句柄已创建，启动后台读取（系统优化状态 / Appx 列表）
            try { RefreshOptStatesAsync(); } catch (Exception ex) { Log("Shown 读取优化状态失败: " + ex.Message); }
            try { LoadAppxAsync(); } catch (Exception ex) { Log("Shown 读取Appx失败: " + ex.Message); }
        }

        private void MainForm_Load(object sender, EventArgs e)
        {
            // 装机工具页首次排版（此时窗口句柄已创建、控件宽度已确定）
            try { RelayoutTools(); }
            catch { }
            // 启动后自动扫描当前文件夹
            try { BeginScan(); }
            catch (Exception ex) { Log("启动扫描失败: " + ex.Message); }
        }

        // ============ 软件安装页 ============
        private void BuildInstallTab()
        {
            TabPage tab = new TabPage("软件安装");
            tab.UseVisualStyleBackColor = true;
            tab.BackColor = Theme.Page;

            // 顶部：安装目录
            Panel dirPanel = new Panel();
            dirPanel.Dock = DockStyle.Top;
            dirPanel.Height = 40;
            dirPanel.Padding = new Padding(10, 8, 10, 4);

            Label lbl = new Label();
            lbl.Text = "安装目录：";
            lbl.AutoSize = true;
            lbl.Location = new Point(10, 12);
            dirPanel.Controls.Add(lbl);

            lblInstallDir = new Label();
            lblInstallDir.Text = installRoot;
            lblInstallDir.AutoSize = false;
            lblInstallDir.Location = new Point(78, 12);
            lblInstallDir.Size = new Size(640, 20);
            lblInstallDir.ForeColor = ColorAccent;
            lblInstallDir.AutoEllipsis = true;
            lblInstallDir.Cursor = Cursors.Hand;
            lblInstallDir.TextAlign = ContentAlignment.MiddleLeft;
            lblInstallDir.Click += new EventHandler(delegate
            {
                try { Process.Start("explorer.exe", "\"" + installRoot + "\""); }
                catch (Exception ex) { Log("打开安装目录失败: " + ex.Message); }
            });
            dirPanel.Controls.Add(lblInstallDir);

            btnChangeDir = Theme.Button("更改目录", 80, "ghost");
            btnChangeDir.Location = new Point(730, 6);
            btnChangeDir.Click += new EventHandler(btnChangeDir_Click);
            dirPanel.Controls.Add(btnChangeDir);
            Button btnOpenDir = Theme.Button("打开", 60, "ghost");
            btnOpenDir.Location = new Point(818, 6);
            btnOpenDir.Click += new EventHandler(delegate
            {
                try { Process.Start("explorer.exe", "\"" + installRoot + "\""); }
                catch (Exception ex) { Log("打开安装目录失败: " + ex.Message); }
            });
            dirPanel.Controls.Add(btnOpenDir);

            // 按钮工具条
            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            // 窄窗口/高 DPI 下自动换行并增高，避免按钮被裁切
            bar.Padding = new Padding(8, 6, 8, 6);
            bar.FlowDirection = FlowDirection.LeftToRight;
            bar.WrapContents = true;
            bar.AutoSize = true;
            bar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            bar.MinimumSize = new Size(0, 46);
            bar.BorderStyle = BorderStyle.None;

            btnScan = MkBtn("重新扫描", 90);
            btnScan.Click += new EventHandler(delegate { BeginScan(); });
            btnAll = MkBtn("全选", 60);
            btnAll.Click += new EventHandler(delegate { SetCheckAll(true); });
            btnNone = MkBtn("全不选", 70);
            btnNone.Click += new EventHandler(delegate { SetCheckAll(false); });
            Label lblCat = new Label();
            lblCat.Text = "分类:";
            lblCat.AutoSize = true;
            lblCat.Margin = new Padding(8, 8, 2, 0);
            cmbCat = new ComboBox();
            cmbCat.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbCat.Width = 130;
            cmbCat.Margin = new Padding(0, 4, 4, 0);
            cmbCat.DropDown += new EventHandler(delegate { });
            Label lblKind = new Label();
            lblKind.Text = "类型:";
            lblKind.AutoSize = true;
            lblKind.Margin = new Padding(6, 8, 2, 0);
            cmbKind = new ComboBox();
            cmbKind.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbKind.Width = 90;
            cmbKind.Margin = new Padding(0, 4, 4, 0);
            cmbKind.Items.Add("全部");
            cmbKind.Items.Add("安装包");
            cmbKind.Items.Add("绿色软件");
            cmbKind.Items.Add("压缩包");
            cmbKind.SelectedIndex = 0;
            cmbKind.SelectedIndexChanged += new EventHandler(delegate { RefreshGrid(); });
            btnCatAll = MkBtn("选中该类", 80);
            btnCatAll.Click += new EventHandler(delegate { SetCheckCategory(true); });
            btnCatNone = MkBtn("不选该类", 80);
            btnCatNone.Click += new EventHandler(delegate { SetCheckCategory(false); });

            // 搜索 + 清单导入导出 + 清空日志（v6.7 新增）
            Label lblSearch = new Label();
            lblSearch.Text = "搜索:";
            lblSearch.AutoSize = true;
            lblSearch.Margin = new Padding(12, 8, 2, 0);
            txtSearch = new TextBox();
            txtSearch.Width = 130;
            txtSearch.Margin = new Padding(0, 4, 4, 0);
            txtSearch.TextChanged += new EventHandler(delegate { RefreshGrid(); });
            btnExport = Theme.Button("导出清单", 72, "ghost");
            btnExport.Click += new EventHandler(ExportList_Click);
            btnImport = Theme.Button("导入清单", 72, "ghost");
            btnImport.Click += new EventHandler(ImportList_Click);
            btnClearLog = Theme.Button("清空日志", 72, "ghost");
            btnClearLog.Click += new EventHandler(delegate { txtLog.Clear(); });
            btnExportLog = Theme.Button("导出日志", 72, "ghost");
            btnExportLog.Click += new EventHandler(ExportLog_Click);
            // 失败项重试（安装结束后自动可用）
            btnRetry = Theme.Button("重试失败项", 90, "ghost");
            btnRetry.Click += new EventHandler(RetryFailed_Click);

            chkSilent = new CheckBox();
            chkSilent.Text = "静默安装";
            chkSilent.Checked = true;
            chkSilent.AutoSize = true;
            chkSilent.Margin = new Padding(12, 8, 0, 0);
            chkSkip = new CheckBox();
            chkSkip.Text = "已装跳过";
            chkSkip.Checked = true;
            chkSkip.AutoSize = true;
            chkSkip.Margin = new Padding(12, 8, 0, 0);
            chkRestorePoint = new CheckBox();
            chkRestorePoint.Text = "安装前自动建还原点";
            chkRestorePoint.Checked = true;
            chkRestorePoint.AutoSize = true;
            chkRestorePoint.Margin = new Padding(12, 8, 0, 0);
            chkRestartExplorer = new CheckBox();
            chkRestartExplorer.Text = "安装后重启资源管理器";
            chkRestartExplorer.Checked = true;
            chkRestartExplorer.AutoSize = true;
            chkRestartExplorer.Margin = new Padding(12, 8, 0, 0);
            chkHideInstalled = new CheckBox();
            chkHideInstalled.Text = "仅显示未安装";
            chkHideInstalled.Checked = false;
            chkHideInstalled.AutoSize = true;
            chkHideInstalled.Margin = new Padding(12, 8, 0, 0);
            chkHideInstalled.CheckedChanged += new EventHandler(delegate { RefreshGrid(); });
            chkOpenDir = new CheckBox();
            chkOpenDir.Text = "安装后打开安装目录";
            chkOpenDir.Checked = false;
            chkOpenDir.AutoSize = true;
            chkOpenDir.Margin = new Padding(12, 8, 0, 0);
            chkRestartPC = new CheckBox();
            chkRestartPC.Text = "安装后重启电脑";
            chkRestartPC.Checked = false;
            chkRestartPC.AutoSize = true;
            chkRestartPC.Margin = new Padding(12, 8, 0, 0);

            btnInstall = Theme.Button("开始安装选中项", 130, "accent");
            btnInstall.Click += new EventHandler(btnInstall_Click);
            Button btnInstallAll = Theme.Button("一键全选安装", 110, "accent");
            btnInstallAll.Click += new EventHandler(delegate
            {
                SetCheckAll(true);
                btnInstall_Click(btnInstallAll, EventArgs.Empty);
            });

            bar.Controls.Add(btnScan);
            bar.Controls.Add(btnAll);
            bar.Controls.Add(btnNone);
            bar.Controls.Add(lblCat);
            bar.Controls.Add(cmbCat);
            bar.Controls.Add(lblKind);
            bar.Controls.Add(cmbKind);
            bar.Controls.Add(btnCatAll);
            bar.Controls.Add(btnCatNone);
            bar.Controls.Add(lblSearch);
            bar.Controls.Add(txtSearch);
            bar.Controls.Add(btnExport);
            bar.Controls.Add(btnImport);
            bar.Controls.Add(btnClearLog);
            bar.Controls.Add(btnExportLog);
            bar.Controls.Add(btnRetry);
            bar.Controls.Add(chkSilent);
            bar.Controls.Add(chkSkip);
            bar.Controls.Add(chkRestorePoint);
            bar.Controls.Add(chkRestartExplorer);
            bar.Controls.Add(chkHideInstalled);
            bar.Controls.Add(chkOpenDir);
            bar.Controls.Add(chkRestartPC);
            bar.Controls.Add(btnInstallAll);
            bar.Controls.Add(btnInstall);

            // 列表
            grid = new DataGridView();
            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            Theme.Grid(grid);
            grid.CellContentClick += new DataGridViewCellEventHandler(grid_CellContentClick);
            grid.CellValueChanged += new DataGridViewCellEventHandler(grid_CellValueChanged);
            grid.CurrentCellDirtyStateChanged += new EventHandler(grid_CurrentCellDirtyStateChanged);
            grid.ColumnHeaderMouseClick += new DataGridViewCellMouseEventHandler(grid_ColumnHeaderMouseClick);
            grid.DataError += new DataGridViewDataErrorEventHandler(delegate(object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; e.Cancel = false; });

            // 右键菜单：定位文件 / 打开所在文件夹 / 从列表排除 / 全选本类
            ContextMenuStrip gridMenu = new ContextMenuStrip();
            ToolStripMenuItem miLocate = new ToolStripMenuItem("在资源管理器中定位");
            miLocate.Click += new EventHandler(delegate { LocateSelectedPackage(); });
            ToolStripMenuItem miOpenDir = new ToolStripMenuItem("打开所在文件夹");
            miOpenDir.Click += new EventHandler(OpenPackageFolder);
            ToolStripMenuItem miExclude = new ToolStripMenuItem("从列表排除");
            miExclude.Click += new EventHandler(ExcludePackage);
            gridMenu.Items.Add(miLocate);
            gridMenu.Items.Add(miOpenDir);
            gridMenu.Items.Add(miExclude);
            gridMenu.Items.Add(new ToolStripSeparator());
            gridMenu.Items.Add("全选本类", null, new EventHandler(delegate { SetCheckCategory(true); }));
            gridMenu.Items.Add("全不选本类", null, new EventHandler(delegate { SetCheckCategory(false); }));
            grid.ContextMenuStrip = gridMenu;

            DataGridViewCheckBoxColumn colChk = new DataGridViewCheckBoxColumn();
            colChk.Name = "colChk";
            colChk.HeaderText = "选";
            colChk.FillWeight = 5;
            colChk.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            colChk.Width = 42;
            grid.Columns.Add(colChk);

            DataGridViewTextBoxColumn colName = new DataGridViewTextBoxColumn();
            colName.Name = "colName";
            colName.HeaderText = "软件名称";
            colName.FillWeight = 32;
            colName.ReadOnly = true;
            grid.Columns.Add(colName);

            DataGridViewTextBoxColumn colKind = new DataGridViewTextBoxColumn();
            colKind.Name = "colKind";
            colKind.HeaderText = "类型";
            colKind.FillWeight = 12;
            colKind.ReadOnly = true;
            grid.Columns.Add(colKind);

            DataGridViewTextBoxColumn colCat = new DataGridViewTextBoxColumn();
            colCat.Name = "colCat";
            colCat.HeaderText = "分类";
            colCat.FillWeight = 16;
            colCat.ReadOnly = true;
            grid.Columns.Add(colCat);

            DataGridViewTextBoxColumn colSize = new DataGridViewTextBoxColumn();
            colSize.Name = "colSize";
            colSize.HeaderText = "大小";
            colSize.FillWeight = 10;
            colSize.ReadOnly = true;
            colSize.DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight };
            grid.Columns.Add(colSize);

            DataGridViewTextBoxColumn colStatus = new DataGridViewTextBoxColumn();
            colStatus.Name = "colStatus";
            colStatus.HeaderText = "状态";
            colStatus.FillWeight = 14;
            colStatus.ReadOnly = true;
            grid.Columns.Add(colStatus);

            DataGridViewTextBoxColumn colPath = new DataGridViewTextBoxColumn();
            colPath.Name = "colPath";
            colPath.HeaderText = "路径";
            colPath.FillWeight = 1;
            colPath.ReadOnly = true;
            colPath.Visible = false;
            grid.Columns.Add(colPath);

            // 底部：进度 + 日志
            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 170;

            lblProg = new Label();
            lblProg.Text = "就绪";
            lblProg.Dock = DockStyle.Top;
            lblProg.Height = 24;
            lblProg.Padding = new Padding(10, 4, 10, 0);
            bottom.Controls.Add(lblProg);

            prog = Theme.ProgressBar();
            prog.Dock = DockStyle.Top;
            prog.Height = 16;
            prog.Margin = new Padding(10, 0, 10, 0);
            bottom.Controls.Add(prog);

            txtLog = Theme.LogBox();
            txtLog.Dock = DockStyle.Fill;
            bottom.Controls.Add(txtLog);

            // 停靠顺序：先加 Fill，再按 Dock 顺序加 Top/Bottom
            tab.Controls.Add(grid);
            tab.Controls.Add(bottom);
            tab.Controls.Add(bar);
            tab.Controls.Add(dirPanel);

            // 重新摆放进度条与日志的层叠（bottom 内 Dock 顺序修正）
            bottom.Controls.SetChildIndex(txtLog, 0);
            bottom.Controls.SetChildIndex(prog, 1);
            bottom.Controls.SetChildIndex(lblProg, 2);
            // tab 级停靠顺序由 Controls.Add 顺序决定（后添加的 Top 控件贴最顶）：
            // dirPanel 最后添加 → 最顶；bar 其次；bottom 贴底；grid 填充中间。勿再 SetChildIndex。

            tabs.TabPages.Add(tab);
        }

        private static Button MkBtn(string text, int w)
        {
            Button b = new Button();
            return Theme.Button(text, w, "auto");
        }

        // ============ 更改安装目录 ============
        private void btnChangeDir_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "选择软件安装根目录";
                fbd.SelectedPath = installRoot;
                if (fbd.ShowDialog(this) == DialogResult.OK)
                {
                    installRoot = fbd.SelectedPath.TrimEnd('\\');
                    App.EnsureDir(installRoot);
                    Prefs.Set("InstallRoot", installRoot);
                    lblInstallDir.Text = installRoot;
                    Log("安装目录已更改为: " + installRoot);
                }
            }
        }

        // ============ 扫描 ============
        private void BeginScan()
        {
            btnScan.Enabled = false;
            btnInstall.Enabled = false;
            btnAll.Enabled = btnNone.Enabled = btnCatAll.Enabled = btnCatNone.Enabled = false;
            btnExport.Enabled = btnImport.Enabled = false;
            packages.Clear();
            grid.Rows.Clear();
            lblProg.Text = "正在扫描 " + App.BaseDir + " ...";
            SetGlobalStatus("正在扫描安装包...");
            string baseDir = App.BaseDir;
            Thread t = new Thread(delegate()
            {
                List<PackageItem> result = new List<PackageItem>();
                Exception scanErr = null;
                try { result = ScanPackages(baseDir); }
                catch (Exception ex) { scanErr = ex; }
                try { this.BeginInvoke((MethodInvoker)delegate { OnScanDone(result, scanErr); }); }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnScanDone(List<PackageItem> result, Exception scanErr)
        {
            packages.Clear();
            packages.AddRange(result);
            if (scanErr != null) Log("扫描出错: " + scanErr.Message);
            RefreshCategories();
            RefreshGrid();
            btnScan.Enabled = true;
            btnInstall.Enabled = true;
            btnAll.Enabled = btnNone.Enabled = btnCatAll.Enabled = btnCatNone.Enabled = true;
            btnExport.Enabled = btnImport.Enabled = true;
            btnRetry.Enabled = false;
            btnRetry.Text = "重试失败项";
            UpdateInstallButton();
            int inst = 0, por = 0, arc = 0;
            long totalSize = 0;
            foreach (PackageItem p in packages)
            {
                if (p.Kind == PackageKind.Installer) inst++;
                else if (p.Kind == PackageKind.Portable) por++;
                else arc++;
                totalSize += p.Size;
            }
            lblProg.Text = string.Format("扫描完成：共 {0} 项（安装包 {1} / 绿色软件 {2} / 压缩包 {3}），合计 {4}",
                packages.Count, inst, por, arc, Fmt.Size(totalSize));
            Log(string.Format("扫描到 {0} 项：安装包 {1}、绿色软件 {2}、压缩包 {3}，合计 {4}",
                packages.Count, inst, por, arc, Fmt.Size(totalSize)));
            SetGlobalStatus("扫描完成，共 " + packages.Count + " 项，合计 " + Fmt.Size(totalSize));
        }

        // 排除目录（不扫描）
        private static bool IsExcludedDir(string path)
        {
            string n = Path.GetFileName(path).TrimEnd('\\').ToLowerInvariant();
            if (n == "tools" || n == "src" || n == "_recover" || n == "_uitest" || n == "$recycle.bin" ||
                n == "system volume information" || n == "windows.old" || n == "msocache" ||
                n == "$windows.~bt" || n == "$windows.~ws")
                return true;
            if (n.StartsWith(".")) return true;
            return false;
        }

        // 辅助/非主程序 exe 黑名单（绿色软件、压缩包找主 exe 时排除）
        private static readonly string[] HelperExeKeywords = new string[] {
            "unins","uninstall","卸载","setup","install","crash","crashreport","crashpad",
            "vcredist","redist","dxsetup","directx","dotnet","helper","update","updater","upgrade",
            "service","repair","report","senddump","minidump","7z","7za","unrar","notification",
            "vshost","splash","config","setting","launcher_internal","elevat","reg","activate",
            "msiexec","winsat","检测","诊断","驱动安装","补丁","runtime_install","websetup"
        };

        // 明确的卸载程序（unins000 / uninstall / 卸载程序）——仅这类从安装列表中排除
        private static bool IsUninstallerExe(string path)
        {
            string n = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            if (n.StartsWith("unins")) return true;
            if (n.Contains("uninstall")) return true;
            if (n.Contains("卸载")) return true;
            return false;
        }

        private static bool IsHelperExe(string name)
        {
            string n = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
            // 以这些结尾或包含都视为辅助
            string[] exact = new string[] { "setup","install","unins000","uninstall","7z","7za","unrar" };
            foreach (string e in exact) { if (n == e) return true; }
            foreach (string k in HelperExeKeywords)
            {
                if (n.Contains(k)) return true;
            }
            return false;
        }

        // 安装型文件名特征
        private static readonly string[] InstallerNameKeywords = new string[] {
            "setup","set up","install","installation","安装","配置","vc_redist","vcredist","redist",
            "dxsetup","directx","dotnet","jre-","jdk-","runtime","websetup","_x64_en","netfx",
            "msi","inst","svcpack","full_","full.","安装版","完整版","正式版","_setup","-setup"
        };

        // 安装型文件名特征（仅按名称判断，不读文件）
        private static bool IsInstallerName(string path)
        {
            string name = Path.GetFileName(path).ToLowerInvariant();
            foreach (string k in InstallerNameKeywords)
            {
                if (name.Contains(k)) return true;
            }
            return false;
        }

        // 判断 exe 是否为安装程序（名称 + 二进制特征）
        private static bool IsInstallerExe(string path, out string installerType)
        {
            installerType = DetectInstallerType(path);
            if (!string.IsNullOrEmpty(installerType)) return true;
            if (IsInstallerName(path)) { installerType = "Guess"; return true; }
            return false;
        }

        // 检测安装器类型（读取文件头部二进制特征；1MB 足够覆盖全部特征串）
        private static string DetectInstallerType(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                long readLen = Math.Min(fi.Length, 1024 * 1024);
                if (readLen <= 0) return "";
                byte[] buf = new byte[readLen];
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    int read = 0;
                    while (read < readLen)
                    {
                        int r = fs.Read(buf, read, (int)readLen - read);
                        if (r <= 0) break;
                        read += r;
                    }
                }
                string ascii = Encoding.ASCII.GetString(buf, 0, (int)readLen);
                // 特征（按确定性从高到低）
                if (ascii.IndexOf("Inno Setup", StringComparison.OrdinalIgnoreCase) >= 0) return "Inno";
                if (ascii.IndexOf("Nullsoft Install", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ascii.IndexOf("NullsoftInst", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ascii.IndexOf("Nullsoft Install System", StringComparison.OrdinalIgnoreCase) >= 0) return "NSIS";
                if (ascii.IndexOf("InstallShield", StringComparison.OrdinalIgnoreCase) >= 0) return "InstallShield";
                if (ascii.IndexOf("7-Zip Self-extracting", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ascii.IndexOf("7z SFX", StringComparison.OrdinalIgnoreCase) >= 0) return "7zSFX";
                if (ascii.IndexOf("InstallAware", StringComparison.OrdinalIgnoreCase) >= 0) return "InstallAware";
                if (ascii.IndexOf("Advanced Installer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ascii.IndexOf("caphyon", StringComparison.OrdinalIgnoreCase) >= 0) return "AdvancedInstaller";
                if (ascii.IndexOf("WiX Toolset", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ascii.IndexOf("wixstdba", StringComparison.OrdinalIgnoreCase) >= 0) return "WiX";
                if (ascii.IndexOf("Windows Installer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ascii.IndexOf("MSI Installer", StringComparison.OrdinalIgnoreCase) >= 0) return "MSI";
                return "";
            }
            catch { return ""; }
        }

        private static readonly string[] ArchiveExts = new string[] { ".zip",".rar",".7z",".tar",".gz",".bz2",".xz",".iso" };
        private static bool IsArchive(string path)
        {
            string e = Path.GetExtension(path).ToLowerInvariant();
            return Array.IndexOf(ArchiveExts, e) >= 0;
        }

        private List<PackageItem> ScanPackages(string baseDir)
        {
            List<string> allFiles = new List<string>();
            // 受限递归扫描（避免巨量目录卡死；跳过符号链接/挂接点防止循环）
            ScanGuard guard = new ScanGuard();
            WalkFiles(baseDir, allFiles, 0, guard);
            if (guard.Stopped)
                Log("扫描文件数达到上限 " + ScanGuard.MaxFiles + "，已提前结束（目录结构异常或文件过多）");

            List<string> msiFiles = new List<string>();
            List<string> exeFiles = new List<string>();
            List<string> arcFiles = new List<string>();
            HashSet<string> installerDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // 单次遍历缓存 exe 的安装器类型检测结果，避免二次读文件二进制
            Dictionary<string, string> exeTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string selfExe = Assembly.GetExecutingAssembly().Location;

            foreach (string f in allFiles)
            {
                try
                {
                    if (string.Equals(f, selfExe, StringComparison.OrdinalIgnoreCase)) continue;
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".msi") { msiFiles.Add(f); continue; }
                    if (ext == ".exe")
                    {
                        string itype = DetectInstallerType(f);
                        exeTypes[f] = itype;
                        bool nameHit = IsInstallerName(f);
                        bool inst = !string.IsNullOrEmpty(itype) || nameHit;
                        exeFiles.Add(f);
                        if (inst)
                            installerDirs.Add(Path.GetDirectoryName(f).TrimEnd('\\').ToLowerInvariant());
                    }
                    else if (IsArchive(f)) arcFiles.Add(f);
                }
                catch { }
            }

            List<PackageItem> list = new List<PackageItem>();

            // MSI
            foreach (string f in msiFiles)
            {
                PackageItem p = MkItem(f, PackageKind.Installer, "MSI", baseDir);
                if (p != null) list.Add(p);
            }

            // 安装型 / 绿色 exe
            foreach (string f in exeFiles)
            {
                string itype;
                bool inst;
                exeTypes.TryGetValue(f, out itype);
                bool nameHit = IsInstallerName(f);
                inst = !string.IsNullOrEmpty(itype) || nameHit;
                if (inst)
                {
                    // 仅跳过明确的卸载程序（unins000 / uninstall / 卸载程序），
                    // 不能因名称含“安装”误杀“xxx安装器.exe”这类真正的安装包
                    if (IsUninstallerExe(f)) continue;
                    PackageItem p = MkItem(f, PackageKind.Installer, string.IsNullOrEmpty(itype) ? "Guess" : itype, baseDir);
                    if (p != null) list.Add(p);
                }
                else
                {
                    // 绿色程序
                    if (IsHelperExe(f)) continue;
                    // 同目录已有安装包则跳过（安装产物）
                    string dir = Path.GetDirectoryName(f).TrimEnd('\\').ToLowerInvariant();
                    if (installerDirs.Contains(dir)) continue;
                    // 位于明显的子目录（plugins/runtime/data/jre/bin/x64/x86）则跳过
                    if (IsHelperDir(dir)) continue;
                    PackageItem p = MkItem(f, PackageKind.Portable, "Portable", baseDir);
                    if (p != null) list.Add(p);
                }
            }

            // 压缩包
            foreach (string f in arcFiles)
            {
                PackageItem p = MkItem(f, PackageKind.Archive, "Archive", baseDir);
                if (p != null) list.Add(p);
            }

            // 按分类+名称排序
            list.Sort(delegate(PackageItem a, PackageItem b)
            {
                int c = string.Compare(a.Category, b.Category, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private static bool IsHelperDir(string dir)
        {
            string[] parts = dir.Split('\\');
            string[] bad = new string[] { "plugins","plugin","runtime","jre","jdk","data","resources","locale","locales","bin","x64","x86","win32","win64","lib","libs","crashpad","redist","vcredist","driver","drivers" };
            foreach (string pt in parts)
            {
                string x = pt.ToLowerInvariant();
                foreach (string b in bad) { if (x == b) return true; }
            }
            return false;
        }

        // 扫描保护：文件数上限 + 已访问目录（防符号链接循环）
        private class ScanGuard
        {
            public const int MaxFiles = 50000;
            public int FilesSeen;
            public bool Stopped;
            public readonly HashSet<string> Visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        private void WalkFiles(string dir, List<string> outFiles, int depth, ScanGuard guard)
        {
            if (depth > 8 || guard.Stopped) return;
            string key = dir.TrimEnd('\\');
            if (!guard.Visited.Add(key)) return; // 已扫描过（含符号链接循环）
            string[] subDirs = null;
            string[] files = null;
            try { subDirs = Directory.GetDirectories(dir); } catch { subDirs = new string[0]; }
            try { files = Directory.GetFiles(dir); } catch { files = new string[0]; }

            if (files != null)
            {
                foreach (string f in files)
                {
                    guard.FilesSeen++;
                    if (guard.FilesSeen > ScanGuard.MaxFiles) { guard.Stopped = true; return; }
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".exe" || ext == ".msi" || IsArchive(f))
                        outFiles.Add(f);
                }
            }
            if (subDirs != null)
            {
                foreach (string sd in subDirs)
                {
                    if (IsExcludedDir(sd)) continue;
                    WalkFiles(sd, outFiles, depth + 1, guard);
                }
            }
        }

        private PackageItem MkItem(string file, PackageKind kind, string itype, string baseDir)
        {
            try
            {
                PackageItem p = new PackageItem();
                p.FilePath = file;
                p.Kind = kind;
                p.InstallerType = itype;
                FileInfo fi = new FileInfo(file);
                p.Size = fi.Length;

                // 分类：相对 BaseDir 的第一级目录
                string rel = "";
                string full = file;
                if (full.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
                    rel = full.Substring(baseDir.Length).TrimStart('\\');
                string[] seg = rel.Split('\\');
                if (seg.Length > 1) p.Category = seg[0];
                else p.Category = "根目录";

                p.Name = GetPackageName(file, kind);
                p.Checked = true;
                return p;
            }
            catch { return null; }
        }

        // 软件显示名
        private string GetPackageName(string file, PackageKind kind)
        {
            if (kind == PackageKind.Archive)
            {
                string n = Path.GetFileNameWithoutExtension(file);
                return CleanName(n);
            }
            // exe/msi：优先版本信息 FileDescription / ProductName
            string desc = GetFileDescription(file);
            if (!string.IsNullOrEmpty(desc))
            {
                string d = CleanName(desc);
                if (d.Length >= 2) return d;
            }
            return CleanName(Path.GetFileNameWithoutExtension(file));
        }

        private static string CleanName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "";
            // 去除常见噪声
            string[] noise = new string[] {
                "安装程序","安装包","安装","官方版","官方","中文版","汉化版","绿色版","绿色免安装版","绿色免安装","免安装","便携版",
                "完整版","正式版","最新版","免费版","破解版","吾爱破解","注册版","已激活","x64","x86","64位","32位","64bit","32bit",
                "setup","install","installer","v","build","for windows","windows"
            };
            string r = n;
            // 去掉版本号
            while (r.Length > 0)
            {
                bool matched = false;
                foreach (string k in noise)
                {
                    int idx = r.IndexOf(k, StringComparison.OrdinalIgnoreCase);
                    if (idx >= 0)
                    {
                        r = r.Remove(idx, k.Length);
                        matched = true;
                    }
                }
                if (!matched) break;
            }
            // 去尾部版本号 1.2.3
            r = System.Text.RegularExpressions.Regex.Replace(r, @"[_\-\s]?\d+(\.\d+){1,4}([_\-\s].*)?$", "").Trim();
            r = r.Trim(' ', '-', '_', '.', '(', ')', '（', '）', '[', ']');
            if (string.IsNullOrEmpty(r)) r = n;
            return r;
        }

        private static string GetFileDescription(string file)
        {
            try
            {
                FileVersionInfo vi = FileVersionInfo.GetVersionInfo(file);
                if (!string.IsNullOrEmpty(vi.FileDescription) && !LooksLikeGeneric(vi.FileDescription, file))
                    return vi.FileDescription.Trim();
                if (!string.IsNullOrEmpty(vi.ProductName) && !LooksLikeGeneric(vi.ProductName, file))
                    return vi.ProductName.Trim();
                return "";
            }
            catch { return ""; }
        }

        private static bool LooksLikeGeneric(string desc, string file)
        {
            if (string.IsNullOrEmpty(desc)) return true;
            string d = desc.Trim().ToLowerInvariant();
            string f = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
            if (d == f) return true;
            string[] generic = new string[] { "setup","install","安装","application","app","launcher","file","name","process" };
            foreach (string g in generic) { if (d == g) return true; }
            // 含大量乱码/极短
            if (d.Length < 2) return true;
            return false;
        }

        // ============ 列表刷新 ============
        private void RefreshCategories()
        {
            HashSet<string> cats = new HashSet<string>();
            foreach (PackageItem p in packages) cats.Add(p.Category);
            List<string> sorted = new List<string>(cats);
            sorted.Sort();
            string sel = cmbCat.SelectedItem as string;
            cmbCat.Items.Clear();
            cmbCat.Items.Add("（全部）");
            foreach (string c in sorted) cmbCat.Items.Add(c);
            if (sel != null && cmbCat.Items.Contains(sel)) cmbCat.SelectedItem = sel;
            else cmbCat.SelectedIndex = 0;
        }

        private string CurrentCategory
        {
            get
            {
                string s = cmbCat.SelectedItem as string;
                if (string.IsNullOrEmpty(s) || s == "（全部）") return null;
                return s;
            }
        }

        private void RefreshGrid()
        {
            grid.Rows.Clear();
            string cat = CurrentCategory;
            string kw = txtSearch == null ? "" : (txtSearch.Text ?? "").Trim();
            viewPackages.Clear();
            foreach (PackageItem p in packages)
            {
                if (cat != null && !string.Equals(p.Category, cat, StringComparison.OrdinalIgnoreCase)) continue;
                // 按类型筛选
                if (cmbKind != null && cmbKind.SelectedIndex > 0)
                {
                    string selKind = cmbKind.SelectedItem as string;
                    if (selKind == "安装包" && p.Kind != PackageKind.Installer) continue;
                    if (selKind == "绿色软件" && p.Kind != PackageKind.Portable) continue;
                    if (selKind == "压缩包" && p.Kind != PackageKind.Archive) continue;
                }
                if (kw.Length > 0 &&
                    p.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    KindText(p.Kind).IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    p.Category.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                // 仅显示未安装（安装包类且已装跳过开启时过滤）
                if (chkHideInstalled != null && chkHideInstalled.Checked &&
                    p.Kind == PackageKind.Installer && chkSkip.Checked && IsAlreadyInstalled(p.Name)) continue;
                viewPackages.Add(p);
            }
            // 点击表头排序（名称/类型/分类/大小）
            if (sortCol >= 1)
            {
                viewPackages.Sort(delegate(PackageItem a, PackageItem b)
                {
                    int c = 0;
                    if (sortCol == 1) c = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    else if (sortCol == 2) c = string.Compare(KindText(a.Kind), KindText(b.Kind), StringComparison.OrdinalIgnoreCase);
                    else if (sortCol == 3) c = string.Compare(a.Category, b.Category, StringComparison.OrdinalIgnoreCase);
                    else c = a.Size.CompareTo(b.Size);
                    return sortAsc ? c : -c;
                });
            }
            foreach (PackageItem p in viewPackages)
            {
                int idx = grid.Rows.Add();
                DataGridViewRow row = grid.Rows[idx];
                row.Tag = p;
                row.Cells[0].Value = p.Checked;
                row.Cells[1].Value = p.Name;
                row.Cells[2].Value = KindText(p.Kind);
                row.Cells[3].Value = p.Category;
                row.Cells[4].Value = FormatSize(p.Size);
                row.Cells[5].Value = p.Status;
                row.Cells[6].Value = p.FilePath;
                ApplyStatusColor(row, p.Status);
            }
        }

        private static string KindText(PackageKind k)
        {
            if (k == PackageKind.Installer) return "安装包";
            if (k == PackageKind.Portable) return "绿色软件";
            return "压缩包";
        }

        private static string FormatSize(long bytes)
        {
            return Fmt.Size(bytes);
        }

        private void ApplyStatusColor(DataGridViewRow row, string status)
        {
            Color c = Color.Black;
            if (status.Contains("未检测到")) c = Theme.Warn;
            else if (status.Contains("成功") || status.Contains("完成")) c = ColorOk;
            else if (status.Contains("跳过") || status.Contains("已安装")) c = ColorSkip;
            else if (status.Contains("失败")) c = ColorFail;
            else if (status.Contains("安装中") || status.Contains("解压") || status.Contains("复制")) c = ColorAccent;
            row.Cells[5].Style.ForeColor = c;
        }

        private void grid_CurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            if (grid.IsCurrentCellDirty && grid.CurrentCell.ColumnIndex == 0)
                grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        }

        private void grid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            DataGridViewRow row = grid.Rows[e.RowIndex];
            PackageItem p = row.Tag as PackageItem;
            if (p != null && e.ColumnIndex == 0)
            {
                p.Checked = Convert.ToBoolean(row.Cells[0].Value);
                UpdateInstallButton();
            }
        }

        private void grid_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == 0)
            {
                grid.BeginEdit(true);
                grid.EndEdit();
            }
        }

        // 右键菜单：在资源管理器中定位选中软件包
        private void LocateSelectedPackage()
        {
            PackageItem p = SelectedPackage();
            if (p == null) return;
            try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + p.FilePath + "\""); }
            catch (Exception ex) { MessageBox.Show("定位失败: " + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        private PackageItem SelectedPackage()
        {
            if (grid.CurrentRow == null) return null;
            return grid.CurrentRow.Tag as PackageItem;
        }

        // 点击表头排序（1=名称 2=类型 3=分类 4=大小）
        private void grid_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            int col = e.ColumnIndex;
            if (col < 1 || col > 4) return;
            if (sortCol == col) sortAsc = !sortAsc;
            else { sortCol = col; sortAsc = true; }
            RefreshGrid();
        }

        // ---------- 清单导出 / 导入（跨机器复用勾选状态）----------
        private static string CsvEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0 || s.IndexOf('\n') >= 0 || s.IndexOf('\r') >= 0)
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        private static string[] CsvParse(string line)
        {
            List<string> outList = new List<string>();
            StringBuilder cur = new StringBuilder();
            bool inQ = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQ)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                    else if (c == '"') inQ = false;
                    else cur.Append(c);
                }
                else
                {
                    if (c == '"') inQ = true;
                    else if (c == ',') { outList.Add(cur.ToString()); cur.Length = 0; }
                    else cur.Append(c);
                }
            }
            outList.Add(cur.ToString());
            return outList.ToArray();
        }

        private void ExportList_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "导出软件清单";
                sfd.FileName = "软件清单.csv";
                sfd.Filter = "CSV 文件|*.csv";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("名称,类型,分类,大小,勾选");
                    foreach (PackageItem p in packages)
                        sb.AppendLine(CsvEscape(p.Name) + "," + CsvEscape(KindText(p.Kind)) + "," +
                                     CsvEscape(p.Category) + "," + p.Size.ToString() + "," + (p.Checked ? "1" : "0"));
                    File.WriteAllText(sfd.FileName, sb.ToString(), new UTF8Encoding(true));
                    Log("已导出清单: " + sfd.FileName + "（" + packages.Count + " 项）");
                }
                catch (Exception ex)
                {
                    MessageBox.Show("导出失败: " + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void ImportList_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "导入软件清单";
                ofd.Filter = "CSV 文件|*.csv";
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string[] lines = File.ReadAllLines(ofd.FileName, Encoding.UTF8);
                    int matched = 0;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0 || line.StartsWith("名称")) continue;
                        string[] cols = CsvParse(line);
                        if (cols.Length < 5) continue;
                        bool chk = cols[4] == "1";
                        foreach (PackageItem p in packages)
                        {
                            if (string.Equals(p.Name, cols[0], StringComparison.OrdinalIgnoreCase))
                            {
                                p.Checked = chk;
                                matched++;
                                break;
                            }
                        }
                    }
                    RefreshGrid();
                    UpdateInstallButton();
                    Log("已导入清单: " + ofd.FileName + "（匹配 " + matched + " 项）");
                }
                catch (Exception ex)
                {
                    MessageBox.Show("导入失败: " + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void SetCheckAll(bool v)
        {
            foreach (PackageItem p in packages) p.Checked = v;
            RefreshGrid();
            UpdateInstallButton();
        }

        private void SetCheckCategory(bool v)
        {
            string cat = CurrentCategory;
            foreach (PackageItem p in packages)
            {
                if (cat == null || string.Equals(p.Category, cat, StringComparison.OrdinalIgnoreCase))
                    p.Checked = v;
            }
            RefreshGrid();
            UpdateInstallButton();
        }

        private void UpdateInstallButton()
        {
            int n = 0;
            long total = 0;
            foreach (PackageItem p in packages)
            {
                if (p.Checked)
                {
                    n++;
                    total += p.Size;
                }
            }
            btnInstall.Text = "开始安装选中项 (" + n + ")";
            if (statusLabel != null)
                statusLabel.Text = n > 0
                    ? "已勾选 " + n + " 项，合计 " + Fmt.Size(total)
                    : "未勾选安装项（扫描后自动勾选）";
        }

        // ---------- 导出安装日志 ----------
        private void ExportLog_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "导出安装日志";
                sfd.FileName = "安装日志_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt";
                sfd.Filter = "文本文件|*.txt";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(sfd.FileName, txtLog.Text, new UTF8Encoding(true));
                    Log("日志已导出: " + sfd.FileName);
                    MessageBox.Show("日志已导出到：\n" + sfd.FileName, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("导出失败: " + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        // ---------- 右键菜单 ----------
        private void OpenPackageFolder(object sender, EventArgs e)
        {
            if (grid.CurrentRow == null) return;
            PackageItem p = grid.CurrentRow.Tag as PackageItem;
            if (p == null) return;
            try { Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(p.FilePath) + "\""); }
            catch (Exception ex) { Log("打开文件夹失败: " + ex.Message); }
        }

        private void ExcludePackage(object sender, EventArgs e)
        {
            if (grid.CurrentRow == null) return;
            PackageItem p = grid.CurrentRow.Tag as PackageItem;
            if (p == null) return;
            packages.Remove(p);
            RefreshGrid();
            UpdateInstallButton();
            Log("已从列表排除: " + p.Name);
        }

        // ---------- 安装前自动创建系统还原点 ----------
        private void EnsureRestorePointBeforeInstall()
        {
            try
            {
                Log("安装前创建系统还原点...");
                string ps = "Enable-ComputerRestore -Drive \"$env:SystemDrive\"; " +
                           "Checkpoint-Computer -Description '批量安装前还原点' -RestorePointType 'MODIFY_SETTINGS'; " +
                           "if ($?) { 'OK' } else { 'FAIL' }";
                string outp = RunPsCapture(ps);
                bool ok = outp.Contains("OK") && !outp.Contains("FAIL");
                Log(ok ? "系统还原点已创建" : "还原点创建失败（可继续安装）: " + outp);
            }
            catch (Exception ex) { Log("还原点创建异常: " + ex.Message); }
        }

        // ============ 安装 ============
        private volatile bool isRunning;
        private void btnInstall_Click(object sender, EventArgs e)
        {
            if (isRunning)
            {
                stopInstall = true;
                Log("已请求停止，将在当前软件安装完成后中止...");
                return;
            }
            List<PackageItem> todo = new List<PackageItem>();
            foreach (PackageItem p in packages) if (p.Checked) todo.Add(p);
            if (todo.Count == 0)
            {
                MessageBox.Show("请先勾选要安装的软件。", App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            RunInstall(todo);
        }

        private void InstallWorker(List<PackageItem> todo)
        {
            int okCount = 0, skipCount = 0, failCount = 0;
            // 控件属性与目录先在本线程（UI 线程）缓存，避免工作线程跨线程读取
            bool silent = chkSilent.Checked;
            bool skipInstalled = chkSkip.Checked;
            string root = installRoot;
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            Log("==================== 开始安装，共 " + todo.Count + " 项 ====================");
            Log("安装根目录: " + root);
            Log("静默模式: " + (silent ? "是" : "否（将弹出安装界面，需手动确认）") + "  已装跳过: " + (skipInstalled ? "是" : "否"));

            for (int i = 0; i < todo.Count; i++)
            {
                if (stopInstall) { Log("用户已停止，剩余任务取消。"); break; }
                PackageItem p = todo[i];
                SetProgress(i, "[" + (i + 1) + "/" + todo.Count + "] " + p.Name);
                SetStatus(p, "等待中...", Color.Black);

                // 已装跳过（仅对安装包判断）
                if (skipInstalled && p.Kind == PackageKind.Installer && IsAlreadyInstalled(p.Name))
                {
                    SetStatus(p, "已安装(跳过)", ColorSkip);
                    Log("跳过（已安装）: " + p.Name);
                    skipCount++;
                    prog.Invoke((MethodInvoker)delegate { prog.Value = i + 1; });
                    continue;
                }

                string target = Path.Combine(root, SanitizeFolderName(p.Name));
                bool success = false;
                try
                {
                    if (p.Kind == PackageKind.Installer)
                    {
                        SetStatus(p, "安装中...", ColorAccent);
                        Log("安装中: " + p.Name + "  类型=" + p.InstallerType);
                        success = RunInstaller(p, target, silent);
                        // 静默安装失败自动重试一次（U盘读取瞬时故障常见）
                        if (!success && silent)
                        {
                            Log("静默安装返回失败，2 秒后重试一次: " + p.Name);
                            Thread.Sleep(2000);
                            if (stopInstall) success = false;
                            else
                            {
                                try { success = RunInstaller(p, target, silent); } catch { success = false; }
                            }
                        }
                    }
                    else if (p.Kind == PackageKind.Portable)
                    {
                        SetStatus(p, "复制中...", ColorAccent);
                        Log("复制绿色软件: " + p.Name);
                        success = CopyPortable(p, target);
                    }
                    else
                    {
                        SetStatus(p, "解压中...", ColorAccent);
                        Log("解压压缩包: " + p.Name);
                        success = ExtractAndLink(p, target);
                    }
                }
                catch (Exception ex)
                {
                    Log("异常: " + p.Name + " -> " + ex.Message);
                    success = false;
                }

                if (success)
                {
                    SetStatus(p, "成功", ColorOk);
                    Log("完成: " + p.Name);
                    okCount++;
                }
                else
                {
                    SetStatus(p, "失败", ColorFail);
                    Log("失败: " + p.Name);
                    failCount++;
                }
                prog.Invoke((MethodInvoker)delegate { prog.Value = i + 1; });
            }

            sw.Stop();
            // 安装后验证：对安装包类"成功"项重新检测注册表，识别"装完却查不到"的静默失败
            int unverified = 0;
            foreach (PackageItem p in todo)
            {
                if (p.Status == "成功" && p.Kind == PackageKind.Installer && skipInstalled)
                {
                    if (IsAlreadyInstalled(p.Name)) SetStatus(p, "成功", ColorOk);
                    else { SetStatus(p, "成功(未检测到)", Theme.Warn); unverified++; }
                }
            }
            Log(string.Format("==================== 结束：成功 {0} / 跳过 {1} / 失败 {2} / 未验证 {3}（耗时 {4}） ====================",
                okCount, skipCount, failCount, unverified, sw.Elapsed.ToString(@"m\:ss")));
            SetProgress(todo.Count, "全部完成（耗时 " + sw.Elapsed.ToString(@"m\:ss") + "）");
            SetGlobalStatus("安装完成：成功 " + okCount + " · 跳过 " + skipCount + " · 失败 " + failCount);
            // 安装后自动重启资源管理器（刷新桌面图标/右键菜单/Shell 扩展）
            bool restartExplorer = chkRestartExplorer.Checked;
            this.BeginInvoke((MethodInvoker)delegate
            {
                isRunning = false;
                btnInstall.Text = "开始安装选中项";
                btnInstall.BackColor = ColorAccent;
                btnScan.Enabled = true;
                btnAll.Enabled = btnNone.Enabled = btnCatAll.Enabled = btnCatNone.Enabled = btnChangeDir.Enabled = true;
                btnExport.Enabled = btnImport.Enabled = true;
                // 有失败项时启用"重试失败项"按钮
                btnRetry.Enabled = failCount > 0;
                btnRetry.Text = failCount > 0 ? "重试失败项 (" + failCount + ")" : "重试失败项";
                if (restartExplorer && okCount > 0)
                {
                    Log("正在重启资源管理器以刷新桌面图标和右键菜单...");
                    try { RestartExplorer(); } catch (Exception ex) { Log("重启资源管理器失败: " + ex.Message); }
                }
                if (chkOpenDir.Checked && okCount > 0)
                {
                    try { Process.Start("explorer.exe", "\"" + installRoot + "\""); }
                    catch (Exception ex) { Log("打开安装目录失败: " + ex.Message); }
                }
                if (chkRestartPC.Checked && okCount > 0)
                {
                    if (MessageBox.Show("安装完成，是否立即重启电脑使所有更改生效？",
                        "重启电脑", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    {
                        Log("用户确认重启电脑，5 秒后重启...");
                        try { Process.Start("shutdown.exe", "/r /t 5 /c \"软件一键批量安装器：安装完成，正在重启\""); }
                        catch (Exception ex) { Log("重启命令失败: " + ex.Message); }
                    }
                }
                MessageBox.Show(string.Format("安装完成（耗时 {0}）。\n成功 {1} 项\n跳过(已装) {2} 项\n失败 {3} 项\n成功但未检测到 {4} 项（可能装到别处或静默失败）\n\n详细日志见程序下方。{5}",
                    sw.Elapsed.ToString(@"m\:ss"), okCount, skipCount, failCount, unverified,
                    failCount > 0 ? "\n可点击工具栏“重试失败项”一键重试。" : ""),
                    App.AppName, MessageBoxButtons.OK,
                    (failCount > 0 || unverified > 0) ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            });
        }

        // 一键重试所有失败项
        private void RetryFailed_Click(object sender, EventArgs e)
        {
            if (isRunning) return;
            List<PackageItem> todo = new List<PackageItem>();
            foreach (PackageItem p in packages)
            {
                if (p.Status != null && p.Status.Contains("失败")) todo.Add(p);
            }
            if (todo.Count == 0)
            {
                MessageBox.Show("当前没有失败项可重试。", App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!EnsureDiskSpace(todo))
            {
                MessageBox.Show("目标盘剩余空间不足，已取消重试。", App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            RunInstall(todo);
        }

        // 磁盘空间预检：估算所需空间（安装包按包大小、绿色/压缩包按包大小），
        // 与目标盘剩余空间比较，不足则警告并询问是否继续
        private bool EnsureDiskSpace(List<PackageItem> todo)
        {
            try
            {
                string driveRoot = Path.GetPathRoot(installRoot);
                DriveInfo di = new DriveInfo(driveRoot);
                if (!di.IsReady) return true; // 无法判断时不阻塞
                long need = 0;
                foreach (PackageItem p in todo) need += p.Size;
                long free = di.AvailableFreeSpace;
                // 需要空间 = 包总大小 × 1.3 解压余量；剩余不足时询问
                if (free < need * 13 / 10)
                {
                    string msg = string.Format("目标盘剩余空间 {0}，-selected 项预计需要约 {1}（含解压余量）。\n空间不足可能导致安装/解压失败。\n\n仍要继续吗？",
                        Fmt.Size(free), Fmt.Size(need * 13 / 10));
                    return MessageBox.Show(msg, "空间预检", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
                }
            }
            catch { }
            return true;
        }

        // 统一安装入口（开始安装 / 重试失败项共用）
        private void RunInstall(List<PackageItem> todo)
        {
            if (isRunning) return;
            App.EnsureDir(installRoot);
            if (!Directory.Exists(installRoot))
            {
                MessageBox.Show("安装目录不存在且无法创建：\n" + installRoot, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!EnsureDiskSpace(todo)) return;
            // 安装前自动创建还原点（可在工具栏取消勾选）
            if (chkRestorePoint.Checked) EnsureRestorePointBeforeInstall();

            isRunning = true;
            stopInstall = false;
            btnInstall.Text = "安装中... 点击停止";
            btnInstall.BackColor = Theme.Danger;
            btnScan.Enabled = false;
            btnRetry.Enabled = false;
            btnAll.Enabled = btnNone.Enabled = btnCatAll.Enabled = btnCatNone.Enabled = btnChangeDir.Enabled = false;
            btnExport.Enabled = btnImport.Enabled = false;
            prog.Value = 0;
            prog.Maximum = todo.Count;

            Thread t = new Thread(delegate() { InstallWorker(todo); });
            t.IsBackground = true;
            t.Start();
        }

        // ---------- 安装程序 ----------
        private bool RunInstaller(PackageItem p, string target, bool silent)
        {
            string file = p.FilePath;
            string ext = Path.GetExtension(file).ToLowerInvariant();

            try
            {
                if (ext == ".msi")
                {
                    string msiArgs = "/i \"" + file + "\" " + (silent ? "/qn /norestart" : "/passive") +
                                  " INSTALLDIR=\"" + target + "\"";
                    int code = RunProcessWait("msiexec.exe", msiArgs, true, 20 * 60 * 1000);
                    return code == 0 || code == 1638 || code == 3010; // 0成功 1638已装 3010需重启
                }

                string exeFile = file;
                string args = "";
                if (silent)
                {
                    switch (p.InstallerType)
                    {
                        case "NSIS":
                            args = "/S /D=" + target;
                            break;
                        case "Inno":
                            args = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /DIR=\"" + target + "\"";
                            break;
                        case "InstallShield":
                            args = "/s /v\"/qn /norestart INSTALLDIR=" + target + "\"";
                            break;
                        case "7zSFX":
                            args = "-y -o\"" + target + "\"";
                            break;
                        case "InstallAware":
                            args = "/silent /dir=\"" + target + "\"";
                            break;
                        case "AdvancedInstaller":
                        case "WiX":
                            args = "/quiet /norestart INSTALLDIR=\"" + target + "\"";
                            break;
                        case "MSI":
                            args = "/qn /norestart INSTALLDIR=\"" + target + "\"";
                            break;
                        default:
                            // 兜底：多数国产软件基于 NSIS，/S 通用
                            args = "/S /D=" + target;
                            break;
                    }
                }
                int exit = RunProcessWait(exeFile, args, false, 30 * 60 * 1000);
                // 0 / 1638 / 3010 都算成功
                if (exit == 0 || exit == 1638 || exit == 3010) return true;
                // 有些安装器静默失败返回非零，检查目标是否生成了文件/开始菜单
                if (silent)
                {
                    Log("静默安装返回码 " + exit + "，可能需要手动确认界面");
                    return exit == 0;
                }
                return true; // 非静默模式下用户手动点完，按成功处理
            }
            catch (Exception ex)
            {
                Log("运行安装程序出错: " + ex.Message);
                return false;
            }
        }

        // ---------- 绿色软件复制 ----------
        private bool CopyPortable(PackageItem p, string target)
        {
            string src = p.FilePath;
            string srcDir = Path.GetDirectoryName(src);
            try
            {
                App.EnsureDir(target);
                bool wholeDir = false;
                // 同目录有依赖（dll/其他文件较多/子目录）则整体复制
                string[] siblings = Directory.GetFiles(srcDir);
                string[] subDirs = Directory.GetDirectories(srcDir);
                bool hasDll = false;
                foreach (string f in siblings)
                {
                    if (Path.GetExtension(f).ToLowerInvariant() == ".dll") { hasDll = true; break; }
                }
                if (hasDll || siblings.Length > 4 || subDirs.Length > 0) wholeDir = true;

                string finalExe;
                if (wholeDir)
                {
                    CopyDirectoryContents(srcDir, target, false);
                    finalExe = Path.Combine(target, Path.GetFileName(src));
                }
                else
                {
                    finalExe = Path.Combine(target, Path.GetFileName(src));
                    File.Copy(src, finalExe, true);
                }
                CreateDesktopShortcut(finalExe, p.Name);
                return true;
            }
            catch (Exception ex)
            {
                Log("复制绿色软件出错: " + ex.Message);
                return false;
            }
        }

        // ---------- 压缩包解压 ----------
        private bool ExtractAndLink(PackageItem p, string target)
        {
            string archive = p.FilePath;
            try
            {
                string extractor = FindExtractor(archive);
                if (extractor == null)
                {
                    Log("未找到解压工具（请在 Tools\\7-Zip 内放置 7za.exe，或先安装 7-Zip）");
                    return false;
                }
                App.EnsureDir(target);
                string args;
                if (extractor.ToLowerInvariant().EndsWith("7za.exe") || extractor.ToLowerInvariant().Contains("7z"))
                    args = "x \"" + archive + "\" -o\"" + target + "\" -y -bb0";
                else
                    args = "-xf \"" + archive + "\" -C\"" + target + "\""; // tar
                Log("解压: " + Path.GetFileName(extractor) + " " + args);
                int code = RunProcessWait(extractor, args, false, 20 * 60 * 1000);
                if (code != 0 && !DirectoryHasFiles(target))
                {
                    Log("解压失败，返回码 " + code);
                    return false;
                }
                // 单层目录则进入
                string inner = UnwrapSingleFolder(target);
                string mainExe = FindMainExe(inner, p.Name);
                if (mainExe == null)
                {
                    Log("解压完成，但未在包内找到可执行主程序，已解压到 " + target);
                    return true;
                }
                CreateDesktopShortcut(mainExe, p.Name);
                return true;
            }
            catch (Exception ex)
            {
                Log("解压出错: " + ex.Message);
                return false;
            }
        }

        private string FindExtractor(string archive)
        {
            // 1. 内置 7za
            string builtin = Path.Combine(App.ToolsDir, "7-Zip", "7za.exe");
            if (File.Exists(builtin)) return builtin;
            // 2. 系统安装的 7-Zip
            string[] candidates = new string[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "7-Zip", "7z.exe")
            };
            foreach (string c in candidates) if (File.Exists(c)) return c;
            // 3. zip 可用系统 tar
            string ext = Path.GetExtension(archive).ToLowerInvariant();
            if (ext == ".zip" || ext == ".tar" || ext == ".gz")
            {
                string tar = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tar.exe");
                if (File.Exists(tar)) return tar;
            }
            return null;
        }

        private static bool DirectoryHasFiles(string dir)
        {
            try { return Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length > 0; }
            catch { return false; }
        }

        // 若 target 下只有一层同名/单个目录，返回该目录
        private static string UnwrapSingleFolder(string target)
        {
            try
            {
                string[] files = Directory.GetFiles(target);
                string[] dirs = Directory.GetDirectories(target);
                if (files.Length == 0 && dirs.Length == 1)
                {
                    // 检查是否还有更深一层（某些包有两层）
                    return dirs[0];
                }
            }
            catch { }
            return target;
        }

        // 在解压目录中找主 exe
        private string FindMainExe(string dir, string preferName)
        {
            List<string> exes = new List<string>();
            try
            {
                string[] all = Directory.GetFiles(dir, "*.exe", SearchOption.AllDirectories);
                exes.AddRange(all);
            }
            catch { }
            if (exes.Count == 0) return null;

            // 1. 排除辅助 exe
            List<string> valid = new List<string>();
            foreach (string e in exes)
            {
                if (IsHelperExe(e)) continue;
                if (IsHelperDir(Path.GetDirectoryName(e))) continue;
                valid.Add(e);
            }
            if (valid.Count == 0) valid = new List<string>(exes);

            // 2. 优先与名称匹配
            string norm = NormalizeName(preferName);
            foreach (string e in valid)
            {
                if (NormalizeName(Path.GetFileNameWithoutExtension(e)).Contains(norm) ||
                    norm.Contains(NormalizeName(Path.GetFileNameWithoutExtension(e))))
                    return e;
            }
            // 3. FileDescription 与名称匹配
            foreach (string e in valid)
            {
                string desc = GetFileDescription(e);
                if (!string.IsNullOrEmpty(desc) && (desc.Contains(preferName) || preferName.Contains(desc)))
                    return e;
            }
            // 4. 顶层 exe 优先
            valid.Sort(delegate(string a, string b)
            {
                int da = a.Substring(dir.Length).Split('\\').Length;
                int db = b.Substring(dir.Length).Split('\\').Length;
                if (da != db) return da.CompareTo(db);
                // 体积大的更可能是主程序
                long sa = 0, sb = 0;
                try { sa = new FileInfo(a).Length; } catch { }
                try { sb = new FileInfo(b).Length; } catch { }
                return sb.CompareTo(sa);
            });
            return valid[0];
        }

        internal static string NormalizeName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "";
            string r = n.ToLowerInvariant();
            StringBuilder sb = new StringBuilder();
            foreach (char c in r)
            {
                if (char.IsLetterOrDigit(c) || c >= 0x4e00 && c <= 0x9fff) sb.Append(c);
            }
            return sb.ToString();
        }

        // ---------- 快捷方式 ----------
        private void CreateDesktopShortcut(string targetExe, string name)
        {
            try
            {
                // 优先公共桌面（所有用户可见）
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
                if (!Directory.Exists(desktop)) desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string lnk = Path.Combine(desktop, SanitizeFileName(name) + ".lnk");
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(shellType);
                object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                Type scType = sc.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { targetExe });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(targetExe) });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { name });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { targetExe + ",0" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                Log("已创建桌面快捷方式: " + name);
            }
            catch (Exception ex)
            {
                Log("创建快捷方式失败: " + ex.Message);
            }
        }

        // ---------- 目录复制 ----------
        private void CopyDirectoryContents(string src, string dst, bool overwrite)
        {
            App.EnsureDir(dst);
            foreach (string f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(src.Length).TrimStart('\\');
                string to = Path.Combine(dst, rel);
                App.EnsureDir(Path.GetDirectoryName(to));
                File.Copy(f, to, true);
            }
        }

        // ---------- 已装检测（注册表卸载项）----------
        private bool IsAlreadyInstalled(string displayName)
        {
            string norm = NormalizeInstallName(displayName);
            if (norm.Length < 2) return false;
            string[] roots = new string[] {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            foreach (string root in roots)
            {
                try
                {
                    RegistryKey rk = Registry.LocalMachine.OpenSubKey(root);
                    if (rk != null)
                    {
                        foreach (string sub in rk.GetSubKeyNames())
                        {
                            try
                            {
                                RegistryKey sk = rk.OpenSubKey(sub);
                                if (sk == null) continue;
                                object dn = sk.GetValue("DisplayName");
                                if (dn != null)
                                {
                                    string other = NormalizeInstallName(dn.ToString());
                                    if (NameMatches(norm, other)) return true;
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            try
            {
                RegistryKey cu = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (cu != null)
                {
                    foreach (string sub in cu.GetSubKeyNames())
                    {
                        try
                        {
                            RegistryKey sk = cu.OpenSubKey(sub);
                            if (sk == null) continue;
                            object dn = sk.GetValue("DisplayName");
                            if (dn != null)
                            {
                                string other = NormalizeInstallName(dn.ToString());
                                if (NameMatches(norm, other)) return true;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return false;
        }

        internal static string NormalizeInstallName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "";
            string r = n.ToLowerInvariant();
            string[] noise = new string[] {
                "setup","install","安装","installer","official","official version","简体中文","中文版","汉化",
                "绿色","便携","免安装","portable","x64","x86","64位","32位","64bit","32bit","x32","amd64",
                "最终用户","运行库","redistributable","redist","版","软件","程序","for windows","windows",
                "官方","免费","正式","完整","最新","破解","注册","已激活","专业版","旗舰版","家庭版"
            };
            foreach (string k in noise) r = r.Replace(k, "");
            // 去版本号
            r = System.Text.RegularExpressions.Regex.Replace(r, @"\d+(\.\d+){1,4}[a-z0-9]*", "");
            StringBuilder sb = new StringBuilder();
            foreach (char c in r)
            {
                if (char.IsLetterOrDigit(c) || c >= 0x4e00 && c <= 0x9fff) sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool NameMatches(string a, string b)
        {
            if (a.Length < 3 || b.Length < 3) return false;
            if (a == b) return true;
            if (a.Contains(b) || b.Contains(a)) return true;
            return false;
        }

        // ---------- 通用工具 ----------
        internal static string SanitizeFolderName(string n)
        {
            string r = SanitizeFileName(n);
            if (string.IsNullOrEmpty(r)) r = "软件";
            return r;
        }

        internal static string SanitizeFileName(string n)
        {
            if (string.IsNullOrEmpty(n)) return "软件";
            char[] bad = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder();
            foreach (char c in n)
            {
                bool isBad = false;
                foreach (char b in bad) { if (c == b) { isBad = true; break; } }
                if (isBad) sb.Append('_');
                else sb.Append(c);
            }
            return sb.ToString().Trim().TrimEnd('.');
        }

        internal int RunProcessWait(string file, string args, bool hidden, int timeoutMs)
        {
            // 统一走 Proc.Run（异步读管道 + 超时保护，CreateProcess 自动搜索 PATH，
            // 不再因 File.Exists 预检误杀 net.exe / w32tm.exe 等系统命令）
            return Proc.Run(file, args, hidden, timeoutMs, null);
        }

        // ---------- 日志 / UI 更新 ----------
        internal void Log(string msg)
        {
            App.LogLine(msg);
            if (txtLog == null) return;
            if (InvokeRequired)
            {
                try { this.BeginInvoke((MethodInvoker)delegate { AppendLog(msg); }); } catch { }
            }
            else AppendLog(msg);
        }

        private void AppendLog(string msg)
        {
            Theme.LogAppend(txtLog, msg);
        }

        private void SetStatus(PackageItem p, string status, Color c)
        {
            p.Status = status;
            try
            {
                this.BeginInvoke((MethodInvoker)delegate
                {
                    foreach (DataGridViewRow row in grid.Rows)
                    {
                        if (row.Tag == p)
                        {
                            row.Cells[5].Value = status;
                            row.Cells[5].Style.ForeColor = c;
                            break;
                        }
                    }
                });
            }
            catch { }
        }

        private void SetProgress(int value, string text)
        {
            try
            {
                this.BeginInvoke((MethodInvoker)delegate
                {
                    if (value >= 0 && value <= prog.Maximum) prog.Value = value;
                    if (text != null) lblProg.Text = text;
                });
            }
            catch { }
        }

        // ============ 系统修复页 ============
        private Label lblInstalledRuntimes;
        private void BuildRepairTab()
        {
            TabPage tab = new TabPage("系统修复");
            tab.UseVisualStyleBackColor = true;
            tab.BackColor = Theme.Page;

            // 仅做垂直滚动；横向跟随一律用 Resize 手动设置，
            // 避免 AutoScroll 面板 Anchor Right 在窄窗把卡片/按钮锚到滚动区右边缘而越界
            Panel panel = new Panel();
            panel.Dock = DockStyle.Fill;
            panel.AutoScroll = true;

            Label head = Theme.Title("系统运行库修复");
            head.Location = new Point(16, 14);
            panel.Controls.Add(head);

            Label tip = Theme.Caption("重装系统后游戏或软件提示缺少 .dll、找不到 d3dx9_xxx、MSVCP140.dll、VCRUNTIME140.dll 等时，在此修复。\n优先使用随包内置离线运行库（Tools\\Runtime），无内置文件时自动联网下载官方安装包。", 880);
            tip.Location = new Point(18, 46);
            tip.Size = new Size(880, 40);
            panel.Controls.Add(tip);

            Button btnRefreshDetect = Theme.Button("重新检测", 90, "ghost");
            btnRefreshDetect.Location = new Point(760, 50);
            btnRefreshDetect.Click += new EventHandler(delegate
            {
                if (lblInstalledRuntimes != null) lblInstalledRuntimes.Text = DetectRuntimes();
            });
            panel.Controls.Add(btnRefreshDetect);

            // VC++ 卡片
            Panel vcCard = MakeRepairCard("VC++ 运行库", "安装 2015-2022 (x86 + x64) 全套 Visual C++ 运行库，解决 MSVCP/VCRUNTIME 系列缺失。", 100);
            Button btnVc = Theme.Button("一键安装/修复 VC++", 160, "accent");
            btnVc.Location = new Point(680, 24);
            btnVc.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnVc.Click += new EventHandler(btnVc_Click);
            vcCard.Controls.Add(btnVc);
            panel.Controls.Add(vcCard);

            // DX 卡片
            Panel dxCard = MakeRepairCard("DirectX 运行库", "安装 DirectX 9.0c 及最新 DirectX 组件，解决 d3dx9、d3dx11、xinput 等系列缺失。", 190);
            Button btnDx = Theme.Button("一键安装/修复 DirectX", 180, "accent");
            btnDx.Location = new Point(660, 24);
            btnDx.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnDx.Click += new EventHandler(btnDx_Click);
            dxCard.Controls.Add(btnDx);
            panel.Controls.Add(dxCard);

            // .NET 卡片
            Panel netCard = MakeRepairCard(".NET Framework", "安装 .NET Framework 4.8（Win7/8/10 老软件依赖），与系统自带的 .NET 3.5 互补。", 280);
            Button btnNet = Theme.Button("在线安装 .NET 4.8", 160, "auto");
            btnNet.Location = new Point(680, 24);
            btnNet.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnNet.Click += new EventHandler(btnNet_Click);
            netCard.Controls.Add(btnNet);
            panel.Controls.Add(netCard);

            // 当前已装运行库
            lblInstalledRuntimes = new Label();
            lblInstalledRuntimes.Name = "lblInstalled";
            lblInstalledRuntimes.Text = DetectRuntimes();
            lblInstalledRuntimes.AutoSize = false;
            lblInstalledRuntimes.Location = new Point(18, 380);
            lblInstalledRuntimes.Size = new Size(900, 160);
            lblInstalledRuntimes.Font = new Font("Consolas", 9F);
            panel.Controls.Add(lblInstalledRuntimes);

            // 横向宽度手动跟随面板（卡片内的按钮/描述相对卡片继续使用 Anchor Right）
            panel.Resize += delegate(object s, EventArgs ea)
            {
                int w = panel.ClientSize.Width - 34;
                if (w < 320) w = 320;
                tip.Width = w;
                vcCard.Width = w;
                dxCard.Width = w;
                netCard.Width = w;
                lblInstalledRuntimes.Width = w;
            };

            tab.Controls.Add(panel);
            tabs.TabPages.Add(tab);
        }

        private Panel MakeRepairCard(string title, string desc, int top)
        {
            Panel card = Theme.CardPanel(900, 76);
            card.Location = new Point(16, top);
            card.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            Label t = new Label();
            t.Text = title;
            t.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            t.AutoSize = true;
            t.Location = new Point(16, 10);
            t.ForeColor = Theme.TextDark;
            card.Controls.Add(t);
            Label d = new Label();
            d.Text = desc;
            d.AutoSize = false;
            d.Location = new Point(16, 38);
            d.Size = new Size(620, 30);
            d.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            d.ForeColor = Theme.TextGray;
            card.Controls.Add(d);
            return card;
        }

        private string DetectRuntimes()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("当前系统已检测到的运行库：");
            // VC++ 注册表
            sb.AppendLine("VC++ 2015-2022 (x64): " + (IsVcinstalled("x64") ? "已安装" : "未检测到"));
            sb.AppendLine("VC++ 2015-2022 (x86): " + (IsVcinstalled("x86") ? "已安装" : "未检测到"));
            // .NET
            try
            {
                object rel = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release", null);
                if (rel != null)
                {
                    int r = Convert.ToInt32(rel);
                    string ver = r >= 528040 ? "4.8+" : r >= 461808 ? "4.7.2" : r >= 394802 ? "4.6.2" : "4.x";
                    sb.AppendLine(".NET Framework 4.x: " + ver + " (Release=" + r + ")");
                }
            }
            catch { }
            sb.AppendLine("DirectX: " + (File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "d3dx9_43.dll")) ? "已含 DX9 扩展" : "建议修复"));
            sb.AppendLine("");
            sb.AppendLine("提示：VC++/DirectX 安装包也可自行放入 Tools\\Runtime 目录实现完全离线。");
            return sb.ToString();
        }

        private bool IsVcinstalled(string arch)
        {
            try
            {
                string key = arch == "x64"
                    ? @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X64"
                    : @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X86";
                using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(key))
                {
                    if (rk != null && rk.GetValue("Installed") != null)
                        return Convert.ToInt32(rk.GetValue("Installed")) == 1;
                }
                // 32 位进程读 x64 键
                if (arch == "x64")
                {
                    using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes\X64"))
                    {
                        if (rk != null && rk.GetValue("Installed") != null)
                            return Convert.ToInt32(rk.GetValue("Installed")) == 1;
                    }
                }
            }
            catch { }
            return false;
        }

        private void btnVc_Click(object sender, EventArgs e)
        {
            new Thread(delegate()
            {
                Log("开始安装 VC++ 运行库...");
                bool a = InstallVcredist("x86", "https://aka.ms/vs/17/release/vc_redist.x86.exe");
                bool b = InstallVcredist("x64", "https://aka.ms/vs/17/release/vc_redist.x64.exe");
                Log("VC++ 修复结束：x86=" + (a ? "成功" : "失败") + " x64=" + (b ? "成功" : "失败"));
                // 刷新检测结果
                try { this.BeginInvoke((MethodInvoker)delegate {
                    if (lblInstalledRuntimes != null) lblInstalledRuntimes.Text = DetectRuntimes();
                }); } catch { }
            }).Start();
        }

        private bool InstallVcredist(string arch, string url)
        {
            string local = Path.Combine(App.ToolsDir, "Runtime", "vc_redist." + arch + ".exe");
            string file = null;
            if (File.Exists(local)) { file = local; Log("使用内置离线 VC++ (" + arch + ")"); }
            else
            {
                file = DownloadFile(url, "vc_redist." + arch + ".exe");
                if (file != null) Log("已联网下载 VC++ (" + arch + ")");
            }
            if (file == null) { Log("无法获取 VC++ " + arch + " 安装包"); return false; }
            int code = RunProcessWait(file, "/install /quiet /norestart", true, 10 * 60 * 1000);
            return code == 0 || code == 1638 || code == 3010;
        }

        private void btnDx_Click(object sender, EventArgs e)
        {
            new Thread(delegate()
            {
                Log("开始修复 DirectX...");
                bool ok = InstallDirectX();
                Log("DirectX 修复结束：" + (ok ? "成功" : "失败/需手动"));
            }).Start();
        }

        private bool InstallDirectX()
        {
            // 1. 完整离线包（用户自行放入）
            string full = Path.Combine(App.ToolsDir, "Runtime", "directx_Jun2010_redist.exe");
            if (File.Exists(full))
            {
                Log("使用内置 DirectX 完整离线包");
                string tmp = Path.Combine(Path.GetTempPath(), "DXRedist");
                App.EnsureDir(tmp);
                RunProcessWait(full, "/Q /T:\"" + tmp + "\" /C", true, 10 * 60 * 1000);
                string dxsetup = Path.Combine(tmp, "DXSETUP.exe");
                if (File.Exists(dxsetup))
                    return RunProcessWait(dxsetup, "/silent", true, 10 * 60 * 1000) == 0;
            }
            // 2. 内置 websetup
            string web = Path.Combine(App.ToolsDir, "Runtime", "dxwebsetup.exe");
            if (File.Exists(web))
            {
                Log("使用内置 DirectX Web 安装包（需联网下载组件）");
                int code = RunProcessWait(web, "/Q", true, 15 * 60 * 1000);
                return code == 0 || code == 3010;
            }
            // 3. 在线下载
            string down = DownloadFile("https://download.microsoft.com/download/1/7/1/1718CCC4-6315-4D8E-9543-8E28A4E18C4C/dxwebsetup.exe", "dxwebsetup.exe");
            if (down != null)
            {
                int code = RunProcessWait(down, "/Q", true, 15 * 60 * 1000);
                return code == 0 || code == 3010;
            }
            return false;
        }

        private void btnNet_Click(object sender, EventArgs e)
        {
            Log("正在启动 .NET Framework 4.8 在线安装...");
            try
            {
                Process.Start(new ProcessStartInfo("https://dotnet.microsoft.com/download/dotnet-framework/net48") { UseShellExecute = true });
            }
            catch { }
        }

        internal string DownloadFile(string url, string name)
        {
            return DownloadFile(url, name, null);
        }

        // 下载；onProgress 回调接收进度文本
        internal string DownloadFile(string url, string name, Action<string> onProgress)
        {
            try
            {
                string tmpDir = Path.Combine(Path.GetTempPath(), "BatchInstaller");
                App.EnsureDir(tmpDir);
                string outFile = Path.Combine(tmpDir, name);
                // 断点缓存：同目录已有完整文件则直接复用（U盘场景重复操作免重下）
                if (File.Exists(outFile) && new FileInfo(outFile).Length > 10000)
                {
                    Log("复用已下载文件: " + name);
                    return outFile;
                }
                Log("下载中: " + url);
                string done = Net.Download(url, outFile, onProgress, 30 * 60 * 1000);
                if (done == null)
                {
                    Log("下载失败: " + name);
                    return null;
                }
                Log("下载完成: " + name + "（" + Fmt.Size(new FileInfo(done).Length) + "）");
                return done;
            }
            catch (Exception ex)
            {
                Log("下载异常: " + name + " " + ex.Message);
                return null;
            }
        }

        private void BuildAboutTab()
        {
            TabPage tab = new TabPage("关于");
            tab.UseVisualStyleBackColor = true;
            tab.BackColor = Theme.Page;

            Panel panel = new Panel();
            panel.Dock = DockStyle.Fill;
            panel.AutoScroll = true;
            panel.BackColor = Theme.Page;

            Label title = new Label();
            title.Text = "软件一键批量安装器 " + App.Version;
            title.Font = new Font("Microsoft YaHei UI", 20F, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(24, 18);
            panel.Controls.Add(title);

            Label sub = new Label();
            sub.Text = "U盘装机工具箱 · 绿色单文件 · 双击即用 · 离线可用";
            sub.Font = new Font("Microsoft YaHei UI", 11F);
            sub.ForeColor = Theme.TextGray;
            sub.AutoSize = true;
            sub.Location = new Point(26, 56);
            panel.Controls.Add(sub);

            // 卡片 1：作者信息
            Panel card1 = Theme.CardPanel(880, 92);
            card1.Location = new Point(24, 92);
            Label c1t = new Label(); c1t.Text = "作者信息";
            c1t.Font = Theme.FontBold; c1t.AutoSize = true; c1t.Location = new Point(16, 10); c1t.ForeColor = Theme.TextDark;
            card1.Controls.Add(c1t);
            Label c1 = new Label();
            c1.Text = "软件作者：" + App.Author + "    联系方式：QQ " + App.QQ + "\n" +
                      "版本：" + App.Version + "    适用系统：Windows 7 / 8 / 10 / 11（.NET Framework 4.0，Win10/11 自带）";
            c1.AutoSize = false; c1.Location = new Point(16, 38); c1.Size = new Size(848, 44);
            c1.Font = Theme.FontUi; c1.ForeColor = Theme.TextGray;
            card1.Controls.Add(c1);
            panel.Controls.Add(card1);

            // 卡片 2：主要功能
            Panel card2 = Theme.CardPanel(880, 208);
            card2.Location = new Point(24, 196);
            Label c2t = new Label(); c2t.Text = "主要功能";
            c2t.Font = Theme.FontBold; c2t.AutoSize = true; c2t.Location = new Point(16, 10); c2t.ForeColor = Theme.TextDark;
            card2.Controls.Add(c2t);
            Label c2 = new Label();
            c2.Text =
                "  · 软件安装：智能识别安装包/绿色软件/压缩包，批量静默安装、D盘优先、已装跳过、自动建快捷方式\n" +
                "  · 系统优化：关闭广告与小组件、性能/外观/服务/隐私/更新等一键开关，双向可逆\n" +
                "  · 垃圾清理：16 项清理（临时/缓存/更新残留/Windows.old），支持清理前预估大小\n" +
                "  · 应用管理：列出并卸载 Appx 预装应用，支持搜索过滤\n" +
                "  · 系统信息：硬件配置、实时监控、开机时长与磁盘使用\n" +
                "  · 驱动工具：驱动扫描、导出备份，集成开源 SDI 与 Dism++\n" +
                "  · 系统修复：VC++/DirectX/.NET 运行库离线/在线修复\n" +
                "  · 软件下载：Office 正版、游戏平台、激活状态查询（官方源）\n" +
                "  · 装机工具：还原点、启动项、WiFi密码、端口、Hosts、系统日志等 15+ 工具";
            c2.AutoSize = false; c2.Location = new Point(16, 38); c2.Size = new Size(848, 164);
            c2.Font = Theme.FontUi; c2.ForeColor = Theme.TextGray;
            card2.Controls.Add(c2);
            panel.Controls.Add(card2);

            // 卡片 3：使用方法
            Panel card3 = Theme.CardPanel(880, 74);
            card3.Location = new Point(24, 416);
            Label c3t = new Label(); c3t.Text = "使用方法";
            c3t.Font = Theme.FontBold; c3t.AutoSize = true; c3t.Location = new Point(16, 10); c3t.ForeColor = Theme.TextDark;
            card3.Controls.Add(c3t);
            Label c3 = new Label();
            c3.Text = "将本程序与各类软件安装包放在同一文件夹（U 盘根目录），双击运行即可。\n可按「办公软件」「游戏软件」等一级子文件夹分类，程序自动识别；安装前可自动创建还原点。";
            c3.AutoSize = false; c3.Location = new Point(16, 38); c3.Size = new Size(848, 30);
            c3.Font = Theme.FontUi; c3.ForeColor = Theme.TextGray;
            card3.Controls.Add(c3);
            panel.Controls.Add(card3);

            // 卡片 4：免责声明
            Panel card4 = Theme.CardPanel(880, 74);
            card4.Location = new Point(24, 502);
            Label c4t = new Label(); c4t.Text = "免责声明";
            c4t.Font = Theme.FontBold; c4t.AutoSize = true; c4t.Location = new Point(16, 10); c4t.ForeColor = Theme.Danger;
            card4.Controls.Add(c4t);
            Label c4 = new Label();
            c4.Text = "本软件仅供个人装机、学习与合法的系统维护使用。系统激活等第三方功能请自行评估风险，\n因使用本工具造成的任何后果由使用者自行承担；随包组件版权归各自所有者所有。";
            c4.AutoSize = false; c4.Location = new Point(16, 38); c4.Size = new Size(848, 30);
            c4.Font = Theme.FontUi; c4.ForeColor = Theme.TextGray;
            card4.Controls.Add(c4);
            panel.Controls.Add(card4);

            // 卡片 5：版本历史
            Panel card5 = Theme.CardPanel(880, 120);
            card5.Location = new Point(24, 588);
            Label c5t = new Label(); c5t.Text = "版本历史";
            c5t.Font = Theme.FontBold; c5t.AutoSize = true; c5t.Location = new Point(16, 10); c5t.ForeColor = Theme.TextDark;
            card5.Controls.Add(c5t);
            Label c5 = new Label();
            c5.Text =
                "v6.8  深度优化：清理死代码、扫描性能优化、右键菜单、失败重试、空间预检、快捷键、Appx 搜索\n" +
                "v6.7  界面重制：扁平化主题、DPI 感知、搜索排序、清单导入导出、记住目录、下载进度\n" +
                "v6.6c 修复 Windows.old 清理、UAC 提权、MAS 全离线直跑\n" +
                "v6.6b 修复 Appx/系统优化状态读取卡死、外部命令超时保护\n" +
                "v6.6  修复 UAC 关闭时激活拒绝访问、MAS 全离线内置\n" +
                "v6.5  修复 MAS 激活\n" +
                "v6.4  第三方激活改为点击即执行（含风险确认）\n" +
                "v6.3  第三方工具增强：MAS 命令复制\n" +
                "v6.2  新增软件下载页：Office 正版、游戏平台、激活查询\n" +
                "v6.1  界面修复：自适应排版、端口/启动项列宽、Hosts 编辑器\n" +
                "v6.0  初始版本：十大功能页、离线工具箱";
            c5.AutoSize = false; c5.Location = new Point(16, 38); c5.Size = new Size(848, 76);
            c5.Font = new Font("Consolas", 8.5F); c5.ForeColor = Theme.TextGray;
            card5.Controls.Add(c5);
            panel.Controls.Add(card5);

            // 卡片 6：使用技巧
            Panel card6 = Theme.CardPanel(880, 100);
            card6.Location = new Point(24, 716);
            Label c6t = new Label(); c6t.Text = "使用技巧";
            c6t.Font = Theme.FontBold; c6t.AutoSize = true; c6t.Location = new Point(16, 10); c6t.ForeColor = Theme.TextDark;
            card6.Controls.Add(c6t);
            Label c6 = new Label();
            c6.Text =
                "1. 首次使用：先在'装机工具'创建系统还原点，再做任何优化/清理\n" +
                "2. 软件安装：扫描后自动勾选，点'一键全选安装'即可；可按分类/类型筛选\n" +
                "3. 系统优化：点'一键应用推荐'自动关闭广告/遥测/小组件等推荐项\n" +
                "4. 垃圾清理：先点'预估大小'看可释放空间，再点'一键清理推荐'\n" +
                "5. 完全离线：将 dotnetfx40.exe 放入 Tools\\Runtime\\，Win7 也能自动安装 .NET";
            c6.AutoSize = false; c6.Location = new Point(16, 38); c6.Size = new Size(848, 56);
            c6.Font = Theme.FontUi; c6.ForeColor = Theme.TextGray;
            card6.Controls.Add(c6);
            panel.Controls.Add(card6);

            panel.AutoScroll = true;
            // 窗口变窄时卡片跟随（保持左侧对齐，最小宽度 320）
            panel.Resize += delegate(object s, EventArgs ea)
            {
                int w = panel.ClientSize.Width - 48;
                if (w < 320) w = 320;
                card1.Width = card2.Width = card3.Width = card4.Width = card5.Width = card6.Width = w;
                c1.Width = c2.Width = c3.Width = c4.Width = c5.Width = c6.Width = w - 32;
            };

            tab.Controls.Add(panel);
            tabs.TabPages.Add(tab);
        }
    }
}
