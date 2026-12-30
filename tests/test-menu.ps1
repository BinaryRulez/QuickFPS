# Runs the program inside Windows PowerShell 5.1 (same .NET as the exe) to click on the real menu while a game is running.
# Needs administrator rights.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Game)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\Read-Overlay.ps1"

$key = 'HKCU:\Software\QuickFPS'
Remove-Item $key -ErrorAction SilentlyContinue
New-Item $key | Out-Null
Set-ItemProperty $key Language en
Set-ItemProperty $key AutoUpdate 0

. "$PSScriptRoot\Open-App.ps1" -Exe $Exe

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

    # The window of the left click: the same settings
    $left = New-Object Windows.Forms.MouseEventArgs 'Left', 1, 0, 0, 0
    $tray = $type.GetField('_tray', $private).GetValue($app)
    [Windows.Forms.NotifyIcon].GetMethod('OnMouseUp', $private).Invoke($tray, [object[]]@($left.PSObject.BaseObject)) | Out-Null
    Wait 1
    Assert (Get-Window).Visible 'a left click opens the window'
    Assert ((Find-Control 'Very large').IsChosen -and (Find-Control 'FPS colour : Green').IsChosen) 'it shows what was chosen in the menu'
    Save-Screen 'window-en.png'
    function Get-Argb($r, $g, $b) { [uint32](0xFF000000L + $r * 65536 + $g * 256 + $b) } # as PowerShell reads the registry
    $process = Start-Process $Game '60 window' -PassThru
    Wait 4
    (Get-Window).Activate()
    Press 'Show in TestGame.exe'
    Press 'Medium'
    Press 'FPS colour : Yellow'
    Press 'CPU and GPU temperatures'
    Press 'CPU colour : Blue'
    Press 'GPU colour : White'
    $screen = Find-Control 'Position'
    $click = New-Object Windows.Forms.MouseEventArgs 'Left', 1, ([int]($screen.Width / 2)), 5, 0
    [Windows.Forms.Control].GetMethod('OnMouseDown', $private).Invoke($screen, [object[]]@($click.PSObject.BaseObject)) | Out-Null
    Press 'Check for updates every day'
    $saved = Get-ItemProperty $key
    Assert ($saved.Size -eq 16 -and $saved.Position -eq 'TopCenter' -and $saved.AutoUpdate -eq 1 -and $saved.ShowTemperatures -eq 0 -and $saved.Hidden -contains 'TestGame.exe') 'settings of the window are saved'
    Assert ($saved.Color -eq (Get-Argb 255 222 60) -and $saved.CpuColor -eq (Get-Argb 255 80 70)) 'colours too, not those of hidden temperatures'
    Press 'Check for updates every day'
    Press 'CPU and GPU temperatures'
    Press 'CPU colour : Blue'
    Press 'Show in TestGame.exe'
    $saved = Get-ItemProperty $key
    Assert ($saved.ShowTemperatures -eq 1 -and $saved.CpuColor -eq (Get-Argb 90 190 255)) 'temperatures and their colour'
    Assert ((Find 'Position > Top centre').Checked -and (Find 'Size > Medium').Checked -and (Find 'Show in TestGame.exe').Checked) 'and shown in the menu'
    Click 'Size > Small'
    Assert (Find-Control 'Small').IsChosen 'the window follows the menu'
    Press 'Pause'
    Wait 1
    Assert ((Find-Control 'Resume') -and -not (Read-Overlay)) 'paused from the window'
    Press 'Resume'
    Wait 4
    Assert (Read-Overlay) 'resumed from the window'
    [Windows.Forms.Clipboard]::Clear()
    Press 'Copy a diagnosis'
    Assert ([Windows.Forms.Clipboard]::GetText() -match 'TestGame.exe') 'diagnosis copied from the window'
    $place = (Get-Window).Location
    Press 'Fran*'
    Wait 1
    Assert ((Find-Control 'Mettre en pause') -and (Get-Window).Location -eq $place) 'French at once, at the same place'
    Save-Screen 'window-fr.png'
    (Get-Window).Close()
    Wait 0.5
    Assert ($null -eq (Get-Window)) 'closed'
    Stop-Process $process

    foreach ($language in 'Fran*', 'English') {
        Click "Language / Langue > $language"
        $menu.Show(300, 60)
        Wait 1
        foreach ($name in 'Limit*', 'FPS limit*', 'Taille', 'Size', 'Emplacement', 'Position', 'Couleur CPU', 'CPU colour') {
            $item = $menu.Items | Where-Object Text -like $name | Select-Object -First 1
            if ($item) { $item.ShowDropDown(); Wait 0.7; Save-Screen "menu-$($item.Text -replace '\W').png" }
        }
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
