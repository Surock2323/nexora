using System.Text.Json;

namespace Nexora.Core.Protocol;

public enum MessageType
{
    Hello, Ping, Pong,
    PairRequest, PairConfirm, PairAccepted, PairRejected, Revoke,
    PanelSync, ActionRun, ActionResult,
    TouchMove, TouchClick, TouchScroll, TouchDrag,
    KeyEvent, TextInput,
    MediaState, MediaCommand,
    Notification, SystemStats,
    AiRequest, AiResult,
    PanelSwitch,
    VoiceCommand, VoiceResult
}

public sealed class Envelope
{
    public const int CurrentVersion = 1;
    public const int MaxBytes = 256 * 1024;

    public int V { get; set; } = CurrentVersion;
    public MessageType Type { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public long Ts { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public JsonElement Payload { get; set; }

    public static byte[] Create(MessageType type, object? payload = null)
    {
        var env = new Envelope
        {
            Type = type,
            Payload = JsonSerializer.SerializeToElement(payload ?? new { }, NexoraJson.Options)
        };
        return JsonSerializer.SerializeToUtf8Bytes(env, NexoraJson.Options);
    }

    public static Envelope Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0 || data.Length > MaxBytes)
            throw new InvalidDataException("Недопустимый размер сообщения.");
        Envelope env;
        try
        {
            env = JsonSerializer.Deserialize<Envelope>(data, NexoraJson.Options)
                  ?? throw new InvalidDataException("Пустое сообщение.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Некорректное сообщение.", ex);
        }
        if (env.V != CurrentVersion) throw new InvalidDataException("Неподдерживаемая версия протокола.");
        if (!Enum.IsDefined(env.Type)) throw new InvalidDataException("Неизвестный тип сообщения.");
        return env;
    }

    public T? ReadPayload<T>() => Payload.Deserialize<T>(NexoraJson.Options);
}
