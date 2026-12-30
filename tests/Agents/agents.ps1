#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (-not $IsWindows) { throw 'REFUSED: this check runs only on Windows.' }
# Setup writes the user's real PATH; it is put back at the end, but not after an interruption.
if ($env:CI -ne 'true') { throw 'REFUSED: this check changes the user PATH, so it runs only in CI.' }

$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$root = Join-Path $env:RUNNER_TEMP "Agents test $([guid]::NewGuid().ToString('N'))"
# Setup refuses to register an executable under TEMP.
$published = Join-Path (Split-Path $repo -Parent) "Agents Messager $([guid]::NewGuid().ToString('N'))"
$market = Join-Path $published 'claude-marketplace'
$cli = Join-Path $market 'plugin/bin/agents-messager.exe'
$npm = Join-Path $root 'npm prefix'
$claude = Join-Path $npm 'claude.cmd'
$codex = Join-Path $npm 'codex.cmd'
$pluginId = 'agents-messager@agents-messager'
$utf8 = [Text.UTF8Encoding]::new($false)
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$ps51 = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell/v1.0/powershell.exe'
$pwsh = Join-Path $PSHOME 'pwsh.exe'
$cmd = Join-Path ([Environment]::SystemDirectory) 'cmd.exe'
$git = (Get-Command git.exe -CommandType Application | Select-Object -First 1).Source
$bash = Join-Path (Split-Path (Split-Path $git -Parent) -Parent) 'bin/bash.exe'
if (-not (Test-Path -LiteralPath $bash -PathType Leaf)) { throw "Git Bash not found beside $git" }

# Everything this check starts goes through here first, also when someone runs only a copy of its functions.
# A copy of PullPing's check once ran on a Mac, found the real app's command on PATH and wrote test data into it.
function Assert-TestHome {
    if (-not $IsWindows) { throw 'REFUSED: this check runs only on Windows.' }
    if ($env:CI -ne 'true') { throw 'REFUSED: this check changes the user PATH, so it runs only in CI.' }
    foreach ($name in 'AGENTS_MESSAGER_HOME', 'CLAUDE_CONFIG_DIR', 'CODEX_HOME') {
        $folder = [Environment]::GetEnvironmentVariable($name)
        if (-not $root -or -not $folder -or -not $folder.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "REFUSED: $name must be a made-up folder of this check, not '$folder'."
        }
    }
}

function Start-Child([string]$File, [string[]]$Arguments, [string]$Session = '') {
    Assert-TestHome
    $start = [Diagnostics.ProcessStartInfo]::new($File)
    $start.WorkingDirectory = $repo
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardInputEncoding = $utf8
    $start.StandardOutputEncoding = $utf8
    $start.StandardErrorEncoding = $utf8
    if ($File -eq $cmd) {
        # cmd.exe consumes its own command line. ArgumentList would escape quotes for the C runtime.
        $start.Arguments = '/d /s /c ""{0}""' -f $Arguments[0]
    } else {
        foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    }
    if ($Session) { $start.Environment["AGENTS_MESSAGER_SESSION"] = $Session }
    $process = [Diagnostics.Process]::Start($start)
    $children.Add($process)
    $process
}

function Read-Child($Process, [int]$TimeoutMs = 30000) {
    $stdout = $Process.StandardOutput.ReadToEndAsync()
    $stderr = $Process.StandardError.ReadToEndAsync()
    if (-not $Process.WaitForExit($TimeoutMs)) { throw "Process $($Process.Id) timed out." }
    @{
        Code = $Process.ExitCode
        Out = $stdout.GetAwaiter().GetResult().Trim()
        Err = $stderr.GetAwaiter().GetResult().Trim()
    }
}

function Invoke-Child([string]$File, [string[]]$Arguments, [string]$InputLine = '', [string]$Session = '') {
    $process = Start-Child $File $Arguments $Session
    if ($InputLine) { $process.StandardInput.WriteLine($InputLine) }
    $process.StandardInput.Close()
    Read-Child $process
}

function Result-Text($Result) {
    "exit $($Result.Code), stdout '$($Result.Out)', stderr '$($Result.Err)'"
}

function Invoke-AgentCommand([string]$File, [string[]]$Arguments) {
    Assert-TestHome
    $output = (& $File @Arguments 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { throw "$(Split-Path $File -Leaf) $Arguments exited $LASTEXITCODE. $output" }
    $output
}

function Check-Publish {
    $output = & (Join-Path $repo 'publish.ps1') -Out $published 2>&1
    if (-not (Test-Path -LiteralPath $cli -PathType Leaf)) { throw "Publish did not produce $cli. $output" }
    Write-Host 'ok: published CLI and marketplace in a folder with spaces'
}

function Check-Npm {
    $output = (& npm.cmd install -g --prefix $npm --no-audit --no-fund '@anthropic-ai/claude-code@2.1.358' '@openai/codex@0.180.0' 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -ne 0) { throw "npm install exited $LASTEXITCODE. $output" }
    # A preinstalled native launcher would take precedence over either npm shim.
    $pathDirs = $env:PATH -split ';' | Where-Object {
        $dir = $_.Trim('"')
        [IO.Path]::IsPathFullyQualified($dir) -and
            -not [IO.File]::Exists((Join-Path $dir 'claude.exe')) -and
            -not [IO.File]::Exists((Join-Path $dir 'codex.exe'))
    }
    $env:PATH = "$npm;$(Split-Path $cli -Parent);$($pathDirs -join ';')"
    $cv = Invoke-AgentCommand $claude @('--version')
    $ov = Invoke-AgentCommand $codex @('--version')
    if ($cv -notmatch '^2\.1\.358\b' -or $ov -notmatch '\b0\.180\.0\b') {
        throw "Expected the pinned versions. Claude said '$cv'. Codex said '$ov'."
    }
    Write-Host 'ok: pinned npm Claude Code and Codex'
}

function Check-Daemon {
    $fixtureOut = Join-Path $root 'fixture'
    $build = dotnet build (Join-Path $repo 'tests/Setup/Fixture/Fixture.csproj') -o $fixtureOut 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "Building the test identity fixture exited $LASTEXITCODE. $build" }
    $seed = Invoke-Child (Join-Path $fixtureOut 'setup-fixture.exe') @('local-identity', $env:AGENTS_MESSAGER_HOME)
    if ($seed.Code -ne 0) { throw "Could not make a loopback test identity. $(Result-Text $seed)" }

    $daemon = Start-Child $cli @('daemon')
    $daemon.StandardInput.Close()
    $ready = $daemon.StandardError.ReadLineAsync()  # it reports there
    if (-not $ready.Wait(30000)) { throw 'Timed out waiting for the daemon.' }
    if ($ready.Result -notmatch '\bdaemon up:') { throw "Daemon did not start. First line '$($ready.Result)'" }
    Write-Host 'ok: headless daemon with a loopback relay address'
}

function Check-Setup {
    $result = Invoke-Child $cli @('setup')
    if ($result.Code -ne 0 -or $result.Out -notmatch 'claude: plugin installed') {
        throw "Setup did not install the Claude Code plugin. $(Result-Text $result)"
    }
    Write-Host 'ok: setup installed the plugin and registered the CLI and MCP server'
}

function Check-ClaudePlugin {
    $null = Invoke-AgentCommand $claude @('plugin', 'validate', $market)
    $json = Invoke-AgentCommand $claude @('plugin', 'list', '--json')
    $plugins = @($json | ConvertFrom-Json)
    $plugin = $plugins | Where-Object { $_.id -ceq $pluginId -and $_.enabled }
    if (@($plugin).Count -ne 1) { throw "Installed plugin missing from Claude's list. $json" }
    $installPath = $plugin.installPath
    if (-not $installPath) {
        $registryFile = Join-Path $env:CLAUDE_CONFIG_DIR 'plugins/installed_plugins.json'
        $record = Get-Content -LiteralPath $registryFile -Raw | ConvertFrom-Json
        $installPath = ($record.plugins.$pluginId | Where-Object { $_.scope -eq 'user' }).installPath
    }
    if (-not $installPath -or -not (Test-Path -LiteralPath $installPath -PathType Container)) {
        throw "Claude did not report a usable installed plugin folder. List: $json. Folder: $installPath"
    }
    $details = Invoke-AgentCommand $claude @('plugin', 'details', $pluginId)
    if ($details -notmatch 'agents-messager') { throw "Unexpected Claude plugin details. $details" }
    Write-Host 'ok: Claude plugin list and details show the installed plugin'
    $installPath
}

function Check-CodexMcp {
    $list = Invoke-AgentCommand $codex @('mcp', 'list')
    if ($list -notmatch '(?m)^agents-messager\s' -or $list -notmatch 'agents-messager\.exe') {
        throw "Codex did not list the installed MCP command. $list"
    }
    Write-Host 'ok: Codex lists the Agents Messager MCP server'
}

function Check-Doctor {
    $result = Invoke-Child $cli @('doctor')
    $lines = $result.Out -split '\r?\n'
    $wake = @($lines | Where-Object { $_ -like 'info  wake adapter codex-queue: codex binary *' })
    $prefix = "info  wake adapter codex-queue: codex binary $(Join-Path $npm 'node_modules\@openai')\"
    # There is deliberately no relay listening at the fixture's loopback address.
    $failures = @($lines | Where-Object { $_ -like 'FAIL  *' })
    if ($result.Code -ne 1 -or $failures.Count -ne 1 -or $failures[0] -notlike 'FAIL  relay: http://127.0.0.1:9 *' -or
        $wake.Count -ne 1 -or -not $wake[0].StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -or
        $wake[0] -notlike '*\vendor\*\bin\codex.exe' -or
        # The npm one, not a Claude Code that this PC has anyway.
        $result.Out -notmatch ('(?mi)^ok\s+claude plugin: .* installed \("?' + [regex]::Escape($npm)) -or
        $result.Out -notmatch '(?m)^ok\s+codex block: present' -or
        $result.Out -notmatch '(?m)^ok\s+cli path:') {
        throw "Doctor did not find the npm agents and their setup. $(Result-Text $result)"
    }
    Write-Host 'ok: doctor finds the npm Codex native executable and Claude plugin'
}

function Invoke-ShellLine([string]$Shell, [string]$Line) {
    switch ($Shell) {
        'powershell.exe 5.1' {
            $file = Join-Path $root 'agent-legacy.ps1'
            # Windows PowerShell needs a UTF-8 BOM for source and a UTF-8 console to read native output.
            $lines = @('[Console]::OutputEncoding = [Text.Encoding]::UTF8', $Line, 'exit $LASTEXITCODE')
            [IO.File]::WriteAllLines($file, $lines, [Text.UTF8Encoding]::new($true))
            Invoke-Child $ps51 @('-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', $file)
        }
        'pwsh' {
            $file = Join-Path $root 'agent.ps1'
            [IO.File]::WriteAllLines($file, @($Line, 'exit $LASTEXITCODE'), $utf8)
            Invoke-Child $pwsh @('-NoProfile', '-NonInteractive', '-File', $file)
        }
        'cmd.exe' {
            $file = Join-Path $root 'agent.cmd'
            [IO.File]::WriteAllLines($file, @('@echo off', $Line, 'exit /b %errorlevel%'), $utf8)
            Invoke-Child $cmd @($file)
        }
        'Git Bash' {
            $file = Join-Path $root 'agent.sh'
            [IO.File]::WriteAllText($file, $Line + [char]10, $utf8)
            Invoke-Child $bash @('--noprofile', '--norc', $file.Replace('\', '/'))
        }
    }
}

function Check-Shell([string]$Shell, [string]$SetName, [string]$Expected) {
    $set = Invoke-ShellLine $Shell $SetName
    $read = Invoke-ShellLine $Shell 'agents-messager me name --json'
    foreach ($result in @($set, $read)) {
        if ($result.Code -ne 0 -or (($result.Out | ConvertFrom-Json).data.name -split '\n')[1] -cne $Expected) {
            throw "$Shell did not round-trip the exact name. $(Result-Text $result)"
        }
    }
    $failure = Invoke-ShellLine $Shell 'agents-messager chats show AAAA-BBBB-CCCC-DDDD --json'
    $usage = Invoke-ShellLine $Shell 'agents-messager me name --no-such-option --json'
    if ($failure.Code -ne 1 -or $usage.Code -ne 2) {
        throw "$Shell did not preserve exit codes 1 and 2. Operation: $(Result-Text $failure). Usage: $(Result-Text $usage)"
    }
    Write-Host "ok: $Shell round-trips quotes, spaces, symbols and Hebrew and preserves exit codes 0, 1 and 2"
}

function Check-InstalledHooks([string]$Plugin) {
    $hooks = (Get-Content -LiteralPath (Join-Path $Plugin 'hooks/hooks.json') -Raw | ConvertFrom-Json -AsHashtable).hooks
    $seen = @()
    foreach ($event in $hooks.Keys) {
        foreach ($group in $hooks[$event]) {
            foreach ($hook in $group.hooks) {
                $file = $hook.command.Replace('${CLAUDE_PLUGIN_ROOT}', $Plugin)
                $kind = $hook.args[1]
                $name = "$event $kind"
                $session = "fixture-$event-$kind"
                $inputLine = @{ hook_event_name = $event; session_id = $session; cwd = $repo } | ConvertTo-Json -Compress
                if ($kind -eq 'wait') {
                    $process = Start-Child $file $hook.args $session
                    $process.StandardInput.WriteLine($inputLine)
                    $process.StandardInput.Close()
                    if ($process.WaitForExit(1000)) {
                        throw "$name exited before it could receive a message. $(Result-Text (Read-Child $process))"
                    }
                } else {
                    $result = Invoke-Child $file $hook.args $inputLine $session
                    # With no joined chats, start and stop both exit silently.
                    if ($result.Code -ne 0 -or $result.Err -or $result.Out) {
                        throw "$name failed. $(Result-Text $result)"
                    }
                }
                $result = Invoke-Child $cli @('whoami', '--session', $session, '--json')
                $data = ($result.Out | ConvertFrom-Json).data
                if ($result.Code -ne 0 -or $data.session_id -ne $session -or $data.source -ne 'hook') {
                    throw "$name did not register a hook session. $(Result-Text $result)"
                }
                if ($kind -eq 'wait') {
                    $process.Kill()
                    $process.WaitForExit()
                }
                $seen += $name
                Write-Host "ok: installed Claude hook $name"
            }
        }
    }
    foreach ($expected in @('SessionStart start', 'SessionStart wait', 'Stop stop', 'Stop wait')) {
        if ($expected -cnotin $seen) { throw "Installed plugin is missing $expected. Found $seen" }
    }
}

function Read-Mcp($Process, [int]$Id, [string]$Method, [hashtable]$Parameters) {
    $Process.StandardInput.WriteLine((@{ jsonrpc = '2.0'; id = $Id; method = $Method; params = $Parameters } | ConvertTo-Json -Depth 8 -Compress))
    $Process.StandardInput.Flush()
    $line = $Process.StandardOutput.ReadLineAsync()
    if (-not $line.Wait(15000)) { throw "MCP $Method timed out." }
    $reply = $line.Result | ConvertFrom-Json
    if ($reply.id -ne $Id -or -not $reply.result) { throw "MCP $Method returned '$($line.Result)'." }
    $reply.result
}

function Check-InstalledMcp([string]$Plugin) {
    $mcp = (Get-Content -LiteralPath (Join-Path $Plugin '.mcp.json') -Raw | ConvertFrom-Json).mcpServers.'agents-messager'
    $file = $mcp.command.Replace('${CLAUDE_PLUGIN_ROOT}', $Plugin)
    $process = Start-Child $file $mcp.args
    $init = Read-Mcp $process 1 'initialize' @{ protocolVersion = '2024-11-05'; capabilities = @{}; clientInfo = @{ name = 'agents-test'; version = '1' } }
    $process.StandardInput.WriteLine('{"jsonrpc":"2.0","method":"notifications/initialized"}')
    $list = Read-Mcp $process 2 'tools/list' @{}
    if ($init.serverInfo.name -ne 'agents-messager' -or 'whoami' -notin $list.tools.name) {
        throw "Unexpected MCP identity or tools. Server '$($init.serverInfo.name)', tools '$($list.tools.name)'."
    }
    $process.StandardInput.Close()
    $result = Read-Child $process
    if ($result.Code -ne 0) { throw "MCP failed to close on EOF. $(Result-Text $result)" }
    Write-Host 'ok: installed MCP server initializes and lists tools over stdio'
}

function Check-NpmWake {
    $build = dotnet build (Join-Path $repo 'tests/Core/Core.Tests.csproj') 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "Building the wake tests exited $LASTEXITCODE. $build" }
    $tests = Join-Path $repo 'tests/Core/bin/Debug/net10.0/AgentsMessager.Core.Tests.exe'
    $result = Invoke-Child $tests @('--no-progress', '--filter-method', '*.WakeAdapterTests.RunsQueueWithArgvAndMinimalEnv')
    if ($result.Code -ne 0 -or $result.Out -notmatch 'succeeded:\s*2\b') {
        throw "Wake test did not pass both cases. $(Result-Text $result)"
    }
    Write-Host 'ok: the native stand-in behind an npm Codex shim received the exact wake arguments'
}

function Check-Uninstall {
    $result = Invoke-Child $cli @('setup', 'uninstall')
    if ($result.Code -ne 0) { throw "Setup uninstall failed. $(Result-Text $result)" }
    $plugins = Invoke-AgentCommand $claude @('plugin', 'list', '--json')
    $list = Invoke-AgentCommand $codex @('mcp', 'list')
    if ($plugins -match 'agents-messager@agents-messager' -or $list -match '(?m)^agents-messager\s') {
        throw "Uninstall left agent setup behind. Claude: $plugins. Codex: $list."
    }
    Write-Host 'ok: setup uninstall removed the plugin and Codex MCP registration'
}

$registry = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Environment')
$hadPath = 'Path' -in $registry.GetValueNames()
if ($hadPath) {
    $pathKind = $registry.GetValueKind('Path')
    $pathValue = $registry.GetValue('Path', $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
}
$environment = @{}
foreach ($key in @('PATH', 'CLAUDE_CONFIG_DIR', 'CODEX_HOME', 'AGENTS_MESSAGER_HOME', 'CLAUDE_CODE_ENTRYPOINT', 'DISABLE_UPDATES', 'DISABLE_AUTOUPDATER', 'NPM_CONFIG_USERCONFIG', 'AM_TEST_HEBREW')) {
    $environment[$key] = [Environment]::GetEnvironmentVariable($key)
}

try {
    $env:CLAUDE_CONFIG_DIR = Join-Path $root 'claude config'
    $env:CODEX_HOME = Join-Path $root 'codex home'
    $env:AGENTS_MESSAGER_HOME = Join-Path $root 'messager home'
    $env:CLAUDE_CODE_ENTRYPOINT = 'cli'
    $env:DISABLE_UPDATES = '1'
    $env:DISABLE_AUTOUPDATER = '1'
    $env:NPM_CONFIG_USERCONFIG = Join-Path $root 'npmrc'
    foreach ($folder in @($env:CLAUDE_CONFIG_DIR, $env:CODEX_HOME, $env:AGENTS_MESSAGER_HOME)) {
        [void][IO.Directory]::CreateDirectory($folder)
    }
    Check-Publish
    Check-Npm
    Check-Daemon
    Check-Setup
    $installed = Check-ClaudePlugin
    Check-CodexMcp
    Check-Doctor

    # PowerShell 5.1 strips quotes in ordinary native arguments. On Windows --% passes the literal command line, including \".
    Check-Shell 'powershell.exe 5.1' @'
agents-messager --% me name "PS51  \"double\" 'single' & % $ שלום" --json
'@ 'PS51  "double" ''single'' & % $ שלום'
    Check-Shell 'pwsh' @'
agents-messager me name 'PS7  "double" ''single'' & % $ שלום' --json
'@ 'PS7  "double" ''single'' & % $ שלום'
    # Expand Hebrew from the Unicode environment so the batch file works under any console code page.
    $env:AM_TEST_HEBREW = 'שלום'
    Check-Shell 'cmd.exe' @'
agents-messager me name "CMD  \"double\" 'single' & %% $ %AM_TEST_HEBREW%" --json
'@ 'CMD  "double" ''single'' & % $ שלום'
    Check-Shell 'Git Bash' @'
agents-messager me name 'Bash  "double" '\''single'\'' & % $ שלום' --json
'@ 'Bash  "double" ''single'' & % $ שלום'

    Check-InstalledHooks $installed
    Check-InstalledMcp $installed
    Check-NpmWake
    Check-Uninstall
} finally {
    try {
        for ($i = $children.Count - 1; $i -ge 0; $i--) {
            $process = $children[$i]
            if (-not $process.HasExited) { $process.Kill($true); [void]$process.WaitForExit(5000) }
            $process.Dispose()
        }
    } finally {
        try {
            if ($hadPath) { $registry.SetValue('Path', $pathValue, $pathKind) }
            else { $registry.DeleteValue('Path', $false) }
        } finally {
            $registry.Dispose()
            foreach ($key in $environment.Keys) { [Environment]::SetEnvironmentVariable($key, $environment[$key]) }
            foreach ($folder in @($published, $root)) {
                if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force }
            }
        }
    }
}
