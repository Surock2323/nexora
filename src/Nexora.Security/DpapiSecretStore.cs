using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Nexora.Security;

/// <summary>Хранение секретов (DeepSeek API Key, приватный ключ устройства) через Windows DPAPI, привязка к пользователю Windows.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretStore
{
    private static readonly Regex NameRx = new("^[a-z0-9_-]{1,64}$", RegexOptions.Compiled);
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("nexora-secret-v1");

    private readonly string _dir;

    public DpapiSecretStore(string directory)
    {
        _dir = directory;
        Directory.CreateDirectory(_dir);
    }

    public void SaveText(string name, string secret) => Save(name, Encoding.UTF8.GetBytes(secret));

    public string? LoadText(string name) => Load(name) is { } b ? Encoding.UTF8.GetString(b) : null;

    public void Save(string name, byte[] secret)
    {
        var protectedBytes = ProtectedData.Protect(secret, Entropy, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(PathFor(name), protectedBytes);
    }

    public byte[]? Load(string name)
    {
        var path = PathFor(name);
        if (!File.Exists(path)) return null;
        return ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
    }

    public void Delete(string name)
    {
        var path = PathFor(name);
        if (File.Exists(path)) File.Delete(path);
    }

    private string PathFor(string name)
    {
        if (!NameRx.IsMatch(name)) throw new ArgumentException("Недопустимое имя секрета.", nameof(name));
        return Path.Combine(_dir, name + ".bin");
    }
}
