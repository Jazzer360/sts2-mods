using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A board after some plays, as the adapter reads it then for the next one (the parity harnesses' plays before the last): the plays' one branch, with
/// the play log they left cleared (what fired and what flashed: SimState.Fired, FiredAny, Flashed, FlashedAny), since a board read starts with none and
/// the next play's tabs read that play's alone.
/// </summary>
internal static class PlayedBoard
{
    public static SimState After(SimState start, IEnumerable<SimPlay> plays)
    {
        var script = new SimScript { Name = "before" };
        foreach (var play in plays) script.Actions.AddRange(SimScript.Of(play).Actions);
        if (script.Actions.Count == 0) return start;
        SimEngine.RunScriptTo(start, script, out var after, out _);
        var board = Assert.Single(after);
        board.Fired = board.FiredAny = board.Flashed = board.FlashedAny = NamedCounts.Empty;
        return board;
    }
}
