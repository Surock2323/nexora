import 'dart:convert';
import 'dart:typed_data';
import 'package:flutter/material.dart';

const Map<String, String> iconEmoji = {
  'bolt': '⚡', 'gamepad': '🎮', 'music': '🎵', 'globe': '🌐', 'power': '⏻',
  'lock': '🔒', 'camera': '📷', 'folder': '📁', 'keyboard': '⌨', 'mouse': '🖱',
  'work': '💼', 'play': '▶', 'volume': '🔊', 'rocket': '🚀', 'screen': '🖥',
  'moon': '🌙', 'star': '⭐', 'chat': '💬',
};

String emojiFor(String key) => iconEmoji[key] ?? iconEmoji['bolt']!;

Color colorFromHex(String hex, {Color fallback = const Color(0xFF6A35FF)}) {
  final h = hex.replaceFirst('#', '');
  if (h.length != 6) return fallback;
  final v = int.tryParse(h, radix: 16);
  return v == null ? fallback : Color(0xFF000000 | v);
}

class PanelCellModel {
  PanelCellModel({required this.index, required this.actionId, required this.label,
      required this.icon, required this.color, required this.confirm});

  final int index;
  final String actionId;
  final String label;
  final String icon;
  final String color;
  final bool confirm;

  factory PanelCellModel.fromJson(Map<String, dynamic> m) => PanelCellModel(
        index: (m['index'] as num?)?.toInt() ?? 0,
        actionId: m['actionId']?.toString() ?? '',
        label: m['label']?.toString() ?? '',
        icon: m['icon']?.toString() ?? 'bolt',
        color: m['color']?.toString() ?? '#6A35FF',
        confirm: m['confirm'] == true,
      );
}

class PanelPageModel {
  PanelPageModel(this.title, this.cells);
  final String title;
  final List<PanelCellModel> cells;

  PanelCellModel? cellAt(int index) {
    for (final c in cells) {
      if (c.index == index) return c;
    }
    return null;
  }
}

class PanelModel {
  PanelModel(this.id, this.name, this.columns, this.rows, this.pages);
  final String id;
  final String name;
  final int columns;
  final int rows;
  final List<PanelPageModel> pages;

  factory PanelModel.fromJson(Map<String, dynamic> m) => PanelModel(
        m['id']?.toString() ?? '',
        m['name']?.toString() ?? 'Панель',
        (m['columns'] as num?)?.toInt() ?? 3,
        (m['rows'] as num?)?.toInt() ?? 2,
        ((m['pages'] as List?) ?? [])
            .map((p) => PanelPageModel(
                  (p as Map<String, dynamic>)['title']?.toString() ?? '',
                  ((p['cells'] as List?) ?? [])
                      .map((c) => PanelCellModel.fromJson(c as Map<String, dynamic>))
                      .toList(),
                ))
            .toList(),
      );
}

class MediaModel {
  MediaModel({this.available = false, this.title = '', this.artist = '', this.playing = false,
      this.cover, this.volume = 0, this.muted = false, this.brightness});

  final bool available;
  final String title;
  final String artist;
  final bool playing;
  final Uint8List? cover;
  final int volume;
  final bool muted;
  final int? brightness; // null — яркость недоступна (не ноутбук)

  factory MediaModel.fromJson(Map<String, dynamic> m) {
    Uint8List? cover;
    final c = m['cover'];
    if (c is String && c.isNotEmpty) {
      try {
        cover = base64Decode(c);
      } catch (_) {}
    }
    return MediaModel(
      available: m['available'] == true,
      title: m['title']?.toString() ?? '',
      artist: m['artist']?.toString() ?? '',
      playing: m['playing'] == true,
      cover: cover,
      volume: (m['volume'] as num?)?.toInt() ?? 0,
      muted: m['muted'] == true,
      brightness: (m['brightness'] as num?)?.toInt(),
    );
  }
}

class DiskModel {
  DiskModel(this.name, this.totalGb, this.freeGb);
  final String name;
  final int totalGb;
  final int freeGb;
}

class StatsModel {
  StatsModel(this.cpu, this.ram, this.ramTotalMb, this.disks, this.battery, this.charging, this.temp);
  final int cpu;
  final int ram;
  final int ramTotalMb;
  final List<DiskModel> disks;
  final int? battery;
  final bool? charging;
  final int? temp;

  factory StatsModel.fromJson(Map<String, dynamic> m) => StatsModel(
        (m['cpu'] as num?)?.toInt() ?? 0,
        (m['ram'] as num?)?.toInt() ?? 0,
        (m['ramTotalMb'] as num?)?.toInt() ?? 0,
        ((m['disks'] as List?) ?? [])
            .map((d) => DiskModel(
                  (d as Map<String, dynamic>)['name']?.toString() ?? '',
                  (d['totalGb'] as num?)?.toInt() ?? 0,
                  (d['freeGb'] as num?)?.toInt() ?? 0,
                ))
            .toList(),
        (m['battery'] as num?)?.toInt(),
        m['charging'] as bool?,
        (m['temp'] as num?)?.toInt(),
      );
}

class NotificationModel {
  NotificationModel(this.category, this.priority, this.title, this.body, this.ts);
  final String category;
  final int priority;
  final String title;
  final String body;
  final int ts;

  factory NotificationModel.fromJson(Map<String, dynamic> m) => NotificationModel(
        m['category']?.toString() ?? '',
        (m['priority'] as num?)?.toInt() ?? 0,
        m['title']?.toString() ?? '',
        m['body']?.toString() ?? '',
        (m['ts'] as num?)?.toInt() ?? DateTime.now().millisecondsSinceEpoch,
      );

  Map<String, dynamic> toJson() =>
      {'category': category, 'priority': priority, 'title': title, 'body': body, 'ts': ts};
}

class KnownPc {
  KnownPc({required this.name, required this.keyB64, this.host, this.port, this.bleId});
  String name;
  final String keyB64;
  String? host;
  int? port;
  String? bleId;

  Map<String, dynamic> toJson() => {'name': name, 'key': keyB64, 'host': host, 'port': port, 'ble': bleId};

  factory KnownPc.fromJson(Map<String, dynamic> m) => KnownPc(
        name: m['name']?.toString() ?? 'ПК',
        keyB64: m['key']?.toString() ?? '',
        host: m['host'] as String?,
        port: (m['port'] as num?)?.toInt(),
        bleId: m['ble'] as String?,
      );
}
