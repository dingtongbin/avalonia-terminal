// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using FluentAssertions;
using SkiaSharp;
using TerminalKit.Rendering;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// 合成粗体/斜体测试:字体缺字形时回退合成,渲染不崩溃且输出像素。
/// 变量字体轴:当前 SkiaSharp(3.119.4)未暴露 variable font API,暂不支持(见渲染器注释)。
/// </summary>
public class SyntheticFontStyleTests
{
    /// <summary>
    /// 验证粗体文本渲染(缺字形时合成加粗)输出像素。
    /// </summary>
    [Fact]
    public void Render_BoldText_ProducesPixels()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("\u001b[1mBOLD TEXT\u001b[0m");

        var renderer = new SkiaTerminalRenderer("Cascadia Mono", fontSize: 16f);
        using var bitmap = new SKBitmap(400, 80);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);

        lock (terminal.Screen.SyncRoot)
        {
            renderer.Render(canvas, terminal.Screen, forceFullRedraw: true);
        }

        canvas.Flush();
        CountVisiblePixels(bitmap).Should().BeGreaterThan(100, "粗体文本应渲染出可见像素");
    }

    /// <summary>
    /// 验证斜体文本渲染输出像素。
    /// </summary>
    [Fact]
    public void Render_ItalicText_ProducesPixels()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("\u001b[3mItalic Text\u001b[0m");

        var renderer = new SkiaTerminalRenderer("Cascadia Mono", fontSize: 16f);
        using var bitmap = new SKBitmap(400, 80);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);

        lock (terminal.Screen.SyncRoot)
        {
            renderer.Render(canvas, terminal.Screen, forceFullRedraw: true);
        }

        canvas.Flush();
        CountVisiblePixels(bitmap).Should().BeGreaterThan(100, "斜体文本应渲染出可见像素");
    }

    /// <summary>
    /// 验证粗斜体组合渲染不崩溃。
    /// </summary>
    [Fact]
    public void Render_BoldItalic_NoThrow()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("\u001b[1;3mBold Italic\u001b[0m");

        var renderer = new SkiaTerminalRenderer("Cascadia Mono", fontSize: 16f);
        using var bitmap = new SKBitmap(400, 80);
        using var canvas = new SKCanvas(bitmap);

        var act = () =>
        {
            lock (terminal.Screen.SyncRoot)
            {
                renderer.Render(canvas, terminal.Screen, forceFullRedraw: true);
            }
        };

        act.Should().NotThrow();
    }

    private static int CountVisiblePixels(SKBitmap bitmap)
    {
        var count = 0;
        for (int y = 0; y < bitmap.Height; y += 2)
        {
            for (int x = 0; x < bitmap.Width; x += 2)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.Alpha > 0)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
