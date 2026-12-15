# SecureLink v1.5.0（beta）

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.0/beta/RELEASE-1.5.0.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.0/beta/RELEASE-1.5.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.0/beta/RELEASE-1.5.0.ja.md)

发布：2026-12-16 · 上一版：[v1.4.0](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.4.0/beta/RELEASE-1.4.0.zh-CN.md)

1.5.0 版，与 RemoteToolFace 1.5.0 同批发布，收进 1.4.0 之后的改动。

## 这一版改了什么

- **握手带发起方名字。** `slt send` / `slt sendbundle` 支持 `--as 名字`，接收端记下是谁传来的。
- **一个窗口、一个进程。** 窗口程序（`sltui`）在后台自带服务，关窗即停；端口取 `SLT_PORT`（默认 8790），绑定地址取 `SLT_BIND`。端口被占会直说原因。
- **端点按 WB 实例命名。** 运行时连接口按 WB-AGENT 实例名命名，同机多个实例不再相撞。
- **自测 24 项。**

## 资产

| 文件 | SHA-256 |
|---|---|
| securelink-1.5.0-macos-arm64.tar.gz | 12786c9ca260c9e91204e0ff7b48b865b9d4981493da249e07d9e1929bb8cf76 |
| securelink-1.5.0-winx64.tar.gz | cc66508ea2ff010cf8e9ae2cd3e9035ca51ca96d8a52062f7ca8697ea7ffdfd4 |

两个包都是框架依赖（需先装 .NET 10 运行时）。解包到目录，先 `slt ui` 打开窗口，再 `slt serve` 接收。
