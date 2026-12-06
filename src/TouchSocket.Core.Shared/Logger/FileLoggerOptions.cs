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


namespace TouchSocket.Core;

/// <summary>文件日志选项，配置由宿主提供，构造与更新时复制。</summary>
public sealed class FileLoggerOptions
{
    /// <summary>输出目录，默认位于应用程序目录下的 logs 文件夹。</summary>
    public string DirectoryPath { get; set; } = Path.Combine(AppContext.BaseDirectory, "logs");

    /// <summary>文件名前缀。后缀包含日期、实例标识及滚动序号，避免实例间覆盖。</summary>
    public string FileNamePrefix { get; set; } = "TouchSocket";

    /// <summary>单文件大小上限，默认 10 MiB。单条超限日志独占一个文件。</summary>
    public long FileSizeLimitBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>保留文件数量，默认 31。null 表示不限；活动文件不会被清理。</summary>
    public int? RetainedFileCountLimit { get; set; } = 31;

    /// <summary>管道背压阈值，默认 64 KiB；达到阈值时等待消费。创建后固定。</summary>
    public int BufferSize { get; set; } = 64 * 1024;

    /// <summary>是否输出作用域，默认为 true。</summary>
    public bool IncludeScopes { get; set; } = true;

    /// <summary>是否使用 UTC 时间，默认为 false。</summary>
    public bool UseUtcTimestamp { get; set; }

    internal FileLoggerOptions Snapshot()
    {
        if (string.IsNullOrWhiteSpace(this.DirectoryPath))
        {
            throw new ArgumentException(TouchSocket.Core.Strings.FileLogDirectoryRequired, nameof(this.DirectoryPath));
        }
        if (string.IsNullOrWhiteSpace(this.FileNamePrefix) || this.FileNamePrefix.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || this.FileNamePrefix.IndexOfAny(new[] { '/', '\\', '*', '?' }) >= 0)
        {
            throw new ArgumentException(TouchSocket.Core.Strings.FileLogPrefixInvalid, nameof(this.FileNamePrefix));
        }
        if (this.FileSizeLimitBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(this.FileSizeLimitBytes));
        }
        if (this.RetainedFileCountLimit.HasValue && this.RetainedFileCountLimit.Value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(this.RetainedFileCountLimit));
        }
        if (this.BufferSize < 256)
        {
            throw new ArgumentOutOfRangeException(nameof(this.BufferSize));
        }
        return new FileLoggerOptions
        {
            DirectoryPath = Path.GetFullPath(this.DirectoryPath),
            FileNamePrefix = this.FileNamePrefix,
            FileSizeLimitBytes = this.FileSizeLimitBytes,
            RetainedFileCountLimit = this.RetainedFileCountLimit,
            BufferSize = this.BufferSize,
            IncludeScopes = this.IncludeScopes,
            UseUtcTimestamp = this.UseUtcTimestamp
        };
    }
}
