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
/// <summary>
/// 基于 TCP 的 Mqtt 服务端。
/// </summary>
public class MqttTcpService : MqttTcpServiceBase
{
    private readonly MqttBroker m_mqttBroker = new();

    /// <inheritdoc/>
    public override MqttBroker MqttBroker => this.m_mqttBroker;

    /// <inheritdoc/>
    protected override void LoadConfig(TouchSocketConfig config)
    {
        base.LoadConfig(config);
        this.m_mqttBroker.LoadConfig(config.GetValue(MqttConfigExtension.MqttBrokerOptionProperty) ?? new MqttBrokerOption());
    }

    /// <summary>等待连接退出前取消外部保留写入，连接退出后释放代理。</summary>
    protected override void SafetyDispose(bool disposing)
    {
        try
        {
            if (disposing)
            {
                this.m_mqttBroker.CancelRetainedWrites();
            }

            base.SafetyDispose(disposing);
        }
        finally
        {
            if (disposing)
            {
                this.m_mqttBroker.Dispose();
            }
        }
    }
}
