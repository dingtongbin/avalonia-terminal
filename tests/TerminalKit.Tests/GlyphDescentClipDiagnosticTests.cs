// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

using FluentAssertions;
using SkiaSharp;

using Xunit;

// 迁移自 AceShell 测试(Apache-2.0, Copyright (c) AceShell Contributors),见 NOTICE
namespace TerminalKit.Tests;

/// <summary>
/// 诊断:字形下伸(g/j 底部弯钩)与行级 clip 边界的关系。
/// 复现现象:输入时某些行文字底部(如 g/j 下伸)被背景色遮挡——
/// 疑似行级 clip(CreateRowClip)下边界不足,字形实际轮廓超出 cellHeight + overflow 被裁剪。
/// 本测试量化 Cascadia Mono 12pt 的度量并渲染实测字形像素底部。
/// </summary>
public class GlyphDescentClipDiagnosticTests
{
    private readonly ITestOutputHelper _output;

    /// <summary>
    /// 初始化诊断测试。
    /// </summary>
    /// <param name="output">测试输出。</param>
    public GlyphDescentClipDiagnosticTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>
    /// 验证渲染后的字形(g)实际像素底部是否超出行级 clip 下边界。
    /// </summary>
    [Fact]
    public void RenderedGlyphBottom_DoesNotExceedRowClipBoundary()
    {
        using var typeface = SKTypeface.FromFamilyName("Cascadia Mono");
        if (typeface is null)
        {
            // 诊断目标字体缺失(如 Linux 未安装 fonts-cascadia-code)时跳过,
            // 避免 fallback 字体度量差异导致断言误报。
            Assert.Skip("Cascadia Mono 不可用,跳过字形下伸诊断");
        }

        _output.WriteLine($"typeface: {typeface.FamilyName}");

        const float fontSize = 16f; // 12pt × 96/72 = 16px(TerminalControl 实际传给渲染器的字号)

        // 多字体探测:不同字体的下伸(g/j 底部)与行级 clip 边界的关系
        string[] fontFamilies = { "Cascadia Mono", "Consolas", "Sarasa Mono SC", "Sarasa Term SC", "Microsoft YaHei UI", "Segoe UI" };
        foreach (var family in fontFamilies)
        {
            using var probeTypeface = SKTypeface.FromFamilyName(family);
            if (probeTypeface is null)
            {
                continue;
            }

            using var probeFont = new SKFont(probeTypeface, fontSize);
            var probeMetrics = probeFont.Metrics;
            float probeTextHeight = probeMetrics.Descent - probeMetrics.Ascent;
            float probeCellHeight = MathF.Max(1f, MathF.Ceiling(probeTextHeight + probeMetrics.Leading)); // VTE PANGO_PIXELS_CEIL 语义
            float probeTopInset = Math.Max(0f, (probeCellHeight - probeTextHeight) * 0.5f);
            float probeBaseline = probeTopInset - probeMetrics.Ascent;
            float probeClipBottom = probeCellHeight + MathF.Max(1f, probeCellHeight * 0.1f);
            float probeGBottom = RenderGlyphBottom(probeFont, "g", probeCellHeight, probeBaseline);
            float probeJBottom = RenderGlyphBottom(probeFont, "j", probeCellHeight, probeBaseline);
            _output.WriteLine(
                $"font={probeTypeface.FamilyName} textH={probeTextHeight:F2} cellH={probeCellHeight:F2} " +
                $"g底={probeGBottom:F1} j底={probeJBottom:F1} clip下界={probeClipBottom:F2} " +
                $"g超界={probeGBottom - probeClipBottom:+0.0;-0.0} j超界={probeJBottom - probeClipBottom:+0.0;-0.0}");
        }

        using var font = new SKFont(typeface, fontSize);
        var metrics = font.Metrics;

        // 与 SkiaTerminalRenderer.MeasureCellSize / ComputeBaseline 相同的计算
        float textHeight = metrics.Descent - metrics.Ascent;
        float cellHeight = MathF.Max(
            1f,
            MathF.Ceiling(textHeight + metrics.Leading)); // VTE PANGO_PIXELS_CEIL 语义
        float topInset = Math.Max(0f, (cellHeight - textHeight) * 0.5f);
        float baseline = topInset - metrics.Ascent;
        float clipBottom = cellHeight + MathF.Max(1f, cellHeight * 0.1f); // CreateRowClip 下边界(相对行顶)

        // 渲染 "g" 到行高画布,实测字形像素底部
        float glyphBottomPx = RenderGlyphBottom(font, "g", cellHeight, baseline);

        // 诊断输出
        var message = $"metrics: Ascent={metrics.Ascent:F2} Descent={metrics.Descent:F2} Leading={metrics.Leading:F2} " +
            $"textHeight={textHeight:F2} cellHeight={cellHeight:F2} baseline={baseline:F2} " +
            $"clipBottom={clipBottom:F2} glyphBottomPx={glyphBottomPx:F2} " +
            $"超界={glyphBottomPx - clipBottom:F2}px";
        _output.WriteLine(message);

        // 断言:字形像素底部不得超出行级 clip 下边界(超出即被裁剪,表现为底部被背景遮挡)
        glyphBottomPx.Should().BeLessThanOrEqualTo(clipBottom + 0.01f, message);
    }

    /// <summary>
    /// 渲染字符到单行画布,返回字形像素的实际底部(y 坐标,相对行顶)。
    /// </summary>
    /// <param name="font">字体。</param>
    /// <param name="text">字符。</param>
    /// <param name="cellHeight">行高。</param>
    /// <param name="baseline">基线位置(相对行顶)。</param>
    /// <returns>字形像素底部 y(无内容返回 0)。</returns>
    private static float RenderGlyphBottom(SKFont font, string text, float cellHeight, float baseline)
    {
        int height = Math.Max(4, (int)Math.Ceiling(cellHeight) + 8);
        int width = 32;
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawText(text, 0, baseline, SKTextAlign.Left, font, paint);
        canvas.Flush();

        // 从下往上找第一个非透明像素行
        for (var y = height - 1; y >= 0; y--)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.Alpha > 8)
                {
                    return y;
                }
            }
        }

        return 0;
    }
}
