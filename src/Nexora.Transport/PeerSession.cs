using System.Security.Cryptography;
using Nexora.Core.Protocol;
using Nexora.Security;

namespace Nexora.Transport;

public sealed class PeerSession : IAsyncDisposable
{
    private static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(5);
    private static readonly long TimeoutMs = 15_000;

    private readonly IFrameChannel _channel;
    private readonly SecureChannel _secure;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private long _lastRxTicks = Environment.TickCount64;
    private int _closed;

    internal PeerSession(IFrameChannel channel, SecureChannel secure, string peerName, byte[] peerPublicKey)
    {
        _channel = channel;
        _secure = secure;
        PeerName = peerName;
        PeerPublicKey = peerPublicKey;
    }

    public Guid Id { get; } = Guid.NewGuid();
    public string PeerName { get; }
    public byte[] PeerPublicKey { get; }
    public string TransportName => _channel.TransportName;
    public string Endpoint => _channel.Description;
    public DateTimeOffset ConnectedAt { get; } = DateTimeOffset.UtcNow;
    public bool IsClosed => Volatile.Read(ref _closed) == 1;

    public event Action<PeerSession, Envelope>? MessageReceived;
    public event Action<PeerSession>? Closed;

    public void Start()
    {
        _ = Task.Run(ReceiveLoop);
        _ = Task.Run(KeepAliveLoop);
    }

    public async Task SendAsync(MessageType type, object? payload = null, CancellationToken ct = default)
    {
        if (IsClosed) throw new InvalidOperationException("Сессия закрыта.");
        await _sendLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // шифруем под замком: порядок счётчиков = порядок отправки
            var frame = _secure.Encrypt(Envelope.Create(type, payload));
            await _channel.SendAsync(frame, ct).ConfigureAwait(false);
        }
        finally { _sendLock.Release(); }
    }

    private async Task ReceiveLoop()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var frame = await _channel.ReceiveAsync(_cts.Token).ConfigureAwait(false);
                if (frame == null) break;
                Volatile.Write(ref _lastRxTicks, Environment.TickCount64);

                Envelope env;
                try { env = Envelope.Parse(_secure.Decrypt(frame)); }
                catch (Exception ex) when (ex is CryptographicException or ReplayDetectedException or InvalidDataException)
                {
                    break; // подделка, повтор или мусор — разрываем соединение
                }

                if (env.Type == MessageType.Ping)
                {
                    try { await SendAsync(MessageType.Pong, null, _cts.Token).ConfigureAwait(false); } catch { break; }
                    continue;
                }
                if (env.Type == MessageType.Pong) continue;

                try { MessageReceived?.Invoke(this, env); } catch { /* ошибка обработчика не должна рвать связь */ }
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        finally { await CloseAsync().ConfigureAwait(false); }
    }

    private async Task KeepAliveLoop()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                await Task.Delay(PingInterval, _cts.Token).ConfigureAwait(false);
                if (Environment.TickCount64 - Volatile.Read(ref _lastRxTicks) > TimeoutMs)
                {
                    await CloseAsync().ConfigureAwait(false);
                    return;
                }
                try { await SendAsync(MessageType.Ping, null, _cts.Token).ConfigureAwait(false); }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException)
                {
                    await CloseAsync().ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    public async Task CloseAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 1) return;
        _cts.Cancel();
        try { await _channel.DisposeAsync().ConfigureAwait(false); } catch { }
        try { Closed?.Invoke(this); } catch { }
    }

    public ValueTask DisposeAsync() => new(CloseAsync());
}
