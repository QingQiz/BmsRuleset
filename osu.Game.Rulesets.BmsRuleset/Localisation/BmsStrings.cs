using System;
using System.Collections;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Resources;
using osu.Framework.Localisation;

namespace osu.Game.Rulesets.BmsRuleset.Localisation;

public static class BmsStrings
{
    public static LocalisableString StageColumnSettings => get("stage_column_settings");

    public static LocalisableString StageKeepTotalWidth => get("stage_keep_total_width");

    public static LocalisableString StageKeepTotalWidthDescription => get("stage_keep_total_width_description");

    public static LocalisableString StageBoundarySettings => get("stage_boundary_settings");

    public static LocalisableString StageJudgementLineSettings => get("stage_judgement_line_settings");

    public static LocalisableString StageMeasureLineSettings => get("stage_measure_line_settings");

    public static LocalisableString StageBorderSettings => get("stage_border_settings");

    public static LocalisableString StageGapNumber(LocalisableString left, LocalisableString right) => get("stage_gap_number", left, right);

    public static LocalisableString StageGapBoundary(LocalisableString left, LocalisableString right) => get("stage_gap_boundary", left, right);

    public static LocalisableString StageNoteWidthForHeightScale => get("stage_note_width_for_height_scale");

    public static LocalisableString StageHitLightScale => get("stage_hit_light_scale");

    public static LocalisableString StageHoldLightScale => get("stage_hold_light_scale");

    public static LocalisableString StageHitTargetHeight => get("stage_hit_target_height");

    public static LocalisableString StageShowMeasureLines => get("stage_show_measure_lines");

    public static LocalisableString StageColumnNumber(int value) => get("stage_column_number", value);

    public static LocalisableString StageScratchColumn => get("stage_scratch_column");

    public static LocalisableString StageColumn(LocalisableString label) => get("stage_column", label);

    public static LocalisableString StageColumnWidth => get("stage_column_width");

    public static LocalisableString StageGap => get("stage_gap");

    public static LocalisableString StageSeparator => get("stage_separator");

    public static LocalisableString StageSeparatorColour => get("stage_separator_colour");

    public static LocalisableString StageBarHeight => get("stage_bar_height");

    public static LocalisableString StageBarColour => get("stage_bar_colour");

    public static LocalisableString StageUseSkin => get("stage_use_skin");

    public static LocalisableString StageUseSkinImage(string image) => get("stage_use_skin_image", image);

    public static LocalisableString StageLaneGeometry => get("stage_lane_geometry");

    public static LocalisableString StageLaneImages => get("stage_lane_images");

    public static LocalisableString SkinEditorRestoreDefault => get("skin_editor_restore_default");

    public static LocalisableString StageApplyToAllColumns => get("stage_apply_to_all_columns");

    public static LocalisableString StageApplyToAllGaps => get("stage_apply_to_all_gaps");

    public static LocalisableString StageApplyToAllSeparators => get("stage_apply_to_all_separators");

    public static LocalisableString StageGlobalSettings => get("stage_global_settings");

    public static LocalisableString StageHitTarget => get("stage_hit_target");

    public static LocalisableString StageLeftBorder => get("stage_left_border");

    public static LocalisableString StageRightBorder => get("stage_right_border");

    public static LocalisableString StageBottomBorder => get("stage_bottom_border");

    public static LocalisableString StageColumnBackground => get("stage_column_background");

    public static LocalisableString StageNote => get("stage_note");

    public static LocalisableString StageHoldHead => get("stage_hold_head");

    public static LocalisableString StageHoldBody => get("stage_hold_body");

    public static LocalisableString StageHoldTail => get("stage_hold_tail");

    public static LocalisableString StageMine => get("stage_mine");

    public static LocalisableString StageKey => get("stage_key");

    public static LocalisableString StageKeyDown => get("stage_key_down");

    public static LocalisableString StageLight => get("stage_light");

    public static LocalisableString StageHitLight => get("stage_hit_light");

    public static LocalisableString StageHoldLight => get("stage_hold_light");

    public static LocalisableString BmsSingleLayout(int value) => get("bms_single_layout", value);

    public static LocalisableString BmsRightScratchLayout(int value) => get("bms_right_scratch_layout", value);

    public static LocalisableString BmsDoubleLayout(int value) => get("bms_double_layout", value);

    public static LocalisableString ModManiaProfileName => get("mod_mania_profile_name");

    public static LocalisableString ModManiaProfile => get("mod_mania_profile");

    public static LocalisableString ModMalodyProfileName => get("mod_malody_profile_name");

    public static LocalisableString ModMalodyProfileAcronym => get("mod_malody_profile_acronym");

    public static LocalisableString ModMalodyProfile => get("mod_malody_profile");

    public static LocalisableString MalodyClient => get("malody_client");

    public static LocalisableString MalodyClientDescription => get("malody_client_description");

    public static LocalisableString MalodyClassicPc => get("malody_classic_pc");

    public static LocalisableString MalodyClassicMobile => get("malody_classic_mobile");

    public static LocalisableString MalodyVStandard => get("malody_v_standard");

    public static LocalisableString MalodyVPro => get("malody_v_pro");

    public static LocalisableString MalodyJudge => get("malody_judge");

    public static LocalisableString MalodyJudgeAcronym => get("malody_judge_acronym");

    public static LocalisableString MalodyJudgeDescription => get("malody_judge_description");

    public static LocalisableString MalodyAmateur => get("malody_amateur");

    public static LocalisableString MalodyBeginner => get("malody_beginner");

    public static LocalisableString MalodyClimber => get("malody_climber");

    public static LocalisableString MalodyDancer => get("malody_dancer");

    public static LocalisableString MalodyExpert => get("malody_expert");

    public static LocalisableString MalodyBest => get("malody_best");

    public static LocalisableString MalodyCool => get("malody_cool");

    public static LocalisableString MalodyGood => get("malody_good");

    public static LocalisableString MalodyMiss => get("malody_miss");

    public static LocalisableString MalodyUnscored => get("malody_unscored");

    public static LocalisableString ManiaOverallDifficulty => get("mania_overall_difficulty");

    public static LocalisableString ManiaDrainRate => get("mania_drain_rate");

    public static LocalisableString ManiaDifficultyDescription => get("mania_difficulty_description");

    public static LocalisableString ManiaOverallDifficultyDescription => get("mania_overall_difficulty_description");

    public static LocalisableString ManiaDrainRateDescription => get("mania_drain_rate_description");

    public static LocalisableString ManiaUseLazer => get("mania_use_lazer");

    public static LocalisableString ManiaUseLazerDescription => get("mania_use_lazer_description");

    public static LocalisableString PracticeMeasure(int measure) => get("practice_measure", measure);

    internal static LocalisableString PracticeNoteInterval(int numerator, int denominator) => get("practice_note_interval", numerator, denominator);

    public static LocalisableString PracticeDensityWindow(double startMs, double endMs, double notesPerSecond)
        => get("practice_density_window", PracticeTime(startMs), PracticeTime(endMs), notesPerSecond);

    public static LocalisableString PracticeInvalidTime => get("practice_invalid_time");

    public static LocalisableString PracticeChartTitle(string title, string difficulty) => get("practice_chart_title", title, difficulty);

    public static LocalisableString Practice => get("practice");

    public static LocalisableString PracticeSelectRange => get("practice_select_range");

    public static LocalisableString PracticeSetStart => get("practice_set_start");

    public static LocalisableString PracticeSetEnd => get("practice_set_end");

    public static LocalisableString PracticeLocateStart => get("practice_locate_start");

    public static LocalisableString PracticeLocateEnd => get("practice_locate_end");

    public static LocalisableString PracticeSkipResults => get("practice_skip_results");

    public static LocalisableString PracticeSkipResultsDescription => get("practice_skip_results_description");

    public static LocalisableString PracticeReturnToSettings => get("practice_return_to_settings");

    public static LocalisableString PracticeNextAttempt => get("practice_next_attempt");

    public static LocalisableString PracticeCountIn => get("practice_count_in");

    public static LocalisableString PracticeCountInOff => get("practice_count_in_off");

    public static LocalisableString PracticeLeadIn => get("practice_lead_in");

    public static LocalisableString PracticeSeconds(int seconds) => get("practice_seconds", seconds);

    public static LocalisableString PracticeBegin => get("practice_begin");

    public static LocalisableString PracticeFullChart => get("practice_full_chart");

    public static LocalisableString PracticeFitRange => get("practice_fit_range");

    public static LocalisableString PracticeZoomIn => get("practice_zoom_in");

    public static LocalisableString PracticeZoomOut => get("practice_zoom_out");

    public static LocalisableString PracticeViewHint => get("practice_view_hint");

    public static LocalisableString PracticeInvalidRange => get("practice_invalid_range");

    public static LocalisableString PracticeLoading => get("practice_loading");

    public static LocalisableString PracticePreparing => get("practice_preparing");

    public static LocalisableString PracticePaused => get("practice_paused");

    public static LocalisableString PracticeRetry => get("practice_retry");

    public static LocalisableString PracticeCompleted => get("practice_completed");

    public static LocalisableString PracticeAborted => get("practice_aborted");

    public static LocalisableString PracticeLoadingFailed => get("practice_loading_failed");

    public static LocalisableString PracticeOverallResults => get("practice_overall_results");

    public static LocalisableString PracticeCompletedAttempts(int attempts) => get("practice_completed_attempts", attempts);

    public static LocalisableString PracticeAttemptMetrics(LocalisableString scoreLabel, double? score, int combo, double health) => get("practice_attempt_metrics", scoreLabel, ResultNumber(score), combo, health * 100);

    public static LocalisableString PracticeInputTime(double milliseconds) => get("practice_input_time", milliseconds / 1000);

    public static LocalisableString PracticeTime(double milliseconds) => get("practice_time", milliseconds / 1000);

    public static LocalisableString PracticeViewDuration(double milliseconds) => get("practice_view_duration", milliseconds / 1000);

    public static LocalisableString PracticeCountdownNumber(int seconds) => get("practice_countdown_number", seconds);

    public static LocalisableString PracticeAttempt(int attempt) => get("practice_attempt", attempt);

    public static LocalisableString PracticeRangeSummary(int notes, double duration, double rate) => get("practice_range_summary", notes, duration / 1000, rate);

    public static LocalisableString PracticeTiming(int fast, int slow) => get("practice_timing", fast, slow);

    public static LocalisableString PracticeStartLine => get("practice_start_line");

    public static LocalisableString PracticeEndLine => get("practice_end_line");

    public static LocalisableString ReplayVisualizerReplayOnly => get("replay_visualizer_replay_only");

    public static LocalisableString ReplayVisualizerReplayOnlyDescription => get("replay_visualizer_replay_only_description");

    public static LocalisableString ReplayVisualizerTimeRange => get("replay_visualizer_time_range");

    public static LocalisableString ReplayVisualizerTimeRangeDescription => get("replay_visualizer_time_range_description");

    public static LocalisableString ReplayVisualizerShowNotes => get("replay_visualizer_show_notes");

    public static LocalisableString ReplayVisualizerShowNotesDescription => get("replay_visualizer_show_notes_description");

    public static LocalisableString ReplayVisualizerShowInputs => get("replay_visualizer_show_inputs");

    public static LocalisableString ReplayVisualizerShowInputsDescription => get("replay_visualizer_show_inputs_description");

    public static LocalisableString ReplayVisualizerBackgroundOpacity => get("replay_visualizer_background_opacity");

    public static LocalisableString ReplayVisualizerBackgroundOpacityDescription => get("replay_visualizer_background_opacity_description");

    private const string resource_prefix = "osu.Game.Rulesets.BmsRuleset.Resources.Localisation.BmsStrings";

    private static readonly FrozenDictionary<string, (string English, string Chinese)> templates = loadTemplates();

    public static LocalisableString Layout => get("layout");

    public static LocalisableString PopnLayout(int keys) => get("popn_layout", keys);
    public static LocalisableString PopnDoubleLayout(int keys) => get("popn_double_layout", keys);
    public static LocalisableString KeyboardLayout(int keys) => get("keyboard_layout", keys);
    public static LocalisableString KeyboardDoubleLayout(int keys) => get("keyboard_double_layout", keys);
    public static LocalisableString GenericLayout(int keys) => get("generic_layout", keys);
    public static LocalisableString ActionKeyboardKey1 => get("action_keyboard_key", 1);
    public static LocalisableString ActionKeyboardKey2 => get("action_keyboard_key", 2);
    public static LocalisableString ActionKeyboardKey3 => get("action_keyboard_key", 3);
    public static LocalisableString ActionKeyboardKey4 => get("action_keyboard_key", 4);
    public static LocalisableString ActionKeyboardKey5 => get("action_keyboard_key", 5);
    public static LocalisableString ActionKeyboardKey6 => get("action_keyboard_key", 6);
    public static LocalisableString ActionKeyboardKey7 => get("action_keyboard_key", 7);
    public static LocalisableString ActionKeyboardKey8 => get("action_keyboard_key", 8);
    public static LocalisableString ActionKeyboardKey9 => get("action_keyboard_key", 9);
    public static LocalisableString ActionKeyboardKey10 => get("action_keyboard_key", 10);
    public static LocalisableString ActionKeyboardKey11 => get("action_keyboard_key", 11);
    public static LocalisableString ActionKeyboardKey12 => get("action_keyboard_key", 12);
    public static LocalisableString ActionKeyboardKey13 => get("action_keyboard_key", 13);
    public static LocalisableString ActionKeyboardKey14 => get("action_keyboard_key", 14);
    public static LocalisableString ActionKeyboardKey15 => get("action_keyboard_key", 15);
    public static LocalisableString ActionKeyboardKey16 => get("action_keyboard_key", 16);
    public static LocalisableString ActionKeyboardKey17 => get("action_keyboard_key", 17);
    public static LocalisableString ActionKeyboardKey18 => get("action_keyboard_key", 18);
    public static LocalisableString ActionKeyboardKey19 => get("action_keyboard_key", 19);
    public static LocalisableString ActionKeyboardKey20 => get("action_keyboard_key", 20);
    public static LocalisableString ActionKeyboardKey21 => get("action_keyboard_key", 21);
    public static LocalisableString ActionKeyboardKey22 => get("action_keyboard_key", 22);
    public static LocalisableString ActionKeyboardKey23 => get("action_keyboard_key", 23);
    public static LocalisableString ActionKeyboardKey24 => get("action_keyboard_key", 24);
    public static LocalisableString ActionKeyboardKey25 => get("action_keyboard_key", 25);
    public static LocalisableString ActionKeyboardKey26 => get("action_keyboard_key", 26);
    public static LocalisableString ActionKeyboardKey27 => get("action_keyboard_key", 27);
    public static LocalisableString ActionKeyboardKey28 => get("action_keyboard_key", 28);
    public static LocalisableString ActionKeyboardKey29 => get("action_keyboard_key", 29);
    public static LocalisableString ActionKeyboardKey30 => get("action_keyboard_key", 30);
    public static LocalisableString ActionKeyboardKey31 => get("action_keyboard_key", 31);
    public static LocalisableString ActionKeyboardKey32 => get("action_keyboard_key", 32);
    public static LocalisableString ActionKeyboardKey33 => get("action_keyboard_key", 33);
    public static LocalisableString ActionKeyboardKey34 => get("action_keyboard_key", 34);
    public static LocalisableString ActionKeyboardKey35 => get("action_keyboard_key", 35);
    public static LocalisableString ActionKeyboardKey36 => get("action_keyboard_key", 36);
    public static LocalisableString ActionKeyboardKey37 => get("action_keyboard_key", 37);
    public static LocalisableString ActionKeyboardKey38 => get("action_keyboard_key", 38);
    public static LocalisableString ActionKeyboardKey39 => get("action_keyboard_key", 39);
    public static LocalisableString ActionKeyboardKey40 => get("action_keyboard_key", 40);
    public static LocalisableString ActionKeyboardKey41 => get("action_keyboard_key", 41);
    public static LocalisableString ActionKeyboardKey42 => get("action_keyboard_key", 42);
    public static LocalisableString ActionKeyboardKey43 => get("action_keyboard_key", 43);
    public static LocalisableString ActionKeyboardKey44 => get("action_keyboard_key", 44);
    public static LocalisableString ActionKeyboardKey45 => get("action_keyboard_key", 45);
    public static LocalisableString ActionKeyboardKey46 => get("action_keyboard_key", 46);
    public static LocalisableString ActionKeyboardKey47 => get("action_keyboard_key", 47);
    public static LocalisableString ActionKeyboardKey48 => get("action_keyboard_key", 48);
    public static LocalisableString ActionKeyboardKey49 => get("action_keyboard_key", 49);
    public static LocalisableString ActionKeyboardKey50 => get("action_keyboard_key", 50);
    public static LocalisableString ActionKeyboardKey51 => get("action_keyboard_key", 51);
    public static LocalisableString ActionKeyboardKey52 => get("action_keyboard_key", 52);
    public static LocalisableString ActionKeyboardKey53 => get("action_keyboard_key", 53);
    public static LocalisableString ActionKeyboardKey54 => get("action_keyboard_key", 54);
    public static LocalisableString ActionKeyboardKey55 => get("action_keyboard_key", 55);
    public static LocalisableString ActionKeyboardKey56 => get("action_keyboard_key", 56);
    public static LocalisableString ActionKeyboardKey57 => get("action_keyboard_key", 57);
    public static LocalisableString ActionKeyboardKey58 => get("action_keyboard_key", 58);
    public static LocalisableString ActionKeyboardKey59 => get("action_keyboard_key", 59);
    public static LocalisableString ActionKeyboardKey60 => get("action_keyboard_key", 60);
    public static LocalisableString ActionKeyboardKey61 => get("action_keyboard_key", 61);
    public static LocalisableString ActionKeyboardKey62 => get("action_keyboard_key", 62);
    public static LocalisableString ActionKeyboardKey63 => get("action_keyboard_key", 63);
    public static LocalisableString ActionKeyboardKey64 => get("action_keyboard_key", 64);

    public static LocalisableString ShowInvisibleNotes => get("show_invisible_notes");

    public static LocalisableString ShowInvisibleNotesHint => get("show_invisible_notes_hint");

    public static LocalisableString Health => get("health");

    public static LocalisableString GaugeName(string type) => get($"gauge_name_{type}");

    public static LocalisableString GaugeHistory => get("gauge_history");

    public static LocalisableString Timeline => get("timeline");

    public static LocalisableString TimelineTime(double seconds)
    {
        var rounded = (int)Math.Round(seconds);
        return get("timeline_time", rounded / 60, rounded % 60);
    }

    public static LocalisableString HitScatter => get("hit_scatter");

    public static LocalisableString HitOffset => get("hit_offset");

    public static LocalisableString ResultTimingPress => get("result_timing_press");

    public static LocalisableString ResultTimingRelease => get("result_timing_release");

    public static LocalisableString ResultStatisticsRequireReplay => get("result_statistics_require_replay");

    public static LocalisableString ResultStatisticsUnavailable => get("result_statistics_unavailable");

    public static LocalisableString ResultProfileBms => get("result_profile_bms");

    public static LocalisableString ResultSimulate => get("result_simulate");

    public static LocalisableString ResultOriginal => get("result_original");

    public static LocalisableString ResultRestore => get("result_restore");

    public static LocalisableString ResultSimulatedProfile(LocalisableString name) => get("result_simulated_profile", name);

    public static LocalisableString ResultSimulating => get("result_simulating");

    public static LocalisableString ResultSimulationRequiresReplay => get("result_simulation_requires_replay");

    public static LocalisableString ResultSimulationFailed => get("result_simulation_failed");

    public static LocalisableString Lr2Beta3 => get("lr2_beta3");

    public static LocalisableString Lr2Oraja => get("lr2_oraja");

    public static LocalisableString ManiaLazer => get("mania_lazer");

    public static LocalisableString ManiaStable => get("mania_stable");

    public static LocalisableString ManiaProfileSummary(LocalisableString client, float od) => get("mania_profile_summary", client, DifficultyAttributeAcronym("od"), od);

    public static LocalisableString MalodyProfileSummary(LocalisableString client, LocalisableString judge) => get("malody_profile_summary", client, judge);

    public static LocalisableString ResultAccuracy => get("result_accuracy");

    public static LocalisableString ResultCombo => get("result_combo");

    public static LocalisableString ResultJudgements => get("result_judgements");

    public static LocalisableString ResultCompareBest => get("result_compare_best");

    public static LocalisableString ResultComparisonClose => get("result_comparison_close");

    public static LocalisableString ResultComparisonLoading => get("result_comparison_loading");

    public static LocalisableString ResultComparisonEmpty => get("result_comparison_empty");

    public static LocalisableString ResultComparisonUnavailable => get("result_comparison_unavailable");

    public static LocalisableString ResultComparisonCurrent => get("result_comparison_current");

    public static LocalisableString ResultComparisonBest => get("result_comparison_best");

    public static LocalisableString ResultComparisonDifference => get("result_comparison_difference");

    public static LocalisableString ResultSignedNumber(double value) => get("result_signed_number", value);

    public static LocalisableString ResultOffsetTick(double milliseconds) => get("result_offset_tick", milliseconds);

    public static LocalisableString ResultComparisonPercentageDifference(double value) => get("result_comparison_percentage_difference", value * 100);

    public static LocalisableString ResultComparisonDate(DateTimeOffset date) => get("result_comparison_date", date);

    public static LocalisableString ResultBeatmap => get("result_beatmap");

    public static LocalisableString ResultRating => get("result_rating");

    public static LocalisableString ResultScore => get("result_score");

    public static LocalisableString RankLetter(string letter) => get($"rank_letter_{letter}");

    public static LocalisableString ManiaJudgement(Scoring.HitResult result) => get($"mania_judgement_{result.ToString().ToLowerInvariant()}");

    public static LocalisableString ResultNumber(double? value) => value.HasValue ? get("result_number", value.Value) : LeaderboardUnknown;

    public static LocalisableString ResultMaximum(double value) => get("result_maximum", value);

    public static LocalisableString ResultPercentage(double value) => get("result_percentage", value);

    public static LocalisableString GaugeAxisPercentage(double value) => get("gauge_axis_percentage", value);

    public static LocalisableString ResultJudgement(Scoring.HitResult result) => get($"result_judgement_{result.ToString().ToLowerInvariant()}");

    public static LocalisableString LeaderboardPosition(int position) => get("leaderboard_position", position);

    public static LocalisableString LeaderboardPosition(string position) => get("leaderboard_position", position);

    public static LocalisableString LeaderboardUnknown => get("leaderboard_unknown");

    public static LocalisableString LeaderboardGrade(LocalisableString grade) => get("leaderboard_grade", grade);

    public static LocalisableString LeaderboardClearStatus => get("leaderboard_clear_status");

    public static LocalisableString LeaderboardLamp(UI.SongSelect.Lamp.BmsLamp lamp) => get($"leaderboard_lamp_{lamp.ToString().ToLowerInvariant()}");

    public static LocalisableString LeaderboardFraction(double? value, double maximum) => value.HasValue ? get("leaderboard_fraction", value.Value, maximum) : LeaderboardUnknown;

    public static LocalisableString LeaderboardDate(DateTimeOffset date, bool use24HourTime) => get(use24HourTime ? "leaderboard_date_24" : "leaderboard_date_12", date);

    public static LocalisableString LeaderboardRelativeTime(LocalisableString relativeTime) => get("leaderboard_relative_time", relativeTime);

    public static LocalisableString LeaderboardTimeAgo(DateTimeOffset date, DateTimeOffset now)
    {
        if (date.Date == default)
            return LeaderboardUnknown;

        var elapsed = now - date;
        if (elapsed.TotalMinutes < 1)
            return get("leaderboard_time_just_now");
        if (elapsed.TotalHours < 1)
            return get("leaderboard_time_minutes_ago", (int)elapsed.TotalMinutes);
        if (elapsed.TotalDays < 1)
            return get("leaderboard_time_hours_ago", (int)elapsed.TotalHours);

        date = date.ToUniversalTime();
        now = now.ToUniversalTime();
        var months = (now.Year - date.Year) * 12 + now.Month - date.Month;
        if (date.AddMonths(months) > now)
            months--;

        if (months < 1)
            return get("leaderboard_time_days_ago", (int)elapsed.TotalDays);
        if (months < 12)
            return get("leaderboard_time_months_ago", months);

        return get("leaderboard_time_years_ago", months / 12);
    }

    public static LocalisableString LeaderboardUseMods => get("leaderboard_use_mods");

    public static LocalisableString LeaderboardCopyLink => get("leaderboard_copy_link");

    public static LocalisableString LeaderboardWatchReplay => get("leaderboard_watch_replay");

    public static LocalisableString LeaderboardExport => get("leaderboard_export");

    public static LocalisableString LeaderboardDelete => get("leaderboard_delete");

    public static LocalisableString LeaderboardDeleteConfirmation => get("leaderboard_delete_confirmation");

    public static LocalisableString DifficultyAttribute(string acronym, float value) => get("difficulty_attribute", acronym, value);

    public static LocalisableString DifficultyLength(LocalisableString duration) => get("difficulty_length", duration);

    public static LocalisableString DifficultyBpm(double bpm) => get("difficulty_bpm", bpm);

    public static LocalisableString ExScore => get("exscore");

    public static LocalisableString MaxCombo => get("max_combo");

    public static LocalisableString StandardDeviation(double value) => get("standard_deviation", value);

    public static LocalisableString ScrollSpeed => get("scroll_speed");

    public static LocalisableString ScrollSpeedHint => get("scroll_speed_hint");

    public static LocalisableString ScrollSpeedValue(double speed, double duration, int greenNumber) => get("scroll_speed_value", speed, duration, greenNumber);

    public static LocalisableString ReferenceBpm => get("reference_bpm");

    public static LocalisableString SoftConstant => get("soft_constant");

    public static LocalisableString SoftConstantHint => get("soft_constant_hint");

    public static LocalisableString SoftConstantFadeIn => get("soft_constant_fade_in");

    public static LocalisableString SoftConstantFadeInHint => get("soft_constant_fade_in_hint");

    public static LocalisableString JudgementAlgorithm => get("judgement_algorithm");

    public static LocalisableString JudgementAlgorithmHint => get("judgement_algorithm_hint");

    public static LocalisableString JudgementAlgorithmCombo => get("judgement_algorithm_combo");

    public static LocalisableString JudgementAlgorithmDuration => get("judgement_algorithm_duration");

    public static LocalisableString JudgementAlgorithmLowest => get("judgement_algorithm_lowest");

    public static LocalisableString JudgementAlgorithmScore => get("judgement_algorithm_score");

    public static LocalisableString BgaDim => get("bga_dim");

    public static LocalisableString VisualOffset => get("visual_offset");

    public static LocalisableString BmsVisualOffset => get("bms_visual_offset");

    public static LocalisableString LongNoteTailVisualOffset => get("long_note_tail_visual_offset");

    public static LocalisableString MeanOffsetMilliseconds(double value) => get("mean_offset_milliseconds", value);

    public static LocalisableString OffsetMilliseconds(double value) => get("offset_milliseconds", value);

    public static LocalisableString VisualOffsetTooltip(double value) => value switch
    {
        > 0 => get("visual_offset_earlier", value),
        < 0 => get("visual_offset_later", value),
        _ => OffsetMilliseconds(value),
    };

    public static LocalisableString LongNoteTailVisualOffsetTooltip(double value) => value switch
    {
        > 0 => get("long_note_tail_visual_offset_earlier", value),
        _ => OffsetMilliseconds(value),
    };

    public static LocalisableString VisualOffsetSuggestionNote => get("visual_offset_suggestion_note");

    public static LocalisableString VisualOffsetSuggestionCorrect(int plays) => get("visual_offset_suggestion_correct", plays);

    public static LocalisableString VisualOffsetSuggestionReceived(int plays, LocalisableString value) =>
        get("visual_offset_suggestion_received", plays, value);

    public static LocalisableString ApplySuggestedVisualOffset => get("apply_suggested_visual_offset");

    public static LocalisableString AdjustVisualOffsetAutomatically => get("adjust_visual_offset_automatically");

    public static LocalisableString AdjustVisualOffsetAutomaticallyTooltip => get("adjust_visual_offset_automatically_tooltip");

    public static LocalisableString BgaFillScreen => get("bga_fill_screen");

    public static LocalisableString BgaFillScreenDescription => get("bga_fill_screen_description");

    public static LocalisableString SongProgressColour => get("song_progress_colour");

    public static LocalisableString SongProgressColourDescription => get("song_progress_colour_description");

    public static LocalisableString SongProgressTooltip(int minutes, int seconds, double progress)
        => get("song_progress_tooltip", minutes, seconds, progress);

    public static LocalisableString IncludeScratch => get("include_scratch");

    public static LocalisableString IncludeScratchShuffleDescription => get("include_scratch_shuffle_description");

    public static LocalisableString IncludeScratchRotationDescription => get("include_scratch_rotation_description");

    public static LocalisableString Seed => get("seed");

    public static LocalisableString SeedDescription => get("seed_description");

    public static LocalisableString NoteRandomSeedDescription => get("note_random_seed_description");

    public static LocalisableString InvertSeedDescription => get("invert_seed_description");

    public static LocalisableString RandomiseLongNoteLength => get("randomise_long_note_length");

    public static LocalisableString RandomiseLongNoteLengthDescription => get("randomise_long_note_length_description");

    public static LocalisableString LaneOrder => get("lane_order");

    public static LocalisableString LaneOrderDescription => get("lane_order_description");

    public static LocalisableString NoteRandomMode => get("note_random_mode");

    public static LocalisableString NoteRandomModeDescription => get("note_random_mode_description");

    public static LocalisableString JudgementLineOffset => get("judgement_line_offset");

    public static LocalisableString JudgementLineOffsetDescription => get("judgement_line_offset_description");

    public static LocalisableString LightPositionOffset => get("light_position_offset");

    public static LocalisableString LightPositionOffsetDescription => get("light_position_offset_description");

    public static LocalisableString NoteHeightScale => get("note_height_scale");

    public static LocalisableString NoteHeightScaleDescription => get("note_height_scale_description");

    public static LocalisableString GrooveLowHealthColour => get("groove_low_health_colour");

    public static LocalisableString GrooveLowHealthColourDescription => get("groove_low_health_colour_description");

    public static LocalisableString GrooveMidHealthColour => get("groove_mid_health_colour");

    public static LocalisableString GrooveMidHealthColourDescription => get("groove_mid_health_colour_description");

    public static LocalisableString GrooveHighHealthColour => get("groove_high_health_colour");

    public static LocalisableString GrooveHighHealthColourDescription => get("groove_high_health_colour_description");

    public static LocalisableString HardGaugeFillColour => get("hard_gauge_fill_colour");

    public static LocalisableString HardGaugeFillColourDescription => get("hard_gauge_fill_colour_description");

    public static LocalisableString ExHardGaugeFillColour => get("exhard_gauge_fill_colour");

    public static LocalisableString ExHardGaugeFillColourDescription => get("exhard_gauge_fill_colour_description");

    public static LocalisableString HazardGaugeFillColour => get("hazard_gauge_fill_colour");

    public static LocalisableString HazardGaugeFillColourDescription => get("hazard_gauge_fill_colour_description");

    public static LocalisableString AutoHideDelay => get("auto_hide_delay");

    public static LocalisableString AutoHideDelayDescription => get("auto_hide_delay_description");

    public static LocalisableString MinVisibleCombo => get("min_visible_combo");

    public static LocalisableString MinVisibleComboDescription => get("min_visible_combo_description");

    public static LocalisableString ScoreGraphCurrent => get("score_graph_current");

    public static LocalisableString ScoreGraphPersonalBest => get("score_graph_personal_best");

    public static LocalisableString ScoreGraphPersonalBestShort => get("score_graph_personal_best_short");

    public static LocalisableString ScoreGraphTarget(LocalisableString rank) => get("score_graph_target", rank);

    public static LocalisableString ScoreGraphScore(double score) => get("score_graph_score", score);

    public static LocalisableString ScoreGraphRank(LocalisableString rank, double score) => get("score_graph_rank", rank, score);

    public static LocalisableString ScoreGraphMaximumTarget => get("score_graph_maximum_target");

    public static LocalisableString ScoreGraphDifference(double difference) => get("score_graph_difference", difference);

    public static LocalisableString ScoreGraphCurrentColour => get("score_graph_current_colour");

    public static LocalisableString ScoreGraphCurrentColourDescription => get("score_graph_current_colour_description");

    public static LocalisableString ScoreGraphPersonalBestColour => get("score_graph_personal_best_colour");

    public static LocalisableString ScoreGraphPersonalBestColourDescription => get("score_graph_personal_best_colour_description");

    public static LocalisableString ScoreGraphTargetColour => get("score_graph_target_colour");

    public static LocalisableString ScoreGraphTargetColourDescription => get("score_graph_target_colour_description");

    public static LocalisableString ScoreGraphBackgroundColour => get("score_graph_background_colour");

    public static LocalisableString ScoreGraphBackgroundColourDescription => get("score_graph_background_colour_description");

    public static LocalisableString ScoreGraphBackgroundOpacity => get("score_graph_background_opacity");

    public static LocalisableString ScoreGraphBackgroundOpacityDescription => get("score_graph_background_opacity_description");

    public static LocalisableString ScoreGraphSectionBackgroundColour => get("score_graph_section_background_colour");

    public static LocalisableString ScoreGraphSectionBackgroundColourDescription => get("score_graph_section_background_colour_description");

    public static LocalisableString ScoreGraphSectionBackgroundOpacity => get("score_graph_section_background_opacity");

    public static LocalisableString ScoreGraphSectionBackgroundOpacityDescription => get("score_graph_section_background_opacity_description");

    public static LocalisableString ScoreGraphShowBars => get("score_graph_show_bars");

    public static LocalisableString ScoreGraphShowBarsDescription => get("score_graph_show_bars_description");

    public static LocalisableString ScoreGraphShowScoreDifference => get("score_graph_show_score_difference");

    public static LocalisableString ScoreGraphShowScoreDifferenceDescription => get("score_graph_show_score_difference_description");

    public static LocalisableString ScoreGraphShowJudgementComparison => get("score_graph_show_judgement_comparison");

    public static LocalisableString ScoreGraphShowJudgementComparisonDescription => get("score_graph_show_judgement_comparison_description");

    public static LocalisableString UseDedicatedPreviewAudio => get("use_dedicated_preview_audio");

    public static LocalisableString DedicatedPreviewAudioHint => get("dedicated_preview_audio_hint");

    public static LocalisableString UnlockFrameRateLimit => get("unlock_frame_rate_limit");

    public static LocalisableString UnlockFrameRateLimitHint => get("unlock_frame_rate_limit_hint");

    public static LocalisableString BeatmapManagement => get("beatmap_management");

    public static LocalisableString ShowBms5K => get("show_bms_5k");

    public static LocalisableString ShowBme7K => get("show_bme_7k");

    public static LocalisableString ShowPms9K => get("show_pms_9k");

    public static LocalisableString ShowBms5KDp => get("show_bms_5k_dp");

    public static LocalisableString ShowBme7KDp => get("show_bme_7k_dp");

    public static LocalisableString ShowPms9KDp => get("show_pms_9k_dp");

    public static LocalisableString ShowPopn5K => get("show_popn_5k");

    public static LocalisableString ShowKeyboard24K => get("show_keyboard_24k");

    public static LocalisableString ShowKeyboard24KDouble => get("show_keyboard_24k_dp");

    public static LocalisableString ShowGenericKeyboard => get("show_generic_keyboard");

    public static LocalisableString ImportBmsFiles => get("import_bms_files");

    public static LocalisableString CleanupOrphanedSets => get("cleanup_orphaned_sets");

    public static LocalisableString CleanupOrphanedSetsTooltip => get("cleanup_orphaned_sets_tooltip");

    public static LocalisableString DeleteAllImportedFiles => get("delete_all_imported_files");

    public static LocalisableString BmsDifficultyTables => get("bms_difficulty_tables");

    public static LocalisableString DifficultyTableWarning => get("difficulty_table_warning");

    public static LocalisableString DeleteAllConfirmation => get("delete_all_confirmation");

    public static LocalisableString CleanupOrphansConfirmation => get("cleanup_orphans_confirmation");

    public static LocalisableString ImportSelectedFile => get("import_selected_file");

    public static LocalisableString ImportCurrentFolder => get("import_current_folder");

    public static LocalisableString ImportDirectoryRecursive => get("import_directory_recursive");

    public static LocalisableString ImportDirectoryRecursiveTooltip => get("import_directory_recursive_tooltip");

    public static LocalisableString SelectFileOrFolder => get("select_file_or_folder");

    public static LocalisableString DifficultyTablePlaceholder => get("difficulty_table_placeholder");

    public static LocalisableString Import => get("import");

    public static LocalisableString Presets => get("presets");

    public static LocalisableString History => get("history");

    public static LocalisableString Courses => get("courses");

    public static LocalisableString SongSelect => get("song_select");

    public static LocalisableString DifficultyTableBeatmapNotImported => get("difficulty_table_beatmap_not_imported");

    public static LocalisableString DifficultyTableBeatmapDownloadPrompt(string title) => get("difficulty_table_beatmap_download_prompt", title);

    public static LocalisableString CourseSearchPlaceholder => get("course_search_placeholder");

    public static LocalisableString CourseTableGroup(string tableName, string mark) => get("course_table_group", tableName, mark);

    public static LocalisableString CourseTitleSummary(int count) => get("course_title_summary", count);

    public static LocalisableString NoCoursesAvailable => get("no_courses_available");

    public static LocalisableString NoCoursesMatchSearch => get("no_courses_match_search");

    public static LocalisableString SelectCourseForDetails => get("select_course_for_details");

    public static LocalisableString CourseStageMissing => get("course_stage_missing");

    public static LocalisableString CourseCannotStartMissingStages => get("course_cannot_start_missing_stages");

    public static LocalisableString AbandonCourse => get("abandon_course");

    public static LocalisableString StartNextCourseStage => get("start_next_course_stage");

    public static LocalisableString CourseNextStageCountdown(int seconds) => get("course_next_stage_countdown", seconds);

    public static LocalisableString AbandonCourseConfirmation => get("abandon_course_confirmation");

    public static LocalisableString AbandonCourseConfirm => get("abandon_course_confirm");

    public static LocalisableString Cancel => get("cancel");

    public static LocalisableString ReturnToSongSelect => get("return_to_song_select");

    public static LocalisableString ReturnToCourseSelect => get("return_to_course_select");

    public static LocalisableString CourseHistoryDeleteConfirmation => get("course_history_delete_confirmation");

    public static LocalisableString Subdivide => get("subdivide");

    public static LocalisableString Unsubdivide => get("unsubdivide");

    public static LocalisableString SubdivideTooltip => get("subdivide_tooltip");

    public static LocalisableString UnsubdivideTooltip => get("unsubdivide_tooltip");

    public static LocalisableString Update => get("update");

    public static LocalisableString UpdateTableTooltip => get("update_table_tooltip");

    public static LocalisableString DeleteTableTooltip => get("delete_table_tooltip");

    public static LocalisableString DifficultyTableName(string name, string symbol) => get("difficulty_table_name", name, symbol);

    public static LocalisableString DifficultyTableSubdividedStatus => get("difficulty_table_subdivided_status");

    public static LocalisableString DifficultyTableNotSubdividedStatus => get("difficulty_table_not_subdivided_status");

    public static LocalisableString DifficultyTableTooltip(int count, string levels) => get("difficulty_table_tooltip", count, levels);

    public static LocalisableString ImportingDifficultyTable => get("importing_difficulty_table");

    public static LocalisableString EditorUnsupported => get("editor_unsupported");

    public static LocalisableString Collecting => get("collecting");

    public static LocalisableString Refreshing => get("refreshing");

    public static LocalisableString Start => get("start");

    public static LocalisableString Time => get("time");

    public static LocalisableString Overall => get("overall");

    public static LocalisableString Scratch => get("scratch");

    public static LocalisableString Fast => get("fast");

    public static LocalisableString Slow => get("slow");

    public static LocalisableString HitErrorMeterShowEmptyPoor => get("hit_error_meter_show_empty_poor");

    public static LocalisableString HitErrorMeterShowEmptyPoorDescription => get("hit_error_meter_show_empty_poor_description");

    public static LocalisableString HitErrorMeterShowPoor => get("hit_error_meter_show_poor");

    public static LocalisableString HitErrorMeterShowPoorDescription => get("hit_error_meter_show_poor_description");

    public static LocalisableString HitErrorMeterSplitPressRelease => get("hit_error_meter_split_press_release");

    public static LocalisableString HitErrorMeterSplitPressReleaseDescription => get("hit_error_meter_split_press_release_description");

    public static LocalisableString HitErrorMeterFadeDuration => get("hit_error_meter_fade_duration");

    public static LocalisableString HitErrorMeterFadeDurationDescription => get("hit_error_meter_fade_duration_description");

    public static LocalisableString HitErrorMeterLineThickness => get("hit_error_meter_line_thickness");

    public static LocalisableString HitErrorMeterLineThicknessDescription => get("hit_error_meter_line_thickness_description");

    public static LocalisableString HitErrorMeterBackgroundOpacity => get("hit_error_meter_background_opacity");

    public static LocalisableString HitErrorMeterBackgroundOpacityDescription => get("hit_error_meter_background_opacity_description");

    public static LocalisableString HitErrorMeterColourBarHeight => get("hit_error_meter_colour_bar_height");

    public static LocalisableString HitErrorMeterColourBarHeightDescription => get("hit_error_meter_colour_bar_height_description");

    public static LocalisableString SkinImageSequence(string firstFrame) => get("skin_image_sequence", firstFrame);

    public static LocalisableString ConditionalDisplay => get("conditional_display");

    public static LocalisableString ConditionalLane => get("conditional_lane");

    public static LocalisableString ConditionalAnyLane => get("conditional_any_lane");

    public static LocalisableString ConditionalAnyGrade => get("conditional_any_grade");

    public static LocalisableString ConditionalRange => get("conditional_range");

    public static LocalisableString ConditionalExact => get("conditional_exact");

    public static LocalisableString ConditionalAtOrBelow => get("conditional_at_or_below");

    public static LocalisableString ConditionalAtOrAbove => get("conditional_at_or_above");

    public static LocalisableString ConditionalDirection => get("conditional_direction");

    public static LocalisableString ConditionalAnyDirection => get("conditional_any_direction");

    public static LocalisableString ConditionalImage => get("conditional_image");

    public static LocalisableString ConditionalNoImage => get("conditional_no_image");

    public static LocalisableString ConditionalHideOnMismatch => get("conditional_hide_on_mismatch");

    public static LocalisableString JudgementDisplayShowEmptyPoor => get("judgement_display_show_empty_poor");

    public static LocalisableString JudgementDisplayShowEmptyPoorDescription => get("judgement_display_show_empty_poor_description");

    public static LocalisableString JudgementDisplayPerfectImage => judgementDisplayImage(Scoring.HitResult.Perfect);

    public static LocalisableString JudgementDisplayGreatImage => judgementDisplayImage(Scoring.HitResult.Great);

    public static LocalisableString JudgementDisplayGoodImage => judgementDisplayImage(Scoring.HitResult.Good);

    public static LocalisableString JudgementDisplayOkImage => judgementDisplayImage(Scoring.HitResult.Ok);

    public static LocalisableString JudgementDisplayMehImage => judgementDisplayImage(Scoring.HitResult.Meh);

    public static LocalisableString JudgementDisplayMissImage => judgementDisplayImage(Scoring.HitResult.Miss);

    public static LocalisableString JudgementDisplayImageDescription => get("judgement_display_image_description");

    public static LocalisableString JudgementDisplayDefaultImage => get("judgement_display_default_image");

    private static LocalisableString judgementDisplayImage(Scoring.HitResult result)
        => get("judgement_display_image", ResultJudgement(result), ManiaJudgement(result));

    public static LocalisableString Key(int number) => get("key", number);

    public static LocalisableString Notes => get("notes");

    public static LocalisableString Judgement => get("judgement");

    public static LocalisableString FastSlow => get("fast_slow");

    public static LocalisableString Note => get("note");

    public static LocalisableString LongNote => get("long_note");

    public static LocalisableString Mine => get("mine");

    public static LocalisableString DifficultyTableAlreadyImported(string source) => get("difficulty_table_already_imported", source);

    public static LocalisableString LoadedTable(string name, int count) => get("loaded_table", name, count);

    public static LocalisableString FailedToLoadTable(string source) => get("failed_to_load_table", source);

    public static LocalisableString RemovingTable(string name) => get("removing_table", name);

    public static LocalisableString RemovedTable(string name) => get("removed_table", name);

    public static LocalisableString UpdatingTable(string name) => get("updating_table", name);

    public static LocalisableString UpdatedTable(string name, int count) => get("updated_table", name, count);

    public static LocalisableString FailedToUpdateTable(string source) => get("failed_to_update_table", source);

    public static LocalisableString DeleteTableConfirmation(string name, int count) => get("delete_table_confirmation", name, count);

    public static LocalisableString UpdateTableConfirmation(string name) => get("update_table_confirmation", name);

    public static LocalisableString MergeTableConfirmation(string name) => get("merge_table_confirmation", name);

    public static LocalisableString SplitTableConfirmation(string name) => get("split_table_confirmation", name);

    public static LocalisableString HitCount(int count) => get("hit_count", count);

    public static LocalisableString ImportInitialising => get("import_initialising");

    public static LocalisableString ScanningOrphans => get("scanning_orphans");

    public static LocalisableString CleanupComplete(int count) => get("cleanup_complete", count);

    public static LocalisableString NoOrphansFound => get("no_orphans_found");

    public static LocalisableString CleanupFailed => get("cleanup_failed");

    public static LocalisableString DeletingBeatmaps => get("deleting_beatmaps");

    public static LocalisableString DeletedSets(int count) => get("deleted_sets", count);

    public static LocalisableString DeleteCancelled(int count) => get("delete_cancelled", count);

    public static LocalisableString DeleteWasCancelled => get("delete_was_cancelled");

    public static LocalisableString DeleteFailed => get("delete_failed");

    public static LocalisableString ImportFailed => get("import_failed");

    public static LocalisableString ImportSkippedCharts(int count, string details) => get("import_skipped_charts", count, details);

    public static LocalisableString StorageMigrated => get("storage_migrated");

    public static LocalisableString SetAlreadyImported => get("set_already_imported");

    public static LocalisableString AllSetsAlreadyImported(int count) => get("all_sets_already_imported", count);

    public static LocalisableString ImportedSets(int count) => get("imported_sets", count);

    public static LocalisableString ImportedSetsProgress(int imported, int total) => get("imported_sets_progress", imported, total);

    public static LocalisableString RulesetUnavailable => get("ruleset_unavailable");

    public static LocalisableString ScanningFiles => get("scanning_files");

    public static LocalisableString NoChartsFound => get("no_charts_found");

    public static LocalisableString PreparingImport => get("preparing_import");

    public static LocalisableString ImportWasCancelled => get("import_was_cancelled");

    public static LocalisableString ImportCancelledProgress(int imported, int total) => get("import_cancelled_progress", imported, total);

    public static LocalisableString MissingBmstableMeta(string source) => get("missing_bmstable_meta", source);

    public static LocalisableString FileDoesNotExist => get("file_does_not_exist");

    public static LocalisableString FailedToParseTable(string source) => get("failed_to_parse_table", source);

    public static LocalisableString NoValidTableEntries(string source) => get("no_valid_table_entries", source);

    public static LocalisableString RefreshingProgress(int processed, int total) => get("refreshing_progress", processed, total);

    public static LocalisableString DifficultyAttributeLabel(string attribute) => get($"difficulty_attribute_{attribute}");

    public static LocalisableString DifficultyAttributeAcronym(string attribute) => get($"difficulty_attribute_{attribute}_acronym");

    public static LocalisableString TimingMetricGroup(string group) => get($"timing_metric_group_{group}");

    public static LocalisableString TimingMetricLabel(LocalisableString group, LocalisableString judgement) => get("timing_metric_label", group, judgement);

    public static LocalisableString EmptyInputFastZone => get("empty_input_fast_zone");

    public static LocalisableString TimingWindow(double early, double late) => get("timing_window", early, late);

    public static LocalisableString GaugeBestJudgements => get("gauge_best_judgements");

    public static LocalisableString GaugeDelta(double delta) => get("gauge_delta", delta * 100);

    public static LocalisableString TotalValue(double total, bool isDefault) => get(isDefault ? "default_total_value" : "total_value", total);

    public static LocalisableString LongNoteModeLabel(string mode) => get($"long_note_mode_{mode}");

    public static LocalisableString ExRankDescription(double exRank) => get("exrank_description", exRank);

    public static LocalisableString RankDescription(int rank) => get("rank_description", rank);

    public static LocalisableString LockedLongNoteMode(LocalisableString mode) => get("locked_long_note_mode", mode);

    public static LocalisableString LockedMode => get("locked_mode");

    public static LocalisableString GaugeSummary(LocalisableString gauge, int objects, LocalisableString total) => get("gauge_summary", gauge, objects, total);

    public static LocalisableString GaugeSummaryWithGuts(LocalisableString gauge, int objects, LocalisableString total) => get("gauge_summary_with_guts", gauge, objects, total);

    public static LocalisableString ActionScratch => get("action_scratch");

    public static LocalisableString ActionScratchReverse => get("action_scratch_reverse");

    public static LocalisableString ActionP2ScratchReverse => get("action_p2_scratch_reverse");

    public static LocalisableString ActionKey1 => get("action_key_1");

    public static LocalisableString ActionKey2 => get("action_key_2");

    public static LocalisableString ActionKey3 => get("action_key_3");

    public static LocalisableString ActionKey4 => get("action_key_4");

    public static LocalisableString ActionKey5 => get("action_key_5");

    public static LocalisableString ActionKey6 => get("action_key_6");

    public static LocalisableString ActionKey7 => get("action_key_7");

    public static LocalisableString ActionP2Scratch => get("action_p2_scratch");

    public static LocalisableString ActionP2Key1 => get("action_p2_key_1");

    public static LocalisableString ActionP2Key2 => get("action_p2_key_2");

    public static LocalisableString ActionP2Key3 => get("action_p2_key_3");

    public static LocalisableString ActionP2Key4 => get("action_p2_key_4");

    public static LocalisableString ActionP2Key5 => get("action_p2_key_5");

    public static LocalisableString ActionP2Key6 => get("action_p2_key_6");

    public static LocalisableString ActionP2Key7 => get("action_p2_key_7");

    public static LocalisableString ActionPmsKey1 => get("action_pms_key_1");

    public static LocalisableString ActionPmsKey2 => get("action_pms_key_2");

    public static LocalisableString ActionPmsKey3 => get("action_pms_key_3");

    public static LocalisableString ActionPmsKey4 => get("action_pms_key_4");

    public static LocalisableString ActionPmsKey5 => get("action_pms_key_5");

    public static LocalisableString ActionPmsKey6 => get("action_pms_key_6");

    public static LocalisableString ActionPmsKey7 => get("action_pms_key_7");

    public static LocalisableString ActionPmsKey8 => get("action_pms_key_8");

    public static LocalisableString ActionPmsKey9 => get("action_pms_key_9");

    public static LocalisableString ActionP2PmsKey1 => get("action_p2_pms_key_1");

    public static LocalisableString ActionP2PmsKey2 => get("action_p2_pms_key_2");

    public static LocalisableString ActionP2PmsKey3 => get("action_p2_pms_key_3");

    public static LocalisableString ActionP2PmsKey4 => get("action_p2_pms_key_4");

    public static LocalisableString ActionP2PmsKey5 => get("action_p2_pms_key_5");

    public static LocalisableString ActionP2PmsKey6 => get("action_p2_pms_key_6");

    public static LocalisableString ActionP2PmsKey7 => get("action_p2_pms_key_7");

    public static LocalisableString ActionP2PmsKey8 => get("action_p2_pms_key_8");

    public static LocalisableString ActionP2PmsKey9 => get("action_p2_pms_key_9");

    public static LocalisableString ActionIncreaseScrollSpeed => get("action_increase_scroll_speed");

    public static LocalisableString ActionDecreaseScrollSpeed => get("action_decrease_scroll_speed");

    public static LocalisableString StartBpm => get("start_bpm");

    public static LocalisableString MaxBpm => get("max_bpm");

    public static LocalisableString MainBpm => get("main_bpm");

    public static LocalisableString MinBpm => get("min_bpm");

    public static LocalisableString ModSecondPlayer => get("mod_second_player");

    public static LocalisableString ModAutoScratch => get("mod_auto_scratch");

    public static LocalisableString ModAutoScratchName => get("mod_auto_scratch_name");

    public static LocalisableString ModAutoScratchAcronym => get("mod_auto_scratch_acronym");

    public static LocalisableString CourseInitialHealth => get("course_initial_health");

    public static LocalisableString CourseGaugeProfile => get("course_gauge_profile");

    public static LocalisableString ModBackgroundKeysound => get("mod_background_keysound");

    public static LocalisableString ModBranchReplay => get("mod_branch_replay");

    public static LocalisableString ModLr2Name => get("mod_lr2_name");

    public static LocalisableString ModLr2 => get("mod_lr2");

    public static LocalisableString Lr2UseOriginal => get("lr2_use_original");

    public static LocalisableString Lr2UseOriginalDescription => get("lr2_use_original_description");

    public static LocalisableString ModConstant => get("mod_constant");

    public static LocalisableString ModHideScratch => get("mod_hide_scratch");

    public static LocalisableString ModInvert => get("mod_invert");

    public static LocalisableString ModLaneRandom => get("mod_lane_random");

    public static LocalisableString ModMirror => get("mod_mirror");

    public static LocalisableString ModNoteRandom => get("mod_note_random");

    public static LocalisableString ModNoGood => get("mod_no_good");

    public static LocalisableString ModNoBadName => get("mod_no_bad_name");

    public static LocalisableString ModNoBadAcronym => get("mod_no_bad_acronym");

    public static LocalisableString ModNoBad => get("mod_no_bad");

    public static LocalisableString ModNoGreat => get("mod_no_great");

    public static LocalisableString ModNoMineName => get("mod_no_mine_name");

    public static LocalisableString ModNoMine => get("mod_no_mine");

    public static LocalisableString ModPaused => get("mod_paused");

    public static LocalisableString ModRotationRandom => get("mod_rotation_random");

    public static LocalisableString ModLongNote => get("mod_long_note");

    public static LocalisableString ModChargeNote => get("mod_charge_note");

    public static LocalisableString ModHellChargeNote => get("mod_hell_charge_note");

    public static LocalisableString ModAutoGauge => get("mod_auto_gauge");

    public static LocalisableString GaugeDescription(string label) => get("gauge_description", label);

    private static LocalisableString get(string key, params object[] args)
    {
        if (!templates.TryGetValue(key, out var template))
            throw new InvalidOperationException($"Missing English localisation resource: {key}");

        return new BmsLocalisableString(key, template.English, template.Chinese, args);
    }

    public static LocalisableString DifficultyRefreshRunning => get("difficulty_refresh_running");

    public static LocalisableString DifficultyRefreshComplete => get("difficulty_refresh_complete");

    public static LocalisableString DifficultyRefreshCancelled => get("difficulty_refresh_cancelled");

    public static LocalisableString DifficultyRefreshFailed(int count) => get("difficulty_refresh_failed", count);

    private static FrozenDictionary<string, (string English, string Chinese)> loadTemplates()
    {
        var english = new ResourceManager(resource_prefix, typeof(BmsStrings).Assembly);
        var chinese = new ResourceManager($"{resource_prefix}.zh", typeof(BmsStrings).Assembly);
        var result = new Dictionary<string, (string English, string Chinese)>(StringComparer.Ordinal);

        // Embedded templates are immutable. A finite read-only table avoids resource-manager
        // locks during HUD refreshes while language selection remains deferred to formatting.
        foreach (DictionaryEntry entry in english.GetResourceSet(CultureInfo.InvariantCulture, true, true)!)
        {
            var key = (string)entry.Key;
            var value = (string)entry.Value!;
            result.Add(key, (value, chinese.GetString(key, CultureInfo.InvariantCulture) ?? value));
        }

        return result.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private sealed class BmsLocalisableString(string key, string english, string chinese, object[] args)
        : LocalisableFormattableString(english, args)
    {
        private readonly string key = key;

        protected override string FormatString(string format, object?[] formatArgs, LocalisationParameters parameters)
        {
            var culture = parameters.Store?.EffectiveCulture.Name;
            var useChinese = culture != null &&
                             (culture.Equals("zh", StringComparison.OrdinalIgnoreCase)
                              || culture.Equals("zh-CN", StringComparison.OrdinalIgnoreCase)
                              || culture.Equals("zh-Hans", StringComparison.OrdinalIgnoreCase));

            return base.FormatString(useChinese ? chinese : format, formatArgs, parameters);
        }

        public override bool Equals(ILocalisableStringData? other) =>
            other is BmsLocalisableString localisable
            && key == localisable.key
            && base.Equals(localisable);

        public override bool Equals(object? obj) => obj is ILocalisableStringData localisable && Equals(localisable);

        public override int GetHashCode() => HashCode.Combine(key, base.GetHashCode());
    }
}
