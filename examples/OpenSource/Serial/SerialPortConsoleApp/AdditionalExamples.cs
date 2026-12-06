using System.Buffers;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TouchSocket.Core;
using TouchSocket.Sockets;
using System.IO.Ports;
using TouchSocket.SerialPorts;

namespace SerialPortConsoleApp;

internal static class AdditionalExamples
{
    #region 串口连接发送
    public static async Task RunSerialAsync()
    {
        var port = Environment.GetEnvironmentVariable("EXAMPLE_SERIAL_PORT");
        if (string.IsNullOrWhiteSpace(port) || !SerialPort.GetPortNames().Contains(port, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Set EXAMPLE_SERIAL_PORT to an available port connected to your device.");
        using var client = new SerialPortClient();
        await client.SetupAsync(new TouchSocketConfig().SetSerialPortOption(options =>
        {
            options.PortName = port;
            options.BaudRate = 9600;
            options.DataBits = 8;
            options.Parity = Parity.None;
            options.StopBits = StopBits.One;
        }));
        await client.ConnectAsync();
        await client.SendAsync("hello-pro");
        await client.CloseAsync("Done");
        Console.WriteLine("SERIAL_SENT");
    }
    #endregion
}
