// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// TerminalKit.Avalonia - Linux keyboard input normalization.

// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE
namespace TerminalKit.Avalonia.Input.Keyboard;

internal sealed class LinuxTerminalKeyboardInputNormalizer : DefaultTerminalKeyboardInputNormalizer
{
    // X11/Wayland Level3/IME composition is expected to arrive as TextInput without Windows AltGr aliasing.
}
