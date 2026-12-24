using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Skinning;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result;

// Each placement saves its own geometry. The live panels supply the content, including
// the factories used for additional placements and toolbox thumbnails.
public abstract partial class BmsResultCard : CompositeDrawable, ISerialisableDrawable
{
    public bool UsesFixedAnchor { get; set; }

    private Vector2 slotPosition;
    private Vector2 slotSize;
    private Vector2 viewport;
    private Anchor defaultAnchor;
    private Func<Drawable>? copySource;
    private BmsResultLayout? previewLayout;

    /// <summary>Original grid cell while this placement hosts its live controls.</summary>
    internal Container? GridParent { get; private set; }

    // The editor changes the viewport aspect ratio. Only the displacement from the live grid
    // and the resize factor belong in the skin, never the dimensions of the editor preview.
    // A manually pinned card keeps its offset from the chosen viewport anchor as the grid reflows.
    private Vector2 slotOrigin => UsesFixedAnchor || viewport == Vector2.Zero
        ? Vector2.Zero
        : slotPosition + RelativeOriginPosition * slotSize - RelativeAnchorPosition * viewport;

    internal bool Edited => Position != slotOrigin || Size != slotSize || Anchor != defaultAnchor || Origin != defaultAnchor
                            || UsesFixedAnchor || Scale != Vector2.One || Rotation != 0;

    protected BmsResultCard()
    {
        Size = Vector2.One;
        ResetSlot();
    }

    internal void ResetSlot()
    {
        slotPosition = viewport = Vector2.Zero;
        slotSize = Vector2.One;
        defaultAnchor = Anchor;
    }

    internal static SerialisedDrawableInfo SaveLayout(ISerialisableDrawable component)
    {
        var info = ((Drawable)component).CreateSerialisedInfo();
        if (component is BmsResultCard card)
        {
            info.Position -= card.slotOrigin;
            info.Width = card.Width / card.slotSize.X;
            info.Height = card.Height / card.slotSize.Y;
        }

        return info;
    }

    [BackgroundDependencyLoader]
    private void load(BmsResultLayout layout, SkinEditor? editor)
    {
        if (editor != null)
        {
            previewLayout = layout;
            showLabel(layout.Scene);
        }
    }

    protected override void Update()
    {
        base.Update();
        previewLayout?.UpdatePreview(this);
    }

    internal void ReturnView()
    {
        if (GridParent == null)
            return;

        // Switching profiles hides the original panel for reuse. A replaced score's
        // panel, on the other hand, has already left the screen and may be disposing.
        if (GridParent.FindClosestParent<BmsResultsScreen>() != null)
        {
            var view = InternalChild;
            RemoveInternal(view, false);
            view.Alpha = 0;
            GridParent.Add(view);
        }
        else
            ClearInternal();

        GridParent = null;
    }

    internal void SetView(Drawable view, float alpha)
    {
        if (view.Parent != this)
        {
            ReturnView();
            copySource = null;
            GridParent = (Container)view.Parent!;
            GridParent.Remove(view, false);
            InternalChild = view;
        }

        view.Alpha = alpha;
    }

    internal void SetCopy(Func<Drawable>? create, float alpha = 1)
    {
        ReturnView();
        if (!ReferenceEquals(copySource, create))
        {
            copySource = create;

            if (create != null)
                InternalChild = create();
            else if (previewLayout != null)
                showLabel(previewLayout.Scene);
            else
                ClearInternal();
        }

        if (create != null)
            InternalChild.Alpha = alpha;
    }

    // A score without a replay has no charts to render in the toolbox.
    private void showLabel(BmsResultScene scene)
    {
        Size = new Vector2(300, 52);
        InternalChild = new BmsResultFittedText(GetLabel(scene), 36, Anchor.Centre);
    }

    internal void ResetPosition()
    {
        UsesFixedAnchor = false;
        Anchor = Origin = defaultAnchor;
        Position = slotOrigin;
    }

    internal void ResetScale()
    {
        Scale = Vector2.One;
        Size = slotSize;
    }

    internal abstract LocalisableString GetLabel(BmsResultScene scene);

    internal void Arrange(Vector2 topLeft, Vector2 size, bool custom)
    {
        var bounds = Parent!.ChildSize;
        if (size.X <= 0 || size.Y <= 0 || (slotPosition == topLeft && slotSize == size && viewport == bounds))
            return;

        var offset = Position - slotOrigin;
        var factor = Vector2.Divide(Size, slotSize);
        slotPosition = topLeft;
        slotSize = size;
        viewport = bounds;
        var centre = topLeft + size / 2;
        defaultAnchor =
            (centre.X < bounds.X / 3 ? Anchor.x0 : centre.X > bounds.X * 2 / 3 ? Anchor.x2 : Anchor.x1)
            | (centre.Y < bounds.Y / 3 ? Anchor.y0 : centre.Y > bounds.Y * 2 / 3 ? Anchor.y2 : Anchor.y1);
        if (!custom)
            Anchor = Origin = defaultAnchor;

        Size = size * factor;
        Position = slotOrigin + offset;
    }
}

public sealed partial class BmsResultHeader : BmsResultCard
{
    internal override LocalisableString GetLabel(BmsResultScene scene) => scene switch
    {
        BmsResultScene.Course => BmsStrings.Courses,
        BmsResultScene.Practice => BmsStrings.PracticeOverallResults,
        _ => BmsStrings.ResultBeatmap,
    };
}

public sealed partial class BmsResultRating : BmsResultCard, ISerialisableDrawable, IAnimatableSkinnable
{
    /// <summary>The live rating for the initial reveal, absent when a native grade owns the reveal.</summary>
    internal BmsAccuracyCircle? IntroCircle { get; set; }

    int IAnimatableSkinnable.GroupNumber => 2;

    double IAnimatableSkinnable.StartAnimating(double startTime) => IntroCircle?.StartIntro(startTime) ?? startTime;

    void IAnimatableSkinnable.FinishAnimating() => IntroCircle?.FinishIntro();

    public bool CanBePlaced(IEnumerable<ISerialisableDrawable> otherComponents) => !otherComponents.OfType<BmsResultRating>().Any();

    internal override LocalisableString GetLabel(BmsResultScene scene) => BmsStrings.ResultRating;
}

public sealed partial class BmsResultScore : BmsResultCard
{
    internal override LocalisableString GetLabel(BmsResultScene scene) => BmsStrings.ResultScore;
}

public sealed partial class BmsResultTiming : BmsResultCard
{
    internal override LocalisableString GetLabel(BmsResultScene scene) => BmsStrings.FastSlow;
}

public sealed partial class BmsResultJudgements : BmsResultCard
{
    internal override LocalisableString GetLabel(BmsResultScene scene) => BmsStrings.ResultJudgements;
}

public sealed partial class BmsResultGauge : BmsResultCard
{
    internal override LocalisableString GetLabel(BmsResultScene scene) => BmsStrings.GaugeHistory;
}

public sealed partial class BmsResultTimeline : BmsResultCard
{
    internal override LocalisableString GetLabel(BmsResultScene scene) => BmsStrings.Timeline;
}

public sealed partial class BmsResultScatter : BmsResultCard
{
    internal override LocalisableString GetLabel(BmsResultScene scene) => BmsStrings.HitScatter;
}

public sealed partial class BmsResultOffset : BmsResultCard
{
    internal override LocalisableString GetLabel(BmsResultScene scene) => BmsStrings.HitOffset;
}
