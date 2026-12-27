param($Exe,$Game)
$b=[Reflection.BindingFlags]'Instance, NonPublic, Public'
$asm=[Reflection.Assembly]::LoadFrom($Exe)
$ct=$asm.GetType('QuickFPS.FrameCounter'); $c=[Activator]::CreateInstance($ct,$true)
$st=$asm.GetType('QuickFPS.EtwSession')
$s=$st.GetConstructors($b)[0].Invoke(@($c))
Get-CimInstance Win32_VideoController | % { "$($_.Name) $($_.DriverVersion)" }
foreach($a in '60','60 opengl','60 window opengl'){
 $p=Start-Process $Game $a -PassThru
 Start-Sleep 3
 logman start diag -p Microsoft-Windows-DxgKrnl 0x8000001 0 -ets -o "$pwd\d.etl" -ow | Out-Null
 Start-Sleep 3
 logman stop diag -ets | Out-Null
 $st.GetMethod('Flush').Invoke($s,$null); Start-Sleep -Milliseconds 300
 "=== $a pid $($p.Id) exited=$($p.HasExited)"
 if($p.HasExited){ Get-WinEvent -LogName Application -MaxEvents 20 | ? ProviderName -eq '.NET Runtime' | select -first 1 | % Message }
 $en=$ct.GetField('_frames',$b).GetValue($c).GetEnumerator(); while($en.MoveNext()){ $e=$en.Current; $k=$e.Key; $kk=$k.GetType(); "  quickfps pid=$($kk.GetField('Process',$b).GetValue($k)) kernel=$($kk.GetProperty('Kernel',$b).GetValue($k)) n=$($e.Value.Count)" }
 $ev=Get-WinEvent -Path "$pwd\d.etl" -Oldest -ErrorAction SilentlyContinue
 $ev | ? { $_.ProcessId -eq $p.Id } | Group-Object Id | Sort-Object Count -desc | select -first 25 | % { "  kernel id=$($_.Name) n=$($_.Count) $($_.Group[0].TaskDisplayName)" }
 $ev | ? { $_.Id -eq 184 } | Group-Object ProcessId | % { "  184 pid=$($_.Name) $((Get-Process -Id $_.Name).Name) n=$($_.Count)" }
 $p | Stop-Process; Start-Sleep 1
}
$s.Dispose()
