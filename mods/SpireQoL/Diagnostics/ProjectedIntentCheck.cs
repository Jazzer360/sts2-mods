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

    /// <summary>The rolled move is held to the forecast's moves: once the game has rolled it.</summary>
    public static bool MoveRolled(TurnPoint point) => point != TurnPoint.NotRolled;

    /// <summary>The rolled move's intent is held to the projection's numbers: once your turn's start is over and its play has begun.</summary>
    public static bool IntentDue(TurnPoint point) => point is TurnPoint.Playing or TurnPoint.Ending;

    /// <summary>What a held intent is checked as, once it's due.</summary>
    public enum Hold
    {
        /// <summary>Compared: nothing the projection doesn't follow came between the roll and the play.</summary>
        Compare,
        /// <summary>A card was played since the roll (a turn start's auto-play, a draw's play): one of your plays, which a projection doesn't follow.</summary>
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
}
