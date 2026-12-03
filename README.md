# SecureLink

**Transfer files and skill bundles between two machines — with integrity checks that actually refuse broken data.**

[中文](README.zh-CN.md) · [日本語](README.ja.md)

> **Status: v1.0.1 (beta)** — the API and error codes may still change.

## What it is

A small, focused library and CLI for moving a file — or a whole skill directory — from machine A to machine B over a plaintext TCP channel, with SHA-256 verification at both ends.

It is **not** a general-purpose sync tool, and it does **not** do encryption yet. What it does do, it does carefully:

- **Nothing lands half-written.** The receiver writes to a `.part` file and only renames it after the checksum matches.
- **A skill bundle is all-or-nothing.** A manifest goes first; if one file is missing, the whole bundle is rejected.
- **Path traversal is refused.** `../` and absolute paths in a bundle manifest are rejected outright.

## Why not just copy files?

Because "the file is there" and "the file is correct" are different claims. A half-transferred skill installed on a remote machine shows up as *"some feature occasionally fails"* — not as an error message. That is much harder to diagnose than a refused transfer.

## Quick start

Requires **.NET 10 Runtime** (not the SDK): <https://dotnet.microsoft.com/download>

**On the receiving machine:**

```bash
./dist/osx-arm64/slt.sh serve --bind <your-lan-ip> --port 8790 --dest /tmp/inbox
```

**On the sending machine:**

```bash
./dist/osx-arm64/slt.sh send <peer-ip>:8790 myfile.txt
./dist/osx-arm64/slt.sh sendbundle <peer-ip>:8790 ./MySkill
```

Windows: use `dist\win-x64\slt.cmd` with the same arguments.

> **Always use the launcher script** (`slt.sh` / `slt.cmd`), not the raw `slt` binary. The raw binary looks for .NET only in the system default location; if .NET lives elsewhere (e.g. `~/.dotnet`), it wrongly reports "You must install .NET". The scripts locate `dotnet` first, then run the DLL.

## What's in the box

| Path | What |
|---|---|
| `src/` | Channel abstraction, plaintext implementation, file transfer, bundle transfer |
| `Cli/` | The `slt` command |
| `SelfTest/` | 19 self-checks (transfer, checksum mismatch, path traversal, bundle incomplete, permissions) |
| `dist/osx-arm64/`, `dist/win-x64/` | Prebuilt binaries with launcher scripts |
| `SKILL.md` | Usage notes for an AI agent |
| `DESIGN.md` | Why it is built this way |

## Three safety rules (built in, not optional)

1. Receiver writes `.part`, renames only after checksum matches.
2. Checksum mismatch ⇒ delete the partial file, reply with failure.
3. Size mismatch also counts as failure — "sent half and reported success" is refused.

## Known limits (honest list)

- **No encryption.** Plaintext on the wire; use it inside a LAN or a trusted tunnel.
- **No resume.** A broken transfer means starting over.
- **No compression.** 2 MB chunks, as-is.
- **File permissions do not travel.** A script that was executable on the sender is not executable on the receiver. Call it with `sh script.sh`, or `chmod +x` it first. This is deliberate: carrying permission bits would mean handling filesystems that don't have them (Windows), turning into a pile of platform branches.

## Verify it yourself

```bash
dotnet build src/SecureLink.csproj -c Debug
dotnet build Cli/Cli.csproj -c Debug
dotnet run --project SelfTest/SelfTest.csproj -c Debug   # expect PASS 19 · FAIL 0
```

## Downloads

Prebuilt binaries are attached to each release: see the **Assets** section of
<https://github.com/18040659483r0-pixel/SecureLink/releases/latest>

## License

MIT — see [LICENSE](LICENSE).