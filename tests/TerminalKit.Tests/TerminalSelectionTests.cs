// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using FluentAssertions;
using TerminalKit.Avalonia;
using TerminalKit.Screen;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// 词边界与选择模式测试:双击选词/三击选行/Shift 扩展/自动滚动判定。
/// </summary>
public class TerminalSelectionTests
{
    /// <summary>
    /// 验证词边界:ASCII 词、下划线连字符、CJK、标点分隔。
    /// </summary>
    [Fact]
    public void WordBoundary_DetectsWordCharacters()
    {
        var row = new TerminalRow(40);
        string text = "hello_world-你好, test";
        for (int i = 0; i < text.Length; i++)
        {
            row[i] = new TerminalCell { Codepoint = text[i] };
        }

        TerminalWordSelection.IsWordCharacter(row, 0).Should().BeTrue();
        TerminalWordSelection.IsWordCharacter(row, 12).Should().BeTrue();
        TerminalWordSelection.IsWordCharacter(row, 14).Should().BeFalse();
        TerminalWordSelection.IsWordCharacter(row, 16).Should().BeTrue();

        (int start, int end) = TerminalWordSelection.ExpandWord(row, 10);
        start.Should().Be(0);
        end.Should().Be(14);
    }

    /// <summary>
    /// 验证 CJK 词边界。
    /// </summary>
    [Fact]
    public void WordBoundary_CjkWord()
    {
        var row = new TerminalRow(20);
        string text = "测试 终端模拟器";
        for (int i = 0; i < text.Length; i++)
        {
            row[i] = new TerminalCell { Codepoint = text[i] };
        }

        (int start, int end) = TerminalWordSelection.ExpandWord(row, 0);
        start.Should().Be(0);
        end.Should().Be(2);

        (int s2, int e2) = TerminalWordSelection.ExpandWord(row, 3);
        s2.Should().Be(3);
        e2.Should().Be(8);
    }

    /// <summary>
    /// 验证双击选词:点击词中间,选择范围覆盖整个词。
    /// </summary>
    [AvaloniaFact]
    public void DoubleClick_SelectsWholeWord()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("hello world");
        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        view.Focus();

        RaisePointerPress(view, new Point(9 * 10, 10), clickCount: 2);
        Dispatcher.UIThread.RunJobs();

        terminal.GetSelection().Should().Be("world");

        window.Close();
    }

    /// <summary>
    /// 验证三击选行:选择整行。
    /// </summary>
    [AvaloniaFact]
    public void TripleClick_SelectsWholeLine()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("first line");
        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        view.Focus();

        RaisePointerPress(view, new Point(30, 10), clickCount: 3);
        Dispatcher.UIThread.RunJobs();

        terminal.GetSelection().Should().Be("first line");

        window.Close();
    }

    /// <summary>
    /// 验证 Shift+点击扩展选择。
    /// </summary>
    [AvaloniaFact]
    public void ShiftClick_ExtendsSelection()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("abcdefghij");
        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        view.Focus();

        RaisePointerPress(view, new Point(2, 10), clickCount: 1);
        RaisePointerMove(view, new Point(5 * 10, 10));
        RaisePointerRelease(view, new Point(5 * 10, 10));
        Dispatcher.UIThread.RunJobs();
        terminal.GetSelection().Should().NotBeNull();

        RaisePointerPress(view, new Point(7 * 10, 10), clickCount: 1, withShift: true);
        RaisePointerRelease(view, new Point(7 * 10, 10), withShift: true);
        Dispatcher.UIThread.RunJobs();

        terminal.GetSelection().Should().Be("abcdefgh");

        window.Close();
    }

    /// <summary>
    /// 验证自动滚动方向判定:视口内 0、上方 -1、下方 +1。
    /// </summary>
    [Fact]
    public void AutoScrollDelta_ComputesDirection()
    {
        TerminalView.ComputeAutoScrollDelta(pointerY: 50, cellHeight: 20, viewportRows: 10).Should().Be(0);
        TerminalView.ComputeAutoScrollDelta(pointerY: -5, cellHeight: 20, viewportRows: 10).Should().Be(-1);
        TerminalView.ComputeAutoScrollDelta(pointerY: 200, cellHeight: 20, viewportRows: 10).Should().Be(1);
        TerminalView.ComputeAutoScrollDelta(pointerY: 199.9, cellHeight: 20, viewportRows: 10).Should().Be(0);
    }

    /// <summary>
    /// 验证拖出视口的选择仍保持有效(指针越界移动不破坏选择)。
    /// </summary>
    [AvaloniaFact]
    public void DragBeyondViewport_SelectionRemainsValid()
    {
        using var terminal = new Terminal(40, 10);
        var builder = new System.Text.StringBuilder();
        for (int i = 0; i < 25; i++)
        {
            builder.Append("line ").Append(i).Append("\r\n");
        }

        builder.Length -= 2;
        terminal.Write(builder.ToString());

        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        view.Focus();

        RaisePointerPress(view, new Point(10, 20), clickCount: 1);
        RaisePointerMove(view, new Point(10, 11 * 20));
        Dispatcher.UIThread.RunJobs();

        terminal.SelectionRange.Should().NotBeNull("越界移动后选择应保持");

        RaisePointerRelease(view, new Point(10, 11 * 20));
        window.Close();
    }

    private static void RaisePointerPress(TerminalView view, Point point, int clickCount, bool withShift = false)
    {
        var pressed = new PointerPressedEventArgs(
            view,
            CreatePointer(),
            view,
            point,
            0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonPressed),
            withShift ? KeyModifiers.Shift : KeyModifiers.None,
            clickCount);
        view.RaiseEvent(pressed);
    }

    private static void RaisePointerMove(TerminalView view, Point point)
    {
        var moved = new PointerEventArgs(
            InputElement.PointerMovedEvent,
            view,
            CreatePointer(),
            view,
            point,
            0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonPressed),
            KeyModifiers.None);
        view.RaiseEvent(moved);
    }

    private static void RaisePointerRelease(TerminalView view, Point point, bool withShift = false)
    {
        var released = new PointerReleasedEventArgs(
            view,
            CreatePointer(),
            view,
            point,
            0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased),
            withShift ? KeyModifiers.Shift : KeyModifiers.None,
            MouseButton.Left);
        view.RaiseEvent(released);
    }

    private static Pointer CreatePointer()
    {
        return new Pointer(1, PointerType.Mouse, true);
    }
}
