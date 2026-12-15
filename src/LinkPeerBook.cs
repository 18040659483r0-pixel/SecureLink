using System.Xml.Serialization;

namespace SecureLink;

/// <summary>
/// 一个传输对端（我传过文件给谁 / 谁传过给我）。
/// 只存「关系描述与传输历史」，不含任何令牌或会话凭据 —— 拿到它也不能替你对对端做什么。
/// OC 交接 2026-12-04-CROSS-SESSION-CONNECTION.md 要的就是这份：
/// 新 session 醒来要知道「上次跟谁、传了什么、成没成」，不用再问一遍主人。
/// 命名带 Link 前缀：RemoteToolFace 引用了本库，同名会在同时 using 两边的文件里解析歧义。
/// </summary>
public sealed class LinkPeerRecord
{
    [XmlAttribute("endpoint")] public string Endpoint { get; set; } = "";
    [XmlAttribute("name")] public string Name { get; set; } = "";
    [XmlAttribute("firstSeen")] public string FirstSeen { get; set; } = "";
    [XmlAttribute("lastSeen")] public string LastSeen { get; set; } = "";
    [XmlAttribute("lastKind")] public string LastKind { get; set; } = "";
    [XmlAttribute("lastName")] public string LastName { get; set; } = "";
    [XmlAttribute("lastBytes")] public long LastBytes { get; set; }
    [XmlAttribute("lastOk")] public string LastOk { get; set; } = "";
    [XmlAttribute("lastError")] public string LastError { get; set; } = "";
    /// <summary>2026-12-06 · 版本握手：对端平台（windows/macos/linux），探询后写入。</summary>
    [XmlAttribute("platform")] public string Platform { get; set; } = "";
    /// <summary>版本握手：对端工具版本（如 1.1.0）—— 传之前就能看出「对面还是旧版」。</summary>
    [XmlAttribute("version")] public string Version { get; set; } = "";
    [XmlAttribute("sendCount")] public long SendCount { get; set; }
    [XmlAttribute("recvCount")] public long RecvCount { get; set; }
    /// <summary>
    /// 这条记录是哪个方向留下的：outbound = 我主动连它（endpoint 可回连）；
    /// inbound = 它连我（endpoint 是它的临时端口，**回连必失败**）。
    /// 2026-12-06 实测踩到：入站记成 127.0.0.1:64589 去探询，永远不可达。
    /// </summary>
    [XmlAttribute("direction")] public string Direction { get; set; } = "";
    [XmlAttribute("agent")] public string Agent { get; set; } = "";
}

/// <summary>登记表落盘形状。集合成员用数组（序列化器不跑构造函数）。</summary>
[XmlRoot("Peers")]
public sealed class LinkPeersSnapshot
{
    [XmlAttribute("version")] public string Version { get; set; } = "1";
    [XmlElement("Peer")] public LinkPeerRecord[] Peers { get; set; } = Array.Empty<LinkPeerRecord>();
}

/// <summary>
/// 登记表读写。默认落 ~/.securelink/peers.xml（与 status.xml 同目录）；
/// SLT_PEERS_FILE 可改。为测试隔离，提供「按状态文件路径推导」的 PathForState。
/// </summary>
public static class LinkPeerBook
{
    public static string DefaultPath()
    {
        var env = Environment.GetEnvironmentVariable("SLT_PEERS_FILE");
        if (!string.IsNullOrEmpty(env)) return env;
        return PathForState(LinkStateStore.DefaultPath());
    }

    /// <summary>与给定状态文件同目录的 peers.xml —— 测试换状态文件，登记表自动隔离。</summary>
    public static string PathForState(string statePath)
    {
        var dir = Path.GetDirectoryName(statePath) ?? ".";
        return Path.Combine(dir, "peers.xml");
    }

    public static LinkPeersSnapshot Load(string path)
    {
        if (!File.Exists(path)) return new LinkPeersSnapshot();
        try
        {
            var ser = new XmlSerializer(typeof(LinkPeersSnapshot));
            using var r = File.OpenRead(path);
            return (LinkPeersSnapshot?)ser.Deserialize(r) ?? new LinkPeersSnapshot();
        }
        catch { return new LinkPeersSnapshot(); }
    }

    public static void Save(string path, LinkPeersSnapshot snap)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
        var ser = new XmlSerializer(typeof(LinkPeersSnapshot));
        using (var w = File.Create(tmp)) ser.Serialize(w, snap);
        File.Move(tmp, path, overwrite: true);
    }

    public static void RecordOk(string path, string endpoint, string kind, string? name, long bytes, bool sending)
    {
        try
        {
            var snap = Load(path);
            var list = snap.Peers.ToList();
            var idx = list.FindIndex(p => string.Equals(p.Endpoint, endpoint, StringComparison.Ordinal));
            var now = DateTimeOffset.Now.ToString("O");
            if (idx >= 0)
            {
                var p = list[idx];
                p.LastSeen = now; p.LastKind = kind; p.LastName = name ?? "";
                p.LastBytes = bytes; p.LastOk = "true"; p.LastError = "";
                if (sending) p.SendCount++; else p.RecvCount++;
                list[idx] = p;
            }
            else
            {
                list.Add(new LinkPeerRecord
                {
                    Endpoint = endpoint, Name = endpoint.Split(':')[0],
                    FirstSeen = now, LastSeen = now, LastKind = kind, LastName = name ?? "",
                    LastBytes = bytes, LastOk = "true",
                    SendCount = sending ? 1 : 0, RecvCount = sending ? 0 : 1,
                    Direction = sending ? "outbound" : "inbound",
                });
            }
            snap.Peers = list.ToArray();
            Save(path, snap);
        }
        catch { }
    }

    public static void RecordFail(string path, string endpoint, string kind, string? name, string? error, bool sending)
    {
        try
        {
            var snap = Load(path);
            var list = snap.Peers.ToList();
            var idx = list.FindIndex(p => string.Equals(p.Endpoint, endpoint, StringComparison.Ordinal));
            var now = DateTimeOffset.Now.ToString("O");
            if (idx >= 0)
            {
                var p = list[idx];
                p.LastSeen = now; p.LastKind = kind; p.LastName = name ?? "";
                p.LastOk = "false"; p.LastError = error ?? "";
                list[idx] = p;
            }
            else
            {
                list.Add(new LinkPeerRecord
                {
                    Endpoint = endpoint, Name = endpoint.Split(':')[0],
                    FirstSeen = now, LastSeen = now, LastKind = kind, LastName = name ?? "",
                    LastOk = "false", LastError = error ?? "",
                    Direction = sending ? "outbound" : "inbound",
                });
            }
            snap.Peers = list.ToArray();
            Save(path, snap);
        }
        catch { }
    }
}
