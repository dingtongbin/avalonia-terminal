// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// TerminalKit - Optional VT processor resize reflow policy contract.

// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE
namespace TerminalKit;

/// <summary>
/// Optional VT processor capability for controlling local resize reflow.
/// </summary>
public interface ITerminalResizeReflowPolicySink
{
    /// <summary>
    /// Gets or sets whether the VT processor should reflow its local primary-screen
    /// buffer during terminal resize.
    /// </summary>
    bool LocalReflowOnResize { get; set; }
}
