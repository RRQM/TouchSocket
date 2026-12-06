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

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using System.Text;
using TouchSocket.Core;
using TouchSocket.Sockets;

namespace CustomBigUnfixedHeaderConsoleApp;

internal class Program
{
    private static readonly EasyLoggerProvider s_consoleProvider = new(entry => Console.WriteLine(entry.ToString()));
    internal static readonly ILogger ConsoleLog = s_consoleProvider.CreateLogger(nameof(Program));

    private static async Task Main(string[] args)
    {
        var service = await CreateService();
        var client = await CreateClient();

        Program.ConsoleLog.LogInformation("按任意键发送10次");
        while (true)
        {
            Console.ReadKey();
            for (var i = 0; i < 10; i++)
            {
                var myRequestInfo = new MyDataClass()
                {
                    Body = Encoding.UTF8.GetBytes("hello"),
                    DataType = (byte)i,
                    OrderType = (byte)i
                };

                //构建发送数据
                var byteBlock = new ByteBlock(1024);
                try
                {
                    WriterExtension.WriteValue(ref byteBlock, (byte)(myRequestInfo.Body.Length + 2));//先写长度，因为该长度还包含数据类型和指令类型，所以+2
                    WriterExtension.WriteValue(ref byteBlock, myRequestInfo.DataType);//然后数据类型
                    WriterExtension.WriteValue(ref byteBlock, myRequestInfo.OrderType);//然后指令类型
                    byteBlock.Write(myRequestInfo.Body);//再写数据

                    await client.SendAsync(byteBlock.Memory);
                }
                finally
                {
                    byteBlock.Dispose();
                }
            }
        }
    }

    private static async Task<TcpClient> CreateClient()
    {
        var client = new TcpClient();
        //载入配置
        await client.SetupAsync(new TouchSocketConfig()
             .SetRemoteIPHost("127.0.0.1:7789")
             .SetSingleStreamDataHandlingAdapter(() => new MyCustomBigUnfixedHeaderDataHandlingAdapter())
             .ConfigureContainer(a =>
             {
                 a.AddConsoleLogger();//添加一个日志注入
             }));

        await client.ConnectAsync();//调用连接，当连接不成功时，会抛出异常。
        client.Logger.LogInformation("客户端成功连接");
        return client;
    }

    private static async Task<TcpService> CreateService()
    {
        var service = new TcpService();
        #region 接收自定义大数据非固定包头适配器
        service.Received = (client, e) =>
        {
            //从客户端收到信息
            if (e.RequestInfo is MyDataClass myRequest)
            {
                client.Logger.LogInformation($"已从{client.Id}接收到：DataType={myRequest.DataType},OrderType={myRequest.OrderType},消息={Encoding.UTF8.GetString(myRequest.Body)}");
            }
            return Task.CompletedTask;
        };
        #endregion

        await service.SetupAsync(new TouchSocketConfig()//载入配置
             .SetListenIPHosts("tcp://127.0.0.1:7789", 7790)//同时监听两个地址
             .SetSingleStreamDataHandlingAdapter(() => new MyCustomBigUnfixedHeaderDataHandlingAdapter())
             .ConfigureContainer(a =>
             {
                 a.AddConsoleLogger();//添加一个控制台日志注入（注意：在maui中控制台日志不可用）
             })
             .ConfigurePlugins(a =>
             {
                 //a.Add();//此处可以添加插件
             }));
        await service.StartAsync();//启动
        service.Logger.LogInformation("服务器已启动");
        return service;
    }
}
#region 创建自定义大数据非固定包头适配器
/// <summary>
/// 第1个字节表示指令类型
/// 第2字节表示数据类型
/// 第3字节表示后续数据的长度。使用ushort(大端)表示，最大长度为65535
/// 后续字节表示载荷数据
/// 最后2字节表示CRC16校验码
/// </summary>
internal class MyCustomBigUnfixedHeaderDataHandlingAdapter : CustomBigUnfixedHeaderDataHandlingAdapter<MyDataClass>
{
    protected override MyDataClass GetInstance()
    {
        return new MyDataClass();
    }
}

internal class MyDataClass : IBigUnfixedHeaderRequestInfo
{
    /// <summary>
    /// 自定义属性，标识数据类型
    /// </summary>
    public byte DataType { get; set; }

    /// <summary>
    /// 自定义属性，标识指令类型
    /// </summary>
    public byte OrderType { get; set; }

    /// <summary>
    /// 自定义属性，标识实际数据
    /// </summary>
    public byte[] Body { get; set; }


    private readonly List<byte> m_bytes = new List<byte>();

    private int m_headerLength;
    private long m_bodyLength;


    int IBigUnfixedHeaderRequestInfo.HeaderLength => this.m_headerLength;

    long IBigUnfixedHeaderRequestInfo.BodyLength => this.m_bodyLength;

    void IBigUnfixedHeaderRequestInfo.OnAppendBody(ReadOnlySpan<byte> buffer)
    {
        //每次追加数据
        this.m_bytes.AddRange(buffer.ToArray());
    }

    bool IBigUnfixedHeaderRequestInfo.OnFinished()
    {
        if (this.m_bytes.Count == this.m_bodyLength)
        {
            this.Body = this.m_bytes.ToArray();
            return true;
        }
        return false;
    }

    bool IBigUnfixedHeaderRequestInfo.OnParsingHeader<TReader>(ref TReader reader)
    {
        //在使用不固定包头解析时

        //【首先】需要先解析包头
        if (reader.BytesRemaining < 4)
        {
            //即直接缓存
            return false;
        }

        //【然后】先获取4字节包头
        var header = reader.GetSpan(4);

        reader.Advance(4); //推进游标到包头结束位置

        //【然后】解析包头，和BodyLength
        //获取指令类型
        this.OrderType = header[0];

        //获取数据类型
        this.DataType = header[1];

        var payloadLength = TouchSocketBitConverter.BigEndian.To<ushort>(header.Slice(2, 2));


        //【最后】对HeaderLength做有效赋值
        this.m_headerLength = 4;
        this.m_bodyLength = payloadLength + 2;

        return true;
    }
}

#endregion
