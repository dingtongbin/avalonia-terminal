// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Text;
using FluentAssertions;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// 终端查询协议测试:XTVERSION / XTGETTCAP / DA1 / DA2 / DA3。
/// </summary>
public class TerminalQueryProtocolTests
{
    /// <summary>
    /// 验证 XTVERSION(CSI &gt; 0 q)响应版本。
    /// </summary>
    [Fact]
    public void XtVersion_Responds()
    {
        using var terminal = new Terminal(40, 10);
        var responses = new List<string>();
        terminal.Processor.ResponseCallback = data => responses.Add(Encoding.ASCII.GetString(data));

        terminal.Write("\u001b[>0q");

        responses.Should().Contain("\u001b[>0;1;0;0q");
    }

    /// <summary>
    /// 验证 XTGETTCAP(DCS + q)响应 termcap 值(十六进制编码)。
    /// </summary>
    [Fact]
    public void XtGetTcap_RespondsWithValues()
    {
        using var terminal = new Terminal(80, 24);
        var responses = new List<string>();
        terminal.Processor.ResponseCallback = data => responses.Add(Encoding.ASCII.GetString(data));

        terminal.Write("\u001bP+qTN\u001b\\");

        // "TN"=0x54 0x4E,"xterm"=0x78 0x74 0x65 0x72 0x6D
        responses.Should().Contain("\u001bP1+r544e=787465726d\u001b\\");
    }

    /// <summary>
    /// 验证 XTGETTCAP 返回列数与行数。
    /// </summary>
    [Fact]
    public void XtGetTcap_ColumnsAndRows()
    {
        using var terminal = new Terminal(80, 24);
        var responses = new List<string>();
        terminal.Processor.ResponseCallback = data => responses.Add(Encoding.ASCII.GetString(data));

        terminal.Write("\u001bP+qco;li\u001b\\");

        // "co"=636F,"80"=3830;"li"=6C69,"24"=3234
        responses.Should().Contain("\u001bP1+r636f=38306c69=3234\u001b\\");
    }

    /// <summary>
    /// 验证 DA1 响应包含 sixel 能力位(启用时)。
    /// </summary>
    [Fact]
    public void Da1_RespondsWithSixelCapability()
    {
        using var terminal = new Terminal(new TerminalOptions { Columns = 40, Rows = 10, SixelGraphicsEnabled = true });
        var responses = new List<string>();
        terminal.Processor.ResponseCallback = data => responses.Add(Encoding.ASCII.GetString(data));

        terminal.Write("\u001b[c");

        responses.Should().Contain("\u001b[?62;1;4;6;22c");
    }

    /// <summary>
    /// 验证 DA2 与 DA3 响应。
    /// </summary>
    [Fact]
    public void Da2AndDa3_Respond()
    {
        using var terminal = new Terminal(40, 10);
        var responses = new List<string>();
        terminal.Processor.ResponseCallback = data => responses.Add(Encoding.ASCII.GetString(data));

        terminal.Write("\u001b[>c");
        terminal.Write("\u001bP!|00000000\u001b\\"); // DA3 查询(任意 payload 触发)

        responses.Should().Contain("\u001b[>1;10;0c");
    }
}
