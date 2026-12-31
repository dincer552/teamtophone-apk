@echo off
setlocal
cd /d "%~dp0"
where gradle >nul 2>nul
if errorlevel 1 (
  echo Gradle bulunamadi. Gradle 9.6.0'i PATH'e ekleyin.
  exit /b 1
)
gradle --no-daemon testDebugUnitTest assembleDebug
if errorlevel 1 exit /b 1
echo OK: app\build\outputs\apk\debug\app-debug.apk
