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
    {        // ============ 软件下载页 ============
        private void BuildDownloadTab()
        {
            TabPage tab = new TabPage("软件下载");
            tab.UseVisualStyleBackColor = true;

            // 版本数据（官方 Click-to-Run / ODT 通用 ProductId）
            officeEditions = new List<OfficeEdition>();
            officeEditions.Add(new OfficeEdition("Microsoft 365 企业应用", "O365ProPlusRetail", "Current"));
            officeEditions.Add(new OfficeEdition("Microsoft 365 家庭/个人", "O365HomePremRetail", "Current"));
            officeEditions.Add(new OfficeEdition("Microsoft 365 商业版", "O365BusinessRetail", "Current"));
            officeEditions.Add(new OfficeEdition("Office 2024 专业增强", "ProPlus2024Retail", "Perpetual2024"));
            officeEditions.Add(new OfficeEdition("Office 2024 家庭学生", "HomeStudent2024Retail", "Perpetual2024"));
            officeEditions.Add(new OfficeEdition("Office 2024 小型企业", "HomeBusiness2024Retail", "Perpetual2024"));
            officeEditions.Add(new OfficeEdition("Office 2021 专业增强", "ProPlus2021Retail", "Perpetual2021"));
            officeEditions.Add(new OfficeEdition("Office 2021 家庭学生", "HomeStudent2021Retail", "Perpetual2021"));
            officeEditions.Add(new OfficeEdition("Office 2021 小型企业", "HomeBusiness2021Retail", "Perpetual2021"));
            officeEditions.Add(new OfficeEdition("Office 2019 专业增强", "ProPlus2019Retail", "Perpetual2019"));
            officeEditions.Add(new OfficeEdition("Office 2019 家庭学生", "HomeStudent2019Retail", "Perpetual2019"));
            officeEditions.Add(new OfficeEdition("Office 2019 小型企业", "HomeBusiness2019Retail", "Perpetual2019"));

            Panel panel = new Panel();
            panel.Dock = DockStyle.Fill;
            panel.AutoScroll = true;

            Label head = Theme.Title("软件下载 · 系统激活");
            head.Location = new Point(16, 14);
            panel.Controls.Add(head);

            Label tip = Theme.Caption("Office 来自微软官方源，支持 ODT 自定义/在线/离线 IMG 三种官方安装方式。", 880);
            tip.Location = new Point(18, 40);
            tip.Size = new Size(880, 20);
            panel.Controls.Add(tip);

            // ---- Office 卡片 ----
            Panel officeCard = Theme.CardPanel(900, 150);
            officeCard.Location = new Point(16, 72);
            Label oTitle = new Label();
            oTitle.Text = "Office 正版安装（官方）";
            oTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            oTitle.AutoSize = true;
            oTitle.Location = new Point(14, 8);
            oTitle.ForeColor = Theme.TextDark;
            officeCard.Controls.Add(oTitle);

            Label lv = new Label(); lv.Text = "版本:"; lv.AutoSize = true; lv.Location = new Point(14, 32);
            officeCard.Controls.Add(lv);
            dlOfficeVer = Theme.ComboBox(300);
            dlOfficeVer.Location = new Point(54, 28);
            foreach (OfficeEdition e in officeEditions) dlOfficeVer.Items.Add(e.Label);
            dlOfficeVer.SelectedIndex = 6;
            officeCard.Controls.Add(dlOfficeVer);

            Label lb = new Label(); lb.Text = "位数:"; lb.AutoSize = true; lb.Location = new Point(368, 32);
            officeCard.Controls.Add(lb);
            dlOfficeBit = Theme.ComboBox(80);
            dlOfficeBit.Location = new Point(404, 28);
            dlOfficeBit.Items.Add("64 位"); dlOfficeBit.Items.Add("32 位");
            dlOfficeBit.SelectedIndex = 0;
            officeCard.Controls.Add(dlOfficeBit);

            Label ls = new Label(); ls.Text = "内容:"; ls.AutoSize = true; ls.Location = new Point(498, 32);
            officeCard.Controls.Add(ls);
            dlOfficeSuite = Theme.ComboBox(150);
            dlOfficeSuite.Location = new Point(534, 28);
            dlOfficeSuite.Items.Add("完整套件"); dlOfficeSuite.Items.Add("三件套(Word/Excel/PPT)");
            dlOfficeSuite.SelectedIndex = 0;
            officeCard.Controls.Add(dlOfficeSuite);

            Label lp = new Label(); lp.Text = "密钥(可选):"; lp.AutoSize = true; lp.Location = new Point(14, 58);
            officeCard.Controls.Add(lp);
            dlOfficePid = new TextBox();
            dlOfficePid.Location = new Point(94, 54);
            dlOfficePid.Size = new Size(280, 24);
            officeCard.Controls.Add(dlOfficePid);
            Label lpn = new Label();
            lpn.Text = "xxxxx-xxxxx-xxxxx-xxxxx-xxxxx，可留空";
            lpn.AutoSize = true; lpn.Location = new Point(380, 58); lpn.ForeColor = Theme.TextGray;
            officeCard.Controls.Add(lpn);

            Button btnOdt = Theme.Button("ODT 下载并安装", 160, "auto");
            btnOdt.Location = new Point(14, 84);
            btnOdt.Click += new EventHandler(delegate { OfficeAction(false); });
            officeCard.Controls.Add(btnOdt);
            Button btnWeb = Theme.Button("直接在线安装", 150, "auto");
            btnWeb.Location = new Point(184, 84);
            btnWeb.Click += new EventHandler(delegate { OfficeWebInstall(); });
            officeCard.Controls.Add(btnWeb);
            Button btnImg = Theme.Button("下载离线 IMG", 150, "auto");
            btnImg.Location = new Point(344, 84);
            btnImg.Click += new EventHandler(delegate { OfficeDownloadImg(); });
            officeCard.Controls.Add(btnImg);
            Button btnDlOnly = Theme.Button("仅下载源文件", 150, "ghost");
            btnDlOnly.Location = new Point(504, 84);
            btnDlOnly.Click += new EventHandler(delegate { OfficeAction(true); });
            officeCard.Controls.Add(btnDlOnly);

            Label onote = new Label();
            onote.Text = "全部来自微软官方服务器；ODT 支持三件套/自定义，直接在线安装最省事，离线 IMG 含 32+64 位。需有合法授权才能激活。";
            onote.AutoSize = false; onote.Location = new Point(14, 122);
            onote.Size = new Size(868, 20); onote.ForeColor = Theme.TextGray;
            officeCard.Controls.Add(onote);
            panel.Controls.Add(officeCard);

            // ---- 下载管理器链接卡片 ----
            Panel dlCard = Theme.CardPanel(900, 60);
            dlCard.Location = new Point(16, 236);
            Label dTitle = new Label();
            dTitle.Text = "下载管理器";
            dTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            dTitle.AutoSize = true; dTitle.Location = new Point(14, 8);
            dTitle.ForeColor = Theme.TextDark;
            dlCard.Controls.Add(dTitle);
            Label dDesc = new Label();
            dDesc.Text = "Mister Download Manager —— 轻量级下载管理器，浏览器扩展支持多线程下载。";
            dDesc.AutoSize = true; dDesc.Location = new Point(14, 30);
            dDesc.ForeColor = Theme.TextGray;
            dlCard.Controls.Add(dDesc);
            Button btnDlMgr = Theme.Button("打开官网", 120, "accent");
            btnDlMgr.Location = new Point(600, 14);
            btnDlMgr.Click += new EventHandler(delegate { OpenUrl("https://misterdownloadmanager.com/zh-hans/"); });
            dlCard.Controls.Add(btnDlMgr);
            panel.Controls.Add(dlCard);

            // ---- 游戏平台卡片 ----
            List<GamePlatform> games = new List<GamePlatform>();
            games.Add(new GamePlatform("Steam", "https://cdn.fastly.steamstatic.com/client/installer/SteamSetup.exe", "SteamSetup.exe", false));
            games.Add(new GamePlatform("Epic Games", "https://launcher-public-service-prod06.ol.epicgames.com/launcher/api/installer/download/EpicGamesLauncherInstaller.msi", "EpicGamesLauncherInstaller.msi", false));
            games.Add(new GamePlatform("WeGame", "https://www.wegame.com.cn/client/index.html", "", true));
            games.Add(new GamePlatform("EA App", "https://origin-a.akamaihd.net/EA-Desktop-Client-Download/installer-releases/EAappInstaller.exe", "EAappInstaller.exe", false));
            games.Add(new GamePlatform("GOG Galaxy", "https://content-system.gog.com/open_link/download?path=/open/galaxy/client/2.0.46.133/setup_galaxy_2.0.46.133.exe", "GOGGalaxySetup.exe", false));
            games.Add(new GamePlatform("Battle.net", "https://www.battle.net/download/getInstallerForGame?os=win&gameProgram=BNET&version=Live", "BattleNetSetup.exe", false));
            games.Add(new GamePlatform("Ubisoft Connect", "https://ubi.li/4vxt9", "UbisoftConnectInstaller.exe", false));
            games.Add(new GamePlatform("Discord", "https://discord.com/api/download?platform=win", "DiscordSetup.exe", false));

            Panel gameCard = Theme.CardPanel(900, 128);
            gameCard.Location = new Point(16, 308);
            Label gTitle = new Label();
            gTitle.Text = "游戏平台下载（官方）";
            gTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            gTitle.AutoSize = true; gTitle.Location = new Point(14, 8);
            gTitle.ForeColor = Theme.TextDark;
            gameCard.Controls.Add(gTitle);
            Label gDesc = new Label();
            gDesc.Text = "点击直接下载官方安装包（WeGame 打开官方下载页）；下载完成后自动启动安装。";
            gDesc.AutoSize = true; gDesc.Location = new Point(14, 28); gDesc.ForeColor = Theme.TextGray;
            gameCard.Controls.Add(gDesc);
            Button bDlAll = Theme.Button("一键下载全部", 120, "accent");
            bDlAll.Location = new Point(700, 10);
            bDlAll.Click += new EventHandler(delegate
            {
                if (MessageBox.Show("将依次下载 " + games.Count + " 个游戏平台安装包（WeGame 打开网页），确定？", "一键下载全部",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                foreach (GamePlatform gp in games)
                    DownloadGamePlatform(gp);
            });
            gameCard.Controls.Add(bDlAll);
            for (int i = 0; i < games.Count; i++)
            {
                GamePlatform gp = games[i];
                int row = i / 4;
                int col = i % 4;
                Button gb = Theme.Button(gp.Name, 180, "auto");
                gb.Location = new Point(14 + col * 190, 50 + row * 40);
                gb.Click += new EventHandler(delegate { DownloadGamePlatform(gp); });
                gameCard.Controls.Add(gb);
            }
            panel.Controls.Add(gameCard);

            // ---- 激活状态卡片 ----
            Panel actCard = Theme.CardPanel(900, 106);
            actCard.Location = new Point(16, 364);
            Label aTitle = new Label();
            aTitle.Text = "激活状态查询";
            aTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            aTitle.AutoSize = true; aTitle.Location = new Point(14, 8);
            aTitle.ForeColor = Theme.TextDark;
            actCard.Controls.Add(aTitle);
            Button btnQw = Theme.Button("查询 Windows", 120, "auto");
            btnQw.Location = new Point(14, 34);
            btnQw.Click += new EventHandler(delegate { QueryActivation(false); });
            actCard.Controls.Add(btnQw);
            Button btnQo = Theme.Button("查询 Office", 120, "auto");
            btnQo.Location = new Point(144, 34);
            btnQo.Click += new EventHandler(delegate { QueryActivation(true); });
            actCard.Controls.Add(btnQo);
            dlActResult = new Label();
            dlActResult.Text = "点击上方按钮查询当前授权状态。";
            dlActResult.AutoSize = false;
            dlActResult.Location = new Point(14, 70);
            dlActResult.Size = new Size(868, 32);
            dlActResult.Font = new Font("Consolas", 9F);
            actCard.Controls.Add(dlActResult);
            panel.Controls.Add(actCard);

            // ---- 产品密钥卡片 ----
            Panel keyCard = Theme.CardPanel(900, 84);
            keyCard.Location = new Point(16, 470);
            Label kTitle = new Label();
            kTitle.Text = "产品密钥激活（官方途径）";
            kTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            kTitle.AutoSize = true; kTitle.Location = new Point(14, 8);
            kTitle.ForeColor = Theme.TextDark;
            keyCard.Controls.Add(kTitle);
            Label lk = new Label(); lk.Text = "密钥:"; lk.AutoSize = true; lk.Location = new Point(14, 38);
            keyCard.Controls.Add(lk);
            dlWinKey = Theme.TextBox(280);
            dlWinKey.Location = new Point(54, 34);
            keyCard.Controls.Add(dlWinKey);
            Button btnKey = Theme.Button("安装并激活", 130, "accent");
            btnKey.Location = new Point(344, 32);
            btnKey.Click += new EventHandler(delegate { ActivateWithKey(); });
            keyCard.Controls.Add(btnKey);
            Label kn = new Label();
            kn.Text = "使用你自己的正版密钥，调用 slmgr 官方途径（需管理员、需联网）。";
            kn.AutoSize = true; kn.Location = new Point(14, 62); kn.ForeColor = Theme.TextGray;
            keyCard.Controls.Add(kn);
            panel.Controls.Add(keyCard);

            // ---- 第三方工具卡片 ----
            Panel tpCard = Theme.CardPanel(900, 124);
            tpCard.Location = new Point(16, 554);
            Label tTitle = new Label();
            tTitle.Text = "第三方工具（非官方 · 风险自负）";
            tTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            tTitle.AutoSize = true; tTitle.Location = new Point(14, 8);
            tTitle.ForeColor = Theme.Danger;
            tpCard.Controls.Add(tTitle);
            Label tWarn = new Label();
            tWarn.Text = "以下为第三方开源/破解方案，可能被杀软报毒、存在法律与安全风险。点击即执行（每次都有风险确认）；\n请自行评估并确认你有合法授权。Win7 运行 MAS 需 PowerShell 3.0+。";
            tWarn.AutoSize = false; tWarn.Location = new Point(14, 30);
            tWarn.Size = new Size(868, 28); tWarn.ForeColor = Theme.TextGray;
            tpCard.Controls.Add(tWarn);
            Button btnMas = Theme.Button("MAS 项目页", 120, "ghost");
            btnMas.Location = new Point(14, 62);
            btnMas.Click += new EventHandler(delegate { OpenUrl("https://massgrave.dev/"); });
            tpCard.Controls.Add(btnMas);
            Button btnMasCmd = Theme.Button("MAS 一键激活", 140, "danger");
            btnMasCmd.Location = new Point(144, 62);
            btnMasCmd.Click += new EventHandler(delegate { RunMasActivation(); });
            tpCard.Controls.Add(btnMasCmd);
            TextBox txtMasCmd = new TextBox();
            txtMasCmd.Text = "irm https://get.activated.win | iex";
            txtMasCmd.ReadOnly = true;
            txtMasCmd.Location = new Point(14, 94); txtMasCmd.Size = new Size(430, 24);
            tpCard.Controls.Add(txtMasCmd);
            Label lblMasHint = new Label();
            lblMasHint.Text = "点击按钮直接以管理员身份执行，无需手动粘贴。";
            lblMasHint.AutoSize = true; lblMasHint.Location = new Point(450, 98);
            lblMasHint.ForeColor = Theme.TextGray;
            tpCard.Controls.Add(lblMasHint);
            panel.Controls.Add(tpCard);

            // 横向宽度手动跟随（卡片内控件继续使用相对卡片的锚定/绝对定位）
            panel.Resize += delegate(object s, EventArgs ea)
            {
                int w = panel.ClientSize.Width - 34;
                if (w < 320) w = 320;
                tip.Width = w;
                officeCard.Width = w;
                dlCard.Width = w;
                gameCard.Width = w;
                actCard.Width = w;
                keyCard.Width = w;
                tpCard.Width = w;
            };

            // 切到本页时让面板获得焦点，保证小屏幕下鼠标滚轮滚动有效（AutoScroll 保底）
            tab.Enter += delegate(object s, EventArgs ea) { try { panel.Focus(); } catch { } };

            // 底部状态行（始终可见，不随内容滚动）
            dlStatus = new Label();
            dlStatus.Text = "就绪。";
            dlStatus.Dock = DockStyle.Bottom;
            dlStatus.Height = 26;
            dlStatus.TextAlign = ContentAlignment.MiddleLeft;
            dlStatus.Padding = new Padding(8, 0, 0, 0);
            dlStatus.BorderStyle = BorderStyle.Fixed3D;

            tab.Controls.Add(panel);
            tab.Controls.Add(dlStatus);
            tabs.TabPages.Add(tab);
        }

        // ---- Office 配置 XML（ODT） ----
        private string BuildOfficeConfigXml()
        {
            int vi = dlOfficeVer.SelectedIndex;
            if (vi < 0) vi = 0;
            OfficeEdition ed = officeEditions[vi];
            string bit = dlOfficeBit.SelectedIndex == 1 ? "32" : "64";
            string pidkey = dlOfficePid.Text.Trim();
            string pidAttr = "";
            if (pidkey.Length >= 25) pidAttr = " PIDKEY=\"" + pidkey + "\"";
            StringBuilder excludes = new StringBuilder();
            if (dlOfficeSuite.SelectedIndex == 1)
            {
                string[] ex = new string[] { "Access", "Outlook", "OneNote", "Publisher", "OneDrive", "Teams", "Groove", "Lync", "Bing" };
                foreach (string x in ex)
                    excludes.Append("        <ExcludeApp ID=\"" + x + "\" />\n");
            }
            return
"<Configuration>\n" +
"  <Add OfficeClientEdition=\"" + bit + "\" Channel=\"" + ed.Channel + "\">\n" +
"    <Product ID=\"" + ed.ProductId + "\"" + pidAttr + ">\n" +
"      <Language ID=\"zh-cn\" />\n" +
             excludes.ToString() +
"    </Product>\n" +
"  </Add>\n" +
"  <Property Name=\"FORCEAPPSHUTDOWN\" Value=\"TRUE\" />\n" +
"  <Property Name=\"AUTOACTIVATE\" Value=\"0\" />\n" +
"  <Updates Enabled=\"TRUE\" />\n" +
"</Configuration>\n";
        }

        // ---- ODT 下载并安装 ----
        private void OfficeAction(bool downloadOnly)
        {
            // 仅下载模式：让用户选择源文件保存目录（U盘场景：下好一次，之后离线安装）
            string destFolder = null;
            if (downloadOnly)
            {
                using (FolderBrowserDialog fd = new FolderBrowserDialog())
                {
                    fd.Description = "选择 Office 源文件保存目录（首次下载，之后可离线安装）";
                    if (fd.ShowDialog() != DialogResult.OK) return;
                    destFolder = fd.SelectedPath;
                }
            }
            new Thread(delegate()
            {
                try
                {
                    string setup = Path.Combine(App.ToolsDir, "ODT", "setup.exe");
                    if (!File.Exists(setup))
                    {
                        Log("未找到内置 ODT setup.exe，请补全 Tools\\ODT");
                        SetDlStatus("缺少 ODT，无法操作");
                        return;
                    }
                    string work = downloadOnly && destFolder != null
                        ? destFolder
                        : Path.Combine(Path.GetTempPath(), "OfficeDeploy");
                    App.EnsureDir(work);
                    string cfg = Path.Combine(work, "config.xml");
                    File.WriteAllText(cfg, BuildOfficeConfigXml(), Encoding.UTF8);
                    // 仅下载：在源目录运行 ODT /download（源文件直接落到目标目录）
                    if (downloadOnly)
                    {
                        string localSetup = Path.Combine(work, "setup.exe");
                        File.Copy(setup, localSetup, true);
                        SetDlStatus("正在下载 Office 源文件到 " + work + " ...");
                        Log("下载 Office 源文件到: " + work);
                        int codeDl = RunProcessWait(localSetup, "/download \"" + cfg + "\"", false, 60 * 60 * 1000);
                        Log("Office 源文件下载结束，退出码 " + codeDl);
                        SetDlStatus(codeDl == 0 ? "源文件下载完成，保存在 " + work : "下载未完成/退出码 " + codeDl);
                        return;
                    }
                    Log("已生成 Office 配置: " + cfg);
                    SetDlStatus("正在下载并安装 Office...");
                    int code = RunProcessWait(setup, "/configure \"" + cfg + "\"", false, 90 * 60 * 1000);
                    Log("Office 安装结束，退出码 " + code);
                    SetDlStatus(code == 0 ? "完成" : "未完成/退出码 " + code);
                }
                catch (Exception ex) { Log("Office 操作异常: " + ex.Message); SetDlStatus("操作失败"); }
            }).Start();
        }

        // ---- 直接在线安装（官方 c2rsetup 引导器） ----
        private void OfficeWebInstall()
        {
            new Thread(delegate()
            {
                try
                {
                    int vi = dlOfficeVer.SelectedIndex;
                    if (vi < 0) vi = 0;
                    OfficeEdition ed = officeEditions[vi];
                    string plat = dlOfficeBit.SelectedIndex == 1 ? "X86" : "X64";
                    string url = "https://c2rsetup.officeapps.live.com/c2r/download.aspx?productReleaseID=" + ed.ProductId + "&platform=" + plat + "&language=zh-cn";
                    SetDlStatus("正在下载官方在线安装引导器...");
                    string file = DownloadFile(url, "office_web_setup.exe");
                    if (file == null)
                    {
                        Log("在线引导器下载失败，改用浏览器打开");
                        OpenUrl(url);
                        SetDlStatus("请在浏览器中运行");
                        return;
                    }
                    SetDlStatus("启动官方在线安装...");
                    Log("启动 Office 在线安装引导器");
                    ProcessStartInfo si = new ProcessStartInfo(file);
                    si.UseShellExecute = true;
                    Process.Start(si);
                }
                catch (Exception ex) { Log("在线安装异常: " + ex.Message); SetDlStatus("操作失败"); }
            }).Start();
        }

        // ---- 下载离线 IMG ----
        private void OfficeDownloadImg()
        {
            int vi = dlOfficeVer.SelectedIndex;
            if (vi < 0) vi = 0;
            OfficeEdition ed = officeEditions[vi];
            string folder;
            using (FolderBrowserDialog fd = new FolderBrowserDialog())
            {
                fd.Description = "选择保存 Office 离线 IMG 的位置（文件较大，约 2-4GB）";
                if (fd.ShowDialog() != DialogResult.OK) return;
                folder = fd.SelectedPath;
            }
            string url = "https://officecdn.microsoft.com/sg/492350f6-3a01-4f97-b9c0-c7c6ddf67d60/media/zh-CN/" + ed.ProductId + ".img";
            string dest = Path.Combine(folder, ed.ProductId + ".img");
            new Thread(delegate()
            {
                try
                {
                    SetDlStatus("正在下载离线 IMG，请耐心等待...");
                    Log("下载离线 IMG: " + url);
                    string done = Net.Download(url, dest, delegate(string prog)
                    {
                        SetDlStatus(prog);
                    }, 60 * 60 * 1000);
                    if (done == null) { SetDlStatus("下载失败，请检查网络后重试"); return; }
                    SetDlStatus("离线 IMG 下载完成");
                    Log("离线 IMG 已保存: " + dest);
                }
                catch (Exception ex) { Log("离线 IMG 下载失败: " + ex.Message); SetDlStatus("下载失败"); }
            }).Start();
        }

        // ---- 游戏平台下载 ----
        // ---- IDM 下载 ----
        private void DownloadIdm()
        {
            new Thread(delegate()
            {
                SetDlStatus("正在下载 IDM 官方安装包...");
                string file = DownloadFile("https://download.internetdownloadmanager.com/idman643build15.exe", "idm_setup.exe");
                if (file == null)
                {
                    Log("IDM 直链下载失败，打开官方下载页");
                    OpenUrl("https://www.internetdownloadmanager.com/download.html");
                    SetDlStatus("请在打开的页面下载");
                    return;
                }
                SetDlStatus("IDM 下载完成，启动安装");
                try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); }
                catch (Exception ex) { Log("启动 IDM 安装失败: " + ex.Message); }
            }).Start();
        }

        private void DownloadGamePlatform(GamePlatform gp)
        {
            if (gp.OpenPage)
            {
                OpenUrl(gp.Url);
                SetDlStatus("已打开 " + gp.Name + " 官方下载页，请点击下载");
                return;
            }
            new Thread(delegate()
            {
                SetDlStatus("正在下载 " + gp.Name + " 官方安装包...");
                string file = DownloadFile(gp.Url, gp.SaveAs, delegate(string prog)
                {
                    SetDlStatus(prog);
                });
                if (file == null)
                {
                    Log(gp.Name + " 直链下载失败，改用浏览器打开");
                    OpenUrl(gp.Url);
                    SetDlStatus("请在浏览器中下载 " + gp.Name);
                    return;
                }
                SetDlStatus(gp.Name + " 下载完成，启动安装");
                try { Process.Start(new ProcessStartInfo(file) { UseShellExecute = true }); }
                catch (Exception ex) { Log("启动 " + gp.Name + " 安装失败: " + ex.Message); }
            }).Start();
        }

        // ---- 激活状态查询 ----
        private void QueryActivation(bool office)
        {
            new Thread(delegate()
            {
                try
                {
                    StringBuilder sb = new StringBuilder();
                    ManagementObjectSearcher s = new ManagementObjectSearcher(
                        "SELECT Name, Description, LicenseStatus FROM SoftwareLicensingProduct WHERE PartialProductKey IS NOT NULL");
                    foreach (ManagementObject mo in s.Get())
                    {
                        string name = mo["Name"] == null ? "" : mo["Name"].ToString();
                        string desc = mo["Description"] == null ? "" : mo["Description"].ToString();
                        string both = name + " " + desc;
                        bool isWin = both.Contains("Windows") || both.Contains("Operating System");
                        bool isOffice = both.Contains("Office") || both.Contains("O365");
                        bool match = office ? isOffice : isWin;
                        if (!match) continue;
                        int ls = Convert.ToInt32(mo["LicenseStatus"]);
                        sb.Append(name + " : " + LicenseStatusText(ls) + "\n");
                    }
                    string result = sb.ToString();
                    if (result.Length == 0)
                        result = office ? "未检测到已安装密钥的 Office。" : "未检测到已安装密钥的 Windows。";
                    SetActResult(result);
                }
                catch (Exception ex) { SetActResult("查询失败: " + ex.Message); }
            }).Start();
        }

        private string LicenseStatusText(int st)
        {
            switch (st)
            {
                case 0: return "未授权";
                case 1: return "已授权(已激活)";
                case 2: return "初始宽限期";
                case 3: return "宽限期(附加)";
                case 4: return "非正版宽限期";
                case 5: return "通知期";
                case 6: return "延长宽限期";
                default: return "未知状态(" + st + ")";
            }
        }

        // ---- 自有密钥激活（slmgr） ----
        private void ActivateWithKey()
        {
            string key = dlWinKey.Text.Trim();
            if (key.Length < 25)
            {
                SetActResult("请输入 25 位产品密钥（xxxxx-xxxxx-xxxxx-xxxxx-xxxxx）。");
                return;
            }
            new Thread(delegate()
            {
                string sysDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
                string slmgr = Path.Combine(sysDir, "slmgr.vbs");
                string cscript = Path.Combine(sysDir, "cscript.exe");
                SetDlStatus("正在安装密钥...");
                int c1 = RunProcessWait(cscript, "//Nologo \"" + slmgr + "\" /ipk " + key, true, 2 * 60 * 1000);
                Log("安装密钥退出码 " + c1);
                SetDlStatus("正在联网激活...");
                int c2 = RunProcessWait(cscript, "//Nologo \"" + slmgr + "\" /ato", true, 5 * 60 * 1000);
                Log("激活退出码 " + c2);
                SetDlStatus(c2 == 0 ? "激活完成，请刷新状态" : "激活未完成/退出码 " + c2);
                QueryActivation(false);
            }).Start();
        }

        // ---- 下载页 UI 辅助 ----
        private void SetDlStatus(string text)
        {
            try
            {
                if (dlStatus != null)
                {
                    if (InvokeRequired) BeginInvoke((MethodInvoker)delegate { dlStatus.Text = text; });
                    else dlStatus.Text = text;
                }
            }
            catch { }
            Log(text);
        }

        private void SetActResult(string text)
        {
            try
            {
                if (dlActResult != null)
                {
                    if (InvokeRequired) BeginInvoke((MethodInvoker)delegate { dlActResult.Text = text; });
                    else dlActResult.Text = text;
                }
            }
            catch { }
        }

        private void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { }
        }

        private void RunMasActivation()
        {
            DialogResult dr = MessageBox.Show(
                "即将以管理员身份运行第三方 MAS 激活脚本（非微软官方）：\n\n" +
                "MAS 脚本已随包内置（Tools\\MAS\\MAS_AIO.cmd），离线可用，\n" +
                "直接以管理员身份运行，无需联网下载脚本本体。\n\n" +
                "该脚本用于 Windows/Office 激活，可能被杀软报毒；请确认你使用自有合法授权。\n是否继续？",
                "风险确认 · MAS 激活", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (dr != DialogResult.Yes) return;

            if (!Program.IsAdmin())
            {
                if (Program.IsLuaOff())
                {
                    SetDlStatus("UAC 已关闭且程序未以管理员运行，无法自动提权");
                    MessageBox.Show("当前系统已关闭 UAC（EnableLUA=0），无法自动弹窗提权，且本程序未以管理员身份运行。\n\n" +
                        "请先退出本程序，然后右键本程序 → 以管理员身份运行，再点“MAS 一键激活”。",
                        App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = Assembly.GetExecutingAssembly().Location;
                    psi.Arguments = "-noelev -mas";
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    SetDlStatus("已请求管理员权限，请在 UAC 弹窗中点击“是”，将自动继续");
                    return;
                }
                catch (Exception ex)
                {
                    Log("MAS 提权失败: " + ex.Message);
                    SetDlStatus("提权失败: " + ex.Message);
                    return;
                }
            }
            RunMasActivationCore();
        }

        private void RunMasActivationCore()
        {
            try
            {
                string masCmd = Path.Combine(App.ToolsDir, "MAS", "MAS_AIO.cmd");
                if (!File.Exists(masCmd))
                {
                    SetDlStatus("未找到内置 MAS_AIO.cmd，正在下载...");
                    string tmp = Path.Combine(Path.GetTempPath(), "MAS_AIO.cmd");
                    if (File.Exists(tmp)) { try { File.Delete(tmp); } catch { } }
                    bool ok = false;
                    string[] urls = new string[] {
                        "https://dev.azure.com/massgrave/Microsoft-Activation-Scripts/_apis/git/repositories/Microsoft-Activation-Scripts/items?path=/MAS/All-In-One-Version-KL/MAS_AIO.cmd&versionType=Commit&version=05c4f881efec946c0040cdd552d1afa9a519704b",
                        "https://raw.githubusercontent.com/massgravel/Microsoft-Activation-Scripts/05c4f881efec946c0040cdd552d1afa9a519704b/MAS/All-In-One-Version-KL/MAS_AIO.cmd",
                        "https://git.activated.win/Microsoft-Activation-Scripts/plain/MAS/All-In-One-Version-KL/MAS_AIO.cmd?id=05c4f881efec946c0040cdd552d1afa9a519704b"
                    };
                    foreach (string u in urls)
                    {
                        try
                        {
                            using (System.Net.WebClient wc = new System.Net.WebClient())
                            {
                                try { wc.Proxy = System.Net.WebRequest.GetSystemWebProxy(); } catch { }
                                wc.DownloadFile(u, tmp);
                            }
                            if (new FileInfo(tmp).Length > 50000) { ok = true; break; }
                        }
                        catch { }
                    }
                    if (!ok)
                    {
                        SetDlStatus("MAS_AIO.cmd 下载失败，已打开官方项目页");
                        OpenUrl("https://massgrave.dev/");
                        return;
                    }
                    masCmd = tmp;
                }
                ProcessStartInfo si = new ProcessStartInfo();
                si.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
                si.Arguments = "/c \"\"" + masCmd + "\"\"";
                si.WorkingDirectory = Path.GetDirectoryName(masCmd);
                si.UseShellExecute = true;
                Process.Start(si);
                SetDlStatus("已启动 MAS 激活菜单，请按提示选择（1=HWID 激活 Windows 等）");
            }
            catch (Exception ex)
            {
                Log("MAS 启动异常: " + ex.ToString());
                SetDlStatus("启动失败: " + ex.Message);
                try { Clipboard.SetText("irm https://get.activated.win | iex"); } catch { }
                MessageBox.Show("MAS 启动失败：" + ex.Message + "\n\n已将命令 irm https://get.activated.win | iex 复制到剪贴板，可手动粘贴到管理员 PowerShell 中运行。",
                    App.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

    }
}
