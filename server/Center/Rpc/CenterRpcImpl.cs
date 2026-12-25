using Center.Modules.Auction;
using Center.Modules.Chat;
using Center.Modules.CrossMapRoute;
using Center.Modules.Friend;
using Center.Modules.Guild;
using Center.Modules.Mail;
using Center.Modules.Match;
using Center.Modules.Player;
using Center.Modules.Team;
using Center.Modules.WorldBoss;
using Common.Di;
using Grpc.Core;
using Rpc;

namespace Center.Rpc;

/*
功能：Center 全局有状态中枢 gRPC 服务实现（严格 1 操作 1 RPC，严禁跨层调用，仅委托各领域根 XxxService）。
*/
public sealed class CenterRpcImpl : CenterRpcService.CenterRpcServiceBase
{
    [Inject] private CenterPlayerMgrService _playerMgrService = null!;
    [Inject] private CrossMapRouteService _crossMapRouteService = null!;
    [Inject] private GuildService _guildService = null!;
    [Inject] private AuctionService _auctionService = null!;
    [Inject] private TeamService _teamService = null!;
    [Inject] private MatchService _matchService = null!;
    [Inject] private FriendService _friendService = null!;
    [Inject] private ChatService _chatService = null!;
    [Inject] private WorldBossService _worldBossService = null!;
    [Inject] private MailService _mailService = null!;

    // ==================== 在线路由索引 ====================
    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.CenterPlayerMgrActor）受理玩家上线路由注册 gRPC 请求，委托 CenterPlayerMgrService 投递 CenterPlayerMgrActor。
    */
    public override Task<CenterPlayerOnlineAnswer> PlayerOnline(CenterPlayerOnlineAsk request, ServerCallContext context)
    {
        return _playerMgrService.PlayerOnlineAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.CenterPlayerMgrActor）受理玩家在线状态增量更新 gRPC 请求，委托 CenterPlayerMgrService 投递 CenterPlayerMgrActor。
    */
    public override Task<CenterPlayerUpdateAnswer> PlayerUpdate(CenterPlayerUpdateAsk request, ServerCallContext context)
    {
        return _playerMgrService.PlayerUpdateAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.CenterPlayerMgrActor）受理玩家下线路由注销 gRPC 请求，委托 CenterPlayerMgrService 投递 CenterPlayerMgrActor。
    */
    public override Task<CenterPlayerOfflineAnswer> PlayerOffline(CenterPlayerOfflineAsk request, ServerCallContext context)
    {
        return _playerMgrService.PlayerOfflineAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.CenterPlayerMgrActor）受理在线角色路由查询 gRPC 请求，委托 CenterPlayerMgrService 投递 CenterPlayerMgrActor。
    */
    public override Task<CenterQueryOnlineRoleAnswer> QueryOnlineRole(CenterQueryOnlineRoleAsk request, ServerCallContext context)
    {
        return _playerMgrService.QueryOnlineRoleAsync(request);
    }

    // ==================== 跨服分线与动态副本路由 ====================
    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.CrossMapRouteActor）受理跨服公共大地图分线路由 gRPC 请求，委托 CrossMapRouteService 投递 CrossMapRouteActor。
    */
    public override Task<CenterRouteCrossMapAnswer> RouteCrossPublicMap(CenterRouteCrossMapAsk request, ServerCallContext context)
    {
        return _crossMapRouteService.RouteCrossPublicMapAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.CrossMapRouteActor）受理跨服公共图分线列表查询 gRPC 请求，委托 CrossMapRouteService 投递 CrossMapRouteActor。
    */
    public override Task<CenterQueryCrossLinesAnswer> QueryCrossMapLines(CenterQueryCrossLinesAsk request, ServerCallContext context)
    {
        return _crossMapRouteService.QueryCrossMapLinesAsync(request);
    }

    /*
    功能：（CrossGame.MapActor -> CenterRpcImpl -> Center.CrossMapRouteActor）受理跨服动态副本关闭上报 gRPC 请求，委托 CrossMapRouteService 投递 CrossMapRouteActor。
    */
    public override Task<CenterMapClosedAnswer> ReportDynamicMapClosed(CenterMapClosedAsk request, ServerCallContext context)
    {
        return _crossMapRouteService.ReportDynamicMapClosedAsync(request);
    }

    // ==================== 公会领域 ====================
    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.GuildMgrActor）受理查询本区服公会列表及本人所属公会 gRPC 请求，委托 GuildService 投递 GuildMgrActor。
    */
    public override Task<CenterGuildListAnswer> GuildList(CenterGuildListAsk request, ServerCallContext context)
    {
        return _guildService.GuildListAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.GuildMgrActor）受理跨服创建公会 gRPC 请求，委托 GuildService 投递 GuildMgrActor。
    */
    public override Task<CenterGuildCreateAnswer> GuildCreate(CenterGuildCreateAsk request, ServerCallContext context)
    {
        return _guildService.GuildCreateAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.GuildMgrActor）受理加入目标公会 gRPC 请求，委托 GuildService 投递 GuildMgrActor。
    */
    public override Task<CenterGuildJoinAnswer> GuildJoin(CenterGuildJoinAsk request, ServerCallContext context)
    {
        return _guildService.GuildJoinAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.GuildMgrActor）受理退出或解散公会 gRPC 请求，委托 GuildService 投递 GuildMgrActor。
    */
    public override Task<CenterGuildLeaveAnswer> GuildLeave(CenterGuildLeaveAsk request, ServerCallContext context)
    {
        return _guildService.GuildLeaveAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.GuildMgrActor）受理公会管理操作 gRPC 请求，委托 GuildService 投递 GuildMgrActor。
    */
    public override Task<CenterGuildManageAnswer> GuildManage(CenterGuildManageAsk request, ServerCallContext context)
    {
        return _guildService.GuildManageAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.GuildMgrActor）受理公会捐献 gRPC 请求，委托 GuildService 投递 GuildMgrActor。
    */
    public override Task<CenterGuildDonateAnswer> GuildDonate(CenterGuildDonateAsk request, ServerCallContext context)
    {
        return _guildService.GuildDonateAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.GuildMgrActor）受理公会科技升级 gRPC 请求，委托 GuildService 投递 GuildMgrActor。
    */
    public override Task<CenterGuildTechUpgradeAnswer> GuildTechUpgrade(CenterGuildTechUpgradeAsk request, ServerCallContext context)
    {
        return _guildService.GuildTechUpgradeAsync(request);
    }

    // ==================== 拍卖行领域 ====================
    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.AuctionActor）受理查询分区拍卖行列表 gRPC 请求，委托 AuctionService 投递对应区服 AuctionActor。
    */
    public override Task<CenterAuctionListAnswer> AuctionList(CenterAuctionListAsk request, ServerCallContext context)
    {
        return _auctionService.AuctionListAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.AuctionActor）受理拍卖行上架拍品 gRPC 请求，委托 AuctionService 投递对应区服 AuctionActor。
    */
    public override Task<CenterAuctionSellAnswer> AuctionSell(CenterAuctionSellAsk request, ServerCallContext context)
    {
        return _auctionService.AuctionSellAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.AuctionActor）受理拍卖行竞价或一口价购买 gRPC 请求，委托 AuctionService 投递对应区服 AuctionActor。
    */
    public override Task<CenterAuctionBidOrBuyAnswer> AuctionBidOrBuy(CenterAuctionBidOrBuyAsk request, ServerCallContext context)
    {
        return _auctionService.AuctionBidOrBuyAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.AuctionActor）受理拍卖行下架拍品 gRPC 请求，委托 AuctionService 投递对应区服 AuctionActor。
    */
    public override Task<CenterAuctionCancelAnswer> AuctionCancel(CenterAuctionCancelAsk request, ServerCallContext context)
    {
        return _auctionService.AuctionCancelAsync(request);
    }

    // ==================== 跨服组队领域 ====================
    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.TeamMgrActor）受理查询跨服组队列表与本人队伍 gRPC 请求，委托 TeamService 投递 TeamMgrActor。
    */
    public override Task<CenterTeamListAnswer> TeamList(CenterTeamListAsk request, ServerCallContext context)
    {
        return _teamService.TeamListAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.TeamMgrActor）受理创建跨服队伍 gRPC 请求，委托 TeamService 投递 TeamMgrActor。
    */
    public override Task<CenterTeamCreateAnswer> TeamCreate(CenterTeamCreateAsk request, ServerCallContext context)
    {
        return _teamService.TeamCreateAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.TeamMgrActor）受理加入目标跨服队伍 gRPC 请求，委托 TeamService 投递 TeamMgrActor。
    */
    public override Task<CenterTeamJoinAnswer> TeamJoin(CenterTeamJoinAsk request, ServerCallContext context)
    {
        return _teamService.TeamJoinAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.TeamMgrActor）受理离开当前跨服队伍 gRPC 请求，委托 TeamService 投递 TeamMgrActor。
    */
    public override Task<CenterTeamLeaveAnswer> TeamLeave(CenterTeamLeaveAsk request, ServerCallContext context)
    {
        return _teamService.TeamLeaveAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.TeamMgrActor）受理跨服队伍管理操作 gRPC 请求，委托 TeamService 投递 TeamMgrActor。
    */
    public override Task<CenterTeamManageAnswer> TeamManage(CenterTeamManageAsk request, ServerCallContext context)
    {
        return _teamService.TeamManageAsync(request);
    }

    // ==================== 跨服匹配领域 ====================
    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.MatchActor）受理发起跨服副本或竞技场匹配 gRPC 请求，委托 MatchService 投递 MatchActor。
    */
    public override Task<CenterMatchStartAnswer> MatchStart(CenterMatchStartAsk request, ServerCallContext context)
    {
        return _matchService.MatchStartAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.MatchActor）受理取消跨服匹配 gRPC 请求，委托 MatchService 投递 MatchActor。
    */
    public override Task<CenterMatchCancelAnswer> MatchCancel(CenterMatchCancelAsk request, ServerCallContext context)
    {
        return _matchService.MatchCancelAsync(request);
    }

    // ==================== 好友领域 ====================
    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.FriendActor）受理查询好友、申请与黑名单列表 gRPC 请求，委托 FriendService 投递 FriendActor。
    */
    public override Task<CenterFriendListAnswer> FriendList(CenterFriendListAsk request, ServerCallContext context)
    {
        return _friendService.FriendListAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.FriendActor）受理好友关系操作 gRPC 请求，委托 FriendService 投递 FriendActor。
    */
    public override Task<CenterFriendActionAnswer> FriendAction(CenterFriendActionAsk request, ServerCallContext context)
    {
        return _friendService.FriendActionAsync(request);
    }

    // ==================== 多频道聊天领域 ====================
    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.ChatActor）受理发送多频道聊天消息 gRPC 请求，委托 ChatService 投递 ChatActor。
    */
    public override Task<CenterChatSendAnswer> ChatSend(CenterChatSendAsk request, ServerCallContext context)
    {
        return _chatService.ChatSendAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.ChatActor）受理查询频道聊天历史记录 gRPC 请求，委托 ChatService 投递 ChatActor。
    */
    public override Task<CenterChatHistoryAnswer> ChatHistory(CenterChatHistoryAsk request, ServerCallContext context)
    {
        return _chatService.ChatHistoryAsync(request);
    }

    // ==================== 世界 Boss 领域 ====================
    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.WorldBossActor）受理查询世界 Boss 存活与排期列表 gRPC 请求，委托 WorldBossService 投递 WorldBossActor。
    */
    public override Task<CenterWorldBossListAnswer> WorldBossList(CenterWorldBossListAsk request, ServerCallContext context)
    {
        return _worldBossService.WorldBossListAsync(request);
    }

    /*
    功能：（Game/CrossGame.MapActor -> CenterRpcImpl -> Center.WorldBossActor）受理世界 Boss 击杀上报 gRPC 请求，委托 WorldBossService 投递 WorldBossActor。
    */
    public override Task<CenterWorldBossReportKilledAnswer> WorldBossReportKilled(CenterWorldBossReportKilledAsk request, ServerCallContext context)
    {
        return _worldBossService.WorldBossReportKilledAsync(request);
    }

    // ==================== 邮件领域 ====================
    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.MailActor）受理查询角色有效邮件列表 gRPC 请求，委托 MailService 投递 MailActor。
    */
    public override Task<CenterMailListAnswer> MailList(CenterMailListAsk request, ServerCallContext context)
    {
        return _mailService.MailListAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.MailActor）受理领取单封或全部邮件附件 gRPC 请求，委托 MailService 投递 MailActor。
    */
    public override Task<CenterMailClaimAnswer> MailClaim(CenterMailClaimAsk request, ServerCallContext context)
    {
        return _mailService.MailClaimAsync(request);
    }

    /*
    功能：（Game.PlayerActor -> CenterRpcImpl -> Center.MailActor）受理删除指定邮件或一键清理已领邮件 gRPC 请求，委托 MailService 投递 MailActor。
    */
    public override Task<CenterMailDeleteAnswer> MailDelete(CenterMailDeleteAsk request, ServerCallContext context)
    {
        return _mailService.MailDeleteAsync(request);
    }
}
