param(
    [switch]$DryRun,
    [double]$Sensitivity = 1.0,
    [double]$Deadzone = 3.5,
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

$argsList = @(
    "--sensitivity", $Sensitivity.ToString([System.Globalization.CultureInfo]::InvariantCulture),
    "--deadzone", $Deadzone.ToString([System.Globalization.CultureInfo]::InvariantCulture)
)

if ($DryRun) { $argsList += "--dry-run" }
if ($InvertX) { $argsList += "--invert-x" }
if ($InvertY) { $argsList += "--invert-y" }

& $exePath @argsList
