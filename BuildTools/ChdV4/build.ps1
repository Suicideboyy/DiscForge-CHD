# DiscForge CHD 2.5.0 / P0.5 CHD v4 wrapper build
param(
    [Parameter(Mandatory)][string]$MameRoot,
    [Parameter(Mandatory)][string]$Compiler,
    [string]$LibraryRoot,
    [string]$Output,
    [ValidateSet('amd-zen3', 'x64')][string]$Profile = 'amd-zen3'
)
$ErrorActionPreference = 'Stop'
if (!$Output) { $Output = Join-Path $PSScriptRoot '..\..\fontes\tools\chd-v4.exe' }
if (!$LibraryRoot) {
    $LibraryRoot = Join-Path $MameRoot 'build-zen3\mingw-gcc\bin\x64\Release'
}
if ($Profile -eq 'amd-zen3') {
    $march = 'znver3'; $mtune = 'znver3'
} else {
    $march = 'x86-64'; $mtune = 'generic'
}
$libraries = 'utils','expat','7z','ocore_windows','zlib','zstd','flac','utf8proc'
$arguments = @('-std=c++20','-O3','-m64',"-march=$march","-mtune=$mtune",
    '-flto=auto','-static','-municode','-DNDEBUG','-DFLAC__NO_DLL',
    '-DWIN32','-DLSB_FIRST',"-I$MameRoot\src\osd",
    "-I$MameRoot\src\lib\util","-I$MameRoot\3rdparty",
    "-I$MameRoot\3rdparty\flac\include", "$PSScriptRoot\main.cpp",
    '-o',$Output,'-Wl,--start-group')
$arguments += $libraries | ForEach-Object { Join-Path $LibraryRoot "lib$_.a" }
$arguments += @('-luser32','-lwinmm','-ladvapi32','-lshlwapi','-lwsock32',
    '-lws2_32','-lpsapi','-liphlpapi','-lshell32','-luserenv','-Wl,--end-group')
$env:PATH = (Split-Path $Compiler) + ';' + $env:PATH
& $Compiler @arguments
if ($LASTEXITCODE) { throw 'CHD v4 converter build failed.' }
if (!(Test-Path -LiteralPath $Output)) { throw 'CHD v4 converter output was not created.' }
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $Output).Hash.ToLowerInvariant()
Write-Host ("Profile={0} Flags=-O3 -march={1} -mtune={2} -flto=auto -static SHA256={3} Bytes={4}" -f $Profile, $march, $mtune, $hash, (Get-Item -LiteralPath $Output).Length)
