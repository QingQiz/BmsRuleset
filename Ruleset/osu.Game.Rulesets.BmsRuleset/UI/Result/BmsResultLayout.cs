using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Audio;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.HudComponents;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Screens.RankingV2.Legacy;
using osu.Game.Skinning;
using osu.Game.Utils;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result;

internal enum BmsResultScene
{
    Solo,
    Course,
    Practice,
}

internal sealed partial class BmsResultLayout : SkinnableContainer, ISerialisableDrawableContainer, ISamplePlaybackDisabler
{
    private const string course_key = Constant.SHORT_NAME + "-course";
    private const string practice_key = Constant.SHORT_NAME + "-practice";

    [Resolved]
    private SkinManager skins { get; set; } = null!;

    private BmsResultCard[]? defaults;

    private readonly BindableBool samplePlaybackDisabled = new(true);
    IBindable<bool> ISamplePlaybackDisabler.SamplePlaybackDisabled => samplePlaybackDisabled;

    internal BmsResultScene Scene { get; }

    /// <summary>Current grid bounds and content per card type. Only the first custom placement takes the live view.</summary>
    private readonly Dictionary<Type, (Drawable? View, Vector2 Position, Vector2 Size, Func<Drawable> Create, float Alpha)> slots = new();

    [Cached(typeof(IBindable<IScoreInfo>))]
    private readonly Bindable<IScoreInfo> displayedScore = new();

    [Cached(typeof(IBindable<StarDifficulty>))]
    private readonly Bindable<StarDifficulty> difficulty = new();

    internal IBindable<StarDifficulty> Difficulty => difficulty;

    [Resolved]
    private RealmAccess realm { get; set; } = null!;

    [Resolved]
    private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

    private CancellationTokenSource? difficultyCancellation;

    [Cached]
    [Cached(typeof(IBindable<IReadOnlyList<Mod>>))]
    private readonly Bindable<IReadOnlyList<Mod>> displayedMods = new([]);

    internal void SetScore(ScoreInfo score)
    {
        if (ReferenceEquals(displayedScore.Value, score))
            return;

        FinishIntro();
        displayedMods.Value = score.Mods;
        difficulty.Value = new StarDifficulty(score.BeatmapInfo!.StarRating, 0);
        displayedScore.Value = score;
    }

    internal double StartIntro(BmsAccuracyCircle? circle)
    {
        var rating = Components.OfType<BmsResultRating>().SingleOrDefault();
        var argon = Components.Any(component => component is ArgonScoreRankDisplay);
        if (circle != null)
        {
            if (rating != null && !argon && !Components.Any(component => component is LegacyRankingGrade))
                rating.IntroCircle = circle;
            else
            {
                // The live overview survives a removed card. Keep its final state for later edits,
                // but let the native grade own all rank sounds and applause.
                circle.StartIntro(Time.Current, false);
                circle.FinishIntro();
            }
        }

        if (argon && !CanAnimateArgonRank(displayedScore.Value))
            return Time.Current;

        samplePlaybackDisabled.Value = false;
        return this.StartAnimationSequence();
    }

    // Argon's inverse easing search cannot reach a threshold above the stored accuracy.
    // It uses an unmodded processor even for historical profile scores, and treats X as 100%.
    internal static bool CanAnimateArgonRank(IScoreInfo score)
        => score.Rank is < ScoreRank.C or > ScoreRank.SH
           || score.Accuracy >= score.Ruleset.CreateInstance().CreateScoreProcessor().AccuracyCutoffFromRank(score.Rank);

    internal void FinishIntro()
    {
        if (samplePlaybackDisabled.Value)
            return;

        this.FinishAnimationSequence();
        samplePlaybackDisabled.Value = true;
    }

    protected override void LoadComplete()
    {
        base.LoadComplete();
        displayedScore.BindValueChanged(change =>
        {
            difficultyCancellation?.Cancel();
            difficultyCancellation?.Dispose();
            difficultyCancellation = null;

            // Use the score's mods, independently of song select. Remote charts keep their supplied rating.
            var score = (ScoreInfo)change.NewValue;
            if (!realm.Run(database => database.Find<BeatmapInfo>(score.BeatmapInfo!.ID) != null))
                return;

            difficultyCancellation = new CancellationTokenSource();
            _ = updateDifficultyAsync(score, difficultyCancellation.Token);
        }, true);
    }

    private async Task updateDifficultyAsync(ScoreInfo score, CancellationToken token)
    {
        try
        {
            var adjusted = await difficultyCache.GetDifficultyAsync(score.BeatmapInfo!, score.Ruleset, score.Mods, token).ConfigureAwait(false);
            if (adjusted == null || token.IsCancellationRequested)
                return;

            Schedule(() =>
            {
                if (!token.IsCancellationRequested)
                    difficulty.Value = adjusted.Value;
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            BmsLogger.Error(exception, "Failed to load the difficulty for the current BMS result.");
        }
    }

    protected override void Dispose(bool isDisposing)
    {
        difficultyCancellation?.Cancel();
        difficultyCancellation?.Dispose();
        base.Dispose(isDisposing);
    }

    internal bool IsCustom => ComponentsLoaded && defaults == null;

    // History and saves can run before the next frame. Inspect the grid once at each boundary,
    // never between arranging two cards of the same frame.
    internal bool HasEdits
    {
        get
        {
            if (!ComponentsLoaded)
                return false;

            if (defaults == null || defaults.Length != Components.Count)
                return true;

            for (var i = 0; i < defaults.Length; i++)
            {
                if (defaults[i] != Components[i] || defaults[i].Edited)
                    return true;
            }

            return false;
        }
    }

    internal static bool IsLayoutKey(string key) => key is Constant.SHORT_NAME or course_key or practice_key;

    internal BmsResultLayout(BmsResultScene scene)
        : base(new GlobalSkinnableContainerLookup(GlobalSkinnableContainers.Results, createLookup(scene)))
    {
        Scene = scene;
        RelativeSizeAxes = Axes.Both;
        // Update after the statistics panels, including asynchronously loaded course summaries.
        Depth = -1;
    }

    private static RulesetInfo createLookup(BmsResultScene scene)
    {
        // Only the skin lookup uses this key. Scores and the selected ruleset keep their real identity.
        var ruleset = new BmsRuleset().RulesetInfo;
        switch (scene)
        {
            case BmsResultScene.Course:
                ruleset.ShortName = course_key;
                ruleset.Name = BmsStrings.Courses.ToString();
                break;

            case BmsResultScene.Practice:
                ruleset.ShortName = practice_key;
                ruleset.Name = BmsStrings.Practice.ToString();
                break;
        }

        return ruleset;
    }

    // The toolbox borrows this container's dependencies. As in native results, a player
    // still on the screen stack must not make gameplay-only components available.
    protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        => new DependencyIsolationContainer(base.CreateChildDependencies(parent))
        {
            BlockedTypes =
            [
                typeof(Player), typeof(GameplayState), typeof(ScoreProcessor), typeof(HealthProcessor),
                typeof(DrawableRuleset), typeof(IGameplayClock), typeof(IGameplayLeaderboardProvider),
            ],
        };

    // Some HUD elements access gameplay state before injection fails. Legacy buttons
    // require native results actions, and the rating card only has a solo view.
    internal bool AllowsComponent(Type type)
        => !typeof(BmsHudComponent).IsAssignableFrom(type)
           && !typeof(LegacyRankingButton).IsAssignableFrom(type) && type != typeof(LegacyOnlineRankingButton)
           && (type != typeof(BmsResultRating) || Scene == BmsResultScene.Solo);

    protected override void SkinChanged(ISkinSource skin) => LoadLayout();

    internal void LoadLayout()
    {
        FinishIntro();
        foreach (var card in Components.OfType<BmsResultCard>())
            card.ReturnView();

        // A regular Results lookup falls back to the skin's native solo components. Only an
        // explicit layout for this scene may replace the responsive BMS grid, including an empty one.
        if (skins.CurrentSkin.Value.LayoutInfos.TryGetValue(Lookup.Lookup, out var layouts)
            && layouts.TryGetDrawableInfo(Lookup.Ruleset, out var saved))
        {
            defaults = null;
            Reload(new CardContainer(saved) { RelativeSizeAxes = Axes.Both });
            return;
        }

        var cards = createDefaults();
        Reload(new CardContainer([]) { RelativeSizeAxes = Axes.Both, Children = cards });
        defaults = cards;
    }

    private sealed partial class CardContainer(SerialisedDrawableInfo[] saved) : Container
    {
        [BackgroundDependencyLoader]
        private void load(BmsResultLayout layout)
        {
            foreach (var info in saved)
            {
                if (!layout.AllowsComponent(info.Type))
                    continue;

                var component = info.CreateInstance();
                try
                {
                    Add(component);
                }
                catch (DependencyNotRegisteredException)
                {
                    // A saved gameplay widget must not prevent the other components from loading.
                    component.Dispose();
                }
            }
        }

        public override bool Remove(Drawable drawable, bool disposeImmediately)
        {
            // Delete, reorder and undo can all remove a card before the next layout pass.
            if (drawable is BmsResultCard card)
                card.ReturnView();

            return base.Remove(drawable, disposeImmediately);
        }
    }

    private BmsResultCard[] createDefaults() =>
    [
        new BmsResultHeader(),
        .. Scene == BmsResultScene.Solo ? new BmsResultCard[] { new BmsResultRating() } : [],
        new BmsResultScore(),
        new BmsResultTiming(),
        new BmsResultJudgements(),
        new BmsResultGauge(),
        new BmsResultTimeline(),
        new BmsResultScatter(),
        new BmsResultOffset(),
    ];

    // The editor takes its initial undo snapshot before the grid has been laid out. Represent
    // automatic layout explicitly in history, distinct from deleting every card. It never goes to disk.
    IEnumerable<SerialisedDrawableInfo> ISerialisableDrawableContainer.CreateSerialisedInfo()
        => HasEdits ? Components.Select(BmsResultCard.SaveLayout)
                    : [new SerialisedDrawableInfo { Type = typeof(AutomaticLayout) }];

    void ISerialisableDrawableContainer.Add(ISerialisableDrawable component)
    {
        if (component is not AutomaticLayout automatic)
        {
            // Undo can reuse an existing drawable after applying slot-relative values to it.
            if (component is BmsResultCard card)
                card.ResetSlot();
            Add(component);
            return;
        }

        automatic.Dispose();
        defaults = createDefaults();
        foreach (var card in defaults)
            Add(card);
    }

    private sealed partial class AutomaticLayout : Drawable, ISerialisableDrawable
    {
        public bool UsesFixedAnchor { get; set; }
    }

    internal void BeginFrame()
    {
        if (HasEdits)
            defaults = null;

        slots.Clear();
    }

    internal void Arrange(Type type, Drawable view, Func<Drawable> create, CompositeDrawable? column = null, Vector2 position = default, Vector2? size = null)
    {
        if (!ComponentsLoaded)
            return;

        if (!IsCustom)
        {
            view.Alpha = 1;
            slots[type] = (null, ToLocalSpace(view.ToScreenSpace(Vector2.Zero)), view.DrawSize, create, 1);
            return;
        }

        // Unplaced views stay hidden in the grid so restoring a card preserves its controls.
        var card = view.Parent as BmsResultCard;
        if (card == null)
            view.Alpha = 0;

        // The course summary and selected stage can both be fading. The outgoing
        // panel may fill an empty slot, but must not replace the current stage.
        var source = column ?? card?.GridParent ?? view.Parent!;
        var panel = source.FindClosestParent<BmsStatisticsPanel>();
        if (panel?.State.Value == Visibility.Hidden && slots.ContainsKey(type))
            return;

        var alpha = source.Alpha * (panel?.Alpha ?? 1);
        slots[type] = (view, ToLocalSpace(source.ToScreenSpace(position)), size ?? source.ChildSize, create, alpha);
    }

    protected override void Update()
    {
        base.Update();

        for (var i = 0; i < Components.Count; i++)
        {
            if (Components[i] is not BmsResultCard card)
                continue;

            var type = card.GetType();

            if (!slots.TryGetValue(type, out var slot))
            {
                card.SetCopy(null);
                continue;
            }

            card.Arrange(slot.Position, slot.Size, IsCustom);
            if (!IsCustom)
                continue;

            if (slot.View != null)
            {
                card.SetView(slot.View, slot.Alpha);
                slots[type] = slot with { View = null };
            }
            else
                card.SetCopy(slot.Create, slot.Alpha);
        }
    }

    internal void UpdatePreview(BmsResultCard card)
    {
        if (slots.TryGetValue(card.GetType(), out var slot))
            card.Size = slot.Size;
        card.SetCopy(slot.Create);
    }
}
