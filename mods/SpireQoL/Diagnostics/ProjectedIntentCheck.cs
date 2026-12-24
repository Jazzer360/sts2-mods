namespace SpireQoL.Diagnostics;

/// <summary>
/// When the intent check holds the projection's numbers to the game's intent (decision #869): pure, so its rule can be tested outside the game. The
/// projection reads a move's hits on you as its intent reads once your turn's start is over (SimEngine.YourTurnStart runs all of it: AfterSideTurnStart's
/// Conductor's Baton power gone, your block cleared), which is what you see as your turn's play begins. The game rolls the move earlier, as its
/// BeforeSideTurnStart ends (CombatManager.StartTurn: the players' phase Start, then each enemy's PrepareForNextTurn), with the rest of the turn's start
/// still to run: the move is held to the roll there, its intent to the numbers once the play phase begins.
/// </summary>
public static class ProjectedIntentCheck
{
    /// <summary>Where your new turn is: the game's PlayerTurnPhase, the same on both branches.</summary>
    public enum TurnPoint
    {
        /// <summary>None: the moves for the turn aren't rolled yet (the enemies' turn, or its BeforeSideTurnStart).</summary>
        NotRolled,
        /// <summary>Start: rolled, with the rest of the turn's start still to run (block clear, the hand's draw, AfterSideTurnStart).</summary>
        Starting,
        /// <summary>AutoPrePlay: the turn's start is over, its auto-plays (History Course, Whispering Earring, Imbued) running.</summary>
        AutoPlaying,
        /// <summary>Play: your turn's play has begun.</summary>
        Playing,
        /// <summary>AutoPostPlay or End: your turn is ending.</summary>
        Ending,
    }

    /// <summary>
    /// The enemies had a turn since your turn of round <paramref name="roundAtTurnEnd"/> ended, so each rolled a move for the players' turn begun now
    /// (decision #888): a round ends only with the enemies' turn (CombatManager.SwitchSides: RoundNumber++ with no player taking an extra turn). An extra
    /// turn (Extra Turn, Pael's Eye) starts in the same round with no roll (StartTurn: PrepareForNextTurn only outside one): each enemy still holds the
    /// move it was about to make, which the projection isn't of.
    /// </summary>
    public static bool EnemiesTurnCame(int roundAtTurnEnd, int roundNow) => roundNow != roundAtTurnEnd;

    /// <summary>What the enemies' deaths between your turn's end and their roll leave of the check (decision #909).</summary>
    public enum DeathHold
    {
        /// <summary>The ones that died are the ones the projection had dying (none, mostly): the others' moves are held to it.</summary>
        AsProjected,
        /// <summary>One the projection had dying for certain didn't: a mismatch, and nothing else of it can be held.</summary>
        OneLived,
        /// <summary>One died that the projection doesn't have dying (a roll's, or one it couldn't follow): what its death changes isn't in it.</summary>
        AnotherDied,
    }

    /// <summary>What the check holds after the deaths since your turn ended (<paramref name="died"/>), the projection having <paramref name="projected"/> die.</summary>
    public static DeathHold Deaths(IReadOnlySet<int> projected, IReadOnlySet<int> died) =>
        !projected.IsSubsetOf(died) ? DeathHold.OneLived
        : died.Count > projected.Count ? DeathHold.AnotherDied
        : DeathHold.AsProjected;

    /// <summary>The rolled move is held to the forecast's moves: once the game has rolled it.</summary>
    public static bool MoveRolled(TurnPoint point) => point != TurnPoint.NotRolled;

    /// <summary>The rolled move's intent is held to the projection's numbers: once your turn's start is over and its play has begun.</summary>
    public static bool IntentDue(TurnPoint point) => point is TurnPoint.Playing or TurnPoint.Ending;

    /// <summary>What a held intent is checked as, once it's due.</summary>
    public enum Hold
    {
        /// <summary>Compared: nothing the projection doesn't follow came between the roll and the play.</summary>
        Compare,
        /// <summary>A card was played since the roll (a turn start's auto-play, a draw's play) that the projection didn't play too (it plays History Course's copy: decision #910).</summary>
        CardPlayed,
        /// <summary>A creature of the projection's died since the roll: a projection works out no one's death (decision #308).</summary>
        EnemyDied,
        /// <summary>Its move isn't the one rolled any more (a move set as your turn started).</summary>
        MoveChanged,
    }

    /// <summary>What a held intent is checked as: in this order, as each makes the next meaningless.</summary>
    public static Hold Held(bool enemyDiedSinceRoll, bool sameMove, bool cardPlayedSinceRoll) =>
        enemyDiedSinceRoll ? Hold.EnemyDied
        : !sameMove ? Hold.MoveChanged
        : cardPlayedSinceRoll ? Hold.CardPlayed
        : Hold.Compare;

    /// <summary>What a held landing (a projected move's hits as they land) is checked as in its turn's window, as that turn of yours ends.</summary>
    public enum LandingHold
    {
        /// <summary>Compared: your turn left what it counts as the projection had it.</summary>
        Compare,
        /// <summary>Its enemy died: it makes no hit.</summary>
        ItsEnemyDied,
        /// <summary>Its intent reads otherwise than as your turn's play began (or its move changed): your plays did it, which a projection leaves out.</summary>
        IntentChanged,
        /// <summary>Another enemy died on your turn, and its hits as they land aren't its intent's: what the enemies do before them was part of it.</summary>
        AnotherDied,
    }

    /// <summary>
    /// What a held landing is checked as (decision #907), in this order. A projection works out no death (decision #308), but one on your turn changes only what
    /// comes between your turn and the hits: where the projection had nothing change them there (they land as the intent read when your play began) and the intent
    /// still reads the same, they're held as any other.
    /// </summary>
    public static LandingHold AtTurnEnd(bool itsEnemyDied, bool sameIntent, bool anotherDied, bool landsAsItReads) =>
        itsEnemyDied ? LandingHold.ItsEnemyDied
        : !sameIntent ? LandingHold.IntentChanged
        : anotherDied && !landsAsItReads ? LandingHold.AnotherDied
        : LandingHold.Compare;
}
