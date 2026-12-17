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

using System.Buffers;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace TouchSocket.Sockets;

internal sealed class SocketSender : SocketAwaitableEventArgs<TcpOperationResult>
{
    private const int MaxPoolSize = 5000;
    private static readonly ConcurrentQueue<SocketSender> s_pool = new();
    private static int s_poolCount;

    private List<ArraySegment<byte>> m_bufferList;

    public static SocketSender Rent()
    {
        if (s_pool.TryDequeue(out var sender))
        {
            Interlocked.Decrement(ref s_poolCount);
            return sender;
        }
        return new SocketSender();
    }

    public static void Return(SocketSender sender)
    {
        if (sender == null)
        {
            return;
        }

        try
        {
            sender.Reset();
            if (sender.m_bufferList is { Capacity: > 64 })
            {
                sender.m_bufferList = null;
            }
        }
        catch
        {
            sender.SafeDispose();
            return;
        }

        if (Interlocked.Increment(ref s_poolCount) > MaxPoolSize)
        {
            Interlocked.Decrement(ref s_poolCount);
            sender.SafeDispose();
            return;
        }

        s_pool.Enqueue(sender);
    }

    public ValueTask<TcpOperationResult> SendAsync(Socket socket, in ReadOnlySequence<byte> buffers)
    {
        if (buffers.IsSingleSegment)
        {
            return this.SendAsync(socket, buffers.First);
        }

        this.m_core.Reset();

        this.SetBufferList(buffers);

        if (socket.SendAsync(this))
        {
            return new ValueTask<TcpOperationResult>(this, this.m_core.Version);
        }

        return new ValueTask<TcpOperationResult>(this.GetResult());
    }

    public ValueTask<TcpOperationResult> SendAsync(Socket socket, List<ArraySegment<byte>> buffers)
    {
        this.m_core.Reset();
        this.SetBufferList(buffers);

        if (socket.SendAsync(this))
        {
            return new ValueTask<TcpOperationResult>(this, this.m_core.Version);
        }

        return new ValueTask<TcpOperationResult>(this.GetResult());
    }

    public void Reset()
    {
        if (this.BufferList != null)
        {
            this.BufferList = null;

            this.m_bufferList?.Clear();
        }
        else
        {
            this.SetBuffer(null, 0, 0);
        }
    }

    public ValueTask<TcpOperationResult> SendAsync(Socket socket, in ReadOnlyMemory<byte> memory)
    {
        this.m_core.Reset();
#if NET6_0_OR_GREATER
        this.SetBuffer(MemoryMarshal.AsMemory(memory));
#else
        var segment = memory.GetArray();

        this.SetBuffer(segment.Array, segment.Offset, segment.Count);
#endif
        if (socket.SendAsync(this))
        {
            return new ValueTask<TcpOperationResult>(this, this.m_core.Version);
        }

        return new ValueTask<TcpOperationResult>(this.GetResult());
    }

    private void SetBufferList(in ReadOnlySequence<byte> buffer)
    {
        this.m_bufferList ??= new List<ArraySegment<byte>>();

        foreach (var b in buffer)
        {
            this.m_bufferList.Add(b.GetArray());
        }
        this.BufferList = this.m_bufferList;
    }

    private void SetBufferList(List<ArraySegment<byte>> buffer)
    {
        this.BufferList = buffer;
    }


    protected override TcpOperationResult GetResult()
    {
        return new TcpOperationResult(this.BytesTransferred, this.SocketError);
    }
}