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
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace TouchSocket.Core;

/// <summary>
/// 表示插件管理器。
/// </summary>
public sealed class PluginManager : DisposableObject, IPluginManager
{
    private readonly Lock m_locker = new Lock();
    private readonly IServiceScope m_serviceScope;
    private readonly Dictionary<Type, PluginInvokeLine> m_pluginMethods = new Dictionary<Type, PluginInvokeLine>();
    private readonly Dictionary<Type, IPlugin> m_loadingSingletons = new Dictionary<Type, IPlugin>();

    private List<IPlugin> m_plugins = new List<IPlugin>();

    /// <summary>
    /// 表示插件管理器
    /// </summary>
    public PluginManager(IServiceProvider resolver)
    {
        this.m_serviceScope = resolver.CreateScope();
        this.Enable = true;
    }

    /// <inheritdoc/>
    public bool Enable { get; set; }

    /// <inheritdoc/>
    public IEnumerable<IPlugin> Plugins => this.m_plugins;

    /// <inheritdoc/>
    public IServiceProvider ServiceProvider => this.m_serviceScope.ServiceProvider;

    /// <inheritdoc/>
    public void Add([DynamicallyAccessedMembers(AOT.PluginMemberType)] Type pluginType, Func<object, PluginEventArgs, Task> pluginInvokeHandler, Delegate sourceDelegate = default)
    {
        lock (this.m_locker)
        {
            var pluginInvokeLine = this.GetPluginInvokeLine(pluginType);
            pluginInvokeLine.Add(new PluginEntity(pluginInvokeHandler, sourceDelegate ?? pluginInvokeHandler));
        }
    }

    /// <inheritdoc/>
    public IPlugin Add([DynamicallyAccessedMembers(AOT.PluginMemberType)] Type pluginType)
    {
        ThrowHelper.ThrowIfNull(pluginType, nameof(pluginType));
        return this.AddCore(pluginType, null);
    }

    /// <inheritdoc/>
    public void Add<[DynamicallyAccessedMembers(AOT.PluginMemberType)] TPlugin>(TPlugin plugin) where TPlugin : class, IPlugin
    {
        ThrowHelper.ThrowIfNull(plugin, nameof(plugin));
        this.AddCore(typeof(TPlugin), plugin);
    }

    [UnconditionalSuppressMessage("AOT", "IL2075", Justification = "pluginInterface类型可确定，AOT下不会丢失Method")]
    [UnconditionalSuppressMessage("AOT", "IL2026", Justification = "Method方法在AOT确定")]
    private IPlugin AddCore([DynamicallyAccessedMembers(AOT.PluginMemberType)] Type pluginType, IPlugin plugin)
    {
        lock (this.m_locker)
        {
            this.ThrowIfDisposed();
            var option = pluginType.GetCustomAttribute<PluginOptionAttribute>();
            var fromIoc = plugin == null && option?.FromIoc == true;
            var singleton = !fromIoc && option?.Singleton == true;
            if (singleton)
            {
                // Loaded 允许嵌套注册。正在加载的单例可复用，但尚不能参与派发。
                if (this.m_loadingSingletons.TryGetValue(pluginType, out var loading))
                {
                    return loading;
                }

                foreach (var item in this.m_plugins)
                {
                    if (item.GetType() == pluginType)
                    {
                        return item;
                    }
                }
            }

            var createInstance = !fromIoc && plugin == null;
            if (createInstance)
            {
                plugin = (IPlugin)ActivatorUtilities.CreateInstance(this.ServiceProvider, pluginType);
            }

            try
            {
                if (singleton)
                {
                    this.m_loadingSingletons.Add(pluginType, plugin);
                }

                // 先准备全部调用器，确保构造调用器或 Loaded 失败时没有半注册的处理器。
                var handlers = new List<PluginEntity>();
                foreach (var contract in pluginType.GetInterfaces())
                {
                    if (!IsPluginInterface(contract))
                    {
                        continue;
                    }

                    foreach (var info in contract.GetMethods())
                    {
                        if (IsPluginMethod(info))
                        {
                            var method = new Method(info);
                            var entity = fromIoc ? new PluginEntity(method, pluginType, this) : new PluginEntity(method, plugin);
                            handlers.Add(entity);
                        }
                    }
                }

                plugin?.Loaded(this);
                this.ThrowIfDisposed();
                if (plugin != null)
                {
                    this.m_plugins.Add(plugin);
                }
                foreach (var handler in handlers)
                {
                    this.GetPluginInvokeLine(handler.Method.Info.DeclaringType).Add(handler);
                }
                return plugin;
            }
            catch
            {
                if (createInstance)
                {
                    plugin.SafeDispose();
                }
                throw;
            }
            finally
            {
                if (singleton)
                {
                    this.m_loadingSingletons.Remove(pluginType);
                }
            }
        }
    }

    /// <inheritdoc/>
    public int GetFromIocCount([DynamicallyAccessedMembers(AOT.PluginMemberType)] Type pluginType)
    {
        if (!this.Enable)
        {
            return 0;
        }

        return this.m_pluginMethods.TryGetValue(pluginType, out var pluginInvokeLine) ? pluginInvokeLine.FromIocCount : 0;
    }

    /// <inheritdoc/>
    public int GetPluginCount([DynamicallyAccessedMembers(AOT.PluginMemberType)] Type pluginType)
    {
        return this.m_pluginMethods.TryGetValue(pluginType, out var pluginModel) ? pluginModel.GetPluginEntities().Length : 0;
    }

    /// <inheritdoc/>
    public ValueTask<bool> RaiseAsync([DynamicallyAccessedMembers(AOT.PluginMemberType)] Type pluginType, IServiceProvider resolver, object sender, PluginEventArgs e)
    {
        if (!this.Enable)
        {
            return new ValueTask<bool>(false);
        }

        if (e.Handled)
        {
            return new ValueTask<bool>(true);
        }

        return !this.m_pluginMethods.TryGetValue(pluginType, out var pluginInvokeLine)
          ? new ValueTask<bool>(false)
            : this.RaisePluginAsync(pluginInvokeLine, resolver, sender, e);
    }

    /// <inheritdoc/>
    public void Remove(IPlugin plugin)
    {
        // 按次从容器解析的插件没有固定实例，Add 返回的 null 不能作为移除依据。
        if (plugin == null)
        {
            return;
        }

        lock (this.m_locker)
        {
            for (var i = 0; i < this.m_plugins.Count; i++)
            {
                if (!ReferenceEquals(this.m_plugins[i], plugin))
                {
                    continue;
                }

                var list = new List<IPlugin>(this.m_plugins);
                list.RemoveAt(i);
                this.m_plugins = list;
                foreach (var line in this.m_pluginMethods.Values)
                {
                    line.Remove(plugin);
                }
                plugin.Unloaded(this);
                return;
            }
        }
    }

    /// <inheritdoc/>
    public void Remove([DynamicallyAccessedMembers(AOT.PluginMemberType)] Type pluginType, Delegate func)
    {
        lock (this.m_locker)
        {
            var pluginInvokeLine = this.GetPluginInvokeLine(pluginType);

            pluginInvokeLine.Remove(func);
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (this.m_locker)
            {
                foreach (var item in this.m_plugins)
                {
                    item.SafeDispose();
                }
                this.m_pluginMethods.Clear();
                this.m_plugins.Clear();
                this.m_serviceScope.SafeDispose();
            }
        }
        base.Dispose(disposing);
    }

    private static bool IsPluginInterface(Type type)
    {
        return type != typeof(IPlugin) && typeof(IPlugin).IsAssignableFrom(type);
    }

    private static bool IsPluginMethod(MethodInfo methodInfo)
    {
        return methodInfo.GetParameters().Length == 2 && typeof(PluginEventArgs).IsAssignableFrom(methodInfo.GetParameters()[1].ParameterType) && methodInfo.ReturnType == typeof(Task);
    }

    private PluginInvokeLine GetPluginInvokeLine(Type interfaceType)
    {
        if (!this.m_pluginMethods.TryGetValue(interfaceType, out var pluginModel))
        {
            pluginModel = new PluginInvokeLine();
            this.m_pluginMethods.Add(interfaceType, pluginModel);
        }
        return pluginModel;
    }

    private ValueTask<bool> RaisePluginAsync(PluginInvokeLine pluginInvokeLine, IServiceProvider resolver, object sender, PluginEventArgs e)
    {
        e.LoadModel(pluginInvokeLine.GetPluginEntities(), sender, resolver ?? this.ServiceProvider);
        var task = e.InvokeNext();
#if NET6_0_OR_GREATER || NETSTANDARD2_1_OR_GREATER
        if (task.IsCompletedSuccessfully)
#else
        if (task.Status == TaskStatus.RanToCompletion)
#endif
        {
            // 用户代码始终在 PluginEntity 的 async 边界内执行；同步成功时直接返回结果。
            return new ValueTask<bool>(e.Handled);
        }
        return AwaitRaiseAsync(task, e);
    }

#if NET6_0_OR_GREATER
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.PoolingAsyncValueTaskMethodBuilder<>))]
#endif
    private static async ValueTask<bool> AwaitRaiseAsync(Task task, PluginEventArgs e)
    {
        await task.ConfigureDefaultAwait();
        return e.Handled;
    }
}
