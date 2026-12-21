# DiscForge CHD - reproducible official MAME chdman build
# Requires two independent extracted MAME source trees at the same pinned commit:
#   babdfe4c79c631064c0fa7c25fec135add75ad85
# and an isolated MSYS2 UCRT64 root with GCC 16.2.0, binutils 2.47,
# GNU make 4.4.1 and Python 3.x (see README.md).
param(
    [Parameter(Mandatory)][string]$AmdSourceRoot,
    [Parameter(Mandatory)][string]$X64SourceRoot,
    [Parameter(Mandatory)][string]$MsysRoot,
    [Parameter(Mandatory)][string]$OutputDir,
    [int]$Jobs = 16
)
$ErrorActionPreference = 'Stop'

$amdSrc = (Resolve-Path -LiteralPath $AmdSourceRoot).Path
$x64Src = (Resolve-Path -LiteralPath $X64SourceRoot).Path
$msys = (Resolve-Path -LiteralPath $MsysRoot).Path
if ($amdSrc -ieq $x64Src) {
    throw 'AmdSourceRoot and X64SourceRoot must be different directories (no shared build objects).'
}
foreach ($source in @($amdSrc, $x64Src)) {
    foreach ($required in @('makefile', 'src\tools\chdman.cpp')) {
        if (!(Test-Path -LiteralPath (Join-Path $source $required))) {
            throw "Not a MAME source tree (missing $required): $source"
        }
    }
}
$bash = Join-Path $msys 'usr\bin\bash.exe'
if (!(Test-Path -LiteralPath $bash)) {
    throw "MSYS2 bash not found: $bash"
}
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$outDir = (Resolve-Path -LiteralPath $OutputDir).Path
$script = (Join-Path $PSScriptRoot 'build-chdman.sh').Replace('\', '/')

function ConvertTo-MsysPath([string]$path) {
    return $path.Replace('\', '/')
}

$env:MSYSTEM = 'UCRT64'
$env:CHERE_INVOKING = '1'

function Invoke-ChdmanProfile([string]$profile, [string]$source, [string]$outFile) {
    $srcArg = ConvertTo-MsysPath $source
    $outArg = ConvertTo-MsysPath (Join-Path $outDir $outFile)
    $command = "export MSYSTEM=UCRT64; export PATH=/ucrt64/bin:/usr/bin:/bin; " +
               "JOBS=$Jobs '$script' '$profile' '$srcArg' '$outArg'"
    & $bash -lc $command
    if ($LASTEXITCODE -ne 0) {
        throw "chdman build failed for profile $profile"
    }
}

Invoke-ChdmanProfile 'amd-zen3' $amdSrc 'chdman-amd-zen3.exe'
Invoke-ChdmanProfile 'x64' $x64Src 'chdman-x64.exe'

foreach ($name in @('chdman-amd-zen3.exe', 'chdman-x64.exe')) {
    $file = Join-Path $outDir $name
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash.ToLowerInvariant()
    $size = (Get-Item -LiteralPath $file).Length
    Write-Host ("{0}  {1}  {2} bytes" -f $hash, $name, $size)
}
