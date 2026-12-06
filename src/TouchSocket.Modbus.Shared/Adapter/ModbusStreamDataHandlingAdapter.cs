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

namespace TouchSocket.Modbus;

// 复用原有流式适配器，按需启用传输协议端的严格报文校验。
internal abstract class ModbusStreamDataHandlingAdapter<TRequest>(bool hasMbapHeader = true)
    : CustomDataHandlingAdapter<TRequest> where TRequest : IRequestInfo
{
    internal bool StrictFraming { get; set; }

    protected abstract FilterResult FilterMessage<TReader>(ref TReader reader, ref TRequest request)
        where TReader : IBytesReader;

    protected sealed override FilterResult Filter<TReader>(ref TReader reader, bool beCached, ref TRequest request)
    {
        if (!this.StrictFraming)
        {
            return this.FilterMessage(ref reader, ref request);
        }

        if (hasMbapHeader)
        {
            ModbusFrameValidation.VerifyHeader(ref reader);
        }

        var position = reader.BytesRead;
        var result = this.FilterMessage(ref reader, ref request);
        if (result == FilterResult.Cache)
        {
            reader.BytesRead = position;
            request = default;
            if (reader.BytesRemaining > this.MaxPackageSize)
            {
                throw new IOException(TouchSocket.Core.Strings.ModbusPacketTooLong);
            }
        }
        else if (result != FilterResult.Success || reader.BytesRead <= position || reader.BytesRead - position > this.MaxPackageSize)
        {
            throw new IOException(TouchSocket.Core.Strings.ModbusPacketInvalid);
        }

        return result;
    }
}

internal static class ModbusFrameValidation
{
    internal static void VerifyHeader<TReader>(ref TReader reader) where TReader : IBytesReader
    {
        if (reader.BytesRemaining < 6)
        {
            return;
        }

        var header = reader.GetSpan(6);
        var length = TouchSocketBitConverter.BigEndian.To<ushort>(header.Slice(4));
        if (TouchSocketBitConverter.BigEndian.To<ushort>(header.Slice(2)) != 0 || length < 2 || length > 254)
        {
            throw new IOException(TouchSocket.Core.Strings.ModbusMbapHeaderInvalid);
        }
    }
}
