# SecureLink

**在两台机器之间传文件与技能包 —— 带一个真的会拒收坏数据的完整性校验，以及签名、加密的会话。**

[English](README.md) · [日本語](README.ja.md)

> **状态：v1.7.0（beta）** —— 接口与错误码仍可能变。

## 它是什么

一个小而专注的库和命令行工具，把一份文件——或整个技能目录——从 A 机器搬到 B 机器，两端都做 SHA-256 校验。

每次连接都已签名并加密（v1.6.0 / v1.7.0）：

- **签名握手 + 认过即放行**：`hello` / `welcome` 帧带长期 RSA 钥匙的指纹（`keyid`）、签名、时间戳与一次性随机串。已经记住的钥匙（`trusted-keys.xml`，与状态文件同目录）不再核对实例名与配对码；新钥匙须先过一次「实例名 + 配对码」，通过后记住。长期钥匙在 `signing.key`（权限 600；`SLT_SIGNING_KEY` 可改路径）。
- **会话加密**：握手带一把临时 ECDH P-256 钥匙，由长期钥匙签名；协商出的会话密钥把每一帧用 AES-256-GCM 加密，并带自增序号（重放被拒）。
- **兼容性**：服务端仍接受老版明文客户端；客户端一律尝试加密，对端不支持时报 `E2E_PROTOCOL`。

它**不是**通用同步工具。能做的几件事，都做得很小心：

- **绝不落半份文件**：接收端先写 `.part`，校验对得上才改名。
- **技能包是全有或全无**：先发清单，缺一个文件整包拒收。
- **路径穿越必拒**：清单里的 `../` 与绝对路径一律拒绝。

## 为什么不直接拷文件？

因为「文件在」和「文件对」是两回事。半截传过去的技能装到远端，表现成*「某个功能偶尔不好使」*——而不是一条报错。那种问题比一个被拒的传输难查得多。

## 快速开始

需要 **.NET 10 运行时**（不是 SDK）：<https://dotnet.microsoft.com/download>

**接收那台：**

```bash
./dist/osx-arm64/slt.sh serve --bind <你的局域网IP> --port 8790 --dest /tmp/inbox
```

**发送那台：**

```bash
./dist/osx-arm64/slt.sh send <对端IP>:8790 myfile.txt
./dist/osx-arm64/slt.sh sendbundle <对端IP>:8790 ./MySkill
```

Windows 用 `dist\win-x64\slt.cmd`，参数一样。

> **请用启动脚本**（`slt.sh` / `slt.cmd`），别直接跑 `slt`。直接跑只认系统默认的 .NET 位置；若 .NET 装在别处（如 `~/.dotnet`），会误报「You must install .NET」。脚本先找 `dotnet`，再交给它跑 dll。

## 目录里有什么

| 路径 | 内容 |
|---|---|
| `src/` | 通道抽象、加密与明文两种链路、签名钥匙、文件传输、技能包传输 |
| `CryptoAuth.RsaSha256/` | 共享的 RSA-SHA256 签名 / 验签组件（源码） |
| `Cli/` | `slt` 命令行 |
| `SelfTest/` | 35 项自测（传输 / 校验不符 / 路径穿越 / 整包缺件 / 权限 / 签名握手 / 加密会话） |
| `dist/osx-arm64/`、`dist/win-x64/` | 预编译产物与启动脚本 |
| `SKILL.md` | 给 AI agent 看的使用说明 |
| `DESIGN.md` | 为什么这样造 |

## 三条安全规则（内建，不可关）

1. 接收端先写 `.part`，校验对得上才改名。
2. 校验不符 ⇒ 删掉半份文件，回失败。
3. 字节数不符也算失败 —— 不接受「传了一半却报成功」。

## 已知限制（如实列）

- **为兼容仍接受老版明文客户端**：全部对端都升到 v1.7.0，才有整条链路的加密。
- **从 v1.5.1 或更早升级需要重新配一次**（旧配对记录里没有钥匙）。
- **没有断点续传**：断了就重传整份。
- **不做压缩**：2 MB 一块，原样发。
- **文件权限不随字节传递**：发送端可执行的脚本，到了接收端不可执行。用 `sh script.sh` 调，或先 `chmod +x`。这是故意的：带着权限位就得处理没有权限位的文件系统（Windows），会变成一堆平台分支。

## 自己验一遍

```bash
dotnet build src/SecureLink.csproj -c Debug
dotnet build Cli/Cli.csproj -c Debug
dotnet run --project SelfTest/SelfTest.csproj -c Debug   # 应为 PASS 35 · FAIL 0
```

## 下载

预编译产物挂在每个 release 上：见
<https://github.com/18040659483r0-pixel/SecureLink/releases/latest> 的 **Assets**。

## 许可

MIT —— 见 [LICENSE](LICENSE)。
