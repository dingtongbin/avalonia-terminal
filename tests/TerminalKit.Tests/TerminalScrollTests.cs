// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Text;
using FluentAssertions;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// 终端视口滚动测试:回滚内容/滚动偏移/GetScreenText 一致性。
/// </summary>
public class TerminalScrollTests
{
    /// <summary>
    /// 验证多行输出进入回滚后 MaxScrollOffset 正确。
    /// </summary>
    [Fact]
    public void Scroll_OutputOverflow_ProducesScrollback()
    {
        using var terminal = new Terminal(40, 10);
        WriteLines(terminal, 25);
        terminal.Screen.MaxScrollOffset.Should().BeGreaterThan(0);
        terminal.Screen.ScrollOffset.Should().Be(0);
    }

    /// <summary>
    /// 验证滚动后 GetScreenText 显示对应历史行。
    /// </summary>
    [Fact]
    public void Scroll_SetOffset_ScreenTextShowsHistory()
    {
        using var terminal = new Terminal(40, 10);
        WriteLines(terminal, 25); // 行 0..24,视口显示 15..24

        lock (terminal.Screen.SyncRoot)
        {
            terminal.Screen.ScrollOffset = 3;
        }

        // 向上滚 3 行 → 视口显示 12..21
        terminal.GetScreenText().Should().Contain("line 12");
        terminal.GetScreenText().Should().Contain("line 21");
        terminal.GetScreenText().Should().NotContain("line 24");
    }

    /// <summary>
    /// 验证滚动偏移被钳制在有效范围。
    /// </summary>
    [Fact]
    public void Scroll_ClampsToValidRange()
    {
        using var terminal = new Terminal(40, 10);
        WriteLines(terminal, 25);
        int max = terminal.Screen.MaxScrollOffset;

        lock (terminal.Screen.SyncRoot)
        {
            terminal.Screen.ScrollOffset = max + 100;
            terminal.Screen.ScrollOffset.Should().Be(max);

            terminal.Screen.ScrollOffset = -100;
            terminal.Screen.ScrollOffset.Should().Be(0);
        }
    }

    /// <summary>
    /// 验证滚动查看历史时写入:先回到底部再写入(避免光标 absolute 漂移写入错位)。
    /// </summary>
    [Fact]
    public void Scroll_NewOutput_ReturnsToBottom()
    {
        using var terminal = new Terminal(40, 10);
        WriteLines(terminal, 25);

        lock (terminal.Screen.SyncRoot)
        {
            terminal.Screen.ScrollOffset = 5;
        }

        terminal.Write("new line\r\n");

        terminal.Screen.ScrollOffset.Should().Be(0, "滚动查看时写入应回到底部");
        terminal.GetScreenText().Should().Contain("new line");
    }

    private static void WriteLines(Terminal terminal, int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append("line ").Append(i).Append("\r\n");
        }

        builder.Length -= 2;
        terminal.Write(builder.ToString());
    }
}
