# SimpleCSharpActor · 清风棋亭（.NET 8 分布式 Actor 版）

基于 **.NET 8 LTS (C# 12) + `Channel<Envelope>` + 常驻异步 `Task` 组合式 Actor 模型 + gRPC** 实现的分布式实时游戏服务端架构与经典 15×15 五子棋全栈实战项目（1:1 参考 `SimpleRustActor` 并 100% 兼容其 RSA/AES 加密 WebSocket 线协议）。

## 核心架构亮点

- **C# 等价“1 Actor = 1 虚拟线程”无栈协程并发内核**：
  - 每个活跃 Actor 独占 1 个常驻 `async Task` 消费循环 + `System.Threading.Channels.Channel<Envelope>`（`SingleReader = true`）邮箱，协作式调度于 .NET ThreadPool，不独占 OS 线程、单 Actor 状态严格串行零锁；
  - `AsyncLocal<T>` 透传全链路 `CallOrigin` 并在运行期自动拦截同 Actor 自调用死锁（`SelfCallDeadlock`）；
  - 完整对齐 `ProtoSpawn` / `ProtoRequest` / `ProtoRequestSpawn`、`CallProtoAsync` / `PostProto` / `BroadcastProto` / `FinalizeProtoAsync` 原语与停服邮箱排空。
- **自研声明式 `[Inject]` 容器与严格分层**：
  - 支持 Service 间循环依赖、启动期一次性反射注入与零缺失/零重复强校验；
  - 严格遵循 `Handler -> Service -> Manager / ProtoManager` 分层，启动期遍历 `enum MsgId` 强校验全部 17 个客户端奇数请求号零重复、零遗漏。
- **五类节点微服务集群与端口自增**：
  - `portal` (`:20000` / `:21000`)、`game1-2` (`:20100-20101` / `:21200-21201`)、`center` (`:21300`)、`room1-2` (`:21400-21401`)、`insight` (`:20900` / `:21500`)，共享统一入口 `Server.dll --kind=<kind> --id=<id>`，依托 `rnacos` 实现服务发现与水平扩展。
- **全链路加密长连接 + 显式 gRPC + 生产级五子棋闭环**：
  - 跨 Game MongoDB 原子账号占位与互踢（失联 1 分钟自动释放）；
  - 15×15 经典五子棋匹配预扣/取消全额退豆、纯内存断线不判负且支持跨 Game 无感重连、近 50 条房间聊天、求和/认输、72 逻辑小时棋谱回放；
  - 商城（按 `Asia/Shanghai` 逻辑日限购）、双维度 Redis ZSet 排行榜（同分先达优先）、分布式逻辑时钟调时/重置防复活与 Luban 4.11 `cs-dotnet-json` 热重载。

## 快速开始（全 Docker 一键构建与启动）

前置依赖：**Docker Desktop**（无需本机安装 .NET SDK），Node.js 20+（仅本地启动 Vue 前端时需要）。

### 1. 一键编译并拉起 10 容器集群

```bat
cd deploy
copy .env.example .env
start.bat
```

启动完成后可访问：
- Portal 健康检查：`http://127.0.0.1:20000/health`
- Insight 逻辑时钟：`http://127.0.0.1:20900/api/game-time`
- rnacos 控制台：`http://127.0.0.1:30848`

优雅停服（按 `portal/insight -> game/room -> center -> infra` 逆序 `SIGTERM` 刷盘退出）：
```bat
deploy\stop.bat
```

### 2. 运行独立加密 WS 8 场景验收机器人 CLI

```bat
docker run --rm --network deploy_default ^
  -v "%cd%\deploy\data\gameserver\robot:/robot" ^
  mcr.microsoft.com/dotnet/aspnet:8.0 ^
  dotnet /robot/Robot.dll --portal http://portal:20000 --insight http://insight:20900 ^
  --game1-ws ws://game1:20100/ws --game2-ws ws://game2:20101/ws
```

### 3. 启动 Vue 3 玩家客户端与运维控制台

```bash
# 玩家端（默认 :5173，打开两个浏览器窗口即可双人实时对弈）
cd client_vue && npm install && npm run dev

# 分布式运维控制台（默认 :5174）
cd server/insight_web && npm install && npm run dev
```

## 架构文档

- [01_SimpleCSharpActor框架与经典五子棋架构设计.md](server/biz/01_SimpleCSharpActor框架与经典五子棋架构设计.md)
