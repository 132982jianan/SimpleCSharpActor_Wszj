using Common.Config;
using MongoDB.Driver;
using Serilog;

namespace Common.Mongo;

/// <summary>MongoDB 异步客户端包装器</summary>
public sealed class MongoClientWrapper
{
    public MongoClient Client { get; }
    public IMongoDatabase Database { get; }

    private static MongoClientWrapper? _global;
    public static MongoClientWrapper Global
    {
        get
        {
            return _global ?? throw new InvalidOperationException("MongoClientWrapper 尚未初始化");
        }
    }

    private MongoClientWrapper(MongoClient mongoClient, IMongoDatabase mongoDatabase)
    {
        Client = mongoClient;
        Database = mongoDatabase;
    }

    public static async Task<MongoClientWrapper> InitAsync()
    {
        var mongoConfig = await ConfigLoader.LoadMongoConfigAsync();
        var clientSettings = MongoClientSettings.FromConnectionString(mongoConfig.Uri);
        clientSettings.ServerSelectionTimeout = TimeSpan.FromSeconds(10);
        clientSettings.ConnectTimeout = TimeSpan.FromSeconds(10);

        var mongoClient = new MongoClient(clientSettings);
        var mongoDatabase = mongoClient.GetDatabase(mongoConfig.Database);
        await mongoDatabase.RunCommandAsync<MongoDB.Bson.BsonDocument>(new MongoDB.Bson.BsonDocument("ping", 1));

        _global = new MongoClientWrapper(mongoClient, mongoDatabase);
        Serilog.Log.Information("MongoDB 连接成功: uri={Uri}, db={Db}", mongoConfig.Uri, mongoConfig.Database);
        return _global;
    }
}
