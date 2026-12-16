using System.Security.Cryptography;

namespace CryptoAuth.RsaSha256.Core;

/// <summary>生成一对 PEM 密钥：PKCS#8 私钥（分发到客户端）+ SPKI 公钥（放到云端）。</summary>
public static class RsaKeyPairGenerator
{
    public static (string PrivateKeyPem, string PublicKeyPem) GeneratePemPair(int keySizeInBits = 2048)
    {
        if (keySizeInBits < 2048)
            throw new ArgumentOutOfRangeException(nameof(keySizeInBits), "RSA key size must be at least 2048 bits.");

        using var rsa = RSA.Create(keySizeInBits);
        return (rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
    }
}