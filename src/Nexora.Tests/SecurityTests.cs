using System.Security.Cryptography;
using System.Text;
using Nexora.Core;
using Nexora.Core.Protocol;
using Nexora.Security;
using Xunit;

namespace Nexora.Tests;

public class SecurityTests
{
    private static (SecureChannel pc, SecureChannel phone, DeviceKeyPair a, DeviceKeyPair b) Pair()
    {
        var pcKeys = DeviceKeyPair.Generate();
        var phoneKeys = DeviceKeyPair.Generate();
        var pc = pcKeys.Establish(phoneKeys.PublicKey, Role.Responder);
        var phone = phoneKeys.Establish(pcKeys.PublicKey, Role.Initiator);
        return (pc, phone, pcKeys, phoneKeys);
    }

    [Fact]
    public void RoundTrip_BothDirections()
    {
        var (pc, phone, _, _) = Pair();
        var msg = Encoding.UTF8.GetBytes("привет, NEXORA");
        Assert.Equal(msg, pc.Decrypt(phone.Encrypt(msg)));
        Assert.Equal(msg, phone.Decrypt(pc.Encrypt(msg)));
    }

    [Fact]
    public void Replay_IsRejected()
    {
        var (pc, phone, _, _) = Pair();
        var frame = phone.Encrypt(new byte[] { 1, 2, 3 });
        pc.Decrypt(frame);
        Assert.Throws<ReplayDetectedException>(() => pc.Decrypt(frame));
    }

    [Fact]
    public void OldFrame_AfterNewer_IsRejected()
    {
        var (pc, phone, _, _) = Pair();
        var f1 = phone.Encrypt(new byte[] { 1 });
        var f2 = phone.Encrypt(new byte[] { 2 });
        pc.Decrypt(f2);
        Assert.Throws<ReplayDetectedException>(() => pc.Decrypt(f1));
    }

    [Fact]
    public void Tampering_IsRejected()
    {
        var (pc, phone, _, _) = Pair();
        var frame = phone.Encrypt(Encoding.UTF8.GetBytes("shutdown"));
        frame[10] ^= 0xFF;
        Assert.ThrowsAny<CryptographicException>(() => pc.Decrypt(frame));
    }

    [Fact]
    public void TamperedFrame_DoesNotAdvanceCounter()
    {
        var (pc, phone, _, _) = Pair();
        var good = phone.Encrypt(new byte[] { 9 });
        var bad = (byte[])good.Clone();
        bad[9] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => pc.Decrypt(bad));
        Assert.Equal(new byte[] { 9 }, pc.Decrypt(good));
    }

    [Fact]
    public void Reflection_OwnFrameCannotBeReplayedBack()
    {
        var (_, phone, _, _) = Pair();
        var frame = phone.Encrypt(new byte[] { 5 });
        Assert.ThrowsAny<CryptographicException>(() => phone.Decrypt(frame));
    }

    [Fact]
    public void PairingCode_SameOnBothSides_AndDiffersForMitm()
    {
        var a = DeviceKeyPair.Generate();
        var b = DeviceKeyPair.Generate();
        var mitm = DeviceKeyPair.Generate();

        var codeA = DeviceKeyPair.ComputePairingCode(a.PublicKey, b.PublicKey);
        var codeB = DeviceKeyPair.ComputePairingCode(b.PublicKey, a.PublicKey);
        Assert.Equal(codeA, codeB);
        Assert.Matches(@"^\d{3} \d{3}$", codeA);
        Assert.NotEqual(codeA, DeviceKeyPair.ComputePairingCode(a.PublicKey, mitm.PublicKey));
    }

    [Fact]
    public void PrivateKey_ExportImport_GivesSameSession()
    {
        var a = DeviceKeyPair.Generate();
        var b = DeviceKeyPair.Generate();
        var a2 = DeviceKeyPair.ImportPrivate(a.ExportPrivate());
        Assert.Equal(a.PublicKey, a2.PublicKey);

        var chA = a2.Establish(b.PublicKey, Role.Initiator);
        var chB = b.Establish(a.PublicKey, Role.Responder);
        Assert.Equal(new byte[] { 7 }, chB.Decrypt(chA.Encrypt(new byte[] { 7 })));
    }

    [Fact]
    public void Envelope_EncryptedEndToEnd()
    {
        var (pc, phone, _, _) = Pair();
        var bytes = Envelope.Create(MessageType.ActionRun, new { actionId = Guid.NewGuid() });
        var env = Envelope.Parse(pc.Decrypt(phone.Encrypt(bytes)));
        Assert.Equal(MessageType.ActionRun, env.Type);
    }

    [Fact]
    public void Envelope_RejectsBadVersionAndGarbage()
    {
        Assert.Throws<InvalidDataException>(() => Envelope.Parse(Encoding.UTF8.GetBytes("""{"v":99,"type":"Ping"}""")));
        Assert.Throws<InvalidDataException>(() => Envelope.Parse(Encoding.UTF8.GetBytes("nope")));
        Assert.Throws<InvalidDataException>(() => Envelope.Parse(new byte[Envelope.MaxBytes + 1]));
    }
}
