// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using FluentAssertions;
using TerminalKit.Avalonia;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// TerminalView 控件 headless 测试:绑定/渲染宿主/输入链路/尺寸自适应。
/// </summary>
public class TerminalViewHeadlessTests
{
    /// <summary>
    /// 验证设置 Terminal 后渲染宿主就绪,写入内容可读回。
    /// </summary>
    [AvaloniaFact]
    public void TerminalView_BindTerminal_RendersHeadless()
    {
        using var terminal = new Terminal(40, 10);
        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        terminal.Write("\u001b[31mhello\u001b[0m");
        Dispatcher.UIThread.RunJobs();

        view.Renderer.Should().NotBeNull();
        terminal.GetScreenText().Should().Be("hello");

        window.Close();
    }

    /// <summary>
    /// 验证控件布局后按 cell 尺寸自适应调用 Terminal.Resize(完整尺寸链路)。
    /// </summary>
    [AvaloniaFact]
    public void TerminalView_LayoutResize_UpdatesTerminalSize()
    {
        using var terminal = new Terminal(80, 24);
        var view = new TerminalView { Terminal = terminal, FontSize = 12 };
        var window = new Window { Content = view, Width = 800, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // 800x600 布局下,16px 字形 → 约 50 列 × 37 行(按渲染器度量取整)
        terminal.Columns.Should().BeGreaterThan(40);
        terminal.Rows.Should().BeGreaterThan(20);

        window.Close();
    }

    /// <summary>
    /// 验证控件内回车键沿 键盘→VT 编码→DataReceived 完整链路输出 CR。
    /// </summary>
    [AvaloniaFact]
    public void TerminalView_KeyDownEnter_EmitsData()
    {
        using var terminal = new Terminal(40, 10);
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);

        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var keyDown = new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Return,
            KeyModifiers = KeyModifiers.None,
        };
        view.RaiseEvent(keyDown);

        received.Should().ContainSingle().Which.Should().Equal("\r"u8.ToArray());

        window.Close();
    }

    /// <summary>
    /// 验证 Paste 在 bracketed paste 模式下输出包装序列。
    /// </summary>
    [AvaloniaFact]
    public void TerminalView_Paste_BracketedPasteWrapping()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("\u001b[?2004h"); // 启用 bracketed paste
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);

        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        view.Paste("text");

        received.Should().ContainSingle().Which.Should().Equal(
            "\u001b[200~text\u001b[201~"u8.ToArray());

        window.Close();
    }

    /// <summary>
    /// 验证宿主把视图自身剪贴板方法注入 Terminal 的标准接线(如 Sample.Avalonia)
    /// 不会产生自身调自身的无限递归。
    /// 回归:CopySelection → WriteClipboardAsync → Terminal.ClipboardWrite(自身) → 栈溢出。
    /// </summary>
    [AvaloniaFact]
    public void TerminalView_ClipboardSelfInjection_DoesNotRecurse()
    {
        using var terminal = new Terminal(40, 10);
        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // 与 Sample.Avalonia MainWindow 完全相同的接线
        terminal.ClipboardRead = view.ReadClipboardAsync;
        terminal.ClipboardWrite = view.WriteClipboardAsync;

        bool writeCompleted = view.WriteClipboardAsync("hello")
            .Wait(TimeSpan.FromSeconds(5));
        writeCompleted.Should().BeTrue("自注入写剪贴板不得无限递归");

        Task<string?> readTask = view.ReadClipboardAsync();
        bool readCompleted = readTask.Wait(TimeSpan.FromSeconds(5));
        readCompleted.Should().BeTrue("自注入读剪贴板不得无限递归");

        window.Close();
    }
}
