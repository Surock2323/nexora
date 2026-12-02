using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Nexora.Security;

public enum Role { Initiator = 1, Responder = 2 }

public sealed class ReplayDetectedException : Exception
{
    public ReplayDetectedException() : base("Повторное или устаревшее сообщение отклонено.") { }
}

/// <summary>
/// Шифрованный канал AES-256-GCM. Формат кадра: counter(8, big-endian) | ciphertext | tag(16).
/// Nonce = [направление][3 нуля][counter]. Счётчик строго возрастает, повторы отклоняются.
/// </summary>
public sealed class SecureChannel : IDisposable
{
    private const int TagSize = 16;
    private const int HeaderSize = 8;

    private readonly AesGcm _send;
    private readonly AesGcm _recv;
    private readonly byte _sendDir;
    private readonly byte _recvDir;
    private readonly object _lock = new();
    private long _sendCounter;
    private long _lastRecv = -1;

    internal SecureChannel(Role role, byte[] sendKey, byte[] recvKey)
    {
        _send = new AesGcm(sendKey, TagSize);
        _recv = new AesGcm(recvKey, TagSize);
        _sendDir = (byte)role;
        _recvDir = role == Role.Initiator ? (byte)Role.Responder : (byte)Role.Initiator;
    }

    public byte[] Encrypt(ReadOnlySpan<byte> plaintext)
    {
        lock (_lock)
        {
            long counter = _sendCounter++;
            var frame = new byte[HeaderSize + plaintext.Length + TagSize];
            BinaryPrimitives.WriteInt64BigEndian(frame.AsSpan(0, HeaderSize), counter);

            Span<byte> nonce = stackalloc byte[12];
            Span<byte> aad = stackalloc byte[9];
            FillNonce(nonce, _sendDir, counter);
            FillAad(aad, _sendDir, counter);

            var ct = frame.AsSpan(HeaderSize, plaintext.Length);
            var tag = frame.AsSpan(HeaderSize + plaintext.Length, TagSize);
            _send.Encrypt(nonce, plaintext, ct, tag, aad);
            return frame;
        }
    }

    public byte[] Decrypt(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < HeaderSize + TagSize)
            throw new CryptographicException("Кадр слишком короткий.");

        long counter = BinaryPrimitives.ReadInt64BigEndian(frame[..HeaderSize]);
        int ctLen = frame.Length - HeaderSize - TagSize;

        lock (_lock)
        {
            if (counter <= _lastRecv) throw new ReplayDetectedException();

            Span<byte> nonce = stackalloc byte[12];
            Span<byte> aad = stackalloc byte[9];
            FillNonce(nonce, _recvDir, counter);
            FillAad(aad, _recvDir, counter);

            var plaintext = new byte[ctLen];
            _recv.Decrypt(nonce, frame.Slice(HeaderSize, ctLen), frame.Slice(HeaderSize + ctLen, TagSize), plaintext, aad);

            _lastRecv = counter; // обновляем только после успешной проверки подписи
            return plaintext;
        }
    }

    private static void FillNonce(Span<byte> nonce, byte dir, long counter)
    {
        nonce.Clear();
        nonce[0] = dir;
        BinaryPrimitives.WriteInt64BigEndian(nonce.Slice(4, 8), counter);
    }

    private static void FillAad(Span<byte> aad, byte dir, long counter)
    {
        aad[0] = dir;
        BinaryPrimitives.WriteInt64BigEndian(aad.Slice(1, 8), counter);
    }

    public void Dispose()
    {
        _send.Dispose();
        _recv.Dispose();
    }
}
