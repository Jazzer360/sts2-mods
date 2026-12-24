namespace SpireQoL.Sim;

/// <summary>
/// The extra turns a projection's players take before the enemies act (decision #906): CombatManager.SwitchFromPlayerToEnemySide's PlayersTakingExtraTurn.
/// The Intent Forecast's later turns come after them, with what each one's start and end does to what the enemies' hits count.
/// </summary>
public static partial class SimEngine
{
    /// <summary>The most extra turns in a row a projection follows; past them it's unknown (a source that never uses itself up would go on for ever).</summary>
    private const int MostExtraTurns = 10;

    /// <summary>
    /// The extra turns that come once the players' turn is over, as the game runs each: the side stays the players' and the round the same (SwitchSides),
    /// the turn number of the players taking it goes up, the listener that gave it is told (Hook.AfterTakingExtraTurn: Extra Turn goes down by one, Pael's
    /// Eye is used), then a turn of theirs alone, start and end (StartTurn, EndPlayerTurnPhaseOne with PlayersTakingExtraTurn), with no enemy rolling a move:
    /// each still holds the one on screen. Its plays aren't known, so none is made and no enemy's HP is followed from there, as in every projected turn. As its end asks again, a source
    /// whose answer reads the plays (SimModel.ExtraTurnAsksPlays: Pael's Eye, "if you played no cards") says nothing: only this turn's plays are known. Where an outcome
    /// of a roll has the extra turn and another doesn't, what comes after is unknown (Certain).
    /// </summary>
    /// <param name="branches">The projection's state, the players' turn just over (ExtraTurns asked).</param>
    /// <param name="phase">Runs a phase of the projection, ending on what every outcome shares.</param>
    private static void TakeExtraTurns(BranchSet branches, Action<Action> phase)
    {
        for (var taken = 0; branches.States.Count > 0 && ExtraTurnTakers(branches.States[0], playsKnown: taken == 0) is { Count: > 0 } takers; taken++)
        {
            if (taken == MostExtraTurns)
            {
                foreach (var state in branches.States) state.Unmodelled ??= $"more than {MostExtraTurns} extra turns in a row";
                return;
            }
            phase(() => ExtraTurnStarts(branches, takers));
            phase(() => EndOfTurn(branches));
            foreach (var state in branches.States) state.ExtraTurnPlayers = null;
        }
    }

    /// <summary>
    /// The players taking an extra turn as the players' turn is over, each with its source, in player order: as it asked (SimPlayer.ExtraTurnFrom) where the
    /// turn was this one, whose plays are known (<paramref name="playsKnown"/>); else asked again of the sources that don't read them.
    /// </summary>
    private static List<(int Player, string Source)>? ExtraTurnTakers(SimState state, bool playsKnown)
    {
        List<(int Player, string Source)>? takers = null;
        foreach (var player in state.PlayerIds)
            if (state.Player(player)?.ExtraTurnFrom is { } asked && (playsKnown ? asked : ExtraTurnSource(state, player, playsKnown: false)) is { } source) (takers ??= new()).Add((player, source));
        return takers;
    }

    /// <summary>An extra turn starts: its players', each one's source told first.</summary>
    private static void ExtraTurnStarts(BranchSet branches, List<(int Player, string Source)> takers)
    {
        var players = takers.Select(taker => taker.Player).ToArray();
        branches.Do(state => (state.ExtraTurnPlayers, state.FollowsEnemyHp) = (players, false));
        foreach (var (player, source) in takers)
            HookStep(branches, nameof(SimModel.AfterTakingExtraTurn), (model, owner, branch) => model.Name == source ? model.AfterTakingExtraTurn(branch, owner, player) : new[] { branch });
        YourTurnStart(branches);
    }
}
