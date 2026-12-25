@echo off
rem Builds the program from its source with the compiler that is part of Windows.
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:anycpu /win32manifest:app.manifest /r:Microsoft.CSharp.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /out:"..\Riivolution-WBFS-Builder.exe" Riivolution.cs Dol.cs Builder.cs Program.cs
