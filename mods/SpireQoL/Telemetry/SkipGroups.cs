namespace SpireQoL.Telemetry;

/// <summary>What a skipped check means for its turn (decision #577).</summary>
public enum SkipGroup
{
    /// <summary>Something not modelled, or a check that couldn't run: the turn counts as not fully checked (amber), and the reason names its TRACKER item.</summary>
    Gap,
    /// <summary>Nothing to check: the fight or your turn ended before the check could look, or a pick inside the play (decision #167). Counts as checked.</summary>
    Expected,
    /// <summary>Another check holds it (the enemy turn's check, for what your turn's end pays): the turn counts by that check's result.</summary>
    Held,
}

/// <summary>
/// The skip groups' names in the dev stream, and the reasons' TRACKER items (decision #578: every reason is a <see cref="SkipReason"/>, its group
/// its own, never read from its text).
/// </summary>
public static class SkipGroups
{
    /// <summary>The group's name in the dev stream ("gap", "expected", "held").</summary>
    public static string Name(SkipGroup group) => group switch
    {
        SkipGroup.Expected => "expected",
        SkipGroup.Held => "held",
        _ => "gap",
    };

    /// <summary>Every gap's TRACKER item words, for the test that each one is an open TRACKER item.</summary>
    public static IEnumerable<string> TrackerItems => SkipReason.All.Where(reason => reason.Group == SkipGroup.Gap).Select(reason => reason.Item).Distinct();
}
