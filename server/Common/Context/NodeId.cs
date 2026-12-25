namespace Common.Context;

/// <summary>同类节点实例编号（从 1 开始，按 Id - 1 自动递增端口）</summary>
public readonly record struct NodeId(int Id)
{
    public override string ToString()
    {
        return Id.ToString();
    }
}
