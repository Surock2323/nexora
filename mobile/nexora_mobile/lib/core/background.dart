import 'dart:io';
import 'package:flutter_foreground_task/flutter_foreground_task.dart';

/// Точка входа фоновой службы Android. Сама служба ничего не делает:
/// её задача — не дать системе остановить приложение, пока есть соединение с ПК (уведомления приходят и в фоне).
@pragma('vm:entry-point')
void nexoraForegroundCallback() {
  FlutterForegroundTask.setTaskHandler(_NexoraTaskHandler());
}

class _NexoraTaskHandler extends TaskHandler {
  @override
  Future<void> onStart(DateTime timestamp, TaskStarter starter) async {}

  @override
  void onRepeatEvent(DateTime timestamp) {}

  @override
  Future<void> onDestroy(DateTime timestamp) async {}
}

class BackgroundKeeper {
  static bool _inited = false;

  static void _init() {
    if (_inited) return;
    FlutterForegroundTask.init(
      androidNotificationOptions: AndroidNotificationOptions(
        channelId: 'nexora_connection',
        channelName: 'Соединение с ПК',
        channelDescription: 'Держит связь с компьютером, пока приложение свёрнуто',
        channelImportance: NotificationChannelImportance.LOW,
        priority: NotificationPriority.LOW,
      ),
      iosNotificationOptions: const IOSNotificationOptions(showNotification: false, playSound: false),
      foregroundTaskOptions: ForegroundTaskOptions(
        eventAction: ForegroundTaskEventAction.nothing(),
        autoRunOnBoot: false,
        allowWakeLock: true,
        allowWifiLock: true,
      ),
    );
    _inited = true;
  }

  static Future<void> start(String pcName) async {
    if (!Platform.isAndroid) return;
    try {
      _init();
      if (await FlutterForegroundTask.isRunningService) {
        await FlutterForegroundTask.updateService(notificationTitle: 'NEXORA', notificationText: 'Подключено: $pcName');
        return;
      }
      await FlutterForegroundTask.startService(
        serviceId: 4242,
        notificationTitle: 'NEXORA',
        notificationText: 'Подключено: $pcName',
        callback: nexoraForegroundCallback,
      );
    } catch (_) {
      // фоновая работа необязательна: без неё приложение работает, пока открыто
    }
  }

  static Future<void> stop() async {
    if (!Platform.isAndroid) return;
    try {
      await FlutterForegroundTask.stopService();
    } catch (_) {}
  }
}
