param([switch]$RC, [switch]$Stable, [switch]$BuildOnly,
    [string]$Message = 'Update DiscForge CHD development')
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
function Git {
    param([Parameter(ValueFromRemainingArguments=$true)][string[]]$Arguments)
    $result = & git.exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Git failed: $($Arguments -join ' '). No force push was used." }
    return $result
}
function Get-AppVersion {
    [xml]$props = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Directory.Build.props'))
    $value = $props.Project.PropertyGroup.DiscForgeVersion
    if ($value -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version in Directory.Build.props.' }
    return $value
}
function Get-SourcePaths {
    $paths = @(
        'fontes', 'BuildTools', 'docs', 'design-system', 'specs', '.github', '.specify', '.opencode',
        'Directory.Build.props', 'Publish.ps1', 'dev-status.json', 'global.json', '.gitignore',
        '.gitattributes', '.editorconfig', 'AGENTS.md', 'README.md', 'PUBLISHING.md', 'USER-GUIDE.txt', 'CHANGELOG.txt',
        'TESTS.txt', 'THIRD-PARTY.md', 'RELEASE.md', 'SOURCE.md', 'CONTRIBUTING.md'
    )
    return @($paths | Where-Object { Test-Path -LiteralPath $_ })
}
function Add-SourceFiles {
    Git add -u -- . | Out-Null
    foreach ($path in Get-SourcePaths) { Git add -- $path | Out-Null }
}
function Write-Checksums {
    param([string]$Folder, [string]$Version, [string[]]$Names)
    $lines = foreach ($name in $Names) {
        $path = Join-Path $Folder $name
        if (-not (Test-Path -LiteralPath $path)) { throw "Release asset missing: $name" }
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $name"
    }
    [IO.File]::WriteAllLines((Join-Path $Folder 'SHA256.txt'), [string[]]$lines, [Text.UTF8Encoding]::new($false))
}
$version = Get-AppVersion
$tag = 'v' + $version
$folder = Join-Path $PSScriptRoot ('versions\' + $version)
if (($RC -and $Stable) -or ($BuildOnly -and -not $Stable)) {
    throw 'Use -RC for development, or -Stable [-BuildOnly] after explicit user authorization.'
}
if (-not $Stable) {
    if ((Git symbolic-ref --short HEAD) -ne 'dev') { throw 'Development updates require dev.' }
    Git fetch origin --prune | Out-Null
    Git merge --ff-only origin/dev | Out-Null
    if ($RC) {
        if (Git tag --list $tag) { throw 'Increment the application version before its first RC.' }
        $numbers = @(Git tag --list "v$version-rc.*" | ForEach-Object {
            if ($_ -match '-rc\.(\d+)$') { [int]$Matches[1] }
        })
        $next = if ($numbers.Count) { ($numbers | Measure-Object -Maximum).Maximum + 1 } else { 1 }
        $tag = "v$version-rc.$next"
        @{ schemaVersion = 1; label = 'dev'; message = "$version-rc.$next"; color = 'orange' } |
            ConvertTo-Json | Set-Content -LiteralPath 'dev-status.json' -Encoding UTF8
    }
    Add-SourceFiles
    if (Git diff --cached --name-only) {
        Git commit -m $(if ($RC) { "DiscForge CHD $tag" } else { $Message })
    } elseif ($RC) { throw 'No changes to create an RC checkpoint.' }
    if ($RC) {
        Git tag $tag
        Git push --atomic origin HEAD:refs/heads/dev "refs/tags/$tag"
    } else { Git push origin HEAD:refs/heads/dev }
    Write-Host 'Development source pushed. No compilation or GitHub Release.'
    return
}
if ((Git symbolic-ref --short HEAD) -ne 'master') { throw 'Stable builds require master.' }
if (Git status --porcelain) { throw 'Commit and push development changes before promotion.' }
Git fetch origin --prune | Out-Null
if (-not $BuildOnly) {
    $rawComponents = (Git show origin/dev:fontes/licenses/COMPONENTS.json) -join "`n"
    $components = $rawComponents | ConvertFrom-Json
    if ($components.complianceStatus -ne 'cleared') {
        throw "Stable publication blocked: third-party complianceStatus is '$($components.complianceStatus)'; verified license, notice and corresponding-source materials are required."
    }
}
Git merge --ff-only origin/master | Out-Null
Git merge --no-ff origin/dev -m 'Promote development to master' | Out-Null
$version = Get-AppVersion
$tag = 'v' + $version
$folder = Join-Path $PSScriptRoot ('versions\' + $version)
if (-not $BuildOnly) {
    if ((Git symbolic-ref --short HEAD) -ne 'master') { throw 'Publish only from master.' }
    if (Git tag --list $tag) { throw 'This version already has a local tag. Resume publication or increment the version.' }
    Git fetch origin --prune | Out-Null
    if (Git ls-remote --heads origin master) { Git merge --ff-only origin/master | Out-Null }
    if (Git ls-remote --tags origin "refs/tags/$tag") { throw 'Tag already published.' }
    $gh = if ($env:GH_PATH) { $env:GH_PATH } else { (Get-Command gh -ErrorAction Stop).Source }
    & $gh auth status
    if ($LASTEXITCODE -ne 0) { throw 'Authenticate GitHub CLI before publishing.' }
    & python -B (Join-Path $PSScriptRoot 'BuildTools\Tests\verify_compliance.py') repo --repo-root $PSScriptRoot --require-bundle
    if ($LASTEXITCODE -ne 0) {
        throw 'Stable publication blocked: objective compliance verification failed for repository/license/source materials.'
    }
}
foreach ($file in @('README.md', 'docs/pt-BR/README.md')) {
    $path = Join-Path $PSScriptRoot $file
    $text = [IO.File]::ReadAllText($path)
    $text = [regex]::Replace($text, '(?m)(\| `master` \| \*\*)\d+\.\d+\.\d+(\*\*)', "`${1}$version`${2}")
    $text = [regex]::Replace($text, '((?:Current version|Versão atual): \*\*)\d+\.\d+\.\d+(\*\*)', "`${1}$version`${2}")
    [IO.File]::WriteAllText($path, $text)
}
& (Join-Path $PSScriptRoot 'fontes\build.ps1')
if ($BuildOnly) { return }
$componentsAfter = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'fontes\licenses\COMPONENTS.json') -Raw | ConvertFrom-Json
if ($componentsAfter.complianceStatus -ne 'cleared') {
    throw "Stable publication blocked after promotion: third-party complianceStatus is '$($componentsAfter.complianceStatus)'."
}
$package = Join-Path $folder ('DiscForge-CHD-' + $version + '-win-x64.zip')
if (-not (Test-Path -LiteralPath $package)) { throw 'Stable package was not created.' }
$zipHash = (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLowerInvariant()
$zipSize = (Get-Item -LiteralPath $package).Length
$downloadPage = Join-Path $PSScriptRoot 'docs\download.html'
if (Test-Path -LiteralPath $downloadPage) {
    $html = [IO.File]::ReadAllText($downloadPage)
    $html = [regex]::Replace($html, '(id="package-sha256">)[^<]*(<)', "`${1}$zipHash`${2}")
    $html = [regex]::Replace($html, '(id="package-size">)[^<]*(<)', "`${1}$zipSize`${2}")
    [IO.File]::WriteAllText($downloadPage, $html, [Text.UTF8Encoding]::new($false))
}
$corresponding = Join-Path $folder ('DiscForge-CHD-' + $version + '-corresponding-source.zip')
$makeCorresponding = Join-Path $PSScriptRoot 'BuildTools\Tests\make_corresponding_source.py'
& python -B $makeCorresponding --version $version --output $corresponding
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $corresponding)) {
    throw 'Corresponding source package generation failed.'
}
Add-SourceFiles
if (Git diff --cached --name-only) { Git commit -m "DiscForge CHD $tag" }
$sources = Join-Path $folder ('DiscForge-CHD-' + $version + '-source.zip')
Git archive --format=zip --output $sources HEAD
$manifestName = 'DiscForge-CHD-' + $version + '-manifest.txt'
$packageName = 'DiscForge-CHD-' + $version + '-win-x64.zip'
$sourceName = 'DiscForge-CHD-' + $version + '-source.zip'
$correspondingName = 'DiscForge-CHD-' + $version + '-corresponding-source.zip'
Write-Checksums -Folder $folder -Version $version -Names @($packageName, $sourceName, $correspondingName, $manifestName)
& python -B (Join-Path $PSScriptRoot 'BuildTools\Tests\verify_compliance.py') release --repo-root $PSScriptRoot --folder $folder --version $version
if ($LASTEXITCODE -ne 0) {
    throw 'Stable publication blocked: release asset compliance verification failed.'
}
Git tag $tag
Git push --atomic origin HEAD:refs/heads/master "refs/tags/$tag"
$manifest = Join-Path $folder $manifestName
$releaseAssets = @($package, $sources, $corresponding, $manifest, (Join-Path $folder 'SHA256.txt'))
& $gh release create $tag @releaseAssets --repo Suicideboyy/DiscForge-CHD --title "DiscForge CHD $version" --notes-file (Join-Path $PSScriptRoot 'RELEASE.md')
if ($LASTEXITCODE -ne 0) { throw 'Commit and tag were pushed, but release creation failed. Resume only the asset upload.' }
Write-Host "Published: $tag"
