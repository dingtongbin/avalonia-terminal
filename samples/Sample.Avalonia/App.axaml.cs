// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Sample.Avalonia;

/// <summary>
/// 示例应用。
/// </summary>
public class App : Application
{
    /// <summary>
    /// 初始化应用资源。
    /// </summary>
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <summary>
    /// 创建主窗口(桌面生命周期)。
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
