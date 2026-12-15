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

namespace TouchSocket.Mqtt;

/// <summary>让主题索引及发送队列共同持有同一外部正文版本。</summary>
internal sealed class StoredRetainedPayload : SharedPayload
{
    /// <summary>接管正文句柄，并记录发送时从租用缓冲读取的有效字节数。</summary>
    internal StoredRetainedPayload(IMqttRetainedPayload storage, int length) : base(default, 1)
    {
        this.Storage = storage ?? throw new ArgumentNullException(nameof(storage));
        this.Length = length;
    }

    /// <summary>订阅重放时打开的正文版本。</summary>
    internal IMqttRetainedPayload Storage { get; }

    /// <summary>写入时的正文长度，以字节为单位。</summary>
    internal int Length { get; }

    /// <inheritdoc/>
    protected override void Release() => this.Storage.Dispose();
}