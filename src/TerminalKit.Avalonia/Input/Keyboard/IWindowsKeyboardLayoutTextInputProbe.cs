// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// RoyalTerminal.Avalonia - Windows keyboard layout text-input probing.

// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE
using Avalonia.Input;

namespace TerminalKit.Avalonia.Input.Keyboard;

internal interface IWindowsKeyboardLayoutTextInputProbe
{
    bool MayProduceText(KeyEventArgs e);
}
