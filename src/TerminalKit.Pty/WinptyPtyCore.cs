// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

// Windows 伪终端后端(winpty):基于 winpty 0.4.3(MIT,Copyright (c) 2011-2016 Ryan Prichard,
// 见 src/TerminalKit.Pty/winpty/LICENSE)的 Win32 控制台 API 模拟,不依赖 ConPTY/conhost。
// 用于 ConPTY host(conhost.exe)损坏的环境(如 Windows 24H2 已知 conhost 崩溃/回归),
// 以及需要稳定回退的部署场景。

using System.Buffers;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TerminalKit.Pty;

/// <summary>
/// Managed PTY for Windows based on winpty (console API emulation).
/// Spawns a child shell in a hidden console window and bridges it through named pipes,
/// independent of the ConPTY subsystem.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WinptyPtyCore
{
    private const int PipeBufferSize = 128 * 1024;
    private const int MaxManagedPayloadSize = 64 * 1024;
    private const ulong WinptySpawnFlagAutoShutdown = 1;

    private nint _wp;                       // winpty_t*
    private nint _agentHandle;              // winpty-agent 进程句柄
    private nint _processHandle;            // 子进程句柄
    private nint _threadHandle;
    private SafeFileHandle? _coninHandle;   // 写向子进程 stdin 的命名管道
    private SafeFileHandle? _conoutHandle;  // 读子进程 stdout 的命名管道
    private FileStream? _inputStream;
    private Thread? _readThread;
    private Thread? _writeThread;
    private Thread? _exitWatchThread;
    private bool _disposed;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _pendingWritesSync = new();
    private readonly Queue<PendingWrite> _pendingWrites = new();
    private int _childPid = -1;

    /// <summary>Raised when data is received from the PTY.</summary>
    public event Action<byte[], int>? DataReceived;

    /// <summary>Raised when the child process exits.</summary>
    public event Action<int>? ProcessExited;

    /// <summary>Whether the PTY is currently active.</summary>
    public bool IsRunning => !_disposed && _agentHandle != 0 && IsAgentAlive();

    /// <summary>The child process ID.</summary>
    public int ChildPid => _childPid;

    /// <summary>
    /// Spawns a shell process inside a winpty pseudo-terminal.
    /// </summary>
    /// <param name="shell">Shell path. Null = auto-detect (pwsh → powershell → cmd).</param>
    /// <param name="columns">Initial terminal width.</param>
    /// <param name="rows">Initial terminal height.</param>
    /// <param name="workingDirectory">Working directory for the shell.</param>
    /// <param name="environment">Additional environment variables (ignored; inherited environment is used).</param>
    /// <param name="arguments">Optional command arguments passed to the shell/program.</param>
    public void Start(
        string? shell = null,
        int columns = 80,
        int rows = 24,
        string? workingDirectory = null,
        Dictionary<string, string>? environment = null,
        IReadOnlyList<string>? arguments = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            throw new PlatformNotSupportedException("WinptyPty is only supported on Windows.");

        shell ??= DetectShell();
        workingDirectory ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        nint err = 0;

        // 1. 创建 winpty 配置(初始尺寸)
        nint cfg = winpty_config_new(0, out err);
        if (cfg == 0)
            throw ThrowWinptyError(err, "winpty_config_new");
        winpty_config_set_initial_size(cfg, columns, rows);

        // 2. 打开 winpty(启动 winpty-agent,创建隐藏控制台)
        _wp = winpty_open(cfg, out err);
        winpty_config_free(cfg);
        if (_wp == 0)
            throw ThrowWinptyError(err, "winpty_open");

        _agentHandle = winpty_agent_process(_wp);

        // 3. 命名管道名 → 打开句柄
        string coninName = winpty_conin_name(_wp);
        string conoutName = winpty_conout_name(_wp);
        _coninHandle = CreateFileW(coninName, GenericWrite, FileShareReadWrite, 0, OpenExisting, 0, 0);
        if (_coninHandle is null || _coninHandle.IsInvalid)
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"打开 winpty conin 管道失败: {coninName}");
        _conoutHandle = CreateFileW(conoutName, GenericRead, FileShareReadWrite, 0, OpenExisting, 0, 0);
        if (_conoutHandle is null || _conoutHandle.IsInvalid)
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"打开 winpty conout 管道失败: {conoutName}");

        _inputStream = new FileStream(_coninHandle, FileAccess.Write, bufferSize: 0, isAsync: false);

        // 4. 生成子进程
        string commandLine = BuildCommandLine(shell, arguments);
        nint spawnCfg = winpty_spawn_config_new(WinptySpawnFlagAutoShutdown, null, commandLine, workingDirectory, null, out err);
        if (spawnCfg == 0)
            throw ThrowWinptyError(err, "winpty_spawn_config_new");

        bool spawned;
        uint createErr = 0;
        try
        {
            spawned = winpty_spawn(_wp, spawnCfg, out _processHandle, out _threadHandle, out createErr, out err);
        }
        finally
        {
            winpty_spawn_config_free(spawnCfg);
        }

        if (!spawned)
        {
            // createErr 为 CreateProcessW 的错误码;err 为 winpty 错误
            if (err != 0)
                throw ThrowWinptyError(err, "winpty_spawn");
            throw new Win32Exception((int)createErr, $"winpty_spawn 启动 {shell} 失败");
        }

        _childPid = GetProcessId(_processHandle);

        // 5. 读写线程 + 退出监控
        _writeThread = new Thread(WriteLoop)
        {
            IsBackground = true,
            Name = "WinptyPty-Write",
        };
        _writeThread.Start();

        _readThread = new Thread(ReadLoop)
        {
            IsBackground = true,
            Name = "WinptyPty-Read",
        };
        _readThread.Start();

        _exitWatchThread = new Thread(ExitWatchLoop)
        {
            IsBackground = true,
            Name = "WinptyPty-ExitWatch",
        };
        _exitWatchThread.Start();
    }

    /// <summary>
    /// Writes data to the PTY input (child stdin).
    /// </summary>
    public void Write(string text)
    {
        if (_disposed || string.IsNullOrEmpty(text)) return;
        var bytes = Encoding.UTF8.GetBytes(text);
        Write(bytes, 0, bytes.Length);
    }

    /// <summary>
    /// Writes raw bytes to the PTY input.
    /// </summary>
    public void Write(byte[] data, int offset, int count)
    {
        if (_disposed || _inputStream is null || count <= 0) return;
        ReadOnlySpan<byte> source = data.AsSpan(offset, count);
        PendingWrite[] writes = CreatePendingWrites(source);

        lock (_pendingWritesSync)
        {
            if (_disposed || _inputStream is null)
            {
                return;
            }

            for (int i = 0; i < writes.Length; i++)
            {
                _pendingWrites.Enqueue(writes[i]);
            }

            Monitor.PulseAll(_pendingWritesSync);
        }
    }

    /// <summary>
    /// Resizes the winpty console.
    /// </summary>
    public void Resize(int columns, int rows)
    {
        if (_disposed || _wp == 0) return;
        _ = winpty_set_size(_wp, columns, rows, out nint err);
        if (err != 0) winpty_error_free(err);
    }

    /// <summary>
    /// Stops the PTY and terminates the child process.
    /// </summary>
    public void Stop() => Dispose();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _cts.Cancel();
        lock (_pendingWritesSync)
        {
            _pendingWrites.Clear();
            Monitor.PulseAll(_pendingWritesSync);
        }

        // 1. 先关闭管道句柄,让读写线程退出。
        //    winpty 文档明确:winpty_free 不得在其它线程仍使用 winpty_t 时调用(未定义行为)。
        _inputStream?.Dispose();
        _inputStream = null;
        _coninHandle?.Dispose();
        _coninHandle = null;
        _conoutHandle?.Dispose();
        _conoutHandle = null;

        _writeThread?.Join(TimeSpan.FromSeconds(2));
        _readThread?.Join(TimeSpan.FromSeconds(2));

        // 2. 终止子进程与 agent,并回收句柄。
        //    不调用 winpty_free:winpty 0.4.3 的清理路径依赖控制台 API,
        //    在 conhost 损坏的系统上(Windows 24H2 已知 conhost 回归)会访问违规崩溃,
        //    且进程级崩溃无法捕获。泄漏的 winpty_t 对象极小,随进程退出回收。
        if (_processHandle != 0)
        {
            _ = TerminateProcess(_processHandle, 1);
            _ = WaitForSingleObject(_processHandle, 2000);
        }

        if (_agentHandle != 0)
        {
            _ = TerminateProcess(_agentHandle, 1);
            _ = WaitForSingleObject(_agentHandle, 2000);
            _ = CloseHandle(_agentHandle);
            _agentHandle = 0;
        }

        if (_processHandle != 0)
        {
            _ = CloseHandle(_processHandle);
            _processHandle = 0;
        }

        if (_threadHandle != 0)
        {
            _ = CloseHandle(_threadHandle);
            _threadHandle = 0;
        }

        _exitWatchThread?.Join(TimeSpan.FromSeconds(2));
        _writeThread = null;
        _readThread = null;
        _exitWatchThread = null;

        _cts.Dispose();
    }

    #region Private Implementation

    private void WriteLoop()
    {
        try
        {
            while (true)
            {
                PendingWrite pending;
                lock (_pendingWritesSync)
                {
                    while (!_disposed && _pendingWrites.Count == 0)
                    {
                        Monitor.Wait(_pendingWritesSync);
                    }

                    if (_disposed && _pendingWrites.Count == 0)
                    {
                        return;
                    }

                    pending = _pendingWrites.Dequeue();
                }

                WritePending(ref pending);
            }
        }
        catch
        {
            // Writer thread must never crash the process on unexpected runtime/IO errors.
        }
    }

    private void WritePending(ref PendingWrite pending)
    {
        while (!_disposed && pending.Offset < pending.Buffer.Length)
        {
            FileStream? stream = _inputStream;
            if (stream is null)
            {
                return;
            }

            int remaining = pending.Buffer.Length - pending.Offset;
            int chunkLength = Math.Min(remaining, PipeBufferSize);

            try
            {
                stream.Write(pending.Buffer, pending.Offset, chunkLength);
                pending.Offset += chunkLength;
            }
            catch (IOException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
        }
    }

    private static PendingWrite[] CreatePendingWrites(ReadOnlySpan<byte> source)
    {
        int chunkCount = checked((source.Length + MaxManagedPayloadSize - 1) / MaxManagedPayloadSize);
        PendingWrite[] writes = GC.AllocateUninitializedArray<PendingWrite>(chunkCount);
        int offset = 0;

        for (int i = 0; i < writes.Length; i++)
        {
            int chunkLength = Math.Min(source.Length - offset, MaxManagedPayloadSize);
            byte[] copy = GC.AllocateUninitializedArray<byte>(chunkLength);
            source.Slice(offset, chunkLength).CopyTo(copy);
            writes[i] = new PendingWrite(copy);
            offset += chunkLength;
        }

        return writes;
    }

    private void ReadLoop()
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(PipeBufferSize);
        try
        {
            SafeFileHandle? conout = _conoutHandle;
            if (conout is not null && !conout.IsInvalid && !conout.IsClosed)
            {
                using var stream = new FileStream(conout, FileAccess.Read, bufferSize: 0, isAsync: false);
                while (!_cts.IsCancellationRequested)
                {
                    // 非阻塞探测:agent/子进程退出或管道断开时 PeekNamedPipe 失败,避免阻塞 Read 挂起
                    if (!PeekNamedPipe(conout, null, 0, out _, out uint available, out _))
                    {
                        break;
                    }

                    if (available == 0)
                    {
                        Thread.Sleep(10);
                        continue;
                    }

                    int bytesRead = stream.Read(buffer, 0, (int)Math.Min(available, PipeBufferSize));
                    if (bytesRead <= 0) break;

                    RaiseDataReceivedSnapshots(buffer, bytesRead);
                }
            }
        }
        catch (IOException) { /* pipe closed */ }
        catch (ObjectDisposedException) { /* handle disposed */ }
        catch (ArgumentException) { /* invalid handle */ }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private void ExitWatchLoop()
    {
        // 等待子进程退出(语义正确:Exited 是子进程退出事件)。
        // 不依赖 agent 的 AUTO_SHUTDOWN(在 conhost 损坏的系统上 agent 可能不自动退出)。
        // 无限等待:子进程最终退出(用户 exit 或 Dispose 强杀);IsBackground 线程不阻塞进程退出。
        nint processHandle = _processHandle;
        if (processHandle == 0) return;
        int exitCode = -1;
        try
        {
            if (WaitForSingleObject(processHandle, 0xFFFFFFFF /* INFINITE */) == 0)
            {
                GetExitCodeProcess(processHandle, out uint code);
                exitCode = (int)code;
            }
            else
            {
                return;
            }
        }
        catch
        {
            return;
        }

        try
        {
            ProcessExited?.Invoke(exitCode);
        }
        catch
        {
            // Subscriber exceptions must not kill the watcher thread.
        }
    }

    private void RaiseDataReceivedSnapshots(byte[] buffer, int length)
    {
        Action<byte[], int>? handler = DataReceived;
        if (handler is null)
        {
            return;
        }

        for (int offset = 0; offset < length;)
        {
            int chunkLength = Math.Min(length - offset, MaxManagedPayloadSize);
            try
            {
                byte[] payload = GC.AllocateUninitializedArray<byte>(chunkLength);
                Buffer.BlockCopy(buffer, offset, payload, 0, chunkLength);
                handler(payload, chunkLength);
            }
            catch
            {
                // Don't let subscriber exceptions kill the read loop.
            }

            offset += chunkLength;
        }
    }

    private bool IsAgentAlive()
    {
        if (_agentHandle == 0) return false;
        uint wait = WaitForSingleObject(_agentHandle, 0);
        return wait == 0x00000102 /* WAIT_TIMEOUT */;
    }

    private static string BuildCommandLine(string executablePath, IReadOnlyList<string>? arguments)
    {
        StringBuilder builder = new();
        builder.Append('"').Append(executablePath).Append('"');

        if (arguments is null || arguments.Count == 0)
        {
            return builder.ToString();
        }

        for (int i = 0; i < arguments.Count; i++)
        {
            builder.Append(' ');
            builder.Append('"').Append((arguments[i] ?? string.Empty).Replace("\"", "\\\"")).Append('"');
        }

        return builder.ToString();
    }

    private static string DetectShell()
    {
        // Prefer pwsh (PowerShell 7+), then powershell, then cmd
        var pwsh = FindInPath("pwsh.exe");
        if (pwsh is not null) return pwsh;

        var powershell = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe");
        if (File.Exists(powershell)) return powershell;

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "cmd.exe");
    }

    private static string? FindInPath(string fileName)
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (path is null) return null;

        foreach (var dir in path.Split(Path.PathSeparator))
        {
            var fullPath = Path.Combine(dir, fileName);
            if (File.Exists(fullPath)) return fullPath;
        }

        return null;
    }

    private static Exception ThrowWinptyError(nint err, string operation)
    {
        int code = err != 0 ? winpty_error_code(err) : -1;
        string msg = err != 0 ? winpty_error_msg(err) : "未知错误";
        if (err != 0) winpty_error_free(err);
        return new Win32Exception(code, $"{operation} 失败: {msg}");
    }

    private struct PendingWrite
    {
        public PendingWrite(byte[] buffer)
        {
            Buffer = buffer;
            Offset = 0;
        }

        public byte[] Buffer;
        public int Offset;
    }

    #endregion

    #region Native Interop

    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareReadWrite = 0x3;
    private const uint OpenExisting = 0x3;

    [DllImport("winpty.dll", CharSet = CharSet.Unicode)]
    private static extern nint winpty_config_new(ulong agentFlags, out nint err);

    [DllImport("winpty.dll")]
    private static extern void winpty_config_free(nint cfg);

    [DllImport("winpty.dll")]
    private static extern void winpty_config_set_initial_size(nint cfg, int cols, int rows);

    [DllImport("winpty.dll", CharSet = CharSet.Unicode)]
    private static extern nint winpty_spawn_config_new(ulong spawnFlags, string? appname, string cmdline, string? cwd, string? env, out nint err);

    [DllImport("winpty.dll")]
    private static extern void winpty_spawn_config_free(nint cfg);

    [DllImport("winpty.dll")]
    private static extern nint winpty_open(nint cfg, out nint err);

    [DllImport("winpty.dll")]
    private static extern void winpty_free(nint wp);

    [DllImport("winpty.dll", CharSet = CharSet.Unicode)]
    private static extern string winpty_conin_name(nint wp);

    [DllImport("winpty.dll", CharSet = CharSet.Unicode)]
    private static extern string winpty_conout_name(nint wp);

    [DllImport("winpty.dll")]
    private static extern nint winpty_agent_process(nint wp);

    [DllImport("winpty.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool winpty_spawn(
        nint wp, nint spawnCfg,
        out nint processHandle, out nint threadHandle,
        out uint createProcessError, out nint err);

    [DllImport("winpty.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool winpty_set_size(nint wp, int cols, int rows, out nint err);

    [DllImport("winpty.dll")]
    private static extern int winpty_error_code(nint err);

    [DllImport("winpty.dll", CharSet = CharSet.Unicode)]
    private static extern string winpty_error_msg(nint err);

    [DllImport("winpty.dll")]
    private static extern void winpty_error_free(nint err);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFileW(
        string name, uint access, uint share, nint sec, uint disp, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool PeekNamedPipe(
        SafeFileHandle hNamedPipe,
        byte[]? lpBuffer,
        uint nBufferSize,
        out uint lpBytesRead,
        out uint lpTotalBytesAvail,
        out uint lpBytesLeftThisMessage);

    [DllImport("kernel32.dll")]
    private static extern int GetProcessId(nint hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(nint hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(nint hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetExitCodeProcess(nint hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint hObject);

    #endregion
}
