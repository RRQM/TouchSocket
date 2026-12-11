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
/// TouchSocket 的产品元数据，不随使用方程序集的版本配置改变。
/// </summary>
public static class TouchSocketMetadata
{
    /// <summary>
    /// 当前 TouchSocket 包的完整版本号，包含预发布标识。
    /// </summary>
    public static string Version { get; } = typeof(TouchSocketMetadata).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .Cast<System.Reflection.AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == "TouchSocketVersion").Value;

    /// <summary>
    /// 作者。
    /// </summary>
    public const string Author = "若汝棋茗";

    /// <summary>
    /// Gitee 主页。
    /// </summary>
    public const string Gitee = "https://gitee.com/rrqm_home";

    /// <summary>
    /// GitHub 主页。
    /// </summary>
    public const string Github = "https://github.com/rrqm";

    /// <summary>
    /// 文档主页。
    /// </summary>
    public const string Website = "https://touchsocket.net/";
}
