using System.Collections.Concurrent;
using System.Security.Cryptography;
using CryptoAuth.RsaSha256.Abstractions;
using CryptoAuth.RsaSha256.Models;

namespace CryptoAuth.RsaSha256.Core;

/// <summary>RSA-SHA256 验签 + 时间窗 + Nonce 防重放。只持有公钥即可，泄露也签不出东西。</summary>
public sealed class RsaSha256Verifier : IPayloadVerifier
{
    private readonly RSA _rsa;
    private readonly int _maxClockSkewSeconds;
    private readonly bool _enableReplayProtection;
    private readonly ConcurrentDictionary<string, long> _usedNonces = new(StringComparer.Ordinal);
    private long _lastCleanupUnix;
    private bool _disposed;

    public RsaSha256Verifier(string publicKeyPem, int maxClockSkewSeconds = 120, bool enableReplayProtection = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicKeyPem);
        if (maxClockSkewSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(maxClockSkewSeconds));

        _rsa = RSA.Create();
        _rsa.ImportFromPem(publicKeyPem.AsSpan());
        _maxClockSkewSeconds = maxClockSkewSeconds;
        _enableReplayProtection = enableReplayProtection;
    }

    public static RsaSha256Verifier FromPemFile(string pemFilePath, int maxClockSkewSeconds = 120, bool enableReplayProtection = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pemFilePath);
        if (!File.Exists(pemFilePath))
            throw new FileNotFoundException($"Public key PEM file not found: {pemFilePath}", pemFilePath);
        return new RsaSha256Verifier(File.ReadAllText(pemFilePath), maxClockSkewSeconds, enableReplayProtection);
    }

    public VerificationResult Verify(SignedEnvelope envelope, DateTimeOffset? utcNow = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (envelope is null ||
            string.IsNullOrWhiteSpace(envelope.ClientId) ||
            string.IsNullOrWhiteSpace(envelope.Nonce) ||
            string.IsNullOrWhiteSpace(envelope.SignatureBase64))
        {
            return VerificationResult.Fail(VerificationFailureReason.MissingRequiredFields, "ClientId, Nonce, and SignatureBase64 are required.");
        }

        var nowUnix = (utcNow ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();
        if (Math.Abs(nowUnix - envelope.Timestamp) > _maxClockSkewSeconds)
        {
            return VerificationResult.Fail(VerificationFailureReason.TimestampExpired, $"Timestamp {envelope.Timestamp} exceeds allowed clock skew ({_maxClockSkewSeconds}s).");
        }

        byte[] signatureBytes;
        try
        {
            signatureBytes = Convert.FromBase64String(envelope.SignatureBase64.Trim());
        }
        catch (FormatException)
        {
            return VerificationResult.Fail(VerificationFailureReason.InvalidSignatureFormat, "Signature is not valid Base64.");
        }

        var data = CanonicalPayloadBuilder.BuildUtf8Bytes(envelope.ClientId, envelope.Timestamp, envelope.Nonce, envelope.RawPayload);
        if (!_rsa.VerifyData(data, signatureBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
        {
            return VerificationResult.Fail(VerificationFailureReason.SignatureMismatch, "RSA-SHA256 signature verification failed.");
        }

        if (_enableReplayProtection)
        {
            var replayKey = $"{envelope.ClientId.Trim()}:{envelope.Nonce.Trim()}";
            if (!_usedNonces.TryAdd(replayKey, envelope.Timestamp + _maxClockSkewSeconds))
            {
                return VerificationResult.Fail(VerificationFailureReason.ReplayDetected, "Duplicate nonce detected within validity window.");
            }
            CleanupExpiredNoncesIfNeeded(nowUnix);
        }

        return VerificationResult.Success();
    }

    private void CleanupExpiredNoncesIfNeeded(long nowUnix)
    {
        var last = Interlocked.Read(ref _lastCleanupUnix);
        if (nowUnix - last < 60) return;

        if (Interlocked.CompareExchange(ref _lastCleanupUnix, nowUnix, last) == last)
        {
            foreach (var kv in _usedNonces)
            {
                if (kv.Value < nowUnix) _usedNonces.TryRemove(kv.Key, out _);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _rsa.Dispose();
        _disposed = true;
    }
}