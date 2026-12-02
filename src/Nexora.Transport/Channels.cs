using System.Buffers.Binary;
using System.Net.Sockets;
using System.Threading.Channels;

namespace Nexora.Transport;

/// <summary>Двусторонний канал целых кадров (поверх TCP, Bluetooth LE или памяти для тестов).</summary>
public interface IFrameChannel : IAsyncDisposable
{
    string TransportName { get; }
    string Description { get; }
    Task SendAsync(byte[] frame, CancellationToken ct = default);
    /// <summary>Следующий кадр или null, если канал закрыт.</summary>
    Task<byte[]?> ReceiveAsync(CancellationToken ct = default);
}

public sealed class TcpFrameChannel : IFrameChannel
{
    public const int MaxFrame = 1024 * 1024;

    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public TcpFrameChannel(TcpClient client)
    {
        _client = client;
        _client.NoDelay = true;
        _stream = client.GetStream();
        Description = client.Client.RemoteEndPoint?.ToString() ?? "tcp";
    }

    public string TransportName => "Wi-Fi";
    public string Description { get; }

    public async Task SendAsync(byte[] frame, CancellationToken ct = default)
    {
        if (frame.Length == 0 || frame.Length > MaxFrame) throw new InvalidDataException("Недопустимый размер кадра.");
        var buf = new byte[4 + frame.Length];
        BinaryPrimitives.WriteInt32BigEndian(buf, frame.Length);
        frame.CopyTo(buf, 4);
        await _sendLock.WaitAsync(ct).ConfigureAwait(false);
        try { await _stream.WriteAsync(buf, ct).ConfigureAwait(false); }
        finally { _sendLock.Release(); }
    }

    public async Task<byte[]?> ReceiveAsync(CancellationToken ct = default)
    {
        try
        {
            var header = new byte[4];
            await _stream.ReadExactlyAsync(header, ct).ConfigureAwait(false);
            int len = BinaryPrimitives.ReadInt32BigEndian(header);
            if (len <= 0 || len > MaxFrame) return null;
            var data = new byte[len];
            await _stream.ReadExactlyAsync(data, ct).ConfigureAwait(false);
            return data;
        }
        catch (EndOfStreamException) { return null; }
        catch (IOException) { return null; }
        catch (SocketException) { return null; }
        catch (ObjectDisposedException) { return null; }
    }

    public ValueTask DisposeAsync()
    {
        _client.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>Пара связанных каналов в памяти — для тестов без сети.</summary>
public sealed class MemoryFrameChannel : IFrameChannel
{
    private readonly Channel<byte[]> _in;
    private readonly Channel<byte[]> _out;

    private MemoryFrameChannel(string name, Channel<byte[]> input, Channel<byte[]> output)
    {
        Description = name;
        _in = input;
        _out = output;
    }

    public static (MemoryFrameChannel A, MemoryFrameChannel B) CreatePair()
    {
        var ab = Channel.CreateUnbounded<byte[]>();
        var ba = Channel.CreateUnbounded<byte[]>();
        return (new MemoryFrameChannel("A", ba, ab), new MemoryFrameChannel("B", ab, ba));
    }

    public string TransportName => "Memory";
    public string Description { get; }

    public Task SendAsync(byte[] frame, CancellationToken ct = default)
    {
        if (!_out.Writer.TryWrite((byte[])frame.Clone())) throw new IOException("Канал закрыт.");
        return Task.CompletedTask;
    }

    public async Task<byte[]?> ReceiveAsync(CancellationToken ct = default)
    {
        while (await _in.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
            if (_in.Reader.TryRead(out var f)) return f;
        return null;
    }

    public ValueTask DisposeAsync()
    {
        _out.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }
}

/// <summary>Нарезка кадра на BLE-пакеты: первый [1][длина:4][данные], остальные [0][данные].</summary>
public static class ChunkCodec
{
    public const int MaxFrame = 1024 * 1024;

    public static List<byte[]> Split(byte[] frame, int chunkSize)
    {
        if (chunkSize < 8) throw new ArgumentOutOfRangeException(nameof(chunkSize));
        var list = new List<byte[]>();

        int firstData = Math.Min(frame.Length, chunkSize - 5);
        var first = new byte[5 + firstData];
        first[0] = 1;
        BinaryPrimitives.WriteInt32BigEndian(first.AsSpan(1, 4), frame.Length);
        Array.Copy(frame, 0, first, 5, firstData);
        list.Add(first);

        int offset = firstData;
        while (offset < frame.Length)
        {
            int n = Math.Min(frame.Length - offset, chunkSize - 1);
            var c = new byte[1 + n];
            c[0] = 0;
            Array.Copy(frame, offset, c, 1, n);
            list.Add(c);
            offset += n;
        }
        return list;
    }
}

public sealed class ChunkAssembler
{
    private byte[]? _buf;
    private int _filled;

    /// <summary>Возвращает готовый кадр, когда собраны все части, иначе null. Бросает InvalidDataException при мусоре.</summary>
    public byte[]? Feed(ReadOnlySpan<byte> chunk)
    {
        if (chunk.Length == 0) return null;

        if (chunk[0] == 1)
        {
            if (chunk.Length < 5) throw new InvalidDataException("Короткий начальный пакет.");
            int total = BinaryPrimitives.ReadInt32BigEndian(chunk.Slice(1, 4));
            if (total <= 0 || total > ChunkCodec.MaxFrame) throw new InvalidDataException("Недопустимая длина кадра.");
            _buf = new byte[total];
            _filled = 0;
            Append(chunk[5..]);
        }
        else if (chunk[0] == 0)
        {
            if (_buf == null) throw new InvalidDataException("Продолжение без начала.");
            Append(chunk[1..]);
        }
        else throw new InvalidDataException("Неизвестный тип пакета.");

        if (_buf != null && _filled == _buf.Length)
        {
            var result = _buf;
            _buf = null;
            _filled = 0;
            return result;
        }
        return null;
    }

    private void Append(ReadOnlySpan<byte> data)
    {
        if (_buf == null || _filled + data.Length > _buf.Length)
        {
            _buf = null;
            throw new InvalidDataException("Переполнение кадра.");
        }
        data.CopyTo(_buf.AsSpan(_filled));
        _filled += data.Length;
    }
}

/// <summary>Канал кадров поверх BLE-пакетов. Конкретная отправка пакета подставляется платформой (Windows GATT).</summary>
public sealed class BleFrameChannel : IFrameChannel
{
    private readonly Func<byte[], CancellationToken, Task> _sendChunk;
    private readonly Func<int> _chunkSize;
    private readonly ChunkAssembler _assembler = new();
    private readonly Channel<byte[]> _rx = Channel.CreateUnbounded<byte[]>();
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public BleFrameChannel(string description, Func<byte[], CancellationToken, Task> sendChunk, Func<int> chunkSize)
    {
        Description = description;
        _sendChunk = sendChunk;
        _chunkSize = chunkSize;
    }

    public string TransportName => "Bluetooth";
    public string Description { get; }

    public void OnChunkReceived(byte[] chunk)
    {
        try
        {
            var frame = _assembler.Feed(chunk);
            if (frame != null) _rx.Writer.TryWrite(frame);
        }
        catch (InvalidDataException)
        {
            _rx.Writer.TryComplete();
        }
    }

    public void Complete() => _rx.Writer.TryComplete();

    public async Task SendAsync(byte[] frame, CancellationToken ct = default)
    {
        await _sendLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            foreach (var chunk in ChunkCodec.Split(frame, Math.Max(20, _chunkSize())))
                await _sendChunk(chunk, ct).ConfigureAwait(false);
        }
        finally { _sendLock.Release(); }
    }

    public async Task<byte[]?> ReceiveAsync(CancellationToken ct = default)
    {
        while (await _rx.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
            if (_rx.Reader.TryRead(out var f)) return f;
        return null;
    }

    public ValueTask DisposeAsync()
    {
        Complete();
        return ValueTask.CompletedTask;
    }
}
