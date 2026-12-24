using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using osu.Game.IO;
using osu.Game.Skinning;
using osu.Game.Utils;

namespace osu.Game.Rulesets.BmsRuleset.UI.Skinning.Embedded;

internal static class BmsSkinImageFiles
{
    // A sequence stem can itself end in .png. Keep the choice explicit and leave existing, untagged
    // Stage selections to osu!'s original automatic texture/animation lookup.
    private const string file_prefix = "file:";
    private const string animation_prefix = "animation:";

    internal static IReadOnlyDictionary<string, string> AnimationChoices(SkinManager skins, ISkinSource source)
    {
        var choices = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var files in sources(skins, source))
        {
            // Frames may only be joined within one provider, just as in legacy animation playback.
            var stems = files.Where(isImage).ToLookup(textureStem, StringComparer.Ordinal);
            var frames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var group in stems)
            {
                if (!group.Key.EndsWith("-0", StringComparison.Ordinal))
                    continue;

                var name = group.Key[..^2];
                if (!stems.Contains($"{name}-1"))
                    continue;

                choices.TryAdd(animation_prefix + name, group.First());
                for (var i = 0; ; i++)
                {
                    var frame = $"{name}-{i}";
                    if (!stems.Contains(frame))
                        break;
                    frames.Add(frame);
                }
            }

            foreach (var group in stems)
            {
                if (frames.Contains(group.Key))
                    continue;
                foreach (var file in group)
                    choices.TryAdd(file_prefix + file, file);
            }
        }

        return choices.OrderBy(pair => pair.Value, StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.Ordinal);

        static string textureStem(string file)
        {
            var stem = Path.ChangeExtension(file, null);
            return stem.EndsWith("@2x", StringComparison.Ordinal) ? stem[..^3] : stem;
        }
    }

    internal enum ImageKind
    {
        Legacy,
        File,
        Animation,
    }

    /// <param name="Name">Exact filename, sequence stem or untagged legacy skin lookup.</param>
    /// <param name="Kind">Whether to require a still, a sequence or the legacy automatic lookup.</param>
    internal readonly record struct Selection(string Name, ImageKind Kind)
    {
        internal Drawable? CreateDrawable(ISkinSource source, bool looping) =>
            providerFor(source).GetAnimation(Name, WrapMode.ClampToEdge, WrapMode.ClampToEdge, Kind != ImageKind.File, looping);

        internal Texture[] GetTextures(ISkinSource source, WrapMode wrap) =>
            providerFor(source).GetTextures(Name, wrap, wrap, Kind != ImageKind.File, "-", null, out _);

        private ISkin? providerFor(ISkinSource source)
        {
            if (Kind != ImageKind.Animation)
                return source;

            // A higher-priority still or isolated first frame must not mask a complete sequence below it.
            var first = $"{Name}-0";
            var second = $"{Name}-1";
            return source.FindProvider(skin => skin.GetTexture(first) != null && skin.GetTexture(second) != null);
        }
    }

    internal static Selection Parse(string key) => key.StartsWith(animation_prefix, StringComparison.Ordinal)
        ? new Selection(key[animation_prefix.Length..], ImageKind.Animation)
        : key.StartsWith(file_prefix, StringComparison.Ordinal)
            ? new Selection(key[file_prefix.Length..], ImageKind.File)
            : new Selection(key, ImageKind.Legacy);

    internal static IEnumerable<string> Enumerate(SkinManager skins, ISkinSource source) =>
        sources(skins, source).SelectMany(files => files).Where(isImage).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase);

    private static bool isImage(string file) => SupportedExtensions.IMAGE_EXTENSIONS.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<IEnumerable<string>> sources(SkinManager skins, ISkinSource source)
    {
        yield return skins.CurrentSkin.Value.SkinInfo.PerformRead(skin => skin.Files.Select(file => file.Filename).ToArray());
        var resources = ((IStorageResourceProvider)skins).Resources;
        foreach (var item in source.AllSources)
        {
            var skin = item;
            while (skin is ISkinTransformer transformer)
                skin = transformer.Skin;

            switch (skin)
            {
                case BmsEmbeddedSkin embedded:
                    yield return embedded.Resources.GetAvailableResources();
                    break;
                case DefaultLegacySkin:
                    yield return filesIn("Skins/Legacy/");
                    break;
                case RetroSkin:
                    yield return filesIn("Skins/Retro/");
                    break;
            }
        }

        // Editable copies retain the built-in source, while Realm lists only the imported files.
        IEnumerable<string> filesIn(string prefix) => resources.GetAvailableResources()
            .Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
            .Select(name => name[prefix.Length..]);
    }
}
