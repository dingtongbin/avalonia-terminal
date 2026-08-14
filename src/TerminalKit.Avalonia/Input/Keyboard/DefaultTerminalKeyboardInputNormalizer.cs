// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// TerminalKit.Avalonia - Default platform keyboard input normalization.

// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE
using Avalonia.Input;
using TerminalKit;

namespace TerminalKit.Avalonia.Input.Keyboard;

internal class DefaultTerminalKeyboardInputNormalizer : ITerminalKeyboardInputNormalizer
{
    public virtual TerminalKeyboardInputAction HandleKeyDown(KeyEventArgs e, in TerminalModeState modeState)
    {
        _ = e;
        _ = modeState;
        return TerminalKeyboardInputAction.Forward;
    }

    public virtual TerminalKeyboardInputAction HandleKeyUp(KeyEventArgs e, in TerminalModeState modeState)
    {
        _ = e;
        _ = modeState;
        return TerminalKeyboardInputAction.Forward;
    }
}
