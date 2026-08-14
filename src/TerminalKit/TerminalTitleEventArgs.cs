// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

namespace TerminalKit;

/// <summary>
/// 终端窗口标题变化事件参数(OSC 0/1/2)。
/// </summary>
public sealed class TerminalTitleEventArgs : EventArgs
{
    /// <summary>
    /// 初始化 <see cref="TerminalTitleEventArgs"/> 的新实例。
    /// </summary>
    /// <param name="title">新标题。</param>
    public TerminalTitleEventArgs(string title)
    {
        Title = title;
    }

    /// <summary>
    /// 获取新标题。
    /// </summary>
    public string Title { get; }
}
