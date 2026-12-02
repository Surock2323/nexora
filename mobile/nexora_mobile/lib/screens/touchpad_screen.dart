import 'dart:async';
import 'dart:math';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import '../state/app_state.dart';
import '../theme.dart';

class TouchpadScreen extends StatefulWidget {
  const TouchpadScreen({super.key});

  @override
  State<TouchpadScreen> createState() => _TouchpadScreenState();
}

class _TouchpadScreenState extends State<TouchpadScreen> {
  final Map<int, Offset> _pointers = {};
  double _accX = 0, _accY = 0, _scrollAcc = 0, _travel = 0;
  int _maxPointers = 0;
  bool _dragging = false;
  bool _fullscreen = false;
  DateTime _downTime = DateTime.now();
  Timer? _flush;
  Timer? _longPress;

  @override
  void initState() {
    super.initState();
    _flush = Timer.periodic(const Duration(milliseconds: 16), (_) => _sendMove());
  }

  @override
  void dispose() {
    _flush?.cancel();
    _longPress?.cancel();
    if (_fullscreen) SystemChrome.setEnabledSystemUIMode(SystemUiMode.edgeToEdge);
    super.dispose();
  }

  void _sendMove() {
    final dx = _accX.truncate();
    final dy = _accY.truncate();
    if (dx == 0 && dy == 0) return;
    _accX -= dx;
    _accY -= dy;
    AppState.i.send('TouchMove', {'dx': dx, 'dy': dy});
  }

  void _down(PointerDownEvent e) {
    _pointers[e.pointer] = e.position;
    if (_pointers.length == 1) {
      _downTime = DateTime.now();
      _travel = 0;
      _maxPointers = 1;
      _longPress?.cancel();
      _longPress = Timer(const Duration(milliseconds: 350), () {
        if (_pointers.length == 1 && _travel < 10 && !_dragging) {
          _dragging = true;
          HapticFeedback.mediumImpact();
          AppState.i.send('TouchDrag', {'state': 'start'});
          if (mounted) setState(() {});
        }
      });
    } else {
      _maxPointers = max(_maxPointers, _pointers.length);
      _longPress?.cancel();
    }
  }

  void _move(PointerMoveEvent e) {
    if (!_pointers.containsKey(e.pointer)) return;
    _pointers[e.pointer] = e.position;
    final s = AppState.i;
    _travel += e.delta.distance;
    if (_pointers.length == 1) {
      _accX += e.delta.dx * s.sensitivity;
      _accY += e.delta.dy * s.sensitivity;
      if (_travel > 10 && !_dragging) _longPress?.cancel();
    } else if (_pointers.length == 2) {
      _scrollAcc += e.delta.dy / 2;
      final steps = (_scrollAcc / 8).truncate();
      if (steps != 0) {
        _scrollAcc -= steps * 8;
        AppState.i.send('TouchScroll', {'amount': steps * (s.naturalScroll ? 1 : -1)});
      }
    }
  }

  void _up(PointerEvent e, {required bool allowClick}) {
    _pointers.remove(e.pointer);
    if (_pointers.isNotEmpty) return;
    _longPress?.cancel();
    if (_dragging) {
      _dragging = false;
      AppState.i.send('TouchDrag', {'state': 'end'});
      if (mounted) setState(() {});
    } else if (allowClick && _travel < 10 && DateTime.now().difference(_downTime).inMilliseconds < 300) {
      if (_maxPointers == 1) {
        AppState.i.send('TouchClick', {'button': 'left', 'count': 1});
      } else if (_maxPointers == 2) {
        AppState.i.send('TouchClick', {'button': 'right', 'count': 1});
      }
    }
    _maxPointers = 0;
    _scrollAcc = 0;
  }

  void _toggleFullscreen() {
    setState(() => _fullscreen = !_fullscreen);
    SystemChrome.setEnabledSystemUIMode(_fullscreen ? SystemUiMode.immersiveSticky : SystemUiMode.edgeToEdge);
  }

  void _openSettings() {
    showModalBottomSheet(
      context: context,
      builder: (c) => ListenableBuilder(
        listenable: AppState.i,
        builder: (c, _) => Padding(
          padding: const EdgeInsets.all(20),
          child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text('Скорость курсора: ${AppState.i.sensitivity.toStringAsFixed(1)}×'),
            Slider(value: AppState.i.sensitivity, min: 0.5, max: 4, divisions: 35, onChanged: AppState.i.setSensitivity),
            SwitchListTile(
              contentPadding: EdgeInsets.zero,
              title: const Text('Естественная прокрутка'),
              value: AppState.i.naturalScroll,
              onChanged: AppState.i.setNaturalScroll,
            ),
          ]),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return Stack(children: [
      Positioned.fill(
        child: Listener(
          behavior: HitTestBehavior.opaque,
          onPointerDown: _down,
          onPointerMove: _move,
          onPointerUp: (e) => _up(e, allowClick: true),
          onPointerCancel: (e) => _up(e, allowClick: false),
          child: Container(
            margin: const EdgeInsets.fromLTRB(12, 4, 12, 70),
            decoration: BoxDecoration(
              borderRadius: BorderRadius.circular(24),
              border: Border.all(color: _dragging ? nexoraViolet : Colors.white24, width: _dragging ? 2 : 1),
              gradient: LinearGradient(
                begin: Alignment.topLeft,
                end: Alignment.bottomRight,
                colors: [nexoraBlue.withOpacity(0.10), nexoraViolet.withOpacity(0.06)],
              ),
            ),
            child: Center(
              child: Text(
                _dragging
                    ? 'Перетаскивание…'
                    : '1 касание — клик\n2 касания — правая кнопка\n2 пальца — прокрутка\nудержание — перетаскивание',
                textAlign: TextAlign.center,
                style: const TextStyle(color: Colors.white38),
              ),
            ),
          ),
        ),
      ),
      Positioned(
        right: 20,
        top: 12,
        child: Row(children: [
          IconButton(icon: const Icon(Icons.tune), onPressed: _openSettings),
          IconButton(icon: Icon(_fullscreen ? Icons.fullscreen_exit : Icons.fullscreen), onPressed: _toggleFullscreen),
        ]),
      ),
      Positioned(
        left: 12,
        right: 12,
        bottom: 12,
        child: Row(children: [
          Expanded(
            child: FilledButton.tonal(
              onPressed: () => AppState.i.send('TouchClick', {'button': 'left', 'count': 1}),
              child: const Text('Левая'),
            ),
          ),
          const SizedBox(width: 10),
          Expanded(
            child: FilledButton.tonal(
              onPressed: () => AppState.i.send('TouchClick', {'button': 'right', 'count': 1}),
              child: const Text('Правая'),
            ),
          ),
        ]),
      ),
    ]);
  }
}
