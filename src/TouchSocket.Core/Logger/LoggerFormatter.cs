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

using System.Globalization;
using Microsoft.Extensions.Logging;

namespace TouchSocket.Core;

internal static class LoggerFormatter
{
    public static LogRecord Capture<TState>(string category, LogLevel level, EventId eventId, TState state,
        Exception exception, Func<TState, Exception, string> formatter, IExternalScopeProvider scopeProvider, bool includeScopes, bool useUtcTimestamp)
    {
        ThrowHelper.ThrowIfNull(formatter, nameof(formatter));
        var scopes = new List<object>();
        if (includeScopes)
        {
            scopeProvider.ForEachScope((scope, list) => list.Add(scope is IEnumerable<KeyValuePair<string, object>> values
                ? Array.AsReadOnly(values.ToArray()) : scope), scopes);
        }
        var properties = state is IEnumerable<KeyValuePair<string, object>> fields ? fields.ToArray() : Array.Empty<KeyValuePair<string, object>>();
        return new LogRecord(useUtcTimestamp ? DateTimeOffset.UtcNow : DateTimeOffset.Now, level, category, eventId,
            formatter(state, exception), exception, Array.AsReadOnly(properties), scopes.AsReadOnly());
    }

    public static string Format(LogRecord entry, string timestampFormat)
    {
        var builder = new StringBuilder();
        builder.Append(entry.Timestamp.ToString(timestampFormat, CultureInfo.InvariantCulture));
        builder.Append(" | ").Append(entry.LogLevel).Append(" | ").Append(entry.CategoryName);
        builder.Append('[').Append(entry.EventId.Id);
        if (!string.IsNullOrEmpty(entry.EventId.Name))
        {
            builder.Append(':').Append(entry.EventId.Name);
        }
        builder.Append("] | ").Append(entry.Message);
        foreach (var scope in entry.Scopes)
        {
            builder.Append(" => ");
            if (scope is IEnumerable<KeyValuePair<string, object>> values)
            {
                builder.Append(string.Join(", ", values.Select(pair => pair.Key + "=" + pair.Value)));
            }
            else
            {
                builder.Append(scope);
            }
        }
        if (entry.Exception != null)
        {
            builder.AppendLine().Append(entry.Exception.ToString());
        }
        return builder.ToString();
    }
}
