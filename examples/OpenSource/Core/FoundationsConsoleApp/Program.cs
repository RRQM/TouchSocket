using System.Buffers;
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TouchSocket.Core;
using TouchSocket.Dmtp;
using TouchSocket.Dmtp.Rpc;
using TouchSocket.Rpc;
using TouchSocket.Sockets;
using TouchSocket.Rpc.DmtpRpc.Generators;

namespace FoundationsConsoleApp;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try
        {
            await MemoryAsync();
            await SerializationAsync();
            await DependencyInjectionAsync();
            await PluginsAsync();
            await AdaptersAsync();
            await AdapterRecoveryAsync();
            await WaitingMatchingAsync();
            await WaitingCancellationAsync();
            await RpcAsync();
            await FilesAsync();
            await ToolsAsync();
            Console.WriteLine("B2_ALL_PASS");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static Task MemoryAsync()
    {
        #region 公共基础内存读写扩容与持有
        var block = new ByteBlock(1024);
        using var blockLifetime = block;
        WriterExtension.WriteValue(ref block, 0x01020304, EndianType.Big);
        var originalCapacity = block.Capacity;
        block.Write(new byte[originalCapacity + 1]);
        Check(block.Capacity > originalCapacity, "扩容");
        block.SeekToStart();
        Check(ReaderExtension.ReadValue<ByteBlock, int>(ref block, EndianType.Big) == 0x01020304, "端序往返");
        var copy = block.Memory.ToArray();
        block.SetHolding(true);
        block.Dispose();
        Check(block.Using, "持有时不归还");
        block.SetHolding(false);
        Check(!block.Using && copy.Length > 4, "解除持有即释放，副本仍独立");
        var fixedWriter = new BytesWriter(new byte[2]);
        Expect<InvalidOperationException>(() => fixedWriter.Write(new byte[3]));
        var shortReader = new BytesReader(new byte[2]);
        using var shortReaderLifetime = shortReader;
        Expect<ArgumentOutOfRangeException>(() => ReaderExtension.ReadValue<BytesReader, int>(ref shortReader));
        VerifyAnchor();
        Console.WriteLine("PASS MEMORY_ENDIAN_GROWTH_HOLD_COPY_BOUNDS");
        #endregion
        return Task.CompletedTask;
    }

    private static Task SerializationAsync()
    {
        #region 公共基础二进制与生成包往返
        var source = new DocumentPayload { Id = 42, Text = new string('中', 4096) };
        var bytes = FastBinaryFormatter.SerializeToBytes(source);
        var result = FastBinaryFormatter.Deserialize<DocumentPayload>(bytes);
        Check(result.Id == 42 && result.Text == source.Text, "FastBinary 大对象");
        var nullBytes = FastBinaryFormatter.SerializeToBytes<DocumentPayload?>(null);
        Check(FastBinaryFormatter.Deserialize<DocumentPayload>(nullBytes) == null, "FastBinary null");
        var block = new ByteBlock(1024);
        using var blockLifetime = block;
        var packet = new DocumentPacket { Id = 7, Name = "文档" };
        packet.Package(ref block);
        block.SeekToStart();
        var restored = new DocumentPacket();
        restored.Unpackage(ref block);
        Check(restored.Id == 7 && restored.Name == "文档", "源生成包往返");
        block.Reset();
        var manual = new DocumentManualPacket { Id = 8, Name = "手动包" };
        manual.Package(ref block);
        block.SeekToStart();
        var manualRestored = new DocumentManualPacket();
        manualRestored.Unpackage(ref block);
        Check(manualRestored.Id == 8 && manualRestored.Name == "手动包", "手动字段顺序往返");
        Console.WriteLine("PASS SERIALIZATION_NULL_LARGE_GENERATED_PACKAGE");
        #endregion
        return Task.CompletedTask;
    }

    private static void VerifyAnchor()
    {
        #region 公共基础扩容后回填长度锚点
        var block = new ByteBlock(1024);
        using var lifetime = block;
        var anchor = new WriterAnchor<ByteBlock>(ref block, 4);
        block.Write(new byte[2048]); // 触发扩容，不能继续使用旧 Span。
        var header = anchor.Rewind(ref block, out var payloadLength);
        TouchSocketBitConverter.BigEndian.WriteBytes(header, payloadLength);
        block.SeekToStart();
        Check(ReaderExtension.ReadValue<ByteBlock, int>(ref block, EndianType.Big) == 2048, "扩容后锚点回填长度");
        #endregion
    }

    private static async Task DependencyInjectionAsync()
    {
        #region 公共基础作用域日志与外部容器
        var logLines = new List<string>();
        var services = new ServiceCollection();
        services.AddScoped<OwnedResource>();
        services.AddSingleton<SharedResource>();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning)
            .AddProvider(new EasyLoggerProvider(entry => logLines.Add(entry.ToString()))));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        Expect<InvalidOperationException>(() => provider.GetRequiredService<OwnedResource>());
        OwnedResource first;
        using (var scope = provider.CreateScope())
        {
            first = scope.ServiceProvider.GetRequiredService<OwnedResource>();
            Check(ReferenceEquals(first, scope.ServiceProvider.GetRequiredService<OwnedResource>()), "同 scope 实例");
        }
        Check(first.Disposed, "作用域释放");
        using (var scope = provider.CreateScope())
            Check(!ReferenceEquals(first, scope.ServiceProvider.GetRequiredService<OwnedResource>()), "不同 scope");
        var shared = provider.GetRequiredService<SharedResource>();
        using (var client = new TouchSocket.Sockets.TcpClient())
            await client.SetupAsync(new TouchSocketConfig().SetServiceProvider(provider));
        Check(ReferenceEquals(shared, provider.GetRequiredService<SharedResource>()), "外部 provider 仍有效");
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("B2");
        logger.LogInformation("不输出的日志");
        logger.LogError(new InvalidOperationException("验证异常"), "请求 {RequestId} 失败", 42);
        Check(logLines.Count == 1 && logLines[0].Contains("42"), "日志过滤和字段");
        Console.WriteLine("PASS DI_SCOPES_DISPOSAL_EXTERNAL_PROVIDER_LOG_FILTER");
        #endregion
    }

    private static async Task PluginsAsync()
    {
        #region 公共基础插件顺序中断异常与作用域
        using var provider = new ServiceCollection().AddScoped<OwnedResource>().BuildServiceProvider();
        using var manager = new PluginManager(provider);
        var calls = new List<string>();
        manager.Add<object, PluginEventArgs>(typeof(IDocumentPlugin), async (_, e) =>
        {
            calls.Add("before");
            await e.InvokeNext();
            calls.Add("after");
        });
        Func<object, PluginEventArgs, Task> stop = (_, _) => { calls.Add("stop"); return Task.CompletedTask; };
        manager.Add(typeof(IDocumentPlugin), stop);
        manager.Add<object, PluginEventArgs>(typeof(IDocumentPlugin), (_, _) => { calls.Add("last"); return Task.CompletedTask; });
        await manager.RaiseAsync(typeof(IDocumentPlugin), new object(), new PluginEventArgs());
        Check(string.Join(',', calls) == "before,stop,after", "插件中断");
        manager.Remove(typeof(IDocumentPlugin), stop);
        calls.Clear();
        await manager.RaiseAsync(typeof(IDocumentPlugin), new object(), new PluginEventArgs());
        Check(string.Join(',', calls) == "before,last,after", "卸载与继续");
        var owned = manager.ServiceProvider.GetRequiredService<OwnedResource>();
        manager.Dispose();
        Check(owned.Disposed, "插件管理器作用域释放");
        using var throwing = new PluginManager(provider);
        throwing.Add<object, PluginEventArgs>(typeof(IDocumentPlugin), (_, _) => throw new InvalidOperationException("插件异常"));
        await ExpectAsync<InvalidOperationException>(() => throwing.RaiseAsync(typeof(IDocumentPlugin), new object(), new PluginEventArgs()).AsTask());
        Console.WriteLine("PASS PLUGIN_ORDER_STOP_REMOVE_EXCEPTION_SCOPE");
        #endregion
    }

    private static async Task AdaptersAsync()
    {
        #region 公共基础适配器构建独立解析与边界
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        foreach (var size in new[] { 1, 3, 7, 16 })
        {
            var received = 0;
            using var tester = SingleStreamDataAdapterTester.CreateTester(new FixedHeaderPackageAdapter(), (memory, _) =>
            {
                Check(Encoding.UTF8.GetString(memory.Span) == "测试", "完整消息");
                received++;
                return Task.CompletedTask;
            });
            await tester.RunAsync(Encoding.UTF8.GetBytes("测试"), 3, 3, size, timeout.Token);
            Check(received == 3, "拆包计数");
        }
        using var adapter = new FixedHeaderPackageAdapter();
        var writer = new ByteBlock(1024);
        using var writerLifetime = writer;
        var sequence = new ReadOnlySequence<byte>(Encoding.UTF8.GetBytes("独立"));
        adapter.SendInput(ref writer, in sequence);
        var wire = writer.Memory.ToArray();
        for (var cut = 0; cut <= wire.Length; cut++)
        {
            using var splitAdapter = new FixedHeaderPackageAdapter();
            using var splitReader = new PooledBytesReader();
            var messages = new List<string>();
            splitAdapter.ReceivedAsyncCallBack = (memory, _) => { messages.Add(Encoding.UTF8.GetString(memory.Span)); return ValueTask.CompletedTask; };
            splitReader.Reset(wire.AsMemory(0, cut));
            await splitAdapter.ReceivedInputAsync(splitReader);
            var pending = splitReader.Sequence.ToArray();
            var next = pending.Concat(wire.AsSpan(cut).ToArray()).ToArray();
            splitReader.Reset(next);
            await splitAdapter.ReceivedInputAsync(splitReader);
            Check(messages.SequenceEqual(new[] { "独立" }), $"逐切点 {cut}");
        }
        using (var mergedAdapter = new FixedHeaderPackageAdapter())
        using (var mergedReader = new PooledBytesReader())
        {
            var messages = new List<string>();
            mergedAdapter.ReceivedAsyncCallBack = (memory, _) => { messages.Add(Encoding.UTF8.GetString(memory.Span)); return ValueTask.CompletedTask; };
            mergedReader.Reset(wire.Concat(wire).ToArray());
            await mergedAdapter.ReceivedInputAsync(mergedReader);
            Check(messages.SequenceEqual(new[] { "独立", "独立" }), "连续两包");
        }
        var complete = new List<string>();
        adapter.ReceivedAsyncCallBack = (memory, _) => { complete.Add(Encoding.UTF8.GetString(memory.Span)); return ValueTask.CompletedTask; };
        using var reader = new PooledBytesReader();
        reader.Reset(wire.AsMemory(0, 2));
        await adapter.ReceivedInputAsync(reader);
        Check(complete.Count == 0 && reader.BytesRemaining == 2, "半包保留");
        reader.Reset(wire.AsMemory());
        await adapter.ReceivedInputAsync(reader);
        Check(complete.SequenceEqual(new[] { "独立" }) && reader.BytesRemaining == 0, "重交未消费部分");
        using var limited = new FixedHeaderPackageAdapter { MaxPackageSize = 1 };
        Expect<ArgumentOutOfRangeException>(() => limited.SendInput(ref writer, in sequence));
        using var invalidReader = new PooledBytesReader();
        invalidReader.Reset(wire);
        await ExpectAsync<ArgumentOutOfRangeException>(() => limited.ReceivedInputAsync(invalidReader).AsTask());
        using (var emptyAdapter = new FixedHeaderPackageAdapter())
        using (var emptyReader = new PooledBytesReader())
        {
            var emptyWriter = new ByteBlock(1024);
            using var emptyLifetime = emptyWriter;
            var emptySequence = ReadOnlySequence<byte>.Empty;
            emptyAdapter.SendInput(ref emptyWriter, in emptySequence);
            var count = 0;
            emptyAdapter.ReceivedAsyncCallBack = (memory, _) => { Check(memory.IsEmpty, "空载荷"); count++; return ValueTask.CompletedTask; };
            emptyReader.Reset(emptyWriter.Memory);
            await emptyAdapter.ReceivedInputAsync(emptyReader);
            Check(count == 1, "默认允许空包");
        }
        using var singleOwner = new FixedHeaderPackageAdapter();
        singleOwner.OnLoaded(new object());
        Expect<Exception>(() => singleOwner.OnLoaded(new object()));
        Console.WriteLine("PASS ADAPTER_SPLITS_MULTI_MESSAGE_BUILD_LIMIT_SINGLE_OWNER");
        #endregion
    }

    private static async Task AdapterRecoveryAsync()
    {
        #region 公共基础缓存超时与重同步
        using var adapter = new TerminatorPackageAdapter("\n")
        {
            CacheTimeoutEnable = true, CacheTimeout = TimeSpan.FromMilliseconds(30)
        };
        var values = new List<string>();
        adapter.ReceivedAsyncCallBack = (memory, _) => { values.Add(Encoding.UTF8.GetString(memory.Span)); return ValueTask.CompletedTask; };
        using var reader = new PooledBytesReader();
        reader.Reset(Encoding.UTF8.GetBytes("old"));
        await adapter.ReceivedInputAsync(reader);
        await Task.Delay(80);
        reader.Reset(Encoding.UTF8.GetBytes("oldnew\n"));
        await adapter.ReceivedInputAsync(reader);
        Check(values.SequenceEqual(new[] { "new" }), "超时丢弃旧半包后重新解析");
        Console.WriteLine("PASS ADAPTER_CACHE_TIMEOUT_REQUIRES_RETAINED_BYTES");
        #endregion
    }

    private static async Task WaitingMatchingAsync()
    {
        #region 公共基础请求匹配上报与筛选异常
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var server = new TcpService();
        server.Received = async (session, e) =>
        {
            var request = Encoding.UTF8.GetString(e.Memory.Span);
            await session.SendAsync(Encoding.UTF8.GetBytes("notice"), timeout.Token);
            await session.SendAsync(Encoding.UTF8.GetBytes(request), timeout.Token);
        };
        await server.SetupAsync(new TouchSocketConfig().SetListenIPHosts("127.0.0.1:0")
            .SetSingleStreamDataHandlingAdapter(() => new TerminatorPackageAdapter("\n")));
        await server.StartAsync(timeout.Token);
        try
        {
            var port = ((IPEndPoint)server.Monitors.Single().Socket.LocalEndPoint!).Port;
            using var client = new WaitingTcpClient();
            var notices = new ConcurrentQueue<string>();
            client.Received = (_, e) => { notices.Enqueue(Encoding.UTF8.GetString(e.Memory.Span)); return Task.CompletedTask; };
            await client.SetupAsync(new TouchSocketConfig().SetRemoteIPHost($"127.0.0.1:{port}")
                .SetSingleStreamDataHandlingAdapter(() => new TerminatorPackageAdapter("\n")));
            await client.ConnectAsync(timeout.Token);
            var options = new WaitingOptions { FilterFunc = response => Encoding.UTF8.GetString(response.Memory.Span) == "request-1" };
            using (var response = await client.SendThenResponseAsync(Encoding.UTF8.GetBytes("request-1"), options, timeout.Token))
                Check(Encoding.UTF8.GetString(response.Memory.Span) == "request-1", "匹配响应");
            Check(notices.SequenceEqual(new[] { "notice" }), "未匹配上报只处理一次");
            var throwing = new WaitingOptions { FilterFunc = _ => throw new InvalidOperationException("筛选异常") };
            await ExpectAsync<InvalidOperationException>(async () =>
            {
                using var response = await client.SendThenResponseAsync(Encoding.UTF8.GetBytes("request-2"), throwing, timeout.Token);
            });
            await client.CloseAsync("完成");
            Console.WriteLine("PASS WAITING_MATCH_UNMATCHED_REPORT_FILTER_EXCEPTION");
        }
        finally { await server.StopAsync(); }
        #endregion
    }

    private static async Task WaitingCancellationAsync()
    {
        #region 公共基础请求超时取消并发与断开
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var server = new TcpService();
        server.Received = async (session, e) =>
        {
            var text = Encoding.UTF8.GetString(e.Memory.Span);
            if (text == "silent") return;
            if (text == "close") { await session.CloseAsync("对端关闭"); return; }
            await session.SendAsync(e.Memory, timeout.Token);
        };
        await server.SetupAsync(new TouchSocketConfig().SetListenIPHosts("127.0.0.1:0")
            .SetSingleStreamDataHandlingAdapter(() => new TerminatorPackageAdapter("\n")));
        await server.StartAsync(timeout.Token);
        try
        {
            var port = ((IPEndPoint)server.Monitors.Single().Socket.LocalEndPoint!).Port;
            using var client = new WaitingTcpClient();
            await client.SetupAsync(new TouchSocketConfig().SetRemoteIPHost($"127.0.0.1:{port}")
                .SetSingleStreamDataHandlingAdapter(() => new TerminatorPackageAdapter("\n")));
            await client.ConnectAsync(timeout.Token);
            await ExpectAsync<TimeoutException>(async () => { using var r = await client.SendThenResponseAsync(Encoding.UTF8.GetBytes("silent"), 100); });
            using (var cancel = new CancellationTokenSource(100))
                await ExpectAsync<OperationCanceledException>(async () => { using var r = await client.SendThenResponseAsync(Encoding.UTF8.GetBytes("silent"), cancellationToken: cancel.Token); });
            var first = client.SendThenResponseAsync(Encoding.UTF8.GetBytes("one"), cancellationToken: timeout.Token);
            var second = client.SendThenResponseAsync(Encoding.UTF8.GetBytes("two"), cancellationToken: timeout.Token);
            using var one = await first;
            using var two = await second;
            Check(Encoding.UTF8.GetString(one.Memory.Span) == "one" && Encoding.UTF8.GetString(two.Memory.Span) == "two", "串行并发请求");
            await ExpectAsync<ClientNotConnectedException>(async () => { using var r = await client.SendThenResponseAsync(Encoding.UTF8.GetBytes("close"), cancellationToken: timeout.Token); });
            Console.WriteLine("PASS WAITING_TIMEOUT_CANCEL_SERIAL_REQUESTS_DISCONNECT");
        }
        finally { await server.StopAsync(); }
        #endregion
    }

    private static async Task RpcAsync()
    {
        #region 公共基础RPC注册与生成代理往返
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var server = new TcpDmtpService();
        await server.SetupAsync(new TouchSocketConfig().SetListenIPHosts("127.0.0.1:0")
            .ConfigureContainer(services => services.AddRpcStore(store => store.RegisterServer<DocumentCalculator>()))
            .ConfigurePlugins(plugins => plugins.UseDmtpRpc()));
        await server.StartAsync(timeout.Token);
        try
        {
            var port = ((IPEndPoint)server.Monitors.Single().Socket.LocalEndPoint!).Port;
            using var client = new TcpDmtpClient();
            await client.SetupAsync(new TouchSocketConfig().SetRemoteIPHost($"127.0.0.1:{port}")
                .ConfigurePlugins(plugins => plugins.UseDmtpRpc()));
            await client.ConnectAsync(timeout.Token);
            var actor = client.GetDmtpRpcActor();
            var value = await actor.InvokeTAsync<int>("DocumentSum", InvokeOption.WaitInvoke, 10, 20);
            var generated = await actor.DocumentSumAsync(10, 20);
            Check(value == 30 && generated == 30, "原始调用与生成代理");
            await client.CloseAsync("完成");
            Console.WriteLine("PASS RPC_REGISTRATION_RAW_AND_GENERATED_PROXY");
        }
        finally { await server.StopAsync(); }
        #endregion
    }

    private static Task FilesAsync()
    {
        #region 公共基础文件池独立位置与释放
        var path = Path.Combine(Path.GetTempPath(), "touchsocket-b2-" + Guid.NewGuid().ToString("N") + ".bin");
        try
        {
            using (var first = FilePool.GetStream(path))
            using (var second = FilePool.GetStream(path))
            {
                first.Write(new byte[] { 1, 2, 3 });
                first.Flush();
                Check(second.Position == 0 && second.ReadByte() == 1 && first.Position == 3, "访问器位置独立");
            }
            using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Check(exclusive.Length == 3, "最后访问器关闭后可独占打开");
            Console.WriteLine("PASS FILEPOOL_POSITIONS_AND_FINAL_RELEASE");
        }
        finally { File.Delete(path); }
        #endregion
        return Task.CompletedTask;
    }

    private static async Task ToolsAsync()
    {
        #region 公共基础消息注销依赖属性与动态调用
        var messenger = new AppMessenger();
        var receiver = new DocumentReceiver();
        messenger.Register(receiver);
        await messenger.SendAsync(nameof(DocumentReceiver.Notice));
        Check(receiver.Count == 1, "应用消息触发");
        messenger.Unregister(receiver);
        await ExpectAsync<Exception>(() => messenger.SendAsync(nameof(DocumentReceiver.Notice)).AsTask());
        Check(receiver.Count == 1, "注销后不再通知");
        using var settings = new DocumentSettings();
        Check(settings.GetValue(DocumentSettings.LimitProperty) == 10, "依赖属性默认值");
        settings.SetValue(DocumentSettings.LimitProperty, 20);
        Check(settings.GetValue(DocumentSettings.LimitProperty) == 20, "依赖属性赋值");
        var method = new Method(typeof(DocumentReceiver), nameof(DocumentReceiver.Double));
        var result = await method.InvokeAsync(receiver, new object[] { 3 });
        Check((int)result == 6, "动态调用返回值");
        var action = new ConsoleAction();
        var called = 0;
        action.Add("ping", "验证命令", () => { called++; });
        await action.RunAsync("ping");
        Check(called == 1, "命令执行");
        Console.WriteLine("PASS MESSENGER_UNREGISTER_PROPERTY_DYNAMIC_CONSOLE");
        #endregion
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException("应抛出 " + typeof(T).Name);
    }
    private static async Task ExpectAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); } catch (T) { return; }
        throw new InvalidOperationException("应抛出 " + typeof(T).Name);
    }
}

#region 公共基础手动包字段顺序
public sealed class DocumentManualPacket : PackageBase
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public override void Package<TWriter>(ref TWriter writer)
    {
        WriterExtension.WriteValue(ref writer, Id, EndianType.Big);
        WriterExtension.WriteString(ref writer, Name);
    }
    public override void Unpackage<TReader>(ref TReader reader)
    {
        Id = ReaderExtension.ReadValue<TReader, int>(ref reader, EndianType.Big);
        Name = ReaderExtension.ReadString(ref reader);
    }
}
#endregion

#region 公共基础序列化与插件RPC类型定义
#region 公共基础序列化类型定义
public sealed class DocumentPayload { public int Id { get; set; } public string Text { get; set; } = ""; }
[GeneratorPackage]
public partial class DocumentPacket : PackageBase { public int Id { get; set; } public string Name { get; set; } = ""; }
#endregion
#region 公共基础依赖注入类型定义
public sealed class OwnedResource : IDisposable { public bool Disposed { get; private set; } public void Dispose() => Disposed = true; }
public sealed class SharedResource { }
#endregion
#region 公共基础消息与属性类型定义
public sealed class DocumentReceiver : IMessageObject
{
    public int Count { get; private set; }
    [AppMessage]
    public void Notice() => Count++;
    [DynamicMethod]
    public int Double(int value) => value * 2;
}
public sealed class DocumentSettings : DependencyObject
{
    public static readonly DependencyProperty<int> LimitProperty = new("Limit", 10);
}
#endregion
#region 公共基础插件接口定义
[DynamicMethod]
public interface IDocumentPlugin : IPlugin { Task OnDocument(object sender, PluginEventArgs e); }
#endregion
#region 公共基础RPC契约定义
public sealed class DocumentCalculator : SingletonRpcServer
{
    [DmtpRpc(InvokeKey = "DocumentSum")]
    public int DocumentSum(int left, int right) => left + right;
}
[GeneratorRpcProxy]
public interface IDocumentCalculator : IRpcServer
{
    [DmtpRpc(InvokeKey = "DocumentSum")]
    int DocumentSum(int left, int right);
}
#endregion
#endregion
