// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using FluentAssertions;
using TerminalKit.Abstractions;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// Terminal.Resize 测试:尺寸更新/SizeChanged 事件/边界值。
/// </summary>
public class TerminalResizeTests
{
    /// <summary>
    /// 验证 Resize 立即更新 Columns 与 Rows。
    /// </summary>
    [Fact]
    public void Resize_UpdatesDimensions()
    {
        using var terminal = new Terminal(80, 24);
        terminal.Resize(100, 40);
        terminal.Columns.Should().Be(100);
        terminal.Rows.Should().Be(40);
    }

    /// <summary>
    /// 验证 Resize 触发 SizeChanged 事件且携带新尺寸。
    /// </summary>
    [Fact]
    public void Resize_RaisesSizeChanged()
    {
        using var terminal = new Terminal(80, 24);
        TerminalSize? changedSize = null;
        terminal.SizeChanged += (_, e) => changedSize = e.Size;
        terminal.Resize(120, 30);
        changedSize.Should().Be(new TerminalSize(120, 30));
    }

    /// <summary>
    /// 验证相同尺寸的 Resize 不触发事件。
    /// </summary>
    [Fact]
    public void Resize_SameSize_NoEvent()
    {
        using var terminal = new Terminal(80, 24);
        var eventCount = 0;
        terminal.SizeChanged += (_, _) => eventCount++;
        terminal.Resize(80, 24);
        eventCount.Should().Be(0);
    }

    /// <summary>
    /// 验证 Resize 收缩后重新放大时回滚内容保留(行重排)。
    /// </summary>
    [Fact]
    public void Resize_ShrinkThenGrow_PreservesContent()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("alpha\nbeta\ngamma");
        terminal.Resize(20, 5);
        terminal.GetScreenText(includeScrollback: true).Should().Be("alpha\nbeta\ngamma");
        terminal.Resize(40, 10);
        terminal.GetScreenText(includeScrollback: true).Should().Be("alpha\nbeta\ngamma");
    }

    /// <summary>
    /// 验证 Resize 不小于 1×1 的边界钳制。
    /// </summary>
    [Fact]
    public void Resize_ZeroOrNegative_ClampedToOne()
    {
        using var terminal = new Terminal(80, 24);
        terminal.Resize(0, 0);
        terminal.Columns.Should().Be(1);
        terminal.Rows.Should().Be(1);
    }

    /// <summary>
    /// 验证构造参数为 0 时同样钳制到 1×1。
    /// </summary>
    [Fact]
    public void Constructor_ZeroSize_ClampedToOne()
    {
        using var terminal = new Terminal(0, 0);
        terminal.Columns.Should().Be(1);
        terminal.Rows.Should().Be(1);
    }
}
