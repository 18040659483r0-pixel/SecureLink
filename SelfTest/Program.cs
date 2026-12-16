using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using SecureLink;

var pass = 0;
var fail = 0;
void Check(string name, bool ok)
{
    if (ok) { pass++; Console.WriteLine("[PASS] " + name); }
    else { fail++; Console.WriteLine("[FAIL] " + name); }
}

var work = Path.Combine(Path.GetTempPath(), "sl-selftest-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);

// 起一个本机 TCP 端点，两端各持一条 PlaintextLink
async Task<(PlaintextLink server, PlaintextLink client, TcpListener listener)> MakePairAsync(int port)
{
    var listener = new TcpListener(IPAddress.Loopback, port);
    listener.Start();
    var acceptTask = listener.AcceptTcpClientAsync();

    var client = new PlaintextLink();
    await client.ConnectAsync("127.0.0.1:" + port);

    var accepted = await acceptTask;
    var server = PlaintextLink.FromAccepted(accepted);

    return (server, client, listener);
}

Console.WriteLine("=== 一、单文件传输（正常）===");
{
    var port = 19501;
    var (server, client, listener) = await MakePairAsync(port);

    var srcFile = Path.Combine(work, "hello.txt");
    var content = "文件传输测试 · hello securelink · 中文也要对";
    File.WriteAllText(srcFile, content);

    var dest = Path.Combine(work, "recv1");
    var sender = new FileTransfer(client);
    var receiver = new FileTransfer(server);

    var recvTask = receiver.ReceiveFileAsync(dest, TimeSpan.FromSeconds(10));
    var sendResult = await sender.SendFileAsync(srcFile);
    var recvResult = await recvTask;

    Check("发送成功", sendResult.Bytes == new FileInfo(srcFile).Length);
    Check("接收成功", recvResult.Bytes == sendResult.Bytes);
    Check("校验值两端一致", recvResult.Sha256 == sendResult.Sha256);
    Check("落盘内容逐字一致", File.ReadAllText(recvResult.SavedPath) == content);
    Check("没有残留 .part 文件", !Directory.EnumerateFiles(dest, "*.part").Any());

    await client.CloseAsync();
    await server.CloseAsync();
    listener.Stop();
}

Console.WriteLine();
Console.WriteLine("=== 二、校验不符必须拒收并清掉半份 ===");
{
    var port = 19502;
    var (server, client, listener) = await MakePairAsync(port);

    var dest = Path.Combine(work, "recv2");
    Directory.CreateDirectory(dest);
    var receiver = new FileTransfer(server);
    var recvTask = receiver.ReceiveFileAsync(dest, TimeSpan.FromSeconds(10));

    // 手工发一帧 begin，申报的 sha256 是错的
    var body = "tampered-content";
    var wrongSha = new string('0', 64);
    var begin = new XElement("transfer",
        new XAttribute("kind", "begin"),
        new XAttribute("name", "bad.bin"),
        new XAttribute("size", body.Length),
        new XAttribute("sha256", wrongSha));
    await client.SendAsync(new MessageFrame(begin.ToString()));

    var chunk = new XElement("transfer",
        new XAttribute("kind", "chunk"),
        new XAttribute("seq", 0),
        new XAttribute("data", Convert.ToBase64String(Encoding.UTF8.GetBytes(body))));
    await client.SendAsync(new MessageFrame(chunk.ToString()));

    var end = new XElement("transfer",
        new XAttribute("kind", "end"),
        new XAttribute("sha256", wrongSha));
    await client.SendAsync(new MessageFrame(end.ToString()));

    var rejected = false;
    try { await recvTask; }
    catch (LinkException ex) { rejected = ex.Code == "VERIFY_FAILED"; }

    Check("校验不符被拒", rejected);
    Check("半份文件被清掉", !File.Exists(Path.Combine(dest, "bad.bin")));
    Check("没有留下 .part", !Directory.EnumerateFiles(dest, "*.part").Any());

    await client.CloseAsync();
    await server.CloseAsync();
    listener.Stop();
}

Console.WriteLine();
Console.WriteLine("=== 三、路径穿越必须拒收 ===");
{
    var port = 19503;
    var (server, client, listener) = await MakePairAsync(port);

    var dest = Path.Combine(work, "recv3");
    Directory.CreateDirectory(dest);
    var receiver = new FileTransfer(server);
    var recvTask = receiver.ReceiveFileAsync(dest, TimeSpan.FromSeconds(10));

    var evil = new XElement("transfer",
        new XAttribute("kind", "begin"),
        new XAttribute("name", "../../etc/evil.txt"),
        new XAttribute("size", 1),
        new XAttribute("sha256", new string('a', 64)));
    await client.SendAsync(new MessageFrame(evil.ToString()));

    var rejected = false;
    try { await recvTask; }
    catch (LinkException ex) { rejected = ex.Code == "BAD_NAME"; }

    Check("穿越路径被拒", rejected);

    await client.CloseAsync();
    await server.CloseAsync();
    listener.Stop();
}

Console.WriteLine();
Console.WriteLine("=== 四、技能包整体传输（正常）===");
{
    var port = 19504;
    var (server, client, listener) = await MakePairAsync(port);

    var srcDir = Path.Combine(work, "bundle-src", "MySkill");
    Directory.CreateDirectory(Path.Combine(srcDir, "bin"));
    File.WriteAllText(Path.Combine(srcDir, "SKILL.md"), "# MySkill\n说明文档");
    File.WriteAllText(Path.Combine(srcDir, "bin", "tool.sh"), "echo hi");
    File.WriteAllText(Path.Combine(srcDir, "config.txt"), "key=value");

    var destRoot = Path.Combine(work, "bundle-recv");
    var sender = new SkillBundleTransfer(client, TimeSpan.FromSeconds(10));
    var receiver = new SkillBundleTransfer(server, TimeSpan.FromSeconds(10));

    var recvTask = receiver.ReceiveBundleAsync(destRoot, TimeSpan.FromSeconds(10));
    var sendResult = await sender.SendBundleAsync(srcDir);
    var recvResult = await recvTask;

    Check("发的文件数正确", sendResult.Files == 3);
    Check("收的文件数正确", recvResult.Files == 3);
    Check("技能包目录名保留", Path.GetFileName(recvResult.SavedDirectory) == "MySkill");

    var recvSkill = Path.Combine(recvResult.SavedDirectory, "SKILL.md");
    Check("SKILL.md 内容一致", File.Exists(recvSkill) && File.ReadAllText(recvSkill).Contains("说明文档"));
    Check("子目录文件也在", File.Exists(Path.Combine(recvResult.SavedDirectory, "bin", "tool.sh")));
    Check("没有残留 .part", !Directory.EnumerateFiles(recvResult.SavedDirectory, "*.part", SearchOption.AllDirectories).Any());

    await client.CloseAsync();
    await server.CloseAsync();
    listener.Stop();
}

Console.WriteLine();
Console.WriteLine("=== 五、技能包少件必须拒收 ===");
{
    var port = 19505;
    var (server, client, listener) = await MakePairAsync(port);

    var destRoot = Path.Combine(work, "bundle-recv2");
    var receiver = new SkillBundleTransfer(server, TimeSpan.FromSeconds(5));
    var recvTask = receiver.ReceiveBundleAsync(destRoot, TimeSpan.FromSeconds(5));

    // 手工发：清单说两个文件，只传一个
    await client.SendAsync(new MessageFrame(new XElement("transfer",
        new XAttribute("kind", "bundle-begin"),
        new XAttribute("name", "PartialSkill"),
        new XAttribute("count", 2)).ToString()));

    var one = "only-one";
    var sha1 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(one))).ToLowerInvariant();
    await client.SendAsync(new MessageFrame(new XElement("transfer",
        new XAttribute("kind", "manifest"),
        new XAttribute("path", "one.txt"),
        new XAttribute("size", one.Length),
        new XAttribute("sha256", sha1)).ToString()));
    await client.SendAsync(new MessageFrame(new XElement("transfer",
        new XAttribute("kind", "manifest"),
        new XAttribute("path", "two.txt"),
        new XAttribute("size", 5),
        new XAttribute("sha256", new string('b', 64))).ToString()));

    // 传第一个
    await client.SendAsync(new MessageFrame(new XElement("transfer",
        new XAttribute("kind", "begin"),
        new XAttribute("name", "one.txt"),
        new XAttribute("size", one.Length),
        new XAttribute("sha256", sha1)).ToString()));
    await client.SendAsync(new MessageFrame(new XElement("transfer",
        new XAttribute("kind", "chunk"),
        new XAttribute("seq", 0),
        new XAttribute("data", Convert.ToBase64String(Encoding.UTF8.GetBytes(one)))).ToString()));
    await client.SendAsync(new MessageFrame(new XElement("transfer",
        new XAttribute("kind", "end"),
        new XAttribute("sha256", sha1)).ToString()));

    // 直接宣告包结束，但少一个文件
    await client.SendAsync(new MessageFrame(new XElement("transfer",
        new XAttribute("kind", "bundle-end"),
        new XAttribute("ok", "true")).ToString()));

    var rejected = false;
    try { await recvTask; }
    catch (LinkException ex) { rejected = ex.Code == "INCOMPLETE"; }

    Check("少件被拒", rejected);

    await client.CloseAsync();
    await server.CloseAsync();
    listener.Stop();
}

Console.WriteLine();
Console.WriteLine("=== 六、权限不随字节传递（Unix 才有执行位）===");

if (OperatingSystem.IsWindows())
{
    Console.WriteLine("[SKIP] Windows 没有 Unix 执行位，本组不适用");
}
else
{
    var (pserver, pclient, plistener) = await MakePairAsync(19506);

    var permSrc = Path.Combine(work, "perm-src");
    Directory.CreateDirectory(permSrc);
    var srcScript = Path.Combine(permSrc, "run.sh");
    File.WriteAllText(srcScript, "#!/bin/sh" + Environment.NewLine + "echo ok" + Environment.NewLine);
    File.SetUnixFileMode(srcScript,
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

    Check("源文件确实带执行位",
        (File.GetUnixFileMode(srcScript) & UnixFileMode.UserExecute) != 0);

    var permDst = Path.Combine(work, "perm-dst");
    var permSender = new FileTransfer(pclient);
    var permReceiver = new FileTransfer(pserver);

    var permRecvTask = permReceiver.ReceiveFileAsync(permDst, TimeSpan.FromSeconds(10));
    await permSender.SendFileAsync(srcScript, "run.sh");
    var permResult = await permRecvTask;

    var receivedMode = File.GetUnixFileMode(permResult.SavedPath);
    Check("传输后没有执行位（刻意不传，防平台分支）",
        (receivedMode & UnixFileMode.UserExecute) == 0);
    Check("内容依然逐字一致",
        File.ReadAllText(permResult.SavedPath) == File.ReadAllText(srcScript));

    await pclient.CloseAsync();
    await pserver.CloseAsync();
    plistener.Stop();
}

Console.WriteLine();
Console.WriteLine("=== 七、实例身份握手（WB-AGENT 名称 + 配对码）===");
{
    var helloOk = LinkHandshake.HelloFrame("wb-a", "123456");
    var (ok1, _x) = LinkHandshake.Verify(helloOk, "wb-a", "123456");
    Check("实例名与配对码都对 → 通过", ok1);
    var (ok2, reason2) = LinkHandshake.Verify(LinkHandshake.HelloFrame("wb-b", "123456"), "wb-a", "123456");
    Check("实例名不符被拒", !ok2 && (reason2 ?? "").Contains("AGENT_MISMATCH"));
    var (ok3, reason3) = LinkHandshake.Verify(LinkHandshake.HelloFrame("wb-a", "000000"), "wb-a", "123456");
    Check("配对码不符被拒", !ok3 && (reason3 ?? "").Contains("BAD_CODE"));

    var hport = 19511;
    var (hsrv, hcli, hlst) = await MakePairAsync(hport);
    var hsrvTask = Task.Run(async () =>
    {
        var f = await hsrv.ReceiveAsync(TimeSpan.FromSeconds(5));
        var x = XElement.Parse(f!.Text);
        var (okx, reasonx) = LinkHandshake.Verify(x, "wb-a", "123456");
        await hsrv.SendAsync(new MessageFrame((okx ? LinkHandshake.WelcomeFrame("wb-a") : LinkHandshake.DeniedFrame(reasonx!)).ToString()));
    });
    var welcomed = false;
    try { await LinkHandshake.HelloAsync(hcli, "wb-a", "123456"); welcomed = true; }
    catch { welcomed = false; }
    await hsrvTask;
    Check("握手通过：客户端收到 welcome", welcomed);
    await hcli.CloseAsync(); await hsrv.CloseAsync(); hlst.Stop();

    var hport2 = 19512;
    var (hsrv2, hcli2, hlst2) = await MakePairAsync(hport2);
    var hsrvTask2 = Task.Run(async () =>
    {
        var f = await hsrv2.ReceiveAsync(TimeSpan.FromSeconds(5));
        await hsrv2.SendAsync(new MessageFrame(LinkHandshake.DeniedFrame("BAD_CODE: 配对码不对").ToString()));
    });
    var denied = false;
    try { await LinkHandshake.HelloAsync(hcli2, "wb-a", "999999"); }
    catch (LinkException ex) { denied = ex.Code == "DENIED"; }
    await hsrvTask2;
    Check("握手被拒：客户端收到 DENIED", denied);
    await hcli2.CloseAsync(); await hsrv2.CloseAsync(); hlst2.Stop();
}


Console.WriteLine();
Console.WriteLine("=== 八、长期钥匙握手（签名身份：认过即放行）===");
{
    var kdir = Path.Combine(work, "keys"); Directory.CreateDirectory(kdir);
    using var keyC = LocalSigningKey.LoadOrCreate(Path.Combine(kdir, "client.key"));
    using var keyS = LocalSigningKey.LoadOrCreate(Path.Combine(kdir, "server.key"));
    var trusted = Path.Combine(kdir, "trusted-keys.xml");

    var hello = LinkHandshake.HelloFrame("wb-a", "123456", "mac", keyC);
    var (ok1, _, kid1) = LinkHandshake.VerifyKeyed(hello, "wb-a", "123456", trusted);
    Check("带钥匙握手：名字+配对码对 → 通过", ok1 && kid1 == keyC.KeyId);
    Check("通过后这把钥匙被记住", TrustedKeys.Find(trusted, keyC.KeyId) is not null);

    var renamed = LinkHandshake.HelloFrame("wb-renamed", "000000", "mac2", keyC);
    var (ok2, _, _) = LinkHandshake.VerifyKeyed(renamed, "wb-a", "123456", trusted);
    Check("换名换码：认过的钥匙照样放行", ok2);

    var tampered = LinkHandshake.HelloFrame("wb-a", "123456", "mac", keyC);
    tampered.SetAttributeValue("agent", "wb-evil");
    var (ok3, reason3, _) = LinkHandshake.VerifyKeyed(tampered, "wb-a", "123456", trusted);
    Check("篡改帧被拒（签名不符）", !ok3 && reason3!.StartsWith("BAD_SIGNATURE"));

    using var keyX = LocalSigningKey.LoadOrCreate(Path.Combine(kdir, "evil.key"));
    var evil = LinkHandshake.HelloFrame("wb-a", "999999", "evil", keyX);
    var (ok4, _, _) = LinkHandshake.VerifyKeyed(evil, "wb-a", "123456", trusted);
    Check("陌生钥匙 + 错码被拒", !ok4);

    var (ok5, reason5, _) = LinkHandshake.VerifyKeyed(hello, "wb-a", "123456", trusted);
    Check("同一帧重放被拒（nonce 重复）", !ok5 && reason5!.Contains("BAD_SIGNATURE"));

    var welcome = LinkHandshake.WelcomeFrame("wb-a", keyS);
    Check("welcome 带服务端签名与公钥", (string?)welcome.Attribute("keyid") == keyS.KeyId
        && (string?)welcome.Element("pubkey") == keyS.PublicKeyPem);
}


Console.WriteLine();
Console.WriteLine("=== 九、会话加密（ECDH + AES-GCM，首帧带签名）===");
{
    var edir = Path.Combine(work, "enc"); Directory.CreateDirectory(edir);
    var est = Path.Combine(edir, "status.xml");

    // 正例：加密通道往返
    var el = new TcpListener(IPAddress.Loopback, 0); el.Start();
    var eport = ((IPEndPoint)el.LocalEndpoint).Port;
    var srvTask = Task.Run(async () =>
    {
        using var acc = await el.AcceptTcpClientAsync();
        await using var link = await ServerLink.AcceptAsync(acc, est);
        var f = await link!.ReceiveAsync(TimeSpan.FromSeconds(10));
        await link.SendAsync(new MessageFrame("ECHO:" + f!.Text));
    });
    await using (var cl = await ServerLink.ConnectAsync("127.0.0.1:" + eport, est))
    {
        await cl.SendAsync(new MessageFrame("enc-hello-密文测试"));
        var r = await cl.ReceiveAsync(TimeSpan.FromSeconds(10));
        Check("加密通道往返一致", r?.Text == "ECHO:enc-hello-密文测试");
    }
    await srvTask; el.Stop();
    Check("握手后已把对端钥匙记住", TrustedKeys.Load(TrustedKeys.PathForState(est)).Keys.Length >= 1);

    // 线上第一帧确实是加密握手（不是明文）
    var el2 = new TcpListener(IPAddress.Loopback, 0); el2.Start();
    var eport2 = ((IPEndPoint)el2.LocalEndpoint).Port;
    string? seen = null;
    var snif = Task.Run(async () =>
    {
        using var acc = await el2.AcceptTcpClientAsync();
        var raw = await EncryptedLink.ReadRawFrameAsync(acc, TimeSpan.FromSeconds(10));
        seen = raw;
    });
    try { await using var c = await ServerLink.ConnectAsync("127.0.0.1:" + eport2, est); } catch { }
    await snif; el2.Stop();
    Check("线上第一帧是 ENC1HELLO（不是明文）", seen is not null && seen.StartsWith("ENC1HELLO"));

    // 负例：假冒服务端（用别的钥匙签 welcome，却报自己的指纹）→ 客户端拒绝
    var el3 = new TcpListener(IPAddress.Loopback, 0); el3.Start();
    var eport3 = ((IPEndPoint)el3.LocalEndpoint).Port;
    using var fakeKey = LocalSigningKey.LoadOrCreate(Path.Combine(edir, "fake.key"));
    var rogueTask = Task.Run(async () =>
    {
        using var acc = await el3.AcceptTcpClientAsync();
        await EncryptedLink.ReadRawFrameAsync(acc, TimeSpan.FromSeconds(10));
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var eph = Convert.ToBase64String(ecdh.ExportSubjectPublicKeyInfo());
        var se = fakeKey.Sign("e2e-welcome\n" + eph);
        var w = new XElement("e2e",
            new XElement("KeyId", "deadbeefdeadbeef"),   // 冒充的指纹
            new XElement("PubKeyPem", fakeKey.PublicKeyPem),
            new XElement("Eph", eph), new XElement("Nonce", se.Nonce),
            new XElement("Ts", se.Timestamp), new XElement("Sig", se.SignatureBase64));
        var bytes = Encoding.UTF8.GetBytes("ENC1WELCOME\n" + w.ToString(SaveOptions.DisableFormatting));
        var st = acc.GetStream();
        await st.WriteAsync(BitConverter.GetBytes(bytes.Length));
        await st.WriteAsync(bytes);
        await st.FlushAsync();
        await Task.Delay(500);
    });
    var rejected = false;
    try { await using var c = await ServerLink.ConnectAsync("127.0.0.1:" + eport3, est); }
    catch (LinkException) { rejected = true; }
    await rogueTask; el3.Stop();
    Check("假冒服务端（指纹与公钥不符/签名不对）被拒", rejected);
}

Directory.Delete(work, true);

Console.WriteLine();
Console.WriteLine("--- PASS " + pass + " · FAIL " + fail + " ---");
return fail == 0 ? 0 : 1;