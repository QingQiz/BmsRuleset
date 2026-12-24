using osu.Game.Screens.Play.HUD;

namespace osu.Game.Rulesets.BmsRuleset.IO.Input;

internal sealed partial class BmsScratchCounterTrigger : InputTrigger
{
    /// <summary>The input trigger for the primary direction of this turntable.</summary>
    public KeyCounterActionTrigger<BmsAction> Primary { get; }

    /// <summary>The input trigger for the reverse direction of the same turntable.</summary>
    public KeyCounterActionTrigger<BmsAction> Reverse { get; }

    public BmsScratchCounterTrigger(KeyCounterActionTrigger<BmsAction> primary, KeyCounterActionTrigger<BmsAction> reverse)
        : base(primary.Name)
    {
        Primary = primary;
        Reverse = reverse;
        Primary.OnActivate += Activate;
        Reverse.OnActivate += Activate;
        Primary.OnDeactivate += release;
        Reverse.OnDeactivate += release;
    }

    private void release(bool forwardPlayback)
    {
        var stillHeld = Primary.IsActive || Reverse.IsActive;
        if (forwardPlayback && stillHeld)
            return;

        Deactivate(forwardPlayback);

        // A reverse-playback release must undo its press count even if the other direction is held.
        if (stillHeld)
            Activate(false);
    }

    protected override void Dispose(bool isDisposing)
    {
        Primary.OnActivate -= Activate;
        Reverse.OnActivate -= Activate;
        Primary.OnDeactivate -= release;
        Reverse.OnDeactivate -= release;
        base.Dispose(isDisposing);
    }
}
