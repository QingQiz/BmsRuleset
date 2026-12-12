using System.Collections.Immutable;
using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Patterns;

/// <summary>Non-consuming input handling shared by taps and hold heads.</summary>
/// <param name="Results">Head grades that emit an empty judgement without resolving the note.</param>
/// <param name="ResolvedWindows">Head-relative windows in microseconds for further empty inputs after settlement, or null to retire normally.</param>
/// <param name="RecoveryResults">Grades allowed after a mistake, with no repeat penalty on expiry. Null allows repeated penalties; an empty set allows no recovery.</param>
/// <param name="CandidatePriority">Maps a candidate grade to its arbitration priority. Null uses priority one.</param>
public sealed record EmptyInputPolicy(
    ImmutableHashSet<ResultId> Results,
    TimingWindows? ResolvedWindows = null,
    ImmutableHashSet<ResultId>? RecoveryResults = null,
    Func<ResultId, int>? CandidatePriority = null)
{
    /// <summary>Last offset in microseconds at which a settled note accepts an input, or zero without a repeat window.</summary>
    internal long ResolvedDeadline => ResolvedWindows?.Entries.Max(window => window.Late) ?? 0;

    internal bool Allows(ResultId result, bool mistake) => !mistake || RecoveryResults == null || RecoveryResults.Contains(result);
}
