using System.Text.Json;
using SpireQoL.Diagnostics;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The board the forecast check freezes as your turn ends (decision #757), as 2.0.1's reports #586, #587, #588 and #392 had it: Void Form+ ends your
/// turn inside its play, the rest of the play (Afterimage's block in its AfterCardPlayed) runs after that, and the turn's end begins as the play's
/// action leaves the queue, with no frame between. The forecast frozen from the last frame's board left Afterimage's 1 block out.
/// </summary>
public class TurnEndBoardTests
{
    [Fact]
    public void TheBoardIsReadAsAnActionFinishesWhereTheTurnsEndBeginsNext()
    {
        // Void Form's play finishing: you're ready (PlayerCmd.EndTurn in its OnPlay), still your side's turn: its end begins as the play leaves the queue.
        Assert.True(TurnEndBoard.ReadAsActionFinishes(playersTurn: true, everyoneReady: true));
        // Any other play (you aren't ready), or a teammate not ready yet (multiplayer: your turn's end waits for them): frames go on.
        Assert.False(TurnEndBoard.ReadAsActionFinishes(playersTurn: true, everyoneReady: false));
        // The turn's end already running (an auto-play it makes) or the enemies' side: the forecast is frozen already.
        Assert.False(TurnEndBoard.ReadAsActionFinishes(playersTurn: false, everyoneReady: true));
    }

    [Theory]
    [InlineData("void-form-afterimage-soul-nexus.json", 12)]
    [InlineData("void-form-afterimage-knights.json", 11)]
    public void TheBoardMidPlayLeavesOutWhatTheRestOfThePlayGives(string file, int taken)
    {
        // The board the turn's end began from (the replay case: the game's HP lost) and the report's own, read mid-play, one block short: Afterimage's,
        // which its AfterCardPlayed gave after the last frame. So the simulator was right from the turn's end's board; the frozen board was the wrong one.
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cases", file)));
        var atTurnEnd = SimState.FromJson(doc.RootElement.GetProperty("state").GetRawText());
        var outcome = SimEngine.Run(atTurnEnd);
        Assert.Equal(taken, outcome.TakenMin);
        Assert.Equal(taken, outcome.TakenMax);
        var midPlay = SimState.FromJson(doc.RootElement.GetProperty("state").GetRawText());
        midPlay.You.Block -= 1;
        Assert.Equal(taken + 1, SimEngine.Run(midPlay).TakenMax);
    }
}
