using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace SecureLink;

/// <summary>
/// 会话加密通道（2026-12-17）：ECDH(P-256) 临时密钥协商 + AES-256-GCM 逐帧加密。
/// 握手带长期钥匙签名（防中间人）；每帧带自增序号（防重放）。
/// 帧文本 = "ENC1" + Base64(nonce12 || cipher || tag16)；
/// 握手文本 = "ENC1HELLO\n" + xml（客户端） / "ENC1WELCOME\n" + xml（服务端）。
/// 底层仍旧是 PlaintextLink 的 4 字节长度 + UTF-8 文本 —— 调用方继续用 ILink。
/// </summary>
public sealed class EncryptedLink : ILink
{
    private const string Tag = "ENC1";
    private const string HelloTag = "ENC1HELLO";
    private const string WelcomeTag = "ENC1WELCOME";
    private const int MaxFrameBytes = 16 * 1024 * 1024;

    private TcpClient? _client;
    private NetworkStream? _stream;
    private AesGcm? _aes;
    private long _sendSeq;
    private long _recvSeq;

    public LinkState State { get; private set; } = LinkState.Disconnected;

    /// <summary>首帧是不是加密握手（服务端据此决定走加密还是老明文）。</summary>
    public static bool IsHandshake(string text) => text.StartsWith(HelloTag, StringComparison.Ordinal);

    private EncryptedLink(TcpClient c) { _client = c; _stream = c.GetStream(); }

    // ————— 客户端 —————
    public static async Task<EncryptedLink> ConnectAsync(string endpoint, LocalSigningKey key,
        string? trustedKeysPath = null, CancellationToken ct = default)
    {
        var colon = endpoint.LastIndexOf(':');
        if (colon <= 0 || !int.TryParse(endpoint[(colon + 1)..], out var port) || port is < 1 or > 65535)
            throw new LinkException("BAD_ENDPOINT", "endpoint 应为 host:port");
        var host = endpoint[..colon];

        var c = new TcpClient();
        await c.ConnectAsync(host, port, ct);
        var link = new EncryptedLink(c);

        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var myEph = Convert.ToBase64String(ecdh.ExportSubjectPublicKeyInfo());
        var se = key.Sign("e2e-hello\n" + myEph);
        var hello = new XElement("e2e",
            new XElement("KeyId", se.ClientId),
            new XElement("PubKeyPem", key.PublicKeyPem),
            new XElement("Eph", myEph),
            new XElement("Nonce", se.Nonce),
            new XElement("Ts", se.Timestamp),
            new XElement("Sig", se.SignatureBase64));
        await link.WriteRawAsync(HelloTag + "\n" + hello.ToString(SaveOptions.DisableFormatting), ct);

        var resp = await link.ReadRawAsync(TimeSpan.FromSeconds(20), ct)
                   ?? throw new LinkException("E2E_TIMEOUT", "对端没有回应加密握手");
        if (!resp.StartsWith(WelcomeTag, StringComparison.Ordinal))
            throw new LinkException("E2E_PROTOCOL", "对端不支持加密（回的不是 welcome）—— 四端需一起升级");

        var doc = XElement.Parse(resp[(WelcomeTag.Length + 1)..]);
        var peerEph = (string?)doc.Element("Eph") ?? "";
        var peerNonce = (string?)doc.Element("Nonce") ?? "";
        var peerKeyId = (string?)doc.Element("KeyId") ?? "";
        var peerPub = (string?)doc.Element("PubKeyPem") ?? "";
        var peerSig = (string?)doc.Element("Sig") ?? "";
        var peerTs = long.TryParse((string?)doc.Element("Ts"), out var t) ? t : 0;

        // 公钥必须与它报的指纹对得上（防「拿 A 的指纹配 B 的公钥」）
        if (!string.Equals(LocalSigningKey.ComputeKeyId(peerPub), peerKeyId, StringComparison.Ordinal))
            throw new LinkException("E2E_KEY_MISMATCH", "服务端公钥与指纹不符");

        var vr = LinkSigning.Verify(peerKeyId, peerPub, "e2e-welcome\n" + peerEph, peerTs, peerNonce, peerSig);
        if (!vr.IsValid) throw new LinkException("E2E_BAD_SIGNATURE", "服务端握手签名无效：" + vr.Message);

        if (!string.IsNullOrEmpty(trustedKeysPath))
        {
            var known = TrustedKeys.Find(trustedKeysPath, peerKeyId);
            if (known is not null && !string.Equals(known.PublicKeyPem.Trim(), peerPub.Trim(), StringComparison.Ordinal))
                throw new LinkException("E2E_KEY_MISMATCH", "服务端公钥与已记的不一致");
            TrustedKeys.Remember(trustedKeysPath, peerKeyId, (string?)doc.Element("Agent") ?? peerKeyId, peerPub);
        }

        var derived = DeriveKey(ecdh, peerEph, se.Nonce, peerNonce);
        link._aes = new AesGcm(derived, 16);
        link.State = LinkState.Connected;
        return link;
    }

    // ————— 服务端 —————
    public static async Task<EncryptedLink> AcceptAsync(TcpClient accepted, string firstFrame,
        LocalSigningKey key, Func<string, string?>? lookupKnownPubKey = null, CancellationToken ct = default)
    {
        if (!firstFrame.StartsWith(HelloTag, StringComparison.Ordinal))
            throw new LinkException("E2E_PROTOCOL", "不是加密握手");
        var doc = XElement.Parse(firstFrame[(HelloTag.Length + 1)..]);
        var clientKeyId = (string?)doc.Element("KeyId") ?? "";
        var clientPub = (string?)doc.Element("PubKeyPem") ?? "";
        var clientEph = (string?)doc.Element("Eph") ?? "";
        var clientNonce = (string?)doc.Element("Nonce") ?? "";
        var clientSig = (string?)doc.Element("Sig") ?? "";
        var clientTs = long.TryParse((string?)doc.Element("Ts"), out var t) ? t : 0;

        var verifyPub = lookupKnownPubKey?.Invoke(clientKeyId);
        if (string.IsNullOrEmpty(verifyPub)) verifyPub = clientPub;
        var vr = LinkSigning.Verify(clientKeyId, verifyPub, "e2e-hello\n" + clientEph, clientTs, clientNonce, clientSig);
        if (!vr.IsValid) throw new LinkException("E2E_BAD_SIGNATURE", "客户端握手签名无效：" + vr.Message);

        var link = new EncryptedLink(accepted);
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var myEph = Convert.ToBase64String(ecdh.ExportSubjectPublicKeyInfo());
        var se = key.Sign("e2e-welcome\n" + myEph);
        var welcome = new XElement("e2e",
            new XElement("KeyId", se.ClientId),
            new XElement("PubKeyPem", key.PublicKeyPem),
            new XElement("Eph", myEph),
            new XElement("Nonce", se.Nonce),
            new XElement("Ts", se.Timestamp),
            new XElement("Sig", se.SignatureBase64),
            new XElement("Agent", Environment.MachineName));
        await link.WriteRawAsync(WelcomeTag + "\n" + welcome.ToString(SaveOptions.DisableFormatting), ct);

        var derived = DeriveKey(ecdh, clientEph, clientNonce, se.Nonce);
        link._aes = new AesGcm(derived, 16);
        link.State = LinkState.Connected;
        return link;
    }

    private static byte[] DeriveKey(ECDiffieHellman mine, string peerEphB64, string clientNonce, string serverNonce)
    {
        using var peer = ECDiffieHellman.Create();
        peer.ImportSubjectPublicKeyInfo(Convert.FromBase64String(peerEphB64), out _);
        var shared = mine.DeriveKeyMaterial(peer.PublicKey);
        var extra = Encoding.UTF8.GetBytes(clientNonce + "|" + serverNonce);
        var buf = new byte[shared.Length + extra.Length];
        Buffer.BlockCopy(shared, 0, buf, 0, shared.Length);
        Buffer.BlockCopy(extra, 0, buf, shared.Length, extra.Length);
        return SHA256.HashData(buf);
    }

    // ————— ILink —————
    public Task ConnectAsync(string endpoint, CancellationToken ct = default)
        => throw new NotSupportedException("请用 EncryptedLink.ConnectAsync(endpoint, key, …)");

    public async Task SendAsync(MessageFrame frame, CancellationToken ct = default)
    {
        var aes = _aes ?? throw new LinkException("NOT_CONNECTED", "还没握手");
        var plain = Encoding.UTF8.GetBytes(frame.Text);
        var nonce = new byte[12];
        WriteSeq(nonce, _sendSeq);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        aes.Encrypt(nonce, plain, cipher, tag);
        var payload = new byte[12 + cipher.Length + 16];
        Buffer.BlockCopy(nonce, 0, payload, 0, 12);
        Buffer.BlockCopy(cipher, 0, payload, 12, cipher.Length);
        Buffer.BlockCopy(tag, 0, payload, 12 + cipher.Length, 16);
        _sendSeq++;
        await WriteRawAsync(Tag + Convert.ToBase64String(payload), ct);
    }

    public async Task<MessageFrame?> ReceiveAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        var text = await ReadRawAsync(timeout, ct);
        if (text is null) return null;
        if (!text.StartsWith(Tag, StringComparison.Ordinal))
            throw new LinkException("E2E_PROTOCOL", "收到的不是加密帧");
        var aes = _aes ?? throw new LinkException("NOT_CONNECTED", "还没握手");
        var payload = Convert.FromBase64String(text[Tag.Length..]);
        if (payload.Length < 12 + 16) throw new LinkException("E2E_PROTOCOL", "加密帧太短");
        var nonce = payload.AsSpan(0, 12).ToArray();
        var cipher = payload.AsSpan(12, payload.Length - 12 - 16).ToArray();
        var tag = payload.AsSpan(payload.Length - 16).ToArray();
        var seq = ReadSeq(nonce);
        if (seq != _recvSeq)
            throw new LinkException("E2E_REPLAY", $"序号不符（期待 {_recvSeq} 收到 {seq}）");
        var plain = new byte[cipher.Length];
        aes.Decrypt(nonce, cipher, tag, plain);
        _recvSeq++;
        return new MessageFrame(Encoding.UTF8.GetString(plain));
    }

    public Task CloseAsync()
    {
        State = LinkState.Disconnected;
        _stream?.Dispose();
        _client?.Dispose();
        _aes?.Dispose();
        _aes = null;
        _stream = null;
        _client = null;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => new(CloseAsync());

    private NetworkStream RequireStream()
        => _stream ?? throw new LinkException("NOT_CONNECTED", "没连接");

    private async Task WriteRawAsync(string text, CancellationToken ct)
    {
        var stream = RequireStream();
        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length > MaxFrameBytes) throw new LinkException("FRAME_TOO_LARGE", "单帧太大");
        var header = BitConverter.GetBytes(bytes.Length);
        await stream.WriteAsync(header, ct);
        await stream.WriteAsync(bytes, ct);
        await stream.FlushAsync(ct);
    }

    private async Task<string?> ReadRawAsync(TimeSpan timeout, CancellationToken ct)
    {
        var stream = RequireStream();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        var header = new byte[4];
        try
        {
            await ReadExactlyAsync(stream, header, cts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
        }
        var len = BitConverter.ToInt32(header, 0);
        if (len <= 0 || len > MaxFrameBytes) throw new LinkException("PROTOCOL", $"帧长 {len} 非法");
        var body = new byte[len];
        await ReadExactlyAsync(stream, body, cts.Token);
        return Encoding.UTF8.GetString(body);
    }

    private static async Task ReadExactlyAsync(NetworkStream s, byte[] buf, CancellationToken ct)
    {
        var read = 0;
        while (read < buf.Length)
        {
            var n = await s.ReadAsync(buf.AsMemory(read), ct);
            if (n == 0) throw new LinkException("CLOSED", "对端已断开");
            read += n;
        }
    }

    private static void WriteSeq(byte[] nonce, long seq)
    {
        var b = BitConverter.GetBytes(seq);
        Buffer.BlockCopy(b, 0, nonce, 0, 8);
    }

    private static long ReadSeq(byte[] nonce) => BitConverter.ToInt64(nonce, 0);
    /// <summary>从一条刚接受的 TCP 连接读第一帧原文（4 字节长度 + UTF-8 文本）。超时返回 null。
    /// 服务端用它窥探首帧：是 ENC1HELLO 就走加密握手，否则按老明文处理。</summary>
    public static async Task<string?> ReadRawFrameAsync(TcpClient client, TimeSpan timeout, CancellationToken ct = default)
    {
        var s = client.GetStream();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        var header = new byte[4];
        try { await ReadExactlyAsync(s, header, cts.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        var len = BitConverter.ToInt32(header, 0);
        if (len <= 0 || len > MaxFrameBytes) throw new LinkException("PROTOCOL", $"帧长 {len} 非法");
        var body = new byte[len];
        await ReadExactlyAsync(s, body, cts.Token);
        return Encoding.UTF8.GetString(body);
    }

}
