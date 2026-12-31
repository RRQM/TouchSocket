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
/// 基于Tcp协议，且使用Rtu数据格式的Modbus主站接口
/// </summary>
public class ModbusRtuOverTcpMaster : TcpClientBase, IModbusRtuOverTcpMaster
{
    /// <summary>
    /// 基于Tcp协议，且使用Rtu数据格式的Modbus主站接口
    /// </summary>
    public ModbusRtuOverTcpMaster()
    {
        this.Protocol = TouchSocketModbusUtility.ModbusRtuOverTcp;
    }

    /// <summary>
    /// 获取或设置功能码处理器注册表，默认使用<see cref="ModbusFunctionHandlerRegistry.Default"/>
    /// </summary>
    public ModbusFunctionHandlerRegistry FunctionHandlerRegistry { get; } = ModbusFunctionHandlerRegistry.Default;

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    public async ValueTask<IModbusResponse> SendModbusRequestAsync(IModbusRequest request, CancellationToken cancellationToken)
    {
        using var modbusScope = ModbusTelemetry.Default.StartRequest(request.FunctionCode, "modbus-rtu-over-tcp");
        await this.m_semaphoreSlimForRequest.WaitAsync(cancellationToken).ConfigureDefaultAwait();

        try
        {
            var modbusRequest = new ModbusRtuRequest(request, this.FunctionHandlerRegistry);
            var waiter = new TaskCompletionSource<ModbusRtuResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            this.m_waitDataAsync = waiter;
            await this.ProtectedSendAsync(modbusRequest, cancellationToken).ConfigureDefaultAwait();
            var response = await waiter.Task.WithCancellation(cancellationToken).ConfigureDefaultAwait();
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
            this.m_waitDataAsync = null;
            this.m_semaphoreSlimForRequest.Release();
        }
    }

    /// <inheritdoc/>
    protected override Task OnTcpConnecting(ConnectingEventArgs e)
    {
        this.SetAdapter(new ModbusRtuAdapter(this.FunctionHandlerRegistry));
        return base.OnTcpConnecting(e);
    }

    #region 字段

    private readonly SemaphoreSlim m_semaphoreSlimForRequest = new SemaphoreSlim(1, 1);
    private TaskCompletionSource<ModbusRtuResponse> m_waitDataAsync;

    #endregion 字段

    /// <inheritdoc/>
    protected override ValueTask OnTcpReceived(ReceivedDataEventArgs e)
    {
        if (e.RequestInfo is ModbusRtuResponse response)
        {
            this.m_waitDataAsync?.TrySetResult(response);
        }

        return default;
    }

    /// <inheritdoc/>
    public Task ConnectAsync(CancellationToken cancellationToken)
    {
        return this.TcpConnectAsync(cancellationToken);
    }
}
