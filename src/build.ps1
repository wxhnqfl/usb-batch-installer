# ============================================================
#  软件一键批量安装器 (U盘装机工具箱) 编译脚本 v6.7
#  适用：Windows 7 / 8 / 10 / 11，系统自带 .NET Framework 4.0
#        无需安装 Visual Studio，仅用系统自带的 csc 编译器
#  用法：在本文件上右键“使用 PowerShell 运行”
#        或在 PowerShell 中执行：  .\build.ps1
#  说明：本脚本会先关闭正在运行的程序，避免 exe 被占用（CS0016）
# ============================================================

$ErrorActionPreference = 'Stop'
$here   = Split-Path -Parent $MyInvocation.MyCommand.Path
$outDir = Split-Path -Parent $here
$exe    = Join-Path $outDir '软件一键批量安装器.exe'
$errLog = Join-Path $here 'build_err.txt'
$srcFiles = @('Installer.cs','Merge.cs','Driver.cs','Tools.cs','Core.cs','Theme.cs','Downloads.cs','SysInfo.cs')

Write-Host '=== 软件一键批量安装器 编译 ===' -ForegroundColor Cyan

# 1) 关闭正在运行的实例，避免输出文件被占用（CS0016 未能写入输出文件）
Get-Process -Name '软件一键批量安装器' -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host ('关闭运行中的实例 PID=' + $_.Id) -ForegroundColor Yellow
    Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue
}
Start-Sleep -Milliseconds 600

# 2) 定位 csc：64 位优先，32 位系统回退到 Framework（兼容 Win7 x86）
$cscCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$csc = $null
foreach ($c in $cscCandidates) { if (Test-Path -LiteralPath $c) { $csc = $c; break } }
if (-not $csc) {
    Write-Host '未找到 .NET Framework 4.0 的 csc.exe，请先安装 .NET Framework 4.0 或更高版本。' -ForegroundColor Red
    Read-Host '按回车退出'; exit 1
}

# 3) 记录编译前时间，编译（附带 app.manifest：声明 DPI 感知，避免高 DPI 模糊）
$before = if (Test-Path -LiteralPath $exe) { (Get-Item -LiteralPath $exe).LastWriteTime } else { [datetime]::MinValue }
$argList = @(
    '/target:winexe','/platform:anycpu','/nologo','/codepage:65001',
    "/out:$exe",
    '/reference:System.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Management.dll',
    '/reference:Microsoft.VisualBasic.dll',
    '/win32manifest:app.manifest'
) + $srcFiles

Write-Host ('编译器: ' + $csc)
$ErrorActionPreference = 'Continue'
& $csc @argList 2>&1 | Out-File -FilePath $errLog -Encoding UTF8
$ErrorActionPreference = 'Stop'

# 4) 双重校验：诊断日志为空（无 error/warning）且 exe 时间已更新
$diag = ''
if (Test-Path -LiteralPath $errLog) {
    $raw = Get-Content -LiteralPath $errLog -Raw
    if ($raw) { $diag = $raw.Trim() }
}
$after = if (Test-Path -LiteralPath $exe) { (Get-Item -LiteralPath $exe).LastWriteTime } else { [datetime]::MinValue }
$updated = $after -gt $before

if ($diag -match 'error|warning|警告') {
    Write-Host '编译失败，诊断信息如下：' -ForegroundColor Red
    Write-Host $diag
    Read-Host '按回车退出'; exit 1
}
if (-not (Test-Path -LiteralPath $exe) -or -not $updated) {
    Write-Host '编译可能失败：未生成新的 exe（文件时间未更新）。请确认程序已关闭、文件未被占用。' -ForegroundColor Red
    if ($diag) { Write-Host $diag }
    Read-Host '按回车退出'; exit 1
}

Write-Host ('编译成功: ' + $exe) -ForegroundColor Green
Write-Host ('生成时间: ' + $after + '    大小: ' + [math]::Round((Get-Item -LiteralPath $exe).Length/1KB,1) + ' KB') -ForegroundColor Green
Write-Host ''
Write-Host '注意：Tools 目录（7-Zip / SDI / Dism++ / Runtime）需与 exe 放在同一文件夹。'
Write-Host '推荐双击"启动装机工具箱.bat"启动（自动检测并安装 .NET）。'
Write-Host '完全离线：将 dotnetfx40.exe 放入 Tools\Runtime\ 目录。'
Read-Host '按回车退出'
