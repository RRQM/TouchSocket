namespace TouchSocket.Core;

/// <summary>
/// 为类或结构体生成 <see cref="IPackage"/> 的打包与解包实现。
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
public sealed class GeneratorPackageAttribute : Attribute
{
}

/// <summary>
/// 配置源生成数据包中的属性或字段。
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class PackageMemberAttribute : Attribute
{
    /// <summary>
    /// 是否将成员包含在生成的数据包中。
    /// </summary>
    public PackageBehavior Behavior { get; set; }

    /// <summary>
    /// 成员在数据包中的排序索引。
    /// </summary>
    public int Index { get; set; }

    /// <summary>
    /// 成员使用的自定义转换器类型。
    /// </summary>
    public Type Converter { get; set; }
}

/// <summary>
/// 数据包成员的源生成行为。
/// </summary>
public enum PackageBehavior : byte
{
    /// <summary>
    /// 忽略该成员。
    /// </summary>
    Ignore,

    /// <summary>
    /// 包含该成员。
    /// </summary>
    Include
}
