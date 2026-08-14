// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using TerminalKit.Screen;

namespace TerminalKit;

/// <summary>
/// 终端选择词边界工具(双击选词语义)。
/// 词字符:字母、数字、下划线、连字符、CJK 与全角符号;其余(空格/标点/控制)为分隔符。
/// </summary>
public static class TerminalWordSelection
{
    /// <summary>
    /// 判断指定视口行的列是否为词字符。
    /// </summary>
    /// <param name="row">视口行。</param>
    /// <param name="column">列(0 基)。</param>
    /// <returns>是否为词字符。</returns>
    public static bool IsWordCharacter(TerminalRow row, int column)
    {
        if ((uint)column >= (uint)row.Columns)
        {
            return false;
        }

        TerminalCell cell = row.ReadOnlyCells[column];
        if (!cell.HasContent)
        {
            return false;
        }

        int codepoint = cell.Grapheme is not null && cell.Grapheme.Length > 0
            ? char.ConvertToUtf32(cell.Grapheme, 0)
            : cell.Codepoint;
        return IsWordCodepoint(codepoint);
    }

    /// <summary>
    /// 查找从指定列向左的词起点(含当前位置;当前位置为分隔符时返回自身)。
    /// </summary>
    /// <param name="row">视口行。</param>
    /// <param name="column">起始列(0 基)。</param>
    /// <returns>词起点列。</returns>
    public static int FindWordStart(TerminalRow row, int column)
    {
        int start = Math.Clamp(column, 0, Math.Max(0, row.Columns - 1));
        while (start > 0 && IsWordCharacter(row, start - 1))
        {
            start--;
        }

        return start;
    }

    /// <summary>
    /// 查找从指定列向右的词终点(不含;当前位置为分隔符时返回自身)。
    /// </summary>
    /// <param name="row">视口行。</param>
    /// <param name="column">起始列(0 基)。</param>
    /// <returns>词终点列(不含,即最后一个词字符列 + 1)。</returns>
    public static int FindWordEnd(TerminalRow row, int column)
    {
        int end = Math.Clamp(column, 0, Math.Max(0, row.Columns));
        while (end < row.Columns && IsWordCharacter(row, end))
        {
            end++;
        }

        return end;
    }

    /// <summary>
    /// 展开为完整词选择范围(含词边界)。
    /// </summary>
    /// <param name="row">视口行。</param>
    /// <param name="column">点击列(0 基)。</param>
    /// <returns>词选择 [start, end)(end 不含)。</returns>
    public static (int Start, int End) ExpandWord(TerminalRow row, int column)
    {
        int start = FindWordStart(row, column);
        int end = FindWordEnd(row, column);
        if (end <= start)
        {
            end = Math.Min(row.Columns, start + 1);
        }

        return (start, end);
    }

    private static bool IsWordCodepoint(int codepoint)
    {
        if (codepoint <= 0)
        {
            return false;
        }

        // ASCII 字母数字与常用词内符号
        if ((codepoint >= '0' && codepoint <= '9') ||
            (codepoint >= 'A' && codepoint <= 'Z') ||
            (codepoint >= 'a' && codepoint <= 'z') ||
            codepoint == '_' ||
            codepoint == '-' ||
            codepoint == '.')
        {
            return true;
        }

        // CJK 统一表意文字/扩展、假名、谚文
        if ((codepoint >= 0x3400 && codepoint <= 0x4DBF) ||
            (codepoint >= 0x4E00 && codepoint <= 0x9FFF) ||
            (codepoint >= 0xF900 && codepoint <= 0xFAFF) ||
            (codepoint >= 0x3040 && codepoint <= 0x30FF) ||
            (codepoint >= 0xAC00 && codepoint <= 0xD7AF))
        {
            return true;
        }

        // 其他语言的字母类字符(拉丁扩展、希腊、西里尔等)
        return char.IsLetter((char)codepoint);
    }
}
