// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Text;
using FluentAssertions;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// 滚动条数据 API 测试:ScrollOffset 双向、MaxScrollOffset、事件。
/// </summary>
public class TerminalScrollApiTests
{
    /// <summary>
    /// 验证输出溢出后 MaxScrollOffset 反映回滚行数。
    /// </summary>
    [Fact]
    public void MaxScrollOffset_ReflectsScrollback()
    {
        using var terminal = new Terminal(40, 10);
        WriteLines(terminal, 15);
        terminal.MaxScrollOffset.Should().Be(5);
    }

    /// <summary>
    /// 验证 ScrollOffset 设置后读取一致,且被钳制。
    /// </summary>
    [Fact]
    public void ScrollOffset_SetsAndClamps()
    {
        using var terminal = new Terminal(40, 10);
        WriteLines(terminal, 15);

        terminal.ScrollOffset = 3;
        terminal.ScrollOffset.Should().Be(3);

        terminal.ScrollOffset = 999;
        terminal.ScrollOffset.Should().Be(5);

        terminal.ScrollOffset = -5;
        terminal.ScrollOffset.Should().Be(0);
    }

    /// <summary>
    /// 验证滚动触发 ScreenChanged(渲染宿主刷新)。
    /// </summary>
    [Fact]
    public void ScrollOffset_RaisesScreenChanged()
    {
        using var terminal = new Terminal(40, 10);
        WriteLines(terminal, 15);
        var changedCount = 0;
        terminal.ScreenChanged += (_, _) => changedCount++;

        terminal.ScrollOffset = 2;
        changedCount.Should().Be(1);

        terminal.ScrollOffset = 2; // 相同值不触发
        changedCount.Should().Be(1);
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
