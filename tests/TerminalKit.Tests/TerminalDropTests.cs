// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FluentAssertions;
using TerminalKit.Avalonia;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// 拖放文件注入测试:headless DragDrop → 路径转义 → 终端输入。
/// </summary>
public class TerminalDropTests
{
    /// <summary>
    /// 验证 Drop 含空格文件后终端收到转义路径(加引号)。
    /// </summary>
    [AvaloniaFact]
    public void Drop_FileWithSpace_PastesEscapedPath()
    {
        using var terminal = new Terminal(40, 10);
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);

        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateFile(StorageFileProxy.Create(@"C:\my folder\file.txt")));

        var args = new DragEventArgs(
            DragDrop.DropEvent,
            transfer,
            view,
            new Point(10, 10),
            KeyModifiers.None);
        view.RaiseEvent(args);
        Dispatcher.UIThread.RunJobs();

        received.Should().ContainSingle();
        System.Text.Encoding.UTF8.GetString(received[0]).Should().Be("\"C:\\my folder\\file.txt\"");

        window.Close();
    }

    /// <summary>
    /// 验证多文件 Drop 以空格分隔注入。
    /// </summary>
    [AvaloniaFact]
    public void Drop_MultipleFiles_SpaceSeparated()
    {
        using var terminal = new Terminal(40, 10);
        var received = new List<byte[]>();
        terminal.DataReceived += (_, e) => received.Add(e.Data);

        var view = new TerminalView { Terminal = terminal };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateFile(StorageFileProxy.Create(@"C:\a.txt")));
        transfer.Add(DataTransferItem.CreateFile(StorageFileProxy.Create(@"C:\b c.txt")));
        var args = new DragEventArgs(
            DragDrop.DropEvent,
            transfer,
            view,
            new Point(10, 10),
            KeyModifiers.None);
        view.RaiseEvent(args);
        Dispatcher.UIThread.RunJobs();

        received.Should().ContainSingle();
        System.Text.Encoding.UTF8.GetString(received[0]).Should().Be("C:\\a.txt \"C:\\b c.txt\"");

        window.Close();
    }

    /// <summary>
    /// IStorageFile 最小代理实现(仅 Path/Name,其余成员不支持)。
    /// </summary>
    private class StorageFileProxy : DispatchProxy
    {
        private string _path = string.Empty;
        private string _name = string.Empty;

        /// <summary>
        /// 创建 IStorageFile 代理。
        /// </summary>
        /// <param name="path">本地路径。</param>
        /// <returns>代理实例。</returns>
        public static IStorageFile Create(string path)
        {
            var proxy = DispatchProxy.Create<IStorageFile, StorageFileProxy>();
            var typed = (StorageFileProxy)(object)proxy;
            typed._path = path;
            typed._name = System.IO.Path.GetFileName(path);
            return proxy;
        }

        /// <inheritdoc />
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod is null)
            {
                return null;
            }

            if (targetMethod.Name == "get_Path")
            {
                return new Uri(_path.Replace('\\', '/'));
            }

            if (targetMethod.Name == "get_Name")
            {
                return _name;
            }

            if (targetMethod.Name == "get_CanBookmark")
            {
                return false;
            }

            throw new NotSupportedException(targetMethod.Name);
        }
    }
}
