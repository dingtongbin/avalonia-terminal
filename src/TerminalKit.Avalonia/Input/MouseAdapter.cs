// Copyright (c) Royal Apps. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for details.
// RoyalTerminal.Avalonia — Default terminal input adapter (mouse portion).
// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE

using Avalonia;
using Avalonia.Input;
using TerminalKit;
using TerminalKit.Avalonia.Rendering;
using TerminalKit.Rendering;

namespace TerminalKit.Avalonia.Input;

/// <summary>
/// 鼠标输入适配:滚轮(鼠标报告模式 → VT 编码;否则视口回滚)与按键/移动报告。
/// </summary>
public sealed class MouseAdapter
{
    /// <summary>
    /// 处理滚轮事件:终端启用鼠标报告时编码为 VT 字节,否则滚动视口回滚。
    /// </summary>
    /// <param name="e">滚轮事件。</param>
    /// <param name="terminal">终端内核。</param>
    /// <param name="renderer">渲染器(提供 cell 度量)。</param>
    /// <param name="presenter">渲染宿主(滚动后失效重绘)。</param>
    /// <returns>是否已消费该事件。</returns>
    public bool HandlePointerWheel(
        PointerWheelEventArgs e,
        Terminal terminal,
        SkiaTerminalRenderer renderer,
        TerminalPresenter? presenter)
    {
        TerminalPointerEvent pointerEvent = new(
            TerminalPointerEventKind.Scroll,
            X: e.GetPosition(presenter).X,
            Y: e.GetPosition(presenter).Y,
            Button: TerminalMouseButton.None,
            Action: TerminalInputAction.Press,
            Modifiers: ConvertTerminalModifiers(e.KeyModifiers),
            DeltaX: e.Delta.X,
            DeltaY: e.Delta.Y);

        if (TryEncodePointer(terminal, renderer, pointerEvent, out byte[] sequence))
        {
            terminal.EmitData(sequence);
            return true;
        }

        // 非报告模式:主缓冲区滚动视口;备用缓冲区不滚动
        if (terminal.Processor.AlternateScreen)
        {
            return false;
        }

        lock (terminal.Screen.SyncRoot)
        {
            // 滚轮向上(Delta.Y>0)→ 查看更早内容(ScrollOffset 增大)
            int delta = e.Delta.Y > 0 ? 3 : -3;
            int newOffset = Math.Clamp(
                terminal.Screen.ScrollOffset + delta,
                0,
                terminal.Screen.MaxScrollOffset);
            terminal.Screen.ScrollOffset = newOffset;
        }

        presenter?.Invalidate();
        return true;
    }

    /// <summary>
    /// 处理指针按键/移动事件(鼠标报告模式)。
    /// </summary>
    /// <param name="kind">事件类型。</param>
    /// <param name="button">鼠标按钮。</param>
    /// <param name="action">按下/释放。</param>
    /// <param name="position">指针位置(视口相对像素)。</param>
    /// <param name="keyModifiers">修饰键。</param>
    /// <param name="terminal">终端内核。</param>
    /// <param name="renderer">渲染器。</param>
    /// <param name="presenter">渲染宿主。</param>
    /// <returns>是否已消费该事件。</returns>
    public bool HandlePointerEvent(
        TerminalPointerEventKind kind,
        TerminalMouseButton button,
        TerminalInputAction action,
        Point position,
        KeyModifiers keyModifiers,
        Terminal terminal,
        SkiaTerminalRenderer renderer,
        TerminalPresenter? presenter)
    {
        TerminalPointerEvent pointerEvent = new(
            kind,
            X: position.X,
            Y: position.Y,
            Button: button,
            Action: action,
            Modifiers: ConvertTerminalModifiers(keyModifiers));

        if (TryEncodePointer(terminal, renderer, pointerEvent, out byte[] sequence))
        {
            terminal.EmitData(sequence);
            return true;
        }

        return false;
    }

    private static bool TryEncodePointer(
        Terminal terminal,
        SkiaTerminalRenderer renderer,
        in TerminalPointerEvent pointerEvent,
        out byte[] sequence)
    {
        sequence = Array.Empty<byte>();
        if (terminal.Processor is not ITerminalPointerSequenceEncoderSource encoder ||
            !encoder.TryEncodePointer(
                pointerEvent,
                new TerminalPointerEncodingContext(
                    ScreenWidthPx: Math.Max(1, (int)Math.Ceiling(renderer.CellWidth * terminal.Columns)),
                    ScreenHeightPx: Math.Max(1, (int)Math.Ceiling(renderer.CellHeight * terminal.Rows)),
                    CellWidthPx: Math.Max(1, (int)Math.Ceiling(renderer.CellWidth)),
                    CellHeightPx: Math.Max(1, (int)Math.Ceiling(renderer.CellHeight))),
                out sequence))
        {
            return false;
        }

        return sequence.Length > 0;
    }

    private static TerminalModifiers ConvertTerminalModifiers(KeyModifiers keyModifiers)
    {
        TerminalModifiers mods = TerminalModifiers.None;
        if (keyModifiers.HasFlag(KeyModifiers.Shift))
        {
            mods |= TerminalModifiers.Shift;
        }

        if (keyModifiers.HasFlag(KeyModifiers.Control))
        {
            mods |= TerminalModifiers.Control;
        }

        if (keyModifiers.HasFlag(KeyModifiers.Alt))
        {
            mods |= TerminalModifiers.Alt;
        }

        if (keyModifiers.HasFlag(KeyModifiers.Meta))
        {
            mods |= TerminalModifiers.Meta;
        }

        return mods;
    }
}
