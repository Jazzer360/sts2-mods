namespace SpireQoL.Diagnostics;

/// <summary>
/// Your turn's end running inside a play's action (decision #569): pure, so the play check's attribution can be played through it in the
/// simulator's tests. A card that ends your turn (Void Form: <c>PlayerCmd.EndTurn</c>, which marks its player ready to end the turn) lets the
/// game's turn end start once the play's commands are done (CombatManager.AfterAllPlayersReadyToEndTurn waits for the player-driven actions,
/// then runs phase one: the turn's-end hooks, Plating's block) while the play's action hasn't finished yet, and the side is still the players'.
/// The same happens when End Turn is pressed while a card resolves. What the turn's end does from then on isn't the play's: its history
/// entries and flashes are left out of the play's window, and the state as the action finishes is the turn end's, not the play's.
/// </summary>
public sealed class TurnEndInPlay
{
    /// <summary>
    /// The game's turn end is running: its first phase (<c>CombatManager.EndingPlayerTurnPhaseOne</c>: the auto-plays and the turn's-end hooks),
    /// its second (<c>EndingPlayerTurnPhaseTwo</c>), or the enemies' side already.
    /// </summary>
    public static bool Running(bool playersSide, bool phaseOne, bool phaseTwo) => !playersSide || phaseOne || phaseTwo;

    /// <summary>The play began inside the turn end (a card the turn's end auto-plays): what happens there is its own.</summary>
    public bool BeganInIt { get; private set; }

    /// <summary>The turn end began while the play's action was running.</summary>
    public bool Came { get; private set; }

    /// <summary>The play's action starts, with the turn end running or not.</summary>
    public TurnEndInPlay(bool running) => BeganInIt = running;

    /// <summary>
    /// A history entry or a flash while the play's action is the one running: the play's, unless the turn end began since the play did (and
    /// then every later one isn't either: the turn end goes on until the play's action finishes).
    /// </summary>
    public bool IsThePlays(bool running)
    {
        if (!BeganInIt && running) Came = true;
        return !Came;
    }

    /// <summary>
    /// As the play's action finishes: the state is what the turn end left, not the play (decision #126 for the enemies' side; #569 for the turn end
    /// inside the action), so it isn't held to the play.
    /// </summary>
    public bool StateIsTheTurnEnds(bool playersSide, bool running) => !playersSide || !BeganInIt && (Came || running);
}
