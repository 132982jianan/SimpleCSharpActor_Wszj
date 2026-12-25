using Center.Modules.Match.Actor;
using Center.Modules.Match.Manager;
using Common.Actor;
using Common.Di;
using Common.Service;
using Proto;
using Rpc;

namespace Center.Modules.Match;

/*
 功能：Center 跨服副本与竞技场匹配对外唯一服务入口，按队列键分片路由至各自独立的 MatchActor 实现多玩法并发撮合。
 */
public sealed class MatchService : IService
{
    [Inject] private ActorManager _actorManager = null!;
    [Inject] private MatchManager _matchManager = null!;

    /*
     功能：（CenterRpcImpl -> Center.MatchActor）原子占位角色排队状态并投递至对应玩法队列 MatchActor。
     */
    public async Task<CenterMatchStartAnswer> MatchStartAsync(CenterMatchStartAsk startAsk)
    {
        var request = startAsk.Req ?? new MatchStartReq();
        var (_, _, queueKey) = MatchManager.ResolveMatchQueue(request.MatchMode, request.DungeonId);
        if (!_matchManager.TryReserveRoleQueue(startAsk.RoleId, queueKey))
        {
            return new CenterMatchStartAnswer { Ok = false, ErrorCode = (int)ErrorCode.MatchAlreadyInQueue, Message = "已在匹配队列中" };
        }

        var answer = await _actorManager.CallProtoAsync<MatchActorId, MatchActorState, CenterMatchStartAsk, CenterMatchStartAnswer>(
            new MatchActorId(queueKey),
            startAsk);
        if (answer is null)
        {
            _matchManager.ReleaseRoleQueue(startAsk.RoleId, queueKey);
            return new CenterMatchStartAnswer { Ok = false, ErrorCode = (int)ErrorCode.ErrServerBusy, Message = "匹配服务繁忙" };
        }
        return answer;
    }

    /*
     功能：（CenterRpcImpl -> Center.MatchActor）定位角色所在匹配队列并向对应 MatchActor 发起取消匹配请求。
     */
    public async Task<CenterMatchCancelAnswer> MatchCancelAsync(CenterMatchCancelAsk cancelAsk)
    {
        var queueKey = _matchManager.TryGetRoleQueue(cancelAsk.RoleId);
        if (string.IsNullOrEmpty(queueKey))
        {
            return new CenterMatchCancelAnswer { Ok = false, ErrorCode = (int)ErrorCode.MatchNotInQueue, Message = "当前未在匹配队列中" };
        }

        var answer = await _actorManager.CallProtoAsync<MatchActorId, MatchActorState, CenterMatchCancelAsk, CenterMatchCancelAnswer>(
            new MatchActorId(queueKey),
            cancelAsk);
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
     功能：（Center.MatchActor 邮箱内）受理取消匹配消息，委托 MatchManager 将角色移出当前队列。
     */
    public Task<CenterMatchCancelAnswer> HandleMatchCancelAsync(MatchActor actor, CenterMatchCancelAsk cancelAsk)
    {
        return _matchManager.HandleMatchCancelAsync(actor, cancelAsk);
    }
}
