#Requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Out)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or $env:CI -ne 'true') { throw 'REFUSED: this test installs the app and uses its real data folder. Run it only on a fresh CI runner.' }
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$kit = Join-Path $repo 'external/PadinaDesignSystem/windows/Setup'
. (Join-Path $kit 'test-tools.ps1')

$setupName = 'AgentsMessager-Setup.exe'
$install = Join-Path $env:LOCALAPPDATA 'Programs\Agents Messager'
$exe = Join-Path $install 'Agents Messager.exe'
$bin = Join-Path $install 'claude-marketplace\plugin\bin'
$cli = Join-Path $bin 'agents-messager.exe'
$data = Join-Path $env:LOCALAPPDATA 'AgentsMessager'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Agents Messager.lnk'
$uninstallKeys = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall'
$appKey = '{B45B84EC-75DB-4E57-8330-C2AD7540847F}_is1'
$registry = Join-Path $uninstallKeys $appKey
$legacyKey = Join-Path $uninstallKeys 'AgentsMessager'
$codexHome = Join-Path $Out 'codex'
$codex = Join-Path $codexHome 'config.toml'
$claudeBin = Join-Path $Out 'claude-bin'
$claudeHome = Join-Path $Out 'claude-state'
$claudeState = Join-Path $claudeHome 'state.json'
$claudeCache = Join-Path $claudeHome 'cache'
$setupState = Join-Path $data 'setup-state.json'
$originalPath = $env:PATH
$originalClaudeHome = $env:AM_TEST_CLAUDE_HOME
$logs = Join-Path $Out 'logs'
$work = Join-Path $Out 'work'
$fixture = Join-Path $Out 'fixture/setup-fixture.dll'
$dotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
$notRunning = 'agents-messager is not running (open the app or run `agents-messager daemon`)'
$script:failures = 0
$script:longestGap = 0L
$script:startedInstall = $false
$agents = @{}
$hashes = @{}
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
[void][IO.Directory]::CreateDirectory($logs)
[void][IO.Directory]::CreateDirectory($work)

function Start-Cli([string]$File, [string[]]$Arguments, [switch]$Agent) {
    $command = [Diagnostics.ProcessStartInfo]::new($File)
    $command.WorkingDirectory = $work  # programs below it count as the project's own and are never started
    $command.CreateNoWindow = $true
    $command.UseShellExecute = $false
    $command.RedirectStandardInput = $Agent.IsPresent
    $command.RedirectStandardOutput = $true
    $command.RedirectStandardError = $true
    foreach ($word in $Arguments) { $command.ArgumentList.Add($word) }
    $process = [Diagnostics.Process]::Start($command)
    $children.Add($process)
    $process
}

function Invoke-Cli([string[]]$Arguments) {
    $process = Start-Cli $cli $Arguments
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit(5000)) { throw "CLI PID $($process.Id) did not exit in five seconds." }
    @{
        Code = $process.ExitCode
        Text = $stdout.GetAwaiter().GetResult().Trim()
        Error = $stderr.GetAwaiter().GetResult().Trim()
    }
}

function Output-Of($Result) { "exit $($Result.Code), stdout '$($Result.Text)', stderr '$($Result.Error)'" }

function Get-AppProcess {
    Get-Process -Name 'Agents Messager' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -ieq $exe }
}

function Check-Install([string]$Version) {
    $entries = @(Get-ItemProperty -Path "$uninstallKeys\*" -ErrorAction SilentlyContinue |
        Where-Object DisplayName -eq 'Agents Messager')
    Assert-That (-not (Test-Path -LiteralPath $legacyKey)) 'The script installer entry still exists.'
    Assert-That ($entries.Count -eq 1 -and $entries[0].PSChildName -eq $appKey -and
        $entries[0].DisplayVersion -ceq $Version -and $entries[0].InstallLocation.TrimEnd('\') -ieq $install) (
        "Expected one Installed apps entry for $Version at $install. Found $($entries.DisplayVersion -join ', '): $($entries.InstallLocation -join ', ').")
    Assert-That ([IO.File]::Exists($shortcut)) 'Start menu shortcut is missing.'
    $shell = New-Object -ComObject WScript.Shell
    $target = $shell.CreateShortcut($shortcut).TargetPath
    Assert-That ($target -ieq $exe) "The shortcut points to '$target'."
    $path = [Environment]::GetEnvironmentVariable('Path', 'User')
    $matching = @($path -split ';' | Where-Object { $_.TrimEnd('\') -ieq $bin })
    Assert-That ($matching.Count -eq 1 -and [IO.File]::Exists($cli)) "The user PATH does not point to the installed command: '$path'."
    $config = Get-Content -LiteralPath $codex -Raw
    $expected = 'command = "' + $cli.Replace('\', '\\') + '"'
    Assert-That ($config.Contains($expected) -and $config.Contains('[mcp_servers.agents-messager]')) "Unexpected Codex config: $config"
    $installed = Invoke-Cli '--version'
    Assert-That ($installed.Code -eq 0 -and $installed.Text -ceq $Version) "Expected CLI $Version, saw $(Output-Of $installed)."
    $pluginVersion = (Get-Content -LiteralPath (Join-Path $bin '../.claude-plugin/plugin.json') -Raw | ConvertFrom-Json).version
    Assert-That ($pluginVersion -ceq $Version) "Expected Claude Code plugin $Version, saw '$pluginVersion'."
}

function Check-Claude([string]$Version) {
    $plugin = Join-Path $claudeCache "$Version/.claude-plugin/plugin.json"
    Wait-Until "Claude Code and setup-state.json did not reach $Version." {
        if (-not ((Test-Path -LiteralPath $claudeState) -and (Test-Path -LiteralPath $setupState) -and
            (Test-Path -LiteralPath $plugin))) { return $false }
        $registered = Get-Content -LiteralPath $claudeState -Raw | ConvertFrom-Json
        $stamped = Get-Content -LiteralPath $setupState -Raw | ConvertFrom-Json
        $cached = Get-Content -LiteralPath $plugin -Raw | ConvertFrom-Json
        $registered.marketplace -ieq (Join-Path $install 'claude-marketplace') -and
            $registered.version -ceq $Version -and $stamped.version -ceq $Version -and
            -not $stamped.failure -and $cached.version -ceq $Version
    }
}

function Wait-App([string]$Version) {
    $last = [ref]'CLI file is absent'
    try {
        Wait-Until "App $Version must answer status." {
            if (-not [IO.File]::Exists($cli)) { return $false }
            $result = Invoke-Cli @('status', '--session', 'setup-probe')
            $last.Value = Output-Of $result
            $result.Code -eq 0 -and $result.Text.Contains("Dana (agents-messager $Version). 1 active connection(s); 1 open chat(s)")
        }
    } catch { throw "$_ Last answer: $($last.Value)" }
    Write-Host $last.Value
}

function Check-Data {
    foreach ($file in $hashes.Keys) {
        $actual = (Get-FileHash -LiteralPath (Join-Path $data $file)).Hash
        Assert-That ($actual -ceq $hashes[$file]) "$file changed. Expected SHA-256 $($hashes[$file]), saw $actual."
    }
}

function Read-Mcp($Agent, [string]$Method, [hashtable]$Parameters) {
    $Agent.Request++
    $line = @{ jsonrpc = '2.0'; id = $Agent.Request; method = $Method; params = $Parameters } | ConvertTo-Json -Depth 8 -Compress
    $Agent.Host.StandardInput.WriteLine($line)
    $reply = $Agent.Host.StandardOutput.ReadLineAsync().WaitAsync([TimeSpan]::FromSeconds(25)).GetAwaiter().GetResult()
    Assert-That (-not [string]::IsNullOrEmpty($reply)) "$($Agent.Name) MCP ended during $Method."
    $json = $reply | ConvertFrom-Json -AsHashtable
    Assert-That ($json.id -eq $Agent.Request -and -not $json.error -and -not $json.result.isError) "$($Agent.Name) MCP $Method returned: $reply"
    $json.result
}

function Read-Chats($Agent) {
    $reply = Read-Mcp $Agent 'tools/call' @{ name = 'list_chats'; arguments = @{} }
    # The untrusted-text frame gets a new nonce with every answer.
    $text = [string]$reply.content[0].text -creplace '(chat-message )[0-9a-fA-F]{16}', '$1<nonce>'
    Assert-That ($text.Contains($script:chat) -and $text.Contains('Review requests') -and
        $text.Contains('Noam') -and $text.Contains(': active')) "$($Agent.Name) MCP listed: $text"
    $text
}

# The program's own file is gone by now. Sending a file needs parts of .NET that no earlier step used.
function Check-FirstUseOfATool {
    $file = Join-Path $Out 'first use.txt'
    Set-Content -LiteralPath $file 'made-up text'
    foreach ($agent in $agents.Values | Where-Object { $_.Chats }) {
        $agent.Request++
        $call = @{ jsonrpc = '2.0'; id = $agent.Request; method = 'tools/call'
            params = @{ name = 'send_file'; arguments = @{ chat_id = 'AAAA-BBBB-CCCC-DDDD'; paths = @($file) } } }
        $agent.Host.StandardInput.WriteLine(($call | ConvertTo-Json -Depth 8 -Compress))
        $reply = $agent.Host.StandardOutput.ReadLineAsync().WaitAsync([TimeSpan]::FromSeconds(25)).GetAwaiter().GetResult()
        Assert-That ($reply -and $reply.Contains('no such chat: AAAA')) "$($agent.Name) could not use a new tool after the update: $reply"
    }
}

function Assert-AgentsAlive {
    foreach ($agent in $agents.Values) {
        $detail = if ($agent.Host.HasExited) { $agent.Errors.GetAwaiter().GetResult().Trim() } else { 'parent is alive' }
        Assert-That (-not $agent.Process.HasExited -and -not $agent.Host.HasExited) "$($agent.Name) original PID $($agent.Process.Id) exited. $detail"
    }
}

function Wait-AgentPipes([int]$ExpectedAgents) {
    $user = [Security.Principal.WindowsIdentity]::GetCurrent()
    try { $address = "$($user.User.Value)`n$([IO.Path]::GetFullPath((Join-Path $data 'agent.sock')).ToUpperInvariant())" }
    finally { $user.Dispose() }
    $hash = [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($address))
    $name = 'agents-messager-' + [Convert]::ToHexStringLower($hash, 0, 16)
    $probe = [IO.Pipes.NamedPipeClientStream]::new('.', $name, [IO.Pipes.PipeDirection]::InOut)
    try {
        $probe.Connect(3000)
        # There is also this probe and one server instance waiting for the next client.
        $expected = $ExpectedAgents + 2
        $stable = 0
        $timer = [Diagnostics.Stopwatch]::StartNew()
        do {
            Assert-AgentsAlive
            $seen = $probe.NumberOfServerInstances
            $stable = if ($seen -eq $expected) { $stable + 1 } else { 0 }
            if ($stable -eq 3) {
                Write-Host "$ExpectedAgents agent pipes open after $($timer.ElapsedMilliseconds) ms."
                return
            }
            Start-Sleep -Milliseconds 100
        } while ($timer.Elapsed.TotalSeconds -lt 30)
        throw "Expected $expected pipe instances ($ExpectedAgents agents, probe and listener), last saw $seen."
    } finally {
        $probe.Dispose()
    }
}

function Start-Agent([string]$Name, [string]$File, [string[]]$Arguments) {
    $pidFile = Join-Path $Out "$Name.pid"
    $parent = Start-Cli $dotnet (@($fixture, 'agent', $pidFile, $File) + $Arguments) -Agent
    $errors = $parent.StandardError.ReadToEndAsync()
    $agent = @{ Name = $Name; Host = $parent; Errors = $errors; Request = 0 }
    $agents.Add($Name, $agent)
    $processId = [ref]0
    Wait-Until "$Name did not start." {
        if ($parent.HasExited) { throw "$Name launcher exited $($parent.ExitCode): $($errors.GetAwaiter().GetResult())" }
        (Test-Path -LiteralPath $pidFile) -and [int]::TryParse([IO.File]::ReadAllText($pidFile), $processId)
    }
    $agent.Process = [Diagnostics.Process]::GetProcessById($processId.Value)
    $children.Add($agent.Process)
    Write-Host "$Name started as PID $($agent.Process.Id)."
    switch ($Arguments[0]) {
        'mcp' {
            $hello = Read-Mcp $agent 'initialize' @{ protocolVersion = '2025-11-25'; capabilities = @{}; clientInfo = @{ name = 'setup-test'; version = '1' } }
            Assert-That ($hello.serverInfo.version -ceq '1.0.0') "$Name initialized as version $($hello.serverInfo.version)."
            $parent.StandardInput.WriteLine('{"jsonrpc":"2.0","method":"notifications/initialized"}')
            $agent.Chats = Read-Chats $agent
        }
        'hook' {
            $parent.StandardInput.WriteLine((@{ hook_event_name = 'SessionStart'; session_id = $Name; cwd = $Out } | ConvertTo-Json -Compress))
            $parent.StandardInput.Close()
        }
        'wait' { $parent.StandardInput.Close() }
    }
    Wait-AgentPipes $agents.Count
}

function Check-Agents {
    Assert-AgentsAlive
    foreach ($agent in $agents.Values | Where-Object { $_.Chats }) {
        $text = Read-Chats $agent
        Assert-That ($text -ceq $agent.Chats) "$($agent.Name) returned different chats after restart: $text"
    }
    # Only the two MCP connections and the original four waiters stay open.
    Wait-AgentPipes $agents.Count
    Assert-AgentsAlive
}

function Invoke-AgentUpdate([string]$Version, [int]$ExpectedExit) {
    $oldApp = Get-AppProcess | Select-Object -First 1
    Assert-That ($null -ne $oldApp) 'No running app to update.'
    $ready = Join-Path $Out "$Version/$setupName.ready"
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $setup = Start-Setup $Version "update-$Version" @('/UPDATE=1', "/WAITPID=$($oldApp.Id)", '/BACKGROUND=1')
    $children.Add($setup)
    $quit = $null
    $sampleAt = 0L
    $missingSince = -1L
    $longestGap = 0L
    $trace = Join-Path $logs "cli-$Version.log"

    # The updater waits for the ready marker before asking the app to stop.
    do {
        $now = $clock.ElapsedMilliseconds
        $missing = -not [IO.File]::Exists($cli)
        if ($missing -and $missingSince -lt 0) { $missingSince = $now }
        if (-not $missing -and $missingSince -ge 0) {
            $gap = $now - $missingSince
            $longestGap = [Math]::Max($longestGap, $gap)
            Write-Host "CLI file was absent for about $gap ms."
            $missingSince = -1
        }
        if ($now -ge $sampleAt) {
            $sampleAt = $now + 1000
            if (-not $missing) {
                try {
                    $result = Invoke-Cli @('status', '--session', 'setup-probe')
                    # Or just after CreateProcess, before .NET has found its own file.
                    if ($result.Error.StartsWith('Failed to resolve full path of the current executable [')) {
                        $missing = $true
                        if ($missingSince -lt 0) { $missingSince = $now }
                    }
                }
                catch {
                    # The move may land between File.Exists and CreateProcess.
                    if ($_.Exception.InnerException.NativeErrorCode -notin 2, 3) { throw }
                    $missing = $true
                    if ($missingSince -lt 0) { $missingSince = $now }
                }
            }
            if ($missing) { Add-Content -LiteralPath $trace "$now ms CLI file missing" }
            else {
                Add-Content -LiteralPath $trace "$now ms $(Output-Of $result)"
                Assert-That (($result.Code -eq 0 -and -not $result.Error -and $result.Text -match
                    '^You are Dana \(agents-messager 1\.0\.[01]\)\. 1 active connection\(s\); 1 open chat\(s\)') -or
                    ($result.Code -eq 3 -and -not $result.Text -and $result.Error -ceq $notRunning) -or
                    # The app closed between this call's question and its answer. The words must say so.
                    ($result.Code -eq 1 -and -not $result.Text -and $result.Error -cmatch
                    '^agents-messager: (agents-messager closed the connection$|(write|connect): \S)')) "CLI at $now ms: $(Output-Of $result)"
            }
        }
        if (-not $quit -and [IO.File]::Exists($ready)) {
            $quit = Start-Program $exe '--quit'
            $children.Add($quit)
        }
        Assert-That ($clock.Elapsed.TotalSeconds -lt 100) "Setup $Version PID $($setup.Id) timed out."
    } until ($setup.WaitForExit(50))
    Assert-That ($quit -and $quit.WaitForExit(15000) -and $quit.ExitCode -eq 0 -and $oldApp.HasExited) (
        "Setup $Version did not wait for the app to quit. See $logs/update-$Version.log.")
    Assert-That ($setup.ExitCode -eq $ExpectedExit) "Setup $Version exited $($setup.ExitCode), expected $ExpectedExit."
    if ($missingSince -ge 0) { $longestGap = [Math]::Max($longestGap, $clock.ElapsedMilliseconds - $missingSince) }
    Write-Host "Longest observed CLI file gap during $Version setup was $longestGap ms."
    Assert-That ([IO.File]::Exists($cli)) 'The setup left no command.'
    $script:longestGap = [Math]::Max($script:longestGap, $longestGap)
}

$steps = [ordered]@{
    'Build the three versions and the Claude Code stand-in' = {
        Assert-That ([Environment]::Is64BitOperatingSystem -and [Environment]::UserInteractive -and
            [Environment]::OSVersion.Version.Build -ge 22000) 'An interactive Windows 11 x64 runner is required.'
        foreach ($path in $install, $data, $registry, $legacyKey, $shortcut, $codexHome, $claudeHome) {
            Assert-That (-not (Test-Path -LiteralPath $path)) "A fixture already exists at $path. Use a fresh runner."
        }
        Assert-That (-not $env:AGENTS_MESSAGER_HOME) 'Use the test runner default app data path.'
        & $dotnet build (Join-Path $PSScriptRoot 'Fixture') --artifacts-path (Join-Path $Out 'fixture-build') -o (Split-Path $fixture)
        Assert-That ($LASTEXITCODE -eq 0) 'Fixture build failed.'
        $broken = Join-Path $Out 'broken'
        # With its own .NET: beside the app's files it would look for .NET there, and wait behind a message box.
        $options = @('-c', 'Release', '-r', 'win-x64', '--self-contained', '-p:PublishSingleFile=true',
            '--artifacts-path', (Join-Path $Out 'broken-build'), '-o', $broken)
        & $dotnet publish (Join-Path $PSScriptRoot 'Broken') @options
        Assert-That ($LASTEXITCODE -eq 0) 'Broken app build failed.'
        $options = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'false', '-p:PublishSingleFile=true',
            '--artifacts-path', (Join-Path $Out 'claude-build'), '-o', $claudeBin)
        & $dotnet publish (Join-Path $PSScriptRoot 'Claude') @options
        Assert-That ($LASTEXITCODE -eq 0) 'Claude Code stand-in build failed.'
        foreach ($version in '1.0.0', '1.0.1', '1.0.2') {
            $source = Join-Path $Out "publish $version"
            & (Join-Path $repo 'publish.ps1') -Version $version -Out $source
            if ($version -ceq '1.0.2') {
                Copy-Item -LiteralPath (Join-Path $broken 'Broken.exe') -Destination (Join-Path $source 'Agents Messager.exe') -Force
            }
            & (Join-Path $kit 'build-setup.ps1') -Script (Join-Path $repo 'setup.iss') -Source $source -Out (Join-Path $Out $version)
            Assert-That ([IO.File]::Exists((Join-Path $Out "$version/$setupName"))) "Expected $setupName for $version."
        }
    }
    'Lay out the script install and seed the made-up app data' = {
        [void][IO.Directory]::CreateDirectory($install)
        [void][IO.Directory]::CreateDirectory($codexHome)
        $env:CODEX_HOME = $codexHome
        # Setup and its watched child inherit this process environment on the per-user runner.
        $env:PATH = "$claudeBin;$originalPath"
        $env:AM_TEST_CLAUDE_HOME = $claudeHome
        $found = Get-Command claude.exe -CommandType Application | Select-Object -First 1
        Assert-That ($found.Source -ieq (Join-Path $claudeBin 'claude.exe')) 'The Claude Code stand-in is missing from PATH.'
        Set-Content -LiteralPath $codex 'model = "example"'
        $first = Join-Path $Out 'publish 1.0.0'
        Copy-Item -LiteralPath (Join-Path $first 'Agents Messager.exe') -Destination $exe
        Copy-Item -LiteralPath (Join-Path $first 'claude-marketplace') -Destination $install -Recurse
        Set-Content -LiteralPath (Join-Path $install 'uninstall.ps1') '# Left by the script installer'
        New-Item -Path $legacyKey -Force | Out-Null
        New-ItemProperty -LiteralPath $legacyKey -Name DisplayName -Value 'Agents Messager' | Out-Null
        New-ItemProperty -LiteralPath $legacyKey -Name InstallLocation -Value $install | Out-Null
        New-ItemProperty -LiteralPath $legacyKey -Name DisplayVersion -Value '1.0.0' | Out-Null
        $legacyUninstall = 'powershell.exe -NoProfile -File "' + (Join-Path $install 'uninstall.ps1') + '"'
        New-ItemProperty -LiteralPath $legacyKey -Name UninstallString -Value $legacyUninstall | Out-Null
        $shell = New-Object -ComObject WScript.Shell
        $link = $shell.CreateShortcut($shortcut)
        $link.TargetPath = $exe
        $link.WorkingDirectory = $install
        $link.Save()
        $wire = Invoke-Cli @('setup', '--cli', '--codex', '--claude')
        Assert-That ($wire.Code -eq 0) "Could not wire the script install: $(Output-Of $wire)"
        $script:chat = & $dotnet $fixture seed $data
        Assert-That ($LASTEXITCODE -eq 0 -and $script:chat -match '^([A-Z0-9]{4}-){3}[A-Z0-9]{4}$') 'Could not seed a connection and chat.'
        foreach ($file in 'identity.json', 'approvals.json', 'file-rules.json') {
            $hashes[$file] = (Get-FileHash -LiteralPath (Join-Path $data $file)).Hash
        }
    }
    'Migrate the script install to setup 1.0.0' = {
        $script:startedInstall = $true
        Assert-That ((Wait-Setup (Start-Setup '1.0.0' 'migration')) -eq 0) 'Setup 1.0.0 failed.'
        Check-Install '1.0.0'
        # Silent setup leaves an existing installation closed.
        if (-not (Get-AppProcess)) { $children.Add((Start-Program $exe '--background')) }
        Wait-App '1.0.0'
        Check-Claude '1.0.0'
        Check-Data
    }
    'A quit during failed startup still exits with an error' = {
        Quit-App
        Wait-Until 'The app never quit.' { -not (Get-AppProcess) }
        $lock = [IO.File]::Open((Join-Path $data 'log.jsonl'), 'Open', 'Read', 'None')
        try {
            $starting = Start-Program $exe @('--updated-from', '0.9.0', '--background')
            $children.Add($starting)
            Wait-AgentPipes 0
            Quit-App
            Assert-That ($starting.WaitForExit(15000) -and $starting.ExitCode -eq 1) 'The watched app did not report startup failure.'
        } finally {
            $lock.Dispose()
        }
        $children.Add((Start-Program $exe '--background'))
        Wait-App '1.0.0'
    }
    'A start that is blocked ends inside the 30 seconds the setup watches, without a message box' = {
        Quit-App
        Wait-Until 'The app never quit.' { -not (Get-AppProcess) }
        $lock = [IO.File]::Open((Join-Path $data 'log.jsonl'), 'Open', 'Read', 'None')
        try {
            $starting = Start-Program $exe @('--updated-from', '1.0.0', '--background')
            $children.Add($starting)
            Assert-That ($starting.WaitForExit(25000) -and $starting.ExitCode -eq 1) 'The blocked app did not end with an error in time.'
        } finally {
            $lock.Dispose()
        }
        $children.Add((Start-Program $exe '--background'))
        Wait-App '1.0.0'
    }
    'A locked Codex config stops cleanup before any other part' = {
        $oldApp = Get-AppProcess | Select-Object -First 1
        $lock = [IO.File]::Open($codex, 'Open', 'Read', 'None')
        try {
            $cleanup = Start-Program $exe '--cleanup'
            $children.Add($cleanup)
            Assert-That ($cleanup.WaitForExit(15000) -and $cleanup.ExitCode -eq 1) 'Cleanup did not fail on the locked config.'
        } finally {
            $lock.Dispose()
        }
        Assert-That (-not $oldApp.HasExited) 'Cleanup quit the running app.'
        $why = Get-Content -LiteralPath (Join-Path $data 'uninstall-problem.txt') -Raw
        Assert-That ($why.Contains('could not remove the Codex entry')) "The note for the user says: $why"
        Check-Install '1.0.0'
        Check-Claude '1.0.0'
        $links = 'HKCU:\Software\Classes\agents-messager\shell\open\command'
        Assert-That ((Get-Item -LiteralPath $links).GetValue('') -ieq ('"' + $exe + '" "%1"')) 'Cleanup removed the invite link.'
    }
    'Start MCP, hook wait and CLI wait from both locations' = {
        $copy = Join-Path $Out 'plugin-copy'
        [void][IO.Directory]::CreateDirectory($copy)
        $copiedCli = Join-Path $copy 'agents-messager.exe'
        Copy-Item -LiteralPath (Join-Path $claudeCache '1.0.0/bin/agents-messager.exe') -Destination $copiedCli
        foreach ($location in (@{ installed = $cli; copied = $copiedCli }).GetEnumerator()) {
            Start-Agent "$($location.Key)-mcp" $location.Value 'mcp'
            Start-Agent "$($location.Key)-hook" $location.Value @('hook', 'wait')
            Start-Agent "$($location.Key)-wait" $location.Value @('wait', '--session', "$($location.Key)-wait")
        }
    }
    'Install 1.0.1 while all six commands are still running' = {
        Invoke-AgentUpdate '1.0.1' 0
        Wait-App '1.0.1'
        Check-Agents
        Check-FirstUseOfATool
        Check-Install '1.0.1'
        Check-Claude '1.0.1'
        Check-Data
    }
    'Repair 1.0.1 by hand while the app and all six commands are running' = {
        $oldApp = Get-AppProcess | Select-Object -First 1
        Assert-That ((Wait-Setup (Start-Setup '1.0.1' 'repair')) -eq 0) 'The setup by hand failed.'
        $newApp = Get-AppProcess | Select-Object -First 1
        Assert-That ($oldApp.HasExited -and $newApp) 'The setup did not start the app again.'
        Wait-App '1.0.1'
        Check-Agents
        Check-Install '1.0.1'
        Check-Claude '1.0.1'
        Check-Data
    }
    'Fail startup of 1.0.2 and restore 1.0.1' = {
        Invoke-AgentUpdate '1.0.2' 21
        $log = Get-Content -LiteralPath (Join-Path $logs 'update-1.0.2.log') -Raw
        Assert-That ($log.Contains('Program ended with exit code 1.') -and $log.Contains('Restoring the previous installation.')) (
            'Setup did not log the intended startup failure and rollback. See update-1.0.2.log.')
        $failedPlugin = Join-Path $claudeCache '1.0.2/.claude-plugin/plugin.json'
        Assert-That ((Get-Content -LiteralPath $failedPlugin -Raw | ConvertFrom-Json).version -ceq '1.0.2') (
            'The broken app did not refresh the cached plugin before it failed.')
        Wait-App '1.0.1'
        Check-Agents
        Check-Install '1.0.1'
        Check-Claude '1.0.1'
        Check-Data
    }
    'Uninstall while the original commands run and keep the app data' = {
        Invoke-Uninstall 'uninstall'
        Assert-AgentsAlive
        Assert-That (-not (Get-AppProcess)) 'The app is still running after uninstall.'
        $config = (Get-Content -LiteralPath $codex -Raw).Trim()
        Assert-That ($config -ceq 'model = "example"') "Expected only the unrelated Codex setting. Saw: $config"
        $path = [Environment]::GetEnvironmentVariable('Path', 'User')
        Assert-That ($bin -notin ($path -split ';')) "Uninstall left the command on PATH: $path"
        $registered = Get-Content -LiteralPath $claudeState -Raw | ConvertFrom-Json
        Assert-That (-not $registered.marketplace -and -not $registered.version -and
            -not (Test-Path -LiteralPath $claudeCache)) 'Uninstall left the Claude Code plugin or marketplace behind.'
        Check-Data
        $history = Join-Path $data 'log.jsonl'
        Assert-That ([IO.File]::Exists($history) -and [IO.File]::ReadAllText($history).Contains($script:chat)) (
            'The chat was missing from the log after uninstall.')
    }
    # Last, so that a slow swap does not hide what the other steps find.
    'The command was never missing for more than five seconds' = {
        Assert-That ($script:longestGap -le 5000) "It was missing for about $script:longestGap ms."
    }
}

try {
    foreach ($step in $steps.GetEnumerator()) {
        Invoke-Step $step.Key $step.Value
        if ($script:failures -gt 0) { break }
    }
} finally {
    if ($script:startedInstall -and (Get-AppProcess)) {
        Invoke-Step 'Ask the remaining app to quit' { Quit-App }
    }
    if ($script:startedInstall -and (Test-Path -LiteralPath (Join-Path $data 'last-error.txt'))) {
        Copy-Item -LiteralPath (Join-Path $data 'last-error.txt') -Destination $logs
    }
    # Only these processes were started by the test.
    for ($i = $children.Count - 1; $i -ge 0; $i--) {
        $process = $children[$i]
        if (-not $process.HasExited) {
            try { $process.Kill(); [void]$process.WaitForExit(5000) }
            catch [InvalidOperationException] { if (-not $process.HasExited) { throw } }
        }
        $process.Dispose()
    }
    foreach ($agent in $agents.Values) {
        if ($agent.Errors.IsCompletedSuccessfully) {
            Set-Content -LiteralPath (Join-Path $logs "$($agent.Name)-stderr.log") $agent.Errors.Result
        }
    }
    $env:PATH = $originalPath
    $env:AM_TEST_CLAUDE_HOME = $originalClaudeHome
}

Write-Host "$script:failures setup checks failed. Logs: $logs"
if ($script:failures -gt 0) { exit 1 }
exit 0
