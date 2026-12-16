using CryptoAuth.RsaSha256.Models;

namespace CryptoAuth.RsaSha256.Abstractions;

/// <summary>私钥端：把一段原文签成可验证的信封。</summary>
public interface IPayloadSigner : IDisposable
{
    SignedEnvelope Sign(string clientId, string rawPayload, DateTimeOffset? utcNow = null);
    string ComputeSignature(string clientId, long unixTimestampSeconds, string nonce, string rawPayload);
}