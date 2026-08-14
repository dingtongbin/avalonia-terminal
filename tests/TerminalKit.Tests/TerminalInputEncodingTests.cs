// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Text;

using Avalonia.Input;
using FluentAssertions;
using TerminalKit.Avalonia.Input;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// 终端输入编码测试:键盘/IME 事件 → DataReceived 字节(VT 编码正确性)。
/// </summary>
public class TerminalInputEncodingTests
{
    private readonly TerminalInputAdapter _adapter = new TerminalInputAdapter();

    /// <summary>
    /// 验证回车键编码为 CR。
    /// </summary>
    [Fact]
    public void KeyDown_Enter_EmitsCarriageReturn()
    {
        using var terminal = new Terminal(40, 10);
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);

        _adapter.HandleKeyDown(CreateKeyDown(Key.Return), terminal).Should().BeTrue();

        received.Should().ContainSingle().Which.Should().Equal("\r"u8.ToArray());
    }

    /// <summary>
    /// 验证普通模式下方向键编码为 CSI 序列(ESC [ A)。
    /// </summary>
    [Fact]
    public void KeyDown_ArrowUp_EmitsCsiSequence()
    {
        using var terminal = new Terminal(40, 10);
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);

        _adapter.HandleKeyDown(CreateKeyDown(Key.Up), terminal).Should().BeTrue();

        received.Should().ContainSingle().Which.Should().Equal("\u001b[A"u8.ToArray());
    }

    /// <summary>
    /// 验证应用光标键模式(DECCKM)下方向键编码为 SS3 序列(ESC O A)。
    /// </summary>
    [Fact]
    public void KeyDown_ArrowUp_ApplicationCursorKeys_EmitsSs3Sequence()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("\u001b[?1h"); // DECCKM 应用光标键
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);

        _adapter.HandleKeyDown(CreateKeyDown(Key.Up), terminal).Should().BeTrue();

        received.Should().ContainSingle().Which.Should().Equal("\u001bOA"u8.ToArray());
    }

    /// <summary>
    /// 验证 Ctrl+C 编码为 0x03。
    /// </summary>
    [Fact]
    public void KeyDown_CtrlC_EmitsControlByte()
    {
        using var terminal = new Terminal(40, 10);
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);

        _adapter.HandleKeyDown(CreateKeyDown(Key.C, KeyModifiers.Control), terminal).Should().BeTrue();

        received.Should().ContainSingle().Which.Should().Equal(new byte[] { 0x03 });
    }

    /// <summary>
    /// 验证可打印字符走 TextInput 路径(KeyDown 不消费,TextInput 输出 UTF-8 字节)。
    /// </summary>
    [Fact]
    public void TextInput_PrintableChar_EmitsUtf8Bytes()
    {
        using var terminal = new Terminal(40, 10);
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);

        _adapter.HandleKeyDown(CreateKeyDown(Key.A), terminal).Should().BeFalse();
        _adapter.HandleTextInput(CreateTextInput("a"), terminal).Should().BeTrue();

        received.Should().ContainSingle().Which.Should().Equal("a"u8.ToArray());
    }

    /// <summary>
    /// 验证 IME 组合文本(中文)输出 UTF-8 字节。
    /// </summary>
    [Fact]
    public void TextInput_ImeComposition_EmitsUtf8Bytes()
    {
        using var terminal = new Terminal(40, 10);
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);

        _adapter.HandleTextInput(CreateTextInput("你好"), terminal).Should().BeTrue();

        received.Should().ContainSingle().Which.Should().Equal(Encoding.UTF8.GetBytes("你好"));
    }

    /// <summary>
    /// 验证退格键编码为 DEL(默认 DECBKM 关闭)。
    /// </summary>
    [Fact]
    public void KeyDown_Backspace_EmitsDel()
    {
        using var terminal = new Terminal(40, 10);
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);

        _adapter.HandleKeyDown(CreateKeyDown(Key.Back), terminal).Should().BeTrue();

        received.Should().ContainSingle().Which.Should().Equal(new byte[] { 0x7F });
    }

    /// <summary>
    /// 验证功能键(F1)编码为 CSI 序列。
    /// </summary>
    [Fact]
    public void KeyDown_F1_EmitsCsiSequence()
    {
        using var terminal = new Terminal(40, 10);
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);

        _adapter.HandleKeyDown(CreateKeyDown(Key.F1), terminal).Should().BeTrue();

        received.Should().ContainSingle().Which.Should().Equal("\u001bOP"u8.ToArray());
    }

    private static KeyEventArgs CreateKeyDown(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        return new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = key,
            KeyModifiers = modifiers,
        };
    }

    private static TextInputEventArgs CreateTextInput(string text)
    {
        return new TextInputEventArgs
        {
            RoutedEvent = InputElement.TextInputEvent,
            Text = text,
        };
    }
}
