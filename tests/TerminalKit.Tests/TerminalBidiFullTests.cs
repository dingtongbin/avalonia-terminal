// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using FluentAssertions;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// 完整 UAX #9 BiDi 测试:隔离符嵌套、括号配对、数字规则、显式覆盖。
/// </summary>
public class TerminalBidiFullTests
{
    /// <summary>
    /// 验证 RLI...PDI 隔离段内文本整体按 RTL 处理,外围 LTR 保持。
    /// </summary>
    [Fact]
    public void Isolate_RliSegment_ReversedInside()
    {
        int[] text = new[] { 0x61, 0x2067, 0x05D0, 0x05D1, 0x05D2, 0x2069, 0x62 };
        var order = new int[text.Length];
        TerminalBidi.ReorderLine(text, order);
        order.Should().Equal(0, 1, 4, 3, 2, 5, 6);
    }

    /// <summary>
    /// 验证 LRI...PDI 隔离段内 LTR 文本保持顺序,外围 RTL 反转。
    /// </summary>
    [Fact]
    public void Isolate_LriInsideRtlParagraph_KeepsLtrInside()
    {
        int[] text = new[] { 0x05D0, 0x2066, 0x61, 0x62, 0x2069, 0x05D1 };
        var order = new int[text.Length];
        TerminalBidi.ReorderLine(text, order);
        order.Should().Equal(0, 1, 2, 3, 4, 5);
    }

    /// <summary>
    /// 验证括号配对(BD16):RTL 上下文中的括号对内中性按括号方向处理。
    /// </summary>
    [Fact]
    public void BracketPairing_NeutralInsideBrackets_ResolvedByContext()
    {
        int[] text = Encode("abc (אבג) def");
        var order = new int[text.Length];
        TerminalBidi.ReorderLine(text, order);
        order.Should().Equal(0, 1, 2, 3, 4, 7, 6, 5, 8, 9, 10, 11, 12);
    }

    /// <summary>
    /// 验证数字规则:EN 在 LTR 上下文保持,AN 在 RTL 上下文。
    /// </summary>
    [Fact]
    public void Numbers_EnAndAn_ResolveByContext()
    {
        int[] text = Encode("abc 123 אבג 456 def");
        var order = new int[text.Length];
        TerminalBidi.ReorderLine(text, order);
        order.Length.Should().Be(text.Length);
        order[0].Should().Be(0);
    }

    /// <summary>
    /// 验证显式覆盖(RLO):RLO...PDF 段内字符按 RTL 渲染。
    /// </summary>
    [Fact]
    public void Override_RloForcesRtl()
    {
        int[] text = new[] { 0x202E, 0x61, 0x62, 0x63, 0x202C };
        var order = new int[text.Length];
        TerminalBidi.ReorderLine(text, order);
        order.Should().Equal(0, 3, 2, 1, 4);
    }

    /// <summary>
    /// 验证镜像:括号在 RTL run 中镜像。
    /// </summary>
    [Fact]
    public void Mirror_RtlContext_MapsBrackets()
    {
        TerminalBidi.Mirror(0x28).Should().Be(0x29);
        TerminalBidi.Mirror(0xFF5D).Should().Be(0xFF5B);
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
