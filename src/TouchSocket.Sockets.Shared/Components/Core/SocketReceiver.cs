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

using System.Collections.Concurrent;
using System.Net.Sockets;

namespace TouchSocket.Sockets;

internal sealed class SocketReceiver : SocketAwaitableEventArgs<TcpOperationResult>
{
    private const int MaxPoolSize = 5000;
    private static readonly ConcurrentQueue<SocketReceiver> s_pool = new();
    private static int s_poolCount;

    public static SocketReceiver Rent()
    {
        if (s_pool.TryDequeue(out var receiver))
        {
            Interlocked.Decrement(ref s_poolCount);
            return receiver;
        }
        return new SocketReceiver();
    }

    public static void Return(SocketReceiver receiver)
    {
        if (receiver == null)
        {
            return;
        }

        try
        {
            receiver.Reset();
        }
        catch
        {
            receiver.SafeDispose();
            return;
        }

        if (Interlocked.Increment(ref s_poolCount) > MaxPoolSize)
        {
            Interlocked.Decrement(ref s_poolCount);
            receiver.SafeDispose();
            return;
        }

        s_pool.Enqueue(receiver);
    }

    public void Reset()
    {
#if NET6_0_OR_GREATER
        this.SetBuffer(Memory<byte>.Empty);
#else
        this.SetBuffer(null, 0, 0);
#endif
    }

    public ValueTask<TcpOperationResult> WaitForDataAsync(Socket socket)
    {
        this.m_core.Reset();
#if NET6_0_OR_GREATER
        this.SetBuffer(Memory<byte>.Empty);
#else
        this.SetBuffer([], 0, 0);
#endif

        if (socket.ReceiveAsync(this))
        {
            return new ValueTask<TcpOperationResult>(this, this.m_core.Version);
        }

        var bytesTransferred = this.BytesTransferred;
        var error = this.SocketError;

        return new ValueTask<TcpOperationResult>(new TcpOperationResult(bytesTransferred, error));
    }

    public ValueTask<TcpOperationResult> ReceiveAsync(Socket socket, Memory<byte> buffer)
    {
        this.m_core.Reset();
#if NET6_0_OR_GREATER
        this.SetBuffer(buffer);
#else
        var segment = buffer.GetArray();

        this.SetBuffer(segment.Array, segment.Offset, segment.Count);
#endif

        if (socket.ReceiveAsync(this))
        {
            return new ValueTask<TcpOperationResult>(this, this.m_core.Version);
        }

        return new ValueTask<TcpOperationResult>(this.GetResult());
    }

    protected sealed override TcpOperationResult GetResult()
    {
        return new TcpOperationResult(this.BytesTransferred, this.SocketError);
    }
}