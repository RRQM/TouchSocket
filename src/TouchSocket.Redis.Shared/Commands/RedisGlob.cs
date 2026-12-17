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

namespace TouchSocket.Redis;

internal static class RedisGlob
{
    public static bool IsMatch(string text, string pattern, bool ignoreCase = false)
    {
        if (pattern is null)
        {
            return false;
        }

        if (text is null)
        {
            return false;
        }

        return IsMatch(text, 0, pattern, 0, ignoreCase);
    }

    private static bool IsMatch(string text, int textIndex, string pattern, int patternIndex, bool ignoreCase)
    {
        while (patternIndex < pattern.Length)
        {
            var p = pattern[patternIndex];
            if (p == '*')
            {
                while (patternIndex < pattern.Length && pattern[patternIndex] == '*')
                {
                    patternIndex++;
                }

                if (patternIndex == pattern.Length)
                {
                    return true;
                }

                while (textIndex <= text.Length)
                {
                    if (IsMatch(text, textIndex, pattern, patternIndex, ignoreCase))
                    {
                        return true;
                    }
                    textIndex++;
                }

                return false;
            }

            if (textIndex >= text.Length)
            {
                return false;
            }

            if (p == '?')
            {
                textIndex++;
                patternIndex++;
                continue;
            }

            if (p == '[')
            {
                patternIndex++;
                var negate = false;
                if (patternIndex < pattern.Length && pattern[patternIndex] == '^')
                {
                    negate = true;
                    patternIndex++;
                }

                var matched = false;
                var current = NormalizeChar(text[textIndex], ignoreCase);
                while (patternIndex < pattern.Length && pattern[patternIndex] != ']')
                {
                    if (pattern[patternIndex] == '\\' && patternIndex + 1 < pattern.Length)
                    {
                        patternIndex++;
                        if (NormalizeChar(pattern[patternIndex], ignoreCase) == current)
                        {
                            matched = true;
                        }
                        patternIndex++;
                    }
                    else if (patternIndex + 2 < pattern.Length && pattern[patternIndex + 1] == '-' && pattern[patternIndex + 2] != ']')
                    {
                        var start = NormalizeChar(pattern[patternIndex], ignoreCase);
                        var end = NormalizeChar(pattern[patternIndex + 2], ignoreCase);
                        if (start > end)
                        {
                            var temp = start;
                            start = end;
                            end = temp;
                        }

                        if (current >= start && current <= end)
                        {
                            matched = true;
                        }

                        patternIndex += 3;
                    }
                    else
                    {
                        if (NormalizeChar(pattern[patternIndex], ignoreCase) == current)
                        {
                            matched = true;
                        }

                        patternIndex++;
                    }
                }

                if (patternIndex < pattern.Length && pattern[patternIndex] == ']')
                {
                    patternIndex++;
                }

                if (negate)
                {
                    matched = !matched;
                }

                if (!matched)
                {
                    return false;
                }

                textIndex++;
                continue;
            }

            if (p == '\\' && patternIndex + 1 < pattern.Length)
            {
                patternIndex++;
                p = pattern[patternIndex];
            }

            if (NormalizeChar(p, ignoreCase) != NormalizeChar(text[textIndex], ignoreCase))
            {
                return false;
            }

            textIndex++;
            patternIndex++;
        }

        return textIndex == text.Length;
    }

    private static char NormalizeChar(char c, bool ignoreCase)
    {
        return ignoreCase ? char.ToLowerInvariant(c) : c;
    }
}
