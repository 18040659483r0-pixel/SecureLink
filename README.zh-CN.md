# SecureLink

**在两台机器之间传文件与技能包——校验不过就不收。**

[English](README.md) · [日本語](README.ja.md)

> **状态：v1.0.1（beta）** —— 接口与错误码仍可能变。

## 它是什么

一个小而专的库与命令行：把文件，或一整个技能目录，从 A 机经明文 TCP 通道送到 B 机，两端都做 SHA-256 校验。

它**不是**通用同步工具，也**还没有**加密。但它做的事很仔细：

- **不会留下半份文件**：接收方先写 `.part`，校验一致才改名。
- **技能包要么整包成功、要么整包不认**：先发清单，少一个文件就整包拒收。
- **路径穿越一律拒绝**：清单里的 `../` 与绝对路径直接拒。

## 为什么不直接拷文件？

因为「文件在那儿」和「文件是对的」是两回事。传了一半的技能装到远方机器上，表现是**「某功能偶尔失灵」**，而不是一条报错——这比一次被拒的传输难查得多。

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
| `src/` | 通道抽象、明文实现、文件传输、技能包传输 |
| `Cli/` | `slt` 命令行 |
| `SelfTest/` | 19 项自测（传输 / 校验不符 / 路径穿越 / 整包缺件 / 权限） |
| `dist/osx-arm64/`、`dist/win-x64/` | 预编译产物与启动脚本 |
| `SKILL.md` | 给 AI agent 看的使用说明 |
| `DESIGN.md` | 为什么这样造 |

## 三条安全约定（内建，不可关）

1. 接收方写 `.part`，校验一致才改名。
2. 校验不符 ⇒ 删掉半份并回执失败。
3. 大小不符也算失败——「发了一半就报成功」会被拒。

## 已知限制（如实列）

- **没有加密**：明文传输，只在局域网或可信通道内使用。
- **没有断点续传**：断了要整份重来。
- **没有压缩**：2MB 一块，原样传。
- **文件权限不随字节传递**：发送方能执行的脚本，接收方不可执行。用 `sh 脚本.sh` 调，或先 `chmod +x`。这是刻意的——带上权限位就要处理没这个位的文件系统（Windows），会变成一堆平台分支。

## 自己验一遍

```bash
dotnet build src/SecureLink.csproj -c Debug
dotnet build Cli/Cli.csproj -c Debug
dotnet run --project SelfTest/SelfTest.csproj -c Debug   # 应为 PASS 19 · FAIL 0
```

## 下载

预编译产物挂在每个 release 上：见
<https://github.com/18040659483r0-pixel/SecureLink/releases/latest> 的 **Assets**。

## 许可

MIT —— 见 [LICENSE](LICENSE)。