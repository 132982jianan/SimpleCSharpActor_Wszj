using Center.Modules.Match.Actor;
using Center.Modules.Match.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Match;

/*
功能：Center 跨服副本与竞技场匹配对外唯一服务入口，负责向 MatchActor 投递匹配消息及承接邮箱回调。
*/
public sealed class MatchService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private MatchManager _matchManager = null!;

    /*
    功能：（CenterRpcImpl -> Center.MatchActor）向 MatchActor 发起加入跨服匹配队列 CallProtoAsync 请求。
    */
    public async Task<CenterMatchStartAnswer> MatchStartAsync(CenterMatchStartAsk startAsk)
    {
        // 1. 投递开始匹配请求至 MatchActor 邮箱
        var answer = await _actorManager.CallProtoAsync<MatchActorId, MatchActorState, CenterMatchStartAsk, CenterMatchStartAnswer>(
            MatchActorId.Instance, startAsk);

        // 2. 兜底返回服务繁忙应答或排队结果
        return answer ?? new CenterMatchStartAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "匹配服务繁忙" };
    }

    /*
    功能：（CenterRpcImpl -> Center.MatchActor）向 MatchActor 发起取消跨服匹配 CallProtoAsync 请求。
    */
    public async Task<CenterMatchCancelAnswer> MatchCancelAsync(CenterMatchCancelAsk cancelAsk)
    {
        // 1. 投递取消匹配请求至 MatchActor 邮箱
        var answer = await _actorManager.CallProtoAsync<MatchActorId, MatchActorState, CenterMatchCancelAsk, CenterMatchCancelAnswer>(
            MatchActorId.Instance, cancelAsk);

        // 2. 兜底返回服务繁忙应答或取消结果
        return answer ?? new CenterMatchCancelAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "匹配服务繁忙" };
    }

    /*
    功能：（Center.MatchActor 邮箱内）受理加入匹配队列消息，委托 MatchManager 执行串行入队与满员撮合。
    */
    public Task<CenterMatchStartAnswer> HandleMatchStartAsync(MatchActor actor, CenterMatchStartAsk startAsk)
    {
        return _matchManager.HandleMatchStartAsync(actor, startAsk);
    }

    /*
    功能：（Center.MatchActor 邮箱内）受理取消匹配消息，委托 MatchManager 将角色移出对应匹配队列。
    */
    public Task<CenterMatchCancelAnswer> HandleMatchCancelAsync(MatchActor actor, CenterMatchCancelAsk cancelAsk)
    {
        return _matchManager.HandleMatchCancelAsync(actor, cancelAsk);
    }
}
