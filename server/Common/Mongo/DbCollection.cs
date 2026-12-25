using MongoDB.Bson;
using MongoDB.Driver;

namespace Common.Mongo;

/// <summary>强类型 MongoDB 集合操作封装（保留全部无锁原子原语）</summary>
public sealed class DbCollection<TId, TData>
    where TId : notnull
    where TData : class, IDbDocument<TId>
{
    public IMongoCollection<TData> Raw { get; }

    public DbCollection(IMongoDatabase mongoDatabase)
    {
        Raw = mongoDatabase.GetCollection<TData>(TData.CollectionName);
    }

    public async Task<TData?> FindByIdAsync(TId documentId)
    {
        var filterDefinition = Builders<TData>.Filter.Eq("_id", BsonValue.Create(documentId));
        return await Raw.Find(filterDefinition).FirstOrDefaultAsync();
    }

    /// <summary>原子插入文档；若主键冲突（ErrorCode 11000）返回 false 而非抛异常</summary>
    public async Task<bool> InsertAsync(TData document)
    {
        try
        {
            await Raw.InsertOneAsync(document);
            return true;
        }
        catch (MongoWriteException mongoWriteException) when (mongoWriteException.WriteError?.Category == ServerErrorCategory.DuplicateKey || mongoWriteException.WriteError?.Code == 11000)
        {
            return false;
        }
    }

    /// <summary>全量覆盖写入（upsert = true）</summary>
    public async Task ReplaceAsync(TData document)
    {
        var filterDefinition = Builders<TData>.Filter.Eq("_id", BsonValue.Create(document.GetId()));
        await Raw.ReplaceOneAsync(filterDefinition, document, new ReplaceOptions { IsUpsert = true });
    }

    /// <summary>原子字段自增并返回最新文档</summary>
    public async Task<TData> IncAsync(TId documentId, string fieldPath, long delta)
    {
        var filterDefinition = Builders<TData>.Filter.Eq("_id", BsonValue.Create(documentId));
        var updateDefinition = Builders<TData>.Update.Inc(fieldPath, delta);
        var updateOptions = new FindOneAndUpdateOptions<TData>
        {
            ReturnDocument = ReturnDocument.After,
            IsUpsert = true
        };
        return await Raw.FindOneAndUpdateAsync(filterDefinition, updateDefinition, updateOptions);
    }

    /// <summary>条件原子更新（目标字段为空或不存在时写入，用于跨服账号无锁占位）</summary>
    public async Task<TData?> FindOneNullAndUpdateAsync(TId documentId, string nullField, UpdateDefinition<TData> updateDefinition)
    {
        var filterDefinition = Builders<TData>.Filter.And(
            Builders<TData>.Filter.Eq("_id", BsonValue.Create(documentId)),
            Builders<TData>.Filter.Or(
                Builders<TData>.Filter.Eq(nullField, BsonNull.Value),
                Builders<TData>.Filter.Exists(nullField, false)));
        var updateOptions = new FindOneAndUpdateOptions<TData> { ReturnDocument = ReturnDocument.After };
        return await Raw.FindOneAndUpdateAsync(filterDefinition, updateDefinition, updateOptions);
    }

    /// <summary>自定义过滤条件的原子更新</summary>
    public async Task<TData?> FindOneAndUpdateAsync(FilterDefinition<TData> filterDefinition, UpdateDefinition<TData> updateDefinition)
    {
        var updateOptions = new FindOneAndUpdateOptions<TData> { ReturnDocument = ReturnDocument.After };
        return await Raw.FindOneAndUpdateAsync(filterDefinition, updateDefinition, updateOptions);
    }
}
