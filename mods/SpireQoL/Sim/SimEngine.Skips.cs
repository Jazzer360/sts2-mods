namespace SpireQoL.Sim;

/// <summary>
/// What a projection's skipped commands set off (decision #867): a projection goes past a body whose commands change only what it doesn't follow
/// (decision #308), and past the players' hand's draw (decision #306), but those commands tell the board's listeners, and a listener's answer may change
/// what it follows. Where the projection asks for it (SimState.ListenersOfSkipsUnknown), a listener on the board that hears one and whose code there may
/// change what it follows makes the state unknown, with why.
/// </summary>
public static partial class SimEngine
{
    /// <summary>
    /// A command a projection went past told <paramref name="tells"/> (SkipListening, decision #867), for <paramref name="owner"/>'s side, from
    /// <paramref name="source"/>'s code (<paramref name="sourceClass"/>: a power's or relic's class, null for the hand's draw): every listener on the board
    /// that hears one of them, in turn what each sets off, and the first whose code there may change what a projection follows (or can't be read)
    /// leaves the state unknown. A listener that hears only its owner's events (SkipListener.OwnersOnly) hears only what its owner's side went past; one
    /// that hears only its own changes (OnlyItsOwn), only its own class's.
    /// </summary>
    internal static void SkipHeard(SimState state, IReadOnlyList<string>? tells, int owner, string source, string? sourceClass)
    {
        if (!state.ListenersOfSkipsUnknown || state.Unmodelled != null || tells is not { Count: > 0 }) return;
        if (tells.Contains(SkipListening.NotRead))
        {
            state.Unmodelled = $"what {source} sets off isn't read from the game's code, and a projection goes past it";
            return;
        }
        var board = ListenersOnBoard(state);
        var enemySide = Who.IsEnemy(owner);
        var heard = new HashSet<string>(tells, StringComparer.Ordinal);
        var waiting = new Queue<string>(tells);
        while (waiting.Count > 0)
        {
            var hook = waiting.Dequeue();
            foreach (var listener in SimModels.SkipListenersOf(hook))
            {
                if (listener.OnlyItsOwn && listener.Name != sourceClass) continue;
                if (!board.Any(each => each.Name == listener.Name && (!listener.OwnersOnly || each.EnemySide == enemySide))) continue;
                if (listener.Follows || listener.Tells?.Contains(SkipListening.NotRead) == true)
                {
                    state.Unmodelled = $"{listener.Name} hears {hook}, which {source} sets off where a projection goes past it";
                    return;
                }
                foreach (var next in listener.Tells ?? Array.Empty<string>()) if (heard.Add(next)) waiting.Enqueue(next);
            }
        }
    }

    /// <summary>The board's listeners a projection's skipped commands may tell (Hook's listeners as the simulator holds them): each power, relic and monster class, by its side.</summary>
    private static List<(string Name, bool EnemySide)> ListenersOnBoard(SimState state)
    {
        var board = new List<(string Name, bool EnemySide)>();
        foreach (var id in state.PlayerIds)
        {
            var player = state.Player(id)!;
            foreach (var entry in player.Powers.Items) board.Add((entry.Name.Name, false));
            foreach (var entry in player.Relics.Items) board.Add((entry.Name.Name, false));
            foreach (var kind in PetKinds)
                foreach (var entry in player.PetPowers(kind).Items) board.Add((entry.Name.Name, false));
        }
        foreach (var enemy in state.Enemies)
        {
            if (!enemy.Alive) continue;
            foreach (var entry in enemy.Powers.Items) board.Add((entry.Name.Name, true));
            if (enemy.Monster.Length > 0) board.Add((enemy.Monster, true));
        }
        return board;
    }
}
