// ------------------------------------------------------------------------------
// 此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
// 源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
// CSDN博客：https://blog.csdn.net/qq_40374647
// 哔哩哔哩视频：https://space.bilibili.com/94253567
// Gitee源代码仓库：https://gitee.com/RRQM_Home
// Github源代码仓库：https://github.com/RRQM
// API首页：https://touchsocket.net/
// 交流QQ群：234762506
// 感谢您的下载和使用
// ------------------------------------------------------------------------------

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
