import 'package:flutter/material.dart';
import '../core/voice.dart';
import '../state/app_state.dart';

class KeyboardScreen extends StatefulWidget {
  const KeyboardScreen({super.key});

  @override
  State<KeyboardScreen> createState() => _KeyboardScreenState();
}

class _KeyboardScreenState extends State<KeyboardScreen> {
  final _text = TextEditingController();
  bool _live = false;
  String _prev = '';
  final List<String> _mods = [];
  bool _listening = false;

  static const _modNames = ['Ctrl', 'Alt', 'Shift', 'Win'];
  static const _presets = [
    'Ctrl+C', 'Ctrl+V', 'Ctrl+X', 'Ctrl+Z', 'Ctrl+A', 'Ctrl+S', 'Alt+Tab', 'Win+D', 'Ctrl+Shift+Esc', 'Alt+F4',
  ];

  @override
  void dispose() {
    _text.dispose();
    super.dispose();
  }

  void _key(String key) {
    final s = AppState.i;
    if (_mods.isNotEmpty) {
      s.send('KeyEvent', {'keys': [..._mods, key].join('+')});
      setState(_mods.clear);
    } else {
      s.send('KeyEvent', {'key': key});
    }
  }

  void _combo(String combo) => AppState.i.send('KeyEvent', {'keys': combo});

  void _sendText() {
    final t = _text.text;
    if (t.isEmpty) return;
    for (var i = 0; i < t.length; i += 900) {
      AppState.i.send('TextInput', {'text': t.substring(i, i + 900 > t.length ? t.length : i + 900)});
    }
    _text.clear();
    _prev = '';
  }

  void _onChanged(String v) {
    if (!_live) {
      _prev = v;
      return;
    }
    if (v.length > _prev.length && v.startsWith(_prev)) {
      AppState.i.send('TextInput', {'text': v.substring(_prev.length)});
    } else if (v.length < _prev.length && _prev.startsWith(v)) {
      for (var i = 0; i < _prev.length - v.length; i++) {
        AppState.i.send('KeyEvent', {'key': 'Backspace'});
      }
    }
    _prev = v;
  }

  Future<void> _dictate() async {
    setState(() => _listening = true);
    final t = await VoiceInput.listenOnce(AppState.i.speechLocale);
    if (!mounted) return;
    setState(() => _listening = false);
    if (t != null && t.isNotEmpty) {
      _text.text = _text.text.isEmpty ? t : '${_text.text} $t';
      _text.selection = TextSelection.collapsed(offset: _text.text.length);
      _prev = _text.text;
    }
  }

  Future<void> _addCombo() async {
    final c = TextEditingController();
    final v = await showDialog<String>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Своя комбинация'),
        content: TextField(controller: c, autofocus: true, decoration: const InputDecoration(hintText: 'Например Ctrl+Shift+N')),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx), child: const Text('Отмена')),
          FilledButton(onPressed: () => Navigator.pop(ctx, c.text.trim()), child: const Text('Добавить')),
        ],
      ),
    );
    if (v != null && RegExp(r'^[A-Za-z0-9]+(\+[A-Za-z0-9]+){1,3}$').hasMatch(v)) {
      AppState.i.addCombo(v);
    } else if (v != null && v.isNotEmpty && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Формат: 2–4 клавиши через +')));
    }
  }

  Widget _k(String label, String key, {double w = 54}) => Padding(
        padding: const EdgeInsets.all(3),
        child: SizedBox(
          width: w,
          height: 44,
          child: FilledButton.tonal(
            style: FilledButton.styleFrom(padding: EdgeInsets.zero),
            onPressed: () => _key(key),
            child: Text(label, style: const TextStyle(fontSize: 13)),
          ),
        ),
      );

  @override
  Widget build(BuildContext context) {
    final s = AppState.i;
    return ListenableBuilder(
      listenable: s,
      builder: (context, _) => ListView(
        padding: const EdgeInsets.all(12),
        children: [
          TextField(
            controller: _text,
            onChanged: _onChanged,
            minLines: 2,
            maxLines: 4,
            decoration: InputDecoration(
              hintText: 'Текст для компьютера (раскладка — как на клавиатуре телефона: русская или английская)',
              border: const OutlineInputBorder(),
              suffixIcon: IconButton(
                icon: Icon(_listening ? Icons.mic : Icons.mic_none),
                tooltip: 'Голосовой ввод',
                onPressed: _listening ? null : _dictate,
              ),
            ),
          ),
          Row(children: [
            Expanded(
              child: SwitchListTile(
                dense: true,
                contentPadding: EdgeInsets.zero,
                title: const Text('Печатать сразу'),
                value: _live,
                onChanged: (v) => setState(() {
                  _live = v;
                  _prev = _text.text;
                }),
              ),
            ),
            FilledButton.icon(onPressed: _live ? null : _sendText, icon: const Icon(Icons.send), label: const Text('Отправить')),
          ]),
          const Divider(),
          Wrap(children: [
            for (final m in _modNames)
              Padding(
                padding: const EdgeInsets.only(right: 8),
                child: FilterChip(
                  label: Text(m),
                  selected: _mods.contains(m),
                  onSelected: (on) => setState(() => on ? _mods.add(m) : _mods.remove(m)),
                ),
              ),
          ]),
          const SizedBox(height: 6),
          Wrap(children: [
            _k('Esc', 'Esc'), _k('Tab', 'Tab'), _k('Enter', 'Enter', w: 70), _k('⌫', 'Backspace'),
            _k('Del', 'Delete'), _k('Пробел', 'Space', w: 90),
            _k('↑', 'Up'), _k('↓', 'Down'), _k('←', 'Left'), _k('→', 'Right'),
            _k('Home', 'Home'), _k('End', 'End'), _k('PgUp', 'PageUp'), _k('PgDn', 'PageDown'),
          ]),
          const SizedBox(height: 6),
          Wrap(children: [for (var i = 1; i <= 12; i++) _k('F$i', 'F$i', w: 48)]),
          const SizedBox(height: 6),
          const Text('Цифровая клавиатура'),
          Wrap(children: [for (final d in ['7', '8', '9', '4', '5', '6', '1', '2', '3', '0']) _k(d, d, w: 64)]),
          const Divider(),
          const Text('Горячие клавиши'),
          Wrap(spacing: 6, children: [
            for (final p in _presets)
              ActionChip(label: Text(p), onPressed: () => _combo(p)),
            for (final c in s.customCombos)
              InputChip(label: Text(c), onPressed: () => _combo(c), onDeleted: () => s.removeCombo(c)),
            ActionChip(avatar: const Icon(Icons.add, size: 18), label: const Text('Своя'), onPressed: _addCombo),
          ]),
        ],
      ),
    );
  }
}
