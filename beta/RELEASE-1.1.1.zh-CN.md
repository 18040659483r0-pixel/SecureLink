# SecureLink v1.1.1（beta）

[English](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.1.1/beta/RELEASE-1.1.1.md) | [中文](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.1.1/beta/RELEASE-1.1.1.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.1.1/beta/RELEASE-1.1.1.ja.md)

发布：2026-12-06 · 上一版：[v1.0.2](https://github.com/18040659483r0-pixel/SecureLink/blob/v1.1.1/beta/RELEASE-1.0.2.md)

这一版加了对端登记表与无副作用探询，并把桌面窗口变成起服务的前提。

## 这一版改了什么

- **对端登记表。** slt peers 列出本机跟哪些对端交换过文件：首次与最近通信、最近类型与名字、字节、结果、收发次数。落在 ~/.securelink/peers.xml。
- **无副作用探询。** slt peers --probe 逐个问对端平台与版本：不传任何文件、不改状态、不写事件；问到的平台与版本记进登记表，以后传东西之前就能看出「对面还是旧版」。
- **入站记录自动跳过。** 别人连我时，记下的是对方的临时端口，回连必失败。登记表现在标明方向（出站 / 入站），探询会跳过入站记录并说明原因，不再误报故障。
- **状态分两栏。** slt status 把本机监听（地址、接收目录、最近一笔）与已知对端分开显示。
- **窗口闸门。** 窗口没在跑时 slt serve 拒绝起服务（退出码 3）；确要无窗口运行时加 --no-ui，跳过会被记进事件日志。
- **失败也留痕。** 传输失败时，状态文件与对端登记表都记下原因，「上次为什么失败」不用重跑就能查到。

## 资产

| 文件 | SHA-256 |
|---|---|
| securelink-1.1.1-macos-arm64.tar.gz | 871ad8c8d0612d008a7ce4538014c10e52b05c5a0f29ef8edb2fd84110586ab7 |
| securelink-1.1.1-winx64.tar.gz | 412ef8626d45a8d803f2aa6c1c4eb9bca4e2d4ae901766a9e87860b00ad01754 |

两个包都是框架依赖（需先装 .NET 10 运行时）。解包到目录，先 slt ui 打开状态窗口，再 slt serve 开始接收。
