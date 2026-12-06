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
// Index and Range are provided by .NET Core 3+ / .NET Standard 2.1+.
// Older targets need the same offset semantics for C# index and slice syntax.
#if !NETCOREAPP3_0_OR_GREATER && !NETSTANDARD2_1_OR_GREATER
namespace System
{
    internal readonly struct Index : global::System.IEquatable<Index>
    {
        // Complementing the value distinguishes ^0 from 0 without another field.
        private readonly int m_value;

        public Index(int value, bool fromEnd = false)
        {
            if (value < 0) throw new global::System.ArgumentOutOfRangeException(nameof(value));
            this.m_value = fromEnd ? ~value : value;
        }

        public static Index Start => new Index(0);
        public static Index End => new Index(0, true);
        public int Value => this.IsFromEnd ? ~this.m_value : this.m_value;
        public bool IsFromEnd => this.m_value < 0;
        public static Index FromStart(int value) => new Index(value);
        public static Index FromEnd(int value) => new Index(value, true);
        public int GetOffset(int length) => this.IsFromEnd ? unchecked(length - this.Value) : this.Value;
        public static implicit operator Index(int value) => new Index(value);
        public bool Equals(Index other) => this.m_value == other.m_value;
        public override bool Equals(object value) => value is Index other && this.Equals(other);
        public override int GetHashCode() => this.m_value;
        public override string ToString() => (this.IsFromEnd ? "^" : "") + this.Value.ToString(global::System.Globalization.CultureInfo.InvariantCulture);
    }

    internal readonly struct Range : global::System.IEquatable<Range>
    {
        public Range(Index start, Index end)
        {
            this.Start = start;
            this.End = end;
        }

        public Index Start { get; }
        public Index End { get; }
        public static Range All => new Range(Index.Start, Index.End);
        public static Range StartAt(Index start) => new Range(start, Index.End);
        public static Range EndAt(Index end) => new Range(Index.Start, end);

        public (int Offset, int Length) GetOffsetAndLength(int length)
        {
            var start = this.Start.GetOffset(length);
            var end = this.End.GetOffset(length);
            if (length < 0 || (uint)end > (uint)length || (uint)start > (uint)end)
                throw new global::System.ArgumentOutOfRangeException(nameof(length));
            return (start, end - start);
        }

        public bool Equals(Range other) => this.Start.Equals(other.Start) && this.End.Equals(other.End);
        public override bool Equals(object value) => value is Range other && this.Equals(other);
        public override int GetHashCode() => unchecked((this.Start.GetHashCode() * 397) ^ this.End.GetHashCode());
        public override string ToString() => this.Start.ToString() + ".." + this.End.ToString();
    }
}
#endif
