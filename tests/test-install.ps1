# Tests the real exe on Windows: install, count the images of a small game, second launch, reinstall, uninstall.
# Needs administrator rights.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Game)
$ErrorActionPreference = 'Stop'
$installed = Join-Path $env:ProgramFiles 'QuickFPS\QuickFPS.exe'

function Invoke-App($path, $arguments) {
    $info = [Diagnostics.ProcessStartInfo]::new($path, $arguments)
    $info.UseShellExecute = $false
    $info.RedirectStandardError = $true
    $p = [Diagnostics.Process]::Start($info)
    if (-not $p.WaitForExit(60000)) { throw "'$arguments' did not finish" }
    if ($p.ExitCode -ne 0) { throw "'$arguments' failed with exit code $($p.ExitCode): $($p.StandardError.ReadToEnd())" }
}
function Assert($condition, $text) { if (-not $condition) { throw "FAILED: $text" }; Write-Host "ok: $text" }

# LenovoPowerSwitch 1.12 had the limit of FPS before
$old = Join-Path $env:ProgramFiles 'LenovoPowerSwitch'
New-Item -ItemType Directory $old -Force | Out-Null
"on=0`r`nfps=72`r`nown=0`r`nlifted=0`r`ninstall=0`r`nrtss=1`r`n" | Set-Content "$old\fps-limit.txt" -NoNewline

foreach ($pass in 1..2) { # the second pass replaces a running copy
    Invoke-App $Exe '--install --quiet'
    Start-Sleep 2
    Assert (@(Get-Process QuickFPS).Count -eq 1) "running exactly once (pass $pass)"
    Assert ((Get-Process QuickFPS).Path -eq $installed) 'the installed copy is the one running'
}

$limit = Get-Content (Join-Path (Split-Path $installed) 'fps-limit.txt')
Assert ($limit -contains 'fps=72' -and $limit -contains 'on=0') 'the number of LenovoPowerSwitch is taken over'
Remove-Item $old -Recurse

$task = Get-ScheduledTask QuickFPS
Assert ($task.Principal.RunLevel -eq 'Highest') 'task with administrator rights'
Assert ($task.Triggers[0].CimClass.CimClassName -eq 'MSFT_TaskLogonTrigger') 'starts at logon'
Assert (-not $task.Settings.DisallowStartIfOnBatteries -and -not $task.Settings.StopIfGoingOnBatteries) 'also runs on battery'
Assert (Test-Path "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\QuickFPS.lnk") 'Start menu shortcut'
Assert ((logman query QuickFPS -ets | Out-String) -match 'QuickFPS') 'listening to Windows'

& "$PSScriptRoot/Read-Overlay.ps1"
Assert (-not (Read-Overlay)) 'nothing shown without a game'
foreach ($rate in 30, 100) {
    $process = Start-Process $Game $rate -PassThru
    Start-Sleep 6
    $shown = Read-Overlay
    Write-Host "game at $rate, overlay: '$shown'"
    Save-Screen "game-$rate.png"
    Stop-Process $process
    Assert ($shown -and [Math]::Abs([int]$shown - $rate) -le $rate * 0.1) "a full screen game at $rate images per second"
    Start-Sleep 2
    Assert (-not (Read-Overlay)) 'hidden once the game is closed'
}
$process = Start-Process $Game '60 window' -PassThru
Start-Sleep 5
Assert (-not (Read-Overlay)) 'not shown on an unknown program in a window'
Stop-Process $process

Invoke-App $installed ''
Start-Sleep 1
$window = (Get-Process QuickFPS).MainWindowTitle
Assert ($window -eq 'QuickFPS') 'the shortcut opens the window'
Save-Screen 'shortcut.png'
Assert (@(Get-Process QuickFPS).Count -eq 1) 'a second launch does not start a second copy'
Stop-Process -Name QuickFPS
Start-Sleep 2
Invoke-App $installed ''
Start-Sleep 2
Assert (Get-Process QuickFPS) 'the shortcut starts it again, even after a crash'
Assert ((logman query QuickFPS -ets | Out-String) -match 'QuickFPS') 'listening again after a crash'

Invoke-App $installed '--uninstall --quiet'
Assert (-not (Get-Process QuickFPS -ErrorAction SilentlyContinue)) 'stopped'
Assert (-not (Test-Path (Split-Path $installed))) 'folder removed'
Assert (-not (Get-ScheduledTask QuickFPS -ErrorAction SilentlyContinue)) 'task removed'
logman query QuickFPS -ets | Out-Null
Assert ($LASTEXITCODE -ne 0) 'no longer listening'
exit 0
