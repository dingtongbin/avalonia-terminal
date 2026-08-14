// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;

[assembly: AvaloniaTestApplication(typeof(TerminalKit.Tests.TestAppBuilder))]

namespace TerminalKit.Tests;

/// <summary>
/// 无头测试应用构建器:TerminalView/组合渲染测试不需要主题资源,仅需 Headless 平台。
/// </summary>
public static class TestAppBuilder
{
    /// <summary>
    /// 构建无头应用。
    /// </summary>
    /// <returns>应用构建器。</returns>
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<Application>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }
}
