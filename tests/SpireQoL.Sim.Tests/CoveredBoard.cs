namespace SpireQoL.Sim.Tests;

/// <summary>
/// A board with Intercepts played before it was read, as the adapter reads it (decision #451): each Covered a copy of its own on the player it covers,
/// with its applier, and the applier's Intercept counting each player it covers once in its list of them (its own data's coveredCreatures: its count
/// and each player's place in it).
/// </summary>
internal static class CoveredBoard
{
    /// <summary>The count of Intercept's list of the players it covers (its own data's coveredCreatures.Count, its read model's state).</summary>
    public static readonly string CoveredCount = PowerId.Intercept.Name + ".Data.coveredCreatures.Count";

    /// <summary>How many times Intercept's list of the players it covers holds <paramref name="covered"/>.</summary>
    public static string CoversKey(int covered) => SimKeys.PerCreature(PowerId.Intercept.Name, "Data.coveredCreatures", covered);

    /// <summary>
    /// <paramref name="coverer"/> covers <paramref name="covered"/>: a copy of Covered on them applied by the coverer, and the coverer's Intercept
    /// (given where they have none) counting them once.
    /// </summary>
    public static void Cover(SimState state, int covered, int coverer)
    {
        var powers = SimEngine.PowersOf(state, covered);
        var copies = powers[PowerId.Covered];
        SimEngine.SetPowers(state, covered, powers.With(PowerId.Covered, copies + 1, DataCreature.Of(coverer)));
        SimEngine.SetFields(state, covered, SimEngine.FieldsOf(state, covered).With(PowerId.Covered.Name + "@" + (copies + 1), 1, DataCreature.Of(coverer)));
        var covering = SimEngine.PowersOf(state, coverer);
        if (!covering.Has(PowerId.Intercept)) SimEngine.SetPowers(state, coverer, covering.With(PowerId.Intercept, amount: 1));
        var fields = SimEngine.FieldsOf(state, coverer);
        if (fields[CoversKey(covered)] > 0) return;
        SimEngine.SetFields(state, coverer, fields.With(CoversKey(covered), 1).With(CoveredCount, fields[CoveredCount] + 1));
    }
}
