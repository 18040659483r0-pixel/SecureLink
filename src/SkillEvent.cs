using System.Xml.Serialization;

namespace SecureLink;

/// <summary>
/// 一条技能事件。只增不改 —— 历史不可回写。
///
/// 为什么要它：状态文件（LinkStatusSnapshot / GateSnapshot）只存「最后一笔」，
/// 回答得了「现在怎样」，回答不了「刚才发生了什么」。
/// 而主人要的正是后者：退出受控模式或断开可信连接时，agent 得知道
/// 期间传过哪些文件、落在哪、有没有失败 —— 才能决定怎么处置临时文件。
/// </summary>
public sealed class SkillEvent
{
    /// <summary>发生时刻（ISO-8601）。</summary>
    [XmlAttribute("at")]
    public string At { get; set; } = "";

    /// <summary>事件类型（封闭集，见 EventKinds）。</summary>
    [XmlAttribute("kind")]
    public string Kind { get; set; } = "";

    /// <summary>主体：文件名 / 工具名 / 包名。</summary>
    [XmlElement("Subject")]
    public string? Subject { get; set; }

    /// <summary>对端（host:port 或节点名）。</summary>
    [XmlElement("Peer")]
    public string? Peer { get; set; }

    /// <summary>补充说明：落点路径、字节数、错误原因。</summary>
    [XmlElement("Detail")]
    public string? Detail { get; set; }

    /// <summary>这条动作成没成。</summary>
    [XmlElement("Ok")]
    public bool Ok { get; set; } = true;
}

/// <summary>事件类型的封闭集。新增类型要同时改这里与两端的 UI 文案。</summary>
public static class EventKinds
{
    // ===== 两个技能共用 =====
    public const string ServeStarted = "serve-started";
    public const string ServeStopped = "serve-stopped";

    // ===== 窗口闸门（serve 拒起或被跳过时留痕）=====
    public const string UiGateBlocked = "ui-gate-blocked";
    public const string UiGateBypassed = "ui-gate-bypassed";

    // ===== SecureLink（可信连接 / 传输）=====
    public const string TrustPaired = "trust-paired";
    public const string TrustRejected = "trust-rejected";
    public const string FileSent = "file-sent";
    public const string FileReceived = "file-received";
    public const string BundleSent = "bundle-sent";
    public const string BundleReceived = "bundle-received";
    public const string TransferFailed = "transfer-failed";

    // ===== RemoteToolFace（工具面）=====
    public const string PairCodeIssued = "pair-code-issued";
    public const string GateOpened = "gate-opened";
    public const string GateClosed = "gate-closed";
    public const string GateRevoked = "gate-revoked";
    public const string ToolCalled = "tool-called";
    public const string ToolDenied = "tool-denied";
}

/// <summary>
/// 事件日志的落盘形状：一串按时间排好的事件。
/// 用元素而不是属性，是为以后加字段（来源、耗时）不破坏旧文件。
/// </summary>
[XmlRoot("SkillEvents")]
public sealed class EventLogDto
{
    [XmlElement("Event")]
    public SkillEvent[] Events { get; set; } = [];
}

/// <summary>
/// 事件日志的读写。默认落「与状态文件同目录的 events.xml」。
///
/// 写策略：读出全部 → 追加一条 → 整体写回（先写唯一临时文件再原子替换）。
/// 为什么不做真正的 append：XML 要闭环才能解析，追加写要么破坏良构，
/// 要么引入复杂的分块格式；事件量本来就小（一次会话几十条），整体重写更稳。
/// 「只增不改」靠的是算法：旧条目不删不改，只往后加。
/// </summary>
public static class EventStore
{
    /// <summary>最近事件保留条数。超出时丢弃最老的 —— 保留窗口足够定位「刚才发生了什么」。</summary>
    public const int MaxEvents = 500;

    public static string DefaultPathFor(string statePath)
        => Path.Combine(Path.GetDirectoryName(statePath) ?? ".", "events.xml");

    public static EventLogDto Load(string path)
    {
        if (!File.Exists(path)) return new EventLogDto();
        try
        {
            var ser = new XmlSerializer(typeof(EventLogDto));
            using var r = File.OpenRead(path);
            return (EventLogDto?)ser.Deserialize(r) ?? new EventLogDto();
        }
        catch
        {
            // 事件文件坏了：返回空而不是崩 —— 日志坏了不该阻断业务
            return new EventLogDto();
        }
    }

    public static void Append(string path, string kind, string? subject = null,
        string? peer = null, string? detail = null, bool ok = true)
    {
        var log = Load(path);
        var list = log.Events.ToList();
        list.Add(new SkillEvent
        {
            At = DateTimeOffset.Now.ToString("O"),
            Kind = kind,
            Subject = subject,
            Peer = peer,
            Detail = detail,
            Ok = ok,
        });
        if (list.Count > MaxEvents) list = list.Skip(list.Count - MaxEvents).ToList();

        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        // 临时文件名唯一：服务端与客户端可能同时写（实测过撞车）
        var tmp = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        var ser = new XmlSerializer(typeof(EventLogDto));
        using (var w = File.Create(tmp))
            ser.Serialize(w, new EventLogDto { Events = list.ToArray() });
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>读最近 N 条（新的在后）。给命令行的 events 命令与 UI 用。</summary>
    public static IReadOnlyList<SkillEvent> Recent(string path, int count = 20)
    {
        var log = Load(path);
        return log.Events.Skip(Math.Max(0, log.Events.Length - count)).ToArray();
    }
}
