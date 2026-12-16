# SecureLink v1.5.1（beta）

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.1/beta/RELEASE-1.5.1.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.1/beta/RELEASE-1.5.1.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.1/beta/RELEASE-1.5.1.ja.md)

发布：2026-12-16 · 上一版：[v1.5.0](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.5.0/beta/RELEASE-1.5.0.zh-CN.md)

与 RemoteToolFace 1.5.1 同批发布。SecureLink 这一侧协议不变：它仍是自己的 8790 服务与 `~/.securelink/` 状态。

## 这一版改了什么

- **文档跟上新版 WhiteBox（v1.3.3.00+）的端点口径。** 同机多实例一节不再说「每个实例一个自己的 HOME」；端点归 RemoteToolFace，只在受控模式开着时按实例名建在 `<实例配置目录>/state/remote-tool/face-<实例名>.sock`。
- **两套环境四角色隔离实测复跑**：A、B 在同一套控制端环境，C、D 在同一套受控端环境。A→C、B→D 文件逐字节一致（SHA-256 相同）；错配对码被拒 `BAD_CODE`；错实例名被拒 `AGENT_MISMATCH`。
- **自测 24 项**（未变）。

## 资产

| 文件 | SHA-256 |
|---|---|
| securelink-1.5.1-macos-arm64.tar.gz | 380fde5e3d8fa329a093e09f962b6d85d693fb8c31623f8b13cf36773a66ff02 |
| securelink-1.5.1-winx64.tar.gz | 274fda577130db2bbf2ffcc4c70426b4c27e8b0bd143118a5ebe1afe420da51f |

两个包都是框架依赖（需先装 .NET 10 运行时）。解包到目录，先 `slt ui` 打开窗口，再 `slt serve` 接收。
