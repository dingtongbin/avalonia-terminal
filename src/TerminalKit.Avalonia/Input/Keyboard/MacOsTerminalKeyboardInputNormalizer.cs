// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// TerminalKit.Avalonia - macOS keyboard input normalization.

// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE
namespace TerminalKit.Avalonia.Input.Keyboard;

internal sealed class MacOsTerminalKeyboardInputNormalizer : DefaultTerminalKeyboardInputNormalizer
{
    // macOS Option/dead-key composition is delivered through TextInput; no Ctrl+Alt aliasing is needed here.
}
