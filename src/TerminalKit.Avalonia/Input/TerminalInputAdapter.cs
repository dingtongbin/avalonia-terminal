// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// RoyalTerminal.Avalonia — Default terminal input adapter.
// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE

using System.Text;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using TerminalKit;
using TerminalKit.Avalonia.Input.Keyboard;

namespace TerminalKit.Avalonia.Input;

/// <summary>
/// 终端键盘/IME 输入映射(xterm.js 模式):Avalonia 输入事件 → VT 编码字节 → <see cref="Terminal.EmitData"/>。
/// 不依赖任何会话服务(已按 PLAN.md §5.3 解耦 TerminalSessionService)。
/// </summary>
public sealed class TerminalInputAdapter
{
    private readonly ITerminalKeyboardInputNormalizer _keyboardInputNormalizer;

    /// <summary>
    /// 初始化 <see cref="TerminalInputAdapter"/> 的新实例(按平台选择键盘规范化器)。
    /// </summary>
    public TerminalInputAdapter()
        : this(TerminalKeyboardInputNormalizerFactory.Create())
    {
    }

    internal TerminalInputAdapter(ITerminalKeyboardInputNormalizer keyboardInputNormalizer)
    {
        _keyboardInputNormalizer = keyboardInputNormalizer ?? throw new ArgumentNullException(nameof(keyboardInputNormalizer));
    }

    /// <summary>
    /// 处理按键按下:编码为 VT 字节流出并返回是否已消费。
    /// </summary>
    /// <param name="e">按键事件。</param>
    /// <param name="terminal">终端内核。</param>
    /// <returns>是否已消费该事件。</returns>
    public bool HandleKeyDown(KeyEventArgs e, Terminal terminal)
    {
        TerminalModeState modeState = terminal.Processor.ModeState;
        if (_keyboardInputNormalizer.HandleKeyDown(e, modeState) == TerminalKeyboardInputAction.SuppressForTextInput)
        {
            return false;
        }

        int kittyKeyboardFlags = ResolveKittyKeyboardFlags(terminal);

        if (ShouldUseWin32InputMode(modeState) &&
            TerminalWin32InputSequenceEncoder.TryEncode(
                e.Key,
                e.KeyModifiers,
                e.KeySymbol,
                keyDown: true,
                out string win32Sequence))
        {
            terminal.EmitData(Encoding.UTF8.GetBytes(win32Sequence));
            return true;
        }

        if (!ShouldPreferTextInputForKeyDown(e, modeState, kittyKeyboardFlags) &&
            TrySendNativeKeySequence(terminal, e, TerminalInputAction.Press, e.KeySymbol))
        {
            return true;
        }

        if (TerminalKeySequenceEncoder.TryEncode(e.Key, e.KeyModifiers, modeState, kittyKeyboardFlags, out string sequence))
        {
            terminal.EmitData(Encoding.UTF8.GetBytes(sequence));
            return true;
        }

        return false;
    }

    /// <summary>
    /// 处理按键释放:编码为 VT 字节流出并返回是否已消费。
    /// </summary>
    /// <param name="e">按键事件。</param>
    /// <param name="terminal">终端内核。</param>
    /// <returns>是否已消费该事件。</returns>
    public bool HandleKeyUp(KeyEventArgs e, Terminal terminal)
    {
        TerminalModeState modeState = terminal.Processor.ModeState;
        if (_keyboardInputNormalizer.HandleKeyUp(e, modeState) == TerminalKeyboardInputAction.SuppressForTextInput)
        {
            return false;
        }

        if (ShouldUseWin32InputMode(modeState) &&
            TerminalWin32InputSequenceEncoder.TryEncode(
                e.Key,
                e.KeyModifiers,
                keySymbol: null,
                keyDown: false,
                out string win32Sequence))
        {
            terminal.EmitData(Encoding.UTF8.GetBytes(win32Sequence));
            return true;
        }

        return TrySendNativeKeySequence(terminal, e, TerminalInputAction.Release, text: null);
    }

    /// <summary>
    /// 处理文本输入(IME 组合结果与可打印字符)。
    /// </summary>
    /// <param name="e">文本输入事件。</param>
    /// <param name="terminal">终端内核。</param>
    /// <returns>是否已消费该事件。</returns>
    public bool HandleTextInput(TextInputEventArgs e, Terminal terminal)
    {
        if (string.IsNullOrEmpty(e.Text))
        {
            return false;
        }

        TerminalModeState modeState = terminal.Processor.ModeState;
        if (ShouldUseWin32InputMode(modeState))
        {
            return true;
        }

        terminal.EmitData(Encoding.UTF8.GetBytes(e.Text));
        return true;
    }

    private static int ResolveKittyKeyboardFlags(Terminal terminal)
    {
        return terminal.Processor is IKittyKeyboardStateSource kittyFromProcessor
            ? kittyFromProcessor.KittyKeyboardFlags
            : 0;
    }

    private static bool TrySendNativeKeySequence(
        Terminal terminal,
        KeyEventArgs e,
        TerminalInputAction action,
        string? text)
    {
        if (terminal.Processor is not ITerminalKeySequenceEncoderSource nativeEncoder ||
            !nativeEncoder.TryEncodeKey(
                new TerminalKeyEncodingRequest(
                    e.Key.ToString(),
                    action,
                    text,
                    ConvertTerminalModifiers(e.KeyModifiers)),
                out byte[] nativeSequence))
        {
            return false;
        }

        terminal.EmitData(nativeSequence);
        return true;
    }

    private static bool ShouldUseWin32InputMode(in TerminalModeState modeState)
    {
        return OperatingSystem.IsWindows() && modeState.Win32InputMode;
    }

    private static bool ShouldPreferTextInputForKeyDown(
        KeyEventArgs e,
        in TerminalModeState modeState,
        int kittyKeyboardFlags)
    {
        if (string.IsNullOrEmpty(e.KeySymbol))
        {
            return false;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) ||
            e.KeyModifiers.HasFlag(KeyModifiers.Alt) ||
            e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            return false;
        }

        return !TerminalKeySequenceEncoder.TryEncode(
            e.Key,
            e.KeyModifiers,
            modeState,
            kittyKeyboardFlags,
            out _);
    }

    private static TerminalModifiers ConvertTerminalModifiers(KeyModifiers keyModifiers)
    {
        TerminalModifiers mods = TerminalModifiers.None;
        if (keyModifiers.HasFlag(KeyModifiers.Shift))
        {
            mods |= TerminalModifiers.Shift;
        }

        if (keyModifiers.HasFlag(KeyModifiers.Control))
        {
            mods |= TerminalModifiers.Control;
        }

        if (keyModifiers.HasFlag(KeyModifiers.Alt))
        {
            mods |= TerminalModifiers.Alt;
        }

        if (keyModifiers.HasFlag(KeyModifiers.Meta))
        {
            mods |= TerminalModifiers.Meta;
        }

        return mods;
    }
}
