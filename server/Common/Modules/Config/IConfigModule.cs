using cfg;

namespace Common.Modules.Config;

/// <summary>策划配置表模块接口（在 Luban 原子重载完成后接收新快照，内部以 Volatile 替换）</summary>
public interface IConfigModule
{
    void OnConfigReloaded(Tables tables);
}
