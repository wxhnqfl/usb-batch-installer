# ============================================================
#  bootstrap.ps1 — Self-bootstrap launcher for Batch Installer
#  Detects .NET Framework 4.0+, auto-installs if missing,
#  then launches the main exe.
#  PowerShell handles Unicode natively (no encoding issues).
# ============================================================

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$mainExe = Join-Path $here '软件一键批量安装器.exe'
$installer = Join-Path $here 'Tools\Runtime\dotnetfx40.exe'

# --- Detect .NET Framework 4.0+ ---
$dotnetOk = $false
try {
    $release = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -Name Release -ErrorAction Stop).Release
    if ($release -ge 378389) { $dotnetOk = $true }
} catch {}

# Fallback: check Install=1 (pure .NET 4.0 without Release value)
if (-not $dotnetOk) {
    try {
        $install = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -Name Install -ErrorAction Stop).Install
        if ($install -eq 1) { $dotnetOk = $true }
    } catch {}
}

# --- Launch or install ---
if ($dotnetOk) {
    # .NET present: launch main exe directly
    if (Test-Path $mainExe) {
        Start-Process $mainExe
        exit 0
    } else {
        Write-Host "[ERROR] Main exe not found: $mainExe"
        Write-Host "Please ensure this launcher is in the same folder as the main exe."
        Read-Host "Press Enter to exit"
        exit 1
    }
}

# .NET missing: try auto-install or prompt download
Write-Host "============================================================"
Write-Host "  .NET Framework 4.0+ not detected on this system."
Write-Host "  This tool requires .NET Framework 4.0 to run."
Write-Host "============================================================"
Write-Host ""

if (Test-Path $installer) {
    Write-Host "Installing .NET Framework 4.0 silently (1-3 minutes)..."
    Write-Host "Do not close this window during installation."
    Write-Host ""
    $proc = Start-Process -FilePath $installer -ArgumentList '/q','/norestart' -Wait -PassThru
    Write-Host ""
    Write-Host "Install exit code: $($proc.ExitCode)"
    if ($proc.ExitCode -eq 0) {
        Write-Host ".NET installed successfully. Launching main program..."
        Start-Process $mainExe
        exit 0
    } else {
        Write-Host "Auto-install failed (exit code $($proc.ExitCode)). Please install manually."
        Write-Host "Installer location: $installer"
        Write-Host ""
    }
} else {
    Write-Host "Bundled installer not found: $installer"
    Write-Host "Opening Microsoft download page..."
    Start-Process 'https://www.microsoft.com/en-us/download/details.aspx?id=17728'
    Write-Host ""
    Write-Host "Please download dotnetfx40.exe and place it in Tools\Runtime\,"
    Write-Host "then re-run this launcher for auto-install."
    Write-Host ""
}

Read-Host "Press Enter to exit"
