using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A play check's report carries the simulator's start state and the play at the aim it was played at (decision #853: <c>sim_state</c>,
/// <c>sim_play</c>, its aim the play's TargetId), as a forecast report carries its start state, so a proc mismatch replays: read back, they simulate what the
/// play simulated in the game.
/// </summary>
public class ProcReportReplayTests
{
    /// <summary>
    /// Issue #535's board (FightEndTests.AnArrowLetGoAfterExplosiveArrowsWonTheFightGivesNoYah): Twin Shot+ at the 10-HP enemy under Hard to Kill 9,
    /// Explosive Arrows 11 killing the other (3 HP), Yah 2; the play as the adapter builds it (its card play, its aim, its body).
    /// </summary>
    private static (SimState Start, SimPlay Play) TwinShotOnExplosiveArrows()
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 3), Enemy(id: 1, hp: 10) } };
        foreach (var enemy in state.Enemies) enemy.Powers = enemy.Powers.With(PowerId.HardToKill, amount: 9);
        state.You.Hp = 8;
        state.You.Energy = 2;
        state.You.Arrows = 1;
        state.You.Powers = state.You.Powers.With(PowerId.Yah, amount: 2).With(PowerId.ExplosiveArrows, amount: 11);
        var play = new SimPlay
        {
            Name = "TwinShot", IsAttack = true, TargetId = 1,
            Card = new SimCardPlay(Card("TwinShot"), Who.You, Target: 1, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new ShootAction(), Attack(baseDamage: 9, hits: 2, props: SimProps.Move | SimProps.FromArrow), new ImpaleAction() },
        };
        return (state, play);
    }

    private static List<SimState> Played(SimState start, SimPlay play)
    {
        SimEngine.RunScriptTo(start.Clone(), SimScript.Of(play), out var branches, out _);
        return branches;
    }

    [Fact]
    public void AProcReportsStartStateAndPlayReplayAsThePlaySimulated()
    {
        var (start, play) = TwinShotOnExplosiveArrows();
        // What the report carries, read back as a replay case reads it.
        var replayedStart = SimState.FromJson(start.ToJson());
        var replayedPlay = SimPlay.FromJson(play.ToJson());
        Assert.Equal(play.ToJson(), replayedPlay.ToJson());
        Assert.Equal(play.TargetId, replayedPlay.TargetId);
        var played = Assert.Single(Played(start, play));
        var replayed = Assert.Single(Played(replayedStart, replayedPlay));
        Assert.Equal(played.Key(), replayed.Key());
        // The play the report was about: the fight won as the arrow is let go, so Yah gives nothing (#535: "Yah didn't fire" is the game's rule).
        Assert.False(replayed.Fired.Has(PowerId.Yah.Name));
        Assert.Equal(2, replayed.You.Energy);
    }

    [Fact]
    public void ACaseWithAPlayReplaysItThroughTheReplayCases()
    {
        // The replay cases read a case's "play" (ReplayTests): the Twin Shot case there is this board, its Yah held to fire in no branch.
        var (start, play) = TwinShotOnExplosiveArrows();
        var file = Path.Combine(AppContext.BaseDirectory, "Cases", "twin-shot-explosive-arrows-wins-without-yah.json");
        using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
        Assert.Equal(start.ToJson(), SimState.FromJson(document.RootElement.GetProperty("state").GetRawText()).ToJson());
        Assert.Equal(play.ToJson(), SimPlay.FromJson(document.RootElement.GetProperty("play").GetRawText()).ToJson());
    }
}
