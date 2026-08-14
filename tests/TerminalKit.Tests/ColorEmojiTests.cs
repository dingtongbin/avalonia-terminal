// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using FluentAssertions;
using SkiaSharp;
using TerminalKit.Rendering;
using TerminalKit.Text;

using Xunit;

namespace TerminalKit.Tests;

/// <summary>
/// 彩色 emoji 渲染测试:字形经字体回退选择彩色字体(如 Segoe UI Emoji),
/// 渲染输出应包含彩色像素(非纯单色)。
/// </summary>
public class ColorEmojiTests
{
    /// <summary>
    /// 验证 emoji 渲染到画布后产生彩色像素(系统有彩色 emoji 字体时)。
    /// </summary>
    [Fact]
    public void Render_Emoji_ProducesColorPixels()
    {
        using var terminal = new Terminal(40, 10);
        terminal.Write("😀 🚀 ❤️");

        var renderer = new SkiaTerminalRenderer("Cascadia Mono", fontSize: 24f);
        using var bitmap = new SKBitmap(400, 60);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);

        lock (terminal.Screen.SyncRoot)
        {
            renderer.Render(canvas, terminal.Screen, forceFullRedraw: true);
        }

        canvas.Flush();
        int colorPixels = 0;
        for (int y = 0; y < bitmap.Height; y += 2)
        {
            for (int x = 0; x < bitmap.Width; x += 2)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.Alpha > 0 &&
                    (pixel.Red != pixel.Green || pixel.Green != pixel.Blue))
                {
                    colorPixels++;
                }
            }
        }

        colorPixels.Should().BeGreaterThan(0, "彩色 emoji 字形应渲染出非单色像素(依赖系统 emoji 字体)");
    }

    /// <summary>
    /// 验证字体解析器对 emoji 呈现字符选择回退字体。
    /// </summary>
    [Fact]
    public void Resolver_PrefersEmojiPresentation()
    {
        using var typeface = SKTypeface.FromFamilyName("Cascadia Mono") ?? SKTypeface.Default;
        var resolver = new TerminalFontResolver();
        var resolution = resolver.ResolveTypeface(typeface, "😀");

        // 😀 U+1F600 是默认 emoji 呈现字符,应走回退(emoji 字体)
        resolution.Should().NotBeNull();
        resolution.UsedFallback.Should().BeTrue("emoji 应回退到彩色字体");
        resolution.Typeface.FamilyName.Should().ContainAny(
            "Emoji", "Color", "Segoe UI Emoji", "Noto Color Emoji", "Apple Color Emoji");
        resolver.Dispose();
    }
}
