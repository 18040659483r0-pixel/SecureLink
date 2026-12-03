using System.Net.Sockets;
using System.Text;

namespace SecureLink;

/// <summary>
/// 第一阶段明文实现：TCP 直连，帧长前缀 + UTF-8 正文。
/// 只允许本机回环与局域网使用（见 SKILL.md 的边界）。
/// 加密实现是 ILink 的另一个类型，将来换实现不改调用方。
/// </summary>
public sealed class PlaintextLink : ILink
{
    private const int MaxFrameBytes = 16 * 1024 * 1024;

    private TcpClient? _client;
    private NetworkStream? _stream;

    public LinkState State { get; private set; } = LinkState.Disconnected;

    /// <summary>
    /// 从一条**已被接受**的 TCP 连接建通道（服务端一侧用）。
    ///
    /// 为什么需要它：ConnectAsync 是「主动去连」的那一半；
    /// 被连的那一半原本没有入口，导致服务端侧根本用不了这个通道 ——
    /// 只能靠反射塞私有字段（自测第一版就是这么干的，那是缺口不是技巧）。
    /// </summary>
    public static PlaintextLink FromAccepted(TcpClient accepted)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        return new PlaintextLink
        {
            _client = accepted,
            _stream = accepted.GetStream(),
            State = LinkState.Connected,
        };
    }

    public async Task ConnectAsync(string endpoint, CancellationToken ct = default)
    {
        if (State is not (LinkState.Disconnected or LinkState.Failed))
            throw new LinkException("WRONG_STATE", $"当前 {State}，不能连接");

        var colon = endpoint.LastIndexOf(':');
        if (colon <= 0)
            throw new LinkException("BAD_ENDPOINT", "endpoint 应为 host:port");
        var host = endpoint[..colon];
        if (!int.TryParse(endpoint[(colon + 1)..], out var port) || port is < 1 or > 65535)
            throw new LinkException("BAD_ENDPOINT", "端口不合法");

        State = LinkState.Connecting;
        try
        {
            _client = new TcpClient();
            await _client.ConnectAsync(host, port, ct);
            _stream = _client.GetStream();
            State = LinkState.Connected;
        }
        catch (Exception ex)
        {
            State = LinkState.Failed;
            _client?.Dispose();
            _client = null;
            _stream = null;
            throw new LinkException("CONNECT_FAILED", $"连不上 {endpoint}", ex);
        }
    }

    public async Task SendAsync(MessageFrame frame, CancellationToken ct = default)
    {
        var stream = RequireStream();
        var bytes = Encoding.UTF8.GetBytes(frame.Text);
        if (bytes.Length > MaxFrameBytes)
            throw new LinkException("FRAME_TOO_LARGE", $"单帧最多 {MaxFrameBytes} 字节");

        Span<byte> header = stackalloc byte[4];
        BitConverter.TryWriteBytes(header, bytes.Length);
        await stream.WriteAsync(header.ToArray(), ct);
        await stream.WriteAsync(bytes, ct);
        await stream.FlushAsync(ct);
    }

    public async Task<MessageFrame?> ReceiveAsync(TimeSpan timeout, CancellationToken ct = default)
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
        if (len <= 0 || len > MaxFrameBytes)
            throw new LinkException("PROTOCOL", $"帧长 {len} 非法");

        var body = new byte[len];
        await ReadExactlyAsync(stream, body, cts.Token);
        return new MessageFrame(Encoding.UTF8.GetString(body));
    }

    public Task CloseAsync()
    {
        State = LinkState.Disconnected;
        _stream?.Dispose();
        _client?.Dispose();
        _stream = null;
        _client = null;
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await CloseAsync();

    private NetworkStream RequireStream()
    {
        if (State != LinkState.Connected || _stream is null)
            throw new LinkException("NOT_CONNECTED", "尚未连接");
        return _stream;
    }

    private static async Task ReadExactlyAsync(Stream s, byte[] buffer, CancellationToken ct)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await s.ReadAsync(buffer.AsMemory(read), ct);
            if (n == 0) throw new LinkException("CLOSED", "对端已断开");
            read += n;
        }
    }
}
