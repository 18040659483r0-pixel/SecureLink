# SecureLink v1.4.0 (beta)

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.4.0/beta/RELEASE-1.4.0.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.4.0/beta/RELEASE-1.4.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.4.0/beta/RELEASE-1.4.0.ja.md)

Released: 2026-12-16 · Previous: [v1.1.1](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.1.1/beta/RELEASE-1.1.1.md)

This release adds multi-instance identity (WB-AGENT name + pairing code), explicit refusal reasons, multi-peer records, and TESTING.md.

## What changed

- **Multi-instance identity.** `slt serve --agent <name> --code <6 digits>` sets an instance name and pairing code (auto-generated when omitted). A client must first send a hello with that name and code; a mismatch is refused with the real reason (AGENT_MISMATCH / BAD_CODE), and a client that skips the hello gets NEED_HELLO. `slt send` / `sendbundle` accept `--agent` and `--code`; without `--agent` the old behaviour applies. `slt peers --probe` records the peer's instance name.
- **Clearer refusals.** When a transfer is refused, the sender reports the peer's actual reason instead of "not an ack".
- **One-to-many.** The peer registry keeps every peer; `slt status` and the window list all known peers (endpoint, instance name, last outcome).
- **TESTING.md.** How to test: the unit self-test, and an isolated multi-instance test (one sender, several receivers with distinct names and pairing codes).

## Assets

| File | SHA-256 |
|---|---|
| securelink-1.4.0-macos-arm64.tar.gz | 37084074e8dbee09396aa93dac708d504be539d3fb5fec9dce7a1f712fc1261f |
| securelink-1.4.0-winx64.tar.gz | d197828c4157376bce3dac6d08d43e73c2cd977c1fe649c802a89a880d8cf8a1 |

Both packages are framework-dependent (install the .NET 10 runtime first). Unpack into a directory, start the window with `slt ui`, then `slt serve` to receive.
