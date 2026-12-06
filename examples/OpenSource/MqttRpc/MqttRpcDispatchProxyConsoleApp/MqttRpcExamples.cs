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

using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using TouchSocket.Core;
using TouchSocket.Mqtt;
using TouchSocket.Mqtt.Rpc;
using TouchSocket.Rpc;

namespace MqttRpcDispatchProxyConsoleApp;

/// <summary>
/// MqttRpc 相关功能示例
/// </summary>
internal static class MqttRpcExamples
{
    private const string BrokerHost = "tcp://127.0.0.1:1883";

    #region RPC 接口与实现

    /// <summary>
    /// MqttRpc 服务接口
    /// </summary>
    public interface IMqttRpcServer : IRpcServer
    {
        [MqttRpc(MethodInvoke = true)]
        int Add(int a, int b);

        [MqttRpc(MethodInvoke = true)]
        string Hello(string name);
    }

    /// <summary>
    /// MqttRpc 服务实现
    /// </summary>
    public class MqttRpcServer : TransientRpcServer, IMqttRpcServer
    {
        public int Add(int a, int b)
        {
            return a + b;
        }

        public string Hello(string name)
        {
            return $"Hello, {name}!";
        }
    }

    /// <summary>
    /// 客户端调用代理（DispatchProxy 需要无参构造函数）
    /// </summary>
    [RequiresUnreferencedCode("动态代理不支持AOT环境")]
    public class MqttRpcClientProxy : MqttRpcDispatchProxy
    {
        public IMqttRpcClient Client { get; set; }

        public override IMqttRpcClient GetClient() => this.Client;

    }

    #endregion

    /// <summary>
    /// 启动 MqttRpc 服务端（包含 Broker 与 RPC 服务注册客户端）
    /// </summary>
    #region MQTTRPC完整示例01
    public static async Task StartMqttRpcServerAsync()
    {
        // 1. 启动 MQTT Broker
        using var broker = new MqttTcpService();
        await broker.SetupAsync(new TouchSocketConfig()
            .SetListenIPHosts(BrokerHost)
            .ConfigureContainer(a =>
            {
                a.AddConsoleLogger();
            }));
        await broker.StartAsync();
        Console.WriteLine("[Broker] 已启动，监听 1883 端口");

        // 2. 启动 RPC 服务端客户端（连接到 Broker，注册 RPC 服务）
        using var serverClient = new MqttTcpClient();
        await serverClient.SetupAsync(new TouchSocketConfig()
            .SetRemoteIPHost(BrokerHost)
            .SetMqttConnectOptions(o =>
            {
                o.ClientId = "mqttrpc-server";
                o.CleanSession = true;
            })
            .ConfigureContainer(a =>
            {
                a.AddConsoleLogger();
                a.AddRpcStore(store =>
                {
                    store.RegisterServer<MqttRpcServer>();
                });
            })
            .ConfigurePlugins(a =>
            {
                a.UseMqttRpc();
            }));
        await serverClient.ConnectAsync(CancellationToken.None);
        Console.WriteLine("[RPC服务端] 已连接到 Broker，等待 RPC 请求...");
        Console.WriteLine("按任意键停止服务端...");
        Console.ReadKey();
        await serverClient.CloseAsync("主动断开", CancellationToken.None);
        await broker.StopAsync();
        Console.WriteLine("[服务端] 已停止");
    }
    #endregion

    /// <summary>
    /// 启动 MqttRpc 客户端并发起调用
    /// </summary>
    #region MQTTRPC完整示例02
    public static async Task StartMqttRpcClientAsync()
    {
        using var client = new MqttTcpClient();
        await client.SetupAsync(new TouchSocketConfig()
            .SetRemoteIPHost(BrokerHost)
            .SetMqttConnectOptions(o =>
            {
                o.ClientId = $"mqttrpc-client-{Guid.NewGuid():N}";
                o.CleanSession = true;
            })
            .ConfigureContainer(a =>
            {
                a.AddConsoleLogger();
            })
            .ConfigurePlugins(a =>
            {
                a.UseMqttRpcClient();
            }));
        await client.ConnectAsync(CancellationToken.None);
        Console.WriteLine("[RPC客户端] 已连接到 Broker");

        var rpcClient = client.GetMqttRpcClient();

        var addResult = await rpcClient.InvokeAsync("Add", typeof(int), InvokeOption.WaitInvoke, 3, 5);
        Console.WriteLine($"[RPC客户端] Add(3, 5) = {addResult}");

        var helloResult = await rpcClient.InvokeAsync("Hello", typeof(string), InvokeOption.WaitInvoke, "World");
        Console.WriteLine($"[RPC客户端] Hello(\"World\") = {helloResult}");

        Console.WriteLine("按任意键关闭客户端...");
        Console.ReadKey();
        await client.CloseAsync("主动断开", CancellationToken.None);
        Console.WriteLine("[RPC客户端] 已关闭");
    }
    #endregion

    /// <summary>
    /// 一体化演示：同进程启动 Broker + 服务端 + 客户端
    /// </summary>
    #region MQTTRPC完整示例03
    public static async Task RunMqttRpcDemoAsync()
    {
        // 启动 Broker
        using var broker = new MqttTcpService();
        await broker.SetupAsync(new TouchSocketConfig()
            .SetListenIPHosts(BrokerHost)
            .ConfigureContainer(a =>
            {
                a.AddConsoleLogger();
            }));
        await broker.StartAsync();
        Console.WriteLine("[Broker] 已启动");

        // 启动 RPC 服务端客户端
        using var serverClient = new MqttTcpClient();
        await serverClient.SetupAsync(new TouchSocketConfig()
            .SetRemoteIPHost(BrokerHost)
            .SetMqttConnectOptions(o =>
            {
                o.ClientId = "mqttrpc-server";
                o.CleanSession = true;
            })
            .ConfigureContainer(a =>
            {
                a.AddConsoleLogger();
                a.AddRpcStore(store =>
                {
                    store.RegisterServer<MqttRpcServer>();
                });
            })
            .ConfigurePlugins(a =>
            {
                a.UseMqttRpc();
            }));
        await serverClient.ConnectAsync(CancellationToken.None);
        Console.WriteLine("[RPC服务端] 已连接");

        // 稍等订阅完成
        await Task.Delay(200);

        // 启动 RPC 调用客户端
        using var callerClient = new MqttTcpClient();
        await callerClient.SetupAsync(new TouchSocketConfig()
            .SetRemoteIPHost(BrokerHost)
            .SetMqttConnectOptions(o =>
            {
                o.ClientId = $"mqttrpc-caller-{Guid.NewGuid():N}";
                o.CleanSession = true;
            })
            .ConfigureContainer(a =>
            {
                a.AddConsoleLogger();
            })
            .ConfigurePlugins(a =>
            {
                a.UseMqttRpcClient();
            }));
        await callerClient.ConnectAsync(CancellationToken.None);
        Console.WriteLine("[RPC调用端] 已连接");

        var rpcClient = callerClient.GetMqttRpcClient();

        // 使用 InvokeAsync 直接调用 RPC 方法。
        var addResult = await rpcClient.InvokeAsync("Add", typeof(int), InvokeOption.WaitInvoke, 10, 20);
        Console.WriteLine($"[调用] Add(10, 20) = {addResult}");

        var helloResult = await rpcClient.InvokeAsync("Hello", typeof(string), InvokeOption.WaitInvoke, "TouchSocket");
        Console.WriteLine($"[调用] Hello(\"TouchSocket\") = {helloResult}");

        Console.WriteLine("演示完成，按任意键退出...");
        Console.ReadKey();

        await callerClient.CloseAsync("主动断开", CancellationToken.None);
        await serverClient.CloseAsync("主动断开", CancellationToken.None);
        await broker.StopAsync();
        Console.WriteLine("已全部关闭");
    }
    #endregion

    /// <summary>独立配置 Broker、RPC 服务端和客户端，完整演示 DispatchProxy 代理调用。</summary>
    #region MQTTRPC代理调用
    public static async Task RunMqttRpcProxyDemoAsync()
    {
        // 启动 Broker
        using var broker = new MqttTcpService();
        await broker.SetupAsync(new TouchSocketConfig()
            .SetListenIPHosts(BrokerHost)
            .ConfigureContainer(a =>
            {
                a.AddConsoleLogger();
            }));
        await broker.StartAsync();
        Console.WriteLine("[Broker] 已启动");

        // 启动 RPC 服务端客户端
        using var serverClient = new MqttTcpClient();
        await serverClient.SetupAsync(new TouchSocketConfig()
            .SetRemoteIPHost(BrokerHost)
            .SetMqttConnectOptions(o =>
            {
                o.ClientId = "mqttrpc-server";
                o.CleanSession = true;
            })
            .ConfigureContainer(a =>
            {
                a.AddConsoleLogger();
                a.AddRpcStore(store =>
                {
                    store.RegisterServer<MqttRpcServer>();
                });
            })
            .ConfigurePlugins(a =>
            {
                a.UseMqttRpc();
            }));
        await serverClient.ConnectAsync(CancellationToken.None);
        Console.WriteLine("[RPC服务端] 已连接");

        // 稍等订阅完成
        await Task.Delay(200);

        // 启动 RPC 调用客户端
        using var callerClient = new MqttTcpClient();
        await callerClient.SetupAsync(new TouchSocketConfig()
            .SetRemoteIPHost(BrokerHost)
            .SetMqttConnectOptions(o =>
            {
                o.ClientId = $"mqttrpc-caller-{Guid.NewGuid():N}";
                o.CleanSession = true;
            })
            .ConfigureContainer(a =>
            {
                a.AddConsoleLogger();
            })
            .ConfigurePlugins(a =>
            {
                a.UseMqttRpcClient();
            }));
        await callerClient.ConnectAsync(CancellationToken.None);
        Console.WriteLine("[RPC调用端] 已连接");

        var rpcClient = callerClient.GetMqttRpcClient();

        // 代理基类不实现业务接口，由 DispatchProxy 为接口方法生成实现。
        var proxy = DispatchProxy.Create<IMqttRpcServer, MqttRpcClientProxy>();
        ((MqttRpcClientProxy)(object)proxy).Client = rpcClient;
        var addResult = proxy.Add(3, 7);
        Console.WriteLine($"[代理调用] Add(3, 7) = {addResult}");
        var helloResult = proxy.Hello("TouchSocket");
        Console.WriteLine($"[代理调用] Hello = {helloResult}");

        Console.WriteLine("演示完成，按任意键退出...");
        Console.ReadKey();

        await callerClient.CloseAsync("主动断开", CancellationToken.None);
        await serverClient.CloseAsync("主动断开", CancellationToken.None);
        await broker.StopAsync();
        Console.WriteLine("已全部关闭");
    }
    #endregion
}
