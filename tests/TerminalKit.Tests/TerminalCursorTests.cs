// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using FluentAssertions;
using TerminalKit.Avalonia;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// 光标系统测试:DECSCUSR 解析、闪烁节奏跟随、失焦隐藏、应用/用户样式优先级。
/// </summary>
public class TerminalCursorTests
{
    /// <summary>
    /// 验证 DECSCUSR 各参数的光标样式与闪烁状态映射。
    /// </summary>
    /// <param name="parameter">DECSCUSR 参数。</param>
    /// <param name="expectedStyle">期望的光标样式。</param>
    /// <param name="expectedBlink">期望的闪烁状态。</param>
    [Theory]
    [InlineData(0, TerminalCursorStyle.Block, true)]
    [InlineData(1, TerminalCursorStyle.Block, true)]
    [InlineData(2, TerminalCursorStyle.Block, false)]
    [InlineData(3, TerminalCursorStyle.Underline, true)]
    [InlineData(4, TerminalCursorStyle.Underline, false)]
    [InlineData(5, TerminalCursorStyle.Bar, true)]
    [InlineData(6, TerminalCursorStyle.Bar, false)]
    public void Decscusr_MapsStyleAndBlink(int parameter, TerminalCursorStyle expectedStyle, bool expectedBlink)
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write($"\u001b[{parameter} q");

        terminal.CursorStyle.Should().Be(expectedStyle);
        terminal.CursorBlinking.Should().Be(expectedBlink);
    }

    /// <summary>
    /// 验证 DEC 25 隐藏光标后 CursorVisible 为 false。
    /// </summary>
    [Fact]
    public void Dec25_HidesCursor()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("\u001b[?25l");
        terminal.Processor.CursorVisible.Should().BeFalse();

        terminal.Write("\u001b[?25h");
        terminal.Processor.CursorVisible.Should().BeTrue();
    }

    /// <summary>
    /// 验证 DECSCUSR 不闪烁(2/4/6)时光标恒定可见(不依赖闪烁相位)。
    /// </summary>
    [AvaloniaFact]
    public void TerminalView_NoBlinkCursor_AlwaysVisible()
    {
        using var terminal = new Terminal(40, 10);
        var view = new TerminalView { Terminal = terminal, CursorBlink = true };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        view.Focus();
        Dispatcher.UIThread.RunJobs();

        terminal.Write("\u001b[2 q"); // Block, 不闪烁
        Dispatcher.UIThread.RunJobs();

        view.Renderer.Should().NotBeNull();
        view.Renderer!.CursorVisible.Should().BeTrue("不闪烁光标应恒定可见");
        view.Renderer.CursorStyle.Should().Be(TerminalKit.Rendering.CursorStyle.Block);

        window.Close();
    }

    /// <summary>
    /// 验证 DECSCUSR 闪烁(1/3/5)时光标样式正确映射到渲染器。
    /// </summary>
    [AvaloniaFact]
    public void TerminalView_BlinkCursor_MapsStyle()
    {
        using var terminal = new Terminal(40, 10);
        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        view.Focus();
        Dispatcher.UIThread.RunJobs();

        terminal.Write("\u001b[5 q"); // Bar, 闪烁
        Dispatcher.UIThread.RunJobs();

        view.Renderer!.CursorStyle.Should().Be(TerminalKit.Rendering.CursorStyle.Bar);

        window.Close();
    }

    /// <summary>
    /// 验证失焦后光标隐藏,重新聚焦恢复。
    /// </summary>
    [AvaloniaFact]
    public void TerminalView_LostFocus_HidesCursor()
    {
        using var terminal = new Terminal(40, 10);
        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        view.Focus();
        Dispatcher.UIThread.RunJobs();

        view.Renderer!.CursorVisible.Should().BeTrue();

        view.BlurTerminal();
        Dispatcher.UIThread.RunJobs();
        view.Renderer.CursorVisible.Should().BeFalse("失焦后光标应隐藏");

        window.Close();
    }

    /// <summary>
    /// 验证 AllowApplicationCursorStyle=false 时用户配置优先。
    /// </summary>
    [AvaloniaFact]
    public void TerminalView_DisallowAppCursorStyle_UserStyleWins()
    {
        using var terminal = new Terminal(40, 10);
        var view = new TerminalView
        {
            Terminal = terminal,
            AllowApplicationCursorStyle = false,
            CursorStyle = TerminalCursorStyle.Underline,
        };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        terminal.Write("\u001b[5 q"); // 应用请求 Bar
        Dispatcher.UIThread.RunJobs();

        view.Renderer!.CursorStyle.Should().Be(
            TerminalKit.Rendering.CursorStyle.Underline, "禁止应用覆盖时用户样式优先");

        window.Close();
    }
}
