namespace CryptoAuth.RsaSha256.Models;

/// <summary>一次签名请求的完整信封：谁、何时、用哪个一次性随机串、签的是哪段原文。</summary>
public sealed record SignedEnvelope(
    string ClientId,
    long Timestamp,
    string Nonce,
    string RawPayload,
    string SignatureBase64);