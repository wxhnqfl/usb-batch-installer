using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.VisualBasic;

namespace BatchInstaller
{
    // 通用命令输出窗口
    internal class ToolOutputForm : Form
    {
        private readonly TextBox txt;
        private readonly string cmdText;
        private readonly string allText;   // 完整原始内容（过滤时用于恢复）
        public ToolOutputForm(string title, string content, string cmd)
        {
            Text = title;
            cmdText = cmd;
            allText = content ?? "";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(820, 560);
            MinimumSize = new Size(600, 400);
            BackColor = Theme.Page;
            Font = Theme.FontUi;

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 44;
            bar.Padding = new Padding(8, 6, 8, 6);
            Button bCopy = Theme.Button("复制全部", 90, "auto");
            bCopy.Click += new EventHandler(delegate { try { Clipboard.SetText(txt.Text); } catch { } });
            Button bSave = Theme.Button("另存为", 90, "auto");
            bSave.Click += new EventHandler(delegate
            {
                using (SaveFileDialog sfd = new SaveFileDialog())
                {
                    sfd.FileName = title + ".txt";
                    sfd.Filter = "文本文件|*.txt";
                    if (sfd.ShowDialog() == DialogResult.OK) File.WriteAllText(sfd.FileName, txt.Text, Encoding.UTF8);
                }
            });
            Button bClose = Theme.Button("关闭", 90, "auto");
            bClose.Click += new EventHandler(delegate { Close(); });
            // 查找过滤：长输出（事件日志/WiFi 密码等）按关键字显示匹配行
            Label lf = new Label(); lf.Text = "查找:"; lf.AutoSize = true; lf.Margin = new Padding(12, 8, 2, 0);
            TextBox findBox = new TextBox();
            findBox.Width = 140; findBox.Margin = new Padding(0, 4, 4, 0);
            findBox.TextChanged += new EventHandler(delegate { ApplyFind(findBox.Text); });
            Button bShowAll = Theme.Button("显示全部", 80, "ghost");
            bShowAll.Click += new EventHandler(delegate { txt.Text = allText; txt.SelectionStart = 0; });
            bar.Controls.Add(bCopy); bar.Controls.Add(bSave); bar.Controls.Add(bShowAll);
            bar.Controls.Add(lf); bar.Controls.Add(findBox); bar.Controls.Add(bClose);

            txt = new TextBox();
            txt.Multiline = true;
            txt.Dock = DockStyle.Fill;
            txt.ScrollBars = ScrollBars.Both;
            txt.WordWrap = false;
            txt.ReadOnly = true;
            txt.BackColor = Color.FromArgb(0x1E, 0x1E, 0x1E);
            txt.ForeColor = Color.FromArgb(0xDD, 0xDD, 0xDD);
            txt.Font = new Font("Consolas", 9F);
            txt.Text = allText;

            Controls.Add(txt);
            Controls.Add(bar);
        }

        // 按关键字过滤显示行（不区分大小写；空关键字显示全部）
        private void ApplyFind(string keyword)
        {
            if (txt == null) return;
            string kw = (keyword ?? "").Trim();
            if (kw.Length == 0) { txt.Text = allText; return; }
            List<string> kept = new List<string>();
            foreach (string ln in allText.Split('\n'))
                if (ln.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0) kept.Add(ln);
            txt.Text = string.Join("\n", kept.ToArray());
            if (kept.Count == 0) txt.Text = "（无匹配行）";
        }
    }

    partial class MainForm
    {
        // ============ 通用命令捕获（统一走 Proc.Capture：GBK/936 兼容中文系统 + 超时保护）============
        internal string RunCmdCapture(string file, string args)
        {
            return RunCmdCapture(file, args, 120000);
        }

        internal string RunCmdCapture(string file, string args, int timeoutMs)
        {
            return Proc.Capture(file, args, timeoutMs, null, Environment.GetFolderPath(Environment.SpecialFolder.System));
        }

        internal string RunPsCapture(string ps)
        {
            string wrapped = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + ps.Replace("\"", "\\\"") + "\"";
            return Proc.Capture("powershell.exe", wrapped, 120000, Proc.Utf8, null);
        }

        // 注册表辅助
        internal static int RegGetDword(bool hklm, string sub, string name, int def)
        {
            try
            {
                RegistryKey b = hklm ? Registry.LocalMachine : Registry.CurrentUser;
                using (RegistryKey k = b.OpenSubKey(sub))
                {
                    if (k == null) return def;
                    object v = k.GetValue(name);
                    if (v == null) return def;
                    return Convert.ToInt32(v);
                }
            }
            catch { return def; }
        }

        internal static bool RegSetDword(bool hklm, string sub, string name, int value)
        {
            try
            {
                RegistryKey b = hklm ? Registry.LocalMachine : Registry.CurrentUser;
                using (RegistryKey k = b.CreateSubKey(sub))
                {
                    if (k == null) return false;
                    k.SetValue(name, value, RegistryValueKind.DWord);
                    return true;
                }
            }
            catch { return false; }
        }

        // ============ 装机工具页 ============
        private Panel toolHost;
        private readonly List<GroupBox> toolGroups = new List<GroupBox>();

        private void BuildToolsTab()
        {
            TabPage tab = new TabPage("装机工具");
            tab.UseVisualStyleBackColor = true;
            tab.BackColor = Theme.Page;
            tab.AutoScroll = true;

            toolHost = new Panel();
            toolHost.Dock = DockStyle.Top;
            toolHost.AutoSize = true;
            toolHost.AutoSizeMode = AutoSizeMode.GrowAndShrink;

            Label head = new Label();
            head.Text = "装机常用工具：均调用 Windows 内置能力，无第三方依赖；涉及系统级操作的项目会在执行前二次确认。";
            head.AutoSize = true;
            head.Location = new Point(12, 10);
            toolHost.Controls.Add(head);

            toolGroups.Clear();
            GroupBox gbSys = MakeToolGroup("系统与安全");
            AddToolCard(gbSys, "创建系统还原点", "装软件/优化前先建还原点，出问题可一键回退", delegate { ToolCreateRestorePoint(); });
            AddToolCard(gbSys, "启动项管理", "查看/删除开机自启项，删除前自动备份到回收站", delegate { new StartupForm().Show(this); });
            AddToolCard(gbSys, "时间同步", "NTP 服务器测速与偏差检测，一键校准系统时间", delegate { ToolTimeSync(); });
            AddToolCard(gbSys, "装机常用设置", "管理员/休眠/快速启动/扩展名/电源/远程桌面等一键设置", delegate { new SystemSetupForm(this).Show(this); });
            AddToolCard(gbSys, "Windows 功能管理", ".NET 3.5/DirectPlay/SMB1/Hyper-V/WSL/沙盒", delegate { new WinFeatureForm().Show(this); });
            AddToolCard(gbSys, "系统日志查看", "近 3 天系统严重错误与蓝屏(BugCheck)记录，装机后排障用", delegate { ToolEventLog(); });
            AddToolCard(gbSys, "Defender 排除项", "把本工具目录加入 Windows Defender 排除，装机时防误报拦截", delegate { ToolDefenderExclusion(); });
            AddToolCard(gbSys, "系统环境体检", "一键汇总：系统/运行库/驱动/磁盘空间/外网连通，装机后快速体检", delegate { ToolSystemCheck(); });
            AddToolCard(gbSys, "系统激活状态", "查看 Windows/Office 激活状态与到期时间", delegate { ToolActivationStatus(); });
            AddToolCard(gbSys, "服务管理", "查看/启动/停止/重启 Windows 服务，搜索过滤", delegate { new ServiceManagerForm().Show(this); });
            AddToolCard(gbSys, "环境变量编辑器", "查看/编辑系统 Path、用户 Path，一键添加目录", delegate { new EnvVarForm().Show(this); });

            GroupBox gbNet = MakeToolGroup("网络工具");
            AddToolCard(gbNet, "WiFi 密码查看", "列出本机保存过的 WiFi 名称和密码（netsh）", delegate { ToolWifi(); });
            AddToolCard(gbNet, "端口占用查看", "TCP/UDP 端口监听与对应进程，可按端口/进程过滤", delegate { new PortsForm().Show(this); });
            AddToolCard(gbNet, "Hosts 编辑器", "可视化编辑系统 Hosts，一键保存并刷新 DNS 缓存", delegate { new HostsForm().Show(this); });
            AddToolCard(gbNet, "网络诊断", "DNS/IP/网关连通测试 + ping 多目标 + 网速估算", delegate { ToolNetDiag(); });

            GroupBox gbHw = MakeToolGroup("验机与硬件");
            AddToolCard(gbHw, "屏幕坏点检测", "全屏黑/白/红/绿/蓝纯色，点击切换，ESC 退出", delegate { new DeadPixelForm().Show(); });
            AddToolCard(gbHw, "键盘按键测试", "逐个按下按键，检查是否有失灵/串键，ESC 退出", delegate { new KeyboardTestForm().Show(); });
            AddToolCard(gbHw, "磁盘健康检测", "硬盘型号、容量、SMART 状态、故障预测、可靠性数据", delegate { ToolDiskHealth(); });

            GroupBox gbDisk = MakeToolGroup("磁盘与迁移");
            AddToolCard(gbDisk, "磁盘优化/TRIM", "对机械盘碎片整理、SSD 发送 TRIM，支持分析", delegate { ToolDefrag(); });
            AddToolCard(gbDisk, "用户文件夹转移", "桌面/文档/下载/图片/视频/音乐迁移到 D 盘等", delegate { new FolderMoveForm(this).Show(this); });

            GroupBox gbDisp = MakeToolGroup("显示设置");
            AddToolCard(gbDisp, "屏幕刷新率设置", "枚举显示器支持的刷新率，一键切换", delegate { new RefreshRateForm(this).Show(this); });

            GroupBox[] groups = new GroupBox[] { gbSys, gbNet, gbHw, gbDisk, gbDisp };
            foreach (GroupBox g in groups)
            {
                toolHost.Controls.Add(g);
                toolGroups.Add(g);
            }

            tab.Controls.Add(toolHost);
            tabs.TabPages.Add(tab);

            // 宽度变化时重新排版（卡片在窄窗口自动降为 2 列，避免裁切）
            toolHost.Resize += new EventHandler(delegate { RelayoutTools(); });
            tab.Resize += new EventHandler(delegate { RelayoutTools(); });
            // 首次排版在 MainForm_Load 中调用（构造期间窗口句柄尚未创建，不能 BeginInvoke）
        }

        private GroupBox MakeToolGroup(string title)
        {
            GroupBox gb = new GroupBox();
            gb.Text = title;
            gb.Size = new Size(1020, 100);
            gb.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            gb.ForeColor = Theme.TextDark;
            return gb;
        }

        private void AddToolCard(GroupBox parent, string title, string desc, MethodInvoker onClick)
        {
            Panel card = new Panel();
            card.Size = new Size(316, 64);
            card.BackColor = Theme.Card;
            card.BorderStyle = BorderStyle.FixedSingle;
            card.Cursor = Cursors.Hand;

            Label t = new Label();
            t.Text = title;
            t.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            t.AutoSize = true;
            t.Location = new Point(10, 6);
            t.ForeColor = Theme.Accent;
            card.Controls.Add(t);
            Label d = new Label();
            d.Text = desc;
            d.AutoSize = false;
            d.Location = new Point(10, 30);
            d.Size = new Size(294, 28);
            d.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            d.ForeColor = Theme.TextGray;
            d.Font = new Font("Microsoft YaHei UI", 8.5F);
            card.Controls.Add(d);

            card.Click += new EventHandler(delegate { try { onClick(); } catch (Exception ex) { MessageBox.Show(ex.Message, App.AppName); } });
            foreach (Control c in card.Controls)
            {
                c.Click += new EventHandler(delegate { try { onClick(); } catch (Exception ex) { MessageBox.Show(ex.Message, App.AppName); } });
                c.Cursor = Cursors.Hand;
            }
            parent.Controls.Add(card);
        }

        // 装机工具页自适应排版：分组宽度跟随窗口，卡片按可用宽度自动 1~3 列
        private void RelayoutTools()
        {
            if (toolHost == null || toolGroups.Count == 0) return;
            int w = toolHost.ClientSize.Width;
            if (w <= 0) return;
            const int cardH = 64, gapX = 14, gapY = 8, padX = 14, cardMinW = 316;
            int groupLeft = 10;
            int groupWidth = w - groupLeft * 2;
            if (groupWidth < cardMinW + 28) groupWidth = cardMinW + 28;

            int top = 36;
            foreach (GroupBox g in toolGroups)
            {
                List<Panel> cards = new List<Panel>();
                foreach (Control c in g.Controls) if (c is Panel) cards.Add((Panel)c);
                // 依据可用宽度计算列数（最多 3 列）
                int cols = (groupWidth - padX * 2 + gapX) / (cardMinW + gapX);
                if (cols < 1) cols = 1;
                if (cols > 3) cols = 3;
                int rows = (cards.Count + cols - 1) / cols;
                int cardWidth = (groupWidth - padX * 2 - gapX * (cols - 1)) / cols;
                int gHeight = 26 + rows * (cardH + gapY) + 12;
                g.Location = new Point(groupLeft, top);
                g.Size = new Size(groupWidth, gHeight);
                for (int i = 0; i < cards.Count; i++)
                {
                    int col = i % cols;
                    int row = i / cols;
                    cards[i].Location = new Point(padX + col * (cardWidth + gapX), 26 + row * (cardH + gapY));
                    cards[i].Size = new Size(cardWidth, cardH);
                }
                top += gHeight + 12;
            }
        }

        // ============ 简单工具动作 ============
        private void ToolCreateRestorePoint()
        {
            if (MessageBox.Show("将创建一个系统还原点（需要管理员权限，且系统保护需已开启）。\n是否继续？", "创建系统还原点",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Thread t = new Thread(delegate()
            {
                Log("正在创建系统还原点...");
                // 先开启系统保护并设置频率
                RunCmdCapture("reg.exe", "ADD \"HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore\" /V SystemRestorePointCreationFrequency /T REG_DWORD /D 0 /F");
                string ps = "Enable-ComputerRestore -Drive \"$env:SystemDrive\"; Checkpoint-Computer -Description '装机工具还原点' -RestorePointType 'MODIFY_SETTINGS'; if ($?) { 'OK' } else { 'FAIL' }";
                string outp = RunPsCapture(ps);
                bool ok = outp.Contains("OK") && !outp.Contains("FAIL");
                Log(ok ? "系统还原点创建成功" : "系统还原点创建失败：" + outp);
                try { this.BeginInvoke((MethodInvoker)delegate {
                    MessageBox.Show(ok ? "系统还原点创建成功！" : "创建失败。请确认已开启系统保护（系统属性→系统保护）。", App.AppName,
                        MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        private void ToolTimeSync()
        {
            Thread t = new Thread(delegate()
            {
                Log("正在同步系统时间...");
                RunCmdCapture("w32tm.exe", "/config /update /manualpeerlist:\"time.windows.com,ntp.aliyun.com,cn.pool.ntp.org\" /syncfromflags:manual /reliable:yes");
                string r = RunCmdCapture("w32tm.exe", "/resync /force");
                string stat = RunCmdCapture("w32tm.exe", "/query /status");
                string all = "==== 同步结果 ====" + Environment.NewLine + r + Environment.NewLine + "==== 时间状态 ====" + Environment.NewLine + stat;
                try { this.BeginInvoke((MethodInvoker)delegate { new ToolOutputForm("时间同步", all, "w32tm").Show(this); }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        private void ToolWifi()
        {
            Thread t = new Thread(delegate()
            {
                StringBuilder sb = new StringBuilder();
                string profiles = RunCmdCapture("netsh.exe", "wlan show profiles");
                List<string> names = new List<string>();
                using (StringReader sr = new StringReader(profiles))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        // 中文“所有用户配置文件”，英文“All User Profile”
                        bool isProfile = line.Contains("所有用户配置文件") || line.Contains("所有用户") ||
                                         line.IndexOf("All User Profile", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (isProfile)
                        {
                            int ci = line.LastIndexOf(':');
                            if (ci < 0) ci = line.LastIndexOf('：');
                            if (ci >= 0)
                            {
                                string name = line.Substring(ci + 1).Trim();
                                if (name.Length > 0 && !names.Contains(name)) names.Add(name);
                            }
                        }
                    }
                }
                sb.AppendLine("本机保存过的 WiFi 及密码：");
                sb.AppendLine(new string('=', 50));
                foreach (string n in names)
                {
                    sb.AppendLine();
                    sb.AppendLine("WiFi：" + n);
                    string detail = RunCmdCapture("netsh.exe", "wlan show profile name=\"" + n + "\" key=clear");
                    string key = "";
                    foreach (string ln in detail.Split('\n'))
                    {
                        if (ln.Contains("关键内容") || ln.Contains("Key Content"))
                        {
                            int ci = ln.LastIndexOf(':');
                            if (ci >= 0) key = ln.Substring(ci + 1).Trim();
                        }
                    }
                    sb.AppendLine("密码：" + (string.IsNullOrEmpty(key) ? "（无密码/未获取）" : key));
                }
                string content = sb.ToString();
                try { this.BeginInvoke((MethodInvoker)delegate { new ToolOutputForm("WiFi 密码查看", content, "netsh").Show(this); }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        // 网络诊断：DNS/IP/网关 + ping 多目标 + 网速估算
        private void ToolNetDiag()
        {
            Thread t = new Thread(delegate()
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("================ 网络诊断 ================");
                sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                // IP 配置
                try
                {
                    string ipconfig = RunCmdCapture("ipconfig.exe", "/all");
                    // 提取关键行
                    foreach (string ln in ipconfig.Split('\n'))
                    {
                        string l = ln.Trim();
                        if (l.Contains("IPv4") || l.Contains("子网掩码") || l.Contains("Subnet Mask") ||
                            l.Contains("默认网关") || l.Contains("Default Gateway") || l.Contains("DNS 服务器") ||
                            l.Contains("DNS Servers"))
                            sb.AppendLine(l);
                    }
                }
                catch (Exception ex) { sb.AppendLine("IP 配置读取失败: " + ex.Message); }
                // DNS 解析测试
                sb.AppendLine("---- DNS 解析测试 ----");
                string[] dnsTargets = { "www.baidu.com", "www.microsoft.com", "www.qq.com" };
                foreach (string host in dnsTargets)
                {
                    try
                    {
                        System.Net.IPHostEntry entry = System.Net.Dns.GetHostEntry(host);
                        sb.AppendLine(host + " → " + entry.AddressList[0]);
                    }
                    catch (Exception ex) { sb.AppendLine(host + " → 解析失败: " + ex.Message); }
                }
                // Ping 多目标
                sb.AppendLine("---- Ping 测试 ----");
                string[] pingTargets = { "223.5.5.5", "119.29.29.29", "8.8.8.8" };
                foreach (string target in pingTargets)
                {
                    string r = RunCmdCapture("ping.exe", "-n 3 " + target);
                    // 提取丢包率和平均延迟
                    string summary = "";
                    string rl = r.ToLowerInvariant();
                    if (rl.Contains("loss")) summary = r.Substring(r.IndexOf("loss"), Math.Min(60, r.Length - r.IndexOf("loss")));
                    else if (r.Contains("丢失")) summary = r.Substring(r.IndexOf("丢失"), Math.Min(60, r.Length - r.IndexOf("丢失")));
                    else summary = r.Length > 60 ? r.Substring(0, 60) : r;
                    sb.AppendLine(target + ": " + summary.Replace("\r", "").Trim());
                }
                sb.AppendLine("=============================================");
                try { this.BeginInvoke((MethodInvoker)delegate { new ToolOutputForm("网络诊断", sb.ToString(), "综合诊断").Show(this); }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        private void ToolDiskHealth()
        {
            Thread t = new Thread(delegate()
            {
                StringBuilder sb = new StringBuilder();
                try
                {
                    ManagementObjectSearcher searcher = new ManagementObjectSearcher("SELECT * FROM Win32_DiskDrive");
                    foreach (ManagementObject m in searcher.Get())
                    {
                        sb.AppendLine("================ 硬盘 ================");
                        sb.AppendLine("型号: " + m["Model"]);
                        sb.AppendLine("接口: " + m["InterfaceType"] + "  介质: " + (m["MediaType"] ?? ""));
                        sb.AppendLine("容量: " + Math.Round(Convert.ToDouble(m["Size"]) / 1000 / 1000 / 1000, 1) + " GB");
                        sb.AppendLine("序列号: " + (m["SerialNumber"] ?? "").ToString().Trim());
                        sb.AppendLine("状态: " + m["Status"] + " / " + (m["StatusInfo"] ?? ""));
                        sb.AppendLine();
                    }
                    // 物理磁盘可靠性
                    try
                    {
                        string ps = "Get-PhysicalDisk | Select-Object FriendlyName,MediaType,HealthStatus,OperationalStatus,Size | Format-List; Get-PhysicalDisk | Get-StorageReliabilityCounter | Select-Object DeviceId,Temperature,ReadErrorsTotal,WriteErrorsTotal,PowerOnHours | Format-List";
                        sb.AppendLine("================ SMART/可靠性（PowerShell）================");
                        sb.AppendLine(RunPsCapture(ps));
                    }
                    catch { }
                }
                catch (Exception ex) { sb.AppendLine("读取失败: " + ex.Message); }
                string content = sb.ToString();
                try { this.BeginInvoke((MethodInvoker)delegate { new ToolOutputForm("磁盘健康检测", content, "WMI").Show(this); }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        private void ToolDefrag()
        {
            if (MessageBox.Show("将对系统盘进行分析并执行优化（SSD 发 TRIM，机械盘碎片整理），可能耗时较长。\n是否继续？",
                "磁盘优化", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Thread t = new Thread(delegate()
            {
                string sys = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string drive = Path.GetPathRoot(sys).TrimEnd('\\');
                string r = RunCmdCapture("defrag.exe", drive + " /O /U /V");
                try { this.BeginInvoke((MethodInvoker)delegate { new ToolOutputForm("磁盘优化/TRIM", r, "defrag").Show(this); }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        // Defender 排除项：把本工具目录（及安装目录）加入排除，防止装机工具被杀软误报拦截
        private void ToolDefenderExclusion()
        {
            string toolDir = App.BaseDir;
            string addCmd = "Add-MpPreference -ExclusionPath \"" + toolDir.Replace("'", "''") + "\"";
            if (MessageBox.Show("将把本工具所在目录加入 Windows Defender 排除列表：\n" + toolDir +
                "\n\n这样装机时本工具及其调用的命令不会被实时扫描误报拦截（需要管理员权限）。\n是否继续？",
                "Defender 排除项", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Thread t = new Thread(delegate()
            {
                string outp = RunPsCapture(addCmd);
                bool ok = outp.Contains("OK") || outp.Trim().Length == 0;
                // 读取当前排除列表验证
                string list = RunPsCapture("Get-MpPreference | Select-Object -ExpandProperty ExclusionPath");
                bool added = list.ToLowerInvariant().Contains(toolDir.ToLowerInvariant());
                try { this.BeginInvoke((MethodInvoker)delegate {
                    new ToolOutputForm("Defender 排除项",
                        (added ? "已确认目录在排除列表中：\n" : "添加结果：\n") + addCmd + "\n\n当前排除列表：\n" + (list.Length == 0 ? "（空）" : list),
                        "Add-MpPreference").Show(this);
                }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        // 系统环境体检：一键汇总装机后应检查的关键项
        // 系统激活状态：Windows + Office 激活详情
        private void ToolActivationStatus()
        {
            Thread t = new Thread(delegate()
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("================ 系统激活状态 ================");
                sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                // Windows 激活
                sb.AppendLine("\n---- Windows 激活 ----");
                try
                {
                    string slmgr = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "slmgr.vbs");
                    string cscript = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cscript.exe");
                    string r1 = Proc.Capture(cscript, "//Nologo \"" + slmgr + "\" /dli", 15000, null, null);
                    sb.AppendLine(r1);
                    string r2 = Proc.Capture(cscript, "//Nologo \"" + slmgr + "\" /xpr", 15000, null, null);
                    sb.AppendLine(r2);
                }
                catch (Exception ex) { sb.AppendLine("读取失败: " + ex.Message); }
                sb.AppendLine("\n---- Office 激活 ----");
                try
                {
                    string ps = "$ErrorActionPreference=\u0027SilentlyContinue\u0027; Get-CimInstance -ClassName SoftwareLicensingProduct -Filter \u0027PartialProductKey IS NOT NULL\u0027 | Where-Object { $_.Name -like \u0027*Office*\u0027 -or $_.Name -like \u0027*O365*\u0027 } | Select-Object Name,LicenseStatus,GracePeriodRemaining | Format-List";
                    sb.AppendLine(RunPsCapture(ps));
                }
                catch { sb.AppendLine("读取失败"); }
                sb.AppendLine("=============================================");
                try { this.BeginInvoke((MethodInvoker)delegate { new ToolOutputForm("系统激活状态", sb.ToString(), "slmgr").Show(this); }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        private void ToolSystemCheck()
        {
            Thread t = new Thread(delegate()
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("================ 系统环境体检 ================");
                sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                // 操作系统
                try
                {
                    foreach (ManagementObject m in new ManagementObjectSearcher("SELECT * FROM Win32_OperatingSystem").Get())
                    {
                        sb.AppendLine("系统：" + m["Caption"] + " Build " + m["BuildNumber"] + "（" + m["OSArchitecture"] + "）");
                    }
                }
                catch (Exception ex) { sb.AppendLine("系统信息读取失败: " + ex.Message); }
                // 运行库
                sb.AppendLine("VC++ 2015-2022 x64: " + (MainForm.RegGetDword(true, @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X64", "Installed", 0) == 1 ? "已安装" : "未安装"));
                sb.AppendLine("VC++ 2015-2022 x86: " + (MainForm.RegGetDword(true, @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X86", "Installed", 0) == 1 ? "已安装" : "未安装"));
                try
                {
                    object rel = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release", null);
                    sb.AppendLine(".NET 4.x: " + (rel != null ? Convert.ToInt32(rel).ToString() : "未安装"));
                }
                catch { sb.AppendLine(".NET 4.x: 读取失败"); }
                // 驱动数量（兼容中英文系统输出，不区分大小写；中文输出为“发布名称”）
                try
                {
                    string drivers = RunCmdCapture("pnputil.exe", "/enum-drivers");
                    int cnt = 0;
                    string dl = drivers.ToLowerInvariant();
                    foreach (string ln in drivers.Split('\n'))
                        if (dl.Contains("published name") || ln.Contains("发布名称")) cnt++;
                    sb.AppendLine("第三方驱动包: " + cnt + " 个");
                }
                catch { sb.AppendLine("第三方驱动包: 读取失败"); }
                // 磁盘空间
                try
                {
                    string sysRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\');
                    foreach (System.IO.DriveInfo d in System.IO.DriveInfo.GetDrives())
                    {
                        if (d.IsReady && d.DriveType == System.IO.DriveType.Fixed)
                            sb.AppendLine("磁盘 " + d.Name + "：总 " + (d.TotalSize / 1073741824.0).ToString("F0") + "GB，余 " + (d.AvailableFreeSpace / 1073741824.0).ToString("F1") + "GB");
                    }
                }
                catch { }
                // 网络
                try
                {
                    string ping = RunCmdCapture("ping.exe", "-n 2 223.5.5.5");
                    bool online = ping.Contains("TTL") || ping.Contains("ttl");
                    sb.AppendLine("外网连通: " + (online ? "正常" : "异常（检查网络/驱动）"));
                }
                catch { sb.AppendLine("外网连通: 检测失败"); }
                sb.AppendLine("=============================================");
                try { this.BeginInvoke((MethodInvoker)delegate { new ToolOutputForm("系统环境体检", sb.ToString(), "综合检测").Show(this); }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        // 系统日志：近 3 天系统严重错误 + 蓝屏(BugCheck) 记录
        private void ToolEventLog()
        {
            Thread t = new Thread(delegate()
            {
                StringBuilder sb = new StringBuilder();
                try
                {
                    string ps =
                        "$ErrorActionPreference='SilentlyContinue'; " +
                        "'==== 蓝屏记录（BugCheck，最近 5 条）===='; " +
                        "Get-WinEvent -FilterHashtable @{LogName='System'; ProviderName='BugCheck'} -MaxEvents 5 | " +
                        "Select-Object TimeCreated, Id, @{n='Message';e={$_.Message.Substring(0,[Math]::Min(300,$_.Message.Length))}} | Format-List; " +
                        "'==== 系统严重错误（Level 1/2，近 3 天，最多 40 条）===='; " +
                        "Get-WinEvent -FilterHashtable @{LogName='System'; Level=1,2; StartTime=(Get-Date).AddDays(-3)} -MaxEvents 40 | " +
                        "Select-Object TimeCreated, Id, LevelDisplayName, ProviderName, " +
                        "@{n='Message';e={$_.Message.Substring(0,[Math]::Min(200,$_.Message.Length))}} | Format-Table -AutoSize";
                    sb.AppendLine(RunPsCapture(ps));
                }
                catch (Exception ex) { sb.AppendLine("读取系统日志失败: " + ex.Message); }
                try { this.BeginInvoke((MethodInvoker)delegate { new ToolOutputForm("系统日志查看", sb.ToString(), "Get-WinEvent").Show(this); }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }
    }

    // ============ 环境变量编辑器窗口 ============
    internal class EnvVarForm : Form
    {
        private TextBox txtSysPath, txtUserPath;
        private Label stat;
        private Button bAdd, bSave;

        public EnvVarForm()
        {
            Text = "环境变量编辑器";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(720, 420);
            MinimumSize = new Size(600, 360);
            BackColor = Theme.Page;
            Font = Theme.FontUi;

            Label head = new Label();
            head.Text = "编辑系统 Path 和用户 Path 环境变量。修改后需重启相关程序生效。";
            head.Location = new Point(12, 10);
            head.Size = new Size(680, 24);
            head.ForeColor = Theme.TextGray;
            Controls.Add(head);

            // 系统 Path
            Label l1 = new Label(); l1.Text = "系统 Path:"; l1.Location = new Point(12, 42); l1.AutoSize = true;
            Controls.Add(l1);
            txtSysPath = new TextBox();
            txtSysPath.Location = new Point(90, 40);
            txtSysPath.Size = new Size(600, 80);
            txtSysPath.Font = new Font("Consolas", 9F);
            txtSysPath.Multiline = true;
            txtSysPath.ScrollBars = ScrollBars.Vertical;
            Controls.Add(txtSysPath);

            // 用户 Path
            Label l2 = new Label(); l2.Text = "用户 Path:"; l2.Location = new Point(12, 128); l2.AutoSize = true;
            Controls.Add(l2);
            txtUserPath = new TextBox();
            txtUserPath.Location = new Point(90, 126);
            txtUserPath.Size = new Size(600, 80);
            txtUserPath.Font = new Font("Consolas", 9F);
            txtUserPath.Multiline = true;
            txtUserPath.ScrollBars = ScrollBars.Vertical;
            Controls.Add(txtUserPath);

            // 添加目录按钮
            bAdd = Theme.Button("添加目录到系统 Path", 150, "accent");
            bAdd.Location = new Point(12, 220);
            bAdd.Click += new EventHandler(AddDir_Click);
            Controls.Add(bAdd);

            bSave = Theme.Button("保存环境变量", 120, "auto");
            bSave.Location = new Point(172, 220);
            bSave.Click += new EventHandler(Save_Click);
            Controls.Add(bSave);

            Button bClose = Theme.Button("关闭", 90, "auto");
            bClose.Location = new Point(302, 220);
            bClose.Click += new EventHandler(delegate { Close(); });
            Controls.Add(bClose);

            stat = new Label();
            stat.Location = new Point(12, 260);
            stat.Size = new Size(680, 24);
            stat.ForeColor = Theme.TextGray;
            Controls.Add(stat);

            Load += new EventHandler(delegate { LoadVars(); });
        }

        private void LoadVars()
        {
            try
            {
                string sysPath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
                string userPath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
                txtSysPath.Text = sysPath;
                txtUserPath.Text = userPath;
                stat.Text = "系统 Path 共 " + sysPath.Split(';').Length + " 项，用户 Path 共 " + userPath.Split(';').Length + " 项。";
            }
            catch (Exception ex)
            {
                stat.Text = "读取失败: " + ex.Message;
            }
        }

        private void AddDir_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "选择要添加到系统 Path 的目录";
                if (fbd.ShowDialog() != DialogResult.OK) return;
                string dir = fbd.SelectedPath;
                string current = txtSysPath.Text.Trim();
                bool alreadyExists = false;
                foreach (string s in current.Split(';'))
                    if (string.Equals(s.Trim(), dir, StringComparison.OrdinalIgnoreCase)) { alreadyExists = true; break; }
                if (alreadyExists)
                {
                    MessageBox.Show("该目录已在系统 Path 中。", App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                txtSysPath.Text = (current.Length > 0 ? current + ";" : "") + dir;
                stat.Text = "已添加到系统 Path（尚未保存，点'保存环境变量'生效）。";
            }
        }

        private void Save_Click(object sender, EventArgs e)
        {
            try
            {
                string sysPath = txtSysPath.Text.Trim();
                string userPath = txtUserPath.Text.Trim();
                Environment.SetEnvironmentVariable("Path", sysPath, EnvironmentVariableTarget.Machine);
                Environment.SetEnvironmentVariable("Path", userPath, EnvironmentVariableTarget.User);
                stat.Text = "环境变量已保存。需重启相关程序或重新登录使新 Path 生效。";
                stat.ForeColor = Theme.Ok;
                MessageBox.Show("环境变量已保存。\n需重启相关程序或重新登录使新 Path 生效。", App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                stat.Text = "保存失败（需管理员权限）: " + ex.Message;
                stat.ForeColor = Theme.Danger;
                MessageBox.Show("保存失败（需管理员权限）:\n" + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    // ============ 服务管理窗口 ============
    internal class ServiceManagerForm : Form
    {
        private DataGridView grid;
        private TextBox filter;
        private List<string[]> allRows = new List<string[]>();
        private List<string> serviceNames = new List<string>();

        public ServiceManagerForm()
        {
            Text = "服务管理";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(820, 560);
            MinimumSize = new Size(700, 400);
            BackColor = Theme.Page;
            Font = Theme.FontUi;

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 44;
            bar.Padding = new Padding(8, 6, 8, 6);
            Label lf = new Label(); lf.Text = "搜索:"; lf.AutoSize = true; lf.Margin = new Padding(2, 8, 2, 0);
            filter = new TextBox(); filter.Width = 180; filter.Margin = new Padding(0, 4, 6, 0);
            filter.TextChanged += new EventHandler(delegate { Render(); });
            Button bRefresh = Theme.Button("刷新", 80, "auto");
            bRefresh.Click += new EventHandler(delegate { LoadData(); });
            Button bStart = Theme.Button("启动", 70, "accent");
            bStart.Click += new EventHandler(delegate { ServiceAction("start"); });
            Button bStop = Theme.Button("停止", 70, "danger");
            bStop.Click += new EventHandler(delegate { ServiceAction("stop"); });
            Button bRestart = Theme.Button("重启", 70, "auto");
            bRestart.Click += new EventHandler(delegate { ServiceAction("restart"); });
            bar.Controls.Add(lf); bar.Controls.Add(filter); bar.Controls.Add(bRefresh);
            bar.Controls.Add(bStart); bar.Controls.Add(bStop); bar.Controls.Add(bRestart);

            grid = new DataGridView();
            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = false;
            grid.RowHeadersVisible = false;
            Theme.Grid(grid);
            grid.AllowUserToResizeColumns = true;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.Columns.Add("name", "服务名"); grid.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; grid.Columns[0].Width = 200;
            grid.Columns.Add("display", "显示名"); grid.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; grid.Columns[1].FillWeight = 35;
            grid.Columns.Add("state", "状态"); grid.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; grid.Columns[2].Width = 80;
            grid.Columns.Add("startMode", "启动类型"); grid.Columns[3].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; grid.Columns[3].Width = 80;
            grid.Columns.Add("path", "路径"); grid.Columns[4].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; grid.Columns[4].FillWeight = 30;
            grid.Columns[0].ReadOnly = grid.Columns[1].ReadOnly = grid.Columns[2].ReadOnly = grid.Columns[3].ReadOnly = grid.Columns[4].ReadOnly = true;
            grid.DataError += new DataGridViewDataErrorEventHandler(delegate(object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; e.Cancel = false; });

            Controls.Add(grid);
            Controls.Add(bar);
            Load += new EventHandler(delegate { LoadData(); });
        }

        private void LoadData()
        {
            allRows.Clear();
            serviceNames.Clear();
            grid.Rows.Clear();
            Thread t = new Thread(delegate()
            {
                try
                {
                    // 用 sc query 枚举所有服务
                    string output = Proc.Capture("sc.exe", "query", 30000, null, null);
                    // 解析服务名和状态
                    string currentName = "";
                    string currentState = "";
                    foreach (string line in output.Split('\n'))
                    {
                        string l = line.Trim();
                        if (l.StartsWith("SERVICE_NAME:"))
                        {
                            if (!string.IsNullOrEmpty(currentName))
                                allRows.Add(new string[] { currentName, currentName, currentState, "", "" });
                            currentName = l.Substring("SERVICE_NAME:".Length).Trim();
                            currentState = "";
                            serviceNames.Add(currentName);
                        }
                        else if (l.StartsWith("STATE") && !string.IsNullOrEmpty(currentName))
                        {
                            // STATE : 4  RUNNING
                            int idx = l.IndexOf("4");
                            if (idx >= 0) currentState = "运行中";
                            else if (l.Contains("1")) currentState = "停止";
                            else if (l.Contains("2")) currentState = "启动中";
                            else if (l.Contains("3")) currentState = "停止中";
                            else currentState = l;
                        }
                    }
                    if (!string.IsNullOrEmpty(currentName))
                        allRows.Add(new string[] { currentName, currentName, currentState, "", "" });

                    // 获取启动类型和显示名（sc qc）
                    List<string[]> enriched = new List<string[]>();
                    foreach (string[] row in allRows)
                    {
                        try
                        {
                            string qc = Proc.Capture("sc.exe", "qc \"" + row[0] + "\"", 10000, null, null);
                            string displayName = "", startMode = "", path = "";
                            foreach (string ln in qc.Split('\n'))
                            {
                                string q = ln.Trim();
                                if (q.StartsWith("DISPLAY_NAME:")) displayName = q.Substring("DISPLAY_NAME:".Length).Trim();
                                else if (q.StartsWith("START_TYPE")) startMode = q;
                                else if (q.StartsWith("BINARY_PATH_NAME")) path = q.Substring("BINARY_PATH_NAME:".Length).Trim();
                            }
                            // 简化启动类型
                            if (startMode.Contains("AUTO")) startMode = "自动";
                            else if (startMode.Contains("DEMAND")) startMode = "手动";
                            else if (startMode.Contains("DISABLED")) startMode = "禁用";
                            enriched.Add(new string[] { row[0], displayName, row[2], startMode, path });
                        }
                        catch { enriched.Add(row); }
                    }
                    allRows = enriched;
                    try { this.BeginInvoke((MethodInvoker)delegate { Render(); }); } catch { }
                }
                catch (Exception ex)
                {
                    try { this.BeginInvoke((MethodInvoker)delegate {
                        MessageBox.Show("读取服务失败: " + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }); } catch { }
                }
            });
            t.IsBackground = true; t.Start();
        }

        private void Render()
        {
            if (grid == null) return;
            string kw = filter.Text == null ? "" : filter.Text.Trim().ToLowerInvariant();
            grid.Rows.Clear();
            foreach (string[] r in allRows)
            {
                if (kw.Length > 0)
                {
                    bool match = false;
                    foreach (string c in r) { if (c.ToLowerInvariant().Contains(kw)) { match = true; break; } }
                    if (!match) continue;
                }
                grid.Rows.Add(r);
            }
        }

        private void ServiceAction(string action)
        {
            if (grid.CurrentRow == null) return;
            int idx = grid.CurrentRow.Index;
            if (idx < 0 || idx >= allRows.Count) return;
            string svcName = allRows[idx][0];
            string verb = action == "start" ? "启动" : action == "stop" ? "停止" : "重启";
            if (MessageBox.Show("确定要" + verb + "服务 " + svcName + " 吗？", verb + "服务",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Thread t = new Thread(delegate()
            {
                try
                {
                    string cmd = action == "restart" ? "restart" : action;
                    string result = Proc.Capture("sc.exe", cmd + " \"" + svcName + "\"", 30000, null, null);
                    bool ok = result.Contains("SUCCESS") || result.Contains("成功") || result.Trim().Length == 0;
                    try { this.BeginInvoke((MethodInvoker)delegate {
                        MessageBox.Show(verb + "服务 " + svcName + " " + (ok ? "成功" : "失败") + "。\n" + result,
                            App.AppName, MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                        LoadData();
                    }); } catch { }
                }
                catch (Exception ex)
                {
                    try { this.BeginInvoke((MethodInvoker)delegate {
                        MessageBox.Show(verb + "失败: " + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }); } catch { }
                }
            });
            t.IsBackground = true; t.Start();
        }
    }

    // ============ 装机常用设置窗口 ============
    internal class SystemSetupForm : Form
    {
        private readonly MainForm mf;
        private readonly List<Label> stateLabels = new List<Label>();
        private readonly List<Button> buttons = new List<Button>();
        private readonly string[] itemNames = new string[] {
            "内置 Administrator 账户","休眠功能","快速启动（混合关机）","文件扩展名","隐藏文件和文件夹",
            "桌面图标（此电脑/网络/用户文件）","计算机名","电源计划","远程桌面",
            "清理 Windows.old","网络重置（winsock/IP/DNS）"
        };
        private Panel listPanel;

        public SystemSetupForm(MainForm main)
        {
            mf = main;
            Text = "装机常用设置";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(720, 560);
            MinimumSize = new Size(680, 500);
            Font = new Font("Microsoft YaHei UI", 9F);

            Label head = new Label();
            head.Text = "装机后常用的一键系统设置，每项实时显示当前状态，点击按钮切换/执行。部分修改需注销或重启生效。";
            head.Location = new Point(10, 8);
            head.Size = new Size(700, 30);
            head.ForeColor = Theme.TextGray;
            Controls.Add(head);

            listPanel = new Panel();
            listPanel.Location = new Point(10, 40);
            listPanel.Size = new Size(680, 470);
            listPanel.AutoScroll = true;
            listPanel.BorderStyle = BorderStyle.FixedSingle;
            listPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            Controls.Add(listPanel);

            BuildRows();

            Button btnClose = Theme.Button("关闭", 100, "auto");
            btnClose.Location = new Point(310, 520);
            btnClose.Anchor = AnchorStyles.Bottom;
            btnClose.Click += new EventHandler(delegate { Close(); });
            Controls.Add(btnClose);

            BackColor = Theme.Page;
            Font = Theme.FontUi;

            Load += new EventHandler(delegate { RefreshStates(); });
        }

        private void BuildRows()
        {
            int y = 8;
            for (int i = 0; i < itemNames.Length; i++)
            {
                Panel row = new Panel();
                row.Location = new Point(8, y);
                row.Size = new Size(650, 40);
                Label name = new Label();
                name.Text = itemNames[i];
                name.AutoSize = false;
                name.Location = new Point(8, 10);
                name.Size = new Size(320, 22);
                row.Controls.Add(name);

                Label st = new Label();
                st.AutoSize = false;
                st.Location = new Point(330, 10);
                st.Size = new Size(170, 22);
                row.Controls.Add(st);
                stateLabels.Add(st);

                Button btn = new Button();
                btn.Size = new Size(120, 28);
                btn.Location = new Point(515, 6);
                int idx = i;
                btn.Click += new EventHandler(delegate { DoAction(idx); });
                row.Controls.Add(btn);
                buttons.Add(btn);

                Panel line = new Panel();
                line.BackColor = Color.FromArgb(0xE0, 0xE0, 0xE0);
                line.Location = new Point(8, 38);
                line.Size = new Size(630, 1);
                row.Controls.Add(line);

                listPanel.Controls.Add(row);
                y += 46;
            }
        }

        private void SetRow(int i, string state, Color c, string btnText)
        {
            stateLabels[i].Text = state;
            stateLabels[i].ForeColor = c;
            buttons[i].Text = btnText;
        }

        private void RefreshStates()
        {
            // 1 Administrator（兼容中英文系统，忽略大小写）
            try
            {
                string dis = mf.RunCmdCapture("cmd.exe", "/c net user Administrator");
                string dl = dis.ToLowerInvariant();
                bool active = (dl.Contains("active") && dl.Contains("yes")) ||
                              ((dis.Contains("帐户启用") || dis.Contains("账户启用")) && dis.Contains("是"));
                SetRow(0, active ? "已启用" : "已禁用", active ? Theme.Ok : Color.Gray, active ? "禁用" : "启用");
            }
            catch { SetRow(0, "未知", Color.Gray, "启用/禁用"); }
            // 2 休眠：以系统盘根目录 hiberfil.sys 为准，powercfg /a 文本辅助（中英文、忽略大小写）
            string hiberRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            bool hiberFile = File.Exists(Path.Combine(hiberRoot, "hiberfil.sys"));
            string a = mf.RunCmdCapture("powercfg.exe", "/a");
            string al = a.ToLowerInvariant();
            bool hOff = !hiberFile || a.Contains("休眠尚未启用") || a.Contains("休眠尚未") ||
                        al.Contains("has not been enabled") || al.Contains("hibernation is not enabled");
            SetRow(1, hOff ? "已关闭" : "已开启", hOff ? Color.Gray : Theme.Ok, hOff ? "开启" : "关闭");
            // 3 快速启动
            int hb = MainForm.RegGetDword(true, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 1);
            SetRow(2, hb == 1 ? "已开启" : "已关闭", hb == 1 ? Theme.Ok : Color.Gray, hb == 1 ? "关闭" : "开启");
            // 4 扩展名
            int ext = MainForm.RegGetDword(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 1);
            SetRow(3, ext == 0 ? "显示" : "隐藏", ext == 0 ? Theme.Ok : Color.Gray, ext == 0 ? "隐藏" : "显示");
            // 5 隐藏文件
            int hid = MainForm.RegGetDword(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", 2);
            SetRow(4, hid == 1 ? "显示" : "隐藏", hid == 1 ? Theme.Ok : Color.Gray, hid == 1 ? "隐藏" : "显示");
            // 6 桌面图标（与 SetDesktopIcons 保持 4 个一致：电脑/网络/控制面板/回收站）
            int shown = 0;
            string[] clsids = new string[] { "{20D04FE0-3AEA-1069-A2D8-08002B30309D}", "{59031a47-3f72-44a7-89c5-5595fe6b30ee}", "{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}", "{645FF040-5081-101B-9F08-00AA002F954E}" };
            foreach (string cl in clsids)
            {
                if (MainForm.RegGetDword(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", cl, 1) == 0) shown++;
            }
            SetRow(5, "已显示 " + shown + "/4 个", shown == 4 ? Theme.Ok : Color.Gray, shown == 4 ? "恢复默认" : "显示常用");
            // 7 计算机名
            SetRow(6, Environment.MachineName, ColorAccentStatic, "修改");
            // 8 电源计划
            string scheme = mf.RunCmdCapture("powercfg.exe", "/getactivescheme");
            bool high = scheme.Contains("高性能") || scheme.Contains("High performance") || scheme.Contains("8c5e7fda");
            SetRow(7, high ? "高性能" : "平衡/其他", high ? Theme.Ok : Color.Gray, "设为高性能");
            // 9 远程桌面
            int rdp = MainForm.RegGetDword(true, @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections", 1);
            SetRow(8, rdp == 0 ? "已允许" : "已拒绝", rdp == 0 ? Theme.Ok : Color.Gray, rdp == 0 ? "关闭" : "开启");
            // 10 Windows.old
            string oldPath = Path.Combine(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), "Windows.old");
            SetRow(9, Directory.Exists(oldPath) ? "存在（可清理）" : "不存在", Directory.Exists(oldPath) ? Color.DarkOrange : Color.Gray, "清理");
            // 11 网络重置
            SetRow(10, "点击执行", ColorAccentStatic, "重置");
        }

        private static Color ColorAccentStatic = Color.FromArgb(0x2C, 0x6E, 0xBB);

        private void DoAction(int i)
        {
            switch (i)
            {
                case 0:
                    bool active = stateLabels[0].Text == "已启用";
                    mf.RunCmdCapture("cmd.exe", "/c net user Administrator /active:" + (active ? "no" : "yes"));
                    MessageBox.Show(active ? "已请求禁用 Administrator。" : "已启用内置 Administrator 账户。", App.AppName);
                    break;
                case 1:
                    mf.RunCmdCapture("powercfg.exe", "/h " + (stateLabels[1].Text == "已开启" ? "off" : "on"));
                    break;
                case 2:
                    MainForm.RegSetDword(true, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", stateLabels[2].Text == "已开启" ? 0 : 1);
                    break;
                case 3:
                    MainForm.RegSetDword(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", stateLabels[3].Text == "显示" ? 1 : 0);
                    break;
                case 4:
                    MainForm.RegSetDword(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", stateLabels[4].Text == "显示" ? 2 : 1);
                    break;
                case 5:
                    SetDesktopIcons(stateLabels[5].Text.StartsWith("已显示 4"));
                    break;
                case 6:
                    string newName = Interaction.InputBox("请输入新的计算机名（重启后生效）：", "修改计算机名", Environment.MachineName);
                    if (!string.IsNullOrEmpty(newName) && newName != Environment.MachineName)
                    {
                        RenameComputer(newName);
                    }
                    return;
                case 7:
                    mf.RunCmdCapture("powercfg.exe", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
                    break;
                case 8:
                    bool en = stateLabels[8].Text == "已拒绝";
                    MainForm.RegSetDword(true, @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections", en ? 0 : 1);
                    mf.RunCmdCapture("netsh.exe", "advfirewall firewall set rule group=\"远程桌面\" new enable=" + (en ? "Yes" : "No"));
                    break;
                case 9:
                    if (MessageBox.Show("确认彻底删除 Windows.old 旧系统？此操作不可逆！", "警告", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    {
                        // 用系统盘根而非硬编码 C 盘，兼容系统装在 D 盘等场景
                        string wOld = Path.Combine(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), "Windows.old");
                        mf.RunCmdCapture("cmd.exe", "/c takeown /F \"" + wOld + "\" /R /D Y && icacls \"" + wOld + "\" /grant administrators:F /T && rd /s /q \"" + wOld + "\"");
                    }
                    break;
                case 10:
                    if (MessageBox.Show("将重置 Winsock、TCP/IP 协议栈并刷新 DNS，完成后需要重启电脑。\n是否继续？", "网络重置",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    {
                        mf.RunCmdCapture("netsh.exe", "winsock reset");
                        mf.RunCmdCapture("netsh.exe", "int ip reset");
                        mf.RunCmdCapture("ipconfig.exe", "/flushdns");
                        MessageBox.Show("网络重置完成，请重启电脑使设置生效。", App.AppName);
                    }
                    break;
            }
            RefreshStates();
        }

        private void SetDesktopIcons(bool hide)
        {
            string[] clsids = new string[] {
                "{20D04FE0-3AEA-1069-A2D8-08002B30309D}","{59031a47-3f72-44a7-89c5-5595fe6b30ee}",
                "{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}","{645FF040-5081-101B-9F08-00AA002F954E}"
            };
            foreach (string br in new string[] { "NewStartPanel", "ClassicStartMenu" })
            {
                string sub = @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\" + br;
                foreach (string cl in clsids)
                    MainForm.RegSetDword(false, sub, cl, hide ? 1 : 0);
            }
            // 刷新桌面
            mf.RestartExplorer();
        }

        private void RenameComputer(string name)
        {
            try
            {
                using (ManagementObject mo = new ManagementObject("Win32_ComputerSystem.Name='" + Environment.MachineName + "'"))
                {
                    ManagementBaseObject args = mo.GetMethodParameters("Rename");
                    args["Name"] = name;
                    ManagementBaseObject r = mo.InvokeMethod("Rename", args, null);
                    uint rc = Convert.ToUInt32(r["ReturnValue"]);
                    if (rc == 0) MessageBox.Show("计算机名已修改为 " + name + "，重启后生效。", App.AppName);
                    else MessageBox.Show("修改失败，返回码 " + rc + "（可能需要管理员权限）。", App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex) { MessageBox.Show("修改失败: " + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }

    // ============ Windows 功能管理 ============
    internal class WinFeatureForm : Form
    {
        private readonly List<string> features = new List<string>();
        private readonly List<string> labels = new List<string>();
        private readonly List<Label> stateLabels = new List<Label>();
        private readonly List<Button> buttons = new List<Button>();
        private Panel panel;

        public WinFeatureForm()
        {
            Text = "Windows 功能管理";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 560);
            MinimumSize = new Size(700, 480);
            Font = new Font("Microsoft YaHei UI", 9F);

            Label head = new Label();
            head.Text = "管理 Windows 可选功能，调用 DISM 启用/禁用；需管理员权限，部分功能启用后需重启生效。";
            head.Location = new Point(10, 8);
            head.Size = new Size(740, 24);
            head.ForeColor = Theme.TextGray;
            Controls.Add(head);

            panel = new Panel();
            panel.Location = new Point(10, 36);
            panel.Size = new Size(740, 470);
            panel.AutoScroll = true;
            panel.BorderStyle = BorderStyle.FixedSingle;
            panel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            Controls.Add(panel);

            AddFeature("NetFx3", ".NET Framework 3.5（含 2.0/3.0，老软件必备）");
            AddFeature("DirectPlay", "DirectPlay（旧版游戏联机支持）");
            AddFeature("SMB1Protocol", "SMB 1.0/CIFS 文件共享（老 NAS/共享）");
            AddFeature("Microsoft-Hyper-V-All", "Hyper-V 虚拟化");
            AddFeature("Microsoft-Windows-Subsystem-Linux", "适用于 Linux 的 Windows 子系统 (WSL)");
            AddFeature("Containers-DisposableClientVM", "Windows 沙盒（Windows Sandbox）");
            AddFeature("TelnetClient", "Telnet 客户端");
            AddFeature("TFTP", "TFTP 客户端");
            AddFeature("WindowsMediaPlayer", "Windows Media Player");
            AddFeature("Printing-PrintToPDFServices-Features", "Microsoft Print to PDF");

            Button close = Theme.Button("关闭", 100, "auto");
            close.Location = new Point(330, 518);
            close.Anchor = AnchorStyles.Bottom;
            close.Click += new EventHandler(delegate { Close(); });
            Controls.Add(close);
            Button refresh = Theme.Button("刷新状态", 100, "ghost");
            refresh.Location = new Point(210, 518);
            refresh.Anchor = AnchorStyles.Bottom;
            refresh.Click += new EventHandler(delegate { RefreshAll(); });
            Controls.Add(refresh);

            BackColor = Theme.Page;
            Font = Theme.FontUi;

            Load += new EventHandler(delegate { RefreshAll(); });
        }

        private void AddFeature(string name, string label)
        {
            int i = features.Count;
            int y = 8 + i * 46;
            Panel row = new Panel();
            row.Location = new Point(8, y);
            row.Size = new Size(700, 40);
            Label nameL = new Label();
            nameL.Text = label;
            nameL.AutoSize = false;
            nameL.Location = new Point(8, 10);
            nameL.Size = new Size(380, 22);
            row.Controls.Add(nameL);

            Label st = new Label();
            st.AutoSize = false;
            st.Location = new Point(400, 10);
            st.Size = new Size(140, 22);
            st.Text = "读取中";
            row.Controls.Add(st);
            stateLabels.Add(st);

            Button btn = new Button();
            btn.Size = new Size(90, 28);
            btn.Location = new Point(560, 6);
            btn.Click += new EventHandler(delegate { Toggle(i); });
            row.Controls.Add(btn);
            buttons.Add(btn);

            Panel line = new Panel();
            line.BackColor = Color.FromArgb(0xE0, 0xE0, 0xE0);
            line.Location = new Point(8, 38);
            line.Size = new Size(680, 1);
            row.Controls.Add(line);

            panel.Controls.Add(row);
            features.Add(name);
            labels.Add(label);
        }

        private string RunDism(string args)
        {
            return Proc.Capture("dism.exe", args, 120000, null, null);
        }

        private string GetState(string feat)
        {
            string o = RunDism("/online /get-featureinfo /featurename:" + feat);
            string ol = o.ToLowerInvariant();
            if (o.Contains("Elevated permissions") || ol.Contains("740") || ol.Contains("requires elevation") ||
                o.Contains("提升权限") || o.Contains("需要管理员") || o.Contains("需要提升")) return "需管理员权限";
            // 待重启（中英文）
            if (ol.Contains("enable pending") || o.Contains("启用挂起") || o.Contains("正在启用")) return "启用中(待重启)";
            if (ol.Contains("disable pending") || o.Contains("禁用挂起") || o.Contains("正在禁用")) return "禁用中(待重启)";
            // 已启用：英文 "State : Enabled"，中文"状态 : 已启用"
            if (ol.Contains("state : enabled") || ol.Contains("state: enabled") || o.Contains("已启用")) return "已启用";
            if (ol.Contains("state : disabled") || ol.Contains("state: disabled") || o.Contains("已禁用")) return "已禁用";
            return "不支持/未知";
        }

        private void RefreshAll()
        {
            Thread t = new Thread(delegate()
            {
                for (int i = 0; i < features.Count; i++)
                {
                    string st = GetState(features[i]);
                    int idx = i;
                    try { this.BeginInvoke((MethodInvoker)delegate { PaintState(idx, st); }); } catch { }
                }
            });
            t.IsBackground = true; t.Start();
        }

        private void PaintState(int i, string st)
        {
            stateLabels[i].Text = st;
            if (st.Contains("已启用") || st.Contains("启用中"))
            {
                stateLabels[i].ForeColor = Theme.Ok;
                buttons[i].Text = "禁用";
            }
            else if (st.Contains("需管理员"))
            {
                stateLabels[i].ForeColor = Theme.Warn;
                buttons[i].Text = "启用";
            }
            else
            {
                stateLabels[i].ForeColor = Color.Gray;
                buttons[i].Text = "启用";
            }
        }

        private void Toggle(int i)
        {
            bool enable = buttons[i].Text == "启用";
            if (MessageBox.Show("确认" + (enable ? "启用" : "禁用") + "：" + labels[i] + "？",
                "Windows 功能", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string args = "/online /" + (enable ? "enable-feature" : "disable-feature") + " /featurename:" + features[i] +
                          (enable ? " /all /norestart" : " /norestart");
            stateLabels[i].Text = "处理中...";
            Application.DoEvents();
            Thread t = new Thread(delegate()
            {
                string o = RunDism(args);
                string st = GetState(features[i]);
                try { this.BeginInvoke((MethodInvoker)delegate
                {
                    PaintState(i, st);
                    if (st.Contains("需管理员"))
                        MessageBox.Show("需要管理员权限。请以管理员身份运行本程序。", App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else
                        MessageBox.Show("操作完成：" + labels[i] + " 当前状态：" + st +
                            (o.Contains("重启") || st.Contains("待重启") ? "\n（需重启生效）" : ""), App.AppName);
                }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }
    }

    // ============ 端口占用查看 ============
    internal class PortsForm : Form
    {
        private DataGridView grid;
        private TextBox filter;
        private List<string[]> allRows = new List<string[]>();

        public PortsForm()
        {
            Text = "端口占用查看";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(900, 560);
            MinimumSize = new Size(700, 400);
            Font = new Font("Microsoft YaHei UI", 9F);

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 44;
            bar.Padding = new Padding(8, 6, 8, 6);
            Label lf = new Label(); lf.Text = "过滤(端口/进程):"; lf.AutoSize = true; lf.Margin = new Padding(2, 8, 2, 0);
            filter = new TextBox(); filter.Width = 180; filter.Margin = new Padding(0, 4, 6, 0);
            filter.TextChanged += new EventHandler(delegate { Render(); });
            Button bRefresh = Theme.Button("刷新", 80, "auto");
            bRefresh.Click += new EventHandler(delegate { LoadData(); });
            Button bKill = Theme.Button("结束进程", 90, "danger");
            bKill.Click += new EventHandler(KillProcess_Click);
            bar.Controls.Add(lf); bar.Controls.Add(filter); bar.Controls.Add(bRefresh); bar.Controls.Add(bKill);

            BackColor = Theme.Page;
            Font = Theme.FontUi;

            grid = new DataGridView();
            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.RowHeadersVisible = false;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            grid.AllowUserToResizeColumns = true;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.Columns.Add("p", "协议"); grid.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; grid.Columns[0].Width = 60;
            grid.Columns.Add("local", "本地地址"); grid.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; grid.Columns[1].FillWeight = 30;
            grid.Columns.Add("port", "端口"); grid.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; grid.Columns[2].Width = 70;
            grid.Columns.Add("remote", "外部地址"); grid.Columns[3].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; grid.Columns[3].FillWeight = 28;
            grid.Columns.Add("state", "状态"); grid.Columns[4].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; grid.Columns[4].Width = 110;
            grid.Columns.Add("pid", "PID"); grid.Columns[5].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; grid.Columns[5].Width = 60;
            grid.Columns.Add("proc", "进程名"); grid.Columns[6].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; grid.Columns[6].FillWeight = 22;
            grid.DataError += new DataGridViewDataErrorEventHandler(delegate(object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; e.Cancel = false; });

            Controls.Add(grid);
            Controls.Add(bar);
            Load += new EventHandler(delegate { LoadData(); });
        }

        private void LoadData()
        {
            allRows.Clear();
            Thread t = new Thread(delegate()
            {
                string netstat = Proc.Capture("netstat.exe", "-ano", 30000, null, null);
                Dictionary<int, string> procMap = new Dictionary<int, string>();
                string[] lines = netstat.Split('\n');
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("活动连接") || line.StartsWith("Active") ||
                        line.StartsWith("协议") || line.StartsWith("Proto") || line.Contains("===")) continue;
                    string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 4) continue;
                    string proto = parts[0];
                    string local = parts[1];
                    string remote = parts[2];
                    string state = parts.Length >= 5 ? parts[3] : "";
                    string pidStr = parts.Length >= 5 ? parts[4] : (parts.Length == 4 ? parts[3] : "");
                    int pid;
                    if (!int.TryParse(pidStr, out pid)) continue;
                    string pname = PidToName(pid, procMap);
                    string port = "";
                    int colon = local.LastIndexOf(':');
                    if (colon >= 0) port = local.Substring(colon + 1);
                    allRows.Add(new string[] { proto, local, port, remote, state, pid.ToString(), pname });
                }
                try { this.BeginInvoke((MethodInvoker)delegate { Render(); }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        private static string PidToName(int pid, Dictionary<int, string> cache)
        {
            if (cache.ContainsKey(pid)) return cache[pid];
            string name = "";
            try { name = Process.GetProcessById(pid).ProcessName; } catch { name = "系统"; }
            cache[pid] = name;
            return name;
        }

        private void Render()
        {
            if (grid == null) return;
            string kw = filter.Text == null ? "" : filter.Text.Trim().ToLowerInvariant();
            grid.Rows.Clear();
            foreach (string[] r in allRows)
            {
                bool match = true;
                if (kw.Length > 0)
                {
                    match = false;
                    foreach (string c in r) { if (c.ToLowerInvariant().Contains(kw)) { match = true; break; } }
                }
                if (match) grid.Rows.Add(r);
            }
        }

        // 结束选中行对应的进程（系统关键进程保护）
        private static readonly string[] CriticalProcs = new string[] {
            "system","registry","smss","csrss","wininit","services","lsass","svchost","fontdrv","dwm","winlogon","explorer"
        };

        private void KillProcess_Click(object sender, EventArgs e)
        {
            if (grid.CurrentRow == null) return;
            string[] row = allRows[grid.CurrentRow.Index];
            if (row == null || row.Length < 6) return;
            int pid;
            if (!int.TryParse(row[5], out pid) || pid <= 4) return;
            string name = row[6];
            bool critical = false;
            string n = name.ToLowerInvariant();
            foreach (string c in CriticalProcs) if (n == c) { critical = true; break; }
            string warn = critical
                ? "\n\n注意：该进程疑似系统关键进程（" + name + "），强制结束可能导致系统不稳定或蓝屏，确定要继续吗？"
                : "";
            if (MessageBox.Show("确定结束进程 " + name + "（PID " + pid + "）吗？程序未保存的数据将丢失。" + warn,
                "结束进程", MessageBoxButtons.YesNo, critical ? MessageBoxIcon.Warning : MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                Process p = Process.GetProcessById(pid);
                p.Kill();
                p.WaitForExit(3000);
                MessageBox.Show("已结束进程 " + name + "（PID " + pid + "）。", App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                LoadData();
            }
            catch (Exception ex)
            {
                MessageBox.Show("结束进程失败：" + ex.Message + "\n（系统进程或权限不足时无法结束）",
                    App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    // ============ Hosts 编辑器 ============
    internal class HostsForm : Form
    {
        private TextBox txt;
        private string hostsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers\\etc\\hosts");

        public HostsForm()
        {
            Text = "Hosts 编辑器";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(720, 520);
            MinimumSize = new Size(600, 400);
            Font = new Font("Microsoft YaHei UI", 9F);

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 44;
            bar.Padding = new Padding(8, 6, 8, 6);
            Button bSave = Theme.Button("保存并刷新 DNS", 150, "accent");
            bSave.Click += new EventHandler(Save_Click);
            Button bCancel = Theme.Button("取消", 80, "auto");
            bCancel.Click += new EventHandler(delegate { Close(); });
            bar.Controls.Add(bSave); bar.Controls.Add(bCancel);

            BackColor = Theme.Page;
            Font = Theme.FontUi;

            txt = new TextBox();
            txt.Multiline = true;
            txt.Dock = DockStyle.Fill;
            txt.ScrollBars = ScrollBars.Both;
            txt.WordWrap = false;
            txt.Font = new Font("Consolas", 10F);
            txt.AcceptsTab = true;

            Controls.Add(txt);
            Controls.Add(bar);
            Load += new EventHandler(delegate
            {
                try { txt.Text = File.ReadAllText(hostsPath, Encoding.UTF8); }
                catch (Exception ex) { txt.Text = "# 读取失败：" + ex.Message; }
                // 加载后取消整段全选高亮
                txt.SelectionStart = 0;
                txt.SelectionLength = 0;
            });
        }

        private void Save_Click(object sender, EventArgs e)
        {
            try
            {
                // 保存前自动备份现有 hosts（hosts.bak），误改可找回
                try
                {
                    if (File.Exists(hostsPath))
                        File.Copy(hostsPath, hostsPath + ".bak", true);
                }
                catch { }
                File.WriteAllText(hostsPath, txt.Text, Encoding.UTF8);
                try { Proc.Run("ipconfig.exe", "/flushdns", true, 30000, null); } catch { }
                MessageBox.Show("Hosts 已保存，DNS 缓存已刷新。\n原文件已备份为 hosts.bak。", App.AppName);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败（需管理员权限）：\n" + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    // ============ 启动项管理 ============
    internal class StartupForm : Form
    {
        private DataGridView grid;
        private List<string[]> items = new List<string[]>();

        public StartupForm()
        {
            Text = "启动项管理";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(820, 520);
            MinimumSize = new Size(640, 400);
            Font = new Font("Microsoft YaHei UI", 9F);

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Top;
            bar.Height = 44;
            bar.Padding = new Padding(8, 6, 8, 6);
            Button bDel = Theme.Button("删除选中项", 110, "danger");
            bDel.Click += new EventHandler(Delete_Click);
            Button bRefresh = Theme.Button("刷新", 80, "auto");
            bRefresh.Click += new EventHandler(delegate { LoadData(); });
            Button bExport = Theme.Button("导出清单", 90, "ghost");
            bExport.Click += new EventHandler(Export_Click);
            bar.Controls.Add(bDel); bar.Controls.Add(bRefresh); bar.Controls.Add(bExport);

            BackColor = Theme.Page;
            Font = Theme.FontUi;

            grid = new DataGridView();
            grid.Dock = DockStyle.Fill;
            grid.AllowUserToAddRows = false;
            grid.RowHeadersVisible = false;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.None;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.AllowUserToResizeColumns = true;
            grid.Columns.Add("name", "名称");
            grid.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; grid.Columns[0].Width = 170;
            grid.Columns.Add("cmd", "命令");
            grid.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; grid.Columns[1].FillWeight = 55;
            grid.Columns.Add("loc", "位置");
            grid.Columns[2].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill; grid.Columns[2].FillWeight = 25;
            grid.Columns.Add("hklm", "范围");
            grid.Columns[3].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; grid.Columns[3].Width = 80;
            grid.Columns[0].ReadOnly = grid.Columns[1].ReadOnly = grid.Columns[2].ReadOnly = grid.Columns[3].ReadOnly = true;
            grid.DataError += new DataGridViewDataErrorEventHandler(delegate(object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; e.Cancel = false; });

            Controls.Add(grid);
            Controls.Add(bar);
            Load += new EventHandler(delegate { LoadData(); });
        }

        private void LoadData()
        {
            items.Clear();
            grid.Rows.Clear();
            ReadRun(false, "当前用户");
            ReadRun(true, "所有用户");
            // 启动文件夹
            ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "当前用户");
            ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "所有用户");
        }

        private void ReadRun(bool hklm, string scope)
        {
            string[] subs = new string[] {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"
            };
            foreach (string sub in subs)
            {
                try
                {
                    RegistryKey b = hklm ? Registry.LocalMachine : Registry.CurrentUser;
                    using (RegistryKey k = b.OpenSubKey(sub))
                    {
                        if (k == null) continue;
                        foreach (string name in k.GetValueNames())
                        {
                            string cmd = k.GetValue(name) == null ? "" : k.GetValue(name).ToString();
                            items.Add(new string[] { name, cmd, sub, scope, hklm ? "1" : "0" });
                            grid.Rows.Add(name, cmd, sub, scope);
                        }
                    }
                }
                catch { }
            }
        }

        private void ReadFolder(string dir, string scope)
        {
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (string f in Directory.GetFiles(dir))
                {
                    string name = Path.GetFileName(f);
                    items.Add(new string[] { name, f, dir + " (文件夹)", scope, "folder" });
                    grid.Rows.Add(name, f, dir, scope);
                }
            }
            catch { }
        }

        private void Delete_Click(object sender, EventArgs e)
        {
            if (grid.CurrentRow == null) return;
            int idx = grid.CurrentRow.Index;
            if (idx < 0 || idx >= items.Count) return;
            string[] data = items[idx];
            if (MessageBox.Show("确认删除启动项：" + data[0] + "？", "删除启动项", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                if (data[4] == "folder")
                {
                    try
                    {
                        // 移动到回收站
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(data[1],
                            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    }
                    catch { File.Delete(data[1]); }
                }
                else
                {
                    bool hklm = data[4] == "1";
                    RegistryKey b = hklm ? Registry.LocalMachine : Registry.CurrentUser;
                    using (RegistryKey k = b.OpenSubKey(data[2], true))
                    {
                        if (k != null) k.DeleteValue(data[0], false);
                    }
                }
                MessageBox.Show("已删除。", App.AppName);
                LoadData();
            }
            catch (Exception ex) { MessageBox.Show("删除失败（需管理员权限）：" + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        // 导出启动项清单（重装系统后可对照恢复）
        private void Export_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "导出启动项清单";
                sfd.FileName = "启动项清单_" + DateTime.Now.ToString("yyyyMMdd") + ".txt";
                sfd.Filter = "文本文件|*.txt";
                if (sfd.ShowDialog() != DialogResult.OK) return;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("# 启动项清单  导出时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                    sb.AppendLine("# 格式：名称 | 命令/路径 | 注册表位置或文件夹 | 范围");
                    sb.AppendLine();
                    foreach (string[] it in items)
                        sb.AppendLine(it[0] + " | " + it[1] + " | " + it[2] + " | " + it[3]);
                    File.WriteAllText(sfd.FileName, sb.ToString(), new UTF8Encoding(true));
                    MessageBox.Show("已导出 " + items.Count + " 个启动项到：\n" + sfd.FileName +
                        "\n\n重装系统后可用“启动项恢复”对照导入。", App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex) { MessageBox.Show("导出失败: " + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }
    }

    // ============ 屏幕坏点检测 ============
    internal class DeadPixelForm : Form
    {
        private readonly Color[] colors = new Color[] { Color.Black, Color.White, Color.Red, Color.Green, Color.Blue, Color.Gray, Color.Yellow, Color.Cyan, Color.Magenta };
        private int idx;
        public DeadPixelForm()
        {
            Text = "屏幕坏点检测";
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            BackColor = Color.Black;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            Cursor.Hide();
            Label tip = new Label();
            tip.Text = "点击/空格/方向键切换颜色，ESC 退出";
            tip.AutoSize = true;
            tip.ForeColor = Color.Yellow;
            tip.BackColor = Color.Black;
            tip.Font = new Font("Microsoft YaHei UI", 12F);
            tip.Location = new Point(20, 20);
            Controls.Add(tip);
            Click += new EventHandler(delegate { Next(); });
            tip.Click += new EventHandler(delegate { Next(); });
            KeyDown += new KeyEventHandler((s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Close();
                else Next();
            });
        }
        private void Next()
        {
            idx = (idx + 1) % colors.Length;
            BackColor = colors[idx];
            // 提示标签保持黑底黄字，在任何纯色背景上都可读
            foreach (Control c in Controls)
            {
                c.BackColor = Color.Black;
            }
        }
    }

    // ============ 键盘按键测试 ============
    internal class KeyboardTestForm : Form
    {
        private Label big;
        private ListBox pressed;
        private readonly HashSet<string> seen = new HashSet<string>();
        public KeyboardTestForm()
        {
            Text = "键盘按键测试";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(640, 480);
            KeyPreview = true;
            Font = new Font("Microsoft YaHei UI", 9F);

            big = new Label();
            big.Text = "在此窗口内按下任意键";
            big.Dock = DockStyle.Top;
            big.Height = 90;
            big.Font = new Font("Microsoft YaHei UI", 24F, FontStyle.Bold);
            big.ForeColor = Theme.Accent;
            big.TextAlign = ContentAlignment.MiddleCenter;
            big.BorderStyle = BorderStyle.FixedSingle;

            Label tip = new Label();
            tip.Text = "逐个按下键盘上的所有按键，下方会列出已识别的键；若某个键按下后列表无变化，即该键可能失灵。ESC 退出。";
            tip.Dock = DockStyle.Top;
            tip.Height = 40;
            tip.ForeColor = Theme.TextGray;
            tip.Padding = new Padding(10, 4, 10, 0);

            pressed = new ListBox();
            pressed.Dock = DockStyle.Fill;
            pressed.Font = new Font("Consolas", 10F);

            Button bClose = new Button();
            bClose.Text = "关闭";
            bClose.Dock = DockStyle.Bottom;
            bClose.Height = 36;
            bClose.Click += new EventHandler(delegate { Close(); });

            Controls.Add(pressed);
            Controls.Add(bClose);
            Controls.Add(tip);
            Controls.Add(big);
            KeyDown += new KeyEventHandler(OnKey);
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Close(); return; }
            string key = e.KeyCode.ToString() + "  (虚拟码 " + (int)e.KeyCode + ")";
            big.Text = e.KeyCode.ToString();
            if (!seen.Contains(e.KeyCode.ToString()))
            {
                seen.Add(e.KeyCode.ToString());
                pressed.Items.Insert(0, key + "    已识别数量: " + seen.Count);
            }
            e.Handled = true;
        }
    }

    // ============ 用户文件夹转移 ============
    internal class FolderMoveForm : Form
    {
        private class FolderDef
        {
            public string Display, RegValue, FolderName;
            public CheckBox Box;
            public Label Src;
            public FolderDef(string d, string r, string f) { Display = d; RegValue = r; FolderName = f; }
            public string Source()
            {
                string up = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                switch (RegValue)
                {
                    case "Desktop": return Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                    case "Personal": return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    case "My Pictures": return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                    case "My Music": return Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
                    case "{374DE290-123F-4565-9164-39C4925E467B}": return Path.Combine(up, "Downloads");
                    case "My Video": return Path.Combine(up, "Videos");
                }
                return Path.Combine(up, FolderName);
            }
        }

        private readonly List<FolderDef> defs = new List<FolderDef>();
        private ComboBox cmbDrive;
        private TextBox txtBase;
        private Label stat;
        private const string USF = @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";

        public FolderMoveForm(MainForm mf)
        {
            Text = "用户文件夹转移";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(680, 480);
            MinimumSize = new Size(620, 420);
            Font = new Font("Microsoft YaHei UI", 9F);

            Label head = new Label();
            head.Text = "把桌面、文档、下载、图片、音乐、视频等个人文件夹从 C 盘迁移到其他盘（如 D 盘），释放系统盘空间。";
            head.Location = new Point(12, 10);
            head.Size = new Size(660, 36);
            head.ForeColor = Theme.TextGray;
            Controls.Add(head);

            Label ld = new Label(); ld.Text = "目标盘符："; ld.Location = new Point(12, 54); ld.AutoSize = true;
            cmbDrive = new ComboBox(); cmbDrive.DropDownStyle = ComboBoxStyle.DropDownList; cmbDrive.Location = new Point(90, 50); cmbDrive.Width = 90;
            foreach (DriveInfo di in DriveInfo.GetDrives())
            {
                if (di.IsReady && di.DriveType == DriveType.Fixed)
                {
                    string root = di.Name;
                    cmbDrive.Items.Add(root);
                }
            }
            // 默认选 D
            if (cmbDrive.Items.Contains("D:\\")) cmbDrive.SelectedItem = "D:\\";
            else if (cmbDrive.Items.Count > 0) cmbDrive.SelectedIndex = 0;
            cmbDrive.SelectedIndexChanged += new EventHandler(delegate { UpdateTargets(); });

            Label lb = new Label(); lb.Text = "目标根目录："; lb.Location = new Point(200, 54); lb.AutoSize = true;
            txtBase = new TextBox(); txtBase.Location = new Point(290, 50); txtBase.Width = 300; txtBase.Text = "Users\\" + Environment.UserName;
            Controls.Add(ld); Controls.Add(cmbDrive); Controls.Add(lb); Controls.Add(txtBase);

            GroupBox gb = new GroupBox();
            gb.Text = "选择要转移的文件夹";
            gb.Location = new Point(12, 84);
            gb.Size = new Size(656, 300);
            Controls.Add(gb);

            defs.Add(new FolderDef("桌面", "Desktop", "Desktop"));
            defs.Add(new FolderDef("文档", "Personal", "Documents"));
            defs.Add(new FolderDef("下载", "{374DE290-123F-4565-9164-39C4925E467B}", "Downloads"));
            defs.Add(new FolderDef("图片", "My Pictures", "Pictures"));
            defs.Add(new FolderDef("音乐", "My Music", "Music"));
            defs.Add(new FolderDef("视频", "My Video", "Videos"));

            int y = 28;
            foreach (FolderDef d in defs)
            {
                d.Box = new CheckBox();
                d.Box.Text = d.Display;
                d.Box.Location = new Point(16, y);
                d.Box.Width = 70;
                gb.Controls.Add(d.Box);
                d.Src = new Label();
                d.Src.Location = new Point(96, y + 2);
                d.Src.Size = new Size(540, 20);
                d.Src.ForeColor = Theme.TextGray;
                d.Src.AutoEllipsis = true;
                gb.Controls.Add(d.Src);
                y += 40;
            }

            Button bRun = Theme.Button("开始转移", 120, "accent");
            bRun.Location = new Point(12, 396);
            bRun.Click += new EventHandler(delegate { RunMove(mf); });
            Button bClose = Theme.Button("关闭", 90, "auto");
            bClose.Location = new Point(144, 396);
            bClose.Click += new EventHandler(delegate { Close(); });

            stat = new Label();
            stat.Location = new Point(250, 404);
            stat.Size = new Size(420, 24);
            stat.ForeColor = Theme.Accent;
            Controls.Add(bRun); Controls.Add(bClose); Controls.Add(stat);

            UpdateTargets();
        }

        private void UpdateTargets()
        {
            foreach (FolderDef d in defs)
            {
                string src = d.Source();
                string drive = cmbDrive.SelectedItem as string;
                string target = "";
                if (drive != null) target = Path.Combine(drive, txtBase.Text, d.FolderName);
                if (d.Src != null) d.Src.Text = src + "   →   " + target;
            }
        }

        private void RunMove(MainForm mf)
        {
            string drive = cmbDrive.SelectedItem as string;
            if (drive == null) { MessageBox.Show("请选择目标盘符。"); return; }
            string basePath = Path.Combine(drive, txtBase.Text.Trim('\\'));
            List<FolderDef> todo = new List<FolderDef>();
            foreach (FolderDef d in defs) if (d.Box.Checked) todo.Add(d);
            if (todo.Count == 0) { MessageBox.Show("请勾选要转移的文件夹。"); return; }

            // 检查目标是否在源盘
            foreach (FolderDef d in todo)
            {
                if (d.Source().StartsWith(drive, StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(d.Display + " 当前已经位于目标盘，无需转移。"); return;
                }
            }
            if (MessageBox.Show("将把选中的 " + todo.Count + " 个文件夹迁移到：\n" + basePath +
                "\n\n会先移动文件，再更新系统位置并重启资源管理器。建议先关闭相关程序。\n是否继续？",
                "确认转移", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            stat.Text = "正在转移...";
            Thread t = new Thread(delegate()
            {
                int ok = 0, fail = 0;
                foreach (FolderDef d in todo)
                {
                    string src = d.Source();
                    string target = Path.Combine(basePath, d.FolderName);
                    try
                    {
                        SetStat("正在转移 " + d.Display + " ...");
                        App.EnsureDir(target);
                        if (Directory.Exists(src))
                        {
                            // robocopy 移动，返回码 0-7 均为成功
                            int code = mf.RunProcessWait("robocopy.exe",
                                "\"" + src + "\" \"" + target + "\" /E /MOVE /R:1 /W:1 /NFL /NDL /NJH /NJS /NP", true, 30 * 60 * 1000);
                            if (code >= 8) { mf.Log("robocopy 警告: " + d.Display + " 返回码 " + code); }
                        }
                        // 更新注册表 User Shell Folders
                        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(USF))
                        {
                            k.SetValue(d.RegValue, target, RegistryValueKind.ExpandString);
                        }
                        ok++;
                        mf.Log("已转移 " + d.Display + " → " + target);
                    }
                    catch (Exception ex)
                    {
                        fail++;
                        mf.Log("转移失败 " + d.Display + "：" + ex.Message);
                    }
                }
                mf.RestartExplorer();
                SetStat("转移完成：成功 " + ok + "，失败 " + fail);
                try { this.BeginInvoke((MethodInvoker)delegate {
                    MessageBox.Show("转移完成：成功 " + ok + "，失败 " + fail + "。\n资源管理器已重启，如部分文件未移动请手动检查。",
                        App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }); } catch { }
            });
            t.IsBackground = true; t.Start();
        }

        private void SetStat(string text)
        {
            try { stat.BeginInvoke((MethodInvoker)delegate { stat.Text = text; }); } catch { }
        }
    }

    // ============ 屏幕刷新率设置 ============
    internal class RefreshRateForm : Form
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern int ChangeDisplaySettings(ref DEVMODE dm, int flags);
        private const int ENUM_CURRENT = -1;
        private const int CDS_UPDATEREGISTRY = 1;
        private const int DM_DISPLAYFREQUENCY = 0x400000;

        private ComboBox cmb;
        private Label stat;
        private Button keep;
        private DEVMODE original;
        private DEVMODE testing;
        private System.Windows.Forms.Timer revertTimer;
        private int countdown;

        public RefreshRateForm(MainForm mf)
        {
            Text = "屏幕刷新率设置";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(460, 300);
            MinimumSize = new Size(420, 260);
            Font = new Font("Microsoft YaHei UI", 9F);

            Label head = new Label();
            head.Text = "选择当前分辨率下支持的刷新率，应用后可先测试再保留。";
            head.Location = new Point(16, 14);
            head.Size = new Size(430, 24);
            head.ForeColor = Theme.TextGray;
            Controls.Add(head);

            DEVMODE cur = new DEVMODE();
            cur.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            EnumDisplaySettings(null, ENUM_CURRENT, ref cur);
            original = cur;

            Label curL = new Label();
            curL.Text = "当前分辨率：" + cur.dmPelsWidth + " × " + cur.dmPelsHeight + "   当前刷新率：" + cur.dmDisplayFrequency + " Hz";
            curL.Location = new Point(16, 48);
            curL.Size = new Size(430, 24);
            curL.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            Controls.Add(curL);

            Label l = new Label(); l.Text = "刷新率："; l.Location = new Point(16, 86); l.AutoSize = true;
            cmb = new ComboBox(); cmb.DropDownStyle = ComboBoxStyle.DropDownList; cmb.Location = new Point(90, 82); cmb.Width = 120;

            List<int> rates = new List<int>();
            int i = 0;
            DEVMODE m = new DEVMODE();
            m.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            while (EnumDisplaySettings(null, i, ref m))
            {
                if (m.dmPelsWidth == cur.dmPelsWidth && m.dmPelsHeight == cur.dmPelsHeight && m.dmBitsPerPel == cur.dmBitsPerPel)
                {
                    if (!rates.Contains(m.dmDisplayFrequency) && m.dmDisplayFrequency > 0) rates.Add(m.dmDisplayFrequency);
                }
                i++;
                m = new DEVMODE(); m.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            }
            rates.Sort();
            rates.Reverse();
            foreach (int r in rates) cmb.Items.Add(r + " Hz");
            if (cmb.Items.Contains(cur.dmDisplayFrequency + " Hz")) cmb.SelectedItem = cur.dmDisplayFrequency + " Hz";
            else if (cmb.Items.Count > 0) cmb.SelectedIndex = 0;
            Controls.Add(l); Controls.Add(cmb);

            Button test = Theme.Button("应用并测试", 110, "accent");
            test.Location = new Point(16, 130);
            test.Click += new EventHandler(delegate { ApplyTest(); });
            keep = Theme.Button("保留此设置", 110, "ghost");
            keep.Location = new Point(140, 130);
            keep.Enabled = false;
            keep.Click += new EventHandler(delegate { Keep(); });
            Controls.Add(test); Controls.Add(keep);

            stat = new Label();
            stat.Location = new Point(16, 180);
            stat.Size = new Size(420, 60);
            stat.ForeColor = Theme.Warn;
            stat.Text = "提示：高刷新率（如 120/144Hz）更流畅；若应用后黑屏，无需操作，15 秒后会自动恢复。";
            Controls.Add(stat);
        }

        private DEVMODE? FindMode(int rate)
        {
            DEVMODE cur = new DEVMODE();
            cur.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            EnumDisplaySettings(null, ENUM_CURRENT, ref cur);
            int i = 0;
            DEVMODE m = new DEVMODE();
            m.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            while (EnumDisplaySettings(null, i, ref m))
            {
                if (m.dmPelsWidth == cur.dmPelsWidth && m.dmPelsHeight == cur.dmPelsHeight &&
                    m.dmBitsPerPel == cur.dmBitsPerPel && m.dmDisplayFrequency == rate)
                    return m;
                i++;
                m = new DEVMODE(); m.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            }
            return null;
        }

        private void ApplyTest()
        {
            string sel = cmb.SelectedItem as string;
            if (sel == null) return;
            int rate;
            if (!int.TryParse(sel.Replace(" Hz", ""), out rate) || rate <= 0) { MessageBox.Show("无法识别的刷新率选项。"); return; }
            DEVMODE? mode = FindMode(rate);
            if (!mode.HasValue) { MessageBox.Show("未找到对应显示模式。"); return; }
            testing = mode.Value;
            testing.dmFields |= DM_DISPLAYFREQUENCY;
            int r = ChangeDisplaySettings(ref testing, 0);
            if (r != 0) { MessageBox.Show("无法应用该刷新率（返回码 " + r + "）。"); return; }
            keep.Enabled = true;
            countdown = 15;
            stat.Text = "新刷新率 " + rate + "Hz 已应用，" + countdown + " 秒后自动恢复。确认正常请点“保留此设置”。";
            revertTimer = new System.Windows.Forms.Timer();
            revertTimer.Interval = 1000;
            revertTimer.Tick += new EventHandler(delegate(object s, EventArgs e)
            {
                countdown--;
                if (countdown <= 0)
                {
                    revertTimer.Stop();
                    Revert();
                    stat.Text = "已自动恢复到原刷新率。";
                    keep.Enabled = false;
                }
                else stat.Text = "新刷新率 " + rate + "Hz 已应用，" + countdown + " 秒后自动恢复。确认正常请点“保留此设置”。";
            });
            revertTimer.Start();
        }

        private void Keep()
        {
            if (revertTimer != null) revertTimer.Stop();
            DEVMODE m = testing;
            int r = ChangeDisplaySettings(ref m, CDS_UPDATEREGISTRY);
            keep.Enabled = false;
            stat.ForeColor = Theme.Ok;
            stat.Text = r == 0 ? "已永久保留当前刷新率。" : "保存返回码 " + r + "（临时生效）。";
        }

        private void Revert()
        {
            DEVMODE m = original;
            ChangeDisplaySettings(ref m, 0);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (revertTimer != null) revertTimer.Stop();
            base.OnFormClosing(e);
        }
    }
}




