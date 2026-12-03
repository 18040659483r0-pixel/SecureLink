using System.Security.Cryptography;
using System.Xml.Linq;

namespace SecureLink;

/// <summary>技能包里一个文件的登记项。</summary>
public sealed record BundleEntry(string RelativePath, long Bytes, string Sha256);

/// <summary>发一个技能包的结果。</summary>
public sealed record BundleSendResult(string Name, int Files, long Bytes);

/// <summary>收一个技能包的结果。</summary>
public sealed record BundleReceiveResult(string Name, string SavedDirectory, int Files, long Bytes);

/// <summary>
/// 传一整个技能包（目录）。
///
/// 为什么需要它而不只是「循环调用传文件」：
///   ① 一个技能包必须**整体成功或整体不认** —— 传了一半的技能装上去会跑出怪问题；
///   ② 清单先发，接收方就知道该收几个、每个多大、校验值多少 —— 少收一个能当场发现；
///   ③ 相对路径要防穿越（../../etc/passwd 这类）—— 这是往别人机器上落文件，最危险的一步。
///
/// 协议（在文件传输之上再加三帧）：
///   bundle-begin  name count      — 开包，报总文件数
///   manifest      path size sha256 — 逐个登记（全部登记完才开始传内容）
///   （逐个文件走 FileTransfer 的 begin/chunk/end/ack）
///   bundle-end    ok [error]      — 收尾，整体成败
/// </summary>
public sealed class SkillBundleTransfer
{
    /// <summary>一个技能包最多多少个文件（防止误传整个盘）。</summary>
    public const int MaxFiles = 5000;

    /// <summary>一个技能包的总大小上限。</summary>
    public const long MaxBundleBytes = 1024L * 1024 * 1024;

    private readonly ILink _link;
    private readonly FileTransfer _files;

    public SkillBundleTransfer(ILink link, TimeSpan? ackTimeout = null)
    {
        _link = link;
        _files = new FileTransfer(link, ackTimeout);
    }

    /// <summary>发一整个目录。</summary>
    public async Task<BundleSendResult> SendBundleAsync(
        string localDirectory, string? bundleName = null, CancellationToken ct = default)
    {
        if (!Directory.Exists(localDirectory))
            throw new LinkException("NO_DIRECTORY", "目录不存在: " + localDirectory);

        var root = Path.GetFullPath(localDirectory);
        var name = bundleName ?? new DirectoryInfo(root).Name;

        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(root, p))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();

        if (files.Length == 0) throw new LinkException("EMPTY_BUNDLE", "目录里没有文件");
        if (files.Length > MaxFiles) throw new LinkException("TOO_MANY_FILES", "文件数超过上限 " + MaxFiles);

        long total = 0;
        var entries = new List<BundleEntry>();
        foreach (var rel in files)
        {
            var full = Path.Combine(root, rel);
            var info = new FileInfo(full);
            var sha = await Sha256OfFileAsync(full, ct);
            entries.Add(new BundleEntry(rel.Replace('\\', '/'), info.Length, sha));
            total += info.Length;
        }

        if (total > MaxBundleBytes)
            throw new LinkException("TOO_LARGE", "总大小超过上限 " + MaxBundleBytes + " 字节");

        await _link.SendAsync(new MessageFrame(new XElement("transfer",
            new XAttribute("kind", "bundle-begin"),
            new XAttribute("name", name),
            new XAttribute("count", entries.Count)).ToString()), ct);

        foreach (var e in entries)
        {
            await _link.SendAsync(new MessageFrame(new XElement("transfer",
                new XAttribute("kind", "manifest"),
                new XAttribute("path", e.RelativePath),
                new XAttribute("size", e.Bytes),
                new XAttribute("sha256", e.Sha256)).ToString()), ct);
        }

        foreach (var e in entries)
        {
            await _files.SendFileAsync(Path.Combine(root, e.RelativePath), e.RelativePath, ct);
        }

        await _link.SendAsync(new MessageFrame(new XElement("transfer",
            new XAttribute("kind", "bundle-end"),
            new XAttribute("ok", "true")).ToString()), ct);

        return new BundleSendResult(name, entries.Count, total);
    }

    /// <summary>
    /// 收一个技能包：先读第一帧，必须是 bundle-begin。
    /// 服务端也可以先自己窥探首帧判类型，再调 <see cref="ReceiveBundleNextAsync"/>。
    /// </summary>
    public async Task<BundleReceiveResult> ReceiveBundleAsync(
        string destRoot, TimeSpan? idleTimeout = null, CancellationToken ct = default)
    {
        var timeout = idleTimeout ?? TimeSpan.FromSeconds(300);
        Directory.CreateDirectory(destRoot);

        while (true)
        {
            var frame = await _link.ReceiveAsync(timeout, ct);
            if (frame is null) throw new LinkException("RECV_TIMEOUT", "等不到技能包帧");

            var x = XElement.Parse(frame.Text);
            if (x.Name.LocalName != "transfer")
                throw new LinkException("BAD_FRAME", "不是传输帧: " + x.Name.LocalName);

            var kind = (string?)x.Attribute("kind") ?? "";
            if (kind == "bundle-begin")
                return await ReceiveBundleNextAsync(destRoot, x, timeout, ct);

            throw new LinkException("BAD_FRAME", "期待 bundle-begin，收到: " + kind);
        }
    }

    /// <summary>
    /// 从**已收到的 bundle-begin 帧**继续收完一个技能包。
    /// 服务端分发时用它：先窥探首帧判类型，再决定交给文件层还是包层。
    /// </summary>
    public async Task<BundleReceiveResult> ReceiveBundleNextAsync(
        string destRoot, XElement bundleBeginFrame, TimeSpan idleTimeout, CancellationToken ct = default)
    {
        if (bundleBeginFrame.Name.LocalName != "transfer"
            || (string?)bundleBeginFrame.Attribute("kind") != "bundle-begin")
        {
            throw new LinkException("BAD_FRAME", "传进来的不是 bundle-begin 帧");
        }

        Directory.CreateDirectory(destRoot);

        var name = (string?)bundleBeginFrame.Attribute("name") ?? "bundle";
        if (name.Contains("..") || Path.IsPathRooted(name) || name.Contains('/') || name.Contains('\\'))
            throw new LinkException("BAD_NAME", "包名不合法: " + name);

        var count = (int?)bundleBeginFrame.Attribute("count") ?? 0;
        if (count <= 0 || count > MaxFiles)
            throw new LinkException("BAD_COUNT", "文件数不合法: " + count);

        var bundleDir = Path.Combine(destRoot, name);
        Directory.CreateDirectory(bundleDir);

        var expected = new List<BundleEntry>();
        var received = new List<string>();
        long totalBytes = 0;

        while (true)
        {
            var frame = await _link.ReceiveAsync(idleTimeout, ct);
            if (frame is null) throw new LinkException("RECV_TIMEOUT", "等不到技能包帧");

            var x = XElement.Parse(frame.Text);
            if (x.Name.LocalName != "transfer")
                throw new LinkException("BAD_FRAME", "不是传输帧: " + x.Name.LocalName);

            var kind = (string?)x.Attribute("kind") ?? "";

            if (kind == "manifest")
            {
                var rel = (string?)x.Attribute("path") ?? "";
                if (!IsSafeRelative(rel))
                    throw new LinkException("BAD_PATH", "清单里有不安全的相对路径: " + rel);

                expected.Add(new BundleEntry(rel,
                    (long?)x.Attribute("size") ?? -1,
                    (string?)x.Attribute("sha256") ?? ""));
                continue;
            }

            if (kind == "bundle-end")
            {
                var missing = expected.Select(e => e.RelativePath).Except(received).ToArray();
                if (missing.Length > 0)
                    throw new LinkException("INCOMPLETE",
                        "少收了 " + missing.Length + " 个文件: " + string.Join(", ", missing.Take(5)));

                return new BundleReceiveResult(name, bundleDir, received.Count, totalBytes);
            }

            // 其余帧交给文件传输层：它需要看 begin/chunk/end 三帧
            if (kind is "begin" or "chunk" or "end")
            {
                if (expected.Count == 0)
                    throw new LinkException("BAD_FRAME", "还没收到清单就开始传文件");

                if (received.Count >= expected.Count)
                    throw new LinkException("BAD_FRAME", "文件数超出清单登记数");

                var next = expected[received.Count];
                var result = await _files.ReceiveNextAsync(bundleDir, next.RelativePath, x, idleTimeout, ct);

                if (result.Bytes != next.Bytes
                    || !string.Equals(result.Sha256, next.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new LinkException("MANIFEST_MISMATCH", "文件与清单不符: " + next.RelativePath);
                }

                received.Add(next.RelativePath);
                totalBytes += result.Bytes;
                continue;
            }

            throw new LinkException("BAD_FRAME", "未知帧类型: " + kind);
        }
    }

    /// <summary>
    /// 清单里的路径安全判断 —— 直接复用文件传输层那一处。
    /// 为什么不在本层再写一份：同一条规则两份实现，迟早会分叉；
    /// 而这条规则的分叉后果是「一头挡住了、另一头没挡」—— 也就是没挡。
    /// </summary>
    private static bool IsSafeRelative(string rel) => FileTransfer.IsSafeRelative(rel);

    private static async Task<string> Sha256OfFileAsync(string path, CancellationToken ct)
    {
        await using var fs = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}