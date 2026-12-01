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

namespace TouchSocket.SocketIo;

/// <summary>
/// Engine.IO 消息及其负载。
/// </summary>
public struct EngineIoMessage
{
    /// <summary>
    /// 使用消息类型、文本标识和负载初始化消息，并复制负载。
    /// </summary>
    public EngineIoMessage(EngineIoMessageType messageType, bool isText, ReadOnlyMemory<byte> rawData)
    {
        this.MessageType = messageType;
        this.IsText = isText;
        this.RawData = rawData.ToArray();
    }

    /// <summary>
    /// 消息负载是否为文本。
    /// </summary>
    public bool IsText { get; }

    /// <summary>
    /// Engine.IO 消息类型。
    /// </summary>
    public EngineIoMessageType MessageType { get; }

    /// <summary>
    /// 消息负载，不包含 Engine.IO 类型前缀。
    /// </summary>
    public ReadOnlyMemory<byte> RawData { get; }

    #region Create

    /// <summary>
    /// 创建包含会话标识、心跳参数和可用升级方式的握手消息。
    /// </summary>
    public static EngineIoMessage CreateOpenMessage(string sid, int pingInterval, int pingTimeout, int maxPayload, params string[] upgrades)
    {
        var stringBuilder = new StringBuilder();
        stringBuilder.Append('{');
        stringBuilder.Append($"\"sid\": \"{sid}\",");
        stringBuilder.Append("\"upgrades\":");
        stringBuilder.Append('[');
        if (upgrades != null)
        {
            foreach (var item in upgrades)
            {
                if (item.HasValue())
                {
                    stringBuilder.Append($"\"{item}\"");
                }
            }
        }
        stringBuilder.Append("],");
        stringBuilder.Append($"\"pingInterval\": {pingInterval},");
        stringBuilder.Append($"\"pingTimeout\": {pingTimeout},");
        stringBuilder.Append($"\"maxPayload\": {maxPayload}");
        stringBuilder.Append('}');

        return new EngineIoMessage(EngineIoMessageType.Open, true, stringBuilder.ToString().ToUtf8Bytes());
    }

    /// <summary>
    /// 创建包含会话标识、心跳参数和可用升级方式的握手消息。
    /// </summary>
    public static EngineIoMessage CreateOpenMessage(string sid, int pingInterval, int pingTimeout, int maxPayload, bool upgrade)
    {
        return CreateOpenMessage(sid, pingInterval, pingTimeout, maxPayload, upgrade ? "websocket" : default);
    }

    #endregion Create
}