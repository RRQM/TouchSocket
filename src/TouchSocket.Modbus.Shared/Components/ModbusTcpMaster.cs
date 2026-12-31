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

using TouchSocket.Sockets;

namespace TouchSocket.Modbus;

/// <summary>
/// 基于Tcp协议的Modbus客户端
/// </summary>
public class ModbusTcpMaster : TcpClientBase, IModbusTcpMaster
{
    private readonly SemaphoreSlim m_semaphoreSlim = new SemaphoreSlim(10);
    private readonly WaitHandlePool<ModbusTcpResponse> m_waitHandlePool;

    /// <summary>
    /// 基于Tcp协议的Modbus客户端
    /// </summary>
    public ModbusTcpMaster()
    {
        this.Protocol = TouchSocketModbusUtility.ModbusTcp;
        this.m_waitHandlePool = new WaitHandlePool<ModbusTcpResponse>(0, ushort.MaxValue);
    }

    /// <summary>
    /// 获取或设置功能码处理器注册表，默认使用<see cref="ModbusFunctionHandlerRegistry.Default"/>
    /// </summary>
    public ModbusFunctionHandlerRegistry FunctionHandlerRegistry { get; } = ModbusFunctionHandlerRegistry.Default;

    /// <inheritdoc/>
    public Task ConnectAsync(CancellationToken cancellationToken)
    {
        return this.TcpConnectAsync(cancellationToken);
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    public async ValueTask<IModbusResponse> SendModbusRequestAsync(IModbusRequest request, CancellationToken cancellationToken)
    {
        using var modbusScope = ModbusTelemetry.Default.StartRequest(request.FunctionCode, "modbus-tcp");
        await this.m_semaphoreSlim.WaitAsync(cancellationToken).ConfigureDefaultAwait();
        var waitData = this.m_waitHandlePool.GetWaitDataAsync(out var sign);
        try
        {
            var modbusTcpRequest = new ModbusTcpRequest((ushort)sign, request, this.FunctionHandlerRegistry);

            await this.ProtectedSendAsync(modbusTcpRequest, cancellationToken).ConfigureDefaultAwait();

            var waitDataStatus = await waitData.WaitAsync(cancellationToken).ConfigureDefaultAwait();
            waitDataStatus.ThrowIfNotRunning();

            var response = waitData.CompletedData;
            response.Request = request;
            TouchSocketModbusThrowHelper.ThrowIfNotSuccess(response.ErrorCode);
            modbusScope.Complete();
            return response;
        }
        catch (Exception ex)
        {
            modbusScope.Fail(ex);
            throw;
        }
        finally
        {
            waitData.Dispose();
            this.m_semaphoreSlim.Release();
        }
    }

    /// <inheritdoc/>
    protected override Task OnTcpConnecting(ConnectingEventArgs e)
    {
        this.SetAdapter(new ModbusTcpAdapterForPoll(this.FunctionHandlerRegistry));
        return base.OnTcpConnecting(e);
    }

    /// <inheritdoc/>
    protected override ValueTask OnTcpReceived(ReceivedDataEventArgs e)
    {
        if (e.RequestInfo is ModbusTcpResponse response)
        {
            this.m_waitHandlePool.Set(response);
        }
        return default;
    }
}