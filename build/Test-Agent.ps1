<#
Integration test of the published agent. Uses --dry-run and its own data folder, so neither the
Explorer nor the lid action nor the user's settings are touched. A copy in use may keep running. Needs no attached dock; pass
-ExpectDock to require one.
#>
param([string]$Exe = "$PSScriptRoot/../artifacts/x64/Dockwright.exe", [string]$ExpectDock)
$ErrorActionPreference = 'Stop'

$data = Join-Path ([IO.Path]::GetTempPath()) "dockwright-test-$PID"
New-Item -ItemType Directory $data | Out-Null
# A copy without the settings window, which would otherwise take the pipe before this test does.
$bin = New-Item -ItemType Directory "$data-bin"
Copy-Item $Exe $bin
$Exe = Join-Path $bin (Split-Path $Exe -Leaf)
$env:DOCKWRIGHT_DATA = $data
$script:failed = 0

function Assert($ok, $what) { if ($ok) { "  ok    $what" } else { "  FAIL  $what"; $script:failed++ } }
function Get-Log { Get-Content (Join-Path $data 'dockwright.log') }
function Get-Lid { ('SUB_BUTTONS LIDACTION', 'SUB_VIDEO VIDEOIDLE', 'SUB_VIDEO VIDEOCONLOCK', 'SUB_SLEEP STANDBYIDLE' | ForEach-Object { $g, $s = -split $_; powercfg /qh SCHEME_CURRENT $g $s | Select-String '0x0000' }) -join '' }

function Connect-Agent {
    $c = [IO.Pipes.NamedPipeClientStream]::new('.', "Dockwright.Settings.$((Get-Process -Id $PID).SessionId).Test", 'InOut', 'Asynchronous')
    $c.Connect(5000)
    $script:pipe = $c
    $script:reader = [IO.StreamReader]::new($c)
    $script:next = $null
}
# Reads states until the condition holds; the last state is returned either way.
function Wait-State([scriptblock]$Condition, [int]$Seconds = 6) {
    $end = [DateTime]::UtcNow.AddSeconds($Seconds)
    while ([DateTime]::UtcNow -lt $end) {
        $script:next ??= $script:reader.ReadLineAsync()
        if (-not $script:next.Wait([math]::Max(1, [int]($end - [DateTime]::UtcNow).TotalMilliseconds))) { break }
        $script:state = $script:next.Result | ConvertFrom-Json; $script:next = $null
        if (& $Condition $script:state) { return $true }
    }
    return $false
}
function Send($request) {
    $bytes = [Text.Encoding]::UTF8.GetBytes(($request | ConvertTo-Json -Compress -Depth 5) + "`n")
    $script:pipe.Write($bytes); $script:pipe.Flush()
}
function Start-Agent { $script:agent = Start-Process $Exe '--dry-run' -PassThru }
function Stop-Agent {
    $script:pipe.Dispose()
    $quit = Start-Process $Exe '--quit' -PassThru; [void]$quit.WaitForExit(16000)
    Assert ($quit.ExitCode -eq 0 -and $script:agent.WaitForExit(3000)) 'exits when asked to'
}
# Effects are logged indented below their event; requests of the window are not.
$effects = '\]   \w+ \{|lid action|restarting explorer|update check|autostart'

try {
    $lid = Get-Lid
    'First start'
    Start-Agent; Connect-Agent
    Assert (Wait-State { $args[0].showSetup }) 'setup is shown'
    Assert (-not $state.settings.setupDone) 'setup is not done'
    if ($ExpectDock) {
        Assert ($state.foundName -eq $ExpectDock) "finds the dock ('$($state.foundName)')"
        Assert $state.foundCertain 'is certain about it'
    }
    Send @{ command = 'RestartExplorer' }; Send @{ command = 'Pause' }; Send @{ command = 'CheckUpdate' }
    Start-Sleep 2
    Assert (-not (Get-Log | Select-String $effects)) 'nothing was carried out before the setup is finished'
    Assert (-not $state.docked) 'is not active yet'

    'Aborted setup'
    Send @{ command = 'SetOptions'; options = @{ graceMinutes = 7; restartOnDock = $true } }
    [void](Wait-State { $args[0].settings.dockWake.options.graceMinutes -eq 7 })
    Stop-Agent; Start-Agent; Connect-Agent
    Assert (Wait-State { $args[0].showSetup }) 'setup is shown again'
    Assert ($state.settings.dockWake.options.graceMinutes -eq 7) 'earlier choices are kept'

    'Finished setup'
    Send @{ command = 'FinishSetup' }
    Assert (Wait-State { $args[0].settings.setupDone -and -not $args[0].showSetup }) 'setup is done'
    if ($ExpectDock) {
        Assert (Wait-State { $args[0].docked }) 'dock is active at once'
        Assert ($state.settings.dockWake.docks[0].origin -eq 'Automatic') 'dock was stored as detected automatically'
    }
    Assert (-not (Get-Log | Select-String 'RestartExplorer \{')) 'taking over the state does not restart Explorer'
    Assert ([bool](Get-Log | Select-String 'SetLidOverride')) 'DockWake is working now'

    'Times at the dock and appearance'
    Send @{ command = 'SetOptions'; options = @{ dockDisplayMinutes = 0; dockSleepMinutes = 30; dockLockMinutes = 15 } }
    Assert (Wait-State { $args[0].settings.dockWake.options.dockLockMinutes -eq 15 }) 'times are stored'
    if ($ExpectDock) {
        Assert ([bool](Get-Log | Select-String 'timeout Display mains := 0 s')) 'screen stays on at the dock'
        Assert ([bool](Get-Log | Select-String 'timeout LockedDisplay mains := 0 s')) 'also on the lock screen'
        Assert (-not (Get-Log | Select-String 'timeout Sleep')) 'no sleep time while the screen never turns off'
        Send @{ command = 'SetOptions'; options = @{ dockDisplayMinutes = 10; dockSleepMinutes = 30 } }
        [void](Wait-State { $args[0].settings.dockWake.options.dockDisplayMinutes -eq 10 })
        Assert ([bool](Get-Log | Select-String 'timeout Sleep mains := 1800 s')) 'sleep time is set'
        Assert ([bool](Get-Log | Select-String 'KeepAwake { System = False')) 'and no longer kept awake all the time'
    }
    Send @{ command = 'SetGeneral'; general = @{ theme = 'dark'; notifications = $false; autoUpdate = $false } }
    Assert (Wait-State { $args[0].settings.theme -eq 'dark' }) 'appearance is stored'

    if ($ExpectDock) {
        'Dock list'
        $id = $state.settings.dockWake.docks[0].id
        Send @{ command = 'RenameDock'; id = $id; text = 'Büro' }
        Assert (Wait-State { $args[0].settings.dockWake.docks[0].name -eq 'Büro' }) 'rename'
        Send @{ command = 'RejectDock'; id = $id }
        Assert (Wait-State { -not $args[0].docked }) 'rejected dock is released'
        Send @{ command = 'RemoveDock'; id = $id }
        Assert (Wait-State { $args[0].docked }) 'allowed again: detected again'
        Assert (@($state.settings.dockWake.docks).Count -eq 1) 'stored once'
        Assert (-not (Get-Log | Select-String 'RestartExplorer \{')) 'editing the list does not restart Explorer'
    }
    Stop-Agent

    'Existing settings'
    Start-Agent
    Start-Sleep 1
    Start-Process $Exe -Wait   # a second start opens the settings
    Connect-Agent
    Assert (Wait-State { $true }) 'second start opens the settings'
    Assert (-not $state.showSetup) 'setup is not shown'
    Assert ($state.docked -eq [bool]$ExpectDock) 'state is adopted at start'
    Assert (-not (Get-Log | Select-String 'RestartExplorer \{')) 'no Explorer restart at start'
    Send @{ command = 'ShowSetup' }
    Assert (Wait-State { $args[0].showSetup }) 'setup can be shown again'
    Stop-Agent
    $now = Get-Lid
    Assert ($now -eq $lid) 'power settings in Windows are unchanged'
    if ($now -ne $lid) { "before: $lid"; "after:  $now" }
}
finally {
    if ($script:agent -and -not $script:agent.HasExited) { $script:agent.Kill() }
    $env:DOCKWRIGHT_DATA = $null
    if ($script:failed) { '--- log'; Get-Content (Join-Path $data 'dockwright.log') -Tail 60 }
    Remove-Item $data, $bin -Recurse -Force
}
if ($script:failed) { "$script:failed checks failed"; exit 1 } else { 'all checks passed' }
