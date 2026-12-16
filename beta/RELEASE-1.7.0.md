# SecureLink v1.7.0 (beta)

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.7.0/beta/RELEASE-1.7.0.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.7.0/beta/RELEASE-1.7.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.7.0/beta/RELEASE-1.7.0.ja.md)

Released: 2026-12-17 · Previous: [v1.5.1](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.1/beta/RELEASE-1.5.1.md)

Handshakes are now signed with a long-term key (v1.6.0), and the transfer channel is encrypted (v1.7.0).

## What changed

- **Signed handshake and remember-by-key (v1.6.0).** The `hello` / `welcome` frames carry `keyid`, `ts`, `nonce`, `sig` and the public key. A peer whose key is already remembered (in `trusted-keys.xml`, next to the state file) is accepted without re-checking the instance name or pairing code; a new key must still match the instance name and pairing code once, then it is remembered. Old unsigned frames are still accepted (compatibility). The identity is `keyid` = first 16 hex chars of SHA-256(public key PEM); the long-term key lives in `signing.key` (mode 600; `SLT_SIGNING_KEY` overrides).
- **Encrypted session (v1.7.0).** The handshake (`ENC1HELLO` / `ENC1WELCOME`) carries an ephemeral ECDH P-256 key signed by the long-term key (MITM-proof); the derived session key encrypts every frame with AES-256-GCM and a monotonic sequence number (replay refused). The server still accepts old plaintext clients (compatibility).
- **New error codes**: `BAD_SIGNATURE`, `STALE`, `REPLAY`, `BAD_KEY`, `E2E_PROTOCOL`, `E2E_BAD_SIGNATURE`, `E2E_KEY_MISMATCH`, `E2E_REPLAY`.
- **Shared crypto component.** `CryptoAuth.RsaSha256` is now bundled in this repository (`CryptoAuth.RsaSha256/`) and referenced by the project.
- **Self-test 35 checks** (was 24): new group 8 — key handshake, remembered key passes after rename, tampered frame refused, unknown key refused, replay refused, welcome is signed; new group 9 — encrypted round trip, key remembered, first frame is `ENC1HELLO`, rogue server refused.

## Assets

| File | SHA-256 |
|---|---|
| securelink-1.7.0-macos-arm64.tar.gz | 4f91955286f38d9f4e1cfb2d0220e82809d63bb32464161097cbb963d785a591 |
| securelink-1.7.0-winx64.tar.gz | 324a29c501f9a6153185f95c19d99692f778a46daf8017f143c623327d78ba26 |
