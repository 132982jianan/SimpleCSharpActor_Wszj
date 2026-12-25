using MongoDB.Bson.Serialization.Attributes;

namespace Common.Db.Model;

/// <summary>角色技能槽纯数据内嵌文档</summary>
public sealed class SkillSlotDoc
{
    [BsonElement("skillId")] public int SkillId { get; set; }
    [BsonElement("level")] public int Level { get; set; } = 1;
    [BsonElement("shortcutSlot")] public int ShortcutSlot { get; set; }
    [BsonElement("passiveEnabled")] public bool PassiveEnabled { get; set; } = true;
}
