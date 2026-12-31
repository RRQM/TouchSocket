// ------------------------------------------------------------------------------
// 此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
// 源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
// CSDN博客：https://blog.csdn.net/qq_40374647
// 哔哩哔哩视频：https://space.bilibili.com/94253567
// Gitee源代码仓库：https://gitee.com/RRQM_Home
// Github源代码仓库：https://github.com/RRQM
// API首页：https://touchsocket.net/
// 交流QQ群：234762506
// 感谢您的下载和使用
// ------------------------------------------------------------------------------

#if NET8_0_OR_GREATER
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Reflection;
using System.Runtime.CompilerServices;
#endif
#if NET9_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
#endif

namespace TouchSocket.Core;

/// <summary>
/// 提供 TouchSocket 原生可观测性（Metrics 与 Tracing）的名称常量、标准标签键与裁剪开关。
/// 仅在 .NET 8.0 及以上运行时启用实际指标与链路追踪，旧目标框架下静态裁剪为零开销空桩。
/// </summary>
public static class TouchSocketDiagnostics
{
    /// <summary>
    /// W3C Trace Context 的 <c>traceparent</c> 键名。
    /// </summary>
    public const string TraceParentName = "traceparent";

    /// <summary>
    /// W3C Trace Context 的 <c>tracestate</c> 键名。
    /// </summary>
    public const string TraceStateName = "tracestate";

    /// <summary>
    /// Sockets、通用传输与 TLS 层的 Meter / ActivitySource 名称。
    /// </summary>
    public const string SocketsName = "TouchSocket.Sockets";

    /// <summary>
    /// HTTP 与 WebSocket 层的 Meter / ActivitySource 名称。
    /// </summary>
    public const string HttpName = "TouchSocket.Http";

    /// <summary>
    /// DMTP 与 DMTP RPC 层的 Meter / ActivitySource 名称。
    /// </summary>
    public const string DmtpName = "TouchSocket.Dmtp";

    /// <summary>
    /// MQTT 客户端与 Broker 层的 Meter / ActivitySource 名称。
    /// </summary>
    public const string MqttName = "TouchSocket.Mqtt";

    /// <summary>
    /// MCP 服务端与客户端层的 Meter / ActivitySource 名称。
    /// </summary>
    public const string McpName = "TouchSocket.Mcp";

    /// <summary>
    /// 工业协议（OPC UA、Modbus、S7、PlcBridges、SEMI HSMS）的 Meter / ActivitySource 名称。
    /// </summary>
    public const string IndustrialName = "TouchSocket.Industrial";

    /// <summary>
    /// RPC 家族（Core RPC、限流、WebApi、JsonRpc、XmlRpc、Mqtt.Rpc）的 Meter / ActivitySource 名称。
    /// </summary>
    public const string RpcName = "TouchSocket.Rpc";

    /// <summary>
    /// Redis 客户端与服务端的 Meter / ActivitySource 名称。
    /// </summary>
    public const string RedisName = "TouchSocket.Redis";

    /// <summary>
    /// CoAP 客户端与服务端的 Meter / ActivitySource 名称。
    /// </summary>
    public const string CoapName = "TouchSocket.CoAP";

    /// <summary>
    /// Socket.IO 客户端与服务端的 Meter / ActivitySource 名称。
    /// </summary>
    public const string SocketIoName = "TouchSocket.SocketIo";

    /// <summary>
    /// SSH / SFTP 客户端与服务端的 Meter / ActivitySource 名称。
    /// </summary>
    public const string SshName = "TouchSocket.Ssh";

    /// <summary>
    /// SMB 客户端与服务端的 Meter / ActivitySource 名称。
    /// </summary>
    public const string SmbName = "TouchSocket.Smb";

    /// <summary>
    /// 所有内置 Meter 名称的只读集合，便于一键注册到 OpenTelemetry 或自定义监听器。
    /// </summary>
    public static IReadOnlyList<string> AllMeterNames { get; } = Array.AsReadOnly(new[]
    {
        SocketsName,
        HttpName,
        DmtpName,
        MqttName,
        McpName,
        IndustrialName,
        RpcName,
        RedisName,
        CoapName,
        SocketIoName,
        SshName,
        SmbName
    });

    /// <summary>
    /// 所有内置 ActivitySource 名称的只读集合，便于一键注册到 OpenTelemetry 或自定义监听器。
    /// </summary>
    public static IReadOnlyList<string> AllActivitySourceNames { get; } = Array.AsReadOnly(new[]
    {
        SocketsName,
        HttpName,
        DmtpName,
        MqttName,
        McpName,
        IndustrialName,
        RpcName,
        RedisName,
        CoapName,
        SocketIoName,
        SshName,
        SmbName
    });

    /// <summary>
    /// 获取当前运行时是否启用原生 Metrics 指标采集。
    /// 可通过 AppContext 开关 <c>TouchSocket.Diagnostics.MetricsEnabled</c> 设为 <see langword="false"/> 关闭。
    /// </summary>
#if NET9_0_OR_GREATER
    [FeatureSwitchDefinition("TouchSocket.Diagnostics.MetricsEnabled")]
#endif
    public static bool MetricsEnabled =>
#if NET8_0_OR_GREATER
        !AppContext.TryGetSwitch("TouchSocket.Diagnostics.MetricsEnabled", out var enabled) || enabled;
#else
        false;
#endif

    /// <summary>
    /// 获取当前运行时是否启用原生 Tracing 分布式链路追踪。
    /// 可通过 AppContext 开关 <c>TouchSocket.Diagnostics.TracingEnabled</c> 设为 <see langword="false"/> 关闭。
    /// </summary>
#if NET9_0_OR_GREATER
    [FeatureSwitchDefinition("TouchSocket.Diagnostics.TracingEnabled")]
#endif
    public static bool TracingEnabled =>
#if NET8_0_OR_GREATER
        !AppContext.TryGetSwitch("TouchSocket.Diagnostics.TracingEnabled", out var enabled) || enabled;
#else
        false;
#endif

    /// <summary>
    /// 将异常映射为低基数错误类型字符串，适用于 Metrics 与 Tracing 的 <c>error.type</c> 标签。
    /// </summary>
    /// <param name="exception">发生的异常。</param>
    /// <returns>低基数错误分类名称；异常为空时返回 <see langword="null"/>。</returns>
    public static string GetErrorType(Exception exception)
    {
        if (exception == null)
        {
            return null;
        }

        if (exception is OperationCanceledException)
        {
            return "canceled";
        }

        if (exception is TimeoutException)
        {
            return "timeout";
        }

        return exception.GetType().Name;
    }

#if NET8_0_OR_GREATER
    private static readonly string s_version = ResolveVersion();

    /// <summary>
    /// 获取供 Meter 与 ActivitySource 使用的版本号（安全回退为 <see langword="null"/>）。
    /// </summary>
    public static string InstrumentationVersion => s_version;

    private static string ResolveVersion()
    {
        try
        {
            var attrs = typeof(TouchSocketMetadata).Assembly.GetCustomAttributes(typeof(AssemblyMetadataAttribute), false);
            for (var i = 0; i < attrs.Length; i++)
            {
                if (attrs[i] is AssemblyMetadataAttribute meta && meta.Key == "TouchSocketVersion")
                {
                    return meta.Value;
                }
            }
        }
        catch
        {
            // 忽略极端宿主环境下元数据缺失。
        }

        return null;
    }

    /// <summary>
    /// 创建带 TouchSocket 版本号的 <see cref="Meter"/>，优先使用容器提供的 <see cref="IMeterFactory"/>。
    /// </summary>
    /// <param name="name">Meter 名称。</param>
    /// <param name="meterFactory">可选的 <see cref="IMeterFactory"/>。</param>
    /// <returns>创建的 <see cref="Meter"/> 实例。</returns>
    public static Meter CreateMeter(string name, IMeterFactory meterFactory = null)
    {
        if (meterFactory != null)
        {
            return meterFactory.Create(name, s_version);
        }

        return new Meter(name, s_version);
    }

    /// <summary>
    /// 从服务提供器中解析可选的 <see cref="IMeterFactory"/>。
    /// </summary>
    /// <param name="serviceProvider">服务提供器。</param>
    /// <returns>解析到的 <see cref="IMeterFactory"/>，不存在时返回 <see langword="null"/>。</returns>
    public static IMeterFactory ResolveMeterFactory(IServiceProvider serviceProvider)
    {
        if (serviceProvider == null)
        {
            return null;
        }

        return serviceProvider.GetService(typeof(IMeterFactory)) as IMeterFactory;
    }

    /// <summary>
    /// 创建带 TouchSocket 版本号的 <see cref="ActivitySource"/>。
    /// </summary>
    /// <param name="name">ActivitySource 名称。</param>
    /// <returns>创建的 <see cref="ActivitySource"/> 实例。</returns>
    public static ActivitySource CreateActivitySource(string name)
    {
        return new ActivitySource(name, s_version);
    }

    /// <summary>
    /// 解析 W3C <c>traceparent</c> 与 <c>tracestate</c> 字符串为父级 <see cref="ActivityContext"/>。
    /// </summary>
    /// <param name="traceParent">W3C traceparent 字符串。</param>
    /// <param name="traceState">可选的 W3C tracestate 字符串。</param>
    /// <param name="parentContext">解析成功时输出父上下文。</param>
    /// <returns>解析成功返回 <see langword="true"/>。</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryParseTraceContext(string traceParent, string traceState, out ActivityContext parentContext)
    {
        if (string.IsNullOrEmpty(traceParent))
        {
            parentContext = default;
            return false;
        }

        return ActivityContext.TryParse(traceParent, traceState, out parentContext);
    }

    /// <summary>
    /// 在指定 <see cref="Activity"/> 上标记异常错误状态与低基数 <c>error.type</c> 标签。
    /// </summary>
    /// <param name="activity">目标 Activity，允许为 <see langword="null"/>。</param>
    /// <param name="exception">发生的异常。</param>
    public static void RecordError(Activity activity, Exception exception)
    {
        if (activity == null || exception == null)
        {
            return;
        }

        activity.SetStatus(ActivityStatusCode.Error, exception.Message);
        activity.SetTag(TagNames.ErrorType, GetErrorType(exception));
    }

    /// <summary>
    /// 在指定 <see cref="Activity"/> 上标记非异常错误状态与错误分类。
    /// </summary>
    /// <param name="activity">目标 Activity，允许为 <see langword="null"/>。</param>
    /// <param name="errorType">低基数错误分类。</param>
    /// <param name="description">可选错误描述。</param>
    public static void RecordError(Activity activity, string errorType, string description = null)
    {
        if (activity == null)
        {
            return;
        }

        activity.SetStatus(ActivityStatusCode.Error, description);
        if (!string.IsNullOrEmpty(errorType))
        {
            activity.SetTag(TagNames.ErrorType, errorType);
        }
    }
#endif

    /// <summary>
    /// 标准低基数角色标签值。
    /// </summary>
    public static class Roles
    {
        /// <summary>客户端角色。</summary>
        public const string Client = "client";

        /// <summary>服务端角色。</summary>
        public const string Server = "server";
    }

    /// <summary>
    /// 标准低基数传输承载标签值。
    /// </summary>
    public static class Transports
    {
        /// <summary>TCP 承载。</summary>
        public const string Tcp = "tcp";

        /// <summary>UDP 承载。</summary>
        public const string Udp = "udp";

        /// <summary>QUIC 承载。</summary>
        public const string Quic = "quic";

        /// <summary>系统 MsQuic 承载。</summary>
        public const string MsQuic = "msquic";

        /// <summary>KCP 承载。</summary>
        public const string Kcp = "kcp";

        /// <summary>命名管道承载。</summary>
        public const string NamedPipe = "pipe";

        /// <summary>Unix Domain Socket 承载。</summary>
        public const string Unix = "unix";

        /// <summary>进程内内存承载。</summary>
        public const string Memory = "memory";

        /// <summary>跨进程共享内存承载。</summary>
        public const string SharedMemory = "shm";

        /// <summary>串口承载。</summary>
        public const string Serial = "serial";

        /// <summary>WebSocket 承载。</summary>
        public const string WebSocket = "websocket";

        /// <summary>通用流承载。</summary>
        public const string Stream = "stream";
    }

    /// <summary>
    /// 标准标签键常量。高基数标签仅用于 Activity（Span），禁止放入 Meter。
    /// </summary>
    public static class TagNames
    {
        /// <summary>传输承载类型（低基数）。</summary>
        public const string NetworkTransport = "network.transport";

        /// <summary>应用协议名称（低基数）。</summary>
        public const string NetworkProtocolName = "network.protocol.name";

        /// <summary>应用协议版本（低基数）。</summary>
        public const string NetworkProtocolVersion = "network.protocol.version";

        /// <summary>对端地址（高基数，仅限 Activity）。</summary>
        public const string NetworkPeerAddress = "network.peer.address";

        /// <summary>对端端口（高基数，仅限 Activity）。</summary>
        public const string NetworkPeerPort = "network.peer.port";

        /// <summary>通信角色（低基数）。</summary>
        public const string Role = "touchsocket.role";

        /// <summary>会话标识（高基数，仅限 Activity）。</summary>
        public const string SessionId = "touchsocket.session.id";

        /// <summary>连接关闭分类（低基数）。</summary>
        public const string CloseKind = "touchsocket.close.kind";

        /// <summary>操作结果分类（低基数）。</summary>
        public const string Outcome = "touchsocket.outcome";

        /// <summary>错误类型（低基数）。</summary>
        public const string ErrorType = "error.type";

        /// <summary>TLS 引擎类型（低基数）。</summary>
        public const string TlsEngine = "tls.engine";

        /// <summary>TLS 协商协议版本（低基数）。</summary>
        public const string TlsProtocolVersion = "tls.protocol.version";

        /// <summary>TLS 是否复用会话（低基数）。</summary>
        public const string TlsResumed = "tls.resumed";

        /// <summary>TLS ALPN 协议（仅限 Activity）。</summary>
        public const string TlsAlpn = "tls.alpn";

        /// <summary>HTTP 请求方法（低基数）。</summary>
        public const string HttpMethod = "http.request.method";

        /// <summary>HTTP 路由模板（低基数，适用于 WebApi / 路由匹配）。</summary>
        public const string HttpRoute = "http.route";

        /// <summary>HTTP 响应状态码（低基数）。</summary>
        public const string HttpStatusCode = "http.response.status_code";

        /// <summary>HTTP 请求路径（高基数，仅限 Activity）。</summary>
        public const string UrlPath = "url.path";

        /// <summary>RPC 系统名称（低基数）。</summary>
        public const string RpcSystem = "rpc.system";

        /// <summary>RPC 方法标识（低基数，仅限已注册方法名）。</summary>
        public const string RpcMethod = "rpc.method";

        /// <summary>RPC 状态（低基数）。</summary>
        public const string RpcStatus = "touchsocket.rpc.status";

        /// <summary>RPC 限流策略名称（低基数）。</summary>
        public const string RpcRateLimitPolicy = "touchsocket.rpc.rate_limit.policy";

        /// <summary>MCP 方法名（低基数）。</summary>
        public const string McpMethod = "mcp.method";

        /// <summary>MCP 工具名（低基数）。</summary>
        public const string McpToolName = "mcp.tool.name";

        /// <summary>MQTT QoS 级别（低基数）。</summary>
        public const string MqttQos = "mqtt.qos";

        /// <summary>MQTT 消息丢弃原因（低基数）。</summary>
        public const string MqttDropReason = "mqtt.drop_reason";

        /// <summary>MQTT 主题（高基数，仅限 Activity）。</summary>
        public const string MqttTopic = "mqtt.topic";

        /// <summary>工业协议名（低基数）。</summary>
        public const string IndustrialProtocol = "industrial.protocol";

        /// <summary>工业操作名（低基数）。</summary>
        public const string IndustrialOperation = "industrial.operation";

        /// <summary>工业批处理项数（仅限 Activity）。</summary>
        public const string IndustrialItemCount = "industrial.item.count";

        /// <summary>数据库系统名称（低基数，如 redis）。</summary>
        public const string DbSystem = "db.system";

        /// <summary>数据库操作名称（低基数，如 GET/SET）。</summary>
        public const string DbOperationName = "db.operation.name";

        /// <summary>CoAP 请求方法（低基数）。</summary>
        public const string CoapMethod = "coap.method";

        /// <summary>CoAP 响应状态码（低基数）。</summary>
        public const string CoapStatusCode = "coap.response.code";

        /// <summary>Socket.IO 报文类型（低基数）。</summary>
        public const string SocketIoPacketType = "socketio.packet.type";

        /// <summary>Socket.IO 事件名（仅限 Activity）。</summary>
        public const string SocketIoEvent = "socketio.event";

        /// <summary>SSH 操作名（低基数）。</summary>
        public const string SshOperation = "ssh.operation";

        /// <summary>SMB 操作名（低基数）。</summary>
        public const string SmbOperation = "smb.operation";

        /// <summary>DMTP PixStream 帧类型（低基数）。</summary>
        public const string PixFrameType = "touchsocket.pixstream.frame_type";
    }
}
