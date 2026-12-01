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

namespace TouchSocket.Core;

/// <summary>
/// 配置文件基类
/// </summary>
public class TouchSocketConfig : DependencyObject, ICloneable
{
    internal IServiceCollection ServiceCollection { get; private set; }

    internal IServiceProvider ServiceProvider { get; private set; }

    /// <summary>
    /// 设置用于构建服务提供者的服务集合。
    /// </summary>
    public TouchSocketConfig SetServiceCollection(IServiceCollection services)
    {
        this.ThrowIfDisposed();
        this.ServiceCollection = services;
        return this;
    }

    /// <summary>
    /// 使用由调用者管理生命周期的服务提供者。
    /// </summary>
    public TouchSocketConfig SetServiceProvider(IServiceProvider provider)
    {
        this.ThrowIfDisposed();
        this.ServiceProvider = provider;
        return this;
    }

    /// <summary>
    /// 克隆配置依赖项，并返回一个新的克隆对象。
    /// </summary>
    public TouchSocketConfig Clone()
    {
        this.ThrowIfDisposed();

        var config = new TouchSocketConfig
        {
            ServiceCollection = this.ServiceCollection,
            ServiceProvider = this.ServiceProvider
        };
        this.CloneTo(config, true);
        return config;
    }

    object ICloneable.Clone()
    {
        return this.Clone();
    }

    /// <inheritdoc/>
    protected override void SafetyDispose(bool disposing)
    {
        if (disposing)
        {
            this.ServiceCollection = null;
            this.ServiceProvider = null;
        }

        base.SafetyDispose(disposing);
    }
}
