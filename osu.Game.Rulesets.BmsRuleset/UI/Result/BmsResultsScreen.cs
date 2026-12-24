// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.
// Navigation and result controls adapted from osu.Game.Screens.Ranking.ResultsScreen.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Screens;
using osu.Game.Audio;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Overlays;
using osu.Game.Overlays.Volume;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Course;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Scoring;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Play;
using osu.Game.Screens.Ranking;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result;

[Cached]
internal partial class BmsResultsScreen : ScreenWithBeatmapBackground, IKeyBindingHandler<GlobalAction>
{
    public override bool DisallowExternalBeatmapRulesetChanges => true;

    public override bool? AllowGlobalTrackControl => true;

    protected override OverlayActivation InitialOverlayActivationMode => OverlayActivation.UserTriggered;

    internal readonly Bindable<ScoreInfo?> SelectedScore = new();
    internal readonly ScoreInfo? Score;

    internal bool AllowRetry { get; init; }

    internal bool AllowWatchingReplay { get; init; } = true;

    internal bool ShouldPlayFlair => player != null && Score?.User.IsBot == false;

    internal Container BottomPanel { get; private set; } = null!;

    protected Container ResultsContent { get; private set; } = null!;

    protected BmsStatisticsPanel StatisticsPanel { get; private set; } = null!;

    [Cached]
    internal readonly BmsResultLayout ResultLayout;

    [Resolved]
    private Player? player { get; set; }

    [Resolved]
    private OsuColour colours { get; set; } = null!;

    [Cached]
    private readonly OverlayColourProvider colourProvider = new(OverlayColourScheme.Aquamarine);

    private PopoverContainer layout = null!;
    private Sample? popInSample;
    private PoolableSkinnableSample? rankApplauseSound;
    private bool skipExitTransition;

    internal BmsResultsScreen(ScoreInfo? score, BmsResultScene scene = BmsResultScene.Solo)
    {
        ResultLayout = new BmsResultLayout(scene);
        Score = score;
        SelectedScore.Value = score;
        FooterContent.Value = ScreenFooterContent.None;
    }

    [BackgroundDependencyLoader]
    private void load(AudioManager audio)
    {
        popInSample = audio.Samples.Get(@"UI/overlay-pop-in");
        StatisticsPanel = CreateStatisticsPanel();
        StatisticsPanel.RelativeSizeAxes = Axes.Both;
        StatisticsPanel.Score.BindTo(SelectedScore);

        InternalChild = layout = new PopoverContainer
        {
            Children =
            [
                ResultsContent = new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Masking = true,
                    Children = [new ScrollAdjustsVolume(), StatisticsPanel],
                },
                BottomPanel = new Container
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Height = TwoLayerButton.HEIGHT,
                    Alpha = 0,
                },
            ],
        };

        SelectedScore.BindValueChanged(change =>
        {
            if (change.NewValue is { } selected)
                ShowLayout(selected);
            else
                ResultLayout.Hide();
        }, true);
    }

    // Native results components read the score during loading. Practice has no score until
    // the first attempt ends, and a course summary has its own aggregate instead of a selection.
    protected void ShowLayout(ScoreInfo score)
    {
        ResultLayout.SetScore(score);
        if (ResultLayout.Parent == null)
            ResultsContent.AddRange([ResultLayout, ResultLayout.Layers]);
        ResultLayout.Show();
    }

    protected override void Update()
    {
        base.Update();
        ResultLayout.BeginFrame();

        // Follow 40% of the host zoom so the summary still fits at high scales. The live viewport
        // keeps cards and popovers in sync during the host's scale animation.
        const float reference_height = 768;
        var scale = Math.Clamp(float.Lerp(DrawHeight / reference_height, 1, 0.4f), 0.75f, 1.15f);

        // Popovers clamp to the container's bounds. Inset them above the footer while letting
        // its children and the click-to-dismiss layer use the entire screen.
        const float inset = 10;
        var margins = new MarginPadding(inset) { Bottom = inset + BottomPanel.Height / scale };
        layout.Scale = new Vector2(scale);
        layout.Position = new Vector2(inset * scale);
        layout.Size = DrawSize / scale - margins.Total;
        layout.Padding = -margins;
        ResultsContent.Height = Math.Max(0, DrawHeight - BottomPanel.Height) / scale;

        // Navigation uses the native button size and hit area at every user-selected scale.
        BottomPanel.Scale = new Vector2(1 / scale);
        BottomPanel.Width = DrawWidth;
    }

    protected virtual BmsStatisticsPanel CreateStatisticsPanel() => new(allowSimulation: AllowWatchingReplay);

    protected override void LoadComplete()
    {
        base.LoadComplete();
        BottomPanel.Children =
        [
            new Box { RelativeSizeAxes = Axes.Both, Colour = BmsResultColours.PANEL },
            .. CreateResultControls(),
        ];
        if (SelectedScore.Value != null)
            StatisticsPanel.Show();
    }

    protected virtual Drawable[] CreateResultControls()
    {
        var buttons = new FillFlowContainer
        {
            Anchor = Anchor.CentreLeft,
            Origin = Anchor.CentreLeft,
            AutoSizeAxes = Axes.Both,
            Spacing = new Vector2(5),
            Direction = FillDirection.Horizontal,
        };

        // Centre on the screen unless the expanded back button needs that space.
        // Reserve its full hover travel so the actions stay still as the pointer moves.
        var leftInset = BmsCourseResultButton.ExpandedWidth + 28;
        buttons.OnUpdate += row => row.X = Math.Max(0, (BottomPanel.DrawWidth - row.DrawWidth) / 2 - leftInset);

        var allowHotkeyRetry = false;
        if (AllowWatchingReplay)
        {
            buttons.Add(new ReplayDownloadButton(SelectedScore.Value)
            {
                Score = { BindTarget = SelectedScore },
                Width = 75,
            });
            allowHotkeyRetry = player is ReplayPlayer;
        }

        if (player != null && AllowRetry)
        {
            buttons.Add(new RetryButton { Width = 75 });
            allowHotkeyRetry = true;
        }

        if (allowHotkeyRetry)
        {
            AddInternal(new HotkeyRetryOverlay
            {
                Action = () =>
                {
                    if (!this.IsCurrentScreen())
                        return;

                    skipExitTransition = true;
                    player?.Restart(true);
                },
            });
        }

        if (Score?.BeatmapInfo is { } beatmap)
        {
            buttons.Add(new CollectionButton(beatmap));
            if (beatmap.BeatmapSet is { OnlineID: > 0 } beatmapSet)
                buttons.Add(new FavouriteButton(beatmapSet));
        }

        return
        [
            new Container
            {
                Name = "Result action buttons",
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Left = leftInset, Right = 12, Vertical = 8 },
                Child = new BmsResultFittedContainer(buttons),
            },
            new BmsCourseResultButton
            {
                Name = "Return to song select button",
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Text = BmsStrings.ReturnToSongSelect,
                Icon = OsuIcon.LeftCircle,
                BackgroundColour = colours.Pink,
                HoverColour = colours.PinkDark,
                Action = () =>
                {
                    if (this.IsCurrentScreen() && !OnBackButton())
                        this.Exit();
                },
            },
        ];
    }

    public override void OnEntering(ScreenTransitionEvent e)
    {
        base.OnEntering(e);
        ApplyToBackground(background =>
        {
            background.BlurAmount.Value = 10;
            background.FadeColour(OsuColour.Gray(0.5f), 250);
        });
        BottomPanel.FadeIn(250);
        popInSample?.Play();
        Scheduler.AddDelayed(() => OverlayActivationMode.Value = OverlayActivation.All,
            ShouldPlayFlair ? BmsAccuracyCircle.TOTAL_DURATION + 1000 : 0);
    }

    public override bool OnExiting(ScreenExitEvent e)
    {
        if (base.OnExiting(e))
            return true;

        // Hit events retain gameplay hit objects; release them when the result leaves the stack.
        StatisticsPanel.CancelLoading();
        Score?.HitEvents.Clear();
        if (!skipExitTransition)
            this.FadeOut(100);
        rankApplauseSound?.Stop();
        return false;
    }

    internal void PlayApplause(ScoreRank rank)
    {
        if (!this.IsCurrentScreen())
            return;

        rankApplauseSound?.Dispose();
        var samples = new List<string>();
        if (rank >= ScoreRank.B)
            samples.Add("applause");

        samples.Add(rank switch
        {
            ScoreRank.C => "Results/applause-c",
            ScoreRank.B => "Results/applause-b",
            ScoreRank.A => "Results/applause-a",
            ScoreRank.S or ScoreRank.SH or ScoreRank.X or ScoreRank.XH => "Results/applause-s",
            _ => "Results/applause-d",
        });

        LoadComponentAsync(rankApplauseSound = new PoolableSkinnableSample(new SampleInfo(samples.ToArray())), sample =>
        {
            if (!this.IsCurrentScreen() || sample != rankApplauseSound)
                return;

            AddInternal(sample);
            sample.VolumeTo(0.8);
            sample.Play();
        });
    }

    public override bool OnBackButton() => false;

    public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
    {
        if (e.Repeat || !this.IsCurrentScreen())
            return false;

        switch (e.Action)
        {
            case GlobalAction.Back:
                if (!OnBackButton())
                    this.Exit();
                return true;

            case GlobalAction.QuickExit:
                this.Exit();
                return true;

            case GlobalAction.Select:
                OnSelect();
                return true;
        }

        return false;
    }

    protected virtual void OnSelect()
    {
    }

    public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
    {
    }

    protected override bool OnScroll(ScrollEvent e) => !e.CurrentState.Keyboard.AltPressed || base.OnScroll(e);
}
