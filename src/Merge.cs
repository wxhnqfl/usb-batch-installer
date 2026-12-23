using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BatchInstaller
{
    // 垃圾清理项
    internal class CleanItem
    {
        public string Name { get; set; }
        public string Desc { get; set; }
        public bool Recommended { get; set; }
        public Func<long> Clean;
        public Func<long> Estimate; // 清理前预估大小（可为 null = 不统计）
        public CleanItem(string name, string desc, bool rec, Func<long> clean)
            : this(name, desc, rec, clean, null) { }

        public CleanItem(string name, string desc, bool rec, Func<long> clean, Func<long> estimate)
        {
            Name = name; Desc = desc; Recommended = rec; Clean = clean; Estimate = estimate;
        }
    }

    // Appx 包
    internal class AppxPackage
    {
        public string Name { get; set; }
        public string FullName { get; set; }
        public string Publisher { get; set; }
        public bool Checked { get; set; }
        public bool Recommend { get; set; }
    }

    // 单个注册表值规格
    internal class RegSpec
    {
        public bool Hklm;        // true=HKLM(需管理员)，false=HKCU
        public string Sub;
        public string Name;
        public int On;           // 勾选（应用优化）时写入
        public int Off;          // 取消（还原）时写入
        public RegSpec(bool hklm, string sub, string name, int on, int off)
        {
            Hklm = hklm; Sub = sub; Name = name; On = on; Off = off;
        }
    }

    // 优化项
    internal class OptItem
    {
        public string Name;
        public string Category;
        public string Desc;
        public List<RegSpec> Regs = new List<RegSpec>();
        public bool NeedExplorer;
        public bool Checked;
        public bool Recommended;
        public string StateText = "读取中";
        public bool? Enabled; // null=未知/不支持

        public OptItem(string name, string category, string desc)
        {
            Name = name; Category = category; Desc = desc;
        }

        public bool? ReadState()
        {
            int onCount = 0, offCount = 0, total = 0;
            foreach (RegSpec r in Regs)
            {
                total++;
                try
                {
                    RegistryKey baseKey = r.Hklm ? Registry.LocalMachine : Registry.CurrentUser;
                    using (RegistryKey k = baseKey.OpenSubKey(r.Sub))
                    {
                        if (k == null) { offCount++; continue; }
                        object v = k.GetValue(r.Name);
                        if (v == null) { offCount++; continue; }
                        int iv = Convert.ToInt32(v);
                        if (iv == r.On) onCount++;
                        else if (iv == r.Off) offCount++;
                        else { /* 其他值 */ offCount++; }
                    }
                }
                catch { offCount++; }
            }
            if (onCount == total) { Enabled = true; return true; }
            if (onCount == 0) { Enabled = false; return false; }
            Enabled = null; return null;
        }

        public bool Apply(bool on, out string error)
        {
            error = null;
            foreach (RegSpec r in Regs)
            {
                try
                {
                    RegistryKey baseKey = r.Hklm ? Registry.LocalMachine : Registry.CurrentUser;
                    using (RegistryKey k = baseKey.CreateSubKey(r.Sub))
                    {
                        if (k == null) { error = "无法写入注册表（可能需要管理员权限）"; return false; }
                        k.SetValue(r.Name, on ? r.On : r.Off, RegistryValueKind.DWord);
                    }
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    return false;
                }
            }
            ReadState();
            return true;
        }
    }

    partial class MainForm
    {
        private DataGridView optGrid;
        private readonly List<OptItem> optItems = new List<OptItem>();
        private ComboBox optCmbCat;
        private TextBox optSearch;
        private Button optApply, optRestore, optAll, optNone, optRecommend, optRefresh;
        private Label optSummary;

        private const string CAT_AD = "广告·小组件";
        private const string CAT_COMMON = "常用推荐";
        private const string CAT_LOOK = "外观·任务栏";
        private const string CAT_PERF = "性能·服务";
        private const string CAT_PRIV = "隐私";
        private const string CAT_SEC = "安全";
        private const string CAT_EDGE = "Edge";
        private const string CAT_UPDATE = "系统·更新";
        private const string CAT_POWER = "电源";

        // ============ 系统优化页 ============
        private void BuildOptimizeTab()
        {
            TabPage tab = new TabPage("系统优化");
            tab.UseVisualStyleBackColor = true;
            tab.BackColor = Theme.Page;

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Padding = new Padding(8, 6, 8, 4);
            bar.FlowDirection = FlowDirection.LeftToRight;
            bar.WrapContents = true;
            bar.AutoSize = true;
            bar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            bar.MinimumSize = new Size(0, 46);

            Label lc = new Label(); lc.Text = "分类:"; lc.AutoSize = true; lc.Margin = new Padding(2, 8, 2, 0);
            optCmbCat = new ComboBox(); optCmbCat.DropDownStyle = ComboBoxStyle.DropDownList; optCmbCat.Width = 130; optCmbCat.Margin = new Padding(0, 4, 6, 0);
            optCmbCat.SelectedIndexChanged += new EventHandler(delegate { RefreshOptGrid(); });
            Label ls = new Label(); ls.Text = "搜索:"; ls.AutoSize = true; ls.Margin = new Padding(6, 8, 2, 0);
            optSearch = new TextBox(); optSearch.Width = 130; optSearch.Margin = new Padding(0, 4, 6, 0);
            optSearch.TextChanged += new EventHandler(delegate { RefreshOptGrid(); });

            optAll = Theme.Button("全选", 60, "auto"); optAll.Click += new EventHandler(delegate { SetOptChecked(true); });
            optNone = Theme.Button("全不选", 70, "auto"); optNone.Click += new EventHandler(delegate { SetOptChecked(false); });
            optRecommend = Theme.Button("勾选推荐项", 100, "auto"); optRecommend.Click += new EventHandler(delegate { SetOptRecommend(); });
            Button optApplyRec = Theme.Button("一键应用推荐", 110, "accent");
            optApplyRec.Click += new EventHandler(ApplyRecommended_Click);
            optApply = Theme.Button("应用勾选", 90, "accent");
            optApply.Click += new EventHandler(optApply_Click);
            optRestore = Theme.Button("还原勾选", 90, "auto"); optRestore.Click += new EventHandler(optRestore_Click);
            Button optRestoreAll = Theme.Button("一键全部还原", 100, "danger");
            optRestoreAll.Click += new EventHandler(delegate
            {
                if (MessageBox.Show("将所有优化项还原为系统默认？（包括未勾选的项）", "一键全部还原",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                foreach (OptItem it in optItems) it.Checked = false;
                RefreshOptGrid();
                ApplyOpts(false);
            });
            optRefresh = Theme.Button("刷新状态", 90, "ghost"); optRefresh.Click += new EventHandler(delegate { RefreshOptStatesAsync(); });
            Button optExport = Theme.Button("导出清单", 80, "ghost");
            optExport.Click += new EventHandler(delegate
            {
                using (SaveFileDialog sfd = new SaveFileDialog())
                {
                    sfd.Title = "导出优化清单";
                    sfd.FileName = "优化清单_" + DateTime.Now.ToString("yyyyMMdd") + ".csv";
                    sfd.Filter = "CSV 文件|*.csv";
                    if (sfd.ShowDialog() != DialogResult.OK) return;
                    try
                    {
                        System.Text.StringBuilder sb = new System.Text.StringBuilder();
                        sb.AppendLine("优化项,分类,说明,当前状态,已勾选");
                        foreach (OptItem it in optItems)
                            sb.AppendLine(System.Text.RegularExpressions.Regex.Replace(
                                it.Name + "," + it.Category + "," + it.Desc.Replace(",", "，") + "," +
                                (it.Enabled == true ? "已启用" : it.Enabled == false ? "未启用" : "未知") + "," + (it.Checked ? "是" : "否"),
                                "^$", ""));
                        File.WriteAllText(sfd.FileName, sb.ToString(), new UTF8Encoding(true));
                        MessageBox.Show("优化清单已导出到：\n" + sfd.FileName, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex) { MessageBox.Show("导出失败: " + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
            });

            bar.Controls.Add(lc); bar.Controls.Add(optCmbCat); bar.Controls.Add(ls); bar.Controls.Add(optSearch);
            bar.Controls.Add(optAll); bar.Controls.Add(optNone); bar.Controls.Add(optRecommend);
            bar.Controls.Add(optApplyRec);
            bar.Controls.Add(optApply); bar.Controls.Add(optRestore); bar.Controls.Add(optRestoreAll); bar.Controls.Add(optExport); bar.Controls.Add(optRefresh);

            optSummary = new Label();
            optSummary.Dock = DockStyle.Top;
            optSummary.Height = 24;
            optSummary.Padding = new Padding(10, 4, 10, 0);
            optSummary.Text = "勾选=应用优化，取消勾选=还原；每项实时显示当前系统状态。";
            optSummary.ForeColor = Theme.TextGray;

            optGrid = new DataGridView();
            optGrid.Dock = DockStyle.Fill;
            optGrid.AllowUserToAddRows = false; optGrid.AllowUserToDeleteRows = false;
            Theme.Grid(optGrid);
            optGrid.CellContentClick += new DataGridViewCellEventHandler(optGrid_CellContentClick);
            optGrid.CellValueChanged += new DataGridViewCellEventHandler(optGrid_CellValueChanged);
            optGrid.CurrentCellDirtyStateChanged += new EventHandler(optGrid_CurrentCellDirtyStateChanged);
            optGrid.DataError += new DataGridViewDataErrorEventHandler(delegate(object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; e.Cancel = false; });

            DataGridViewCheckBoxColumn c0 = new DataGridViewCheckBoxColumn();
            c0.HeaderText = "选"; c0.Width = 42; c0.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; c0.FillWeight = 5;
            optGrid.Columns.Add(c0);
            AddTextCol(optGrid, "优化项", 34);
            AddTextCol(optGrid, "当前状态", 14);
            AddTextCol(optGrid, "分类", 14);
            AddTextCol(optGrid, "说明", 34);
            DataGridViewCheckBoxColumn ch = new DataGridViewCheckBoxColumn();
            ch.HeaderText = "需管理员"; ch.Width = 70; ch.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; ch.FillWeight = 6; ch.ReadOnly = true;
            optGrid.Columns.Add(ch);

            // Add 顺序决定停靠：bar 最后添加（索引最大）贴最顶，optSummary 其次，optGrid 填充
            tab.Controls.Add(optGrid);
            tab.Controls.Add(optSummary);
            tab.Controls.Add(bar);

            tabs.TabPages.Add(tab);

            // 初始化数据
            InitOptItems();
            InitOptCategories();
            RefreshOptGrid();
            // 状态读取改在 MainForm_Shown 后执行（此时窗口句柄已创建，避免 BeginInvoke 抛异常吞掉后状态永远停在“正在读取”）
        }

        private static void AddTextCol(DataGridView g, string head, float fill)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.HeaderText = head; c.FillWeight = fill; c.ReadOnly = true;
            g.Columns.Add(c);
        }

        // ---------- 注册表路径常量 ----------
        private const string CU_ADV = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        private const string CU_CDM = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
        private const string CU_SEARCH = @"Software\Microsoft\Windows\CurrentVersion\Search";
        private const string CU_PRIV = @"Software\Microsoft\Windows\CurrentVersion\Privacy";
        private const string CU_ADINFO = @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo";
        private const string CU_PERS = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string CU_TIPC = @"Software\Microsoft\Windows\CurrentVersion\Input\TIPC";
        private const string CU_EXPLORER = @"Software\Microsoft\Windows\CurrentVersion\Explorer";
        private const string LM_CLOUD = @"SOFTWARE\Policies\Microsoft\Windows\CloudContent";
        private const string LM_EXPLORER_POL = @"SOFTWARE\Policies\Microsoft\Windows\Explorer";
        private const string LM_WSEARCH_POL = @"SOFTWARE\Policies\Microsoft\Windows\Windows Search";
        private const string LM_DSH = @"SOFTWARE\Policies\Microsoft\Windows\Dsh";
        private const string LM_DC = @"SOFTWARE\Policies\Microsoft\Windows\DataCollection";
        private const string LM_SYSMAIN = @"SYSTEM\CurrentControlSet\Services\SysMain";
        private const string LM_DIAGTRACK = @"SYSTEM\CurrentControlSet\Services\DiagTrack";
        private const string LM_WU = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU";

        private OptItem M(string name, string cat, string desc, bool rec, bool hklm, string sub, string val, int on, int off)
        {
            OptItem it = new OptItem(name, cat, desc);
            it.Regs.Add(new RegSpec(hklm, sub, val, on, off));
            it.Recommended = rec;
            // 涉及 Explorer/任务栏/搜索的需要重启资源管理器
            if (sub == CU_ADV || sub == CU_SEARCH || sub == CU_CDM) it.NeedExplorer = true;
            return it;
        }

        private OptItem MM(string name, string cat, string desc, bool rec, bool explorer, params RegSpec[] specs)
        {
            OptItem it = new OptItem(name, cat, desc);
            it.Regs.AddRange(specs);
            it.Recommended = rec;
            it.NeedExplorer = explorer;
            return it;
        }

        private void InitOptItems()
        {
            optItems.Clear();

            // ====== 广告·小组件（Win10/11，本轮重点）======
            optItems.Add(M("关闭广告ID", CAT_AD, "关闭系统用于投放个性化广告的广告标识，设置→隐私→常规第一项", true, false, CU_ADINFO, "Enabled", 0, 1));
            optItems.Add(M("关闭个性化广告", CAT_AD, "关闭基于诊断数据的个性化体验和广告", true, false, CU_PRIV, "TailoredExperiencesWithDiagnosticDataEnabled", 0, 1));
            optItems.Add(M("关闭开始菜单推荐应用", CAT_AD, "关闭开始菜单里的推荐/推广应用与广告", true, false, CU_CDM, "SubscribedContent-338388Enabled", 0, 1));
            optItems.Add(M("关闭提示技巧和建议", CAT_AD, "关闭设置、系统中弹出的“获取技巧、提示和建议”", true, false, CU_CDM, "SubscribedContent-338389Enabled", 0, 1));
            optItems.Add(M("关闭欢迎体验页面", CAT_AD, "关闭更新后出现的“欢迎体验”介绍动画", true, false, CU_CDM, "SubscribedContent-310093Enabled", 0, 1));
            optItems.Add(MM("关闭设置页面推广", CAT_AD, "关闭设置应用中的推广账户和通知", true, true,
                new RegSpec(false, CU_CDM, "SubscribedContent-338393Enabled", 0, 1),
                new RegSpec(false, CU_CDM, "SubscribedContent-353694Enabled", 0, 1),
                new RegSpec(false, CU_CDM, "SubscribedContent-353696Enabled", 0, 1)));
            optItems.Add(M("禁止自动安装推广应用", CAT_AD, "禁止微软向开始菜单/系统静默安装推广的 UWP 应用", true, false, CU_CDM, "SilentInstalledAppsEnabled", 0, 1));
            optItems.Add(M("关闭系统设置建议", CAT_AD, "关闭系统通知窗格中的建议内容", true, false, CU_CDM, "SystemPaneSuggestionsEnabled", 0, 1));
            optItems.Add(M("关闭资源管理器广告", CAT_AD, "关闭资源管理器里 OneDrive/同步提供商的广告提示", true, false, CU_ADV, "ShowSyncProviderNotifications", 0, 1));
            optItems.Add(MM("彻底关闭系统推送广告", CAT_AD, "组策略级关闭所有消费者功能与推广（最彻底，需管理员，Win10/11）", true, false,
                new RegSpec(true, LM_CLOUD, "DisableWindowsConsumerFeatures", 1, 0),
                new RegSpec(true, LM_CLOUD, "DisableSoftLanding", 1, 0)));
            optItems.Add(MM("关闭锁屏广告与聚焦推广", CAT_AD, "关闭锁屏 Windows 聚焦的推广文字、广告和提示", true, true,
                new RegSpec(false, CU_CDM, "SubscribedContent-338387Enabled", 0, 1),
                new RegSpec(false, CU_CDM, "RotatingLockScreenEnabled", 0, 1),
                new RegSpec(false, CU_CDM, "RotatingLockScreenOverlayEnabled", 0, 1),
                new RegSpec(true, LM_CLOUD, "DisableWindowsSpotlightFeatures", 1, 0)));
            optItems.Add(M("隐藏任务栏小组件", CAT_AD, "Win11 关闭任务栏“小组件”（天气/新闻）按钮；Win10 即“新闻和兴趣”", true, false, CU_ADV, "TaskbarDa", 0, 1));
            optItems.Add(M("隐藏任务栏 Teams 聊天", CAT_AD, "关闭任务栏上的 Microsoft Teams 聊天（Chat）图标", true, false, CU_ADV, "TaskbarMn", 0, 1));
            optItems.Add(M("隐藏任务栏 Copilot 按钮", CAT_AD, "关闭任务栏右侧的 Copilot（微软助手）按钮", true, false, CU_ADV, "ShowCopilotButton", 0, 1));
            optItems.Add(M("隐藏任务视图按钮", CAT_AD, "隐藏任务栏“任务视图”（虚拟桌面）按钮，不影响 Win+Tab 功能", false, false, CU_ADV, "ShowTaskViewButton", 0, 1));
            optItems.Add(M("精简任务栏搜索框", CAT_AD, "把任务栏搜索大框收缩为仅图标（0隐藏/1仅图标/2搜索框，还原=2）", true, false, CU_ADV, "SearchboxTaskbarMode", 1, 2));
            optItems.Add(M("隐藏任务栏人员图标", CAT_AD, "隐藏任务栏上的“人脉/联系人”图标", false, false, CU_ADV, "TaskbarPeopleIcon", 0, 1));
            optItems.Add(MM("关闭搜索的Bing网页结果", CAT_AD, "开始菜单搜索只搜本机，不返回 Bing 网页和广告", true, true,
                new RegSpec(false, CU_SEARCH, "BingSearchEnabled", 0, 1),
                new RegSpec(false, CU_SEARCH, "CortanaConsent", 0, 1)));
            optItems.Add(M("关闭搜索框建议内容", CAT_AD, "组策略关闭搜索框内的广告与最新资讯（需管理员）", true, true, LM_WSEARCH_POL, "DisableSearchBoxSuggestions", 1, 0));
            optItems.Add(M("彻底禁用小组件功能", CAT_AD, "组策略级禁用 Windows 小组件/新闻兴趣（需管理员）", true, false, LM_DSH, "AllowNewsAndInterests", 0, 1));

            // ====== 外观·任务栏 ======
            optItems.Add(M("显示文件扩展名", CAT_LOOK, "显示已知文件的后缀名（.txt/.exe 等），防病毒伪装", true, false, CU_ADV, "HideFileExt", 0, 1));
            optItems.Add(M("显示隐藏文件", CAT_LOOK, "资源管理器显示隐藏文件（还原=隐藏）", false, false, CU_ADV, "Hidden", 1, 2));
            optItems.Add(M("显示空驱动器", CAT_LOOK, "在资源管理器中显示空的 U 盘/盘符", false, false, CU_ADV, "HideDrivesWithNoMedia", 0, 1));
            optItems.Add(M("显示所有文件属性复选框", CAT_LOOK, "显示项目的复选框，方便多选", false, false, CU_ADV, "AutoCheckSelect", 1, 0));
            optItems.Add(M("任务栏时钟显示秒", CAT_LOOK, "任务栏时钟显示到秒（Win10/11）", false, false, CU_ADV, "ShowSecondsInSystemClock", 1, 0));
            optItems.Add(M("任务栏按钮从不合并", CAT_LOOK, "任务栏图标按钮始终显示标签、不合并（2=从不）", false, false, CU_ADV, "TaskbarGlomLevel", 2, 0));
            optItems.Add(M("关闭窗口动画特效", CAT_LOOK, "关闭最小化/最大化动画，低配机更流畅", false, false, CU_ADV, "TaskbarAnimations", 0, 1));
            optItems.Add(M("关闭透明效果", CAT_LOOK, "关闭任务栏和开始菜单的半透明毛玻璃，省资源", false, false, CU_PERS, "EnableTransparency", 0, 1));
            optItems.Add(M("菜单瞬时弹出", CAT_LOOK, "把开始菜单/右键菜单延迟改为 0，反应更快", false, false, @"Control Panel\Desktop", "MenuShowDelay", 0, 400));

            // ====== 性能·服务 ======
            optItems.Add(M("关闭 SysMain 预读取", CAT_PERF, "关闭 SysMain(旧称Superfetch)，老机/SSD 可降磁盘占用", false, true, LM_SYSMAIN, "Start", 4, 2));
            optItems.Add(M("关闭诊断跟踪服务", CAT_PERF, "关闭 DiagTrack 遥测跟踪服务（仍可正常用系统）", true, true, LM_DIAGTRACK, "Start", 4, 2));
            optItems.Add(M("关闭磁盘碎片整理计划", CAT_PERF, "关闭自动碎片整理/SSD 优化计划任务（SSD 意义不大）", false, false, CU_EXPLORER, "NoInstrumentation", 1, 0));
            optItems.Add(M("禁用应用程序兼容性助手", CAT_PERF, "关闭 PCA 弹窗（旧程序兼容性提示），少打扰", false, false, @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags", "DisablePCA", 1, 0));

            // ====== 隐私 ======
            optItems.Add(M("关闭系统遥测数据", CAT_PRIV, "组策略最小化向微软发送诊断/遥测数据（需管理员）", true, true, LM_DC, "AllowTelemetry", 0, 1));
            optItems.Add(M("关闭墨迹书写个性化", CAT_PRIV, "关闭手写笔和键盘输入的云端个性化收集", true, false, CU_TIPC, "Enabled", 0, 1));
            optItems.Add(M("关闭应用启动跟踪", CAT_PRIV, "开始菜单不再跟踪和记录最常用应用（同时去推荐）", false, true, CU_ADV, "Start_TrackProgs", 0, 1));
            optItems.Add(M("关闭广告类应用后台运行", CAT_PRIV, "禁止 UWP 应用在后台联网运行（在设置-后台应用全局关闭）", false, false,
                @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0, 1));

            // ====== 安全 ======
            optItems.Add(M("关闭 SmartScreen 筛选", CAT_SEC, "关闭 Windows 对运行文件的 SmartScreen 拦截（需联网误报时）", false, true,
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled", 0, 1));
            optItems.Add(M("关闭凭据访问警告", CAT_SEC, "关闭打开网络下载文件的“来自其他计算机”拦截", false, false,
                @"Software\Microsoft\Windows\CurrentVersion\Policies\Attachments", "SaveZoneInformation", 1, 0));

            // ====== Edge ======
            optItems.Add(M("关闭 Edge 首次运行向导", CAT_EDGE, "Edge 不再显示首次运行的欢迎/导入设置页", false, false,
                @"Software\Policies\Microsoft\Edge", "HideFirstRunExperience", 1, 0));
            optItems.Add(M("关闭 Edge 桌面搜索栏", CAT_EDGE, "关闭 Edge 在桌面显示的搜索悬浮框", false, false,
                @"Software\Policies\Microsoft\Edge", "WebWidgetAllowed", 0, 1));

            // ====== 系统·更新 ======
            optItems.Add(M("关闭自动更新(仅通知)", CAT_UPDATE, "让 Windows 更新改为下载前通知（AUOptions=2，需管理员，可还原）", false, true, LM_WU, "AUOptions", 2, 0));
            optItems.Add(M("关闭更新后自动重启", CAT_UPDATE, "更新后有用户登录时不自动重启", false, true, LM_WU, "NoAutoRebootWithLoggedOnUsers", 1, 0));
            optItems.Add(M("禁用驱动自动更新", CAT_UPDATE, "防止 Windows 更新自动覆盖你的显卡等驱动", false, true,
                @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1, 0));
            optItems.Add(M("关闭传递优化上传", CAT_UPDATE, "关闭更新向局域网/互联网做 P2P 上传", false, false,
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Config", "DODownloadMode", 0, 1));

            // ====== 电源 ======
            optItems.Add(M("关闭快速启动", CAT_POWER, "双系统/驱动异常时建议关闭（HiberbootEnabled）", true, true,
                @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0, 1));
            optItems.Add(M("关闭 USB 选择性暂停", CAT_POWER, "防止 USB 设备/外接硬盘断电掉线", true, false,
                @"SYSTEM\CurrentControlSet\Control\Power\PowerSettings\2A737441-1930-4402-8D77-B2BEBBA308A3\48e6b7a6-50f5-4782-a5d4-53bb8f07e226", "ACSettingIndex", 0, 1));
        }

        private void InitOptCategories()
        {
            List<string> cats = new List<string> { "全部" };
            HashSet<string> seen = new HashSet<string>();
            foreach (OptItem it in optItems)
            {
                if (!seen.Contains(it.Category)) { seen.Add(it.Category); cats.Add(it.Category); }
            }
            optCmbCat.Items.Clear();
            foreach (string c in cats) optCmbCat.Items.Add(c);
            optCmbCat.SelectedIndex = 0;
        }

        private void RefreshOptGrid()
        {
            if (optGrid == null) return;
            string cat = optCmbCat.SelectedItem as string;
            string kw = optSearch.Text == null ? "" : optSearch.Text.Trim();
            optGrid.Rows.Clear();
            foreach (OptItem it in optItems)
            {
                if (cat != null && cat != "全部" && it.Category != cat) continue;
                if (kw.Length > 0 && it.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    it.Desc.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                int idx = optGrid.Rows.Add();
                DataGridViewRow row = optGrid.Rows[idx];
                row.Tag = it;
                row.Cells[0].Value = it.Checked;
                row.Cells[1].Value = it.Name;
                row.Cells[2].Value = it.Enabled == true ? "已启用" : (it.Enabled == false ? "未启用" : "部分/未知");
                row.Cells[3].Value = it.Category;
                row.Cells[4].Value = it.Desc;
                bool needAdmin = false;
                foreach (RegSpec r in it.Regs) if (r.Hklm) { needAdmin = true; break; }
                row.Cells[5].Value = needAdmin;
                PaintOptState(row, it);
            }
            UpdateOptSummary();
        }

        private void PaintOptState(DataGridViewRow row, OptItem it)
        {
            Color c = it.Enabled == true ? Theme.Ok : (it.Enabled == false ? Color.Gray : Theme.Warn);
            row.Cells[2].Style.ForeColor = c;
            row.Cells[2].Style.Font = Theme.FontBold;
        }

        private void UpdateOptSummary()
        {
            int on = 0, off = 0, unknown = 0;
            foreach (OptItem it in optItems)
            {
                if (it.Enabled == true) on++;
                else if (it.Enabled == false) off++;
                else unknown++;
            }
            int sel = 0;
            foreach (OptItem it in optItems) if (it.Checked) sel++;
            optSummary.Text = string.Format("共 {0} 项：已启用 {1} / 未启用 {2} / 未知 {3}；已勾选 {4} 项待执行。勾选=应用，取消勾选=还原。",
                optItems.Count, on, off, unknown, sel);
        }

        private void optGrid_CurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            if (optGrid.IsCurrentCellDirty && optGrid.CurrentCell.ColumnIndex == 0)
                optGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        }

        private void optGrid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            DataGridViewRow row = optGrid.Rows[e.RowIndex];
            OptItem it = row.Tag as OptItem;
            if (it != null && e.ColumnIndex == 0)
            {
                it.Checked = Convert.ToBoolean(row.Cells[0].Value);
                UpdateOptSummary();
            }
        }

        private void optGrid_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == 0)
            {
                optGrid.BeginEdit(true); optGrid.EndEdit();
            }
        }

        private void SetOptChecked(bool v)
        {
            string cat = optCmbCat.SelectedItem as string;
            string kw = optSearch.Text == null ? "" : optSearch.Text.Trim();
            foreach (OptItem it in optItems)
            {
                if (cat != null && cat != "全部" && it.Category != cat) continue;
                if (kw.Length > 0 && it.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    it.Desc.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                it.Checked = v;
            }
            RefreshOptGrid();
        }

        private void SetOptRecommend()
        {
            foreach (OptItem it in optItems) it.Checked = it.Recommended;
            RefreshOptGrid();
        }

        // 一键应用所有推荐项：勾选推荐项并立即应用
        private void ApplyRecommended_Click(object sender, EventArgs e)
        {
            foreach (OptItem it in optItems) it.Checked = it.Recommended;
            RefreshOptGrid();
            ApplyOpts(true);
        }

        private void RefreshOptStatesAsync()
        {
            optSummary.Text = "正在读取当前系统状态...";
            optSummary.ForeColor = Theme.TextGray;
            Application.DoEvents();
            bool done = false;
            Thread t = new Thread(delegate()
            {
                try
                {
                    foreach (OptItem it in optItems) it.ReadState();
                }
                catch (Exception ex) { Log("读取优化状态失败: " + ex.Message); }
                done = true;
                try
                {
                    optGrid.BeginInvoke((MethodInvoker)delegate
                    {
                        RefreshOptGrid();
                        optSummary.Text = "状态读取完成。勾选=应用优化，取消勾选=还原；每项实时显示当前系统状态。";
                        optSummary.ForeColor = Theme.TextGray;
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
            // 看门狗：15 秒后仍未完成则强制刷新已读部分并提示，避免“正在读取...”永久停留
            Thread wd = new Thread(delegate()
            {
                Thread.Sleep(15000);
                if (done) return; // 读取已完成，不覆盖“完成”提示
                try
                {
                    optGrid.BeginInvoke((MethodInvoker)delegate
                    {
                        RefreshOptGrid();
                        optSummary.Text = "状态读取超时，已显示当前已读部分，可点击“刷新状态”重试。";
                        optSummary.ForeColor = Color.DarkOrange;
                    });
                }
                catch { }
            });
            wd.IsBackground = true;
            wd.Start();
        }

        private void optApply_Click(object sender, EventArgs e) { ApplyOpts(true); }
        private void optRestore_Click(object sender, EventArgs e) { ApplyOpts(false); }

        private void ApplyOpts(bool enable)
        {
            List<OptItem> todo = new List<OptItem>();
            foreach (OptItem it in optItems) if (it.Checked) todo.Add(it);
            if (todo.Count == 0)
            {
                MessageBox.Show("请先勾选要" + (enable ? "应用" : "还原") + "的项目。", App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!Program.IsAdmin())
            {
                bool hasLm = false;
                foreach (OptItem it in todo)
                {
                    foreach (RegSpec r in it.Regs) if (r.Hklm) { hasLm = true; break; }
                }
                if (hasLm)
                    MessageBox.Show("勾选项含“需管理员”的系统级设置，当前非管理员，这些项将失败。\n建议关闭程序后以管理员身份运行。",
                        App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            bool needExplorer = false;
            int ok = 0, fail = 0;
            List<string> errors = new List<string>();
            optSummary.Text = (enable ? "正在应用" : "正在还原") + " " + todo.Count + " 项...";
            foreach (OptItem it in todo)
            {
                string err;
                if (it.Apply(enable, out err)) { ok++; if (it.NeedExplorer) needExplorer = true; }
                else { fail++; errors.Add(it.Name + "：" + err); }
            }
            RefreshOptGrid();
            if (needExplorer)
            {
                if (MessageBox.Show("部分任务栏/搜索/开始菜单设置需要重启资源管理器才能生效。\n是否立即重启？（任务栏会短暂消失再恢复）",
                    App.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    RestartExplorer();
                }
            }
            string msg = string.Format((enable ? "应用" : "还原") + "完成：成功 {0} 项，失败 {1} 项。", ok, fail);
            if (fail > 0) msg += "\n\n失败项：\n" + string.Join("\n", errors.ToArray());
            Log(msg);
            MessageBox.Show(msg, App.AppName, MessageBoxButtons.OK, fail > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        internal void RestartExplorer()
        {
            try
            {
                Log("正在重启资源管理器...");
                foreach (Process pr in Process.GetProcessesByName("explorer"))
                {
                    try { pr.Kill(); } catch { }
                }
                Thread.Sleep(800);
                Process.Start("explorer.exe");
            }
            catch (Exception ex) { Log("重启资源管理器失败: " + ex.Message); }
        }

        // ============ 垃圾清理页 ============
        private CheckedListBox cleanList;
        private readonly List<CleanItem> cleanItems = new List<CleanItem>();
        private Label cleanStat;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, int dwFlags);

        private void BuildCleanTab()
        {
            TabPage tab = new TabPage("垃圾清理");
            tab.UseVisualStyleBackColor = true;
            tab.BackColor = Theme.Page;

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 44;
            bar.Padding = new Padding(8, 6, 8, 6);
            Button bAll = Theme.Button("全选", 60, "auto");
            bAll.Click += new EventHandler(delegate { for (int i = 0; i < cleanList.Items.Count; i++) cleanList.SetItemChecked(i, true); });
            Button bNone = Theme.Button("全不选", 70, "auto");
            bNone.Click += new EventHandler(delegate { for (int i = 0; i < cleanList.Items.Count; i++) cleanList.SetItemChecked(i, false); });
            Button bRec = Theme.Button("推荐项", 70, "ghost");
            bRec.Click += new EventHandler(delegate
            {
                for (int i = 0; i < cleanList.Items.Count; i++)
                {
                    CleanItem ci = cleanList.Items[i] as CleanItem;
                    cleanList.SetItemChecked(i, ci != null && ci.Recommended);
                }
            });
            Button bRun = Theme.Button("开始清理", 90, "accent");
            bRun.Click += new EventHandler(RunClean_Click);
            Button bCleanRec = Theme.Button("一键清理推荐", 100, "accent");
            bCleanRec.Click += new EventHandler(delegate
            {
                for (int i = 0; i < cleanList.Items.Count; i++)
                {
                    CleanItem ci = cleanList.Items[i] as CleanItem;
                    cleanList.SetItemChecked(i, ci != null && ci.Recommended);
                }
                RunClean_Click(bCleanRec, EventArgs.Empty);
            });
            Button bCleanAll = Theme.Button("一键全选清理", 100, "danger");
            bCleanAll.Click += new EventHandler(delegate
            {
                if (MessageBox.Show("将清理所有 " + cleanList.Items.Count + " 项（含不可逆项如 Windows.old），确定？", "一键全选清理",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                for (int i = 0; i < cleanList.Items.Count; i++) cleanList.SetItemChecked(i, true);
                RunClean_Click(bCleanAll, EventArgs.Empty);
            });
            Button bEstimate = Theme.Button("预估大小", 80, "ghost");
            bEstimate.Click += new EventHandler(EstimateSizes_Click);
            bar.Controls.Add(bAll); bar.Controls.Add(bNone); bar.Controls.Add(bRec); bar.Controls.Add(bEstimate); bar.Controls.Add(bCleanRec); bar.Controls.Add(bCleanAll); bar.Controls.Add(bRun);

            cleanStat = new Label();
            cleanStat.Dock = DockStyle.Top;
            cleanStat.Height = 26;
            cleanStat.Padding = new Padding(12, 6, 10, 0);
            cleanStat.ForeColor = Theme.TextGray;
            cleanStat.Text = "安全清理系统垃圾，不会删除个人文档。";

            cleanList = new CheckedListBox();
            cleanList.Dock = DockStyle.Fill;
            cleanList.CheckOnClick = true;
            cleanList.DisplayMember = "Name";
            cleanList.Font = new Font("Microsoft YaHei UI", 9.5F);

            // Add 顺序决定停靠：bar 最后添加（索引最大）贴最顶，cleanStat 其次，cleanList 填充
            tab.Controls.Add(cleanList);
            tab.Controls.Add(cleanStat);
            tab.Controls.Add(bar);
            tabs.TabPages.Add(tab);

            InitCleanItems();
            int recCount = 0;
            foreach (CleanItem ci in cleanItems)
            {
                int idx = cleanList.Items.Add(ci);
                cleanList.SetItemChecked(idx, ci.Recommended);
                if (ci.Recommended) recCount++;
            }
            cleanStat.Text = "共 " + cleanItems.Count + " 项清理，推荐 " + recCount + " 项。安全清理系统垃圾，不会删除个人文档。";
        }

        private void InitCleanItems()
        {
            cleanItems.Clear();
            cleanItems.Add(new CleanItem("用户临时文件", "%TEMP% 临时目录（安装/运行残留）", true,
                delegate() { return CleanDirContents(Path.GetTempPath()); },
                delegate() { return EstimateDir(Path.GetTempPath()); }));
            cleanItems.Add(new CleanItem("系统临时文件", "C:\\Windows\\Temp 系统临时目录", true,
                delegate() { return CleanDirContents(Path.Combine(WindowsDir(), "Temp")); },
                delegate() { return EstimateDir(Path.Combine(WindowsDir(), "Temp")); }));
            cleanItems.Add(new CleanItem("回收站", "清空所有盘符的回收站", true,
                delegate() { EmptyRecycleBin(); return 0; }, null));
            cleanItems.Add(new CleanItem("Windows 更新缓存", "SoftwareDistribution\\Download 已安装更新包残留", true,
                CleanWindowsUpdateCache,
                delegate() { return EstimateDir(Path.Combine(WindowsDir(), "SoftwareDistribution\\Download")); }));
            cleanItems.Add(new CleanItem("预读取 Prefetch", "系统预读取缓存", false,
                delegate() { return CleanDirContents(Path.Combine(WindowsDir(), "Prefetch")); },
                delegate() { return EstimateDir(Path.Combine(WindowsDir(), "Prefetch")); }));
            cleanItems.Add(new CleanItem("缩略图/图标缓存", "资源管理器缩略图缓存，重建后不影响使用", true,
                CleanThumbnailCache,
                delegate()
                {
                    long n = 0;
                    string dir = Path.Combine(LocalAppData(), "Microsoft\\Windows\\Explorer");
                    if (Directory.Exists(dir))
                    {
                        foreach (string f in Directory.GetFiles(dir, "thumbcache_*.db")) { try { n += new FileInfo(f).Length; } catch { } }
                        foreach (string f in Directory.GetFiles(dir, "iconcache_*.db")) { try { n += new FileInfo(f).Length; } catch { } }
                    }
                    return n;
                }));
            cleanItems.Add(new CleanItem("最近打开记录", "开始菜单/资源管理器的最近访问记录", true,
                CleanRecent,
                delegate() { return EstimateDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft\\Windows\\Recent")); }));
            cleanItems.Add(new CleanItem("Windows 错误报告", "WER 错误报告与崩溃转储队列", true,
                delegate()
                {
                    long n = 0;
                    n += CleanDirContents(Path.Combine(ProgramDataDir(), "Microsoft\\Windows\\WER\\ReportQueue"));
                    n += CleanDirContents(Path.Combine(ProgramDataDir(), "Microsoft\\Windows\\WER\\ReportArchive"));
                    n += CleanDirContents(Path.Combine(LocalAppData(), "Microsoft\\Windows\\WER"));
                    return n;
                },
                delegate()
                {
                    long n = 0;
                    n += EstimateDir(Path.Combine(ProgramDataDir(), "Microsoft\\Windows\\WER\\ReportQueue"));
                    n += EstimateDir(Path.Combine(ProgramDataDir(), "Microsoft\\Windows\\WER\\ReportArchive"));
                    n += EstimateDir(Path.Combine(LocalAppData(), "Microsoft\\Windows\\WER"));
                    return n;
                }));
            cleanItems.Add(new CleanItem("内存转储文件", "蓝屏 MEMORY.DMP 和 Minidump", true,
                delegate()
                {
                    long n = 0;
                    n += DeleteFileSafe(Path.Combine(WindowsDir(), "MEMORY.DMP"));
                    n += CleanDirContents(Path.Combine(WindowsDir(), "Minidump"));
                    return n;
                },
                delegate()
                {
                    long n = 0;
                    try { if (File.Exists(Path.Combine(WindowsDir(), "MEMORY.DMP"))) n += new FileInfo(Path.Combine(WindowsDir(), "MEMORY.DMP")).Length; } catch { }
                    n += EstimateDir(Path.Combine(WindowsDir(), "Minidump"));
                    return n;
                }));
            cleanItems.Add(new CleanItem("DirectX 着色器缓存", "DirectX Shader Cache", true,
                delegate() { return CleanDirContents(Path.Combine(LocalAppData(), "D3DSCache")); },
                delegate() { return EstimateDir(Path.Combine(LocalAppData(), "D3DSCache")); }));
            cleanItems.Add(new CleanItem("字体缓存", "字体缓存服务数据（会自动重建）", false,
                CleanFontCache,
                delegate() { return EstimateDir(Path.Combine(WindowsDir(), "ServiceProfiles\\LocalService\\AppData\\Local\\FontCache")); }));
            cleanItems.Add(new CleanItem("传递优化缓存", "Windows 更新 P2P 下载缓存", true,
                delegate()
                {
                    return CleanDirContents(Path.Combine(WindowsDir(), "ServiceProfiles\\NetworkService\\AppData\\Local\\Microsoft\\Windows\\DeliveryOptimization\\Cache"));
                },
                delegate()
                {
                    return EstimateDir(Path.Combine(WindowsDir(), "ServiceProfiles\\NetworkService\\AppData\\Local\\Microsoft\\Windows\\DeliveryOptimization\\Cache"));
                }));
            cleanItems.Add(new CleanItem("Edge 浏览器缓存", "Microsoft Edge 缓存/Cache（不影响收藏/密码）", true,
                delegate() { return CleanBrowserCache("Microsoft\\Edge\\User Data"); },
                delegate() { return EstimateBrowserCache("Microsoft\\Edge\\User Data"); }));
            cleanItems.Add(new CleanItem("Chrome 浏览器缓存", "Google Chrome 缓存（不影响收藏/密码）", true,
                delegate() { return CleanBrowserCache("Google\\Chrome\\User Data"); },
                delegate() { return EstimateBrowserCache("Google\\Chrome\\User Data"); }));
            cleanItems.Add(new CleanItem("剪贴板/临时 INet 缓存", "IE/系统临时 Internet 文件", false,
                delegate() { return CleanDirContents(Path.Combine(LocalAppData(), "Microsoft\\Windows\\INetCache")); },
                delegate() { return EstimateDir(Path.Combine(LocalAppData(), "Microsoft\\Windows\\INetCache")); }));
            cleanItems.Add(new CleanItem("旧系统 Windows.old", "重装后留下的旧系统，体积常达 10GB+，不可逆", false,
                CleanWindowsOld,
                delegate()
                {
                    string old = Path.Combine(Path.GetPathRoot(WindowsDir()), "Windows.old");
                    return Directory.Exists(old) ? EstimateDir(old) : 0;
                }));
        }

        // ---------- 清理前预估 ----------
        private static long EstimateDir(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return 0;
            try { return DirSize(path); } catch { return 0; }
        }

        private static long DirSize(string path)
        {
            long total = 0;
            foreach (string f in Directory.GetFiles(path)) { try { total += new FileInfo(f).Length; } catch { } }
            foreach (string d in Directory.GetDirectories(path)) { try { total += DirSize(d); } catch { } }
            return total;
        }

        private long EstimateBrowserCache(string relativeUserData)
        {
            long n = 0;
            string baseDir = Path.Combine(LocalAppData(), relativeUserData);
            if (!Directory.Exists(baseDir)) return 0;
            foreach (string profile in Directory.GetDirectories(baseDir))
            {
                n += EstimateDir(Path.Combine(profile, "Cache"));
                n += EstimateDir(Path.Combine(profile, "Code Cache"));
                n += EstimateDir(Path.Combine(profile, "GPUCache"));
            }
            return n;
        }

        private void EstimateSizes_Click(object sender, EventArgs e)
        {
            List<string> lines = new List<string>();
            long grand = 0;
            foreach (CleanItem ci in cleanItems)
            {
                long n = ci.Estimate != null ? ci.Estimate() : -1;
                string txt = n > 0 ? Fmt.Size(n) : "不统计/空";
                if (n > 0) grand += n;
                lines.Add(ci.Name.PadRight(18) + "约 " + txt);
            }
            lines.Add(new string('-', 34));
            lines.Add("已勾选合计约 " + (grand > 0 ? Fmt.Size(grand) : "0") + "（仅统计可估算项）");
            new ToolOutputForm("清理预估大小", string.Join(Environment.NewLine, lines.ToArray()), "估算").Show(this);
        }

        private static string WindowsDir() { return Environment.GetFolderPath(Environment.SpecialFolder.Windows); }
        private static string ProgramDataDir() { return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData); }
        private static string LocalAppData() { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }

        private long CleanDirContents(string path)
        {
            long total = 0;
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return 0;
            // 先统计大小（只统计直接子文件，子目录内文件由递归统计，避免 AllDirectories 重复计数）
            try
            {
                foreach (string f in Directory.GetFiles(path))
                {
                    try { total += new FileInfo(f).Length; } catch { }
                }
                foreach (string d in Directory.GetDirectories(path))
                {
                    total += CleanDirContents(d);
                }
            }
            catch { }
            // 再删除（先清文件、再删目录）
            foreach (string f in Directory.GetFiles(path))
            {
                try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } catch { }
            }
            foreach (string d in Directory.GetDirectories(path))
            {
                try { Directory.Delete(d, true); }
                catch
                {
                    // 逐个文件重试
                    foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
                    {
                        try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } catch { }
                    }
                }
            }
            return total;
        }

        private static long DeleteFileSafe(string path)
        {
            try { if (File.Exists(path)) { long n = new FileInfo(path).Length; File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); return n; } }
            catch { }
            return 0;
        }

        private void EmptyRecycleBin()
        {
            try { SHEmptyRecycleBin(IntPtr.Zero, null, 7); } catch { }
        }

        private long CleanWindowsUpdateCache()
        {
            try { RunProcessWait("net.exe", "stop wuauserv", true, 60000); } catch { }
            long n = CleanDirContents(Path.Combine(WindowsDir(), "SoftwareDistribution\\Download"));
            try { RunProcessWait("net.exe", "start wuauserv", true, 60000); } catch { }
            return n;
        }

        private long CleanThumbnailCache()
        {
            long n = 0;
            string dir = Path.Combine(LocalAppData(), "Microsoft\\Windows\\Explorer");
            if (Directory.Exists(dir))
            {
                foreach (string f in Directory.GetFiles(dir, "thumbcache_*.db"))
                    n += DeleteFileSafe(f);
                foreach (string f in Directory.GetFiles(dir, "iconcache_*.db"))
                    n += DeleteFileSafe(f);
            }
            return n;
        }

        private long CleanRecent()
        {
            long n = CleanDirContents(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft\\Windows\\Recent"));
            try { Registry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\WordWheelQuery", "", "", RegistryValueKind.String); }
            catch { }
            return n;
        }

        private long CleanFontCache()
        {
            try { RunProcessWait("net.exe", "stop FontCache", true, 60000); } catch { }
            long n = CleanDirContents(Path.Combine(WindowsDir(), "ServiceProfiles\\LocalService\\AppData\\Local\\FontCache"));
            try { RunProcessWait("net.exe", "start FontCache", true, 60000); } catch { }
            return n;
        }

        private long CleanBrowserCache(string relativeUserData)
        {
            long n = 0;
            string baseDir = Path.Combine(LocalAppData(), relativeUserData);
            if (!Directory.Exists(baseDir)) return 0;
            foreach (string profile in Directory.GetDirectories(baseDir))
            {
                n += CleanDirContents(Path.Combine(profile, "Cache"));
                n += CleanDirContents(Path.Combine(profile, "Code Cache"));
                n += CleanDirContents(Path.Combine(profile, "GPUCache"));
            }
            return n;
        }

        private long CleanWindowsOld()
        {
            string old = Path.Combine(Path.GetPathRoot(WindowsDir()), "Windows.old");
            if (!Directory.Exists(old)) { Log("未发现 Windows.old"); return 0; }
            if (MessageBox.Show("确认彻底删除旧系统 Windows.old？此操作不可逆！", "警告",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return 0;
            try
            {
                long n = 0;
                try { foreach (string f in Directory.GetFiles(old, "*", SearchOption.AllDirectories)) n += new FileInfo(f).Length; } catch { }
                RunProcessWait("takeown.exe", "/F \"" + old + "\" /R /D Y", true, 10 * 60 * 1000);
                RunProcessWait("icacls.exe", "\"" + old + "\" /grant administrators:F /T", true, 10 * 60 * 1000);
                try { Directory.Delete(old, true); } catch { }
                if (!Directory.Exists(old)) { Log("Windows.old 已删除"); return n; }
                Log("部分文件被占用，建议用系统“磁盘清理→清理系统文件→以前的Windows安装”");
                return n;
            }
            catch (Exception ex) { Log("清理 Windows.old 失败: " + ex.Message); return 0; }
        }

        private void RunClean_Click(object sender, EventArgs e)
        {
            List<CleanItem> todo = new List<CleanItem>();
            foreach (object o in cleanList.CheckedItems)
            {
                CleanItem ci = o as CleanItem;
                if (ci != null) todo.Add(ci);
            }
            if (todo.Count == 0) { MessageBox.Show("请先勾选要清理的项目。", App.AppName); return; }
            Button b = sender as Button;
            if (b != null) b.Enabled = false;
            cleanStat.Text = "清理中...";
            Thread t = new Thread(delegate()
            {
                long total = 0;
                int done = 0;
                // 清理前可用空间
                long freeBefore = 0;
                try
                {
                    string sysRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
                    foreach (System.IO.DriveInfo d in System.IO.DriveInfo.GetDrives())
                        if (d.IsReady && d.DriveType == System.IO.DriveType.Fixed && d.Name == sysRoot)
                            freeBefore = d.AvailableFreeSpace;
                }
                catch { }
                foreach (CleanItem ci in todo)
                {
                    try
                    {
                        UpdateCleanText("正在清理：" + ci.Name + " ...");
                        long n = ci.Clean();
                        total += n;
                        done++;
                        Log("已清理：" + ci.Name + (n > 0 ? "（约 " + FormatSize(n) + "）" : ""));
                    }
                    catch (Exception ex) { Log("清理失败 " + ci.Name + "：" + ex.Message); }
                }
                // 清理后可用空间
                long freeAfter = 0;
                try
                {
                    string sysRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
                    foreach (System.IO.DriveInfo d in System.IO.DriveInfo.GetDrives())
                        if (d.IsReady && d.DriveType == System.IO.DriveType.Fixed && d.Name == sysRoot)
                            freeAfter = d.AvailableFreeSpace;
                }
                catch { }
                long actualFreed = freeAfter - freeBefore;
                string msg = string.Format("清理完成，共 {0} 项。\n", done);
                if (total > 0) msg += "统计释放约 " + FormatSize(total) + "。\n";
                if (actualFreed > 0) msg += "系统盘可用空间增加 " + FormatSize(actualFreed) + "（" + FormatSize(freeBefore) + " → " + FormatSize(freeAfter) + "）。\n";
                else if (actualFreed < 0) msg += "系统盘可用空间减少 " + FormatSize(-actualFreed) + "（部分文件被占用未释放）。\n";
                msg += "部分项不统计大小。";
                UpdateCleanText(msg);
                Log(msg);
                try { cleanStat.BeginInvoke((MethodInvoker)delegate
                {
                    if (b != null) b.Enabled = true;
                    MessageBox.Show(msg, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }); } catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void UpdateCleanText(string text)
        {
            try { cleanStat.BeginInvoke((MethodInvoker)delegate { cleanStat.Text = text; }); } catch { }
        }

        // ============ 应用管理页（Appx） ============
        private DataGridView appxGrid;
        private readonly List<AppxPackage> appxList = new List<AppxPackage>();
        private Label appxStat;
        private TextBox appxSearch;

        // 推荐卸载的预装应用（名称匹配）
        private static readonly string[] AppxRecommend = new string[] {
            "Microsoft.BingNews","Microsoft.BingWeather","Microsoft.BingFinance","Microsoft.BingSports",
            "Microsoft.GetHelp","Microsoft.Getstarted","Microsoft.MicrosoftOfficeHub","Microsoft.MicrosoftSolitaireCollection",
            "Microsoft.People","Microsoft.SkypeApp","Microsoft.WindowsAlarms","Microsoft.WindowsFeedbackHub",
            "Microsoft.WindowsMaps","Microsoft.WindowsSoundRecorder","Microsoft.XboxApp","Microsoft.XboxGamingOverlay",
            "Microsoft.Xbox.TCUI","Microsoft.XboxGameOverlay","Microsoft.XboxSpeechToTextOverlay","Microsoft.YourPhone",
            "Microsoft.ZuneMusic","Microsoft.ZuneVideo","Microsoft.MixedReality.Portal","Microsoft.OneConnect",
            "Microsoft.Wallet","Microsoft.WindowsCommunicationsApps","Microsoft.PowerAutomateDesktop","MicrosoftTeams",
            "Microsoft.Advertising.Xaml","Microsoft.GamingApp","Microsoft.Messaging","Microsoft.Microsoft3DViewer",
            "Microsoft.Print3D","Microsoft.3DBuilder","Microsoft.GetHelp"
        };

        private void BuildAppxTab()
        {
            TabPage tab = new TabPage("应用管理");
            tab.UseVisualStyleBackColor = true;
            tab.BackColor = Theme.Page;

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 44;
            bar.Padding = new Padding(8, 6, 8, 6);
            Button bRefresh = Theme.Button("重新加载", 90, "auto");
            bRefresh.Click += new EventHandler(delegate { LoadAppxAsync(); });
            Button bRec = Theme.Button("勾选推荐卸载", 110, "ghost");
            bRec.Click += new EventHandler(delegate
            {
                foreach (DataGridViewRow row in appxGrid.Rows)
                {
                    AppxPackage p = row.Tag as AppxPackage;
                    if (p != null) row.Cells[0].Value = p.Recommend;
                }
            });
            Button bRecUninst = Theme.Button("一键卸载推荐项", 120, "danger");
            bRecUninst.Click += new EventHandler(UninstallRecommended_Click);
            Button bUninstall = Theme.Button("卸载勾选项", 110, "danger");
            bUninstall.Click += new EventHandler(UninstallAppx_Click);
            Label lf = new Label(); lf.Text = "搜索:"; lf.AutoSize = true; lf.Margin = new Padding(12, 8, 2, 0);
            appxSearch = new TextBox(); appxSearch.Width = 150; appxSearch.Margin = new Padding(0, 4, 6, 0);
            appxSearch.TextChanged += new EventHandler(delegate { RenderAppxGrid(); });
            bar.Controls.Add(bRefresh); bar.Controls.Add(bRec); bar.Controls.Add(bRecUninst); bar.Controls.Add(bUninstall);
            bar.Controls.Add(lf); bar.Controls.Add(appxSearch);

            appxStat = new Label();
            appxStat.Dock = DockStyle.Top;
            appxStat.Height = 26;
            appxStat.Padding = new Padding(12, 6, 10, 0);
            appxStat.ForeColor = Theme.TextGray;
            appxStat.Text = "管理 Windows 预装应用（Appx/UWP）。仅 Win10/11 支持；Win7/8 无此功能。卸载前请确认不影响使用。";

            appxGrid = new DataGridView();
            appxGrid.Dock = DockStyle.Fill;
            appxGrid.AllowUserToAddRows = false; appxGrid.AllowUserToDeleteRows = false;
            Theme.Grid(appxGrid);
            appxGrid.CellContentClick += new DataGridViewCellEventHandler(appxGrid_CellContentClick);
            appxGrid.CurrentCellDirtyStateChanged += new EventHandler(appxGrid_CurrentCellDirtyStateChanged);
            appxGrid.DataError += new DataGridViewDataErrorEventHandler(delegate(object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; e.Cancel = false; });
            DataGridViewCheckBoxColumn ac = new DataGridViewCheckBoxColumn();
            ac.HeaderText = "选"; ac.Width = 42; ac.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            appxGrid.Columns.Add(ac);
            AddTextCol(appxGrid, "应用名称", 34);
            AddTextCol(appxGrid, "发布者", 24);
            DataGridViewTextBoxColumn af = new DataGridViewTextBoxColumn();
            af.HeaderText = "包全名"; af.FillWeight = 42; af.ReadOnly = true;
            appxGrid.Columns.Add(af);

            // Add 顺序决定停靠：bar 最后添加（索引最大）贴最顶，appxStat 其次，appxGrid 填充
            tab.Controls.Add(appxGrid);
            tab.Controls.Add(appxStat);
            tab.Controls.Add(bar);
            tabs.TabPages.Add(tab);
            // Appx 读取改在 MainForm_Shown 后执行（同上，避免构造期 BeginInvoke 抛异常）
        }

        private void appxGrid_CurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            if (appxGrid.IsCurrentCellDirty && appxGrid.CurrentCell.ColumnIndex == 0)
                appxGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        }

        private void appxGrid_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == 0) { appxGrid.BeginEdit(true); appxGrid.EndEdit(); }
        }

        private void LoadAppxAsync()
        {
            appxStat.Text = "正在读取已安装的 Appx 应用...";
            appxGrid.Rows.Clear();
            appxList.Clear();
            Application.DoEvents();
            Thread t = new Thread(delegate()
            {
                List<AppxPackage> result = new List<AppxPackage>();
                string failMsg = null;
                try
                {
                    string outp = RunPs("Get-AppxPackage | ForEach-Object { $_.Name + '|' + $_.Publisher + '|' + $_.PackageFullName }");
                    if (outp.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
                    {
                        failMsg = outp;
                    }
                    else
                    {
                        using (StringReader sr = new StringReader(outp))
                        {
                            string line;
                            while ((line = sr.ReadLine()) != null)
                            {
                                line = line.Trim();
                                if (line.Length == 0 || line.StartsWith("Get-AppxPackage") || line.Contains("not recognized") || line.Contains("无法将") || line.Contains("Error"))
                                    continue;
                                string[] parts = line.Split('|');
                                if (parts.Length < 3) continue;
                                AppxPackage p = new AppxPackage();
                                p.Name = parts[0].Trim();
                                p.Publisher = parts[1].Trim();
                                p.FullName = parts[2].Trim();
                                if (p.Name.Length == 0) continue;
                                foreach (string r in AppxRecommend)
                            {
                                if (p.Name.IndexOf(r, StringComparison.OrdinalIgnoreCase) >= 0) { p.Recommend = true; break; }
                            }
                            result.Add(p);
                        }
                    }
                    }
                }
                catch (Exception ex)
                {
                    Log("读取 Appx 失败: " + ex.Message);
                    failMsg = ex.Message;
                }
                appxList.AddRange(result);
                try
                {
                    appxGrid.BeginInvoke((MethodInvoker)delegate
                    {
                        RenderAppxGrid();
                        if (failMsg != null)
                            appxStat.Text = "读取失败：" + failMsg + "（可点击“重新加载”重试）";
                        else
                        {
                            int recCount = 0;
                            foreach (AppxPackage p in appxList) if (p.Recommend) recCount++;
                            appxStat.Text = "共 " + appxList.Count + " 个 Appx 应用，其中 " + recCount + " 个推荐卸载。卸载系统组件有风险，建议只卸载明确认识的应用。";
                        }
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        // 按搜索词过滤渲染 Appx 列表
        private void RenderAppxGrid()
        {
            if (appxGrid == null) return;
            string kw = appxSearch == null ? "" : (appxSearch.Text ?? "").Trim();
            appxGrid.Rows.Clear();
            foreach (AppxPackage p in appxList)
            {
                if (kw.Length > 0 &&
                    p.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    p.Publisher.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0) continue;
                int idx = appxGrid.Rows.Add();
                appxGrid.Rows[idx].Tag = p;
                appxGrid.Rows[idx].Cells[0].Value = false;
                appxGrid.Rows[idx].Cells[1].Value = p.Name;
                appxGrid.Rows[idx].Cells[2].Value = p.Publisher;
                appxGrid.Rows[idx].Cells[3].Value = p.FullName;
            }
        }

        // PowerShell 命令（统一走 Proc.Capture：UTF8 输出 + 30 秒超时保护）
        private string RunPs(string command)
        {
            string wrapped = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + command.Replace("\"", "\\\"") + "\"";
            return Proc.Capture("powershell.exe", wrapped, 30000, Proc.Utf8, null);
        }

        // 一键卸载所有推荐卸载项（跳过关键系统应用）
        private void UninstallRecommended_Click(object sender, EventArgs e)
        {
            int rec = 0, critical = 0;
            foreach (DataGridViewRow row in appxGrid.Rows)
            {
                AppxPackage p = row.Tag as AppxPackage;
                if (p != null && p.Recommend)
                {
                    rec++;
                    if (IsCriticalAppx(p.Name)) critical++;
                }
            }
            if (rec == 0) { MessageBox.Show("没有推荐卸载的应用（请先重新加载列表）。", App.AppName); return; }
            if (MessageBox.Show("将卸载 " + rec + " 个推荐项（其中 " + critical + " 个为系统关键应用）。\n" +
                "关键应用若确认卸载需再次确认；其余直接卸载。是否继续？",
                "一键卸载推荐项", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            // 勾选全部推荐项
            foreach (DataGridViewRow row in appxGrid.Rows)
            {
                AppxPackage p = row.Tag as AppxPackage;
                if (p != null && p.Recommend) row.Cells[0].Value = true;
            }
            UninstallAppx_Click(sender, e);
        }

        // 系统关键应用：卸载可能破坏系统功能（开始菜单/商店/安全中心等），需二次强警告
        private static readonly string[] CriticalAppxPrefixes = new string[] {
            "Microsoft.Windows.StartMenuExperienceHost", "Microsoft.Windows.ShellExperienceHost",
            "Microsoft.WindowsStore", "Microsoft.Windows.SecHealthUI", "Microsoft.Windows.ShellExperienceHost",
            "Microsoft.StorePurchaseApp", "Microsoft.AAD.BrokerPlugin", "Microsoft.Windows.Cortana",
            "Microsoft.LockApp", "Microsoft.Windows.ParentalControls", "Microsoft.XboxGameCallableUI",
            "Microsoft.Windows.Apprep.ChxApp", "Microsoft.MicrosoftEdge", "Microsoft.Windows.ContentDeliveryManager"
        };

        private static bool IsCriticalAppx(string name)
        {
            string n = name.ToLowerInvariant();
            foreach (string p in CriticalAppxPrefixes)
                if (n.StartsWith(p.ToLowerInvariant())) return true;
            return false;
        }

        private void UninstallAppx_Click(object sender, EventArgs e)
        {
            List<AppxPackage> todo = new List<AppxPackage>();
            foreach (DataGridViewRow row in appxGrid.Rows)
            {
                if (Convert.IsDBNull(row.Cells[0].Value) || row.Cells[0].Value == null) continue;
                if (Convert.ToBoolean(row.Cells[0].Value))
                {
                    AppxPackage p = row.Tag as AppxPackage;
                    if (p != null) todo.Add(p);
                }
            }
            if (todo.Count == 0) { MessageBox.Show("请先勾选要卸载的应用。", App.AppName); return; }
            // 关键系统应用单独强警告
            List<AppxPackage> critical = new List<AppxPackage>();
            List<AppxPackage> normal = new List<AppxPackage>();
            foreach (AppxPackage p in todo)
            {
                if (IsCriticalAppx(p.Name)) critical.Add(p); else normal.Add(p);
            }
            if (critical.Count > 0)
            {
                string names = "";
                foreach (AppxPackage p in critical) names += "  · " + p.Name + "\n";
                if (MessageBox.Show("以下为系统关键应用，卸载后可能破坏开始菜单、Microsoft 商店、Windows 安全中心等功能：\n\n" +
                    names + "\n确定要继续卸载这些关键应用吗？建议取消勾选。",
                    "关键应用警告", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                {
                    todo = normal; // 用户选择跳过关键项
                }
            }
            if (todo.Count == 0) { MessageBox.Show("没有要卸载的应用。", App.AppName); return; }
            if (MessageBox.Show("确认卸载选中的 " + todo.Count + " 个应用？部分系统组件卸载后可能影响功能。", "确认卸载",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            Thread t = new Thread(delegate()
            {
                int ok = 0, fail = 0;
                foreach (AppxPackage p in todo)
                {
                    try
                    {
                        UpdateAppxText("正在卸载：" + p.Name);
                        string outp = RunPs("Get-AppxPackage -Name '" + p.Name.Replace("'", "''") + "' | Remove-AppxPackage -ErrorAction SilentlyContinue; if ($?) { 'OK' } else { 'FAIL' }");
                        if (outp.Contains("OK")) { ok++; Log("已卸载: " + p.Name); }
                        else { fail++; Log("卸载失败: " + p.Name); }
                    }
                    catch { fail++; }
                }
                string msg = string.Format("卸载完成：成功 {0}，失败 {1}。部分应用将在重启后彻底消失。", ok, fail);
                Log(msg);
                try { appxGrid.BeginInvoke((MethodInvoker)delegate
                {
                    MessageBox.Show(msg, App.AppName, MessageBoxButtons.OK, fail > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                    LoadAppxAsync();
                }); } catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void UpdateAppxText(string text)
        {
            try { appxStat.BeginInvoke((MethodInvoker)delegate { appxStat.Text = text; }); } catch { }
        }
    }
}
