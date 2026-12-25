# SimpleCSharpActor · 3D 动作 MMO（.NET 8 分布式 Actor + Unity HybridCLR）

基于 **.NET 8 LTS (C# 12) + `Channel<Envelope>` + 常驻异步 `Task` 组合式 Actor 模型 + gRPC** 与 **Unity 2022.3.62f3c1 + HybridCLR v9.2.1** 实现的分布式实时 3D 动作 MMORPG 全栈项目，完整保留 RSA-1024 / AES-128 加密 WebSocket 线协议、Luban 4.11 配置热重载、分布式逻辑时钟与运维控制台。

## 核心架构亮点

- **C# 等价“1 Actor = 1 虚拟线程”无栈协程并发内核**：
  - 每个活跃 Actor 独占 1 个常驻 `async Task` 消费循环 + `System.Threading.Channels.Channel<Envelope>`（`SingleReader = true`）邮箱，协作式调度于 .NET ThreadPool，单 Actor 状态严格串行零锁；
  - `AsyncLocal<T>` 透传全链路 `CallOrigin`，并在运行期自动拦截同 Actor 自调用死锁（`SelfCallDeadlock`）；
  - 完整对齐 `ProtoSpawn` / `ProtoRequest` / `ProtoRequestSpawn`、`CallProtoAsync` / `PostProto` / `BroadcastProto` / `FinalizeProtoAsync` 原语与停服邮箱排空。
- **自研声明式 `[Inject]` 容器、严格分层与三阶段直达路由**：
  - 支持 Service 间循环依赖、启动期一次性反射注入与零缺失/零重复强校验；
  - 严格遵循 `Handler -> Service -> Manager / ProtoManager` 分层，启动期遍历 `enum MsgId` 强校验全部 **80** 个客户端奇数请求号零重复、零遗漏；
  - `Game` 节点采用同进程四类 Actor 直达路由：`SessionActor` 处理心跳/登录/切服，`AccountActor` 负责原子占位、顶号互踢与多角色管理，进入游戏后由 `SessionActor` 直接投递 `PlayerActor` 执行高频业务，场景与战斗同进程投递 `MapActor`。
- **4 类同构节点集群与单 MongoDB 极简直连切服**：
  - 全集群收敛为 `portal` (`:20000` / `:21000`)、`game1-2` (`--serverType=normal`，`:20100-20101` / `:21200-21201`)、`cross1` (`--serverType=cross`，`:20200` / `:21400`)、`center` (`:21300`)、`insight` (`:20900` / `:21500`)，共享统一入口 `Server.dll --kind=<kind> --id=<id> [--serverType=normal|cross]`，依托 `rnacos` 实现服务发现与水平扩展；
  - 全局单 MongoDB 数据库按 `SectorId` 逻辑隔离多区服；本服 ↔ 跨服切换采用「落库改标 → 签发 `transferToken` → 原服下线 → 客户端直连目标服 WS 重新 Load」，零大 JSON 快照传输；
  - 公会（`GuildActor`）、拍卖行（`AuctionActor`）、跨服组队（`TeamActor`）、副本/竞技场匹配（`MatchActor`）、全服在线索引与社交聊天路由、跨服分线与世界 Boss 调度统一收口至 `Center`，本服与跨服业务路径零分叉。
- **3D 动作场景、四层战斗引擎与 MMO 完整业务闭环**：
  - 50ms（20Hz）单线程 `MapActor` 驱动：纯 C# 托管 3D 碰撞与高度网格、九宫格 AOI、大世界动态分线、移动校验纠偏与统一副本状态机（单人/剧情副本、跨服组队副本、无尽爬塔、1v1/3v3 竞技场、世界 Boss）；
  - 四层解耦战斗引擎（5 层 `Numeric` + 编译式 `Effect` + 全生命周期 `Buff` + `SkillPipeline`），支持 4 职业（战士/法师/刺客/弓手）、主动连招、翻滚闪避无敌帧与怪物 AI；
  - 覆盖完整养成与社交经济体系：技能天赋、背包与装备（强化/精炼/宝石/分解）、宠物/坐骑/翅膀/神器/时装/称号/成就、任务体系、公会、拍卖行、跨服组队、好友黑名单、多频道聊天、多页签商城、邮件与签到/七日/活跃度/战令活动、多维 Redis ZSet 排行榜、红点同步、分类 GM 与 Luban 热重载。
- **Unity HybridCLR 3D 客户端**：
  - `client_unity_hybirdclr/` 基于 **Unity 2022.3.62f3c1 + HybridCLR v9.2.1**，采用 `AOT` / `HotUpdate` 双程序集分层；
  - 内置 RSA/AES 加密 WebSocket、`protobuf-net`、Luban 配置加载、`HostFSM`/`ObjectFSM` 实体状态机、3D 场景表现、自动战斗 `AutoFight`、红点系统与无缝跨服重连。

## 目录结构

```text
├── server/                     # .NET 8 分布式服务端（Common / Portal / Game / Center / Insight / Server / Robot）
│   ├── biz/                    # 3D 动作 MMO 架构设计共识文档
│   └── insight_web/            # Vue 3 + Vite 分布式运维控制台
├── client_unity_hybirdclr/     # Unity 2022.3.62f3c1 + HybridCLR v9.2.1 3D 动作 MMO 客户端
├── protobuf/                   # 客户端与内部 gRPC Protobuf3 协议定义与导出脚本（导出协议.bat）
├── excel/                      # Luban 4.11 MMO 策划配置表（16 张业务 CSV）与导出脚本（导出配置.bat）
└── deploy/                     # 9 容器 Docker Compose 编排、环境变量 .env 与一键有序起停脚本
```

## 快速开始（全 Docker 一键构建与启动）

前置依赖：**Docker Desktop**（无需本机安装 .NET SDK），**Unity 2022.3.62f3c1**（运行 3D 客户端时需要），**Node.js 20+**（运行运维控制台时需要）。

### 1. 一键编译并拉起 9 容器集群

按需检查或调整 `deploy\.env` 中的镜像与端口配置后执行：

```bat
cd deploy
start.bat
```

脚本将通过 Docker .NET 8 SDK 容器编译发布 `Server` 与 `Robot`，并按 `mongodb/redis/rnacos -> center -> game1/game2/cross1 -> portal/insight` 依赖顺序启动并校验就绪。启动完成后可访问：

- Portal 区服列表：`http://127.0.0.1:20000/servers`
- Portal 健康检查：`http://127.0.0.1:20000/health`
- Insight 节点巡检：`http://127.0.0.1:20900/api/nodes`
- Insight 逻辑时钟：`http://127.0.0.1:20900/api/game-time`
- rnacos 控制台：`http://127.0.0.1:30848`

优雅停服（按 `portal/insight -> game1/game2/cross1 -> center -> infra` 逆序 `SIGTERM` 刷盘退出）：

```bat
deploy\stop.bat
```

### 2. 运行独立加密 WS 8 场景全链路验收机器人 CLI

覆盖多区服选角/互踢、3D 进图与九宫格 AOI、四层战斗引擎、双服玩家直连 `cross1` 跨服会合与回服、副本/爬塔/世界 Boss/竞技场匹配、分类 GM 与全套养成、公会/拍卖行/跨服组队/社交/商城/排行、Insight 6 节点巡检与逻辑时钟调时重置：

```bat
docker run --rm --network deploy_default ^
  -v "%cd%\deploy\data\gameserver\robot:/robot" ^
  mcr.microsoft.com/dotnet/aspnet:8.0 ^
  dotnet /robot/Robot.dll --portal http://portal:20000 --insight http://insight:20900 ^
  --game1-ws ws://game1:20100/ws --game2-ws ws://game2:20101/ws --cross1-ws ws://cross1:20200/ws
```

### 3. 启动 Unity HybridCLR 3D 客户端与运维控制台

- **Unity 3D 客户端**：使用 Unity `2022.3.62f3c1` 打开 `client_unity_hybirdclr/` 工程，加载启动场景 `Assets/Scenes/Boot.unity` 后直接运行（默认连接本地 `Portal :20000`）。
- **分布式运维控制台**（默认 `:5174`，代理至 `Insight :20900`）：

```bash
cd server/insight_web && npm install && npm run dev
```

### 4. 协议与策划配置导出

修改 `.proto` 或策划表后，可直接运行对应导出脚本同步生成服务端与 Unity 客户端代码/配置：

```bat
protobuf\导出协议.bat
excel\导出配置.bat
```

## 架构文档

- [01_SimpleCSharpActor_MMO架构设计共识.md](server/biz/01_SimpleCSharpActor_MMO架构设计共识.md)
