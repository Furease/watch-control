$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
& (Join-Path $scriptDir "build.ps1")

$exePath = Join-Path $scriptDir "bin\WatchControlServer.exe"
& $exePath --test
if ($LASTEXITCODE -ne 0) {
    throw "Unit test PC Server gagal (exit code $LASTEXITCODE)."
}
