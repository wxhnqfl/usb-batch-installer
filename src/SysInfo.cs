using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BatchInstaller
{
    partial class MainForm
    {        // ============ 系统信息页 ============
        private PerformanceCounter cpuCounter;
        private Label lblCpuVal, lblMemVal, lblStatic, lblDisks;
        private GroupBox gbMonitor;
        private ProgressBar cpuBar, memBar;
        private ulong memTotal;
        private List<string> diskLines = new List<string>();

        private void BuildSysInfoTab()
        {
            TabPage tab = new TabPage("系统信息");
            tab.UseVisualStyleBackColor = true;
            tab.BackColor = Theme.Page;

            // 不用 AutoScroll：本页内容在最小窗口(960x700)内放得下；
            // AutoScroll 面板在窄窗触发水平滚动时，Anchor Right 的分组框会被错误锚到滚动区右边缘而越界
            Panel panel = new Panel();
            panel.Dock = DockStyle.Fill;
            panel.AutoScroll = false;
            panel.BackColor = Theme.Page;

            Label head = Theme.Title("系统配置与实时状态");
            head.Location = new Point(16, 12);
            panel.Controls.Add(head);

            Button bExportSysInfo = Theme.Button("导出全部信息", 100, "ghost");
            bExportSysInfo.Location = new Point(300, 10);
            bExportSysInfo.Click += new EventHandler(delegate
            {
                using (SaveFileDialog sfd = new SaveFileDialog())
                {
                    sfd.Title = "导出系统信息";
                    sfd.FileName = "系统信息_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt";
                    sfd.Filter = "文本文件|*.txt";
                    if (sfd.ShowDialog() != DialogResult.OK) return;
                    try
                    {
                        string content = lblStatic.Text + "\n\n==== 磁盘使用情况 ====\n" + lblDisks.Text;
                        File.WriteAllText(sfd.FileName, content, new UTF8Encoding(true));
                        MessageBox.Show("系统信息已导出到：\n" + sfd.FileName, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex) { MessageBox.Show("导出失败: " + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
            });
            panel.Controls.Add(bExportSysInfo);

            Button bNetSpeed = Theme.Button("测网速", 80, "ghost");
            bNetSpeed.Location = new Point(420, 10);
            bNetSpeed.Click += new EventHandler(delegate
            {
                Thread t = new Thread(delegate()
                {
                    try
                    {
                        // 用 ping 估算延迟，用 PowerShell 测下载速度
                        string ping = Proc.Capture("ping.exe", "-n 5 223.5.5.5", 15000, null, null);
                        string dl = RunPsCapture("$ErrorActionPreference=\u0027SilentlyContinue\u0027; $url=\u0027https://speed.cloudflare.com/__down?bytes=10000000\u0027; $wc=New-Object System.Net.WebClient; $sw=[Diagnostics.Stopwatch]::StartNew(); $wc.DownloadFile($url,\u0027$env:TEMP\\netspeed_test.bin\u0027); $sw.Stop(); $mb=10; $sec=$sw.Elapsed.TotalSeconds; $speed=[math]::Round($mb/$sec,1); Remove-Item \u0027$env:TEMP\\netspeed_test.bin\u0027 -Force -EA SilentlyContinue; \u0027下载速度约 {0} MB/s (10MB / {1}s)\u0027 -f $speed,[math]::Round($sec,1)");
                        try { this.BeginInvoke((MethodInvoker)delegate {
                            new ToolOutputForm("网络速度测试", "==== Ping 延迟 ====\n" + ping + "\n\n==== 下载速度 ====\n" + dl, "综合测试").Show(this);
                        }); } catch { }
                    }
                    catch (Exception ex) { try { this.BeginInvoke((MethodInvoker)delegate { MessageBox.Show("测速失败: " + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }); } catch { } }
                });
                t.IsBackground = true; t.Start();
            });
            panel.Controls.Add(bNetSpeed);

            lblStatic = new Label();
            lblStatic.AutoSize = false;
            lblStatic.Location = new Point(16, 44);
            lblStatic.Size = new Size(912, 220);
            lblStatic.Font = new Font("Consolas", 9.5F);
            lblStatic.Text = "正在读取硬件信息...";
            panel.Controls.Add(lblStatic);

            // 实时监控
            gbMonitor = new GroupBox();
            gbMonitor.Text = "实时监控";
            gbMonitor.Location = new Point(16, 270);
            gbMonitor.Size = new Size(912, 200);
            gbMonitor.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);

            Label l1 = new Label(); l1.Text = "CPU 占用："; l1.Location = new Point(16, 32); l1.Size = new Size(80, 22); l1.ForeColor = Theme.TextDark; gbMonitor.Controls.Add(l1);
            cpuBar = Theme.ProgressBar(); cpuBar.Location = new Point(100, 32); cpuBar.Size = new Size(300, 18); gbMonitor.Controls.Add(cpuBar);
            lblCpuVal = new Label(); lblCpuVal.Location = new Point(410, 32); lblCpuVal.Size = new Size(120, 22); lblCpuVal.Font = Theme.FontBold; gbMonitor.Controls.Add(lblCpuVal);

            Label l2 = new Label(); l2.Text = "内存占用："; l2.Location = new Point(16, 66); l2.Size = new Size(80, 22); l2.ForeColor = Theme.TextDark; gbMonitor.Controls.Add(l2);
            memBar = Theme.ProgressBar(); memBar.Location = new Point(100, 66); memBar.Size = new Size(300, 18); gbMonitor.Controls.Add(memBar);
            lblMemVal = new Label(); lblMemVal.Location = new Point(410, 66); lblMemVal.Size = new Size(360, 22); lblMemVal.Font = Theme.FontBold; gbMonitor.Controls.Add(lblMemVal);

            // 磁盘区独立放在 CPU/内存 下方，用等宽多列文本，避免与进度条重叠或溢出
            Label ldisk = new Label(); ldisk.Text = "磁盘使用情况："; ldisk.Location = new Point(16, 104); ldisk.Size = new Size(110, 18);
            ldisk.Font = new Font("Microsoft YaHei UI", 9F); gbMonitor.Controls.Add(ldisk);
            lblDisks = new Label();
            lblDisks.AutoSize = false;
            lblDisks.Location = new Point(16, 124);
            lblDisks.Size = new Size(880, 56);
            lblDisks.Font = new Font("Consolas", 9.5F);
            gbMonitor.Controls.Add(lblDisks);

            panel.Controls.Add(gbMonitor);

            // 宽度统一由面板 Resize 手动设置，避免 AutoScroll/FlowLayoutPanel 锚定在窄窗越界
            panel.Resize += delegate(object s, EventArgs ea)
            {
                int w = panel.ClientSize.Width - 32;
                if (w < 300) w = 300;
                lblStatic.Width = w;
                gbMonitor.Width = w;
                lblDisks.Width = gbMonitor.ClientSize.Width - 32;
                RenderDisks();
            };

            tab.Controls.Add(panel);
            tabs.TabPages.Add(tab);

            // 静态信息后台读取
            Thread loadThread = new Thread(delegate() { LoadStaticInfo(); });
            loadThread.IsBackground = true;
            loadThread.Start();

            // 实时监控
            try
            {
                cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                cpuCounter.NextValue();
            }
            catch { cpuCounter = null; }
            memTotal = GetTotalMemory();
            System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
            timer.Interval = 1000;
            timer.Tick += new EventHandler(SysInfoTimer_Tick);
            timer.Start();
        }

        private ulong GetTotalMemory()
        {
            try
            {
                ManagementClass mc = new ManagementClass("Win32_ComputerSystem");
                foreach (ManagementObject mo in mc.GetInstances())
                {
                    return Convert.ToUInt64(mo["TotalPhysicalMemory"]);
                }
            }
            catch { }
            return 0;
        }

        // 通过注册表读取真实显存（字节），解决 Win32_VideoController.AdapterRAM 为 uint32、
        // 在 >4GB 显存的显卡上溢出（例如只显示 4095MB）的问题。虚拟显卡通常无此项则返回 0。
        private ulong GetGpuVramBytes(string pnpDeviceId)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (root == null) return 0;
                    foreach (string kn in root.GetSubKeyNames())
                    {
                        if (!System.Text.RegularExpressions.Regex.IsMatch(kn, "^[0-9]{4}$")) continue;
                        using (Microsoft.Win32.RegistryKey k = root.OpenSubKey(kn))
                        {
                            if (k == null) continue;
                            object mid = k.GetValue("MatchingDeviceId");
                            object qm = k.GetValue("HardwareInformation.qwMemorySize");
                            if (qm == null || mid == null) continue;
                            // MatchingDeviceId 是 PNPDeviceID 去掉实例后缀后的前缀
                            if (pnpDeviceId.Length > 0 &&
                                pnpDeviceId.StartsWith(mid.ToString(), StringComparison.OrdinalIgnoreCase))
                                return Convert.ToUInt64(qm);
                        }
                    }
                }
            }
            catch { }
            return 0;
        }

        private void LoadStaticInfo()
        {
            // 该线程在 UI 构建期启动，此时主窗体可能尚未显示、句柄未创建；先等待，避免 BeginInvoke 失败
            for (int w = 0; w < 50 && !IsHandleCreated; w++) Thread.Sleep(100);
            StringBuilder sb = new StringBuilder();
            // 更新 UI 的辅助（分段显示，避免某个查询挂起导致整页空白）
            // 注意：必须用主窗体 this.BeginInvoke，而不是 lblStatic.BeginInvoke。
            // 因为系统信息页在首次显示前，其内部控件（lblStatic）尚未创建窗口句柄，
            // 直接对控件 BeginInvoke 会抛异常并被吞掉，导致后台线程已跑完而界面永远停留在
            // “正在读取硬件信息”。主窗体句柄启动即存在，且对未创建句柄的控件赋值会被缓存。
            Action flush = delegate()
            {
                try
                {
                    if (lblStatic != null && !lblStatic.IsDisposed && !IsDisposed)
                    {
                        string text = sb.ToString();
                        BeginInvoke((MethodInvoker)delegate
                        {
                            try { if (lblStatic != null && !lblStatic.IsDisposed) lblStatic.Text = text; }
                            catch { }
                        });
                    }
                }
                catch { }
            };

            try
            {
                ManagementObjectSearcher os = new ManagementObjectSearcher("SELECT * FROM Win32_OperatingSystem");
                foreach (ManagementObject m in os.Get())
                {
                    sb.AppendLine("操作系统：" + m["Caption"] + " (" + m["OSArchitecture"] + ")  Build " + m["BuildNumber"]);
                    sb.AppendLine("计算机名：" + Environment.MachineName + "    当前用户：" + Environment.UserName);
                    // 开机时长 / 系统安装时间（WMI 返回 DMTF 格式，需转换）
                    try
                    {
                        string boot = m["LastBootUpTime"] == null ? "" : m["LastBootUpTime"].ToString();
                        string install = m["InstallDate"] == null ? "" : m["InstallDate"].ToString();
                        if (boot.Length > 0)
                        {
                            DateTime bd = ManagementDateTimeConverter.ToDateTime(boot);
                            TimeSpan up = DateTime.Now - bd;
                            if (up.TotalSeconds < 0) up = TimeSpan.Zero;
                            sb.AppendLine("开机时长：" + up.Days + " 天 " + up.Hours + " 小时（上次启动 " + bd.ToString("yyyy-MM-dd HH:mm") + "）");
                        }
                        if (install.Length > 0)
                        {
                            DateTime id = ManagementDateTimeConverter.ToDateTime(install);
                            sb.AppendLine("系统安装时间：" + id.ToString("yyyy-MM-dd HH:mm"));
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex) { sb.AppendLine("操作系统信息读取失败: " + ex.Message); }
            // Windows 激活状态
            try
            {
                string licensing = RunPsCapture("Get-CimInstance -ClassName SoftwareLicensingProduct -Filter 'PartialProductKey IS NOT NULL' | Where-Object { $_.Name -like '*Windows*' } | Select-Object Name,LicenseStatus | Format-List");
                if (licensing.Contains("LicenseStatus : 1"))
                    sb.AppendLine("Windows 激活状态：已激活");
                else if (licensing.Contains("LicenseStatus"))
                    sb.AppendLine("Windows 激活状态：未激活/其他");
            }
            catch { }
            flush();

            try
            {
                ManagementObjectSearcher cpu = new ManagementObjectSearcher("SELECT * FROM Win32_Processor");
                foreach (ManagementObject m in cpu.Get())
                {
                    sb.AppendLine("CPU：" + m["Name"].ToString().Trim() + "  (" + m["NumberOfCores"] + "核/" + m["NumberOfLogicalProcessors"] + "线程)");
                }
            }
            catch (Exception ex) { sb.AppendLine("CPU 信息读取失败: " + ex.Message); }
            flush();

            try
            {
                ulong mem = GetTotalMemory();
                if (mem > 0) sb.AppendLine("物理内存：" + Math.Round(mem / 1024.0 / 1024 / 1024, 1) + " GB");
            }
            catch (Exception ex) { sb.AppendLine("内存信息读取失败: " + ex.Message); }
            flush();

            try
            {
                ManagementObjectSearcher board = new ManagementObjectSearcher("SELECT * FROM Win32_BaseBoard");
                foreach (ManagementObject m in board.Get())
                {
                    sb.AppendLine("主板：" + m["Manufacturer"] + " " + m["Product"]);
                }
                // BIOS 版本
                ManagementObjectSearcher bios = new ManagementObjectSearcher("SELECT * FROM Win32_BIOS");
                foreach (ManagementObject m in bios.Get())
                {
                    sb.AppendLine("BIOS：" + (m["Manufacturer"] ?? "") + " " + (m["SMBIOSBIOSVersion"] ?? "") +
                        "  (" + (m["ReleaseDate"] == null ? "" : ManagementDateTimeConverter.ToDateTime(m["ReleaseDate"].ToString()).ToString("yyyy-MM-dd")) + ")");
                }
            }
            catch (Exception ex) { sb.AppendLine("主板/BIOS 信息读取失败: " + ex.Message); }
            flush();

            try
            {
                ManagementObjectSearcher gpu = new ManagementObjectSearcher("SELECT * FROM Win32_VideoController");
                foreach (ManagementObject m in gpu.Get())
                {
                    string gpuName = m["Name"] == null ? "显示适配器" : m["Name"].ToString();
                    string vram = "";
                    // 优先用注册表 qwMemorySize（64 位，可识别 >4GB 显存）
                    string pnp = m["PNPDeviceID"] == null ? "" : m["PNPDeviceID"].ToString();
                    ulong qm = GetGpuVramBytes(pnp);
                    if (qm > 0)
                        vram = "  (" + (qm >= 1073741824UL ? Math.Round(qm / 1073741824.0, 1) + " GB"
                                                           : (qm / 1048576UL) + " MB") + ")";
                    else
                    {
                        // 回退：AdapterRAM 是 uint32，>4GB 会溢出，仅兜底
                        try
                        {
                            object v = m["AdapterRAM"];
                            if (v != null)
                            {
                                uint ram = Convert.ToUInt32(v) / 1024 / 1024;
                                if (ram > 0) vram = "  (" + ram + " MB)";
                            }
                        }
                        catch { }
                    }
                    sb.AppendLine("显卡：" + gpuName + vram +
                        "  驱动：" + (m["DriverVersion"] == null ? "未知" : m["DriverVersion"].ToString()) +
                        "  (" + (m["AdapterCompatibility"] == null ? "" : m["AdapterCompatibility"].ToString()) + ")");
                }
            }
            catch (Exception ex) { sb.AppendLine("显卡信息读取失败: " + ex.Message); }
            flush();

            // GPU/CPU 温度（通过 ACPI 热区，部分主板支持）
            try
            {
                ManagementObjectSearcher thermal = new ManagementObjectSearcher("SELECT * FROM MSAcpi_ThermalZoneTemperature");
                bool hasTemp = false;
                foreach (ManagementObject m in thermal.Get())
                {
                    try
                    {
                        uint temp = Convert.ToUInt32(m["CurrentTemperature"]);
                        // ACPI 温度单位为 1/10 开尔文，需减 2731 得摄氏度
                        int celsius = (int)(temp / 10.0) - 273;
                        if (celsius > 0 && celsius < 120)
                        {
                            sb.AppendLine("温度：" + celsius + " °C");
                            hasTemp = true;
                            break;
                        }
                    }
                    catch { }
                }
                if (!hasTemp) sb.AppendLine("温度：主板未暴露 ACPI 热区（部分主板不支持）");
            }
            catch (Exception ex) { sb.AppendLine("温度信息读取失败: " + ex.Message); }
            flush();

            // 网络适配器（含链路速度）
            try
            {
                System.Net.NetworkInformation.NetworkInterface[] nics =
                    System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces();
                foreach (System.Net.NetworkInformation.NetworkInterface ni in nics)
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                    sb.AppendLine("网络：" + ni.Name + "  " + ni.Description +
                        "  " + (ni.Speed / 1000000) + " Mbps");
                }
            }
            catch (Exception ex) { sb.AppendLine("网络信息读取失败: " + ex.Message); }

            // IP 用非阻塞的 NetworkInterface，避免 Dns.GetHostEntry 反向解析挂起
            try
            {
                System.Net.NetworkInformation.NetworkInterface[] nics =
                    System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces();
                foreach (System.Net.NetworkInformation.NetworkInterface ni in nics)
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Ethernet &&
                        ni.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211) continue;
                    foreach (System.Net.NetworkInformation.UnicastIPAddressInformation ip in
                             ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                            sb.AppendLine("IP(" + ni.Name + ")：" + ip.Address);
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine("IP 信息读取失败: " + ex.Message); }
            // 磁盘健康 SMART 摘要（Win10/11：Get-PhysicalDisk）
            try
            {
                string ps = "Get-PhysicalDisk | Select-Object FriendlyName,MediaType,HealthStatus,OperationalStatus,Size | Format-Table -AutoSize";
                sb.AppendLine("================ 磁盘健康 ================");
                sb.AppendLine(RunPsCapture(ps));
            }
            catch { }
            flush();
        }

        private void SysInfoTimer_Tick(object sender, EventArgs e)
        {
            try
            {
                if (cpuCounter != null)
                {
                    float c = cpuCounter.NextValue();
                    int ci = (int)Math.Round(c);
                    if (ci < 0) ci = 0; if (ci > 100) ci = 100;
                    cpuBar.Value = ci;
                    lblCpuVal.Text = ci + " %";
                    lblCpuVal.ForeColor = ci > 85 ? Color.Firebrick : (ci > 60 ? Color.DarkOrange : ColorOk);
                }
                if (memTotal > 0)
                {
                    PerformanceCounter avail = new PerformanceCounter("Memory", "Available MBytes");
                    float availMb = avail.NextValue();
                    float totalMb = memTotal / 1024f / 1024f;
                    int usedPct = (int)Math.Round((totalMb - availMb) / totalMb * 100);
                    if (usedPct < 0) usedPct = 0; if (usedPct > 100) usedPct = 100;
                    memBar.Value = usedPct;
                    lblMemVal.Text = usedPct + " %  (可用 " + Math.Round(availMb / 1024, 1) + " GB / " + Math.Round(totalMb / 1024, 1) + " GB)";
                    lblMemVal.ForeColor = usedPct > 85 ? Color.Firebrick : (usedPct > 70 ? Color.DarkOrange : ColorOk);
                }
                diskLines.Clear();
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    if (d.IsReady && d.DriveType == DriveType.Fixed)
                    {
                        double usedPct = d.TotalSize == 0 ? 0 : (1 - d.AvailableFreeSpace / (double)d.TotalSize) * 100;
                        int totalGb = (int)Math.Round(d.TotalSize / 1073741824.0);
                        int freeGb = (int)Math.Round(d.AvailableFreeSpace / 1073741824.0);
                        diskLines.Add(d.Name + " 已用 " + usedPct.ToString("F0").PadLeft(3) + "%  " +
                            totalGb.ToString().PadLeft(5) + "GB·余 " + freeGb.ToString().PadLeft(5) + "GB");
                    }
                }
                RenderDisks();
            }
            catch { }
        }

        // 按磁盘标签当前宽度，等宽多列排版，窄窗自动减少列数、增加行数，绝不溢出
        private void RenderDisks()
        {
            if (lblDisks == null) return;
            if (diskLines.Count == 0) { lblDisks.Text = ""; return; }
            int colW = 0;
            using (Graphics g = lblDisks.CreateGraphics())
            {
                foreach (string s in diskLines)
                {
                    Size sz = TextRenderer.MeasureText(g, s + "      ", lblDisks.Font);
                    if (sz.Width > colW) colW = sz.Width;
                }
            }
            int avail = lblDisks.ClientSize.Width;
            int cols = colW > 0 ? avail / colW : 1;
            if (cols < 1) cols = 1;
            int rows = (int)Math.Ceiling(diskLines.Count / (double)cols);
            StringBuilder sb = new StringBuilder();
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int idx = r * cols + c;
                    if (idx < diskLines.Count)
                    {
                        string cell = diskLines[idx];
                        sb.Append(cell);
                        if (c < cols - 1)
                        {
                            // 用空格补齐到固定半角宽度（中文按 2 个半角折算）
                            int disp = 0;
                            foreach (char ch in cell) disp += (ch > 127 ? 2 : 1);
                            int target = 30;
                            int pad = target - disp;
                            if (pad < 2) pad = 2;
                            sb.Append(new string(' ', pad));
                        }
                    }
                }
                if (r < rows - 1) sb.AppendLine();
            }
            lblDisks.Text = sb.ToString();
            int lineH = lblDisks.Font.Height + 3;
            lblDisks.Height = rows * lineH;
        }

    }
}
