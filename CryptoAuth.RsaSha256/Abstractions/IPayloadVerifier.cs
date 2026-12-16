using CryptoAuth.RsaSha256.Models;

namespace CryptoAuth.RsaSha256.Abstractions;

/// <summary>公钥端：校验信封的签名、时间窗与一次性随机串。</summary>
public interface IPayloadVerifier : IDisposable
{
    VerificationResult Verify(SignedEnvelope envelope, DateTimeOffset? utcNow = null);
}