namespace SpireQoL.Diagnostics;

/// <summary>
/// The board your turn's end begins from, which the forecast check freezes (decision #757): pure, so the moments of a fight can be played through it in
/// the simulator's tests. The check froze the forecast of your turn's last frame. A card that ends your turn (Void Form: <c>PlayerCmd.EndTurn</c> in its
/// OnPlay) marks you ready while its play still runs; the rest of the play (its <c>Hook.AfterCardPlayed</c>: Afterimage's block) runs after that, and the
/// turn's end begins as the play's action leaves the queue (<c>ActionQueueSet.PopAction</c>, on the action's AfterFinished, runs
/// <c>CombatManager.AfterAllPlayersReadyToEndTurn</c>'s wait to its end inline), with no frame between. So the last frame's board was read mid-play.
/// The action's <c>JustBeforeFinished</c> (<c>ActionExecutor.JustBeforeActionFinishedExecuting</c>) comes after the whole play and before that: the
/// board there is the one the turn's end begins from.
/// </summary>
public static class TurnEndBoard
{
    /// <summary>
    /// An action is finishing: the turn's end begins as it leaves the queue where it's still your side's turn (no turn's end running yet) and every player
    /// is ready to end it, so the board is read there. Pressing End Turn is such an action too (its board is the last frame's again).
    /// </summary>
    public static bool ReadAsActionFinishes(bool playersTurn, bool everyoneReady) => playersTurn && everyoneReady;
}
