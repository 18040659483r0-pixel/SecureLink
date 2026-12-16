# SecureLink

**Transfer files and skill bundles between two machines — with integrity checks that actually refuse broken data, and an encrypted, signed session.**

[中文](README.zh-CN.md) · [日本語](README.ja.md)

> **Status: v1.7.0 (beta)** — the API and error codes may still change.

## What it is

A small, focused library and CLI for moving a file — or a whole skill directory — from machine A to machine B, with SHA-256 verification at both ends.

Every connection is signed and encrypted (v1.6.0 / v1.7.0):

- **Signed handshake, remembered by key.** The `hello` / `welcome` frames carry a long-term RSA key's fingerprint (`keyid`), a signature, a timestamp and a nonce. A key already remembered in `trusted-keys.xml` (next to the state file) is accepted without re-checking the instance name or pairing code; a new key must pass that check once, then it is remembered. The long-term key lives in `signing.key` (mode 600; `SLT_SIGNING_KEY` overrides the path).
- **Encrypted session.** The handshake carries an ephemeral ECDH P-256 key signed by the long-term key; the derived session key encrypts every frame with AES-256-GCM and a monotonic sequence number (replay refused).
- **Compatibility.** The server still accepts old plaintext clients; a client always tries encryption and reports `E2E_PROTOCOL` when the peer cannot.

It is **not** a general-purpose sync tool. What it does do, it does carefully:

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
| `src/` | Channel abstraction, encrypted and plaintext links, signing keys, file transfer, bundle transfer |
| `CryptoAuth.RsaSha256/` | The shared RSA-SHA256 signing / verification component (source) |
| `Cli/` | The `slt` command |
| `SelfTest/` | 35 self-checks (transfer, checksum mismatch, path traversal, bundle incomplete, permissions, signed handshake, encrypted session) |
| `dist/osx-arm64/`, `dist/win-x64/` | Prebuilt binaries with launcher scripts |
| `SKILL.md` | Usage notes for an AI agent |
| `DESIGN.md` | Why it is built this way |

## Three safety rules (built in, not optional)

1. Receiver writes `.part`, renames only after checksum matches.
2. Checksum mismatch ⇒ delete the partial file, reply with failure.
3. Size mismatch also counts as failure — "sent half and reported success" is refused.

## Known limits (honest list)

- **Old plaintext clients still work** (server compatibility); upgrade every peer to v1.7.0 for encryption everywhere.
- **One-time re-pairing** when upgrading from v1.5.1 or earlier (old records carry no key).
- **No resume.** A broken transfer means starting over.
- **No compression.** 2 MB chunks, as-is.
- **File permissions do not travel.** A script that was executable on the sender is not executable on the receiver. Call it with `sh script.sh`, or `chmod +x` it first. This is deliberate: carrying permission bits would mean handling filesystems that don't have them (Windows), turning into a pile of platform branches.

## Verify it yourself

```bash
dotnet build src/SecureLink.csproj -c Debug
dotnet build Cli/Cli.csproj -c Debug
dotnet run --project SelfTest/SelfTest.csproj -c Debug   # expect PASS 35 · FAIL 0
```

## Downloads

Prebuilt binaries are attached to each release: see the **Assets** section of
<https://github.com/18040659483r0-pixel/SecureLink/releases/latest>

## License

MIT — see [LICENSE](LICENSE).
