namespace SpireQoL.Sim;

/// <summary>
/// One way the enemy turn can go for you (decision #155): every branch that leaves you the same (HP lost, dead or not, what saved
/// you), their chance added up. Branch is the heaviest of them, or with a pick of yours among them the likeliest within its way of picking (decision #449:
/// SimEngine.ShareOfItsWay): its breakdown is what Incoming Damage shows for this outcome (one real branch with that HP lost, never a chance). Share is what orders them: its part of the branches' weight, or with a pick of yours among
/// them the most any way of picking gives it (decision #446: Chance.High, never the picks' equal shares); Chance is a SimChance (a range
/// while the search isn't done, or over your picks).
/// </summary>
public sealed record TurnOutcome(int Taken, int UnblockableTaken, bool Dies, int FairiesUsed, string? RevivedBy, int HpAfter, SimChance Chance, double Share, SimState Branch)
{
    /// <summary>Fairy in a Bottle or a listener whose ShouldDieLate held your death back (Lizard Tail) brought you back, and nothing killed you after.</summary>
    public bool Revived => !Dies && (FairiesUsed > 0 || RevivedBy != null);
}

/// <summary>The ways an enemy turn's outcome can go for you, from the simulator's branches (decision #155).</summary>
public static class TurnOutcomes
{
    /// <summary>
    /// Every outcome, the most likely first; on equal chances the worse for you first (you die, then more HP lost), so a tie never
    /// shows the kinder one. With a pick of yours among the branches (decision #446), the most likely is the one some way of picking makes
    /// most likely (its chance's most, then its least): a pick is never weighed as a roll, so two ways of picking that each make an outcome
    /// certain tie, and the worse shows. <paramref name="hpIfUnknown"/>: your HP for a branch that doesn't track it.
    /// </summary>
    public static IReadOnlyList<TurnOutcome> Of(SimOutcome outcome, int hpIfUnknown)
    {
        var branches = outcome.Branches;
        if (branches.Count == 0) return Array.Empty<TurnOutcome>();
        var total = branches.Sum(branch => branch.Weight);
        var picks = SimOutcome.AnyChoices(branches);
        double Share(IEnumerable<SimState> group) => total > 0 ? group.Sum(branch => branch.Weight) / total : (double)group.Count() / branches.Count;
        return branches
            .GroupBy(branch => (branch.Taken, branch.Died, branch.FairiesUsed, branch.RevivedBy))
            .Where(group => total <= 0 || Share(group) > 0) // a branch with no chance (an empty group of cards) isn't an outcome
            .Select(group =>
            {
                var (taken, died, fairies, tail) = group.Key;
                // The likeliest branch of its way of picking (decision #449: its share of its way's rolls, the first on a tie), never one an equal share of a
                // pick made heavier; with no pick, the heaviest.
                var branch = group.OrderByDescending(SimEngine.ShareOfItsWay).First();
                var chance = outcome.Chance(member => (member.Taken, member.Died, member.FairiesUsed, member.RevivedBy) == group.Key);
                return new TurnOutcome(taken, Math.Min(branch.UnblockableTaken, taken), died, fairies, tail, branch.You.Hp == int.MaxValue ? hpIfUnknown : branch.You.Hp,
                    chance, picks ? chance.High : Share(group), branch);
            })
            .OrderByDescending(turnOutcome => Math.Round(turnOutcome.Share, 9)).ThenByDescending(turnOutcome => picks ? Math.Round(turnOutcome.Chance.Low, 9) : 0)
            .ThenByDescending(turnOutcome => turnOutcome.Dies).ThenByDescending(turnOutcome => turnOutcome.Taken)
            .ToList();
    }

    /// <summary>
    /// The chance the enemy turn goes one of <paramref name="ways"/> (the outcome tip's "N more" row): their shares added up, or with a pick of yours
    /// among the branches the chance over the picks of any of them (decision #446: SimOutcome.Chance, the least to the most a way of picking gives).
    /// </summary>
    public static SimChance ChanceOfAny(SimOutcome outcome, IReadOnlyList<TurnOutcome> ways)
    {
        if (!SimOutcome.AnyChoices(outcome.Branches))
        {
            var share = ways.Sum(way => way.Share);
            return new SimChance(share, share, Seen: true);
        }
        return outcome.Chance(member => ways.Any(way => (way.Taken, way.Dies, way.FairiesUsed, way.RevivedBy) == (member.Taken, member.Died, member.FairiesUsed, member.RevivedBy)));
    }

    /// <summary>
    /// The HP you lose by the enemy turn, each amount's chance and whether some branch of it kills you (the dev dashboard's spread): its share of the
    /// branches' weight, or with a pick of yours among them the least to the most a way of picking gives (decision #446). The first <paramref name="most"/>.
    /// </summary>
    public static IReadOnlyList<(int Taken, double Low, double High, bool Died)> TakenSpread(SimOutcome outcome, int most)
    {
        var picks = SimOutcome.AnyChoices(outcome.Branches);
        return outcome.Branches.GroupBy(branch => branch.Taken).OrderBy(sameTaken => sameTaken.Key).Take(most).Select(sameTaken =>
        {
            var weight = sameTaken.Sum(branch => branch.Weight);
            var chance = picks ? outcome.Chance(branch => branch.Taken == sameTaken.Key) : default;
            return (sameTaken.Key, picks ? chance.Low : weight, picks ? chance.High : weight, sameTaken.Any(branch => branch.Died));
        }).ToList();
    }

    /// <summary>
    /// What the outcome tip calls the first of <paramref name="outcomes"/> (Of's order): the most likely, or where the chances are ranges and another could
    /// be as likely, one that could be (of those, the worst for you: what Of puts first).
    /// </summary>
    public static string FirstIs(IReadOnlyList<TurnOutcome> outcomes) =>
        outcomes.Skip(1).All(other => other.Chance.High <= outcomes[0].Chance.Low + 1e-9) ? "most likely" : "could be the most likely";

    /// <summary>
    /// A chance of <paramref name="outcomes"/> is a range since a teammate auto-plays a card from a hand you can't see (decision #892: SimEngine.UnseenPick):
    /// the least to the most any card they could hold gives. The outcome tip says so.
    /// </summary>
    public static bool RangeOverATeammatesHand(SimOutcome outcome, IReadOnlyList<TurnOutcome> outcomes) =>
        outcomes.Any(way => !way.Chance.Exact) && outcome.Branches.Any(branch => branch.TeammateAutoPicks.Any(pick => pick.Pick == SimEngine.UnseenPick));

    /// <summary>
    /// What makes one outcome different from another, from their breakdowns: each source whose damage (or end-of-turn block)
    /// differs, "Burn +2", "Mecha Knight −12", "I Am Invincible block +10". The first three.
    /// </summary>
    public static string Differences(SimState branch, SimState from)
    {
        var parts = new List<string>();
        void Compare(List<(string Name, int Amount)> sources, List<(string Name, int Amount)> fromSources, string what)
        {
            var amounts = sources.GroupBy(source => source.Name).ToDictionary(group => group.Key, group => group.Sum(source => source.Amount));
            var fromAmounts = fromSources.GroupBy(source => source.Name).ToDictionary(group => group.Key, group => group.Sum(source => source.Amount));
            foreach (var name in amounts.Keys.Union(fromAmounts.Keys))
            {
                var difference = amounts.GetValueOrDefault(name) - fromAmounts.GetValueOrDefault(name);
                if (difference != 0) parts.Add($"{name}{what} {(difference > 0 ? "+" : "−")}{Math.Abs(difference)}");
            }
        }
        Compare(branch.Blockable, from.Blockable, "");
        Compare(branch.Unblockable, from.Unblockable, "");
        Compare(branch.EndOfTurnBlock, from.EndOfTurnBlock, " block");
        return string.Join(", ", parts.Take(3));
    }
}
