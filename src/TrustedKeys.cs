using System.Xml.Serialization;

namespace SecureLink;

/// <summary>一个被记住的对端钥匙（认过一次，以后按钥匙放行，不再看机器名 / IP）。</summary>
public sealed class TrustedKeyRecord
{
    [XmlAttribute("keyId")] public string KeyId { get; set; } = "";
    [XmlAttribute("name")] public string Name { get; set; } = "";
    [XmlAttribute("firstSeen")] public string FirstSeen { get; set; } = "";
    [XmlElement("PublicKeyPem")] public string PublicKeyPem { get; set; } = "";
}

[XmlRoot("TrustedKeys")]
public sealed class TrustedKeysSnapshot
{
    [XmlElement("Key")] public TrustedKeyRecord[] Keys { get; set; } = Array.Empty<TrustedKeyRecord>();
}

/// <summary>
/// 「认过就记住」的钥匙簿：与状态文件同目录的 trusted-keys.xml。
/// 服务端用它认控制端（hello 带签名时按钥匙放行）；客户端用它记服务端（welcome 签名验证通过后记）。
/// 只存公钥 —— 公开信息，拿到也不能冒充谁。
/// </summary>
public static class TrustedKeys
{
    public static string PathForState(string statePath)
        => Path.Combine(Path.GetDirectoryName(statePath) ?? ".", "trusted-keys.xml");

    public static TrustedKeysSnapshot Load(string path)
    {
        if (!File.Exists(path)) return new TrustedKeysSnapshot();
        try
        {
            var ser = new XmlSerializer(typeof(TrustedKeysSnapshot));
            using var r = File.OpenRead(path);
            return (TrustedKeysSnapshot?)ser.Deserialize(r) ?? new TrustedKeysSnapshot();
        }
        catch { return new TrustedKeysSnapshot(); }
    }

    public static void Save(string path, TrustedKeysSnapshot snap)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        var ser = new XmlSerializer(typeof(TrustedKeysSnapshot));
        using (var w = File.Create(tmp)) ser.Serialize(w, snap);
        File.Move(tmp, path, overwrite: true);
    }

    public static TrustedKeyRecord? Find(string path, string keyId)
        => Load(path).Keys.FirstOrDefault(k => string.Equals(k.KeyId, keyId, StringComparison.Ordinal));

    public static void Remember(string path, string keyId, string name, string publicKeyPem)
    {
        var snap = Load(path);
        if (snap.Keys.Any(k => string.Equals(k.KeyId, keyId, StringComparison.Ordinal))) return;
        var list = snap.Keys.ToList();
        list.Add(new TrustedKeyRecord
        {
            KeyId = keyId, Name = name, PublicKeyPem = publicKeyPem,
            FirstSeen = DateTimeOffset.Now.ToString("O"),
        });
        Save(path, new TrustedKeysSnapshot { Keys = list.ToArray() });
    }
}
