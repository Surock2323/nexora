import 'package:flutter/material.dart';
import 'screens/connect_screen.dart';
import 'screens/home_shell.dart';
import 'state/app_state.dart';
import 'theme.dart';

final GlobalKey<NavigatorState> navKey = GlobalKey<NavigatorState>();
final GlobalKey<ScaffoldMessengerState> messengerKey = GlobalKey<ScaffoldMessengerState>();

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  await AppState.i.init();

  AppState.i.toasts.stream.listen((msg) {
    messengerKey.currentState?.showSnackBar(SnackBar(content: Text(msg), duration: const Duration(seconds: 3)));
  });

  AppState.i.onConfirmPairing = (name, code) async {
    final ctx = navKey.currentContext;
    if (ctx == null) return false;
    final ok = await showDialog<bool>(
      context: ctx,
      barrierDismissible: false,
      builder: (c) => AlertDialog(
        title: const Text('Сверьте код'),
        content: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Text('Компьютер «$name». На экране ПК должен быть такой же код:'),
            const SizedBox(height: 16),
            Text(code, style: const TextStyle(fontSize: 38, fontWeight: FontWeight.w600, letterSpacing: 2)),
            const SizedBox(height: 12),
            const Text('Если коды отличаются — нажмите «Отклонить».', textAlign: TextAlign.center),
          ],
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(c, false), child: const Text('Отклонить')),
          FilledButton(onPressed: () => Navigator.pop(c, true), child: const Text('Коды совпадают')),
        ],
      ),
    );
    return ok ?? false;
  };

  runApp(const NexoraApp());
}

class NexoraApp extends StatelessWidget {
  const NexoraApp({super.key});

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: AppState.i,
      builder: (context, _) {
        final s = AppState.i;
        return MaterialApp(
          title: 'NEXORA',
          navigatorKey: navKey,
          scaffoldMessengerKey: messengerKey,
          debugShowCheckedModeBanner: false,
          themeMode: s.themeMode,
          theme: buildTheme(Brightness.light),
          darkTheme: buildTheme(Brightness.dark),
          home: s.isConnected ? const HomeShell() : const ConnectScreen(),
        );
      },
    );
  }
}
