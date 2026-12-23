# Tools 离线资源目录

本仓库**不包含**第三方二进制工具。要把本工具做成完整的 U 盘离线装机包，请在 `软件一键批量安装器.exe` 同级建立 `Tools` 目录并按下表放置文件（目录名、文件名需与下表一致）。

| 路径 | 作用 | 来源 |
| --- | --- | --- |
| `Tools\7-Zip\7za.exe` + `7z.dll` | 解压 `.zip / .7z / .rar / .rar5`（新系统没装解压软件也能用） | <https://www.7-zip.org/download.html>（官方 7z 命令行版，把 `7z.exe`/`7z.dll` 改名为 `7za.exe`） |
| `Tools\Dism++\Dism++x64.exe` 等 | Dism++ 驱动 / 更新 / 系统清理 | <https://github.com/Chuyu-Team/Dism-Multi-language/releases> |
| `Tools\SDI\SDIO_x64_R887.exe` 等 | Snappy Driver Installer Origin（离线驱动） | <https://www.sdi-tool.org/> |
| `Tools\Runtime\vc_redist.x86.exe` | VC++ 2015-2022 x86 运行库（离线） | <https://aka.ms/vs/17/release/vc_redist.x86.exe> |
| `Tools\Runtime\vc_redist.x64.exe` | VC++ 2015-2022 x64 运行库（离线） | <https://aka.ms/vs/17/release/vc_redist.x64.exe> |
| `Tools\Runtime\directx_Jun2010_redist.exe` | DirectX 9.0c (2010.6) 完整离线包 | 微软官方 |
| `Tools\Runtime\dotnetfx40.exe` | .NET Framework 4.0 离线安装包（可选，Win7/8 自举用） | <https://www.microsoft.com/en-us/download/details.aspx?id=17728> |
| `Tools\ODT\setup.exe` | Microsoft Office Deployment Tool（部署正版 Office） | 微软官方 |
| `Tools\IDM_Pro_Tool\IDM_Pro_Tool.exe` | IDM 激活工具（第三方，可选） | 官方项目页 |
| `Tools\MAS\MAS_AIO.cmd` | Microsoft Activation Scripts（第三方，可选） | <https://github.com/massgravel/Microsoft-Activation-Scripts> |

说明：

- 任一子目录缺失时，对应按钮会提示并给出下载地址，不影响其他功能。
- `bootstrap.ps1`（自举启动器）在检测到系统没有 .NET Framework 4.0+ 时，会自动静默安装 `Tools\Runtime\dotnetfx40.exe`；Win10/11 自带 .NET 4.8，无需该文件。
- 以上工具版权归各自所有者所有，请遵守其许可协议。