using System.Buffers;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TouchSocket.Core;
using TouchSocket.Sockets;

namespace CoreConsoleApp;

internal static class AdditionalExamples
{
    #region Core内存与适配器
    public static async Task RunCoreAsync()
    {
        var block = new ByteBlock(64);
        using var lifetime = block;
        WriterExtension.WriteValue(ref block, 42, EndianType.Big);
        block.SeekToStart();
        if (ReaderExtension.ReadValue<ByteBlock, int>(ref block, EndianType.Big) != 42)
            throw new InvalidDataException("Endian roundtrip failed.");
        using var adapter = new FixedHeaderPackageAdapter();
        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        adapter.ReceivedAsyncCallBack = (data, _) =>
        {
            received.TrySetResult(Encoding.UTF8.GetString(data.Span));
            return ValueTask.CompletedTask;
        };
        block.Reset();
        var sequence = new ReadOnlySequence<byte>(Encoding.UTF8.GetBytes("Pro"));
        adapter.SendInput(ref block, in sequence);
        using var reader = new PooledBytesReader();
        reader.Reset(block.Memory);
        await adapter.ReceivedInputAsync(reader);
        if (await received.Task.WaitAsync(TimeSpan.FromSeconds(5)) != "Pro")
            throw new InvalidDataException("Adapter roundtrip failed.");
        Console.WriteLine("CORE_PASS");
    }
    #endregion
}
