using SpireQoL.Sim;

namespace SpireQoL.Diagnostics;

/// <summary>
/// A creature that joined the fight in the game during the turn the forecast check holds (decision #596), as it stood when that turn's enemy turn was
/// over: its monster's class and title, whether it stands in one of the encounter's slots, its HP and max HP, and its powers as the simulator reads
/// them (SimReaders.Powers); null powers: not compared (it died, and its powers went with it). Its block is held after a play (decision #904), not after
/// an enemy turn (null).
/// </summary>
public sealed record JoinedCreature(string Monster, string Name, bool InSlot, int Hp, int MaxHp, PowerSet? Powers, int? Block = null);

/// <summary>
/// The forecast check's creatures that join mid-fight (decision #596): pure, so its rule can be tested outside the game. A branch of the forecast
/// predicts the creatures that joined in it (its enemies not on the board as it started: a move's add, a death's spawn); the game's must be the same
/// creatures: as many, each of the same monster, in a slot or not alike, alive or dead alike, with the same powers while it lives, and its HP and max HP
/// where the simulator knows them (an HP a roll, decision #593, is never compared). Which of them holds which starting HP is left to the matching: the
/// simulator gives creatures that look alike their HPs lowest first (decision #580), so the game's are matched to the forecast's as a set, never by
/// their order. A creature joining that no branch has is a mismatch, never a skip.
/// </summary>
public static class JoinedCheck
{
    /// <summary>The creatures that joined in <paramref name="branch"/>: its enemies none of <paramref name="onBoard"/> (the ids the forecast started with), in the order they joined.</summary>
    public static List<SimEnemy> JoinedIn(SimState branch, IReadOnlySet<int> onBoard)
    {
        var joined = new List<SimEnemy>();
        foreach (var enemy in branch.Enemies)
            if (!onBoard.Contains(enemy.Id)) joined.Add(enemy);
        return joined;
    }

    /// <summary>
    /// What tells the living creatures a play or a potion brought in (<paramref name="branch"/>'s, none of <paramref name="onBoard"/>: the ids it started with) from
    /// the game's (<paramref name="after"/>'s, none of <paramref name="onBoardAfter"/>: the ids there of the creatures on the board before), in words, or null
    /// (decision #904). One that died in the same play is off the game's board, so only the living are held to each other: one side's living against the
    /// other's dead is one too few there.
    /// </summary>
    public static string? AfterAPlay(SimState branch, IReadOnlySet<int> onBoard, SimState after, IReadOnlySet<int> onBoardAfter)
    {
        var game = JoinedIn(after, onBoardAfter).Where(enemy => enemy.Hp > 0)
            .Select(enemy => new JoinedCreature(enemy.Monster, enemy.Name, enemy.InSlot, enemy.Hp, enemy.MaxHp ?? enemy.Hp, enemy.Powers, enemy.Block)).ToList();
        return Differs(JoinedIn(branch, onBoard).Where(enemy => enemy.Hp > 0).ToList(), game, turnEndKnown: true);
    }

    /// <summary>
    /// What tells <paramref name="branch"/>'s joined creatures from the game's (<paramref name="joined"/>), in words, or null when every one of the game's is one of
    /// the branch's and none is left over.
    /// </summary>
    public static string? Differs(SimState branch, IReadOnlySet<int> onBoard, IReadOnlyList<JoinedCreature> joined) =>
        // An unknown the enemies' turn's end met (SimState.UnmodelledAtTheirTurnEnd, decision #302) leaves the state after it unknown: which creatures
        // joined is still known, but not their HP, their powers or whether they live.
        Differs(JoinedIn(branch, onBoard), joined, turnEndKnown: branch.UnmodelledAtTheirTurnEnd == null);

    private static string? Differs(IReadOnlyList<SimEnemy> predicted, IReadOnlyList<JoinedCreature> joined, bool turnEndKnown)
    {
        if (predicted.Count == 0 && joined.Count == 0) return null;
        if (predicted.Count != joined.Count)
            return $"{(joined.Count == 0 ? "none" : Listed(joined))} joined, the forecast had {(predicted.Count == 0 ? "none" : Listed(predicted))}";
        // The simulator's with an HP it knows first: one whose HP is a roll matches any, so it's kept for a creature no known HP matches.
        var left = predicted.OrderBy(enemy => enemy.HpRolled ? 1 : 0).ToList();
        foreach (var creature in joined)
        {
            var match = left.FindIndex(enemy => Why(enemy, creature, turnEndKnown) == null);
            if (match >= 0)
            {
                left.RemoveAt(match);
                continue;
            }
            // The one of the same monster nearest to it, for the report: what differs.
            var nearest = left.FirstOrDefault(enemy => enemy.Monster == creature.Monster || enemy.Monster.Length == 0) ?? left[0];
            return $"a {creature.Name} joined ({Described(creature)}) that the forecast doesn't have: {Why(nearest, creature, turnEndKnown)}";
        }
        return null;
    }

    /// <summary>
    /// What tells the forecast's <paramref name="enemy"/> from the game's <paramref name="creature"/>, or null when they're the same (as far as it's known: with
    /// <paramref name="turnEndKnown"/> false, only what it is, where it stands and its max HP).
    /// </summary>
    internal static string? Why(SimEnemy enemy, JoinedCreature creature, bool turnEndKnown = true)
    {
        // A creature whose class wasn't read (a state written without it) is any monster.
        if (enemy.Monster.Length > 0 && enemy.Monster != creature.Monster) return $"the forecast's is a {enemy.Name}";
        if (enemy.InSlot != creature.InSlot) return $"the forecast's {enemy.Name} is {(enemy.InSlot ? "in" : "outside")} the encounter's slots, the game's {(creature.InSlot ? "in" : "outside")}";
        if (!enemy.HpRolled && enemy.MaxHp is { } maxHp && maxHp != creature.MaxHp) return $"the forecast's {enemy.Name} has {maxHp} max HP";
        if (!turnEndKnown) return null;
        var alive = enemy.Hp > 0;
        if (alive != creature.Hp > 0) return $"the forecast's {enemy.Name} is {(alive ? "alive" : "dead")} as the enemy turn ends";
        // A dead one's HP is the simulator's past 0 (its overkill), the game's 0: only a living one's is compared.
        if (alive && !enemy.HpRolled && enemy.Hp != creature.Hp) return $"the forecast's {enemy.Name} has {enemy.Hp} HP";
        if (alive && creature.Block is { } block && enemy.Block != block) return $"the forecast's {enemy.Name} has {enemy.Block} block";
        if (alive && creature.Powers is { } powers && PowersDiffer(enemy.Powers, powers) is { } power)
            return $"the forecast's {enemy.Name} has {(enemy.Powers[power] == 0 ? "no" : enemy.Powers[power].ToString(System.Globalization.CultureInfo.InvariantCulture))} {power.Name}";
        return null;
    }

    /// <summary>The first power whose amount differs between the two sets (an amount of 0 counting as none), or null.</summary>
    private static PowerId? PowersDiffer(PowerSet predicted, PowerSet game)
    {
        foreach (var entry in predicted.Items) if (entry.Amount != game[entry.Name]) return entry.Name;
        foreach (var entry in game.Items) if (entry.Amount != predicted[entry.Name]) return entry.Name;
        return null;
    }

    private static string Described(JoinedCreature creature) =>
        $"{creature.Hp}/{creature.MaxHp} HP, {(creature.InSlot ? "in" : "outside")} the encounter's slots{(creature.Powers is { Count: > 0 } powers ? $", {powers}" : "")}";

    private static string Listed(IReadOnlyList<JoinedCreature> joined) => string.Join(", ", joined.Select(creature => creature.Name));

    private static string Listed(IReadOnlyList<SimEnemy> predicted) => string.Join(", ", predicted.Select(enemy => enemy.Name));
}
