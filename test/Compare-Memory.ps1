# Compares what is in memory after the start: Dolphin's own Riivolution (-Ref mod.json) against a built image (-Img). Both start at the same time.
param([string]$Dolphin, [string]$Ref, [string]$Img, [string]$Work, [int]$Sec = 25, [string]$At = '')
$ErrorActionPreference = 'Stop'; Add-Type -Path "$PSScriptRoot\Ram.cs"; $ps = @()
foreach ($x in @(@('r', $Ref), @('i', $Img))) {
  $u = "$Work\user_$($x[0])_" + [IO.Path]::GetFileNameWithoutExtension($Img); [void](New-Item -ItemType Directory -Force "$u\Config")
  [IO.File]::WriteAllText("$u\Config\Dolphin.ini", "[Core]`nGFXBackend = Null`nEmulationSpeed = 1.0`nSIDevice0 = 0`n[Interface]`nConfirmStop = False`nUsePanicHandlers = False`n[DSP]`nBackend = No Audio Output`n[Analytics]`nPermissionAsked = True`nEnabled = False`n[AutoUpdate]`nUpdateTrack =`n")
  $ps += Start-Process $Dolphin -ArgumentList '-u', "`"$u`"", '-b', '-e', "`"$($x[1])`"" -PassThru -WindowStyle Minimized
}
try {
  Start-Sleep $Sec; $a = [Ram]::Read($ps[0].Id); $b = [Ram]::Read($ps[1].Id); if (-not $a[0] -or -not $b[0]) { throw "no memory: $($null -ne $a[0]) $($null -ne $b[0])" }
  # everything that is program or constant data in this game, plus the free area below it
  foreach ($z in @(@(0x80001800, 0x80003000), @(0x80004000, 0x800064E0), @(0x800064E0, 0x80007400), @(0x80007400, 0x804DAC60), @(0x804DAC60, 0x804F3A20), @(0x806E7000, 0x806E8400))) {
    $n = 0; $first = @(); for ($i = $z[0] - 0x80000000; $i -lt $z[1] - 0x80000000; $i += 4) { if ([BitConverter]::ToUInt32($a[0], $i) -ne [BitConverter]::ToUInt32($b[0], $i)) { $n++; if ($first.Count -lt 6) { $first += ('{0:X8} {1} {2}' -f ($i + 0x80000000), [BitConverter]::ToString($a[0], $i, 4), [BitConverter]::ToString($b[0], $i, 4)) } } }
    '{0:X8}-{1:X8}: {2} words differ  {3}' -f $z[0], $z[1], $n, ($first -join ' | ')
  }
  foreach ($t in $At.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)) { $v = [Convert]::ToInt64($t, 16); $m = 0; $o = $v - 2147483648L; if ($v -ge 2415919104L) { $m = 1; $o = $v - 2415919104L }; '{0}: Dolphin {1}  image {2}' -f $t, [BitConverter]::ToString($a[$m], $o, 12), [BitConverter]::ToString($b[$m], $o, 12) }
} finally { $ps | ForEach-Object { if (-not $_.HasExited) { Stop-Process -Id $_.Id -Force } } }
