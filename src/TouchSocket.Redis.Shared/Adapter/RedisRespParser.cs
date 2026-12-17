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

internal static class RedisRespParser
{
    private static readonly byte[] CRLF = new byte[] { (byte)'\r', (byte)'\n' };
    private static readonly byte[] LF = new byte[] { (byte)'\n' };

    public static bool TryParse<TReader>(ref TReader reader, out RedisValue value)
        where TReader : IBytesReader
    {
        value = default;

        while (reader.BytesRemaining > 0)
        {
            var start = reader.BytesRead;
            var prefix = reader.GetSpan(1)[0];

            switch (prefix)
            {
                case (byte)'+':
                    reader.Advance(1);
                    return TryReadSimpleString(ref reader, RedisValueKind.SimpleString, out value, start);
                case (byte)'-':
                    reader.Advance(1);
                    return TryReadSimpleString(ref reader, RedisValueKind.Error, out value, start);
                case (byte)':':
                    reader.Advance(1);
                    if (TryReadInt64Line(ref reader, out var number))
                    {
                        value = RedisValue.IntegerValue(number);
                        return true;
                    }
                    reader.BytesRead = start;
                    return false;
                case (byte)'$':
                    reader.Advance(1);
                    return TryReadBulkString(ref reader, out value, start);
                case (byte)'*':
                    reader.Advance(1);
                    return TryReadArray(ref reader, 1, out value, start);

                // RESP3 响应类型兼容解析
                case (byte)'_':
                    reader.Advance(1);
                    if (!TryReadLineString(ref reader, out _))
                    {
                        reader.BytesRead = start;
                        return false;
                    }
                    value = RedisValue.NullBulkString;
                    return true;
                case (byte)'#':
                    reader.Advance(1);
                    return TryReadSimpleString(ref reader, RedisValueKind.SimpleString, out value, start);
                case (byte)',':
                case (byte)'(':
                    reader.Advance(1);
                    if (!TryReadLineString(ref reader, out var scalarText))
                    {
                        reader.BytesRead = start;
                        return false;
                    }
                    value = RedisValue.BulkString(scalarText);
                    return true;
                case (byte)'!':
                    reader.Advance(1);
                    return TryReadBlobError(ref reader, out value, start);
                case (byte)'=':
                    reader.Advance(1);
                    return TryReadBulkString(ref reader, out value, start);
                case (byte)'~':
                case (byte)'>':
                    reader.Advance(1);
                    return TryReadArray(ref reader, 1, out value, start);
                case (byte)'%':
                    reader.Advance(1);
                    return TryReadArray(ref reader, 2, out value, start);
                default:
                    if (!TryReadInlineCommand(ref reader, out value, out var isBlankLine, start))
                    {
                        return false;
                    }

                    if (isBlankLine)
                    {
                        continue;
                    }

                    return true;
            }
        }

        return false;
    }

    private static bool TryReadSimpleString<TReader>(ref TReader reader, RedisValueKind kind, out RedisValue value, long start)
        where TReader : IBytesReader
    {
        value = default;
        if (!TryReadLineString(ref reader, out var text))
        {
            reader.BytesRead = start;
            return false;
        }

        value = kind == RedisValueKind.SimpleString ? RedisValue.SimpleString(text) : RedisValue.Error(text);
        return true;
    }

    private static bool TryReadBulkString<TReader>(ref TReader reader, out RedisValue value, long start)
        where TReader : IBytesReader
    {
        value = default;
        if (!TryReadInt64Line(ref reader, out var length))
        {
            reader.BytesRead = start;
            return false;
        }

        if (length == -1)
        {
            value = RedisValue.NullBulkString;
            return true;
        }

        if (length < 0 || length > int.MaxValue)
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(length));
        }

        var byteLength = (int)length;
        if (reader.BytesRemaining < byteLength + 2)
        {
            reader.BytesRead = start;
            return false;
        }

        var spanWithCrlf = reader.GetSpan(byteLength + 2);
        if (spanWithCrlf[byteLength] != (byte)'\r' || spanWithCrlf[byteLength + 1] != (byte)'\n')
        {
            ThrowHelper.ThrowException(TouchSocket.Core.Strings.InvalidRedisBulkStringTerminator);
        }

        var bytes = new byte[byteLength];
        spanWithCrlf.Slice(0, byteLength).CopyTo(bytes);
        reader.Advance(byteLength + 2);
        value = RedisValue.BulkString(bytes);
        return true;
    }

    private static bool TryReadBlobError<TReader>(ref TReader reader, out RedisValue value, long start)
        where TReader : IBytesReader
    {
        value = default;
        if (!TryReadBulkString(ref reader, out var bulk, start))
        {
            return false;
        }

        value = RedisValue.Error(bulk.AsString() ?? string.Empty);
        return true;
    }

    private static bool TryReadArray<TReader>(ref TReader reader, int itemMultiplier, out RedisValue value, long start)
        where TReader : IBytesReader
    {
        value = default;
        if (!TryReadInt64Line(ref reader, out var length))
        {
            reader.BytesRead = start;
            return false;
        }

        if (length == -1)
        {
            value = RedisValue.NullArray;
            return true;
        }

        if (length < 0 || length > int.MaxValue / itemMultiplier)
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(length));
        }

        var count = (int)(length * itemMultiplier);
        var items = new RedisValue[count];
        for (var i = 0; i < count; i++)
        {
            if (!TryParse(ref reader, out var item))
            {
                reader.BytesRead = start;
                return false;
            }

            items[i] = item;
        }

        value = RedisValue.Array(items);
        return true;
    }

    private static bool TryReadInlineCommand<TReader>(ref TReader reader, out RedisValue value, out bool isBlankLine, long start)
        where TReader : IBytesReader
    {
        value = default;
        isBlankLine = false;

        var lfIndex = ReaderExtension.IndexOf(ref reader, LF);
        if (lfIndex < 0 || lfIndex > int.MaxValue)
        {
            reader.BytesRead = start;
            return false;
        }

        var rawLength = (int)lfIndex;
        var span = reader.GetSpan(rawLength);
        var lineLength = rawLength > 0 && span[rawLength - 1] == (byte)'\r' ? rawLength - 1 : rawLength;
        var line = lineLength > 0 ? span.Slice(0, lineLength).ToString(Encoding.UTF8) : string.Empty;
        reader.Advance(rawLength + 1);

        if (!TrySplitInlineArguments(line, out var args))
        {
            value = RedisValue.Error(TouchSocket.Core.Strings.RedisErrProtocolErrorUnbalancedQuotes);
            return true;
        }

        if (args.Count == 0)
        {
            isBlankLine = true;
            return true;
        }

        var items = new RedisValue[args.Count];
        for (var i = 0; i < args.Count; i++)
        {
            items[i] = RedisValue.BulkString(args[i]);
        }

        value = RedisValue.Array(items);
        return true;
    }

    private static bool TrySplitInlineArguments(string line, out List<string> args)
    {
        args = new List<string>();
        if (string.IsNullOrEmpty(line))
        {
            return true;
        }

        var i = 0;
        var length = line.Length;
        var sb = new StringBuilder();

        while (i < length)
        {
            while (i < length && (line[i] == ' ' || line[i] == '\t'))
            {
                i++;
            }

            if (i >= length)
            {
                break;
            }

            sb.Clear();
            var inDoubleQuotes = false;
            var inSingleQuotes = false;

            while (i < length)
            {
                var c = line[i];
                if (inDoubleQuotes)
                {
                    if (c == '\\' && i + 1 < length)
                    {
                        i++;
                        switch (line[i])
                        {
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'a': sb.Append('\a'); break;
                            default: sb.Append(line[i]); break;
                        }
                    }
                    else if (c == '"')
                    {
                        inDoubleQuotes = false;
                        if (i + 1 < length && line[i + 1] != ' ' && line[i + 1] != '\t')
                        {
                            return false;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                else if (inSingleQuotes)
                {
                    if (c == '\\' && i + 1 < length && line[i + 1] == '\'')
                    {
                        i++;
                        sb.Append('\'');
                    }
                    else if (c == '\'')
                    {
                        inSingleQuotes = false;
                        if (i + 1 < length && line[i + 1] != ' ' && line[i + 1] != '\t')
                        {
                            return false;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                else
                {
                    if (c == ' ' || c == '\t')
                    {
                        break;
                    }

                    if (c == '"' && sb.Length == 0)
                    {
                        inDoubleQuotes = true;
                    }
                    else if (c == '\'' && sb.Length == 0)
                    {
                        inSingleQuotes = true;
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                i++;
            }

            if (inDoubleQuotes || inSingleQuotes)
            {
                return false;
            }

            args.Add(sb.ToString());
        }

        return true;
    }

    private static bool TryReadInt64Line<TReader>(ref TReader reader, out long value)
        where TReader : IBytesReader
    {
        value = default;
        var index = ReaderExtension.IndexOf(ref reader, CRLF);
        if (index < 0 || index > int.MaxValue)
        {
            return false;
        }

        var length = (int)index;
        if (!RedisValue.TryParseInt64(reader.GetSpan(length), out value))
        {
            ThrowHelper.ThrowException(TouchSocket.Core.Strings.InvalidRedisIntegerValue);
        }

        reader.Advance(length + 2);
        return true;
    }

    private static bool TryReadLineString<TReader>(ref TReader reader, out string value)
        where TReader : IBytesReader
    {
        value = default;
        var index = ReaderExtension.IndexOf(ref reader, CRLF);
        if (index < 0 || index > int.MaxValue)
        {
            return false;
        }

        var length = (int)index;
        value = reader.GetSpan(length).ToString(Encoding.UTF8);
        reader.Advance(length + 2);
        return true;
    }
}
