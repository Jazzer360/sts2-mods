using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Which plays of a replayed card start with its target Impaled (decompile v0.114.0): Ki Hop draws only when its target is
/// Impaled as each play starts (KiHop.OnPlay: wasImpaled before the hit), and each of your powered hits counts your Impaled
/// down (ImpaledPower.AfterDamageReceived: at 0 an arrow comes loose, the counter starts again at 3, the power goes with the
/// last arrow), run through Impaled's read model (decision #479), where it was counted by hand: the same counts.
/// </summary>
public class SimImpaledPlaysTests
{
    private static readonly SimCard KiHop = new("KiHop", SimCardType.Attack);

    /// <summary>Enemy 0 with your arrows in it at a hit counter, and a teammate's or not.</summary>
    private static SimState Board(int yourArrows, int counter, bool teammateArrow = false)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 1000 } } };
        state.You.Hp = 50;
        if (yourArrows > 0) ScriptBuilder.Impale(state, enemyId: 0, Who.You, yourArrows, counter);
        if (teammateArrow) ScriptBuilder.Impale(state, enemyId: 0, Who.Teammate(teammateIndex: 0), arrows: 1, hitCounter: 3);
        return state;
    }

    private static int? Plays(SimState board, int hitsPerPlay, int plays, bool byAnyone = true) =>
        SimEngine.PlaysStartingImpaled(board, target: 0, byAnyone, KiHop, hitsPerPlay, plays);

    [Fact]
    public void TheFirstPlaysHitLoosensTheLastArrow()
        // Issue #331: Ki Hop+ replayed by Glam at an enemy with one arrow and 1 hit left: only the first play draws.
        => Assert.Equal(1, Plays(Board(yourArrows: 1, counter: 1), hitsPerPlay: 1, plays: 2));

    [Fact]
    public void HitsLeftOnTheCounterKeepItImpaled()
        => Assert.Equal(2, Plays(Board(yourArrows: 1, counter: 2), hitsPerPlay: 1, plays: 2));

    [Fact]
    public void ASecondArrowKeepsItImpaledAfterTheFirstComesLoose()
        // The first hit loosens one arrow (counter back to 3); the second arrow is still in.
        => Assert.Equal(2, Plays(Board(yourArrows: 2, counter: 1), hitsPerPlay: 1, plays: 2));

    [Fact]
    public void ATeammatesArrowKeepsItImpaled()
        => Assert.Equal(3, Plays(Board(yourArrows: 0, counter: 3, teammateArrow: true), hitsPerPlay: 1, plays: 3));

    [Fact]
    public void ATeammatesArrowIsntYours()
        // CreatureIsImpaledByPlayersArrow asks for your copy: a teammate's alone isn't one.
        => Assert.Equal(0, Plays(Board(yourArrows: 0, counter: 3, teammateArrow: true), hitsPerPlay: 1, plays: 2, byAnyone: false));

    [Fact]
    public void NotImpaledMeansNoPlayDraws()
        => Assert.Equal(0, Plays(Board(yourArrows: 0, counter: 3), hitsPerPlay: 1, plays: 2));

    [Fact]
    public void SeveralHitsAPlayCountDownFaster()
        // Counter 3, three hits a play: the arrow comes loose on the first play's last hit.
        => Assert.Equal(1, Plays(Board(yourArrows: 1, counter: 3), hitsPerPlay: 3, plays: 2));

    [Fact]
    public void TheBoardIsntChanged()
    {
        var board = Board(yourArrows: 1, counter: 1);
        Assert.Equal(1, Plays(board, hitsPerPlay: 1, plays: 2));
        Assert.True(SimEngine.IsImpaledBy(board, enemy: 0, Who.You));
        Assert.Equal((1, 1), ScriptBuilder.ImpaledBy(board, enemyId: 0, Who.You));
    }
}
