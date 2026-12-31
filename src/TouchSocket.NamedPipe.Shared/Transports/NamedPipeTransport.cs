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

using System.IO.Pipes;

namespace TouchSocket.NamedPipe;

internal sealed class NamedPipeTransport : StreamTransport
{
    private readonly string m_telemetryRole;
    private readonly byte m_telemetryState;
    private readonly long m_telemetryStartTimestamp;

    public NamedPipeTransport(PipeStream stream, TransportOption option, string role = null) : base(stream, option, false)
    {
        this.m_telemetryRole = role ?? (stream is NamedPipeServerStream ? TouchSocketDiagnostics.Roles.Server : TouchSocketDiagnostics.Roles.Client);
        this.m_telemetryState = NamedPipeTelemetry.Default.RecordOpened(this.m_telemetryRole, out this.m_telemetryStartTimestamp);
        this.Start();
    }

    protected override void OnBytesReceived(long bytes)
    {
        NamedPipeTelemetry.Default.RecordBytesReceived(this.m_telemetryRole, bytes);
    }

    protected override void OnBytesSent(long bytes)
    {
        NamedPipeTelemetry.Default.RecordBytesSent(this.m_telemetryRole, bytes);
    }

    protected override void OnTransportCompleted()
    {
        NamedPipeTelemetry.Default.RecordClosed(this.m_telemetryState, this.m_telemetryRole, this.m_telemetryStartTimestamp, this.ClosedEventArgs?.Exception);
    }
}