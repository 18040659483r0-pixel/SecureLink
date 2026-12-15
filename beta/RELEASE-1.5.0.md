# SecureLink v1.5.0 (beta)

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.0/beta/RELEASE-1.5.0.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.0/beta/RELEASE-1.5.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.0/beta/RELEASE-1.5.0.ja.md)

Released: 2026-12-16 · Previous: [v1.4.0](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.4.0/beta/RELEASE-1.4.0.md)

Version 1.5.0, released alongside RemoteToolFace 1.5.0. It carries the changes made since v1.4.0.

## What changed

- **Initiator name in the hello handshake.** `slt send` / `slt sendbundle` accept `--as <name>`; the receiver records who sent it.
- **One window, one process.** The window app (`sltui`) hosts its own server in the background and stops it when closed; the port comes from `SLT_PORT` (default 8790) and the bind address from `SLT_BIND`. A busy port now reports the reason plainly.
- **Named endpoints per WB instance.** Runtime endpoints are named per WB-AGENT instance, so several instances on one host no longer collide.
- **Self-test 24 checks.**

## Assets

| File | SHA-256 |
|---|---|
| securelink-1.5.0-macos-arm64.tar.gz | 12786c9ca260c9e91204e0ff7b48b865b9d4981493da249e07d9e1929bb8cf76 |
| securelink-1.5.0-winx64.tar.gz | cc66508ea2ff010cf8e9ae2cd3e9035ca51ca96d8a52062f7ca8697ea7ffdfd4 |

Both packages are framework-dependent (install the .NET 10 runtime first). Unpack into a directory, start the window with `slt ui`, then `slt serve` to receive.
