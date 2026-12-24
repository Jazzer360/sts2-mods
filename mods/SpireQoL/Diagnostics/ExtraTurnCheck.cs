using SpireQoL.Sim;

namespace SpireQoL.Diagnostics;

/// <summary>
/// How your turn's end went, where an extra turn came after it (decision #912): each player's HP lost and their Osty's, in player order (null: dead as it
/// began, nothing of theirs to hold), your block gained, and each enemy that was alive with its HP then and the hits that got through its block.
/// </summary>
public sealed record TurnEndCame(IReadOnlyList<(int Taken, int OstyTaken)?> Players, int BlockGained, IReadOnlyList<(int Id, string Name, int Hp, int Through)> Enemies);

/// <summary>
/// The forecast check's hold of a turn's end that an extra turn follows (decision #912): pure, so its rule can be tested outside the game. The forecast runs
/// the enemy turn all the same (decision #319), so each branch keeps what the players had lost before it (SimState.TakenBeforeExtraTurn); one branch that had
/// the extra turn must give everything that happened.
/// </summary>
public static class ExtraTurnCheck
{
    /// <summary>What tells every branch with an extra turn from what happened (the first one's difference), or null: one of them is what happened, or none had one.</summary>
    public static string? Differs(IReadOnlyList<SimState> branches, TurnEndCame came)
    {
        string? first = null;
        var others = -1;
        foreach (var branch in branches)
        {
            var taken = branch.TakenBeforeExtraTurn;
            if (taken == null) continue;
            var why = Why(branch, taken, came);
            if (why == null) return null;
            first ??= why;
            others++;
        }
        return others > 0 ? $"{first} (nor is it any of the {others} other branches)" : first;
    }

    private static string? Why(SimState branch, IReadOnlyList<(int Taken, int OstyTaken)> taken, TurnEndCame came)
    {
        for (var i = 0; i < came.Players.Count && i < taken.Count; i++)
        {
            if (came.Players[i] == null) continue;
            var player = came.Players[i]!.Value;
            var whose = i == 0 ? "" : "teammate ";
            if (player.Taken != taken[i].Taken) return $"{whose}HP lost before the extra turn: forecast {taken[i].Taken}, actual {player.Taken}";
            if (player.OstyTaken != taken[i].OstyTaken) return $"{whose}Osty HP lost before the extra turn: forecast {taken[i].OstyTaken}, actual {player.OstyTaken}";
        }
        var block = branch.EndOfTurnBlock.Sum(source => source.Amount);
        if (block != came.BlockGained) return $"end-of-turn block before the extra turn: forecast {block}, actual {came.BlockGained}";
        foreach (var enemy in came.Enemies)
        {
            var simulated = branch.Enemy(enemy.Id);
            if (simulated == null) continue;
            if (simulated.HpAtTurnEnd != enemy.Hp) return $"enemy HP before the extra turn: {enemy.Name} predicted {simulated.HpAtTurnEnd}, actual {enemy.Hp}";
            if (simulated.UnblockedAtTurnEnd != enemy.Through) return $"hits through block before the extra turn: {enemy.Name} predicted {simulated.UnblockedAtTurnEnd}, actual {enemy.Through}";
        }
        return null;
    }
}
