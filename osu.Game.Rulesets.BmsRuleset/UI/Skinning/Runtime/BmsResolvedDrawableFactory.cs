using System;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Components;

namespace osu.Game.Rulesets.BmsRuleset.UI.Skinning.Runtime;

internal sealed class BmsResolvedDrawableFactory(Func<Drawable?> create)
{
    internal static BmsResolvedDrawableFactory ForNote(BmsSkinComponentLookup lookup, Texture[] textures, float? widthForNoteHeightScale)
    {
        // Composite scaling preserves the geometry of zero-width, mirrored, and sub-pixel assets.
        return textures.Length == 1 && textures[0].DisplayWidth >= 1 && (widthForNoteHeightScale == null || widthForNoteHeightScale > 0)
            ? new BmsResolvedDrawableFactory(() => new BmsResolvedNoteSprite(textures[0], widthForNoteHeightScale))
            : new BmsResolvedDrawableFactory(() => new BmsResolvedNotePiece(lookup, textures, widthForNoteHeightScale));
    }

    public Drawable? Create() => create();
}
