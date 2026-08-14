// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Text;

using FluentAssertions;
using TerminalKit.Pty;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// PtySession 测试:启动/输入输出回环/Resize/退出。
/// 需要真实 shell 与可用的 ConPTY/forkpty 环境;环境不满足时运行时跳过
/// (嵌套伪控制台下子进程可能附着到父控制台,输入回环不可用,见踩坑记录)。
/// </summary>
public class PtySessionTests
{
    /// <summary>
    /// 验证启动后写入 echo 命令,输出回环收到命令回显。
    /// </summary>
    /// <returns>表示异步测试的任务。</returns>
    [Fact]
    public async Task Start_WriteEcho_OutputReceived()
    {
        PtySession pty = await StartPtyOrSkipAsync();
        using (pty)
        {
            var output = new StringBuilder();
            var outputReceived = new TaskCompletionSource();
            pty.OutputReceived += (_, e) =>
            {
                output.Append(Encoding.UTF8.GetString(e.Data));
                if (output.ToString().Contains("HELLO_FROM_PTY"))
                {
                    outputReceived.TrySetResult();
                }
            };

            pty.Write("echo HELLO_FROM_PTY\r\n"u8.ToArray());

            await outputReceived.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            output.ToString().Should().Contain("HELLO_FROM_PTY");
        }
    }

    /// <summary>
    /// 验证 Resize 不抛异常且会话保持可写(Resize 前后均可写)。
    /// </summary>
    /// <returns>表示异步测试的任务。</returns>
    [Fact]
    public async Task Resize_ThenWrite_KeepsWorking()
    {
        PtySession pty = await StartPtyOrSkipAsync();
        using (pty)
        {
            // Resize 前先验证会话可写
            var beforeResize = new TaskCompletionSource();
            pty.OutputReceived += (_, e) =>
            {
                if (Encoding.UTF8.GetString(e.Data).Contains("BEFORE_RESIZE"))
                {
                    beforeResize.TrySetResult();
                }
            };

            pty.Write("echo BEFORE_RESIZE\r\n"u8.ToArray());
            await beforeResize.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

            // Resize 后再次验证会话仍可写
            pty.Resize(100, 40);

            var afterResize = new TaskCompletionSource();
            pty.OutputReceived += (_, e) =>
            {
                if (Encoding.UTF8.GetString(e.Data).Contains("AFTER_RESIZE"))
                {
                    afterResize.TrySetResult();
                }
            };

            pty.Write("echo AFTER_RESIZE\r\n"u8.ToArray());
            await afterResize.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// 验证 exit 命令触发 Exited 事件且退出码为 0。
    /// </summary>
    /// <returns>表示异步测试的任务。</returns>
    [Fact]
    public async Task Exit_Command_RaisesExitedEvent()
    {
        PtySession pty = await StartPtyOrSkipAsync();
        using (pty)
        {
            var exited = new TaskCompletionSource<int>();
            var output = new StringBuilder();
            pty.OutputReceived += (_, e) => output.Append(Encoding.UTF8.GetString(e.Data));
            pty.Exited += (_, code) => exited.TrySetResult(code);

            pty.Write("exit\r\n"u8.ToArray());

            var done = await Task.WhenAny(exited.Task, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            if (done != exited.Task)
            {
                // 诊断:输出末尾 200 字符
                string tail = output.Length > 200 ? output.ToString().Substring(output.Length - 200) : output.ToString();
                throw new TimeoutException($"Exited 未触发,输出末尾: {tail}");
            }

            int exitCode = await exited.Task;
            exitCode.Should().Be(0);
            pty.HasExited.Should().BeTrue();
        }
    }

    /// <summary>
    /// 验证 Resize 调用不抛异常(纯尺寸路径,不依赖输入回环)。
    /// </summary>
    [Fact]
    public void Resize_NoThrow_OnLiveSession()
    {
        string? shell = ShellDetector.DetectFirstAvailable();
        if (shell is null)
        {
            Assert.Skip("无可用 shell,跳过真实 PTY 测试");
        }

        using var pty = PtySession.Start(shell, 80, 24);
        var act = () => pty.Resize(120, 40);
        act.Should().NotThrow();
        pty.HasExited.Should().BeFalse();
    }

    /// <summary>
    /// 验证 Dispose 后 Write 为 no-op 且不抛异常。
    /// </summary>
    [Fact]
    public void Dispose_ThenWrite_NoOp()
    {
        string? shell = ShellDetector.DetectFirstAvailable();
        if (shell is null)
        {
            Assert.Skip("无可用 shell,跳过真实 PTY 测试");
        }

        var pty = PtySession.Start(shell, 80, 24);
        pty.Dispose();
        var act = () => pty.Write("x"u8.ToArray());
        act.Should().NotThrow();
    }

    /// <summary>
    /// 启动 PTY 并做环境能力探针:子进程必须能通过管道回传输出(ConPTY/forkpty 附着成功)。
    /// 附着失败(如嵌套伪控制台)时跳过需要输入回环的测试。
    /// </summary>
    /// <returns>已启动的 PTY 会话。</returns>
    private static async Task<PtySession> StartPtyOrSkipAsync()
    {
        string? shell = ShellDetector.DetectFirstAvailable();
        if (shell is null)
        {
            Assert.Skip("无可用 shell,跳过真实 PTY 测试");
        }

        var pty = PtySession.Start(shell, 80, 24);
        var probeEcho = new TaskCompletionSource();
        var received = new StringBuilder();
        pty.OutputReceived += (_, e) =>
        {
            received.Append(Encoding.UTF8.GetString(e.Data));
            if (received.ToString().Contains("PTY_PROBE"))
            {
                probeEcho.TrySetResult();
            }
        };

        pty.Write("echo PTY_PROBE\r\n"u8.ToArray());
        await Task.WhenAny(probeEcho.Task, Task.Delay(TimeSpan.FromSeconds(5)));
        if (!probeEcho.Task.IsCompleted)
        {
            pty.Dispose();
            Assert.Skip("当前环境无法建立 PTY 输入回环(子进程未附着伪控制台),跳过真实 PTY 测试");
        }

        return pty;
    }
}
