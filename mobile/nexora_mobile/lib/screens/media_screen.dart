import 'package:flutter/material.dart';
import '../state/app_state.dart';

class MediaScreen extends StatefulWidget {
  const MediaScreen({super.key});

  @override
  State<MediaScreen> createState() => _MediaScreenState();
}

class _MediaScreenState extends State<MediaScreen> {
  double? _dragVolume;
  double? _dragBrightness;

  void _cmd(String cmd, [Map<String, dynamic> extra = const {}]) =>
      AppState.i.send('MediaCommand', {'cmd': cmd, ...extra});

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: AppState.i,
      builder: (context, _) {
        final m = AppState.i.media;
        final volume = _dragVolume ?? m.volume.toDouble();
        return Padding(
          padding: const EdgeInsets.all(24),
          child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
            Container(
              width: 240,
              height: 240,
              decoration: BoxDecoration(
                borderRadius: BorderRadius.circular(24),
                color: Colors.white10,
                image: m.cover != null ? DecorationImage(image: MemoryImage(m.cover!), fit: BoxFit.cover) : null,
              ),
              child: m.cover == null ? const Icon(Icons.music_note, size: 80, color: Colors.white38) : null,
            ),
            const SizedBox(height: 20),
            Text(m.available && m.title.isNotEmpty ? m.title : 'Ничего не играет',
                textAlign: TextAlign.center, style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w600)),
            const SizedBox(height: 4),
            Text(m.artist, style: const TextStyle(color: Colors.white54)),
            const SizedBox(height: 16),
            Row(mainAxisAlignment: MainAxisAlignment.center, children: [
              IconButton(iconSize: 40, icon: const Icon(Icons.skip_previous), onPressed: () => _cmd('prev')),
              const SizedBox(width: 12),
              IconButton.filled(
                iconSize: 44,
                icon: Icon(m.playing ? Icons.pause : Icons.play_arrow),
                onPressed: () => _cmd('playpause'),
              ),
              const SizedBox(width: 12),
              IconButton(iconSize: 40, icon: const Icon(Icons.skip_next), onPressed: () => _cmd('next')),
            ]),
            const SizedBox(height: 16),
            Row(children: [
              IconButton(icon: Icon(m.muted ? Icons.volume_off : Icons.volume_up), onPressed: () => _cmd('mute')),
              Expanded(
                child: Slider(
                  value: volume.clamp(0.0, 100.0).toDouble(),
                  min: 0,
                  max: 100,
                  onChanged: (v) => setState(() => _dragVolume = v),
                  onChangeEnd: (v) {
                    _cmd('volume', {'level': v.round()});
                    setState(() => _dragVolume = null);
                  },
                ),
              ),
              SizedBox(width: 36, child: Text('${volume.round()}')),
            ]),
            if (m.brightness != null)
              Row(children: [
                const Padding(padding: EdgeInsets.all(8), child: Icon(Icons.brightness_6)),
                Expanded(
                  child: Slider(
                    value: (_dragBrightness ?? m.brightness!.toDouble()).clamp(0.0, 100.0).toDouble(),
                    min: 0,
                    max: 100,
                    onChanged: (v) => setState(() => _dragBrightness = v),
                    onChangeEnd: (v) {
                      _cmd('brightness', {'level': v.round()});
                      setState(() => _dragBrightness = null);
                    },
                  ),
                ),
                SizedBox(width: 36, child: Text('${(_dragBrightness ?? m.brightness!.toDouble()).round()}')),
              ]),
          ]),
        );
      },
    );
  }
}
