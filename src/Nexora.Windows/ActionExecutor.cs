using System.Diagnostics;
using Nexora.Core.Actions;

namespace Nexora.Windows;

public sealed record ExecResult(bool Success, string Message);

/// <summary>
/// Выполняет ТОЛЬКО проверенные действия из библиотеки: повторная валидация, подтверждение опасных операций,
/// один запуск за раз, остановка при первой ошибке.
/// </summary>
public sealed class ActionExecutor
{
    private readonly InputInjector _input;
    private readonly SystemControl _sys;
    private readonly AppLauncher _apps;
    private readonly Func<ActionDefinition, DangerLevel, Task<bool>> _confirm;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Func<string, bool>? _scriptAllowed;

    public ActionExecutor(InputInjector input, SystemControl sys, AppLauncher apps,
        Func<ActionDefinition, DangerLevel, Task<bool>> confirm, Func<string, bool>? scriptAllowed = null)
    {
        _scriptAllowed = scriptAllowed;
        _input = input;
        _sys = sys;
        _apps = apps;
        _confirm = confirm;
    }

    /// <summary>(название действия, успех, сообщение)</summary>
    public event Action<string, bool, string>? Completed;

    /// <summary>Выключение/перезагрузка запланированы: (вид, секунд до выполнения). Можно отменить через AbortShutdown.</summary>
    public event Action<string, int>? ShutdownScheduled;

    public async Task<ExecResult> RunAsync(ActionDefinition action, CancellationToken ct = default)
    {
        var v = ActionValidator.Validate(action);
        if (!v.IsValid)
            return Done(action, false, "Действие содержит ошибки: " + v.Errors[0].Message);

        if (v.RequiresConfirmation)
        {
            bool ok;
            try { ok = await _confirm(action, v.MaxDanger).ConfigureAwait(false); }
            catch { ok = false; }
            if (!ok) return Done(action, false, "Отменено пользователем.");
        }

        if (!await _gate.WaitAsync(0, CancellationToken.None).ConfigureAwait(false))
            return Done(action, false, "Другое действие ещё выполняется.");

        try
        {
            for (int i = 0; i < action.Steps.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var step = action.Steps[i];
                try { await Task.Run(() => ExecuteStep(step), ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    return Done(action, false, $"Шаг {i + 1} ({OperationLabels.Get(step.Operation)}): {ex.Message}");
                }
                if (step.DelayAfterMs > 0)
                    await Task.Delay(step.DelayAfterMs, ct).ConfigureAwait(false);
            }
            return Done(action, true, "Выполнено");
        }
        catch (OperationCanceledException)
        {
            return Done(action, false, "Остановлено.");
        }
        finally { _gate.Release(); }
    }

    private ExecResult Done(ActionDefinition a, bool ok, string message)
    {
        try { Completed?.Invoke(a.Name, ok, message); } catch { }
        return new ExecResult(ok, message);
    }

    private static string P(ActionStep s, string key) => s.Parameters.TryGetValue(key, out var v) ? v : "";
    private static string? Opt(ActionStep s, string key) => string.IsNullOrWhiteSpace(P(s, key)) ? null : P(s, key);

    private void ExecuteStep(ActionStep s)
    {
        switch (s.Operation)
        {
            case OperationType.OpenApp: _apps.Open(P(s, "name"), Opt(s, "args")); break;
            case OperationType.CloseApp:
                if (_apps.Close(P(s, "name")) == 0) throw new InvalidOperationException("Приложение не запущено.");
                break;
            case OperationType.RestartApp: _apps.Restart(P(s, "name")); break;
            case OperationType.RunExe:
            {
                var path = P(s, "path");
                if (!File.Exists(path)) throw new FileNotFoundException("Файл не найден: " + path);
                Process.Start(new ProcessStartInfo(path)
                {
                    UseShellExecute = true,
                    Arguments = P(s, "args"),
                    WorkingDirectory = Path.GetDirectoryName(path) ?? ""
                });
                break;
            }
            case OperationType.LaunchSteamGame: _apps.OpenSteamGame(int.Parse(P(s, "appId"))); break;
            case OperationType.LaunchEpicGame: _apps.OpenEpicGame(P(s, "appName")); break;

            case OperationType.OpenUrl: _apps.OpenUrl(P(s, "url"), Opt(s, "browser")); break;
            case OperationType.OpenUrls:
                foreach (var u in P(s, "urls").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    _apps.OpenUrl(u, Opt(s, "browser"));
                    Thread.Sleep(400);
                }
                break;

            case OperationType.LockPc: _sys.Lock(); break;
            case OperationType.Sleep: _sys.Sleep(); break;
            case OperationType.SignOut: _sys.SignOut(); break;
            case OperationType.Shutdown: _sys.Shutdown(10); ShutdownScheduled?.Invoke("shutdown", 10); break;
            case OperationType.Restart: _sys.Restart(10); ShutdownScheduled?.Invoke("restart", 10); break;
            case OperationType.CancelShutdown: _sys.AbortShutdown(); break;
            case OperationType.SetBrightness:
                if (!_sys.SetBrightness(int.Parse(P(s, "level"))))
                    throw new InvalidOperationException("Регулировка яркости недоступна на этом экране (обычно работает только на ноутбуках).");
                break;
            case OperationType.SetVolume: _sys.SetVolume(int.Parse(P(s, "level"))); break;
            case OperationType.ToggleMute: _sys.ToggleMute(); break;
            case OperationType.Screenshot: _sys.Screenshot(); break;
            case OperationType.OpenExplorer: _sys.OpenExplorer(Opt(s, "path")); break;
            case OperationType.OpenTaskManager: _sys.OpenTaskManager(); break;

            case OperationType.MediaPlayPause: _input.MediaKey("playpause"); break;
            case OperationType.MediaNext: _input.MediaKey("next"); break;
            case OperationType.MediaPrevious: _input.MediaKey("prev"); break;

            case OperationType.MouseMove: _input.MoveTo(int.Parse(P(s, "x")), int.Parse(P(s, "y"))); break;
            case OperationType.MouseClick:
                _input.Click(P(s, "button"), Opt(s, "count") is { } c ? int.Parse(c) : 1);
                break;
            case OperationType.MouseScroll: _input.Scroll(int.Parse(P(s, "amount"))); break;

            case OperationType.TypeText: _input.TypeText(P(s, "text")); break;
            case OperationType.KeyPress: _input.KeyPress(P(s, "key")); break;
            case OperationType.KeyCombo: _input.KeyCombo(P(s, "keys")); break;

            case OperationType.RunScript:
                if (_scriptAllowed != null && !_scriptAllowed(P(s, "path")))
                    throw new InvalidOperationException("Скрипт не разрешён: добавьте его в Настройки → Безопасность → Разрешённые скрипты.");
                RunScript(P(s, "path"), Opt(s, "args"));
                break;
            case OperationType.PowerShell: RunPowerShell(P(s, "script")); break;

            default: throw new NotSupportedException("Операция не поддерживается.");
        }
    }

    private static void RunScript(string path, string? args)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Скрипт не найден: " + path);
        var psi = new ProcessStartInfo { UseShellExecute = false, CreateNoWindow = true };
        if (path.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
        {
            psi.FileName = "powershell.exe";
            foreach (var a in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", path }) psi.ArgumentList.Add(a);
        }
        else
        {
            psi.FileName = "cmd.exe";
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add(path);
        }
        if (!string.IsNullOrWhiteSpace(args)) psi.ArgumentList.Add(args);
        WaitOk(psi);
    }

    private static void RunPowerShell(string script)
    {
        var psi = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", script })
            psi.ArgumentList.Add(a);
        WaitOk(psi);
    }

    private static void WaitOk(ProcessStartInfo psi)
    {
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить процесс.");
        if (!p.WaitForExit(60_000))
        {
            try { p.Kill(); } catch { }
            throw new TimeoutException("Команда выполнялась дольше 60 секунд и была остановлена.");
        }
        if (p.ExitCode != 0) throw new InvalidOperationException($"Команда завершилась с кодом {p.ExitCode}.");
    }
}
