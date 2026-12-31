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

using TouchSocket.SerialPorts;
using TouchSocket.Sockets;

namespace TouchSocket.Modbus;

/// <summary>
/// 基于串口的Modbus主站接口
/// </summary>
public class ModbusRtuMaster : SerialPortClientBase, IModbusRtuMaster
{
    private IModbusRequest m_modbusRequest;

    /// <summary>
    /// 基于串口的Modbus主站接口
    /// </summary>
    public ModbusRtuMaster()
    {
        this.Protocol = TouchSocketModbusUtility.ModbusRtu;
    }

    /// <summary>
    /// 获取或设置功能码处理器注册表，默认使用<see cref="ModbusFunctionHandlerRegistry.Default"/>
    /// </summary>
    public ModbusFunctionHandlerRegistry FunctionHandlerRegistry { get; } = ModbusFunctionHandlerRegistry.Default;

    /// <inheritdoc/>
    public Task ConnectAsync(CancellationToken cancellationToken)
    {
        return base.SerialPortConnectAsync(cancellationToken);
    }

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    public async ValueTask<IModbusResponse> SendModbusRequestAsync(IModbusRequest request, CancellationToken cancellationToken)
    {
        using var modbusScope = ModbusTelemetry.Default.StartRequest(request.FunctionCode, "modbus-rtu");
        await this.m_semaphoreSlimForRequest.WaitAsync(cancellationToken).ConfigureDefaultAwait();

        try
        {
            this.m_modbusRequest = request;
            var modbusRequest = new ModbusRtuRequest(request, this.FunctionHandlerRegistry);
            var byteBlock = new ValueByteBlock(modbusRequest.MaxLength);
            try
            {
                modbusRequest.Build(ref byteBlock);
                await this.ProtectedSendAsync(byteBlock.Memory, cancellationToken).ConfigureDefaultAwait();
            }
            finally
            {
                byteBlock.Dispose();
            }

            this.m_waitDataAsync = new TaskCompletionSource<ModbusRtuResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            var response = await this.m_waitDataAsync.Task.WithCancellation(cancellationToken).ConfigureDefaultAwait();

            TouchSocketModbusThrowHelper.ThrowIfNotSuccess(response.ErrorCode);

            response.Request = request;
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
            this.m_modbusRequest = default;
            this.m_semaphoreSlimForRequest.Release();
        }
    }

    /// <inheritdoc/>
    protected override async Task OnSerialConnecting(ConnectingEventArgs e)
    {
        this.SetAdapter(new ModbusRtuAdapter(this.FunctionHandlerRegistry));
        await base.OnSerialConnecting(e).ConfigureDefaultAwait();
    }

    #region 字段

    private readonly SemaphoreSlim m_semaphoreSlimForRequest = new SemaphoreSlim(1, 1);
    private TaskCompletionSource<ModbusRtuResponse> m_waitDataAsync;

    #endregion 字段

    /// <inheritdoc/>
#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder))]
#endif
    protected override async ValueTask OnSerialReceived(ReceivedDataEventArgs e)
    {
        if (e.RequestInfo is ModbusRtuResponse response)
        {
            var result = this.SetRun(this.m_modbusRequest, response);
            if (result)
            {
                this.m_waitDataAsync?.TrySetResult(response);
            }
        }
        await base.OnSerialReceived(e).ConfigureDefaultAwait();
    }

    /// <summary>
    /// 验证Modbus请求和响应是否匹配
    /// </summary>
    /// <param name="modbusRequest">Modbus请求</param>
    /// <param name="response">Modbus响应</param>
    /// <returns>如果请求和响应匹配则返回<see langword="true"/>，否则返回<see langword="false"/></returns>
    protected virtual bool SetRun(IModbusRequest modbusRequest, IModbusResponse response)
    {
        if (modbusRequest.SlaveId != response.SlaveId)
        {
            return false;
        }

        if (modbusRequest.FunctionCode != response.FunctionCode)
        {
            return false;
        }
        return true;
    }
}