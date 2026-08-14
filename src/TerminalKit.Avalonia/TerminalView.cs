// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using SkiaSharp;
using TerminalKit;
using TerminalKit.Avalonia.Input;
using TerminalKit.Avalonia.Rendering;
using TerminalKit.Rendering;
using TerminalKit.Screen;

namespace TerminalKit.Avalonia;

/// <summary>
/// 终端控件宿主:绑定 <see cref="Terminal"/> 后接管组合渲染与键盘/IME/鼠标输入,
/// 输入编码结果经 <see cref="Terminal.EmitData"/> 流出(xterm.js 模式,无会话服务依赖)。
/// </summary>
public class TerminalView : Control
{
    private static readonly TimeSpan CursorBlinkInterval = TimeSpan.FromMilliseconds(530);
    private static readonly TimeSpan ResizeDebounceInterval = TimeSpan.FromMilliseconds(75);
    private static readonly double PointsToPixels = 96d / 72d;

    private readonly TerminalInputAdapter _inputAdapter = new();
    private readonly MouseAdapter _mouseAdapter = new();
    private TerminalPresenter? _presenter;
    private SkiaTerminalRenderer? _renderer;
    private string? _rendererFontFamily;
    private bool _terminalEventsAttached;
    private DispatcherTimer? _cursorBlinkTimer;
    private DispatcherTimer? _resizeDebounceTimer;
    private double _pendingViewportWidth;
    private double _pendingViewportHeight;
    private bool _cursorBlinkPhase = true;
    private bool _isSelecting;
    private bool _isAttachedToVisualTree;
    private readonly SolidColorBrush _backgroundBrush = new(Colors.Transparent);
    private TerminalGridPosition _selectionAnchor;
    private TerminalGridPosition _selectionActive;
    private TerminalSelectionMode _selectionMode;
    private readonly TerminalImeClient _imeClient;
    private DispatcherTimer? _selectionAutoScrollTimer;
    private static readonly TimeSpan SelectionAutoScrollInterval = TimeSpan.FromMilliseconds(30);

    private enum TerminalSelectionMode
    {
        Character,
        Word,
        Line,
    }

    /// <summary>
    /// 标识 <see cref="Terminal"/> 依赖属性。
    /// </summary>
    public static readonly StyledProperty<Terminal?> TerminalProperty =
        AvaloniaProperty.Register<TerminalView, Terminal?>(nameof(Terminal));

    /// <summary>
    /// 标识 <see cref="FontFamily"/> 依赖属性。
    /// </summary>
    public static readonly StyledProperty<string> FontFamilyProperty =
        AvaloniaProperty.Register<TerminalView, string>(nameof(FontFamily), "Cascadia Mono");

    /// <summary>
    /// 标识 <see cref="FontSize"/> 依赖属性。
    /// </summary>
    public static readonly StyledProperty<double> FontSizeProperty =
        AvaloniaProperty.Register<TerminalView, double>(nameof(FontSize), 12d);

    /// <summary>
    /// 标识 <see cref="Foreground"/> 依赖属性。
    /// </summary>
    public static readonly StyledProperty<Color> ForegroundProperty =
        AvaloniaProperty.Register<TerminalView, Color>(nameof(Foreground), Color.FromArgb(0xFF, 0xD4, 0xD4, 0xD4));

    /// <summary>
    /// 标识 <see cref="Background"/> 依赖属性。
    /// </summary>
    public static readonly StyledProperty<Color> BackgroundProperty =
        AvaloniaProperty.Register<TerminalView, Color>(nameof(Background), Color.FromArgb(0xFF, 0x1E, 0x1E, 0x1E));

    /// <summary>
    /// 标识 <see cref="CursorColor"/> 依赖属性。
    /// </summary>
    public static readonly StyledProperty<Color> CursorColorProperty =
        AvaloniaProperty.Register<TerminalView, Color>(nameof(CursorColor), Colors.White);

    /// <summary>
    /// 标识 <see cref="SelectionColor"/> 依赖属性。
    /// </summary>
    public static readonly StyledProperty<Color> SelectionColorProperty =
        AvaloniaProperty.Register<TerminalView, Color>(nameof(SelectionColor), Color.FromArgb(0x80, 0x26, 0x4F, 0x78));

    /// <summary>
    /// 标识 <see cref="CursorBlink"/> 依赖属性。
    /// </summary>
    public static readonly StyledProperty<bool> CursorBlinkProperty =
        AvaloniaProperty.Register<TerminalView, bool>(nameof(CursorBlink), true);

    /// <summary>
    /// 标识 <see cref="AllowApplicationCursorStyle"/> 依赖属性。
    /// </summary>
    public static readonly StyledProperty<bool> AllowApplicationCursorStyleProperty =
        AvaloniaProperty.Register<TerminalView, bool>(nameof(AllowApplicationCursorStyle), true);

    /// <summary>
    /// 标识 <see cref="CursorStyle"/> 依赖属性。
    /// </summary>
    public static readonly StyledProperty<TerminalCursorStyle> CursorStyleProperty =
        AvaloniaProperty.Register<TerminalView, TerminalCursorStyle>(nameof(CursorStyle), TerminalCursorStyle.Block);

    /// <summary>
    /// 获取或设置绑定的终端内核(设置后接管渲染与输入)。
    /// </summary>
    public Terminal? Terminal
    {
        get => GetValue(TerminalProperty);
        set => SetValue(TerminalProperty, value);
    }

    /// <summary>
    /// 获取或设置字体族(默认 "Cascadia Mono",缺失时回退系统默认)。
    /// </summary>
    public string FontFamily
    {
        get => GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    /// <summary>
    /// 获取或设置字号(点,默认 12)。
    /// </summary>
    public double FontSize
    {
        get => GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    /// <summary>
    /// 获取或设置默认前景色。
    /// </summary>
    public Color Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>
    /// 获取或设置默认背景色。
    /// </summary>
    public Color Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>
    /// 获取或设置光标颜色。
    /// </summary>
    public Color CursorColor
    {
        get => GetValue(CursorColorProperty);
        set => SetValue(CursorColorProperty, value);
    }

    /// <summary>
    /// 获取或设置选择高亮颜色。
    /// </summary>
    public Color SelectionColor
    {
        get => GetValue(SelectionColorProperty);
        set => SetValue(SelectionColorProperty, value);
    }

    /// <summary>
    /// 获取或设置光标是否闪烁(默认 true)。
    /// </summary>
    public bool CursorBlink
    {
        get => GetValue(CursorBlinkProperty);
        set => SetValue(CursorBlinkProperty, value);
    }

    /// <summary>
    /// 获取或设置是否允许应用通过 DECSCUSR 覆盖光标样式与闪烁节奏(默认 true;
    /// 为 false 时用户配置的 <see cref="CursorStyle"/> 与 <see cref="CursorBlink"/> 优先)。
    /// </summary>
    public bool AllowApplicationCursorStyle
    {
        get => GetValue(AllowApplicationCursorStyleProperty);
        set => SetValue(AllowApplicationCursorStyleProperty, value);
    }

    /// <summary>
    /// 获取或设置光标样式(Block/Underline/Bar/BlockHollow)。
    /// </summary>
    public TerminalCursorStyle CursorStyle
    {
        get => GetValue(CursorStyleProperty);
        set => SetValue(CursorStyleProperty, value);
    }

    /// <summary>
    /// 窗口标题变化事件(应用通过 OSC 0/1/2 设置,宿主据此更新窗口标题)。
    /// </summary>
    public event EventHandler<TerminalTitleEventArgs>? TitleChanged;

    /// <summary>
    /// 滚动变化事件(视口偏移/内容变化,宿主滚动条据此同步)。
    /// </summary>
    public event EventHandler? ScrollChanged;

    /// <summary>
    /// 获取或设置视口滚动偏移(0 = 底部,双向绑定滚动条)。
    /// </summary>
    public int ScrollOffset
    {
        get => Terminal?.ScrollOffset ?? 0;
        set
        {
            if (Terminal is not null)
            {
                Terminal.ScrollOffset = value;
            }
        }
    }

    /// <summary>
    /// 获取最大滚动偏移(回滚行数)。
    /// </summary>
    public int MaxScrollOffset => Terminal?.MaxScrollOffset ?? 0;

    /// <summary>
    /// 获取内部渲染器(供测试与宿主高级使用)。
    /// </summary>
    internal SkiaTerminalRenderer? Renderer => _renderer;

    /// <summary>
    /// 初始化 <see cref="TerminalView"/> 的新实例。
    /// </summary>
    public TerminalView()
    {
        ClipToBounds = true;
        Focusable = true;
        DragDrop.SetAllowDrop(this, true);
        _imeClient = new TerminalImeClient(this, () => _renderer);
        AddHandler(TextInputMethodClientRequestedEvent, OnTextInputMethodClientRequested);
        AddHandler(KeyDownEvent, OnKeyDownTunnel, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyUpEvent, OnKeyUpTunnel, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(TextInputEvent, OnTextInputTunnel, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerPressedEvent, OnPointerPressedTunnel, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnPointerMovedTunnel, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnPointerReleasedTunnel, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerWheelChangedEvent, OnPointerWheelTunnel, RoutingStrategies.Tunnel, handledEventsToo: true);
        DragDrop.AddDropHandler(this, OnDropHandler);
    }

    static TerminalView()
    {
        TerminalProperty.Changed.AddClassHandler<TerminalView>((view, e) => view.OnTerminalChanged(e));
        FontFamilyProperty.Changed.AddClassHandler<TerminalView>((view, _) => view.OnAppearanceChanged());
        FontSizeProperty.Changed.AddClassHandler<TerminalView>((view, _) => view.OnAppearanceChanged());
        ForegroundProperty.Changed.AddClassHandler<TerminalView>((view, _) => view.OnAppearanceChanged());
        BackgroundProperty.Changed.AddClassHandler<TerminalView>((view, _) => view.OnAppearanceChanged());
        CursorColorProperty.Changed.AddClassHandler<TerminalView>((view, _) => view.OnAppearanceChanged());
        SelectionColorProperty.Changed.AddClassHandler<TerminalView>((view, _) => view.OnAppearanceChanged());
        CursorStyleProperty.Changed.AddClassHandler<TerminalView>((view, _) => view.OnCursorSettingsChanged());
        CursorBlinkProperty.Changed.AddClassHandler<TerminalView>((view, _) => view.OnCursorSettingsChanged());
        AllowApplicationCursorStyleProperty.Changed.AddClassHandler<TerminalView>((view, _) => view.OnCursorSettingsChanged());
    }

    /// <summary>
    /// 将文本按终端粘贴协议(含 bracketed paste 包装)写入终端输入。
    /// </summary>
    /// <param name="text">粘贴文本。</param>
    public void Paste(string text)
    {
        Terminal? terminal = Terminal;
        if (terminal is null || string.IsNullOrEmpty(text))
        {
            return;
        }

        if (terminal.Processor is ITerminalPasteSequenceEncoderSource pasteEncoder &&
            pasteEncoder.TryEncodePaste(text, terminal.Processor.BracketedPaste, out byte[] sequence))
        {
            terminal.EmitData(sequence);
            return;
        }

        terminal.EmitData(System.Text.Encoding.UTF8.GetBytes(text));
    }

    /// <summary>
    /// 在终端中搜索文本并高亮全部匹配(首个匹配被选中)。
    /// </summary>
    /// <param name="query">搜索文本。</param>
    /// <param name="caseSensitive">是否区分大小写。</param>
    /// <param name="useRegex">是否按正则匹配。</param>
    /// <returns>匹配总数。</returns>
    public int Search(string query, bool caseSensitive = false, bool useRegex = false)
    {
        return Terminal?.Search(query, caseSensitive, useRegex) ?? 0;
    }

    /// <summary>
    /// 导航到下一个匹配。
    /// </summary>
    /// <returns>是否成功。</returns>
    public bool SearchNext()
    {
        return Terminal?.SearchNext() ?? false;
    }

    /// <summary>
    /// 导航到上一个匹配。
    /// </summary>
    /// <returns>是否成功。</returns>
    public bool SearchPrevious()
    {
        return Terminal?.SearchPrevious() ?? false;
    }

    /// <summary>
    /// 清除搜索高亮。
    /// </summary>
    public void ClearSearch()
    {
        Terminal?.ClearSearch();
    }

    /// <summary>
    /// 复制当前选择到剪贴板(优先使用注入的 <see cref="Terminal.ClipboardWrite"/>,否则系统剪贴板)。
    /// </summary>
    public void CopySelection()
    {
        Terminal? terminal = Terminal;
        string? selection = terminal?.GetSelection();
        if (terminal is null || string.IsNullOrEmpty(selection))
        {
            return;
        }

        _ = WriteClipboardAsync(selection);
    }

    /// <summary>
    /// 读取剪贴板文本(优先使用注入的 <see cref="Terminal.ClipboardRead"/>,否则系统剪贴板)。
    /// </summary>
    /// <returns>剪贴板文本;不可用时为 <see langword="null"/>。</returns>
    public async Task<string?> ReadClipboardAsync()
    {
        Terminal? terminal = Terminal;
        Func<Task<string?>>? injectedRead = terminal?.ClipboardRead;
        if (injectedRead is not null &&
            !injectedRead.Equals((Func<Task<string?>>)ReadClipboardAsync))
        {
            // 宿主把本方法注入 Terminal.ClipboardRead(如 demo 的标准接线)时
            // 必须跳过委托,否则形成自身调自身的无限递归。
            return await injectedRead();
        }

        IClipboard? clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return null;
        }

        IAsyncDataTransfer? transfer = await clipboard.TryGetDataAsync();
        if (transfer is null)
        {
            return null;
        }

        try
        {
            return await transfer.TryGetTextAsync();
        }
        finally
        {
            (transfer as IDisposable)?.Dispose();
        }
    }

    /// <summary>
    /// 写入剪贴板文本(优先使用注入的 <see cref="Terminal.ClipboardWrite"/>,否则系统剪贴板)。
    /// </summary>
    /// <param name="text">要写入的文本。</param>
    /// <returns>表示异步操作的任务。</returns>
    public async Task WriteClipboardAsync(string text)
    {
        Terminal? terminal = Terminal;
        Func<string, Task>? injectedWrite = terminal?.ClipboardWrite;
        if (injectedWrite is not null &&
            !injectedWrite.Equals((Func<string, Task>)WriteClipboardAsync))
        {
            // 宿主把本方法注入 Terminal.ClipboardWrite(如 demo 的标准接线)时
            // 必须跳过委托,否则形成自身调自身的无限递归。
            await injectedWrite(text);
            return;
        }

        IClipboard? clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.CreateText(text));
        await clipboard.SetDataAsync(transfer);
    }

    /// <summary>
    /// 聚焦终端控件。
    /// </summary>
    public void FocusTerminal()
    {
        Focus();
    }

    /// <summary>
    /// 取消终端控件焦点。
    /// </summary>
    public void BlurTerminal()
    {
        if (!IsFocused)
        {
            return;
        }

        TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
    }

    private void OnTextInputMethodClientRequested(object? sender, TextInputMethodClientRequestedEventArgs e)
    {
        if (IsFocused)
        {
            e.Client = _imeClient;
        }
    }

    /// <summary>
    /// IME 组合文本变化后刷新渲染。
    /// </summary>
    internal void InvalidatePreedit()
    {
        _presenter?.Invalidate();
    }

    private void OnDropHandler(object? sender, DragEventArgs e)
    {
        Terminal? terminal = Terminal;
        if (terminal is null)
        {
            return;
        }

        var paths = new List<string>();
        if (e.DataTransfer.Items is { } items)
        {
            foreach (IDataTransferItem item in items)
            {
                if (item.TryGetFile() is { } file)
                {
                    paths.Add(file.Path?.LocalPath ?? file.Name);
                }
            }
        }

        if (paths.Count > 0)
        {
            Paste(TerminalFileDrop.BuildDropText(paths));
            e.Handled = true;
        }
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(_backgroundBrush, new Rect(Bounds.Size));
        base.Render(context);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttachedToVisualTree = true;
        EnsurePresenter();
        EnsureRenderState();
        UpdateCursorBlinkTimer();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttachedToVisualTree = false;
        UpdateCursorBlinkTimer(stop: true);
        DetachTerminalEvents();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_presenter is null)
        {
            EnsurePresenter();
        }

        base.ArrangeOverride(finalSize);
        _presenter?.NotifyResize(finalSize);
        ScheduleViewportResize(finalSize.Width, finalSize.Height);
        return finalSize;
    }

    private void OnTerminalChanged(AvaloniaPropertyChangedEventArgs e)
    {
        DetachTerminalEvents();
        EnsureRenderState();
        UpdateCursorBlinkTimer();
    }

    private void OnAppearanceChanged()
    {
        EnsureRenderState();
    }

    private void OnCursorSettingsChanged()
    {
        if (_renderer is null || Terminal is null)
        {
            return;
        }

        _cursorBlinkPhase = true;
        SyncRendererCursor();
        _presenter?.Invalidate();
    }

    private void EnsurePresenter()
    {
        if (_presenter is not null)
        {
            _presenter.IsHitTestVisible = true;
            _presenter.Opacity = Opacity;
            return;
        }

        var presenter = new TerminalPresenter
        {
            IsHitTestVisible = true,
            Opacity = Opacity,
        };
        // Opacity 继承自 Visual,直接作用于像素层(组合渲染宿主)
        ((ISetLogicalParent)presenter).SetParent(this);
        VisualChildren.Add(presenter);
        _presenter = presenter;
    }

    private void EnsureRenderState()
    {
        Terminal? terminal = Terminal;
        if (terminal is null)
        {
            return;
        }

        EnsurePresenter();

        float fontSizePx = (float)(FontSize * PointsToPixels);
        if (_renderer is null || _rendererFontFamily != FontFamily)
        {
            _renderer?.Dispose();
            var renderer = new SkiaTerminalRenderer(
                fontFamily: FontFamily,
                fontSize: fontSizePx);
            _renderer = renderer;
            _rendererFontFamily = FontFamily;
        }
        else if (Math.Abs(_renderer.FontSize - fontSizePx) > 0.01f)
        {
            _renderer.SetFontSize(fontSizePx);
        }

        AttachTerminalEvents();
        ApplyAppearance();
        _presenter?.SetRenderState(_renderer, terminal.Screen);
        _presenter?.NotifyResize(Bounds.Size);
        UpdateViewportSize(Bounds.Width, Bounds.Height);
        SyncRendererCursor();
        _presenter?.Invalidate(fullRedraw: true);
    }

    private void ApplyAppearance()
    {
        Terminal? terminal = Terminal;
        SkiaTerminalRenderer? renderer = _renderer;
        if (terminal is null || renderer is null)
        {
            return;
        }

        renderer.CursorColor = ToSkColor(CursorColor);
        renderer.CursorStyle = ConvertCursorStyle(CursorStyle);
        renderer.SelectionColor = ToSkColor(SelectionColor);

        // 控件自身背景与终端背景一致:组合渲染未覆盖的边缘区域
        // (cell 取整余量)不露出窗口背景色,消除"白边"
        _backgroundBrush.Color = Background;
        InvalidateVisual();

        terminal.ApplyTheme(
            terminal.Theme
                .WithDefaultForeground(ToArgb(Foreground))
                .WithDefaultBackground(ToArgb(Background))
                .WithCursorColor(ToArgb(CursorColor)));
    }

    private void AttachTerminalEvents()
    {
        Terminal? terminal = Terminal;
        if (terminal is null || _terminalEventsAttached)
        {
            return;
        }

        _terminalEventsAttached = true;
        terminal.ScreenChanged += OnTerminalScreenChanged;
        terminal.SizeChanged += OnTerminalSizeChanged;
        terminal.BellReceived += OnTerminalBellReceived;
        terminal.TitleChanged += OnTerminalTitleChanged;
    }

    private void DetachTerminalEvents()
    {
        Terminal? terminal = Terminal;
        if (terminal is null || !_terminalEventsAttached)
        {
            return;
        }

        _terminalEventsAttached = false;
        terminal.ScreenChanged -= OnTerminalScreenChanged;
        terminal.SizeChanged -= OnTerminalSizeChanged;
        terminal.BellReceived -= OnTerminalBellReceived;
        terminal.TitleChanged -= OnTerminalTitleChanged;
    }

    private bool _screenChangeQueued;

    private void OnTerminalScreenChanged(object? sender, EventArgs e)
    {
        // ScreenChanged 由数据写入线程(pty 读线程)触发;渲染器与控件操作必须
        // marshal 到 UI 线程,并在帧级合并高频输出(避免事件风暴逐块重绘)。
        if (_screenChangeQueued)
        {
            return;
        }

        _screenChangeQueued = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _screenChangeQueued = false;
                SyncRendererCursor();
                SyncSearchHighlights();
                _presenter?.Invalidate();
                ScrollChanged?.Invoke(this, EventArgs.Empty);
            });
    }

    private void OnTerminalSizeChanged(object? sender, Abstractions.TerminalResizeEventArgs e)
    {
        _presenter?.Invalidate(fullRedraw: true);
    }

    private void OnTerminalBellReceived(object? sender, EventArgs e)
    {
        // 无内置声音输出;宿主可订阅 Terminal.BellReceived 自行反馈
    }

    private void OnTerminalTitleChanged(object? sender, TerminalTitleEventArgs e)
    {
        TitleChanged?.Invoke(this, e);
    }

    private void SyncRendererCursor()
    {
        Terminal? terminal = Terminal;
        SkiaTerminalRenderer? renderer = _renderer;
        if (terminal is null || renderer is null)
        {
            return;
        }

        var processor = terminal.Processor;
        renderer.CursorColumn = processor.CursorCol;
        renderer.CursorRow = processor.CursorRow;

        // 样式优先级:应用 DECSCUSR(默认)或用户配置
        if (AllowApplicationCursorStyle && processor is ITerminalCursorStyleSource cursorStyleSource)
        {
            renderer.CursorStyle = ConvertCursorStyle(cursorStyleSource.CursorStyle);
        }
        else
        {
            renderer.CursorStyle = ConvertCursorStyle(CursorStyle);
        }

        // 可见性:DEC 25 可见性 × 焦点 × 闪烁相位
        bool appVisible = processor.CursorVisible;
        bool hasFocus = IsFocused;
        bool shouldBlink = CursorBlink && IsApplicationCursorBlinking(terminal) && hasFocus;
        renderer.CursorVisible = appVisible && hasFocus && (!shouldBlink || _cursorBlinkPhase);

        UpdateCursorBlinkTimer();
    }

    private void SyncSearchHighlights()
    {
        Terminal? terminal = Terminal;
        SkiaTerminalRenderer? renderer = _renderer;
        if (terminal is null || renderer is null)
        {
            return;
        }

        var spans = new List<TerminalHighlightSpan>();
        foreach (TerminalHighlightSpan span in terminal.SearchSpans)
        {
            int viewportRow = span.Row - terminal.Screen.ViewportTopAbsoluteRow;
            if (viewportRow < 0 || viewportRow >= terminal.Screen.ViewportRows)
            {
                continue;
            }

            spans.Add(new TerminalHighlightSpan(
                viewportRow,
                span.StartColumn,
                span.EndColumn,
                span.Kind));
        }

        renderer.SetHighlightSpans(CollectionsMarshal.AsSpan(spans));
    }

    private static bool IsApplicationCursorBlinking(Terminal terminal)
    {
        return terminal.CursorBlinking;
    }

    private void UpdateCursorBlinkTimer(bool stop = false)
    {
        Terminal? terminal = Terminal;
        bool shouldRun = !stop &&
                         terminal is not null &&
                         CursorBlink &&
                         IsApplicationCursorBlinking(terminal) &&
                         IsFocused &&
                         _isAttachedToVisualTree;
        if (!shouldRun)
        {
            if (_cursorBlinkTimer is not null && _cursorBlinkTimer.IsEnabled)
            {
                _cursorBlinkTimer.Stop();
            }

            _cursorBlinkTimer = null;
            _cursorBlinkPhase = true;
            return;
        }

        if (_cursorBlinkTimer is not null && _cursorBlinkTimer.IsEnabled)
        {
            return;
        }

        var timer = new DispatcherTimer
        {
            Interval = CursorBlinkInterval,
        };
        timer.Tick += OnCursorBlinkTick;
        _cursorBlinkTimer = timer;
        timer.Start();
    }

    private void OnCursorBlinkTick(object? sender, EventArgs e)
    {
        _cursorBlinkPhase = !_cursorBlinkPhase;
        SyncRendererCursor();
        _presenter?.Invalidate();
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _cursorBlinkPhase = true;
        SyncRendererCursor();
        _presenter?.Invalidate();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _cursorBlinkPhase = true;
        SyncRendererCursor();
        _presenter?.Invalidate();
    }

    private void UpdateViewportSize(double width, double height)
    {
        Terminal? terminal = Terminal;
        SkiaTerminalRenderer? renderer = _renderer;
        if (terminal is null || renderer is null || width <= 0 || height <= 0)
        {
            return;
        }

        int columns = Math.Max(1, (int)Math.Floor(width / renderer.CellWidth));
        int rows = Math.Max(1, (int)Math.Floor(height / renderer.CellHeight));
        if (columns != terminal.Columns || rows != terminal.Rows)
        {
            terminal.Resize(columns, rows);
        }
    }

    /// <summary>
    /// 布局变化后经 75ms 防抖调度终端 Resize(拖动窗口时合并高频布局事件,对齐上游
    /// WindowsPtyTransportResizeDebounceInterval 语义,避免每次布局立即触发
    /// ResizePseudoConsole + 全量重绘)。
    /// </summary>
    /// <param name="width">视口宽。</param>
    /// <param name="height">视口高。</param>
    private void ScheduleViewportResize(double width, double height)
    {
        _pendingViewportWidth = width;
        _pendingViewportHeight = height;

        if (_resizeDebounceTimer is null)
        {
            var timer = new DispatcherTimer
            {
                Interval = ResizeDebounceInterval,
            };
            timer.Tick += OnResizeDebounceTick;
            _resizeDebounceTimer = timer;
        }

        if (!_resizeDebounceTimer.IsEnabled)
        {
            _resizeDebounceTimer.Start();
        }
    }

    private void OnResizeDebounceTick(object? sender, EventArgs e)
    {
        _resizeDebounceTimer?.Stop();
        UpdateViewportSize(_pendingViewportWidth, _pendingViewportHeight);
    }

    private void OnKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        Terminal? terminal = Terminal;
        if (terminal is null)
        {
            return;
        }

        if (_inputAdapter.HandleKeyDown(e, terminal))
        {
            e.Handled = true;
        }
    }

    private void OnKeyUpTunnel(object? sender, KeyEventArgs e)
    {
        Terminal? terminal = Terminal;
        if (terminal is null)
        {
            return;
        }

        if (_inputAdapter.HandleKeyUp(e, terminal))
        {
            e.Handled = true;
        }
    }

    private void OnTextInputTunnel(object? sender, TextInputEventArgs e)
    {
        Terminal? terminal = Terminal;
        if (terminal is null || e.Handled)
        {
            return;
        }

        if (_inputAdapter.HandleTextInput(e, terminal))
        {
            e.Handled = true;
        }
    }

    private void OnPointerPressedTunnel(object? sender, PointerPressedEventArgs e)
    {
        Terminal? terminal = Terminal;
        if (terminal is null)
        {
            return;
        }

        PointerPointProperties properties = e.GetCurrentPoint(this).Properties;
        if (_mouseAdapter.HandlePointerEvent(
                TerminalPointerEventKind.Button,
                ToTerminalMouseButton(properties.PointerUpdateKind),
                TerminalInputAction.Press,
                e.GetPosition(this),
                e.KeyModifiers,
                terminal,
                _renderer!,
                _presenter))
        {
            e.Handled = true;
            return;
        }

        if (properties.IsLeftButtonPressed)
        {
            TerminalGridPosition pressed = CellFromPoint(e.GetPosition(this));
            Focus();

            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && terminal.SelectionRange is not null)
            {
                // Shift+点击:从现有选择对端扩展
                TerminalSelectionRange current = terminal.SelectionRange.Value;
                _selectionAnchor = new TerminalGridPosition(current.StartColumn, current.StartRow);
                _selectionActive = pressed;
                _selectionMode = TerminalSelectionMode.Character;
                _isSelecting = true;
                UpdateSelection(terminal);
                e.Handled = true;
                return;
            }

            if (e.ClickCount >= 3)
            {
                // 三击:行选择
                _selectionAnchor = new TerminalGridPosition(0, pressed.Row);
                _selectionActive = pressed;
                _selectionMode = TerminalSelectionMode.Line;
                _isSelecting = true;
                UpdateSelection(terminal);
                e.Handled = true;
                return;
            }

            if (e.ClickCount == 2)
            {
                // 双击:词选择
                _selectionAnchor = ExpandWordAnchor(terminal, pressed);
                _selectionActive = pressed;
                _selectionMode = TerminalSelectionMode.Word;
                _isSelecting = true;
                UpdateSelection(terminal);
                e.Handled = true;
                return;
            }

            _selectionAnchor = pressed;
            _selectionActive = pressed;
            _selectionMode = TerminalSelectionMode.Character;
            _isSelecting = true;
            terminal.ClearSelection();
            _renderer?.SetSelectionSpans(ReadOnlySpan<TerminalHighlightSpan>.Empty);
            e.Handled = true;
        }
    }

    private void OnPointerMovedTunnel(object? sender, PointerEventArgs e)
    {
        Terminal? terminal = Terminal;
        if (terminal is null)
        {
            return;
        }

        if (_isSelecting)
        {
            _selectionActive = CellFromPoint(e.GetPosition(this));
            UpdateSelection(terminal);
            UpdateSelectionAutoScroll(terminal, e.GetPosition(this));
            e.Handled = true;
            return;
        }

        if (_mouseAdapter.HandlePointerEvent(
                TerminalPointerEventKind.Move,
                TerminalMouseButton.None,
                TerminalInputAction.Press,
                e.GetPosition(this),
                e.KeyModifiers,
                terminal,
                _renderer!,
                _presenter))
        {
            e.Handled = true;
        }
    }

    private void OnPointerReleasedTunnel(object? sender, PointerReleasedEventArgs e)
    {
        Terminal? terminal = Terminal;
        if (terminal is null)
        {
            return;
        }

        if (_isSelecting)
        {
            StopSelectionAutoScroll();
            _isSelecting = false;
            if (terminal.GetSelection() is { Length: > 0 })
            {
                CopySelection();
            }

            e.Handled = true;
            return;
        }

        if (_mouseAdapter.HandlePointerEvent(
                TerminalPointerEventKind.Button,
                ToTerminalMouseButton(e.GetCurrentPoint(this).Properties.PointerUpdateKind),
                TerminalInputAction.Release,
                e.GetPosition(this),
                e.KeyModifiers,
                terminal,
                _renderer!,
                _presenter))
        {
            e.Handled = true;
        }
    }

    private void OnPointerWheelTunnel(object? sender, PointerWheelEventArgs e)
    {
        Terminal? terminal = Terminal;
        if (terminal is null)
        {
            return;
        }

        if (_mouseAdapter.HandlePointerWheel(e, terminal, _renderer!, _presenter))
        {
            e.Handled = true;
        }
    }

    private void UpdateSelection(Terminal terminal)
    {
        TerminalGridPosition anchor = _selectionAnchor;
        TerminalGridPosition active = _selectionActive;
        switch (_selectionMode)
        {
            case TerminalSelectionMode.Word:
                anchor = ExpandWordAnchor(terminal, anchor);
                active = ExpandWordEndAnchor(terminal, active);
                break;

            case TerminalSelectionMode.Line:
                anchor = new TerminalGridPosition(0, anchor.Row);
                active = new TerminalGridPosition(
                    Math.Max(0, terminal.Columns - 1),
                    active.Row);
                break;
        }

        var range = new TerminalSelectionRange(
            StartColumn: anchor.Column,
            StartRow: anchor.Row,
            EndColumn: active.Column,
            EndRow: active.Row);
        terminal.SelectionRange = range;
        ApplySelectionSpans(terminal, range.Normalize());
        _presenter?.Invalidate();
    }

    private static TerminalGridPosition ExpandWordAnchor(Terminal terminal, TerminalGridPosition position)
    {
        TerminalRow row = terminal.Screen.GetViewportRow(Math.Clamp(position.Row, 0, Math.Max(0, terminal.Screen.ViewportRows - 1)));
        (int start, _) = TerminalWordSelection.ExpandWord(row, position.Column);
        return new TerminalGridPosition(start, position.Row);
    }

    private static TerminalGridPosition ExpandWordEndAnchor(Terminal terminal, TerminalGridPosition position)
    {
        TerminalRow row = terminal.Screen.GetViewportRow(Math.Clamp(position.Row, 0, Math.Max(0, terminal.Screen.ViewportRows - 1)));
        (_, int end) = TerminalWordSelection.ExpandWord(row, position.Column);
        return new TerminalGridPosition(Math.Max(0, end - 1), position.Row);
    }

    /// <summary>
    /// 计算拖出视口时的自动滚动方向:指针在视口上方 -1,下方 +1,视口内 0。
    /// </summary>
    /// <param name="pointerY">指针 Y 坐标。</param>
    /// <param name="cellHeight">cell 高度。</param>
    /// <param name="viewportRows">视口行数。</param>
    /// <returns>滚动方向。</returns>
    internal static int ComputeAutoScrollDelta(double pointerY, double cellHeight, int viewportRows)
    {
        double rowF = pointerY / cellHeight;
        if (rowF < 0)
        {
            return -1;
        }

        if (rowF >= viewportRows)
        {
            return 1;
        }

        return 0;
    }

    private void UpdateSelectionAutoScroll(Terminal terminal, Point pointerPosition)
    {
        int deltaRows = ComputeAutoScrollDelta(
            pointerPosition.Y,
            _renderer!.CellHeight,
            terminal.Screen.ViewportRows);

        if (deltaRows == 0)
        {
            StopSelectionAutoScroll();
            return;
        }

        if (_selectionAutoScrollTimer is null)
        {
            var timer = new DispatcherTimer
            {
                Interval = SelectionAutoScrollInterval,
            };
            timer.Tick += (_, _) => OnSelectionAutoScrollTick(terminal, deltaRows);
            _selectionAutoScrollTimer = timer;
        }

        if (!_selectionAutoScrollTimer.IsEnabled)
        {
            _selectionAutoScrollTimer.Start();
        }
    }

    private void OnSelectionAutoScrollTick(Terminal terminal, int deltaRows)
    {
        lock (terminal.Screen.SyncRoot)
        {
            int newOffset = Math.Clamp(
                terminal.Screen.ScrollOffset + deltaRows,
                0,
                terminal.Screen.MaxScrollOffset);
            terminal.Screen.ScrollOffset = newOffset;
        }

        _selectionActive = _selectionActive with
        {
            Row = Math.Clamp(
                _selectionActive.Row + deltaRows,
                0,
                Math.Max(0, terminal.Screen.ViewportRows - 1)),
        };
        UpdateSelection(terminal);
        _presenter?.Invalidate();
    }

    private void StopSelectionAutoScroll()
    {
        if (_selectionAutoScrollTimer is not null && _selectionAutoScrollTimer.IsEnabled)
        {
            _selectionAutoScrollTimer.Stop();
        }
    }

    private void ApplySelectionSpans(Terminal terminal, in TerminalSelectionRange range)
    {
        if (_renderer is null)
        {
            return;
        }

        var spans = new List<TerminalHighlightSpan>(Math.Abs(range.EndRow - range.StartRow) + 1);
        int firstRow = Math.Min(range.StartRow, range.EndRow);
        int lastRow = Math.Max(range.StartRow, range.EndRow);
        for (int row = firstRow; row <= lastRow; row++)
        {
            int startColumn = row == range.StartRow ? range.StartColumn : 0;
            int endColumn = row == range.EndRow ? range.EndColumn : terminal.Columns - 1;
            spans.Add(new TerminalHighlightSpan(row, startColumn, endColumn, TerminalHighlightKind.Selection));
        }

        _renderer.SetSelectionSpans(CollectionsMarshal.AsSpan(spans));
    }

    private TerminalGridPosition CellFromPoint(Point point)
    {
        SkiaTerminalRenderer? renderer = _renderer;
        Terminal? terminal = Terminal;
        if (renderer is null || terminal is null)
        {
            return default;
        }

        int column = (int)Math.Floor(point.X / renderer.CellWidth);
        int row = (int)Math.Floor(point.Y / renderer.CellHeight);
        return new TerminalGridPosition(
            Math.Clamp(column, 0, Math.Max(0, terminal.Columns - 1)),
            Math.Clamp(row, 0, Math.Max(0, terminal.Rows - 1)));
    }

    private static CursorStyle ConvertCursorStyle(TerminalCursorStyle style)
    {
        return style switch
        {
            TerminalKit.TerminalCursorStyle.Underline => TerminalKit.Rendering.CursorStyle.Underline,
            TerminalKit.TerminalCursorStyle.Bar => TerminalKit.Rendering.CursorStyle.Bar,
            TerminalKit.TerminalCursorStyle.BlockHollow => TerminalKit.Rendering.CursorStyle.BlockHollow,
            _ => TerminalKit.Rendering.CursorStyle.Block,
        };
    }

    private static TerminalMouseButton ToTerminalMouseButton(PointerUpdateKind kind)
    {
        return kind switch
        {
            PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased => TerminalMouseButton.Left,
            PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased => TerminalMouseButton.Middle,
            PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => TerminalMouseButton.Right,
            _ => TerminalMouseButton.None,
        };
    }

    private static uint ToArgb(Color color)
    {
        return ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
    }

    private static SKColor ToSkColor(Color color)
    {
        return new SKColor(color.R, color.G, color.B, color.A);
    }
}
