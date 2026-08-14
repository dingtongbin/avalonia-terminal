// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using FluentAssertions;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// OSC 0/1/2 窗口标题测试。
/// </summary>
public class OscTitleTests
{
    /// <summary>
    /// 验证 OSC 2 设置窗口标题触发 TitleChanged 事件。
    /// </summary>
    [Fact]
    public void Osc2_SetsWindowTitle()
    {
        using var terminal = new Terminal(40, 10);
        string? title = null;
        terminal.TitleChanged += (_, e) => title = e.Title;

        terminal.Write("\u001b]2;hello\u001b\\");
        title.Should().Be("hello");
    }

    /// <summary>
    /// 验证 OSC 0(图标+标题)同样触发事件。
    /// </summary>
    [Fact]
    public void Osc0_SetsWindowTitle()
    {
        using var terminal = new Terminal(40, 10);
        string? title = null;
        terminal.TitleChanged += (_, e) => title = e.Title;

        terminal.Write("\u001b]0;vim — main.c\u001b\\");
        title.Should().Be("vim — main.c");
    }

    /// <summary>
    /// 验证 OSC 1(图标名)同样触发事件。
    /// </summary>
    [Fact]
    public void Osc1_SetsWindowTitle()
    {
        using var terminal = new Terminal(40, 10);
        string? title = null;
        terminal.TitleChanged += (_, e) => title = e.Title;

        terminal.Write("\u001b]1;icon-name\u001b\\");
        title.Should().Be("icon-name");
    }

    /// <summary>
    /// 验证空标题仍触发事件(清除标题)。
    /// </summary>
    [Fact]
    public void Osc2_EmptyTitle_TriggersEvent()
    {
        using var terminal = new Terminal(40, 10);
        string? title = null;
        terminal.TitleChanged += (_, e) => title = e.Title;

        terminal.Write("\u001b]2;\u001b\\");
        title.Should().Be(string.Empty);
    }

    /// <summary>
    /// 验证 BEL 终止的 OSC 序列同样生效。
    /// </summary>
    [Fact]
    public void Osc2_BelTerminated_Works()
    {
        using var terminal = new Terminal(40, 10);
        string? title = null;
        terminal.TitleChanged += (_, e) => title = e.Title;

        terminal.Write("\u001b]2;bel-title\u0007");
        title.Should().Be("bel-title");
    }
}
