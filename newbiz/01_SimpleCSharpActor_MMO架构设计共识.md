# 01. SimpleCSharpActor 分布式 Actor 3D 动作 MMO 架构设计共识

> **文档状态**：待审核（编码前架构与业务共识）  
> **目标仓库**：`E:\03_my_github\SimpleCSharpActor_Wszj`  
> **目标平台**：服务端 `.NET 8 LTS`（C# 12，标准 JIT，Docker 全容器化构建运行） + 客户端 `Unity 2022.3.62f3c1` + `HybridCLR v9.2.1`  
> **参考来源融合**：
> - **服务端业务、3D 场景与动作 MMO 思路**：`E:\02_my_gitcode\TeraSrc`（3D 坐标与朝向、`GridManager` 九宫格 AOI、`SMovement` 移动与技能位移、多类型副本与世界 Boss、4 职业与动作战斗、完整 MMORPG 养成与社交体系）
> - **客户端交互与子系统思路**：`E:\02_my_gitcode\work_wushen_client`（`HostFSM` / `ObjectFSM` 实体状态机、自动战斗 `AutoFight`、红点系统、对象池、技能与 Buff 表现、多系统 UI 交互）
> - **Unity HybridCLR 客户端工程底座**：`E:\03_my_github\SimpleRustActor\client_unity_hybirdclr`（AOT/HotUpdate 分层、`protobuf-net`、Luban 配置加载、RSA-1024/AES-128-ECB 加密 WebSocket、`EventBus`、`UIManager`、MVC 模块规范）
> - **分布式 Actor 模型与四层战斗引擎思路**：`E:\03_my_github\SimpleJavaActor`（4 类同构节点架构、`SessionActor -> AccountActor -> PlayerActor -> MapActor` 同进程模型、四层解耦战斗引擎、50ms 单线程调度器、分类 GM 系统）

---

## 1. 改造目标与范围边界

### 1.1 明确移除（Cleanup Scope）

本次改造彻底剥离原仓库中所有五子棋相关代码、配置、协议与前端，确保仓库纯粹聚焦 3D 动作 MMO：

1. **移除 `server/Room/` 项目及 `NodeKind.Room`**：原五子棋独立对局服整体下线；
2. **移除所有五子棋业务模块与协议**：删除 `Game/Modules/Gomoku`、`Center/Modules/GomokuMatch`、`Center/Modules/GomokuRoomMgr`、`Common/Modules/Room`、`DbGomokuReplay`、`protobuf/client/gomoku.proto`、`protobuf/rpc/gomoku_room_rpc.proto`；
3. **移除 `client_vue/` 目录**：原 Vue 3 五子棋客户端整体移除，全面转向仓库根目录下的 Unity HybridCLR 客户端 `client_unity_hybirdclr/`；
4. **更新部署编排**：移除 `deploy/docker-compose.yml` 中的 `room1`、`room2`，替换为跨服节点 `cross1` 并为 `game1`/`game2` 补充 `--serverType=normal`。

### 1.2 明确包含（In Scope）

| 维度 | 核心设计共识 |
| --- | --- |
| **底层框架继承** | 完整保留 `SimpleCSharpActor` 现有 `.NET 8` 组合式 Protobuf Actor 框架（`Channel<Envelope>` + 常驻 `async Task` + `AsyncLocal` 自调用死锁检测）、声明式 `[Inject]` `DiContainer`、10 步统一启动与逆序优雅停机、`rnacos` + `MongoDB 5.0.14` + `Redis 7.0.15`、Luban 4.11.0 策划表热重载、分布式逻辑时钟 `GameClock` 与 `Serilog` 链路追踪 |
| **集群拓扑与跨服** | 4 类节点同构架构：`portal`、`game`（`--serverType=normal\|cross`）、`center`、`insight`；`Game` 内保留 `SessionActor`、`AccountActor`、`PlayerActor`、`MapActor` 四类同进程 Actor，并按三阶段直达分流：**角色登录后由 `SessionActor` 直接路由至 `PlayerActor` 执行业务 `Handler`（不经 `AccountActor` 中转）**，战斗零跨进程 RPC |
| **单库多区服 + 极简切服** | **多区服逻辑隔离，全局仅 1 个 MongoDB 数据库**（如 `mmo_wszj`，通过 `SectorId` 区分区服数据）；单账号每区多角色（创角/选角/删角/恢复/随机名）；切服采用**「修改标识并落库 → 签发轻量 `transferToken` → 原服下线 → 客户端直连目标服 WS → 目标服直接从同一 MongoDB 重新 `Load`」**，零大 JSON 快照传输、跨服直接读写库 |
| **全局系统统一收口** | **公会（`GuildActor`）、拍卖行（`AuctionActor`）、跨服组队（`TeamActor`）、副本/竞技场匹配（`MatchActor`）、好友与私聊路由、跨服地图分线与副本调度、全服在线索引（`CenterPlayerMgr`）全部归属 `Center` 节点**——无论玩家身处本服还是跨服，所有全局业务均为统一 `Game -> CenterRpc` 路径，零分叉、无跨 Game 代理 |
| **3D 地图与四层战斗** | 沿用 `TeraSrc` 3D 坐标 `(x, y, z)` + 朝向 `yaw` + `GridManager` 九宫格 AOI + `SMovement` 位移模型（纯 C# 托管阻挡/高度网格替换原闭源 C++ `LuaDLL`）；融合 `SimpleJavaActor` 四层战斗引擎（5 层 `Numeric` + 编译式 24 种 `Effect` + 全生命周期 `Buff` + 50ms `SceneScheduler` `SkillPipeline`）与 `TeraSrc` 动作特性（普攻连击、闪避无敌帧、仇恨表、击退/吸附、可配置 FSM/BT AI、自动战斗）；保留原版 **4 职业**（战士/法师/刺客/弓手） |
| **MMO 全家桶 5 大域** | 覆盖世界与多类副本/爬塔/竞技场/世界 Boss、角色全套养成（背包/装备/技能天赋/宠物/坐骑/翅膀神器/时装/称号成就）、多类型任务、社交公会与拍卖行/商城/战令/多维排行、红点/分类 GM/`Insight` 运维台/`Robot` 压测 CLI，并拆分为 **Phase 1 ~ Phase 4** 实施路线图 |
| **HybridCLR 客户端** | 在根目录新建 `client_unity_hybirdclr/`（Unity 2022.3.62f3c1 + HybridCLR v9.2.1 + `protobuf-net` + Luban + UGUI），保留既有 RSA/AES WebSocket 线协议与 AOT/HotUpdate 分层，吸收 `work_wushen_client` 3D 场景/对象池/`HostFSM`&`ObjectFSM`/摇杆相机/技能表现/`AutoFight`/红点/切服重连；先用 3D 白模跑通闭环并在 AOT 层抽象 `IAssetLoader` 预留美术包接入 |

### 1.3 明确排除（Out of Scope）

- 不引入闭源 C++ 本地碰撞 DLL（如 `TeraSrc` 原 `LuaDLL`），所有地图碰撞与寻路均为纯托管 C# 实现，确保跨平台与 Linux Docker `.NET 8` 原生运行；
- 不沿用 `work_wushen_client` 的旧 CSV 表、Lua 脚本运行时与老版自定义二进制协议，统一收口至 Luban 4.11.0 + Protobuf3 + HybridCLR C# 热更；
- 不在业务层使用 Redis 分布式锁或 Lua 脚本（仅保留 `GameTimeOffsetManager` 调时锁），全部业务并发一致性由单 Actor 邮箱串行与 MongoDB 原子原语保障；
- 暂不纳入原生支付 SDK / 渠道登录 SDK 回调接入（保留 `LoginType` 与充值模拟入口，便于联调与后续扩展）；
- 暂不纳入 25v25 超大型战场、答题/烟花/塔防小游戏等独立活动（架构上通过 `Dungeon` 状态机与 `EventService` 预留无缝扩展位）。

---

## 2. 总体集群拓扑与 4 类节点架构

### 2.1 节点职责、启动参数与端口规划

全集群收敛为 **4 类节点**（`Portal`、`Game`、`Center`、`Insight`），共享统一可执行入口 `Server.dll`，启动参数统一采用严格 `--key=value` 格式（废弃空格分隔写法）：

```text
--kind=<portal|game|center|insight>     (必填)
--id=<N>                                (可选，默认 1，正整数)
--serverType=<normal|cross>             (仅 --kind=game 支持，可选，默认 normal；其他节点传入 fail-fast 拒绝)
```

为了保证普通区服与跨服在 `NodeId` 空间及端口上完全错开且支持水平扩展，端口与命名规划如下：

| `NodeKind` | `GameServerType` | 启动命令示例 | 进程名 `ProcessName` | 节点 ID 段 | 对外端口（HTTP/WS） | 内部 gRPC 端口 | 核心职责 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `portal` | — | `--kind=portal --id=1` | `portal1` | `1` | HTTP `20000` | `21000` | 提供多区服列表（仅暴露 `normal` 区服）、区服负载状态、跨服就绪状态与健康检查（`GET /servers`、`GET /health`） |
| `game` | `normal` | `--kind=game --id=1..N --serverType=normal` | `game1`、`game2`... | `1 ~ 100`（`Id == SectorId`） | WS `20100 + (Id - 1)` | `21200 + (Id - 1)` | 承载对应区服玩家登录、选角/创角/删角、本服大世界主城/野外分线、本服单人副本/爬塔、玩家完整业务养成 |
| `game` | `cross` | `--kind=game --id=101+ --serverType=cross` | `cross1`、`cross2`... | `101+` | WS `20200 + (Id - 101)` | `21400 + (Id - 101)` | 仅受理 `TransferLoginReq` 直连切服接入；承载跨服公共大地图（含分线）、跨服组队副本、1v1/3v3 跨服竞技场、跨服世界 Boss |
| `center` | — | `--kind=center --id=1` | `center1` | `1` | — | `21300` | 全集群全局有状态中枢：公会（`GuildActor`）、拍卖行（`AuctionActor`）、跨服组队（`TeamActor`）、匹配（`MatchActor`）、全服在线索引与社交聊天路由、跨服地图/副本调度、世界 Boss 调度 |
| `insight` | — | `--kind=insight --id=1` | `insight1` | `1` | HTTP `20900` | `21500` | 分布式逻辑时钟推进与重置、全集群节点健康/内存巡检、全服 Luban 热重载、全服运维邮件与跑马灯推送 |

> **关键设计**：`Common` 项目保持绝对纯净，**严禁**将任何场景引擎、`MapActor`、战斗系统或业务领域代码上提至 `Common`。地图与战斗引擎 100% 归属 `Game` 项目，`Portal`/`Center`/`Insight` 零依赖、零幽灵注册。

### 2.2 本服（`normal`）与跨服（`cross`）节点行为差异矩阵

| 维度 | `game`（`--serverType=normal`） | `game`（`--serverType=cross`） |
| --- | --- | --- |
| **MongoDB 连接** | 直连共享单库 `mmo_wszj`（读写全局与本区数据） | **同样直连共享单库 `mmo_wszj`**（直接加载与持久化跨服在线玩家的 `DbRole`，零中转） |
| **WS 接入能力** | 受理常规 `AccountLoginReq` 选角登录，也受理回服 `TransferLoginReq` | **仅受理 `TransferLoginReq` 与 `HeartBeatReq`**，直接拒绝 `AccountLoginReq` 返回 `ErrCrossNotSupported` |
| **常驻地图拉起** | 启动 `IsCross == false && IsCopy == false` 的本服主城与野外大地图（含初始分线） | 启动 `IsCross == true && IsCopy == false` 的跨服公共野外大地图，动态托管跨服副本与竞技场 |
| **Actor 路由链路** | 同进程四类 Actor：登录/选角走 `SessionActor -> AccountActor`，**进游戏后 `SessionActor -> PlayerActor` 直达业务 Handler**，场景交互投递 `MapActor` | 同进程完全一致：`TransferLoginReq` 完成后直接绑定 `RoleId`，**`SessionActor -> PlayerActor` 直达业务 Handler**，场景交互投递 `MapActor` |
| **玩家存盘** | 5 分钟脏存盘 + 关键操作/离图/下线强制落库至共享 MongoDB | **完全一致**：5 分钟脏存盘 + 关键操作/离图/下线强制落库至共享 MongoDB |
| **全局业务访问** | 公会、拍卖行、组队、匹配、好友、私聊、跨服榜统一走 `Cluster.CallCenterAsync` / `PostCenter` | **完全一致**：统一走 `Cluster.CallCenterAsync` / `PostCenter`，**代码零分支** |
| **Portal 选服展示** | 展示为 `1服`、`2服`... | 不在选服列表展示，由 `Portal` 聚合为 `crossReady` 健康标识 |

### 2.3 跨节点通信与 Actor 拓扑图

```mermaid
flowchart LR
    Client["Unity HybridCLR 客户端<br/>(client_unity_hybirdclr)<br/>WS RSA/AES + varint32 + Protobuf"]
    Portal["Portal 节点<br/>(HTTP :20000)"]
    GameN["Game 节点 (normal: game1/game2)<br/>SessionActor -> AccountActor(登录选角) / PlayerActor(游戏内直达) -> MapActor"]
    GameX["Game 节点 (cross: cross1+)<br/>SessionActor -> AccountActor(切服鉴权) / PlayerActor(游戏内直达) -> MapActor"]
    Center["Center 节点 (唯一)<br/>CenterPlayerMgrActor / GuildActor / AuctionActor<br/>TeamActor / MatchActor / CrossMapRouteActor / WorldBossMgrActor"]
    Insight["Insight 节点<br/>(HTTP :20900) + insight_web"]
    Infra[("rnacos (:9848/:8848)<br/>单一 MongoDB (:37017 / mmo_wszj)<br/>Redis (:36379)")]

    Client -- "GET /servers" --> Portal
    Client -- "WS /ws (本服登录/回服)" --> GameN
    Client -- "WS /ws (跨服直连 TransferLogin)" --> GameX
    GameN -- "CenterRpc (公会/拍卖/组队/匹配/路由/社交)" --> Center
    GameX -- "CenterRpc (公会/拍卖/组队/匹配/路由/社交)" --> Center
    Center -- "GameRpc (推送/通知/跨服副本创建/分线调度)" --> GameN
    Center -- "GameRpc (推送/通知/跨服副本创建/分线调度)" --> GameX
    GameN -- "GameRpc (互踢/PrepareTransferIn)" --> GameX
    GameX -- "GameRpc (互踢/PrepareTransferIn)" --> GameN
    Insight -- "DaemonRpc (调时/巡检/热重载/全服邮件)" --> GameN
    Insight -- "DaemonRpc" --> GameX
    Insight -- "DaemonRpc" --> Center
    GameN --- Infra
    GameX --- Infra
    Center --- Infra
```

---

## 3. Actor 体系全景与「单 MongoDB 极简直连切服」机制

### 3.1 全集群 Actor 职责与隔离边界

每个 Actor 严格遵循三文件规范（`XxxActor.cs` / `XxxActorId.cs` / `XxxActorState.cs`），运行在独立 `Channel<Envelope>`（`SingleReader = true`）+ 常驻 `async Task` 循环内，严禁跨层调用与自调用死锁。

#### 3.1.1 `Game` 节点 Actor 体系与直达分流（对齐 `SimpleKtActor` `SessionRouteManager`）

直接沿用 `SimpleKtActor` 成熟的 `SessionRouteManager` 直达路由策略，避免已登录玩家的高频业务消息多绕 `AccountActor`：

```text
WebSocket 连接
   │
   ▼
SessionActor (SessionActorId = sessionId；持有 AccountId 与已登录的 RoleId)
   │
   ├── 1) [Session 阶段] ──► SessionActor 本地直执 ISessionRequestHandler<TReq>
   │                          (心跳 HeartBeat / 账号登录 AccountLogin / 切服登录 TransferLogin)
   │
   ├── 2) [Account 阶段] ──► PostProto -> AccountActor (AccountActorId = accountId)
   │                          (角色列表/创角/删角/恢复/随机名/选角进游戏；收到 PlayerLoginReq 先清空 RoleId)
   │                          职责：DbAccount 原子占位与跨节点顶号互踢、账号级多角色生命周期与下线释放占位
   │
   └── 3) [Player 阶段]  ──► RoleId 已绑定时：PostProto 直投 PlayerActor (PlayerActorId = roleId)
                              直执 IPlayerRequestHandler<TReq>（绝不绕道 AccountActor！）
                              （仅在选角登录回包尚未刷新 SessionActorState.RoleId 的极短并发窗口内，
                                兜底经 AccountActor 排队保序，防丢包与乱序；首次带 RoleId 的 SessionPushAsk
                                下行时自动回写 SessionActorState.RoleId 点亮直达通道）
                              职责：独占 DbRole 内存态与脏存盘、全部角色养成/任务/商城/邮件/红点/GM
                                 │
                                 ▼ (仅涉及场景移动/AOI/战斗/副本/拾取时同进程投递)
                              MapActor (MapActorId = mapInstanceId)
                                 职责：独占 3D 地图实例、50ms (20Hz) 单线程循环驱动移动/AOI/四层战斗/
                                      Buff/区域陷阱/召唤物/怪物 AI 与掉落，同进程回投结算回调给 PlayerActor
```

> **设计要点（对齐 `SimpleKtActor`）**：
> - `SessionActor` 通过 `PostProto` 异步直投 `PlayerActor`（而非 `CallProtoAsync` 阻塞等待），保持网络收包吞吐无背压阻塞；
> - `AccountActor` 只处理账号登录占位、顶号互踢、多角色创删选与下线释放，角色进入游戏后完全退出高频业务热路径；
> - 当玩家退回选角界面或重新选角（`PlayerLoginReq`）时清空 `SessionActorState.RoleId`，保证角色切换期间消息路由严格有序。

#### 3.1.2 `Center` 节点全局 Actor 全景

将所有重度跨服或全局共享状态收口到 `Center` 的独立领域 Actor，实现**无论玩家在 `game1`、`game2` 还是 `cross1`，操作路径 100% 一致**：

| Actor 类型 | `ActorId` 粒度 | 核心职责与并发隔离语义 | 区服隔离策略 |
| --- | --- | --- | --- |
| `CenterPlayerMgrActor` | 单例（`Instance`） | 维护全服在线玩家索引表 `roleId -> CenterOnlinePlayer(accountId, roleId, sectorId, currentNodeId, mapId, lineId, guildId, teamId, brief)`；负责跨服/本服在线状态查询、私聊/好友状态路由、统一 `PushToPlayer` 按 `currentNodeId` 转发 | 记录 `SectorId` 与 `CurrentNodeId` 双字段 |
| `GuildMgrActor` | 单例（`Instance`） | 维护各区服公会列表、公会名唯一性校验、创建/解散公会路由、`roleId -> guildId` 快速映射 | 按 `SectorId` 逻辑隔离（1服玩家只检索/加入1服公会） |
| `GuildActor` | `guildId`（一公会一 Actor） | 独占单个 `DbGuild` 文档读写：入帮审批、职位权限（会长/副会长/长老/成员）、公告修改、每日捐献、公会资金/等级/科技树、公会仓库/日志、公会任务进度、发起公会 Boss 副本 | `DbGuild.SectorId` 标记归属区服，每公会独立串行，万级公会零锁竞争 |
| `AuctionActor` | `sectorId`（一区服一 Actor） | 独占本区拍卖行内存索引与 `DbAuctionItem` 读写：上架寄售、按品类/品质/关键字/价格分页检索、竞拍加价与旧出价邮件退回、一口价直购、扣税成交与邮件发物发款、到期下架退回 | 按 `SectorId` 分片隔离经济体，单区严格串行防超卖与双花 |
| `TeamActor` | `teamId`（一队伍一 Actor） | 跨服组队全生命周期：成员进出、队长转让、踢人、入队邀请/申请、目标副本设定、队员就绪确认、自动广播 `TeamUpdatePush` 至各成员当前 `currentNodeId` | 天然支持跨服组队（可配置本服队或跨服队） |
| `TeamMgrActor` | 单例（`Instance`） | 队伍大厅索引、按副本目标筛选可加入队伍、快速匹配入队、`roleId -> teamId` 绑定维护 | 支持按目标跨服可见 |
| `MatchActor` | 单例（`Instance`） | 跨服组队副本匹配、1v1 竞技场 Elo/段位匹配、3v3 竞技场小队/散人匹配、超时放宽分段、向 `CrossMapRouteActor` 申请动态副本并触发全员切服 | 全服跨区匹配 |
| `CrossMapRouteActor` | 单例（`Instance`） | 管理全部 `cross` 节点的公共大地图分线负载（`mapId -> lineId -> count`）与动态副本/竞技场分配，轮询负载均衡选 `crossNodeId` 创建实例并签发分线预占令牌 | 跨服统一调度 |
| `WorldBossMgrActor` | 单例（`Instance`） | 全服/本服世界 Boss 与精英 Boss 刷新排期、存活血量摘要广播、跨服 Boss 入口分发与击杀全服跑马灯 | 支持按 `SectorId` 本服 Boss 与全区跨服 Boss 双模式 |

### 3.2 单 MongoDB 多区服设计原则

1. **物理单库、逻辑多区**：全集群仅部署 1 个 MongoDB 数据库实例（`mmo_wszj`），**不做物理分库**。
2. **多区服隔离键 `SectorId`**：
   - 账号级集合 `Account` 全局唯一（`_id = accountId`），确保单账号全平台同一时刻最多在一处在线；
   - 角色文档 `Role`（`_id = roleId`）携带 `SectorId`（`1, 2, ...`），建立 `(AccountId, SectorId, Deleted)` 复合索引，支持单账号在 `1服`、`2服` 各自拥有独立的多角色槽位；
   - 公会 `Guild`、拍卖行 `AuctionItem`、本服邮件/排行元数据均携带 `SectorId`，保证各区服榜单、公会生态与拍卖行物价互不干扰。
3. **无快照跨服直连**：因为所有 `normal` 与 `cross` 节点连接同一个 MongoDB，玩家跨服迁移**完全不需要**在 gRPC 中序列化和搬运庞大的 `DbRole` JSON 快照，也**完全不需要** `cross` 节点定时 RPC 回传 `HomeGame` 代为落库。

### 3.3 极简直连切服状态机（写库改标 → 原服下线 → 目标服重 Load）

#### 3.3.1 单写主权不变量
任意角色 `roleId` 在任意时刻，全集群最多只有一个 `Game` 进程在内存中持有其 `PlayerActor` 并允许写库。主权交接严格依赖两个原子锚点：
- **`DbAccount` 占位与切服字段**：`GameNodeId`、`TransferState`（`None` / `Transferring`）、`TargetNodeId`、`TransferEpoch`（单调递增长整型）、`TransferExpireAt`、`LoginAt`；
- **`DbRole` 落库状态标识**：`CurrentNodeId`、`TransferEpoch`、`PendingMapTarget`（目标 `MapId` / `MapInstanceId` / `LineId` / `Pos(x,y,z)` / `Yaw` / `IsReturnHome`）。

#### 3.3.2 完整切服端到端时序图（本服 ↔ 跨服 / 跨服 ↔ 跨服通用）

```mermaid
sequenceDiagram
    participant C as Unity 客户端
    participant S as 源服 (normal 或 cross)
    participant DB as 共享 MongoDB (mmo_wszj)
    participant CT as Center
    participant T as 目标服 (cross 或 normal)

    C->>S: 传送阵切图 / 副本匹配成功 / 竞技场入场 / 回主城
    alt 目标地图在本进程内 (如 cross1 内从野外进同节点副本)
        S->>S: PlayerActor 同进程离旧 MapActor -> 进新 MapActor，推 MapSwitchPush (不断 WS)
    else 目标地图在另一 Game 节点 (跨进程直连切服)
        S->>CT: (若进跨服) 请求目标节点与分线/副本预占 (targetNodeId, mapInstanceId, lineId, spawnPos)
        CT-->>S: 返回目标节点路由与预占令牌
        S->>S: 1. PlayerActor 离开当前 MapActor，导出长效 Buff 与最新坐标/归乡点
        S->>S: 2. 写入 PendingMapTarget，递增 TransferEpoch++，更新 CurrentNodeId = targetNodeId
        S->>DB: 3. 强制全量 ReplaceAsync(DbRole) 落库 + 原子更新 DbAccount(TransferState=Transferring, TargetNodeId, TransferEpoch, ExpireAt=+30s)
        S->>T: 4. GameRpc.PrepareTransferIn(accountId, roleId, sectorId, transferEpoch, mapTarget, reservationToken)
        T->>T: 登记内存 PendingTransfer(TTL=30s)，生成一次性 transferToken 与 targetWsUrl
        T-->>S: 返回 ok, transferToken, targetWsUrl
        S-->>C: 5. 推送 CrossTransferPush(targetWsUrl, transferToken, roleId, targetMapId, targetLineId, isCross)
        S->>S: 6. 标记 Session 为切服断开 -> 优雅销毁源服 PlayerActor / AccountActor（不覆盖 DB，不释放 DbAccount，不发 Center.Offline）

        C->>T: 7. 断开旧 WS，直连 targetWsUrl 完成 RSA-1024/AES-128 加密握手
        C->>T: 8. 发送 TransferLoginReq(transferToken, roleId)
        T->>T: 9. 核销 PendingTransfer -> 校验并原子更新 DbAccount(GameNodeId=self, TransferState=None, TransferEpoch)
        T->>DB: 10. 直接从共享 MongoDB 重新 Load 最新 DbRole（校验 TransferEpoch 一致）
        T->>T: 11. 拉起目标服 AccountActor 与 PlayerActor（回写 SessionActorState.RoleId 并清除 PendingMapTarget）
        T->>CT: 12. 通知 CenterPlayerUpdate(currentNodeId = selfNodeId, mapId, lineId)
        T-->>C: 13. 返回 TransferLoginResp + PlayerLoginFinishPush
        C->>T: 14. 场景加载完成发送 MapEnterReq() -> 同进程进入目标 MapActor
    end
```

#### 3.3.3 异常与一致性兜底矩阵

| 异常场景 | 处理与自愈策略 |
| --- | --- |
| **1. 收到 `CrossTransferPush` 后客户端断网，30s 未连上目标服** | 目标服 `PendingTransfer` 定时 30s 过期清理：释放分线/副本预占令牌，条件原子清理 `DbAccount`（仅当 `TransferState == Transferring && TransferEpoch == expected` 时将 `GameNodeId` 置空）并通知 `Center.PlayerOffline`。角色数据已在源服第 3 步安全落库，零回档。 |
| **2. 切服中途或跨服游玩期间，另一设备在本服顶号登录** | 新设备在 `normal` 服 `AccountActor` 竞争 `DbAccount` 时：若 `TransferState == Transferring` 且未超时返回 `ErrTransferInProgress` 提示稍后重试；若已在目标 `GameNodeId` 在线则调用 `Cluster.CallGameAsync(oldNodeId, KickAccount)` 踢下线并同步落库，原节点失联且物理时间超 1 分钟自动原子清理过期占位。 |
| **3. `CrossGame` 进程意外宕机** | 跨服节点每 5 分钟及获得稀有掉落/养成变更时直接写共享 MongoDB，最小化回档窗口；玩家重登任意 `normal` 服时，`AccountActor` 通过 Nacos 发现原 `DbAccount.GameNodeId` 已不在活跃节点列表（无需苦等 1 分钟！），立即原子接管占位、清空失效 `PendingMapTarget` 回退至本服安全主城重生点重新 `Load` 恢复游玩。 |
| **4. 玩家在跨服中直接断线或关闭客户端** | `CrossGame` 收到 WS 断开 → 离图 → `PlayerActor` 强制落库最新 `DbRole`（若身处动态副本则将重登点记为离开前主城/野外安全点）→ 原子释放 `DbAccount.GameNodeId` → 通知 `Center.PlayerOffline` → 销毁本地 Actor。 |
| **5. `CrossGame` 优雅停服（SIGTERM）** | 摘除 Nacos 注册 → 拒收新的 `PrepareTransferIn` → 遍历在线 `PlayerActor` 依次离图并强制存盘 → 释放 `DbAccount` 与通知 `Center.PlayerOffline` → 下发 `AccountLogoutPush(LogoutServerShutdown)` 关闭 WS → 释放全部 `MapActor`。 |

---

## 4. 3D 地图引擎、九宫格 AOI 与多类型副本架构（参考 `TeraSrc`）

### 4.1 `MapActor` 模块化内部架构

单张地图实例对应 1 个 `MapActor`（独占 `MapWorldEngine`），内部借鉴 `TeraSrc` ECS 职责拆分与 `SimpleJavaActor` 无锁模块化的优点，划分为 9 个高内聚子模块，由 50ms（20Hz）单线程 `Tick` 严格串行驱动：

```text
MapActor (单 Actor 邮箱串行 + 50ms 定时器投递 MapTickAsk)
  └── MapWorldEngine
        ├── SceneScheduler        // 单线程优先队列定时器（前摇/弹道/引导/陷阱/Buff/延迟刷怪）
        ├── MapCollisionGrid      // 纯 C# 托管 3D 阻挡与高度网格（射线检测/贴地高度/A* 寻路）
        ├── MapModAoi             // TeraSrc 风格 GridManager 九宫格 AOI（按 x,z 分格、按实体类型分桶）
        ├── MapModMovement        // TeraSrc 风格 SMovement（常规移动/技能主动位移/击退吸附/碰撞打断）
        ├── MapModCombat          // 四层战斗引擎门面（SkillPipeline / EffectEngine / DamageSettlement）
        ├── MapModBuff            // 全局场景 Buff 周期 Tick、护盾管理、光环扩散与批量同步
        ├── MapModZone            // 持续伤害区域（地面/跟随）、地面触发陷阱、传送门与采集物
        ├── MapModMonster         // 刷怪点、波次生成器、轻量 FSM/BT 怪物与 Boss AI、仇恨表、召唤物 AI
        ├── MapModDrop            // 掉落归属保护、地面掉落物实体、拾取与超时回收
        └── MapModDungeon         // 统一副本生命周期状态机（倒计时/目标进度/阶段切换/结算发奖/销毁）
```

### 4.2 3D 空间坐标、托管碰撞网格与移动同步

1. **空间坐标模型**：
   - 所有地图实体均持有 `Vector3 Position(X, Y, Z)`（单位：米，协议中可用定点数或 `float` 传输）与 `float Yaw`（弧度/角度朝向，Y 轴朝上，与 Unity / `TeraSrc` 左手坐标系一致）；
   - 服务端逻辑判定（九宫格、距离、扇形、矩形、环形）以水平面 `(X, Z)` 为主，结合高度差 `|Y1 - Y2| <= MaxHeightDiff` 过滤跨层误伤。
2. **纯 C# 托管 `MapCollisionGrid`（替代闭源 `LuaDLL`）**：
   - 每张地图在配置中关联一份轻量二进制/JSON 网格数据（由 Unity Editor 工具从场景 `NavMesh` / 地形一键烘焙导出：包含 `MinX/MinZ`、`CellSize`（如 `0.5m`）、位图可行走标记 `Walkable`、离散地表高度 `Height[x, z]` 与安全区标记 `SafeZone`）；
   - 提供高性能零分配接口：`IsWalkable(x, z)`、`SampleHeight(x, z)`、`RaycastWalkable(from, to, out hitPos)`（供冲锋/闪现/击退防穿墙）、`FindPathAStar(from, to)`（供怪物/召唤物/自动寻路使用）。
3. **`SMovement` 移动与防作弊校验**：
   - 借鉴 `TeraSrc` `SMovement` 区分 3 类移动源：`MoveCommand`（玩家摇杆/路径移动）、`SkillMove`（主动冲锋/翻滚/闪现）、`SkillMoved`（被动击退/牵引吸附）；
   - 玩家移动采用**客户端预测 + 服务端路径/速度校验**：客户端上报移动方向/目标点或高频采样点（100~200ms），服务端在 `MapModMovement` 按实体当前 `MOVE_SPEED` 与 `MapCollisionGrid` 校验位移合法性（允许合理网络抖动容差，超速或穿墙立即下发 `MapCorrectPosPush` 强制拉回）；
   - 当实体进入 `STATE_STUN` / `STATE_ROOT` / `DEAD` 时立即清空移动任务并广播停止。

### 4.3 `GridManager` 九宫格 AOI（复刻 `TeraSrc`）

- 将地图 `(X, Z)` 平面划分为固定尺寸网格（默认 `GridSize = 20m`，可视区域为当前格及周围 8 格即 `60m × 60m`）；
- 每个 `Grid` 内部按实体类型分桶（`Player`、`Monster`、`Npc`、`Summon`、`DropItem`、`ZoneTrap`），避免遍历无关实体；
- **视野进出差集广播**：实体跨格移动时，仅计算 `LeaveGrids = Old9 - New9` 与 `EnterGrids = New9 - Old9`，向 `LeaveGrids` 推送 `MapEntityLeavePush`，向 `EnterGrids` 推送 `MapEntityEnterPush`，**单次跨格零全图遍历**；
- **同屏人数上限保护**：主城高密度场景支持单玩家可视玩家数软上限（如默认最多渲染周围 60 名玩家，优先展示队友、公会成员与交互目标），有效保护客户端帧率与下行带宽。

### 4.4 大世界动态分线与统一副本状态机（`Dungeon`）

1. **大世界公共图动态分线（Line）**：
   - 主城与野外大地图默认开启 `1` 条常驻分线；当单分线人数达到软上限（如 `150` 人）时自动派生新分线 `MapActor`（`Line 2, 3...`），低负载空闲超 10 分钟自动回收多余分线；
   - 客户端可随时查询当前地图分线列表并主动切线（`MapLineListReq` / `MapSwitchLineReq`）。
2. **统一副本基类 `DungeonController`（吸收 `TeraSrc` 副本体系）**：

| 副本类型 | 承载节点 | 参与规模 | 核心规则与状态机流转 |
| --- | --- | --- | --- |
| **普通 / 剧情副本** | `normal Game` | 1 人（可带宠物） | `Init -> Preparing -> Fighting(多波次刷怪/Boss/机关) -> Settling(星级评分+首通/翻牌奖励) -> Closing` |
| **组队跨服副本** | `cross Game` | 1~4 人（组队或 `MatchActor` 匹配） | 队员跨服直连齐聚后开启；支持复活次数限制、团队仇恨、伤害统计面板、终局掉落分配与邮件补发 |
| **无尽爬塔（`CompeTower`）** | `normal Game` | 1 人 | 限时逐层清怪/Boss；通关当前层可直接进入下一层（复用同一 `MapActor` 重置波次，零切图加载）；产出首通奖励、每日扫荡与爬塔排行榜 |
| **1v1 / 3v3 竞技场** | `cross Game` | 1v1 / 3v3 | 由 `MatchActor` 按 Elo 段位匹配拉起；`Preparing(倒计时准备墙) -> Fighting(限时淘汰/伤害判定) -> Settling(段位积分变动+荣誉点+战报)`；禁止吃常规回复药水 |
| **世界 Boss / 精英 Boss** | `normal` 或 `cross` | 多人共享/争抢 | 由 `WorldBossMgrActor` 定时刷新；实时维护个人与公会伤害榜前 10；击杀按伤害排名、尾刀与归属发放掉落及邮件奖励并触发全服跑马灯 |
| **公会 Boss / 领地副本** | `cross` 或指定 `normal` | 同公会多人 | 由 `Center.GuildActor` 审批开启，产出公会资金与全员拍卖/参与分红 |

---

## 5. 四层解耦战斗引擎、怪物 AI 与 4 职业体系

全面融合 `SimpleJavaActor` 经实战验证的四层无锁战斗架构与 `TeraSrc` 动作 MMO 战斗手感，彻底消灭技能 ID 硬编码 `switch`，所有玩家技能、怪物技能、Boss 机制、被动天赋、装备特效与召唤物共用同一套管线。

### 5.1 战斗四层架构与执行管线

```mermaid
flowchart TD
    Req["客户端 MapUseSkillReq / 闪避翻滚 / 怪物AI / 召唤物AI"] --> Cond["1. SkillConditionChecker<br/>存活/控制状态豁免/蓝量/CD/充能/连招窗口/射程/安全区PK校验"]
    Cond --> Cost["2. 消耗与状态提交<br/>扣蓝或耐力 / 进CD或扣充能 / 推进普攻连击段 / 广播 MapSkillCastPush"]
    Cost --> Timing{"3. 施法时间形态"}
    Timing -->|瞬发| Select["4. 3D SkillTargetSelector<br/>自身/锁定单体/3D球体/水平圆/扇形/直线矩形/环形/链式弹射"]
    Timing -->|前摇 ActionTimeMs| S1["SceneScheduler 延迟触发<br/>(硬控/死亡可打断)"] --> Select
    Timing -->|弹道 FlySpeed| S2["SceneScheduler 按距离/速度计算命中<br/>推送弹道表现"] --> Select
    Timing -->|引导 Channel| S3["SceneScheduler 周期多跳触发<br/>(移动/硬控/主动取消打断)"] --> Select
    Select --> Exec["5. EffectEngine & BuffContainer<br/>依次执行 SelfEffects/SelfBuffs 与 TargetEffects/TargetBuffs"]
    Exec --> Dmg["6. DamageSettlementEngine<br/>无敌/闪避无敌帧拦截 → 命中闪避 → 攻防穿透 → 增减伤/斩杀/背击 → 暴击 → 护盾队列吸收 → 扣血 → 吸血 → 反伤 → 仇恨/死亡"]
    Dmg --> Event["7. SceneCombatEventBus (同帧同步钩子)<br/>ON_HIT / ON_CRIT / ON_DAMAGED / ON_DODGE / ON_BEFORE_FATAL / ON_KILL"]
    Event --> Sync["8. 批量 AOI 增量同步<br/>SkillEffectPush / BuffChangePush / NumericSyncPush / SkillStatePush"]
```

### 5.2 第一层：分层数值与状态位系统（`NumericContainer`）

1. **五层属性公式**（千分比均采用 `1000 = 100%` 定点整数，杜绝浮点误差与 Buff 叠加漂移）：

$$
\text{Final} = \left\lfloor \left( (\text{Base} + \text{Add}) \times \frac{1000 + \text{Pct}}{1000} + \text{FinalAdd} \right) \times \frac{1000 + \text{FinalPct}}{1000} \right\rfloor
$$

2. **属性来源汇总（`Base` 层）**：每当角色升级、穿脱/强化装备、激活套装、升级天赋、切换出战宠物、进阶坐骑/翅膀/神器、解锁时装/称号/成就或升级公会科技时，触发 `PlayerAttrService.RecalculateBaseAttrs(playerActor)` 统一重算并同步 `MapActor` 刷新 `Base` 层，自动钳制当前 `HP`/`MP` 不超上限并同步战力至排行榜。
3. **核心属性枚举**：
   - 资源类：`HP_MAX`、`MP_MAX`、`STAMINA_MAX`（翻滚耐力）、`SHIELD`（由护盾列表实时汇总）；
   - 基础与攻防：`STR`（力量）、`INT`（智力）、`DEX`（敏捷）、`VIT`（体质）、`ATTACK`（物攻）、`MAGIC_ATTACK`（法攻）、`ARMOR_P`（物防）、`ARMOR_M`（法防）、`ARMOR_PEN_PCT`（穿透）；
   - 战斗修正：`HIT_RATE`、`DODGE_RATE`、`CRIT_RATE`、`CRIT_DAMAGE`、`BACK_ATK_BONUS_PCT`（`TeraSrc` 特色背击增伤）、`DMG_INC_PCT`、`DMG_RED_PCT`、`HEAL_INC_PCT`、`HEAL_RECV_PCT`、`LIFESTEAL_PCT`、`REFLECT_PCT`；
   - 机动与冷却：`MOVE_SPEED`、`CDR_PCT`（上限 500）、`CAST_SPEED_PCT`。
4. **引用计数控制状态位（`stateFlags` 位掩码同步前端）**：
   - `STATE_STUN`（眩晕：禁移禁施法，打断前摇/引导）
   - `STATE_SILENCE`（沉默：禁主动技能，普攻可用）
   - `STATE_ROOT`（定身：禁移可施法）
   - `STATE_DISARM`（缴械：禁普攻与物理技）
   - `STATE_SUPER_ARMOR`（霸体：免疫硬控与击退/拉扯）
   - `STATE_INVINCIBLE`（无敌：免疫伤害与负面 Buff）
   - `STATE_DODGE_IFRAME`（动作 MMO 翻滚闪避无敌帧：短时免疫伤害并触发 `ON_DODGE` 反击事件）
   - `STATE_TAUNT`（嘲讽）
   - `STATE_STEALTH`（潜行隐身，刺客特色）

### 5.3 第二层：Luban 编译式效果引擎（`EffectEngine`）

在配置加载与全服热重载期，由 `EffectConfigModule` 将 `EffectConfig.xlsx` 参数编译为不可变强类型 `record`（配置错误 fail-fast 阻断启动或原子回滚热更），运行时查表直调，递归调用链深度限制 `MAX_CHAIN_DEPTH = 4` 防无限反伤死循环。内置 **24 种原子执行器**：

| 分类 | 原子 `EffectType` 清单 |
| --- | --- |
| **可回滚状态（返回 `IRevertibleEffect`）** | `ModifyNumeric`（五层属性修正）、`SetStateFlag`（引用计数状态位）、`AddShield`（护盾吸收队列）、`RegisterTrigger`（战斗事件被动监听） |
| **伤害与回复** | `DamageCalc`（含物/法/真伤、斩杀、背击加成、吸血）、`DamagePercentHp`（百分比伤害带上限）、`DamageByTargetBuff`（按目标 Buff 层数联动/引爆）、`HealCalc`（治疗）、`ModifyMpOrStamina`（蓝量/耐力恢复或消耗） |
| **Buff 控制** | `AddBuff`（概率施加）、`DispelBuff`（按类型与驱散等级净化） |
| **动作位移与碰撞（`TeraSrc` 特色）** | `DodgeRoll`（方向翻滚 + 赋予无敌帧）、`Teleport`（定点/定方向瞬移，射线防穿墙）、`DashCharge`（目标前冲锋）、`Knockback`（击退 + 撞墙附加眩晕）、`PullGather`（中心/自身牵引吸附 `Adsorb`） |
| **场景实体与机制** | `SpawnDotZone`（地面/跟随持续区域）、`SpawnTrap`（地面触发陷阱，支持上限顶替）、`ChainBounce`（链式弹射衰减）、`SummonUnit`（召唤独立 AI 单位）、`ReduceCooldown`（刷新/缩减 CD 与充能）、`Taunt`（范围强制仇恨）、`AuraPulse`（友方/敌方光环脉冲）、`ThreatModify`（增减仇恨值） |

### 5.4 第三层：全生命周期 Buff 系统（`BuffContainer`）

完整支持以下机制（全部由 `BuffConfig.xlsx` 驱动）：
- **分类与免疫**：`Positive` / `Negative` / `Control` / `Passive` / `Aura`；无敌免疫负面与硬控，霸体免疫硬控与位移；
- **共存策略（`Coexist`）**：独立多实例共存、叠加层数并刷新时长（原子先 `revert` 再按新层数重算，杜绝数值漂移）、仅刷新时长、顶替旧实例、已存在拒绝；
- **互斥与覆盖**：`MutexBuffIds`（如霸体互斥眩晕）、`OverlayBuffIds`（高级护盾覆盖低级护盾）；
- **差异化退场钩子**：区分 `RemoveReason`（`Timeout` / `Dispel` / `Manual` / `Overlay` / `Death` / `MaxLayer`）——**`ExpireEffects` 仅在自然到期触发**，被驱散不引爆；`MaxLayerEffects` 在叠满瞬间引爆；
- **长效 Buff 持久化**：`IsSave == true` 的长效 Buff（如经验药水、食物增益、战令光环）在离图/切服/下线时写入 `DbRole.SavedBuffs`（支持 `OfflineCountdown` 离线计时或冻结），进入新地图或切服重 `Load` 后无缝恢复。

### 5.5 第四层：怪物 AI、仇恨系统与原版 4 职业规划

#### 5.5.1 轻量可配置怪物/Boss AI 与自动战斗
- **仇恨表（`ThreatTable`）**：每只怪物维护 `entityId -> threatValue`；伤害按系数累计仇恨，治疗技能对周围战斗中怪物产生辅助仇恨，嘲讽技能强置最高仇恨并锁目标；
- **轻量 FSM + 配置化阶段行为（无需重量级外部 Behaviac 工具链）**：
  - 常规状态：`Idle / Patrol -> Chase -> Attack / CastSkill -> ReturnHome（超出脱战半径无敌回满血返回出生点） -> Dead`；
  - Boss 阶段机制：支持 `MonsterAiConfig` 配置血量阈值阶段（如 70% / 30% 血量触发全屏红圈预警技能、召唤小怪、狂暴 Buff、点名延时印记）；
  - 召唤物 AI：跟随主人、自动协助集火主人目标、超距瞬移回归、主人死亡或到期自动销毁；
- **自动战斗（`AutoFight`）**：沿用 `work_wushen_client` 设计，主要由客户端 `AutoFightController` 驱动（自动索敌、自动寻路追击、按优先级释放非 CD 技能、低血自动吃药），服务端完全按正常协议校验，天然防外挂。

#### 5.5.2 原版 4 职业技能与机制规划（对标 `work_wushen_client` `Template.Profession`）

保留原版 4 大经典职业，每职业规划 **1 套多段普攻连招 + 1 个职业闪避技 + 5 个核心主动技 + 2 个被动/光环 + 天赋专精分支**，全量覆盖 24 种原子执行器：

| 职业 (`ProfessionId`) | 主属性与定位 | 普攻与闪避 | 核心技能与机制覆盖 | 天赋专精分支 |
| --- | --- | --- | --- | --- |
| **1. 战士 (`Warrior`)** | 力量 · 近战坦克/狂战 | 3 段横斩连招（末段吸血）+ 重甲冲撞翻滚（霸体+无敌帧） | 冲锋眩晕、旋风斩（跟随持续区域）、战吼嘲讽、荆棘反甲（反伤+高防）、破空斩（斩杀增伤）、不屈意志（致命伤拦截留 1 血+护盾） | **防战**（减伤/护盾/强仇恨） vs **狂战**（吸血/斩杀/攻速） |
| **2. 法师/祭司 (`Mage`)** | 智力 · 元素爆发/圣光辅助 | 2 段奥术飞弹（弹道）+ 空间闪现（多充能定点瞬移） | 烈焰火球（前摇+弹道+叠层灼烧）、暴风雪/火墙（地面持续区域）、冰霜星环（环形选目标+减速）、炎爆印记（自然到期大爆炸 vs 驱散免爆）、圣光涌动（可打断引导群疗/护盾）、神圣净化（被控可释放解控驱散） | **元素**（高爆发/灼烧引爆） vs **圣光**（团队护盾/HoT/驱散） |
| **3. 刺客 (`Assassin`)** | 敏捷 · 隐匿刺杀/背击爆发 | 4 段影刃连击（叠流血印记）+ 影步后空翻（翻滚+短时潜行） | 暗影突袭（瞬移至目标背后触发背击加成）、毒刃扇斩（扇形+叠层易伤）、血印引爆（按流血层数引爆真伤）、烟雾弹（致盲/闪避提升）、绝命处决（低血必暴+击杀刷新 CD）、致命直觉（暴击触发回能/增速） | **影杀**（潜行/背击暴击） vs **剧毒**（叠层 DoT/层数引爆） |
| **4. 弓手 (`Archer`)** | 敏捷 · 远程风筝/陷阱召唤 | 3 段速射箭矢（弹道）+ 后跃射击（后跳位移+减速） | 穿云箭（直线穿透+破甲）、击退震荡箭（击退+撞墙眩晕）、冰霜/爆裂陷阱（地面触发陷阱）、雷霆箭雨（链式弹射）、召唤战鹰/灵狼（独立 AI 召唤物）、猎手光环（团队移速与暴击光环） | **神射**（穿透/弹射/高暴伤） vs **驯兽**（陷阱/召唤物强化） |

---

## 6. MMO 全家桶 5 大业务域详细设计

### 6.1 域一：账号、多区服选角、安全登录与跨服切换

- **选服与健康发现**：客户端请求 `Portal` `GET /servers` 获取全区服列表（`1服`、`2服`...，含状态、负载、`wsUrl` 与 `crossReady`），客户端记忆上次登录区服；
- **加密握手与占位**：直连目标 `normal Game` `/ws`，完成 RSA-1024 → AES-128-ECB 握手创建 `SessionActor`；`AccountLoginReq` 在 `AccountActor` 中基于共享 MongoDB `DbAccount` 执行原子占位与跨节点互踢（若旧节点失联超 1 分钟或 Nacos 确认下线，直接原子清理接管）；
- **多角色管理**：每账号在每个 `SectorId` 最多支持 4 个角色槽位，支持 `RoleList`、`RoleCreate`（校验全区重名与 4 职业合法性）、`RoleDelete`（软删除保留 7 天可恢复）、`RoleRecover`、`RoleRandomName`、`PlayerLogin`（选角进入大世界）与 `ReturnToSelectRole`（退回选角界面）；
- **登录事件流水线**：`PlayerActor` 拉起后在邮箱内顺序发布 `PlayerLoginEvent` → `PlayerCrossDayCheckEvent`（跨日刷新）→ `PlayerAttrRecalcEvent` → `PlayerSyncModuleDataEvent` → `PlayerRedPointCalcEvent` → 下发 `PlayerLoginFinishPush`。

### 6.2 域二：大世界、多类副本、竞技场与世界 Boss

- **大世界探索**：主城安全区（禁止 PK，NPC 商店/强化/任务/副本传送使者集中）、多张不同等级段野外地图（含野怪刷怪点、采集点、精英怪、传送阵）、跨服公共秘境大地图（高爆率野怪、跨服资源争抢、红名 PK 区域）；
- **安全区与 PK 模式**：支持 `Peace`（和平，仅打怪）、`TeamGuild`（除队友与同公会外可攻击）、`All`（全体）；野外恶意击杀和平玩家累计红名罪恶值（可随在线时间或特定道具消除，红名死亡增加惩罚权重）；
- **副本、爬塔与竞技场**：统一经 `DungeonService` 编排，支持每日挑战次数限制、体力/门票消耗、扫荡、星级评分首通奖励与排行榜写入；跨服副本与 1v1/3v3 竞技场经 `Center.MatchActor` 匹配成功后向全员下发 `CrossTransferPush` 直连目标 `CrossGame`。

### 6.3 域三：角色养成全家桶（`PlayerActor` 自治 + 统一属性汇总）

所有养成子模块均作为 `PlayerActor` 内部子领域（遵循 `Handler -> XxxService -> XxxManager / XxxProtoManager`），数据全部内嵌于 `DbRole`（高频读写零多表联查），任意养成变更通过 `EventService` 发布 `PlayerAttrDirtyEvent` 触发统一属性重算与红点刷新：

| 养成模块 | 核心玩法与数据模型 |
| --- | --- |
| **背包与多货币** | 多货币体系（金币、绑定钻石、钻石、荣誉点、公会贡献、爬塔积分）；背包分区（主背包/装备/材料/仓库），支持容量扩容、叠加、拆分、一键整理、丢弃至地面、拾取、过期清理与批量使用宝箱/药水 |
| **装备体系** | 10~12 个装备槽位（武器、副手、头盔、胸甲、护腿、靴子、护腕、腰带、项链、双戒、饰品）；支持**装备穿脱**、**部位强化**（保底/继承无损换装）、**精炼升阶**、**宝石孔位镶嵌/合成/拆卸**、**词条洗练/附魔**、**套装件数属性激活**、**一键分解回收材料**与**图纸打造合成** |
| **技能与天赋** | 技能等级升级（消耗金币/技能书）、快捷技能栏装配（支持方案预设与一键保存）、被动/光环开关；职业双分支天赋树（升级得天赋点，支持加点与免费/道具洗点） |
| **宠物系统** | 宠物图鉴解锁与多只拥有、设置 1 只出战（同步在 `MapActor` 中作为跟随/协助战斗实体）与多只助战（按比例转化属性给主角）；支持宠物升级、升星、穿戴宠物装备、学习/洗练宠物技能 |
| **坐骑系统** | 坐骑激活与幻化外观、进阶升阶与培养属性；大世界非战斗状态下可一键上马/下马（叠加高额移速加成，受击或施法自动下马，副本/竞技场按地图配置禁骑） |
| **翅膀与神器** | 翅膀进阶升星（外观形态随阶数变化 + 独立高额属性）；神器解锁、升级、升阶与佩戴激活专属被动技能（通过 `EffectEngine` 无缝接入战斗） |
| **时装、称号与成就** | 时装（武器/衣服/头饰幻化，支持限时与永久，激活即加图鉴属性）；称号（达成条件激活，佩戴展示于头顶 `AOI` 广播）；成就系统（成长/战斗/探索/社交多分类，监听 `EventService` 自动累计进度并领奖） |

### 6.4 域四：任务与推进体系

- **任务分类**：主线任务（强串联引导解锁系统与地图）、支线任务、每日循环任务（10 环递进奖励，逻辑日重置）、公会任务、悬赏任务；
- **统一事件驱动**：`QuestService` 在启动期向 `EventService` 订阅击杀怪物、通关副本、采集/对话 NPC、升级、装备强化、宠物/坐骑进阶、加入公会、竞技场参赛等事件；目标达成自动推送 `QuestUpdatePush` 与红点通知，支持客户端自动寻路至目标点/NPC 交接领奖。

### 6.5 域五：社交、公会、经济与工程运维

| 模块 | 承载位置 | 核心能力设计 |
| --- | --- | --- |
| **公会系统** | `Center.GuildMgrActor` + `GuildActor(guildId)` | 按 `SectorId` 隔离；创建公会（消耗货币+防重名）、搜索/申请/自由加入/审批、职位任命（会长/副会长/长老/精英/成员）与转让弹劾、公告与日志、每日捐献（金币/钻石）涨公会资金与个人贡献、公会升级、公会科技（加成角色 `Base` 属性）、公会商店、公会任务与开启公会 Boss |
| **拍卖行 / 交易行** | `Center.AuctionActor(sectorId)` | 按 `SectorId` 隔离经济体；非绑定装备/材料上架（设起拍价、一口价、上架时长 12/24/48h，上架先在 `PlayerActor` 原子扣物品再调 `Center` 挂单，失败回滚）；按分类/品质/职业/关键字/价格排序分页查询；竞拍（扣款并向原最高出价者发退还邮件）、一口价成交（扣手续费后邮件发物与发款）；流拍到期自动邮件退回 |
| **跨服组队** | `Center.TeamMgrActor` + `TeamActor(teamId)` | 最多 4 人小队；大厅筛选创建/加入、邀请/申请、踢人、移交队长、目标副本匹配联动、队员血量位置简易同步、队长一键召回跟随 |
| **好友与黑名单** | `Center` 在线状态 + `DbFriend` | 添加/审批/删除好友、黑名单屏蔽聊天与邀请、实时在线状态与所在地图显示、好友赠礼涨好感度、最近联系人 |
| **多频道聊天与跑马灯** | `Game`（附近） + `Center`（世界/本服/公会/队伍/私聊） | 6 大频道（世界、本服、附近 AOI、队伍、公会、私聊含离线未读）；发言 CD 与敏感词/长度校验、支持物品/装备超链接展示；全服跑马灯系统公告（击杀世界 Boss、强化高阶、运维推送） |
| **邮件系统** | 共享 MongoDB `DbMail` + `Center` 在线推送 | 个人邮件（交易行/排行/副本补发/补偿）与全服运维邮件（按注册时间/区服筛选惰性拉取）；支持附件一键领取、防重复领奖、已读删除与 30 天逻辑过期清理 |
| **商城与运营活动** | `PlayerActor` + Luban 热更 | 多页签商城（常规/每日限购/荣誉/公会/神秘刷新商店，按 `Asia/Shanghai` 逻辑日重置限购）；每日签到（累计天数奖励）、七日开服目标、每日活跃度宝箱、赛季战令（`BattlePass` 免费/进阶双轨领奖） |
| **多维度排行榜** | Redis ZSet + `RankService` | 本服榜（战力、等级、无尽爬塔、装备评分、公会总战力）+ 跨服榜（1v1 竞技场、3v3 竞技场、跨服战力榜）；沿用高精度 Score 编码保证同分先达优先，支持点赞膜拜领奖励 |
| **红点通知体系** | `PlayerActor` + 客户端红点树 | 服务端集中计算各模块可领奖/可操作红点状态（`RedPointSyncPush` 位掩码或键值对增量同步），客户端树形聚合驱动主界面/子页签红点角标 |
| **分类 GM 与 Insight 运维** | `Game`（GM） + `Insight` + `insight_web` | 参考 `SimpleJavaActor` 分类 GM 架构（战斗/养成/玩法/系统四大类自动注册，支持中文命令与三段式帮助、一键客户端 GM 按钮面板，如切职业、加物品/货币、满级、刷怪、跳层、瞬移、加 Buff、查看属性分层详情）；`Insight` 升级支持 `normal`/`cross` 节点巡检、分布式时钟推进与重置、全服 Luban 配置热重载、发送全服/单人带附件邮件与全服跑马灯 |

---

## 7. 仓库目录、.NET 8 Solution 与研发硬性规范

### 7.1 改造后仓库目录规划（7 服务端项目 + Unity HybridCLR 客户端）

```text
SimpleCSharpActor_Wszj/
├── AGENTS.md                                      # 既有 C# 服务端研发与编码规范（全量继续遵守）
├── newbiz/
│   └── 01_SimpleCSharpActor_MMO架构设计共识.md     # 本文档
├── excel/                                         # Luban 4.11.0 策划配置表中心
│   ├── luban.conf                                 # server(cs-dotnet-json) / client_unity(cs-dotnet-json + json) / all
│   ├── Defines/builtin.xml
│   ├── Excels/                                    # 完整 MMO 策划表（见第 8.4 节）
│   ├── Tools/Luban/                               # 自包含 Luban 4.11.0
│   └── 导出配置.bat                                # 一键同步导出至 server/Common/Cfg/Gen 与 client_unity_hybirdclr
├── protobuf/                                      # 协议中心（Req 奇数，Resp/Push 偶数）
│   ├── client/                                    # 16 份客户端业务协议（见第 8.1 节）
│   ├── rpc/                                       # 4 份内部 RPC 协议（actor_internal/daemon/game/center）
│   └── 导出协议.bat                                # 同步生成 client_unity_hybirdclr protobuf-net 静态代码与 MsgRegistry
├── server/                                        # .NET 8 Solution（7 项目，移除 Room）
│   ├── SimpleCSharpActor.sln
│   ├── Directory.Build.props / Directory.Packages.props / .editorconfig
│   ├── Common/                                    # [1] 唯一底层内核（纯净零地图/玩法依赖，CommonStart.cs 唯一入口）
│   │   ├── Actor/                                 # Channel + Task Actor 框架与自调用死锁检测
│   │   ├── Cfg/                                   # Luban 导出配置 + 通用 ConfigModule
│   │   ├── Config/ Context/ Di/ Http/ Lifecycle/ Log/ Mongo/ Nacos/ Net/ Proto/ Redis/ Rpc/ Service/ Time/
│   │   ├── Db/                                    # 共享单库文档定义（DbGlobal/DbAccount/DbRole/DbGuild/DbAuctionItem/DbMail/DbFriend）
│   │   └── Modules/                               # Config / Event / GameTime / Id / Rank（纯公共基础设施）
│   ├── Portal/                                    # [2] Portal 入口服（PortalStart.cs）
│   │   └── Modules/ServerRoute/                   # ServerRouteService + Controller/(ServerListController, HealthController)
│   ├── Game/                                      # [3] Game 同构逻辑与场景服（GameStart.cs，--serverType=normal|cross）
│   │   ├── ClientMessage/                         # IPlayerRequestHandler / PlayerRequestRegistry（启动校验全奇数 MsgId）
│   │   ├── Net/                                   # GameWsServer / GameClientConnection
│   │   ├── Rpc/                                   # GameRpcImpl（互踢/推送/跨服切入预占/跨服副本与分线调度）
│   │   └── Modules/
│   │       ├── ActorHandler/                      # Session/Account/Player/Map 四大 ActorHandler
│   │       ├── Session/ Account/ Player/ Transfer/ Event/ RedPoint/
│   │       ├── Map/                               # MapService / Actor/(3文件) / Engine/(Collision/Aoi/Movement/Combat/Buff/Effect/Numeric/Scheduler/Zone/Monster/Dungeon/Drop) / Handler/
│   │       ├── Bag/ Equip/ Skill/ Talent/ Pet/ Mount/ Wing/ Artifact/ Fashion/ Title/ Achievement/
│   │       ├── Quest/ Dungeon/ Tower/ Arena/ WorldBoss/
│   │       ├── Guild/ Auction/ Team/ Friend/ Chat/ Mail/ Shop/ Activity/ Rank/ Gm/
│   ├── Center/                                    # [4] Center 全局有状态中枢（CenterStart.cs）
│   │   ├── Rpc/                                   # CenterRpcImpl
│   │   └── Modules/
│   │       ├── ActorHandler/                      # CenterPlayerMgr/GuildMgr/Guild/Auction/TeamMgr/Team/Match/CrossMapRoute/WorldBossMgr
│   │       ├── Player/ Guild/ Auction/ Team/ Match/ CrossMap/ WorldBoss/ Social/ Chat/ Mail/
│   ├── Insight/                                   # [5] Insight 运维服（InsightStart.cs）
│   │   └── Modules/                               # ClusterInspect / GameTime / OpsMailMarquee
│   ├── Server/                                    # [6] 聚合可执行入口（Program.cs 严格解析 --kind/--id/--serverType）
│   ├── Robot/                                     # [7] MMO 端到端验收与高并发压测机器人 CLI
│   └── insight_web/                               # Vue 3 + Vite 运维前端（适配 normal/cross 巡检、邮件与跑马灯）
├── client_unity_hybirdclr/                        # Unity 2022.3.62f3c1 + HybridCLR v9.2.1 主游戏客户端（见第 9 章）
│   ├── Assets/
│   │   ├── Editor/                                # HybridCLR 打包、UI Prefab 工具、地图碰撞网格烘焙导出工具
│   │   ├── Plugins/ProtobufNet/                   # protobuf-net 运行时
│   │   ├── Resources/ & StreamingAssets/          # 3D 白模/UGUI 资源、热更 DLL、Luban JSON
│   │   └── Scripts/
│   │       ├── AOT/                               # Boot/HotUpdate/IAssetLoader/WebSocketManager/CryptClientCodec/HttpManager
│   │       └── HotUpdate/                         # GameApp/Core/Net/Proto/Config/Scene3D/FSM/CombatFx/AutoFight/RedPoint/Modules/
│   ├── Packages/manifest.json
│   └── ProjectSettings/
└── deploy/                                        # Docker 全容器化构建与 Compose 编排（10 容器）
    ├── docker-compose.yml                         # rnacos / mongodb / redis / center / game1 / game2 / cross1 / portal / insight
    ├── .env.example & .env                        # 强校验所有镜像与端口变量
    ├── start.bat / stop.bat
```

### 7.2 严格遵守既有研发与编码规范（`AGENTS.md`）

所有新增与重构的 C# 服务端代码 100% 强制执行以下硬性纪律：

1. **严格领域分层**：`ActorHandler`、`ClientHandler`、`RpcImpl`、`Controller` **仅允许注入并调用领域根 `XxxService`**，严禁绕过 `XxxService` 直接注入内部 `XxxManager` / `XxxProtoManager`；所有下行 Protobuf 组装统一收口至 `XxxProtoManager`；
2. **单文件单核心类型**：所有客户端上行 `Handler` 独立单文件，由 `PlayerRequestRegistry` 按泛型 `TReq` 自动推导 `MsgId` 并在启动期校验全量奇数 `MsgId` 零重复零遗漏，Handler 内严禁手写 `MsgId`；
3. **Java 风格块体写法**：所有方法、构造函数、属性、索引器与本地函数采用 `{ ... }` 块体写法（带显式 `return`），禁止 `=>` 表达式体成员（受 `server/.editorconfig` 约束）；
4. **单行独立注册与功能注释**：`XxxStart` 与 `XxxActorHandler` 均写成独立单行语句，禁止多行链式拼接；`XxxActorHandler` 统一按 `/*******************玩家请求*******************/` 与 `/*******************非玩家请求*******************/` 分区，每条上方带 `//功能：（来源 -> 目标）...` 中文注释；
5. **Actor 并发安全**：严禁在异步链路使用 `.Result` / `.Wait()` / 阻塞 I/O；严禁在 Actor 内使用 `ThreadLocal` / `[ThreadStatic]`；严禁同 Actor `CallProtoAsync` 自身；
6. **全称语义化 camelCase 命名**：所有方法参数、局部变量与 Lambda 参数使用完整清晰的 camelCase 命名，严禁单字母或晦涩缩写，无用参数统一使用 `_`。

---

## 8. 协议、单 MongoDB 存储、Redis 与 Luban 配置表规划

### 8.1 客户端 Protobuf 协议号段规划（`protobuf/client/`）

沿用**请求 `Req` 奇数、响应 `Resp` / 推送 `Push` 偶数、无通用 `MsgErrorPush`** 铁律，所有协议拆分至 16 份文件：

| 协议文件 | 号段范围 | 核心消息概览 |
| --- | --- | --- |
| `msgId.proto` | 全量枚举 | 仅含 `enum MsgId`，启动期由 `PlayerRequestRegistry` 自动校验 |
| `common.proto` / `error.proto` | 公共结构 | `ClientMsg`、`Vector3Proto`、`RoleBrief`、`RoleDetail`、`ItemData`、`EquipData`、`ErrorCode` |
| `login.proto` | `100 ~ 199` | 心跳、账号登录、创角/选角/删角/恢复/随机名、切服令牌登录 `TransferLogin`、互踢、角色档案全量同步、逻辑时钟同步、跨日推送、`CrossTransferPush` |
| `map.proto` | `200 ~ 299` | 进图快照、3D 移动/转向/停止、位置纠偏、传送阵/NPC 切图、分线列表与切线、拾取掉落、查看目标、复活、PK 模式切换、实体进出 AOI 与移动/血蓝外观广播 |
| `combat.proto` | `300 ~ 399` | 释放技能、闪避翻滚、取消引导、技能学习/升级/快捷栏装配/被动开关、天赋加点与洗点；施法/弹道/引导/区域/陷阱/位移/Buff 变更/分层属性同步/冷却充能推送 |
| `bag_equip.proto` | `400 ~ 499` | 背包整理/交换/拆分/使用/丢弃/销毁/扩容、装备穿脱/强化/精炼/宝石镶嵌合成/洗练附魔/分解合成 |
| `growth.proto` | `500 ~ 599` | 宠物（出战/助战/升级/升星/技能/装备）、坐骑（上马下马/进阶/幻化）、翅膀进阶、神器解锁升阶佩戴、时装穿戴、称号佩戴、成就领取 |
| `quest.proto` | `600 ~ 699` | 任务列表、接取/放弃/NPC 对话完成/提交领奖、任务进度增量推送 |
| `dungeon_pvp.proto` | `700 ~ 799` | 普通/组队副本进入与结算、无尽爬塔挑战/下层/扫荡、跨服副本与 1v1/3v3 竞技场匹配/取消/匹配成功确认、世界 Boss 列表/伤害榜/传送 |
| `guild.proto` | `800 ~ 899` | 公会列表/创建/搜索/申请/审批/退会/踢人/职位变更/公告/捐献/科技升级/公会任务/开启公会 Boss 与实时推送 |
| `team.proto` | `900 ~ 999` | 队伍大厅/创建/加入/退出/踢人/移交队长/邀请回应/副本就绪确认与队伍变动推送 |
| `social_chat.proto` | `1000 ~ 1099` | 好友申请/同意/删除/黑名单/赠礼/在线列表；6 频道聊天发送、历史与离线未读拉取、聊天与全服跑马灯推送 |
| `auction_shop.proto` | `1100 ~ 1199` | 拍卖行检索/上架/下架/竞拍/一口价/我的寄售与竞拍记录；多页签商城列表/购买/神秘商店刷新 |
| `mail_activity.proto` | `1200 ~ 1299` | 邮件列表/查看/领取/一键领取/删除/新邮件推送；每日签到、七日目标、活跃度宝箱、战令领奖 |
| `rank_system.proto` | `1300 ~ 1399` | 多维本服/跨服排行榜查询与点赞膜拜；红点全量与增量推送；分类 GM 列表与执行 |

### 8.2 内部 RPC 协议规划（`protobuf/rpc/`，仅 4 份）

1. `actor_internal.proto`：全部进程内 Actor 邮箱消息（严格 `Ask` / `Answer` 后缀，含 `MapActor` 内部移动/战斗/回调、`Center` 各 Actor 内部操作消息）；
2. `daemon_rpc.proto`：全集群运维接口（逻辑时钟调时/重置、节点巡检、Luban 配置热重载、全服跑马灯与运维邮件通知）；
3. `game_rpc.proto`：`Game` 节点对外 RPC——`KickAccount`、`PushToPlayer`、`BroadcastOnline`、`PrepareTransferIn`（仅传轻量切服元数据，不传 `DbRole`）、`CreateDynamicMap`、`RouteMapLine`、`QueryMapLines`、`ReleaseLineReservation`；
4. `center_rpc.proto`：`Center` 节点对外 RPC——玩家上下线/节点位置更新、跨服地图与副本路由、公会全套业务转发、拍卖行全套业务转发、组队全套业务转发、匹配入队/取消、社交好友与跨服聊天路由、世界 Boss 状态查询。

### 8.3 单 MongoDB 数据库集合与索引设计（库名：`mmo_wszj`）

| 集合名 | 文档类型 | `_id` 主键 | 关键索引与设计说明 |
| --- | --- | --- | --- |
| `Global` | `DbGlobal` | `1`（固定单例） | 全服分区码 `Code`、首次开服时间 `FirstOpenAt`、原子发号序列 `Seq`（`Role`、`Guild`、`AuctionItem`、`Mail`、`ItemUid`、`Team`） |
| `Account` | `DbAccount` | `accountId` | 唯一索引 `_id`；含 `GameNodeId`、`LoginAt`、`TransferState`、`TargetNodeId`、`TransferEpoch`、`TransferExpireAt`、`LastSectorId`、`LastRoleId` |
| `Role` | `DbRole` | `roleId` | 复合索引 `(AccountId, SectorId, Deleted)`、唯一索引 `(SectorId, Name)`（同区服角色名唯一）；内嵌所有个人高频子文档（基础档案、坐标与归乡点、货币、背包、装备、技能与天赋、宠物、坐骑、翅膀神器、时装称号成就、任务、商城限购、签到与战令、长效 `SavedBuffs`、`CurrentNodeId`、`TransferEpoch`、`PendingMapTarget`） |
| `Guild` | `DbGuild` | `guildId` | 复合索引 `(SectorId, Level desc)`、唯一索引 `(SectorId, Name)`；由 `Center.GuildActor(guildId)` 独占读写 |
| `AuctionItem` | `DbAuctionItem` | `auctionId` | 复合索引 `(SectorId, Category, Status, ExpireAt)`、`(SectorId, SellerRoleId)`；由 `Center.AuctionActor(sectorId)` 独占读写 |
| `Mail` | `DbMail` | `mailId` | 复合索引 `(ReceiverRoleId, ExpireAt)`、`(IsGlobal, SectorId, CreateAt)`；支持个人邮件与全服广播邮件模板 |
| `Friend` | `DbFriend` | `roleId` | 存放好友列表、黑名单、待处理申请与好感度 |
| `ServerBoss` | `DbWorldBoss` | `bossKey` | 记录世界 Boss 刷新时间、击杀历史与跨重启状态恢复 |

### 8.4 Redis Key 规划（零业务分布式锁、零 Lua 脚本）

| Key 模板 | 类型 | 用途 |
| --- | --- | --- |
| `mmo:time_offset` | String | 分布式逻辑时钟偏移量持久化 |
| `mmo:lock:time` | String (`SET NX EX`) | 仅限 `GameTimeOffsetManager` 运维调时使用 |
| `mmo:rank:meta` | Hash | 排行榜玩家展示元数据快照（`roleId -> {name, profession, level, sectorId, guildName, avatar}`） |
| `mmo:rank:s{sectorId}:{rankType}` | ZSet | 本服排行榜（战力、等级、爬塔、装备评分、公会榜），高精度分数编码保证同分先达优先 |
| `mmo:rank:cross:{rankType}` | ZSet | 跨服排行榜（1v1 竞技场、3v3 竞技场、跨服总战力榜） |
| `mmo:chat:history:{channelKey}` | List（定长裁剪） | 世界/本服/公会频道最近 50 条聊天缓存 |

### 8.5 Luban 4.11 策划配置表规划（`excel/Excels/`）

全面放弃旧 CSV，统一由 Luban 4.11.0 管理并在 `excel/导出配置.bat` 一键导出双端（`server/Common/Cfg/Gen` + `client_unity_hybirdclr/Assets/Scripts/HotUpdate/Config/Gen` & `StreamingAssets/Config/Json`）：

- **基础与角色**：`GlobalConfig`、`ProfessionConfig`（4 职业基础成长）、`RoleLevelConfig`、`RandomNameConfig`
- **地图与副本**：`MapConfig`（普通/跨服/副本/安全区/碰撞网格文件名）、`MapPortalConfig`、`NpcConfig`、`DungeonConfig`、`TowerFloorConfig`、`ArenaSeasonConfig`、`WorldBossConfig`
- **战斗与 AI**：`SkillConfig`、`EffectConfig`、`BuffConfig`、`TalentConfig`、`MonsterConfig`、`MonsterSpawnConfig`、`MonsterAiConfig`、`SummonConfig`、`DropRuleConfig`
- **道具与养成**：`ItemConfig`、`EquipConfig`、`EquipEnhanceConfig`、`EquipRefineConfig`、`GemConfig`、`EquipSuitConfig`、`PetConfig`、`MountConfig`、`WingConfig`、`ArtifactConfig`、`FashionConfig`、`TitleConfig`、`AchievementConfig`
- **任务、社交与运营**：`QuestConfig`、`GuildLevelConfig`、`GuildTechConfig`、`ShopConfig`、`ShopItemConfig`、`SignInConfig`、`SevenDayConfig`、`ActiveTaskConfig`、`BattlePassConfig`、`RankConfig`

---

## 9. Unity 2022.3 + HybridCLR 客户端架构设计（`client_unity_hybirdclr/`）

完整沿用 `SimpleRustActor\client_unity_hybirdclr` 的工程底座与代码纪律，并深度吸收 `work_wushen_client` 的 3D 动作 MMO 客户端架构思想。

### 9.1 AOT 层与 HotUpdate 层边界设计

| 分层 | 程序集 | 核心职责（禁止反向依赖） |
| --- | --- | --- |
| **AOT 常驻壳层** | `SimpleCSharpActor.AOT.asmdef` | 启动入口 `Main.cs`；HybridCLR 热更引导 `HotUpdateBootstrap` & `HotUpdateLoader`（初期 `StreamingAssetsHotUpdateProvider`，预留 HTTP CDN 增量热更）；网络传输底层 `WebSocketManager` + `CryptClientCodec`（RSA-1024/AES-128-ECB + `varint32`）+ `HttpManager`；抽象资源加载门面 **`IAssetLoader`**（初期 `ResourcesAssetLoader` + 白模工厂，后期零改造替换 Addressables / YooAsset）；基础工具（`MonoSingleton`、`UIReferenceCollector`、`FontManager`） |
| **HotUpdate 热更业务层** | `SimpleCSharpActor.HotUpdate.asmdef` | 全部可热更 MMO 业务代码：`GameApp` 主控、`NetClient` & `ProtoCodec`（`protobuf-net` 静态生成）、`ConfigManager`（Luban JSON 加载）、`EventBus`、`UIManager`（多层级 Canvas：HUD / Window / Modal / Popup / Toast / Loading）、3D 场景与战斗子系统、以及 20+ 业务模块（统一 `Modules/<Domain>/{Api,Ctrl,Model,UI}` 四层目录） |

### 9.2 吸收 `work_wushen_client` 的 7 大 MMO 客户端核心子系统

1. **3D 场景与实体对象池（`Scene3D/`）**：
   - `SceneManager` 管理场景切换、异步加载进度条与 3D 地面/障碍物（初期按 `MapCollisionGrid` 程序化生成可视化 3D 地形、安全区光圈、传送阵与白模建筑；接入美术包后通过 `IAssetLoader` 无缝加载真实 Unity Scene/Prefab）；
   - `EntityManager` & `GameObjectPool` 管理玩家、怪物、NPC、召唤物、宠物、坐骑、地面掉落物、技能特效与伤害飘字的复用，严控 GC 分配。
2. **双层实体状态机（`FSM/`，源自 `work_wushen_client` `HostFSM` / `ObjectFSM`）**：
   - **`HostFSM`（主角状态机）**：`Idle`、`Move`、`MountMove`、`SkillCast`（前摇/施法/引导）、`DodgeRoll`、`Controlled`（眩晕/定身）、`Dead`、`AutoPathing`，负责响应虚拟摇杆/键盘 WASD、移动预测与服务端 `MapCorrectPosPush` 平滑插值纠偏；
   - **`ObjectFSM`（其他玩家/怪物/召唤物状态机）**：根据服务端 AOI 广播的坐标、路径与技能事件做帧间平滑插值、朝向过渡、受击反馈与死亡动画。
3. **3D 相机与操作输入（`InputCamera/`）**：
   - 支持 PC 端（WASD 移动 + 鼠标右键旋转视角 + 滚轮缩放 + 数字键 `1~6` 施法 + `Space` 翻滚）与移动端虚拟摇杆 + 右手轮盘技能按钮（普攻主大钮 + 环绕主动技能 + 闪避 + 切目标 + 上马）双操作模式；
   - 技能长按支持地面圆/扇形/直线/环形 **3D 施法指示器**实时预览，松手释放。
4. **战斗表现与特效管线（`CombatFx/`）**：
   - 驱动 `MapSkillCastPush` / `MapSkillEffectPush` / `MapBuffChangePush`：弹道飞行体、扇形/直线/环形预警红圈与爆发特效、地面持续区域光效、陷阱图标、链式闪电连线、头顶血条/护盾条/多 Buff 图标+倒计时+层数角标、暴击/背击/免疫/吸血/吸收差异化 3D 飘字。
5. **自动寻路与自动战斗（`AutoFight/`）**：
   - 客户端本地复用与服务端同源的 `MapCollisionGrid` A* 寻路，支持点击任务自动跨图/跨传送阵寻路至目标 NPC 或刷怪区；
   - 一键开启/关闭 `AutoFight`（自动索敌最近怪物 → 走入射程 → 按技能优先级自动循环施法 → 低血自动使用快捷药水 → 手动拖动摇杆可临时介入）。
6. **跨服直连无缝切服状态机（`Net/CrossTransferCtrl`）**：
   - 收到 `CrossTransferPush` 后锁定 `IsTransferring = true`（弹出切服过渡 Loading，屏蔽旧 WS 断开触发的回登录页逻辑）→ 断开旧 WS → 连接 `targetWsUrl` 完成加密握手 → 发送 `TransferLoginReq(transferToken, roleId)` → 收到 `TransferLoginResp` 与 `PlayerLoginFinishPush` → 加载目标场景并发送 `MapEnterReq` → 解除过渡状态。
7. **树形红点系统（`RedPoint/`）与内嵌 GM 面板**：
   - 建立 `RedPointTree`（父节点自动聚合子节点计数），接收服务端 `RedPointSyncPush` 驱动主界面 HUD、背包、装备、任务、公会、邮件、活动等全量红点；
   - 内置可视化分类 GM 调试悬浮窗（拉取 `GmListReq`，一键点选测试技能、换职业、加货币装备、进副本、刷 Boss）。

### 9.3 Unity 地图碰撞网格烘焙工具（`Assets/Editor/Map/MapCollisionBaker.cs`）

- 在 Unity Editor 内一键采样当前 3D 场景的 `NavMesh` 或阻挡碰撞体，按 `CellSize = 0.5m` 烘焙输出标准 `.mapgrid.json`（或紧凑二进制）文件，同步写入 `server/Common/Resources/Maps/`（或 `deploy/data/gameserver/maps/`）与 `client_unity_hybirdclr/Assets/StreamingAssets/Maps/`，保证客户端与服务端阻挡地形 100% 同源对齐。

---

## 10. 部署架构、`Robot` 压测体系与分期实施路线图

### 10.1 Docker Compose 10 容器编排（`deploy/docker-compose.yml`）

移除原 `room1`、`room2`，升级为多区服 + 跨服标准集群拓扑（所有镜像与端口依然通过 `deploy/.env` 强校验，严禁硬编码默认值）：

| 容器服务 | 启动命令 | 暴露端口 | 职责 |
| --- | --- | --- | --- |
| `rnacos` | Nacos Rust 版 | `8848 / 9848 / 10848` | 服务发现与配置中心 |
| `mongodb` | `mongod --port 37017` | `37017` | 全局唯一数据库 `mmo_wszj` |
| `redis` | `redis-server` | `36379` | 排行榜、时钟偏移、聊天缓存 |
| `center` | `Server.dll --kind=center --id=1` | RPC `21300` | 全局公会/拍卖行/组队/匹配/在线路由中枢 |
| `game1` | `Server.dll --kind=game --id=1 --serverType=normal` | WS `20100` / RPC `21200` | 1 服逻辑与场景节点 |
| `game2` | `Server.dll --kind=game --id=2 --serverType=normal` | WS `20101` / RPC `21201` | 2 服逻辑与场景节点 |
| `cross1` | `Server.dll --kind=game --id=101 --serverType=cross` | WS `20200` / RPC `21400` | 跨服公共野外、跨服副本与竞技场节点 |
| `portal` | `Server.dll --kind=portal --id=1` | HTTP `20000` / RPC `21000` | 选服与集群就绪网关 |
| `insight` | `Server.dll --kind=insight --id=1` | HTTP `20900` / RPC `21500` | 运维时钟、巡检、热重载与全服发奖 |

### 10.2 `Robot` MMO 全场景验收与压测体系（`server/Robot/`）

重构原五子棋 Robot 为支持直连切服的 MMO 端到端验收与压测 CLI，覆盖 10 大自动化场景：
1. **选服、加密握手、多区服多角色创删选与跨节点顶号互踢验收**；
2. **大世界 3D 移动、穿墙拦截纠偏、九宫格 AOI 进出视野与动态分线切线验收**；
3. **四层战斗引擎全机制验收**（4 职业全部 24 种原子 Effect、Buff 叠层/驱散 vs 到期引爆、护盾破碎、翻滚无敌帧、连招、召唤物、木桩 DPS）；
4. **单 MongoDB 极简直连切服全链路验收**（1服与2服玩家同时传送进入 `cross1` 跨服野外相遇战斗 → 切回各自本服 → 跨服内顶号互踢 → 30s 超时自愈）；
5. **多类型副本与竞技场闭环**（普通副本、无尽爬塔连闯、跨服组队副本匹配、1v1/3v3 竞技场结算、世界 Boss 伤害榜）；
6. **养成全家桶与属性重算守恒**（背包/装备强化精炼宝石套装/技能天赋/宠物/坐骑/翅膀神器/称号成就）；
7. **任务自动推进与红点闭环**；
8. **Center 全局公会与拍卖行并发一致性压测**（多服并发建会/捐献、多线程并发一口价/竞拍无超卖无双花）；
9. **商城限购、签到战令、多维排行与逻辑跨日/时钟调时验收**；
10. **百人同图 AOI + 跨服切服混合压测**（统计 P95/P99 延迟、GC、RSS 内存与消息吞吐）。

### 10.3 Phase 1 ~ Phase 4 分期实施路线图

为保证研发节奏可控、每阶段均可独立编译运行并由 `Robot` + `client_unity_hybirdclr` 实机验收，按 4 个阶段推进落地：

| 阶段 | 目标里程碑 | 核心交付内容 | 阶段验收标准 |
| --- | --- | --- | --- |
| **Phase 1：骨架重塑与大世界切服闭环** | 清理五子棋、跑通 4 节点同构拓扑 + 单库多区服 + 极简直连切服 + 3D 移动 AOI + Unity 客户端跑通 | 1) 清理五子棋、`Room` 与 `client_vue/`；<br/>2) `game(normal\|cross)` 拓扑、`CenterPlayerMgrActor`、`CrossMapRouteActor`、单 MongoDB `DbAccount`/`DbRole`；<br/>3) 极简直连切服全状态机（含顶号与超时兜底）；<br/>4) `MapActor` + `MapCollisionGrid` + `GridManager` 九宫格 AOI + `SMovement` + 分线与传送阵；<br/>5) 迁移搭建 `client_unity_hybirdclr/`（登录选服选角、3D 白模大世界移动、跨服无缝重连、分类 GM 面板） | 1服/2服玩家在 Unity 客户端可建多角色登录主城、自由 3D 跑图同屏可见、经传送阵无缝直连 `cross1` 跨服秘境相遇并安全回城，Docker Compose 10 容器一键启停与 `Robot` 场景 1/2/4 全绿 |
| **Phase 2：四层战斗引擎与多类型玩法副本** | 跑通 4 职业完整动作战斗、AI 与 PVE/PVP 玩法 | 1) 四层战斗引擎（`NumericContainer` / 24 原子 `EffectEngine` / `BuffContainer` / 50ms `SceneScheduler` + `SkillPipeline`）；<br/>2) 4 职业完整技能与天赋树、翻滚无敌帧、召唤物、测试木桩、怪物 FSM/BT AI 与仇恨表；<br/>3) `DungeonController` 统一副本状态机（普通副本、跨服组队副本、无尽爬塔、1v1/3v3 竞技场、世界 Boss）与 `Center.TeamActor` / `MatchActor` / `WorldBossMgrActor`；<br/>4) Unity 客户端接入 `HostFSM`/`ObjectFSM`、3D 技能指示器/弹道/Buff/护盾/飘字与 `AutoFight` | 4 职业全部 24 种效果机制实机可测；1服与2服玩家可跨服组队刷本、跨服 1v1/3v3 匹配结算、打世界 Boss 领伤害榜奖励；`Robot` 场景 3/5 全绿 |
| **Phase 3：养成全家桶与任务驱动闭环** | 补全完整 MMO 长期成长循环与事件驱动体系 | 1) 背包多货币、装备全套养成（穿脱/强化/精炼/宝石/附魔/套装/分解合成）、属性统一重算管线；<br/>2) 宠物（含地图出战跟随）、坐骑（含上马加速）、翅膀、神器、时装、称号、成就；<br/>3) 主线/支线/每日环/悬赏任务与 `EventService` 事件自动推进；<br/>4) 红点通知体系与 Unity 客户端全养成界面及红点树联调 | 从 1 级新建角色顺畅走完主线任务 → 刷怪掉装 → 穿戴强化镶嵌 → 宠物坐骑翅膀养成 → 战力自动重算上榜全闭环，`Robot` 场景 6/7 全绿 |
| **Phase 4：公会、拍卖行、运营活动与全服压测** | 补齐社交经济生态、运维台升级与高并发验证 | 1) `Center.GuildMgrActor` + `GuildActor` 公会全闭环（含公会科技与公会 Boss）；<br/>2) `Center.AuctionActor(sectorId)` 拍卖行全闭环（竞拍/一口价/税费/邮件清算）；<br/>3) 好友黑名单、6 频道聊天与跑马灯、邮件系统、多页签商城、签到/七日/活跃度/战令、本服+跨服多维排行；<br/>4) `Insight` & `insight_web` 升级（支持 `normal`/`cross` 巡检、全服邮件与跑马灯）；<br/>5) 全量 10 场景 `Robot` 回归与百人同图压测 | 公会与拍卖行在本服/跨服操作 100% 一致零超卖；逻辑时钟推演跨日刷新与热更配置即时生效；百人压测延迟与内存稳定达标 |

---

## 11. 待审核确认清单

请重点审阅以下 5 项核心架构拍板，确认无异议后即可按 **Phase 1** 正式启动代码重构与客户端搭建：

1. **节点与 Actor 拓扑**：4 类节点（`portal` / `game[normal|cross]` / `center` / `insight`）+ `Game` 同进程四类 Actor（登录/选角走 `SessionActor -> AccountActor`，**角色登录后 `SessionActor -> PlayerActor` 直达业务 Handler**，场景操作投递 `MapActor`）+ `Center` 统一托管 `GuildActor` / `AuctionActor` / `TeamActor` / `MatchActor` / `CenterPlayerMgrActor` / `CrossMapRouteActor` / `WorldBossMgrActor`；
2. **数据与切服模型**：多区服逻辑隔离、单一共享 MongoDB 数据库（`mmo_wszj`）+ 「改标识落库 → 原服下线 → 目标服重 Load」零快照直连切服；
3. **地图与战斗架构**：`TeraSrc` 3D 坐标 + 托管 C# `MapCollisionGrid` + `GridManager` 九宫格 AOI + `SMovement` + 四层解耦战斗引擎 + 4 职业体系；
4. **客户端与工具链**：移除 `client_vue/`，新建 `client_unity_hybirdclr/`（Unity 2022.3 + HybridCLR v9.2.1 + `protobuf-net` + Luban 4.11 + `IAssetLoader` 抽象 + `work_wushen_client` 子系统思路）；
5. **分期实施策略**：按 Phase 1 → Phase 4 渐进交付，每阶段均带 Docker 全栈可运行验证与 `Robot` 自动化验收。
