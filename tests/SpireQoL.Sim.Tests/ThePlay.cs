namespace SpireQoL.Sim.Tests;

/// <summary>
/// The branches as a play (or a script of plays) leaves them, before the turn's end (SimEngine.RunScriptTo): for what a test asserts of the hand or the
/// piles as the play leaves them. SimEngine.Run goes on through the turn's end, where the hand acts, exhausts and is flushed into the discard pile.
/// </summary>
internal static class ThePlay
{
    public static List<SimState> Leaves(SimState start, SimPlay play) => Leaves(start, SimScript.Of(play));

    public static List<SimState> Leaves(SimState start, SimScript script)
    {
        SimEngine.RunScriptTo(start, script, out var branches, out _);
        return branches;
    }
}
