using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace BatchInstaller
{
    partial class MainForm
    {
        private RichTextBox driverLog;
        private Label driverStat;

        // ============ 驱动工具页 ============
        private void BuildDriverTab()
        {
            TabPage tab = new TabPage("驱动工具");
            tab.UseVisualStyleBackColor = true;
            tab.BackColor = Theme.Page;

            Label head = Theme.Title("驱动扫描 · 备份 · 升级");
            head.Location = new Point(16, 12);
            tab.Controls.Add(head);

            Label tip = Theme.Caption("重装系统后建议：① 先备份当前正常驱动 ② 缺驱动时用开源 Snappy Driver Installer（离线）智能匹配安装\n③ Dism++ 可管理驱动、更新、系统优化。开源工具均为绿色版，放在 Tools 目录即可调用。", 1000);
            tip.Location = new Point(16, 42);
            tip.Size = new Size(1000, 44);
            tip.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            tab.Controls.Add(tip);

            // 功能按钮区
            GroupBox gbAct = new GroupBox();
            gbAct.Text = "驱动维护";
            gbAct.Location = new Point(16, 92);
            gbAct.Size = new Size(1000, 96);
            gbAct.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gbAct.ForeColor = Theme.TextDark;

            Button bScan = Theme.Button("扫描第三方驱动", 140, "auto");
            bScan.Location = new Point(20, 30);
            bScan.Click += new EventHandler(delegate { DriverScan(); });
            Button bBackup = Theme.Button("备份全部驱动", 140, "auto");
            bBackup.Location = new Point(180, 30);
            bBackup.Click += new EventHandler(delegate { DriverBackup(); });
            Button bDevMgr = Theme.Button("设备管理器", 130, "auto");
            bDevMgr.Location = new Point(340, 30);
            bDevMgr.Click += new EventHandler(delegate { TryStart("mmc.exe", "devmgmt.msc", "设备管理器"); });
            Button bSdi = Theme.Button("开源驱动 SDI", 140, "auto");
            bSdi.Location = new Point(490, 30);
            bSdi.Click += new EventHandler(delegate { StartSdi(); });
            Button bDism = Theme.Button("启动 Dism++", 130, "ghost");
            bDism.Location = new Point(650, 30);
            bDism.Click += new EventHandler(delegate { StartDismpp(); });
            Button bInstallDrv = Theme.Button("安装驱动(文件夹)", 150, "accent");
            bInstallDrv.Location = new Point(800, 30);
            bInstallDrv.Click += new EventHandler(delegate { DriverInstallFromFolder(); });
            Button bExportDrv = Theme.Button("导出列表", 80, "ghost");
            bExportDrv.Location = new Point(960, 30);
            bExportDrv.Click += new EventHandler(ExportDriverList);
            Button bInstallSingle = Theme.Button("安装驱动(单个)", 120, "ghost");
            bInstallSingle.Location = new Point(1050, 30);
            bInstallSingle.Click += new EventHandler(DriverInstallSingle);
            gbAct.Controls.Add(bScan);
            gbAct.Controls.Add(bBackup);
            gbAct.Controls.Add(bDevMgr);
            gbAct.Controls.Add(bSdi);
            gbAct.Controls.Add(bDism);
            gbAct.Controls.Add(bInstallDrv);
            gbAct.Controls.Add(bExportDrv);
            gbAct.Controls.Add(bInstallSingle);

            driverStat = new Label();
            driverStat.Text = "就绪。";
            driverStat.Location = new Point(16, 196);
            driverStat.Size = new Size(1000, 22);
            driverStat.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            driverStat.ForeColor = Theme.TextGray;
            tab.Controls.Add(driverStat);

            driverLog = Theme.LogBox();
            driverLog.Location = new Point(16, 222);
            driverLog.Size = new Size(1000, 430);
            driverLog.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            tab.Controls.Add(driverLog);

            tab.Controls.Add(gbAct);
            tabs.TabPages.Add(tab);
        }

        private void DriverAppend(string text)
        {
            try
            {
                driverLog.BeginInvoke((MethodInvoker)delegate
                {
                    Theme.LogAppend(driverLog, text);
                });
            }
            catch { }
        }

        private void DriverSetStat(string text)
        {
            try { driverStat.BeginInvoke((MethodInvoker)delegate { driverStat.Text = text; }); } catch { }
        }

        // 导出驱动列表到文件
        // 安装单个驱动 INF 文件
        private void DriverInstallSingle(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "选择驱动 INF 文件";
                ofd.Filter = "驱动文件|*.inf|所有文件|*.*";
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                string infPath = ofd.FileName;
                if (MessageBox.Show("安装驱动：\n" + infPath + "\n\n设备会短暂中断，是否继续？", "安装驱动",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                Thread t = new Thread(delegate()
                {
                    try
                    {
                        DriverSetStat("正在安装驱动: " + Path.GetFileName(infPath));
                        DriverAppend("============ 安装驱动 ============");
                        string outp = RunCmdCapture("pnputil.exe", "/add-driver \"" + infPath + "\" /install", 120000);
                        DriverAppend(outp);
                        bool ok = outp.Contains("成功") || outp.Contains("已安装");
                        DriverSetStat(ok ? "驱动安装完成。" : "驱动安装可能失败，详见日志。");
                    }
                    catch (Exception ex)
                    {
                        DriverAppend("安装失败: " + ex.Message);
                        DriverSetStat("安装失败（需管理员权限）。");
                    }
                });
                t.IsBackground = true; t.Start();
            }
        }

        private void ExportDriverList(object sender, EventArgs e)
        {
            string outp = RunCmdCapture("pnputil.exe", "/enum-drivers");
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "导出驱动列表";
                sfd.FileName = "驱动列表_" + DateTime.Now.ToString("yyyyMMdd") + ".txt";
                sfd.Filter = "文本文件|*.txt";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(sfd.FileName, outp, new UTF8Encoding(true));
                    DriverAppend("驱动列表已导出: " + sfd.FileName);
                    MessageBox.Show("驱动列表已导出到：\n" + sfd.FileName, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex) { MessageBox.Show("导出失败: " + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        private void DriverScan()
        {
            Thread t = new Thread(delegate()
            {
                try
                {
                    DriverSetStat("正在扫描第三方驱动...");
                    DriverAppend("============ 第三方驱动列表（pnputil /enum-drivers）============");
                    string outp = RunCmdCapture("pnputil.exe", "/enum-drivers");
                    DriverAppend(outp);
                    int cnt = 0;
                    string dl = outp.ToLowerInvariant();
                    foreach (string ln in outp.Split('\n'))
                        if (dl.Contains("published name") || ln.Contains("发布名称")) cnt++;
                    DriverSetStat("扫描完成，共 " + cnt + " 个第三方驱动。");
                }
                catch (Exception ex)
                {
                    DriverAppend("扫描失败: " + ex.Message);
                    DriverSetStat("扫描失败。");
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void DriverBackup()
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "选择驱动备份保存目录";
                fbd.SelectedPath = Path.Combine(installRoot, "驱动备份");
                if (fbd.ShowDialog(this) != DialogResult.OK) return;
                string target = fbd.SelectedPath;
                App.EnsureDir(target);
                Thread t = new Thread(delegate()
                {
                    try
                    {
                        DriverSetStat("正在备份全部驱动到 " + target + " ...");
                        DriverAppend("============ 备份驱动 ============");
                        // 进度看门狗：每 5 秒统计目标目录已导出的 INF 数（备份大驱动集耗时较长）
                        bool backupDone = false;
                        Thread watchdog = new Thread(delegate()
                        {
                            int last = -1;
                            while (!backupDone)
                    {
                                Thread.Sleep(5000);
                                try
                                {
                                    int n = Directory.GetFiles(target, "*.inf", SearchOption.AllDirectories).Length;
                                    if (n != last)
                                    {
                                        last = n;
                                        DriverSetStat("备份中… 已导出 " + n + " 个驱动 INF");
                                        DriverAppend("  [进度] 已导出 " + n + " 个 INF");
                                    }
                                }
                                catch { }
                            }
                        });
                        watchdog.IsBackground = true;
                        watchdog.Start();
                        // 优先 pnputil（Win10 1607+）
                        string outp = RunCmdCapture("pnputil.exe", "/export-driver * \"" + target + "\"");
                        backupDone = true;
                        DriverAppend(outp);
                        bool ok = outp.Contains("成功") || outp.Contains("驱动程序包") || Directory.GetFiles(target, "*", SearchOption.AllDirectories).Length > 0;
                        if (!ok)
                        {
                            DriverAppend("pnputil 备份失败，尝试 DISM（兼容 Win7/8）...");
                            string outp2 = RunCmdCapture("dism.exe", "/online /export-driver /destination:\"" + target + "\"");
                            DriverAppend(outp2);
                        }
                        int count = Directory.GetFiles(target, "*.inf", SearchOption.AllDirectories).Length;
                        DriverAppend("备份完成，INF 文件数: " + count);
                        DriverSetStat("驱动备份完成，共 " + count + " 个 INF，保存于 " + target);
                        MessageBox.Show("驱动备份完成！\n共导出 " + count + " 个驱动 INF。\n保存目录：" + target,
                            App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        DriverAppend("备份失败: " + ex.Message);
                        DriverSetStat("备份失败（需管理员权限）。");
                    }
                });
                t.IsBackground = true;
                t.Start();
            }
        }

        // 安装驱动：选择含 .inf 的文件夹，pnputil 批量安装（Win7/8/10/11 通用，完全离线）
        private void DriverInstallFromFolder()
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "选择驱动文件夹（内含 .inf 驱动文件，可含子文件夹）";
                fbd.ShowNewFolderButton = false;
                if (fbd.ShowDialog(this) != DialogResult.OK) return;
                string folder = fbd.SelectedPath;
                int infCount = 0;
                try
                {
                    foreach (string f in Directory.GetFiles(folder, "*.inf", SearchOption.AllDirectories)) infCount++;
                }
                catch { }
                if (infCount == 0)
                {
                    MessageBox.Show("该文件夹下未找到 .inf 驱动文件。\n请选择解压后的驱动目录（可含子文件夹）。",
                        App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (MessageBox.Show("找到 " + infCount + " 个 .inf 驱动文件，将批量安装（pnputil /add-driver /install）。\n" +
                    "安装过程中设备会短暂中断，是否继续？", "安装驱动",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                Thread t = new Thread(delegate()
                {
                    try
                    {
                        DriverSetStat("正在安装驱动到 " + folder + " ...");
                        DriverAppend("============ 安装驱动（" + infCount + " 个 INF）============");
                        // 优先 pnputil（Win10 1607+ 支持通配符；Win7/8 用 /add-driver 逐个）
                        bool isWin10orLater = Environment.OSVersion.Version >= new Version(10, 0);
                        string cmdArgs = "/add-driver \"" + folder + "\\*.inf\" /install /subdirs";
                        if (!isWin10orLater)
                        {
                            // Win7/8：枚举子目录逐个安装
                            List<string> infs = new List<string>();
                            foreach (string f in Directory.GetFiles(folder, "*.inf", SearchOption.AllDirectories)) infs.Add("\"" + f + "\"");
                            if (infs.Count == 0) { DriverAppend("未找到 INF"); return; }
                            int ok = 0;
                            foreach (string inf in infs)
                            {
                                DriverAppend("安装: " + inf);
                                string o = RunCmdCapture("pnputil.exe", "/add-driver " + inf + " /install");
                                DriverAppend(o);
                                if (o.Contains("成功") || o.Contains("已安装") || o.Contains("already")) ok++;
                                Thread.Sleep(200);
                            }
                            DriverSetStat("驱动安装完成：成功 " + ok + " / 共 " + infs.Count);
                            DriverAppend("============ 安装结束：成功 " + ok + " / 共 " + infs.Count + " ====================");
                            return;
                        }
                        string outp = RunCmdCapture("pnputil.exe", cmdArgs, 10 * 60 * 1000);
                        DriverAppend(outp);
                        int okCount = 0;
                        foreach (string ln in outp.Split('\n')) if (ln.Contains("成功") || ln.Contains("已安装")) okCount++;
                        DriverSetStat("驱动安装完成：约 " + okCount + " 个成功（详见日志）");
                        DriverAppend("============ 安装结束 ====================");
                    }
                    catch (Exception ex)
                    {
                        DriverAppend("安装失败: " + ex.Message);
                        DriverSetStat("驱动安装失败（需管理员权限）。");
                    }
                });
                t.IsBackground = true;
                t.Start();
            }
        }

        private void StartSdi()
        {
            string dir = Path.Combine(App.ToolsDir, "SDI");
            string exe = FindArchExe(dir, new string[] { "SDIO_x64", "SDI_x64", "SDIO_R", "SDI_R", "SDIO" }, new string[] { "XP", "x86" });
            if (exe == null)
            {
                MissingTool("Snappy Driver Installer", "Tools\\SDI", "https://sdi-tool.org/");
                return;
            }
            TryStart(exe, "", "开源驱动 SDI");
        }

        private void StartDismpp()
        {
            string dir = Path.Combine(App.ToolsDir, "Dism++");
            string exe = FindArchExe(dir, new string[] { "Dism++x64", "Dism++ARM64", "Dism++" }, new string[] { "x86" });
            if (exe == null)
            {
                // 尝试目录任意 exe
                MissingTool("Dism++", "Tools\\Dism++", "https://github.com/Chuyu-Team/Dism-Multi-language/releases");
                return;
            }
            TryStart(exe, "", "Dism++");
        }

        // 按系统位数在目录中找最合适的 exe（64 位优先，回退任意）
        private string FindArchExe(string dir, string[] preferX64, string[] avoid)
        {
            if (!Directory.Exists(dir)) return null;
            List<string> exes = new List<string>(Directory.GetFiles(dir, "*.exe", SearchOption.AllDirectories));
            bool x64 = Environment.Is64BitOperatingSystem;
            // 64 位优先：命中偏好名且不含回避关键字
            if (x64)
            {
                foreach (string key in preferX64)
                {
                    foreach (string e in exes)
                    {
                        string n = Path.GetFileName(e).ToLowerInvariant();
                        if (n.Contains(key.ToLowerInvariant()) && !HasAny(n, avoid)) return e;
                    }
                }
            }
            // 回退：32 位专用（优先），再任意（同样回避关键字）
            foreach (string e in exes)
            {
                string n = Path.GetFileName(e).ToLowerInvariant();
                if ((n.Contains("x86") || n.Contains("32")) && !HasAny(n, avoid)) return e;
            }
            foreach (string e in exes)
            {
                string n = Path.GetFileName(e).ToLowerInvariant();
                if (!HasAny(n, avoid)) return e;
            }
            return exes.Count > 0 ? exes[0] : null;
        }

        private static bool HasAny(string s, string[] keys)
        {
            foreach (string k in keys) { if (s.Contains(k.ToLowerInvariant())) return true; }
            return false;
        }

        private void TryStart(string file, string args, string name)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = file;
                psi.Arguments = args;
                psi.UseShellExecute = true;
                if (File.Exists(file)) psi.WorkingDirectory = Path.GetDirectoryName(file);
                Process.Start(psi);
                Log("已启动: " + name);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法启动 " + name + "：\n" + ex.Message, App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void MissingTool(string name, string rel, string url)
        {
            if (MessageBox.Show("未找到 " + name + "，请下载后解压到：\n" + Path.Combine(App.BaseDir, rel) +
                "\n\n是否现在打开下载页面？", "缺少工具", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
            }
        }
    }
}
