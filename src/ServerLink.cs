using System.Net.Sockets;

namespace SecureLink;

/// <summary>
/// 把「加密握手 or 老明文」的窥探与建链收在一处：服务端与客户端都只调这里的两个方法。
/// 加密握手：首帧是 ENC1HELLO ⇒ ECDH + AES-GCM；否则按老明文接（向后兼容，老版本仍能连）。
/// </summary>
public static class ServerLink
{
    /// <summary>服务端：接受一条连接并返回可用的通道（已读过第一帧的包装）。首帧为空返回 null。</summary>
    public static async Task<ILink?> AcceptAsync(TcpClient accepted, string statePath, CancellationToken ct = default)
        => await AcceptAsync(accepted, statePath, null, ct);

    public static async Task<ILink?> AcceptAsync(TcpClient accepted, string statePath, string? keyPath, CancellationToken ct = default)
    {
        var first = await EncryptedLink.ReadRawFrameAsync(accepted, TimeSpan.FromSeconds(120), ct);
        if (first is null) return null;

        if (EncryptedLink.IsHandshake(first))
        {
            var key = LocalSigningKey.LoadOrCreate(keyPath ?? LinkServer.SigningKeyPathFor(statePath));
            try
            {
                var enc = await EncryptedLink.AcceptAsync(accepted, first, key,
                    kid => TrustedKeys.Find(TrustedKeys.PathForState(statePath), kid)?.PublicKeyPem, ct);
                var hello = await enc.ReceiveAsync(TimeSpan.FromSeconds(120), ct);
                if (hello is null) { await enc.DisposeAsync(); return null; }
                return new PrefetchedLink(enc, hello.Text);
            }
            finally { key.Dispose(); }
        }

        return new PrefetchedLink(PlaintextLink.FromAccepted(accepted), first);
    }

    /// <summary>客户端：连上并做加密握手（本机长期钥匙签名、验对端签名、记下对端钥匙）。</summary>
    public static async Task<ILink> ConnectAsync(string endpoint, string statePath, CancellationToken ct = default)
        => await ConnectAsync(endpoint, statePath, null, ct);

    public static async Task<ILink> ConnectAsync(string endpoint, string statePath, string? keyPath, CancellationToken ct = default)
    {
        var key = LocalSigningKey.LoadOrCreate(keyPath ?? LinkServer.SigningKeyPathFor(statePath));
        try
        {
            return await EncryptedLink.ConnectAsync(endpoint, key, TrustedKeys.PathForState(statePath), ct);
        }
        finally { key.Dispose(); }
    }
}
