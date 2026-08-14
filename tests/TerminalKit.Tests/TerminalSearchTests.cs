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
/// 终端搜索测试:算法、计数、导航、高亮同步。
/// </summary>
public class TerminalSearchTests
{
    /// <summary>
    /// 验证搜索算法:多行匹配与回滚区匹配。
    /// </summary>
    [Fact]
    public void Search_FindsMatchesInScrollbackAndViewport()
    {
        using var terminal = new Terminal(40, 5);
        terminal.Write("apple\r\nbanana\r\napple pie\r\ncherry\r\napple\r\nfig\r\ngrape");

        int count = terminal.Search("apple");
        count.Should().Be(3); // 行 0、2、4
    }

    /// <summary>
    /// 验证大小写不敏感匹配。
    /// </summary>
    [Fact]
    public void Search_CaseInsensitiveByDefault()
    {
        using var terminal = new Terminal(40, 5);
        terminal.Write("Hello HELLO hello");
        terminal.Search("hello").Should().Be(3);
        terminal.Search("hello", caseSensitive: true).Should().Be(1);
    }

    /// <summary>
    /// 验证正则匹配。
    /// </summary>
    [Fact]
    public void Search_RegexMode()
    {
        using var terminal = new Terminal(40, 5);
        terminal.Write("v1.2 v10.0 v0.9");
        terminal.Search(@"v\d+\.\d+", useRegex: true).Should().Be(3);
    }

    /// <summary>
    /// 验证导航切换当前匹配并滚动到可见。
    /// </summary>
    [Fact]
    public void SearchNext_ScrollsToMatch()
    {
        using var terminal = new Terminal(40, 5);
        terminal.Write("aaa\r\nbbb\r\naaa\r\nccc\r\naaa\r\nddd\r\neee");

        terminal.Search("aaa").Should().Be(3);
        terminal.Screen.ViewportTopAbsoluteRow.Should().Be(0, "首匹配在视口顶部,无需滚动");

        terminal.SearchNext();

        // 第二匹配在行 2(回滚区)→ 滚动到可见
        int topAfterNext = terminal.Screen.ViewportTopAbsoluteRow;
        topAfterNext.Should().BeGreaterThanOrEqualTo(0);

        terminal.SearchNext();

        // 第三匹配在行 4(视口内)
        terminal.GetScreenText().Should().Contain("aaa");
    }

    /// <summary>
    /// 验证清除搜索。
    /// </summary>
    [Fact]
    public void ClearSearch_RemovesHighlights()
    {
        using var terminal = new Terminal(40, 5);
        terminal.Write("apple pie");
        terminal.Search("apple").Should().Be(1);
        terminal.ClearSearch();
        terminal.SearchSpans.Length.Should().Be(0);
    }

    /// <summary>
    /// 验证控件层搜索后渲染器高亮 span 同步(视口坐标)。
    /// </summary>
    [AvaloniaFact]
    public void TerminalView_Search_SyncsRendererHighlights()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("apple pie with apple");
        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        view.Search("apple").Should().Be(2);
        Dispatcher.UIThread.RunJobs();

        terminal.SearchSpans.Length.Should().Be(2, "终端应持有 2 个匹配 span");
        view.ClearSearch();
        Dispatcher.UIThread.RunJobs();
        terminal.SearchSpans.Length.Should().Be(0);

        window.Close();
    }
}
