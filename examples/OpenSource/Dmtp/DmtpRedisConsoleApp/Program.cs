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
using TouchSocket.Core;
using TouchSocket.Dmtp;
using TouchSocket.Dmtp.Redis;
using TouchSocket.Sockets;

namespace DmtpRedisConsoleApp;

internal class Program
{
    private static async Task Main(string[] args)
    {
        using var service = await GetTcpDmtpService();
        using var client = await GetTcpDmtpClient();

        #region Redis基本使用

        //获取Redis
        var redis = client.GetDmtpRedisActor();

        //执行Set
        var result = await redis.SetAsync("1", "1", 60, CancellationToken.None);
        client.Logger.LogInformation($"Set result={result}");
        client.Logger.LogInformation($"ContainsCache result={await redis.ContainsCacheAsync("1")}");

        //执行Get
        var result1 = await redis.GetAsync<string>("1", CancellationToken.None);
        client.Logger.LogInformation($"Get result={result1}");
        if (result1 != "1")
        {
            throw new InvalidDataException("缓存字符串往返不一致。");
        }

        //执行Remove
        result = await redis.RemoveCacheAsync("1");
        client.Logger.LogInformation($"Remove result={result}");
        await redis.ClearCacheAsync();

        #endregion Redis基本使用

        await VerifyRawBytesAsync(redis);
        if (args.Length == 0 && !Console.IsInputRedirected)
        {
            Console.ReadKey();
        }
        await client.CloseAsync("示例结束");
        await service.StopAsync();
    }

    private static async Task VerifyRawBytesAsync(IDmtpRedisActor redis)
    {
        #region Redis原始字节添加与读取
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var key = $"raw-{Guid.NewGuid():N}";
        ReadOnlyMemory<byte> payload = new byte[] { 0, 1, 2, 255 };
        if (!await redis.AddAsync(key, payload, 60, timeout.Token))
        {
            throw new InvalidOperationException("原始字节缓存项未添加成功。");
        }
        try
        {
            var entry = await redis.GetCacheAsync(key, timeout.Token);
            if (entry == null || !entry.Value.Span.SequenceEqual(payload.Span))
            {
                throw new InvalidDataException("原始字节被改变或重复序列化。");
            }
            Console.WriteLine($"原始字节缓存往返通过：{entry.Value.Length} 字节。");
        }
        finally
        {
            await redis.RemoveCacheAsync(key, timeout.Token);
        }
        #endregion
    }

    private static async Task<TcpDmtpClient> GetTcpDmtpClient()
    {
        #region Redis客户端配置

        var client = new TcpDmtpClient();
        await client.SetupAsync(new TouchSocketConfig()
            .SetRemoteIPHost("127.0.0.1:7789")
            .SetDmtpOption(options =>
            {
                options.VerifyToken = "Dmtp";
            })
            .ConfigureContainer(a =>
            {
                a.AddConsoleLogger();
            })
            .ConfigurePlugins(a =>
            {
                a.UseDmtpRedis();
            }));
        await client.ConnectAsync();
        return client;

        #endregion Redis客户端配置
    }

    private static async Task<TcpDmtpService> GetTcpDmtpService()
    {
        #region Redis服务器配置

        var service = await new TouchSocketConfig()//配置
               .SetListenIPHosts(new IPHost[] { new IPHost(7789) })
               .ConfigureContainer(a =>
               {
                   a.AddConsoleLogger();
               })
               .ConfigurePlugins(a =>
               {
                   a.UseDmtpRedis();
               })
               .SetDmtpOption(options =>
               {
                   options.VerifyToken = "Dmtp";//连接验证口令。
               })
               .BuildServiceAsync<TcpDmtpService>();//此处build相当于new TcpDmtpService，然后SetupAsync，然后StartAsync。
        service.Logger.LogInformation("服务器成功启动");
        return service;

        #endregion Redis服务器配置
    }

    private static async Task<TcpDmtpService> GetTcpDmtpServiceWithCache()
    {
        #region Redis缓存持久化配置

        var service = await new TouchSocketConfig()//配置
               .SetListenIPHosts(new IPHost[] { new IPHost(7789) })
               .ConfigureContainer(a =>
               {
                   a.AddConsoleLogger();
               })
               .ConfigurePlugins(a =>
               {
                   a.UseDmtpRedis(options =>
                   {
                       options.Cache = new MemoryCache<string, ReadOnlyMemory<byte>>();//这里可以设置缓存持久化，此处仍然是使用内存缓存。
                   });
               })
               .SetDmtpOption(options =>
               {
                   options.VerifyToken = "Dmtp";//连接验证口令。
               })
               .BuildServiceAsync<TcpDmtpService>();//此处build相当于new TcpDmtpService，然后SetupAsync，然后StartAsync。
        service.Logger.LogInformation("服务器成功启动");
        return service;

        #endregion Redis缓存持久化配置
    }
}
