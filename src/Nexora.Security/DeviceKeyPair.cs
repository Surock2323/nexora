using System.Security.Cryptography;
using System.Text;

namespace Nexora.Security;

/// <summary>Долговременная пара ключей устройства (ECDH P-256) и установка сессии.</summary>
public sealed class DeviceKeyPair : IDisposable
{
    private static readonly byte[] Info = Encoding.UTF8.GetBytes("nexora-v1-session");
    private static readonly byte[] SasLabel = Encoding.UTF8.GetBytes("nexora-v1-sas");

    private readonly ECDiffieHellman _ecdh;

    private DeviceKeyPair(ECDiffieHellman ecdh) => _ecdh = ecdh;

    public static DeviceKeyPair Generate() => new(ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256));

    public static DeviceKeyPair ImportPrivate(byte[] pkcs8)
    {
        var e = ECDiffieHellman.Create();
        e.ImportPkcs8PrivateKey(pkcs8, out _);
        return new DeviceKeyPair(e);
    }

    /// <summary>Открытый ключ в формате SubjectPublicKeyInfo.</summary>
    public byte[] PublicKey => _ecdh.ExportSubjectPublicKeyInfo();

    /// <summary>Приватный ключ. Хранить только через DpapiSecretStore (на ПК) / Keystore (на телефоне).</summary>
    public byte[] ExportPrivate() => _ecdh.ExportPkcs8PrivateKey();

    public SecureChannel Establish(byte[] peerPublicKey, Role myRole, byte[]? sessionSalt = null)
    {
        using var peer = ECDiffieHellman.Create();
        peer.ImportSubjectPublicKeyInfo(peerPublicKey, out _);

        byte[] secret = _ecdh.DeriveRawSecretAgreement(peer.PublicKey);
        byte[] pubSalt = SHA256.HashData(Canonical(PublicKey, peerPublicKey));
        // sessionSalt = nonce инициатора || nonce ответчика: у каждой сессии свои ключи, старые записи не воспроизвести
        byte[] salt = sessionSalt is null ? pubSalt : SHA256.HashData(pubSalt.Concat(sessionSalt).ToArray());
        byte[] okm = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 64, salt, Info);

        byte[] keyInitiatorToResponder = okm[..32];
        byte[] keyResponderToInitiator = okm[32..];
        CryptographicOperations.ZeroMemory(secret);

        return myRole == Role.Initiator
            ? new SecureChannel(myRole, keyInitiatorToResponder, keyResponderToInitiator)
            : new SecureChannel(myRole, keyResponderToInitiator, keyInitiatorToResponder);
    }

    /// <summary>
    /// 6-значный код сверки (SAS). Оба устройства показывают его при первом подключении;
    /// пользователь убеждается, что коды совпадают, — это защищает от подмены ключей (MITM).
    /// </summary>
    public static string ComputePairingCode(byte[] keyA, byte[] keyB)
    {
        var data = new byte[SasLabel.Length + keyA.Length + keyB.Length];
        SasLabel.CopyTo(data, 0);
        Canonical(keyA, keyB).CopyTo(data, SasLabel.Length);
        byte[] hash = SHA256.HashData(data);
        uint n = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(hash) % 1_000_000;
        string s = n.ToString("D6");
        return $"{s[..3]} {s[3..]}";
    }

    private static byte[] Canonical(byte[] a, byte[] b)
    {
        bool aFirst = a.AsSpan().SequenceCompareTo(b) <= 0;
        return aFirst ? a.Concat(b).ToArray() : b.Concat(a).ToArray();
    }

    public void Dispose() => _ecdh.Dispose();
}
