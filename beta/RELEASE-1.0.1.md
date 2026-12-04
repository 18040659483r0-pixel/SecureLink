# SecureLink v1.0.1 (beta)

[中文](RELEASE-1.0.1.zh-CN.md) · [日本語](RELEASE-1.0.1.ja.md)

> **beta** — the API and error codes may still change.

Moving a file — or a whole skill directory — between two machines, with verification that refuses broken data.

## Download

Both platforms below. Each archive is a self-contained folder: unpack it and run the launcher script.

| Asset | Platform | SHA-256 |
|---|---|---|
| `securelink-1.0.1-macos-arm64.tar.gz` | macOS (Apple Silicon) | `93323ea9a75537de47e528cd801e7ed63419296d48a25608ed302d6abec68248` |
| `securelink-1.0.1-winx64.tar.gz` | Windows x64 | `4e78a9d4a5272565e56089ac0e0303826abec9e0d1af7ad2745c2081cddc3175` |

Verify before use:

```bash
shasum -a 256 -c securelink-1.0.1-macos-arm64.tar.gz.sha256
```

## Requirements

**.NET 10 Runtime** (not the SDK): <https://dotnet.microsoft.com/download>

## Run

```bash
# unpack
tar -xzf securelink-1.0.1-macos-arm64.tar.gz -C slt

# on the receiving machine
./slt/slt.sh serve --bind <your-lan-ip> --port 8790 --dest ./inbox

# on the sending machine
./slt/slt.sh send <peer-ip>:8790 myfile.txt
./slt/slt.sh sendbundle <peer-ip>:8790 ./MySkill
```

Windows: `slt\slt.cmd` with the same arguments.

**Use the launcher script, not the raw binary.** The raw executable looks for .NET only in the system default location; if .NET lives elsewhere (e.g. `~/.dotnet`), it wrongly reports "You must install .NET". The scripts find `dotnet` first, then run the DLL.

Check the version: `./slt/slt.sh --version` → `slt 1.0.1`

## What it does

- **Nothing lands half-written.** The receiver writes `.part` and renames only after the checksum matches.
- **Bundles are all-or-nothing.** A manifest goes first; one missing file rejects the whole bundle.
- **Path traversal is refused.** `../` and absolute paths in a manifest are rejected outright.

## What changed since 1.0.0

First public release. No earlier version exists.

## Known limits

- No encryption — plaintext on the wire; use inside a LAN or a trusted tunnel.
- No resume — a broken transfer starts over.
- No compression — 2 MB chunks as-is.
- File permissions do not travel: a script executable on the sender is not executable on the receiver. Call it with `sh script.sh`, or `chmod +x` it first. This is deliberate — carrying permission bits would mean handling filesystems that lack them.