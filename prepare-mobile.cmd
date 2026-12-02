@echo off
if "%~1"=="inner" goto main
cmd /k ""%~f0" inner"
exit /b

:main
cd /d "%~dp0mobile"
where flutter >nul 2>&1
if errorlevel 1 (
  echo ERROR: Flutter not found. Install Flutter SDK first: https://docs.flutter.dev/get-started/install/windows
  goto :eof
)

if exist nexora_mobile\android goto patch
echo Creating Android/iOS platform folders...
call flutter create --org com.nexora --project-name nexora_mobile --platforms=android,ios nexora_mobile_tmp
if errorlevel 1 goto fail
xcopy /E /I /Y nexora_mobile_tmp\android nexora_mobile\android >nul
xcopy /E /I /Y nexora_mobile_tmp\ios nexora_mobile\ios >nul
copy /Y nexora_mobile_tmp\.metadata nexora_mobile\.metadata >nul
rmdir /s /q nexora_mobile_tmp

:patch
cd nexora_mobile
echo Getting packages...
call flutter pub get
if errorlevel 1 goto fail
echo Patching project (permissions, service, icon)...
call dart run ..\prepare_mobile.dart
echo.
echo Running tests...
call flutter test
echo.
echo DONE. Next:
echo   Connect an Android phone (USB debugging) and run:   flutter run
echo   Or build an APK:                                    flutter build apk --release
goto :eof

:fail
echo FAILED. Copy the messages above and send them to the chat.
