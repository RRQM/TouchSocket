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

using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.IO.Pipelines;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace TouchSocket.Core;

/// <summary>
/// 基于 Pipe 的文件日志提供器。生产端将 UTF-8 日志直接提交到池化管道，后台独占文件。
/// 稳态无异常、无滚动且 formatter/Scope 自身不分配时，编码、入管道和写盘不产生逐条堆分配。
/// Dispose 排空已接收的数据。后台失败由 LastWriteException、WriteFailureCount 和 FlushAsync 报告。
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private const int HeaderSize = 12;
    private static readonly object s_fileLock = new object();
    private static readonly HashSet<string> s_activeFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static readonly Encoding s_encoding = new UTF8Encoding(false);
    private readonly object m_writeLock = new object();
    private readonly object m_progressLock = new object();
    private readonly object m_disposeLock = new object();
    private readonly Dictionary<int, FileLoggerOptions> m_versions = new Dictionary<int, FileLoggerOptions>();
    private readonly AutoResetEvent m_dataAvailable;
    private readonly AutoResetEvent m_spaceAvailable;
    private readonly Pipe m_pipe;
    private readonly Thread m_worker;
    private readonly string m_instanceId = Guid.NewGuid().ToString("N");
    private ValueByteBlock m_buffer;
    private FileLoggerOptions m_options;
    private IExternalScopeProvider m_scopeProvider = new LoggerExternalScopeProvider();
    private int m_version = 1;
    private int m_publishedVersion;
    private int m_stopping;
    private bool m_inWrite;
    private bool m_disposed;
    private bool m_finished;
    private Exception m_lastWriteException;
    private long m_writeFailureCount;
    private long m_reportedFailureCount;
    private long m_acceptedCount;
    private long m_processedCount;
    private long m_flushedCount;
    private long m_writerAllocatedBytes;

    // 以下文件状态只由管道消费线程访问。
    private FileStream m_stream;
    private string m_currentPath;
    private FileLoggerOptions m_currentOptions;
    private FileLoggerOptions m_readerOptions;
    private int m_readerVersion;
    private int m_currentDate;
    private long m_length;
    private long m_sequence;

    /// <summary>创建提供器，选项会被复制。直接创建时调用者负责释放。</summary>
    public FileLoggerProvider(FileLoggerOptions options)
    {
        ThrowHelper.ThrowIfNull(options, nameof(options));
        this.m_options = options.Snapshot();
        this.m_pipe = new Pipe(new PipeOptions(readerScheduler: PipeScheduler.Inline, writerScheduler: PipeScheduler.Inline,
            pauseWriterThreshold: this.m_options.BufferSize, resumeWriterThreshold: this.m_options.BufferSize / 2,
            useSynchronizationContext: false));
        this.m_buffer = new ValueByteBlock(1024);
        this.m_dataAvailable = new AutoResetEvent(false);
        this.m_spaceAvailable = new AutoResetEvent(false);
        this.m_worker = new Thread(this.ProcessPipe) { IsBackground = true, Name = "TouchSocket file logger" };
        this.m_worker.Start();
    }

    /// <summary>最近一次后台文件操作异常。成功写入不会清除此诊断信息。</summary>
    public Exception LastWriteException => Volatile.Read(ref this.m_lastWriteException);

    /// <summary>后台文件操作失败次数。</summary>
    public long WriteFailureCount => Interlocked.Read(ref this.m_writeFailureCount);

    internal long WriterAllocatedBytes => Interlocked.Read(ref this.m_writerAllocatedBytes);

    /// <summary>更新后续日志选项，可由宿主的配置监视器调用。BufferSize 创建后固定。</summary>
    public void UpdateOptions(FileLoggerOptions options)
    {
        ThrowHelper.ThrowIfNull(options, nameof(options));
        var snapshot = options.Snapshot();
        lock (this.m_writeLock)
        {
            this.ThrowIfDisposed();
            if (snapshot.BufferSize != this.m_options.BufferSize)
            {
                throw new ArgumentException(TouchSocket.Core.Strings.FileLogPipeCapacityImmutable, nameof(options));
            }
            this.m_options = snapshot;
            this.m_version = checked(this.m_version + 1);
        }
    }

    /// <inheritdoc/>
    public ILogger CreateLogger(string categoryName)
    {
        ThrowHelper.ThrowIfNull(categoryName, nameof(categoryName));
        this.ThrowIfDisposed();
        return new FileLogger(this, categoryName);
    }

    /// <inheritdoc/>
    public void SetScopeProvider(IExternalScopeProvider scopeProvider)
    {
        ThrowHelper.ThrowIfNull(scopeProvider, nameof(scopeProvider));
        Volatile.Write(ref this.m_scopeProvider, scopeProvider);
    }

    /// <summary>等待此前接收的日志写入并刷新；报告自上次刷新以来的后台失败。</summary>
    public void Flush()
    {
        long target;
        lock (this.m_writeLock)
        {
            this.ThrowIfDisposed();
            target = this.m_acceptedCount;
        }
        lock (this.m_progressLock)
        {
            while (this.m_flushedCount < target && !this.m_finished)
            {
                Monitor.Wait(this.m_progressLock);
            }
            var failures = this.WriteFailureCount;
            if (failures != this.m_reportedFailureCount)
            {
                this.m_reportedFailureCount = failures;
                throw new IOException(TouchSocket.Core.Strings.FileLogWriteFailed, this.LastWriteException);
            }
        }
    }

    /// <summary>在后台等待显式刷新。此控制操作会创建 Task，日志写入路径不会创建 Task。</summary>
    public Task FlushAsync() => Task.Run(this.Flush);

    /// <summary>停止接收，完成管道并等待消费线程排空和释放文件。可重复及并发调用。</summary>
    public void Dispose()
    {
        lock (this.m_disposeLock)
        {
            if (this.m_disposed)
            {
                return;
            }
            Interlocked.Exchange(ref this.m_stopping, 1);
            lock (this.m_writeLock)
            {
                this.m_pipe.Writer.Complete();
                this.m_dataAvailable.Set();
            }
            this.m_worker.Join();
            this.m_buffer.Dispose();
            this.m_dataAvailable.Dispose();
            this.m_spaceAvailable.Dispose();
            this.m_versions.Clear();
            this.m_disposed = true;
        }
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref this.m_stopping) != 0)
        {
            throw new ObjectDisposedException(nameof(FileLoggerProvider));
        }
    }

    private void Write<TState>(string category, LogLevel level, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
    {
        lock (this.m_writeLock)
        {
            if (Volatile.Read(ref this.m_stopping) != 0)
            {
                return;
            }
            if (this.m_inWrite)
            {
                throw new InvalidOperationException(TouchSocket.Core.Strings.FileLogFormatterReentrancy);
            }
            this.m_inWrite = true;
            try
            {
                ThrowHelper.ThrowIfNull(formatter, nameof(formatter));
                var message = formatter(state, exception);
                var options = this.m_options;
                var timestamp = options.UseUtcTimestamp ? DateTimeOffset.UtcNow : DateTimeOffset.Now;
                this.m_buffer.Reset();
                this.m_buffer.Advance(HeaderSize);
                Utf8Formatter.TryFormat(timestamp, this.m_buffer.GetSpan(64), out var written, new StandardFormat('O'));
                this.m_buffer.Advance(written);
                this.WriteText(" | ");
                this.WriteText(level switch
                {
                    LogLevel.Trace => "Trace",
                    LogLevel.Debug => "Debug",
                    LogLevel.Information => "Information",
                    LogLevel.Warning => "Warning",
                    LogLevel.Error => "Error",
                    _ => "Critical"
                });
                this.WriteText(" | ");
                this.WriteText(category);
                this.WriteText("[");
                this.WriteInteger(eventId.Id);
                if (!string.IsNullOrEmpty(eventId.Name))
                {
                    this.WriteText(":");
                    this.WriteText(eventId.Name);
                }
                this.WriteText("] | ");
                this.WriteText(message);
                if (options.IncludeScopes)
                {
                    Volatile.Read(ref this.m_scopeProvider).ForEachScope(static (scope, provider) => provider.WriteScope(scope), this);
                }
                if (exception != null)
                {
                    this.WriteText(Environment.NewLine);
                    this.WriteText(exception.ToString());
                }
                this.WriteText(Environment.NewLine);
                var header = this.m_buffer.TotalMemory.Span;
                WriteHeader(header, 0, this.m_buffer.Length - HeaderSize);
                WriteHeader(header, 4, this.m_version);
                WriteHeader(header, 8, (timestamp.Year * 10000) + (timestamp.Month * 100) + timestamp.Day);
                if (this.m_publishedVersion != this.m_version)
                {
                    lock (this.m_versions)
                    {
                        this.m_versions.Add(this.m_version, options);
                    }
                    this.m_publishedVersion = this.m_version;
                }
                this.m_buffer.Span.CopyTo(this.m_pipe.Writer.GetSpan(this.m_buffer.Length));
                this.m_pipe.Writer.Advance(this.m_buffer.Length);
                this.m_acceptedCount++;
                var flush = this.m_pipe.Writer.FlushAsync();
                this.m_dataAvailable.Set();
                // ILogger 是同步接口；等待管道解除背压，不调用 AsTask，避免每次等待创建 Task。
                while (!flush.IsCompleted)
                {
                    this.m_spaceAvailable.WaitOne();
                }
                _ = flush.GetAwaiter().GetResult();
            }
            finally
            {
                this.m_inWrite = false;
            }
        }
    }

    private unsafe void WriteText(string value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            // 一次编码完整字符段，避免在代理项中间分块而破坏非 BMP 字符。
            var destination = this.m_buffer.GetSpan(s_encoding.GetMaxByteCount(value.Length));
            fixed (char* chars = value)
            fixed (byte* bytes = &destination[0])
            {
                var written = s_encoding.GetBytes(chars, value.Length, bytes, destination.Length);
                this.m_buffer.Advance(written);
            }
        }
    }

    private void WriteInteger(long value)
    {
        Utf8Formatter.TryFormat(value, this.m_buffer.GetSpan(32), out var written);
        this.m_buffer.Advance(written);
    }

    private void WriteScope(object scope)
    {
        this.WriteText(" => ");
        if (scope is IReadOnlyList<KeyValuePair<string, object>> list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (i > 0)
                {
                    this.WriteText(", ");
                }

                this.WriteText(list[i].Key);
                this.WriteText("=");
                this.WriteScopeValue(list[i].Value);
            }
        }
        else if (scope is IEnumerable<KeyValuePair<string, object>> pairs)
        {
            var first = true;
            foreach (var pair in pairs)
            {
                if (!first)
                {
                    this.WriteText(", ");
                }

                first = false;
                this.WriteText(pair.Key);
                this.WriteText("=");
                this.WriteScopeValue(pair.Value);
            }
        }
        else
        {
            this.WriteScopeValue(scope);
        }
    }

    private void WriteScopeValue(object value)
    {
        switch (value)
        {
            case null: return;
            case string text: this.WriteText(text); return;
            case int number: this.WriteInteger(number); return;
            case long number: this.WriteInteger(number); return;
            case bool flag: this.WriteText(flag ? "True" : "False"); return;
            default: this.WriteText(value.ToString()); return;
        }
    }

    private void ProcessPipe()
    {
#if NET6_0_OR_GREATER
        var allocationStart = GC.GetAllocatedBytesForCurrentThread();
#endif
        Exception fatalError = null;
        try
        {
            while (true)
            {
                if (!this.m_pipe.Reader.TryRead(out var result))
                {
                    this.m_dataAvailable.WaitOne();
                    continue;
                }
                var consumed = this.ProcessBuffer(result.Buffer);
                var fullyConsumed = consumed.Equals(result.Buffer.End);
                this.m_pipe.Reader.AdvanceTo(consumed, result.Buffer.End);
                this.m_spaceAvailable.Set();
                this.FlushCurrent();
                lock (this.m_progressLock)
                {
                    this.m_flushedCount = this.m_processedCount;
#if NET6_0_OR_GREATER
                    Interlocked.Exchange(ref this.m_writerAllocatedBytes, GC.GetAllocatedBytesForCurrentThread() - allocationStart);
#endif
                    Monitor.PulseAll(this.m_progressLock);
                }
                if (result.IsCompleted)
                {
                    if (!fullyConsumed)
                    {
                        throw new InvalidDataException(TouchSocket.Core.Strings.FileLogFrameIncomplete);
                    }
                    break;
                }
            }
        }
        catch (Exception exception)
        {
            fatalError = exception;
            Interlocked.Exchange(ref this.m_stopping, 1);
            this.RecordFailure(exception);
        }
        finally
        {
            this.CloseCurrent();
            this.m_pipe.Reader.Complete(fatalError);
            this.m_spaceAvailable.Set();
            lock (this.m_progressLock)
            {
                this.m_finished = true;
                Monitor.PulseAll(this.m_progressLock);
            }
        }
    }

    private SequencePosition ProcessBuffer(ReadOnlySequence<byte> buffer)
    {
        var remaining = buffer;
        Span<byte> header = stackalloc byte[HeaderSize];
        while (remaining.Length >= HeaderSize)
        {
            remaining.Slice(0, HeaderSize).CopyTo(header);
            var length = ReadHeader(header, 0);
            if (length < 0)
            {
                throw new InvalidDataException(TouchSocket.Core.Strings.FileLogFrameLengthInvalid);
            }

            if (remaining.Length - HeaderSize < length)
            {
                break;
            }

            var version = ReadHeader(header, 4);
            var date = ReadHeader(header, 8);
            if (version != this.m_readerVersion)
            {
                lock (this.m_versions)
                {
                    this.m_readerOptions = this.m_versions[version];
                    this.m_versions.Remove(this.m_readerVersion);
                }
                this.m_readerVersion = version;
            }
            try
            {
                this.EnsureFile(this.m_readerOptions, date, length);
                foreach (var memory in remaining.Slice(HeaderSize, length))
                {
#if NET6_0_OR_GREATER || NETSTANDARD2_1_OR_GREATER
                    this.m_stream.Write(memory.Span);
#else
                    if (!MemoryMarshal.TryGetArray(memory, out var segment))
                    {
                        throw new InvalidOperationException(TouchSocket.Core.Strings.FileLogRequiresArrayMemoryPool);
                    }

                    this.m_stream.Write(segment.Array, segment.Offset, segment.Count);
#endif
                }
                this.m_length += length;
            }
            catch (Exception exception)
            {
                this.RecordFailure(exception);
                this.CloseCurrent();
            }
            remaining = remaining.Slice(HeaderSize + (long)length);
            this.m_processedCount++;
        }
        return remaining.Start;
    }

    private void EnsureFile(FileLoggerOptions options, int date, int length)
    {
        if (this.m_stream != null && ReferenceEquals(options, this.m_currentOptions) && date == this.m_currentDate
            && (this.m_length == 0 || length <= options.FileSizeLimitBytes - this.m_length))
        {
            return;
        }

        this.CloseCurrent();
        Directory.CreateDirectory(options.DirectoryPath);
        var path = Path.Combine(options.DirectoryPath, options.FileNamePrefix + "-" + date.ToString("D8", CultureInfo.InvariantCulture)
            + "-" + this.m_instanceId + "-" + (++this.m_sequence).ToString("D6", CultureInfo.InvariantCulture) + ".log");
        lock (s_fileLock)
        {
            this.m_stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 16384);
            this.m_currentPath = path;
            s_activeFiles.Add(path);
            this.TrimFiles(options);
        }
        this.m_currentOptions = options;
        this.m_currentDate = date;
    }

    private void FlushCurrent()
    {
        try { this.m_stream?.Flush(); }
        catch (Exception exception) { this.RecordFailure(exception); this.CloseCurrent(); }
    }

    private void CloseCurrent()
    {
        lock (s_fileLock)
        {
            try { this.m_stream?.Dispose(); }
            catch (Exception exception) { this.RecordFailure(exception); }
            finally
            {
                if (this.m_currentPath != null)
                {
                    s_activeFiles.Remove(this.m_currentPath);
                }

                this.m_stream = null;
                this.m_currentPath = null;
                this.m_currentOptions = null;
                this.m_length = 0;
            }
        }
    }

    private void TrimFiles(FileLoggerOptions options)
    {
        if (!options.RetainedFileCountLimit.HasValue)
        {
            return;
        }

        try
        {
            var pattern = new Regex("^" + Regex.Escape(options.FileNamePrefix) + @"-\d{8}-[0-9a-f]{32}-\d{6,}\.log$", RegexOptions.CultureInvariant);
            var files = new DirectoryInfo(options.DirectoryPath).GetFiles("*.log").Where(file => pattern.IsMatch(file.Name))
                .OrderBy(file => file.LastWriteTimeUtc).ThenBy(file => file.Name, StringComparer.Ordinal).ToArray();
            var remaining = files.Length;
            foreach (var file in files)
            {
                if (remaining <= options.RetainedFileCountLimit.Value)
                {
                    break;
                }

                if (s_activeFiles.Contains(file.FullName))
                {
                    continue;
                }

                try
                {
                    using (new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.None)) { }
                    File.Delete(file.FullName);
                    remaining--;
                }
                catch (IOException) { /* 活动文件或已被其他实例删除的文件留待下次滚动处理。 */ }
            }
        }
        catch (Exception exception) { this.RecordFailure(exception); }
    }

    private void RecordFailure(Exception exception)
    {
        Volatile.Write(ref this.m_lastWriteException, exception);
        Interlocked.Increment(ref this.m_writeFailureCount);
    }

    private static void WriteHeader(Span<byte> header, int offset, int value)
    {
        var field = header.Slice(offset, 4);
        field.WriteValue(value, EndianType.Little);
    }

    private static int ReadHeader(ReadOnlySpan<byte> header, int offset)
    {
        var field = header.Slice(offset, 4);
        return field.ReadValue<int>(EndianType.Little);
    }

    private sealed class FileLogger : ILogger
    {
        private readonly FileLoggerProvider m_provider;
        private readonly string m_category;
        public FileLogger(FileLoggerProvider provider, string category) { this.m_provider = provider; this.m_category = category; }
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => Volatile.Read(ref this.m_provider.m_scopeProvider).Push(state);
        public bool IsEnabled(LogLevel level) => Volatile.Read(ref this.m_provider.m_stopping) == 0 && level >= LogLevel.Trace && level <= LogLevel.Critical;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        {
            if (this.IsEnabled(level))
            {
                this.m_provider.Write(this.m_category, level, eventId, state, exception, formatter);
            }
        }
    }
}
