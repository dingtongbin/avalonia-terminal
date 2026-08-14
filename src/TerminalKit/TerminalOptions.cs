// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using TerminalKit.Theming;

namespace TerminalKit;

/// <summary>
/// 终端高级配置(供 <see cref="Terminal(TerminalOptions)"/> 使用)。
/// </summary>
public sealed record TerminalOptions
{
    /// <summary>
    /// 获取或设置初始列数。
    /// </summary>
    public int Columns { get; init; } = 80;

    /// <summary>
    /// 获取或设置初始行数。
    /// </summary>
    public int Rows { get; init; } = 24;

    /// <summary>
    /// 获取或设置主缓冲区回滚行数上限。
    /// </summary>
    public int ScrollbackLimit { get; init; } = 10_000;

    /// <summary>
    /// 获取或设置初始主题;为 <see langword="null"/> 时使用终端默认深色主题。
    /// </summary>
    public TerminalTheme? Theme { get; init; } = TerminalTheme.Dark;

    /// <summary>
    /// 获取或设置是否启用 sixel 图像解码。
    /// </summary>
    public bool SixelGraphicsEnabled { get; init; }

    /// <summary>
    /// 获取或设置 ED 2(<c>CSI 2 J</c>)是否先把视口滚入历史再清除。
    /// </summary>
    public bool ScrollOnEraseInDisplay { get; init; }
}
