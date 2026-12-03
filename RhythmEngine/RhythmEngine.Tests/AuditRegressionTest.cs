using NUnit.Framework;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Bms;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Etterna;
using RhythmEngine.Profiles.Mania;

namespace RhythmEngine.Tests;

[TestFixture]
public class AuditRegressionTest
{
    [TestCase(BmsRank.VeryHard, "great")]
    [TestCase(BmsRank.Hard, "great")]
    [TestCase(BmsRank.Normal, "great")]
    [TestCase(BmsRank.Easy, "pgreat")]
    public void Lr2LateShortHoldRetainsHeadUntilTheNextClockTick(BmsRank rank, string grade)
    {
        var session = Lr2Beta3Profile.Create(chart(hold(0, 2000, 2010)), new Lr2Beta3Options(Rank: rank)).CreateRecordingSession();
        session.AdvanceTo(ms(2020), [input(2020, true)]);
        Assert.That(session.EventCount, Is.Zero);
        session.AdvanceTo(ms(2021));
        Assert.That(session.GetEventsSince(0).Select(e => (e.Result.Value, e.Time)), Is.EqualTo([(grade, ms(2021))]));
        Assert.That(session.Completed, Is.True);
    }

    [TestCase(-1799, -1400, 0)]
    [TestCase(1_000_600, 1_000_999, 1_000_000)]
    public void Lr2CompilesShortHoldsOnItsOwnClock(long head, long tail, long expectedHead)
    {
        var profile = Lr2Beta3Profile.Create(new KeyChart(1, [new KeyNote(0, 0, head, tail, KeyNoteKind.Hold)]));
        var note = profile.Chart.Notes.Single();
        Assert.That((note.StartTime, note.EndTime), Is.EqualTo((expectedHead, expectedHead + 1000)));

        var session = profile.CreateRecordingSession();
        var press = expectedHead + 500;
        var release = expectedHead + 1500;
        session.AdvanceTo(press, [new InputEvent(press, 0, true)]);
        session.AdvanceTo(release, [new InputEvent(release, 0, false)]);
        Assert.That(session.GetEventsSince(0).Single().Result, Is.EqualTo(BmsResults.PGREAT));
    }

    [TestCase(900, 1200, "held")]
    [TestCase(900, 1250, "let-go")]
    [TestCase(1050, 1299, "held")]
    [TestCase(1050, 1300, "let-go")]
    public void EtternaHoldGraceStartsAfterItsHeadTime(int release, int regrab, string tail)
    {
        var session = EtternaProfile.Create(chart(hold(0, 1000, 2000))).CreateRecordingSession();
        session.AdvanceTo(ms(2200), [input(850, true), input(release, false), input(regrab, true)]);
        Assert.That(session.GetEventsSince(0).Last().Result.Value, Is.EqualTo(tail));
    }

    [TestCase(KeyNoteKind.Hold)]
    [TestCase(KeyNoteKind.Roll)]
    public void EtternaMissedHoldStillConstrainsInternalTap(KeyNoteKind kind)
    {
        var session = EtternaProfile.Create(chart(hold(0, 1000, 2000) with { Kind = kind }, tap(1, 1500))).CreateRecordingSession();
        session.AdvanceTo(ms(1350), [input(1350, true)]);
        Assert.That(session.GetEventsSince(0).Any(e => e.NoteId == 1), Is.False);
        session.AdvanceTo(ms(1500), [input(1400, false), input(1500, true)]);
        Assert.That(session.GetEventsSince(0).Single(e => e.NoteId == 1).Result.Value, Is.EqualTo("w1"));
    }

    [Test]
    public void LazerUsesLogicalLaneEdgesWhileRetainingPhysicalControls()
    {
        var session = ManiaProfiles.CreateLazer(chart(tap(0, 1000), tap(1, 1100), tap(2, 1300))).CreateRecordingSession();
        session.AdvanceTo(ms(1100), [input(1000, true, 1), input(1100, true, 2)]);
        Assert.That(session.GetEventsSince(0).Select(e => e.NoteId), Is.EqualTo([0]));
        session.AdvanceTo(ms(1350), [input(1150, false, 1), input(1200, false, 2), input(1300, true, 1)]);
        Assert.That(session.GetEventsSince(0).Single(e => e.NoteId == 2).Result.Value, Is.EqualTo("perfect"));
    }

    [TestCase(KeyNoteKind.Hold)]
    [TestCase(KeyNoteKind.ReleaseHold)]
    [TestCase(KeyNoteKind.SustainHold)]
    public void BeatorajaRetainsResolvedHoldHeadForEmptyPoor(KeyNoteKind kind)
    {
        var session = BmsProfiles.CreateBeatoraja(chart(hold(0, 1000, 1010) with { Kind = kind })).CreateRecordingSession();
        session.AdvanceTo(ms(1050), [input(1000, true), input(1010, false), input(1050, true)]);
        Assert.That(session.GetEventsSince(0).Last().Result.Value, Is.EqualTo("empty-poor"));
        Assert.That(session.Health.Value, Is.EqualTo(98));
        Assert.That(session.Score.Score, Is.EqualTo(kind == KeyNoteKind.Hold ? 2 : 4));
        session.AdvanceTo(ms(1200));
        Assert.That(session.Completed, Is.True);
    }

    [Test]
    public void StableEarlyJudgedTapBlocksItsLaneUntilStart()
    {
        var session = ManiaProfiles.CreateStable(chart(tap(0, 1000), tap(1, 1050))).CreateRecordingSession();
        session.AdvanceTo(ms(950), [input(900, true), input(901, false), input(950, true)]);
        Assert.That(session.GetEventsSince(0).Select(e => (e.NoteId, e.Result.Value)), Is.EqualTo([(0, "ok")]));
        session.AdvanceTo(ms(1050), [input(951, false), input(1050, true)]);
        Assert.That(session.GetEventsSince(0).Last().NoteId, Is.EqualTo(1));
        Assert.That(session.GetEventsSince(0).Last().Result.Value, Is.EqualTo("perfect"));
    }

    private static KeyChart chart(params KeyNote[] notes) => new(1, notes);
    private static KeyNote tap(int id, int time) => new(id, 0, ms(time), ms(time));
    private static KeyNote hold(int id, int start, int end) => new(id, 0, ms(start), ms(end), KeyNoteKind.Hold);
    private static InputEvent input(int time, bool pressed, int control = 0) => new(ms(time), 0, pressed, control);
    private static long ms(int value) => value * 1000L;
}
