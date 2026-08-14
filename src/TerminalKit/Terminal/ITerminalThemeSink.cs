// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.

// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE
using TerminalKit.Theming;

namespace TerminalKit;

/// <summary>
/// Optional contract for VT processors that can receive runtime theme updates.
/// </summary>
public interface ITerminalThemeSink
{
    /// <summary>
    /// Applies a new terminal theme.
    /// </summary>
    void ApplyTheme(TerminalTheme theme);
}
