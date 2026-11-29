namespace SpireQoL.Sim;

/// <summary>
/// The chance tab of a card that acts on what it draws (decision #119), from its play's outcomes (SimState.DrawnTally, each
/// outcome weighted by its share of the rolls): Escape Plan, the chance its draw is a Skill (its block); Pillage and Scrape, the
/// most likely number of Attacks drawn, or of cards drawn that cost 0, with its chance (a tie goes to the higher number).
/// </summary>
public static class DrawnChance
{
    /// <summary>Each tally and its share of the outcomes (null: the play made no such draw).</summary>
    public static SortedDictionary<int, double>? Distribution(SimOutcome outcome)
    {
        var withTally = outcome.Branches.Where(branch => branch.DrawnTally >= 0).ToList();
        if (withTally.Count == 0) return null;
        var distribution = new SortedDictionary<int, double>();
        foreach (var state in withTally) distribution[state.DrawnTally] = distribution.GetValueOrDefault(state.DrawnTally) + state.Weight;
        return distribution;
    }

    /// <summary>
    /// A pick of yours decides the tally (decision #446): some way of picking gives a tally another share than another way does, so the shares aren't a
    /// chance (a pick is never a roll). False with no pick among the branches, or where every pick comes after the draw (each way's share the same: a pick
    /// splits its branch's weight between its ways). Today's cards that act on what they draw pick nothing before it.
    /// </summary>
    public static bool PickDecides(SimOutcome outcome)
    {
        if (!SimOutcome.AnyChoices(outcome.Branches)) return false;
        var withTally = outcome.Branches.Where(branch => branch.DrawnTally >= 0).ToList();
        foreach (var tally in withTally.Select(branch => branch.DrawnTally).Distinct())
        {
            var (least, most) = SimOutcome.ChoiceBounds(withTally, branch => branch.Choices, branch => branch.DrawnTally == tally ? branch.Weight : 0,
                branch => branch.DrawnTally == tally ? branch.Weight : 0);
            if (most - least > 1e-9) return true;
        }
        return false;
    }

    /// <summary>The chance the tally is above 0 (Escape Plan: it drew a Skill).</summary>
    public static double ChanceOfAny(SortedDictionary<int, double> distribution) => distribution.Where(entry => entry.Key > 0).Sum(entry => entry.Value) / Total(distribution);

    /// <summary>The most likely tally and its chance; a tie goes to the higher tally.</summary>
    public static (int Tally, double Chance) MostLikely(SortedDictionary<int, double> distribution)
    {
        var best = distribution.OrderByDescending(entry => Math.Round(entry.Value, 9)).ThenByDescending(entry => entry.Key).First();
        return (best.Key, best.Value / Total(distribution));
    }

    private static double Total(SortedDictionary<int, double> distribution) => Math.Max(1e-12, distribution.Values.Sum());
}
