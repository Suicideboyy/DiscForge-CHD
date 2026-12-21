param([string]$DotnetPath)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $DotnetPath) {
    $found = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($found) { $DotnetPath = $found.Source }
    elseif ($env:DOTNET_ROOT) { $DotnetPath = Join-Path $env:DOTNET_ROOT 'dotnet.exe' }
    else { throw 'Install .NET SDK 10.0.405 or supply -DotnetPath.' }
}
[xml]$versionProps = Get-Content (Join-Path $repo 'Directory.Build.props') -Raw
$version = $versionProps.Project.PropertyGroup.DiscForgeVersion
if (-not $version) { throw 'Invalid version in Directory.Build.props.' }
$folder = Join-Path $repo ('versions\' + $version)
$zipName = 'DiscForge-CHD-' + $version + '-win-x64.zip'
$manifestName = 'DiscForge-CHD-' + $version + '-manifest.txt'
$staging = Join-Path $folder ('.build-' + [Guid]::NewGuid().ToString('N'))
$portable = Join-Path $staging 'application'
$application = Join-Path $portable 'app'
$documentation = Join-Path $portable 'documentation'
$buildInfoPath = Join-Path $PSScriptRoot 'Properties\BuildInfo.cs'
$oldBuildInfo = if (Test-Path -LiteralPath $buildInfoPath) { [IO.File]::ReadAllText($buildInfoPath) } else { $null }
New-Item -ItemType Directory -Path $application,$documentation -Force | Out-Null
$date = Get-Date -Format 'dd/MM/yyyy'
$buildInfo = "static class BuildInfo { public const string Date = `"$date`"; }"
[IO.File]::WriteAllText($buildInfoPath, $buildInfo + [Environment]::NewLine)
$promoted = $false
Push-Location $repo
try {
    & $DotnetPath publish (Join-Path $PSScriptRoot 'DiscForge-CHD.csproj') -c Release -r win-x64 --self-contained true -o $application -p:RestoreLockedMode=true -p:DiscForgeStage=Stable -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    # The launcher shares the runtime in app, where WinUI must reside beside its native DLLs.
    & $DotnetPath publish (Join-Path $repo 'BuildTools\Launcher\Launcher.csproj') -c Release -o $application -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE -ne 0) { throw 'Launcher build failed.' }
    $hostTool = Join-Path $repo 'BuildTools\HostPatcher\HostPatcher.csproj'
    & $DotnetPath build $hostTool -c Release -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'Host generator build failed.' }
    $runtime = Get-Content (Join-Path $application 'DiscForge-CHD.runtimeconfig.json') -Raw | ConvertFrom-Json
    $runtimeVersion = $runtime.runtimeOptions.includedFrameworks[0].version
    $template = Join-Path (Split-Path -Parent $DotnetPath) (
        'packs\Microsoft.NETCore.App.Host.win-x64\' + $runtimeVersion + '\runtimes\win-x64\native\apphost.exe')
    $hostDll = Join-Path $repo 'BuildTools\HostPatcher\bin\Release\net10.0\HostPatcher.dll'
    & $DotnetPath $hostDll $template (Join-Path $portable 'DiscForge-CHD.exe') 'app/DiscForge.Launcher.dll' (Join-Path $application 'DiscForge.Launcher.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Failed to generate the root executable.' }
    Copy-Item -LiteralPath 'USER-GUIDE.txt' -Destination $portable -Force
    $portugueseDocs = Join-Path $documentation 'pt-BR'
    New-Item -ItemType Directory -Path $portugueseDocs -Force | Out-Null
    Copy-Item -LiteralPath 'docs\pt-BR\README.md','docs\pt-BR\USER-GUIDE.txt','docs\pt-BR\COMPATIBILITY.md','docs\pt-BR\THIRD-PARTY.md' -Destination $portugueseDocs -Force
    Copy-Item -LiteralPath 'CHANGELOG.txt','THIRD-PARTY.md' -Destination $documentation -Force
    Copy-Item -LiteralPath 'docs\COMPATIBILITY.md' -Destination $documentation -Force
    $licenses = Join-Path $portable 'licenses'
    New-Item -ItemType Directory -Path $licenses -Force | Out-Null
    Copy-Item -Path (Join-Path $PSScriptRoot 'licenses\*') -Destination $licenses -Force
    foreach ($notice in Get-ChildItem -LiteralPath (Split-Path -Parent $DotnetPath) -File |
        Where-Object { $_.Name -match '(?i)^license|^third.party.notices' }) {
        Copy-Item -LiteralPath $notice.FullName -Destination (Join-Path $licenses ('dotnet-' + $notice.Name)) -Force
    }
    $assets = Get-Content (Join-Path $PSScriptRoot 'obj\project.assets.json') -Raw | ConvertFrom-Json
    foreach ($packageRoot in $assets.packageFolders.PSObject.Properties.Name) {
        foreach ($library in $assets.libraries.PSObject.Properties) {
            if ($library.Value.type -ne 'package') { continue }
            $location = Join-Path $packageRoot $library.Value.path
            foreach ($notice in Get-ChildItem -LiteralPath $location -File -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -match '(?i)license|notice|third.?party' }) {
                $name = $library.Name.Replace('/','-') + '-' + $notice.Name
                Copy-Item -LiteralPath $notice.FullName -Destination (Join-Path $licenses $name) -Force
            }
        }
    }
    $requiredLicenses = @(
        'COMPONENTS.json','SBOM.json','MAME-NOTICE.txt','MAME-COPYING-babdfe4.txt',
        'MAME-COPYING-a5da980.txt','MAME-COPYING-mame0289.txt','MAME-GPL-2.0.txt',
        'MAME-LGPL-2.1.txt','MAME-BSD-2-Clause.txt','MAME-BSD-3-Clause.txt',
        'MAME-BSL-1.0.txt','MAME-CC0.txt','MAME-MIT.txt','MAME-Zlib.txt',
        'SharpCompress-LICENSE.txt'
    )
    foreach ($licenseName in $requiredLicenses) {
        $licensePath = Join-Path $licenses $licenseName
        if (-not (Test-Path -LiteralPath $licensePath) -or (Get-Item -LiteralPath $licensePath).Length -le 0) {
            throw "Required license material missing or empty in portable package: licenses/$licenseName"
        }
    }
    $copyingHash = (Get-FileHash -LiteralPath (Join-Path $licenses 'MAME-COPYING-babdfe4.txt') -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($copyingHash -ne '8a103e3ed5855346a1c52dbc6efd1d30bc801a2dfe4f7ab1e1f2d417c43ee440') {
        throw 'MAME-COPYING-babdfe4.txt hash mismatch in portable package.'
    }
    $licenseFiles = @(Get-ChildItem -LiteralPath $licenses -File)
    foreach ($licensePattern in @('^dotnet-LICENSE', '(?i)^Microsoft\.WindowsAppSDK.*license', '(?i)^Microsoft\.Web\.WebView2.*LICENSE', '(?i)^SharpCompress-LICENSE')) {
        if (-not ($licenseFiles | Where-Object { $_.Name -match $licensePattern })) {
            throw "Required runtime license material missing in portable package: $licensePattern"
        }
    }
    $candidate = Join-Path $staging 'package.zip'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($portable, $candidate,
        [IO.Compression.CompressionLevel]::Optimal, $false)
    $package = [IO.Compression.ZipFile]::OpenRead($candidate)
    try {
        if ($package.Entries.Count -eq 0) { throw 'Empty ZIP package.' }
        foreach ($entry in $package.Entries) {
            $stream = $entry.Open()
            try { $stream.CopyTo([IO.Stream]::Null) } finally { $stream.Dispose() }
        }
    } finally { $package.Dispose() }
    $manifest = Join-Path $staging 'manifest.txt'
    $manifestLines = foreach ($file in Get-ChildItem -LiteralPath $portable -Recurse -File | Sort-Object FullName) {
        $relative = $file.FullName.Substring($portable.Length + 1).Replace('\', '/')
        $fileHash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        '{0}  {1,12}  {2}' -f $fileHash, $file.Length, $relative
    }
    [IO.File]::WriteAllLines($manifest, [string[]]$manifestLines, [Text.UTF8Encoding]::new($false))
    $releaseNotes = Join-Path $staging 'RELEASE.md'
    Copy-Item -LiteralPath (Join-Path $repo 'RELEASE.md') -Destination $releaseNotes -Force
    $zipHash = (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash.ToLowerInvariant()
    $manifestHash = (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash.ToLowerInvariant()
    # Promote only after the staged build, license materials, ZIP and manifest succeed.
    # Move all previous derived assets aside and restore every one on failure.
    $finalPortable = Join-Path $folder 'application'
    $backup = Join-Path $folder 'application.previous'
    $assetBackup = Join-Path $folder '.assets-previous'
    $derivedNames = @(
        $zipName,
        $manifestName,
        "DiscForge-CHD-$version-source.zip",
        "DiscForge-CHD-$version-corresponding-source.zip",
        'SHA256.txt',
        'RELEASE.md'
    )
    if (Test-Path -LiteralPath $backup) { Remove-Item -LiteralPath $backup -Recurse -Force }
    if (Test-Path -LiteralPath $assetBackup) { Remove-Item -LiteralPath $assetBackup -Recurse -Force }
    $movedOldApp = $false
    $movedOldAssets = @()
    $preexistingDerived = @($derivedNames | Where-Object {
        Test-Path -LiteralPath (Join-Path $folder $_)
    })
    if (Test-Path -LiteralPath $finalPortable) {
        Move-Item -LiteralPath $finalPortable -Destination $backup
        $movedOldApp = $true
    }
    try {
        New-Item -ItemType Directory -Path $assetBackup -Force | Out-Null
        foreach ($derivedName in $derivedNames) {
            $derivedPath = Join-Path $folder $derivedName
            if (Test-Path -LiteralPath $derivedPath) {
                Move-Item -LiteralPath $derivedPath -Destination (Join-Path $assetBackup $derivedName)
                $movedOldAssets += $derivedName
            }
        }
        Move-Item -LiteralPath $portable -Destination $finalPortable
        Move-Item -LiteralPath $candidate -Destination (Join-Path $folder $zipName)
        Move-Item -LiteralPath $manifest -Destination (Join-Path $folder $manifestName)
        Move-Item -LiteralPath $releaseNotes -Destination (Join-Path $folder 'RELEASE.md')
        $shaLines = @(
            "$zipHash  $zipName",
            "$manifestHash  $manifestName"
        )
        [IO.File]::WriteAllLines((Join-Path $folder 'SHA256.txt'), [string[]]$shaLines, [Text.UTF8Encoding]::new($false))
    } catch {
        if (Test-Path -LiteralPath $finalPortable) {
            Remove-Item -LiteralPath $finalPortable -Recurse -Force -ErrorAction SilentlyContinue
        }
        if ($movedOldApp -and (Test-Path -LiteralPath $backup)) {
            Move-Item -LiteralPath $backup -Destination $finalPortable
        }
        foreach ($derivedName in $derivedNames) {
            $derivedPath = Join-Path $folder $derivedName
            if ($movedOldAssets -contains $derivedName) {
                if (Test-Path -LiteralPath $derivedPath) {
                    Remove-Item -LiteralPath $derivedPath -Force -ErrorAction SilentlyContinue
                }
                $savedPath = Join-Path $assetBackup $derivedName
                if (Test-Path -LiteralPath $savedPath) {
                    Move-Item -LiteralPath $savedPath -Destination $derivedPath
                }
            } elseif ($preexistingDerived -notcontains $derivedName) {
                if (Test-Path -LiteralPath $derivedPath) {
                    Remove-Item -LiteralPath $derivedPath -Force -ErrorAction SilentlyContinue
                }
            }
        }
        throw
    }
    if ($movedOldApp -and (Test-Path -LiteralPath $backup)) {
        Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $assetBackup) {
        Remove-Item -LiteralPath $assetBackup -Recurse -Force -ErrorAction SilentlyContinue
    }
    $promoted = $true
    Write-Host "Portable package: $(Join-Path $folder $zipName)"
    Write-Host "File manifest: $(Join-Path $folder $manifestName)"
} catch {
    if (-not $promoted -and $null -ne $oldBuildInfo) {
        [IO.File]::WriteAllText($buildInfoPath, $oldBuildInfo)
    }
    throw
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $staging) {
        Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
    }
}
