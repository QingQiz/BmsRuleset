using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Containers;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal partial class BmsStatisticsPanel : VisibilityContainer
{
    private const double minimum_chart_visibility_duration = 200;
    private const double content_fade_duration = 450;

    internal readonly Bindable<ScoreInfo?> Score = new();

    internal Action<(int Fast, int Slow)>? TimingLoaded;

    protected override bool StartHidden => true;

    private readonly Container content;
    private readonly Container? overview;
    internal BmsAccuracyCircle? AccuracyCircle => (overview?.Children.SingleOrDefault() as BmsResultOverview)?.AccuracyCircle;
    private readonly BmsResultColumns original;
    private readonly bool allowSimulation;
    private BmsResultProfileSelector? profileSelector;
    private BmsResultColumns? preview;
    private CancellationTokenSource? loadCancellation;
    private BmsResultStatisticsGrid? statistics;
    private double? chartsVisibleSince;
    private Drawable? unavailableMessage;
    private bool unavailableTransitionStarted;

    [Resolved]
    protected BeatmapManager Beatmaps { get; private set; } = null!;

    [Resolved]
    private ScoreManager scores { get; set; } = null!;

    [Resolved]
    private BmsResultLayout? resultLayout { get; set; }

    internal BmsStatisticsPanel(bool showOverview = true, bool allowSimulation = false)
    {
        this.allowSimulation = allowSimulation;
        content = new Container { Name = "Result statistics content", RelativeSizeAxes = Axes.Both };
        InternalChild = original = new BmsResultColumns(
            showOverview ? overview = new Container { RelativeSizeAxes = Axes.Both } : null,
            content);
    }

    [BackgroundDependencyLoader]
    private void load() => Score.BindValueChanged(populate, true);

    protected virtual Task<Score> LoadReplayAsync(ScoreInfo score, CancellationToken cancellationToken) =>
        BmsReplayPatcher.LoadScoreAsync(scores, score, cancellationToken);

    protected virtual BmsResultOverview CreateOverview(ScoreInfo score)
    {
        if (allowSimulation)
            profileSelector = new BmsResultProfileSelector(score, score);

        return new BmsResultOverview(score, selector: profileSelector);
    }

    protected virtual bool RecreateOverviewOnScoreChange => true;

    protected virtual async Task<BmsResultStatisticsData?> LoadStatisticsAsync(ScoreInfo score, CancellationToken cancellationToken)
    {
        var replay = await LoadReplayAsync(score, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return await Task.Run(() =>
        {
            var workingBeatmap = Beatmaps.GetWorkingBeatmap(score.BeatmapInfo);
            var playable = workingBeatmap.GetPlayableBeatmap(score.Ruleset, replay.ScoreInfo.Mods, cancellationToken);
            return BmsResultStatisticsData.Load(replay.ScoreInfo, playable, replay.Replay, cancellationToken);
        }, cancellationToken).ConfigureAwait(false);
    }

    private void selectProfile(BmsResultProfileSelector sender, IGameplayProfileMod? target, BmsReplaySource source)
    {
        CancelLoading();
        if (sender.IsOriginal(target))
        {
            restoreOriginal();
            return;
        }

        loadCancellation = new CancellationTokenSource();
        _ = simulateAsync(sender, target, source, loadCancellation.Token);
    }

    private async Task simulateAsync(BmsResultProfileSelector sender, IGameplayProfileMod? target, BmsReplaySource source, CancellationToken token)
    {
        try
        {
            var (score, data) = await Task.Run(() =>
            {
                var beatmap = Beatmaps.GetWorkingBeatmap(source.Score.BeatmapInfo);
                return BmsResultStatisticsData.Simulate(beatmap, source, target, token);
            }, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Schedule(() =>
            {
                if (token.IsCancellationRequested)
                    return;

                var selector = new BmsResultProfileSelector(Score.Value!, score) { Selected = sender.Selected };
                var grid = new BmsResultStatisticsGrid(GameplayProfile.FromMods(score.Mods), data);
                var columns = new BmsResultColumns(new BmsResultOverview(score, selector: selector, timing: data.Timeline.TimingCounts), grid);
                LoadComponentAsync(columns, loaded =>
                {
                    // Keep the original charts and filters intact for an immediate return to the saved result.
                    if (preview != null)
                        RemoveInternal(preview, true);
                    else
                    {
                        AccuracyCircle?.FinishIntro();
                        original.Hide();
                    }

                    AddInternal(preview = loaded);
                    resultLayout?.SetScore(score);
                }, token);
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            BmsLogger.Error(exception, "Failed to simulate BMS replay with another profile.");
            Schedule(() =>
            {
                if (!token.IsCancellationRequested)
                    sender.SetReady(failed: true);
            });
        }
    }

    private void restoreOriginal()
    {
        if (preview == null)
            return;

        RemoveInternal(preview, true);
        preview = null;
        original.Show();
        if (Score.Value is { } saved)
            resultLayout?.SetScore(saved);
        profileSelector!.SetReady();
    }

    private void populate(ValueChangedEvent<ScoreInfo?> change)
    {
        CancelLoading();
        restoreOriginal();
        profileSelector = null;
        content.Clear();
        statistics = null;

        if (change.NewValue is not { } score)
        {
            overview?.Clear();
            return;
        }

        if (overview != null)
        {
            if (!RecreateOverviewOnScoreChange && overview.Children.SingleOrDefault() is BmsResultOverview currentOverview)
                currentOverview.SetScore(score);
            else
                overview.Child = CreateOverview(score);
        }

        content.Child = statistics = new BmsResultStatisticsGrid(GameplayProfile.FromMods(score.Mods));
        var cancellation = loadCancellation = new CancellationTokenSource();
        _ = populateAsync(score, cancellation.Token);
    }

    private async Task populateAsync(ScoreInfo score, CancellationToken cancellationToken)
    {
        try
        {
            var data = await LoadStatisticsAsync(score, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            Schedule(() =>
            {
                if (IsDisposed || cancellationToken.IsCancellationRequested)
                    return;

                if (data != null)
                {
                    // A late replay only supplies timing. Replacing the comparison button would dismiss its open popover.
                    var timing = data.Timeline.TimingCounts;
                    if (overview?.Child is BmsResultOverview resultOverview)
                        resultOverview.SetTiming(timing);

                    statistics!.SetData(data);
                    if (profileSelector != null && data.ReplaySource is { } source)
                    {
                        profileSelector.Selected = (sender, target) => selectProfile(sender, target, source);
                        profileSelector.SetReady();
                    }

                    TimingLoaded?.Invoke(timing);
                }
                else
                    showUnavailable(new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 15),
                        Children =
                        [
                            new OsuTextFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                TextAnchor = Anchor.Centre,
                                Text = BmsStrings.ResultStatisticsRequireReplay,
                            },
                            new ReplayDownloadButton(score) { Anchor = Anchor.TopCentre, Origin = Anchor.TopCentre },
                        ],
                    }, cancellationToken);
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            BmsLogger.Error(exception, "Failed to load BMS result statistics.");
            Schedule(() =>
            {
                if (IsDisposed || cancellationToken.IsCancellationRequested)
                    return;

                showUnavailable(new OsuTextFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    TextAnchor = Anchor.Centre,
                    Text = BmsStrings.ResultStatisticsUnavailable,
                }, cancellationToken);
            });
        }
    }

    private void showUnavailable(Drawable message, CancellationToken cancellationToken)
    {
        LoadComponentAsync(message, loaded =>
        {
            if (IsDisposed || cancellationToken.IsCancellationRequested)
                return;

            unavailableMessage = loaded;
        }, cancellationToken);
    }

    protected override void UpdateAfterChildren()
    {
        base.UpdateAfterChildren();

        if (statistics is not { IsLoaded: true } currentStatistics || unavailableTransitionStarted)
            return;

        // Loading can fail during the screen's entrance; only count time the charts are visible to the user.
        if (State.Value != Visibility.Visible || DrawColourInfo.Colour.MinAlpha < 0.99f
                                              || currentStatistics.DrawWidth <= 0 || currentStatistics.DrawHeight <= 0)
        {
            chartsVisibleSince = null;
            return;
        }

        chartsVisibleSince ??= Time.Current;
        if (unavailableMessage is not { } message || Time.Current - chartsVisibleSince.Value < minimum_chart_visibility_duration)
            return;

        unavailableTransitionStarted = true;
        var cancellationToken = loadCancellation!.Token;
        currentStatistics.FadeOut(content_fade_duration, Easing.InOutSine).OnComplete(_ =>
        {
            if (IsDisposed || cancellationToken.IsCancellationRequested)
                return;

            unavailableMessage = null;
            content.Child = message;
            message.FadeInFromZero(content_fade_duration, Easing.InOutSine);
        });
    }

    protected override bool OnClick(ClickEvent e) => false;

    protected override void PopIn() => this.FadeIn(350, Easing.OutQuint);

    protected override void PopOut() => this.FadeOut(200, Easing.OutQuint);

    internal void CancelLoading()
    {
        loadCancellation?.Cancel();
        loadCancellation?.Dispose();
        loadCancellation = null;
        chartsVisibleSince = null;
        unavailableMessage?.Dispose();
        unavailableMessage = null;
        unavailableTransitionStarted = false;
    }

    protected override void Dispose(bool isDisposing)
    {
        CancelLoading();
        Score.ValueChanged -= populate;
        base.Dispose(isDisposing);
    }
}
