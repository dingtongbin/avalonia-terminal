// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using TerminalKit.Abstractions;

namespace TerminalKit.Pty;

/// <summary>
/// 本地 PTY 数据源(xterm.js 模式 addon):启动 shell 子进程并桥接终端输入输出。
/// Windows 默认使用 winpty(控制台 API 模拟,不依赖 ConPTY/conhost 健康状态);
/// 设置环境变量 <c>TERMINALKIT_USE_CONPTY=1</c> 可切回 ConPTY 后端;
/// Unix 使用 forkpty;平台差异在内部按平台分文件实现。
/// </summary>
public sealed class PtySession : IDisposable
{
    private readonly WinptyPtyCore? _winptyPty;
    private readonly WindowsPtyCore? _windowsPty;
    private readonly UnixPtyCore? _unixPty;
    private bool _disposed;

    private PtySession(WinptyPtyCore pty)
    {
        _winptyPty = pty;
        pty.DataReceived += OnCoreDataReceived;
        pty.ProcessExited += OnCoreProcessExited;
    }

    private PtySession(WindowsPtyCore pty)
    {
        _windowsPty = pty;
        pty.DataReceived += OnCoreDataReceived;
        pty.ProcessExited += OnCoreProcessExited;
    }

    private PtySession(UnixPtyCore pty)
    {
        _unixPty = pty;
        pty.DataReceived += OnCoreDataReceived;
        pty.ProcessExited += OnCoreProcessExited;
    }

    /// <summary>
    /// PTY 输出事件(pty → 终端 Write 的字节流)。
    /// </summary>
    public event EventHandler<TerminalDataEventArgs>? OutputReceived;

    /// <summary>
    /// 子进程退出事件(携带退出码)。
    /// </summary>
    public event EventHandler<int>? Exited;

    /// <summary>
    /// 获取子进程是否已退出。
    /// </summary>
    public bool HasExited { get; private set; }

    /// <summary>
    /// 获取子进程退出码(未退出时为 0)。
    /// </summary>
    public int ExitCode { get; private set; }

    /// <summary>
    /// 启动本地 PTY(自动探测可用 shell,见 <see cref="ShellDetector"/>)。找不到 shell 时抛出异常。
    /// </summary>
    /// <param name="columns">初始列数。</param>
    /// <param name="rows">初始行数。</param>
    /// <returns>已启动的 PTY 会话。</returns>
    public static PtySession Start(int columns = 80, int rows = 24)
    {
        string? shell = ShellDetector.DetectFirstAvailable();
        if (shell is null)
        {
            throw new InvalidOperationException("未找到可用的 shell,请显式指定 shellPath。");
        }

        return Start(shell, columns, rows);
    }

    /// <summary>
    /// 以指定 shell 启动本地 PTY。
    /// </summary>
    /// <param name="shellPath">shell 可执行文件完整路径。</param>
    /// <param name="columns">初始列数。</param>
    /// <param name="rows">初始行数。</param>
    /// <returns>已启动的 PTY 会话。</returns>
    public static PtySession Start(string shellPath, int columns = 80, int rows = 24)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(shellPath);

        if (OperatingSystem.IsWindows())
        {
            // 默认 winpty:不依赖 ConPTY/conhost(Windows 24H2 存在 conhost 崩溃导致
            // ConPTY 静默失效的已知问题);TERMINALKIT_USE_CONPTY=1 显式切回 ConPTY。
            if (Environment.GetEnvironmentVariable("TERMINALKIT_USE_CONPTY") != "1")
            {
                var winpty = new WinptyPtyCore();
                winpty.Start(shellPath, columns, rows);
                return new PtySession(winpty);
            }

            var windowsPty = new WindowsPtyCore();
            windowsPty.Start(shellPath, columns, rows);
            return new PtySession(windowsPty);
        }

        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            var unixPty = new UnixPtyCore();
            unixPty.Start(shellPath, columns, rows);
            return new PtySession(unixPty);
        }

        throw new PlatformNotSupportedException("当前平台不支持本地 PTY。");
    }

    /// <summary>
    /// 写入数据到 PTY 输入(终端 DataReceived → pty)。
    /// </summary>
    /// <param name="data">字节流。</param>
    public void Write(ReadOnlySpan<byte> data)
    {
        if (_disposed || data.IsEmpty)
        {
            return;
        }

        byte[] buffer = data.ToArray();
        if (_winptyPty is not null)
        {
            _winptyPty.Write(buffer, 0, buffer.Length);
        }
        else if (_windowsPty is not null)
        {
            _windowsPty.Write(buffer, 0, buffer.Length);
        }
        else
        {
            _unixPty?.Write(buffer, 0, buffer.Length);
        }
    }

    /// <summary>
    /// 调整 PTY 尺寸(ConPTY <c>ResizePseudoConsole</c> / Unix <c>TIOCSWINSZ</c>)。
    /// </summary>
    /// <param name="columns">列数。</param>
    /// <param name="rows">行数。</param>
    public void Resize(int columns, int rows)
    {
        if (_disposed)
        {
            return;
        }

        if (_winptyPty is not null)
        {
            _winptyPty.Resize(columns, rows);
        }
        else if (_windowsPty is not null)
        {
            _windowsPty.Resize(columns, rows);
        }
        else
        {
            _unixPty?.Resize(columns, rows);
        }
    }

    /// <summary>
    /// 终止子进程并释放全部句柄。之后所有方法为 no-op。
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_winptyPty is not null)
        {
            _winptyPty.DataReceived -= OnCoreDataReceived;
            _winptyPty.ProcessExited -= OnCoreProcessExited;
            _winptyPty.Dispose();
        }
        else if (_windowsPty is not null)
        {
            _windowsPty.DataReceived -= OnCoreDataReceived;
            _windowsPty.ProcessExited -= OnCoreProcessExited;
            _windowsPty.Dispose();
        }
        else
        {
            UnixPtyCore? unixPty = _unixPty;
            if (unixPty is not null)
            {
                unixPty.DataReceived -= OnCoreDataReceived;
                unixPty.ProcessExited -= OnCoreProcessExited;
                unixPty.Dispose();
            }
        }
    }

    private void OnCoreDataReceived(byte[] data, int count)
    {
        if (_disposed || count <= 0)
        {
            return;
        }

        var payload = new byte[count];
        Array.Copy(data, payload, count);
        OutputReceived?.Invoke(this, new TerminalDataEventArgs(payload));
    }

    private void OnCoreProcessExited(int exitCode)
    {
        if (_disposed)
        {
            return;
        }

        HasExited = true;
        ExitCode = exitCode;
        Exited?.Invoke(this, exitCode);
    }
}
