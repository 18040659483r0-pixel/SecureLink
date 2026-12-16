namespace SecureLink;

/// <summary>
/// 首帧已被窥探、要原样还给上层的通道包装：第一次 ReceiveAsync 返回这一帧，之后委托给真正的通道。
/// 为什么需要：服务端要先看首帧才知道是加密握手还是老明文；看完不能丢，得把这一帧交回给处理逻辑。
/// </summary>
public sealed class PrefetchedLink : ILink
{
    private readonly ILink _inner;
    private string? _pending;

    public PrefetchedLink(ILink inner, string firstFrame)
    {
        _inner = inner;
        _pending = firstFrame;
    }

    public LinkState State => _inner.State;

    public Task ConnectAsync(string endpoint, CancellationToken ct = default)
        => throw new NotSupportedException("PrefetchedLink 只用于已接受的连接");

    public Task SendAsync(MessageFrame frame, CancellationToken ct = default) => _inner.SendAsync(frame, ct);

    public Task<MessageFrame?> ReceiveAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        if (_pending is not null)
        {
            var t = _pending;
            _pending = null;
            return Task.FromResult<MessageFrame?>(new MessageFrame(t));
        }
        return _inner.ReceiveAsync(timeout, ct);
    }

    public Task CloseAsync() => _inner.CloseAsync();

    public ValueTask DisposeAsync() => _inner.DisposeAsync();
}
