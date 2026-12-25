# SimpleCSharpActor 研发与编码规范

本文件沉淀自 [01_SimpleCSharpActor框架与经典五子棋架构设计.md](server/biz/01_SimpleCSharpActor框架与经典五子棋架构设计.md) 与代码评审共识，所有新增或修改的 C# 服务端代码均须严格遵守：

## 1. 严格领域分层（严禁跨层调用）

- `ActorHandler`、`ClientHandler`、`RpcImpl`、`Controller` **仅允许注入并调用领域根 `XxxService`**，严禁绕过 `XxxService` 直接注入或调用内部 `XxxManager` / `XxxProtoManager`。
- 各节点启动类唯一为根目录 `XxxStart.cs`；各业务领域唯一对外服务入口为 `XxxService.cs`；所有下行 Protobuf 协议组装统一收口至 `XxxProtoManager.cs`。
- 严格遵循**单文件单核心类型**（17 个客户端上行 Handler 独立成 17 个文件，由 `PlayerRequestRegistry` 按泛型 `TReq` 类名自动推导 `MsgId`，Handler 内严禁手写 `MsgId` 属性）。
- `XxxActor.cs` 仅负责继承绑定 `Actor<XxxActorId, XxxActorState>` 与标准构造函数，不承载 `IdOf`/`Create` 等多余职责。

## 2. Java 风格块体写法（禁止表达式体）

- 所有方法、构造函数、属性、索引器与本地函数均采用标准 Java 风格 `{ ... }` 块体写法（带显式 `return`），禁止使用 `=>` 表达式体成员（已由 `server/.editorconfig` + `dotnet format style` 约束）。
- 示例：
  ```csharp
  public Task HandleAsync(PlayerActor playerActor, ShopBuyReq shopBuyReq)
  {
      return _shopService.HandleShopBuyAsync(playerActor, shopBuyReq);
  }
  ```

## 3. 单行独立注册与功能注释风格

- 所有 `ActorHandler`、`XxxStart` 注册均写成独立单行语句，禁止多行链式拼接，便于按需逐行注释开关功能代码。
- `XxxActorHandler` 统一按 `/*******************玩家请求*******************/` 与 `/*******************非玩家请求*******************/` 分区，每条注册上方必须带有 `//功能：（来源 -> 目标）...` 中文注释。

## 4. Actor 并发与异步安全

- 1 Actor = 1 常驻 `async Task` 循环 + `Channel<Envelope>`（`SingleReader = true`）；严禁在异步链路中使用 `.Result` / `.Wait()` / 阻塞 I/O。
- 严禁在 Actor 邮箱内使用 `ThreadLocal` / `[ThreadStatic]`，跨 `await` 上下文统一使用 `AsyncLocal<T>`（`CallOrigin`）。
- 严禁在 Actor 内 `CallProtoAsync` 自身（运行期由 `SelfCallDeadlock` 强校验拦截）。

## 5. 协议、配置与部署纪律

- 客户端请求 `Req` 奇数、`Resp`/`Push` 偶数，无通用 `MsgErrorPush`；新增奇数请求必须在 `GameStart` 绑定并在启动期通过 `PlayerRequestRegistry` 与 `DiContainer` 全量装配校验。
- 所有脚本零本机绝对路径；`deploy/.env` 强校验全部镜像与端口变量，严禁硬编码默认值。

## 6. 全称语义化 camelCase 命名规范（禁止晦涩缩写）

- 所有方法参数、局部变量与 Lambda 参数必须采用完整、表意清晰的小驼峰（camelCase）命名，贴合其类型或业务语义；严禁使用无语义单字母或晦涩缩写（如 `c1`/`c2`/`l1`/`p1`/`buf`/`ms`/`res`/`msg`/`cts`/`ctx`/`ans`/`id`/`n`/`r`/`e`/`dx`/`dy` 等）。
- 明确不需要使用的回调/元组参数统一使用 C# 丢弃符 `_`。
- 示例：
  ```csharp
  public Task HandleAsync(PlayerActor playerActor, GomokuReplayListReq gomokuReplayListReq)
  {
      return _gomokuService.HandleReplayListAsync(playerActor, gomokuReplayListReq);
  }
  ```
  局部变量与 Lambda 参数示例：`firstClient`、`receiveBuffer`、`memoryStream`、`receiveResult`、`clientMessage`、`cancellationTokenSource`、`actorManager`、`testActorId`、`shopItem => shopItem.PriceFen == 0`、`signalContext => { ... }`。
