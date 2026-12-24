namespace SpireQoL.Diagnostics;

/// <summary>
/// When the forecast audit holds the turn it froze to what happened (decision #565): pure, so the frames of a fight can be played through it in
/// the simulator's tests. Your death is the game's Died event (Creature.InvokeDiedEvent), not HP 0: a death Fairy in a Bottle or Lizard Tail holds
/// back passes through 0 before its heal.
/// </summary>
public sealed class ForecastCheckTiming
{
    /// <summary>When the frozen turn is checked, or not yet.</summary>
    public enum Check
    {
        NotYet,
        /// <summary>You died with no teammate alive: the fight ends without another turn, so what happened up to your death is checked now.</summary>
        AtYourDeath,
        /// <summary>
        /// The players' next turn has started (their turn numbers past the frozen ones): the enemy turn is over, or an extra turn came instead, a teammate's
        /// too, which raises theirs alone (decision #912).
        /// </summary>
        AtTheNextTurn,
    }

    /// <summary>You died since the turn was frozen (and nothing has revived you): the check holds you to your death.</summary>
    public bool YouDied { get; private set; }

    /// <summary>The game's Died event on your creature.</summary>
    public void OnYouDied() => YouDied = true;

    /// <summary>The game's Revived event on your creature.</summary>
    public void OnYouRevived() => YouDied = false;

    /// <summary>A new creature watched (a new fight): no death of its yet.</summary>
    public void Reset() => YouDied = false;

    /// <summary>
    /// Your turn's end froze its forecast. A death before it (dead all turn while a teammate played on: 2.0.1's report #507, checked the frame after
    /// the freeze with nothing in its window) isn't this turn's: the forecast was made with you dead.
    /// </summary>
    public void Froze() => YouDied = false;

    /// <summary>
    /// What this frame does with the frozen turn. With a teammate alive the fight goes on past your death: the enemies' later hits land on them
    /// (2.0.1's report #516: the Queen's last two hits on your teammate, after her third killed you), so the turn waits for the players' next turn.
    /// <paramref name="turns"/> and <paramref name="frozenTurns"/>: every player's turn number added up, now and as the turn was frozen.
    /// </summary>
    public Check Due(bool frozen, bool teammateAlive, bool playerTurn, int turns, int frozenTurns)
    {
        if (!frozen) return Check.NotYet;
        if (YouDied && !teammateAlive) return Check.AtYourDeath;
        return playerTurn && turns > frozenTurns ? Check.AtTheNextTurn : Check.NotYet;
    }
}
