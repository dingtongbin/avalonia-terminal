// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Text;

using FluentAssertions;
using TerminalKit.Pty;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// ShellDetector 探测逻辑测试。
/// </summary>
public class ShellDetectorTests
{
    /// <summary>
    /// 验证探测结果非空时指向真实存在的可执行文件。
    /// </summary>
    [Fact]
    public void DetectFirstAvailable_ReturnsExistingExecutable()
    {
        string? shell = ShellDetector.DetectFirstAvailable();
        if (shell is null)
        {
            return; // 极端环境(无任何 shell)视为跳过
        }

        File.Exists(shell).Should().BeTrue($"探测到的 shell 必须存在:{shell}");
    }

    /// <summary>
    /// 验证 Windows 探测优先级:cmd.exe 必然存在,因此 Windows 下结果非空。
    /// </summary>
    [Fact]
    public void DetectFirstAvailable_OnWindows_AlwaysFindsCmd()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        ShellDetector.DetectFirstAvailable().Should().NotBeNull();
    }
}
