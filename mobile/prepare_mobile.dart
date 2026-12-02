// Дописывает в сгенерированный Flutter-проект всё, что нужно NEXORA:
// разрешения Android, фоновую службу, minSdk, иконку, ключи iOS Info.plist.
// Безопасно запускать повторно. Запуск: из папки nexora_mobile:  dart run ../prepare_mobile.dart
import 'dart:io';

const marker = 'NEXORA-PATCHED';

const androidPermissions = '''
    <!-- NEXORA-PATCHED -->
    <uses-permission android:name="android.permission.INTERNET"/>
    <uses-permission android:name="android.permission.ACCESS_NETWORK_STATE"/>
    <uses-permission android:name="android.permission.CHANGE_WIFI_MULTICAST_STATE"/>
    <uses-permission android:name="android.permission.BLUETOOTH" android:maxSdkVersion="30"/>
    <uses-permission android:name="android.permission.BLUETOOTH_ADMIN" android:maxSdkVersion="30"/>
    <uses-permission android:name="android.permission.BLUETOOTH_SCAN" android:usesPermissionFlags="neverForLocation"/>
    <uses-permission android:name="android.permission.BLUETOOTH_CONNECT"/>
    <uses-permission android:name="android.permission.ACCESS_FINE_LOCATION" android:maxSdkVersion="30"/>
    <uses-permission android:name="android.permission.POST_NOTIFICATIONS"/>
    <uses-permission android:name="android.permission.RECORD_AUDIO"/>
    <uses-permission android:name="android.permission.CAMERA"/>
    <uses-permission android:name="android.permission.VIBRATE"/>
    <uses-permission android:name="android.permission.WAKE_LOCK"/>
    <uses-permission android:name="android.permission.FOREGROUND_SERVICE"/>
    <uses-permission android:name="android.permission.FOREGROUND_SERVICE_CONNECTED_DEVICE"/>
    <uses-feature android:name="android.hardware.bluetooth_le" android:required="false"/>
    <uses-feature android:name="android.hardware.camera" android:required="false"/>
    <queries>
        <intent><action android:name="android.speech.RecognitionService"/></intent>
    </queries>
''';

const foregroundService =
    '        <service android:name="com.pravera.flutter_foreground_task.service.ForegroundService" '
    'android:foregroundServiceType="connectedDevice" android:exported="false"/>\n';

const plistKeys = '''
	<key>NSBluetoothAlwaysUsageDescription</key>
	<string>NEXORA подключается к вашему компьютеру по Bluetooth.</string>
	<key>NSBluetoothPeripheralUsageDescription</key>
	<string>NEXORA подключается к вашему компьютеру по Bluetooth.</string>
	<key>NSMicrophoneUsageDescription</key>
	<string>Микрофон нужен для голосовых команд и ввода текста.</string>
	<key>NSSpeechRecognitionUsageDescription</key>
	<string>Распознавание речи нужно для голосовых команд.</string>
	<key>NSCameraUsageDescription</key>
	<string>Камера нужна, чтобы отсканировать QR-код с экрана компьютера.</string>
	<key>NSLocalNetworkUsageDescription</key>
	<string>NEXORA находит ваш компьютер в локальной сети.</string>
	<key>UIBackgroundModes</key>
	<array>
		<string>bluetooth-central</string>
	</array>
''';

void main() {
  final root = Directory.current.path;
  _patchManifest('$root/android/app/src/main/AndroidManifest.xml');
  _patchGradle('$root/android/app');
  _copyIcons('$root/../android/res', '$root/android/app/src/main/res');
  _patchPlist('$root/ios/Runner/Info.plist');
  stdout.writeln('NEXORA: проект подготовлен.');
}

void _patchManifest(String path) {
  final f = File(path);
  if (!f.existsSync()) {
    stdout.writeln('Нет $path — пропускаю Android.');
    return;
  }
  var t = f.readAsStringSync();
  if (t.contains(marker)) {
    stdout.writeln('AndroidManifest уже подготовлен.');
    return;
  }
  t = t.replaceFirst('<application', '$androidPermissions    <application');
  t = t.replaceFirst('</application>', '$foregroundService    </application>');
  t = t.replaceFirstMapped(RegExp(r'android:label="[^"]*"'), (m) => 'android:label="NEXORA"');
  f.writeAsStringSync(t);
  stdout.writeln('AndroidManifest: разрешения и служба добавлены.');
}

void _patchGradle(String appDir) {
  for (final name in ['build.gradle.kts', 'build.gradle']) {
    final f = File('$appDir/$name');
    if (!f.existsSync()) continue;
    var t = f.readAsStringSync();
    final before = t;
    t = t.replaceAll(RegExp(r'minSdk\s*=\s*flutter\.minSdkVersion'), 'minSdk = 23');
    t = t.replaceAll(RegExp(r'minSdkVersion\s+flutter\.minSdkVersion'), 'minSdkVersion 23');
    if (t != before) {
      f.writeAsStringSync(t);
      stdout.writeln('$name: minSdk = 23.');
    }
  }
}

void _copyIcons(String from, String to) {
  final src = Directory(from);
  if (!src.existsSync()) return;
  for (final d in src.listSync().whereType<Directory>()) {
    final name = d.uri.pathSegments.where((s) => s.isNotEmpty).last;
    final icon = File('${d.path}/ic_launcher.png');
    if (!icon.existsSync()) continue;
    final dest = Directory('$to/$name');
    if (!dest.existsSync()) continue;
    icon.copySync('${dest.path}/ic_launcher.png');
  }
  stdout.writeln('Иконки приложения обновлены.');
}

void _patchPlist(String path) {
  final f = File(path);
  if (!f.existsSync()) {
    stdout.writeln('Нет $path — пропускаю iOS.');
    return;
  }
  var t = f.readAsStringSync();
  if (t.contains('NSBluetoothAlwaysUsageDescription')) {
    stdout.writeln('Info.plist уже подготовлен.');
    return;
  }
  final i = t.lastIndexOf('</dict>');
  if (i < 0) return;
  t = t.substring(0, i) + plistKeys + t.substring(i);
  f.writeAsStringSync(t);
  stdout.writeln('Info.plist: ключи добавлены.');
}
