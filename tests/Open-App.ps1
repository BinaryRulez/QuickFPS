# The program inside Windows PowerShell 5.1 (same .NET as the exe), and how to use its real menu and window.
param([Parameter(Mandatory)][string]$Exe)
$private = [Reflection.BindingFlags]'Instance, NonPublic, Public'
$type = [Reflection.Assembly]::LoadFrom($Exe).GetType('QuickFPS.TrayApplication')
[Windows.Forms.Application]::EnableVisualStyles()
$app = [Activator]::CreateInstance($type, $true)
$menu = $type.GetField('_menu', $private).GetValue($app)
function Assert($condition, $text) { if (-not $condition) { throw "FAILED: $text" }; Write-Host "ok: $text" }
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

function Get-Window { $type.GetField('_window', $private).GetValue($app) }
function Get-Controls($parent) { foreach ($control in $parent.Controls) { $control; Get-Controls $control } }
function Find-Control($name) {
    $found = Get-Controls (Get-Window) | Where-Object { ($_.AccessibleName -like $name -or $_.Text -like $name) -and $_ -isnot [Windows.Forms.Label] } | Select-Object -First 1
    if (-not $found) { throw "no '$name' in the window" }
    $found
}
function Press($name) { $control = Find-Control $name; if ($control -is [Windows.Forms.CheckBox]) { $control.Checked = -not $control.Checked } else { $control.PerformClick() } }
