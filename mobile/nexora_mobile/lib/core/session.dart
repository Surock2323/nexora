import 'dart:async';
import 'dart:convert';
import 'dart:math';
import 'dart:typed_data';
import 'channels.dart';
import 'crypto.dart';
import 'protocol.dart';

class HandshakeException implements Exception {
  HandshakeException(this.message);
  final String message;
  @override
  String toString() => message;
}

typedef ConfirmPairing = Future<bool> Function(String peerName, String code);

Uint8List _randomBytes(int n) {
  final r = Random.secure();
  return Uint8List.fromList(List<int>.generate(n, (_) => r.nextInt(256)));
}

Uint8List _buildHello(Uint8List nonce, Uint8List pub, String name) {
  var nameBytes = utf8.encode(name.length > 60 ? name.substring(0, 60) : name);
  if (nameBytes.length > 255) nameBytes = nameBytes.sublist(0, 255);
  final bb = BytesBuilder();
  bb.add([0x4E, 0x58, 0x01]);
  bb.add(nonce);
  bb.add([(pub.length >> 8) & 0xFF, pub.length & 0xFF]);
  bb.add(pub);
  bb.add([nameBytes.length]);
  bb.add(nameBytes);
  return bb.toBytes();
}

class _Hello {
  _Hello(this.nonce, this.pub, this.name);
  final Uint8List nonce;
  final Uint8List pub;
  final String name;
}

_Hello? _parseHello(Uint8List d) {
  if (d.length < 38 || d[0] != 0x4E || d[1] != 0x58 || d[2] != 0x01) return null;
  final nonce = d.sublist(3, 35);
  final pubLen = (d[35] << 8) | d[36];
  if (pubLen < 60 || pubLen > 200 || 37 + pubLen + 1 > d.length) return null;
  final pub = d.sublist(37, 37 + pubLen);
  final nameLen = d[37 + pubLen];
  final start = 38 + pubLen;
  if (start + nameLen > d.length) return null;
  var name = utf8.decode(d.sublist(start, start + nameLen), allowMalformed: true);
  name = name.replaceAll(RegExp(r'[\x00-\x1F\x7F]'), '').trim();
  return _Hello(nonce, pub, name.isEmpty ? 'ПК' : name);
}

/// Установленная защищённая сессия с ПК.
class NexoraSession {
  NexoraSession._(this.channel, this._secure, this.peerName, this.peerKey);

  final FrameChannel channel;
  final SecureChannel _secure;
  final String peerName;
  final Uint8List peerKey;

  final StreamController<Envelope> _messages = StreamController<Envelope>.broadcast();
  final Completer<void> _closed = Completer<void>();
  Future<void> _sendChain = Future.value();
  int _lastRx = DateTime.now().millisecondsSinceEpoch;
  Timer? _keepAlive;
  bool isClosed = false;
  bool newlyPaired = false;

  Stream<Envelope> get messages => _messages.stream;
  Future<void> get closed => _closed.future;

  /// Рукопожатие со стороны телефона (инициатор).
  static Future<NexoraSession> connect({
    required FrameChannel channel,
    required DeviceKeys keys,
    required String localName,
    required bool Function(Uint8List peerKey) isTrusted,
    required ConfirmPairing confirm,
  }) async {
    final myNonce = _randomBytes(32);
    await channel.send(_buildHello(myNonce, keys.publicSpki, localName));

    final helloBytes = await channel.receive().timeout(const Duration(seconds: 10), onTimeout: () => null);
    if (helloBytes == null) {
      throw HandshakeException('ПК не ответил. Проверьте, что NEXORA запущена на компьютере.');
    }
    final peer = _parseHello(helloBytes);
    if (peer == null) throw HandshakeException('Некорректный ответ ПК.');

    final salt = Uint8List.fromList([...myNonce, ...peer.nonce]);
    final secure = await keys.establish(peer.pub, true, salt);

    final trusted = isTrusted(peer.pub);
    var myDecision = true;
    if (!trusted) {
      final code = await DeviceKeys.pairingCode(keys.publicSpki, peer.pub);
      try {
        myDecision = await confirm(peer.name, code);
      } catch (_) {
        myDecision = false;
      }
    }

    await channel.send(await secure.encrypt(Envelope('PairConfirm', {'accept': myDecision}).encode()));

    final frame = await channel.receive().timeout(const Duration(minutes: 2, seconds: 20), onTimeout: () => null);
    if (frame == null) throw HandshakeException('Нет ответа от ПК.');
    Envelope env;
    try {
      env = Envelope.decode(await secure.decrypt(frame));
    } catch (_) {
      throw HandshakeException('Ключи не совпали: подключение небезопасно.');
    }
    final peerAccept = env.type == 'PairConfirm' && env.payload['accept'] == true;
    if (!myDecision || !peerAccept) throw HandshakeException('Подключение отклонено.');

    final s = NexoraSession._(channel, secure, peer.name, peer.pub);
    s.newlyPaired = !trusted;
    s._start();
    return s;
  }

  void _start() {
    _readLoop();
    _keepAlive = Timer.periodic(const Duration(seconds: 5), (_) {
      if (isClosed) return;
      if (DateTime.now().millisecondsSinceEpoch - _lastRx > 15000) {
        close();
        return;
      }
      send('Ping', {}).catchError((_) {});
    });
  }

  Future<void> _readLoop() async {
    try {
      while (!isClosed) {
        final frame = await channel.receive();
        if (frame == null) break;
        _lastRx = DateTime.now().millisecondsSinceEpoch;
        Envelope env;
        try {
          env = Envelope.decode(await _secure.decrypt(frame));
        } catch (_) {
          break; // подделка, повтор или мусор
        }
        if (env.type == 'Ping') {
          send('Pong', {}).catchError((_) {});
          continue;
        }
        if (env.type == 'Pong') continue;
        _messages.add(env);
      }
    } catch (_) {
      // обрыв канала
    } finally {
      await close();
    }
  }

  /// Отправка с сохранением порядка счётчиков.
  Future<void> send(String type, Map<String, dynamic> payload) {
    if (isClosed) return Future.error(StateError('Сессия закрыта'));
    final run = _sendChain.then((_) async {
      final frame = await _secure.encrypt(Envelope(type, payload).encode());
      await channel.send(frame);
    });
    _sendChain = run.catchError((_) {});
    return run;
  }

  Future<void> close() async {
    if (isClosed) return;
    isClosed = true;
    _keepAlive?.cancel();
    try {
      await channel.close();
    } catch (_) {}
    if (!_closed.isCompleted) _closed.complete();
    await _messages.close();
  }
}
