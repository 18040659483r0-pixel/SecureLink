# SecureLink v1.0.2（beta）

[English](RELEASE-1.0.2.md) · [日本語](RELEASE-1.0.2.ja.md)

发布：2026-12-04 · 上一版：[v1.0.1](RELEASE-1.0.1.md)

SecureLink v1.0.2 新增了一个桌面窗口和一份事件日志。传输协议本身没有变化。

## 新增内容

### 独立窗口

现在除命令行 `slt` 外，还提供一个桌面窗口 `sltui`：

    slt ui

它把当前状况集中显示在一处：监听地址与端口、接收目录、最近一次的对端、
最近一个文件或技能包的名字与大小、落在哪个路径，以及一份实时更新的动作列表。

### 每个动作都留下痕迹

每次发送、接收、失败，都会往 `~/.securelink/events.xml` 追加一条记录。
当您关闭一条可信连接时，本地 agent 读取这份日志就能知道期间有哪些文件到达、
落到了哪里，进而决定怎么处置临时文件。

    slt events             # 最近 20 条
    slt events --count 50  # 最近 50 条

### 状态不因重置而丢失

`slt status` 现在会报出工作状况——上次跟谁通信、传了什么、成没成——记录在
`~/.securelink/status.xml`。它不会因为 `wb reset`、换一个 session 或重开终端而丢失。
连接只在两种情况下结束：**对方取消**，或**主人明确要求**。失败也会留痕，并写明原因。

## 请注意：安装包明显变大了

| | v1.0.1 | v1.0.2 |
|---|---|---|
| macOS 包 | 几十 KB | 约 11 MB |
| Windows 包 | 几十 KB | 约 9.3 MB |

窗口使用 Avalonia 这一跨平台界面框架，会附带它自己的运行库。
**只用命令行的话依然轻量、无额外依赖**——窗口程序不启动就不会占用这些。

## 下载资产

| 文件 | SHA-256 |
|---|---|
| `securelink-1.0.2-macos-arm64.tar.gz` | `994993cc553d9f5deb9059f818cd31e9d1c55a33db8d674975a672dc2e7a18db` |
| `securelink-1.0.2-winx64.tar.gz` | `6969e32d92677b7f460b78a40055340790d191de3afcc6c8335f13e6578059fd` |

每个压缩包都配有一个同名 `.sha256` 文件，格式为 `<hash>  <file>`。

## 怎么跑

需要 **.NET 10 运行时**（不是 SDK）：<https://dotnet.microsoft.com/download>

    tar -xzf securelink-1.0.2-macos-arm64.tar.gz -C ./securelink
    cd securelink
    ./slt.sh status     # 命令行
    ./sltui             # 桌面窗口

Windows 上解压 `winx64` 包，使用 `.cmd` 启动脚本与 `.exe` 程序。

## 已知限制

- 窗口每秒轮询一次状态文件，不做推送。
- 事件日志保留最近 500 条。
- 传输与连接状态存放在用户主目录，不在仓库里。

## 升级说明

直接替换即可。旧的状态文件照常读取，新增字段为空。
