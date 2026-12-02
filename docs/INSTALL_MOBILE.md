# Установка мобильного приложения NEXORA

Мобильное приложение — Flutter (Dart), один код для Android и iOS.

## Android (собирается на Windows)

1. Установите **Flutter SDK**: https://docs.flutter.dev/get-started/install/windows
   и **Android Studio** (нужны Android SDK и Command-line Tools).
   Затем `flutter doctor` и `flutter doctor --android-licenses` — исправьте всё, что отмечено красным.
2. Запустите **`prepare-mobile.cmd`** из корня NEXORA. Скрипт сам:
   - создаст папки `android` и `ios`,
   - добавит разрешения (Bluetooth, камера, микрофон, уведомления, фоновая служба),
   - выставит `minSdk = 23`, имя «NEXORA» и вашу иконку,
   - скачает пакеты и запустит тесты `flutter test`.
3. Подключите телефон по USB (включите «Режим разработчика» → «Отладка по USB») и выполните в `mobile\nexora_mobile`:
   `flutter run` — запуск, либо `flutter build apk --release` — готовый APK:
   `build\app\outputs\flutter-apk\app-release.apk` (скопируйте на телефон и установите).

Ручной вариант (если скрипт не подошёл): `flutter create --org com.nexora --project-name nexora_mobile --platforms=android,ios nexora_mobile_tmp`,
скопировать оттуда `android`, `ios`, `.metadata` в `mobile\nexora_mobile`, затем в `mobile\nexora_mobile` выполнить
`flutter pub get` и `dart run ..\prepare_mobile.dart`.

## iOS

Собрать iPhone-версию можно **только на macOS с Xcode**. Если Mac нет:
- в репозитории есть `.github/workflows/build.yml` — GitHub собирает неподписанную iOS-сборку на своём macOS-сервере
  (залейте проект в GitHub и запустите workflow `build`);
- чтобы поставить приложение на iPhone, нужна подпись: аккаунт Apple Developer (99 $/год) и TestFlight/App Store.
  Обходить ограничения Apple мы не пытаемся.

Ограничение платформы: iPhone подключается к ПК по Wi-Fi и Bluetooth LE (Classic Bluetooth для приложений на iOS закрыт Apple).

## Подключение

1. Запустите NEXORA на ПК: раздел «Устройства» показывает адреса, статус и **QR-код**.
2. На телефоне: «Найти по Wi-Fi» (оба в одной сети), «Найти по Bluetooth» или «Сканировать QR».
3. При первом подключении сверьте 6-значный код на экранах ПК и телефона.
4. Если Windows спросит про брандмауэр — разрешите доступ в частных сетях.

## Фоновая работа (Android)

Пока есть соединение с ПК, приложение показывает постоянное уведомление «Подключено: …» — это фоновая служба,
благодаря ей уведомления с ПК приходят и при свёрнутом приложении. На некоторых телефонах (Xiaomi, Huawei, Samsung)
нужно отключить для NEXORA экономию батареи, иначе система может остановить службу.
