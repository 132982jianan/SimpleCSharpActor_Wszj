namespace Common.Mongo;

/// <summary>MongoDB 独立集合文档统一接口</summary>
public interface IDbDocument<TId> where TId : notnull
{
    static abstract string CollectionName { get; }
    TId GetId();
}
