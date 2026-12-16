using CryptoAuth.RsaSha256.Abstractions;
using CryptoAuth.RsaSha256.Core;
using Microsoft.Extensions.DependencyInjection;

namespace CryptoAuth.RsaSha256.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRsaPayloadSignerFromFile(this IServiceCollection services, string privateKeyPemPath)
    {
        services.AddSingleton<IPayloadSigner>(_ => RsaSha256Signer.FromPemFile(privateKeyPemPath));
        return services;
    }

    public static IServiceCollection AddRsaPayloadVerifierFromFile(
        this IServiceCollection services,
        string publicKeyPemPath,
        int maxClockSkewSeconds = 120,
        bool enableReplayProtection = true)
    {
        services.AddSingleton<IPayloadVerifier>(_ => RsaSha256Verifier.FromPemFile(publicKeyPemPath, maxClockSkewSeconds, enableReplayProtection));
        return services;
    }
}