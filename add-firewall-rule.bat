@echo off
setlocal
rem TeamToPhone icin Windows Guvenlik Duvari giris kurali ekler (yonetici gerekir).
rem Bu dosyaya sag tik -> "Yonetici olarak calistir".
net session >nul 2>&1
if errorlevel 1 (
  echo Bu dosyayi "Yonetici olarak calistir" ile acin.
  pause
  exit /b 1
)
set "EXE=%~dp0dist\TeamToPhone.exe"
if not exist "%EXE%" set "EXE=%~dp0TeamToPhone.exe"
if not exist "%EXE%" (
  echo TeamToPhone.exe bulunamadi. Bu dosyayi TeamToPhone.exe ile ayni klasore koyun.
  pause
  exit /b 1
)
netsh advfirewall firewall delete rule name="TeamToPhone" >nul 2>&1
netsh advfirewall firewall add rule name="TeamToPhone" dir=in action=allow program="%EXE%" enable=yes profile=any
if errorlevel 1 (
  echo Kural eklenemedi.
  pause
  exit /b 1
)
echo OK: Windows Guvenlik Duvari kurali eklendi ^(%EXE%, gelen baglantilar^).
pause
