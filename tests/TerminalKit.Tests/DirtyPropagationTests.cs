// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Reflection;

using FluentAssertions;
using TerminalKit.Avalonia.Rendering;
using TerminalKit.Screen;

using Xunit;

// 迁移自 AceShell 测试(Apache-2.0, Copyright (c) AceShell Contributors),见 NOTICE
namespace TerminalKit.Tests;

/// <summary>
/// 脏行传播测试:清行扩展带(±overflow)会级联覆盖更外一行的边缘带,
/// 任何有限标脏范围都会留下被清不重绘的行——与 VTE 0.78 一致(GTK4 下
/// invalidate_rows 即 invalidate_all),内容变化时对整个视口失效重绘,
/// 消除"输入/光标闪烁时文字底部被背景遮挡"的级联边界问题。
/// </summary>
public class DirtyPropagationTests
{
    /// <summary>
    /// 验证单行标脏传播为整个视口标脏(级联覆盖无遗漏)。
    /// </summary>
    [Fact]
    public void PropagateDirty_SingleRow_InvalidatesWholeViewport()
    {
        var screen = new TerminalScreen(40, 10, 0);
        ClearDirtyFlags(screen);
        screen.GetViewportRow(5).IsDirty = true; // 模拟光标行标脏

        InvokePropagate(screen);

        // 整个视口全部标脏(清行扩展带的级联影响范围,无边界遗漏)
        for (var row = 0; row < screen.ViewportRows; row++)
        {
            screen.GetViewportRow(row).IsDirty.Should().BeTrue($"视口行 {row} 应标脏(级联覆盖)");
        }
    }

    /// <summary>
    /// 验证多行标脏同样覆盖整个视口。
    /// </summary>
    [Fact]
    public void PropagateDirty_MultipleRows_InvalidatesWholeViewport()
    {
        var screen = new TerminalScreen(40, 6, 0);
        ClearDirtyFlags(screen);
        screen.GetViewportRow(1).IsDirty = true;
        screen.GetViewportRow(4).IsDirty = true;

        InvokePropagate(screen);

        for (var row = 0; row < screen.ViewportRows; row++)
        {
            screen.GetViewportRow(row).IsDirty.Should().BeTrue($"视口行 {row} 应标脏");
        }
    }

    /// <summary>
    /// 反射调用 TerminalDrawHandler.PropagateDirtyToAdjacentRows(私有静态)。
    /// </summary>
    /// <param name="screen">终端屏幕。</param>
    private static void InvokePropagate(TerminalScreen screen)
    {
        var method = typeof(TerminalDrawHandler).GetMethod(
            "PropagateDirtyToAdjacentRows",
            BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("找不到 PropagateDirtyToAdjacentRows");
        method.Invoke(null, new object[] { screen });
    }

    /// <summary>
    /// 清除全部行的脏标记(新屏幕行默认脏)。
    /// </summary>
    /// <param name="screen">终端屏幕。</param>
    private static void ClearDirtyFlags(TerminalScreen screen)
    {
        for (var row = 0; row < screen.ViewportRows; row++)
        {
            screen.GetViewportRow(row).IsDirty = false;
        }
    }
}
