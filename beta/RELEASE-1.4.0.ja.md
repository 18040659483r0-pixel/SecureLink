# SecureLink v1.4.0 (beta)

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.4.0/beta/RELEASE-1.4.0.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.4.0/beta/RELEASE-1.4.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.4.0/beta/RELEASE-1.4.0.ja.md)

公開日: 2026-12-16 · 前版: [v1.1.1](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.1.1/beta/RELEASE-1.1.1.md)

この版はマルチインスタンス識別（WB-AGENT 名 + ペアリングコード）、拒否理由の明示、複数相手先の記録、TESTING.md を追加しました。

## この版の変更点

- **マルチインスタンス識別。** `slt serve --agent 名前 --code 6桁` でインスタンス名とペアリングコードを設定（コード省略時は自動生成）。クライアントは先に hello で名前とコードを送る必要があり、不一致は実際の理由で拒否（AGENT_MISMATCH / BAD_CODE）、hello なしは NEED_HELLO。`slt send` / `sendbundle` に `--agent` と `--code` を追加。
- **拒否理由の明示。** 拒否時は相手の実際の理由を表示します。
- **一対多。** 相手先台帳は複数の相手先を保持します。
- **TESTING.md。** テスト方法を記載。

## アセット

| ファイル | SHA-256 |
|---|---|
| securelink-1.4.0-macos-arm64.tar.gz | 37084074e8dbee09396aa93dac708d504be539d3fb5fec9dce7a1f712fc1261f |
| securelink-1.4.0-winx64.tar.gz | d197828c4157376bce3dac6d08d43e73c2cd977c1fe649c802a89a880d8cf8a1 |

両パッケージはフレームワーク依存（.NET 10 ランタイムが必要）。
