// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

namespace TerminalKit.Abstractions;

/// <summary>
/// 终端尺寸变化事件参数。
/// </summary>
public sealed class TerminalResizeEventArgs : EventArgs
{
    /// <summary>
    /// 初始化 <see cref="TerminalResizeEventArgs"/> 的新实例。
    /// </summary>
    /// <param name="size">变化后的终端尺寸。</param>
    public TerminalResizeEventArgs(TerminalSize size)
    {
        Size = size;
    }

    /// <summary>
    /// 获取变化后的终端尺寸。
    /// </summary>
    public TerminalSize Size { get; }
}
