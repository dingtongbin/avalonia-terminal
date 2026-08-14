// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Text;

namespace TerminalKit;

/// <summary>
/// 拖放文件路径 → 终端输入文本的转义工具。
/// 单文件含空格/引号时以引号包裹(反斜杠转义);多文件以空格分隔。
/// </summary>
public static class TerminalFileDrop
{
    /// <summary>
    /// 将拖放文件路径列表转换为终端输入文本。
    /// </summary>
    /// <param name="paths">文件路径列表。</param>
    /// <returns>注入文本。</returns>
    public static string BuildDropText(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var builder = new StringBuilder();
        bool first = true;
        foreach (string path in paths)
        {
            if (string.IsNullOrEmpty(path))
            {
                continue;
            }

            if (!first)
            {
                builder.Append(' ');
            }

            builder.Append(EscapePath(path));
            first = false;
        }

        return builder.ToString();
    }

    /// <summary>
    /// 转义单个路径:含空格或引号时用引号包裹,内部引号与反斜杠转义。
    /// </summary>
    /// <param name="path">路径。</param>
    /// <returns>转义后的路径。</returns>
    public static string EscapePath(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return string.Empty;
        }

        bool needsQuotes = path.IndexOfAny([' ', '\t', '"']) >= 0;
        if (!needsQuotes)
        {
            return path;
        }

        var builder = new StringBuilder(path.Length + 2);
        builder.Append('"');
        foreach (char c in path)
        {
            // 仅转义引号;路径反斜杠按原样保留(Windows cmd 语义)
            if (c == '"')
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        builder.Append('"');
        return builder.ToString();
    }
}
