// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Threading;
using FluentAssertions;
using TerminalKit.Avalonia;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// IME 内联预编辑测试:组合文本转发到渲染器。
/// </summary>
public class ImePreeditTests
{
    /// <summary>
    /// 验证预编辑文本设置后渲染器持有并刷新。
    /// </summary>
    [AvaloniaFact]
    public void SetPreeditText_UpdatesRenderer()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("abc");
        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        view.Focus();
        Dispatcher.UIThread.RunJobs();

        var client = new TerminalImeClient(view, () => view.Renderer);
        client.SetPreeditText("nihao", cursorStart: 3);
        Dispatcher.UIThread.RunJobs();

        view.Renderer!.PreeditText.Should().Be("nihao");

        client.SetPreeditText(string.Empty);
        Dispatcher.UIThread.RunJobs();
        view.Renderer.PreeditText.Should().BeEmpty();

        window.Close();
    }

    /// <summary>
    /// 验证 IME 客户端请求事件在聚焦时提供客户端。
    /// </summary>
    [AvaloniaFact]
    public void ClientRequested_WhenFocused_ProvidesClient()
    {
        using var terminal = new Terminal(40, 10);
        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        view.Focus();
        Dispatcher.UIThread.RunJobs();

        TextInputMethodClientRequestedEventArgs? args = null;
        view.AddHandler(
            InputElement.TextInputMethodClientRequestedEvent,
            (_, e) => args = e);
        view.RaiseEvent(new TextInputMethodClientRequestedEventArgs
        {
            RoutedEvent = InputElement.TextInputMethodClientRequestedEvent,
        });

        args.Should().NotBeNull();
        args!.Client.Should().NotBeNull("聚焦时平台应获得 IME 客户端");

        window.Close();
    }
}
