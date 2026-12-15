using System.Xml.Serialization;

namespace SecureLink;

/// <summary>
/// 通道的「工作状况」快照 —— 跨 session 续连用。
///
/// 为什么要它：通道状态（连没连）本身活不过一次进程退出；
/// 而「上次跟谁传了什么、成没成」才是新 session 醒来后真正要知道的。
/// 闸门状态回答「能不能用」，这一组回答「上次做到哪」。
/// </summary>
[XmlRoot("LinkStatus")]
public sealed class LinkStatusSnapshot
{
    /// <summary>最近一次通信的对端（host:port）。</summary>
    [XmlElement("LastPeer")]
    public string? LastPeer { get; set; }

    /// <summary>最近一次通信时刻（ISO-8601）。</summary>
    [XmlElement("LastAt")]
    public string? LastAt { get; set; }

    /// <summary>最近一次传输的类型：文件 / 技能包。</summary>
    [XmlElement("LastKind")]
    public string? LastKind { get; set; }

    /// <summary>最近一次传输的名字（文件名或包名）。</summary>
    [XmlElement("LastName")]
    public string? LastName { get; set; }

    /// <summary>最近一次传输的字节数。</summary>
    [XmlElement("LastBytes")]
    public long LastBytes { get; set; }

    /// <summary>最近一次传输是否成功。</summary>
    [XmlElement("LastOk")]
    public bool LastOk { get; set; }

    /// <summary>最近一次失败的原因（成功时为空）。</summary>
    [XmlElement("LastError")]
    public string? LastError { get; set; }

    /// <summary>累计发出次数。</summary>
    [XmlElement("SendCount")]
    public long SendCount { get; set; }

    /// <summary>累计收到次数。</summary>
    [XmlElement("ReceiveCount")]
    public long ReceiveCount { get; set; }

    // ===== 服务运行信息（serve 在跑时才有值；窗口靠它显示监听地址与接收目录）=====

    /// <summary>正在监听的地址:端口。空 = 当前没有在 serve。</summary>
    [XmlElement("ServingAt")]
    public string? ServingAt { get; set; }

    /// <summary>监听启动时刻（ISO-8601）。</summary>
    [XmlElement("ServingSince")]
    public string? ServingSince { get; set; }

    /// <summary>接收目录。</summary>
    [XmlElement("ServingDest")]
    public string? ServingDest { get; set; }

    /// <summary>
    /// 本实例的 WB-AGENT 名称（serve 时用 --agent 设定）。
    /// 空 = 没设过身份（旧行为：任何能连到端口的客户端都能连入）。
    /// 同一台主机上跑多个 WB 实例时，靠它分清「你找的是哪一个实例」。
    /// </summary>
    [XmlElement("AgentName")]
    public string? AgentName { get; set; }

    /// <summary>本实例的配对码（serve 时用 --code 设定；没给就自动生成六位）。</summary>
    [XmlElement("PairCode")]
    public string? PairCode { get; set; }
}

/// <summary>只读的工作状况，给命令行汇报用。</summary>
public sealed record LinkStatus(
    string? LastPeer,
    DateTimeOffset? LastAt,
    string? LastKind,
    string? LastName,
    long LastBytes,
    bool LastOk,
    string? LastError,
    long SendCount,
    long ReceiveCount);

/// <summary>
/// 状态文件的读写。默认落 ~/.securelink/status.xml；
/// 环境变量 SLT_STATE_FILE 可改（测试用）。
/// 写一律「先写临时文件再原子替换」，避免断电写出半个文件。
///
/// 为什么放在用户主目录而不是工作区：wb reset 清的是事件流，
/// 家目录下的状态文件不在它的清理范围内 —— 连接不该因为换 session 就断。
/// </summary>
public static class LinkStateStore
{
    public static string DefaultPath()
    {
        var env = Environment.GetEnvironmentVariable("SLT_STATE_FILE");
        if (!string.IsNullOrEmpty(env)) return env;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".securelink", "status.xml");
    }

    public static LinkStatusSnapshot Load(string path)
    {
        if (!File.Exists(path)) return new LinkStatusSnapshot();
        try
        {
            var ser = new XmlSerializer(typeof(LinkStatusSnapshot));
            using var r = File.OpenRead(path);
            return (LinkStatusSnapshot?)ser.Deserialize(r) ?? new LinkStatusSnapshot();
        }
        catch
        {
            // 状态文件坏了：按「没有记录」处理，绝不因此放宽任何行为
            return new LinkStatusSnapshot();
        }
    }

    public static void Save(string path, LinkStatusSnapshot snap)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        // 临时文件名必须唯一：发送端与接收端可能同时写同一个状态文件，
        // 固定叫 ".tmp" 会让两个进程撞车（实测：成功记录被失败记录覆盖）。
        var tmp = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
        var ser = new XmlSerializer(typeof(LinkStatusSnapshot));
        using (var w = File.Create(tmp))
            ser.Serialize(w, snap);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>记一次成功传输（发送或接收）。</summary>
    public static void RecordOk(string path, string peer, string kind, string name, long bytes, bool sending)
    {
        var s = Load(path);
        s.LastPeer = peer;
        s.LastAt = DateTimeOffset.Now.ToString("O");
        s.LastKind = kind;
        s.LastName = name;
        s.LastBytes = bytes;
        s.LastOk = true;
        s.LastError = null;
        if (sending) s.SendCount++; else s.ReceiveCount++;
        Save(path, s);

        // 2026-12-06 · OC 交接 P0-1：同一笔也写进对端登记表。
        // 放在这里而不是六个调用点，是因为「状态文件与登记表一起更新」是同一条规则，
        // 抄六遍迟早漏一处 —— 一处实现。
        LinkPeerBook.RecordOk(LinkPeerBook.PathForState(path), peer, kind, name, bytes, sending);
    }

    /// <summary>记一次失败 —— 失败也要留痕，否则新 session 会以为「什么都没发生过」。</summary>
    public static void RecordFail(string path, string peer, string kind, string? name, string error, bool sending)
    {
        var s = Load(path);
        s.LastPeer = peer;
        s.LastAt = DateTimeOffset.Now.ToString("O");
        s.LastKind = kind;
        s.LastName = name;
        s.LastOk = false;
        s.LastError = error;
        if (sending) s.SendCount++; else s.ReceiveCount++;
        Save(path, s);

        LinkPeerBook.RecordFail(LinkPeerBook.PathForState(path), peer, kind, name, error, sending);
    }

    /// <summary>serve 启动时写入：窗口据此显示「正在监听 地址:端口」。</summary>
    public static void MarkServing(string path, string at, string dest)
    {
        var s = Load(path);
        s.ServingAt = at;
        s.ServingSince = DateTimeOffset.Now.ToString("O");
        s.ServingDest = dest;
        Save(path, s);
    }

    /// <summary>serve 停止时清除：窗口据此显示「未在监听」。</summary>
    public static void ClearServing(string path)
    {
        var s = Load(path);
        s.ServingAt = null;
        s.ServingSince = null;
        s.ServingDest = null;
        s.AgentName = null;
        s.PairCode = null;
        Save(path, s);
    }

    /// <summary>写入本实例身份（serve 启动时调）。</summary>
    public static void SetIdentity(string path, string agent, string code)
    {
        var s = Load(path);
        s.AgentName = agent;
        s.PairCode = code;
        Save(path, s);
    }

    /// <summary>读本实例身份；没设过返回 (null, null)。</summary>
    public static (string? Agent, string? Code) ReadIdentity(string path)
    {
        var s = Load(path);
        return (s.AgentName, s.PairCode);
    }

    /// <summary>服务运行信息（只读，给窗口与 status 用）。</summary>
    public static (string? At, DateTimeOffset? Since, string? Dest) ReadServing(string path)
    {
        var s = Load(path);
        return (s.ServingAt,
                DateTimeOffset.TryParse(s.ServingSince, out var since) ? since : null,
                s.ServingDest);
    }

    public static LinkStatus Read(string path)
    {
        var s = Load(path);
        return new LinkStatus(
            s.LastPeer,
            DateTimeOffset.TryParse(s.LastAt, out var at) ? at : null,
            s.LastKind, s.LastName, s.LastBytes, s.LastOk, s.LastError,
            s.SendCount, s.ReceiveCount);
    }
}