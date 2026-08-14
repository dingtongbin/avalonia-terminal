// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// TerminalKit — Factory abstraction for VT processors.

// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE
using TerminalKit.Screen;

namespace TerminalKit;

/// <summary>
/// Factory for creating terminal VT processors.
/// </summary>
public interface IVtProcessorFactory
{
    /// <summary>
    /// Creates a VT processor for the provided screen.
    /// </summary>
    /// <param name="screen">Terminal screen model.</param>
    /// <param name="preference">Explicit processor preference.</param>
    /// <returns>A configured VT processor instance.</returns>
    IVtProcessor Create(TerminalScreen screen, VtProcessorPreference preference);
}
