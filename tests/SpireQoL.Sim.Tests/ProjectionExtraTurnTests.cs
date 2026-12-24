using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// An extra turn in the Intent Forecast's projection (decision #906; CombatManager.SwitchFromPlayerToEnemySide: PlayersTakingExtraTurn): it comes before the
/// enemies act, so what a turn of yours does as it starts and ends happens once more before the later turns' hits. Told here by Debilitate on you
/// (DebilitatePower.AfterSideTurnEnd: `participants.Contains(base.Owner)` → Decrement; Vulnerable's 1.5 is 2 while it lasts), one stack of which goes each turn
/// of yours that ends.
/// </summary>
public class ProjectionExtraTurnTests
{
    private const int Hit = 6;
    private const int Vulnerable = 9;
    private const int Debilitated = 12;

    private static SimState Board(int debilitate)
    {
        var state = new SimState { TurnNumber = 3, RoundNumber = 3 };
        state.You.Hp = state.You.MaxHp = 80;
        state.You.Powers = PowerSet.Empty.With(PowerId.Vulnerable, amount: 9).With(PowerId.Debilitate, amount: debilitate);
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 60 });
        return state;
    }

    /// <summary>What a hit of 6 the turn after next reads as your next turn starts.</summary>
    private static int AtYourNextTurn(SimState state)
    {
        var jab = new ProjectedMove("JAB") { Intent = new[] { new IntentHit(Base: Hit) }, Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) }, OnlyAttacks = true };
        var turns = new[] { new[] { new ProjectedChoice(EnemyId: 0, new[] { (jab, 1.0) }) } };
        var hits = SimEngine.Project(state, turns).Of(turn: 0, enemyId: 0, move: "JAB")!;
        Assert.True(hits.Unknown == null, hits.Unknown);
        return Assert.Single(hits.AtYourTurnStart!);
    }

    [Fact]
    public void AnExtraTurnEndsOnceMoreBeforeTheEnemiesAct()
    {
        Assert.Equal(Debilitated, AtYourNextTurn(Board(debilitate: 2))); // this turn's end takes one, one is left
        var extra = Board(debilitate: 2);
        extra.You.Powers = extra.You.Powers.With(PowerId.ExtraTurn, amount: 1);
        Assert.Equal(Vulnerable, AtYourNextTurn(extra)); // the extra turn's end takes the other
    }

    [Fact]
    public void EachExtraTurnUsesOneOfItsStacks()
    {
        // ExtraTurnPower.AfterTakingExtraTurn: Decrement; the extra turn's end asks again while its amount is above 0.
        foreach (var (debilitate, expected) in new[] { (3, Vulnerable), (4, Debilitated) })
        {
            var state = Board(debilitate);
            state.You.Powers = state.You.Powers.With(PowerId.ExtraTurn, amount: 2);
            Assert.Equal(expected, AtYourNextTurn(state));
        }
    }

    [Fact]
    public void PaelsEyeGivesOneAndIsUsed()
    {
        // PaelsEye.AfterTakingExtraTurn sets UsedThisCombat: one extra turn, not one after each turn with no plays.
        foreach (var (debilitate, expected) in new[] { (2, Vulnerable), (3, Debilitated) })
        {
            var state = Board(debilitate);
            GivePaelsEye(state);
            Assert.Equal(expected, AtYourNextTurn(state));
        }
    }

    [Fact]
    public void PaelsEyeSaysNothingOfATurnWhosePlaysArentKnown()
    {
        // Used by a card this turn, so Extra Turn gives the extra turn; its end asks Pael's Eye whether a card was played in it, which isn't known: none is counted.
        var state = Board(debilitate: 3);
        GivePaelsEye(state);
        state.You.Turn = state.You.Turn.With(PaelsEyesPlays.Key, 1);
        state.You.Powers = state.You.Powers.With(PowerId.ExtraTurn, amount: 1);
        Assert.Equal(Debilitated, AtYourNextTurn(state));
    }

    [Fact]
    public void ATeammatesExtraTurnIsntYours()
    {
        // StartTurn and EndPlayerTurnPhaseOne with PlayersTakingExtraTurn: the turn's participants are the players taking it alone.
        var state = Board(debilitate: 2);
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, Powers = PowerSet.Empty.With(PowerId.ExtraTurn, amount: 1) });
        Assert.Equal(Debilitated, AtYourNextTurn(state));
    }

    [Fact]
    public void ARollThatDecidesTheExtraTurnLeavesWhatFollowsUnknown()
    {
        var before = Board(debilitate: 2);
        var with = before.Clone();
        with.You.ExtraTurnFrom = PowerId.ExtraTurn.Name;
        Assert.NotNull(SimEngine.Certain(before, new List<SimState> { before.Clone(), with }).Unmodelled);
        Assert.Null(SimEngine.Certain(before, new List<SimState> { with.Clone(), with }).Unmodelled);
    }
}
