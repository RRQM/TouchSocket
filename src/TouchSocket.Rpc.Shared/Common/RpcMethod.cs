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

using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace TouchSocket.Rpc;

/// <summary>
/// Rpc函数实例
/// </summary>
public sealed class RpcMethod : Method
{
    /// <summary>注册方法上直接声明了筛选器。</summary>
    private readonly bool m_hasMethodFilters;
    /// <summary>独立的实现方法上直接声明了筛选器。</summary>
    private readonly bool m_hasTargetMethodFilters;
    /// <summary>注册类型上直接声明了筛选器。</summary>
    private readonly bool m_hasServerFilters;
    /// <summary>独立的实现类型上直接声明了筛选器。</summary>
    private readonly bool m_hasTargetServerFilters;
    /// <summary>仅在有参数的方法首次读取投影时创建，用于串行读取同一声明的反射元数据。</summary>
    private object m_parameterProjectionLock;
    private RpcAttribute[] m_rpcAttributes;
    private RpcAttribute[] m_serverRpcAttributes;

    /// <summary>
    /// 实例化一个Rpc调用函数，并在方法声明的类上操作
    /// </summary>
    [RequiresUnreferencedCode("此方法使用反射动态加载程序集，与剪裁不兼容。请改用安全的替代方法。")]
    public RpcMethod(MethodInfo methodInfo) : this(methodInfo, methodInfo.DeclaringType, methodInfo.DeclaringType)
    {
    }

    /// <summary>
    /// 实例化一个Rpc调用函数，并在指定类上操作
    /// </summary>
    public RpcMethod(MethodInfo method, [DynamicallyAccessedMembers(AOT.RpcRegister)] Type serverFromType, [DynamicallyAccessedMembers(AOT.RpcRegister)] Type serverToType) : base(method)
    {
        this.ServerFromType = serverFromType;
        this.ServerToType = serverToType;

        var parameters = method.GetParameters();
        this.Parameters = parameters.Length == 0
            ? Array.Empty<RpcParameter>()
            : Array.ConvertAll(parameters, static parameter => new RpcParameter(parameter));

        if (method.GetCustomAttributes<RpcAttribute>().Any())
        {
            this.ToMethodInfo = CodeGenerator.GetToMethodInfo(method, serverFromType, serverToType);
        }

        var hasSeparateTarget = serverFromType != serverToType;
        this.m_hasMethodFilters = method.GetCustomAttributes(typeof(IRpcActionFilter), false).Length != 0;
        this.m_hasTargetMethodFilters = hasSeparateTarget && this.ToMethodInfo != null
            && this.ToMethodInfo.GetCustomAttributes(typeof(IRpcActionFilter), false).Length != 0;
        this.m_hasServerFilters = serverFromType.GetCustomAttributes(typeof(IRpcActionFilter), false).Length != 0;
        this.m_hasTargetServerFilters = hasSeparateTarget && serverToType.GetCustomAttributes(typeof(IRpcActionFilter), false).Length != 0;

        this.HasCallContext = typeof(ITransientRpcServer).IsAssignableFrom(serverToType)
            || typeof(IScopedRpcServer).IsAssignableFrom(serverToType)
            || this.Parameters.Any(static parameter => parameter.IsCallContext);

        var reenterableAttribute = this.PrivateGetReenterableAttribute();
        this.Reenterable = reenterableAttribute?.Reenterable;
    }

    private ReenterableAttribute PrivateGetReenterableAttribute()
    {
        var reenterableAttribute = this.Info.GetCustomAttribute<ReenterableAttribute>();
        if (reenterableAttribute != null)
        {
            return reenterableAttribute;
        }

        reenterableAttribute = this.ServerFromType.GetCustomAttribute<ReenterableAttribute>();
        if (reenterableAttribute != null)
        {
            return reenterableAttribute;
        }

        reenterableAttribute = this.ServerFromType.Assembly.GetCustomAttribute<ReenterableAttribute>();
        if (reenterableAttribute != null)
        {
            return reenterableAttribute;
        }

        return null;
    }

    /// <summary>
    /// RPC 声明的参数名，首次读取时复用反射提供的原始名称。非 RPC 方法返回空引用。
    /// </summary>
    public string[] ParameterNames
    {
        get => this.GetParameterProjection(ref field, static parameter => parameter.Name);
        private set;
    }

    /// <summary>
    /// 参数集合
    /// </summary>
    public RpcParameter[] Parameters { get; private set; }

    /// <summary>
    /// RPC 声明的参数类型，ref 和 out 取元素类型。无参数时返回空数组，非 RPC 方法返回空引用。
    /// </summary>
    public Type[] ParameterTypes
    {
        get => this.GetParameterProjection(ref field, static parameter => parameter.ParameterType.GetRefOutType());
        private set;
    }

    /// <summary>从原始声明取得参数快照，避免公开的 <see cref="Parameters"/> 被替换后改变名称或类型。</summary>
    /// <remarks>首次读取在方法内部互斥，避免并发解析参数名时保留多份相同文本。后续读取直接复用可修改的数组。</remarks>
    private T[] GetParameterProjection<T>(ref T[] cache, Converter<ParameterInfo, T> convert)
    {
        var current = Volatile.Read(ref cache);
        if (current != null || this.ToMethodInfo == null)
        {
            return current;
        }

        if (this.Parameters.Length == 0)
        {
            return Array.Empty<T>();
        }

        lock (LazyInitializer.EnsureInitialized(ref this.m_parameterProjectionLock, static () => new object()))
        {
            if (cache == null)
            {
                Volatile.Write(ref cache, Array.ConvertAll(this.Info.GetParameters(), convert));
            }
            return cache;
        }
    }

    /// <summary>
    /// 是否包含调用上下文
    /// </summary>
    public bool HasCallContext { get; private set; }

    /// <summary>
    /// 获取常规Rpc参数。
    /// </summary>
    public IEnumerable<RpcParameter> GetNormalParameters()
    {
        return this.Parameters.Where(a =>
        {
            if (a.IsFromServices)
            {
                return false;
            }

            if (a.IsCallContext)
            {
                return false;
            }

            if (a.Type.IsInterface)
            {
                return false;
            }

            return true;
        });
    }

    /// <summary>
    /// Rpc属性集合
    /// </summary>
    public RpcAttribute[] RpcAttributes
    {
        get
        {
            this.m_rpcAttributes ??= this.Info.GetCustomAttributes<RpcAttribute>().ToArray();
            return this.m_rpcAttributes;
        }
    }

    /// <summary>
    /// 注册类型
    /// </summary>
    public Type ServerFromType { get; private set; }

    /// <summary>
    /// 获取是否允许重新进入的标志。
    /// </summary>
    /// <value>
    /// 如果允许重新进入，则为 true；如果不允许重新进入，则为 false；如果未定义，则为 null。
    /// </value>
    public bool? Reenterable { get; }

    /// <summary>
    /// Rpc服务属性集合
    /// </summary>
    public RpcAttribute[] ServerRpcAttributes
    {
        get
        {
            this.m_serverRpcAttributes ??= this.ServerFromType.GetCustomAttributes<RpcAttribute>().ToArray();
            return this.m_serverRpcAttributes;
        }
    }

    /// <summary>
    /// 实例类型
    /// </summary>
    public Type ServerToType { get; private set; }

    /// <summary>
    /// 实现方法。
    /// </summary>
    public MethodInfo ToMethodInfo { get; }

    /// <summary>
    /// 获取指定类型属性标签
    /// </summary>
    /// <typeparam name="T"></typeparam>
    public T GetAttribute<T>()
    {
        var attribute = this.GetAttribute(typeof(T));
        return attribute != null ? (T)attribute : default;
    }

    /// <summary>
    /// 获取指定类型属性标签
    /// </summary>
    public object GetAttribute(Type attributeType)
    {
        attributeType.GetCustomAttributesData();
        object attribute = this.RpcAttributes.FirstOrDefault((a) => attributeType.IsAssignableFrom(a.GetType()));
        if (attribute != null)
        {
            return attribute;
        }

        attribute = this.ServerRpcAttributes.FirstOrDefault((a) => attributeType.IsAssignableFrom(a.GetType()));
        return attribute ?? default;
    }

    /// <summary>
    /// 描述属性
    /// </summary>
    public string GetDescription()
    {
        return this.Info.GetCustomAttribute<DescriptionAttribute>()?.Description;
    }

    /// <summary>
    /// 筛选器
    /// </summary>
    /// <param name="filters">全局筛选器</param>
    /// <param name="resolver">IoC解析器。</param>
    public IReadOnlyList<IRpcActionFilter> GetFilters(IReadOnlyList<Type> filters, IServiceProvider resolver)
    {
        if (this.m_hasMethodFilters || this.m_hasTargetMethodFilters || this.m_hasServerFilters || this.m_hasTargetServerFilters || filters.Count > 0)
        {
            var actionFilters = new List<IRpcActionFilter>();
            if (this.m_hasMethodFilters)
            {
                foreach (var item in this.Info.GetCustomAttributes(typeof(IRpcActionFilter), false))
                {
                    AddActionFilter((IRpcActionFilter)item, ref actionFilters);
                }
            }

            if (this.m_hasTargetMethodFilters)
            {
                foreach (var item in this.ToMethodInfo.GetCustomAttributes(typeof(IRpcActionFilter), false))
                {
                    AddActionFilter((IRpcActionFilter)item, ref actionFilters);
                }
            }

            if (this.m_hasServerFilters)
            {
                foreach (var item in this.ServerFromType.GetCustomAttributes(typeof(IRpcActionFilter), false))
                {
                    AddActionFilter((IRpcActionFilter)item, ref actionFilters);
                }
            }

            if (this.m_hasTargetServerFilters)
            {
                foreach (var item in this.ServerToType.GetCustomAttributes(typeof(IRpcActionFilter), false))
                {
                    AddActionFilter((IRpcActionFilter)item, ref actionFilters);
                }
            }

            //全局筛选器
            foreach (var filterType in filters)
            {
                var filter = resolver.GetService(filterType);
                AddActionFilter(Unsafe.As<object, IRpcActionFilter>(ref filter), ref actionFilters);
            }
            return actionFilters;
        }
        return [];
    }

    private static void AddActionFilter(IRpcActionFilter filter, ref List<IRpcActionFilter> filters)
    {
        foreach (var item in filters)
        {
            if (item.GetType() == filter.GetType())
            {
                //同一类型
                return;
            }

            foreach (var item2 in item.MutexAccessTypes)
            {
                if (item2.IsAssignableFrom(filter.GetType()))
                {
                    return;
                }
            }
        }

        filters.Add(filter);
    }
}
