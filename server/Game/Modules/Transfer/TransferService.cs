using Common.Di;
using Common.Service;
using Game.Modules.Transfer.Manager;
using Game.Modules.Transfer.Model;
using Rpc;

namespace Game.Modules.Transfer;

/*
 功能：Transfer 领域对外唯一服务入口，负责封装跨服直连切服令牌登记、一次性消费与超时自愈清理定时任务。
 */
public sealed class TransferService : IService
{
    [Inject] private TransferManager _transferManager = null!;

    /*
     功能：（GameStart -> Game.TransferService -> Game.TransferManager）服务启动完成后拉起过期切服令牌自愈清理定时循环。
     */
    public Task OnAfterInitAsync()
    {
        _transferManager.StartCleanupTimer();
        return Task.CompletedTask;
    }

    /*
     功能：（GameStart -> Game.TransferService -> Game.TransferManager）停服阶段停止过期切服令牌清理循环。
     */
    public Task OnShutdownAsync()
    {
        _transferManager.StopCleanupTimer();
        return Task.CompletedTask;
    }

    /*
     功能：（远端 Game -> GameRpcImpl -> Game.TransferService -> Game.TransferManager）在目标节点登记待切入玩家上下文并签发一次性切服令牌。
     */
    public GamePrepareTransferInAnswer PrepareTransferIn(GamePrepareTransferInAsk prepareAsk)
    {
        return _transferManager.PrepareTransferIn(prepareAsk);
    }

    /*
     功能：（Game.SessionActor -> Game.TransferService -> Game.TransferManager）校验并原子消费客户端直连提交的切服令牌，返回待接管上下文。
     */
    public PendingTransferRecord? TryConsumeToken(string transferToken, long roleId)
    {
        return _transferManager.TryConsumeToken(transferToken, roleId);
    }
}
