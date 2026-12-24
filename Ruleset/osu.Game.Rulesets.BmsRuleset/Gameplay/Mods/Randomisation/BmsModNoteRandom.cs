using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Randomisation;

public enum BmsNoteRandomMode
{
    // ReSharper disable once UnusedMember.Global
    S_Random,
    H_Random,
}

public class BmsModNoteRandom : Mod, IApplicableAfterBeatmapConversion, IHasSeed
{
    public override string Name => "Note Random";

    public override string Acronym => "NR";

    public override LocalisableString Description => BmsStrings.ModNoteRandom;

    public override ModType Type => ModType.Conversion;

    public override IconUsage? Icon => OsuIcon.ModRandom;

    public override Type[] IncompatibleMods => [typeof(BmsModLaneRandom), typeof(BmsModMirror)];

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.IncludeScratch), nameof(BmsStrings.IncludeScratchShuffleDescription))]
    public Bindable<bool> IncludeScratch { get; } = new();

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.NoteRandomMode), nameof(BmsStrings.NoteRandomModeDescription))]
    public Bindable<BmsNoteRandomMode> Mode { get; } = new();

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.Seed), nameof(BmsStrings.NoteRandomSeedDescription), SettingControlType = typeof(SettingsNumberBox))]
    public Bindable<int?> Seed { get; } = new();

    private const int s_random_threshold = 40;
    private const int h_random_threshold = 100;

    public void ApplyToBeatmap(IBeatmap beatmap)
    {
        if (beatmap is not BmsBeatmap bmsBeatmap)
            return;

        Seed.Value ??= RNG.Next();
        var rng = new Random((int)Seed.Value);
        var invisibleRng = new Random((int)Seed.Value);

        var totalColumns = bmsBeatmap.TotalColumns;
        var variant = bmsBeatmap.LayoutVariant;
        var threshold = Mode.Value == BmsNoteRandomMode.H_Random ? h_random_threshold : s_random_threshold;

        // Available columns for shuffling.
        var shuffleColumns = Enumerable.Range(0, totalColumns)
            .Where(c => IncludeScratch.Value || !BmsLayout.IsScratchColumn(c, variant))
            .ToArray();

        // Track last note time per column (initialised so the first note always hits safe).
        var lastNoteTime = new Dictionary<int, double>();
        foreach (var c in shuffleColumns)
            lastNoteTime[c] = double.MinValue;

        // Track columns occupied by active long notes: column → endTime.
        var activeLnColumns = new Dictionary<int, double>();
        var activeLnMappings = new Dictionary<int, BmsLongNote>();

        // Group hit objects by start time and process in chronological order.
        var timeGroups = bmsBeatmap.HitObjects.Concat(bmsBeatmap.InvisibleNotes)
            .GroupBy(h => h.StartTime)
            .OrderBy(g => g.Key);

        foreach (var group in timeGroups)
        {
            var time = group.Key;
            var notes = group.Where(n => n is not BmsInvisibleNote).ToArray();
            var invisibleNotes = group.OfType<BmsInvisibleNote>().ToArray();

            // Purge long notes that have ended before this time.
            removeExpiredLns(activeLnColumns, time);
            foreach (var source in activeLnMappings.Where(p => p.Value.EndTime <= time).Select(p => p.Key).ToArray())
                activeLnMappings.Remove(source);

            var notesToShuffle = IncludeScratch.Value
                ? notes
                : notes.Where(n => !BmsLayout.IsScratchColumn(n.Column, variant)).ToArray();

            // Invert can extend holds through mines. Retain only the source-lane
            // overlaps needed to fit the group, leaving existing seeded patterns intact.
            var overlaps = notesToShuffle.Length + activeLnColumns.Count - shuffleColumns.Length;
            var mapping = overlaps > 0 || invisibleNotes.Length > 0
                ? activeLnMappings.ToDictionary(p => p.Key, p => p.Value.Column)
                : null;

            if (notesToShuffle.Length == 0)
            {
                shuffleInvisibleNotes();
                continue;
            }

            // Split available columns into safe and unsafe based on the threshold.
            var safe = new List<int>();
            var unsafeCols = new List<int>();

            foreach (var col in shuffleColumns)
            {
                if (activeLnColumns.ContainsKey(col))
                    continue;

                if (time - lastNoteTime[col] > threshold)
                    safe.Add(col);
                else
                    unsafeCols.Add(col);
            }

            // Shuffle both pools so assignment within each is random.
            shuffle(rng, safe);
            shuffle(rng, unsafeCols);
            safe.AddRange(unsafeCols);

            // BMS can layer LNOBJ and long-note channels on one source lane. If
            // earlier shuffles split them, use the extra targets only after free lanes.
            if (overlaps > 0 && activeLnColumns.Count > activeLnMappings.Count)
                safe.AddRange(shuffleColumns.Where(c => activeLnColumns.ContainsKey(c) && !mapping!.ContainsValue(c)));

            var next = 0;
            foreach (var note in notesToShuffle)
            {
                var source = note.Column;
                int col;
                if (overlaps > 0 && mapping?.TryGetValue(source, out var mapped) == true)
                {
                    col = mapped;
                    overlaps--;
                }
                else
                    col = safe[next++];

                mapping?[source] = col;
                note.Column = col;
                lastNoteTime[col] = time;

                // If this note is a long note head, mark its column as occupied.
                if (note is BmsLongNote longNote)
                {
                    // Sharing a lane must not release an earlier, longer hold prematurely.
                    activeLnColumns[col] = Math.Max(activeLnColumns.GetValueOrDefault(col, double.MinValue), longNote.EndTime);
                    activeLnMappings[source] = longNote;
                }
            }

            shuffleInvisibleNotes();

            void shuffleInvisibleNotes()
            {
                if (invisibleNotes.Length == 0 || mapping == null)
                    return;

                // Hidden and visible notes on the same source lane share the timeline's mapping.
                // A separate RNG keeps hidden-only events from changing the playable pattern.
                var remaining = shuffleColumns.Except(mapping.Values).ToList();
                shuffle(invisibleRng, remaining);
                var index = 0;
                foreach (var source in shuffleColumns.Where(c => !mapping.ContainsKey(c)))
                    mapping[source] = remaining[index++];

                foreach (var note in invisibleNotes)
                    note.Column = mapping.GetValueOrDefault(note.Column, note.Column);
            }
        }
    }

    private static void removeExpiredLns(Dictionary<int, double> activeLnColumns, double currentTime)
    {
        var expired = new List<int>();

        foreach (var (col, endTime) in activeLnColumns)
        {
            if (currentTime >= endTime)
                expired.Add(col);
        }

        foreach (var col in expired)
            activeLnColumns.Remove(col);
    }

    private static void shuffle<T>(Random rng, IList<T> list)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
