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

using Microsoft.Extensions.Logging;

namespace TouchSocket.Core;

/// <summary>日志调用时捕获的消息、结构化属性及作用域。属性值与作用域值为浅拷贝。</summary>
public sealed class LogRecord
{
    internal LogRecord(DateTimeOffset timestamp, LogLevel logLevel, string categoryName, EventId eventId,
        string message, Exception exception, IReadOnlyList<KeyValuePair<string, object>> properties, IReadOnlyList<object> scopes)
    {
        this.Timestamp = timestamp;
        this.LogLevel = logLevel;
        this.CategoryName = categoryName;
        this.EventId = eventId;
        this.Message = message;
        this.Exception = exception;
        this.Properties = properties;
        this.Scopes = scopes;
    }

    /// <summary>日志发生时间，包含时区偏移。</summary>
    public DateTimeOffset Timestamp { get; }

    /// <summary>日志级别。</summary>
    public LogLevel LogLevel { get; }

    /// <summary>日志分类。</summary>
    public string CategoryName { get; }

    /// <summary>事件标识及名称。</summary>
    public EventId EventId { get; }

    /// <summary>格式化后的消息。</summary>
    public string Message { get; }

    /// <summary>原始异常。</summary>
    public Exception Exception { get; }

    /// <summary>结构化属性，包括消息模板的 {OriginalFormat}。</summary>
    public IReadOnlyList<KeyValuePair<string, object>> Properties { get; }

    /// <summary>从外到内排列的日志作用域。</summary>
    public IReadOnlyList<object> Scopes { get; }

    /// <inheritdoc/>
    public override string ToString() => LoggerFormatter.Format(this, "yyyy-MM-dd HH:mm:ss.fff zzz");
}
