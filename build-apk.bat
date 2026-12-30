@echo off
setlocal EnableExtensions EnableDelayedExpansion
cd /d "%~dp0"

set "BT=%~dp0..\tools\bt\android-14"
set "PLAT=%~dp0..\tools\plat\android-35"
set "OUT=%~dp0build\android"
set "PY=%LOCALAPPDATA%\Programs\Python\Python315\python.exe"
if not exist "%PY%" set "PY=python"
if not exist "%PLAT%\android.jar" (
  echo Android SDK araclari bulunamadi: %PLAT%\android.jar
  exit /b 1
)

if exist "%OUT%" rmdir /s /q "%OUT%"
mkdir "%OUT%\classes"
mkdir dist 2>nul

echo [1/6] aapt2 link
"%BT%\aapt2.exe" link -o "%OUT%\base.apk" --manifest "android\AndroidManifest.xml" -I "%PLAT%\android.jar" --auto-add-overlay
if errorlevel 1 exit /b 1

echo [2/6] javac
javac -encoding UTF-8 -source 8 -target 8 -Xlint:-options -bootclasspath "%PLAT%\android.jar" -d "%OUT%\classes" android\src\com\dincer\teamtophone\MainActivity.java
if errorlevel 1 exit /b 1

echo [3/6] d8
set "CLASS_FILES="
for /r "%OUT%\classes" %%F in (*.class) do set "CLASS_FILES=!CLASS_FILES! "%%F""
if not defined CLASS_FILES (
  echo No compiled Java class files were found.
  exit /b 1
)
call "%BT%\d8.bat" --release --min-api 21 --lib "%PLAT%\android.jar" --output "%OUT%" !CLASS_FILES!
if errorlevel 1 exit /b 1

echo [4/6] pack
"%PY%" android\pack_apk.py "%OUT%\base.apk" "%OUT%\classes.dex" "%OUT%\unsigned.apk"
if errorlevel 1 exit /b 1

echo [5/6] zipalign
"%BT%\zipalign.exe" -f -p 4 "%OUT%\unsigned.apk" "%OUT%\aligned.apk"
if errorlevel 1 exit /b 1

echo [6/6] apksigner
call "%BT%\apksigner.bat" sign --ks "android\keystore\teamtophone.jks" --ks-pass pass:teamtophone --key-pass pass:teamtophone --ks-key-alias teamtophone --out "dist\TeamToPhone.apk" "%OUT%\aligned.apk"
if errorlevel 1 exit /b 1

echo OK: dist\TeamToPhone.apk
