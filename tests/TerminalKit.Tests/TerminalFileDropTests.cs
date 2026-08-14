// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using FluentAssertions;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// 拖放文件路径转义测试。
/// </summary>
public class TerminalFileDropTests
{
    /// <summary>
    /// 验证无特殊字符路径原样输出。
    /// </summary>
    [Fact]
    public void EscapePath_PlainPath_Unchanged()
    {
        TerminalFileDrop.EscapePath(@"C:\Users\test\file.txt").Should().Be(@"C:\Users\test\file.txt");
    }

    /// <summary>
    /// 验证含空格路径加引号。
    /// </summary>
    [Fact]
    public void EscapePath_SpacePath_Quoted()
    {
        TerminalFileDrop.EscapePath(@"C:\my folder\file.txt").Should().Be(@"""C:\my folder\file.txt""");
    }

    /// <summary>
    /// 验证含引号路径被转义。
    /// </summary>
    [Fact]
    public void EscapePath_QuotePath_Escaped()
    {
        TerminalFileDrop.EscapePath(@"C:\a""b\c").Should().Be(@"""C:\a\""b\c""");
    }

    /// <summary>
    /// 验证多文件以空格分隔。
    /// </summary>
    [Fact]
    public void BuildDropText_MultiplePaths_SpaceSeparated()
    {
        string text = TerminalFileDrop.BuildDropText(
            [@"C:\a.txt", @"C:\my dir\b.txt"]);
        text.Should().Be(@"C:\a.txt ""C:\my dir\b.txt""");
    }

    /// <summary>
    /// 验证空列表返回空字符串。
    /// </summary>
    [Fact]
    public void BuildDropText_Empty_ReturnsEmpty()
    {
        TerminalFileDrop.BuildDropText([]).Should().BeEmpty();
    }
}
