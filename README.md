# 软件一键批量安装器 · U盘装机工具箱

> Windows 重装系统后的 U 盘装机随身工具箱：批量静默安装软件、修复运行库、装驱动、系统优化与清理。
> 绿色单文件 · 离线可用 · 支持 Windows 7 / 8 / 10 / 11

- 作者：一起去郊游（QQ 597406015）
- 当前版本：v6.9
- 技术栈：C# / .NET Framework 4.0 WinForms（C# 5 语法，系统自带 `csc.exe` 即可编译，无需 Visual Studio）
- 开源协议：MIT

---

## 下载

不想自己编译？直接到 [**Releases**](https://github.com/wxhnqfl/usb-batch-installer/releases) 下载现成文件：

| 文件 | 说明 |
|---|---|
| `usb-batch-installer-v6.9.exe` | 单文件绿色版，双击即用；首次运行会弹 UAC，点「是」 |
| `usb-batch-installer-v6.9.zip` | 便携包：exe + `启动装机工具箱.bat` + `bootstrap.ps1` + `使用说明.txt`，解压到 U 盘即可 |

> 两个文件都只含主程序。`Tools\` 离线资源（7-Zip、VC++/DX 运行库、Dism++、ODT 等）体积大且属第三方，请按 [`Tools/README.md`](Tools/README.md) 自行下载放入；缺哪个只影响对应按钮，不影响其他功能。

---

## 目录

- [下载](#下载)
- [功能一览](#功能一览)
- [快速开始](#快速开始)
- [离线资源 Tools 目录](#离线资源-tools-目录)
- [从源码编译](#从源码编译)
- [仓库结构](#仓库结构)
- [模块说明](#模块说明)
- [免责声明](#免责声明)
- [许可](#许可)

---

## 功能一览

程序主界面共 **10 个标签页**：

| 标签页 | 说明 |
| --- | --- |
| 软件安装 | 扫描本目录（含子文件夹）里的安装包，按「办公 / 游戏 / 全部」分类；自动识别 标准安装包（NSIS / Inno / MSI / InstallAware / Advanced Installer / WiX / 7zSFX 等，带对应静默参数）· 绿色单文件 · 压缩包。已装过的软件按注册表卸载项比对自动跳过；绿色软件 / 压缩包自动解压到安装目录并创建快捷方式；支持搜索、表头排序、清单导出/导入（CSV）、右键定位/排除、失败项一键重试、安装前空间预检、安装前自动创建系统还原点 |
| 系统优化 | 约 50 项注册表级开关，每项实时显示当前状态；**勾选 = 应用、取消勾选 = 还原**（双向可逆）。含关闭开始菜单/锁屏/资源管理器/设置里的广告与推荐、关闭资讯与兴趣/小组件/Copilot、任务栏、隐私、右键菜单等 |
| 垃圾清理 | 16 项清理（系统临时文件、Prefetch、错误报告、缩略图、DirectX 着色器缓存、浏览器缓存、Windows 更新残留、Windows.old 等），清理前可预估释放空间 |
| 应用管理 | 列出并卸载 / 重装 Appx 预装应用（Xbox、天气、资讯、人脉、游戏、小娜等），关键系统应用卸载前有强警告 |
| 系统信息 | 系统版本、计算机名、CPU、内存、主板、显卡、IP；实时 CPU/内存占用与各盘容量；磁盘健康 SMART 摘要；开机时长、系统安装时间、Windows 激活状态、测网速 |
| 驱动工具 | 设备管理器、pnputil 驱动扫描与导出备份、安装驱动（单个 .inf / 文件夹）、Snappy Driver Installer（离线绿色版）、Dism++ |
| 系统修复 | 一键修复 VC++ 2015-2022（x86+x64）、DirectX 9.0c、.NET Framework 4.8；优先使用随包内置离线运行库，无网也能装 |
| 软件下载 | Office 正版部署（内置 ODT：12 个版本、64/32 位、完整套件/三件套，支持 ODT 下载并安装 / 直接在线安装 / 下载离线 IMG）；游戏平台官方安装包（Steam、Epic、WeGame、EA App、GOG、Battle.net、Ubisoft Connect、Discord）；IDM 官方下载；激活状态查询；自有正版密钥 slmgr 激活；第三方工具入口（风险自负） |
| 装机工具 | 创建系统还原点、启动项管理、时间同步、装机常用设置（Administrator/休眠/快速启动/桌面图标/计算机名/电源计划/远程桌面/清理 Windows.old/网络重置 等 11 项）、Windows 功能管理（.NET 3.5、DirectPlay、SMB1、Hyper-V、WSL、沙盒等）、WiFi 密码查看、端口占用查看（可结束进程）、Hosts 编辑器（保存前自动备份）、屏幕坏点检测、键盘按键测试、磁盘健康检测、磁盘优化/TRIM、用户文件夹转移、屏幕刷新率设置、系统日志查看、网络诊断、服务管理、环境变量编辑器、系统环境体检、Defender 排除项 |
| 关于 | 版本、作者、联系方式、版本历史、使用技巧 |

### 几个亮点

- **自带 7-Zip 命令行**（`Tools\7-Zip\7za.exe`）：新系统没装解压软件也能解压 `.zip / .7z / .rar / .rar5`
- **VC++ / DirectX 离线运行库**：`Tools\Runtime` 内置微软官方离线包，无需联网
- **已装软件自动跳过**：读取 HKLM / HKLM(WOW6432Node) / HKCU 三处卸载项按规范化名称比对
- **完全离线自举**：`启动装机工具箱.bat` + `bootstrap.ps1` 检测 .NET Framework 4.0+，Win7/8 未安装时若 `Tools\Runtime\dotnetfx40.exe` 存在则自动静默安装再启动主程序
- **绿色单文件**：单个 exe，自带管理员提权（程序启动时 runas），拷贝到哪都能用

---

## 快速开始

1. 把以下内容放到 U 盘同一个文件夹（或 U 盘根目录）：

   ```
   启动装机工具箱.bat        ← 推荐双击这个（自举启动器）
   bootstrap.ps1             ← 启动器依赖
   软件一键批量安装器.exe
   Tools\                    ← 离线工具与运行库（见下文）
   各类软件安装包（.exe / .msi / .zip / .rar / .7z …）
   ```

2. 安装包可按子文件夹分类（`办公软件\`、`游戏软件\`、`浏览器\` 等，名称随意），程序会自动识别。

3. 双击 `启动装机工具箱.bat`，到「软件安装」页勾选后点「开始安装」。首次运行会弹 UAC，请点「是」。

> 默认安装根目录优先 `D:\Program Files (x86)`，无 D 盘时回退到系统盘；可在「软件安装」页顶部手动修改。

更多细节（每一项设置、FAQ、Win7 兼容性等）见仓库内的 [`使用说明.txt`](使用说明.txt)。

---

## 离线资源 Tools 目录

本仓库**只包含源码**，不包含第三方二进制工具（体积大且各自有独立许可）。要在本机运行 / 生成完整 U 盘包，请在 exe 同级建立 `Tools` 目录：

| 子目录 / 文件 | 内容 | 来源 |
| --- | --- | --- |
| `Tools\7-Zip\` | `7za.exe` + `7z.dll` | <https://www.7-zip.org/download.html> |
| `Tools\Dism++\` | Dism++ 绿色版 | <https://github.com/Chuyu-Team/Dism-Multi-language/releases> |
| `Tools\SDI\` | Snappy Driver Installer Origin | <https://www.sdi-tool.org/> |
| `Tools\Runtime\` | `vc_redist.x86.exe`、`vc_redist.x64.exe`、`directx_Jun2010_redist.exe`、`dotnetfx40.exe`（可选） | 微软官方 |
| `Tools\ODT\setup.exe` | Microsoft Office Deployment Tool | 微软官方 |
| `Tools\IDM_Pro_Tool\` | IDM_Pro_Tool（第三方，可选） | 官方项目页 |
| `Tools\MAS\` | `MAS_AIO.cmd`（第三方，可选） | <https://github.com/massgravel/Microsoft-Activation-Scripts> |

任意子目录缺失时，对应按钮会给出提示与下载地址，不影响其他功能。详见 [`Tools/README.md`](Tools/README.md)。

---

## 从源码编译

环境要求：Windows + .NET Framework 4.0 及以上（Win7 / 8 / 10 / 11 均自带 `csc.exe`）。

```powershell
cd src
.\build.ps1
```

或在资源管理器里右键 `src\build.ps1` → 「使用 PowerShell 运行」。

脚本会先关闭正在运行的实例，再用系统自带 `csc.exe` 编译（附带 `app.manifest` DPI 感知清单），在仓库根目录生成 `软件一键批量安装器.exe`，诊断信息写入 `src\build_err.txt`。

等价的编译命令：

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /target:winexe /platform:anycpu /nologo /codepage:65001 `
    /out:软件一键批量安装器.exe `
    /reference:System.dll /reference:System.Windows.Forms.dll `
    /reference:System.Drawing.dll /reference:System.Management.dll `
    /reference:Microsoft.VisualBasic.dll `
    /win32manifest:app.manifest `
    Installer.cs Merge.cs Driver.cs Tools.cs Core.cs Theme.cs Downloads.cs SysInfo.cs
```

仓库内置 GitHub Actions 工作流（`.github/workflows/build.yml`），每次推送会自动编译并上传 exe 构建产物。

---

## 仓库结构

```
usb-batch-installer/
├─ src/
│  ├─ Installer.cs     # 主窗口 + 软件安装页 + 系统修复页 + 关于页
│  ├─ Merge.cs         # 系统优化 + 垃圾清理 + 应用管理
│  ├─ Driver.cs        # 驱动工具页
│  ├─ Tools.cs         # 装机工具页（装机常用设置 / Windows 功能 / 启动项 / 端口占用 …）
│  ├─ Core.cs          # 公共运行时：Proc / Net / Prefs / Fmt
│  ├─ Theme.cs         # 扁平化主题与控件工厂（按钮 / 表格 / 标签页 / 图标）
│  ├─ Downloads.cs     # 软件下载页（Office ODT / 游戏平台 / IDM / 激活查询）
│  ├─ SysInfo.cs       # 系统信息页
│  ├─ app.manifest     # DPI 感知 + Windows 7/8/10/11 兼容声明
│  └─ build.ps1        # 一键编译脚本（调用系统 csc.exe）
├─ bootstrap.ps1       # 自举启动器：检测 / 自动安装 .NET Framework 4.0+
├─ 启动装机工具箱.bat   # 启动器入口（调用 bootstrap.ps1）
├─ 使用说明.txt         # 完整使用说明与版本记录
├─ Tools/README.md     # Tools 离线资源清单与下载来源
├─ .github/workflows/build.yml
├─ LICENSE
└─ README.md
```

---

## 模块说明

| 文件 | 行数 | 职责 |
| --- | ---: | --- |
| `src/Installer.cs` | 2742 | `App` 常量与工具、`MainForm` 主窗口、软件安装页（扫描 / 识别 / 静默安装 / 绿色软件 / 压缩包 / 已装跳过）、系统修复页、关于页、全局异常处理 |
| `src/Merge.cs` | 1337 | 系统优化（约 50 项可逆开关）、垃圾清理（16 项）、应用管理（Appx） |
| `src/Tools.cs` | 2245 | 装机工具页：`SystemSetupForm`（装机常用设置）、Windows 功能管理、启动项管理、端口占用查看（`PortsForm`）、Hosts 编辑器、屏幕坏点/按键测试、用户文件夹转移、刷新率设置 等 |
| `src/Downloads.cs` | 699 | 软件下载页：Office ODT 部署、游戏平台官方安装包、IDM、激活状态查询、slmgr 激活 |
| `src/SysInfo.cs` | 496 | 系统信息页：硬件信息、实时监控、磁盘健康、激活状态、测网速 |
| `src/Driver.cs` | 414 | 驱动工具页：pnputil 扫描/备份/安装、SDI、Dism++ |
| `src/Core.cs` | 254 | 公共运行时：`Proc`（统一进程调用，异步读管道 + 超时）、`Net`（下载）、`Prefs`（偏好持久化）、`Fmt` |
| `src/Theme.cs` | 334 | 统一视觉主题：配色常量、按钮 / 表格 / 圆角标签页工厂、运行时绘制图标、ToolTip、日志着色 |
| `src/app.manifest` | 27 | DPI 感知与系统版本兼容声明 |
| `src/build.ps1` | 82 | 编译脚本：定位 csc → 编译 → 校验诊断日志与产物 |
| `bootstrap.ps1` | 75 | 自举启动器：检测 .NET Framework 4.0+，缺失时静默安装 `Tools\Runtime\dotnetfx40.exe` |

> 全部代码为单一命名空间 `BatchInstaller`，`MainForm` 通过 `partial class` 分散在多个文件中。

---

## 免责声明

- 本软件仅供个人装机、学习与合法的系统维护使用。系统优化、驱动、清理、Windows.old 删除等操作请自行确认，建议操作前先创建还原点或备份重要数据。
- 随包 / 配套的 7-Zip、Dism++、Snappy Driver Installer、VC++、DirectX、ODT、IDM_Pro_Tool、MAS 等组件版权归各自所有者所有，请遵守其许可协议。
- 第三方激活工具多为非官方方案、常被杀软报毒，请自行评估风险；系统与软件请优先使用正版授权。
- 因使用本工具造成的任何后果由使用者自行承担。

---

## 许可

[MIT License](LICENSE) © 2026 一起去郊游