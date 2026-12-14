namespace SpireQoL.Diagnostics;

/// <summary>
/// Whether the fight's own state went back while it went on (decision #852), told from the game's state alone, never from which mods are installed:
/// pure, so a fight's frames can be played through it in the simulator's tests. In the game the round only counts up (<c>CombatState.RoundNumber</c>:
/// 1 as the fight's state is made, then <c>RoundNumber++</c> as each round ends, on both branches) and the fight's history only grows
/// (<c>CombatHistory</c> adds an entry and clears only once the fight is over or dropped, while no fight is in progress), and a fight's state is made
/// once, as it's set up. So, with no frame out of a fight between, a round lower than one already seen, a history shorter than already seen, or another
/// fight's state is a restore of an earlier point (a Rewind, a restart replayed into the same fight), never the game's own flow. The audits compare what
/// happened against what they held from before it (a forecast frozen at a turn's end, a play's start), which the restored fight doesn't continue:
/// they stop for the rest of the fight, each check counted as a skip with its reason (SkipReason.FightWentBack).
/// </summary>
public sealed class FightTimeline
{
    /// <summary>The fight seen since the last frame out of one (its state object), or null: none yet.</summary>
    private object? _fight;
    private int _highestRound;
    private int _longestHistory;

    /// <summary>How the fight's state went back, first seen (null: it hasn't): its kind and what was seen, for the log.</summary>
    public string? WentBack { get; private set; }

    /// <summary>A frame out of any fight: the next one starts over.</summary>
    public void OutOfFight()
    {
        _fight = null;
        _highestRound = _longestHistory = 0;
        WentBack = null;
    }

    /// <summary>
    /// What the fight shows now: its state object, its round and how many entries its history holds. True the first time it shows it went back; once it
    /// has, it stays so until a frame out of the fight.
    /// </summary>
    public bool Observe(object fight, int round, int historyCount)
    {
        if (WentBack != null) return false;
        if (_fight != null && !ReferenceEquals(fight, _fight))
            WentBack = $"another fight's state while the fight went on (round {_highestRound} seen, now round {round})";
        else if (round < _highestRound) WentBack = $"its round went from {_highestRound} to {round}";
        else if (historyCount < _longestHistory) WentBack = $"its history went from {_longestHistory} entries to {historyCount}";
        _fight = fight;
        _highestRound = Math.Max(_highestRound, round);
        _longestHistory = Math.Max(_longestHistory, historyCount);
        return WentBack != null;
    }
}
