using System.Collections.Concurrent;
using Google.Protobuf;

namespace Common.Actor;

/*
 功能：针对单个 ActorGroup 的消息处理器注册构建器（支持强类型领域 Actor 子类，如 AccountActor / PlayerActor）。
 */
public sealed class ActorBinder<TActor, TId, TState>
    where TActor : Actor<TId, TState>
    where TId : notnull, IActorId
    where TState : class, IActorState
{
    private readonly ActorGroup<TId, TState> _actorGroup;

    internal ActorBinder(ActorGroup<TId, TState> actorGroup)
    {
        _actorGroup = actorGroup;
    }

    /*
     功能：（XxxActorHandler -> ActorGroup）注册仅创建新 Actor 的消息处理器（已存在返回 null；允许携带初始状态）。
     */
    public ActorBinder<TActor, TId, TState> ProtoSpawn<TAsk, TAnswer>(Func<TActor, TAsk, Task<TAnswer>> messageHandler)
        where TAsk : class, IMessage
        where TAnswer : class, IMessage
    {
        _actorGroup.RegisterHandler<TAsk, TAnswer>(true, false, (actor, askMessage, _) =>
        {
            return messageHandler((TActor)actor, askMessage);
        });
        return this;
    }

    /*
     功能：（XxxActorHandler -> ActorGroup）注册仅发往已存在 Actor 的消息处理器（目标不存在返回 null）。
     */
    public ActorBinder<TActor, TId, TState> ProtoRequest<TAsk, TAnswer>(Func<TActor, TAsk, Task<TAnswer>> messageHandler)
        where TAsk : class, IMessage
        where TAnswer : class, IMessage
    {
        _actorGroup.RegisterHandler<TAsk, TAnswer>(false, true, (actor, askMessage, _) =>
        {
            return messageHandler((TActor)actor, askMessage);
        });
        return this;
    }

    /*
     功能：（XxxActorHandler -> ActorGroup）注册不存在自动拉起、已存在直接复用的消息处理器（spawning 标识本次是否新建）。
     */
    public ActorBinder<TActor, TId, TState> ProtoRequestSpawn<TAsk, TAnswer>(Func<TActor, TAsk, bool, Task<TAnswer>> messageHandler)
        where TAsk : class, IMessage
        where TAnswer : class, IMessage
    {
        _actorGroup.RegisterHandler<TAsk, TAnswer>(true, true, (actor, askMessage, spawning) =>
        {
            return messageHandler((TActor)actor, askMessage, spawning);
        });
        return this;
    }
}

/*
 功能：全局组合式 Protobuf Actor 管理器（管理全进程所有 ActorGroup 注册、消息投递原语与活跃统计）。
 */
public sealed class ActorManager
{
    private readonly ConcurrentDictionary<Type, object> _groups = new();

    /*
     功能：（ActorManager 内部）按 ActorId 类型获取或懒创建对应 ActorGroup，并强校验 State 泛型一致性。
     */
    private ActorGroup<TId, TState> GetGroup<TId, TState>()
        where TId : notnull, IActorId
        where TState : class, IActorState
    {
        // 1. 按 TId 类型从并发字典获取或创建对应分组
        var groupObject = _groups.GetOrAdd(typeof(TId), static _ => new ActorGroup<TId, TState>());

        // 2. 校验 State 泛型类型匹配并返回强类型分组
        if (groupObject is ActorGroup<TId, TState> typedGroup)
        {
            return typedGroup;
        }
        throw new InvalidOperationException($"ActorGroup State 类型不匹配: Id={typeof(TId).Name}, State={typeof(TState).Name}");
    }

    /*
     功能：（XxxActorHandler -> ActorManager）绑定具体领域 Actor 子类工厂并返回消息注册器，显式建立 XxxActor <-> XxxActorId <-> XxxActorState 关系。
     */
    public ActorBinder<TActor, TId, TState> Serve<TActor, TId, TState>()
        where TActor : Actor<TId, TState>
        where TId : notnull, IActorId
        where TState : class, IActorState
    {
        // 1. 校验领域 Actor 子类是否存在标准构造函数 (TId, TState?)
        var constructorInfo = typeof(TActor).GetConstructor([typeof(TId), typeof(TState)])
            ?? throw new InvalidOperationException($"Actor 类型 {typeof(TActor).Name} 缺少标准构造函数 ({typeof(TId).Name}, {typeof(TState).Name}?)");

        // 2. 获取对应 ActorGroup 并注册强类型实例创建工厂
        var actorGroup = GetGroup<TId, TState>();
        actorGroup.SetActorFactory((actorId, actorState) =>
        {
            return (TActor)constructorInfo.Invoke([actorId, actorState]);
        });

        // 3. 返回绑定该分组的消息注册构建器
        return new ActorBinder<TActor, TId, TState>(actorGroup);
    }

    /*
     功能：（XxxActorHandler -> ActorManager）返回直接使用基类 Actor<TId, TState> 的消息注册器。
     */
    public ActorBinder<Actor<TId, TState>, TId, TState> Serve<TId, TState>()
        where TId : notnull, IActorId
        where TState : class, IActorState
    {
        return new ActorBinder<Actor<TId, TState>, TId, TState>(GetGroup<TId, TState>());
    }

    /*
     功能：（调用方 -> 目标 Actor）发起同步等待式 Ask/Answer 调用，内部经邮箱串行执行并回传应答（不存在或已关闭返回 null）。
     */
    public Task<TAnswer?> CallProtoAsync<TId, TState, TAsk, TAnswer>(TId actorId, TAsk askMessage)
        where TId : notnull, IActorId
        where TState : class, IActorState
        where TAsk : class, IMessage
        where TAnswer : class, IMessage
    {
        return GetGroup<TId, TState>().CallProtoAsync<TAsk, TAnswer>(actorId, askMessage);
    }

    /*
     功能：（调用方 -> 新建 Actor）携带初始状态创建目标 Actor 并同步等待首条 ProtoSpawn 应答。
     */
    public Task<TAnswer?> CallProtoWithInitialStateAsync<TId, TState, TAsk, TAnswer>(TId actorId, TAsk askMessage, TState initialState)
        where TId : notnull, IActorId
        where TState : class, IActorState
        where TAsk : class, IMessage
        where TAnswer : class, IMessage
    {
        return GetGroup<TId, TState>().CallProtoAsync<TAsk, TAnswer>(actorId, askMessage, initialState);
    }

    /*
     功能：（调用方 -> 目标 Actor）向目标 Actor 邮箱单向异步投递 Protobuf 消息，不等待回包。
     */
    public void PostProto<TId, TState, TAsk>(TId actorId, TAsk askMessage)
        where TId : notnull, IActorId
        where TState : class, IActorState
        where TAsk : class, IMessage
    {
        GetGroup<TId, TState>().PostProto(actorId, askMessage);
    }

    /*
     功能：（调用方 -> 新建 Actor）携带初始状态单向异步创建并投递首条 ProtoSpawn 消息。
     */
    public void PostProtoWithInitialState<TId, TState, TAsk>(TId actorId, TAsk askMessage, TState initialState)
        where TId : notnull, IActorId
        where TState : class, IActorState
        where TAsk : class, IMessage
    {
        GetGroup<TId, TState>().PostProto(actorId, askMessage, initialState);
    }

    /*
     功能：（调用方 -> 同组全部活跃 Actor）向指定 ActorGroup 内所有活跃 Actor 广播同一条 Protobuf 消息。
     */
    public void BroadcastProto<TId, TState, TAsk>(TAsk askMessage)
        where TId : notnull, IActorId
        where TState : class, IActorState
        where TAsk : class, IMessage<TAsk>
    {
        GetGroup<TId, TState>().BroadcastProto(askMessage);
    }

    /*
     功能：（停服流程 -> ActorGroup）优雅关闭整个 Actor 组：置拒建标志、广播停服消息并等待全部 Actor 排空退出。
     */
    public Task FinalizeProtoAsync<TId, TState, TAsk>(TAsk shutdownAsk)
        where TId : notnull, IActorId
        where TState : class, IActorState
        where TAsk : class, IMessage<TAsk>
    {
        return GetGroup<TId, TState>().FinalizeProtoAsync(shutdownAsk);
    }

    /*
     功能：（监控/业务查询 -> ActorManager）查询指定 ActorGroup 当前活跃 Actor 实例数量。
     */
    public int ActiveCount<TId, TState>()
        where TId : notnull, IActorId
        where TState : class, IActorState
    {
        return GetGroup<TId, TState>().ActiveCount;
    }

    /*
     功能：（巡检/诊断 -> ActorManager）采集当前进程全部已注册 ActorGroup 的活跃实例数量统计快照。
     */
    public Dictionary<string, int> SnapshotActiveGroupCounts()
    {
        // 1. 遍历全部已注册 ActorGroup 并读取各组 ActiveCount
        var groupCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var groupEntry in _groups)
        {
            var actorIdType = groupEntry.Key;
            var groupInstance = groupEntry.Value;
            var activeCountProperty = groupInstance.GetType().GetProperty("ActiveCount");
            var activeCount = activeCountProperty?.GetValue(groupInstance) is int countValue ? countValue : 0;

            // 2. 去掉 ActorId 类型名末尾 Id 后缀作为展示键写入统计表
            var actorName = actorIdType.Name.EndsWith("Id", StringComparison.Ordinal)
                ? actorIdType.Name[..^2]
                : actorIdType.Name;
            groupCounts[actorName] = activeCount;
        }
        return groupCounts;
    }
}
