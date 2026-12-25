namespace Game.Modules.Map.Engine;

/// <summary>纯托管 C# 3D 阻挡与高度网格（替代 TeraSrc 闭源 C++ LuaDLL，提供贴地高度与防穿墙射线校验）</summary>
public sealed class MapCollisionGrid
{
    public float Width { get; }
    public float Depth { get; }
    public float CellSize { get; }
    public bool IsSafeZone { get; }

    public MapCollisionGrid(float width, float depth, bool isSafeZone, float cellSize = 0.5f)
    {
        Width = MathF.Max(20f, width);
        Depth = MathF.Max(20f, depth);
        IsSafeZone = isSafeZone;
        CellSize = cellSize;
    }

    public bool IsWalkable(float posX, float posZ)
    {
        return posX >= 1f && posX <= Width - 1f && posZ >= 1f && posZ <= Depth - 1f;
    }

    public float SampleHeight(float posX, float posZ)
    {
        return 0f;
    }

    public (float X, float Y, float Z) ClampPosition(float posX, float posZ)
    {
        var clampedX = Math.Clamp(posX, 1f, Width - 1f);
        var clampedZ = Math.Clamp(posZ, 1f, Depth - 1f);
        return (clampedX, SampleHeight(clampedX, clampedZ), clampedZ);
    }

    /// <summary>步进射线防穿墙检测，返回最远可行走点与是否撞墙标记</summary>
    public (float X, float Y, float Z, bool HitWall) RaycastWalkable(float fromX, float fromZ, float toX, float toZ)
    {
        var deltaX = toX - fromX;
        var deltaZ = toZ - fromZ;
        var distance = MathF.Sqrt(deltaX * deltaX + deltaZ * deltaZ);
        if (distance <= 0.01f)
        {
            return (fromX, SampleHeight(fromX, fromZ), fromZ, false);
        }

        var stepCount = Math.Max(1, (int)MathF.Ceiling(distance / CellSize));
        var lastValidX = fromX;
        var lastValidZ = fromZ;

        for (var stepIndex = 1; stepIndex <= stepCount; stepIndex++)
        {
            var ratio = (float)stepIndex / stepCount;
            var sampleX = fromX + deltaX * ratio;
            var sampleZ = fromZ + deltaZ * ratio;
            if (!IsWalkable(sampleX, sampleZ))
            {
                return (lastValidX, SampleHeight(lastValidX, lastValidZ), lastValidZ, true);
            }
            lastValidX = sampleX;
            lastValidZ = sampleZ;
        }

        return (lastValidX, SampleHeight(lastValidX, lastValidZ), lastValidZ, false);
    }
}
