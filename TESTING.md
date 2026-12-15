# SecureLink — 如何测试

> 两层：单元自测（内存里跑）与隔离实测（真实 TCP + 多实例）。

## 一、单元自测（不联网、不碰正式状态）

```bash
cd software-company/e_skill/SecureLink
dotnet run --project SelfTest/SelfTest.csproj -c Release
```

判据：末尾 --- PASS 24 · FAIL 0 ---

覆盖：单文件传输、校验不符拒收（清掉半份）、路径穿越拒收、技能包整体传输与少件拒收、权限不传递、实例身份握手（welcome / DENIED）。

## 二、隔离实测：一个控制端同时给多台传文件

隔离三件套：

| 隔离项 | 环境变量 | 作用 |
|---|---|---|
| 每台一个状态文件 | SLT_STATE_FILE=某目录/status.xml | 各自状态与登记表（同目录 peers.xml） |
| 每台一个端口 | --port 19631/19632/19633 | 各自监听 |
| 每台一个实例名与配对码 | --agent wb-x --code N | 分清「你找的是哪一台」 |

步骤：

1. 起三台接收端：
   SLT_STATE_FILE=... slt.sh serve --no-ui --bind 127.0.0.1 --port 1963x --dest 目录 --agent wb-x --code 码
2. 控制端分别发送：slt.sh send 127.0.0.1:1963x 文件 --agent wb-x --code 码
3. 防串门：拿错实例名发给另一台 → 应被拒且直说原因

判据：三台接收目录都收到文件（字节与 sha256 一致）；控制端 peers.xml 记下三个对端；错实例名被拒（AGENT_MISMATCH: 本实例叫 wb-c，你找的是 wb-b）；未设 --agent 时按旧行为（不校验）。

## 三、探询（slt peers --probe）

只问「在不在、什么平台」的无副作用问话：回话带实例名与版本，记进登记表。

判据：peers.xml 里能看到 agent="wb-a" 这类实例名。

## 四、常见问题

| 现象 | 原因 | 对策 |
|---|---|---|
| 被拒 AGENT_MISMATCH | 实例名不符 | 用 --agent 写对目标实例名 |
| 被拒 BAD_CODE | 配对码不符 | 核对服务端启动时打印的配对码 |
| 被拒 NEED_HELLO | 服务端设了 --agent，客户端没报身份 | 客户端加 --agent 与 --code |
| 连接后立刻断 | 服务端设了 --agent，旧客户端没握手 | 换新客户端，或服务端不设 --agent（旧行为） |