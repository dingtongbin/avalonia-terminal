// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Runtime.InteropServices;

namespace TerminalKit.Pty;

/// <summary>
/// 扫描第一个可用 shell 完整路径。
/// </summary>
public static class ShellDetector
{
    /// <summary>
    /// 扫描第一个可用 shell 完整路径;无可用时返回 <see langword="null"/>。
    /// Windows 顺序:pwsh → powershell → cmd;Unix 顺序:bash → zsh → sh(经 PATH 与可执行性检查)。
    /// </summary>
    /// <returns>shell 完整路径;无可用 shell 时为 <see langword="null"/>。</returns>
    public static string? DetectFirstAvailable()
    {
        if (OperatingSystem.IsWindows())
        {
            return DetectWindowsShell();
        }

        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            return DetectUnixShell();
        }

        return null;
    }

    private static string? DetectWindowsShell()
    {
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string[] candidates =
        {
            Path.Combine(programFiles, "PowerShell", "7", "pwsh.exe"),
            Path.Combine(programFiles, "WindowsPowerShell", "5.1", "powershell.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
        };

        foreach (string candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string? DetectUnixShell()
    {
        string[] candidates = { "bash", "zsh", "sh" };
        string? pathValue = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathValue))
        {
            return null;
        }

        string[] pathEntries = pathValue.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (string shell in candidates)
        {
            string? resolved = FindExecutableInPath(shell, pathEntries);
            if (resolved is not null)
            {
                return resolved;
            }
        }

        return null;
    }

    private static string? FindExecutableInPath(string executable, string[] pathEntries)
    {
        foreach (string entry in pathEntries)
        {
            string candidate = Path.Combine(entry, executable);
            if (File.Exists(candidate) && IsExecutable(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool IsExecutable(string path)
    {
        if (OperatingSystem.IsMacOS())
        {
            return true;
        }

        // Linux:检查执行位(与 which 语义一致)
        try
        {
            var mode = File.GetUnixFileMode(path);
            const UnixFileMode anyExecute = UnixFileMode.UserExecute |
                                            UnixFileMode.GroupExecute |
                                            UnixFileMode.OtherExecute;
            return (mode & anyExecute) != 0;
        }
        catch (Exception) when (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            return false;
        }
    }
}
