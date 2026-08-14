// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using FluentAssertions;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// Terminal.Reset 行为测试:备用屏/模式/光标状态恢复。
/// </summary>
public class TerminalResetTests
{
    /// <summary>
    /// 验证进入备用屏后 Reset 退出备用屏并恢复主屏。
    /// </summary>
    [Fact]
    public void Reset_WhileInAlternateScreen_ReturnsToPrimary()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("[?1049h"); // 进入备用屏
        terminal.Write("alt content");
        terminal.Processor.AlternateScreen.Should().BeTrue();

        terminal.Reset();

        terminal.Processor.AlternateScreen.Should().BeFalse("Reset 应退出备用屏");
        terminal.GetScreenText().Should().NotContain("alt content", "备用屏内容应被清除");
    }

    /// <summary>
    /// 验证 Reset 恢复光标可见与基本模式。
    /// </summary>
    [Fact]
    public void Reset_RestoresCursorAndModes()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("[?25l"); // 隐藏光标
        terminal.Processor.CursorVisible.Should().BeFalse();

        terminal.Reset();

        terminal.Processor.CursorVisible.Should().BeTrue("Reset 应恢复光标可见");
    }
}
