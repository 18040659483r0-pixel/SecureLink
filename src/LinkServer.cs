using System.Net;
using System.Net.Sockets;
using System.Xml.Linq;

namespace SecureLink;

/// <summary>
/// 窗口自带的接收服务：窗口打开时在后台启动，窗口关掉即停。
/// 这样默认入口就是「一个窗口进程」——不再需要「窗口 + serve」两个进程。
/// 端口 / 绑定 / 接收目录 / 实例身份从环境变量取，给默认值：
///   SLT_PORT · SLT_BIND · SLT_DEST · SLT_AGENT · SLT_CODE
/// </summary>
public sealed class LinkServer
{
    private readonly string _statePath;
    private readonly string _eventPath;
    private readonly string _dest;
    private readonly IPAddress _address;
    private readonly int _port;
    private CancellationTokenSource? _cts;
    private TcpListener? _listener;

    /// <summary>本机签名钥匙的位置：与状态文件同目录的 signing.key；SLT_SIGNING_KEY 可改。</summary>
    public static string SigningKeyPathFor(string statePath)
    {
        var env = Environment.GetEnvironmentVariable("SLT_SIGNING_KEY");
        if (!string.IsNullOrEmpty(env)) return env;
        return Path.Combine(Path.GetDirectoryName(statePath) ?? ".", "signing.key");
    }

    public LinkServer(string statePath)
    {
        _statePath = statePath;
        _eventPath = EventStore.DefaultPathFor(statePath);
        _dest = Environment.GetEnvironmentVariable("SLT_DEST")
            ?? Path.Combine(Path.GetTempPath(), "slt-inbox");
        var bind = Environment.GetEnvironmentVariable("SLT_BIND") ?? "any";
        _address = string.IsNullOrWhiteSpace(bind) || bind.Equals("any", StringComparison.OrdinalIgnoreCase)
            ? IPAddress.Any : IPAddress.Parse(bind);
        _port = int.TryParse(Environment.GetEnvironmentVariable("SLT_PORT"), out var p) && p is > 0 and <= 65535 ? p : 8790;
    }

    public void Start()
    {
        try
        {
            Directory.CreateDirectory(_dest);
            var agent = Environment.GetEnvironmentVariable("SLT_AGENT")
                ?? LinkStateStore.ReadIdentity(_statePath).Agent;
            var code = Environment.GetEnvironmentVariable("SLT_CODE")
                ?? LinkStateStore.ReadIdentity(_statePath).Code;
            if (!string.IsNullOrEmpty(agent) && string.IsNullOrEmpty(code))
                code = LinkHandshake.NewCode();
            if (!string.IsNullOrEmpty(agent)) LinkStateStore.SetIdentity(_statePath, agent!, code ?? "");
            Console.WriteLine("[link-server] " + _address + ":" + _port + " → " + _dest);

            var listener = new TcpListener(_address, _port);
            try { listener.Start(); }
            catch (SocketException)
            {
                Console.WriteLine("[link-server] 端口 " + _port + " 已被占用 —— 服务未启动（可能另一个窗口实例已在运行）。");
                return;
            }
            _listener = listener;
            LinkStateStore.MarkServing(_statePath, _address + ":" + _port, _dest);
            EventStore.Append(_eventPath, EventKinds.ServeStarted, subject: "window", peer: _address + ":" + _port);

            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        var accepted = await listener.AcceptTcpClientAsync(ct);
                        _ = Task.Run(() => HandleOneAsync(accepted, _dest, ct), ct);
                    }
                }
                catch (OperationCanceledException) { }
                catch (ObjectDisposedException) { }
                finally { listener.Stop(); }
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine("[link-server] 启动失败: " + ex.Message);
        }
    }

    public void Stop()
    {
        try
        {
            _cts?.Cancel();
            _listener?.Stop();
            LinkStateStore.ClearServing(_statePath);
            EventStore.Append(_eventPath, EventKinds.ServeStopped, subject: "window");
        }
        catch { }
    }

    private async Task HandleOneAsync(TcpClient accepted, string dest, CancellationToken ct)
    {
        var from = accepted.Client.RemoteEndPoint?.ToString() ?? "?";
        var sp = _statePath;
        try
        {
            await using var link = await ServerLink.AcceptAsync(accepted, sp, ct);
            if (link is null) return;
            var peek = await link.ReceiveAsync(TimeSpan.FromSeconds(120), ct);
            if (peek is null) return;

            var x = XElement.Parse(peek.Text);
            var kind = (string?)x.Attribute("kind") ?? "";

            var (myAgent, myCode) = LinkStateStore.ReadIdentity(sp);
            if (kind == LinkHandshake.KindHello)
            {
                if (!string.IsNullOrEmpty(myAgent))
                {
                    // 带钥匙的校验：验签 + 「认过即放行」（trusted-keys.xml 与状态文件同目录）
                    var (ok, reason, keyId) = LinkHandshake.VerifyKeyed(x, myAgent, myCode ?? "", TrustedKeys.PathForState(sp));
                    if (!ok)
                    {
                        await link.SendAsync(new MessageFrame(LinkHandshake.DeniedFrame(reason!).ToString()), ct);
                        EventStore.Append(_eventPath, EventKinds.TrustRejected, subject: "hello", peer: from, detail: reason!, ok: false);
                        return;
                    }
                    if (!string.IsNullOrEmpty(keyId))
                        EventStore.Append(_eventPath, EventKinds.TrustPaired, subject: "hello-key", peer: keyId!,
                            detail: "按钥匙认人（记住的公钥）", ok: true);
                }
                LocalSigningKey? myKey = null;
                try { myKey = LocalSigningKey.LoadOrCreate(SigningKeyPathFor(sp)); } catch { }
                await link.SendAsync(new MessageFrame(LinkHandshake.WelcomeFrame(myAgent ?? "", myKey).ToString()), ct);
                myKey?.Dispose();
                peek = await link.ReceiveAsync(TimeSpan.FromSeconds(120), ct);
                if (peek is null) return;
                x = XElement.Parse(peek.Text);
                kind = (string?)x.Attribute("kind") ?? "";
            }
            else if (!string.IsNullOrEmpty(myAgent) && kind != "ping")
            {
                var reason = "NEED_HELLO: 本实例 " + myAgent + " 要求先报实例名与配对码";
                await link.SendAsync(new MessageFrame(LinkHandshake.DeniedFrame(reason).ToString()), ct);
                return;
            }

            if (kind == "bundle-begin")
            {
                var bt = new SkillBundleTransfer(link);
                var r = await bt.ReceiveBundleNextAsync(dest, x, TimeSpan.FromSeconds(600), ct);
                LinkStateStore.RecordOk(sp, from, "bundle", r.Name, r.Bytes, sending: false);
                EventStore.Append(_eventPath, EventKinds.BundleReceived, subject: r.Name, peer: from,
                    detail: r.Files + " 个文件 · " + r.Bytes + " 字节 → " + r.SavedDirectory);
            }
            else if (kind == "begin")
            {
                var ft = new FileTransfer(link);
                var r = await ft.ReceiveNextAsync(dest, null, x, TimeSpan.FromSeconds(300), ct);
                LinkStateStore.RecordOk(sp, from, "file", r.Name, r.Bytes, sending: false);
                EventStore.Append(_eventPath, EventKinds.FileReceived, subject: r.Name, peer: from,
                    detail: r.Bytes + " 字节 → " + r.SavedPath);
            }
            else if (kind == "ping")
            {
                var platform = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : OperatingSystem.IsLinux() ? "linux" : "unknown";
                var version = typeof(PlaintextLink).Assembly.GetName().Version?.ToString(3) ?? "?";
                var pong = new XElement("pong", new XAttribute("platform", platform), new XAttribute("version", version));
                if (!string.IsNullOrEmpty(myAgent)) pong.Add(new XAttribute("agent", myAgent));
                await link.SendAsync(new MessageFrame(pong.ToString()), ct);
            }
        }
        catch (Exception ex)
        {
            LinkStateStore.RecordFail(sp, from, "recv", null, ex.Message, sending: false);
            EventStore.Append(_eventPath, EventKinds.TransferFailed, subject: null, peer: from, detail: ex.Message, ok: false);
        }
    }
}