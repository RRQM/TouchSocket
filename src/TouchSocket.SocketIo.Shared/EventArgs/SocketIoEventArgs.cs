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
/// Socket.IO 接收事件参数，提供事件数据读取和确认响应能力。
/// </summary>
public class SocketIoEventArgs : PluginEventArgs, ISocketIoResponse
{
    private readonly ISocketIoCore m_socketIo;
    private readonly ISocketIoMessage m_socketIoMessage;

    /// <summary>
    /// 使用接收消息和所属 Socket.IO 核心初始化事件参数。
    /// </summary>
    public SocketIoEventArgs(ISocketIoMessage socketIOMessage, ISocketIoCore socketIo)
    {
        this.m_socketIoMessage = socketIOMessage;
        this.m_socketIo = socketIo;
    }

    /// <inheritdoc/>
    public int ArgsCount => this.m_socketIoMessage.ArgsCount;
    /// <inheritdoc/>
    public int[] BytesIndices => this.m_socketIoMessage.BytesIndices;

    /// <inheritdoc/>
    public bool CanAck => this.m_socketIoMessage.Id.HasValue;
    /// <summary>
    /// 收到的事件名称。
    /// </summary>
    public string Event => this.m_socketIoMessage.Event;

    /// <summary>
    /// 在消息携带确认标识时发送 Ack 响应。
    /// </summary>
    public async Task AckAsync(object[] data, CancellationToken cancellationToken = default)
    {
        if (this.CanAck)
        {
            await this.m_socketIo.AckAsync(this.m_socketIoMessage.Id.Value, data, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public object GetValue(Type targetType, int index)
    {
        return this.m_socketIo.Deserialize(targetType, this.m_socketIoMessage, index);
    }

    /// <inheritdoc/>
    public T GetValue<T>(int index)
    {
        return (T)this.m_socketIo.Deserialize(typeof(T), this.m_socketIoMessage, index);
    }

    /// <summary>
    /// 尝试读取指定参数索引对应的二进制附件。
    /// </summary>
    public bool TryGetBytes(int index, out ReadOnlyMemory<byte> bytes)
    {
        return this.m_socketIoMessage.TryGetBytes(index, out bytes);
    }
}