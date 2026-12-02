import 'dart:io';
import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';
import '../state/app_state.dart';

class MoreScreen extends StatelessWidget {
  const MoreScreen({super.key});

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: AppState.i,
      builder: (context, _) {
        final s = AppState.i;
        final st = s.stats;
        return ListView(padding: const EdgeInsets.all(12), children: [
          if (st != null)
            Card(
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  const Text('Состояние ПК', style: TextStyle(fontWeight: FontWeight.w600)),
                  const SizedBox(height: 8),
                  Text('Процессор: ${st.cpu}%'),
                  Text('Память: ${st.ram}% из ${(st.ramTotalMb / 1024).round()} ГБ'),
                  for (final d in st.disks) Text('Диск ${d.name}: свободно ${d.freeGb} из ${d.totalGb} ГБ'),
                  if (st.temp != null) Text('Температура: ${st.temp}°C (датчик ACPI)'),
                  if (st.battery != null) Text('Батарея: ${st.battery}%${st.charging == true ? ' (заряжается)' : ''}'),
                ]),
              ),
            ),
          Card(
            child: ListTile(
              leading: const Icon(Icons.notifications),
              title: const Text('Уведомления'),
              subtitle: Text(s.notifications.isEmpty ? 'Пока нет' : '${s.notifications.length} в истории'),
              onTap: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const NotificationsPage())),
            ),
          ),
          Card(
            child: ListTile(
              leading: const Icon(Icons.store),
              title: const Text('Магазин приложений'),
              subtitle: Text(Platform.isIOS ? 'Откроется App Store' : 'Откроется Google Play'),
              onTap: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const StorePage())),
            ),
          ),
          Card(
            child: ListTile(
              leading: const Icon(Icons.settings),
              title: const Text('Настройки'),
              onTap: () => Navigator.push(context, MaterialPageRoute(builder: (_) => const SettingsPage())),
            ),
          ),
        ]);
      },
    );
  }
}

class NotificationsPage extends StatelessWidget {
  const NotificationsPage({super.key});

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: AppState.i,
      builder: (context, _) {
        final list = AppState.i.notifications;
        return Scaffold(
          appBar: AppBar(
            title: const Text('Уведомления'),
            actions: [IconButton(icon: const Icon(Icons.delete_sweep), onPressed: AppState.i.clearNotifications)],
          ),
          body: list.isEmpty
              ? const Center(child: Text('Уведомлений пока нет'))
              : ListView.separated(
                  itemCount: list.length,
                  separatorBuilder: (_, __) => const Divider(height: 1),
                  itemBuilder: (_, i) {
                    final n = list[i];
                    final t = DateTime.fromMillisecondsSinceEpoch(n.ts);
                    final time = '${t.day.toString().padLeft(2, '0')}.${t.month.toString().padLeft(2, '0')} '
                        '${t.hour.toString().padLeft(2, '0')}:${t.minute.toString().padLeft(2, '0')}';
                    return ListTile(
                      leading: Icon(n.priority >= 2 ? Icons.priority_high : Icons.notifications_none,
                          color: n.priority >= 2 ? Colors.orange : null),
                      title: Text(n.title),
                      subtitle: Text('${n.body}\n$time'),
                      isThreeLine: true,
                    );
                  },
                ),
        );
      },
    );
  }
}

/// Мобильный «магазин»: поиск открывается в официальном магазине платформы. Установка — только средствами Google Play / App Store.
class StorePage extends StatefulWidget {
  const StorePage({super.key});

  @override
  State<StorePage> createState() => _StorePageState();
}

class _StorePageState extends State<StorePage> {
  final _q = TextEditingController();

  @override
  void dispose() {
    _q.dispose();
    super.dispose();
  }

  Future<void> _open(Uri uri) async {
    final ok = await launchUrl(uri, mode: LaunchMode.externalApplication);
    if (!ok && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Не удалось открыть магазин.')));
    }
  }

  Uri _search(String q) => Platform.isIOS
      ? Uri.parse('itms-apps://search.itunes.apple.com/WebObjects/MZSearch.woa/wa/search?media=software&term=${Uri.encodeQueryComponent(q)}')
      : Uri.parse('https://play.google.com/store/search?q=${Uri.encodeQueryComponent(q)}&c=apps');

  @override
  Widget build(BuildContext context) {
    final cats = Platform.isIOS
        ? const {'Игры': 'games', 'Музыка': 'music', 'Видео': 'video player', 'Мессенджеры': 'messenger', 'Инструменты': 'utilities'}
        : const {'Игры': 'GAME', 'Музыка': 'MUSIC_AND_AUDIO', 'Видео': 'VIDEO_PLAYERS', 'Общение': 'COMMUNICATION', 'Инструменты': 'TOOLS'};
    return Scaffold(
      appBar: AppBar(title: const Text('Магазин приложений')),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        Row(children: [
          Expanded(
            child: TextField(
              controller: _q,
              textInputAction: TextInputAction.search,
              onSubmitted: (v) => v.trim().isEmpty ? null : _open(_search(v.trim())),
              decoration: const InputDecoration(hintText: 'Найти приложение', border: OutlineInputBorder()),
            ),
          ),
          const SizedBox(width: 10),
          FilledButton(
            onPressed: () => _q.text.trim().isEmpty ? null : _open(_search(_q.text.trim())),
            child: const Text('Найти'),
          ),
        ]),
        const SizedBox(height: 16),
        const Text('Категории'),
        Wrap(spacing: 8, children: [
          for (final e in cats.entries)
            ActionChip(
              label: Text(e.key),
              onPressed: () => _open(Platform.isIOS
                  ? _search(e.value)
                  : Uri.parse('https://play.google.com/store/apps/category/${e.value}')),
            ),
        ]),
        const SizedBox(height: 20),
        const Text(
          'Приложения устанавливаются только через официальный магазин вашего телефона — NEXORA лишь открывает нужную страницу.',
          style: TextStyle(fontSize: 12),
        ),
      ]),
    );
  }
}

class SettingsPage extends StatelessWidget {
  const SettingsPage({super.key});

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: AppState.i,
      builder: (context, _) {
        final s = AppState.i;
        return Scaffold(
          appBar: AppBar(title: const Text('Настройки')),
          body: ListView(padding: const EdgeInsets.all(16), children: [
            TextFormField(
              initialValue: s.deviceName,
              decoration: const InputDecoration(labelText: 'Имя этого телефона (видно на ПК)', border: OutlineInputBorder()),
              onFieldSubmitted: s.setDeviceName,
            ),
            const SizedBox(height: 16),
            Text('Скорость курсора: ${s.sensitivity.toStringAsFixed(1)}×'),
            Slider(value: s.sensitivity, min: 0.5, max: 4, divisions: 35, onChanged: s.setSensitivity),
            SwitchListTile(
              contentPadding: EdgeInsets.zero,
              title: const Text('Естественная прокрутка'),
              value: s.naturalScroll,
              onChanged: s.setNaturalScroll,
            ),
            const SizedBox(height: 8),
            const Text('Тема'),
            const SizedBox(height: 6),
            SegmentedButton<ThemeMode>(
              segments: const [
                ButtonSegment(value: ThemeMode.system, label: Text('Системная')),
                ButtonSegment(value: ThemeMode.dark, label: Text('Тёмная')),
                ButtonSegment(value: ThemeMode.light, label: Text('Светлая')),
              ],
              selected: {s.themeMode},
              onSelectionChanged: (v) => s.setThemeMode(v.first),
            ),
            const SizedBox(height: 16),
            const Text('Язык голоса'),
            const SizedBox(height: 6),
            SegmentedButton<String>(
              segments: const [
                ButtonSegment(value: 'ru_RU', label: Text('Русский')),
                ButtonSegment(value: 'en_US', label: Text('English')),
              ],
              selected: {s.speechLocale},
              onSelectionChanged: (v) => s.setSpeechLocale(v.first),
            ),
            const SizedBox(height: 24),
            OutlinedButton.icon(
              icon: const Icon(Icons.delete_outline),
              label: const Text('Забыть все компьютеры'),
              onPressed: () async {
                final ok = await showDialog<bool>(
                  context: context,
                  builder: (c) => AlertDialog(
                    title: const Text('Забыть все компьютеры?'),
                    content: const Text('Для повторного подключения понадобится новое сопряжение с проверкой кода.'),
                    actions: [
                      TextButton(onPressed: () => Navigator.pop(c, false), child: const Text('Отмена')),
                      FilledButton(onPressed: () => Navigator.pop(c, true), child: const Text('Забыть')),
                    ],
                  ),
                );
                if (ok == true) await s.forgetAll();
              },
            ),
          ]),
        );
      },
    );
  }
}
