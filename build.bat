@echo off
rem Builds Lag-E.exe (.NET Framework 4.8, part of Windows 10/11, so friends install nothing) and tests\lagtest.exe.
cd /d "%~dp0"
set CSC=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe
set FW=C:\Windows\Microsoft.NET\Framework64\v4.0.30319
set REFS=-r:"%FW%\System.Windows.Forms.dll" -r:"%FW%\System.Drawing.dll" -r:"%FW%\System.dll" -r:"%FW%\System.Core.dll" -r:"%FW%\System.Net.Http.dll"
set RES=-resource:assets\pose-hi.png,pose-hi.png -resource:assets\pose-idle.png,pose-idle.png
if not exist app mkdir app
"%CSC%" -nologo -target:winexe -platform:x64 -unsafe -optimize+ -langversion:7.3 -debug- -pathmap:"%~dp0."=. -out:app\Lag-E.exe -win32icon:assets\lag-e.ico -win32manifest:src\app.manifest %REFS% %RES% src\*.cs
if errorlevel 1 exit /b 1
"%CSC%" -nologo -target:exe -platform:x64 -unsafe -optimize+ -langversion:7.3 -out:tests\lagtest.exe -main:LagE.Tests %REFS% %RES% src\*.cs tests\Tests.cs
if errorlevel 1 exit /b 1
echo Built
