# Runs the program inside Windows PowerShell 5.1 (same .NET as the exe) to click on the real menu while a game is running.
# Needs administrator rights.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Game)
$ErrorActionPreference = 'Stop'
function Assert($condition, $text) { if (-not $condition) { throw "FAILED: $text" }; Write-Host "ok: $text" }
& "$PSScriptRoot\Read-Overlay.ps1"

$key = 'HKCU:\Software\QuickFPS'
Remove-Item $key -ErrorAction SilentlyContinue
New-Item $key | Out-Null
Set-ItemProperty $key Language en
Set-ItemProperty $key AutoUpdate 0

[Windows.Forms.Application]::EnableVisualStyles()
$private = [Reflection.BindingFlags]'Instance, NonPublic, Public'
$type = [Reflection.Assembly]::LoadFrom($Exe).GetType('QuickFPS.TrayApplication')
$app = [Activator]::CreateInstance($type, $true)
$menu = $type.GetField('_menu', $private).GetValue($app)
function Wait($seconds) { $end = (Get-Date).AddSeconds($seconds); while ((Get-Date) -lt $end) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 } }
function Find($path) {
    $type.GetMethod('FillMenu', $private).Invoke($app, $null) | Out-Null
    $items = $menu.Items
    foreach ($name in $path -split ' > ') {
        $item = $items | Where-Object { $_.Text -like $name } | Select-Object -First 1
        if (-not $item) { throw "no '$name' in: $(($items | ForEach-Object Text) -join ' | ')" }
        $items = $item.DropDownItems
    }
    $item
}
function Click($path) { (Find $path).PerformClick() }

try {
    Click 'Size > Large'
    Wait 0.3
    Assert ((Read-Overlay) -eq '144') 'preview on the desktop'
    Wait 4
    Assert (-not (Read-Overlay)) 'the preview goes away'

    Assert (-not (Find 'CPU colour').Enabled) 'temperatures are off by default'
    Click 'Show CPU and GPU temperatures'
    Click 'CPU colour > Red'
    Click 'GPU colour > Yellow'
    Wait 0.5
    Assert ((Read-Overlay) -match '^144 \d+.? \d+.?$') "preview with temperatures ($(Read-Overlay))"
    Save-Screen 'temperatures.png'
    $saved = Get-ItemProperty $key
    Assert ($saved.ShowTemperatures -eq 1 -and $saved.CpuColor -ne $saved.GpuColor) 'temperature settings are saved'
    Wait 4

    $process = Start-Process $Game '60 window' -PassThru
    Wait 5
    Assert (-not (Read-Overlay)) 'unknown program in a window'
    Click 'Show in TestGame.exe'
    Wait 2
    $shown = Read-Overlay
    Assert ($shown -and [Math]::Abs([int]($shown -split ' ')[0] - 60) -le 6) "shown on request ($shown)"
    Save-Screen 'window.png'
    Assert (Find 'Show in TestGame.exe').Checked 'the choice is ticked'

    Click 'Pause'
    Wait 1
    Assert (-not (Read-Overlay)) 'paused'
    logman query QuickFPS -ets | Out-Null
    Assert ($LASTEXITCODE -ne 0) 'Windows is no longer asked for anything'
    Click 'Resume'
    Wait 4
    Assert (Read-Overlay) 'resumed'

    Click 'Position > Bottom right'
    Click 'FPS colour > Green'
    Click 'Size > Very large'
    Wait 1
    Save-Screen 'green.png'
    $saved = Get-ItemProperty $key
    Assert ($saved.Position -eq 'BottomRight' -and $saved.Size -eq 32 -and $saved.Shown -contains 'TestGame.exe') 'settings are saved'
    Stop-Process $process
    Wait 1

    foreach ($language in 'Fran*', 'English') {
        Click "Language / Langue > $language"
        $menu.Show(300, 60)
        Wait 1
        foreach ($i in 4, 5, 6, 9, 10) { $menu.Items[$i].ShowDropDown(); Wait 0.7; Save-Screen "menu-$($language.Substring(0, 2))-$i.png" }
        $menu.Close()
        Wait 0.5
    }
}
catch { Save-Screen 'failure.png'; throw }
finally {
    $app.Dispose()
    Get-Process TestGame -ErrorAction SilentlyContinue | Stop-Process
    Remove-Item $key -ErrorAction SilentlyContinue
}
exit 0
