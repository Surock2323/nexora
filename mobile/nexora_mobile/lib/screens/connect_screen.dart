import 'dart:io';
import 'package:flutter/material.dart';
import 'package:flutter_blue_plus/flutter_blue_plus.dart';
import 'package:permission_handler/permission_handler.dart';
import '../core/channels.dart';
import '../state/app_state.dart';
import '../state/models.dart';
import 'qr_screen.dart';

class ConnectScreen extends StatefulWidget {
  const ConnectScreen({super.key});

  @override
  State<ConnectScreen> createState() => _ConnectScreenState();
}

class _ConnectScreenState extends State<ConnectScreen> {
  List<FoundPc> _lan = [];
  List<ScanResult> _ble = [];
  bool _scanningLan = false;
  bool _scanningBle = false;
  final _host = TextEditingController();

  @override
  void dispose() {
    _host.dispose();
    super.dispose();
  }

  Future<void> _scanLan() async {
    setState(() {
      _scanningLan = true;
      _lan = [];
    });
    final r = await discoverLan();
    if (!mounted) return;
    setState(() {
      _lan = r;
      _scanningLan = false;
    });
    if (r.isEmpty) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(
          content: Text('ПК не найден. Проверьте, что NEXORA запущена и оба устройства в одной Wi-Fi сети.')));
    }
  }

  Future<bool> _blePermissions() async {
    if (!Platform.isAndroid) return true;
    final res = await [Permission.bluetoothScan, Permission.bluetoothConnect, Permission.locationWhenInUse].request();
    final ok = (res[Permission.bluetoothScan]?.isGranted ?? false) && (res[Permission.bluetoothConnect]?.isGranted ?? false);
    if (!ok && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Нужен доступ к Bluetooth.')));
    }
    return ok;
  }

  Future<void> _scanBle() async {
    if (!await _blePermissions()) return;
    setState(() {
      _scanningBle = true;
      _ble = [];
    });
    final sub = FlutterBluePlus.scanResults.listen((r) {
      if (mounted) setState(() => _ble = r);
    });
    try {
      await FlutterBluePlus.startScan(withServices: [Guid(bleServiceUuid)], timeout: const Duration(seconds: 6));
      await FlutterBluePlus.isScanning.where((v) => v == false).first;
    } catch (_) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Не удалось начать поиск по Bluetooth. Включите Bluetooth.')));
      }
    }
    await sub.cancel();
    if (mounted) setState(() => _scanningBle = false);
  }

  @override
  Widget build(BuildContext context) {
    final s = AppState.i;
    return Scaffold(
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(20),
          children: [
            const SizedBox(height: 12),
            Center(child: Image.asset('assets/logo.png', width: 150, height: 150)),
            const Center(child: Text('NEXORA', style: TextStyle(fontSize: 26, fontWeight: FontWeight.w300, letterSpacing: 6))),
            const SizedBox(height: 24),
            if (s.status.isNotEmpty)
              Card(
                child: Padding(
                  padding: const EdgeInsets.all(14),
                  child: Row(children: [
                    if (s.connecting) const Padding(padding: EdgeInsets.only(right: 12), child: SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2))),
                    Expanded(child: Text(s.status)),
                  ]),
                ),
              ),
            if (s.knownPcs.isNotEmpty) ...[
              const SizedBox(height: 12),
              const Text('Мои компьютеры', style: TextStyle(fontWeight: FontWeight.w600)),
              ...s.knownPcs.map((pc) => Card(
                    child: ListTile(
                      leading: const Icon(Icons.computer),
                      title: Text(pc.name),
                      subtitle: Text(pc.host != null ? '${pc.host}:${pc.port}' : 'Bluetooth'),
                      trailing: IconButton(icon: const Icon(Icons.delete_outline), onPressed: () => s.forgetPc(pc)),
                      onTap: s.connecting ? null : () => s.connectKnown(pc),
                    ),
                  )),
            ],
            const SizedBox(height: 16),
            Row(children: [
              Expanded(
                child: FilledButton.icon(
                  onPressed: _scanningLan || s.connecting ? null : _scanLan,
                  icon: const Icon(Icons.wifi),
                  label: Text(_scanningLan ? 'Ищу…' : 'Найти по Wi-Fi'),
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: FilledButton.tonalIcon(
                  onPressed: _scanningBle || s.connecting ? null : _scanBle,
                  icon: const Icon(Icons.bluetooth),
                  label: Text(_scanningBle ? 'Ищу…' : 'Найти по Bluetooth'),
                ),
              ),
            ]),
            const SizedBox(height: 10),
            OutlinedButton.icon(
              onPressed: s.connecting
                  ? null
                  : () async {
                      final t = await Navigator.push<QrTarget>(
                          context, MaterialPageRoute(builder: (_) => const QrScanScreen()));
                      if (t != null) s.connectLan(t.host, t.port);
                    },
              icon: const Icon(Icons.qr_code_scanner),
              label: const Text('Сканировать QR с экрана ПК'),
            ),
            ..._lan.map((pc) => Card(
                  child: ListTile(
                    leading: const Icon(Icons.wifi),
                    title: Text(pc.name),
                    subtitle: Text('${pc.host}:${pc.port}'),
                    onTap: s.connecting ? null : () => s.connectLan(pc.host, pc.port),
                  ),
                )),
            ..._ble.map((r) => Card(
                  child: ListTile(
                    leading: const Icon(Icons.bluetooth),
                    title: Text(r.device.platformName.isEmpty ? 'Компьютер с NEXORA' : r.device.platformName),
                    subtitle: Text('${r.device.remoteId.str}  •  сигнал ${r.rssi} дБм'),
                    onTap: s.connecting ? null : () => s.connectBle(r.device),
                  ),
                )),
            const SizedBox(height: 16),
            const Text('Подключить вручную (IP-адрес ПК)', style: TextStyle(fontWeight: FontWeight.w600)),
            const SizedBox(height: 8),
            Row(children: [
              Expanded(
                child: TextField(
                  controller: _host,
                  keyboardType: TextInputType.number,
                  decoration: const InputDecoration(hintText: '192.168.0.10', border: OutlineInputBorder()),
                ),
              ),
              const SizedBox(width: 10),
              FilledButton(
                onPressed: s.connecting
                    ? null
                    : () {
                        final h = _host.text.trim();
                        if (h.isNotEmpty) s.connectLan(h, 48620);
                      },
                child: const Text('Подключить'),
              ),
            ]),
            const SizedBox(height: 20),
            const Text(
              'Откройте NEXORA на компьютере. При первом подключении на обоих экранах появится одинаковый код — сверьте его.',
              style: TextStyle(fontSize: 12),
            ),
          ],
        ),
      ),
    );
  }
}
