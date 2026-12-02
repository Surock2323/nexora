import 'package:flutter/material.dart';
import 'package:mobile_scanner/mobile_scanner.dart';

class QrTarget {
  QrTarget(this.host, this.port);
  final String host;
  final int port;
}

/// Разбор QR вида nexora://connect?host=192.168.0.10&port=48620&name=ПК. Принимает только адрес сети.
QrTarget? parseNexoraQr(String? text) {
  if (text == null) return null;
  final uri = Uri.tryParse(text.trim());
  if (uri == null || uri.scheme != 'nexora' || uri.host != 'connect') return null;
  final host = uri.queryParameters['host'] ?? '';
  final port = int.tryParse(uri.queryParameters['port'] ?? '') ?? 48620;
  final ok = RegExp(r'^[A-Za-z0-9]([A-Za-z0-9\-\.]{0,251}[A-Za-z0-9])?$').hasMatch(host);
  if (!ok || port < 1 || port > 65535) return null;
  return QrTarget(host, port);
}

class QrScanScreen extends StatefulWidget {
  const QrScanScreen({super.key});

  @override
  State<QrScanScreen> createState() => _QrScanScreenState();
}

class _QrScanScreenState extends State<QrScanScreen> {
  final MobileScannerController _controller = MobileScannerController(formats: const [BarcodeFormat.qrCode]);
  bool _done = false;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('QR-код на экране ПК')),
      body: Stack(children: [
        MobileScanner(
          controller: _controller,
          onDetect: (capture) {
            if (_done) return;
            for (final b in capture.barcodes) {
              final t = parseNexoraQr(b.rawValue);
              if (t != null) {
                _done = true;
                Navigator.pop(context, t);
                return;
              }
            }
          },
        ),
        const Positioned(
          left: 16,
          right: 16,
          bottom: 24,
          child: Text(
            'Откройте в NEXORA на ПК раздел «Устройства» и наведите камеру на QR-код.',
            textAlign: TextAlign.center,
            style: TextStyle(color: Colors.white, shadows: [Shadow(blurRadius: 6)]),
          ),
        ),
      ]),
    );
  }
}
