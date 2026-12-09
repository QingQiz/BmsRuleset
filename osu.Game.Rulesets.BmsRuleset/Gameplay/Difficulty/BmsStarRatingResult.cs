namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Difficulty;

public class BmsStarRatingResult
{
    /// <summary>The final star rating. Zero when the chart has no supported timing tolerance.</summary>
    public double StarRating { get; init; }

    /// <summary>Mean of the four weighted difficulty percentiles centred on the 93rd percentile.</summary>
    public double Percentile93 { get; init; }

    /// <summary>Mean of the four weighted difficulty percentiles centred on the 83rd percentile.</summary>
    public double Percentile83 { get; init; }

    /// <summary>Weighted power mean of local difficulty with exponent five.</summary>
    public double WeightedMean { get; init; }
}
