using System.Speech.Recognition;
using System.Speech.Synthesis;

namespace Nexora.Desktop.Services;

/// <summary>Голос на ПК через встроенное распознавание речи Windows (нужен установленный речевой язык).</summary>
public static class VoiceService
{
    public static IReadOnlyList<string> InstalledCultures()
    {
        try { return SpeechRecognitionEngine.InstalledRecognizers().Select(r => r.Culture.Name).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    public static Task<string?> ListenOnceAsync(string cultureName)
    {
        var tcs = new TaskCompletionSource<string?>();
        try
        {
            var info = SpeechRecognitionEngine.InstalledRecognizers()
                .FirstOrDefault(r => r.Culture.Name.Equals(cultureName, StringComparison.OrdinalIgnoreCase))
                ?? SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault();
            if (info == null)
                throw new InvalidOperationException("В Windows не установлен язык распознавания речи (Параметры → Время и язык → Речь).");

            var engine = new SpeechRecognitionEngine(info);
            engine.SetInputToDefaultAudioDevice();
            engine.LoadGrammar(new DictationGrammar());
            engine.InitialSilenceTimeout = TimeSpan.FromSeconds(6);
            engine.BabbleTimeout = TimeSpan.FromSeconds(10);
            engine.SpeechRecognized += (_, e) => tcs.TrySetResult(e.Result.Text);
            engine.RecognizeCompleted += (_, e) =>
            {
                if (e.Error != null) tcs.TrySetException(e.Error);
                else tcs.TrySetResult(e.Result?.Text);
                Task.Run(engine.Dispose);
            };
            engine.RecognizeAsync(RecognizeMode.Single);
        }
        catch (Exception ex)
        {
            tcs.TrySetException(ex);
        }
        return tcs.Task;
    }

    public static void Speak(string text)
    {
        try
        {
            var s = new SpeechSynthesizer();
            s.SpeakCompleted += (_, _) => s.Dispose();
            s.SpeakAsync(text);
        }
        catch { /* озвучивание необязательно */ }
    }
}
