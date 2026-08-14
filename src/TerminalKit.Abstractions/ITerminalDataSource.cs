// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

namespace TerminalKit.Abstractions;

/// <summary>
/// 外部数据源契约:把数据流入终端(等价 xterm.js 的 terminal.write)。
/// 由数据源(PTY/SSH/WebSocket 等)实现,调用方为终端内核。
/// </summary>
public interface ITerminalDataSource
{
    /// <summary>
    /// 将数据写入终端输入流。
    /// </summary>
    /// <param name="data">原始字节流(终端协议序列)。</param>
    void Write(ReadOnlySpan<byte> data);
}
