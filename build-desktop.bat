@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "dist" mkdir dist
"%CSC%" /nologo /target:winexe /optimize+ /out:dist\TeamToPhone.exe ^
  /resource:desktop\TeamToPhone\web\index.html,index.html ^
  /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
  desktop\TeamToPhone\Program.cs desktop\TeamToPhone\TeamsStore.cs desktop\TeamToPhone\HttpServer.cs desktop\TeamToPhone\LevelDb.cs desktop\TeamToPhone\V8Deser.cs
if errorlevel 1 (
  echo DERLEME HATASI
  exit /b 1
)
echo OK: dist\TeamToPhone.exe
