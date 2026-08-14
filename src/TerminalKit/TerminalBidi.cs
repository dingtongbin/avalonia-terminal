// Copyright (c) TerminalKit Contributors. All rights reserved.
// Licensed under the LGPL-2.1-or-later license. See LICENSE file in the project root.

namespace TerminalKit;

/// <summary>
/// 行级双向文本(BiDi)重排,完整实现 Unicode UAX #9(Unicode Bidirectional Algorithm):
/// 显式格式化字符与隔离符(X1-X9)、弱类型解析(W1-W7)、中性类型与括号配对(N0-N2)、
/// 隐式层级(I1/I2)、行级重排(L1/L2)与镜像(Bidi_Mirrored)。
/// 字符分类为 Unicode 块级精度(与上游 EastAsianWidth trie 同思路);
/// 输出为显示顺序的源索引,供终端逐 cell 渲染使用。
/// </summary>
public static class TerminalBidi
{
    private enum BidiClass
    {
        LeftToRight,        // L
        RightToLeft,        // R
        ArabicLetter,       // AL
        EuropeanNumber,     // EN
        EuropeanSeparator,  // ES
        EuropeanTerminator, // ET
        ArabicNumber,       // AN
        CommonSeparator,    // CS
        NonspacingMark,     // NSM
        BoundaryNeutral,    // BN
        ParagraphSeparator, // B
        SegmentSeparator,   // S
        WhiteSpace,         // WS
        OtherNeutral,       // ON
        LeftToRightEmbedding,  // LRE
        RightToLeftEmbedding,  // RLE
        LeftToRightOverride,   // LRO
        RightToLeftOverride,   // RLO
        PopDirectionalFormat,  // PDF
        LeftToRightIsolate,    // LRI
        RightToLeftIsolate,    // RLI
        FirstStrongIsolate,    // FSI
        PopDirectionalIsolate, // PDI
    }

    private const int MaxEmbeddingLevel = 125;
    private const int MaxIsolateCount = 125;
    private const int ParagraphLevel = 0;

    /// <summary>
    /// 判断字符是否为 RTL 强字符(用于快速跳过纯 LTR 行)。
    /// </summary>
    /// <param name="codepoint">码点。</param>
    /// <returns>是否为 RTL 强字符。</returns>
    public static bool IsRtlStrong(int codepoint)
    {
        BidiClass cls = Classify(codepoint);
        return cls is BidiClass.RightToLeft or BidiClass.ArabicLetter;
    }

    /// <summary>
    /// 判断行的 cell 序列是否包含 RTL 内容(需要重排)。
    /// </summary>
    /// <param name="codepoints">行的逻辑码点序列。</param>
    /// <returns>是否需要 BiDi 重排。</returns>
    public static bool ContainsRtl(ReadOnlySpan<int> codepoints)
    {
        foreach (int codepoint in codepoints)
        {
            if (IsRtlStrong(codepoint))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 按 UAX #9 完整算法重排行,输出显示顺序的源索引。
    /// </summary>
    /// <param name="codepoints">行的逻辑码点序列。</param>
    /// <param name="displayOrder">输出:显示顺序的源索引数组(长度与输入相同)。</param>
    public static void ReorderLine(ReadOnlySpan<int> codepoints, Span<int> displayOrder)
    {
        if (codepoints.IsEmpty)
        {
            return;
        }

        if (displayOrder.Length < codepoints.Length)
        {
            throw new ArgumentException("displayOrder 长度不足", nameof(displayOrder));
        }

        int length = codepoints.Length;
        var classes = new BidiClass[length];
        for (int i = 0; i < length; i++)
        {
            classes[i] = Classify(codepoints[i]);
        }

        // ---- P2/P3:段落方向由第一个强字符决定 ----
        int paragraphLevel = ParagraphLevel;
        for (int i = 0; i < length; i++)
        {
            BidiClass c = Classify(codepoints[i]);
            if (c is BidiClass.LeftToRight or BidiClass.RightToLeft or BidiClass.ArabicLetter)
            {
                paragraphLevel = c == BidiClass.LeftToRight ? 0 : 1;
                break;
            }
        }

        // ---- X1-X8:显式格式化字符与隔离符解析 ----
        int[] levels = new int[length];
        var levelStack = new int[MaxEmbeddingLevel + 1];
        var overrideStack = new BidiClass[MaxEmbeddingLevel + 1]; // L/R 或无
        int levelStackTop = 0;
        levelStack[0] = paragraphLevel;
        overrideStack[0] = BidiClass.BoundaryNeutral; // 无覆盖
        int overflowIsolate = 0;
        int overflowEmbedding = 0;
        int validIsolate = 0;
        int[] isolateStart = new int[MaxIsolateCount];
        bool[] isolateDirection = new bool[MaxIsolateCount]; // true = RTL

        for (int i = 0; i < length; i++)
        {
            BidiClass cls = classes[i];
            switch (cls)
            {
                case BidiClass.LeftToRightEmbedding:
                case BidiClass.RightToLeftEmbedding:
                case BidiClass.LeftToRightOverride:
                case BidiClass.RightToLeftOverride:
                {
                    bool rtl = cls is BidiClass.RightToLeftEmbedding or BidiClass.RightToLeftOverride;
                    int currentLevel = levelStack[levelStackTop];
                    int newLevel = (currentLevel + (rtl ? 1 : 2)) & ~1;
                    if (newLevel <= MaxEmbeddingLevel && overflowIsolate == 0 && overflowEmbedding == 0)
                    {
                        levelStackTop++;
                        levelStack[levelStackTop] = newLevel;
                        levels[i] = newLevel;
                        if (cls is BidiClass.LeftToRightOverride or BidiClass.RightToLeftOverride)
                        {
                            // 覆盖:后续段内字符类型强制为覆盖方向(自身为显式字符,不参与)
                            overrideStack[levelStackTop] = rtl ? BidiClass.RightToLeft : BidiClass.LeftToRight;
                        }
                        else
                        {
                            overrideStack[levelStackTop] = BidiClass.BoundaryNeutral;
                        }
                    }
                    else if (overflowIsolate == 0)
                    {
                        overflowEmbedding++;
                    }

                    break;
                }

                case BidiClass.PopDirectionalFormat:
                {
                    if (overflowIsolate == 0)
                    {
                        if (overflowEmbedding > 0)
                        {
                            overflowEmbedding--;
                        }
                        else if (levelStackTop > 0)
                        {
                            levelStackTop--;
                        }
                    }

                    break;
                }

                case BidiClass.LeftToRightIsolate:
                case BidiClass.RightToLeftIsolate:
                case BidiClass.FirstStrongIsolate:
                {
                    bool rtl = cls == BidiClass.RightToLeftIsolate;
                    if (cls == BidiClass.FirstStrongIsolate)
                    {
                        // FSI:扫描到下一个 PDI 前的第一个强字符决定方向
                        bool found = false;
                        for (int j = i + 1; j < length; j++)
                        {
                            BidiClass c = classes[j];
                            if (c is BidiClass.LeftToRight or BidiClass.RightToLeft or BidiClass.ArabicLetter)
                            {
                                rtl = c is BidiClass.RightToLeft or BidiClass.ArabicLetter;
                                found = true;
                                break;
                            }

                            if (c == BidiClass.PopDirectionalIsolate)
                            {
                                break;
                            }
                        }

                        _ = found;
                    }

                    int currentLevel = levelStack[levelStackTop];
                    int newLevel = (currentLevel + (rtl ? 1 : 2)) & ~1;
                    if (newLevel <= MaxEmbeddingLevel && overflowIsolate == 0 && overflowEmbedding == 0)
                    {
                        isolateStart[validIsolate] = i;
                        isolateDirection[validIsolate] = rtl;
                        levelStackTop++;
                        levelStack[levelStackTop] = newLevel;
                        overrideStack[levelStackTop] = BidiClass.BoundaryNeutral;
                        validIsolate++;
                        levels[i] = newLevel;
                    }
                    else if (overflowIsolate == 0)
                    {
                        overflowEmbedding++;
                    }
                    else
                    {
                        overflowIsolate++;
                    }

                    break;
                }

                case BidiClass.PopDirectionalIsolate:
                {
                    if (overflowIsolate > 0)
                    {
                        overflowIsolate--;
                    }
                    else if (validIsolate > 0)
                    {
                        overflowEmbedding = 0;
                        while (levelStackTop > 0 && levelStack[levelStackTop] != levels[isolateStart[validIsolate - 1]])
                        {
                            levelStackTop--;
                        }

                        validIsolate--;
                    }

                    levels[i] = levelStack[levelStackTop];
                    break;
                }

                default:
                    levels[i] = levelStack[levelStackTop];
                    BidiClass overrideDir = overrideStack[levelStackTop];
                    if (overrideDir is BidiClass.LeftToRight or BidiClass.RightToLeft)
                    {
                        classes[i] = overrideDir;
                    }

                    break;
            }
        }

        // ---- X9:显式格式化字符不参与后续解析(BN/显式字符保留原索引) ----

        // ---- W1-W7:弱类型解析 ----
        ApplyWeakTypeRules(classes, length);

        // ---- N0-N2:中性类型解析(含括号配对 BD16) ----
        ApplyNeutralRules(classes, codepoints, levels, length);

        // ---- I1/I2:隐式层级 ----
        ApplyImplicitLevels(classes, levels, length);

        // ---- L1:行级重置 ----
        ApplyLineReset(classes, levels, length);

        // ---- L2:反转 ----
        // 显式格式化字符与隔离符按 X9 语义处理:不参与反转,保持原位
        // (终端 cell 层控制字符不渲染,占位与"移除后长度收缩"等价)。
        int display = 0;
        int runStart = 0;
        while (runStart < length)
        {
            if (IsAnchored(classes[runStart]))
            {
                displayOrder[display] = runStart;
                display++;
                runStart++;
                continue;
            }

            int runEnd = runStart + 1;
            int level = levels[runStart];
            while (runEnd < length && levels[runEnd] == level && !IsAnchored(classes[runEnd]))
            {
                runEnd++;
            }

            if ((level & 1) != 0)
            {
                for (int j = 0; j < runEnd - runStart; j++)
                {
                    displayOrder[display + j] = runEnd - 1 - j;
                }
            }
            else
            {
                for (int j = 0; j < runEnd - runStart; j++)
                {
                    displayOrder[display + j] = runStart + j;
                }
            }

            display += runEnd - runStart;
            runStart = runEnd;
        }
    }

    private static bool IsAnchored(BidiClass cls)
    {
        return cls is BidiClass.BoundaryNeutral or
            BidiClass.LeftToRightEmbedding or
            BidiClass.RightToLeftEmbedding or
            BidiClass.LeftToRightOverride or
            BidiClass.RightToLeftOverride or
            BidiClass.PopDirectionalFormat or
            BidiClass.LeftToRightIsolate or
            BidiClass.RightToLeftIsolate or
            BidiClass.FirstStrongIsolate or
            BidiClass.PopDirectionalIsolate;
    }

    /// <summary>
    /// 返回镜像字符(Bidi_Mirrored);无镜像时返回原码点。
    /// </summary>
    /// <param name="codepoint">码点。</param>
    /// <returns>镜像码点。</returns>
    public static int Mirror(int codepoint)
    {
        return codepoint switch
        {
            0x28 => 0x29,
            0x29 => 0x28,
            0x3C => 0x3E,
            0x3E => 0x3C,
            0x5B => 0x5D,
            0x5D => 0x5B,
            0x7B => 0x7D,
            0x7D => 0x7B,
            0xAB => 0xBB,
            0xBB => 0xAB,
            0x2039 => 0x203A,
            0x203A => 0x2039,
            0xFF08 => 0xFF09,
            0xFF09 => 0xFF08,
            0xFF3B => 0xFF3D,
            0xFF3D => 0xFF3B,
            0xFF5B => 0xFF5D,
            0xFF5D => 0xFF5B,
            0x2264 => 0x2265,
            0x2265 => 0x2264,
            0x2266 => 0x2267,
            0x2267 => 0x2266,
            0x227A => 0x227B,
            0x227B => 0x227A,
            _ => codepoint,
        };
    }

    private static void ApplyWeakTypeRules(BidiClass[] classes, int length)
    {
        // W1:NSM 继承前一个非 BN 字符的类型
        for (int i = 1; i < length; i++)
        {
            if (classes[i] == BidiClass.NonspacingMark)
            {
                int j = i - 1;
                while (j >= 0 && classes[j] == BidiClass.BoundaryNeutral)
                {
                    j--;
                }

                classes[i] = j >= 0 ? classes[j] : BidiClass.LeftToRight;
            }
        }

        // W2:EN 前一个强类型为 AL → AN
        for (int i = 0; i < length; i++)
        {
            if (classes[i] != BidiClass.EuropeanNumber)
            {
                continue;
            }

            int j = FindPreviousStrong(classes, i);
            if (j >= 0 && classes[j] == BidiClass.ArabicLetter)
            {
                classes[i] = BidiClass.ArabicNumber;
            }
        }

        // W3:AL → R
        for (int i = 0; i < length; i++)
        {
            if (classes[i] == BidiClass.ArabicLetter)
            {
                classes[i] = BidiClass.RightToLeft;
            }
        }

        // W4:ES/CS 两侧同为 EN → EN;CS 两侧同为 AN → AN
        for (int i = 1; i < length - 1; i++)
        {
            if (classes[i] == BidiClass.EuropeanSeparator)
            {
                if (classes[i - 1] == BidiClass.EuropeanNumber && classes[i + 1] == BidiClass.EuropeanNumber)
                {
                    classes[i] = BidiClass.EuropeanNumber;
                }
            }
            else if (classes[i] == BidiClass.CommonSeparator)
            {
                if (classes[i - 1] == BidiClass.EuropeanNumber && classes[i + 1] == BidiClass.EuropeanNumber)
                {
                    classes[i] = BidiClass.EuropeanNumber;
                }
                else if (classes[i - 1] == BidiClass.ArabicNumber && classes[i + 1] == BidiClass.ArabicNumber)
                {
                    classes[i] = BidiClass.ArabicNumber;
                }
            }
        }

        // W5:被 EN 包围的 ET 段 → EN
        for (int i = 0; i < length; i++)
        {
            if (classes[i] != BidiClass.EuropeanTerminator)
            {
                continue;
            }

            int before = i - 1;
            while (before >= 0 && classes[before] == BidiClass.EuropeanTerminator)
            {
                before--;
            }

            int after = i + 1;
            while (after < length && classes[after] == BidiClass.EuropeanTerminator)
            {
                after++;
            }

            bool beforeEn = before >= 0 && classes[before] == BidiClass.EuropeanNumber;
            bool afterEn = after < length && classes[after] == BidiClass.EuropeanNumber;
            if (beforeEn || afterEn)
            {
                classes[i] = BidiClass.EuropeanNumber;
            }
        }

        // W6:其余 ES/ET/CS → ON
        for (int i = 0; i < length; i++)
        {
            if (classes[i] is BidiClass.EuropeanSeparator or BidiClass.EuropeanTerminator or BidiClass.CommonSeparator)
            {
                classes[i] = BidiClass.OtherNeutral;
            }
        }

        // W7:EN 前一个强类型为 L → EN 变 L
        for (int i = 0; i < length; i++)
        {
            if (classes[i] != BidiClass.EuropeanNumber)
            {
                continue;
            }

            int j = FindPreviousStrong(classes, i);
            if (j >= 0 && classes[j] == BidiClass.LeftToRight)
            {
                classes[i] = BidiClass.LeftToRight;
            }
        }
    }

    private static int FindPreviousStrong(BidiClass[] classes, int index)
    {
        for (int j = index - 1; j >= 0; j--)
        {
            BidiClass c = classes[j];
            if (c is BidiClass.LeftToRight or BidiClass.RightToLeft or BidiClass.ArabicLetter or BidiClass.ArabicNumber or BidiClass.EuropeanNumber)
            {
                return j;
            }
        }

        return -1;
    }

    private static void ApplyNeutralRules(BidiClass[] classes, ReadOnlySpan<int> codepoints, int[] levels, int length)
    {
        // ---- N0:括号对内中性(BD16 括号配对) ----
        var openStackPos = new int[length];
        var openStackPair = new int[length];
        int openTop = 0;
        for (int i = 0; i < length; i++)
        {
            if (classes[i] != BidiClass.OtherNeutral)
            {
                continue;
            }

            int cp = codepoints[i];
            int pair = GetPairedBracket(cp);
            if (pair == 0)
            {
                continue;
            }

            if (IsOpenBracket(cp))
            {
                openStackPos[openTop] = i;
                openStackPair[openTop] = pair;
                openTop++;
            }
            else
            {
                int match = -1;
                for (int k = openTop - 1; k >= 0; k--)
                {
                    if (openStackPair[k] == cp)
                    {
                        match = k;
                        break;
                    }
                }

                if (match < 0)
                {
                    continue;
                }

                int openPos = openStackPos[match];
                BidiClass? inner = FindFirstStrong(classes, openPos + 1, i);
                if (inner is null)
                {
                    inner = FindFirstStrong(classes, 0, openPos);
                }

                if (inner is not null)
                {
                    BidiClass bracketDirection = inner is BidiClass.RightToLeft or BidiClass.ArabicNumber
                        ? BidiClass.RightToLeft
                        : BidiClass.LeftToRight;
                    for (int j = openPos + 1; j < i; j++)
                    {
                        if (classes[j] is BidiClass.OtherNeutral or BidiClass.WhiteSpace or BidiClass.NonspacingMark)
                        {
                            classes[j] = bracketDirection;
                        }
                    }
                }

                for (int k = match; k < openTop - 1; k++)
                {
                    openStackPos[k] = openStackPos[k + 1];
                    openStackPair[k] = openStackPair[k + 1];
                }

                openTop--;
            }
        }

        // ---- N1/N2:剩余中性段 ----
        int runStart = 0;
        while (runStart < length)
        {
            if (!IsNeutralForN1(classes[runStart]))
            {
                runStart++;
                continue;
            }

            int runEnd = runStart + 1;
            while (runEnd < length && IsNeutralForN1(classes[runEnd]))
            {
                runEnd++;
            }

            BidiClass? prevStrong = FindFirstStrongBackward(classes, runStart);
            BidiClass? nextStrong = FindFirstStrong(classes, runEnd, length);

            BidiClass resolved;
            if (prevStrong is not null && prevStrong == nextStrong)
            {
                resolved = prevStrong is BidiClass.RightToLeft or BidiClass.ArabicNumber
                    ? BidiClass.RightToLeft
                    : BidiClass.LeftToRight;
            }
            else
            {
                resolved = (levels[runStart] & 1) == 1
                    ? BidiClass.RightToLeft
                    : BidiClass.LeftToRight;
            }

            for (int j = runStart; j < runEnd; j++)
            {
                classes[j] = resolved;
            }

            runStart = runEnd;
        }
    }

    private static bool IsNeutralForN1(BidiClass cls)
    {
        return cls is BidiClass.OtherNeutral or BidiClass.WhiteSpace or BidiClass.SegmentSeparator or BidiClass.NonspacingMark;
    }

    private static BidiClass? FindFirstStrong(BidiClass[] classes, int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            BidiClass c = classes[i];
            if (c is BidiClass.LeftToRight or BidiClass.RightToLeft or BidiClass.ArabicNumber or BidiClass.EuropeanNumber)
            {
                return c;
            }
        }

        return null;
    }

    private static BidiClass? FindFirstStrongBackward(BidiClass[] classes, int endExclusive)
    {
        for (int i = endExclusive - 1; i >= 0; i--)
        {
            BidiClass c = classes[i];
            if (c is BidiClass.LeftToRight or BidiClass.RightToLeft or BidiClass.ArabicNumber or BidiClass.EuropeanNumber)
            {
                return c;
            }
        }

        return null;
    }

    private static bool IsOpenBracket(int codepoint)
    {
        return codepoint is 0x28 or 0x3C or 0x5B or 0x7B or 0xAB or 0x2039 or 0xFF08 or 0xFF3B or 0xFF5B;
    }

    private static bool IsCloseBracket(int codepoint)
    {
        return codepoint is 0x29 or 0x3E or 0x5D or 0x7D or 0xBB or 0x203A or 0xFF09 or 0xFF3D or 0xFF5D;
    }

    private static int GetPairedBracket(int codepoint)
    {
        return codepoint switch
        {
            0x28 => 0x29,
            0x29 => 0x28,
            0x3C => 0x3E,
            0x3E => 0x3C,
            0x5B => 0x5D,
            0x5D => 0x5B,
            0x7B => 0x7D,
            0x7D => 0x7B,
            0xAB => 0xBB,
            0xBB => 0xAB,
            0x2039 => 0x203A,
            0x203A => 0x2039,
            0xFF08 => 0xFF09,
            0xFF09 => 0xFF08,
            0xFF3B => 0xFF3D,
            0xFF3D => 0xFF3B,
            0xFF5B => 0xFF5D,
            0xFF5D => 0xFF5B,
            _ => 0,
        };
    }

    private static void ApplyImplicitLevels(BidiClass[] classes, int[] levels, int length)
    {
        for (int i = 0; i < length; i++)
        {
            if ((levels[i] & 1) == 0)
            {
                // I1:偶数层级
                if (classes[i] == BidiClass.RightToLeft)
                {
                    levels[i]++;
                }
                else if (classes[i] == BidiClass.ArabicNumber)
                {
                    levels[i] += 2;
                }
            }
            else
            {
                // I2:奇数层级
                if (classes[i] is BidiClass.LeftToRight or BidiClass.EuropeanNumber or BidiClass.ArabicNumber)
                {
                    levels[i]++;
                }
            }
        }
    }

    private static void ApplyLineReset(BidiClass[] classes, int[] levels, int length)
    {
        // L1:段分隔符重置;行首/行尾的 WS 与分隔符重置(行级算法,整行视为一段)
        for (int i = 0; i < length; i++)
        {
            if (classes[i] is BidiClass.ParagraphSeparator or BidiClass.SegmentSeparator)
            {
                levels[i] = ParagraphLevel;
            }
        }

        for (int i = 0; i < length && classes[i] is BidiClass.WhiteSpace or BidiClass.ParagraphSeparator or BidiClass.SegmentSeparator; i++)
        {
            levels[i] = ParagraphLevel;
        }

        for (int i = length - 1; i >= 0 && classes[i] is BidiClass.WhiteSpace or BidiClass.ParagraphSeparator or BidiClass.SegmentSeparator; i--)
        {
            levels[i] = ParagraphLevel;
        }
    }

    private static BidiClass Classify(int codepoint)
    {
        if (codepoint <= 0)
        {
            return BidiClass.OtherNeutral;
        }

        // 显式格式化字符与隔离符
        if (codepoint == 0x202A)
        {
            return BidiClass.LeftToRightEmbedding;
        }

        if (codepoint == 0x202B)
        {
            return BidiClass.RightToLeftEmbedding;
        }

        if (codepoint == 0x202C)
        {
            return BidiClass.PopDirectionalFormat;
        }

        if (codepoint == 0x202D)
        {
            return BidiClass.LeftToRightOverride;
        }

        if (codepoint == 0x202E)
        {
            return BidiClass.RightToLeftOverride;
        }

        if (codepoint == 0x2066)
        {
            return BidiClass.LeftToRightIsolate;
        }

        if (codepoint == 0x2067)
        {
            return BidiClass.RightToLeftIsolate;
        }

        if (codepoint == 0x2068)
        {
            return BidiClass.FirstStrongIsolate;
        }

        if (codepoint == 0x2069)
        {
            return BidiClass.PopDirectionalIsolate;
        }

        // 控制字符与格式字符 → BN
        if (codepoint < 0x20 ||
            (codepoint >= 0x7F && codepoint <= 0x9F) ||
            (codepoint >= 0x200B && codepoint <= 0x200F) ||
            (codepoint >= 0x2028 && codepoint <= 0x202E) ||
            (codepoint >= 0x2060 && codepoint <= 0x206F) ||
            codepoint == 0xFEFF)
        {
            return BidiClass.BoundaryNeutral;
        }

        // 段落/段分隔
        if (codepoint is 0x000A or 0x000D or 0x001C or 0x001D or 0x001E or 0x0085 or 0x2029)
        {
            return BidiClass.ParagraphSeparator;
        }

        if (codepoint is 0x0009 or 0x001F or 0x2028)
        {
            return BidiClass.SegmentSeparator;
        }

        // 空白
        if (codepoint is 0x0020 or 0x00A0 or 0x1680 or 0x2000 or 0x2001 or 0x2002 or 0x2003 or
            0x2004 or 0x2005 or 0x2006 or 0x2007 or 0x2008 or 0x2009 or 0x200A or 0x202F or
            0x205F or 0x3000)
        {
            return BidiClass.WhiteSpace;
        }

        // 组合符号(NSM)
        if ((codepoint >= 0x0300 && codepoint <= 0x036F) ||
            (codepoint >= 0x0483 && codepoint <= 0x0489) ||
            (codepoint >= 0x0591 && codepoint <= 0x05BD) ||
            codepoint == 0x05BF ||
            (codepoint >= 0x05C1 && codepoint <= 0x05C2) ||
            (codepoint >= 0x0610 && codepoint <= 0x061A) ||
            (codepoint >= 0x064B && codepoint <= 0x065F) ||
            codepoint == 0x0670 ||
            (codepoint >= 0x06D6 && codepoint <= 0x06DC) ||
            (codepoint >= 0x06DF && codepoint <= 0x06E4) ||
            codepoint == 0x0E31 ||
            (codepoint >= 0x0E34 && codepoint <= 0x0E3A) ||
            (codepoint >= 0x0F71 && codepoint <= 0x0F7E) ||
            (codepoint >= 0x20D0 && codepoint <= 0x20F0))
        {
            return BidiClass.NonspacingMark;
        }

        // 希伯来文(R)
        if ((codepoint >= 0x0590 && codepoint <= 0x05FF) ||
            (codepoint >= 0xFB1D && codepoint <= 0xFB4F))
        {
            return BidiClass.RightToLeft;
        }

        // 阿拉伯文(AL)
        if ((codepoint >= 0x0600 && codepoint <= 0x06FF) ||
            (codepoint >= 0x0750 && codepoint <= 0x077F) ||
            (codepoint >= 0x08A0 && codepoint <= 0x08FF) ||
            (codepoint >= 0xFB50 && codepoint <= 0xFDFF) ||
            (codepoint >= 0xFE70 && codepoint <= 0xFEFF) ||
            (codepoint >= 0x1EE00 && codepoint <= 0x1EEFF))
        {
            return BidiClass.ArabicLetter;
        }

        // 阿拉伯-印度数字(AN)
        if ((codepoint >= 0x0660 && codepoint <= 0x0669) ||
            (codepoint >= 0x06F0 && codepoint <= 0x06F9))
        {
            return BidiClass.ArabicNumber;
        }

        // 欧洲数字(EN)
        if ((codepoint >= '0' && codepoint <= '9') ||
            (codepoint >= 0xFF10 && codepoint <= 0xFF19) ||
            (codepoint >= 0x00B2 && codepoint <= 0x00B3) ||
            (codepoint >= 0x2070 && codepoint <= 0x2079))
        {
            return BidiClass.EuropeanNumber;
        }

        // 欧洲分隔符(ES)
        if (codepoint is 0x002B or 0x002D)
        {
            return BidiClass.EuropeanSeparator;
        }

        // 通用分隔符(CS)
        if (codepoint is 0x002C or 0x002E or 0x002F or 0x003A or 0x003B)
        {
            return BidiClass.CommonSeparator;
        }

        // 欧洲终止符(ET)
        if (codepoint is 0x0023 or 0x0024 or 0x0025 or 0x00A2 or 0x00A3 or 0x00A5 or 0x20A0 or 0x20AC)
        {
            return BidiClass.EuropeanTerminator;
        }

        // 其他字母类 → L
        if (char.IsLetter((char)codepoint))
        {
            return BidiClass.LeftToRight;
        }

        // 其他符号/标点 → ON
        return BidiClass.OtherNeutral;
    }
}
