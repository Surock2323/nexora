using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Nexora.Core.Protocol;
using Nexora.Security;

namespace Nexora.Transport;

/// <summary>Принимает входящие каналы (Wi-Fi, Bluetooth), проводит рукопожатие и хранит активные сессии.</summary>
public sealed class SessionHost
{
    private readonly PeerOptions _options;
    private readonly List<PeerSession> _sessions = new();
    private readonly object _lock = new();

    public SessionHost(PeerOptions options) => _options = options;

    public event Action<PeerSession>? SessionConnected;
    public event Action<PeerSession>? SessionClosed;
    public event Action<PeerSession, Envelope>? MessageReceived;
    /// <summary>Устройство впервые сопряжено — сохраните его открытый ключ как доверенный.</summary>
    public event Action<string, byte[]>? DevicePaired;
    public event Action<string>? Log;

    public IReadOnlyList<PeerSession> Sessions
    {
        get { lock (_lock) return _sessions.ToList(); }
    }

    public async Task HandleIncomingAsync(IFrameChannel channel, CancellationToken ct = default)
    {
        HandshakeResult r;
        try { r = await Handshake.RunAsync(channel, Role.Responder, _options, ct).ConfigureAwait(false); }
        catch (Exception ex)
        {
            Log?.Invoke("Ошибка рукопожатия: " + ex.Message);
            await channel.DisposeAsync().ConfigureAwait(false);
            return;
        }

        if (r.Session == null)
        {
            Log?.Invoke(r.Error ?? "Подключение не удалось.");
            await channel.DisposeAsync().ConfigureAwait(false);
            return;
        }

        var s = r.Session;
        lock (_lock) _sessions.Add(s);
        s.MessageReceived += (ss, e) => MessageReceived?.Invoke(ss, e);
        s.Closed += OnClosed;
        if (r.NewlyPaired) DevicePaired?.Invoke(s.PeerName, s.PeerPublicKey);
        s.Start();
        Log?.Invoke($"Подключено: {s.PeerName} ({s.TransportName})");
        SessionConnected?.Invoke(s);
    }

    private void OnClosed(PeerSession s)
    {
        lock (_lock) _sessions.Remove(s);
        Log?.Invoke($"Отключено: {s.PeerName}");
        SessionClosed?.Invoke(s);
    }

    public async Task BroadcastAsync(MessageType type, object? payload = null)
    {
        foreach (var s in Sessions)
        {
            try { await s.SendAsync(type, payload).ConfigureAwait(false); }
            catch { /* сессия закроется сама */ }
        }
    }

    /// <summary>Разрывает все сессии с этим открытым ключом (например, после отзыва доверия).</summary>
    public async Task DisconnectAsync(byte[] publicKey)
    {
        foreach (var s in Sessions.Where(x => x.PeerPublicKey.AsSpan().SequenceEqual(publicKey)))
            await s.CloseAsync().ConfigureAwait(false);
    }
}

/// <summary>TCP-сервер для подключения по Wi-Fi/LAN + UDP-ответчик для автоматического обнаружения ПК.</summary>
public sealed class LanServer : IDisposable
{
    public const int Port = 48620;
    public const int DiscoveryPort = 48621;
    public const string DiscoverRequest = "NEXORA_DISCOVER";

    private readonly SessionHost _host;
    private readonly Func<string> _nameProvider;
    private readonly CancellationTokenSource _cts = new();
    private TcpListener? _listener;

    public LanServer(SessionHost host, Func<string> nameProvider)
    {
        _host = host;
        _nameProvider = nameProvider;
    }

    public string? StartError { get; private set; }

    public bool Start()
    {
        try
        {
            _listener = new TcpListener(IPAddress.Any, Port);
            _listener.Start();
        }
        catch (SocketException ex)
        {
            StartError = $"Порт {Port} занят или заблокирован: {ex.Message}";
            return false;
        }
        _ = Task.Run(AcceptLoop);
        _ = Task.Run(DiscoveryLoop);
        return true;
    }

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener!.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
            catch (SocketException) { break; }
            catch (ObjectDisposedException) { break; }

            _ = _host.HandleIncomingAsync(new TcpFrameChannel(client), _cts.Token);
        }
    }

    private async Task DiscoveryLoop()
    {
        UdpClient udp;
        try { udp = new UdpClient(DiscoveryPort); }
        catch (SocketException) { return; }

        using (udp)
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    var r = await udp.ReceiveAsync(_cts.Token).ConfigureAwait(false);
                    if (Encoding.UTF8.GetString(r.Buffer) != DiscoverRequest) continue;
                    var reply = JsonSerializer.SerializeToUtf8Bytes(new { app = "nexora", name = _nameProvider(), port = Port, proto = 1 });
                    await udp.SendAsync(reply, reply.Length, r.RemoteEndPoint).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { break; }
                catch (SocketException) { /* игнорируем одиночные сбои */ }
                catch (ObjectDisposedException) { break; }
            }
        }
    }

    public static IReadOnlyList<string> LocalAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.Address.ToString())
            .ToList();

    public void Dispose()
    {
        _cts.Cancel();
        try { _listener?.Stop(); } catch { }
    }
}
