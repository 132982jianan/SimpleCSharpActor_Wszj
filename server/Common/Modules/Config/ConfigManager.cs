using System.Text.Json;
using cfg;
using Common.Config;
using Serilog;

namespace Common.Modules.Config;

/*
 功能：Luban JSON 策划配置原子加载与热重载管理器（SemaphoreSlim 互斥加载，全量解析通过后原子切换并在异常时保留旧快照）。
 */
public sealed class ConfigManager
{
    private readonly SemaphoreSlim _reloadLock = new(1, 1);
    private readonly List<IConfigModule> _modules = new();
    private Tables? _currentTables;

    /*
     功能：（本节点各业务模块 -> ConfigManager）以原子可见性读取当前已生效的 Luban Tables 快照。
     */
    public Tables CurrentTables
    {
        get
        {
            return Volatile.Read(ref _currentTables) ?? throw new InvalidOperationException("Luban Tables 尚未加载");
        }
    }

    /*
     功能：（ConfigService -> ConfigManager）注册配置子模块监听者，热重载后同步刷新业务索引缓存。
     */
    public void RegisterModule(IConfigModule configModule)
    {
        if (!_modules.Contains(configModule))
        {
            _modules.Add(configModule);
        }
    }

    /*
     功能：（ConfigManager 内部）按本地候选目录优先、程序集内嵌资源兜底的顺序解析单张配置表 JSON 文本。
     */
    private static string ResolveJsonText(string tableName)
    {
        // 1. 构造运行目录与工作目录下的外部热更配置候选路径
        var fileName = $"{tableName}.json";
        string[] candidatePaths =
        [
            Path.Combine(AppContext.BaseDirectory, "..", "config", "json", fileName),
            Path.Combine(AppContext.BaseDirectory, "config", "json", fileName),
            Path.Combine(Directory.GetCurrentDirectory(), "config", "json", fileName)
        ];

        // 2. 优先读取本地磁盘存在的 JSON 文件
        foreach (var candidatePath in candidatePaths)
        {
            if (File.Exists(candidatePath))
            {
                return File.ReadAllText(candidatePath);
            }
        }

        // 3. 外部文件均不存在时回退读取程序集内嵌默认配置
        return ConfigLoader.ReadEmbeddedConfigJson(fileName);
    }

    /*
     功能：（节点启动 / DaemonRpc 热重载 -> ConfigManager）加互斥锁全量解析 Luban 配置表，成功后原子切换并通知全部子模块刷新。
     */
    public async Task<string> ReloadAsync()
    {
        // 1. 获取热重载互斥锁，避免并发重载互相覆盖
        await _reloadLock.WaitAsync();
        try
        {
            // 2. 全量解析全部 JSON 配置表构建全新 Tables 快照（解析失败直接抛出，不影响旧快照）
            var newTables = new Tables(tableName =>
            {
                var jsonContent = ResolveJsonText(tableName);
                using var jsonDocument = JsonDocument.Parse(jsonContent);
                return jsonDocument.RootElement.Clone();
            });

            // 3. 原子发布最新 Tables 引用并依次回调各配置模块重建衍生索引
            Volatile.Write(ref _currentTables, newTables);
            foreach (var configModule in _modules)
            {
                configModule.OnConfigReloaded(newTables);
            }

            // 4. 打印加载统计日志并返回热重载结果摘要
            var resultMessage = $"Luban MMO 配置加载成功 (maps={newTables.TbMapConfig.DataList.Count}, skills={newTables.TbSkillConfig.DataList.Count}, effects={newTables.TbEffectConfig.DataList.Count}, buffs={newTables.TbBuffConfig.DataList.Count}, items={newTables.TbItemConfig.DataList.Count}, shops={newTables.TbShopConfig.DataList.Count})";
            Serilog.Log.Information("{Msg}", resultMessage);
            return resultMessage;
        }
        finally
        {
            _reloadLock.Release();
        }
    }
}
