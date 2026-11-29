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
/// Socket.IO 编码后的文本数据项或二进制附件。
/// </summary>
public readonly struct DataItem
{
    /// <summary>
    /// 使用文本或二进制负载初始化数据项。
    /// </summary>
    public DataItem(string text)
    {
        this.Text = text;
        this.IsText = true;
        this.Bytes = default;
    }

    /// <summary>
    /// 使用文本或二进制负载初始化数据项。
    /// </summary>
    public DataItem(ReadOnlyMemory<byte> bytes)
    {
        this.Bytes = bytes;
        this.IsText = false;
        this.Text = default;
    }

    /// <summary>
    /// 二进制负载；文本数据项返回空内存。
    /// </summary>
    public ReadOnlyMemory<byte> Bytes { get; }
    /// <summary>
    /// 数据项是否包含文本负载。
    /// </summary>
    public bool IsText { get; }
    /// <summary>
    /// 文本负载；二进制数据项返回 null。
    /// </summary>
    public string Text { get; }

    /// <inheritdoc/>
    public override string ToString()
    {
        return this.IsText ? $"IsText={this.IsText},Text={this.Text}" : $"IsText={this.IsText},Length={this.Bytes.Length}";
    }
}