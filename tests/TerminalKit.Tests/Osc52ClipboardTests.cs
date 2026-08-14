// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Text;
using FluentAssertions;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// OSC 52 剪贴板协议测试:写入/清空/查询响应/注入桥接。
/// </summary>
public class Osc52ClipboardTests
{
    /// <summary>
    /// 验证 OSC 52 写入(base64)触发剪贴板写回调。
    /// </summary>
    [Fact]
    public void Write_Base64Payload_InvokesClipboardWrite()
    {
        using var terminal = new Terminal(40, 10);
        string? written = null;
        terminal.ClipboardWrite = text =>
        {
            written = text;
            return Task.CompletedTask;
        };

        terminal.Write("\u001b]52;c;dGVzdA==\u001b\\"); // "test"

        written.Should().Be("test");
    }

    /// <summary>
    /// 验证 OSC 52 中文内容(base64 UTF-8)写入。
    /// </summary>
    [Fact]
    public void Write_Utf8Payload_DecodesCorrectly()
    {
        using var terminal = new Terminal(40, 10);
        string? written = null;
        terminal.ClipboardWrite = text =>
        {
            written = text;
            return Task.CompletedTask;
        };

        terminal.Write("\u001b]52;c;5L2g5aW9\u001b\\"); // "你好"
        written.Should().Be("你好");
    }

    /// <summary>
    /// 验证 OSC 52 空 payload 触发清空剪贴板。
    /// </summary>
    [Fact]
    public void Write_EmptyPayload_ClearsClipboard()
    {
        using var terminal = new Terminal(40, 10);
        string? written = null;
        terminal.ClipboardWrite = text =>
        {
            written = text;
            return Task.CompletedTask;
        };

        terminal.Write("\u001b]52;c;\u001b\\");
        written.Should().Be(string.Empty);
    }

    /// <summary>
    /// 验证未注入 ClipboardWrite 时 OSC 52 写入不抛异常。
    /// </summary>
    [Fact]
    public void Write_NoClipboardInjection_NoThrow()
    {
        using var terminal = new Terminal(40, 10);
        var act = () => terminal.Write("\u001b]52;c;dGVzdA==\u001b\\");
        act.Should().NotThrow();
    }

    /// <summary>
    /// 验证 OSC 52 查询触发剪贴板读,响应经 ResponseCallback 输出。
    /// </summary>
    /// <returns>表示异步测试的任务。</returns>
    [Fact]
    public async Task Query_ReadsClipboardAndResponds()
    {
        using var terminal = new Terminal(40, 10);
        terminal.ClipboardRead = () => Task.FromResult<string?>("hello");
        var responses = new List<byte[]>();
        terminal.Processor.ResponseCallback = data => responses.Add(data);

        terminal.Write("\u001b]52;c;?\u001b\\");

        // 读取是异步的,等待响应
        await Task.Delay(100, TestContext.Current.CancellationToken);
        responses.Should().NotBeEmpty();
        string response = Encoding.ASCII.GetString(responses[0]);
        response.Should().Be("\u001b]52;c;aGVsbG8=\u001b\\");
    }

    /// <summary>
    /// 验证选择器 s(selection)与 p(primary)解析。
    /// </summary>
    [Fact]
    public void Write_SelectionAndPrimarySelectors_MapLocations()
    {
        using var terminal = new Terminal(40, 10);
        var locations = new List<TerminalClipboardLocation>();
        ((BasicVtProcessor)terminal.Processor).ClipboardWriteCallback = write =>
        {
            locations.Add(write.Location);
            return TerminalClipboardWriteResult.Success;
        };

        terminal.Write("\u001b]52;s;dGVzdA==\u001b\\");
        terminal.Write("\u001b]52;p;dGVzdA==\u001b\\");

        locations.Should().Equal(TerminalClipboardLocation.Selection, TerminalClipboardLocation.Primary);
    }
}
