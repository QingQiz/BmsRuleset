using System;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Screens;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Overlays.Dialog;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Course;

internal partial class BmsCourseStageResultsScreen : BmsResultsScreen
{
    private readonly Action nextStage;
    private readonly Action abandonCourse;
    private readonly BmsCourseCountdown countdown = new();

    private OsuSpriteText countdownText = null!;
    private Sample? countdownSample;
    private bool actionCompleted;
    private bool allowExit;

    [Resolved(canBeNull: true)]
    private IDialogOverlay? dialogOverlay { get; set; }

    [Resolved]
    private OsuColour colours { get; set; } = null!;

    internal BmsCourseStageResultsScreen(ScoreInfo score, Action nextStage, Action abandonCourse)
        : base(score.DeepClone())
    {
        this.nextStage = nextStage;
        this.abandonCourse = abandonCourse;
        AllowWatchingReplay = false;
        AllowRetry = false;
    }

    [BackgroundDependencyLoader]
    private void load(AudioManager audio)
    {
        countdownSample = audio.Samples.Get(@"Multiplayer/countdown-warn");
    }

    protected override Drawable[] CreateResultControls()
    {
        BottomPanel.Name = "Course stage result controls";
        return
        [
            new BmsCourseResultButton
            {
                Name = "Abandon course button",
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Text = BmsStrings.AbandonCourse,
                Icon = OsuIcon.LeftCircle,
                BackgroundColour = colours.Red3,
                HoverColour = colours.Red4,
                Action = requestAbandon,
            },
            new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Horizontal = BmsCourseResultButton.ExpandedWidth + 8 },
                Child = new BmsResultFittedContainer(countdownText = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Font = OsuFont.Style.Heading2.With(weight: FontWeight.Bold),
                }),
            },
            new BmsCourseResultButton
            {
                Name = "Start next course stage button",
                Anchor = Anchor.CentreRight,
                Origin = Anchor.CentreRight,
                X = -5,
                Text = BmsStrings.StartNextCourseStage,
                Icon = OsuIcon.Play,
                BackgroundColour = colours.Green3,
                HoverColour = colours.Green4,
                Action = advance,
            },
        ];
    }

    public override void OnEntering(ScreenTransitionEvent e)
    {
        base.OnEntering(e);

        countdown.Start();
    }

    protected override void Update()
    {
        base.Update();

        if (actionCompleted || !countdown.IsStarted)
            return;

        var state = countdown.Update();
        countdownText.Text = BmsStrings.CourseNextStageCountdown(state.SecondsRemaining);

        if (state.PlayCue)
            countdownSample?.Play();

        if (state.HasExpired)
            advance();
    }

    public override bool OnExiting(ScreenExitEvent e)
    {
        if (!allowExit)
        {
            requestAbandon();
            return true;
        }

        return base.OnExiting(e);
    }

    public override bool OnBackButton()
    {
        requestAbandon();
        return true;
    }

    protected override void OnSelect() => advance();

    private void advance() => completeAction(nextStage);

    private void requestAbandon()
    {
        if (actionCompleted || dialogOverlay == null)
            return;

        dialogOverlay.Push(new BmsCourseAbandonDialog(() => completeAction(abandonCourse)));
    }

    private void completeAction(Action action)
    {
        if (actionCompleted)
            return;

        actionCompleted = true;
        dialogOverlay?.CurrentDialog?.Hide();
        action();
        allowExit = true;
        this.Exit();
    }
}

internal partial class BmsCourseAbandonDialog : PopupDialog
{
    internal BmsCourseAbandonDialog(Action confirmed)
    {
        HeaderText = BmsStrings.AbandonCourse;
        BodyText = BmsStrings.AbandonCourseConfirmation;
        Icon = FontAwesome.Solid.ExclamationTriangle;
        Buttons =
        [
            new PopupDialogDangerousButton
            {
                Text = BmsStrings.AbandonCourseConfirm,
                Action = confirmed,
            },
            new PopupDialogCancelButton
            {
                Text = BmsStrings.Cancel,
            },
        ];
    }
}
