using System.Speech.Recognition;
using System.Threading;
using Nexora.AI;
using Nexora.Core.Actions;

namespace Nexora.Desktop.Services;

/// <summary>
/// Голосовое управление на ПК: «NEXORA, открой настройки», «NEXORA, громкость 40», «NEXORA, создай кнопку …».
/// Режимы микрофона: off / ptt (по горячей клавише Ctrl+Alt+N или кнопке) / always (слово активации).
/// </summary>
public sealed class VoiceController : IDisposable
{
    private SpeechRecognitionEngine? _engine;
    private int _busy;

    public event Action<string>? NavigateRequested;
    public event Action<string>? StatusChanged;

    public void ApplyMicMode()
    {
        Stop();
        var s = AppServices.Settings;
        if (s.VoiceEnabled && s.MicMode == "always") StartAlways();
    }

    private void StartAlways()
    {
        try
        {
            var info = SpeechRecognitionEngine.InstalledRecognizers()
                .FirstOrDefault(r => r.Culture.Name.Equals(AppServices.Settings.VoiceCulture, StringComparison.OrdinalIgnoreCase))
                ?? SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault();
            if (info == null) { Log.Write("Голос: нет установленных языков распознавания."); return; }

            var engine = new SpeechRecognitionEngine(info);
            engine.SetInputToDefaultAudioDevice();
            engine.LoadGrammar(new DictationGrammar());
            engine.SpeechRecognized += (_, e) =>
            {
                if (e.Result.Confidence < 0.5f) return;
                var rest = VoiceCommands.StripWakeWord(e.Result.Text);
                if (rest != null) _ = HandleAsync(rest, true);
            };
            engine.RecognizeAsync(RecognizeMode.Multiple);
            _engine = engine;
            Log.Write("Голос: постоянное прослушивание включено.");
        }
        catch (Exception ex)
        {
            Log.Write("Голос: не удалось включить прослушивание: " + ex.Message);
            _engine = null;
        }
    }

    public void Stop()
    {
        var e = _engine;
        _engine = null;
        if (e == null) return;
        try { e.RecognizeAsyncCancel(); } catch { }
        Task.Run(e.Dispose);
    }

    /// <summary>Одна фраза: слушаем и выполняем (слово активации необязательно).</summary>
    public async Task ListenOnceAndHandleAsync()
    {
        if (!AppServices.Settings.VoiceEnabled || AppServices.Settings.MicMode == "off") return;
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            Notify("Слушаю…");
            var text = await VoiceService.ListenOnceAsync(AppServices.Settings.VoiceCulture);
            if (string.IsNullOrWhiteSpace(text)) Notify("Ничего не расслышал.");
            else await HandleAsync(text, false);
        }
        catch (Exception ex) { Notify(ex.Message); }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    private void Notify(string text)
    {
        try { StatusChanged?.Invoke(text); } catch { }
    }

    private void Reply(string text)
    {
        Notify(text);
        if (AppServices.Settings.SpeakReplies) VoiceService.Speak(text);
    }

    private async Task HandleAsync(string phrase, bool wakeAlreadyStripped)
    {
        try
        {
            var text = wakeAlreadyStripped ? phrase : (VoiceCommands.StripWakeWord(phrase) ?? phrase);
            if (text.Length == 0) { Reply("Слушаю"); return; }
            Log.Write("Голос: «" + text + "»");

            var nav = VoiceCommands.NavigationTarget(text);
            if (nav != null)
            {
                NavigateRequested?.Invoke(nav);
                Reply("Открываю");
                return;
            }

            if (VoiceCommands.IsCreateRequest(text))
            {
                var r = await AppServices.AI.CreateActionDraftAsync(text);
                try { AppServices.AiHistory.Add(text, r.Ok, r.RawContent, r.Error); } catch { }
                AppServices.Router.RaiseAiDraft(text, r);
                Reply(r.Ok ? "Черновик готов. Проверьте его в AI Studio." : (r.Error ?? "Не получилось создать действие."));
                return;
            }

            var action = VoiceCommands.Parse(text);
            if (action != null)
            {
                var res = await AppServices.Executor.RunAsync(action);
                Reply(res.Success ? "Готово" : res.Message);
                return;
            }

            Reply("Не понял команду.");
        }
        catch (Exception ex)
        {
            Log.Write("Голос: ошибка обработки: " + ex.Message);
        }
    }

    public void Dispose() => Stop();
}
