# SecureLink v1.5.0 (beta)

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.0/beta/RELEASE-1.5.0.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.0/beta/RELEASE-1.5.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.0/beta/RELEASE-1.5.0.ja.md)

公開日: 2026-12-16 · 前版: [v1.4.0](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.4.0/beta/RELEASE-1.4.0.ja.md)

RemoteToolFace 1.5.0 と同時に公開した 1.5.0 版。v1.4.0 以降の変更を含みます。

## この版の変更点

- **ハンドシェイクに送信者名。** `slt send` / `slt sendbundle` が `--as 名前` を受け付け、受信側は誰から来たかを記録します。
- **1 ウィンドウ・1 プロセス。** ウィンドウアプリ（`sltui`）はバックグラウンドでサーバーを内蔵し、閉じると停止します。ポートは `SLT_PORT`（既定 8790）、バインド先は `SLT_BIND`。ポートが埋まっている場合は理由をそのまま表示します。
- **WB インスタンスごとのエンドポイント。** 実行時のエンドポイントは WB-AGENT インスタンス名ごとに命名され、同じホストの複数インスタンスが衝突しません。
- **自己テスト 24 項目。**

## アセット

| ファイル | SHA-256 |
|---|---|
| securelink-1.5.0-macos-arm64.tar.gz | 12786c9ca260c9e91204e0ff7b48b865b9d4981493da249e07d9e1929bb8cf76 |
| securelink-1.5.0-winx64.tar.gz | cc66508ea2ff010cf8e9ae2cd3e9035ca51ca96d8a52062f7ca8697ea7ffdfd4 |

どちらもフレームワーク依存です（.NET 10 ランタイムが必要）。展開後、`slt ui` でウィンドウを開き、`slt serve` で受信を開始します。
