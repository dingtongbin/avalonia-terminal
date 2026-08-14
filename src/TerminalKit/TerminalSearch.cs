// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Text;
using System.Text.RegularExpressions;
using TerminalKit.Screen;

namespace TerminalKit;

/// <summary>
/// 终端文本搜索算法:遍历回滚与视口行,输出绝对行坐标的匹配 span。
/// 匹配按行进行(不跨行);输出行为 <see cref="TerminalHighlightKind.SearchMatch"/>。
/// </summary>
public static class TerminalSearch
{
    /// <summary>
    /// 在屏幕中查找全部匹配。
    /// </summary>
    /// <param name="screen">终端屏幕(调用方负责同步)。</param>
    /// <param name="query">搜索文本。</param>
    /// <param name="caseSensitive">是否区分大小写。</param>
    /// <param name="useRegex">是否按正则匹配。</param>
    /// <returns>绝对行坐标的匹配 span 列表。</returns>
    public static List<TerminalHighlightSpan> FindAll(
        TerminalScreen screen,
        string query,
        bool caseSensitive,
        bool useRegex)
    {
        var results = new List<TerminalHighlightSpan>();
        if (string.IsNullOrEmpty(query) || screen is null)
        {
            return results;
        }

        StringComparison comparison = caseSensitive
            ? StringComparison.Ordinal
            : StringComparison.OrdinalIgnoreCase;
        Regex? regex = useRegex ? CreateRegex(query, caseSensitive) : null;

        for (int row = 0; row < screen.TotalRows; row++)
        {
            string text = GetRowText(screen.GetRow(row));
            if (regex is not null)
            {
                foreach (Match match in regex.Matches(text))
                {
                    if (match.Length == 0)
                    {
                        continue;
                    }

                    results.Add(CreateSpan(row, match.Index, match.Index + match.Length - 1));
                }
            }
            else
            {
                int index = 0;
                while ((index = text.IndexOf(query, index, comparison)) >= 0)
                {
                    results.Add(CreateSpan(row, index, index + query.Length - 1));
                    index += Math.Max(1, query.Length);
                }
            }
        }

        return results;
    }

    /// <summary>
    /// 提取行文本(与屏幕快照相同的 cell → 文本语义)。
    /// </summary>
    /// <param name="row">行。</param>
    /// <returns>行文本。</returns>
    public static string GetRowText(TerminalRow row)
    {
        var builder = new StringBuilder();
        foreach (TerminalCell cell in row.ReadOnlyCells)
        {
            if (!cell.HasContent)
            {
                continue;
            }

            builder.Append(cell.Grapheme ?? char.ConvertFromUtf32(cell.Codepoint));
        }

        return builder.ToString();
    }

    private static TerminalHighlightSpan CreateSpan(int row, int startColumn, int endColumn)
    {
        return new TerminalHighlightSpan(
            row,
            Math.Max(0, startColumn),
            Math.Max(0, endColumn),
            TerminalHighlightKind.SearchMatch);
    }

    private static Regex? CreateRegex(string query, bool caseSensitive)
    {
        try
        {
            var options = RegexOptions.CultureInvariant;
            if (!caseSensitive)
            {
                options |= RegexOptions.IgnoreCase;
            }

            return new Regex(query, options, TimeSpan.FromMilliseconds(250));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
