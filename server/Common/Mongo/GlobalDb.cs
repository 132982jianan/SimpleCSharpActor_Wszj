using Common.Db;
using Common.Time;
using Serilog;

namespace Common.Mongo;

/// <summary>全服唯一全局元数据加载器（分区码 Code 与首次开服时间）</summary>
public static class GlobalDb
{
    private static int _areaCode = 1;
    private static DateTime _firstOpenAt = DateTime.UtcNow;

    public static int AreaCode
    {
        get
        {
            return _areaCode;
        }
    }

    public static DateTime FirstOpenAt
    {
        get
        {
            return _firstOpenAt;
        }
    }

    public static async Task LoadAsync()
    {
        var globalCollection = GameDb.Global.DbGlobal;
        var existingGlobal = await globalCollection.FindByIdAsync(DbGlobal.FixedId);
        if (existingGlobal is null)
        {
            var initialGlobal = new DbGlobal
            {
                Id = DbGlobal.FixedId,
                Code = 1,
                FirstOpenAt = GameClock.Global.NowUtc,
                Seq = new Dictionary<string, long>()
            };
            await globalCollection.InsertAsync(initialGlobal);
            existingGlobal = await globalCollection.FindByIdAsync(DbGlobal.FixedId) ?? initialGlobal;
        }

        _areaCode = existingGlobal.Code;
        _firstOpenAt = existingGlobal.FirstOpenAt;
        Serilog.Log.Information("GlobalDb 加载完成: areaCode={AreaCode}, firstOpenAt={FirstOpenAt:O}", _areaCode, _firstOpenAt);
    }
}
