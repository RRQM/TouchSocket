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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace TouchSocket.Core;

/// <summary>
/// 具有设置配置的对象
/// </summary>
public abstract class SetupConfigObject : ServiceProviderConfigObject, ISetupConfigObject
{
    private TouchSocketConfig m_config;
    private ILogger m_configuredLogger;
    private ServiceProvider m_ownedProvider;
    private IPluginManager m_pluginManager;
    private IServiceScope m_serviceScope;

    /// <inheritdoc/>
    public override TouchSocketConfig Config => this.m_config;

    /// <inheritdoc/>
    public override IPluginManager PluginManager => this.m_pluginManager;

    /// <inheritdoc/>
    public override IServiceProvider ServiceProvider => this.m_serviceScope.ServiceProvider;

    /// <inheritdoc/>
    public async Task SetupAsync(TouchSocketConfig config)
    {
        this.ThrowIfDisposed();

        this.ClearConfig();

        try
        {
            this.BuildConfig(config);

            await this.PluginManager.RaiseILoadingConfigPluginAsync(this.ServiceProvider, this, new ConfigEventArgs(config)).ConfigureDefaultAwait();
            this.LoadConfig(config);
            await this.PluginManager.RaiseILoadedConfigPluginAsync(this.ServiceProvider, this, new ConfigEventArgs(config)).ConfigureDefaultAwait();
        }
        catch
        {
            this.ClearConfig();
            throw;
        }
    }

    /// <inheritdoc/>
    protected override void SafetyDispose(bool disposing)
    {
        if (disposing)
        {
            this.ClearConfig();
        }
        base.SafetyDispose(disposing);
    }

    /// <summary>
    /// 加载配置
    /// </summary>
    /// <param name="config">要加载的配置对象</param>
    protected virtual void LoadConfig(TouchSocketConfig config)
    {
    }

    private void BuildConfig(TouchSocketConfig config)
    {
        this.m_config = config ?? throw new ArgumentNullException(nameof(config));

        var provider = config.ServiceProvider;
        if (provider is null)
        {
            IServiceCollection services = new ServiceCollection();
            if (config.ServiceCollection is { } configuredServices)
            {
                foreach (var descriptor in configuredServices)
                {
                    services.Add(descriptor);
                }
            }

            services.AddLoggerInfrastructure();
            config.GetValue(TouchSocketCoreConfigExtension.ConfigureContainerProperty)?.Invoke(services);
            provider = this.m_ownedProvider = services.BuildServiceProvider();
        }

        this.m_serviceScope = provider.CreateScope();

        this.m_pluginManager = new PluginManager(this.ServiceProvider);

        if (this.m_config.GetValue(TouchSocketCoreConfigExtension.ConfigurePluginsProperty) is Action<IPluginManager> actionPluginManager)
        {
            actionPluginManager.Invoke(this.m_pluginManager);
        }

        if (this.Logger is null)
        {
            this.Logger = this.m_configuredLogger = this.ServiceProvider.GetLogger(this.GetType());
        }
    }

    private void ClearConfig()
    {
        this.m_pluginManager.SafeDispose();
        this.m_serviceScope.SafeDispose();
        this.m_ownedProvider.SafeDispose();
        this.m_config.SafeDispose();
        this.m_pluginManager = null;
        this.m_serviceScope = null;
        this.m_ownedProvider = null;
        this.m_config = null;

        if (ReferenceEquals(this.Logger, this.m_configuredLogger))
        {
            this.Logger = null;
        }
        this.m_configuredLogger = null;
    }
}
