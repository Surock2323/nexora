import 'dart:convert';
import 'dart:math';
import 'dart:typed_data';

/// Конверт сообщения (совпадает с Nexora.Core.Protocol.Envelope).
class Envelope {
  Envelope(this.type, this.payload, {String? id, int? ts})
      : id = id ?? newUuid(),
        ts = ts ?? DateTime.now().millisecondsSinceEpoch;

  final String type;
  final Map<String, dynamic> payload;
  final String id;
  final int ts;

  Uint8List encode() => Uint8List.fromList(utf8.encode(jsonEncode({
        'v': 1,
        'type': type,
        'id': id,
        'ts': ts,
        'payload': payload,
      })));

  static Envelope decode(Uint8List bytes) {
    final m = jsonDecode(utf8.decode(bytes)) as Map<String, dynamic>;
    if (m['v'] != 1) throw const FormatException('Неподдерживаемая версия протокола');
    final p = m['payload'];
    return Envelope(
      m['type'] as String,
      p is Map<String, dynamic> ? p : <String, dynamic>{},
      id: m['id'] as String?,
      ts: (m['ts'] as num?)?.toInt(),
    );
  }
}

String newUuid() {
  final r = Random.secure();
  final b = List<int>.generate(16, (_) => r.nextInt(256));
  b[6] = (b[6] & 0x0f) | 0x40;
  b[8] = (b[8] & 0x3f) | 0x80;
  String h(int i) => b[i].toRadixString(16).padLeft(2, '0');
  return '${h(0)}${h(1)}${h(2)}${h(3)}-${h(4)}${h(5)}-${h(6)}${h(7)}-${h(8)}${h(9)}-'
      '${h(10)}${h(11)}${h(12)}${h(13)}${h(14)}${h(15)}';
}

/// Нарезка кадра на BLE-пакеты: первый [1][длина:4][данные], остальные [0][данные].
class Chunker {
  static const int maxFrame = 1024 * 1024;

  static List<Uint8List> split(Uint8List frame, int chunkSize) {
    final size = chunkSize < 20 ? 20 : chunkSize;
    final list = <Uint8List>[];
    final firstData = frame.length < size - 5 ? frame.length : size - 5;
    final first = Uint8List(5 + firstData);
    first[0] = 1;
    ByteData.sublistView(first).setInt32(1, frame.length, Endian.big);
    first.setRange(5, 5 + firstData, frame);
    list.add(first);
    var offset = firstData;
    while (offset < frame.length) {
      final n = (frame.length - offset) < size - 1 ? frame.length - offset : size - 1;
      final c = Uint8List(1 + n);
      c[0] = 0;
      c.setRange(1, 1 + n, frame, offset);
      list.add(c);
      offset += n;
    }
    return list;
  }
}

class ChunkAssembler {
  Uint8List? _buf;
  int _filled = 0;

  Uint8List? feed(List<int> chunk) {
    if (chunk.isEmpty) return null;
    if (chunk[0] == 1) {
      if (chunk.length < 5) throw const FormatException('Короткий пакет');
      final total = ByteData.sublistView(Uint8List.fromList(chunk.sublist(1, 5))).getInt32(0, Endian.big);
      if (total <= 0 || total > Chunker.maxFrame) throw const FormatException('Недопустимая длина');
      _buf = Uint8List(total);
      _filled = 0;
      _append(chunk.sublist(5));
    } else if (chunk[0] == 0) {
      if (_buf == null) throw const FormatException('Продолжение без начала');
      _append(chunk.sublist(1));
    } else {
      throw const FormatException('Неизвестный пакет');
    }
    final b = _buf;
    if (b != null && _filled == b.length) {
      _buf = null;
      _filled = 0;
      return b;
    }
    return null;
  }

  void _append(List<int> d) {
    final b = _buf;
    if (b == null || _filled + d.length > b.length) {
      _buf = null;
      throw const FormatException('Переполнение кадра');
    }
    b.setRange(_filled, _filled + d.length, d);
    _filled += d.length;
  }
}
