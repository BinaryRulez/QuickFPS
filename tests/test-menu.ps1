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

    # An OpenGL game that covers the screen, in a Steam folder
    Add-Type 'using System; using System.Runtime.InteropServices; public static class Win { [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, R_, B; } [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out R r); public static int Height(IntPtr w) { R r; GetWindowRect(w, out r); return r.B - r.T; } }'
    $steam = "$env:TEMP\steamapps\common\OldGame"
    New-Item -ItemType Directory -Force $steam | Out-Null
    Copy-Item $Game "$steam\OldGame.exe"
    $screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds.Height
    $process = Start-Process "$steam\OldGame.exe" '60 opengl' -PassThru
    Wait 3
    $process.Refresh()
    $window = $process.MainWindowHandle
    Assert ([Win]::Height($window) -eq $screen) 'the OpenGL game covers the screen'
    Wait 15
    Assert ([Win]::Height($window) -eq $screen + 2) 'enlarged by itself'
    $type.GetMethod('FillMenu', $private).Invoke($app, $null) | Out-Null
    $menu.Show(300, 60); Wait 0.5; Save-Screen 'force.png'; $menu.Close()
    Click 'Stay in front of full screen OldGame.exe'
    Wait 1.5
    Assert ([Win]::Height($window) -eq $screen) 'restored on request'
    Click 'Stay in front of full screen OldGame.exe'
    Wait 3
    Assert ([Win]::Height($window) -eq $screen + 2) 'enlarged again on request'
    Click 'Copy a diagnosis'
    $text = [Windows.Forms.Clipboard]::GetText()
    Write-Host $text
    Assert ($text -match 'OldGame.exe') 'diagnosis copied'
    Stop-Process $process

    # A DirectX game is never touched
    Copy-Item $Game "$steam\NewGame.exe"
    $process = Start-Process "$steam\NewGame.exe" '60' -PassThru
    Wait 18
    $process.Refresh()
    $type.GetMethod('FillMenu', $private).Invoke($app, $null) | Out-Null
    Assert (($menu.Items | ForEach-Object Text) -contains 'Show in NewGame.exe' -and -not ($menu.Items | Where-Object Text -like 'Stay in front*')) 'not offered for a DirectX game'
    Assert ([Win]::Height($process.MainWindowHandle) -eq $screen) 'DirectX game untouched'
    Assert (Read-Overlay) 'and the number is shown on it'
    Stop-Process $process
    Wait 1

    # Two games that stay on the screen while the user is in another window
    $first = Start-Process "$steam\NewGame.exe" '60' -PassThru
    Wait 3
    $second = Start-Process "$steam\OldGame.exe" '30 window' -PassThru
    Wait 3
    $shown = @([OverlayReader]::Order() | Where-Object { $_ -like 'QuickFPS overlay ?*' })
    Assert ($shown.Count -eq 2) "one number for each game ($($shown -join ', '))"
    $form = New-Object Windows.Forms.Form -Property @{ Text = 'In front'; StartPosition = 'Manual'; Left = 60; Top = 60; Width = 300; Height = 250 }
    $form.Show(); $form.Activate(); [OverlayReader]::SetForegroundWindow($form.Handle) | Out-Null
    Wait 2
    $order = [OverlayReader]::Order() | Where-Object { $_ -like 'QuickFPS overlay ?*' -or $_ -in 'In front', 'NewGame', 'OldGame' }
    Write-Host "front to back: $($order -join ' | ')"
    Save-Screen 'behind.png'
    $kinds = ($order | ForEach-Object { if ($_ -like 'QuickFPS*') { 'number' } else { $_ } }) -join ' '
    Assert ($kinds -eq 'In front number OldGame number NewGame') 'each number is just above its game, under the window in front'
    $first.Refresh()
    [OverlayReader]::ShowWindow($first.MainWindowHandle, 6) | Out-Null
    Wait 1.5
    Assert (@([OverlayReader]::Order() | Where-Object { $_ -like 'QuickFPS overlay ?*' }).Count -eq 1) 'no number for a minimised game'
    $form.Dispose()
    Stop-Process $first, $second
    Wait 1.5
    Assert (-not (Read-Overlay)) 'gone with the games'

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
    Get-Process TestGame, OldGame, NewGame -ErrorAction SilentlyContinue | Stop-Process
    Remove-Item $key -ErrorAction SilentlyContinue
}
exit 0
