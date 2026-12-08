using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;

namespace osu.Game.Rulesets.BmsRuleset.Beatmaps;

/// <summary>
/// The decoder is a lightweight beatmap parser that does not require the beatmap to be fully parsed
/// it is only for filtering/display purposes. For actual gameplay, a converter is needed to complete the remaining tasks.
/// Decoder does not preserve all branches as an AST.
/// Decoder keeps RawLines, so all original branch text is still available for later playable conversion.
/// Decoder also does a deterministic branch-1 materialisation to create a usable cached BmsDecodedBeatmap preview/metadata objec
/// </summary>
/// <param name="randomValueSelector"></param>
public class BmsBeatmapDecoder(Func<int, int>? randomValueSelector = null) : Decoder<Beatmap>
{
    private static readonly object registration_lock = new();

    // The decoded beatmap is cached before play starts; only playable conversion should roll runtime branches.
    private Func<int, int> decodeBranchSelector => randomValueSelector ?? (_ => 1);

    private static bool registered;

    public static void Register()
    {
        lock (registration_lock)
        {
            if (registered)
                return;

            AddDecoder<Beatmap>("#", _ => new BmsBeatmapDecoder());
            AddDecoder<Beatmap>("*", _ => new BmsBeatmapDecoder());
            registered = true;
        }
    }

#pragma warning disable CA2255 // Ruleset assemblies are discovered before beatmap decode; register BMS formats as soon as the plugin loads.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void RegisterOnAssemblyLoad() => Register();

    internal static BmsHitObject CreateHitObject(BmsParsedHitObject parsedObject, IBmsBeatmap beatmap)
    {
        var hitObject = BmsHitObject.CreateForKind(parsedObject.IsLongNote, parsedObject.IsMine);
        hitObject.Beatmap = beatmap;

        hitObject.StartTime = parsedObject.StartTime;
        hitObject.Column = parsedObject.Column;
        hitObject.SampleKey = parsedObject.SampleKey;
        hitObject.SampleVolume = parsedObject.SampleVolume;
        hitObject.AdditionalSampleKeys = parsedObject.AdditionalSampleKeys;
        hitObject.ExRank = parsedObject.ExRank;
        if (hitObject is BmsLandmine mine)
            mine.LandmineDamagePercent = parsedObject.LandmineDamagePercent;
        if (hitObject is BmsLongNote ln)
        {
            ln.Duration = parsedObject.Duration;
            ln.Kind = (parsedObject.LongNoteMode == BmsLongNoteMode.Undefined ? beatmap.LockedLongNoteMode : parsedObject.LongNoteMode).ToNoteKind();
            ln.AdditionalTailSampleKeys = parsedObject.AdditionalTailSampleKeys;
            ln.TailSampleKey = parsedObject.TailSampleKey;
            ln.TailSampleVolume = parsedObject.TailSampleVolume;
        }

        return hitObject;
    }

    internal static void PopulateTiming(IBeatmap output, IEnumerable<BmsBpmEvent> timingEvents)
    {
        output.ControlPointInfo.Clear();

        foreach (var timingEvent in timingEvents.GroupBy(e => e.Position).Select(g => g.Last()))
        {
            output.ControlPointInfo.Add(timingEvent.Time, new TimingControlPoint
            {
                BeatLength = 60000 / timingEvent.Bpm,
            });
        }
    }

    // An undecoded template has no resolved name; imported BeatmapInfo supplies its own.
    public override Beatmap CreateTemplateObject() => new BmsDecodedBeatmap { BeatmapInfo = { DifficultyName = string.Empty } };

    internal static Beatmap DecodeBytes(byte[] content, BeatmapInfo? beatmapInfo = null, Func<int, int>? randomValueSelector = null)
    {
        var decoder = new BmsBeatmapDecoder(randomValueSelector);
        var output = decoder.CreateTemplateObject();

        if (beatmapInfo != null)
            output.BeatmapInfo = beatmapInfo;

        if (Constant.IsBmsonFile(output.BeatmapInfo.Path))
        {
            var result = BmsonParser.Parse(content);
            applyParseResult(output, result);
            return output;
        }

        decoder.parseLinesInto(output, BmsChartParser.ReadAllLines(content), output.BeatmapInfo.Path);
        return output;
    }

    protected override void ParseStreamInto(LineBufferedReader stream, bool _, Beatmap output)
    {
        var lines = readLines(stream, output.BeatmapInfo.Path);
        parseLinesInto(output, lines, output.BeatmapInfo.Path);
    }

    private void parseLinesInto(Beatmap output, string[] lines, string? path)
    {
        applyParseResult(output, BmsChartParser.Parse(lines, path, decodeBranchSelector));
        if (output is BmsDecodedBeatmap decoded)
            decoded.RawLines = lines;
    }

    private static void applyParseResult(Beatmap output, BmsParseResult parseResult)
    {
        applyMetadata(output, parseResult);
        PopulateTiming(output, parseResult.TimingMap.BpmEvents);

        if (output is BmsDecodedBeatmap bmsOutput)
            bmsOutput.CopyFrom(parseResult);

        if (output is IBmsBeatmap bmsBeatmap)
        {
            foreach (var parsedObject in parseResult.HitObjects)
                output.HitObjects.Add(CreateHitObject(parsedObject, bmsBeatmap));
        }
    }

    private static string[] readLines(LineBufferedReader stream, string? path)
    {
        if (path != null && File.Exists(path))
            return BmsChartParser.ReadAllLines(File.ReadAllBytes(path));

        var lines = new List<string>();

        while (stream.ReadLine() is { } line)
            lines.Add(line);

        return lines.ToArray();
    }

    private static void applyMetadata(Beatmap output, BmsParseResult parseResult)
    {
        if (!string.IsNullOrWhiteSpace(parseResult.Title))
        {
            output.Metadata.Title = !string.IsNullOrWhiteSpace(parseResult.Subtitle)
                ? $"{parseResult.Title} - {parseResult.Subtitle}"
                : parseResult.Title;
        }

        if (parseResult.Artist != null)
        {
            output.Metadata.Artist = !string.IsNullOrWhiteSpace(parseResult.SubArtist)
                ? $"{parseResult.Artist} ({parseResult.SubArtist})"
                : parseResult.Artist;
        }

        // Source may already be set to the chart directory by the importer (external-audio mode).
        // Only set a fallback if it's still null.
        if (string.IsNullOrWhiteSpace(output.Metadata.Source))
            output.Metadata.Source = "BMS";

        if (!string.IsNullOrWhiteSpace(parseResult.Maker))
            output.Metadata.Author.Username = parseResult.Maker;

        if (string.IsNullOrWhiteSpace(output.Metadata.BackgroundFile))
            output.Metadata.BackgroundFile = firstSongSelectBackground(parseResult) ?? string.Empty;

        var tags = string.Join(" ",
            new[] { parseResult.Genre, parseResult.Url, parseResult.Email, parseResult.Comment }
                .Where(t => !string.IsNullOrWhiteSpace(t)));

        if (!string.IsNullOrWhiteSpace(tags))
            output.Metadata.Tags = string.IsNullOrWhiteSpace(output.Metadata.Tags)
                ? tags
                : $"{output.Metadata.Tags} {tags}";

        var difficulty = BmsDifficultyInfo.FromParseResult(parseResult);
        if (string.IsNullOrWhiteSpace(output.BeatmapInfo.DifficultyName))
            output.BeatmapInfo.DifficultyName = difficulty.ToDisplayName(Path.GetFileNameWithoutExtension(output.BeatmapInfo.Path));
        difficulty.WriteToOsuDifficulty(output.Difficulty);
        difficulty.WriteToOsuDifficulty(output.BeatmapInfo.Difficulty);
        BmsBeatmapStatistics.WriteScratchObjectCount(output,
            parseResult.HitObjects.Count(h => BmsLayout.IsScratchColumn(h.Column, parseResult.LayoutVariant)));
    }

    private static string? firstSongSelectBackground(BmsParseResult parseResult)
    {
        if (!string.IsNullOrWhiteSpace(parseResult.StageFile))
            return parseResult.StageFile;

        if (!string.IsNullOrWhiteSpace(parseResult.BackBmp))
            return parseResult.BackBmp;

        return !string.IsNullOrWhiteSpace(parseResult.Banner)
            ? parseResult.Banner
            : null;
    }
}
