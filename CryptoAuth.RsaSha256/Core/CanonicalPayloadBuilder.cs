using System.Text;

namespace CryptoAuth.RsaSha256.Core;

/// <summary>
/// 规范化待签报文：跨语言、跨端唯一的构造方式。
/// 格式 = {ClientId}:{UnixTimestampSeconds}:{Nonce}:{RawPayload}，UTF-8 字节流。
/// </summary>
public static class CanonicalPayloadBuilder
{
    public static string Build(string clientId, long unixTimestampSeconds, string nonce, string rawPayload)
        => $"{clientId.Trim()}:{unixTimestampSeconds}:{nonce.Trim()}:{rawPayload ?? string.Empty}";

    public static byte[] BuildUtf8Bytes(string clientId, long unixTimestampSeconds, string nonce, string rawPayload)
        => Encoding.UTF8.GetBytes(Build(clientId, unixTimestampSeconds, nonce, rawPayload));
}