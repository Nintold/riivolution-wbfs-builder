# picture of a window of the program, without bringing it to the front: Shot.ps1 <process id> <png>
param([int]$Id, [string]$Png)
Add-Type -AssemblyName System.Drawing
Add-Type 'using System;using System.Runtime.InteropServices;public static class Win{[DllImport("user32.dll")]public static extern bool PrintWindow(IntPtr h,IntPtr d,uint f);[DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,int[] r);[DllImport("user32.dll")]public static extern bool SetProcessDPIAware();}'
[void][Win]::SetProcessDPIAware(); $h = (Get-Process -Id $Id).MainWindowHandle; $q = New-Object int[] 4; [void][Win]::GetWindowRect($h, $q)
$b = New-Object Drawing.Bitmap ($q[2] - $q[0]), ($q[3] - $q[1]); $g = [Drawing.Graphics]::FromImage($b); $d = $g.GetHdc(); [void][Win]::PrintWindow($h, $d, 2); $g.ReleaseHdc($d); $b.Save($Png); "$($b.Width) x $($b.Height)"
