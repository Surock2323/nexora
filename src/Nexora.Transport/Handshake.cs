using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nexora.Core.Protocol;
using Nexora.Security;

namespace Nexora.Transport;

public sealed record PairingRequest(string DeviceName, byte[] PublicKey, string Code);

public sealed class PeerOptions
{
    public required DeviceKeyPair Keys { get; init; }
    public required string LocalName { get; init; }
    /// <summary>Знаем ли мы этот открытый ключ (устройство уже сопряжено и не отозвано).</summary>
    public required Func<byte[], bool> IsTrusted { get; init; }
    /// <summary>Решение пользователя на этом устройстве при первом подключении (показывается код сверки).</summary>
    public required Func<PairingRequest, Task<bool>> ConfirmPairing { get; init; }
    public TimeSpan PairingTimeout { get; init; } = TimeSpan.FromMinutes(2);
}

public sealed class HandshakeResult
{
    public PeerSession? Session { get; init; }
    public bool NewlyPaired { get; init; }
    public string? Error { get; init; }
    public static HandshakeResult Fail(string error) => new() { Error = error };
}

/// <summary>
/// Рукопожатие: Hello (открытый ключ + nonce) → общий ключ сессии → обмен решениями PairConfirm (уже зашифрованно).
/// Сессия открывается, только если оба устройства согласны.
/// </summary>
public static class Handshake
{
    public static async Task<HandshakeResult> RunAsync(IFrameChannel ch, Role role, PeerOptions o, CancellationToken ct = default)
    {
        byte[] myNonce = RandomNumberGenerator.GetBytes(32);
        byte[] hello = BuildHello(myNonce, o.Keys.PublicKey, o.LocalName);

        byte[]? peerHelloBytes;
        if (role == Role.Initiator)
        {
            await ch.SendAsync(hello, ct).ConfigureAwait(false);
            peerHelloBytes = await ReceiveWithTimeout(ch, TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
        }
        else
        {
            peerHelloBytes = await ReceiveWithTimeout(ch, TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
            if (peerHelloBytes != null) await ch.SendAsync(hello, ct).ConfigureAwait(false);
        }
        if (peerHelloBytes == null) return HandshakeResult.Fail("Нет ответа при рукопожатии.");
        if (!TryParseHello(peerHelloBytes, out var peerNonce, out var peerPub, out var peerName))
            return HandshakeResult.Fail("Некорректное приветствие.");

        byte[] initNonce = role == Role.Initiator ? myNonce : peerNonce;
        byte[] respNonce = role == Role.Initiator ? peerNonce : myNonce;

        SecureChannel sc;
        try { sc = o.Keys.Establish(peerPub, role, initNonce.Concat(respNonce).ToArray()); }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            return HandshakeResult.Fail("Некорректный ключ устройства.");
        }

        bool trusted = o.IsTrusted(peerPub);
        bool myDecision = true;
        if (!trusted)
        {
            var code = DeviceKeyPair.ComputePairingCode(o.Keys.PublicKey, peerPub);
            try { myDecision = await o.ConfirmPairing(new PairingRequest(peerName, peerPub, code)).ConfigureAwait(false); }
            catch { myDecision = false; }
        }

        await ch.SendAsync(sc.Encrypt(Envelope.Create(MessageType.PairConfirm, new { accept = myDecision })), ct).ConfigureAwait(false);

        var frame = await ReceiveWithTimeout(ch, o.PairingTimeout + TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
        if (frame == null) return HandshakeResult.Fail("Нет ответа от второго устройства.");

        Envelope env;
        try { env = Envelope.Parse(sc.Decrypt(frame)); }
        catch (Exception ex) when (ex is CryptographicException or ReplayDetectedException or InvalidDataException)
        {
            return HandshakeResult.Fail("Ключи не совпали или данные повреждены.");
        }

        bool peerAccept = env.Type == MessageType.PairConfirm
                          && env.Payload.ValueKind == JsonValueKind.Object
                          && env.Payload.TryGetProperty("accept", out var a)
                          && a.ValueKind == JsonValueKind.True;

        if (!myDecision || !peerAccept) return HandshakeResult.Fail("Подключение отклонено.");

        var session = new PeerSession(ch, sc, peerName, peerPub);
        return new HandshakeResult { Session = session, NewlyPaired = !trusted };
    }

    private static async Task<byte[]?> ReceiveWithTimeout(IFrameChannel ch, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try { return await ch.ReceiveAsync(cts.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
    }

    public static byte[] BuildHello(byte[] nonce, byte[] pub, string name)
    {
        var nameBytes = Encoding.UTF8.GetBytes(name.Length > 60 ? name[..60] : name);
        if (nameBytes.Length > 255) nameBytes = nameBytes[..255];
        using var ms = new MemoryStream();
        ms.WriteByte(0x4E); ms.WriteByte(0x58); ms.WriteByte(0x01); // "NX" + версия
        ms.Write(nonce);
        ms.WriteByte((byte)(pub.Length >> 8)); ms.WriteByte((byte)pub.Length);
        ms.Write(pub);
        ms.WriteByte((byte)nameBytes.Length);
        ms.Write(nameBytes);
        return ms.ToArray();
    }

    public static bool TryParseHello(byte[] d, out byte[] nonce, out byte[] pub, out string name)
    {
        nonce = Array.Empty<byte>(); pub = Array.Empty<byte>(); name = "";
        if (d.Length < 3 + 32 + 2 + 1 || d[0] != 0x4E || d[1] != 0x58 || d[2] != 0x01) return false;
        nonce = d[3..35];
        int pubLen = (d[35] << 8) | d[36];
        if (pubLen is < 60 or > 200 || 37 + pubLen + 1 > d.Length) return false;
        pub = d[37..(37 + pubLen)];
        int nameLen = d[37 + pubLen];
        int nameStart = 38 + pubLen;
        if (nameStart + nameLen > d.Length) return false;
        var raw = Encoding.UTF8.GetString(d, nameStart, nameLen);
        name = new string(raw.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (name.Length == 0) name = "Устройство";
        return true;
    }
}
