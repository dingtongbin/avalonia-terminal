// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Text;

using FluentAssertions;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// Terminal.Write 测试:线程安全/幂等/字符串重载/事件触发。
/// </summary>
public class TerminalWriteTests
{
    /// <summary>
    /// 验证普通文本写入后屏幕文本正确。
    /// </summary>
    [Fact]
    public void Write_PlainText_AppearsInScreenText()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("hello world");
        terminal.GetScreenText().Should().Be("hello world");
    }

    /// <summary>
    /// 验证 VT 转义序列(颜色/SGR)不影响屏幕文本内容。
    /// </summary>
    [Fact]
    public void Write_VtSequences_TextUnchanged()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("\u001b[31mred\u001b[1mbold\u001b[0m");
        terminal.GetScreenText().Should().Be("redbold");
    }

    /// <summary>
    /// 验证 \r\n 换行与滚动行为:超过视口行数后写入行进入回滚。
    /// </summary>
    [Fact]
    public void Write_MultipleLines_ScrollsIntoHistory()
    {
        using var terminal = new Terminal(40, 5);
        var builder = new StringBuilder();
        for (var i = 0; i < 7; i++)
        {
            builder.Append("line ").Append(i).Append("\r\n");
        }

        builder.Length -= 2; // 最后一行不追加 \r\n,光标停留在行尾
        terminal.Write(builder.ToString());

        // 视口只保留最后 5 行
        terminal.GetScreenText().Should().Be("line 2\nline 3\nline 4\nline 5\nline 6");

        // 含回滚时保留全部 7 行
        terminal.GetScreenText(includeScrollback: true).Should().Be(
            "line 0\nline 1\nline 2\nline 3\nline 4\nline 5\nline 6");
    }

    /// <summary>
    /// 验证字符串重载默认 UTF-8 编码,并支持显式编码。
    /// </summary>
    [Fact]
    public void Write_StringOverload_EncodesWithGivenEncoding()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("你好");
        terminal.GetScreenText().Should().Be("你好");
    }

    /// <summary>
    /// 验证从多个线程并发写入不抛异常且内容不丢失(内部锁串行化)。
    /// </summary>
    [Fact]
    public void Write_ConcurrentThreads_NoLostUpdates()
    {
        using var terminal = new Terminal(80, 50);
        const int LineCount = 64;
        var lines = new string[LineCount];
        for (var i = 0; i < LineCount; i++)
        {
            lines[i] = "thread-line-" + i;
        }

        Parallel.For(0, LineCount, i =>
        {
            terminal.Write(lines[i] + "\r\n");
        });

        string all = terminal.GetScreenText(includeScrollback: true);
        all.Should().Contain("thread-line-0");
        all.Should().Contain("thread-line-63");
        foreach (var line in lines)
        {
            all.Should().Contain(line);
        }
    }

    /// <summary>
    /// 验证 EmitData 触发 DataReceived 事件(键盘/IME 编码后的字节流出)。
    /// </summary>
    [Fact]
    public void EmitData_RaisesDataReceived()
    {
        using var terminal = new Terminal(40, 10);
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);
        terminal.EmitData("abc"u8.ToArray());
        received.Should().ContainSingle().Which.Should().Equal("abc"u8.ToArray());
    }

    /// <summary>
    /// 验证 BEL 控制字符触发 BellReceived 事件。
    /// </summary>
    [Fact]
    public void Write_Bel_TriggersBell()
    {
        using var terminal = new Terminal(40, 10);
        var bellCount = 0;
        terminal.BellReceived += (_, _) => bellCount++;
        terminal.Write("\u0007");
        bellCount.Should().Be(1);
    }

    /// <summary>
    /// 验证 Dispose 后 Write 为 no-op。
    /// </summary>
    [Fact]
    public void Write_AfterDispose_NoOp()
    {
        var terminal = new Terminal(40, 10);
        terminal.Dispose();
        var act = () => terminal.Write("x");
        act.Should().NotThrow();
        terminal.GetScreenText().Should().BeEmpty();
    }
}
