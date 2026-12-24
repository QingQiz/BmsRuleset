using osu.Framework.Graphics.Sprites;

namespace osu.Game.Rulesets.BmsRuleset.UI.Icons;

/// <summary>
/// Glyphs from the ruleset-owned mod icon font.
/// </summary>
public static class BmsIcons
{
    private const string font_name = "bmsIcons";

    public static IconUsage Scratch => get(0xE000);

    public static IconUsage HideScratch => get(0xE001);

    public static IconUsage AutoScratch => get(0xE002);

    public static IconUsage AutoGauge => get(0xE003);

    public static IconUsage NoGood => get(0xE004);

    public static IconUsage NoGreat => get(0xE005);

    public static IconUsage NoBad => get(0xE008);

    public static IconUsage NoMine => get(0xE006);

    public static IconUsage BranchReplay => get(0xE007);

    public static IconUsage Lr2 => get(0xE009);

    public static IconUsage Mania => get(0xE00A);

    public static IconUsage Malody => get(0xE00B);

    private static IconUsage get(int codepoint) => new((char)codepoint, font_name);
}
