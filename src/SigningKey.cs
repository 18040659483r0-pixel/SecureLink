using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using CryptoAuth.RsaSha256.Core;
using CryptoAuth.RsaSha256.Models;

namespace SecureLink;

/// <summary>
/// 本机长期签名身份（RSA-SHA256，走项目现成的 CryptoAuth.RsaSha256 组件）。
/// 私钥只在本机落盘（Unix 上权限 600），绝不出机；对外只给 KeyId（公钥指纹）与公钥 PEM。
/// 「你是谁」由这把钥匙决定 —— 机器名、IP 变了都不再影响认人。
/// </summary>
public sealed class LocalSigningKey : IDisposable
{
    private readonly RsaSha256Signer _signer;

    /// <summary>公钥指纹：SHA-256(公钥 PEM) 的前 16 位小写十六进制 —— 充当身份号。</summary>
    public string KeyId { get; }

    /// <summary>公钥 PEM（可公开，给对端验签用）。</summary>
    public string PublicKeyPem { get; }

    public string KeyFilePath { get; }

    private LocalSigningKey(string path, string privatePem, string publicPem)
    {
        KeyFilePath = path;
        PublicKeyPem = publicPem;
        KeyId = ComputeKeyId(publicPem);
        _signer = new RsaSha256Signer(privatePem);
    }

    public static string ComputeKeyId(string publicKeyPem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicKeyPem);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(publicKeyPem.Trim()));
        return Convert.ToHexString(hash).ToLowerInvariant()[..16];
    }

    /// <summary>有钥匙就读，没有就生成一把（PKCS#8 私钥 + SPKI 公钥）并落盘。</summary>
    public static LocalSigningKey LoadOrCreate(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (File.Exists(path))
        {
            var pem = File.ReadAllText(path);
            using var rsa = RSA.Create();
            rsa.ImportFromPem(pem.AsSpan());
            return new LocalSigningKey(path, pem, rsa.ExportSubjectPublicKeyInfoPem());
        }

        var (privPem, pubPem) = RsaKeyPairGenerator.GeneratePemPair(2048);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var tmp = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        File.WriteAllText(tmp, privPem);
        try
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch { }
        File.Move(tmp, path, overwrite: true);
        return new LocalSigningKey(path, privPem, pubPem);
    }

    /// <summary>给一段原文签名：返回含时间戳 / 一次性随机串 / 签名的信封。</summary>
    public SignedEnvelope Sign(string rawPayload, DateTimeOffset? utcNow = null)
        => _signer.Sign(KeyId, rawPayload, utcNow);

    public void Dispose() => _signer.Dispose();
}

/// <summary>验签入口（带按公钥缓存的验证器，内含时间窗与防重放）。</summary>
public static class LinkSigning
{
    private static readonly ConcurrentDictionary<string, RsaSha256Verifier> Cache = new(StringComparer.Ordinal);

    public static VerificationResult Verify(
        string keyId, string publicKeyPem, string rawPayload,
        long unixTimestampSeconds, string nonce, string signatureBase64,
        DateTimeOffset? utcNow = null, int maxClockSkewSeconds = 120)
    {
        if (string.IsNullOrWhiteSpace(keyId) || string.IsNullOrWhiteSpace(publicKeyPem)
            || string.IsNullOrWhiteSpace(signatureBase64))
            return VerificationResult.Fail(VerificationFailureReason.MissingRequiredFields, "签名材料不全");

        var verifier = Cache.GetOrAdd(publicKeyPem.Trim(),
            pem => new RsaSha256Verifier(pem, maxClockSkewSeconds, enableReplayProtection: true));

        return verifier.Verify(new SignedEnvelope(keyId.Trim(), unixTimestampSeconds, nonce ?? "",
            rawPayload ?? "", signatureBase64.Trim()), utcNow);
    }
}
