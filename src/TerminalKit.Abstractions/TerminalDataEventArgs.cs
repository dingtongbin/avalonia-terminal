// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

namespace TerminalKit.Abstractions;

/// <summary>
/// 终端输出事件参数(终端内按键/IME/粘贴编码后的字节流)。
/// </summary>
public sealed class TerminalDataEventArgs : EventArgs
{
    /// <summary>
    /// 初始化 <see cref="TerminalDataEventArgs"/> 的新实例。
    /// </summary>
    /// <param name="data">编码后的输出字节。</param>
    public TerminalDataEventArgs(byte[] data)
    {
        Data = data;
    }

    /// <summary>
    /// 获取编码后的输出字节。
    /// </summary>
    public byte[] Data { get; }
}
