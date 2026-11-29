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

namespace TouchSocket.Mqtt.Rpc;

/// <summary>
/// MqttRpc 客户端扩展。
/// </summary>
public static class MqttRpcClientExtension
{
    /// <summary>
    /// MqttRpcActor 的依赖属性。
    /// </summary>
    public static readonly DependencyProperty<MqttRpcActor> MqttRpcActorProperty =
        new("MqttRpcActor", default);

    /// <summary>
    /// 获取会话内的 <see cref="MqttRpcActor"/>。
    /// </summary>
    /// <param name="mqttSession">Mqtt 会话。</param>
    /// <returns><see cref="MqttRpcActor"/> 实例。</returns>
    public static IMqttRpcClient GetMqttRpcClient(this IMqttSession mqttSession)
    {
        if (mqttSession.TryGetValue(MqttRpcActorProperty, out var actor))
        {
            return actor;
        }
            throw new InvalidOperationException(TouchSocket.Core.Strings.MqttRpcActorNotFound);
    }
}
