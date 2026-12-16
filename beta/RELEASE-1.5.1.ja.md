# SecureLink v1.5.1 (beta)

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.1/beta/RELEASE-1.5.1.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.1/beta/RELEASE-1.5.1.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.1/beta/RELEASE-1.5.1.ja.md)

公開日: 2026-12-16 · 前版: [v1.5.0](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.0/beta/RELEASE-1.5.0.ja.md)

RemoteToolFace 1.5.1 と同時のリリースです。SecureLink 側のプロトコルは変わりません（独自の 8790 サービスと `~/.securelink/` の状態はそのまま）。

## この版の変更点

- **ドキュメントを新しい WhiteBox（v1.3.3.00+）のエンドポイント方式に合わせました。** 同一マシン複数インスタンスの節から「インスタンスごとに HOME を分ける」を削除。エンドポイントは RemoteToolFace の管轄で、制御モード中だけ `<インスタンス設定ディレクトリ>/state/remote-tool/face-<インスタンス名>.sock` に作られます。
- **二環境・四役の隔離試験を再実施**：A と B が同じコントローラ環境、C と D が同じ被制御環境。A→C、B→D のファイルはバイト単位で一致（SHA-256 同一）。誤ったペアリングコードは `BAD_CODE`、誤ったインスタンス名は `AGENT_MISMATCH` で拒否。
- **セルフチェック 24 項目**（変更なし）。

## アセット

| ファイル | SHA-256 |
|---|---|
| securelink-1.5.1-macos-arm64.tar.gz | 380fde5e3d8fa329a093e09f962b6d85d693fb8c31623f8b13cf36773a66ff02 |
| securelink-1.5.1-winx64.tar.gz | 274fda577130db2bbf2ffcc4c70426b4c27e8b0bd143118a5ebe1afe420da51f |

どちらもフレームワーク依存です（.NET 10 ランタイムが必要）。展開後、`slt ui` でウィンドウを開き、`slt serve` で受信を開始します。
