#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '../..'
$setup = Get-Content -LiteralPath (Join-Path $repo 'setup.iss')
$kitApps = Get-Content -LiteralPath (Join-Path $repo 'external/PadinaDesignSystem/windows/PadinaKit.Core/Contact/KitApps.cs') -Raw
if ($kitApps -notmatch '\["agentsmessager-windows"\]\s*=\s*"(\{[^"]+\})_is1"') {
    throw 'Agents Messager has no Installed apps key in the kit.'
}

foreach ($define in @(
    '#define AppName "Agents Messager"'
    '#define AppSlug "agentsmessager-windows"'
    '#define AppFolder "Agents Messager"'
    '#define SetupName "AgentsMessager"'
    '#define AppExe "Agents Messager.exe"'
    ('#define AppId "{0}"' -f $Matches[1])
    '#define DataDir "{localappdata}\AgentsMessager"'
    '#define OldUninstallKey "AgentsMessager"'
    '#define FirstFolder "claude-marketplace"'
    # Only preferences and layout can be rolled back. Agent setup must see what the newer version did.
    '#define SettingsFiles "settings.json;main-window.json;settings-window.json;app-state.json"'
)) {
    if ($setup -cnotcontains $define) { throw "Expected $define in setup.iss." }
}
Write-Host 'Setup identity and rollback settings match.'
