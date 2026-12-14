using System.Buffers;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace TouchSocket.Mqtt;

/// <summary>每个主题一个文件的保留消息存储。使用独占目录，重启后可恢复主题和正文。</summary>
/// <remarks>先在同一目录写入临时文件，再原子替换。目录需要支持文件替换。</remarks>
public sealed class FileMqttRetainedStore : IMqttRetainedStore
{
    private const int Format = 0x01525354;
    private readonly string m_directory;

    /// <summary>打开或创建此 Broker 的专用目录。</summary>
    public FileMqttRetainedStore(string directory)
    {
        this.m_directory = Directory.CreateDirectory(directory).FullName;
    }

    private string GetPath(string topic)
    {
        using var hash = SHA256.Create();
        var bytes = hash.ComputeHash(Encoding.UTF8.GetBytes(topic));
        return Path.Combine(this.m_directory, BitConverter.ToString(bytes).Replace("-", "") + ".tsretain");
    }

    private static MqttRetainedInfo ReadHeader(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, true);
        if (reader.ReadInt32() != Format)
        {
            throw new InvalidDataException();
        }
        var topic = reader.ReadString();
        var qos = reader.ReadByte();
        var publisher = reader.ReadString();
        var length = reader.ReadInt32();
        if (topic.Length == 0 || qos > 2 || length <= 0 || stream.Length - stream.Position != length)
        {
            throw new InvalidDataException();
        }
        return new MqttRetainedInfo(topic, (QosLevel)qos, publisher.Length == 0 ? null : publisher);
    }

    /// <inheritdoc/>
    public IEnumerable<MqttRetainedInfo> LoadIndex()
    {
        foreach (var file in Directory.EnumerateFiles(this.m_directory, "*.tsretain"))
        {
            using var input = File.OpenRead(file);
            var info = ReadHeader(input);
            if (!string.Equals(file, this.GetPath(info.Topic), StringComparison.Ordinal))
            {
                throw new InvalidDataException();
            }
            yield return info;
        }
    }

    /// <inheritdoc/>
    public async ValueTask WriteAsync(MqttRetainedInfo info, ReadOnlySequence<byte> payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = this.GetPath(info.Topic);
        if (payload.IsEmpty)
        {
            File.Delete(path);
            return;
        }

        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
            {
                using (var writer = new BinaryWriter(output, Encoding.UTF8, true))
                {
                    writer.Write(Format);
                    writer.Write(info.Topic);
                    writer.Write((byte)info.QosLevel);
                    writer.Write(info.PublisherId ?? string.Empty);
                    writer.Write(checked((int)payload.Length));
                }
                foreach (var segment in payload)
                {
                    await output.WriteAsync(segment, cancellationToken).ConfigureDefaultAwait();
                }
                await output.FlushAsync(cancellationToken).ConfigureDefaultAwait();
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (File.Exists(path))
            {
                File.Replace(temporary, path, null);
            }
            else
            {
                File.Move(temporary, path);
            }
        }
        catch
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            throw;
        }
    }

    /// <inheritdoc/>
    public async ValueTask<ReadOnlyMemory<byte>> ReadAsync(string topic, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var input = new FileStream(this.GetPath(topic), FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
        if (ReadHeader(input).Topic != topic)
        {
            throw new InvalidDataException();
        }
        var data = new byte[checked((int)(input.Length - input.Position))];
        var offset = 0;
        while (offset < data.Length)
        {
            var count = await input.ReadAsync(data, offset, data.Length - offset, cancellationToken).ConfigureDefaultAwait();
            if (count == 0)
            {
                throw new EndOfStreamException();
            }
            offset += count;
        }
        return data;
    }

    /// <inheritdoc/>
    public void Clear()
    {
        foreach (var file in Directory.EnumerateFiles(this.m_directory, "*.tsretain"))
        {
            File.Delete(file);
        }
    }
}
