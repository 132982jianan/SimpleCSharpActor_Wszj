using Common.Modules.Event;
using Game.Modules.Player.Actor;

namespace Game.Modules.Event;

/// <summary>角色登录进游戏事件（在 PlayerActor 邮箱内同步顺序触发）</summary>
public sealed record PlayerLoginEvent(PlayerActor PlayerActor, bool IsTransferIn) : IEventData;

/// <summary>角色业务跨日事件</summary>
public sealed record PlayerDayChangedEvent(PlayerActor PlayerActor, string NewDayKey) : IEventData;

/// <summary>角色基础属性变更事件（触发统一属性重算、战力更新与地图同步）</summary>
public sealed record PlayerAttrDirtyEvent(PlayerActor PlayerActor) : IEventData;

/// <summary>击杀怪物事件（驱动任务、成就与活跃度）</summary>
public sealed record PlayerMonsterKilledEvent(PlayerActor PlayerActor, int MonsterId) : IEventData;

/// <summary>通关副本事件（驱动任务与活跃度）</summary>
public sealed record PlayerDungeonClearedEvent(PlayerActor PlayerActor, int DungeonId) : IEventData;

/// <summary>装备强化事件</summary>
public sealed record PlayerEquipEnhancedEvent(PlayerActor PlayerActor, int Slot, int NewLevel) : IEventData;

/// <summary>加入公会事件</summary>
public sealed record PlayerGuildJoinedEvent(PlayerActor PlayerActor, long GuildId) : IEventData;

/// <summary>角色升级事件</summary>
public sealed record PlayerLevelUpEvent(PlayerActor PlayerActor, int NewLevel) : IEventData;
