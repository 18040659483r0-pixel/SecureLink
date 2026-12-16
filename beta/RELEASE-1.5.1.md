# SecureLink v1.5.1 (beta)

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.1/beta/RELEASE-1.5.1.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.1/beta/RELEASE-1.5.1.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.1/beta/RELEASE-1.5.1.ja.md)

Released: 2026-12-16 · Previous: [v1.5.0](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.0/beta/RELEASE-1.5.0.md)

Released alongside RemoteToolFace 1.5.1. No protocol change on the SecureLink side: it keeps its own 8790 service and `~/.securelink/` state.

## What changed

- **Docs follow the new WhiteBox (v1.3.3.00+) endpoint layout.** The multi-instance section no longer says "one HOME per instance"; endpoints belong to RemoteToolFace and are created per instance name under `<instance config dir>/state/remote-tool/face-<instance>.sock` only while controlled mode is on.
- **Two-environment four-role isolated test re-run**: A and B in one controller environment, C and D in one controlled environment. A→C and B→D files arrive byte-identical (same SHA-256); wrong pairing code is refused with BAD_CODE; wrong instance name with AGENT_MISMATCH.
- **Self-test 24 checks** (unchanged).

## Assets

| File | SHA-256 |
|---|---|
| securelink-1.5.1-macos-arm64.tar.gz | 380fde5e3d8fa329a093e09f962b6d85d693fb8c31623f8b13cf36773a66ff02 |
| securelink-1.5.1-winx64.tar.gz | 274fda577130db2bbf2ffcc4c70426b4c27e8b0bd143118a5ebe1afe420da51f |

Both packages are framework-dependent (install the .NET 10 runtime first). Unpack into a directory, start the window with `slt ui`, then `slt serve` to receive.
