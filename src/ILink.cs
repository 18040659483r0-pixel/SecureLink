using System;

namespace SecureLink;

/// <summary>
/// 通道状态。四态互斥，不存其它中间态。
/// </summary>
public enum LinkState
{
    Disconnected,
    Connecting,
    Connected,
    Failed,
}

/// <summary>
/// 一帧文本。通道只搬文本，不解释内容；解释权归 RemoteToolFace。
/// 约定：帧内放的是信封 XML 全文。
/// </summary>
public sealed record MessageFrame(string Text);

/// <summary>
/// 通道层错误。Code 是固定集合，跟协议错误码对齐到一档。
/// </summary>
public sealed class LinkException : Exception
{
    public string Code { get; }

    public LinkException(string code, string message) : base(message)
    {
        Code = code;
    }

    public LinkException(string code, string message, Exception inner) : base(message, inner)
    {
        Code = code;
    }
}

/// <summary>
/// 通道抽象。SecureLink 的唯一契约。
/// 第一阶段只实现明文（PlaintextLink）；将来加密实现是同一接口的另一个类型 ——
/// 业务侧换实现时一行不改。
/// </summary>
public interface ILink : IAsyncDisposable
{
    /// <summary>当前状态。四态之一，读它不需要额外锁。</summary>
    LinkState State { get; }

    /// <summary>连接对端。endpoint 形状由实现定义（明文实现为 host:port）。</summary>
    Task ConnectAsync(string endpoint, CancellationToken ct = default);

    /// <summary>发送一帧。未连接即抛 LinkException(NOT_CONNECTED)。</summary>
    Task SendAsync(MessageFrame frame, CancellationToken ct = default);

    /// <summary>
    /// 接收一帧。超时返回 null（不是异常）；真正断开才抛 LinkException(CLOSED)。
    /// </summary>
    Task<MessageFrame?> ReceiveAsync(TimeSpan timeout, CancellationToken ct = default);

    /// <summary>主动断开。断开幂等：重复调用不报错。</summary>
    Task CloseAsync();
}
