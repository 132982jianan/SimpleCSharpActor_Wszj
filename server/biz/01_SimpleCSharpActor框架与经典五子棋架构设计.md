# 01. SimpleCSharpActor 分布式 Actor 框架与经典五子棋架构设计共识

> **文档状态**：待审核（编码前研发共识）  
> **参考蓝本**：`E:\03_my_github\SimpleRustActor`（五类节点拓扑、组合式 Protobuf Actor 并发语义、声明式 DI 与严格分层、RSA/AES 加密 WebSocket 线协议、配置表与 Docker 化部署体验）  
> **目标平台**：`.NET 8 LTS`（C# 12，标准 JIT，Docker 全容器化构建与运行，本机无需安装 .NET SDK）  
> **业务范围**：聚焦**经典 15×15 五子棋完整业务闭环** + **1:1 复刻周边自包含工程生态**（`server/`、`protobuf/`、`excel/`、`client_vue/`、`server/insight_web/`、`deploy/`），且 100% 兼容 `SimpleRustActor` 线协议（可与现有 Vue / Unity xLua / Unity HybridCLR / Cocos 四端客户端直接跨仓互联）

---

## 1. 设计目标与范围边界

### 1.1 明确包含（In Scope）

| 维度 | 共识内容 |
| --- | --- |
| **核心框架** | 自研基于 `.NET 8` + `System.Threading.Channels` 的组合式 Protobuf Actor 框架，1:1 对齐 `SimpleRustActor` 的 `ActorId / ActorState / ActorContext / ActorGroup / ActorManager` 与 `ProtoSpawn / ProtoRequest / ProtoRequestSpawn`、`CallProto / PostProto / BroadcastProto / FinalizeProto` 语义，并内置**同 Actor 自调用死锁防呆检测** |
| **依赖注入与分层** | 自研轻量声明式 `[Inject]` 容器（`DiContainer`）：各节点 `XxxStart` 显式注册 Bean / `IService` / `IActorHandler`，启动期通过反射一次性完成 `[Inject]` 字段/属性注入与完整性强校验（原生支持 Service 间循环依赖 + 三阶段生命周期）；严格遵循 `Handler -> Service -> Manager / ProtoManager` 分层 |
| **五类节点拓扑** | `portal`（入口服）、`game`（逻辑与接入服，默认 2 节点）、`center`（匹配与房间路由服，唯一）、`room`（纯内存五子棋对局服，默认 2 节点）、`insight`（分布式逻辑时钟 / 集群巡检 / 热重载运维服，唯一），共享统一可执行入口按 `--kind` / `--id` 启动 |
| **基础设施栈** | `qingpan/rnacos:stable`（Rust 版 Nacos，gRPC `:9848` + HTTP `:8848` + Web `:10848`）、`MongoDB 5.0.14`、`Redis 7.0.15`、Docker Compose 10 容器一键有序启停 |
| **核心业务闭环** | 登录 / 1 服选服 / 跨服 MongoDB 原子占位互踢与 1 分钟失联自动释放；五子棋 15×15 无禁手匹配与退豆守恒、落子、认输、求和、纯内存断线不判负且支持跨 Game 无感重连、房间聊天（近 50 条）、72 逻辑小时终局棋谱回放；玩家欢乐豆（初始 1000）与竞技积分（初始 1000）；双维度排行榜（积分榜 / 豆子榜，Redis ZSet 同分先达优先）；商城（免费每日领豆 + 模拟购豆，按 `Asia/Shanghai` 逻辑日限购） |
| **1:1 自包含生态** | `server/`（`SimpleCSharpActor.sln` 8 项目含独立 C# `Robot` 8 场景验收 CLI）、`protobuf/`（客户端 8 份 + 内部 RPC 5 份协议 + `导出协议.bat`）、`excel/`（自包含 Luban 4.11.0，导出 `cs-dotnet-json` + `typescript-json`）、`client_vue/`（Vue 3 五子棋联调玩家端）、`server/insight_web/`（Vue 3 分布式运维台）、`deploy/`（Docker 构建运行、`.env` 强校验、`start.bat` / `stop.bat`） |

### 1.2 明确排除（Out of Scope）

- 不做斗地主、麻将、捕鱼、MOBA、SLG 等其它子游戏；
- 不做通用道具背包（`Item`）、世界聊天/好友私聊、好友、公会、邮件（含 Insight 邮件发放）、任务、活动与拍卖行；
- 不在本仓库重复拷贝体积庞大的 Unity xLua / Unity HybridCLR / Cocos 客户端工程（因线协议与端口默认 100% 对齐，上述客户端可直接连入本机集群联调）；
- 不启用 NativeAOT（采用 `.NET 8` 标准 JIT，保障 `MongoDB.Driver`、`Grpc.AspNetCore.Server.Reflection`、`nacos-sdk-csharp` 与反射 `[Inject]` 零裁切风险）。

---

## 2. 关于“C# 纤程 / 虚拟线程”的选型结论

在确定 C# Actor 并发内核前，已对 .NET 生态的纤程（Fiber）与虚拟线程（Virtual Thread / Green Thread）现状完成专项调研：

1. **.NET 官方无原生栈式纤程 / 虚拟线程**：微软曾在 `dotnet/runtimelab` 推进 Green Threads 实验（对标 Java 21 Project Loom），但已正式搁置——核心原因是与高度成熟的 `async/await`（TAP）生态割裂，且维护两套运行时栈模型的收益远低于继续优化无栈状态机。Windows 平台级 Fiber API（`ConvertThreadToFiber`）既不兼容 Linux Docker 容器，也与 CLR GC 栈扫描冲突。
2. **Rust / Kotlin 蓝本同样基于“无栈协程 + 邮箱队列”**：
   - `SimpleRustActor`：1 Actor = 1 `tokio::spawn` 异步状态机任务 + `mpsc::unbounded_channel` 邮箱 + `tokio::task_local!`；
   - `SimpleKtActor`：1 Actor = 1 `Coroutine` + `Channel` + `limitedParallelism(1)` + `ThreadContextElement`。
3. **C# 1:1 等价实现（本方案采纳）**：
   - **1 Actor = 1 常驻异步循环 `Task` + `System.Threading.Channels.Channel<Envelope>`（`SingleReader = true`）+ `AsyncLocal<CallOriginScope>`**。
   - **优势**：不独占 OS 线程，所有 Actor 在 .NET ThreadPool 上协作式多路复用，支持十万级并发常驻 Actor（空载仅数百字节）；handler 内部 `await` gRPC / MongoDB / Redis 时自动让出线程且**绝不消费该 Actor 邮箱中的下一条消息**，天然保证单 Actor 内存状态严格串行、零锁、零竞态。

---

## 3. Rust 版 ↔ C# (.NET 8) 版全量技术栈与架构对照表

### 3.1 运行时、并发、Actor 与 DI 容器

| 架构模块 | Rust 版（`SimpleRustActor`） | C# 版（`SimpleCSharpActor`） | 对齐说明与关键细节 |
| --- | --- | --- | --- |
| 运行时与并发 | `tokio 1.44`（Work-Stealing 异步运行时） | `.NET 8 LTS`（ASP.NET Core 8 + .NET ThreadPool + `async/await`） | 全链路纯异步 `Task` / `ValueTask`；**硬性禁止**在异步链路内使用 `.Result`、`.Wait()`、`GetAwaiter().GetResult()` 或阻塞 I/O |
| Actor 串行隔离 | 独立 `tokio::spawn` 循环 + `mpsc::unbounded_channel` 邮箱，独占 `Option<S>` | 独立 `Task.Run` 异步消费循环 + `Channel.CreateUnbounded<Envelope>(SingleReader = true)` 邮箱，独占 `ActorContext<TId, TState>` | 单读者无锁快路径；退出循环前排空残留邮箱并通知 `ActorError.NotFound`，避免调用方永久挂起 |
| Actor 实例注册表 | `ActorGroup<Id, S>`（`DashMap<Id, ActorHandle>` + `AtomicBool` 停服拒建标志） | `ActorGroup<TId, TState>`（`ConcurrentDictionary<TId, ActorHandle>` + `Volatile`/`Interlocked` 停服拒建标志 + 原子建盒锁） | 利用 `ConcurrentDictionary` 原子 CAS / 分桶锁确保同 `ActorId` 全局单实例、杜绝并发双建 |
| Actor 消息原语 | `proto_spawn` / `proto_request` / `proto_request_spawn` + `actor_fn!` 宏 | `ProtoSpawn<TAsk, TAnswer>` / `ProtoRequest<TAsk, TAnswer>` / `ProtoRequestSpawn<TAsk, TAnswer>`（强类型 `Func<ActorContext<TId, TState>, TAsk, Task<TAnswer>>` 委托） | 零样板宏依赖；启动期反射校验 `TAsk` 以 `Ask` 结尾、`TAnswer` 以 `Answer` 结尾，禁止同组重复注册 |
| Actor 调用原语 | `call_proto`（`oneshot`）/ `post_proto` / `broadcast_proto` / `finalize_proto` | `CallProtoAsync`（`TaskCompletionSource<object>`）/ `PostProto` / `BroadcastProto` / `FinalizeProtoAsync` | 额外内置**同 Actor 自调用检测**（通过 `AsyncLocal` 检查当前执行中的 `(GroupType, ActorId)`，若 `CallProtoAsync` 自身立即抛异常阻断死锁） |
| 依赖注入与生命周期 | 自研 `di::Container` + `#[derive(Injectable)]` + `#[inject]` + `Service` 三阶段生命周期 | 自研 `DiContainer` + `[Inject]` 字段/属性特性 + `IService`（`Order / OnInitAsync / OnAfterInitAsync / OnShutdownAsync`）+ `IActorHandler` | 各节点 `XxxStart` 集中 `Provide / ProvideService / ProvideActorHandler`；启动期一次性反射注入并强校验零缺失零重复；原生支持 Service 循环依赖 |

### 3.2 集群发现、跨进程 gRPC 与网络接入

| 架构模块 | Rust 版（`SimpleRustActor`） | C# 版（`SimpleCSharpActor`） | 对齐说明与关键细节 |
| --- | --- | --- | --- |
| 服务注册与配置中心 | `qingpan/rnacos:stable` + `nacos-sdk`（gRPC `:9848`） | `qingpan/rnacos:stable` + **`nacos-sdk-csharp`**（v2 gRPC `:9848`） | `nacos-sdk-csharp` 原生基于 `Grpc.Net.Client` 支持 .NET 8，无缝对接 `rnacos` 实现节点注册、健康订阅与配置拉取/发布 |
| 节点发现与负载均衡 | `NacosClient` + `NacosServiceDiscovery`（`ArcSwap` 快照 + 原子轮询） | `NacosClient` + `NacosServiceDiscovery`（不可变快照 `Volatile` 替换 + `Interlocked.Increment` 轮询 + 订阅事件） | `NodeInfo` 元数据字段（`kind/nodeId/privateIp/privateRpcPort/publicIp/publicWsPort/publicHttpPort/portOffset/startInstant/processName`）100% 对齐 |
| 跨进程 gRPC | `tonic` + `prost` + `tonic-health` + `tonic-reflection` | **`Grpc.AspNetCore`** + **`Grpc.Net.Client`** + **`Google.Protobuf`** + **`Grpc.Tools`** + `Grpc.AspNetCore.HealthChecks` + `Grpc.AspNetCore.Server.Reflection` | `Common.csproj` 直接编译 `../../protobuf/client/*.proto` 与 `../../protobuf/rpc/*.proto`；配置 16MB 帧上限与 HTTP/2 KeepAlive（30s/10s）及明文 HTTP/2（`HttpProtocols.Http2`） |
| 跨进程调用门面 | `Cluster`（`call_* / post_* / post_all_game / call_all_daemon`）+ `NodeSubscriber`（Channel 池） | `Cluster`（`CallCenterAsync / PostCenter / CallGameAsync / PostGame / PostAllGame / CallGomokuRoomAsync / PostGomokuRoom / CallAllDaemonAsync`）+ `NodeSubscriber`（`GrpcChannel` 连接池） | 监听节点 `StartInstant` 或地址变更懒重建 `GrpcChannel`；`Call*` 默认 10s 超时并返回 `T?`；`Post*` 在后台任务异步发射并自动透传 `x-source-origin` |
| RPC 服务端基座 | `RpcServer`（就绪闸门 `AtomicBool` + 来源拦截器 + 耗时日志 + `DaemonRpcImpl`） | `RpcServer`（独立 Kestrel HTTP/2 监听端口 + `RpcReadinessInterceptor` 闸门 + `RpcOriginLoggingInterceptor` + 自动挂载 `DaemonRpcImpl` / 健康检查 / Reflection） | `MarkReady()` 前拦截除健康检查与反射外的全部业务 RPC 返回 `StatusCode.Unavailable` |
| Game WebSocket 接入 | `axum` + `tokio-tungstenite`（`/ws`）+ `varint32` + `CryptSession`（RSA-1024 + AES-128-ECB/PKCS7） | **Kestrel `UseWebSockets` 中间件**（`/ws`）+ `Varint32Codec` + `CryptSession`（.NET 原生 `RSA.ImportSubjectPublicKeyInfo` + `Aes` ECB/PKCS7）+ 读 30s / 写 20s 超时取消 | **100% 字节级兼容线协议**：首帧接收 X.509 SPKI DER 公钥 → 生成 128-bit 随机 AES 密钥并用 `RSAEncryptionPadding.Pkcs1` 回写 → 握手通过后创建 `SessionActor` → 后续全帧 `AES-128-ECB/PKCS7` + `varint32` 分帧 |
| 客户端请求分发 | 泛型 `PlayerRequestHandler<Req>` + `PlayerRequestRegistry`（启动校验全奇数 `MsgId`）+ `ClientMessage` 自动推导下行 `MsgId` | `IPlayerRequestHandler<TReq>`（三阶段 `Session / Account / Player`）+ `PlayerRequestRegistry`（启动期遍历 `Enum.GetValues<MsgId>()` 全奇数请求号，强制零重复、零遗漏）+ `ClientMessageRegistry`（类型到下行 `MsgId` 自动映射） | 缺失任意奇数 `MsgId` Handler 或重复注册均直接抛异常阻断 `game` 节点启动；发包仅需 `playerService.PostToClient(state, resp)` |
| HTTP 接入（Portal / Insight） | `axum` + `tower-http` + 类型化 `HttpController` 注册器 | **ASP.NET Core Kestrel HTTP/1.1** + `IHttpController` 注册器 + 重复路由启动校验 + CORS / `Cache-Control: no-store` + 统一 `[HTTP]`/`[HTTP-ERR]` 拦截日志（4096 字符截断） | 每个接口独立放 `Modules/<领域>/Controller/`，清晰对齐 `Portal` 与 `Insight` API 契约 |

### 3.3 存储、配置、时钟与观测体系

| 架构模块 | Rust 版（`SimpleRustActor`） | C# 版（`SimpleCSharpActor`） | 对齐说明与关键细节 |
| --- | --- | --- | --- |
| MongoDB 持久层 | `mongodb 3.2` + `DbDocument` + `DbCollection<Id, Data>` + `Db` + `GlobalDb` | **`MongoDB.Driver`** + `IDbDocument<TId>` + `DbCollection<TId, TData>` + `Db` + `GlobalDb` | 保留全部无锁原子原语：`InsertAsync`（11000 冲突返回 `false`）、`ReplaceAsync`、`SetOnceAsync`、`IncAsync`、`FindOneNullAndUpdateAsync`（跨服账号占位）、`FindOneAndUpdateAsync`（过期占位清理） |
| Redis 缓存层 | `redis 0.27` + `RedisKey` 枚举 + `RedisManager` | **`StackExchange.Redis`**（多路复用 `IConnectionMultiplexer`）+ `RedisKeyDef`（启动查重）+ `RedisManager` | **硬性对齐**：业务层严禁使用 Redis 分布式锁与 Lua 脚本；`SET NX EX` 仅限 `GameTimeOffsetManager` 运维调时 |
| 分布式发号器 | `IdService`（`DbGlobal.seq` 原子自增 + `PlayerId` 分区码）+ `IdGroup`（64 位内存发号） | `IdService`（`Db.DbGlobal.IncAsync` + 相同 `PlayerId` 编码公式）+ `IdGroup`（`Interlocked.Increment` 64 位发号：`[10bit group \| 41bit ts \| 12bit seq]`） | 保障玩家 ID、房间 ID、回放 ID 跨重启严格不复用；会话 ID 与房聊 ID 零 DB 往返 |
| 分层配置加载 | `ConfigLoader`（`serde_yaml`：Env > Nacos > `../conf/` > 内置兜底） | `ConfigLoader`（**`YamlDotNet`**：Env > Nacos > `../conf/` > `conf/` > 嵌入式资源 `EmbeddedResource` 兜底） | `nacos.yml` 本地读取，其余 `net.yml` / `mongo.yml` / `redis.yml` 优先拉取 Nacos 并自动发布默认模板 |
| Luban 策划表与热重载 | `Luban 4.11.0`（`-c rust-json`）+ `ConfigService` + `ConfigManager` + `ArcSwap` | `Luban 4.11.0`（**`-c cs-dotnet-json`**，基于 .NET 内置 `System.Text.Json`，零第三方 JSON 依赖）+ `ConfigService` + `ConfigManager`（`SemaphoreSlim(1,1)` + 原子解析失败回滚）+ `IConfigModule`（`Volatile` 不可变快照） | `excel/导出配置.bat` 优先直接调用本机已装 `.NET 8` 运行自包含 `Luban.dll`（无 .NET 8 时自动降级 Docker），一键同步导出 `server/Common/Cfg/Gen` 与 `client_vue/src/config` |
| 进程内事件总线 | `EventService`（同 Actor 任务内顺序 `.await`，防重复订阅，支持错误隔离） | `EventService`（按事件类型注册强类型 `Func<TEvent, Task>`，在同一 `PlayerActor` 循环内顺序 `await`，防重复订阅，支持 `OnListenerFailure` 隔离） | 不跨线程，不破坏 Actor 串行语义；支撑登录初始化、模块同步、跨天刷新解耦 |
| 分布式逻辑时钟 | `GameClock`（`AtomicI64` 偏移 + `Asia/Shanghai` + `tokio::sync::watch` 合并唤醒） | `GameClock`（`Interlocked.Read/Exchange` 偏移 + `TimeZoneInfo` `Asia/Shanghai` + `Channel` DropOldest 合并通知 + `IGameTimeListener`） | 常规调时禁止回退，Insight 重置清零偏移；物理时钟仅用于耗时监控、连接超时与跨服 1 分钟过期占位 |
| 日志与全链路追踪 | `tracing` + `tracing-appender` + `MsgLog` + `tokio::task_local! CALL_ORIGIN` | **`Serilog`**（`Serilog.Sinks.Console` + `Serilog.Sinks.File` 按天滚动至 `../logs/<processName>.log`）+ `MsgLog` 分类（`client_msg`/`http_msg`/`rpc_msg`/`actor_msg`）+ `AsyncLocal<string> CallOrigin` Enricher | 在 Actor 循环、HTTP 中间件、gRPC `x-source-origin` 与 `Cluster.Post*` 之间全自动透传调用源 |
| 节点内存巡检 | Linux `/proc/self/status` `VmRSS` + 容器内存上限 + CPU 核数 | `Process.GetCurrentProcess().WorkingSet64` + `GC.GetGCMemoryInfo().TotalAvailableMemoryBytes` + `Environment.ProcessorCount` | 精准反映容器 cgroup 内存上限与进程 RSS，完整填充 `DaemonNodeStatusAnswer` |
| CLI 参数与编译部署 | `clap` + Cargo Docker 构建 + `debian:bookworm-slim` 挂载二进制 | 轻量 CLI 解析（`--kind` / `--id`）+ Docker **`dotnet/sdk:8.0`** 构建（命名卷缓存 `/root/.nuget/packages`）+ **`dotnet/aspnet:8.0`** 挂载发布目录 `/data/gameserver/app` | 完整保留 `deploy/start.bat`（`--skip-build` / `--no-pause`）、`deploy/stop.bat` 与 `.env` 强校验体验 |

---

## 4. 仓库目录与 .NET 8 Solution（10 项目）规划

目录结构 1:1 对齐 `SimpleRustActor`，C# 命名遵循地道 .NET 规范（`PascalCase` 文件/目录/类/方法/属性，`camelCase` 参数与局部变量，`_camelCase` 私有字段，`I` 前缀接口），同时严格保留**单文件单核心类型**、**节点根目录唯一 `XxxStart.cs`**、**领域根唯一 `XxxService.cs`** 与 **Actor `Actor/` 目录三文件规范**。

```text
SimpleCSharpActor/
├── AGENTS.md                                      # 后续落地后的研发与编码规范（由本共识演进）
├── excel/                                         # Luban 4.11.0 策划配置表目录
│   ├── luban.conf                                 # server(cs-dotnet-json) / client(typescript-json) / all
│   ├── Defines/builtin.xml                        # 内置类型定义
│   ├── Excels/                                    # __tables__ / __beans__ / __enums__ / GlobalConfig / ShopConfig / RankConfig
│   ├── Tools/Luban/                               # 项目自包含 Luban 4.11.0（零绝对路径）
│   └── 导出配置.bat                                # 优先本机 dotnet 8，自动降级 Docker 导出双端配置
├── protobuf/                                      # 协议定义与前端静态导出脚本（100% 对齐 SimpleRustActor）
│   ├── client/
│   │   ├── msgId.proto                            # 仅含 enum MsgId（Req 奇数，Resp/Push 偶数）
│   │   ├── common.proto                           # ClientMsg / LoginType / HeadProfile / PlayerBrief / SectorInfo
│   │   ├── error.proto                            # 统一业务错误码 ErrorCode（无通用 MsgErrorPush）
│   │   ├── login.proto                            # 账号登录、1 服区服列表、角色登录、心跳、互踢/停服推送
│   │   ├── shop.proto                             # 商城列表、免费领豆/模拟购买与货架推送
│   │   ├── rank.proto                             # 积分排行榜与豆子排行榜
│   │   ├── chat.proto                             # 房间聊天（ChatRoom）历史、发送与推送
│   │   └── gomoku.proto                           # 五子棋匹配、落子、认输、求和、快照、结算与 72h 回放
│   ├── rpc/
│   │   ├── actor_internal.proto                   # Actor 内部邮箱消息（全部 Ask / Answer）
│   │   ├── daemon_rpc.proto                       # 集群运维服务（调时 / 节点巡检 / 配置热重载）
│   │   ├── game_rpc.proto                         # Game 节点 RPC（跨服互踢、转发下行 Push、终局结算回调）
│   │   ├── center_rpc.proto                       # Center 节点 RPC（匹配/取消、断线重连路由查询、房间路由登记/销毁）
│   │   └── gomoku_room_rpc.proto                  # Room 节点五子棋 RPC（建房、重连、离线、落子、认输、求和、房聊）
│   └── 导出协议.bat                                # 导出 protobuf/client/*.proto 为静态 TS/JS 至 client_vue/src/proto/
├── server/                                        # .NET 8 多项目 Solution（8 项目，Common 为唯一公共父工程）
│   ├── biz/
│   │   └── 01_SimpleCSharpActor框架与经典五子棋架构设计.md  # 本文档
│   ├── SimpleCSharpActor.sln                      # 解决方案入口
│   ├── Directory.Build.props                      # 统一 TargetFramework=net8.0、Nullable=enable、ImplicitUsings、编码告警策略
│   ├── Directory.Packages.props                   # 集中式 NuGet 包版本管理（Central Package Management）
│   ├── Common/                                    # [1] 唯一底层公共内核类库（CommonStart.cs 为根唯一启动入口）
│   │   ├── Common.csproj                          # 引用 Grpc.Tools 直接编译 ../../protobuf/{client,rpc}/*.proto
│   │   ├── CommonStart.cs                         # 10 步统一初始化 + 逆序优雅停机
│   │   ├── Actor/                                 # 组合式 Channel+Task Protobuf Actor 核心框架
│   │   ├── Cfg/                                   # Luban -c cs-dotnet-json 导出的强类型策划配置（Gen/ 与 Runtime/）
│   │   ├── Config/                                # ConfigLoader / NetConfig / Nacos/Mongo/Redis YAML
│   │   ├── Context/                               # NodeContext / NodeKind / NodeId / NodeInfo
│   │   ├── Db/                                    # MongoDB 独立集合文档（DbAccount/DbPlayer/DbGomokuReplay/DbGlobal）
│   │   │   └── Model/                             # 内嵌文档结构
│   │   ├── Di/                                    # DiContainer / InjectAttribute / ServiceOrder
│   │   ├── Http/                                  # Kestrel HTTP 服务端、IHttpController 注册器与日志/CORS 中间件
│   │   ├── Lifecycle/                             # ServiceLifecycle
│   │   ├── Log/                                   # Serilog 初始化、MsgLog 与 AsyncLocal CallOrigin
│   │   ├── Mongo/                                 # MongoClientWrapper / IDbDocument / DbCollection / Db / GlobalDb
│   │   ├── Nacos/                                 # NacosClient / NacosServiceDiscovery
│   │   ├── Net/                                   # Varint32Codec / CryptSession（RSA-1024 + AES-128-ECB/PKCS7）
│   │   ├── Proto/                                 # ClientMessageRegistry / ProtoHelper / ProtoJson
│   │   ├── Redis/                                 # RedisKeyDef / RedisManager
│   │   ├── Rpc/                                   # RpcServer / NodeSubscriber / Cluster / DaemonRpcImpl / Interceptors
│   │   ├── Service/                               # IService / IActorHandler
│   │   ├── Time/                                  # GameClock / IGameTimeListener
│   │   ├── Modules/
│   │   │   ├── Config/                            # ConfigService / ConfigManager / IConfigModule / GlobalConfigModule
│   │   │   ├── Event/                             # EventService / IEventData
│   │   │   ├── GameTime/                          # GameTimeService / GameTimeOffsetManager
│   │   │   ├── Id/                                # IdService / IdGroup / PlayerId
│   │   │   ├── Rank/                              # RankConfigModule / RankRedisManager
│   │   │   ├── Room/                              # RoomConfigModule
│   │   │   └── Shop/                              # ShopConfigModule
│   │   └── Resources/                             # EmbeddedResource 默认 conf/*.yml 与 config/json/*.json 兜底
│   ├── Portal/                                    # [2] Portal 入口服类库（根唯一 PortalStart.cs）
│   │   └── Modules/Game/                          # GameRouteService + Controller/(GameAddressController, HealthController)
│   ├── Game/                                      # [3] Game 接入与玩家逻辑服类库（根唯一 GameStart.cs）
│   │   ├── ClientMessage/                         # IPlayerRequestHandler / PlayerRequestRegistry
│   │   ├── Net/                                   # GameWsServer / GameClientConnection
│   │   ├── Rpc/                                   # GameRpcImpl
│   │   └── Modules/
│   │       ├── ActorHandler/                      # SessionActorHandler / AccountActorHandler / PlayerActorHandler
│   │       ├── Session/                           # SessionService / Actor/(3文件) / Manager/ / Handler/(HeartBeat, AccountLogin)
│   │       ├── Account/                           # AccountService / Actor/(3文件) / Manager/(AccountManager, AccountProtoManager) / Handler/(SectorList, PlayerLogin)
│   │       ├── Player/                            # PlayerService / Actor/(3文件) / Manager/(PlayerManager)
│   │       ├── Event/                             # PlayerLoginEvent / PlayerSyncModuleDataEvent / PlayerLoginAfterSyncEvent
│   │       ├── Shop/                              # ShopService / Manager/(ShopManager, ShopProtoManager) / Handler/(ShopList, ShopBuy)
│   │       ├── Rank/                              # RankService / Manager/(RankManager, RankProtoManager) / Handler/(RankList)
│   │       ├── Chat/                              # ChatService / Manager/(ChatManager, ChatProtoManager) / Handler/(ChatHistory, ChatSend)
│   │       └── Gomoku/                            # GomokuService / Manager/(Match, Play, Settle, Replay, Proto) / Handler/(8个)
│   ├── Center/                                    # [4] Center 匹配与路由服类库（根唯一 CenterStart.cs）
│   │   ├── Rpc/                                   # CenterRpcImpl
│   │   └── Modules/
│   │       ├── ActorHandler/                      # GomokuMatchActorHandler / GomokuRoomMgrActorHandler
│   │       ├── GomokuMatch/                       # GomokuMatchService / Actor/(3文件) / Manager/
│   │       └── GomokuRoomMgr/                     # GomokuRoomMgrService / Actor/(3文件) / Manager/(含 72h 过期清理)
│   ├── Room/                                      # [5] Room 五子棋对局服类库（根唯一 RoomStart.cs）
│   │   ├── Rpc/                                   # GomokuRoomRpcImpl
│   │   └── Modules/
│   │       ├── ActorHandler/                      # GomokuRoomActorHandler
│   │       └── Gomoku/                            # GomokuRoomService / Actor/(3文件) / Manager/ / Model/(GomokuBoard)
│   ├── Insight/                                   # [6] Insight 运维服类库（根唯一 InsightStart.cs）
│   │   └── Modules/
│   │       ├── Cluster/                           # ClusterInspectService + Controller/(ClusterNodesController, ReloadConfigController)
│   │       └── GameTime/                          # InsightTimeService + Controller/(GetTime, UpdateTime, ResetTime)
│   ├── Server/                                    # [7] 聚合统一可执行入口（Program.cs 解析 --kind / --id，注册 SIGTERM/SIGINT）
│   ├── Robot/                                     # [8] 独立加密 WS 8 大场景端到端验收机器人 CLI（不混入业务节点发布包）
│   └── insight_web/                               # Vue 3 + Vite + TypeScript 分布式时钟与集群巡检前端
├── client_vue/                                    # Vue 3 + Vite + TypeScript + Pinia 五子棋游戏客户端（联调基线）
└── deploy/                                        # 全 Docker 构建与 Compose 一键启停目录
    ├── docker-compose.yml                         # rnacos / mongodb / redis / center / room1-2 / game1-2 / portal / insight
    ├── .env.example & .env                        # 全镜像与宿主机端口配置（脚本强校验，零硬编码默认值）
    ├── etc/redis/redis.conf
    ├── data/gameserver/                           # 发布产物挂载目录（app/、robot/、config/json/、logs/）
    ├── start.bat                                  # Docker 编译发布 + 按序停服 + 四阶段起服与健康检查（--skip-build / --no-pause）
    └── stop.bat                                   # 按依赖逆序发送 SIGTERM 优雅停服
```

---

## 5. 五类节点拓扑、端口规则与通信链路

### 5.1 节点职责与端口自增规则（100% 对齐 `SimpleRustActor`）

同类型节点按 `--id=<N>`（默认 `1`）自动递增端口，确保客户端默认直连 `http://127.0.0.1:20000` 零改动兼容：
- 内部 gRPC 端口：`BaseRpcPort + Id - 1`
- 容器内对外监听端口：`BasePublicPort + Id - 1`
- Nacos 注册对外暴露端口：`BasePublicPort + PortOffset + Id - 1`

| `NodeKind` | 默认实例数 | 对外基准端口 | 内部 gRPC 基准端口 | 核心职责 | 承载业务 Actor |
| --- | --- | --- | --- | --- | --- |
| `portal` | 1 | HTTP `20000` | `21000` | 校验 `game`/`center`/`room` 就绪后，轮询返回可用 Game 的 `ip` 与 `port`（`GET /game`、`GET /health`） | 无 |
| `game` | 2（`game1`, `game2`） | WS `20100+` | `21200+` | 加密 WS 接入、账号原子占位与跨服互踢、1 服选服、玩家主档与 5 分钟脏存盘、商城每日限购、双榜查询、房间聊天与五子棋转发 | `SessionActor`、`AccountActor`、`PlayerActor` |
| `center` | 1 | — | `21300` | 五子棋 FIFO 双人匹配、轮询选 Room 建房、纯内存 `playerId -> (roomId, roomNodeId)` 房间路由、72h 过期棋谱定时/调时清理 | `GomokuMatchActor`、`GomokuRoomMgrActor` |
| `room` | 2（`room1`, `room2`） | — | `21400+` | 纯内存 15×15 五子棋状态机、落子/认输/求和、房间近 50 条聊天、离线不毁房与跨 Game 重连恢复、终局归档 `DbGomokuReplay` 并回调结算 | `GomokuRoomActor` |
| `insight` | 1 | HTTP `20900` | `21500` | 分布式逻辑时钟推进与重置（重置前先触发 Center 清理过期棋谱防复活）、全集群节点健康/内存巡检、全服 Luban 配置热重载 | 无 |

### 5.2 跨节点 Actor 调用拓扑

```mermaid
flowchart LR
    Client["Vue 3 / 多引擎玩家客户端<br/>(WS RSA/AES + varint32 + Protobuf)"]
    Portal["Portal 节点<br/>(HTTP :20000)"]
    Game["Game 节点 x2<br/>SessionActor -> AccountActor -> PlayerActor"]
    Center["Center 节点<br/>GomokuMatchActor / GomokuRoomMgrActor"]
    Room["Room 节点 x2<br/>GomokuRoomActor (GomokuBoard)"]
    Insight["Insight 节点<br/>(HTTP :20900) + insight_web"]
    Infra[("rnacos (:9848/:8848)<br/>MongoDB (:37017)<br/>Redis (:36379)")]

    Client -- "GET /game" --> Portal
    Client -- "WS /ws (RSA->AES)" --> Game
    Game -- "CenterRpc (匹配/取消/查路由)" --> Center
    Center -- "GomokuRoomRpc (建房)" --> Room
    Center -- "GameRpc (匹配成功推送)" --> Game
    Game -- "GomokuRoomRpc (落子/认输/求和/房聊/重连/离线)" --> Room
    Room -- "GameRpc (下行Push/终局结算)" --> Game
    Room -- "CenterRpc (销毁路由)" --> Center
    Insight -- "DaemonRpc (调时/巡检/热重载)" --> Game
    Insight -- "DaemonRpc" --> Center
    Insight -- "DaemonRpc" --> Room
    Game --- Infra
    Center --- Infra
    Room --- Infra
```

---

## 6. C# 组合式 Actor 框架与声明式 DI 容器详细设计

### 6.1 Actor 三文件规范与核心执行模型

每个业务领域的 Actor 在 `Modules/<领域>/Actor/` 下严格包含 3 个文件：
1. `XxxActor.cs`：仅定义 `public sealed class XxxActor : ActorContext<XxxActorId, XxxActorState>`（单一职责，仅保留标准构造函数，显式声明三者绑定关系，不承载 `IdOf` 等工厂方法）；
2. `XxxActorId.cs`：定义不可变 `readonly record struct`（或 `sealed record`）实现 `IActorId`（自带值语义 `Equals`/`GetHashCode` 与格式化输出；单例 Actor 提供 `Instance` 静态实例）；
3. `XxxActorState.cs`：实现 `IActorState`，存放该 Actor 独占的可变内存状态（禁止在外部持有引用修改）。

```text
任意调用方 (WS Connection / gRPC Impl / 其它 Actor / 后台定时任务)
        │  CallProtoAsync<TId, TState, TAsk, TAnswer>(actorId, ask)
        │  / PostProto<TId, TState, TAsk>(actorId, ask)
        ▼
  ActorManager ──► ActorGroup<TId, TState> (ConcurrentDictionary<TId, ActorHandle>)
                           │
               [自调用检测: AsyncLocal CurrentActorKey == (typeof(TId), actorId)?]
                           │  (若 CallProtoAsync 命中自身 -> 立即抛 InvalidOperationException 防死锁)
                           ▼
               Channel<Envelope>.Writer.TryWrite(envelope)  (Unbounded, SingleReader = true)
                           │
                           ▼
        Task.Run 常驻异步消费循环 (独占 ActorContext<TId, TState>)
         ├─ 绑定 AsyncLocal CallOrigin = "<processName>.<ActorId>" 与 CurrentActorKey
         ├─ await foreach (var env in reader.ReadAllAsync()) 严格串行消费每条消息
         ├─ 执行已注册的 async Handler(ctx, ask, spawning)，支持内部自由 await I/O
         ├─ 若 CallProtoAsync：通过 TaskCompletionSource.TrySetResult / TrySetException 回传
         ├─ 若 PostProto：异常记录错误日志，不中断 Actor 主循环
         └─ 若 ctx.IsClosing：跳出循环 -> 从 ConcurrentDictionary 移除自身
                             -> Complete Writer 并 drain 残留邮箱通知 ActorError.NotFound
                             -> 依次 await 执行注册的 OnClose 异步清理钩子
```

### 6.2 三种注册原语、链式绑定与启动期强校验

在各节点 `Modules/ActorHandler/XxxActorHandler.cs`（实现 `IActorHandler`）的 `RegisterHandlers(ActorManager manager)` 中通过 `manager.Serve<TId, TState>()` 链式绑定：

| 原语 | `AllowSpawn` | `AllowRequest` | 语义与典型场景 |
| --- | --- | --- | --- |
| `ProtoSpawn<TAsk, TAnswer>(handler)` | `true` | `false` | 仅创建新 Actor（已存在返回 `null`）；唯一允许携带 `initialState`（如 `SessionConnectedAsk` 绑定 WS 发送句柄、`GomokuRoomCreateAsk` 建房） |
| `ProtoRequest<TAsk, TAnswer>(handler)` | `false` | `true` | 仅发往已存在 Actor（不存在返回 `null`）；绝大多数业务操作使用此原语 |
| `ProtoRequestSpawn<TAsk, TAnswer>(handler)` | `true` | `true` | 不存在自动拉起、已存在直接复用，传入 `bool spawning`（如单例常驻 `GomokuMatchActor`、`GomokuRoomMgrActor`） |

**硬性安全与启动期校验**：
- 注册时反射断言 `typeof(TAsk).Name.EndsWith("Ask")` 与 `typeof(TAnswer).Name.EndsWith("Answer")`（无业务返回值统一使用 `ActorAnswer`）；
- 同组内同一 `TAsk` 禁止重复注册，重复直接抛异常阻断启动；
- `CallProtoAsync` 若目标不存在、已关闭或处于停服拒建状态，统一收敛返回 `null`（业务错误记录日志，不导致上游死等）；
- 跨层调用严格保持无环单向（`Game -> Center -> Room`），反向通知一律走 `PostProto` / `Cluster.Post*`。

### 6.3 声明式 `[Inject]` 容器与 `Handler -> Service -> Manager / ProtoManager` 分层

- **声明式 DI（`DiContainer`）**：
  - 定义 `[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)] public sealed class InjectAttribute : Attribute;`；
  - 各节点唯一入口 `XxxStart.RegisterBeans(DiContainer container)` 显式调用 `Provide` / `ProvideService` / `ProvideActorHandler` 注册全部单例（重复注册立即抛异常）；
  - `container.InjectAllAndValidate()` 扫描所有已注册 Bean（及 `PlayerRequestRegistry` 中的 17 个客户端 Handler）带有 `[Inject]` 的字段与属性，从容器按类型解析并赋值；若存在任何未注册依赖，一次性汇总全部缺失项并抛出异常阻断启动；
  - **原生支持循环依赖**（因为所有实例先构造入池，第二阶段统一反射填充字段引用），并在启动期校验全部 5 类节点的依赖图与 17 个客户端协议绑定完整性。
- **严格分层规范**：
  - `Handler`：17 个客户端上行协议处理器基于泛型 `IPlayerRequestHandler<TReq>`，**仅保留单行路由调用**到对应 `XxxService`；
  - `Service`：领域根唯一入口（实现 `IService`），承载对外编排与跨模块协调，方法短小清晰；
  - `Manager`：细粒度子领域逻辑（如五子棋拆分为 `GomokuMatchManager` / `GomokuPlayManager` / `GomokuSettleManager` / `GomokuReplayManager`）；
  - `ProtoManager`：所有 Protobuf 下行/响应消息构建统一收口至 `XxxProtoManager`，配合 `ClientMessageRegistry`（启动期扫描并建立 `IMessage` 类型到偶数 `MsgId` 的一一映射），实现 `playerService.PostToClient(state, resp)` 零手写 `MsgId`。

### 6.4 节点统一启动（10 步）与逆序优雅停机

与 `SimpleRustActor` 的 `CommonStart` 严格一致：
1. `NodeContext.InitIdentity(kind, nodeId)` + 初始化 `Serilog` 滚动文件（`../logs/<processName>.log`）与控制台日志；
2. `DiContainer.InjectAllAndValidate()` + `ServiceLifecycle.InitAsync()`：按 `ServiceOrder`（`ConfigService -> EventService -> Default`）执行全部 `IService.OnInitAsync()`（注册事件监听、强校验 `PlayerRequestRegistry` 全部奇数 `MsgId` 零重复零遗漏）；
3. `NacosClient.InitAsync()`：等待 `rnacos`（`:8848` / `:9848`）可达并建立 v2 gRPC 连接（每 5s 重试）；
4. `ConfigService.LoadAsync()` + 加载 `net.yml` → `NodeContext.InitNodeInfo(nodeInfo)`；
5. `MongoClientWrapper.InitAsync()` + `Db.StartAsync()`（初始化集合与索引）；
6. `RedisManager.InitAsync()`（校验 `RedisKeyDef` 去重）+ `GameTimeService.LoadOffsetAsync()`（恢复逻辑时钟偏移）；
7. `GlobalDb.LoadAsync()`（加载或首次写入全服分区码 `Code` 与首次开服时间 `FirstOpenAt`）；
8. `NacosServiceDiscovery.StartAsync()`（拉取全集群节点快照并订阅变更）；
9. `ServiceLifecycle.StartAsync()`：按序执行 `IService.OnAfterInitAsync()`（完成全部 `IActorHandler.RegisterHandlers()` 与后台定时任务注册）；
10. 启动各节点专属接入层（`RpcServer` / `GameWsServer` / `HttpServer`）→ `rpcServer.MarkReady()` → `NacosClient.RegisterCurrentNodeAsync()`。

**优雅停机（`PosixSignalRegistration` 捕获 `SIGTERM` / `SIGINT`）**：
摘除 Nacos 注册 → 停接入层并 `FinalizeProtoAsync` 通知在线玩家下线与强制存盘 → 排空并停止 `RpcServer`（上限 5s）→ 逆序执行 `IService.OnShutdownAsync()` → 释放出站 `GrpcChannel` 池、Redis、MongoDB、Nacos 连接并 `Log.CloseAndFlush()`。

---

## 7. 核心业务设计（完整经典五子棋闭环）

### 7.1 登录、1 服选服、跨服原子互踢与主档存盘

1. 客户端 `GET /game` 向 `Portal` 轮询获取健康 `Game` 的 `ip` 与 `port`，直连 `ws://{ip}:{port}/ws` 完成 RSA-1024 → AES-128-ECB 握手，以初始连接状态创建 `SessionActor`。
2. `MsgAccountLoginReq` 进入 `SessionActor` → 调用本机 `AccountService` 在 `AccountActor` 邮箱内执行 MongoDB 原子占位：
   - 本 `Game` 已存在 `AccountActor`：下发 `AccountLogoutPush(LogoutOtherLogin)` 踢掉旧会话并关闭旧连接，拒绝本次新登录返回 `AccountFailPush(LoginAlreadyLogin)`；
   - 本 `Game` 无 `AccountActor`：执行 `Db.DbAccount.FindOneNullAndUpdateAsync`；无文档则 `InsertAsync`；主键冲突则查 `OldGameNodeId` 经 `Cluster.CallGameAsync` 跨服 `KickAccount`（若旧节点失联且物理时间超 1 分钟，原子清理过期占位），并拒绝本次新登录返回 `LoginAlreadyLogin`。
3. 占位成功返回 `AccountLoginResp` → `MsgSectorListReq` 返回固定 1 服 → `MsgPlayerLoginReq(sectorId = 1)` 创建 `PlayerActor`，在 `PlayerActor` 邮箱内顺序发布 `PlayerLoginEvent` → `PlayerSyncModuleDataEvent`（同步商城货架等模块数据）→ `PlayerLoginAfterSyncEvent` → 下发 `PlayerLoginFinishPush`；并自动向 `Center.GomokuRoomMgrActor` 查询未结束对局，若存在则触发跨 Game 无感重连。
4. **主档存盘**：首次建档立即入库；在线期间 `PlayerActor` 每 5 分钟接收 `PlayerSaveProfileAsk` 检查脏标记写库；正常下线与优雅停服强制落盘后再释放账号占位。

### 7.2 经典 15×15 五子棋玩法、无锁经济守恒与跨服重连

- **棋盘与规则**：`15 × 15` 棋盘（`y * 15 + x`，`0..14`，由 `GlobalConfig.BoardSize` 驱动），随机分配黑白、黑棋先手、无禁手、无单步超时判负；横向/纵向/双斜向任意五连即胜，225 格满盘判和。
- **完整交互操作**：快速匹配 / 取消匹配、落子（`GomokuMoveReq`）、认输（`GomokuResignReq`）、发起求和（`GomokuDrawOfferReq`）、回应求和（`GomokuDrawRespondReq`）、房间聊天（`ChatSendReq` / `ChatHistoryReq`，仅 `ChatRoom` 频道，内存保留近 50 条）。
- **无锁豆子与积分守恒**（参数全部来自 `GlobalConfig.xlsx`）：
  - 新角色初始 `1000` 欢乐豆、`1000` 竞技积分；
  - 匹配前在 `PlayerActor` 邮箱内串行校验未排队/未在房且 `Beans >= 50`，先扣 `50` 豆再 `Cluster.CallCenterAsync` 入队（远端失败或超时原地全额回滚）；
  - 取消匹配或排队期断线时，仅当 `Center.GomokuMatchActor` 确认移出成功（`Removed == true`）后才在 `PlayerActor` 全额退还 `50` 豆，杜绝“既退豆又开房”竞态；
  - 开局后胜/负/和均不发豆不退入场豆；竞技积分胜 `+10`、负 `-10`（最低 `0`）、和棋不变；终局由 `Room` 异步回调双方 `Game` 完成结算（离线玩家直接原子更新 MongoDB 并刷新 Redis 排行榜兜底）。
- **纯内存房间与跨 Game 无感重连**：房间状态不落盘；任一方或双方断线均**不判负、不毁房**，仅推送 `GomokuPlayerStatusPush(online = false)`；重连进 1 服（即使路由到另一台 `Game` 节点）后，`PlayerActor` 向 `Room` 发送 `PlayerReconnect` 更新 `NewGameNodeId`，`GomokuRoomActor` 立即推送全量 `GomokuRoomSnapshotPush`（225 格棋盘、轮次、最后一手、待回应求和、近 50 条房聊）无缝续弈。

### 7.3 72 逻辑小时终局棋谱回放

- 建房时由 `IdService.NewGomokuReplayId()` 分配全局唯一不复用 ID；
- 每一步通过校验的落子、认输、发起/拒绝/同意求和记为 1 条回放步（五连/满盘随最后落子结束，断线与房聊不入棋谱）；
- 终局按 `GameClock` 上海逻辑时钟写入 `EndedAt` 与 `ExpireAt = EndedAt + 72h`，双方共用 1 份 `DbGomokuReplay` 文档；
- `GomokuReplayListReq` 返回本人近 72 逻辑小时摘要，`GomokuReplayPlayReq(replayId)` 二次校验归属与逻辑过期时间后返回完整动作序列（不暴露 `roomId`）；
- `Center` 定时清理过期文档；`Insight` 执行逻辑时钟重置清零前同步触发按回拨前逻辑时间彻底清理过期文档，防止回拨导致过期棋谱复活。

### 7.4 商城与双维度排行榜

- **商城（`ShopConfig.xlsx`）**：免费每日领 200 豆 + 模拟购豆档位，按 `Asia/Shanghai` 逻辑日期统计每日已购次数（时钟重置不清空已购记录），支持 Insight 一键 Luban 热重载即时生效。
- **双维度排行榜（`RankConfig.xlsx` + Redis ZSet）**：独立维护竞技积分榜（`RankScore`）与欢乐豆榜（`RankBeans`），按数值降序且通过高精度 score 编码保证同分先达者排前（重登不改变排名），客户端打开榜单时按需拉取 TopN 与本人排名。

---

## 8. 协议、存储、配置表、部署与编码硬性规范

### 8.1 Protobuf 协议清单与 17 个客户端上行 Handler 校验

- **协议复用与规范**：完整复刻 `protobuf/client/*.proto`（8 份）与 `protobuf/rpc/*.proto`（5 份），客户端请求 `Req` 奇数、响应 `Resp` / 推送 `Push` 偶数，无通用 `MsgErrorPush`；内部 RPC 与 Actor 邮箱消息严格遵循 `Ask / Answer` 后缀。
- **17 个客户端上行奇数 `MsgId` 清单**（`PlayerRequestRegistry` 启动期强校验零重复、零遗漏）：
  - 会话阶段（2）：`MsgHeartBeatReq(101)`、`MsgAccountLoginReq(103)`
  - 账号阶段（2）：`MsgSectorListReq(105)`、`MsgPlayerLoginReq(107)`
  - 商城（2）：`MsgShopListReq(801)`、`MsgShopBuyReq(803)`
  - 排行榜（1）：`MsgRankListReq(701)`
  - 房间聊天（2）：`MsgChatSendReq(401)`、`MsgChatHistoryReq(403)`
  - 五子棋（8）：`MsgGomokuMatchStartReq(201)`、`MsgGomokuMatchCancelReq(203)`、`MsgGomokuMoveReq(301)`、`MsgGomokuResignReq(303)`、`MsgGomokuDrawOfferReq(305)`、`MsgGomokuDrawRespondReq(307)`、`MsgGomokuReplayListReq(901)`、`MsgGomokuReplayPlayReq(903)`
- `protobuf/导出协议.bat` 零绝对路径一键导出 `client_vue/src/proto/` 静态 TS/JS 模块。

### 8.2 MongoDB 集合与 Redis Key 清单

| 存储 | 集合 / Key | 职责与核心索引 |
| --- | --- | --- |
| MongoDB | `Global`（`DbGlobal`，`_id = 1`） | 全服分区码 `Code`、首次开服时间 `FirstOpenAt`、原子发号序列 `Seq`（`Player` / `GomokuRoom` / `GomokuReplay`） |
| MongoDB | `Account`（`DbAccount`，`_id = accountId`） | 跨服原子登录占位（`GameNodeId`、`LoginAt`、`PlayerId`） |
| MongoDB | `Player`（`DbPlayer`，`_id = playerId`） | 玩家主档（昵称、头像、`Beans`、`Score`、五子棋胜负和战绩、商城每日限购记录、`LastModuleSyncDay`） |
| MongoDB | `GomokuReplay`（`DbGomokuReplay`，`_id = replayId`） | 72 逻辑小时棋谱回放（复合索引：`BlackPlayerId/EndedAt`、`WhitePlayerId/EndedAt`、`ExpireAt`） |
| Redis | `game:rank:meta`（`RankPlayerMetaHash`） | 排行榜玩家展示快照（昵称、头像） |
| Redis | `game:online:players`（`OnlinePlayerHash`） | 玩家当前在线 `gameNodeId` 映射 |
| Redis | `game:time_offset`（`GameTimeOffset`） | 分布式逻辑时钟偏移量持久化 |
| Redis | `game:lock:`（`Lock`） | 仅限 `GameTimeOffsetManager` 运维调时使用的 `SET NX EX` 锁 |
| Redis | 排行榜 ZSet Key | 由 `RankConfig.xlsx` 驱动（竞技积分榜 / 欢乐豆榜） |

### 8.3 策划表（Luban 4.11）清单

保留五子棋闭环所需 6 张表（`excel/Excels/`）：
- 元数据表：`__tables__.xlsx`、`__beans__.xlsx`、`__enums__.xlsx`
- 业务表：`GlobalConfig.xlsx`（竖表：棋盘尺寸、初始豆/积分、入场豆、胜负积分、回放保留小时等）、`ShopConfig.xlsx`（免费领豆与模拟购豆档位）、`RankConfig.xlsx`（积分榜与豆子榜定义）

### 8.4 全 Docker 构建、部署与脚本规范

1. **零绝对路径**：`excel/导出配置.bat`、`protobuf/导出协议.bat`、`deploy/start.bat`、`deploy/stop.bat` 全部基于 `%~dp0` 相对路径解析；
2. **Docker 化 .NET 8 构建与运行**：
   - `deploy/start.bat` 调用 Docker `dotnet/sdk:8.0` 构建容器（通过命名卷缓存 `/root/.nuget/packages` 加速增量恢复与编译），发布 `Server`（至 `deploy/data/gameserver/app/`）与 `Robot`（至 `deploy/data/gameserver/robot/`），并同步 `config/json/`；
   - `portal` / `game1-2` / `center` / `room1-2` / `insight` 共用 `dotnet/aspnet:8.0` 轻量运行时镜像挂载 `/data/gameserver`；
   - 按 `Stage 1: mongodb / redis / rnacos -> Stage 2: center -> Stage 3: room1-2 / game1-2 -> Stage 4: portal / insight` 四阶段有序起服与健康检查；支持 `--skip-build`、`--no-pause`；
   - `deploy/stop.bat` 按 `portal/insight -> game/room -> center -> infra` 逆序发送 `SIGTERM` 优雅停服；
   - `deploy/.env` 强校验全部镜像与宿主机端口变量，脚本与 `docker-compose.yml` 严禁写硬编码默认值。
3. **C# 编码与 Git 规范**：
   - 全部源码 UTF-8 无 BOM + LF 换行（`.bat` 允许 CRLF）；开启 `<Nullable>enable</Nullable>`；
   - 所有方法/构造函数/属性统一采用 **Java 风格 `{ ... }` 块体写法（显式 `return`）**，禁止表达式体 `=>` 成员（由 `server/.editorconfig` 约束）；
   - 所有 `ActorHandler`、`XxxStart` 注册单行独立语句并附带 `//功能：（来源 -> 目标）...` 中文注释，且 `ActorHandler` 严格只注入领域根 `XxxService`；
   - 严格禁止在异步链路中使用 `.Result` / `.Wait()` / `Task.WaitAll` 等同步阻塞；
   - `XxxService`、`XxxManager`、`XxxProtoManager`、`XxxRpcImpl`、Client Handler、Actor Handler 与 Controller 具备清晰中文注释；
   - Git 提交信息使用简洁中文（`新增：`、`修复：`、`优化：`、`重构：`、`文档：`）。

---

## 9. 拟定实施阶段与端到端验收标准（审核通过后推进）

### 9.1 实施阶段

1. **Phase 1：工程骨架、协议、配置表与构建链路**
   - 初始化 `server/SimpleCSharpActor.sln` 10 项目骨架、`Directory.Build.props` / `Directory.Packages.props`；
   - 同步 `protobuf/` 与 `excel/`，跑通 `excel/导出配置.bat`（验证 Luban `cs-dotnet-json` + `typescript-json`）与 `protobuf/导出协议.bat`；
   - 搭建 `deploy/` 基础设施与 `.NET 8` Docker 构建链路，验证空壳 `dotnet publish` 与 `rnacos`/`mongodb`/`redis` 启动。
2. **Phase 2：`Common` 核心框架基座与基础单测**
   - 实现 `NodeContext`、`DiContainer`（`[Inject]` + `IService` + `IActorHandler`）、组合式 `Channel+Task` Protobuf Actor 框架（含自调用死锁防呆）、`NacosClient`/`NacosServiceDiscovery`、`ConfigLoader` + Luban `ConfigService`/`ConfigManager`、`Mongo`/`Db`/`Redis`/`IdService`、`GameClock`、`EventService`、`Serilog` + `AsyncLocal CallOrigin`、`RpcServer`/`Cluster`/`DaemonRpcImpl`、Kestrel HTTP 封装与 WS `Varint32` + `RSA/AES` 编解码器；
   - 编写 Actor 并发/排空/自调用测试与 `CryptSession` 交叉加解密单测。
3. **Phase 3：五类业务节点与五子棋全闭环**
   - 实现 `Portal`、`Insight`、`Center`（`GomokuMatchActor` / `GomokuRoomMgrActor` / 过期棋谱清理）、`Room`（`GomokuRoomActor` / `GomokuBoard` / 房聊 / 重连 / 结算 / 棋谱归档）与 `Game`（`SessionActor` / `AccountActor` / `PlayerActor` / 商城 / 双榜 / 五子棋与房聊转发）；
   - 在节点启动期完成五类节点完整 DI 与 17 协议绑定校验。
4. **Phase 4：全栈端到端验收（`Robot` + `client_vue` + `insight_web`）**
   - 搭建 `client_vue/` 与 `server/insight_web/`，编写 C# `Robot` 加密 WS 验收 CLI，在 10 容器 Docker 集群下一次性跑通全部 **8 大验收场景**：
     1. Portal `/health` 就绪检查（`centerCount=1, roomCount=2, gameCount=2`）与双 Game 轮询寻址；
     2. 跨 Game MongoDB 原子账号占位与顶号互踢；
     3. 商城每日免费领豆、上海逻辑日限购校验与模拟购豆；
     4. 匹配预扣 50 豆与取消匹配全额退豆守恒；
     5. 跨 Game 双人匹配、房间聊天、跨 Game 断线不断负与重连恢复（棋盘 + 房聊）、求和拒绝、五子连珠终局结算；
     6. Redis ZSet 竞技积分榜与欢乐豆榜实时校验（含同分先达优先）；
     7. 72 逻辑小时历史棋谱列表与完整逐手回放；
     8. Insight 7 节点健康/内存巡检、全集群 Luban 热重载、逻辑时钟快进 73h 过期与重置清零防复活。
