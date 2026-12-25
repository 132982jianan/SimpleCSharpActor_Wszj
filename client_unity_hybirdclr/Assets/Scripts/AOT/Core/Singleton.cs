using System;

namespace SimpleRustActor.AOT.Core
{
    /*
     功能：线程安全的纯 C# 泛型懒汉单例基类。
     */
    public class Singleton<T> where T : class, new()
    {
        private static readonly Lazy<T> _instance = new Lazy<T>(() => new T());
        public static T Instance => _instance.Value;
    }
}
