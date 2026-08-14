// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// TerminalKit.Avalonia - Platform keyboard input normalizer factory.

// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE
namespace TerminalKit.Avalonia.Input.Keyboard;

internal static class TerminalKeyboardInputNormalizerFactory
{
    public static ITerminalKeyboardInputNormalizer Create()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsTerminalKeyboardInputNormalizer();
        }

        if (OperatingSystem.IsMacOS())
        {
            return new MacOsTerminalKeyboardInputNormalizer();
        }

        if (OperatingSystem.IsLinux())
        {
            return new LinuxTerminalKeyboardInputNormalizer();
        }

        return new DefaultTerminalKeyboardInputNormalizer();
    }
}
