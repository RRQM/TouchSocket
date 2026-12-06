using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TouchSocket.SocketIo;

namespace SocketIoClientConsoleApp;

internal static class Program
{
    private static void Main()
    {
        RunMetadataExample();
    }

    private static void RunMetadataExample()
    {
        #region SocketIo注册自定义序列化元数据
        var serializer = new SystemTextJsonSerializer(new JsonSerializerOptions
        {
            TypeInfoResolver = DeviceJsonContext.Default
        });
        var options = new SocketIoOption
        {
            EIO = EngineIoVersion.V4,
            Transport = EngineIoTransportType.Polling,
            AutoUpgrade = true,
            Serializer = serializer
        };
        #endregion

        #region SocketIo自定义对象编解码
        var items = options.Serializer.SerializeEvent("device", null, null,
            new object[] { new DeviceStatus { Name = "sensor-01", Online = true } });
        // SerializeEvent 的文本包含 Engine.IO 消息类型前缀；Decode 接收其消息体。
        var frame = new EngineIoMessage(EngineIoMessageType.Message, true,
            Encoding.UTF8.GetBytes(items[0].Text.Substring(1)));
        var message = options.Serializer.Decode(frame);
        var device = (DeviceStatus)options.Serializer.Deserialize(typeof(DeviceStatus), message, 0);
        if (message.Event != "device" || device.Name != "sensor-01" || !device.Online)
        {
            throw new InvalidDataException("Socket.IO 自定义对象编解码不一致");
        }
        Console.WriteLine($"{message.Event}: {device.Name}, online={device.Online}");
        #endregion
    }
}

#region SocketIo声明自定义对象上下文
public sealed class DeviceStatus
{
    public string Name { get; set; }
    public bool Online { get; set; }
}

[JsonSerializable(typeof(DeviceStatus))]
internal partial class DeviceJsonContext : JsonSerializerContext
{
}
#endregion
