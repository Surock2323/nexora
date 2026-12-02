using Nexora.Security;
using Nexora.Transport;
using Xunit;

namespace Nexora.Tests;

/// <summary>
/// Векторы сгенерированы эталонной реализацией на Python (tools/gen_interop_vectors.py).
/// Если эти тесты проходят, C# считает ключи, код сверки и кадры ровно так же, как задумано в протоколе.
/// Те же векторы проверяет Dart-тест мобильного приложения.
/// </summary>
public class InteropTests
{
    private const string Pkcs8A = "308187020100301306072a8648ce3d020106082a8648ce3d030107046d306b02010104207df85c45bd26e69e1ad0c6d6a9c8c06941460c208f32f7d34def707ef963157da144034200045e31a1194aecc0fc916c7fd4834473b34014835e0038ef9cc3696e2ed786af97c9ca682f128fa625675ff22d2961df840b4e449d37e7956c26cdf90048ddae52";
    private const string SpkiA = "3059301306072a8648ce3d020106082a8648ce3d030107034200045e31a1194aecc0fc916c7fd4834473b34014835e0038ef9cc3696e2ed786af97c9ca682f128fa625675ff22d2961df840b4e449d37e7956c26cdf90048ddae52";
    private const string Pkcs8B = "308187020100301306072a8648ce3d020106082a8648ce3d030107046d306b0201010420467c1dae75ac48d8c11ebff04b12268ea69a4c9bfd952c13faeb4fa0e6b1f160a14403420004295b936c20296451eaf3737a699aa6636b9fb00f21b7c7405fd86a82c44838e6a932b280dfce5ade7bc8878b764a8c391811d7107f73b0de78961e6a6532ed4e";
    private const string SpkiB = "3059301306072a8648ce3d020106082a8648ce3d03010703420004295b936c20296451eaf3737a699aa6636b9fb00f21b7c7405fd86a82c44838e6a932b280dfce5ade7bc8878b764a8c391811d7107f73b0de78961e6a6532ed4e";
    private const string InitNonce = "cccd3da99251fb0c86becb54fc68aa5725bcdeb6543c63586fecc2a4d193d315";
    private const string RespNonce = "14c31f7bcef50c35bc6cede9aeba2db3a7ee59c7b183b8c0258bc829be56e237";
    private const string Sas = "433 583";
    private const string HelloA = "4e5801cccd3da99251fb0c86becb54fc68aa5725bcdeb6543c63586fecc2a4d193d315005b3059301306072a8648ce3d020106082a8648ce3d030107034200045e31a1194aecc0fc916c7fd4834473b34014835e0038ef9cc3696e2ed786af97c9ca682f128fa625675ff22d2961df840b4e449d37e7956c26cdf90048ddae520550686f6e65";
    private const string PlainA = "7b2276223a312c2274797065223a22416374696f6e52756e222c226964223a2230303030303030302d303030302d343030302d383030302d303030303030303030303031222c227473223a312c227061796c6f6164223a7b22616374696f6e4964223a2278227d7d";
    private const string FrameA0 = "00000000000000001d35850ea9a28c01f778db4997fc15684aba61f4ab02d769ac3aa5b0aafb8c9082380f5f940c8e032f16e92ad6a085bb36571f2b7b220502b4ea82da7c08c654ed9ae3f266c465b6094ccea687fb0ceb8076adeb463265094a566e797776e652b7e07c8f463f9c4fb012ffa3553c63c1c5e28e457e37d9aa";
    private const string PlainB = "7b2276223a312c2274797065223a224d656469615374617465222c226964223a2230303030303030302d303030302d343030302d383030302d303030303030303030303032222c227473223a322c227061796c6f6164223a7b227469746c65223a22d09fd180d0b8d0b2d0b5d182227d7d";
    private const string FrameB5 = "0000000000000005c665e221541885c6cadf85b0d3485af02c1113be1d9a30ce52bd82f65dfbedfb99df11c46a1fd803a5a8a8796f96248635ba4fd14a7caab983fae4ccced3910c37629a48d37b0d329e305167aabb3ed1c1b1f93c82ab91e53c8dcff0f0c2617c882e352d7faf2f5281e7cc4b803de775e9f8dc2991a93e0667c8010494a174a2f8";

    private static byte[] H(string hex) => Convert.FromHexString(hex);
    private static byte[] Salt() => H(InitNonce).Concat(H(RespNonce)).ToArray();

    [Fact]
    public void ImportedKeys_GiveExpectedPublicKeys()
    {
        using var a = DeviceKeyPair.ImportPrivate(H(Pkcs8A));
        using var b = DeviceKeyPair.ImportPrivate(H(Pkcs8B));
        Assert.Equal(H(SpkiA), a.PublicKey);
        Assert.Equal(H(SpkiB), b.PublicKey);
    }

    [Fact]
    public void PairingCode_MatchesReference() =>
        Assert.Equal(Sas, DeviceKeyPair.ComputePairingCode(H(SpkiA), H(SpkiB)));

    [Fact]
    public void Hello_Layout_MatchesReference() =>
        Assert.Equal(H(HelloA), Handshake.BuildHello(H(InitNonce), H(SpkiA), "Phone"));

    [Fact]
    public void Hello_RoundTrips()
    {
        Assert.True(Handshake.TryParseHello(H(HelloA), out var nonce, out var pub, out var name));
        Assert.Equal(H(InitNonce), nonce);
        Assert.Equal(H(SpkiA), pub);
        Assert.Equal("Phone", name);
    }

    [Fact]
    public void Responder_DecryptsFrameFromInitiator()
    {
        using var b = DeviceKeyPair.ImportPrivate(H(Pkcs8B));
        using var ch = b.Establish(H(SpkiA), Role.Responder, Salt());
        Assert.Equal(H(PlainA), ch.Decrypt(H(FrameA0)));
    }

    [Fact]
    public void Initiator_DecryptsFrameFromResponder()
    {
        using var a = DeviceKeyPair.ImportPrivate(H(Pkcs8A));
        using var ch = a.Establish(H(SpkiB), Role.Initiator, Salt());
        Assert.Equal(H(PlainB), ch.Decrypt(H(FrameB5)));
    }

    [Fact]
    public void WrongSessionSalt_CannotDecrypt()
    {
        using var b = DeviceKeyPair.ImportPrivate(H(Pkcs8B));
        using var ch = b.Establish(H(SpkiA), Role.Responder, new byte[64]);
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => ch.Decrypt(H(FrameA0)));
    }
}
