import 'dart:convert';
import 'dart:typed_data';
import 'package:cryptography/cryptography.dart';

/// Должно совпадать с Nexora.Security (C#): ECDH P-256, HKDF-SHA256, AES-256-GCM.

class ReplayException implements Exception {
  @override
  String toString() => 'Повторное сообщение отклонено';
}

Uint8List _hex(String s) {
  final out = Uint8List(s.length ~/ 2);
  for (var i = 0; i < out.length; i++) {
    out[i] = int.parse(s.substring(i * 2, i * 2 + 2), radix: 16);
  }
  return out;
}

/// Заголовок SubjectPublicKeyInfo для P-256 (26 байт); далее 0x04 | X(32) | Y(32).
final Uint8List _spkiHeader = _hex('3059301306072a8648ce3d020106082a8648ce3d030107034200');

Uint8List _pad32(List<int> v) {
  final out = Uint8List(32);
  final start = 32 - v.length;
  if (start < 0) {
    out.setRange(0, 32, v.sublist(v.length - 32));
  } else {
    out.setRange(start, 32, v);
  }
  return out;
}

int _compare(Uint8List a, Uint8List b) {
  final n = a.length < b.length ? a.length : b.length;
  for (var i = 0; i < n; i++) {
    if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1;
  }
  return a.length.compareTo(b.length);
}

Uint8List _canonical(Uint8List a, Uint8List b) {
  final aFirst = _compare(a, b) <= 0;
  final bb = BytesBuilder();
  bb.add(aFirst ? a : b);
  bb.add(aFirst ? b : a);
  return bb.toBytes();
}

Uint8List _u64(int v) {
  final d = ByteData(8)..setUint64(0, v, Endian.big);
  return d.buffer.asUint8List();
}

Uint8List _nonce(int dir, int counter) {
  final n = Uint8List(12);
  n[0] = dir;
  n.setRange(4, 12, _u64(counter));
  return n;
}

Uint8List _aad(int dir, int counter) {
  final a = Uint8List(9);
  a[0] = dir;
  a.setRange(1, 9, _u64(counter));
  return a;
}

class DeviceKeys {
  DeviceKeys._(this.keyPair, this.publicSpki);

  final EcKeyPairData keyPair;
  final Uint8List publicSpki;

  static final Ecdh _ecdh = Ecdh.p256(length: 32);

  static Future<DeviceKeys> generate() async {
    final kp = await _ecdh.newKeyPair();
    return _from(await kp.extract());
  }

  static DeviceKeys _from(EcKeyPairData d) {
    final pub = Uint8List(91);
    pub.setRange(0, 26, _spkiHeader);
    pub[26] = 4;
    pub.setRange(27, 59, _pad32(d.x));
    pub.setRange(59, 91, _pad32(d.y));
    return DeviceKeys._(d, pub);
  }

  String toJson() => jsonEncode({
        'd': base64Encode(keyPair.d),
        'x': base64Encode(keyPair.x),
        'y': base64Encode(keyPair.y),
      });

  static DeviceKeys fromJson(String s) {
    final m = jsonDecode(s) as Map<String, dynamic>;
    return _from(EcKeyPairData(
      d: base64Decode(m['d'] as String),
      x: base64Decode(m['x'] as String),
      y: base64Decode(m['y'] as String),
      type: KeyPairType.p256,
    ));
  }

  Future<SecureChannel> establish(Uint8List peerSpki, bool initiator, Uint8List sessionSalt) async {
    if (peerSpki.length != 91 || peerSpki[26] != 4) {
      throw const FormatException('Некорректный ключ устройства');
    }
    for (var i = 0; i < 26; i++) {
      if (peerSpki[i] != _spkiHeader[i]) throw const FormatException('Некорректный ключ устройства');
    }
    final remote = EcPublicKey(
      x: peerSpki.sublist(27, 59),
      y: peerSpki.sublist(59, 91),
      type: KeyPairType.p256,
    );
    final secret = await _ecdh.sharedSecretKey(keyPair: keyPair, remotePublicKey: remote);

    final sha = Sha256();
    final pubSalt = (await sha.hash(_canonical(publicSpki, peerSpki))).bytes;
    final salt = (await sha.hash([...pubSalt, ...sessionSalt])).bytes;

    final hkdf = Hkdf(hmac: Hmac.sha256(), outputLength: 64);
    final okm = await (await hkdf.deriveKey(
      secretKey: secret,
      nonce: salt,
      info: utf8.encode('nexora-v1-session'),
    )).extractBytes();

    final aToB = Uint8List.fromList(okm.sublist(0, 32));
    final bToA = Uint8List.fromList(okm.sublist(32, 64));
    return initiator
        ? SecureChannel(aToB, bToA, 1, 2)
        : SecureChannel(bToA, aToB, 2, 1);
  }

  /// 6-значный код сверки: на обоих устройствах должен совпасть.
  static Future<String> pairingCode(Uint8List a, Uint8List b) async {
    final bb = BytesBuilder();
    bb.add(utf8.encode('nexora-v1-sas'));
    bb.add(_canonical(a, b));
    final h = (await Sha256().hash(bb.toBytes())).bytes;
    final n = ByteData.sublistView(Uint8List.fromList(h.sublist(0, 4))).getUint32(0, Endian.big) % 1000000;
    final s = n.toString().padLeft(6, '0');
    return '${s.substring(0, 3)} ${s.substring(3)}';
  }
}

class SecureChannel {
  SecureChannel(this._sendKey, this._recvKey, this._sendDir, this._recvDir);

  final Uint8List _sendKey;
  final Uint8List _recvKey;
  final int _sendDir;
  final int _recvDir;
  final AesGcm _aes = AesGcm.with256bits();
  int _sendCounter = 0;
  int _lastRecv = -1;

  /// Кадр: counter(8, big-endian) | ciphertext | tag(16)
  Future<Uint8List> encrypt(Uint8List plain) async {
    final c = _sendCounter++;
    final box = await _aes.encrypt(plain,
        secretKey: SecretKey(_sendKey), nonce: _nonce(_sendDir, c), aad: _aad(_sendDir, c));
    final out = BytesBuilder();
    out.add(_u64(c));
    out.add(box.cipherText);
    out.add(box.mac.bytes);
    return out.toBytes();
  }

  Future<Uint8List> decrypt(Uint8List frame) async {
    if (frame.length < 8 + 16) throw const FormatException('Кадр слишком короткий');
    final counter = ByteData.sublistView(frame, 0, 8).getUint64(0, Endian.big);
    if (counter <= _lastRecv) throw ReplayException();
    final ct = frame.sublist(8, frame.length - 16);
    final tag = frame.sublist(frame.length - 16);
    final plain = await _aes.decrypt(
      SecretBox(ct, nonce: _nonce(_recvDir, counter), mac: Mac(tag)),
      secretKey: SecretKey(_recvKey),
      aad: _aad(_recvDir, counter),
    );
    _lastRecv = counter; // только после успешной проверки
    return Uint8List.fromList(plain);
  }
}
