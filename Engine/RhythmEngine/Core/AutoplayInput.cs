namespace RhythmEngine.Core;

/// <param name="NoteId">ID of the compiled note corresponding to the source object.</param>
/// <param name="StartTime">Imported head time in milliseconds, including fractional precision.</param>
/// <param name="EndTime">Imported tail time in milliseconds, or the head time for a tap.</param>
public readonly record struct AutoplayNoteTime(int NoteId, double StartTime, double EndTime);

/// <param name="Time">Song time in milliseconds before input quantisation.</param>
/// <param name="Lane">Zero-based lane.</param>
/// <param name="Pressed">True for a press, false for a release.</param>
/// <param name="Control">Zero for the primary control, one for the opposite direction.</param>
public readonly record struct AutoplayInput(double Time, int Lane, bool Pressed, int Control = 0);

/// <summary>Produces ordered simulated input edges from a compiled chart and the imported note times in source order.</summary>
public delegate IEnumerable<AutoplayInput> AutoplayPlan(Chart chart, IEnumerable<AutoplayNoteTime> source);
