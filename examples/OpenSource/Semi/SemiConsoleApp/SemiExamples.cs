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
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TouchSocket.Core;
using TouchSocket.Semi;
using TouchSocket.Sockets;

namespace SemiConsoleApp;

/// <summary>
/// TouchSocket.Semi（SEMI E37 HSMS / SEMI E5 SECS-II）相关功能示例
/// </summary>
internal static class SemiExamples
{
    private const int HsmsPort = 5000;

    /// <summary>
    /// 启动被动端（Passive）TCP 服务，并通过 HSMS 协议接收连接与数据消息
    /// </summary>
    #region SEMI被动端
    public static async Task StartHsmsPassiveServiceAsync()
    {
        using var service = new HsmsService();

        await service.SetupAsync(new TouchSocketConfig()
            .SetListenIPHosts(HsmsPort)
            .ConfigureContainer(a => a.AddConsoleLogger())
            .ConfigurePlugins(a =>
            {
                a.AddHsmsConnectedPlugin(async (client, e) =>
                {
                    Console.WriteLine($"[HSMS 被动端] 新连接：{client.GetIPPort()}");
                    await e.InvokeNext();
                });
                a.AddHsmsClosedPlugin(async (client, e) =>
                {
                    Console.WriteLine($"[HSMS 被动端] 连接断开：{e.Message}");
                    await e.InvokeNext();
                });
                a.AddHsmsReceivedPlugin(async (client, e) =>
                {
                    var message = e.Message;
                    Console.WriteLine($"[HSMS 被动端] 收到数据消息：S{message.S}F{message.F}");
                    if (message.Body != null)
                    {
                        Console.WriteLine($"[HSMS 被动端] 消息体格式：{message.Body.SecsFormat}  长度：{message.Body.Length}");
                    }
                    await e.InvokeNext();
                });
            }));

        await service.StartAsync();
        Console.WriteLine($"[HSMS 被动端] 已启动，监听端口 {HsmsPort}，按任意键停止...");
        Console.ReadKey();
        await service.StopAsync();
        Console.WriteLine("[HSMS 被动端] 已停止");
    }
    #endregion

    /// <summary>
    /// 启动 HSMS 主动端（Active）客户端，连接服务端并发送 LinkTest
    /// </summary>
    #region SEMI主动端
    public static async Task StartHsmsActiveClientAsync()
    {
        var client = new HsmsClient();

        await client.SetupAsync(new TouchSocketConfig()
            .SetRemoteIPHost($"127.0.0.1:{HsmsPort}")
            .ConfigureContainer(a => a.AddConsoleLogger())
            .ConfigurePlugins(a =>
            {
                a.AddHsmsClosedPlugin(async (c, e) =>
                {
                    Console.WriteLine($"[HSMS 主动端] 连接已断开：{e.Message}");
                    await e.InvokeNext();
                });
                a.AddHsmsReceivedPlugin(async (c, e) =>
                {
                    var message = e.Message;
                    Console.WriteLine($"[HSMS 主动端] 收到数据消息：S{message.S}F{message.F}");
                    await e.InvokeNext();
                });
            }));

        try
        {
            await client.ConnectAsync(CancellationToken.None);
            Console.WriteLine($"[HSMS 主动端] 已连接，HsmsOnline={client.Online}");

            var response = await client.SendLinkTestAsync();
            Console.WriteLine($"[HSMS 主动端] LinkTest 响应：Type={response?.MessageType}");

            Console.WriteLine("[HSMS 主动端] 发送数据消息 S1F1...");
            var dataMsg = new HsmsMessage
            {
                S = 1,
                F = 1,
                ReplyExpected = true,
                MessageType = HsmsMessageType.DataMessage
            };
            var rsp = await client.SendHsmsMessageAsync(dataMsg, CancellationToken.None);
            Console.WriteLine($"[HSMS 主动端] S1F1 响应：S={rsp?.S}  F={rsp?.F}");

            await client.SendSeparateAsync();
            Console.WriteLine("[HSMS 主动端] 已发送 Separate，按任意键退出...");
            Console.ReadKey();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[HSMS 主动端] 错误：{ex.Message}（请先启动被动端服务）");
        }
        finally
        {
            await client.CloseAsync();
            client.Dispose();
        }
    }
    #endregion

    /// <summary>
    /// SECS-II 数据项解析示例：将原始字节解析为 SecsItem 并输出信息
    /// </summary>
    public static void ParseSecsItemFromBytes()
    {
        Console.WriteLine("=== SECS-II 数据项解析示例 ===");

        // 构造一段 ASCII 格式的 SECS-II 编码字节
        // 格式：[FormatByte(0x41=ASCII | 1字节长度)] [LengthByte] [数据]
        // ASCII SecsFormat = 0x10 (decimal 16), 左移2位后 | 1(长度字节数=1) = 0x41
        var text = "TOUCHSOCKET";
        var textBytes = Encoding.ASCII.GetBytes(text);
        var rawBytes = new byte[2 + textBytes.Length];
        rawBytes[0] = 0x41;                          // Format=ASCII(0x10<<2=0x40) | LenCount=1 => 0x41
        rawBytes[1] = (byte)textBytes.Length;        // 长度字节
        textBytes.CopyTo(rawBytes, 2);

        using var asciiMemory = new ByteBlock(rawBytes);
        var byteBlock = asciiMemory;
        var secsItem = SecsItem.ReadSecsItem(ref byteBlock);
        Console.WriteLine($"  SecsFormat: {secsItem.SecsFormat}");
        Console.WriteLine($"  Length:     {secsItem.Length}");
        if (secsItem is ASCIISecsItem asciiItem)
        {
            Console.WriteLine($"  Value:      {asciiItem.Value}");
        }

        Console.WriteLine();

        // 构造 U4 格式的 SECS-II 编码字节（大端序，单个值 12345678）
        // U4 SecsFormat = 0x28 (decimal 40), 左移2位 = 0xA0, | LenCount=1 => 0xA1
        uint u4Value = 12345678;
        var u4Bytes = new byte[6];
        u4Bytes[0] = 0xA1;     // Format=U4(0x28<<2=0xA0) | LenCount=1 => 0xA1
        u4Bytes[1] = 4;        // 长度=4字节
        u4Bytes[2] = (byte)(u4Value >> 24);
        u4Bytes[3] = (byte)(u4Value >> 16);
        u4Bytes[4] = (byte)(u4Value >> 8);
        u4Bytes[5] = (byte)u4Value;

        using var u4Memory = new ByteBlock(u4Bytes);
        var byteBlock2 = u4Memory;
        var secsItem2 = SecsItem.ReadSecsItem(ref byteBlock2);
        Console.WriteLine($"  SecsFormat: {secsItem2.SecsFormat}");
        Console.WriteLine($"  Length:     {secsItem2.Length}");
        if (secsItem2 is U4SecsItem u4Item)
        {
            var values = u4Item.Values.Span;
            Console.WriteLine($"  Values[0]:  {values[0]}");
        }

        Console.WriteLine("=== 解析完毕 ===");
    }
}

/// <summary>
/// 用于 HSMS 被动端服务的会话客户端，自动加载 HSMS 适配器。
/// </summary>
internal sealed class HsmsSessionClient : TcpSessionClient
{
    /// <inheritdoc/>
    protected override async Task OnTcpConnecting(ConnectingEventArgs e)
    {
        await base.OnTcpConnecting(e).ConfigureDefaultAwait();
        this.SetAdapter(new HsmsAdapter());
    }
}
