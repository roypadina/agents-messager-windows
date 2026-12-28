#Requires -Version 7.2
[CmdletBinding()]
param(
    [ValidatePattern('\A[0-9]+\.[0-9]+\.[0-9]+(\.[0-9]+)?\z')][string]$Version,
    [Parameter(Mandatory)][string]$Out,
    [string[]]$Properties = @()
)

$ErrorActionPreference = 'Stop'
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
# Setup would pick up files left by an earlier build.
if ([IO.Directory]::Exists($Out) -and (Get-ChildItem -LiteralPath $Out -Force | Select-Object -First 1)) {
    throw "The output folder must be empty: $Out"
}

$bash = if ($IsWindows) {
    $git = (Get-Command git.exe -CommandType Application | Select-Object -First 1).Source
    # Git on PATH may be in cmd or bin. Use its Bash, even when WSL is installed.
    Join-Path (Split-Path (Split-Path $git)) 'bin/bash.exe'
} else {
    (Get-Command bash -CommandType Application | Select-Object -First 1).Source
}
if (-not [IO.File]::Exists($bash)) { throw "Bash not found: $bash" }

$work = Join-Path $Out ".publish-$([Guid]::NewGuid().ToString('N'))"
$market = Join-Path $Out 'claude-marketplace'
$cli = Join-Path $work 'cli'
$build = @('-c', 'Release', '-r', 'win-x64', '--self-contained', '--artifacts-path', $work,
    '-p:DebugType=None', '-p:DebugSymbols=false', '-p:CopyOutputSymbolsToPublishDirectory=false',
    '-p:IncludeSourceRevisionInInformationalVersion=false')
if ($Version) { $build += "-p:Version=$Version" }

Push-Location $PSScriptRoot
try {
    dotnet publish src/App/App.csproj @build @Properties -o $Out `
        -p:PublishSingleFile=false -p:PublishTrimmed=false -p:PublishReadyToRun=false
    if ($LASTEXITCODE -ne 0) { throw 'App publish failed.' }

    dotnet publish src/Cli/Cli.csproj @build @Properties -o $cli `
        -p:PublishSingleFile=true -p:PublishTrimmed=true -p:PublishReadyToRun=true `
        -p:IncludeNativeLibrariesForSelfExtract=true -p:InvariantGlobalization=false `
        -p:JsonSerializerIsReflectionEnabledByDefault=false
    if ($LASTEXITCODE -ne 0) { throw 'CLI publish failed.' }
    $files = @(Get-ChildItem -LiteralPath $cli -Force)
    if ($files.Count -ne 1 -or $files[0].Name -cne 'agents-messager.exe' -or $files[0].PSIsContainer) {
        throw "The command must ship as one executable. Found: $($files.Name -join ', ')"
    }

    # Use a relative path for Git Bash. PowerShell and Bash may see different path separators.
    Push-Location $Out
    try {
        $script = (Join-Path $PSScriptRoot 'Scripts/make-plugin.sh').Replace('\', '/')
        $pluginArgs = @('claude-marketplace')
        if ($Version) { $pluginArgs += $Version }
        & $bash $script @pluginArgs
        if ($LASTEXITCODE -ne 0) { throw 'Claude plugin packaging failed.' }
    } finally {
        Pop-Location
    }
    $bin = Join-Path $market 'plugin/bin'
    [void][IO.Directory]::CreateDirectory($bin)
    Copy-Item -LiteralPath $files[0].FullName -Destination $bin
} finally {
    Pop-Location
    if ([IO.Directory]::Exists($work)) { [IO.Directory]::Delete($work, $true) }
}

Get-ChildItem -LiteralPath $Out -Filter '*.pdb' -File -Recurse | Remove-Item -Force
