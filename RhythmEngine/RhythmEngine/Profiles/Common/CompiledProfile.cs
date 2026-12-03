using System.Collections.Immutable;
using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Common;

/// <summary>Identifies the evidence behind a profile, distinguishing original implementations from community compatibility models.</summary>
/// <remarks>Enum order is not a confidence ranking. ProfileDescriptor sources and limitations define the verified scope.</remarks>
public enum EvidenceLevel
{
    /// <summary>Based on the target project's public source at a pinned revision; this alone does not establish full client parity.</summary>
    PublicSource,

    /// <summary>Based on community reimplementations or compatibility references, without claiming equivalence to the original client.</summary>
    CommunityCompatibility,

    /// <summary>Based on analysis of a pinned client binary. The profile documents whether native instruction comparisons also exist and what they cover.</summary>
    StaticBinary,
}

/// <summary>Identity and evidence metadata for a compiled rules profile.</summary>
/// <param name="Id">Identifier of the rules profile and variant.</param>
/// <param name="Revision">Pinned source revision or client build identifier.</param>
/// <param name="Evidence">Kind of evidence used to establish the profile's rules.</param>
/// <param name="Sources">Reference locations for the source, client or rules described by the profile.</param>
/// <param name="Limitations">Descriptions of the verified scope and known boundaries of the profile.</param>
public sealed record ProfileDescriptor(
    string Id,
    string Revision,
    EvidenceLevel Evidence,
    ImmutableArray<string> Sources,
    ImmutableArray<string> Limitations);

/// <summary>A playable engine chart with its session rules and profile metadata.</summary>
/// <param name="Chart">Compiled notes, lane layout and scoring opportunities.</param>
/// <param name="Configuration">Score, health, input arbitration and other session rules for the chart.</param>
/// <param name="Descriptor">Identity and evidence metadata for the profile that compiled the chart.</param>
public sealed record CompiledProfile(Chart Chart, SessionConfiguration Configuration, ProfileDescriptor Descriptor)
{
    /// <summary>Profile-specific long-note presentation mapping. Null when the profile supplies no mapping.</summary>
    public HoldPresentationMapping? HoldPresentation { get; init; }

    public JudgementSession CreateSession() => new(Chart, Configuration);
}
