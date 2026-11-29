#requires -Version 7.6
[CmdletBinding()]
param(
    [string]$DependencyDirectory,
    [Parameter(Mandatory)][string]$Version,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\dist'),
    [string]$OfflinePackages,
    [switch]$IncludeTransitionDiagnostics
)

$ErrorActionPreference = 'Stop'
$Version = $Version -creplace '^v', ''
if ($Version -cnotmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$' -or
    ![version]::TryParse($Version, [ref]$null)) {
    throw 'Specify a version such as v0.1.0.'
}
$projectRoot = Split-Path -Parent $PSScriptRoot
$packageName = "Gakumas-RPC-DMM-v$Version"
$stateRootPath = Join-Path $projectRoot 'Gakumas-State'
if (!(Test-Path -LiteralPath (Join-Path $stateRootPath '.git')) -or
    !(Test-Path -LiteralPath (Join-Path $stateRootPath 'scripts\ReleaseTools.ps1'))) {
    throw 'Initialize Gakumas-State with: git submodule update --init --recursive'
}
$stateCommit = & git -C $stateRootPath rev-parse --verify HEAD
if ($LASTEXITCODE -ne 0 -or $stateCommit -cnotmatch '^[0-9a-f]{40}$') {
    throw 'Could not read the Gakumas-State submodule commit.'
}
. (Join-Path $stateRootPath 'scripts\ReleaseTools.ps1')

$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path
$stage = Join-Path $tempRoot ('gakumas-presence-build-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
try {
    $package = Join-Path $stage $packageName
    $payload = Join-Path $package 'payload'
    $artifacts = Join-Path $stage 'artifacts'
    $probeProject = Join-Path $stateRootPath 'src\GakumasIl2CppProbe\GakumasIl2CppProbe.csproj'
    $bridgeProject = Join-Path $projectRoot 'src\GakumasDiscordPresence\GakumasDiscordPresence.csproj'
    $launcherProject = Join-Path $projectRoot 'src\GakumasRpcStartup\GakumasRpcStartup.csproj'
    $setupProject = Join-Path $projectRoot 'src\GakumasRpcSetup\GakumasRpcSetup.csproj'
    $versionProperties = @("-p:Version=$Version", '-p:IncludeSourceRevisionInInformationalVersion=false', '-p:DebugType=None')
    $probeOutput = Join-Path $stage 'probe-build'
    $restoreOptions = @()
    if ($OfflinePackages) {
        $cache = (Resolve-Path -LiteralPath $OfflinePackages).Path
        $config = Join-Path $stage 'NuGet.Config'
        '<configuration><packageSources><clear /></packageSources></configuration>' | Set-Content -LiteralPath $config -Encoding utf8NoBOM
        $restoreOptions = @('--configfile', $config, '--source', $cache, '--packages', $cache, '-p:NuGetAudit=false')
    }

    Invoke-Dotnet (@('restore', $probeProject, '--artifacts-path', $artifacts) + $restoreOptions)
    Invoke-Dotnet (@('restore', $bridgeProject, '--artifacts-path', $artifacts) + $restoreOptions)
    Invoke-Dotnet (@('restore', $launcherProject, '--artifacts-path', $artifacts) + $restoreOptions)
    Invoke-Dotnet (@('restore', $setupProject, '--artifacts-path', $artifacts) + $restoreOptions)
    Invoke-Dotnet @('build', $probeProject, '-c', 'Release', '--no-restore', '--artifacts-path', $artifacts, '-p:DebugType=None', '-o', $probeOutput)
    Invoke-Dotnet (@('publish', $bridgeProject, '-c', 'Release', '--no-restore', '--artifacts-path', $artifacts,
        '-o', (Join-Path $payload 'bridge')) + $versionProperties)
    $iconValidatorProject = Join-Path $projectRoot 'tools\ValidateTrayIcon\ValidateTrayIcon.csproj'
    Invoke-Dotnet (@('restore', $iconValidatorProject, '--artifacts-path', $artifacts) + $restoreOptions)
    Invoke-Dotnet @('run', '--project', $iconValidatorProject, '--no-restore', '--artifacts-path', $artifacts,
        '--', (Join-Path $payload 'bridge'))
    & (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File (Join-Path $projectRoot 'tools\ValidateDiscordSender.ps1') `
        -BridgeDirectory (Join-Path $payload 'bridge') | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Discord sender verification failed.' }
    $launcherOutput = Join-Path $stage 'launcher-build'
    Invoke-Dotnet (@('publish', $launcherProject, '-c', 'Release', '--no-restore', '--artifacts-path', $artifacts,
        '-o', $launcherOutput) + $versionProperties)
    foreach ($file in Get-ChildItem -LiteralPath $launcherOutput -File) {
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $payload 'bridge')
    }
    $setupOutput = Join-Path $stage 'setup-build'
    Invoke-Dotnet (@('publish', $setupProject, '-c', 'Release', '--no-restore', '--artifacts-path', $artifacts,
        '-o', $setupOutput) + $versionProperties)

    [void][IO.Directory]::CreateDirectory((Join-Path $payload 'probe'))
    Copy-Item -LiteralPath (Join-Path $probeOutput 'GakumasIl2CppProbe.dll') -Destination (Join-Path $payload 'probe')
    $setup = Join-Path $package 'GakumasRpcSetup.exe'
    $validatorProject = Join-Path $projectRoot 'tools\ValidateLocales\ValidateLocales.csproj'
    Invoke-Dotnet (@('restore', $validatorProject, '--artifacts-path', $artifacts) + $restoreOptions)
    Invoke-Dotnet @('run', '--project', $validatorProject, '--no-restore', '--artifacts-path', $artifacts,
        '--', (Join-Path $projectRoot 'locales'))
    $setupFiles = @(Get-ChildItem -LiteralPath $setupOutput -File | Sort-Object Name)
    foreach ($file in $setupFiles) {
        Copy-Item -LiteralPath $file.FullName -Destination $package
    }

    Copy-ReaderRuntime $payload $stage $DependencyDirectory ([bool]$IncludeTransitionDiagnostics)
    & (Join-Path $stateRootPath 'scripts\Test-CoreClr.ps1') -RuntimeDirectory (Join-Path $payload 'loader\dotnet') | Out-Host
    Add-PackageLicenses $package $projectRoot 'rpc'
    Write-ReleaseManifest $package 'rpc' $Version $stateCommit
    Test-PackageLicenses $package
    & $setup --verify-package
    if ($LASTEXITCODE -ne 0) { throw 'Package verification failed.' }

    $output = [IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($OutputDirectory)).FullName
    $zipPath = Join-Path $output "$packageName.zip"
    $zipStage = Join-Path $output ('.gakumas-presence-' + [Guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [IO.Compression.ZipFile]::CreateFromDirectory($package, $zipStage, [IO.Compression.CompressionLevel]::Optimal, $true)
        [IO.File]::Move($zipStage, $zipPath)
    }
    finally { if (Test-Path -LiteralPath $zipStage) { Remove-Item -LiteralPath $zipStage } }
    Get-Item -LiteralPath $zipPath
}
finally {
    $resolvedStage = (Resolve-Path -LiteralPath $stage).Path
    if ((Split-Path -Parent $resolvedStage).TrimEnd('\') -eq $tempRoot.TrimEnd('\') -and
        (Split-Path -Leaf $resolvedStage) -match '^gakumas-presence-build-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolvedStage -Force -Recurse
    }
}
