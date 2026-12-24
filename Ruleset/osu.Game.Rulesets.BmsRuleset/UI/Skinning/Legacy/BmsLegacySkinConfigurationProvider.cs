using System;
using System.Linq;
using osu.Framework.Bindables;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Configuration;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Embedded;
using osu.Game.Skinning;

namespace osu.Game.Rulesets.BmsRuleset.UI.Skinning.Legacy;

/// <summary>
/// get the config in skin.ini for current layout
/// </summary>
internal sealed class BmsLegacySkinConfigurationProvider
{

    public bool HasConfigurations => skinConfigurations.Value.HasSections;

    private readonly ISkin skin;
    private readonly int maniaKeyCount;
    /// <summary>Decoded section presence and the fallback order for this layout.</summary>
    private readonly Lazy<(bool HasSections, BmsSkinConfiguration[] LookupOrder)> skinConfigurations;

    public BmsLegacySkinConfigurationProvider(ISkin skin, BmsLayoutVariant layoutVariant)
    {
        this.skin = skin;
        maniaKeyCount = BmsLayout.GetManiaKeyCount(layoutVariant);
        skinConfigurations = new(() => orderConfigurations(layoutVariant));
    }

    public IBindable<TValue>? GetConfig<TValue>(BmsSkinConfigurationLookup lookup)
        where TValue : notnull
    {
        foreach (var configuration in skinConfigurations.Value.LookupOrder)
        {
            var column = getConfigurationColumn(configuration, lookup);

            if (configuration.TryGet<TValue>(lookup.Lookup, column, out var value))
                return value;
        }

        return skin.GetConfig<LegacyManiaSkinConfigurationLookup, TValue>(new LegacyManiaSkinConfigurationLookup(maniaKeyCount, lookup.Lookup,
            lookup.ComponentLookup?.ManiaColumnIndex ?? lookup.ColumnIndex));
    }

    private (bool HasSections, BmsSkinConfiguration[] LookupOrder) orderConfigurations(BmsLayoutVariant layout)
    {
        var sections = skin is BmsEmbeddedSkin embedded
            ? BmsSkinConfigurationDecoder.Decode(embedded.Resources)
            : BmsSkinConfigurationDecoder.Decode(skin);
        var firstPlayerLayout = BmsLayout.FirstPlayerVariant(layout);
        var totalColumns = BmsLayout.GetTotalColumns(layout);
        var bms = sections.Where(section => section.Section == BmsSkinConfigurationSection.Bms);
        var mania = sections.Where(section => section.Section == BmsSkinConfigurationSection.Mania);

        var ordered = bms.Where(section => section.Layout == layout);
        if (firstPlayerLayout != layout)
            ordered = ordered.Concat(bms.Where(section => section.Layout == firstPlayerLayout));

        // Scratch-inclusive Mania sections can override the mapping used by a plain Mania section.
        if (totalColumns != maniaKeyCount)
        {
            ordered = ordered
                .Concat(mania.Where(section => section.Keys == totalColumns && section.SpecialStyle == 1))
                .Concat(mania.Where(section => section.Keys == totalColumns && section.SpecialStyle != 1));
        }

        return (sections.Count > 0, ordered.Concat(mania.Where(section => section.Keys == maniaKeyCount)).ToArray());
    }

    private int? getConfigurationColumn(BmsSkinConfiguration configuration, BmsSkinConfigurationLookup lookup)
    {
        if (configuration.Section == BmsSkinConfigurationSection.Bms || configuration.Keys != maniaKeyCount)
            return lookup.ComponentLookup?.ColumnIndex ?? lookup.ColumnIndex;

        return lookup.ComponentLookup?.ManiaColumnIndex ?? lookup.ColumnIndex;
    }
}
