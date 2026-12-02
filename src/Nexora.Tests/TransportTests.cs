using System.Net;
using System.Net.Sockets;
using Nexora.Core.Protocol;
using Nexora.Security;
using Nexora.Transport;
using Xunit;

namespace Nexora.Tests;

public class TransportTests
{
    private static PeerOptions Opts(DeviceKeyPair k, string name,
        Func<byte[], bool>? trusted = null, Func<PairingRequest, Task<bool>>? confirm = null) => new()
    {
        Keys = k,
        LocalName = name,
        IsTrusted = trusted ?? (_ => false),
        ConfirmPairing = confirm ?? (_ => Task.FromResult(true)),
        PairingTimeout = TimeSpan.FromSeconds(5)
    };

    [Theory]
    [InlineData(1, 20)]
    [InlineData(19, 20)]
    [InlineData(500, 20)]
    [InlineData(5000, 185)]
    [InlineData(100, 512)]
    public void Chunks_RoundTrip(int size, int chunk)
    {
        var frame = new byte[size];
        new Random(size).NextBytes(frame);
        var asm = new ChunkAssembler();
        byte[]? result = null;
        foreach (var c in ChunkCodec.Split(frame, chunk))
        {
            Assert.True(c.Length <= chunk);
            result = asm.Feed(c) ?? result;
        }
        Assert.Equal(frame, result);
    }

    [Fact]
    public void Chunks_GarbageIsRejected()
    {
        var asm = new ChunkAssembler();
        Assert.Throws<InvalidDataException>(() => asm.Feed(new byte[] { 0, 1, 2 }));
        Assert.Throws<InvalidDataException>(() => asm.Feed(new byte[] { 7, 1, 2 }));
        Assert.Throws<InvalidDataException>(() => asm.Feed(new byte[] { 1, 0xFF, 0xFF, 0xFF, 0xFF }));
    }

    [Fact]
    public async Task Handshake_NewPairing_BothConfirm_SameCodes_MessagesFlow()
    {
        var ka = DeviceKeyPair.Generate();
        var kb = DeviceKeyPair.Generate();
        var (a, b) = MemoryFrameChannel.CreatePair();
        string? codePhone = null, codePc = null;

        var t1 = Handshake.RunAsync(a, Role.Initiator,
            Opts(ka, "Phone", confirm: r => { codePhone = r.Code; return Task.FromResult(true); }));
        var t2 = Handshake.RunAsync(b, Role.Responder,
            Opts(kb, "PC", confirm: r => { codePc = r.Code; return Task.FromResult(true); }));
        var results = await Task.WhenAll(t1, t2);

        Assert.NotNull(results[0].Session);
        Assert.NotNull(results[1].Session);
        Assert.True(results[0].NewlyPaired && results[1].NewlyPaired);
        Assert.Equal(codePhone, codePc);
        Assert.Equal("PC", results[0].Session!.PeerName);
        Assert.Equal("Phone", results[1].Session!.PeerName);

        var phone = results[0].Session!;
        var pc = results[1].Session!;
        var tcs = new TaskCompletionSource<Envelope>();
        pc.MessageReceived += (_, e) => tcs.TrySetResult(e);
        pc.Start();
        phone.Start();

        await phone.SendAsync(MessageType.ActionRun, new { actionId = Guid.NewGuid() });
        var env = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(MessageType.ActionRun, env.Type);

        await phone.DisposeAsync();
        await pc.DisposeAsync();
    }

    [Fact]
    public async Task Handshake_OneSideRejects_BothFail()
    {
        var (a, b) = MemoryFrameChannel.CreatePair();
        var t1 = Handshake.RunAsync(a, Role.Initiator, Opts(DeviceKeyPair.Generate(), "Phone"));
        var t2 = Handshake.RunAsync(b, Role.Responder,
            Opts(DeviceKeyPair.Generate(), "PC", confirm: _ => Task.FromResult(false)));
        var results = await Task.WhenAll(t1, t2);
        Assert.Null(results[0].Session);
        Assert.Null(results[1].Session);
    }

    [Fact]
    public async Task Handshake_TrustedDevices_SkipConfirmation()
    {
        var ka = DeviceKeyPair.Generate();
        var kb = DeviceKeyPair.Generate();
        var (a, b) = MemoryFrameChannel.CreatePair();
        Func<PairingRequest, Task<bool>> mustNotBeCalled = _ => throw new InvalidOperationException("не должно вызываться");

        var t1 = Handshake.RunAsync(a, Role.Initiator,
            Opts(ka, "Phone", trusted: k => k.SequenceEqual(kb.PublicKey), confirm: mustNotBeCalled));
        var t2 = Handshake.RunAsync(b, Role.Responder,
            Opts(kb, "PC", trusted: k => k.SequenceEqual(ka.PublicKey), confirm: mustNotBeCalled));
        var results = await Task.WhenAll(t1, t2);

        Assert.NotNull(results[0].Session);
        Assert.NotNull(results[1].Session);
        Assert.False(results[0].NewlyPaired);
    }

    [Fact]
    public async Task Session_Closed_RaisedWhenPeerDisconnects()
    {
        var (a, b) = MemoryFrameChannel.CreatePair();
        var t1 = Handshake.RunAsync(a, Role.Initiator, Opts(DeviceKeyPair.Generate(), "Phone"));
        var t2 = Handshake.RunAsync(b, Role.Responder, Opts(DeviceKeyPair.Generate(), "PC"));
        var results = await Task.WhenAll(t1, t2);

        var closed = new TaskCompletionSource();
        results[1].Session!.Closed += _ => closed.TrySetResult();
        results[0].Session!.Start();
        results[1].Session!.Start();

        await results[0].Session!.DisposeAsync();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(results[1].Session!.IsClosed);
    }

    [Fact]
    public async Task SessionHost_AcceptsAndReportsPairing()
    {
        var kPc = DeviceKeyPair.Generate();
        var host = new SessionHost(Opts(kPc, "PC"));
        var connected = new TaskCompletionSource<PeerSession>();
        string? pairedName = null;
        host.SessionConnected += s => connected.TrySetResult(s);
        host.DevicePaired += (n, _) => pairedName = n;

        var (a, b) = MemoryFrameChannel.CreatePair();
        _ = host.HandleIncomingAsync(b);
        var phone = await Handshake.RunAsync(a, Role.Initiator, Opts(DeviceKeyPair.Generate(), "Pixel"));
        Assert.NotNull(phone.Session);
        phone.Session!.Start();

        var s = await connected.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("Pixel", s.PeerName);
        Assert.Equal("Pixel", pairedName);
        Assert.Single(host.Sessions);

        await host.DisconnectAsync(s.PeerPublicKey);
        Assert.True(s.IsClosed);
        await phone.Session.DisposeAsync();
    }

    [Fact]
    public async Task Tcp_FrameRoundTrip_OverLoopback()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var acceptTask = listener.AcceptTcpClientAsync();
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        using var serverSide = await acceptTask;

        await using var c = new TcpFrameChannel(client);
        await using var s = new TcpFrameChannel(serverSide);

        var data = new byte[70_000];
        new Random(1).NextBytes(data);
        await c.SendAsync(data);
        var got = await s.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(data, got);
        listener.Stop();
    }

    [Fact]
    public async Task Handshake_FailsOnGarbageHello()
    {
        var (a, b) = MemoryFrameChannel.CreatePair();
        var t = Handshake.RunAsync(b, Role.Responder, Opts(DeviceKeyPair.Generate(), "PC"));
        await a.SendAsync(new byte[] { 1, 2, 3, 4, 5 });
        var r = await t.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Null(r.Session);
    }
}
