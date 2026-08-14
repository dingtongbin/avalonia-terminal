// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// RoyalTerminal.Terminal - Terminal appearance enums (extracted from session profile contracts).

// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE

namespace TerminalKit;

/// <summary>
/// Font source used by terminal appearance settings.
/// </summary>
public enum TerminalFontSource
{
    /// <summary>
    /// Use an installed system font family.
    /// </summary>
    System,

    /// <summary>
    /// Load a font face from a font file on disk.
    /// </summary>
    File,
}

/// <summary>
/// Regex-based text highlighting evaluation mode.
/// </summary>
public enum TerminalTextHighlightingMode
{
    /// <summary>
    /// Cache matched cells for unchanged rows and rules.
    /// </summary>
    Static = 0,

    /// <summary>
    /// Evaluate matching rows whenever they are rendered.
    /// </summary>
    Realtime = 1,

    /// <summary>
    /// Do not apply configured text highlighting rules.
    /// </summary>
    Disabled = 2,
}
