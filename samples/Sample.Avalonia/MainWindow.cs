// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using TerminalKit;
using TerminalKit.Abstractions;
using TerminalKit.Avalonia;
using TerminalKit.Pty;

namespace Sample.Avalonia;

/// <summary>
/// 主窗口:TerminalView 填充内容区,启动本地 shell 并接线
/// (pty 输出 → terminal;终端输入 → pty;尺寸变化 → pty.Resize)。
/// 子进程/ConPTY 异常退出(conhost 崩溃等)时自动重启 pty 并重置终端。
/// </summary>
public class MainWindow : Window
{
    private const int MaxPtyRestarts = 3;

    private readonly Terminal _terminal;
    private readonly TerminalView _terminalView;
    private readonly string _shellPath;
    private readonly string _shellName;
    private PtySession _pty;
    private int _restartCount;

    /// <summary>
    /// 初始化主窗口并启动本地 shell。
    /// </summary>
    public MainWindow()
    {
        string? shell = ShellDetector.DetectFirstAvailable()
            ?? throw new InvalidOperationException("未找到可用的 shell,请显式指定 shellPath。");
        _shellPath = shell;
        _shellName = Path.GetFileName(shell);

        _terminal = new Terminal(80, 24);
        _pty = StartPty(80, 24);
        _terminalView = new TerminalView { Terminal = _terminal };

        // OSC 52 剪贴板协议:桥接到控件系统剪贴板
        _terminal.ClipboardRead = _terminalView.ReadClipboardAsync;
        _terminal.ClipboardWrite = _terminalView.WriteClipboardAsync;

        // 数据流接线:pty → 终端;终端输入 → pty;尺寸 → pty
        _terminal.DataReceived += (_, e) => _pty.Write(e.Data);
        _terminal.SizeChanged += OnTerminalSizeChanged;
        _terminalView.TitleChanged += OnTerminalViewTitleChanged;

        // 右侧滚动条:绑定终端回滚偏移。
        // 方向映射:终端 ScrollOffset=0 表示底部(最新内容),滚动条 thumb 也应在底部,
        // 因此 Value = Maximum - ScrollOffset(双向一致,thumb 向上 = 查看更早内容)。
        var scrollBar = new ScrollBar
        {
            Orientation = Orientation.Vertical,
            Minimum = 0,
            Maximum = Math.Max(0, _terminal.MaxScrollOffset),
            Value = 0,
            ViewportSize = _terminal.Rows,
            SmallChange = 1,
            LargeChange = 3,
        };
        scrollBar.Scroll += (_, e) =>
        {
            _terminalView.ScrollOffset = (int)Math.Max(0, scrollBar.Maximum) - (int)e.NewValue;
        };
        _terminalView.ScrollChanged += (_, _) =>
        {
            scrollBar.Maximum = Math.Max(0, _terminal.MaxScrollOffset);
            scrollBar.ViewportSize = _terminal.Rows;
            scrollBar.Value = Math.Max(0, scrollBar.Maximum) - _terminal.ScrollOffset;
        };

        // 滚动条轨道颜色与终端背景一致(终端背景默认 #1E1E1E,非纯黑)。
        // Fluent 模板的轨道绑定 Control.Background,同时覆盖主题资源键(双保险)。
        var terminalBackgroundBrush = new SolidColorBrush(_terminalView.Background);
        scrollBar.Background = terminalBackgroundBrush;
        scrollBar.Resources["ScrollBarBackgroundBrush"] = terminalBackgroundBrush;
        scrollBar.Resources["ScrollBarTrackBrush"] = terminalBackgroundBrush;

        // 滚动条 overlay 交互:常态窄条(8px),鼠标悬停延迟 0.8s 后展开(14px),
        // 展开与收回动画均 0.8s。动画由 DispatcherTimer 逐帧驱动(不依赖 Transitions,
        // 时长精确可控)。
        const double CollapsedWidth = 8;
        const double ExpandedWidth = 14;
        const double HoverDelayMs = 800;
        const double AnimMs = 800;
        scrollBar.Width = CollapsedWidth;

        var hoverExpandTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(HoverDelayMs),
        };
        var animTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16),
        };
        double animFrom = CollapsedWidth;
        double animTo = CollapsedWidth;
        DateTime animStart = DateTime.UtcNow;

        void StopAnim()
        {
            animTimer.Stop();
            scrollBar.Width = animTo;
        }

        void StartAnim(double to)
        {
            animFrom = scrollBar.Width;
            animTo = to;
            animStart = DateTime.UtcNow;
            animTimer.Start();
        }

        animTimer.Tick += (_, _) =>
        {
            double t = (DateTime.UtcNow - animStart).TotalMilliseconds / AnimMs;
            if (t >= 1.0)
            {
                StopAnim();
            }
            else
            {
                scrollBar.Width = animFrom + ((animTo - animFrom) * t);
            }
        };
        hoverExpandTimer.Tick += (_, _) =>
        {
            hoverExpandTimer.Stop();
            StartAnim(ExpandedWidth);
        };
        scrollBar.PointerEntered += (_, _) => hoverExpandTimer.Start();
        scrollBar.PointerExited += (_, _) =>
        {
            hoverExpandTimer.Stop();
            StartAnim(CollapsedWidth);
        };
        Closed += (_, _) =>
        {
            hoverExpandTimer.Stop();
            animTimer.Stop();
        };

        // 搜索输入框(Ctrl+Shift+F 呼出)
        var searchBox = new TextBox
        {
            IsVisible = false,
            Width = 240,
            PlaceholderText = "搜索(Ctrl+Shift+F,Enter 下一个,Shift+Enter 上一个)",
        };
        searchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Return)
            {
                if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                {
                    _terminalView.SearchPrevious();
                }
                else
                {
                    _terminalView.SearchNext();
                }

                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                searchBox.IsVisible = false;
                _terminalView.ClearSearch();
                _terminalView.FocusTerminal();
                e.Handled = true;
            }
        };
        searchBox.TextChanged += (_, _) =>
        {
            _terminalView.Search(searchBox.Text ?? string.Empty);
        };

        var searchPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            IsVisible = false,
        };
        searchPanel.Children.Add(searchBox);
        var searchBarHost = new Border
        {
            Child = searchPanel,
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(4),
            IsVisible = false, // 初始隐藏,否则空 Border(4px padding)会渲染成右上角黑点
        };

        // Ctrl+Shift+F 呼出搜索
        _terminalView.AddHandler(
            KeyDownEvent,
            (_, e) =>
            {
                if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                {
                    searchBarHost.IsVisible = true;
                    searchBox.IsVisible = true;
                    searchBox.Focus();
                    e.Handled = true;
                }
            },
            RoutingStrategies.Tunnel,
            handledEventsToo: true);

        var overlay = new Grid();
        overlay.Children.Add(_terminalView);
        overlay.Children.Add(searchBarHost);
        Grid.SetRow(searchBarHost, 0);
        searchBarHost.HorizontalAlignment = HorizontalAlignment.Right;
        searchBarHost.VerticalAlignment = VerticalAlignment.Top;

        var root = new DockPanel();
        DockPanel.SetDock(scrollBar, Dock.Right);
        root.Children.Add(scrollBar);
        root.Children.Add(overlay);

        Content = root;
        Width = 800;
        Height = 600;
        Title = $"TerminalKit Sample — {_shellName} {_terminal.Columns}x{_terminal.Rows}";
        Closed += OnWindowClosed;
    }

    private PtySession StartPty(int columns, int rows)
    {
        var pty = PtySession.Start(_shellPath, columns, rows);
        pty.OutputReceived += (_, e) => _terminal.Write(e.Data);
        pty.Exited += OnPtyExited;
        return pty;
    }

    private void OnTerminalViewTitleChanged(object? sender, TerminalTitleEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.Title))
        {
            Title = $"TerminalKit Sample — {_shellName} {_terminal.Columns}x{_terminal.Rows} — {e.Title}";
        }
    }

    private void OnTerminalSizeChanged(object? sender, TerminalResizeEventArgs e)
    {
        _pty.Resize(e.Size.Columns, e.Size.Rows);
        Title = $"TerminalKit Sample — {_shellName} {e.Size.Columns}x{e.Size.Rows}";
    }

    private void OnPtyExited(object? sender, int exitCode)
    {
        // 子进程/ConPTY 异常退出(如 conhost 崩溃)时:恢复终端状态并自动重启 pty,
        // 避免画面永久卡在备用屏残留(Windows 24H2 ConPTY 已知 conhost 崩溃)。
        if (_restartCount >= MaxPtyRestarts)
        {
            _terminal.Reset();
            _terminal.Write(
                System.Text.Encoding.UTF8.GetBytes($"\r\n[连接已终止,退出码 {exitCode},已达到自动重启上限]\r\n"));
            return;
        }

        _restartCount++;
        Dispatcher.UIThread.Post(() =>
        {
            _terminal.Reset();
            try
            {
                _pty.Dispose();
                _pty = StartPty(_terminal.Columns, _terminal.Rows);
                _terminal.Write(
                    System.Text.Encoding.UTF8.GetBytes("\r\n[连接已重置,重新启动 shell]\r\n"));
            }
            catch (Exception ex)
            {
                _terminal.Write(
                    System.Text.Encoding.UTF8.GetBytes($"\r\n[重启失败:{ex.Message}]\r\n"));
            }
        });
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _terminal.SizeChanged -= OnTerminalSizeChanged;
        _terminal.Dispose();
        _pty.Dispose();
    }
}
