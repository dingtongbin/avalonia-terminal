// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// TerminalKit.Rendering - Render target kinds.

// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE
namespace TerminalKit.Rendering;

/// <summary>
/// Describes the destination target type used for a render pass.
/// </summary>
public enum RenderTargetKind
{
    /// <summary>Unknown or uninitialized target kind.</summary>
    Unknown = 0,

    /// <summary>Texture 2D render target.</summary>
    Texture2D = 1,

    /// <summary>Framebuffer render target.</summary>
    Framebuffer = 2,
}
