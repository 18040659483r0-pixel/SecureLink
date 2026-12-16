# SecureLink v1.7.0（beta）

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.7.0/beta/RELEASE-1.7.0.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.7.0/beta/RELEASE-1.7.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.7.0/beta/RELEASE-1.7.0.ja.md)

公開日：2026-12-17 · 前回：[v1.5.1](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.1/beta/RELEASE-1.5.1.md)

ハンドシェイクを**長期鍵で署名**し（v1.6.0）、転送経路を**暗号化**しました（v1.7.0）。

## 変更点

- **署名ハンドシェイクと鍵による記憶（v1.6.0）**：`hello` / `welcome` フレームに `keyid`・`ts`・`nonce`・`sig` と公開鍵が付きます。鍵を既に記憶している相手（`trusted-keys.xml`、状態ファイルと同じディレクトリ）はインスタンス名やペアコードを再確認せず受理します。新しい鍵は一度だけインスタンス名 + ペアコードの確認を通し、その後記憶されます。旧来の未署名フレームも互換として受理します。identity は `keyid` = 公開鍵 PEM の SHA-256 先頭 16 桁。長期鍵は `signing.key`（権限 600、`SLT_SIGNING_KEY` で変更可）。
- **セッション暗号化（v1.7.0）**：ハンドシェイク `ENC1HELLO` / `ENC1WELCOME` は一時 ECDH P-256 鍵を持ち、長期鍵で署名されます（中間者対策）。導出したセッション鍵で各フレームを AES-256-GCM で暗号化し、単調増加するシーケンス番号を付けます（リプレイ拒否）。サーバは旧版の平文クライアントも受け付けます。
- **新しいエラーコード**：`BAD_SIGNATURE`、`STALE`、`REPLAY`、`BAD_KEY`、`E2E_PROTOCOL`、`E2E_BAD_SIGNATURE`、`E2E_KEY_MISMATCH`、`E2E_REPLAY`。
- **暗号コンポーネント同梱**：`CryptoAuth.RsaSha256` を本リポジトリに同梱（`CryptoAuth.RsaSha256/`）し、プロジェクトから参照します。
- **セルフテスト 35 項目**（旧 24）：第 8 グループ追加 — 鍵付きハンドシェイク、改名後も記憶済みの鍵を受理、改ざん拒否、未知の鍵拒否、リプレイ拒否、welcome の署名。第 9 グループ追加 — 暗号往復、鍵記憶、初回フレームが `ENC1HELLO`、偽サーバ拒否。

## アセット

| ファイル | SHA-256 |
|---|---|
| [securelink-1.7.0-macos-arm64.tar.gz](https://github.com/18040659483r0-pixel/SecureLink/releases/download/v1.7.0/securelink-1.7.0-macos-arm64.tar.gz) | 4f91955286f38d9f4e1cfb2d0220e82809d63bb32464161097cbb963d785a591 |
| [securelink-1.7.0-winx64.tar.gz](https://github.com/18040659483r0-pixel/SecureLink/releases/download/v1.7.0/securelink-1.7.0-winx64.tar.gz) | 324a29c501f9a6153185f95c19d99692f778a46daf8017f143c623327d78ba26 |
