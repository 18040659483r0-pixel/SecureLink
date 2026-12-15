using System.Security.Cryptography;
using System.Xml.Linq;

namespace SecureLink;

/// <summary>发一个文件的结果。</summary>
public sealed record FileSendResult(string Name, long Bytes, string Sha256, int Chunks);

/// <summary>收一个文件的结果。</summary>
public sealed record FileReceiveResult(string Name, string SavedPath, long Bytes, string Sha256, int Chunks);

/// <summary>
/// 在通道之上传文件。
///
/// 为什么不在 ILink 里加二进制帧：通道的契约是「只搬文本，不解释内容」。
/// 文件传输是**上层**的事，加进通道会让通道同时背两种语义，换加密实现时也要跟着改。
///
/// 协议（每帧一个 XML 文本，沿用通道的文本帧）：
///   begin  name size sha256     — 开传，先报总大小与校验值
///   chunk  seq data(base64)     — 数据块
///   end    sha256               — 宣告发完，附最终校验值
///   ack    ok sha256 [error]    — 接收方回执
///
/// 三条安全约定：
///   ① 接收端先写 .part 临时文件，**校验通过才改名** —— 半份文件不许落成正式名；
///   ② 校验值不符即删掉临时文件并回 ack(ok=false)；
///   ③ 大小不符也算失败（防「发了一半就当成功」）。
/// </summary>
public sealed class FileTransfer
{
    /// <summary>数据块原始字节数。base64 后约 2.7MB，远低于通道 16MB 帧上限。</summary>
    public const int ChunkBytes = 2 * 1024 * 1024;

    /// <summary>单个文件上限（防止误传巨大文件把对端撑死）。</summary>
    public const long MaxFileBytes = 512L * 1024 * 1024;

    private readonly ILink _link;
    private readonly TimeSpan _ackTimeout;

    public FileTransfer(ILink link, TimeSpan? ackTimeout = null)
    {
        _link = link;
        _ackTimeout = ackTimeout ?? TimeSpan.FromSeconds(60);
    }

    /// <summary>把本机文件发给对端，等对方 ack。</summary>
    public async Task<FileSendResult> SendFileAsync(
        string localPath, string? remoteName = null, CancellationToken ct = default)
    {
        var info = new FileInfo(localPath);
        if (!info.Exists) throw new LinkException("FILE_NOT_FOUND", "文件不存在: " + localPath);
        if (info.Length > MaxFileBytes)
            throw new LinkException("FILE_TOO_LARGE", "单文件上限 " + MaxFileBytes + " 字节");

        var name = remoteName ?? info.Name;
        var sha = await Sha256OfFileAsync(localPath, ct);

        await _link.SendAsync(new MessageFrame(Frame("begin",
            new XAttribute("name", name),
            new XAttribute("size", info.Length),
            new XAttribute("sha256", sha)).ToString()), ct);

        var chunks = 0;
        await using (var fs = File.OpenRead(localPath))
        {
            var buffer = new byte[ChunkBytes];
            int read;
            while ((read = await fs.ReadAsync(buffer, ct)) > 0)
            {
                var slice = read == ChunkBytes ? buffer : buffer[..read];
                await _link.SendAsync(new MessageFrame(Frame("chunk",
                    new XAttribute("seq", chunks),
                    new XAttribute("data", Convert.ToBase64String(slice))).ToString()), ct);
                chunks++;
            }
        }

        await _link.SendAsync(new MessageFrame(Frame("end",
            new XAttribute("sha256", sha)).ToString()), ct);

        var ack = await ReadAckAsync(ct);
        if (!ack.ok) throw new LinkException("REJECTED", ack.error ?? "对端拒收");

        return new FileSendResult(name, info.Length, sha, chunks);
    }

    /// <summary>
    /// 收一个文件：自己去读第一帧，读到 begin 就开始。
    /// 只处理一条完整的文件传输，处理完即返回。
    /// </summary>
    public async Task<FileReceiveResult> ReceiveFileAsync(
        string destDirectory, TimeSpan? idleTimeout = null, CancellationToken ct = default)
    {
        var timeout = idleTimeout ?? TimeSpan.FromSeconds(120);
        Directory.CreateDirectory(destDirectory);

        while (true)
        {
            var frame = await _link.ReceiveAsync(timeout, ct)
                ?? throw new LinkException("RECV_TIMEOUT", "等不到数据帧");

            var x = XElement.Parse(frame.Text);
            if (x.Name.LocalName != "transfer")
                throw new LinkException("BAD_FRAME", "不是传输帧: " + x.Name.LocalName);

            var kind = (string?)x.Attribute("kind") ?? "";
            if (kind == "begin")
                return await ReceiveNextAsync(destDirectory, null, x, timeout, ct);

            throw new LinkException("BAD_FRAME", "期待 begin，收到: " + kind);
        }
    }

    /// <summary>
    /// 从**已收到的 begin 帧**继续收完一个文件。
    /// 技能包层用它逐文件流转：它先看到 begin，再交进来接着收。
    ///
    /// relativePath 为空时用帧里的 name；给值时用它（技能包里是相对路径）。
    /// 两条路都做路径安全校验 —— 这是往别人机器上落文件，最危险的一步。
    /// </summary>
    public async Task<FileReceiveResult> ReceiveNextAsync(
        string destDirectory,
        string? relativePath,
        XElement beginFrame,
        TimeSpan idleTimeout,
        CancellationToken ct = default)
    {
        if (beginFrame.Name.LocalName != "transfer" || (string?)beginFrame.Attribute("kind") != "begin")
            throw new LinkException("BAD_FRAME", "传进来的不是 begin 帧");

        var frameName = (string?)beginFrame.Attribute("name") ?? "unnamed";
        var name = string.IsNullOrEmpty(relativePath) ? frameName : relativePath;

        if (!IsSafeRelative(name))
            throw new LinkException("BAD_NAME", "文件名不安全: " + name);

        var expectedSize = (long?)beginFrame.Attribute("size") ?? -1;
        var expectedSha = (string?)beginFrame.Attribute("sha256") ?? "";
        if (expectedSize < 0 || expectedSize > MaxFileBytes)
            throw new LinkException("BAD_SIZE", "申报大小不合法: " + expectedSize);

        var targetPath = Path.Combine(destDirectory, name.Replace('/', Path.DirectorySeparatorChar));
        var parent = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

        var partPath = targetPath + ".part";
        File.Delete(partPath);

        var chunks = 0;
        long written = 0;

        try
        {
            while (true)
            {
                var frame = await _link.ReceiveAsync(idleTimeout, ct)
                    ?? throw new LinkException("RECV_TIMEOUT", "等不到数据帧");

                var x = XElement.Parse(frame.Text);
                if (x.Name.LocalName != "transfer")
                    throw new LinkException("BAD_FRAME", "不是传输帧: " + x.Name.LocalName);

                var kind = (string?)x.Attribute("kind") ?? "";

                if (kind == "chunk")
                {
                    var bytes = Convert.FromBase64String((string?)x.Attribute("data") ?? "");
                    written += bytes.Length;
                    if (written > expectedSize)
                        throw new LinkException("SIZE_MISMATCH", "收到的字节数超过申报大小");

                    await using var fs = new FileStream(partPath, FileMode.Append, FileAccess.Write);
                    await fs.WriteAsync(bytes, ct);
                    chunks++;
                    continue;
                }

                if (kind == "end")
                {
                    var finalSha = (string?)x.Attribute("sha256") ?? "";
                    var actualSha = await Sha256OfFileAsync(partPath, ct);

                    var sizeOk = written == expectedSize;
                    var shaOk = string.Equals(actualSha, finalSha, StringComparison.OrdinalIgnoreCase)
                                && string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase);

                    if (!sizeOk || !shaOk)
                    {
                        File.Delete(partPath);
                        var why = !sizeOk
                            ? "大小不符：申报 " + expectedSize + "，实收 " + written
                            : "校验不符：申报 " + expectedSha + "，实收 " + actualSha;
                        await SendAckAsync(false, actualSha, why, ct);
                        throw new LinkException("VERIFY_FAILED", why);
                    }

                    File.Move(partPath, targetPath, overwrite: true);
                    await SendAckAsync(true, actualSha, null, ct);

                    return new FileReceiveResult(name, targetPath, written, actualSha, chunks);
                }

                throw new LinkException("BAD_FRAME", "未知的传输帧类型: " + kind);
            }
        }
        catch
        {
            if (File.Exists(partPath)) File.Delete(partPath);
            throw;
        }
    }

    /// <summary>
    /// 路径安全：必须是相对路径、不许穿越出去。
    /// 判据写在唯一一处，发送与接收两侧都用它。
    /// </summary>
    public static bool IsSafeRelative(string rel)
    {
        if (string.IsNullOrWhiteSpace(rel)) return false;
        if (Path.IsPathRooted(rel)) return false;
        if (rel.Contains("..")) return false;
        if (rel.Contains(':')) return false;
        return true;
    }

    private async Task<(bool ok, string sha, string? error)> ReadAckAsync(CancellationToken ct)
    {
        var ackFrame = await _link.ReceiveAsync(_ackTimeout, ct)
            ?? throw new LinkException("ACK_TIMEOUT", "等不到对端回执");

        var ack = XElement.Parse(ackFrame.Text);
        // 握手被拒时对端回的是 denied 帧 —— 直接把原因抛出来，别报成「不是 ack」
        if ((string?)ack.Attribute("kind") == "denied")
            throw new LinkException("DENIED", (string?)ack.Attribute("reason") ?? "对端拒绝");
        if (ack.Name.LocalName != "transfer" || (string?)ack.Attribute("kind") != "ack")
            throw new LinkException("BAD_ACK", "对端回的不是 ack: " + ack.Name.LocalName);

        var ok = string.Equals((string?)ack.Attribute("ok"), "true", StringComparison.OrdinalIgnoreCase);
        return (ok, (string?)ack.Attribute("sha256") ?? "", (string?)ack.Attribute("error"));
    }

    private Task SendAckAsync(bool ok, string sha, string? error, CancellationToken ct)
    {
        var ack = Frame("ack",
            new XAttribute("ok", ok ? "true" : "false"),
            new XAttribute("sha256", sha));

        if (!ok && !string.IsNullOrEmpty(error))
            ack.Add(new XAttribute("error", error));

        return _link.SendAsync(new MessageFrame(ack.ToString()), ct);
    }

    private static XElement Frame(string kind, params XAttribute[] attributes)
        => new("transfer", new XAttribute("kind", kind), attributes);

    private static async Task<string> Sha256OfFileAsync(string path, CancellationToken ct)
    {
        await using var fs = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}