// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using FluentAssertions;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// Terminal.GetScreenText 测试:视口/回滚/宽字符/选择。
/// </summary>
public class TerminalScreenTextTests
{
    /// <summary>
    /// 验证宽字符(CJK)在屏幕文本中正确拼接。
    /// </summary>
    [Fact]
    public void GetScreenText_WideCharacters_TextCorrect()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("你好,世界");
        terminal.GetScreenText().Should().Be("你好,世界");
    }

    /// <summary>
    /// 验证组合字符(emoji 序列)在屏幕文本中完整保留。
    /// </summary>
    [Fact]
    public void GetScreenText_GraphemeSequence_TextCorrect()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("a\u0301\u20e3"); // á + 组合重音 + 组合键帽
        terminal.GetScreenText().Should().Be("a\u0301\u20e3");
    }

    /// <summary>
    /// 验证自动换行(wrap)的连续行在文本中不插入换行符。
    /// </summary>
    [Fact]
    public void GetScreenText_WrappedLines_NoNewlineBetween()
    {
        using var terminal = new Terminal(10, 5);
        terminal.Write("abcdefghijklmnopqrst");
        terminal.GetScreenText().Should().Be("abcdefghijklmnopqrst");
    }

    /// <summary>
    /// 验证 Clear 清空视口但保留回滚。
    /// </summary>
    [Fact]
    public void Clear_ClearsViewport_KeepsScrollback()
    {
        using var terminal = new Terminal(40, 5);
        terminal.Write("one\r\ntwo\r\nthree\r\nfour\r\nfive\r\nsix\r\nseven");
        terminal.GetScreenText(includeScrollback: true).Should().Contain("one");
        terminal.Clear();
        terminal.GetScreenText().Should().BeEmpty();
        terminal.GetScreenText(includeScrollback: true).Should().Contain("one");
    }

    /// <summary>
    /// 验证 GetSelection 在无选择时返回 null,设置选择后返回选中文本。
    /// </summary>
    [Fact]
    public void GetSelection_WithSelectionRange_ReturnsText()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("select me");
        terminal.SelectionRange = new TerminalSelectionRange(0, 0, 5, 0);
        terminal.GetSelection().Should().Be("select");
        terminal.ClearSelection();
        terminal.GetSelection().Should().BeNull();
    }
}
