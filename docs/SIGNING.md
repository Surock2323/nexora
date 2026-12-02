# Подпись установщика (чтобы Windows не показывала предупреждение SmartScreen)

Без подписи Windows покажет «Неопознанный издатель». Это нормально для первых версий, но для распространения нужна подпись.

1. Получите сертификат подписи кода (OV/EV) у удостоверяющего центра или используйте Azure Trusted Signing.
2. Установите Windows SDK (в нём есть `signtool.exe`).
3. Подпишите исполняемый файл и установщик:
   ```
   signtool sign /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /f cert.pfx /p ПАРОЛЬ publish\Nexora.exe
   signtool sign /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /f cert.pfx /p ПАРОЛЬ dist\NEXORA-Setup-0.1.0.exe
   ```
   (сначала подписывайте `publish\Nexora.exe`, затем собирайте установщик, затем подписывайте сам установщик).
4. Не храните `cert.pfx` и пароль в репозитории.

Для Android: `flutter build apk --release` подписывается вашим keystore (https://docs.flutter.dev/deployment/android#signing-the-app).
Для iOS: подпись и публикация — через Xcode / TestFlight с аккаунтом Apple Developer.
