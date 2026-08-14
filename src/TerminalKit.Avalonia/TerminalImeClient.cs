// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using Avalonia;
using Avalonia.Input.TextInput;
using TerminalKit.Rendering;

namespace TerminalKit.Avalonia;

/// <summary>
/// 终端 IME 输入法客户端:把组合中(预编辑)文本转发给渲染器内联绘制。
/// </summary>
internal sealed class TerminalImeClient : TextInputMethodClient
{
    private readonly TerminalView _view;
    private readonly Func<SkiaTerminalRenderer?> _rendererAccessor;

    /// <summary>
    /// 初始化 <see cref="TerminalImeClient"/> 的新实例。
    /// </summary>
    /// <param name="view">宿主控件。</param>
    /// <param name="rendererAccessor">渲染器访问器。</param>
    public TerminalImeClient(TerminalView view, Func<SkiaTerminalRenderer?> rendererAccessor)
    {
        _view = view;
        _rendererAccessor = rendererAccessor;
    }

    /// <inheritdoc />
    public override Visual TextViewVisual => _view;

    /// <inheritdoc />
    public override bool SupportsPreedit => true;

    /// <inheritdoc />
    public override bool SupportsSurroundingText => false;

    /// <inheritdoc />
    public override string SurroundingText => string.Empty;

    /// <inheritdoc />
    public override Rect CursorRectangle
    {
        get
        {
            SkiaTerminalRenderer? renderer = _rendererAccessor();
            if (renderer is null || _view.Terminal is null)
            {
                return default;
            }

            return new Rect(
                renderer.CursorColumn * renderer.CellWidth,
                renderer.CursorRow * renderer.CellHeight,
                renderer.CellWidth,
                renderer.CellHeight);
        }
    }

    /// <inheritdoc />
    public override TextSelection Selection
    {
        get => new TextSelection(0, 0);
        set
        {
        }
    }

    /// <inheritdoc />
    public override void SetPreeditText(string? preeditText, int? cursorStart = null)
    {
        base.SetPreeditText(preeditText, cursorStart);
        ApplyPreedit(preeditText);
    }

    /// <inheritdoc />
    public override void SetPreeditText(string? preeditText)
    {
        base.SetPreeditText(preeditText);
        ApplyPreedit(preeditText);
    }

    private void ApplyPreedit(string? preeditText)
    {
        SkiaTerminalRenderer? renderer = _rendererAccessor();
        if (renderer is null)
        {
            return;
        }

        renderer.PreeditText = preeditText ?? string.Empty;
        _view.InvalidatePreedit();
    }
}
