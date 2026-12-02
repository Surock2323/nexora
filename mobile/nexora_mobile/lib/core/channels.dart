import 'dart:async';
import 'dart:collection';
import 'dart:io';
import 'dart:typed_data';
import 'package:flutter_blue_plus/flutter_blue_plus.dart';
import 'protocol.dart';

/// Идентификаторы BLE-службы NEXORA (совпадают с BleGattServer на ПК).
const String bleServiceUuid = 'a7c10001-4e58-4f52-8a00-6e65786f7261';
const String bleRxUuid = 'a7c10002-4e58-4f52-8a00-6e65786f7261'; // телефон пишет сюда
const String bleTxUuid = 'a7c10003-4e58-4f52-8a00-6e65786f7261'; // ПК уведомляет сюда

abstract class FrameChannel {
  String get transportName;
  String get description;
  Future<void> send(Uint8List frame);

  /// Следующий кадр или null, если канал закрыт.
  Future<Uint8List?> receive();
  Future<void> close();
}

class _Inbox {
  final Queue<Uint8List> _items = Queue();
  final Queue<Completer<Uint8List?>> _waiters = Queue();
  bool closed = false;

  void push(Uint8List f) {
    if (closed) return;
    if (_waiters.isNotEmpty) {
      _waiters.removeFirst().complete(f);
    } else {
      _items.add(f);
    }
  }

  void close() {
    closed = true;
    while (_waiters.isNotEmpty) {
      _waiters.removeFirst().complete(null);
    }
  }

  Future<Uint8List?> pop() {
    if (_items.isNotEmpty) return Future.value(_items.removeFirst());
    if (closed) return Future.value(null);
    final c = Completer<Uint8List?>();
    _waiters.add(c);
    return c.future;
  }
}

/// Wi-Fi/LAN: TCP, кадр = длина(4, big-endian) + данные.
class TcpFrameChannel implements FrameChannel {
  TcpFrameChannel._(this._socket, this.description) {
    _socket.listen(_onData, onDone: _inbox.close, onError: (_) => _inbox.close(), cancelOnError: true);
  }

  static const int maxFrame = 1024 * 1024;

  final Socket _socket;
  final _Inbox _inbox = _Inbox();
  Uint8List _buf = Uint8List(0);

  @override
  final String description;
  @override
  String get transportName => 'Wi-Fi';

  static Future<TcpFrameChannel> connect(String host, int port) async {
    final s = await Socket.connect(host, port, timeout: const Duration(seconds: 5));
    s.setOption(SocketOption.tcpNoDelay, true);
    return TcpFrameChannel._(s, '$host:$port');
  }

  void _onData(Uint8List data) {
    final bb = BytesBuilder(copy: false)
      ..add(_buf)
      ..add(data);
    _buf = bb.toBytes();
    while (_buf.length >= 4) {
      final len = ByteData.sublistView(_buf, 0, 4).getInt32(0, Endian.big);
      if (len <= 0 || len > maxFrame) {
        _socket.destroy();
        _inbox.close();
        return;
      }
      if (_buf.length < 4 + len) break;
      _inbox.push(Uint8List.fromList(_buf.sublist(4, 4 + len)));
      _buf = Uint8List.fromList(_buf.sublist(4 + len));
    }
  }

  @override
  Future<void> send(Uint8List frame) async {
    final out = Uint8List(4 + frame.length);
    ByteData.sublistView(out).setInt32(0, frame.length, Endian.big);
    out.setRange(4, out.length, frame);
    _socket.add(out);
    await _socket.flush();
  }

  @override
  Future<Uint8List?> receive() => _inbox.pop();

  @override
  Future<void> close() async {
    _inbox.close();
    _socket.destroy();
  }
}

/// Bluetooth LE: запись в RX, уведомления из TX, кадры режутся на пакеты по размеру MTU.
class BleFrameChannel implements FrameChannel {
  BleFrameChannel._(this._device, this._rx, this._tx);

  final BluetoothDevice _device;
  final BluetoothCharacteristic _rx;
  final BluetoothCharacteristic _tx;
  final _Inbox _inbox = _Inbox();
  final ChunkAssembler _asm = ChunkAssembler();
  StreamSubscription<List<int>>? _valueSub;
  StreamSubscription<BluetoothConnectionState>? _stateSub;

  @override
  String get description => 'Bluetooth LE ${_device.remoteId.str}';
  @override
  String get transportName => 'Bluetooth';

  static Future<BleFrameChannel> connect(BluetoothDevice device) async {
    await device.connect(timeout: const Duration(seconds: 12));
    if (Platform.isAndroid) {
      try {
        await device.requestMtu(247);
      } catch (_) {}
    }
    final services = await device.discoverServices();
    final service = services.firstWhere(
      (s) => s.uuid.str.toLowerCase() == bleServiceUuid,
      orElse: () => throw StateError('На устройстве нет службы NEXORA'),
    );
    BluetoothCharacteristic? rx, tx;
    for (final c in service.characteristics) {
      final u = c.uuid.str.toLowerCase();
      if (u == bleRxUuid) rx = c;
      if (u == bleTxUuid) tx = c;
    }
    if (rx == null || tx == null) throw StateError('Служба NEXORA неполная');

    final ch = BleFrameChannel._(device, rx, tx);
    ch._valueSub = tx.onValueReceived.listen((chunk) {
      try {
        final frame = ch._asm.feed(chunk);
        if (frame != null) ch._inbox.push(frame);
      } catch (_) {
        ch._inbox.close();
      }
    });
    ch._stateSub = device.connectionState.listen((s) {
      if (s == BluetoothConnectionState.disconnected) ch._inbox.close();
    });
    await tx.setNotifyValue(true);
    return ch;
  }

  @override
  Future<void> send(Uint8List frame) async {
    final chunkSize = (_device.mtuNow - 3).clamp(20, 512).toInt();
    for (final chunk in Chunker.split(frame, chunkSize)) {
      await _rx.write(chunk, withoutResponse: false);
    }
  }

  @override
  Future<Uint8List?> receive() => _inbox.pop();

  @override
  Future<void> close() async {
    _inbox.close();
    await _valueSub?.cancel();
    await _stateSub?.cancel();
    try {
      await _device.disconnect();
    } catch (_) {}
  }
}

/// Автообнаружение ПК в локальной сети (UDP-рассылка).
class FoundPc {
  FoundPc(this.name, this.host, this.port);
  final String name;
  final String host;
  final int port;
}

Future<List<FoundPc>> discoverLan({Duration timeout = const Duration(milliseconds: 2500)}) async {
  final found = <String, FoundPc>{};
  RawDatagramSocket? socket;
  try {
    socket = await RawDatagramSocket.bind(InternetAddress.anyIPv4, 0);
    socket.broadcastEnabled = true;
    final s = socket;
    s.listen((event) {
      if (event == RawSocketEvent.read) {
        final d = s.receive();
        if (d == null) return;
        try {
          final text = String.fromCharCodes(d.data);
          final name = RegExp(r'"name"\s*:\s*"([^"]*)"').firstMatch(text)?.group(1) ?? 'ПК';
          final port = int.tryParse(RegExp(r'"port"\s*:\s*(\d+)').firstMatch(text)?.group(1) ?? '') ?? 48620;
          if (text.contains('nexora')) {
            found[d.address.address] = FoundPc(name, d.address.address, port);
          }
        } catch (_) {}
      }
    });
    s.send('NEXORA_DISCOVER'.codeUnits, InternetAddress('255.255.255.255'), 48621);
    await Future<void>.delayed(timeout);
  } catch (_) {
    // сеть недоступна — вернём пустой список
  } finally {
    socket?.close();
  }
  return found.values.toList();
}
