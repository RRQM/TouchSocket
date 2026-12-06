#region 公共基础入口共享同一通信类型
using SharedProTypes.Business;
using TouchSocket.Sockets;

using TcpClient client = BusinessClient.CreateClient();
Console.WriteLine($"通信类型所属程序集：{typeof(TcpClient).Assembly.GetName().Name}");
Console.WriteLine("SHARED_TYPES_PASS");
#endregion
