@echo off
rem Makes the ZIP file for publishing: program, manual, source. Without wit, games and notes.
call "%~dp0build.cmd"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$r=Split-Path -Parent '%~dp0'.TrimEnd('\'); $n='Riivolution-WBFS-Builder-1.0.0'; $t=Join-Path $env:TEMP ([Guid]::NewGuid()); $o=Join-Path $t $n; [void](mkdir $o\src); copy $r\Riivolution-WBFS-Builder.exe,($r+'\LIESMICH - README.txt'),($r+'\LICENSE') $o; copy $r\src\*.cs,$r\src\*.s,$r\src\*.manifest,$r\src\build.cmd $o\src; if(Test-Path $r\$n.zip){del $r\$n.zip}; Add-Type -A System.IO.Compression.FileSystem; [IO.Compression.ZipFile]::CreateFromDirectory($o,($r+'\'+$n+'.zip'),'Optimal',$true); del $t -Recurse"
