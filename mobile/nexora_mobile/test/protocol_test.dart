import 'dart:typed_data';
import 'package:flutter_test/flutter_test.dart';
import 'package:nexora_mobile/core/protocol.dart';
import 'package:nexora_mobile/screens/qr_screen.dart';

void main() {
  test('кадр режется на BLE-пакеты и собирается обратно', () {
    for (final size in [1, 19, 500, 5000]) {
      for (final chunk in [20, 185, 512]) {
        final frame = Uint8List.fromList(List<int>.generate(size, (i) => (i * 7 + size) & 0xFF));
        final asm = ChunkAssembler();
        Uint8List? result;
        for (final c in Chunker.split(frame, chunk)) {
          expect(c.length <= chunk, isTrue);
          result = asm.feed(c) ?? result;
        }
        expect(result, frame);
      }
    }
  });

  test('мусор в BLE-пакетах отклоняется', () {
    expect(() => ChunkAssembler().feed([0, 1, 2]), throwsFormatException);
    expect(() => ChunkAssembler().feed([7, 1, 2]), throwsFormatException);
  });

  test('конверт кодируется и разбирается', () {
    final e = Envelope('ActionRun', {'actionId': 'abc'});
    final back = Envelope.decode(e.encode());
    expect(back.type, 'ActionRun');
    expect(back.payload['actionId'], 'abc');
    expect(back.id, e.id);
  });

  test('QR разбирается только для nexora://connect', () {
    final t = parseNexoraQr('nexora://connect?host=192.168.0.10&port=48620&name=PC');
    expect(t?.host, '192.168.0.10');
    expect(t?.port, 48620);
    expect(parseNexoraQr('https://evil.example/?host=1.2.3.4'), isNull);
    expect(parseNexoraQr('nexora://connect?host=a b&port=1'), isNull);
    expect(parseNexoraQr('nexora://connect?host=1.2.3.4&port=99999'), isNull);
  });
}
