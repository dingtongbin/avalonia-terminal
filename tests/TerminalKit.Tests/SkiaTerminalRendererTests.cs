// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using FluentAssertions;
using SkiaSharp;
using TerminalKit.Rendering;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// SkiaTerminalRenderer 冒烟测试:直接 Render(canvas, screen) 绕过 composition,
/// 验证完整渲染管线(字形缓存/整形/脏行)在真实画布上输出像素。
/// </summary>
public class SkiaTerminalRendererTests
{
    /// <summary>
    /// 验证写入文本后渲染输出包含非背景像素(文本可见)。
    /// </summary>
    [Fact]
    public void Render_WrittenText_ProducesVisiblePixels()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("\u001b[31mHello World\u001b[0m");

        var renderer = new SkiaTerminalRenderer("Cascadia Mono", fontSize: 16f);
        using var bitmap = new SKBitmap(640, 160);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);

        lock (terminal.Screen.SyncRoot)
        {
            renderer.Render(canvas, terminal.Screen, forceFullRedraw: true);
        }

        canvas.Flush();
        CountNonBackgroundPixels(bitmap).Should().BeGreaterThan(100, "渲染后的文本应产生可见像素");
    }

    /// <summary>
    /// 验证宽字符(CJK)与 SGR 背景色渲染不崩溃且输出像素。
    /// </summary>
    [Fact]
    public void Render_WideCharactersAndColors_ProducesPixels()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("\u001b[44m你好,世界\u001b[0m\r\ngjpqy");

        var renderer = new SkiaTerminalRenderer("Cascadia Mono", fontSize: 16f);
        using var bitmap = new SKBitmap(640, 160);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);

        lock (terminal.Screen.SyncRoot)
        {
            renderer.Render(canvas, terminal.Screen, forceFullRedraw: true);
        }

        canvas.Flush();
        CountNonBackgroundPixels(bitmap).Should().BeGreaterThan(500);
    }

    /// <summary>
    /// 验证渲染后脏行被清除(增量渲染不重复绘制)。
    /// </summary>
    [Fact]
    public void Render_ClearsDirtyRows()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("dirty test");

        var renderer = new SkiaTerminalRenderer("Cascadia Mono", fontSize: 16f);
        using var bitmap = new SKBitmap(640, 160);
        using var canvas = new SKCanvas(bitmap);

        lock (terminal.Screen.SyncRoot)
        {
            renderer.Render(canvas, terminal.Screen, forceFullRedraw: true);
            for (var row = 0; row < terminal.Screen.ViewportRows; row++)
            {
                terminal.Screen.GetViewportRow(row).IsDirty.Should().BeFalse($"视口行 {row} 渲染后应清脏");
            }
        }
    }

    private static int CountNonBackgroundPixels(SKBitmap bitmap)
    {
        var count = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.Red != 0 || pixel.Green != 0 || pixel.Blue != 0 || pixel.Alpha != 0)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
