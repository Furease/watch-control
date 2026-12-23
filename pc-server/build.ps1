param(
    [switch]$Quiet
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $scriptDir "src"
$binDir = Join-Path $scriptDir "bin"
$outExe = Join-Path $binDir "WatchControlServer.exe"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "csc.exe tidak ditemukan di $csc"
}

$winRtDll = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.WindowsRuntime.dll"
if (-not (Test-Path $winRtDll)) {
    throw "System.Runtime.WindowsRuntime.dll tidak ditemukan di $winRtDll"
}

$sysRuntimeDll = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.dll"
$winRtInteropDll = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.InteropServices.WindowsRuntime.dll"
$winMdCandidates = @()
$kitsRoot = "C:\Program Files (x86)\Windows Kits\10\UnionMetadata"
if (Test-Path $kitsRoot) {
    $winMdCandidates += Get-ChildItem -Path $kitsRoot -Filter "Windows.winmd" -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch "\\Facade\\" } |
        Sort-Object FullName -Descending |
        Select-Object -ExpandProperty FullName
}
$sysWinMeta = "C:\Windows\System32\WinMetadata"
$fallbackWinMds = @()
if (-not $winMdCandidates -and (Test-Path $sysWinMeta)) {
    $fallbackWinMds = @(
        (Join-Path $sysWinMeta "Windows.Foundation.winmd"),
        (Join-Path $sysWinMeta "Windows.Devices.winmd"),
        (Join-Path $sysWinMeta "Windows.Storage.winmd")
    ) | Where-Object { Test-Path $_ }
}

$winMd = $winMdCandidates | Select-Object -First 1
if (-not $winMd -and $fallbackWinMds.Count -eq 0) {
    throw "Windows.winmd tidak ditemukan di Windows Kits 10 UnionMetadata maupun System32\WinMetadata."
}

if (-not (Test-Path $binDir)) {
    New-Item -ItemType Directory -Path $binDir | Out-Null
}

$csFiles = Get-ChildItem -Path $srcDir -Filter "*.cs" | Select-Object -ExpandProperty FullName

$cscArgs = @(
    "/nologo",
    "/target:exe",
    "/platform:x64",
    "/optimize+",
    "/out:$outExe",
    "/reference:$winRtDll"
)

if ($winMd) {
    $cscArgs += "/reference:$winMd"
} else {
    foreach ($f in $fallbackWinMds) {
        $cscArgs += "/reference:$f"
    }
}

if (Test-Path $sysRuntimeDll) {
    $cscArgs += "/reference:$sysRuntimeDll"
}
if (Test-Path $winRtInteropDll) {
    $cscArgs += "/reference:$winRtInteropDll"
}

$cscArgs += $csFiles

if (-not $Quiet) {
    Write-Host "Compiling WatchControlServer.exe using:" -ForegroundColor Cyan
    Write-Host "  Compiler : $csc"
    Write-Host "  WinMD    : $winMd"
}

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Kompilasi WatchControlServer.exe gagal (exit code $LASTEXITCODE)."
}

if (-not $Quiet) {
    Write-Host "Build sukses -> $outExe" -ForegroundColor Green
}
