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

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading.Tasks;
using TouchSocket.Core;
using TouchSocket.Sockets;

namespace NatServiceConsoleApp;

internal class Program
{
    private static async Task Main(string[] args)
    {
        #region NatService创建并启动服务
        var service = new MyNatService();
        await service.SetupAsync(new TouchSocketConfig()
             .SetListenIPHosts(7788)
             .ConfigureContainer(a =>
             {
                 a.AddLogging(logger =>
                 {
                     logger.Services.AddConsoleLogger();
                     logger.AddFileLogger();
                 });
             }));

        await service.StartAsync();

        service.Logger.LogInformation("转发服务器已启动。已将7788端口转发到127.0.0.1:7789地址");
        #endregion

        while (true)
        {
            Console.ReadKey();
        }
    }
}

#region NatService创建服务类
internal class MyNatService : NatService<MyNatSessionClient>
{
    protected override MyNatSessionClient NewClient()
    {
        return new MyNatSessionClient();
    }
}
#endregion

#region NatService创建会话客户端类
internal class MyNatSessionClient : NatSessionClient
{
    protected override async Task OnNatConnected(ConnectedEventArgs e)
    {
        try
        {
            await this.AddTargetClientAsync(config =>
            {
                config.SetRemoteIPHost("127.0.0.1:7789");
                //还可以配置其他，例如断线重连，具体可看文档tcpClient部分
            });
        }
        catch (Exception ex)
        {
            //目标客户端无法连接，也就是无法转发
            this.Logger.LogError(ex, "操作失败");
        }
    }

    protected override async Task OnTargetClientClosed(NatTargetClient client, ClosedEventArgs e)
    {
        //可以自己重连，或者其他操作

        //或者直接移除
        this.RemoveTargetClient(client);
        await EasyTask.CompletedTask;
    }
}
#endregion

#region NatService实现一转多
internal class OneToMultipleNatSessionClient : NatSessionClient
{
    protected override async Task OnNatConnected(ConnectedEventArgs e)
    {
        try
        {
            await this.AddTargetClientAsync(config =>
            {
                config.SetRemoteIPHost("127.0.0.1:7789");
                //还可以配置其他，例如断线重连，具体可看文档tcpClient部分
            });

            //也可以再添加个转发端，实现一对多转发
            await this.AddTargetClientAsync(config =>
            {
                config.SetRemoteIPHost("127.0.0.1:7790");
                //还可以配置其他，例如断线重连，具体可看文档tcpClient部分
            });
        }
        catch (Exception ex)
        {
            //目标客户端无法连接，也就是无法转发
            this.Logger.LogError(ex, "操作失败");
        }
    }

    protected override async Task OnTargetClientClosed(NatTargetClient client, ClosedEventArgs e)
    {
        //可以自己重连，或者其他操作

        //或者直接移除
        this.RemoveTargetClient(client);
        await EasyTask.CompletedTask;
    }
}
#endregion

#region NatService实现多转一会话客户端
internal class MultipleToOneNatSessionClient : NatSessionClient
{
    protected override async Task OnNatConnected(ConnectedEventArgs e)
    {
        await this.AddTargetClientAsync(MyClientClass.TargetClient);
    }

    protected override async Task OnTargetClientClosed(NatTargetClient client, ClosedEventArgs e)
    {
        //不做任何处理
        await e.InvokeNext();
    }
}
#endregion

#region NatService实现多转一目标客户端管理
internal static class MyClientClass
{
    public static NatTargetClient TargetClient { get; }

    //初始化步骤可以在任意地方先调用
    public static async Task InitAsync()
    {
        //使用独立模式初始化，这样当NatSessionClient断开时不会释放该资源
        var client = new NatTargetClient(true);
        await client.ConnectAsync("127.0.0.1:7789");
    }
}
#endregion