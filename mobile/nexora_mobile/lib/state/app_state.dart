import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';
import 'package:battery_plus/battery_plus.dart';
import 'package:flutter/material.dart';
import 'package:flutter_blue_plus/flutter_blue_plus.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:shared_preferences/shared_preferences.dart';
import '../core/channels.dart';
import '../core/background.dart';
import '../core/crypto.dart';
import '../core/protocol.dart';
import '../core/session.dart';
import 'models.dart';

class _Target {
  _Target({this.host, this.port, this.bleId});
  final String? host;
  final int? port;
  final String? bleId;
}

/// Единое состояние приложения: подключение, панели, медиа, статистика, уведомления, настройки.
class AppState extends ChangeNotifier {
  AppState._();
  static final AppState i = AppState._();

  late SharedPreferences _prefs;
  final FlutterSecureStorage _secure = const FlutterSecureStorage();
  final FlutterLocalNotificationsPlugin _local = FlutterLocalNotificationsPlugin();

  late DeviceKeys keys;
  String deviceName = 'Мой телефон';
  NexoraSession? session;
  bool connecting = false;
  String status = '';

  List<PanelModel> panels = [];
  int activePanel = 0;
  MediaModel media = MediaModel();
  StatsModel? stats;
  List<NotificationModel> notifications = [];
  List<KnownPc> knownPcs = [];

  double sensitivity = 1.5;
  bool naturalScroll = true;
  ThemeMode themeMode = ThemeMode.system;
  String speechLocale = 'ru_RU';
  List<String> customCombos = [];

  /// Показывает окно с кодом сверки. Устанавливается из интерфейса.
  Future<bool> Function(String peerName, String code)? onConfirmPairing;
  final StreamController<String> toasts = StreamController<String>.broadcast();

  bool _autoReconnect = false;
  _Target? _lastTarget;
  StreamSubscription<Envelope>? _sub;

  bool get isConnected => session != null && !session!.isClosed;

  // ---------- запуск ----------
  Future<void> init() async {
    _prefs = await SharedPreferences.getInstance();

    final stored = await _secure.read(key: 'device_keys');
    if (stored != null) {
      try {
        keys = DeviceKeys.fromJson(stored);
      } catch (_) {
        keys = await DeviceKeys.generate();
        await _secure.write(key: 'device_keys', value: keys.toJson());
      }
    } else {
      keys = await DeviceKeys.generate();
      await _secure.write(key: 'device_keys', value: keys.toJson());
    }

    deviceName = _prefs.getString('deviceName') ?? 'Мой телефон';
    sensitivity = _prefs.getDouble('sensitivity') ?? 1.5;
    naturalScroll = _prefs.getBool('naturalScroll') ?? true;
    speechLocale = _prefs.getString('speechLocale') ?? 'ru_RU';
    customCombos = _prefs.getStringList('customCombos') ?? [];
    themeMode = switch (_prefs.getString('theme')) {
      'light' => ThemeMode.light,
      'dark' => ThemeMode.dark,
      _ => ThemeMode.system,
    };

    try {
      knownPcs = ((jsonDecode(_prefs.getString('knownPcs') ?? '[]') as List))
          .map((e) => KnownPc.fromJson(e as Map<String, dynamic>))
          .toList();
      notifications = ((jsonDecode(_prefs.getString('notifications') ?? '[]') as List))
          .map((e) => NotificationModel.fromJson(e as Map<String, dynamic>))
          .toList();
    } catch (_) {}

    try {
      await _local.initialize(const InitializationSettings(
        android: AndroidInitializationSettings('@mipmap/ic_launcher'),
        iOS: DarwinInitializationSettings(),
      ));
      await _local
          .resolvePlatformSpecificImplementation<AndroidFlutterLocalNotificationsPlugin>()
          ?.requestNotificationsPermission();
    } catch (_) {}
  }

  // ---------- подключение ----------
  bool _isTrusted(Uint8List key) => knownPcs.any((k) => k.keyB64 == base64Encode(key));

  Future<void> connectLan(String host, int port) {
    _autoReconnect = true;
    _lastTarget = _Target(host: host, port: port);
    return _connect(() => TcpFrameChannel.connect(host, port));
  }

  Future<void> connectBle(BluetoothDevice device) {
    _autoReconnect = true;
    _lastTarget = _Target(bleId: device.remoteId.str);
    return _connect(() => BleFrameChannel.connect(device));
  }

  Future<void> connectKnown(KnownPc pc) {
    if (pc.host != null && pc.port != null) return connectLan(pc.host!, pc.port!);
    if (pc.bleId != null) return connectBle(BluetoothDevice.fromId(pc.bleId!));
    status = 'Для этого ПК нет адреса. Найдите его заново.';
    notifyListeners();
    return Future.value();
  }

  Future<void> _connect(Future<FrameChannel> Function() open) async {
    if (connecting) return;
    connecting = true;
    status = 'Подключение…';
    notifyListeners();
    FrameChannel? ch;
    try {
      ch = await open();
      final s = await NexoraSession.connect(
        channel: ch,
        keys: keys,
        localName: deviceName,
        isTrusted: _isTrusted,
        confirm: (name, code) async => (await onConfirmPairing?.call(name, code)) ?? false,
      );
      await _attach(s);
    } on HandshakeException catch (e) {
      status = e.message;
      _autoReconnect = false;
      await ch?.close();
    } catch (e) {
      status = 'Не удалось подключиться. Проверьте, что ПК и телефон в одной сети / рядом.';
      await ch?.close();
    } finally {
      connecting = false;
      notifyListeners();
    }
  }

  Future<void> _attach(NexoraSession s) async {
    final keyB64 = base64Encode(s.peerKey);
    var pc = knownPcs.where((k) => k.keyB64 == keyB64).firstOrNull;
    if (pc == null) {
      pc = KnownPc(name: s.peerName, keyB64: keyB64);
      knownPcs.add(pc);
    }
    pc.name = s.peerName;
    final t = _lastTarget;
    if (t?.host != null) {
      pc.host = t!.host;
      pc.port = t.port;
    }
    if (t?.bleId != null) pc.bleId = t!.bleId;
    await _prefs.setString('knownPcs', jsonEncode(knownPcs.map((k) => k.toJson()).toList()));

    session = s;
    status = '';
    await _sub?.cancel();
    _sub = s.messages.listen(_onMessage);
    s.closed.then((_) => _onClosed(s));

    int battery = -1;
    try {
      battery = await Battery().batteryLevel;
    } catch (_) {}
    send('Hello', {'battery': battery, 'name': deviceName});
    BackgroundKeeper.start(s.peerName);
  }

  void _onClosed(NexoraSession s) {
    if (session != s) return;
    session = null;
    _sub?.cancel();
    notifyListeners();
    if (!_autoReconnect) BackgroundKeeper.stop();
    if (_autoReconnect && _lastTarget != null) _reconnectLoop();
  }

  Future<void> _reconnectLoop() async {
    for (var i = 0; i < 10 && _autoReconnect && !isConnected; i++) {
      status = 'Переподключение… (${i + 1}/10)';
      notifyListeners();
      await Future<void>.delayed(const Duration(seconds: 3));
      if (!_autoReconnect || isConnected) return;
      final t = _lastTarget!;
      if (t.host != null) {
        await _connect(() => TcpFrameChannel.connect(t.host!, t.port ?? 48620));
      } else if (t.bleId != null) {
        await _connect(() => BleFrameChannel.connect(BluetoothDevice.fromId(t.bleId!)));
      }
    }
    if (!isConnected) {
      _autoReconnect = false;
      BackgroundKeeper.stop();
      status = 'Связь с ПК потеряна.';
      notifyListeners();
    }
  }

  Future<void> disconnect() async {
    _autoReconnect = false;
    await session?.close();
    await BackgroundKeeper.stop();
    status = '';
    notifyListeners();
  }

  Future<void> forgetPc(KnownPc pc) async {
    knownPcs.remove(pc);
    await _prefs.setString('knownPcs', jsonEncode(knownPcs.map((k) => k.toJson()).toList()));
    notifyListeners();
  }

  Future<void> forgetAll() async {
    knownPcs.clear();
    await _prefs.setString('knownPcs', '[]');
    notifyListeners();
  }

  // ---------- сообщения ----------
  void _onMessage(Envelope e) {
    try {
      final p = e.payload;
      switch (e.type) {
        case 'PanelSync':
          panels = ((p['panels'] as List?) ?? [])
              .map((x) => PanelModel.fromJson(x as Map<String, dynamic>))
              .toList();
          if (activePanel >= panels.length) activePanel = 0;
          break;
        case 'MediaState':
          media = MediaModel.fromJson(p);
          break;
        case 'SystemStats':
          stats = StatsModel.fromJson(p);
          break;
        case 'Notification':
          _addNotification(NotificationModel.fromJson(p));
          break;
        case 'ActionResult':
          toasts.add('${p['success'] == true ? '✓' : '✗'} ${p['message'] ?? ''}');
          break;
        case 'PanelSwitch':
          final target = (p['panelId']?.toString() ?? '').toLowerCase();
          final idx = panels.indexWhere((x) => x.id.toLowerCase() == target);
          if (idx >= 0) activePanel = idx;
          break;
        case 'AiResult':
        case 'VoiceResult':
          toasts.add(p['message']?.toString() ?? '');
          break;
      }
      notifyListeners();
    } catch (_) {}
  }

  Future<void> _addNotification(NotificationModel n) async {
    notifications.insert(0, n);
    if (notifications.length > 100) notifications = notifications.sublist(0, 100);
    await _prefs.setString('notifications', jsonEncode(notifications.map((x) => x.toJson()).toList()));
    try {
      await _local.show(
        n.ts % 100000,
        n.title,
        n.body,
        NotificationDetails(
          android: AndroidNotificationDetails(
            'nexora_pc',
            'Уведомления с ПК',
            importance: n.priority >= 1 ? Importance.high : Importance.defaultImportance,
            priority: n.priority >= 1 ? Priority.high : Priority.defaultPriority,
          ),
          iOS: const DarwinNotificationDetails(),
        ),
      );
    } catch (_) {}
  }

  Future<void> clearNotifications() async {
    notifications = [];
    await _prefs.setString('notifications', '[]');
    notifyListeners();
  }

  /// Отправка без ожидания: обрыв обрабатывается переподключением.
  void send(String type, [Map<String, dynamic> payload = const {}]) {
    final s = session;
    if (s == null || s.isClosed) return;
    s.send(type, payload).catchError((_) {});
  }

  // ---------- настройки ----------
  void setSensitivity(double v) {
    sensitivity = v;
    _prefs.setDouble('sensitivity', v);
    notifyListeners();
  }

  void setNaturalScroll(bool v) {
    naturalScroll = v;
    _prefs.setBool('naturalScroll', v);
    notifyListeners();
  }

  void setThemeMode(ThemeMode m) {
    themeMode = m;
    _prefs.setString('theme', m == ThemeMode.light ? 'light' : m == ThemeMode.dark ? 'dark' : 'system');
    notifyListeners();
  }

  void setSpeechLocale(String v) {
    speechLocale = v;
    _prefs.setString('speechLocale', v);
    notifyListeners();
  }

  void setDeviceName(String v) {
    deviceName = v.trim().isEmpty ? 'Мой телефон' : v.trim();
    _prefs.setString('deviceName', deviceName);
    notifyListeners();
  }

  void setActivePanel(int i) {
    activePanel = i;
    notifyListeners();
  }

  void addCombo(String combo) {
    if (customCombos.contains(combo)) return;
    customCombos = [...customCombos, combo];
    _prefs.setStringList('customCombos', customCombos);
    notifyListeners();
  }

  void removeCombo(String combo) {
    customCombos = customCombos.where((c) => c != combo).toList();
    _prefs.setStringList('customCombos', customCombos);
    notifyListeners();
  }
}
