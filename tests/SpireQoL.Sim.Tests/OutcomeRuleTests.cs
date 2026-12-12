using SpireQoL.Sim.Models;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The rules tabs judged on how the turn ends share (OutcomeRules, Sim/Models/OutcomeModels.cs), each on an outcome built for it: what sets the
/// tab off, whether it warns, and what each branch or some outcome of it holds.
/// </summary>
public class OutcomeRuleTests
{
    private static SimState WithEnemy(int hp) => new() { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = hp } } };

    [Fact]
    public void KillingItWarnsWhereThePlayKillsItInSomeBranch()
    {
        var rule = OutcomeRules.KillsIt(enemy: 1);
        Assert.True(rule.Harmful);
        Assert.True(rule.SetOff(new SimOutcome { KilledByPlayInAny = { 1 } }));
        Assert.False(rule.SetOff(new SimOutcome { KilledByPlayInAny = { 2 } }));
    }

    [Fact]
    public void KillingItHoldsInABranchWhereItIsDeadOrGone()
    {
        var rule = OutcomeRules.KillsIt(enemy: 1);
        Assert.True(rule.InBranch!(WithEnemy(hp: 0)));
        Assert.True(rule.InBranch!(new SimState()));
        Assert.False(rule.InBranch!(WithEnemy(hp: 10)));
    }

    [Fact]
    public void KillingAnotherIsAnyKillButItsOwn()
    {
        var rule = OutcomeRules.KillsAnother(enemy: 1);
        Assert.True(rule.Harmful);
        Assert.True(rule.SetOff(new SimOutcome { KilledByPlayInAny = { 1, 2 } }));
        Assert.False(rule.SetOff(new SimOutcome { KilledByPlayInAny = { 1 } }));
        Assert.False(rule.SetOff(new SimOutcome()));
    }

    [Fact]
    public void KillingOneIsABonusInEveryBranchAndSomeKillInSome()
    {
        var rule = OutcomeRules.KillsOne;
        Assert.False(rule.Harmful);
        Assert.True(rule.SetOff(new SimOutcome { PlayKillsInAll = true }));
        Assert.False(rule.SetOff(new SimOutcome { KilledByPlayInAny = { 1 } }));
        Assert.True(rule.InSome!(new SimOutcome { KilledByPlayInAny = { 1 } }));
        Assert.False(rule.InSome!(new SimOutcome()));
    }

    [Fact]
    public void AStunIsJudgedOnlyOnAnEnemyNotStunnedWithoutThePlay()
    {
        var notStunned = new SimOutcome { Branches = { WithEnemy(hp: 10) } };
        var stunnedState = WithEnemy(hp: 10);
        stunnedState.Enemies[0].StunnedThisTurn = true;
        var stunned = new SimOutcome { Branches = { stunnedState } };
        Assert.Null(OutcomeRules.Stuns(notStunned, enemy: Who.You));
        Assert.Null(OutcomeRules.Stuns(stunned, enemy: 1));
        var rule = OutcomeRules.Stuns(notStunned, enemy: 1);
        Assert.NotNull(rule);
        Assert.False(rule.Harmful);
        Assert.True(rule.SetOff(stunned));
        Assert.False(rule.SetOff(notStunned));
        Assert.True(rule.HeldEvery!(new SimOutcome { PlayStunnedInAll = { 1 } }));
        Assert.False(rule.HeldEvery!(new SimOutcome { PlayStunnedInAll = { 2 } }));
    }
}
