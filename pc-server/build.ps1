param(
    [switch]$Quiet
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $scriptDir "src"
$binDir = Join-Path $scriptDir "bin"
$assetsDir = Join-Path $scriptDir "assets"
$outExe = Join-Path $binDir "WatchControlServer.exe"
$icoFile = Join-Path $assetsDir "watch-control.ico"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "csc.exe tidak ditemukan di $csc"
}

$fwDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$winRtDll = Join-Path $fwDir "System.Runtime.WindowsRuntime.dll"
$sysRuntimeDll = Join-Path $fwDir "System.Runtime.dll"
$winRtInteropDll = Join-Path $fwDir "System.Runtime.InteropServices.WindowsRuntime.dll"
$winFormsDll = Join-Path $fwDir "System.Windows.Forms.dll"
$drawingDll = Join-Path $fwDir "System.Drawing.dll"

if (-not (Test-Path $winRtDll)) {
    throw "System.Runtime.WindowsRuntime.dll tidak ditemukan di $winRtDll"
}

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

# Stop an older running WatchControlServer process cleanly, or move locked binary aside for atomic replacement
$running = Get-Process -Name "WatchControlServer*" -ErrorAction SilentlyContinue
if ($running) {
    if (-not $Quiet) {
        Write-Host "Stopping existing WatchControlServer instance before rebuild..." -ForegroundColor Yellow
    }
    $running | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 300
}

Get-ChildItem -Path $binDir -Filter "WatchControlServer.old*.exe" -ErrorAction SilentlyContinue |
    Remove-Item -Force -ErrorAction SilentlyContinue

if (Test-Path $outExe) {
    try {
        [System.IO.File]::OpenWrite($outExe).Close()
    } catch {
        $oldExe = Join-Path $binDir ("WatchControlServer.old." + [DateTime]::UtcNow.Ticks + ".exe")
        if (-not $Quiet) {
            Write-Host "WatchControlServer.exe sedang berjalan; memindahkan binary lama ke $(Split-Path -Leaf $oldExe)..." -ForegroundColor Yellow
        }
        Move-Item -Path $outExe -Destination $oldExe -Force
    }
}

$csFiles = Get-ChildItem -Path $srcDir -Filter "*.cs" | Select-Object -ExpandProperty FullName

$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/out:$outExe",
    "/reference:$winRtDll",
    "/reference:$winFormsDll",
    "/reference:$drawingDll"
)

if (Test-Path $icoFile) {
    $cscArgs += "/win32icon:$icoFile"
}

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
    Write-Host "Compiling WatchControlServer.exe (Windows System Tray) using:" -ForegroundColor Cyan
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
