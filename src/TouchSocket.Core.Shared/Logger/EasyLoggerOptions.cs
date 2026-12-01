//------------------------------------------------------------------------------
//  此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
//  源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
//  CSDN博客：https://blog.csdn.net/qq_40374647
//  哔哩哔哩视频：https://space.bilibili.com/94253567
//  Gitee源代码仓库：https://gitee.com/RRQM_Home
//  Github源代码仓库：https://github.com/RRQM
//  API首页：https://touchsocket.net/
//  交流QQ群：234762506
//  感谢您的下载和使用
//------------------------------------------------------------------------------

namespace TouchSocket.Core;

/// <summary>委托日志提供器选项。级别及分类过滤使用标准日志配置。</summary>
public sealed class EasyLoggerOptions
{
    /// <summary>同步接收日志的回调。回调异常交由标准日志工厂汇总报告。</summary>
    public Action<LogRecord> WriteLog { get; set; }

    /// <summary>是否捕获作用域，默认为 true。</summary>
    public bool IncludeScopes { get; set; } = true;

    /// <summary>是否使用 UTC 时间，默认为 false。</summary>
    public bool UseUtcTimestamp { get; set; }
}
