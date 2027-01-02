# Installs the real RTSS as the program does, then limits a real Direct3D 11 program while it runs.
# Windows PowerShell 5.1, administrator rights.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Game)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\Read-Overlay.ps1"
$key = 'HKCU:\Software\QuickFPS'
Remove-Item $key -ErrorAction SilentlyContinue
New-Item $key | Out-Null
Set-ItemProperty $key Language fr
Set-ItemProperty $key AutoUpdate 0
. "$PSScriptRoot\Open-App.ps1" -Exe $Exe

$failures = @()
function Test-Fps($text, $low, $high) {
    Wait 8
    $shown = Read-Overlay
    $good = $shown -and [int]$shown -ge $low -and [int]$shown -le $high
    Write-Host "$(if ($good) { 'ok' } else { 'FAILED' }): $text, $shown FPS on the screen"
    if (-not $good) { $script:failures += $text }
}
function Test-State($wanted) { if ("$($app.Limit.State)" -ne $wanted) { Write-Host "FAILED: state $($app.Limit.State) instead of $wanted"; $script:failures += "state $wanted" } }

$process = Start-Process $Game '100 plain' -PassThru
try {
    Test-Fps 'no limit' 90 110
    $app.OpenWindow()
    Wait 1
    Save-Screen 'limit-before.png'
    $time = [Diagnostics.Stopwatch]::StartNew()
    (Find-Control 'Nombre de FPS').Value = 40
    Press 'Limite de FPS'
    Wait 0.5
    Save-Screen 'limit-installing.png'
    while (-not $app.Limit.Available -and $time.Elapsed.TotalMinutes -lt 5) {
        Wait 1
        if ("$($app.Limit.State)" -eq 'Failed') { throw 'FAILED to install' }
        if ("$($app.Limit.State)" -eq 'Waiting') {
            # The mirror of Guru3D is sometimes down, whatever the program does.
            Write-Host '::warning::RTSS could not be downloaded here: its installation and the limit were not checked.'
            exit 0
        }
    }
    Assert $app.Limit.Available "RTSS installed in $([int]$time.Elapsed.TotalSeconds) s"
    Wait 15
    Assert (Get-Process RTSS -ErrorAction SilentlyContinue) 'RTSS runs'
    Test-Fps '40 in a game that was already open, just after the installation' 38 42
    Test-State 'Held'
    Save-Screen 'limit-held.png'
    (Get-Window).Activate()
    Get-Process RTSS*, dxw* -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "  $($_.Name) '$($_.MainWindowTitle)'" }
    Click 'Limite de FPS* > 60 FPS'
    Test-Fps '60 from the menu' 57 63
    Save-Screen 'limit-60.png'
    Assert ((Find-Control 'Nombre de FPS').Value -eq 60 -and (Find 'Limite de FPS : 60 > 60 FPS').Checked) 'the window and the menu agree'

    $mutex = New-Object Threading.Mutex $false, 'Global\LenovoPowerSwitch.Optimising'
    Test-Fps 'suspended while LenovoPowerSwitch measures' 90 110
    Assert ($app.Limit.Lifted -and $app.Limit.On) 'and the window says so'
    $mutex.Dispose()
    Test-Fps 'back afterwards' 57 63

    Get-Process RTSS* | Stop-Process -Force
    Wait 7
    Test-State 'Closed'
    Press 'Limite de FPS'
    Press 'Limite de FPS'
    Wait 15
    Test-Fps '60 after RTSS was closed, then the switch turned off and on' 57 63
    Click 'Limite de FPS* > Sans limite'
    $time = [Diagnostics.Stopwatch]::StartNew()
    while ((Get-Process RTSS -ErrorAction SilentlyContinue) -and $time.Elapsed.TotalSeconds -lt 10) { Wait 0.1 }
    Assert (-not (Get-Process RTSS* -ErrorAction SilentlyContinue)) "RTSS closed in $([Math]::Round($time.Elapsed.TotalSeconds, 1)) s" # 4.7 s or more: it had to be killed
    Test-Fps 'taken away' 85 2000
    Assert ($type.GetField('_limiter', $private).GetValue($app).Status.On -eq $false -and -not (Get-Process RTSS -ErrorAction SilentlyContinue)) 'and it stays closed'
    Stop-Process $process -Force; $process.WaitForExit()

    Click 'Limite de FPS* > 40 FPS'
    $process = Start-Process $Game '100 plain' -PassThru
    Test-Fps '40 in a game started after RTSS' 38 42
    $app.Dispose()
    $rtss = [Activator]::CreateInstance($type.Assembly.GetType('QuickFPS.RtssFrameLimit'), $true)
    Assert ($rtss.Read() -eq 40) 'the limit stays without QuickFPS'
    $uninstall = Start-Process $Exe '--uninstall --quiet' -PassThru -Wait
    Assert ($uninstall.ExitCode -eq 0 -and $rtss.Read() -eq 0 -and -not (Get-Process RTSS -ErrorAction SilentlyContinue)) 'and goes with it'
}
catch { Save-Screen 'limit-failure.png'; throw }
finally {
    if (-not $process.HasExited) { Stop-Process $process -Force }
    $app.Dispose()
    Get-Process RTSS* -ErrorAction SilentlyContinue | Stop-Process -Force
    Remove-Item $key -ErrorAction SilentlyContinue
}
if ($failures) { throw "FAILED: $($failures -join '; ')" }
exit 0
