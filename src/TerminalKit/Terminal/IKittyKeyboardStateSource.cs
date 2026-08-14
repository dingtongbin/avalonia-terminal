// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// TerminalKit - Kitty keyboard protocol state source.

// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE
namespace TerminalKit;

/// <summary>
/// Optional source for kitty keyboard protocol mode flags.
/// </summary>
public interface IKittyKeyboardStateSource
{
    /// <summary>
    /// Gets the active kitty keyboard mode flags for the current screen.
    /// </summary>
    int KittyKeyboardFlags { get; }
}
