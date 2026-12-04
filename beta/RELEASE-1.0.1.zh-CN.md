# SecureLink v1.0.1（beta）

[English](RELEASE-1.0.1.md) · [日本語](RELEASE-1.0.1.ja.md)

> ⬇️ **源码与安装包下载：都在英文发布页底部 Assets** → https://github.com/18040659483r0-pixel/SecureLink/releases/tag/v1.0.1
> 本页只是说明；打不开就用文末直链。

> **beta** —— 接口与错误码仍可能变。

把文件、或一整个技能目录，从一台机器送到另一台，并且**校验不过就不收**。

## 这一版做了什么

- **不会留下半份文件**：接收方先写 `.part`，校验通过才改名。
- **技能包要么整包成功、要么整包不认**：先发清单，少一个文件就整包拒收。
- **路径穿越一律拒绝**：清单里的 `../` 与绝对路径直接拒。

## 需要什么

**.NET 10 运行时**（不是 SDK）：<https://dotnet.microsoft.com/download>

## 怎么跑

```bash
tar -xzf securelink-1.0.1-macos-arm64.tar.gz -C slt

# 接收方
./slt/slt.sh serve --bind <你的局域网IP> --port 8790 --dest ./inbox

# 发送方
./slt/slt.sh send <对端IP>:8790 myfile.txt
./slt/slt.sh sendbundle <对端IP>:8790 ./MySkill
```

Windows 用 `slt\slt.cmd`，参数一样。

**请用启动脚本，别直接跑 `slt` / `slt.exe`。** 直接跑的话，程序只去系统默认位置找 .NET；若 .NET 装在别处（例如 `~/.dotnet`），会误报「You must install .NET」——其实已经装了。脚本会先找 `dotnet`，再交给它跑 dll。

查版本：`./slt/slt.sh --version` → `slt 1.0.1`

## 与 1.0.0 相比

首个公开版本，没有更早的版本。

## 已知限制（如实列）

- **没有加密**：明文传输，只在局域网或可信通道里用。
- **没有断点续传**：断了要整份重发。
- **没有压缩**：2MB 一块，原样传。
- **文件权限不随字节传递**：发送方能执行的脚本，到接收方不可执行。用 `sh 脚本.sh` 调，或先 `chmod +x`。这是刻意的——带上权限位就要处理「对端文件系统没有这个位」（Windows），会变成一堆平台分支。

## 直接下载

- macOS（Apple Silicon）：https://github.com/18040659483r0-pixel/SecureLink/releases/download/v1.0.1/securelink-1.0.1-macos-arm64.tar.gz
- Windows x64：https://github.com/18040659483r0-pixel/SecureLink/releases/download/v1.0.1/securelink-1.0.1-winx64.tar.gz
- macOS 校验值：https://github.com/18040659483r0-pixel/SecureLink/releases/download/v1.0.1/securelink-1.0.1-macos-arm64.tar.gz.sha256
- Windows 校验值：https://github.com/18040659483r0-pixel/SecureLink/releases/download/v1.0.1/securelink-1.0.1-winx64.tar.gz.sha256

发布页：https://github.com/18040659483r0-pixel/SecureLink/releases/tag/v1.0.1

## 许可

MIT —— 见 [LICENSE](../LICENSE)。