@echo off
if "%~1"=="inner" goto main
cmd /k ""%~f0" inner"
exit /b

:main
cd /d "%~dp0"
set LOG=installer-log.txt
echo NEXORA installer build> %LOG%

where dotnet >nul 2>&1
if errorlevel 1 (
  echo ERROR: dotnet not found.
  goto :eof
)

echo Publishing NEXORA (self-contained, win-x64)...
if exist publish rmdir /s /q publish
dotnet publish src\Nexora.Desktop\Nexora.Desktop.csproj -c Release -r win-x64 --self-contained true -o publish -nologo -v q>> %LOG% 2>&1
if errorlevel 1 (
  echo PUBLISH FAILED. See %LOG%
  findstr /C:"error " %LOG%
  goto :eof
)
echo Publish OK: %CD%\publish

set ISCC=C:\Program Files (x86)\Inno Setup 6\ISCC.exe
if not exist "%ISCC%" set ISCC=C:\Program Files\Inno Setup 6\ISCC.exe
if not exist "%ISCC%" (
  echo.
  echo Inno Setup 6 not found. Install it from https://jrsoftware.org/isdl.php
  echo then run this script again. The portable build is already in the "publish" folder.
  goto :eof
)

echo Building installer...
"%ISCC%" installer\nexora.iss>> %LOG% 2>&1
if errorlevel 1 (
  echo INSTALLER FAILED. See %LOG%
  goto :eof
)
echo.
echo DONE: %CD%\dist\NEXORA-Setup-0.1.0.exe
