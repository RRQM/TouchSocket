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

namespace TouchSocket.Redis;

/// <summary>
/// Redis 服务端配置。
/// </summary>
public class RedisServerOption
{
    /// <summary>
    /// 获取或设置认证用户名。为空时使用 Redis 旧式密码认证。
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// 获取或设置认证密码。为 null 时不启用 AUTH 校验。
    /// </summary>
    public string Password { get; set; }

    /// <summary>
    /// 获取或设置是否接受 SELECT 命令。
    /// </summary>
    public bool AcceptSelectCommand { get; set; } = true;

    /// <summary>
    /// 获取或设置逻辑数据库数量，默认为 16。
    /// </summary>
    public int DatabaseCount { get; set; } = RedisDatabase.DefaultDatabaseCount;
}
