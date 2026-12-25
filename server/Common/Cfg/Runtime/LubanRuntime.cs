using System.Collections;

namespace Luban;

/// <summary>Luban 反序列化基类</summary>
public abstract class BeanBase
{
    public abstract int GetTypeId();
}

/// <summary>Luban 配置反序列化异常</summary>
public sealed class SerializationException : Exception
{
    public SerializationException(string message) : base(message)
    {
    }
}

/// <summary>Luban 集合字段调试格式化辅助类</summary>
public static class StringUtil
{
    public static string CollectionToString(IEnumerable? collection)
    {
        if (collection is null)
        {
            return "null";
        }
        var items = new List<string>();
        foreach (var element in collection)
        {
            items.Add(element?.ToString() ?? "null");
        }
        return "[" + string.Join(", ", items) + "]";
    }
}
