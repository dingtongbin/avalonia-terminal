// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE
namespace TerminalKit.Unicode
{
    public enum GraphemeBreakClass
    {
        Other, //XX
        Control, //CN
        CR, //CR
        EBase, //EB
        EBaseGAZ, //EBG
        EModifier, //EM
        Extend, //EX
        GlueAfterZwj, //GAZ
        L, //L
        LF, //LF
        LV, //LV
        LVT, //LVT
        Prepend, //PP
        RegionalIndicator, //RI
        SpacingMark, //SM
        T, //T
        V, //V
        ZWJ, //ZWJ
        ExtendedPictographic
    }
}
