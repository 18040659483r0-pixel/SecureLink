# SecureLink v1.4.0（beta）

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.4.0/beta/RELEASE-1.4.0.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.4.0/beta/RELEASE-1.4.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.4.0/beta/RELEASE-1.4.0.ja.md)

发布：2026-12-16 · 上一版：[v1.1.1](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.1.1/beta/RELEASE-1.1.1.md)

这一版加入多实例身份（WB-AGENT 实例名 + 配对码），同一主机多个 WB 实例可精确连到指定那一个；被拒时直说原因；多对端记录；并补了 TESTING.md。

## 这一版改了什么

- **多实例身份。** `slt serve --agent 实例名 --code 六位码` 设定实例名与配对码（不给码自动生成）。客户端连过来必须先发 hello 报名字与码，对不上即拒（AGENT_MISMATCH / BAD_CODE），不报身份回 NEED_HELLO。`slt send` / `sendbundle` 加 `--agent` 与 `--code`；不填 `--agent` 按旧行为。`slt peers --probe` 把对端实例名记进登记表。
- **被拒直说原因。** 传输被拒时发送端直接报出对端的真实原因（如「实例名不符」），不再只说「对端回的不是 ack」。
- **一对多。** 对端登记表保留多个对端；`slt status` 与窗口列出全部已知对端（地址、实例名、最近成没成）。
- **TESTING.md。** 如何测试：单元自测 + 隔离的多实例实测（一个发送端、多台不同实例名与配对码的接收端）。

## 资产

| 文件 | SHA-256 |
|---|---|
| securelink-1.4.0-macos-arm64.tar.gz | 37084074e8dbee09396aa93dac708d504be539d3fb5fec9dce7a1f712fc1261f |
| securelink-1.4.0-winx64.tar.gz | d197828c4157376bce3dac6d08d43e73c2cd977c1fe649c802a89a880d8cf8a1 |

两个包都是框架依赖（需先装 .NET 10 运行时）。解包到目录，先 slt ui 打开状态窗口，再 slt serve 开始接收。
