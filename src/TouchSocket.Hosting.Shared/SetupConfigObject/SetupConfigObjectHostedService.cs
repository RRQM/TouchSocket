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

using Microsoft.Extensions.Hosting;

namespace TouchSocket.Hosting;

/// <summary>
/// SetupObjectHostedService
/// </summary>
public class SetupConfigObjectHostedService<TConfigObject> : IHostedService where TConfigObject : ISetupConfigObject
{
    private TouchSocketConfig m_config;
    private TConfigObject m_configObject;
    private IServiceProvider m_resolver;

    /// <summary>
    /// Config配置
    /// </summary>
    public TouchSocketConfig Config => this.m_config;

    /// <summary>
    /// 实际对象。
    /// </summary>
    public TConfigObject ConfigObject => this.m_configObject;

    /// <summary>
    /// IServiceProvider
    /// </summary>
    public IServiceProvider ServiceProvider => this.m_resolver;

    #region Internal

    internal void SetConfig(TouchSocketConfig config)
    {
        this.m_config = config;
    }

    internal void SetObject(TConfigObject configObject)
    {
        this.m_configObject = configObject;
    }

    internal void SetServiceProvider(IServiceProvider resolver)
    {
        this.m_resolver = resolver;
        this.OnSetServiceProvider(this.ServiceProvider);
    }

    #endregion Internal

    /// <summary>
    /// 在设置完成<see cref="IServiceProvider"/>时调用。
    /// </summary>
    protected virtual void OnSetServiceProvider(IServiceProvider resolver)
    {
    }

    /// <summary>
    /// 启动Host。并且调用<see cref="ISetupConfigObject.SetupAsync(TouchSocketConfig)"/>
    /// </summary>
    public virtual async Task StartAsync(CancellationToken cancellationToken)
    {
        var config = this.m_config.Clone();
        config.SetServiceProvider(this.m_resolver);
#if NET8_0_OR_GREATER
        if (!config.TryGetValue(TouchSocketCoreConfigExtension.MeterFactoryProperty, out var meterFactory) || meterFactory == null)
        {
            var hostMeterFactory = TouchSocketDiagnostics.ResolveMeterFactory(this.m_resolver);
            if (hostMeterFactory != null)
            {
                config.SetMeterFactory(hostMeterFactory);
            }
        }
#endif
        await this.m_configObject.SetupAsync(config).ConfigureDefaultAwait();
    }

    /// <inheritdoc/>
    public virtual Task StopAsync(CancellationToken cancellationToken)
    {
        this.m_configObject.Dispose();
        return Task.CompletedTask;
    }
}
