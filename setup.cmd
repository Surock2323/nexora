@echo off
if "%~1"=="inner" goto main
cmd /k ""%~f0" inner"
exit /b

:main
cd /d "%~dp0"
set LOG=build-log.txt
echo NEXORA build log> %LOG%

where dotnet >nul 2>&1
if errorlevel 1 (
  echo ERROR: dotnet not found. Install .NET 8 SDK: https://dotnet.microsoft.com/download
  echo ERROR: dotnet not found>> %LOG%
  goto :eof
)
dotnet --version>> %LOG% 2>&1

echo Creating solution...
dotnet new sln -n Nexora --force>> %LOG% 2>&1
for %%P in (Nexora.Core Nexora.Security Nexora.Data Nexora.Transport Nexora.AI Nexora.Windows Nexora.Desktop Nexora.Tests) do (
  dotnet sln add src\%%P\%%P.csproj>> %LOG% 2>&1
)

REM Each project is built separately to see ALL errors at once.
for %%P in (Nexora.Core Nexora.Security Nexora.Data Nexora.Transport Nexora.AI Nexora.Windows Nexora.Desktop Nexora.Tests) do (
  echo Building %%P ...
  echo.>> %LOG%
  echo ===== BUILD %%P =====>> %LOG%
  dotnet build src\%%P\%%P.csproj -nologo -v q>> %LOG% 2>&1
)

echo Running tests...
echo.>> %LOG%
echo ===== TEST =====>> %LOG%
dotnet test src\Nexora.Tests\Nexora.Tests.csproj -nologo -v q>> %LOG% 2>&1

echo.
echo ======== SUMMARY: errors and test results ========
findstr /C:"error " /C:"Passed!" /C:"Failed!" /C:"=====" %LOG%
echo.
echo Full log: %CD%\%LOG%
echo Send build-log.txt to the chat.
echo Run the app:  dotnet run --project src\Nexora.Desktop
