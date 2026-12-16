namespace CryptoAuth.RsaSha256.Models;

public enum VerificationFailureReason
{
    None = 0,
    MissingRequiredFields = 1,
    TimestampExpired = 2,
    ReplayDetected = 3,
    InvalidSignatureFormat = 4,
    SignatureMismatch = 5
}

public sealed record VerificationResult(
    bool IsValid,
    VerificationFailureReason FailureReason,
    string? Message = null)
{
    public static VerificationResult Success() => new(true, VerificationFailureReason.None, "Verified");
    public static VerificationResult Fail(VerificationFailureReason reason, string message) => new(false, reason, message);
}