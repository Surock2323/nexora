import 'dart:async';
import 'package:speech_to_text/speech_to_text.dart';

/// Голосовой ввод через системное распознавание речи телефона.
class VoiceInput {
  static final SpeechToText _stt = SpeechToText();

  /// Слушает одну фразу и возвращает распознанный текст (null — не расслышал или нет доступа).
  static Future<String?> listenOnce(String localeId, {Duration listenFor = const Duration(seconds: 15)}) async {
    final ok = await _stt.initialize();
    if (!ok) return null;
    final c = Completer<String?>();
    await _stt.listen(
      onResult: (r) {
        if (r.finalResult && !c.isCompleted) c.complete(r.recognizedWords);
      },
      localeId: localeId,
      listenFor: listenFor,
      pauseFor: const Duration(seconds: 3),
    );
    return c.future.timeout(listenFor + const Duration(seconds: 5), onTimeout: () {
      _stt.stop();
      return null;
    });
  }

  static Future<void> stop() => _stt.stop();
}
