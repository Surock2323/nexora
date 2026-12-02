import 'dart:convert';
import 'dart:typed_data';
import 'package:flutter_test/flutter_test.dart';
import 'package:nexora_mobile/core/crypto.dart';

/// Векторы сгенерированы эталонной реализацией (tools/gen_interop_vectors.py)
/// и проверяются также C#-тестами. Запуск: flutter test
Uint8List hex(String s) {
  final out = Uint8List(s.length ~/ 2);
  for (var i = 0; i < out.length; i++) {
    out[i] = int.parse(s.substring(i * 2, i * 2 + 2), radix: 16);
  }
  return out;
}

const spkiA = '3059301306072a8648ce3d020106082a8648ce3d030107034200045e31a1194aecc0fc916c7fd4834473b34014835e0038ef9cc3696e2ed786af97c9ca682f128fa625675ff22d2961df840b4e449d37e7956c26cdf90048ddae52';
const spkiB = '3059301306072a8648ce3d020106082a8648ce3d03010703420004295b936c20296451eaf3737a699aa6636b9fb00f21b7c7405fd86a82c44838e6a932b280dfce5ade7bc8878b764a8c391811d7107f73b0de78961e6a6532ed4e';
const initNonce = 'cccd3da99251fb0c86becb54fc68aa5725bcdeb6543c63586fecc2a4d193d315';
const respNonce = '14c31f7bcef50c35bc6cede9aeba2db3a7ee59c7b183b8c0258bc829be56e237';
const sas = '433 583';
const plainA = '7b2276223a312c2274797065223a22416374696f6e52756e222c226964223a2230303030303030302d303030302d343030302d383030302d303030303030303030303031222c227473223a312c227061796c6f6164223a7b22616374696f6e4964223a2278227d7d';
const frameA0 = '00000000000000001d35850ea9a28c01f778db4997fc15684aba61f4ab02d769ac3aa5b0aafb8c9082380f5f940c8e032f16e92ad6a085bb36571f2b7b220502b4ea82da7c08c654ed9ae3f266c465b6094ccea687fb0ceb8076adeb463265094a566e797776e652b7e07c8f463f9c4fb012ffa3553c63c1c5e28e457e37d9aa';
const plainB = '7b2276223a312c2274797065223a224d656469615374617465222c226964223a2230303030303030302d303030302d343030302d383030302d303030303030303030303032222c227473223a322c227061796c6f6164223a7b227469746c65223a22d09fd180d0b8d0b2d0b5d182227d7d';
const frameB5 = '0000000000000005c665e221541885c6cadf85b0d3485af02c1113be1d9a30ce52bd82f65dfbedfb99df11c46a1fd803a5a8a8796f96248635ba4fd14a7caab983fae4ccced3910c37629a48d37b0d329e305167aabb3ed1c1b1f93c82ab91e53c8dcff0f0c2617c882e352d7faf2f5281e7cc4b803de775e9f8dc2991a93e0667c8010494a174a2f8';

String keysJson(String d, String x, String y) => jsonEncode({'d': d, 'x': x, 'y': y});

void main() {
  final a = DeviceKeys.fromJson(keysJson('ffhcRb0m5p4a0MbWqcjAaUFGDCCPMvfTTe9wfvljFX0=', 'XjGhGUrswPyRbH/Ug0Rzs0AUg14AOO+cw2luLteGr5c=', 'ycpoLxKPpiVnX/ItKWHfhAtORJ0355VsJs35AEjdrlI='));
  final b = DeviceKeys.fromJson(keysJson('RnwdrnWsSNjBHr/wSxImjqaaTJv9lSwT+utPoOax8WA=', 'KVuTbCApZFHq83N6aZqmY2ufsA8ht8dAX9hqgsRIOOY=', 'qTKygN/OWt57yIeLdkqMORgR1xB/c7DeeJYeamUy7U4='));
  final salt = Uint8List.fromList([...hex(initNonce), ...hex(respNonce)]);

  test('открытые ключи совпадают с эталоном', () {
    expect(a.publicSpki, hex(spkiA));
    expect(b.publicSpki, hex(spkiB));
  });

  test('код сверки совпадает с эталоном', () async {
    expect(await DeviceKeys.pairingCode(a.publicSpki, b.publicSpki), sas);
    expect(await DeviceKeys.pairingCode(b.publicSpki, a.publicSpki), sas);
  });

  test('телефон (инициатор) расшифровывает кадр ПК', () async {
    final ch = await a.establish(b.publicSpki, true, salt);
    expect(await ch.decrypt(hex(frameB5)), hex(plainB));
  });

  test('ПК-сторона расшифровывает кадр телефона и отклоняет повтор', () async {
    final ch = await b.establish(a.publicSpki, false, salt);
    expect(await ch.decrypt(hex(frameA0)), hex(plainA));
    expect(() => ch.decrypt(hex(frameA0)), throwsA(isA<ReplayException>()));
  });

  test('шифрование туда-обратно', () async {
    final phone = await a.establish(b.publicSpki, true, salt);
    final pc = await b.establish(a.publicSpki, false, salt);
    final msg = Uint8List.fromList(utf8.encode('привет, NEXORA'));
    expect(await pc.decrypt(await phone.encrypt(msg)), msg);
    expect(await phone.decrypt(await pc.encrypt(msg)), msg);
  });
}
