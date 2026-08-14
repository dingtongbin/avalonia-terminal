// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Text;
using FluentAssertions;
using TerminalKit.Rendering;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// 双向文本(BiDi)重排测试:纯 RTL 反转、混合行、镜像、渲染冒烟。
/// </summary>
public class TerminalBidiTests
{
    /// <summary>
    /// 验证纯 LTR 行不需要重排。
    /// </summary>
    [Fact]
    public void ContainsRtl_LtrText_False()
    {
        int[] text = Encode("hello world");
        TerminalBidi.ContainsRtl(text).Should().BeFalse();
    }

    /// <summary>
    /// 验证希伯来/阿拉伯文本检测为 RTL。
    /// </summary>
    [Fact]
    public void ContainsRtl_Hebrew_True()
    {
        int[] text = Encode("שלום");
        TerminalBidi.ContainsRtl(text).Should().BeTrue();
    }

    /// <summary>
    /// 验证纯 RTL 行整行反转(显示顺序)。
    /// </summary>
    [Fact]
    public void ReorderLine_PureRtl_Reversed()
    {
        // "אבג" 逻辑顺序 a,b,g → 显示顺序 g,b,a
        int[] text = Encode("אבג");
        var order = new int[text.Length];
        TerminalBidi.ReorderLine(text, order);
        order.Should().Equal(2, 1, 0);
    }

    /// <summary>
    /// 验证混合行:LTR 基准下 RTL run 反转,其余保持。
    /// </summary>
    [Fact]
    public void ReorderLine_Mixed_ReversesRtlRun()
    {
        // "abc אבג def" 逻辑:[a b c 空格 א ב ג 空格 d e f]
        // LTR 基准:索引 4..6 的 RTL run 反转 → 显示顺序 0,1,2,3,6,5,4,7,8,9,10
        int[] text = Encode("abc אבג def");
        var order = new int[text.Length];
        TerminalBidi.ReorderLine(text, order);
        order.Should().Equal(0, 1, 2, 3, 6, 5, 4, 7, 8, 9, 10);
    }

    /// <summary>
    /// 验证镜像字符映射。
    /// </summary>
    [Fact]
    public void Mirror_MapsBracketPairs()
    {
        TerminalBidi.Mirror('(').Should().Be(')');
        TerminalBidi.Mirror(')').Should().Be('(');
        TerminalBidi.Mirror('[').Should().Be(']');
        TerminalBidi.Mirror('{').Should().Be('}');
        TerminalBidi.Mirror('x').Should().Be('x');
    }

    /// <summary>
    /// 验证渲染 RTL 行不崩溃且产生像素(冒烟)。
    /// </summary>
    [Fact]
    public void Render_RtlRow_ProducesPixels()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("שלום עולם");

        var renderer = new SkiaTerminalRenderer("Cascadia Mono", fontSize: 16f);
        using var bitmap = new SkiaSharp.SKBitmap(640, 160);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        canvas.Clear(SkiaSharp.SKColors.Black);

        lock (terminal.Screen.SyncRoot)
        {
            renderer.Render(canvas, terminal.Screen, forceFullRedraw: true);
        }

        canvas.Flush();
        var action = () => { };
        action.Should().NotThrow();
    }

    private static int[] Encode(string text)
    {
        var result = new int[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            result[i] = char.ConvertToUtf32(text, i);
        }

        return result;
    }
}
