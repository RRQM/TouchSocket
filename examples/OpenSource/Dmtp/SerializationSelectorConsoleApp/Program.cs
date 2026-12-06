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
using SerializationSelectorClassLibrary;
using System.ComponentModel;
using TouchSocket.Core;
using TouchSocket.Dmtp;
using TouchSocket.Dmtp.Rpc;
using TouchSocket.Rpc;
using TouchSocket.Rpc.DmtpRpc.Generators;
using TouchSocket.Sockets;

namespace SerializationSelectorConsoleApp;

internal class Program
{
    private static async Task Main(string[] args)
    {
        using var service = await StartServer();

        using var client = await CreateClient();

        InvokeOption invokeOption = new DmtpInvokeOption(1000 * 10)
        {
            FeedbackType = FeedbackType.WaitInvoke,
            SerializationType = (SerializationType)4
        };

        var msg = await client.GetDmtpRpcActor().LoginAsync(new LoginModel() { Account = "Account", Password = "Password" }, invokeOption);
        Console.WriteLine("调用成功，结果：" + msg);
        if (msg != "Account-Password") throw new InvalidOperationException("MemoryPack RPC 返回值不正确。");
        if (args.Contains("--verify"))
        {
            VerifySerialization();
            Console.WriteLine("MemoryPack verification passed: RPC and serializer round trips.");
        }
        else if (!Console.IsInputRedirected) Console.ReadKey();
    }

    private static async Task<TcpDmtpClient> CreateClient()
    {
        var client = new TcpDmtpClient();
        await client.SetupAsync(new TouchSocketConfig()
              .SetRemoteIPHost("127.0.0.1:7789")
              .ConfigurePlugins(a =>
              {
                  a.UseDmtpRpc(options =>
                  {
                      options.SerializationSelector = new MemoryPackSerializationSelector();
                  });

                  //a.UseDmtpRpc()
                  //    .SetSerializationSelector(new DefaultSerializationSelector()
                  //    {
                  //        //仅示例，实际使用时，请赋值有效值
                  //        FastSerializerContext = default,
                  //        JsonSerializerSettings = default,
                  //        SerializationBinder = default,
                  //    });
              })
              .SetDmtpOption(options =>
              {
                  options.VerifyToken = "Dmtp";
              }));
        await client.ConnectAsync();
        return client;
    }

    private static async Task<TcpDmtpService> StartServer()
    {
        var service = new TcpDmtpService();
        var config = new TouchSocketConfig()//配置
               .SetListenIPHosts(new IPHost[] { new IPHost(7789) })
               .ConfigurePlugins(a =>
               {
                   a.UseDmtpRpc(options =>
                   {
                       options.SerializationSelector = new MemoryPackSerializationSelector();
                   });
               })
               .ConfigureContainer(a =>
               {
                   a.AddConsoleLogger();
                   a.AddRpcStore(store =>
                   {
                       store.RegisterServer<MyRpcServer>();
                   });
               })
               .SetDmtpOption(options =>
               {
                   options.VerifyToken = "Dmtp";
               });

        await service.SetupAsync(config);
        await service.StartAsync();

        service.Logger.LogInformation($"{service.GetType().Name}已启动");
        return service;
    }

    private static void VerifySerialization()
    {
        // 大载荷强制缓冲区增长，连续参数检查长度回填与 Flush；默认类型检查回退分支。
        foreach (var selector in new ISerializationSelector[] { new MemoryPackSerializationSelector(), new MyDefaultSerializationSelector() })
        {
            var block = new ByteBlock(16);
            try
            {
                var value = new LoginModel { Account = new string('a', 10000), Password = "secret" };
                selector.SerializeParameter(ref block, (SerializationType)4, value);
                selector.SerializeParameter(ref block, (SerializationType)4, "tail");
                selector.SerializeParameter(ref block, (SerializationType)4, null);
                block.SeekToStart();
                var restored = (LoginModel)selector.DeserializeParameter(ref block, (SerializationType)4, typeof(LoginModel));
                if (restored.Account != value.Account || restored.Password != value.Password)
                    throw new InvalidOperationException("MemoryPack 对象往返失败。");
                if (!Equals(selector.DeserializeParameter(ref block, (SerializationType)4, typeof(string)), "tail")
                    || selector.DeserializeParameter(ref block, (SerializationType)4, typeof(LoginModel)) != null
                    || block.Position != block.Length)
                    throw new InvalidOperationException("MemoryPack 参数边界或空值往返失败。");
            }
            finally { block.Dispose(); }
        }
        var fallback = new MyDefaultSerializationSelector();
        var defaultBlock = new ByteBlock(16);
        try
        {
            fallback.SerializeParameter(ref defaultBlock, SerializationType.FastBinary, "default");
            defaultBlock.SeekToStart();
            if (!Equals(fallback.DeserializeParameter(ref defaultBlock, SerializationType.FastBinary, typeof(string)), "default"))
                throw new InvalidOperationException("默认序列化回退失败。");
        }
        finally { defaultBlock.Dispose(); }
    }
}

public partial class MyRpcServer : SingletonRpcServer
{
    /// <summary>
    /// 登录
    /// </summary>
    /// <param name="loginModel"></param>
    /// <returns></returns>
    [Description("登录")]
    [DmtpRpc]
    public string Login(LoginModel loginModel)
    {
        return $"{loginModel.Account}-{loginModel.Password}";
    }
}

[GeneratorRpcProxy(Prefix = "SerializationSelectorConsoleApp.MyRpcServer")]
public interface IMyRpcServer
{
    /// <summary>
    /// 登录
    /// </summary>
    /// <param name="loginModel"></param>
    /// <returns></returns>
    [Description("登录")]
    [DmtpRpc]
    string Login(LoginModel loginModel);
}
