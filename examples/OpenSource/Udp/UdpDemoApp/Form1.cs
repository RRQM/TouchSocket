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
using Microsoft.Extensions.Logging;
using System;
using System.Text;
using System.Windows.Forms;
using TouchSocket.Core;
using TouchSocket.Sockets;

namespace UdpDemoApp;

public partial class Form1 : Form
{
    public Form1()
    {
        this.InitializeComponent();
        Control.CheckForIllegalCrossThreadCalls = false;
    }

    private readonly WaitingUdpSession m_udpSession = new WaitingUdpSession();

    private async void button1_Click(object sender, EventArgs e)
    {
        this.m_udpSession.Received = async (remote, e) =>
        {
            if (e.Memory.Length > 1024)
            {
                this.m_udpSession.Logger.LogInformation($"收到：{e.Memory.Length}长度的数据。");
                await this.m_udpSession.SendAsync("收到");
            }
            else
            {
                this.m_udpSession.Logger.LogInformation($"收到：{e.Memory.Span.ToString(Encoding.UTF8)}");
            }
            var endPoint = e.EndPoint;
        };

        await this.m_udpSession.SetupAsync(new TouchSocketConfig()
               .SetBindIPHost(new IPHost(this.textBox2.Text))
               .SetUdpConnReset(true)
               .SetRemoteIPHost(new IPHost(this.textBox3.Text))
               .SetEnableBroadcast(true)
               .SetUdpDataHandlingAdapter(() =>
               {
                   if (this.checkBox1.Checked)
                   {
                       return new UdpPackageAdapter();
                   }
                   else
                   {
                       return default;
                   }
               })
               .ConfigureContainer(a =>
               {
                   a.AddLogging(builder =>
                   {
                       builder.AddEasyLogger(options => options.WriteLog = entry => this.ShowMsg(entry.ToString()));
                       builder.AddFileLogger();
                   });
               }));
        await this.m_udpSession.StartAsync();
        this.m_udpSession.Logger.LogInformation("等待接收");
    }

    private void ShowMsg(string msg)
    {
        this.textBox1.AppendText(msg);
        this.textBox1.AppendText("\r\n");
    }

    private async void button2_Click(object sender, EventArgs e)
    {
        await this.m_udpSession.SendAsync(new IPHost(this.textBox3.Text).EndPoint, Encoding.UTF8.GetBytes(this.textBox4.Text));
    }

    private async void button3_Click(object sender, EventArgs e)
    {
        if (!this.checkBox1.Checked)
        {
            this.m_udpSession.Logger.LogWarning("发送大数据时，请使用UdpPackageAdapter适配器");
        }

        try
        {
            await this.m_udpSession.SendAsync(new IPHost(this.textBox3.Text).EndPoint, new byte[1024 * 1024]);
        }
        catch (Exception ex)
        {
            this.m_udpSession.Logger.LogError(ex, "操作失败");
        }
    }

    private async void button4_Click(object sender, EventArgs e)
    {
        var waitingOptions = new WaitingOptions()
        {
            RemoteIPHost = new IPHost(this.textBox3.Text)//表示目的地址
        };

        using var returnData = await this.m_udpSession.SendThenResponseAsync(Encoding.UTF8.GetBytes("RRQM"), waitingOptions);
        this.ShowMsg($"收到回应消息：{Encoding.UTF8.GetString(returnData.Memory.Span)}");

        ////同时，如果适配器收到数据后，返回的并不是字节，而是IRequestInfo对象时，也可以使用SendThenResponseAsync.
        //ResponsedData responsedData = await this.m_udpSession.SendThenResponseAsync(Encoding.UTF8.GetBytes("RRQM"), waitingOptions);
        //IRequestInfo requestInfo = responsedData.RequestInfo;//同步收到的RequestInfo
    }
}
