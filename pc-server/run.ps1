param(
    [switch]$Console,
    [switch]$DryRun,
    [double]$Sensitivity = 0,
    [double]$Deadzone = -1,
    [switch]$InvertX,
    [switch]$InvertY,
    [switch]$Rebuild
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$exePath = Join-Path $scriptDir "bin\WatchControlServer.exe"

if ($Rebuild -or -not (Test-Path $exePath)) {
    & (Join-Path $scriptDir "build.ps1")
}

$argsList = @()
if ($Console) { $argsList += "--console" }
if ($DryRun) { $argsList += "--dry-run" }
if ($Sensitivity -gt 0) {
    $argsList += "--sensitivity"
    $argsList += $Sensitivity.ToString([System.Globalization.CultureInfo]::InvariantCulture)
}
if ($Deadzone -ge 0) {
    $argsList += "--deadzone"
    $argsList += $Deadzone.ToString([System.Globalization.CultureInfo]::InvariantCulture)
}
if ($InvertX) { $argsList += "--invert-x" }
if ($InvertY) { $argsList += "--invert-y" }

if ($Console -or $DryRun) {
    & $exePath @argsList
} else {
    $stale = Get-Process -Name "WatchControlServer*" -ErrorAction SilentlyContinue
    if ($stale) {
        $stale | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 300
    }
    if ($argsList.Count -gt 0) {
        Start-Process -FilePath $exePath -ArgumentList $argsList
    } else {
        Start-Process -FilePath $exePath
    }
    Write-Host "WatchControlServer berjalan di System Tray (pojok kanan bawah taskbar)." -ForegroundColor Green
}
