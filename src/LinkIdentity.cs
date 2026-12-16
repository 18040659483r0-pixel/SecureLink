using System.Globalization;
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

    public static XElement HelloFrame(string agent, string code, string? initiator = null, LocalSigningKey? key = null)
    {
        var x = new XElement("transfer",
            new XAttribute("kind", KindHello),
            new XAttribute("agent", agent),
            new XAttribute("code", code));
        if (!string.IsNullOrEmpty(initiator)) x.Add(new XAttribute("as", initiator));
        if (key is not null) AddSignature(x, key, "hello", agent, code);
        return x;
    }

    public static XElement WelcomeFrame(string agent, LocalSigningKey? key = null)
    {
        var x = new XElement("transfer", new XAttribute("kind", KindWelcome), new XAttribute("agent", agent));
        if (key is not null) AddSignature(x, key, "welcome", agent, "");
        return x;
    }

    /// <summary>往帧里加签名材料：keyid / ts / nonce / sig 四个属性 + pubkey 子元素。签的是「动作 + 第一参 + 第二参」。</summary>
    private static void AddSignature(XElement x, LocalSigningKey key, string action, string a, string b)
    {
        var se = key.Sign(SigningRaw(action, a, b));
        x.Add(new XAttribute("keyid", se.ClientId));
        x.Add(new XAttribute("ts", se.Timestamp.ToString(CultureInfo.InvariantCulture)));
        x.Add(new XAttribute("nonce", se.Nonce));
        x.Add(new XAttribute("sig", se.SignatureBase64));
        x.Add(new XElement("pubkey", key.PublicKeyPem));
    }

    public static string SigningRaw(string action, string a, string b) => action + "\n" + a + "\n" + b;

    public static XElement DeniedFrame(string reason)
        => new("transfer", new XAttribute("kind", KindDenied), new XAttribute("reason", reason));

    /// <summary>服务端：校验客户端的 hello 帧。返回 (是否通过, 拒绝原因)。</summary>
    public static (bool Ok, string? Reason) Verify(XElement hello, string agentName, string pairCode)
    {
        var (ok, reason, _) = VerifyKeyed(hello, agentName, pairCode, null);
        return (ok, reason);
    }

    /// <summary>
    /// 带钥匙的校验（2026-12-17）：帧里有 keyid + sig 时先验签（防伪造）；
    /// 这把钥匙若已在 trustedKeysPath 的目的地「认过」（配过对），就直接放行 —— 不再看配对码。
    /// 没签名的老帧仍按原样比对实例名与配对码（向后兼容）。
    /// </summary>
    public static (bool Ok, string? Reason, string? KeyId) VerifyKeyed(
        XElement hello, string agentName, string pairCode, string? trustedKeysPath)
    {
        var agent = (string?)hello.Attribute("agent") ?? "";
        var code = (string?)hello.Attribute("code") ?? "";
        var keyId = (string?)hello.Attribute("keyid") ?? "";
        var sig = (string?)hello.Attribute("sig") ?? "";
        var ts = (string?)hello.Attribute("ts") ?? "";
        var nonce = (string?)hello.Attribute("nonce") ?? "";

        if (!string.IsNullOrEmpty(keyId) || !string.IsNullOrEmpty(sig))
        {
            var pubkey = (string?)hello.Element("pubkey") ?? "";
            if (string.IsNullOrEmpty(keyId) || string.IsNullOrEmpty(sig) || string.IsNullOrEmpty(pubkey))
                return (false, "BAD_KEY: 签名材料不全（要 keyid + sig + pubkey）", null);
            if (!string.Equals(LocalSigningKey.ComputeKeyId(pubkey), keyId, StringComparison.Ordinal))
                return (false, "BAD_KEY: 公钥与指纹不符", null);
            if (!long.TryParse(ts, out var t))
                return (false, "BAD_SIGNATURE: 时间戳不合法", null);
            var raw = SigningRaw((string?)hello.Attribute("kind") ?? "hello", agent, code);
            var vr = LinkSigning.Verify(keyId, pubkey, raw, t, nonce, sig);
            if (!vr.IsValid)
                return (false, "BAD_SIGNATURE: " + vr.Message, null);

            // 验签通过：这把钥匙是否已经认过？认过 ⇒ 直接放行（配对码都不用再对）
            if (!string.IsNullOrEmpty(trustedKeysPath) && TrustedKeys.Find(trustedKeysPath, keyId) is not null)
                return (true, null, keyId);

            // 没认过：仍按老规矩比对实例名与配对码；对上了就把它记住
            if (!string.Equals(agent, agentName, StringComparison.Ordinal))
                return (false, "AGENT_MISMATCH: 本实例叫 " + agentName + "，你找的是 " + agent, null);
            if (!string.Equals(code, pairCode, StringComparison.Ordinal))
                return (false, "BAD_CODE: 配对码不对", null);
            if (!string.IsNullOrEmpty(trustedKeysPath))
                TrustedKeys.Remember(trustedKeysPath, keyId, (string?)hello.Attribute("as") ?? agent, pubkey);
            return (true, null, keyId);
        }

        if (!string.Equals(agent, agentName, StringComparison.Ordinal))
            return (false, "AGENT_MISMATCH: 本实例叫 " + agentName + "，你找的是 " + agent, null);
        if (!string.Equals(code, pairCode, StringComparison.Ordinal))
            return (false, "BAD_CODE: 配对码不对", null);
        return (true, null, null);
    }

    /// <summary>客户端：先发 hello 再等欢迎；被拒即抛 LinkException("DENIED", 原因)。</summary>
    public static async Task HelloAsync(ILink link, string agent, string code, string? initiator = null,
        CancellationToken ct = default, LocalSigningKey? key = null, string? trustedKeysPath = null)
    {
        await link.SendAsync(new MessageFrame(HelloFrame(agent, code, initiator, key).ToString()), ct);
        var rep = await link.ReceiveAsync(TimeSpan.FromSeconds(15), ct)
            ?? throw new LinkException("HELLO_TIMEOUT", "对端没有回应 hello");
        var x = XElement.Parse(rep.Text);
        var kind = (string?)x.Attribute("kind") ?? "";
        if (kind == KindWelcome)
        {
            // welcome 带服务端签名时验一下，并把这把服务端钥匙记住（以后认钥匙不认名字）
            var wk = (string?)x.Attribute("keyid") ?? "";
            var ws = (string?)x.Attribute("sig") ?? "";
            var wp = (string?)x.Element("pubkey") ?? "";
            if (!string.IsNullOrEmpty(wk) && !string.IsNullOrEmpty(ws) && !string.IsNullOrEmpty(wp))
            {
                var wa = (string?)x.Attribute("agent") ?? "";
                if (!string.Equals(LocalSigningKey.ComputeKeyId(wp), wk, StringComparison.Ordinal))
                    throw new LinkException("BAD_KEY", "welcome 公钥与指纹不符");
                if (!long.TryParse((string?)x.Attribute("ts"), out var wt))
                    throw new LinkException("BAD_SIGNATURE", "welcome 时间戳不合法");
                var vr = LinkSigning.Verify(wk, wp, SigningRaw(KindWelcome, wa, ""), wt, (string?)x.Attribute("nonce") ?? "", ws);
                if (!vr.IsValid) throw new LinkException("BAD_SIGNATURE", "welcome 签名无效: " + vr.Message);
                if (!string.IsNullOrEmpty(trustedKeysPath)) TrustedKeys.Remember(trustedKeysPath, wk, wa, wp);
            }
            return;
        }
        var reason = (string?)x.Attribute("reason") ?? "对端拒绝";
        throw new LinkException("DENIED", reason);
    }
}