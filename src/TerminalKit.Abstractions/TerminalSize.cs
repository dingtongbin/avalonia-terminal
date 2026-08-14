// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

namespace TerminalKit.Abstractions;

/// <summary>
/// 终端尺寸(列/行),列与行均不小于 1。
/// </summary>
public readonly record struct TerminalSize(int Columns, int Rows);
