// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// TerminalKit - Sixel configuration sink.

// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE
namespace TerminalKit;

/// <summary>
/// Optional sink for processors that can enable or disable sixel image decoding.
/// </summary>
public interface ITerminalSixelOptionsSink
{
    /// <summary>Gets or sets whether sixel image decoding is enabled.</summary>
    bool SixelGraphicsEnabled { get; set; }
}
