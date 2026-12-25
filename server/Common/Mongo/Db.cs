using Common.Db;
using MongoDB.Driver;

namespace Common.Mongo;

/// <summary>单 MongoDB 共享库（mmo_wszj）业务集合统一入口与索引初始化器</summary>
public sealed class GameDb
{
    public DbCollection<int, DbGlobal> DbGlobal { get; }
    public DbCollection<string, DbAccount> DbAccount { get; }
    public DbCollection<long, DbRole> DbRole { get; }
    public DbCollection<long, DbGuild> DbGuild { get; }
    public DbCollection<long, DbAuctionItem> DbAuctionItem { get; }
    public DbCollection<long, DbMail> DbMail { get; }
    public DbCollection<long, DbFriend> DbFriend { get; }
    public DbCollection<string, DbWorldBoss> DbWorldBoss { get; }

    private static GameDb? _global;
    public static GameDb Global
    {
        get
        {
            return _global ?? throw new InvalidOperationException("GameDb 尚未初始化");
        }
    }

    private GameDb(IMongoDatabase mongoDatabase)
    {
        DbGlobal = new DbCollection<int, DbGlobal>(mongoDatabase);
        DbAccount = new DbCollection<string, DbAccount>(mongoDatabase);
        DbRole = new DbCollection<long, DbRole>(mongoDatabase);
        DbGuild = new DbCollection<long, DbGuild>(mongoDatabase);
        DbAuctionItem = new DbCollection<long, DbAuctionItem>(mongoDatabase);
        DbMail = new DbCollection<long, DbMail>(mongoDatabase);
        DbFriend = new DbCollection<long, DbFriend>(mongoDatabase);
        DbWorldBoss = new DbCollection<string, DbWorldBoss>(mongoDatabase);
    }

    public static async Task<GameDb> StartAsync()
    {
        var gameDb = new GameDb(MongoClientWrapper.Global.Database);
        await gameDb.EnsureIndexesAsync();
        _global = gameDb;
        Serilog.Log.Information("单 MongoDB 共享库 MMO 集合与复合索引初始化完成");
        return gameDb;
    }

    private async Task EnsureIndexesAsync()
    {
        await DbRole.Raw.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<DbRole>(
                Builders<DbRole>.IndexKeys
                    .Ascending(Common.Db.DbRole.FieldAccountId)
                    .Ascending(Common.Db.DbRole.FieldSectorId)
                    .Ascending(Common.Db.DbRole.FieldDeleted)),
            new CreateIndexModel<DbRole>(
                Builders<DbRole>.IndexKeys
                    .Ascending(Common.Db.DbRole.FieldSectorId)
                    .Ascending(Common.Db.DbRole.FieldName))
        ]);

        await DbGuild.Raw.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<DbGuild>(
                Builders<DbGuild>.IndexKeys
                    .Ascending(Common.Db.DbGuild.FieldSectorId)
                    .Descending(Common.Db.DbGuild.FieldLevel)),
            new CreateIndexModel<DbGuild>(
                Builders<DbGuild>.IndexKeys
                    .Ascending(Common.Db.DbGuild.FieldSectorId)
                    .Ascending(Common.Db.DbGuild.FieldName))
        ]);

        await DbAuctionItem.Raw.Indexes.CreateOneAsync(
            new CreateIndexModel<DbAuctionItem>(
                Builders<DbAuctionItem>.IndexKeys
                    .Ascending(Common.Db.DbAuctionItem.FieldSectorId)
                    .Ascending(Common.Db.DbAuctionItem.FieldStatus)
                    .Ascending(Common.Db.DbAuctionItem.FieldExpireAt)));

        await DbMail.Raw.Indexes.CreateOneAsync(
            new CreateIndexModel<DbMail>(
                Builders<DbMail>.IndexKeys
                    .Ascending(Common.Db.DbMail.FieldReceiverRoleId)
                    .Descending(Common.Db.DbMail.FieldExpireAt)));
    }
}
