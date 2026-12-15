using System.Xml.Linq;

namespace SecureLink;

/// <summary>
/// 实例身份：WB-AGENT 名称 + 配对码。
///
/// 为什么需要它：同一台主机上可能同时跑多个 WB 实例（各开各的端口）。
/// 只靠「地址:端口」认人时，连上去不保证连到「我想找的那个实例」——
/// 端口被别的实例占了、或者换了一台机器同一个端口，都认错人。
/// 所以在 IP+端口之外，再加两样：实例名（WB-AGENT）与配对码。
/// 服务端启动时设定，客户端连接时先报，对不上就拒。
/// </summary>
public sealed record LinkIdentity(string AgentName, string PairCode);

/// <summary>
/// 握手帧：连接后的第一句。通道只搬文本，握手是通道之上的第一层。
///
/// 形状（沿用 transfer 帧的 kind 分派）：
///   hello    agent="…" code="…"   — 客户端先报身份
///   welcome  agent="…"             — 服务端确认「你找的就是我」
///   denied   reason="…"            — 服务端拒（名称不对 / 配对码不对）
/// </summary>
public static class LinkHandshake
{
    public const string KindHello = "hello";
    public const string KindWelcome = "welcome";
    public const string KindDenied = "denied";

    /// <summary>生成六位数字配对码（不足六位前补零）。</summary>
    public static string NewCode() => Random.Shared.Next(0, 1_000_000).ToString("D6");

    public static XElement HelloFrame(string agent, string code, string? initiator = null)
    {
        var x = new XElement("transfer",
            new XAttribute("kind", KindHello),
            new XAttribute("agent", agent),
            new XAttribute("code", code));
        if (!string.IsNullOrEmpty(initiator)) x.Add(new XAttribute("as", initiator));
        return x;
    }

    public static XElement WelcomeFrame(string agent)
        => new("transfer", new XAttribute("kind", KindWelcome), new XAttribute("agent", agent));

    public static XElement DeniedFrame(string reason)
        => new("transfer", new XAttribute("kind", KindDenied), new XAttribute("reason", reason));

    /// <summary>服务端：校验客户端的 hello 帧。返回 (是否通过, 拒绝原因)。</summary>
    public static (bool Ok, string? Reason) Verify(XElement hello, string agentName, string pairCode)
    {
        var agent = (string?)hello.Attribute("agent") ?? "";
        var code = (string?)hello.Attribute("code") ?? "";
        if (!string.Equals(agent, agentName, StringComparison.Ordinal))
            return (false, "AGENT_MISMATCH: 本实例叫 " + agentName + "，你找的是 " + agent);
        if (!string.Equals(code, pairCode, StringComparison.Ordinal))
            return (false, "BAD_CODE: 配对码不对");
        return (true, null);
    }

    /// <summary>客户端：先发 hello 再等欢迎；被拒即抛 LinkException("DENIED", 原因)。</summary>
    public static async Task HelloAsync(ILink link, string agent, string code, string? initiator = null, CancellationToken ct = default)
    {
        await link.SendAsync(new MessageFrame(HelloFrame(agent, code, initiator).ToString()), ct);
        var rep = await link.ReceiveAsync(TimeSpan.FromSeconds(15), ct)
            ?? throw new LinkException("HELLO_TIMEOUT", "对端没有回应 hello");
        var x = XElement.Parse(rep.Text);
        var kind = (string?)x.Attribute("kind") ?? "";
        if (kind == KindWelcome) return;
        var reason = (string?)x.Attribute("reason") ?? "对端拒绝";
        throw new LinkException("DENIED", reason);
    }
}