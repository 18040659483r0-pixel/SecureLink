using System.Security.Cryptography;
using CryptoAuth.RsaSha256.Abstractions;
using CryptoAuth.RsaSha256.Models;

namespace CryptoAuth.RsaSha256.Core;

/// <summary>RSA-SHA256（PKCS#1 v1.5）签名实现。私钥只在本地，绝不出机。</summary>
public sealed class RsaSha256Signer : IPayloadSigner
{
    private readonly RSA _rsa;
    private bool _disposed;

    public RsaSha256Signer(string privateKeyPem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(privateKeyPem);

        _rsa = RSA.Create();
        _rsa.ImportFromPem(privateKeyPem.AsSpan());

        try
        {
            // 只给了公钥 PEM 时这里会抛 —— 构造即失败，不留到签名那一刻才发现。
            _rsa.ExportParameters(includePrivateParameters: true);
        }
        catch (CryptographicException ex)
        {
            _rsa.Dispose();
            throw new ArgumentException("The supplied PEM does not contain an RSA private key.", nameof(privateKeyPem), ex);
        }
    }

    public static RsaSha256Signer FromPemFile(string pemFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pemFilePath);
        if (!File.Exists(pemFilePath))
            throw new FileNotFoundException($"Private key PEM file not found: {pemFilePath}", pemFilePath);
        return new RsaSha256Signer(File.ReadAllText(pemFilePath));
    }

    public SignedEnvelope Sign(string clientId, string rawPayload, DateTimeOffset? utcNow = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);

        var timestamp = (utcNow ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();
        var nonce = Guid.NewGuid().ToString("N");
        var signature = ComputeSignature(clientId, timestamp, nonce, rawPayload);

        return new SignedEnvelope(clientId.Trim(), timestamp, nonce, rawPayload ?? string.Empty, signature);
    }

    public string ComputeSignature(string clientId, long unixTimestampSeconds, string nonce, string rawPayload)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentException.ThrowIfNullOrWhiteSpace(nonce);

        var data = CanonicalPayloadBuilder.BuildUtf8Bytes(clientId, unixTimestampSeconds, nonce, rawPayload);
        var signatureBytes = _rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return Convert.ToBase64String(signatureBytes);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _rsa.Dispose();
        _disposed = true;
    }
}