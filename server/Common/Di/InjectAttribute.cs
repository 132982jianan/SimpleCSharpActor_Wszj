namespace Common.Di;

/// <summary>声明式依赖注入标记特性（由 DiContainer 在启动期自动解析并填充字段或属性，原生支持循环依赖）</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class InjectAttribute : Attribute
{
}
