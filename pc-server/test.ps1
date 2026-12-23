$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
& (Join-Path $scriptDir "build.ps1")

$exePath = Join-Path $scriptDir "bin\WatchControlServer.exe"
$p = New-Object System.Diagnostics.Process
$p.StartInfo.FileName = $exePath
$p.StartInfo.Arguments = "--test"
$p.StartInfo.UseShellExecute = $false
$p.StartInfo.RedirectStandardOutput = $true
$p.StartInfo.RedirectStandardError = $true
$p.Start() | Out-Null
$stdout = $p.StandardOutput.ReadToEnd()
$stderr = $p.StandardError.ReadToEnd()
$p.WaitForExit()

if ($stdout) { Write-Host $stdout.TrimEnd() }
if ($stderr) { Write-Host $stderr.TrimEnd() -ForegroundColor Red }
if ($p.ExitCode -ne 0) {
    throw "Unit test PC Server gagal (exit code $($p.ExitCode))."
}
