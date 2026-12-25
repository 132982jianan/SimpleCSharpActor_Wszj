using System.Collections;

namespace Luban
{
    /// <summary>Luban 反序列化基类（Unity 客户端 AOT 层）</summary>
    public abstract class BeanBase
    {
        public abstract int GetTypeId();
    }

    /// <summary>Luban 配置反序列化异常</summary>
    public sealed class SerializationException : System.Exception
    {
        public SerializationException(string message) : base(message)
        {
        }
    }

    /// <summary>Luban 集合字段调试格式化辅助类</summary>
    public static class StringUtil
    {
        public static string CollectionToString(IEnumerable collection)
        {
            if (collection == null)
            {
                return "null";
            }
            var items = new System.Collections.Generic.List<string>();
            foreach (var element in collection)
            {
                items.Add(element != null ? element.ToString() : "null");
            }
            return "[" + string.Join(", ", items) + "]";
        }
    }
}
