using Common.Db.Model;
using Common.Mongo;
using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db;

/// <summary>单 MongoDB 共享库中的 MMO 角色主档纯数据文档（按 SectorId 逻辑隔离区服，业务逻辑归属 PlayerService / ShopManager）</summary>
public sealed class DbRole : IDbDocument<long>
{
    public static string CollectionName
    {
        get
        {
            return "Role";
        }
    }

    public const string FieldAccountId = "accountId";
    public const string FieldSectorId = "sectorId";
    public const string FieldName = "name";
    public const string FieldDeleted = "deleted";

    [BsonId] public long RoleId { get; set; }
    [BsonElement("accountId")] public string AccountId { get; set; } = string.Empty;
    [BsonElement("sectorId")] public int SectorId { get; set; } = 1;
    [BsonElement("name")] public string Name { get; set; } = string.Empty;
    [BsonElement("profession")] public int Profession { get; set; } = 1;
    [BsonElement("level")] public int Level { get; set; } = 1;
    [BsonElement("exp")] public long Exp { get; set; }
    [BsonElement("combatPower")] public long CombatPower { get; set; }
    [BsonElement("deleted")] public bool Deleted { get; set; }

    // 场景位置、归乡点与单库切服状态标识
    [BsonElement("mapId")] public int MapId { get; set; } = 101;
    [BsonElement("posX")] public float PosX { get; set; } = 50f;
    [BsonElement("posY")] public float PosY { get; set; }
    [BsonElement("posZ")] public float PosZ { get; set; } = 50f;
    [BsonElement("yaw")] public float Yaw { get; set; }
    [BsonElement("homeMapId")] public int HomeMapId { get; set; } = 101;
    [BsonElement("homePosX")] public float HomePosX { get; set; } = 50f;
    [BsonElement("homePosZ")] public float HomePosZ { get; set; } = 50f;
    [BsonElement("currentNodeId")] public int CurrentNodeId { get; set; } = 1;
    [BsonElement("transferEpoch")] public long TransferEpoch { get; set; }
    [BsonElement("pendingMapTarget")] public PendingMapTargetDoc? PendingMapTarget { get; set; }

    // 实时资源与状态
    [BsonElement("hp")] public int Hp { get; set; } = 1500;
    [BsonElement("maxHp")] public int MaxHp { get; set; } = 1500;
    [BsonElement("mp")] public int Mp { get; set; } = 500;
    [BsonElement("maxMp")] public int MaxMp { get; set; } = 500;
    [BsonElement("pkMode")] public int PkMode { get; set; }
    [BsonElement("evilValue")] public int EvilValue { get; set; }
    [BsonElement("guildId")] public long GuildId { get; set; }
    [BsonElement("guildName")] public string GuildName { get; set; } = string.Empty;

    // 货币（currencyType 字符串 -> 余额）
    [BsonElement("currencies")] public Dictionary<string, long> Currencies { get; set; } = new();

    // 背包与装备
    [BsonElement("bagItems")] public List<ItemDoc> BagItems { get; set; } = new();
    [BsonElement("equipSlots")] public List<EquipSlotDoc> EquipSlots { get; set; } = new();

    // 技能与天赋
    [BsonElement("skills")] public List<SkillSlotDoc> Skills { get; set; } = new();
    [BsonElement("talents")] public Dictionary<string, int> Talents { get; set; } = new();
    [BsonElement("talentPoints")] public int TalentPoints { get; set; } = 1;

    // 宠物、坐骑、翅膀、神器、时装、称号、成就
    [BsonElement("pets")] public List<PetDoc> Pets { get; set; } = new();
    [BsonElement("mountId")] public int MountId { get; set; } = 201;
    [BsonElement("mountLevel")] public int MountLevel { get; set; } = 1;
    [BsonElement("mounted")] public bool Mounted { get; set; }
    [BsonElement("wingLevel")] public int WingLevel { get; set; } = 1;
    [BsonElement("artifactId")] public int ArtifactId { get; set; }
    [BsonElement("artifactLevels")] public Dictionary<string, int> ArtifactLevels { get; set; } = new();
    [BsonElement("fashionId")] public int FashionId { get; set; }
    [BsonElement("unlockedFashions")] public List<int> UnlockedFashions { get; set; } = new();
    [BsonElement("titleId")] public int TitleId { get; set; } = 601;
    [BsonElement("unlockedTitles")] public List<int> UnlockedTitles { get; set; } = new() { 601 };
    [BsonElement("achievements")] public Dictionary<string, int> Achievements { get; set; } = new();
    [BsonElement("totalKills")] public int TotalKills { get; set; }

    // 任务、副本、爬塔、竞技场
    [BsonElement("quests")] public List<QuestDoc> Quests { get; set; } = new();
    [BsonElement("towerMaxFloor")] public int TowerMaxFloor { get; set; }
    [BsonElement("arenaScore")] public int ArenaScore { get; set; } = 1000;
    [BsonElement("dailyDungeonCounts")] public Dictionary<string, Dictionary<string, int>> DailyDungeonCounts { get; set; } = new();

    // 商城、签到、活动、公会捐献与长效 Buff
    [BsonElement("shopDailyPurchased")] public Dictionary<string, Dictionary<string, int>> ShopDailyPurchased { get; set; } = new();
    [BsonElement("guildDailyDonateCount")] public Dictionary<string, int> GuildDailyDonateCount { get; set; } = new();
    [BsonElement("signInDays")] public int SignInDays { get; set; }
    [BsonElement("lastSignInDay")] public string LastSignInDay { get; set; } = string.Empty;
    [BsonElement("dailyActivity")] public int DailyActivity { get; set; }
    [BsonElement("battlePassLevel")] public int BattlePassLevel { get; set; } = 1;
    [BsonElement("claimedActivities")] public List<string> ClaimedActivities { get; set; } = new();
    [BsonElement("savedBuffIds")] public List<int> SavedBuffIds { get; set; } = new();
    [BsonElement("lastModuleSyncDay")] public string LastModuleSyncDay { get; set; } = string.Empty;
    [BsonElement("lastLoginAt")] public long LastLoginAt { get; set; }
    [BsonElement("createdAt")] public DateTime CreatedAt { get; set; }
    [BsonElement("updatedAt")] public DateTime UpdatedAt { get; set; }

    public long GetId()
    {
        return RoleId;
    }
}
