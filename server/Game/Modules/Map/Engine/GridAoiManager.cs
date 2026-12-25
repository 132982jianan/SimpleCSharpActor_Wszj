using Proto;

namespace Game.Modules.Map.Engine;

/*
 功能：复刻 TeraSrc GridManager 的 3D 九宫格 AOI 空间索引管理器（Game.MapActor 邮箱内），按 (x, z) 20m 分格、按 MapEntityType 分桶并计算跨格视野差集增量广播。
 */
public sealed class GridAoiManager
{
    private const float GridSize = 20f;

    /*
     功能：（Game.MapActor 邮箱内）单个 20m x 20m 地图网格单元，按实体类型分桶存储格内实体编号集合。
     */
    private sealed class GridCell
    {
        private readonly Dictionary<MapEntityType, HashSet<long>> _buckets = new();

        /*
         功能：（Game.MapActor 邮箱内）将指定类型的实体编号加入当前网格桶。
         */
        public void Add(MapEntityType entityType, long entityId)
        {
            if (!_buckets.TryGetValue(entityType, out var entitySet))
            {
                entitySet = new HashSet<long>();
                _buckets[entityType] = entitySet;
            }
            entitySet.Add(entityId);
        }

        /*
         功能：（Game.MapActor 邮箱内）从当前网格对应类型桶中移除实体编号。
         */
        public void Remove(MapEntityType entityType, long entityId)
        {
            if (_buckets.TryGetValue(entityType, out var entitySet))
            {
                entitySet.Remove(entityId);
            }
        }

        /*
         功能：（Game.MapActor 邮箱内）枚举当前网格内全部类型的所有实体编号。
         */
        public IEnumerable<long> GetAllEntityIds()
        {
            foreach (var entitySet in _buckets.Values)
            {
                foreach (var entityId in entitySet)
                {
                    yield return entityId;
                }
            }
        }

        /*
         功能：（Game.MapActor 邮箱内）按实体类型查询当前网格内的实体编号集合。
         */
        public IEnumerable<long> GetByType(MapEntityType entityType)
        {
            return _buckets.TryGetValue(entityType, out var entitySet) ? entitySet : Enumerable.Empty<long>();
        }
    }

    private readonly Dictionary<(int GridX, int GridZ), GridCell> _cells = new();
    private readonly Dictionary<long, (int GridX, int GridZ, MapEntityType EntityType)> _entityPositions = new();

    /*
     功能：（Game.MapActor 邮箱内）将 3D 平面世界坐标 (posX, posZ) 映射为所属 20m 网格索引坐标 (GridX, GridZ)。
     */
    public static (int GridX, int GridZ) ComputeGridCoord(float posX, float posZ)
    {
        return ((int)MathF.Floor(posX / GridSize), (int)MathF.Floor(posZ / GridSize));
    }

    /*
     功能：（Game.MapActor 邮箱内）向九宫格索引注册新实体，并返回其周边九宫格内除自身外的全部可见实体编号列表。
     */
    public List<long> AddEntity(long entityId, MapEntityType entityType, float posX, float posZ)
    {
        // 1. 计算所属网格坐标并登记到对应网格桶与实体位置索引
        var gridCoord = ComputeGridCoord(posX, posZ);
        GetOrCreateCell(gridCoord).Add(entityType, entityId);
        _entityPositions[entityId] = (gridCoord.GridX, gridCoord.GridZ, entityType);

        // 2. 收集周围 3x3 九宫格内的其他实体供首帧视野同步
        return CollectNineGridEntities(gridCoord.GridX, gridCoord.GridZ, excludeEntityId: entityId);
    }

    /*
     功能：（Game.MapActor 邮箱内）从九宫格索引注销指定实体，并返回其原九宫格内需要收到离开通知的其他实体编号列表。
     */
    public List<long> RemoveEntity(long entityId)
    {
        // 1. 从实体位置索引移除记录，不存在则返回空列表
        if (!_entityPositions.Remove(entityId, out var entry))
        {
            return new List<long>();
        }

        // 2. 从原网格桶移除实体并收集原九宫格内周边实体供离屏广播
        var gridCoord = (entry.GridX, entry.GridZ);
        if (_cells.TryGetValue(gridCoord, out var gridCell))
        {
            gridCell.Remove(entry.EntityType, entityId);
        }
        return CollectNineGridEntities(entry.GridX, entry.GridZ, excludeEntityId: entityId);
    }

    /*
     功能：（Game.MapActor 邮箱内）更新实体所在网格；发生跨格时迁移桶归属并计算新旧九宫格差集，返回 (GridChanged, EnteredIds, LeftIds)。
     */
    public (bool GridChanged, List<long> EnteredIds, List<long> LeftIds) MoveEntity(long entityId, float newPosX, float newPosZ)
    {
        // 1. 查询实体旧网格位置并判断是否发生跨格
        if (!_entityPositions.TryGetValue(entityId, out var oldEntry))
        {
            return (false, new List<long>(), new List<long>());
        }

        var (newGridX, newGridZ) = ComputeGridCoord(newPosX, newPosZ);
        if (newGridX == oldEntry.GridX && newGridZ == oldEntry.GridZ)
        {
            return (false, new List<long>(), new List<long>());
        }

        // 2. 计算新旧九宫格坐标集合并将实体迁移至新网格桶
        var oldNeighbors = CollectNineGridCoords(oldEntry.GridX, oldEntry.GridZ);
        var newNeighbors = CollectNineGridCoords(newGridX, newGridZ);

        if (_cells.TryGetValue((oldEntry.GridX, oldEntry.GridZ), out var oldCell))
        {
            oldCell.Remove(oldEntry.EntityType, entityId);
        }
        GetOrCreateCell((newGridX, newGridZ)).Add(oldEntry.EntityType, entityId);
        _entityPositions[entityId] = (newGridX, newGridZ, oldEntry.EntityType);

        // 3. 计算旧九宫格减去新九宫格的离屏实体列表（LeftIds）
        var leftIds = new List<long>();
        foreach (var oldCoord in oldNeighbors)
        {
            if (newNeighbors.Contains(oldCoord) || !_cells.TryGetValue(oldCoord, out var cell))
            {
                continue;
            }
            foreach (var neighborId in cell.GetAllEntityIds())
            {
                if (neighborId != entityId)
                {
                    leftIds.Add(neighborId);
                }
            }
        }

        // 4. 计算新九宫格减去旧九宫格的新入屏实体列表（EnteredIds）
        var enteredIds = new List<long>();
        foreach (var newCoord in newNeighbors)
        {
            if (oldNeighbors.Contains(newCoord) || !_cells.TryGetValue(newCoord, out var cell))
            {
                continue;
            }
            foreach (var neighborId in cell.GetAllEntityIds())
            {
                if (neighborId != entityId)
                {
                    enteredIds.Add(neighborId);
                }
            }
        }

        return (true, enteredIds, leftIds);
    }

    /*
     功能：（Game.MapActor 邮箱内）查询指定世界坐标所属九宫格内的全部玩家实体编号（用于 AOI 广播与附近聊天）。
     */
    public List<long> QueryNearbyPlayers(float posX, float posZ, long excludeEntityId = 0L)
    {
        // 1. 计算中心网格坐标并遍历 3x3 邻域网格
        var (gridX, gridZ) = ComputeGridCoord(posX, posZ);
        var result = new List<long>();
        for (var offsetX = -1; offsetX <= 1; offsetX++)
        {
            for (var offsetZ = -1; offsetZ <= 1; offsetZ++)
            {
                if (!_cells.TryGetValue((gridX + offsetX, gridZ + offsetZ), out var cell))
                {
                    continue;
                }

                // 2. 仅提取玩家类型桶中的实体编号并排除指定实体
                foreach (var playerId in cell.GetByType(MapEntityType.EntityPlayer))
                {
                    if (playerId != excludeEntityId)
                    {
                        result.Add(playerId);
                    }
                }
            }
        }
        return result;
    }

    /*
     功能：（Game.MapActor 邮箱内）收集以 (centerX, centerZ) 为中心的 3x3 九宫格内除指定实体外的全部实体编号。
     */
    private List<long> CollectNineGridEntities(int centerX, int centerZ, long excludeEntityId)
    {
        var result = new List<long>();
        for (var offsetX = -1; offsetX <= 1; offsetX++)
        {
            for (var offsetZ = -1; offsetZ <= 1; offsetZ++)
            {
                if (!_cells.TryGetValue((centerX + offsetX, centerZ + offsetZ), out var cell))
                {
                    continue;
                }
                foreach (var entityId in cell.GetAllEntityIds())
                {
                    if (entityId != excludeEntityId)
                    {
                        result.Add(entityId);
                    }
                }
            }
        }
        return result;
    }

    /*
     功能：（Game.MapActor 邮箱内）生成以 (centerX, centerZ) 为中心的 9 个网格坐标集合。
     */
    private static HashSet<(int, int)> CollectNineGridCoords(int centerX, int centerZ)
    {
        var coords = new HashSet<(int, int)>(9);
        for (var offsetX = -1; offsetX <= 1; offsetX++)
        {
            for (var offsetZ = -1; offsetZ <= 1; offsetZ++)
            {
                coords.Add((centerX + offsetX, centerZ + offsetZ));
            }
        }
        return coords;
    }

    /*
     功能：（Game.MapActor 邮箱内）按网格坐标获取或延迟创建对应的 GridCell 单元。
     */
    private GridCell GetOrCreateCell((int GridX, int GridZ) gridCoord)
    {
        if (!_cells.TryGetValue(gridCoord, out var cell))
        {
            cell = new GridCell();
            _cells[gridCoord] = cell;
        }
        return cell;
    }
}
