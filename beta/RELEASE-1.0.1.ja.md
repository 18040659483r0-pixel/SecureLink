# SecureLink v1.0.1（beta）

[English](RELEASE-1.0.1.md) · [中文](RELEASE-1.0.1.zh-CN.md)

> ⬇️ **ソースとインストーラ：英語リリースページ下部の Assets** → https://github.com/18040659483r0-pixel/SecureLink/releases/tag/v1.0.1
> このページは説明のみです。開けない場合は末尾の直リンクをご利用ください。

> **beta** — API とエラーコードは変更される可能性があります。

ファイル、またはスキルディレクトリ全体を、あるマシンから別のマシンへ。**検証に通らなければ受け取らない**転送です。

## このバージョンでできること

- **中途半端なファイルを残さない**：受信側は `.part` に書き、チェックサム一致後にのみリネームします。
- **スキルバンドルは全部かゼロか**：まずマニフェストを送り、1 ファイルでも欠ければバンドル全体を拒否します。
- **パストラバーサルは拒否**：マニフェスト内の `../` や絶対パスは即座に拒否します。

## 必要なもの

**.NET 10 ランタイム**（SDK ではありません）：<https://dotnet.microsoft.com/download>

## 実行方法

```bash
tar -xzf securelink-1.0.1-macos-arm64.tar.gz -C slt

# 受信側
./slt/slt.sh serve --bind <LAN内IP> --port 8790 --dest ./inbox

# 送信側
./slt/slt.sh send <相手IP>:8790 myfile.txt
./slt/slt.sh sendbundle <相手IP>:8790 ./MySkill
```

Windows では `slt\slt.cmd`、引数は同じです。

**起動スクリプトを使ってください。`slt` / `slt.exe` を直接実行しないでください。** 直接実行すると .NET をシステム既定の場所だけ探すため、`~/.dotnet` など別の場所にインストールしていると「You must install .NET」と誤って表示されます（実際にはインストール済み）。スクリプトは先に `dotnet` を見つけ、それに DLL を渡します。

バージョン確認：`./slt/slt.sh --version` → `slt 1.0.1`

## 1.0.0 からの変更

最初の公開リリースです。以前のバージョンはありません。

## 既知の制限（正直なリスト）

- **暗号化なし**：平文で流れます。LAN 内または信頼できるトンネル内で使用してください。
- **レジュームなし**：途切れたら最初からやり直しです。
- **圧縮なし**：2MB 単位のまま送ります。
- **ファイルパーミッションは転送されません**：送信側で実行可能だったスクリプトは、受信側では実行できません。`sh script.sh` で呼ぶか、先に `chmod +x` してください。これは意図的です — パーミッションビットを運ぶと、それを持たないファイルシステム（Windows）の扱いが必要になり、プラットフォーム分岐が増えるためです。

## 直接ダウンロード

- macOS（Apple Silicon）：https://github.com/18040659483r0-pixel/SecureLink/releases/download/v1.0.1/securelink-1.0.1-macos-arm64.tar.gz
- Windows x64：https://github.com/18040659483r0-pixel/SecureLink/releases/download/v1.0.1/securelink-1.0.1-winx64.tar.gz
- macOS チェックサム：https://github.com/18040659483r0-pixel/SecureLink/releases/download/v1.0.1/securelink-1.0.1-macos-arm64.tar.gz.sha256
- Windows チェックサム：https://github.com/18040659483r0-pixel/SecureLink/releases/download/v1.0.1/securelink-1.0.1-winx64.tar.gz.sha256

リリースページ：https://github.com/18040659483r0-pixel/SecureLink/releases/tag/v1.0.1

## ライセンス

MIT — [LICENSE](../LICENSE) を参照してください。