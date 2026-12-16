using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Xml.Linq;
using SecureLink;

if (args.Length == 0) return Usage();

// 版本号从程序集元数据读（源头是 Cli.csproj 的 <Version>，只写那一处）
if (args[0] is "--version" or "-v" or "version")
{
    var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
    Console.WriteLine("slt " + (v is null ? "(未知)" : v.ToString(3)));
    return 0;
}

var cmd = args[0].ToLowerInvariant();
var rest = args.Skip(1).ToArray();
var statePath = LinkStateStore.DefaultPath();
var eventPath = EventStore.DefaultPathFor(statePath);

try
{
    switch (cmd)
    {
        case "serve":
        {
            var port = 8790;
            var bind = "any";
            var dest = Path.Combine(Path.GetTempPath(), "slt-inbox");
            for (var i = 0; i + 1 < rest.Length; i++)
            {
                if (rest[i] == "--port" && int.TryParse(rest[i + 1], out var p)) port = p;
                if (rest[i] == "--bind") bind = rest[i + 1];
                if (rest[i] == "--dest") dest = rest[i + 1];
            }

            // 实例身份：同一主机上可能跑多个 WB 实例，靠名字 + 配对码分清「你找的是哪一个」。
            string? instanceAgent = null, instanceCode = null;
            for (var i = 0; i + 1 < rest.Length; i++)
            {
                if (rest[i] == "--agent") instanceAgent = rest[i + 1];
                if (rest[i] == "--code") instanceCode = rest[i + 1];
            }

            // ── 第 0 步硬闸门：窗口没开就不许起服务 ──
            var noUi = Array.IndexOf(rest, "--no-ui") >= 0;
            if (!UiPresence.IsFresh(statePath))
            {
                if (!noUi)
                {
                    Console.Error.WriteLine("[slt serve] 窗口没在跑 —— 拒绝起服务。");
                    Console.Error.WriteLine("[slt serve] 先开窗口：slt ui");
                    Console.Error.WriteLine("[slt serve] 确实要无窗口起服务：加 --no-ui（会被记入事件）");
                    EventStore.Append(eventPath, EventKinds.UiGateBlocked,
                        subject: "slt serve", detail: "窗口不在，拒绝起服务");
                    return 3;
                }
                Console.WriteLine("[slt serve] [警告] 无窗口运行（--no-ui）—— 这次操作桌面看不到，事后请查事件记录。");
                EventStore.Append(eventPath, EventKinds.UiGateBypassed,
                    subject: "slt serve", detail: "--no-ui 显式跳过窗口闸门");
            }

            var address = bind.Equals("any", StringComparison.OrdinalIgnoreCase)
                ? IPAddress.Any
                : IPAddress.Parse(bind);

            Directory.CreateDirectory(dest);
            Console.WriteLine("[slt serve] 绑定 " + address + ":" + port);
            Console.WriteLine("[slt serve] 接收目录 " + dest);
            // 实例身份：同一台主机上跑多个 WB 实例时，靠名字 + 配对码分清「你找的是哪一个」。
            if (!string.IsNullOrEmpty(instanceAgent))
            {
                instanceCode ??= LinkHandshake.NewCode();
                LinkStateStore.SetIdentity(statePath, instanceAgent!, instanceCode!);
                Console.WriteLine("[slt serve] 实例名 " + instanceAgent + " · 配对码 " + instanceCode);
            }
            Console.WriteLine("[slt serve] Ctrl+C 停止");
            EventStore.Append(eventPath, EventKinds.ServeStarted,
                subject: "slt serve", peer: address + ":" + port, detail: "接收目录 " + dest);

            LinkStateStore.MarkServing(statePath, address + ":" + port, dest);
            var listener = new TcpListener(address, port);
            try { listener.Start(); }
            catch (System.Net.Sockets.SocketException)
            {
                Console.Error.WriteLine("[slt serve] 端口 " + port + " 已被占用 —— 已有 serve 在跑，或端口被别的程序占了。");
                Console.Error.WriteLine("[slt serve] 一份技能只开一个实例。");
                return 4;
            }

            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

            try
            {
                while (!cts.IsCancellationRequested)
                {
                    var accepted = await listener.AcceptTcpClientAsync(cts.Token);
                    _ = Task.Run(() => HandleOneAsync(accepted, dest, cts.Token), cts.Token);
                }
            }
            catch (OperationCanceledException) { }
            finally { listener.Stop(); }
            LinkStateStore.ClearServing(statePath);

            EventStore.Append(eventPath, EventKinds.ServeStopped,
                subject: "slt serve", peer: address + ":" + port);
            Console.WriteLine("[slt serve] 已停止");
            return 0;
        }

        case "send":
        {
            rest = StripIdentity(rest, out var wantAgent0, out var wantCode0);
            if (rest.Length < 2)
            {
                Console.Error.WriteLine("用法: slt send <host:port> <文件路径> [--agent 实例名 --code 配对码]");
                return 2;
            }
            var peer0 = rest[0];
            try
            {
                await using var link = await ServerLink.ConnectAsync(peer0, statePath);
                if (wantAgent0 is not null)
                    await HelloWithKey(link, statePath, wantAgent0, wantCode0 ?? "", AsInitiator(rest));
                var t = new FileTransfer(link);
                var r = await t.SendFileAsync(rest[1]);
                LinkStateStore.RecordOk(statePath, peer0, "file", r.Name, r.Bytes, sending: true);
                EventStore.Append(eventPath, EventKinds.FileSent, subject: r.Name, peer: peer0,
                    detail: r.Bytes + " 字节 · sha256 " + r.Sha256);
                Console.WriteLine("已发送 " + r.Name + " · " + r.Bytes + " 字节 · " + r.Chunks + " 块 · sha256 " + r.Sha256);
                return 0;
            }
            catch (Exception ex)
            {
                LinkStateStore.RecordFail(statePath, peer0, "file", rest[1], ex.Message, sending: true);
                EventStore.Append(eventPath, EventKinds.TransferFailed, subject: rest[1], peer: peer0,
                    detail: ex.Message, ok: false);
                throw;
            }
        }

        case "sendbundle":
        {
            rest = StripIdentity(rest, out var wantAgent1, out var wantCode1);
            if (rest.Length < 2)
            {
                Console.Error.WriteLine("用法: slt sendbundle <host:port> <目录> [包名] [--agent 实例名 --code 配对码]");
                return 2;
            }
            var peer1 = rest[0];
            var bundleName = rest.Length > 2 ? rest[2] : null;
            try
            {
                await using var link = await ServerLink.ConnectAsync(peer1, statePath);
                if (wantAgent1 is not null)
                    await HelloWithKey(link, statePath, wantAgent1, wantCode1 ?? "", AsInitiator(rest));
                var t = new SkillBundleTransfer(link);
                var r = await t.SendBundleAsync(rest[1], bundleName);
                LinkStateStore.RecordOk(statePath, peer1, "bundle", r.Name, r.Bytes, sending: true);
                EventStore.Append(eventPath, EventKinds.BundleSent, subject: r.Name, peer: peer1,
                    detail: r.Files + " 个文件 · " + r.Bytes + " 字节");
                Console.WriteLine("已发送技能包 " + r.Name + " · " + r.Files + " 个文件 · " + r.Bytes + " 字节");
                return 0;
            }
            catch (Exception ex)
            {
                LinkStateStore.RecordFail(statePath, peer1, "bundle", bundleName ?? rest[1], ex.Message, sending: true);
                EventStore.Append(eventPath, EventKinds.TransferFailed,
                    subject: bundleName ?? rest[1], peer: peer1, detail: ex.Message, ok: false);
                throw;
            }
        }


        case "ui":
        {
            // 窗口是独立进程：命令行跑完就退出，窗口要一直挂着显示状态。
            var exe = OperatingSystem.IsWindows() ? "sltui.exe" : "sltui";
            var path = Path.Combine(AppContext.BaseDirectory, exe);
            if (!File.Exists(path))
            {
                Console.Error.WriteLine("找不到窗口程序: " + path);
                Console.Error.WriteLine("提示: 发布目录里应有 " + exe + "；源码树里请先 dotnet publish SecureLink/Ui。");
                return 1;
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

            // 等几秒等心跳出现：后面的 serve 用这个判断窗口在不在，
            // 否则用户刚敲完 ui 立刻 serve 会撞到「还没写心跳」的窗口期。
            var beatSeen = false;
            for (var i = 0; i < 40; i++)
            {
                if (UiPresence.IsFresh(statePath, 10)) { beatSeen = true; break; }
                System.Threading.Thread.Sleep(100);
            }
            if (beatSeen) Console.WriteLine("已启动窗口: " + path);
            else
            {
                Console.WriteLine("已启动窗口（但 4 秒内未见心跳）: " + path);
                Console.WriteLine("若桌面上没看到窗口，可能是图形环境不可用或程序自身报错；请检查同目录 stderr 或直接运行 " + path);
            }
            return 0;
        }

        case "events":
        {
            var count = 20;
            for (var i = 0; i + 1 < rest.Length; i++)
                if (rest[i] == "--count" && int.TryParse(rest[i + 1], out var c) && c > 0) count = c;

            var list = EventStore.Recent(eventPath, count);
            Console.WriteLine("事件文件 : " + eventPath);
            Console.WriteLine("最近 " + list.Count + " 条（旧→新）：");
            Console.WriteLine();
            foreach (var e in list)
            {
                var mark = e.Ok ? "✅" : "❌";
                Console.WriteLine(mark + " " + e.At + "  " + e.Kind);
                if (!string.IsNullOrEmpty(e.Subject)) Console.WriteLine("     主体: " + e.Subject);
                if (!string.IsNullOrEmpty(e.Peer)) Console.WriteLine("     对端: " + e.Peer);
                if (!string.IsNullOrEmpty(e.Detail)) Console.WriteLine("     详情: " + e.Detail);
            }
            if (list.Count == 0) Console.WriteLine("(还没有任何事件)");
            return 0;
        }

        case "status":
        {
            // 2026-12-06 · OC 交接 P0-3：分两栏。
            Console.WriteLine("状态文件 : " + statePath);
            var st = LinkStateStore.Read(statePath);
            Console.WriteLine();
            Console.WriteLine("──────── 本机服务（status.xml）────────");
            var (servingAt, servingSince, servingDest) = LinkStateStore.ReadServing(statePath);
            Console.WriteLine("监听状态 : " + (string.IsNullOrEmpty(servingAt) ? "未在监听" : "正在监听 " + servingAt));
            Console.WriteLine("启动时刻 : " + (servingSince?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "(无)"));
            Console.WriteLine("接收目录 : " + (servingDest ?? "(无)"));
            Console.WriteLine("最近对端 : " + (st.LastPeer ?? "(还没通信过)"));
            Console.WriteLine("最近通信 : " + (st.LastAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "(无)"));
            Console.WriteLine("最近类型 : " + (st.LastKind ?? "(无)"));
            Console.WriteLine("最近名字 : " + (st.LastName ?? "(无)"));
            Console.WriteLine("最近字节 : " + st.LastBytes);
            Console.WriteLine("最近结果 : " + (st.LastKind is null ? "(无)" : (st.LastOk ? "成功" : ("失败 " + (st.LastError ?? "?")))));
            Console.WriteLine("发出次数 : " + st.SendCount);
            Console.WriteLine("收到次数 : " + st.ReceiveCount);
            Console.WriteLine();

            Console.WriteLine("──────── 已知对端（peers.xml）────────");
            var book = LinkPeerBook.Load(LinkPeerBook.PathForState(statePath));
            if (book.Peers.Length == 0)
            {
                Console.WriteLine("(还没跟任何对端通信过)");
            }
            else
            {
                foreach (var p in book.Peers)
                {
                    Console.WriteLine("对端     : " + p.Endpoint);
                    Console.WriteLine("  首次通信: " + (string.IsNullOrEmpty(p.FirstSeen) ? "(无)" : p.FirstSeen));
                    Console.WriteLine("  最近通信: " + (string.IsNullOrEmpty(p.LastSeen) ? "(无)" : p.LastSeen));
                    Console.WriteLine("  最近类型: " + (string.IsNullOrEmpty(p.LastKind) ? "(无)" : p.LastKind));
                    Console.WriteLine("  最近名字: " + (string.IsNullOrEmpty(p.LastName) ? "(无)" : p.LastName));
                    Console.WriteLine("  最近字节: " + p.LastBytes);
                    Console.WriteLine("  最近结果: " + (p.LastOk == "true" ? "成功" : (string.IsNullOrEmpty(p.LastError) ? "失败" : "失败 " + p.LastError)));
                    Console.WriteLine("  发出/收到: " + p.SendCount + " / " + p.RecvCount);
                }
            }
            Console.WriteLine();
            Console.WriteLine("说明: 两栏都落在状态文件与对端登记表里，wb reset 不会动它们。");
            Console.WriteLine("      登记表只记「跟谁传过、成没成」，不含任何令牌。");
            return 0;
        }

        case "peers":
        {
            // 2026-12-06 · OC 交接 P0-2：查对端登记表。
            var book = LinkPeerBook.Load(LinkPeerBook.PathForState(statePath));
            Console.WriteLine("登记表文件 : " + LinkPeerBook.PathForState(statePath));

            // 2026-12-06 · OC 交接 P0-2：--probe 逐个探「还在不在」。
            // 只发无副作用探询，不传任何文件、不改状态、不写事件。
            var probe = Array.IndexOf(rest, "--probe") >= 0;
            if (probe && book.Peers.Length > 0)
            {
                Console.WriteLine("（探询模式：只问「在不在、什么平台」，不传文件、不改状态）");
                var anyChange = false;
                foreach (var p in book.Peers)
                {
                    // 入站记录的对端地址是对方的**临时端口**，回连必失败 —— 别徒劳去探。
                    if (p.Direction == "inbound")
                    {
                        Console.WriteLine("  跳过 " + p.Endpoint + "（它连我的临时端口，不可回连；等它下次来连即可）");
                        continue;
                    }
                    Console.Write("  探测 " + p.Endpoint + " ... ");
                    try
                    {
                        await using var pl = await ServerLink.ConnectAsync(p.Endpoint, statePath);
                        var pingFrame = new XElement("transfer", new XAttribute("kind", "ping"));
                        await pl.SendAsync(new MessageFrame(pingFrame.ToString()));
                        var rep = await pl.ReceiveAsync(TimeSpan.FromSeconds(5));
                        if (rep is null) { Console.WriteLine("无回包"); continue; }
                        var x = XElement.Parse(rep.Text);
                        if (x.Name.LocalName != "pong") { Console.WriteLine("回的不是 pong: " + x.Name.LocalName); continue; }
                        var plat = (string?)x.Attribute("platform") ?? "";
                        var ver = (string?)x.Attribute("version") ?? "";
                        var ag = (string?)x.Attribute("agent") ?? "";
                        if (!string.IsNullOrEmpty(plat)) p.Platform = plat;
                        if (!string.IsNullOrEmpty(ver)) p.Version = ver;
                        if (!string.IsNullOrEmpty(ag)) p.Agent = ag;
                        anyChange = true;
                        Console.WriteLine("在线 · 平台 " + plat + " · 版本 " + ver);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("不可达（" + ex.Message + "）");
                    }
                }
                if (anyChange) LinkPeerBook.Save(LinkPeerBook.PathForState(statePath), book);
                Console.WriteLine();
            }

            if (book.Peers.Length == 0)
            {
                Console.WriteLine("(还没跟任何对端通信过)");
                return 0;
            }
            foreach (var p in book.Peers)
            {
                Console.WriteLine();
                Console.WriteLine("对端     : " + p.Endpoint);
                Console.WriteLine("  名称   : " + (string.IsNullOrEmpty(p.Name) ? "(无)" : p.Name));
                Console.WriteLine("  首次通信: " + (string.IsNullOrEmpty(p.FirstSeen) ? "(无)" : p.FirstSeen));
                Console.WriteLine("  最近通信: " + (string.IsNullOrEmpty(p.LastSeen) ? "(无)" : p.LastSeen));
                Console.WriteLine("  最近类型: " + (string.IsNullOrEmpty(p.LastKind) ? "(无)" : p.LastKind));
                Console.WriteLine("  最近名字: " + (string.IsNullOrEmpty(p.LastName) ? "(无)" : p.LastName));
                Console.WriteLine("  最近字节: " + p.LastBytes);
                Console.WriteLine("  最近结果: " + (p.LastOk == "true" ? "成功" : (string.IsNullOrEmpty(p.LastError) ? "失败" : "失败 " + p.LastError)));
                Console.WriteLine("  发出/收到: " + p.SendCount + " / " + p.RecvCount);
                Console.WriteLine("  平台   : " + (string.IsNullOrEmpty(p.Platform) ? "(未探询；用 slt peers --probe)" : p.Platform));
                Console.WriteLine("  版本   : " + (string.IsNullOrEmpty(p.Version) ? "(未探询；用 slt peers --probe)" : p.Version));
            }
            Console.WriteLine();
            Console.WriteLine("提示: 登记表只记「跟谁传过、成没成」，不含令牌 —— 拿到它也不能替你对对端做什么。");
            return 0;
        }

        case "help":
        default:
            return Usage();
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine("失败: " + ex.GetType().Name + ": " + ex.Message);
    return 1;
}

// 服务端处理一条连接：窥探首帧判类型，再分派给对应的传输层
static async Task HandleOneAsync(TcpClient accepted, string dest, CancellationToken ct)
{
    var from = accepted.Client.RemoteEndPoint?.ToString() ?? "?";
    var sp = LinkStateStore.DefaultPath();
    try
    {
        await using var link = await ServerLink.AcceptAsync(accepted, sp, ct);
        if (link is null) { Console.WriteLine("[slt serve] " + from + " 未发数据就断了"); return; }
        var peek = await link.ReceiveAsync(TimeSpan.FromSeconds(120), ct);
        if (peek is null) { Console.WriteLine("[slt serve] " + from + " 未发数据就断了"); return; }

        var x = XElement.Parse(peek.Text);
        var kind = (string?)x.Attribute("kind") ?? "";

        // 实例身份握手：本实例设了 WB-AGENT 名字时，客户端必须先用 hello 报名字与配对码。
        var (myAgent, myCode) = LinkStateStore.ReadIdentity(sp);
        if (kind == LinkHandshake.KindHello)
        {
            if (!string.IsNullOrEmpty(myAgent))
            {
                // 带钥匙的校验：验签 + 「认过即放行」（与窗口版一致）
                var (ok, reason, keyId) = LinkHandshake.VerifyKeyed(x, myAgent, myCode ?? "",
                    TrustedKeys.PathForState(sp));
                if (!ok)
                {
                    await link.SendAsync(new MessageFrame(LinkHandshake.DeniedFrame(reason!).ToString()), ct);
                    EventStore.Append(EventStore.DefaultPathFor(sp), EventKinds.TrustRejected,
                        subject: "hello", peer: from, detail: reason!, ok: false);
                    Console.WriteLine("[slt serve] 拒 " + from + "：" + reason);
                    return;
                }
                if (!string.IsNullOrEmpty(keyId))
                    EventStore.Append(EventStore.DefaultPathFor(sp), EventKinds.TrustPaired,
                        subject: "hello-key", peer: keyId!, detail: "按钥匙认人（记住的公钥）", ok: true);
            }
            LocalSigningKey? myKey = null;
            try { myKey = LocalSigningKey.LoadOrCreate(LinkServer.SigningKeyPathFor(sp)); } catch { }
            await link.SendAsync(new MessageFrame(LinkHandshake.WelcomeFrame(myAgent ?? "", myKey).ToString()), ct);
            myKey?.Dispose();
            var asName = (string?)x.Attribute("as");
            if (!string.IsNullOrEmpty(asName))
                EventStore.Append(EventStore.DefaultPathFor(sp), EventKinds.TrustPaired,
                    subject: "hello", peer: from,
                    detail: "发起方 " + asName + " → 目标 " + (myAgent ?? "(未设名)"));
            peek = await link.ReceiveAsync(TimeSpan.FromSeconds(120), ct);
            if (peek is null) return;
            x = XElement.Parse(peek.Text);
            kind = (string?)x.Attribute("kind") ?? "";
        }
        else if (!string.IsNullOrEmpty(myAgent) && kind != "ping")
        {
            var reason = "NEED_HELLO: 本实例 " + myAgent + " 要求先报实例名与配对码";
            await link.SendAsync(new MessageFrame(LinkHandshake.DeniedFrame(reason).ToString()), ct);
            Console.WriteLine("[slt serve] 拒 " + from + "：" + reason);
            return;
        }

        if (kind == "bundle-begin")
        {
            var bt = new SkillBundleTransfer(link);
            var r = await bt.ReceiveBundleNextAsync(dest, x, TimeSpan.FromSeconds(600), ct);
            LinkStateStore.RecordOk(sp, from, "bundle", r.Name, r.Bytes, sending: false);
            EventStore.Append(EventStore.DefaultPathFor(sp), EventKinds.BundleReceived,
                subject: r.Name, peer: from, detail: r.Files + " 个文件 · " + r.Bytes + " 字节 → " + r.SavedDirectory);
            Console.WriteLine("[slt serve] 收到技能包 " + r.Name + " · " + r.Files + " 个文件 · " + r.Bytes + " 字节 → " + r.SavedDirectory);
        }
        else if (kind == "begin")
        {
            var ft = new FileTransfer(link);
            var r = await ft.ReceiveNextAsync(dest, null, x, TimeSpan.FromSeconds(300), ct);
            LinkStateStore.RecordOk(sp, from, "file", r.Name, r.Bytes, sending: false);
            EventStore.Append(EventStore.DefaultPathFor(sp), EventKinds.FileReceived,
                subject: r.Name, peer: from, detail: r.Bytes + " 字节 → " + r.SavedPath);
            Console.WriteLine("[slt serve] 收到文件 " + r.Name + " · " + r.Bytes + " 字节 → " + r.SavedPath);
        }
        else if (kind == "ping")
        {
            // 2026-12-06 · OC 交接 P0-2：无副作用探询。
            // 只回平台与版本，**不碰任何文件、不改状态、不写事件** ——
            // 它不是传输，是「你在不在」的一句问话。
            var platform = OperatingSystem.IsWindows() ? "windows"
                : OperatingSystem.IsMacOS() ? "macos"
                : OperatingSystem.IsLinux() ? "linux" : "unknown";
            var version = typeof(PlaintextLink).Assembly.GetName().Version?.ToString(3) ?? "?";
            var pong = new XElement("pong",
                new XAttribute("platform", platform),
                new XAttribute("version", version));
            if (!string.IsNullOrEmpty(myAgent)) pong.Add(new XAttribute("agent", myAgent));
            await link.SendAsync(new MessageFrame(pong.ToString()), ct);
        }
        else
        {
            Console.WriteLine("[slt serve] " + from + " 首帧不认识: " + kind);
        }
    }
    catch (Exception ex)
    {
        LinkStateStore.RecordFail(sp, from, "recv", null, ex.Message, sending: false);
        EventStore.Append(EventStore.DefaultPathFor(sp), EventKinds.TransferFailed,
            subject: null, peer: from, detail: ex.Message, ok: false);
        Console.WriteLine("[slt serve] " + from + " 处理失败: " + ex.Message);
    }
}

// 从参数里剥掉 --agent / --code（身份握手用），剩下的仍是原位置参数
static string? AsInitiator(string[] args)
{
    for (var i = 0; i + 1 < args.Length; i++)
        if (args[i] == "--as") return args[i + 1];
    return null;
}

static string[] StripIdentity(string[] args, out string? agent, out string? code)
{
    agent = null; code = null;
    var kept = new List<string>();
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i] == "--agent" && i + 1 < args.Length) { agent = args[i + 1]; i++; continue; }
        if (args[i] == "--code" && i + 1 < args.Length) { code = args[i + 1]; i++; continue; }
        if (args[i] == "--as" && i + 1 < args.Length) { i++; continue; }
        kept.Add(args[i]);
    }
    return kept.ToArray();
}

static int Usage()
{
    Console.WriteLine("slt —— SecureLink 传输工具");
    Console.WriteLine();
    Console.WriteLine("  slt ui");
    Console.WriteLine("      打开独立窗口（显示监听、配对、传输与最近动作）");
    Console.WriteLine();
    Console.WriteLine("  slt events [--count N]");
    Console.WriteLine("      看最近发生过什么（谁传了什么、落在哪、成没成）");
    Console.WriteLine();
    Console.WriteLine("  slt status");
    Console.WriteLine("      看状态（本机服务 / 已知对端 两栏；跨 session 续连用）");

    Console.WriteLine("  slt peers [--probe]");
    Console.WriteLine("      列出跟哪些对端通信过、最近成没成（peers.xml）");
    Console.WriteLine("      --probe 逐个探「还在不在」（只问平台/版本，不传文件、不改状态；入站记录自动跳过）");
    Console.WriteLine();
    Console.WriteLine("  slt serve [--bind IP] [--port 8790] [--dest 目录]");
    Console.WriteLine("      监听并接收（自动区分文件与技能包），Ctrl+C 停止");
    Console.WriteLine();
    Console.WriteLine("  slt send <host:port> <文件路径>");
    Console.WriteLine("      发一个文件");
    Console.WriteLine();
    Console.WriteLine("  slt sendbundle <host:port> <目录> [包名]");
    Console.WriteLine("      发一个技能包（整个目录）");
    Console.WriteLine();
    Console.WriteLine("方向只有一个：一端 serve 等着收，另一端 send 发过去。");
    Console.WriteLine("没有「主动去拉」的命令 —— 接收端只能等，不能去拿。");
    Console.WriteLine("（曾经有个 recv 命令，实测连上后两边互相等，什么都收不到，已删除）");
    Console.WriteLine();
    Console.WriteLine("安全约定: 接收先写 .part，校验通过才改名；校验不符即删；路径穿越即拒。");
    return 0;
}


/// <summary>带本机长期钥匙的 hello：交了钥匙，对端认一次就记住；以后换网/改名照样认得。</summary>
static async Task HelloWithKey(ILink link, string statePath, string agent, string code, string? initiator)
{
    using var key = LocalSigningKey.LoadOrCreate(LinkServer.SigningKeyPathFor(statePath));
    await LinkHandshake.HelloAsync(link, agent, code, initiator, default, key, TrustedKeys.PathForState(statePath));
}
