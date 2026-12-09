using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using RhythmEngine.Profiles.Bms;
using RhythmEngine.Profiles.Common;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Difficulty;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.Media.Audio.Samples;

namespace osu.Game.Rulesets.BmsRuleset.BmsParser;

internal static class BmsonParser
{
    internal static BmsParseResult Parse(byte[] content, CancellationToken cancellationToken = default)
        => parse(content, cancellationToken, forImport: false, out _)!;

    internal static BmsImportSummary ParseImportSummary(byte[] content, CancellationToken cancellationToken = default)
    {
        parse(content, cancellationToken, forImport: true, out var summary);
        return summary!;
    }

    private static BmsParseResult? parse(byte[] content, CancellationToken cancellationToken, bool forImport, out BmsImportSummary? summary)
    {
        summary = null;
        cancellationToken.ThrowIfCancellationRequested();
        using var document = JsonDocument.Parse(content.AsMemory(content.AsSpan().StartsWith("\uFEFF"u8) ? 3 : 0));
        var root = document.RootElement;
        var legacy = !root.TryGetProperty("version", out var version) || version.ValueKind == JsonValueKind.String && version.GetString() == "0.21";
        if (legacy)
            root = BmsonLegacyReader.Normalize(root, cancellationToken);
        else if (version.ValueKind != JsonValueKind.String || !Regex.IsMatch(version.GetString()!, @"^1\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(\+[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$"))
            throw new InvalidDataException($"Unsupported BMSON version {version.GetRawText()}; expected a stable 1.x version or legacy 0.21.");

        var info = root.GetProperty("info");
        var initialBpm = positive(number(info, "init_bpm"), "init_bpm");
        var sourceRate = Math.Abs(number(info, "resolution", 240));
        if (sourceRate == 0)
            sourceRate = 240;
        if (sourceRate != Math.Truncate(sourceRate) || sourceRate > int.MaxValue)
            throw new InvalidDataException($"Invalid BMSON resolution {info.GetProperty("resolution").GetRawText()}; expected an integer with absolute value no greater than {int.MaxValue}.");

        var pulsesPerBeat = (int)sourceRate;
        var pulsesPerBar = 4L * pulsesPerBeat;
        var modeHint = text(info, "mode_hint", "beat-7k");
        var layout = BmsLayout.ParseModeHint(modeHint) ?? throw new InvalidDataException($"Unsupported BMSON mode_hint: {modeHint}.");
        var longNoteMode = readLongNoteMode(info, "ln_type", BmsLongNoteMode.LongNote);

        var (bpmEvents, stopEvents) = readTiming(root, initialBpm, pulsesPerBeat, cancellationToken);
        var timing = new BmsTimelineTimeConverter(bpmEvents, stopEvents);
        var sampleDefinitions = forImport ? null : new Dictionary<int, BmsSampleDefinition>();
        var objects = new Dictionary<(int Column, long Pulse), (long EndPulse, BmsLongNoteMode Mode, List<int>? Samples)>();
        var background = forImport ? null : new List<BmsSampleEvent>();
        var releases = new Dictionary<(int Column, long Pulse), List<int>?>();
        var invisible = new Dictionary<(int Column, long Pulse), BmsParsedHitObject>();
        var nextSampleId = 1;
        var judgeRank = number(info, "judge_rank", 100);
        if (judgeRank < 0)
            throw new InvalidDataException($"BMSON judge_rank must be non-negative; received {info.GetProperty("judge_rank").GetRawText()}.");

        var exRank = judgeRank / BmsEngineRules.RateForRank(layout, 2);
        long lastPulse = 0;

        foreach (var channel in array(root, "sound_channels", true))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var samplePath = resource(channel, "name");
            // Stable ordering keeps notes at the same pulse in their authored order.
            var notes = array(channel, "notes", true).Select(readNote).OrderBy(note => note.Pulse).ToArray();
            double sourceOffset = 0;
            var nextTime = !forImport && notes.Length > 0 ? timing.ProjectPositionToTime(fromPulse(notes[0].Pulse)) : 0;

            for (var first = 0; first < notes.Length;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var time = nextTime;
                var end = first;
                do
                {
                    if (!notes[end].Continue)
                        sourceOffset = 0;
                    end++;
                } while (end < notes.Length && notes[end].Pulse == notes[first].Pulse);

                double? endOffset = null;
                if (!forImport && end < notes.Length)
                {
                    nextTime = timing.ProjectPositionToTime(fromPulse(notes[end].Pulse));
                    endOffset = sourceOffset + nextTime - time;
                }
                var sampleId = checked(nextSampleId++);
                sampleDefinitions?.Add(sampleId, new BmsSampleDefinition(samplePath, sourceOffset, endOffset, ResumeInPreview: true));

                var hasPlayableNote = false;

                foreach (var note in notes.AsSpan(first, end - first))
                {
                    var endPulse = checked(note.Pulse + note.Length);
                    lastPulse = Math.Max(lastPulse, endPulse);
                    if (note.Lane == 0)
                        continue;

                    hasPlayableNote = true;
                    var column = mapColumn(note.Lane, layout, note.Pulse, samplePath);
                    var key = (column, note.Pulse);

                    if (note.Release)
                    {
                        if (!releases.TryGetValue(key, out var releaseSamples))
                            releases[key] = releaseSamples = forImport ? null : [];
                        if (releaseSamples != null && !releaseSamples.Contains(sampleId))
                            releaseSamples.Add(sampleId);
                        continue;
                    }

                    var mode = note.Length > 0 ? note.Mode : BmsLongNoteMode.Undefined;

                    if (objects.TryGetValue(key, out var existing))
                    {
                        if (existing.EndPulse != endPulse
                            || (existing.Mode == BmsLongNoteMode.Undefined ? longNoteMode : existing.Mode)
                            != (mode == BmsLongNoteMode.Undefined ? longNoteMode : mode))
                            throw new InvalidDataException($"Conflicting BMSON note lengths at x={note.Lane}, y={note.Pulse}.");

                        // IDs increase as channels are read; duplicate uses in this group share the last ID.
                        if (existing.Samples is { } samples && samples[^1] != sampleId)
                            samples.Add(sampleId);
                    }
                    else
                        objects.Add(key, (endPulse, mode, forImport ? null : [sampleId]));
                }

                if (!hasPlayableNote)
                    background?.Add(new BmsSampleEvent(time, sampleId, 100));
                sourceOffset = endOffset ?? sourceOffset;
                first = end;
            }
        }

        var hitObjects = new List<BmsParsedHitObject>(objects.Count);

        foreach (var (key, note) in objects)
        {
            var position = fromPulse(key.Pulse);
            var time = timing.ProjectPositionToTime(position);
            var isLongNote = note.EndPulse > key.Pulse;
            var tailSamples = isLongNote && releases.Remove((key.Column, note.EndPulse), out var samples) ? samples : null;
            hitObjects.Add(new BmsParsedHitObject(position, time, isLongNote ? timing.ProjectPositionToTime(fromPulse(note.EndPulse)) - time : 0,
                key.Column, note.Samples?[0] ?? 0, isLongNote, false, 0, tailSamples?[0])
            {
                LongNoteMode = note.Mode,
                AdditionalSampleKeys = note.Samples?.Skip(1).ToArray() ?? [],
                AdditionalTailSampleKeys = tailSamples?.Skip(1).ToArray() ?? [],
            });
        }

        if (releases.Count > 0)
            throw new InvalidDataException("BMSON release sound has no matching long-note endpoint.");

        readAuxiliaryChannels("key_channels", false);
        readAuxiliaryChannels("mine_channels", true);
        // Equal keys are rejected as overlapping below, so valid notes have a unique order.
        hitObjects.Sort(static (a, b) =>
        {
            var order = a.Position.CompareTo(b.Position);
            return order != 0 ? order : a.Column.CompareTo(b.Column);
        });

        foreach (var column in hitObjects.GroupBy(note => note.Column))
        {
            double previousEnd = -1;
            var previousPulse = fromPulse(-1);

            foreach (var note in column)
            {
                if (note.Position == previousPulse || note.StartTime < previousEnd)
                    throw new InvalidDataException($"Overlapping BMSON long notes in column {note.Column}.");

                previousEnd = note.StartTime + note.Duration;
                previousPulse = note.Position;
            }
        }

        double? total = legacy
            ? info.TryGetProperty("total", out var legacyTotal) && legacyTotal.ValueKind != JsonValueKind.Null
                ? Math.Abs(number(info, "total"))
                : null
            : BmsGaugeCalculator.CalculateDefaultTotal(hitObjects.Select((note, id) => BmsProfiles.CreateScoringOpportunities(id,
                    note.IsMine ? KeyNoteKind.Mine : note.IsLongNote
                        ? (note.LongNoteMode == BmsLongNoteMode.Undefined ? longNoteMode : note.LongNoteMode).ToNoteKind()
                        : KeyNoteKind.Tap).Length).Sum(),
                BmsGaugeProfileFamilyProvider.FromLayout(layout)) * Math.Abs(number(info, "total", 100)) / 100;
        var title = text(info, "title");
        var artist = text(info, "artist");
        var difficultyName = text(info, "chart_name");
        var level = (float)pulse(info, "level", 0);
        var firstNoteTime = forImport ? 0 : hitObjects.FirstOrDefault(note => !note.IsMine).StartTime;
        var bga = readBga(root, pulsesPerBeat, timing, firstNoteTime, ref lastPulse, forImport, cancellationToken);
        var preview = resource(info, "preview_music");
        var genre = text(info, "genre");
        var subtitle = text(info, "subtitle");
        var stageFile = resource(info, "eyecatch_image");
        var backgroundFile = resource(info, "back_image");
        var banner = resource(info, "banner_image");
        var credits = array(info, "subartists").Select(value => value.GetString() ?? string.Empty).ToArray();
        var explicitLines = root.TryGetProperty("lines", out var lines) && lines.ValueKind != JsonValueKind.Null;
        var sourceLines = array(root, "lines").Select(line => pulse(line, "y"));
        var sourceScroll = array(root, "scroll_events").Select((evt, index) => new BmsScrollEvent(fromPulse(pulse(evt, "y")), number(evt, "rate", 1), index));
        if (forImport)
        {
            foreach (var _ in sourceLines)
            {
            }
            foreach (var _ in sourceScroll)
            {
            }
            // Validate the same implicit measure count without allocating the bar-line array.
            if (!explicitLines || lines.GetArrayLength() == 0)
                _ = checked((int)(lastPulse / pulsesPerBar + 2));

            var timings = new List<BmsNoteTiming>(hitObjects.Count);
            var length = hitObjects.Count == 0 ? 0 : double.NegativeInfinity;
            var holds = 0;
            var scratch = 0;
            foreach (var note in hitObjects)
            {
                var end = note.StartTime + note.Duration;
                length = Math.Max(length, end);
                if (note.IsLongNote) holds++;
                if (BmsLayout.IsScratchColumn(note.Column, layout)) scratch++;
                if (!note.IsMine) timings.Add(new BmsNoteTiming(note.Column, note.StartTime, end));
            }

            summary = new BmsImportSummary(new BmsChartMetadata(artist, difficultyName,
                    layout, title, 2, total, level, longNoteMode, exRank),
                bpmEvents[0].Bpm, length, hitObjects.Count, holds, scratch, timings);
            return null;
        }

        var barLines = explicitLines
            ? sourceLines.Distinct().Order().ToArray()
            : regularLines(lastPulse, pulsesPerBar);
        var measureStarts = explicitLines
            ? barLines.Length > 0 ? barLines.Prepend(0).Distinct().ToArray() : regularLines(lastPulse, pulsesPerBar)
            : barLines;
        var measures = measureStarts.Select((start, index) =>
        {
            // Explicit lines can stop before the notes. Keep the remaining notes inside the
            // last practice measure without inventing additional visible bar lines.
            var length = index + 1 < measureStarts.Length ? measureStarts[index + 1] - start : Math.Max(pulsesPerBar, lastPulse - start);
            return new BmsMeasureInfo(index, fromPulse(start), fromPulse(length));
        }).ToList();
        foreach (var (key, note) in objects)
        {
            BmsMeasureInfo.IncludePracticePosition(measures, fromPulse(key.Pulse));
            if (note.EndPulse != key.Pulse)
                BmsMeasureInfo.IncludePracticePosition(measures, fromPulse(note.EndPulse));
        }
        var mainBpm = BmsTimingMap.FindMainBpm(bpmEvents, hitObjects.Where(note => !note.IsMine).Select(note => note.Position));
        var scrollEvents = sourceScroll.OrderBy(evt => evt.Position).ThenBy(evt => evt.Sequence).ToArray();
        var timingMap = BmsTimingMap.FromSortedEvents(measures.ToArray(), bpmEvents, stopEvents, scrollEvents, [], mainBpm,
            barLines: barLines.Select(fromPulse).ToArray(), projection: timing);

        var maker = credits.Select(credit => credit.Split(':', 2, StringSplitOptions.TrimEntries))
            .Where(credit => credit.Length == 2 && credit[0] == "chart").Select(credit => credit[1]);
        return new BmsParseResult(title, artist, level, 2, total,
            timingMap, layout, BmsLayout.GetTotalColumns(layout), sampleDefinitions!, background!.OrderBy(evt => evt.Time).ToArray(), hitObjects,
            [], new BmsTextEvents(null, []), bga!, preview, genre, subtitle,
            string.Join(", ", credits), string.Join(", ", maker), LockedLongNoteMode: longNoteMode,
            StageFile: stageFile, BackBmp: backgroundFile, Banner: banner, DefaultExRank: exRank)
        {
            ExplicitDifficultyName = difficultyName,
            InvisibleNotes = invisible.Values.OrderBy(note => note.Position).ThenBy(note => note.Column).ToArray(),
        };

        BmsPosition fromPulse(long pulse) => BmsPosition.FromPulse(pulse) / pulsesPerBeat;

        void readAuxiliaryChannels(string field, bool mine)
        {
            foreach (var channel in array(root, field))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sampleId = checked(nextSampleId++);
                var samplePath = resource(channel, "name");
                sampleDefinitions?.Add(sampleId, new BmsSampleDefinition(samplePath));

                foreach (var note in array(channel, "notes", true))
                {
                    var position = pulse(note, "y");
                    var lane = checked((int)pulse(note, "x"));
                    var column = mapColumn(lane, layout, position, samplePath);
                    var damage = mine ? number(note, "damage", 0) : 0;
                    if (damage < 0)
                        throw new InvalidDataException(
                            $"BMSON {field}.damage must be non-negative; received {note.GetProperty("damage").GetRawText()} at x={lane}, y={position}, sample=\"{samplePath}\".");

                    lastPulse = Math.Max(lastPulse, position);
                    if (forImport && !mine)
                        continue;

                    var sourcePosition = fromPulse(position);
                    var parsed = new BmsParsedHitObject(sourcePosition, timing.ProjectPositionToTime(sourcePosition), 0, column, sampleId,
                        false, mine, damage, null);
                    if (mine)
                        hitObjects.Add(parsed);
                    else
                        invisible[(column, position)] = parsed;
                }
            }
        }
    }

    private static (BmsBpmEvent[] Bpms, BmsStopEvent[] Stops) readTiming(
        JsonElement root, double initialBpm, int pulsesPerBeat, CancellationToken cancellationToken)
    {
        var bpms = array(root, "bpm_events").Select(evt => (Pulse: pulse(evt, "y"), Bpm: positive(number(evt, "bpm"), "bpm")))
            .GroupBy(evt => evt.Pulse).ToDictionary(group => group.Key, group => group.Last().Bpm);
        var stops = array(root, "stop_events").Select(evt => (Pulse: pulse(evt, "y"), Duration: pulse(evt, "duration")))
            .GroupBy(evt => evt.Pulse).ToDictionary(group => group.Key, group => group.Sum(evt => evt.Duration));
        var bpmEvents = new List<BmsBpmEvent> { new(default, initialBpm, 0) };
        var stopEvents = new List<BmsStopEvent>();
        var bpm = initialBpm;
        double time = 0;
        var previousPosition = default(BmsPosition);

        foreach (var sourcePulse in bpms.Keys.Concat(stops.Keys).Distinct().Order())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var position = BmsPosition.FromPulse(sourcePulse) / pulsesPerBeat;
            time += (position - previousPosition).ToDouble() * (60000 / bpm);

            if (bpms.TryGetValue(sourcePulse, out var nextBpm))
            {
                bpm = nextBpm;
                bpmEvents.Add(new BmsBpmEvent(position, bpm, time, bpmEvents.Count));
            }

            if (stops.TryGetValue(sourcePulse, out var stop))
            {
                var duration = (BmsPosition.FromPulse(stop) / pulsesPerBeat).ToDouble() * (60000 / bpm);
                stopEvents.Add(new BmsStopEvent(position, duration, stop, bpm, stopEvents.Count));
                time += duration;
            }

            previousPosition = position;
        }

        return (bpmEvents.ToArray(), stopEvents.ToArray());
    }

    private static BmsBgaTimeline? readBga(JsonElement root, int pulsesPerBeat, BmsTimelineTimeConverter timing, double firstNoteTime, ref long lastPulse, bool forImport, CancellationToken cancellationToken)
    {
        var definitions = new Dictionary<int, string>();
        var ids = new Dictionary<long, int>();
        var events = forImport ? null : new List<BmsBgaEvent>();

        if (root.TryGetProperty("bga", out var bga) && bga.ValueKind != JsonValueKind.Null)
        {
            foreach (var header in array(bga, "bga_header"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var id = pulse(header, "id");
                if (!ids.TryGetValue(id, out var key))
                    ids[id] = key = definitions.Count + 1;
                definitions[key] = resource(header, "name");
            }

            var sequences = new Dictionary<long, BmsBgaFrame[]>();

            foreach (var sequence in array(bga, "bga_sequence"))
            {
                sequences[pulse(sequence, "id")] = array(sequence, "sequence", true).Select(frame => new BmsBgaFrame(
                    pulse(frame, "time"), frame.TryGetProperty("id", out var id) && id.ValueKind != JsonValueKind.Null
                        ? resolveId(pulse(frame, "id"))
                        : null)).OrderBy(frame => frame.Offset).ToArray();
            }

            foreach (var (name, layer) in new[] { ("bga_events", BmsBgaLayer.Base), ("layer_events", BmsBgaLayer.Layer1), ("poor_events", BmsBgaLayer.Poor) })
            {
                foreach (var evt in array(bga, name))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var position = pulse(evt, "y");
                    var sourceIds = evt.TryGetProperty("id_set", out var set) && set.ValueKind != JsonValueKind.Null && set.GetArrayLength() > 0
                        ? set.EnumerateArray().Select(value => value.GetInt64()).ToArray()
                        : [pulse(evt, "id")];
                    var condition = text(evt, "condition");
                    var trigger = condition switch
                    {
                        "" => layer == BmsBgaLayer.Poor ? BmsBgaTrigger.Miss : BmsBgaTrigger.Always,
                        "play" => BmsBgaTrigger.Play,
                        "miss" => BmsBgaTrigger.Miss,
                        _ => throw new InvalidDataException($"Unsupported BMSON BGA condition: {condition}."),
                    };
                    var extended = sourceIds.Length > 1 || sourceIds.Any(sequences.ContainsKey) || condition.Length > 0;
                    BmsBgaAnimation? animation = null;
                    var key = 0;

                    if (extended)
                    {
                        var variants = sourceIds.Select(id => sequences.TryGetValue(id, out var frames)
                            ? frames
                            : new[] { new BmsBgaFrame(0, resolveId(id)), new BmsBgaFrame(500, null) }).ToArray();
                        animation = new BmsBgaAnimation(variants, trigger, checked((int)Math.Max(1, pulse(evt, "interval", 1))));
                    }
                    else
                        key = resolveId(sourceIds[0]);

                    lastPulse = Math.Max(lastPulse, position);
                    var sourcePosition = BmsPosition.FromPulse(position) / pulsesPerBeat;
                    events?.Add(new BmsBgaEvent(timing.ProjectPositionToTime(sourcePosition), sourcePosition, key, layer, events.Count) { Animation = animation });
                }
            }

            int resolveId(long id) => ids.TryGetValue(id, out var key)
                ? key
                : throw new InvalidDataException("BMSON BGA event references an undefined image.");
        }

        var info = root.GetProperty("info");
        addStaticImage(resource(info, "back_image"), BmsBgaLayer.Background, double.PositiveInfinity);
        addStaticImage(resource(info, "title_image"), BmsBgaLayer.Title, firstNoteTime);

        void addStaticImage(string path, BmsBgaLayer layer, double until)
        {
            if (string.IsNullOrEmpty(path))
                return;

            var key = definitions.Count + 1;
            definitions[key] = path;
            events?.Add(new BmsBgaEvent(double.MinValue, default, key, layer, events.Count) { EndTime = until });
        }

        return events == null ? null : new BmsBgaTimeline(definitions, new Dictionary<int, BmsBgaDefinition>(), events.OrderBy(evt => evt.Time).ThenBy(evt => evt.Sequence).ToArray(), [], BmsPoorBgaMode.Replace);
    }

    private static Note readNote(JsonElement value)
    {
        return new Note(checked((int)pulse(value, "x", 0)), pulse(value, "y"), pulse(value, "l", 0),
            value.TryGetProperty("c", out var continuation) && continuation.GetBoolean(),
            value.TryGetProperty("up", out var release) && release.GetBoolean(), readLongNoteMode(value, "t", BmsLongNoteMode.Undefined));
    }

    private static BmsLongNoteMode readLongNoteMode(JsonElement parent, string field, BmsLongNoteMode fallback)
    {
        var value = pulse(parent, field, 0);
        return value switch
        {
            0 => fallback,
            >= 1 and <= 3 => (BmsLongNoteMode)value,
            _ => throw new InvalidDataException($"Invalid BMSON {field}={value}; expected 0, 1 (LN), 2 (CN), or 3 (HCN)."),
        };
    }

    private static int mapColumn(int lane, BmsLayoutVariant layout, long position, string samplePath) => layout switch
    {
        BmsLayoutVariant.Popn9K when lane is >= 1 and <= 9 => lane - 1,
        BmsLayoutVariant.Popn5K when lane is >= 1 and <= 5 => lane - 1,
        _ when BmsLayout.IsKeyboard(layout)
               && lane >= 1 && lane <= BmsLayout.GetTotalColumns(layout) => lane - 1,
        BmsLayoutVariant.Bms5K when lane == 8 => 0,
        BmsLayoutVariant.Bms5K when lane is >= 1 and <= 5 => lane,
        BmsLayoutVariant.Bme7K when lane == 8 => 0,
        BmsLayoutVariant.Bme7K when lane is >= 1 and <= 7 => lane,
        BmsLayoutVariant.Bms5KDouble when lane == 8 => 0,
        BmsLayoutVariant.Bms5KDouble when lane == 16 => 11,
        BmsLayoutVariant.Bms5KDouble when lane is >= 1 and <= 5 => lane,
        BmsLayoutVariant.Bms5KDouble when lane is >= 9 and <= 13 => lane - 3,
        BmsLayoutVariant.Bme7KDouble when lane == 8 => 0,
        BmsLayoutVariant.Bme7KDouble when lane == 16 => 15,
        BmsLayoutVariant.Bme7KDouble when lane is >= 1 and <= 7 => lane,
        BmsLayoutVariant.Bme7KDouble when lane is >= 9 and <= 15 => lane - 1,
        _ => throw new InvalidDataException($"Unsupported BMSON lane x={lane} at y={position} for {layout} ({BmsLayout.GetTotalColumns(layout)} columns), sample=\"{samplePath}\"."),
    };

    private static long[] regularLines(long lastPulse, long pulsesPerBar)
    {
        var count = checked((int)(lastPulse / pulsesPerBar + 2));
        return Enumerable.Range(0, count).Select(index => (long)index * pulsesPerBar).ToArray();
    }

    private static IEnumerable<JsonElement> array(JsonElement parent, string name, bool required = false)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            if (required)
                throw new InvalidDataException($"Missing BMSON {name} array.");

            return [];
        }

        if (value.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException($"BMSON {name} must be an array.");

        return value.EnumerateArray();
    }

    private static string text(JsonElement parent, string name, string fallback = "") =>
        parent.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetString() ?? fallback : fallback;

    private static double number(JsonElement parent, string name, double? fallback = null)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return fallback ?? throw new InvalidDataException($"Missing BMSON {name}.");

        if (!value.TryGetDouble(out var result) || !double.IsFinite(result))
            throw new InvalidDataException($"BMSON {name} must be a finite number; received {value.GetRawText()}.");

        return result;
    }

    private static long pulse(JsonElement parent, string name, long? fallback = null)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return fallback ?? throw new InvalidDataException($"Missing BMSON {name}.");

        if (!value.TryGetInt64(out var result) || result < 0)
            throw new InvalidDataException($"BMSON {name} must be a non-negative integer; received {value.GetRawText()}.");

        return result;
    }

    private static double positive(double value, string name) => value > 0 ? value : throw new InvalidDataException($"BMSON {name} must be positive; received {value}.");

    private static string resource(JsonElement parent, string name)
    {
        var path = text(parent, name).Replace('\\', '/');
        if (path.IndexOfAny(['\0', ':']) >= 0 || path.StartsWith('/') || path.Split('/').Contains(".."))
            throw new InvalidDataException($"Unsafe BMSON resource path: {path}.");

        return path;
    }

    private readonly record struct Note(int Lane, long Pulse, long Length, bool Continue, bool Release, BmsLongNoteMode Mode);
}
