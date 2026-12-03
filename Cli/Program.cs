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

            var address = bind.Equals("any", StringComparison.OrdinalIgnoreCase)
                ? IPAddress.Any
                : IPAddress.Parse(bind);

            Directory.CreateDirectory(dest);
            Console.WriteLine("[slt serve] 绑定 " + address + ":" + port);
            Console.WriteLine("[slt serve] 接收目录 " + dest);
            Console.WriteLine("[slt serve] Ctrl+C 停止");

            var listener = new TcpListener(address, port);
            listener.Start();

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

            Console.WriteLine("[slt serve] 已停止");
            return 0;
        }

        case "send":
        {
            if (rest.Length < 2)
            {
                Console.Error.WriteLine("用法: slt send <host:port> <文件路径>");
                return 2;
            }
            await using var link = new PlaintextLink();
            await link.ConnectAsync(rest[0]);
            var t = new FileTransfer(link);
            var r = await t.SendFileAsync(rest[1]);
            Console.WriteLine("已发送 " + r.Name + " · " + r.Bytes + " 字节 · " + r.Chunks + " 块 · sha256 " + r.Sha256);
            return 0;
        }

        case "sendbundle":
        {
            if (rest.Length < 2)
            {
                Console.Error.WriteLine("用法: slt sendbundle <host:port> <目录> [包名]");
                return 2;
            }
            await using var link = new PlaintextLink();
            await link.ConnectAsync(rest[0]);
            var t = new SkillBundleTransfer(link);
            var r = await t.SendBundleAsync(rest[1], rest.Length > 2 ? rest[2] : null);
            Console.WriteLine("已发送技能包 " + r.Name + " · " + r.Files + " 个文件 · " + r.Bytes + " 字节");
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
    try
    {
        await using var link = PlaintextLink.FromAccepted(accepted);
        var peek = await link.ReceiveAsync(TimeSpan.FromSeconds(120), ct);
        if (peek is null) { Console.WriteLine("[slt serve] " + from + " 未发数据就断了"); return; }

        var x = XElement.Parse(peek.Text);
        var kind = (string?)x.Attribute("kind") ?? "";

        if (kind == "bundle-begin")
        {
            var bt = new SkillBundleTransfer(link);
            var r = await bt.ReceiveBundleNextAsync(dest, x, TimeSpan.FromSeconds(600), ct);
            Console.WriteLine("[slt serve] 收到技能包 " + r.Name + " · " + r.Files + " 个文件 · " + r.Bytes + " 字节 → " + r.SavedDirectory);
        }
        else if (kind == "begin")
        {
            var ft = new FileTransfer(link);
            var r = await ft.ReceiveNextAsync(dest, null, x, TimeSpan.FromSeconds(300), ct);
            Console.WriteLine("[slt serve] 收到文件 " + r.Name + " · " + r.Bytes + " 字节 → " + r.SavedPath);
        }
        else
        {
            Console.WriteLine("[slt serve] " + from + " 首帧不认识: " + kind);
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine("[slt serve] " + from + " 处理失败: " + ex.Message);
    }
}

static int Usage()
{
    Console.WriteLine("slt —— SecureLink 传输工具");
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