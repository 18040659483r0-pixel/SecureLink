# SecureLink v1.7.0（beta）

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.7.0/beta/RELEASE-1.7.0.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.7.0/beta/RELEASE-1.7.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.7.0/beta/RELEASE-1.7.0.ja.md)

发布日期：2026-12-17 · 上一版：[v1.5.1](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.1/beta/RELEASE-1.5.1.md)

握手改成用**长期钥匙签名**（v1.6.0），传输通道也**加密**了（v1.7.0）。

## 改了什么

- **签名握手与「认过即放行」（v1.6.0）**：`hello` / `welcome` 帧带 `keyid`、`ts`、`nonce`、`sig` 与公钥。已经记住钥匙的对端（`trusted-keys.xml`，与状态文件同目录）不再核对实例名与配对码；新钥匙仍须先过一次「实例名 + 配对码」，通过后记住。旧的无签名帧仍兼容。身份号 `keyid` = 公钥 PEM 的 SHA-256 前 16 位；长期钥匙在 `signing.key`（权限 600；`SLT_SIGNING_KEY` 可改）。
- **会话加密（v1.7.0）**：握手 `ENC1HELLO` / `ENC1WELCOME` 各带临时 ECDH P-256 钥匙，由长期钥匙签名（防中间人）；协商出的会话密钥把每一帧用 AES-256-GCM 加密，并带自增序号（重放被拒）。服务端仍兼容老版明文客户端。
- **新错误码**：`BAD_SIGNATURE`、`STALE`、`REPLAY`、`BAD_KEY`、`E2E_PROTOCOL`、`E2E_BAD_SIGNATURE`、`E2E_KEY_MISMATCH`、`E2E_REPLAY`。
- **内置加密组件**：`CryptoAuth.RsaSha256` 现已随本仓提供（`CryptoAuth.RsaSha256/`），工程已引用。
- **自测 35 项**（原 24 项）：新增第 8 组 —— 带钥匙握手、改过名后认过的钥匙照样放行、篡改帧被拒、陌生钥匙被拒、重放被拒、welcome 带签名；新增第 9 组 —— 加密往返、钥匙被记、线上第一帧是 `ENC1HELLO`、假冒服务端被拒。

## 资产

| 文件 | SHA-256 |
|---|---|
| [securelink-1.7.0-macos-arm64.tar.gz](https://github.com/18040659483r0-pixel/SecureLink/releases/download/v1.7.0/securelink-1.7.0-macos-arm64.tar.gz) | 4f91955286f38d9f4e1cfb2d0220e82809d63bb32464161097cbb963d785a591 |
| [securelink-1.7.0-winx64.tar.gz](https://github.com/18040659483r0-pixel/SecureLink/releases/download/v1.7.0/securelink-1.7.0-winx64.tar.gz) | 324a29c501f9a6153185f95c19d99692f778a46daf8017f143c623327d78ba26 |
