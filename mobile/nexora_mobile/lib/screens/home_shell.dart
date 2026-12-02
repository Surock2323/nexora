import 'package:flutter/material.dart';
import '../core/voice.dart';
import '../state/app_state.dart';
import 'keyboard_screen.dart';
import 'media_screen.dart';
import 'more_screen.dart';
import 'panel_screen.dart';
import 'touchpad_screen.dart';

class HomeShell extends StatefulWidget {
  const HomeShell({super.key});

  @override
  State<HomeShell> createState() => _HomeShellState();
}

class _HomeShellState extends State<HomeShell> {
  int _tab = 0;

  Future<void> _voiceCreate() async {
    final s = AppState.i;
    final messenger = ScaffoldMessenger.of(context);
    messenger.showSnackBar(const SnackBar(content: Text('Говорите: команду или описание кнопки…'), duration: Duration(seconds: 6)));
    final text = await VoiceInput.listenOnce(s.speechLocale);
    messenger.hideCurrentSnackBar();
    if (!mounted) return;
    if (text == null || text.trim().isEmpty) {
      messenger.showSnackBar(const SnackBar(content: Text('Не расслышал. Попробуйте ещё раз.')));
      return;
    }
    final choice = await showDialog<String>(
      context: context,
      builder: (c) => AlertDialog(
        title: const Text('Что сделать?'),
        content: Text('«$text»'),
        actions: [
          TextButton(onPressed: () => Navigator.pop(c), child: const Text('Отмена')),
          OutlinedButton(onPressed: () => Navigator.pop(c, 'ai'), child: const Text('Создать кнопку (AI)')),
          FilledButton(onPressed: () => Navigator.pop(c, 'cmd'), child: const Text('Выполнить команду')),
        ],
      ),
    );
    if (choice == 'cmd') s.send('VoiceCommand', {'text': text});
    if (choice == 'ai') s.send('AiRequest', {'text': text});
  }

  @override
  Widget build(BuildContext context) {
    final s = AppState.i;
    final screens = const [TouchpadScreen(), KeyboardScreen(), PanelScreen(), MediaScreen(), MoreScreen()];
    return Scaffold(
      appBar: AppBar(
        title: Row(children: [
          Container(width: 9, height: 9, decoration: const BoxDecoration(color: Color(0xFF6A35FF), shape: BoxShape.circle)),
          const SizedBox(width: 8),
          Flexible(child: Text(s.session?.peerName ?? 'NEXORA', overflow: TextOverflow.ellipsis)),
          const SizedBox(width: 8),
          Text(s.session?.channel.transportName ?? '', style: const TextStyle(fontSize: 12)),
        ]),
        actions: [
          IconButton(icon: const Icon(Icons.mic), tooltip: 'Создать действие голосом', onPressed: _voiceCreate),
          IconButton(icon: const Icon(Icons.link_off), tooltip: 'Отключиться', onPressed: s.disconnect),
        ],
      ),
      body: IndexedStack(index: _tab, children: screens),
      bottomNavigationBar: NavigationBar(
        selectedIndex: _tab,
        onDestinationSelected: (i) => setState(() => _tab = i),
        destinations: const [
          NavigationDestination(icon: Icon(Icons.touch_app), label: 'Тачпад'),
          NavigationDestination(icon: Icon(Icons.keyboard), label: 'Клавиатура'),
          NavigationDestination(icon: Icon(Icons.grid_view), label: 'Панель'),
          NavigationDestination(icon: Icon(Icons.music_note), label: 'Медиа'),
          NavigationDestination(icon: Icon(Icons.more_horiz), label: 'Ещё'),
        ],
      ),
    );
  }
}
