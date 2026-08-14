// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using System.Text;
using TerminalKit.Abstractions;
using TerminalKit.Screen;
using TerminalKit.Theming;

namespace TerminalKit;

/// <summary>
/// 终端模拟器公共门面(xterm.js 模式):持有屏幕缓冲与 VT 处理器,
/// 对外提供数据写入、输入事件、尺寸管理与屏幕快照能力。
/// 不内置任何传输层,数据源由使用方通过 <see cref="Write(ReadOnlySpan{byte})"/> 接入。
/// </summary>
public sealed class Terminal : IDisposable
{
    private readonly object _sync = new();
    private readonly TerminalScreen _screen;
    private readonly BasicVtProcessor _processor;
    private bool _disposed;
    private TerminalSelectionRange? _selection;
    private TerminalHighlightSpan[] _searchSpans = Array.Empty<TerminalHighlightSpan>();
    private int _searchMatchCount;
    private int _currentSearchMatch = -1;

    /// <summary>
    /// 初始化 <see cref="Terminal"/> 的新实例。
    /// </summary>
    /// <param name="columns">初始列数。</param>
    /// <param name="rows">初始行数。</param>
    /// <param name="scrollbackLimit">主缓冲区回滚行数上限。</param>
    public Terminal(int columns = 80, int rows = 24, int scrollbackLimit = 10_000)
        : this(new TerminalOptions { Columns = columns, Rows = rows, ScrollbackLimit = scrollbackLimit })
    {
    }

    /// <summary>
    /// 使用显式选项初始化 <see cref="Terminal"/> 的新实例。
    /// </summary>
    /// <param name="options">终端选项。</param>
    public Terminal(TerminalOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        int columns = Math.Max(1, options.Columns);
        int rows = Math.Max(1, options.Rows);
        _screen = new TerminalScreen(columns, rows, options.ScrollbackLimit);
        _processor = (BasicVtProcessor)new DefaultVtProcessorFactory(
            managedOptions: new BasicVtProcessorOptions
            {
                SixelGraphicsEnabled = options.SixelGraphicsEnabled,
                ScrollOnEraseInDisplay = options.ScrollOnEraseInDisplay,
            }).Create(_screen, VtProcessorPreference.Managed);
        _processor.BellCallback = OnProcessorBell;
        _processor.ClipboardWriteCallback = OnProcessorClipboardWrite;
        _processor.ClipboardReadRequestCallback = OnProcessorClipboardReadRequest;
        _processor.TitleCallback = OnProcessorTitle;

        if (options.Theme is not null)
        {
            ApplyTheme(options.Theme);
        }
    }

    /// <summary>
    /// 终端内按键/IME/粘贴编码后的输出字节事件(由渲染宿主调用 <see cref="EmitData"/> 触发)。
    /// </summary>
    public event EventHandler<TerminalDataEventArgs>? DataReceived;

    /// <summary>
    /// 终端尺寸变化事件。
    /// </summary>
    public event EventHandler<TerminalResizeEventArgs>? SizeChanged;

    /// <summary>
    /// 铃响事件(BEL 控制字符或外部 <see cref="Bell"/> 调用触发)。
    /// </summary>
    public event EventHandler? BellReceived;

    /// <summary>
    /// 屏幕内容变化事件(每次 <see cref="Write(ReadOnlySpan{byte})"/> 解析完成后触发,
    /// 渲染宿主据此调度重绘)。
    /// </summary>
    public event EventHandler? ScreenChanged;

    /// <summary>
    /// 窗口标题变化事件(应用通过 OSC 0/1/2 设置)。
    /// </summary>
    public event EventHandler<TerminalTitleEventArgs>? TitleChanged;

    /// <summary>
    /// 获取当前列数。
    /// </summary>
    public int Columns => _screen.Columns;

    /// <summary>
    /// 获取当前行数。
    /// </summary>
    public int Rows => _screen.ViewportRows;

    /// <summary>
    /// 获取或设置视口滚动偏移(0 = 底部;上限 <see cref="MaxScrollOffset"/>,
    /// 供滚动条等宿主 UI 双向绑定)。
    /// </summary>
    public int ScrollOffset
    {
        get => _screen.ScrollOffset;
        set
        {
            if (_disposed)
            {
                return;
            }

            lock (_sync)
            {
                int clamped = Math.Clamp(value, 0, _screen.MaxScrollOffset);
                if (_screen.ScrollOffset == clamped)
                {
                    return;
                }

                _screen.ScrollOffset = clamped;
            }

            ScreenChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// 获取最大滚动偏移(回滚行数)。
    /// </summary>
    public int MaxScrollOffset => _screen.MaxScrollOffset;

    /// <summary>
    /// 获取当前主题快照。
    /// </summary>
    public TerminalTheme Theme => _screen.Theme;

    /// <summary>
    /// 获取当前光标样式(应用通过 DECSCUSR 设置,<see cref="TerminalCursorStyle"/>)。
    /// </summary>
    public TerminalCursorStyle CursorStyle =>
        _processor is ITerminalCursorStyleSource cursorStyleSource
            ? cursorStyleSource.CursorStyle
            : TerminalCursorStyle.Block;

    /// <summary>
    /// 获取当前光标是否闪烁(应用通过 DECSCUSR 设置)。
    /// </summary>
    public bool CursorBlinking =>
        _processor is ITerminalCursorStyleSource cursorStyleSource && cursorStyleSource.CursorBlinking;

    /// <summary>
    /// 获取或设置剪贴板读取注入(平台差异由使用方实现;未注入时控件尝试系统剪贴板)。
    /// </summary>
    public Func<Task<string?>>? ClipboardRead { get; set; }

    /// <summary>
    /// 获取或设置剪贴板写入注入(平台差异由使用方实现;未注入时控件尝试系统剪贴板)。
    /// </summary>
    public Func<string, Task>? ClipboardWrite { get; set; }

    /// <summary>
    /// 获取或设置当前选择范围(视口相对坐标,由渲染宿主在拖选期间维护)。
    /// </summary>
    public TerminalSelectionRange? SelectionRange
    {
        get => _selection;
        set => _selection = value?.Normalize();
    }

    /// <summary>
    /// 获取内部屏幕缓冲(供渲染宿主使用;访问需配合 <see cref="TerminalScreen.SyncRoot"/>)。
    /// </summary>
    internal TerminalScreen Screen => _screen;

    /// <summary>
    /// 获取内部 VT 处理器(供渲染宿主查询模式状态使用)。
    /// </summary>
    internal IVtProcessor Processor => _processor;

    /// <summary>
    /// 将原始字节流写入终端(线程安全,可从任意线程高频调用)。
    /// </summary>
    /// <param name="data">终端协议字节流。</param>
    public void Write(ReadOnlySpan<byte> data)
    {
        if (_disposed || data.IsEmpty)
        {
            return;
        }

        lock (_sync)
        {
            // 滚动查看历史时写入:先回到底部。处理器光标是视口内行号,
            // 滚动偏移(ScrollOffset>0)会使光标 absolute 位置漂移,
            // 导致新内容写入视口中间行(与上游备用屏切换归零行为一致)。
            if (_screen.ScrollOffset != 0)
            {
                _screen.ScrollOffset = 0;
            }

            _processor.Process(data);
        }

        ScreenChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 将文本按指定编码写入终端(默认 UTF-8,等价 xterm.js 的 terminal.write 字符串重载)。
    /// </summary>
    /// <param name="text">要写入的文本。</param>
    /// <param name="encoding">编码,默认 UTF-8。</param>
    public void Write(string text, Encoding? encoding = null)
    {
        if (_disposed || string.IsNullOrEmpty(text))
        {
            return;
        }

        Write((encoding ?? Encoding.UTF8).GetBytes(text));
    }

    /// <summary>
    /// 由渲染宿主调用:将键盘/IME/鼠标编码后的字节流出触发 <see cref="DataReceived"/>。
    /// 无 UI 宿主时(控制台使用)由调用线程直接触发。
    /// </summary>
    /// <param name="data">编码后的输出字节。</param>
    public void EmitData(byte[] data)
    {
        if (_disposed || data is null || data.Length == 0)
        {
            return;
        }

        DataReceived?.Invoke(this, new TerminalDataEventArgs(data));
    }

    /// <summary>
    /// 调整终端尺寸,立即更新 <see cref="Columns"/> 与 <see cref="Rows"/> 并触发 <see cref="SizeChanged"/>。
    /// </summary>
    /// <param name="columns">新列数(不小于 1)。</param>
    /// <param name="rows">新行数(不小于 1)。</param>
    public void Resize(int columns, int rows)
    {
        if (_disposed)
        {
            return;
        }

        columns = Math.Max(1, columns);
        rows = Math.Max(1, rows);

        lock (_sync)
        {
            if (columns == _screen.Columns && rows == _screen.ViewportRows)
            {
                return;
            }

            _processor.ResizeScreen(
                columns,
                rows,
                widthPx: 0,
                heightPx: 0,
                reflowOnResize: true);
        }

        SizeChanged?.Invoke(this, new TerminalResizeEventArgs(new TerminalSize(columns, rows)));
        ScreenChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 清除屏幕内容(视口清除,回滚保留)。
    /// </summary>
    public void Clear()
    {
        if (_disposed)
        {
            return;
        }

        Write("\x1b[2J\x1b[H"u8.ToArray());
    }

    /// <summary>
    /// 重置终端状态(模式/光标/字符集,不清除屏幕内容)。
    /// </summary>
    public void Reset()
    {
        if (_disposed)
        {
            return;
        }

        lock (_sync)
        {
            _processor.Reset();
        }

        ScreenChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 触发铃响(外部调用,与 BEL 控制字符同样触发 <see cref="BellReceived"/>)。
    /// </summary>
    public void Bell()
    {
        if (_disposed)
        {
            return;
        }

        BellReceived?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 应用新主题(调色板/默认前景背景/光标颜色),并触发 <see cref="ScreenChanged"/>。
    /// </summary>
    /// <param name="theme">新主题。</param>
    public void ApplyTheme(TerminalTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);

        if (_disposed)
        {
            return;
        }

        lock (_sync)
        {
            ((ITerminalThemeSink)_processor).ApplyTheme(theme);
        }

        ScreenChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 读取当前选择文本;无选择时返回 <see langword="null"/>。
    /// </summary>
    /// <returns>选择文本。</returns>
    public string? GetSelection()
    {
        if (_disposed || _selection is null)
        {
            return null;
        }

        lock (_sync)
        {
            return ((ITerminalSelectionExportSource)_processor).ReadSelection(_selection.Value);
        }
    }

    /// <summary>
    /// 清除当前选择。
    /// </summary>
    public void ClearSelection()
    {
        _selection = null;
    }

    /// <summary>
    /// 在回滚与视口中搜索文本,返回匹配数并高亮第一个匹配。
    /// </summary>
    /// <param name="query">搜索文本。</param>
    /// <param name="caseSensitive">是否区分大小写。</param>
    /// <param name="useRegex">是否按正则匹配。</param>
    /// <returns>匹配总数。</returns>
    public int Search(string query, bool caseSensitive = false, bool useRegex = false)
    {
        if (_disposed || string.IsNullOrEmpty(query))
        {
            ClearSearch();
            return 0;
        }

        lock (_sync)
        {
            List<TerminalHighlightSpan> matches = TerminalSearch.FindAll(_screen, query, caseSensitive, useRegex);
            _searchSpans = matches.ToArray();
            _searchMatchCount = matches.Count;
            _currentSearchMatch = _searchMatchCount > 0 ? 0 : -1;
            if (_currentSearchMatch >= 0)
            {
                MarkCurrentMatchSelected();
                EnsureCurrentMatchVisible();
            }
        }

        ScreenChanged?.Invoke(this, EventArgs.Empty);
        return _searchMatchCount;
    }

    /// <summary>
    /// 导航到下一个匹配。
    /// </summary>
    /// <returns>是否成功(存在匹配)。</returns>
    public bool SearchNext()
    {
        return NavigateSearch(1);
    }

    /// <summary>
    /// 导航到上一个匹配。
    /// </summary>
    /// <returns>是否成功(存在匹配)。</returns>
    public bool SearchPrevious()
    {
        return NavigateSearch(-1);
    }

    /// <summary>
    /// 清除搜索高亮。
    /// </summary>
    public void ClearSearch()
    {
        if (_disposed)
        {
            return;
        }

        lock (_sync)
        {
            if (_searchMatchCount == 0 && _searchSpans.Length == 0)
            {
                return;
            }

            _searchSpans = Array.Empty<TerminalHighlightSpan>();
            _searchMatchCount = 0;
            _currentSearchMatch = -1;
        }

        ScreenChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 获取当前搜索匹配(absolute 行坐标 span);无匹配时为 <see langword="null"/>。
    /// 供渲染宿主转换为视口坐标并绘制高亮。
    /// </summary>
    internal ReadOnlySpan<TerminalHighlightSpan> SearchSpans => _searchSpans;

    private bool NavigateSearch(int direction)
    {
        if (_disposed || _searchMatchCount == 0)
        {
            return false;
        }

        lock (_sync)
        {
            _currentSearchMatch = (_currentSearchMatch + direction + _searchMatchCount) % _searchMatchCount;
            MarkCurrentMatchSelected();
            EnsureCurrentMatchVisible();
        }

        ScreenChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void MarkCurrentMatchSelected()
    {
        for (int i = 0; i < _searchSpans.Length; i++)
        {
            TerminalHighlightSpan span = _searchSpans[i];
            _searchSpans[i] = new TerminalHighlightSpan(
                span.Row,
                span.StartColumn,
                span.EndColumn,
                i == _currentSearchMatch ? TerminalHighlightKind.SearchSelected : TerminalHighlightKind.SearchMatch);
        }
    }

    private void EnsureCurrentMatchVisible()
    {
        if (_currentSearchMatch < 0 || _currentSearchMatch >= _searchSpans.Length)
        {
            return;
        }

        int matchRow = _searchSpans[_currentSearchMatch].Row;
        int viewportTop = _screen.ViewportTopAbsoluteRow;
        int viewportBottom = viewportTop + _screen.ViewportRows - 1;
        if (matchRow < viewportTop || matchRow > viewportBottom)
        {
            // ScrollOffset 是"自底部向上滚动的行数":目标偏移使匹配行成为视口首行
            _screen.ScrollOffset = Math.Clamp(
                _screen.TotalRows - _screen.ViewportRows - matchRow,
                0,
                _screen.MaxScrollOffset);
        }
    }

    /// <summary>
    /// 获取视口文本(不含回滚)。
    /// </summary>
    /// <returns>视口文本。</returns>
    public string GetScreenText()
    {
        return GetScreenText(includeScrollback: false);
    }

    /// <summary>
    /// 获取屏幕文本,可选择是否包含回滚行。
    /// </summary>
    /// <param name="includeScrollback">是否包含主缓冲区回滚行。</param>
    /// <returns>屏幕文本。</returns>
    public string GetScreenText(bool includeScrollback)
    {
        if (_disposed)
        {
            return string.Empty;
        }

        lock (_sync)
        {
            int firstRow = includeScrollback ? 0 : _screen.ViewportTopAbsoluteRow;
            int rowCount = includeScrollback ? _screen.TotalRows : _screen.ViewportRows;

            var builder = new StringBuilder();
            for (int rowIndex = 0; rowIndex < rowCount; rowIndex++)
            {
                TerminalRow row = _screen.GetRow(firstRow + rowIndex);
                AppendRowText(builder, row);
                if (!row.WrapsToNext)
                {
                    builder.Append('\n');
                }
            }

            while (builder.Length > 0 && builder[^1] == '\n')
            {
                builder.Length--;
            }

            return builder.ToString();
        }
    }

    /// <summary>
    /// 释放终端资源。之后所有方法为 no-op,事件不再触发。
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _processor.BellCallback = null;
        _processor.Dispose();
    }

    private void OnProcessorBell()
    {
        BellReceived?.Invoke(this, EventArgs.Empty);
    }

    private void OnProcessorTitle(string title)
    {
        TitleChanged?.Invoke(this, new TerminalTitleEventArgs(title));
    }

    private TerminalClipboardWriteResult OnProcessorClipboardWrite(TerminalClipboardWrite write)
    {
        if (ClipboardWrite is null)
        {
            return TerminalClipboardWriteResult.Unsupported;
        }

        if (write.Contents.Count == 0)
        {
            _ = ClipboardWrite(string.Empty);
            return TerminalClipboardWriteResult.Success;
        }

        TerminalClipboardContent content = write.Contents[0];
        string text = content.MimeType == "text/plain"
            ? Encoding.UTF8.GetString(content.Data)
            : string.Empty;
        _ = ClipboardWrite(text);
        return TerminalClipboardWriteResult.Success;
    }

    private void OnProcessorClipboardReadRequest(TerminalClipboardLocation location)
    {
        _ = ReadClipboardAndRespondAsync(location);
    }

    private async Task ReadClipboardAndRespondAsync(TerminalClipboardLocation location)
    {
        if (ClipboardRead is null)
        {
            return;
        }

        string? text;
        try
        {
            text = await ClipboardRead();
        }
        catch (Exception)
        {
            return;
        }

        if (text is null)
        {
            return;
        }

        lock (_sync)
        {
            _processor.InjectClipboardResponse(text);
        }
    }

    private static void AppendRowText(StringBuilder builder, TerminalRow row)
    {
        foreach (TerminalCell cell in row.ReadOnlyCells)
        {
            if (!cell.HasContent)
            {
                continue;
            }

            builder.Append(cell.Grapheme ?? char.ConvertFromUtf32(cell.Codepoint));
        }
    }
}
