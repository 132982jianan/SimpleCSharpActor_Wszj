using System.Net.Http.Json;
using System.Text.Json;
using Proto;
using Robot;

// 3D Action MMORPG 8 大核心场景全链路加密验收机器人 CLI
var portalUrl = "http://127.0.0.1:20000";
var insightUrl = "http://127.0.0.1:20900";
var game1WebSocketUrl = "ws://127.0.0.1:20100/ws";
var game2WebSocketUrl = "ws://127.0.0.1:20101/ws";
var cross1WebSocketUrl = "ws://127.0.0.1:20200/ws";

for (var argumentIndex = 0; argumentIndex < args.Length; argumentIndex++)
{
    if (args[argumentIndex] == "--portal" && argumentIndex + 1 < args.Length)
    {
        portalUrl = args[++argumentIndex].TrimEnd('/');
    }
    else if (args[argumentIndex] == "--insight" && argumentIndex + 1 < args.Length)
    {
        insightUrl = args[++argumentIndex].TrimEnd('/');
    }
    else if (args[argumentIndex] == "--game1-ws" && argumentIndex + 1 < args.Length)
    {
        game1WebSocketUrl = args[++argumentIndex];
    }
    else if (args[argumentIndex] == "--game2-ws" && argumentIndex + 1 < args.Length)
    {
        game2WebSocketUrl = args[++argumentIndex];
    }
    else if (args[argumentIndex] == "--cross1-ws" && argumentIndex + 1 < args.Length)
    {
        cross1WebSocketUrl = args[++argumentIndex];
    }
}

using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
var runTag = DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 100000;

void AssertTrue(bool condition, string failureMessage)
{
    if (!condition)
    {
        throw new Exception($"[ASSERT FAILED] {failureMessage}");
    }
}

string RewriteDockerWsUrl(string serverWsUrl)
{
    if (serverWsUrl.Contains(":20200"))
    {
        return cross1WebSocketUrl;
    }
    if (serverWsUrl.Contains(":20101"))
    {
        return game2WebSocketUrl;
    }
    if (serverWsUrl.Contains(":20100"))
    {
        return game1WebSocketUrl;
    }
    return serverWsUrl;
}

Console.WriteLine("======================================================================");
Console.WriteLine("  SimpleCSharpActor 3D Action MMORPG 8 大核心场景全链路验收 Robot");
Console.WriteLine($"  portal={portalUrl} | insight={insightUrl}");
Console.WriteLine($"  game1={game1WebSocketUrl} | game2={game2WebSocketUrl} | cross1={cross1WebSocketUrl}");
Console.WriteLine("======================================================================");

// ==================== 场景 1: Portal /health & /servers + 4 职业多角色管理 + 跨服互踢 ====================
Console.WriteLine("\n[1/8] 验收 Portal /health & /servers、4 职业多角色创删与跨节点原子顶号互踢...");
var healthElement = await httpClient.GetFromJsonAsync<JsonElement>($"{portalUrl}/health");
AssertTrue(healthElement.GetProperty("status").GetString() == "UP", "Portal /health status 必须为 UP");
AssertTrue(healthElement.GetProperty("centerCount").GetInt32() >= 1, "centerCount >= 1");
AssertTrue(healthElement.GetProperty("gameCount").GetInt32() >= 2, "normal gameCount >= 2");
AssertTrue(healthElement.GetProperty("crossGameCount").GetInt32() >= 1, "crossGameCount >= 1");
AssertTrue(healthElement.GetProperty("crossReady").GetBoolean(), "crossReady 必须为 true");

var serversElement = await httpClient.GetFromJsonAsync<JsonElement>($"{portalUrl}/servers");
AssertTrue(serversElement.GetProperty("servers").GetArrayLength() >= 2, "区服列表至少包含 2 个正常区服");

var kickAccountName = $"mmo_kick_{runTag}";
await using (var firstClient = new EncryptedWsClient())
{
    await firstClient.ConnectAsync(game1WebSocketUrl);
    await firstClient.SendAsync(MsgId.MsgAccountLoginReq, new AccountLoginReq
    {
        LoginType = LoginType.LoginDebug,
        LoginName = kickAccountName
    });
    var accResp = await firstClient.ExpectAsync(MsgId.MsgAccountLoginResp, AccountLoginResp.Parser);
    AssertTrue(accResp.Code == ErrorCode.ErrOk && accResp.SectorId == 1, "账号登录 game1 应落入 1 服");

    await firstClient.SendAsync(MsgId.MsgRoleRandomNameReq, new RoleRandomNameReq { Profession = 1 });
    var randomResp = await firstClient.ExpectAsync(MsgId.MsgRoleRandomNameResp, RoleRandomNameResp.Parser);
    AssertTrue(!string.IsNullOrWhiteSpace(randomResp.Name), "随机昵称不能为空");

    await firstClient.SendAsync(MsgId.MsgRoleCreateReq, new RoleCreateReq { Name = $"战士{runTag}", Profession = 1 });
    var createWarrior = await firstClient.ExpectAsync(MsgId.MsgRoleCreateResp, RoleCreateResp.Parser);
    AssertTrue(createWarrior.Code == ErrorCode.ErrOk && createWarrior.Role.Profession == 1, "创建战士角色失败");

    await firstClient.SendAsync(MsgId.MsgRoleCreateReq, new RoleCreateReq { Name = $"法师{runTag}", Profession = 2 });
    var createMage = await firstClient.ExpectAsync(MsgId.MsgRoleCreateResp, RoleCreateResp.Parser);
    AssertTrue(createMage.Code == ErrorCode.ErrOk && createMage.Role.Profession == 2, "创建法师角色失败");

    await firstClient.SendAsync(MsgId.MsgRoleDeleteReq, new RoleDeleteReq { RoleId = createMage.Role.RoleId });
    var deleteMage = await firstClient.ExpectAsync(MsgId.MsgRoleDeleteResp, RoleDeleteResp.Parser);
    AssertTrue(deleteMage.Code == ErrorCode.ErrOk, "删除法师角色失败");

    await firstClient.SendAsync(MsgId.MsgPlayerLoginReq, new PlayerLoginReq { RoleId = createWarrior.Role.RoleId });
    var playerLoginResp = await firstClient.ExpectAsync(MsgId.MsgPlayerLoginResp, PlayerLoginResp.Parser);
    AssertTrue(playerLoginResp.Code == ErrorCode.ErrOk && playerLoginResp.Role.Skills.Count >= 6, "战士角色进游戏并自带 6 个职业技能");

    await using (var secondClient = new EncryptedWsClient())
    {
        await secondClient.ConnectAsync(game2WebSocketUrl);
        await secondClient.SendAsync(MsgId.MsgAccountLoginReq, new AccountLoginReq
        {
            LoginType = LoginType.LoginDebug,
            LoginName = kickAccountName
        });
        var failPush = await secondClient.ExpectAsync(MsgId.MsgAccountFailPush, AccountFailPush.Parser);
        AssertTrue(failPush.Code == ErrorCode.LoginAlreadyLogin, $"跨服登录应返回 LoginAlreadyLogin，实际={failPush.Code}");
        var logoutPush = await firstClient.ExpectAsync(MsgId.MsgAccountLogoutPush, AccountLogoutPush.Parser);
        AssertTrue(logoutPush.Reason == LogoutReason.LogoutOtherLogin, $"旧连接应收到 LogoutOtherLogin，实际={logoutPush.Reason}");
    }

    await using var thirdClient = new EncryptedWsClient();
    await thirdClient.ConnectAsync(game2WebSocketUrl);
    await thirdClient.SendAsync(MsgId.MsgAccountLoginReq, new AccountLoginReq
    {
        LoginType = LoginType.LoginDebug,
        LoginName = kickAccountName
    });
    var accResp2 = await thirdClient.ExpectAsync(MsgId.MsgAccountLoginResp, AccountLoginResp.Parser);
    AssertTrue(accResp2.Code == ErrorCode.ErrOk && accResp2.SectorId == 2 && accResp2.Roles.Count == 0,
        "2 服登录应成功且与 1 服角色列表逻辑隔离");
}
Console.WriteLine("  [PASS] Portal 发现、4 职业多角色管理、单库多区服隔离与跨节点互踢通过");

// 主测试三账号（playerA 在 1 服，playerB 在 2 服，playerC 在 1 服协同测试）
await using var playerAClient = new EncryptedWsClient();
await using var playerBClient = new EncryptedWsClient();
await using var playerCClient = new EncryptedWsClient();

await playerAClient.ConnectAsync(game1WebSocketUrl);
await playerBClient.ConnectAsync(game2WebSocketUrl);
await playerCClient.ConnectAsync(game1WebSocketUrl);

var (_, loginA, _) = await playerAClient.LoginAndEnterRoleAsync($"mmo_a_{runTag}", $"苍穹剑圣{runTag}", profession: 1);
var (_, loginB, _) = await playerBClient.LoginAndEnterRoleAsync($"mmo_b_{runTag}", $"星辰魔导{runTag}", profession: 2);
var (_, loginC, _) = await playerCClient.LoginAndEnterRoleAsync($"mmo_c_{runTag}", $"暗影刺客{runTag}", profession: 3);

var roleIdA = loginA.Role.RoleId;
var roleIdB = loginB.Role.RoleId;
var roleIdC = loginC.Role.RoleId;

// ==================== 场景 2: 3D 进图、九宫格 AOI、3D 移动同步与分线查询 ====================
Console.WriteLine("\n[2/8] 验收 3D 进图首帧快照、九宫格 AOI 互见、3D 移动同步与分线列表...");
await playerAClient.SendAsync(MsgId.MsgMapEnterReq, new MapEnterReq());
var enterA = await playerAClient.ExpectAsync(MsgId.MsgMapEnterResp, MapEnterResp.Parser);
AssertTrue(enterA.Code == ErrorCode.ErrOk && enterA.MapId == 101 && enterA.Self is not null && enterA.Entities.Count > 0,
    "玩家 A 进入 101 晨曦主城应返回自身与场景实体");

await playerCClient.SendAsync(MsgId.MsgMapEnterReq, new MapEnterReq());
var enterC = await playerCClient.ExpectAsync(MsgId.MsgMapEnterResp, MapEnterResp.Parser);
AssertTrue(enterC.Code == ErrorCode.ErrOk && enterC.Entities.Any(entity => entity.EntityId == roleIdA),
    "同服玩家 C 进入 101 主城应通过九宫格 AOI 看到玩家 A");

var enterPushForA = await playerAClient.ExpectAsync(MsgId.MsgMapEntityEnterPush, MapEntityEnterPush.Parser);
AssertTrue(enterPushForA.Entities.Any(entity => entity.EntityId == roleIdC), "玩家 A 应收到玩家 C 的 AOI 进入推送");

await playerAClient.SendAsync(MsgId.MsgMapMoveReq, new MapMoveReq
{
    TargetPos = new Vector3Proto { X = enterA.Self!.Pos.X + 2f, Y = 0f, Z = enterA.Self.Pos.Z + 1f },
    Yaw = 1.2f,
    StopMove = false
});
var moveRespA = await playerAClient.ExpectAsync(MsgId.MsgMapMoveResp, MapMoveResp.Parser);
AssertTrue(moveRespA.Code == ErrorCode.ErrOk, "3D 移动同步应成功");

var movePushForC = await playerCClient.ExpectAsync(MsgId.MsgMapMovePush, MapMovePush.Parser);
AssertTrue(movePushForC.EntityId == roleIdA, "同视野玩家 C 应收到玩家 A 的 3D 移动广播");

await playerAClient.SendAsync(MsgId.MsgMapLineListReq, new MapLineListReq());
var lineListResp = await playerAClient.ExpectAsync(MsgId.MsgMapLineListResp, MapLineListResp.Parser);
AssertTrue(lineListResp.Code == ErrorCode.ErrOk && lineListResp.Lines.Count >= 1, "应查询到当前地图分线列表");

await playerBClient.SendAsync(MsgId.MsgMapEnterReq, new MapEnterReq());
var enterB = await playerBClient.ExpectAsync(MsgId.MsgMapEnterResp, MapEnterResp.Parser);
AssertTrue(enterB.Code == ErrorCode.ErrOk && enterB.MapId == 101, "2 服玩家 B 进图应成功");
Console.WriteLine($"  [PASS] 3D 场景进图、九宫格 AOI 互见、移动广播与分线查询通过 (entities={enterA.Entities.Count})");

// ==================== 场景 3: 4 层战斗引擎（连招技能、翻滚无敌帧、任务推进） ====================
Console.WriteLine("\n[3/8] 验收 4 层战斗引擎（野外切图、技能施法、翻滚无敌帧、任务对话与领奖）...");
await playerAClient.SendAsync(MsgId.MsgQuestTalkNpcReq, new QuestTalkNpcReq { NpcId = 101 });
var talkResp = await playerAClient.ExpectAsync(MsgId.MsgQuestTalkNpcResp, QuestTalkNpcResp.Parser);
AssertTrue(talkResp.Code == ErrorCode.ErrOk && talkResp.Updated.Count >= 1, "与 NPC 对话应推进主线任务");

await playerAClient.SendAsync(MsgId.MsgQuestClaimReq, new QuestClaimReq { QuestId = 1001 });
var claimQuestResp = await playerAClient.ExpectAsync(MsgId.MsgQuestClaimResp, QuestClaimResp.Parser);
AssertTrue(claimQuestResp.Code == ErrorCode.ErrOk && claimQuestResp.NextQuestId == 1002, "主线 1001 领奖应自动解锁 1002");

await playerAClient.SendAsync(MsgId.MsgMapChangeMapReq, new MapChangeMapReq { TargetMapId = 102 });
var changeWildResp = await playerAClient.ExpectAsync(MsgId.MsgMapChangeMapResp, MapChangeMapResp.Parser);
AssertTrue(changeWildResp.Code == ErrorCode.ErrOk, "切入野外地图 102 应成功");
_ = await playerAClient.ExpectAsync(MsgId.MsgMapSwitchPush, MapSwitchPush.Parser);

await playerAClient.SendAsync(MsgId.MsgMapEnterReq, new MapEnterReq());
var enterWild = await playerAClient.ExpectAsync(MsgId.MsgMapEnterResp, MapEnterResp.Parser);
AssertTrue(enterWild.Code == ErrorCode.ErrOk && enterWild.MapId == 102, "进入野外地图 102 快照成功");

var firstMonster = enterWild.Entities.FirstOrDefault(entity => entity.EntityType == (int)MapEntityType.EntityMonster);
AssertTrue(firstMonster is not null, "野外地图 102 必须刷新有怪物实体");

await playerAClient.SendAsync(MsgId.MsgMapDodgeRollReq, new MapDodgeRollReq { Yaw = 0f });
var dodgeResp = await playerAClient.ExpectAsync(MsgId.MsgMapDodgeRollResp, MapDodgeRollResp.Parser);
AssertTrue(dodgeResp.Code == ErrorCode.ErrOk && dodgeResp.EndPos is not null, "动作翻滚闪避应成功返回落点");

// 使用 GM 在脚下刷出一只训练怪并立刻施法（避免远程走路途中受野外怪主动仇恨干扰）
await playerAClient.SendAsync(MsgId.MsgGmCommandReq, new GmCommandReq { CommandLine = "spawn 1001" });
_ = await playerAClient.ExpectAsync(MsgId.MsgGmCommandResp, GmCommandResp.Parser);
var spawnedEnterPush = await playerAClient.ExpectAsync(MsgId.MsgMapEntityEnterPush, MapEntityEnterPush.Parser);
var spawnedMonster = spawnedEnterPush.Entities.FirstOrDefault(entity => entity.EntityType == (int)MapEntityType.EntityMonster) ?? firstMonster!;

playerAClient.DrainPending();
await playerAClient.SendAsync(MsgId.MsgMapUseSkillReq, new MapUseSkillReq
{
    SkillId = 1001,
    TargetEntityId = spawnedMonster.EntityId,
    CastPos = spawnedMonster.Pos,
    CastYaw = 0f
});
var skillResp = await playerAClient.ExpectAsync(MsgId.MsgMapUseSkillResp, MapUseSkillResp.Parser);
AssertTrue(skillResp.Code == ErrorCode.ErrOk, $"释放战士普攻技能 1001 应成功，实际={skillResp.Code}");
MapSkillCastPush skillCastPush;
while (true)
{
    skillCastPush = await playerAClient.ExpectAsync(MsgId.MsgMapSkillCastPush, MapSkillCastPush.Parser);
    if (skillCastPush.CasterEntityId == roleIdA)
    {
        break;
    }
}
AssertTrue(skillCastPush.Hits.Count >= 1 && skillCastPush.Hits[0].Damage > 0, $"技能应命中怪物并造成正数伤害，实际 hits={skillCastPush.Hits.Count}");
Console.WriteLine($"  [PASS] 4 层战斗引擎（翻滚闪避、技能伤害={skillCastPush.Hits[0].Damage}、主线推进）通过");

// ==================== 场景 4: 单 MongoDB 零快照极简直连跨服（1服 A + 2服 B -> Cross101 201 会合 -> 返回各自原服） ====================
Console.WriteLine("\n[4/8] 验收单 MongoDB 极简直连跨服（1服 A 与 2服 B 跨服至 Cross101 201 会合，再各自返回原服）...");
await playerAClient.SendAsync(MsgId.MsgMapChangeMapReq, new MapChangeMapReq { TargetMapId = 201 });
var changeCrossA = await playerAClient.ExpectAsync(MsgId.MsgMapChangeMapResp, MapChangeMapResp.Parser);
AssertTrue(changeCrossA.Code == ErrorCode.ErrOk && changeCrossA.CrossTransfer, "1 服玩家 A 切往 201 应触发跨服直连");
var transferPushA = await playerAClient.ExpectAsync(MsgId.MsgCrossTransferPush, CrossTransferPush.Parser);
AssertTrue(transferPushA.IsCross && transferPushA.TargetMapId == 201, "玩家 A 应收到目标跨服 201 的 CrossTransferPush");

await playerBClient.SendAsync(MsgId.MsgMapChangeMapReq, new MapChangeMapReq { TargetMapId = 201 });
var changeCrossB = await playerBClient.ExpectAsync(MsgId.MsgMapChangeMapResp, MapChangeMapResp.Parser);
AssertTrue(changeCrossB.Code == ErrorCode.ErrOk && changeCrossB.CrossTransfer, "2 服玩家 B 切往 201 应触发跨服直连");
var transferPushB = await playerBClient.ExpectAsync(MsgId.MsgCrossTransferPush, CrossTransferPush.Parser);
AssertTrue(transferPushB.IsCross && transferPushB.TargetMapId == 201, "玩家 B 应收到目标跨服 201 的 CrossTransferPush");

var (transferRespA, enterCrossA) = await playerAClient.ExecuteCrossTransferAsync(transferPushA, RewriteDockerWsUrl);
AssertTrue(transferRespA.Code == ErrorCode.ErrOk && transferRespA.IsCrossServer && enterCrossA.MapId == 201,
    "玩家 A 直连跨服 Cross101 并进入 201 成功");

var (transferRespB, enterCrossB) = await playerBClient.ExecuteCrossTransferAsync(transferPushB, RewriteDockerWsUrl);
AssertTrue(transferRespB.Code == ErrorCode.ErrOk && transferRespB.IsCrossServer && enterCrossB.MapId == 201,
    "玩家 B 直连跨服 Cross101 并进入 201 成功");
AssertTrue(enterCrossB.Entities.Any(entity => entity.EntityId == roleIdA),
    "跨服荒原 201 中 2 服玩家 B 应通过九宫格 AOI 看到来自 1 服的玩家 A！");

// 跨服节点上直连 Center 访问本区公会系统
await playerAClient.SendAsync(MsgId.MsgGuildListReq, new GuildListReq());
var crossGuildList = await playerAClient.ExpectAsync(MsgId.MsgGuildListResp, GuildListResp.Parser);
AssertTrue(crossGuildList.Code == ErrorCode.ErrOk, "玩家在跨服节点上依然可以直连 Center 访问本区公会系统");

// 双方各自返回原服 101 晨曦主城
await playerAClient.SendAsync(MsgId.MsgMapChangeMapReq, new MapChangeMapReq { TargetMapId = 101 });
_ = await playerAClient.ExpectAsync(MsgId.MsgMapChangeMapResp, MapChangeMapResp.Parser);
var returnPushA = await playerAClient.ExpectAsync(MsgId.MsgCrossTransferPush, CrossTransferPush.Parser);
AssertTrue(!returnPushA.IsCross && returnPushA.TargetNodeId == 1, "玩家 A 应自动返回 1 服");
var (homeRespA, enterHomeA) = await playerAClient.ExecuteCrossTransferAsync(returnPushA, RewriteDockerWsUrl);
AssertTrue(homeRespA.Code == ErrorCode.ErrOk && !homeRespA.IsCrossServer && enterHomeA.MapId == 101, "玩家 A 返回 1 服成功");

await playerBClient.SendAsync(MsgId.MsgMapChangeMapReq, new MapChangeMapReq { TargetMapId = 101 });
_ = await playerBClient.ExpectAsync(MsgId.MsgMapChangeMapResp, MapChangeMapResp.Parser);
var returnPushB = await playerBClient.ExpectAsync(MsgId.MsgCrossTransferPush, CrossTransferPush.Parser);
AssertTrue(!returnPushB.IsCross && returnPushB.TargetNodeId == 2, "玩家 B 应自动返回 2 服");
var (homeRespB, enterHomeB) = await playerBClient.ExecuteCrossTransferAsync(returnPushB, RewriteDockerWsUrl);
AssertTrue(homeRespB.Code == ErrorCode.ErrOk && !homeRespB.IsCrossServer && enterHomeB.MapId == 101, "玩家 B 返回 2 服成功");
Console.WriteLine("  [PASS] 单 MongoDB 零快照极简直连跨服与回服全链路通过！");

// ==================== 场景 5: 单人副本、无尽爬塔、世界 Boss 与跨服竞技场 1v1 匹配 ====================
Console.WriteLine("\n[5/8] 验收单人副本、无尽爬塔、世界 Boss 列表与跨服竞技场 1v1 匹配...");
await playerAClient.SendAsync(MsgId.MsgDungeonEnterReq, new DungeonEnterReq { DungeonId = 1 });
var dungeonEnterResp = await playerAClient.ExpectAsync(MsgId.MsgDungeonEnterResp, DungeonEnterResp.Parser);
AssertTrue(dungeonEnterResp.Code == ErrorCode.ErrOk, "进入单人副本 1 应成功");
_ = await playerAClient.ExpectAsync(MsgId.MsgMapSwitchPush, MapSwitchPush.Parser);
await playerAClient.SendAsync(MsgId.MsgMapEnterReq, new MapEnterReq());
var enterDungeon = await playerAClient.ExpectAsync(MsgId.MsgMapEnterResp, MapEnterResp.Parser);
AssertTrue(enterDungeon.Code == ErrorCode.ErrOk && enterDungeon.MapId == 301, "单人副本 1 (mapId=301) 快照加载成功");

await playerAClient.SendAsync(MsgId.MsgDungeonLeaveReq, new DungeonLeaveReq());
var dungeonLeaveResp = await playerAClient.ExpectAsync(MsgId.MsgDungeonLeaveResp, DungeonLeaveResp.Parser);
AssertTrue(dungeonLeaveResp.Code == ErrorCode.ErrOk, "离开副本返回主城应成功");
_ = await playerAClient.ExpectAsync(MsgId.MsgMapSwitchPush, MapSwitchPush.Parser);
await playerAClient.SendAsync(MsgId.MsgMapEnterReq, new MapEnterReq());
_ = await playerAClient.ExpectAsync(MsgId.MsgMapEnterResp, MapEnterResp.Parser);

await playerAClient.SendAsync(MsgId.MsgTowerActionReq, new TowerActionReq { ActionType = 1, TargetFloor = 1 });
var towerResp = await playerAClient.ExpectAsync(MsgId.MsgTowerActionResp, TowerActionResp.Parser);
AssertTrue(towerResp.Code == ErrorCode.ErrOk, "发起无尽爬塔挑战应成功");
_ = await playerAClient.ExpectAsync(MsgId.MsgMapSwitchPush, MapSwitchPush.Parser);
await playerAClient.SendAsync(MsgId.MsgDungeonLeaveReq, new DungeonLeaveReq());
_ = await playerAClient.ExpectAsync(MsgId.MsgDungeonLeaveResp, DungeonLeaveResp.Parser);
_ = await playerAClient.ExpectAsync(MsgId.MsgMapSwitchPush, MapSwitchPush.Parser);
await playerAClient.SendAsync(MsgId.MsgMapEnterReq, new MapEnterReq());
_ = await playerAClient.ExpectAsync(MsgId.MsgMapEnterResp, MapEnterResp.Parser);

await playerAClient.SendAsync(MsgId.MsgWorldBossListReq, new WorldBossListReq());
var bossListResp = await playerAClient.ExpectAsync(MsgId.MsgWorldBossListResp, WorldBossListResp.Parser);
AssertTrue(bossListResp.Code == ErrorCode.ErrOk && bossListResp.Bosses.Count >= 2, "世界 Boss 列表应返回 2 只 Boss");

// 跨服 1v1 竞技场匹配（1服 A 与 2服 B 同时入队 -> Center.MatchActor 配对 -> 跨服直连 Cross101 竞技场！）
await playerAClient.SendAsync(MsgId.MsgMatchStartReq, new MatchStartReq { MatchMode = (int)MatchMode.Arena1V1 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgMatchStartResp, MatchStartResp.Parser)).Code == ErrorCode.ErrOk, "A 竞技场匹配入队成功");

await playerBClient.SendAsync(MsgId.MsgMatchStartReq, new MatchStartReq { MatchMode = (int)MatchMode.Arena1V1 });
AssertTrue((await playerBClient.ExpectAsync(MsgId.MsgMatchStartResp, MatchStartResp.Parser)).Code == ErrorCode.ErrOk, "B 竞技场匹配入队成功");

var matchPushA = await playerAClient.ExpectAsync(MsgId.MsgMatchSuccessPush, MatchSuccessPush.Parser);
var matchPushB = await playerBClient.ExpectAsync(MsgId.MsgMatchSuccessPush, MatchSuccessPush.Parser);
AssertTrue(matchPushA.MapInstanceId == matchPushB.MapInstanceId && matchPushA.MapInstanceId > 0, "A/B 应匹配进入同一跨服竞技场实例");

var arenaTransferA = await playerAClient.ExpectAsync(MsgId.MsgCrossTransferPush, CrossTransferPush.Parser);
var arenaTransferB = await playerBClient.ExpectAsync(MsgId.MsgCrossTransferPush, CrossTransferPush.Parser);
var (_, arenaEnterA) = await playerAClient.ExecuteCrossTransferAsync(arenaTransferA, RewriteDockerWsUrl);
var (_, arenaEnterB) = await playerBClient.ExecuteCrossTransferAsync(arenaTransferB, RewriteDockerWsUrl);
AssertTrue(arenaEnterA.MapId == 304 && arenaEnterB.MapId == 304, "双方均已直连进入跨服竞技场 304");

// 离场返回各自本服
await playerAClient.SendAsync(MsgId.MsgMapChangeMapReq, new MapChangeMapReq { TargetMapId = 101 });
_ = await playerAClient.ExpectAsync(MsgId.MsgMapChangeMapResp, MapChangeMapResp.Parser);
var backA = await playerAClient.ExpectAsync(MsgId.MsgCrossTransferPush, CrossTransferPush.Parser);
_ = await playerAClient.ExecuteCrossTransferAsync(backA, RewriteDockerWsUrl);

await playerBClient.SendAsync(MsgId.MsgMapChangeMapReq, new MapChangeMapReq { TargetMapId = 101 });
_ = await playerBClient.ExpectAsync(MsgId.MsgMapChangeMapResp, MapChangeMapResp.Parser);
var backB = await playerBClient.ExpectAsync(MsgId.MsgCrossTransferPush, CrossTransferPush.Parser);
_ = await playerBClient.ExecuteCrossTransferAsync(backB, RewriteDockerWsUrl);
Console.WriteLine($"  [PASS] 单人副本、无尽爬塔、世界 Boss({bossListResp.Bosses.Count}) 与跨服 1v1 竞技场匹配全链路通过");

// ==================== 场景 6: 分类 GM + 技能天赋 + 背包/装备强化精炼宝石 + 7 大养成系统 ====================
Console.WriteLine("\n[6/8] 验收分类 GM、技能天赋、背包/装备强化精炼宝石与 7 大养成系统...");
await playerAClient.SendAsync(MsgId.MsgGmListReq, new GmListReq());
var gmListResp = await playerAClient.ExpectAsync(MsgId.MsgGmListResp, GmListResp.Parser);
AssertTrue(gmListResp.Code == ErrorCode.ErrOk && gmListResp.Commands.Count >= 8, "分类 GM 清单应返回完整命令目录");

foreach (var commandLine in new[]
{
    "addcurrency 1 100000",
    "addcurrency 3 5000",
    "additem 3001 1",
    "additem 2001 50",
    "additem 2002 20",
    "additem 2003 10",
    "additem 2004 20",
    "additem 2005 20",
    "additem 2006 20",
    "additem 2101 5",
    "addexp 2000"
})
{
    await playerAClient.SendAsync(MsgId.MsgGmCommandReq, new GmCommandReq { CommandLine = commandLine });
    var gmResp = await playerAClient.ExpectAsync(MsgId.MsgGmCommandResp, GmCommandResp.Parser);
    AssertTrue(gmResp.Code == ErrorCode.ErrOk, $"GM 指令 `{commandLine}` 应执行成功");
}

await playerAClient.SendAsync(MsgId.MsgSkillUpgradeReq, new SkillUpgradeReq { SkillId = 1001 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgSkillUpgradeResp, SkillUpgradeResp.Parser)).Code == ErrorCode.ErrOk, "技能升级应成功");
await playerAClient.SendAsync(MsgId.MsgTalentAllocateReq, new TalentAllocateReq { TalentId = 101 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgTalentAllocateResp, TalentAllocateResp.Parser)).Code == ErrorCode.ErrOk, "天赋加点应成功");
await playerAClient.SendAsync(MsgId.MsgTalentResetReq, new TalentResetReq());
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgTalentResetResp, TalentResetResp.Parser)).Code == ErrorCode.ErrOk, "天赋洗点应成功");

await playerAClient.SendAsync(MsgId.MsgBagSortReq, new BagSortReq());
var bagSortResp = await playerAClient.ExpectAsync(MsgId.MsgBagSortResp, BagSortResp.Parser);
var weaponItem = bagSortResp.Items.FirstOrDefault(item => item.ItemId == 3001);
var gemItem = bagSortResp.Items.FirstOrDefault(item => item.ItemId == 2101);
AssertTrue(weaponItem is not null && gemItem is not null, "背包中应存在 GM 发放的武器 3001 与攻击宝石 2101");

await playerAClient.SendAsync(MsgId.MsgEquipWearReq, new EquipWearReq { ItemUid = weaponItem!.Uid, Slot = 1 });
var wearResp = await playerAClient.ExpectAsync(MsgId.MsgEquipWearResp, EquipWearResp.Parser);
AssertTrue(wearResp.Code == ErrorCode.ErrOk && wearResp.CombatPower > 0, "穿戴武器应成功并提升战力");

await playerAClient.SendAsync(MsgId.MsgEquipEnhanceReq, new EquipEnhanceReq { Slot = 1 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgEquipEnhanceResp, EquipEnhanceResp.Parser)).Code == ErrorCode.ErrOk, "武器部位强化应成功");

await playerAClient.SendAsync(MsgId.MsgEquipRefineReq, new EquipRefineReq { Slot = 1 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgEquipRefineResp, EquipRefineResp.Parser)).Code == ErrorCode.ErrOk, "武器精炼应成功");

await playerAClient.SendAsync(MsgId.MsgEquipGemInlayReq, new EquipGemInlayReq { Slot = 1, HoleIndex = 0, GemItemUid = gemItem!.Uid });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgEquipGemInlayResp, EquipGemInlayResp.Parser)).Code == ErrorCode.ErrOk, "红宝石镶嵌应成功");

await playerAClient.SendAsync(MsgId.MsgPetActionReq, new PetActionReq { ActionType = 1, PetId = 101 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgPetActionResp, PetActionResp.Parser)).Code == ErrorCode.ErrOk, "宠物激活应成功");
await playerAClient.SendAsync(MsgId.MsgMountActionReq, new MountActionReq { ActionType = 3, MountId = 201 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgMountActionResp, MountActionResp.Parser)).Code == ErrorCode.ErrOk, "坐骑进阶应成功");
await playerAClient.SendAsync(MsgId.MsgWingUpgradeReq, new WingUpgradeReq());
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgWingUpgradeResp, WingUpgradeResp.Parser)).Code == ErrorCode.ErrOk, "翅膀进阶应成功");
await playerAClient.SendAsync(MsgId.MsgArtifactActionReq, new ArtifactActionReq { ActionType = 1, ArtifactId = 401 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgArtifactActionResp, ArtifactActionResp.Parser)).Code == ErrorCode.ErrOk, "神器解锁应成功");
await playerAClient.SendAsync(MsgId.MsgFashionEquipReq, new FashionEquipReq { FashionId = 501, Unlock = true });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgFashionEquipResp, FashionEquipResp.Parser)).Code == ErrorCode.ErrOk, "时装穿戴应成功");
await playerAClient.SendAsync(MsgId.MsgTitleEquipReq, new TitleEquipReq { TitleId = 601 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgTitleEquipResp, TitleEquipResp.Parser)).Code == ErrorCode.ErrOk, "称号佩戴应成功");
await playerAClient.SendAsync(MsgId.MsgAchievementClaimReq, new AchievementClaimReq { AchievementId = 701 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgAchievementClaimResp, AchievementClaimResp.Parser)).Code == ErrorCode.ErrOk, "初入江湖成就领奖应成功");
Console.WriteLine("  [PASS] 分类 GM、技能天赋、装备全套打造与 7 大养成系统全部通过");

// ==================== 场景 7: Center 公会、拍卖行（上架+直购+邮件领款）、跨服组队、好友、聊天、商城、签到、多维排行 ====================
Console.WriteLine("\n[7/8] 验收 Center 公会、拍卖行交易与邮件、跨服组队、好友、多频道聊天、商城、签到与多维排行...");
await playerAClient.SendAsync(MsgId.MsgGuildCreateReq, new GuildCreateReq { Name = $"星辰殿{runTag}", Notice = "欢迎加入！" });
var guildCreateResp = await playerAClient.ExpectAsync(MsgId.MsgGuildCreateResp, GuildCreateResp.Parser);
AssertTrue(guildCreateResp.Code == ErrorCode.ErrOk && guildCreateResp.Guild.Summary.GuildId > 0, "创建 Center 公会应成功");

await playerCClient.SendAsync(MsgId.MsgGuildJoinReq, new GuildJoinReq { GuildId = guildCreateResp.Guild.Summary.GuildId });
AssertTrue((await playerCClient.ExpectAsync(MsgId.MsgGuildJoinResp, GuildJoinResp.Parser)).Code == ErrorCode.ErrOk, "同区玩家 C 加入公会应成功");

await playerAClient.SendAsync(MsgId.MsgGuildDonateReq, new GuildDonateReq { DonateType = 1 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgGuildDonateResp, GuildDonateResp.Parser)).Code == ErrorCode.ErrOk, "公会捐献应成功");

await playerAClient.SendAsync(MsgId.MsgGuildTechUpgradeReq, new GuildTechUpgradeReq { TechId = 801 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgGuildTechUpgradeResp, GuildTechUpgradeResp.Parser)).Code == ErrorCode.ErrOk, "公会科技升级应成功");

// 拍卖行：玩家 A 上架非绑定强化石 2001，同区玩家 C 一口价购买 -> 双方邮件领取钱/货！
await playerCClient.SendAsync(MsgId.MsgGmCommandReq, new GmCommandReq { CommandLine = "addcurrency 3 1000" });
_ = await playerCClient.ExpectAsync(MsgId.MsgGmCommandResp, GmCommandResp.Parser);

await playerAClient.SendAsync(MsgId.MsgBagSortReq, new BagSortReq());
var latestBagA = await playerAClient.ExpectAsync(MsgId.MsgBagSortResp, BagSortResp.Parser);
var unboundStone = latestBagA.Items.FirstOrDefault(item => item.ItemId == 2001 && !item.Bound);
AssertTrue(unboundStone is not null, "玩家 A 应有非绑定强化石 2001");

await playerAClient.SendAsync(MsgId.MsgAuctionSellReq, new AuctionSellReq
{
    ItemUid = unboundStone!.Uid,
    Count = 2,
    StartPrice = 10,
    BuyoutPrice = 50,
    DurationHours = 24
});
var sellResp = await playerAClient.ExpectAsync(MsgId.MsgAuctionSellResp, AuctionSellResp.Parser);
AssertTrue(sellResp.Code == ErrorCode.ErrOk && sellResp.Item.AuctionId > 0, "拍卖行上架应成功");

await playerCClient.SendAsync(MsgId.MsgAuctionBidOrBuyReq, new AuctionBidOrBuyReq
{
    AuctionId = sellResp.Item.AuctionId,
    Buyout = true,
    BidPrice = 50
});
var buyAuctionResp = await playerCClient.ExpectAsync(MsgId.MsgAuctionBidOrBuyResp, AuctionBidOrBuyResp.Parser);
AssertTrue(buyAuctionResp.Code == ErrorCode.ErrOk, "同区玩家 C 一口价购买拍品应成功");

await playerCClient.SendAsync(MsgId.MsgMailListReq, new MailListReq());
var mailListC = await playerCClient.ExpectAsync(MsgId.MsgMailListResp, MailListResp.Parser);
AssertTrue(mailListC.Mails.Count >= 1, "买家 C 应收到拍卖成交货物邮件");
await playerCClient.SendAsync(MsgId.MsgMailClaimReq, new MailClaimReq { MailId = 0 });
AssertTrue((await playerCClient.ExpectAsync(MsgId.MsgMailClaimResp, MailClaimResp.Parser)).Code == ErrorCode.ErrOk, "一键领取拍卖邮件附件应成功");

// 跨服组队：1 服 A 创建队伍，2 服 B 跨服加入
await playerAClient.SendAsync(MsgId.MsgTeamCreateReq, new TeamCreateReq { TargetDungeonId = 302 });
var teamCreateResp = await playerAClient.ExpectAsync(MsgId.MsgTeamCreateResp, TeamCreateResp.Parser);
AssertTrue(teamCreateResp.Code == ErrorCode.ErrOk && teamCreateResp.Team.TeamId > 0, "创建跨服队伍应成功");

await playerBClient.SendAsync(MsgId.MsgTeamJoinReq, new TeamJoinReq { TeamId = teamCreateResp.Team.TeamId });
var teamJoinResp = await playerBClient.ExpectAsync(MsgId.MsgTeamJoinResp, TeamJoinResp.Parser);
AssertTrue(teamJoinResp.Code == ErrorCode.ErrOk && teamJoinResp.Team.Members.Count == 2, "2 服玩家 B 跨服加入 1 服玩家 A 队伍应成功");

// 好友 + 多频道聊天
await playerAClient.SendAsync(MsgId.MsgFriendActionReq, new FriendActionReq { ActionType = 1, TargetRoleId = roleIdC });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgFriendActionResp, FriendActionResp.Parser)).Code == ErrorCode.ErrOk, "好友申请应成功");
await playerCClient.SendAsync(MsgId.MsgFriendActionReq, new FriendActionReq { ActionType = 2, TargetRoleId = roleIdA });
AssertTrue((await playerCClient.ExpectAsync(MsgId.MsgFriendActionResp, FriendActionResp.Parser)).Code == ErrorCode.ErrOk, "同意好友应成功");

await playerAClient.SendAsync(MsgId.MsgChatSendReq, new ChatSendReq { Channel = (int)ChatChannel.World, Content = "MMO 全服世界频道测试！" });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgChatSendResp, ChatSendResp.Parser)).Code == ErrorCode.ErrOk, "世界聊天发送应成功");
await playerAClient.SendAsync(MsgId.MsgChatHistoryReq, new ChatHistoryReq { Channel = (int)ChatChannel.World });
var chatHistoryResp = await playerAClient.ExpectAsync(MsgId.MsgChatHistoryResp, ChatHistoryResp.Parser);
AssertTrue(chatHistoryResp.Messages.Any(msg => msg.Content.Contains("MMO 全服世界频道测试")), "世界聊天历史应包含刚发出的消息");

// 多页签商城 + 每日签到 + 多维排行榜
await playerAClient.SendAsync(MsgId.MsgShopListReq, new ShopListReq { TabType = 0 });
var shopListResp = await playerAClient.ExpectAsync(MsgId.MsgShopListResp, ShopListResp.Parser);
var freeItem = shopListResp.Items.First(item => item.Price == 0);
await playerAClient.SendAsync(MsgId.MsgShopBuyReq, new ShopBuyReq { ShopItemId = freeItem.ShopItemId, BuyCount = 1 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgShopBuyResp, ShopBuyResp.Parser)).Code == ErrorCode.ErrOk, "商城每日免费福利领取应成功");

await playerAClient.SendAsync(MsgId.MsgActivityClaimReq, new ActivityClaimReq { ActivityType = 1, TargetId = 1 });
AssertTrue((await playerAClient.ExpectAsync(MsgId.MsgActivityClaimResp, ActivityClaimResp.Parser)).Code == ErrorCode.ErrOk, "每日签到领奖应成功");

await playerAClient.SendAsync(MsgId.MsgRankListReq, new RankListReq { RankType = (int)RankType.CrossPower, TopN = 20 });
var rankResp = await playerAClient.ExpectAsync(MsgId.MsgRankListResp, RankListResp.Parser);
AssertTrue(rankResp.Code == ErrorCode.ErrOk && rankResp.MyRank > 0 && rankResp.MyScore > 0, "全服跨服战力榜应包含玩家 A 战力排名");
Console.WriteLine($"  [PASS] Center 公会/拍卖行/跨服组队/好友聊天/商城/签到/全服战力榜(rank={rankResp.MyRank}, power={rankResp.MyScore}) 全部通过");

// ==================== 场景 8: Insight 6 节点巡检、热重载、运营跑马灯、运营发邮件、逻辑时钟快进与重置 ====================
Console.WriteLine("\n[8/8] 验收 Insight 6 节点巡检、Luban 热重载、运营跑马灯、运营邮件与逻辑时钟调时重置...");
var nodesElement = await httpClient.GetFromJsonAsync<JsonElement>($"{insightUrl}/api/cluster/nodes");
AssertTrue(nodesElement.GetArrayLength() >= 6, $"全集群节点应至少 6 个 (center/game1/game2/cross101/portal/insight)，实际={nodesElement.GetArrayLength()}");
foreach (var nodeElement in nodesElement.EnumerateArray())
{
    AssertTrue(nodeElement.GetProperty("reachable").GetBoolean(), $"节点 {nodeElement.GetProperty("processName").GetString()} 必须可达");
}

var reloadResp = await httpClient.PostAsync($"{insightUrl}/api/config/reload", null);
reloadResp.EnsureSuccessStatusCode();
var reloadJson = await reloadResp.Content.ReadFromJsonAsync<JsonElement>();
AssertTrue(reloadJson.GetArrayLength() >= 6, "热重载结果应覆盖全部 6 个节点");
foreach (var item in reloadJson.EnumerateArray())
{
    AssertTrue(item.GetProperty("ok").GetBoolean(), "节点热重载必须成功");
}

playerAClient.DrainPending();
var marqueeResp = await httpClient.PostAsJsonAsync($"{insightUrl}/api/ops/marquee", new { content = "【系统公告】MMO 集群开服狂欢开启！", priority = 2 });
marqueeResp.EnsureSuccessStatusCode();
var marqueePush = await playerAClient.ExpectAsync(MsgId.MsgSystemMarqueePush, SystemMarqueePush.Parser);
AssertTrue(marqueePush.Content.Contains("MMO 集群开服狂欢"), "在线玩家应实时收到 Insight 运营跑马灯");

var opsMailResp = await httpClient.PostAsJsonAsync($"{insightUrl}/api/ops/mail", new
{
    targetRoleId = roleIdA,
    title = "开服运营福利",
    content = "感谢参与 3D Action MMORPG 联调测试！",
    gold = 888,
    diamond = 88
});
opsMailResp.EnsureSuccessStatusCode();

await playerAClient.SendAsync(MsgId.MsgMailListReq, new MailListReq());
var opsMailList = await playerAClient.ExpectAsync(MsgId.MsgMailListResp, MailListResp.Parser);
AssertTrue(opsMailList.Mails.Any(mail => mail.Title == "开服运营福利"), "玩家 A 邮件箱应收到 Insight 运营福利邮件");

var advanceResp = await httpClient.PostAsJsonAsync($"{insightUrl}/api/game-time/update", new { operation = "ADD_HOURS", deltaHours = 24 });
advanceResp.EnsureSuccessStatusCode();
var advanceJson = await advanceResp.Content.ReadFromJsonAsync<JsonElement>();
AssertTrue(advanceJson.GetProperty("ok").GetBoolean(), "逻辑时钟快进 24h 应成功");
_ = await playerAClient.ExpectAsync(MsgId.MsgGameTimeSyncPush, GameTimeSyncPush.Parser);

var resetResp = await httpClient.PostAsync($"{insightUrl}/api/game-time/reset", null);
resetResp.EnsureSuccessStatusCode();
var resetJson = await resetResp.Content.ReadFromJsonAsync<JsonElement>();
AssertTrue(resetJson.GetProperty("ok").GetBoolean(), "逻辑时钟重置归零应成功");
Console.WriteLine("  [PASS] Insight 6 节点巡检、Luban 热重载、运营跑马灯、运营邮件与逻辑时钟调时重置全部通过");

Console.WriteLine("\n======================================================================");
Console.WriteLine("  ALL 8 MMO E2E SCENARIOS PASSED 100%!");
Console.WriteLine("======================================================================");
