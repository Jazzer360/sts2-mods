using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Rules of the game's found by playing its own code beside the simulator (decision #919: PlayedTurnTests in the catalog tests plays each on the game's own
/// objects), each a scenario of its own here: decisions #921 and #926.
/// </summary>
public class PlayedRuleTests
{
    private static SimState Board(params SimEnemy[] enemies)
    {
        var state = new SimState { Enemies = enemies.ToList() };
        state.You.Hp = state.You.MaxHp = 60;
        return state;
    }

    /// <summary>An orb's block goes through Hook.ModifyBlock as any gain: Shadowmeld doubles Frost's 2 as the turn ends.</summary>
    [Fact]
    public void ShadowmeldDoublesAnOrbsBlock()
    {
        var state = Board(new SimEnemy { Id = 0, Name = "E0", Hp = 50, Hits = { 10 } });
        state.You.HandCount = 0;
        state.You.OrbCapacity = 3;
        state.You.Orbs = new() { new SimOrb { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 } };
        state.You.Powers = state.You.Powers.With(PowerId.Shadowmeld, amount: 1);
        Assert.Equal(6, SimEngine.Run(state).TakenMax);
    }

    /// <summary>MonologuePower.AfterSideTurnEnd removes the power, then takes back the Strength that copy gave: its own StrengthApplied, still read once it's gone.</summary>
    [Fact]
    public void MonologueTakesItsStrengthBackAsTheTurnEnds()
    {
        var state = Board(Enemy(id: 0, hp: 50));
        state.You.Powers = state.You.Powers.With(PowerId.Monologue, amount: 1).With(PowerId.Strength, amount: 3);
        state.You.Fields = state.You.Fields.With($"{PowerId.Monologue.Name}@1", amount: 1).With($"{PowerId.Monologue.Name}@1.Var.StrengthPower", amount: 1)
            .With($"{PowerId.Monologue.Name}@1.Var.StrengthApplied", amount: 2);
        Assert.All(SimEngine.Run(state).Branches, branch => Assert.Equal((1, false), (branch.You.Powers[PowerId.Strength], branch.You.Powers.Has(PowerId.Monologue))));
    }

    /// <summary>
    /// Decision #926: an auto-played card aimed at a teammate of its owner's goes to a living one at random (CardCmd.AutoPlay), you for a teammate's card; the
    /// dead aren't among them, and with no one left it's not played.
    /// </summary>
    [Theory]
    [InlineData(true, new[] { 20, 31 })]
    [InlineData(false, new[] { 31 })]
    public void AnAutoPlayedCardAimedAtATeammateGoesToALivingOne(bool secondLives, int[] yourHp)
    {
        SimPlay MendAt(int player) => new()
        {
            Name = "Mend", TargetId = player, HandCard = 1, HandDelta = -1, Body = { new HealAction(11) { Player = player } },
            Card = new SimCardPlay(new SimCard("Mend", SimCardType.Skill), Who.Teammate(teammateIndex: 0), player, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
        };
        var state = new SimState();
        (state.You.Hp, state.You.MaxHp) = (20, 80);
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "E1", Hp = 50, MaxHp = 50 });
        state.Teammates.Add(new SimPlayer
        {
            Hp = 40, MaxHp = 40, HandCount = 1, Simpleton = 1,
            AutoHand = new List<SimHandCard> { new SimHandCard { Id = 1, Name = "Mend", Cost = 1, Plays = { MendAt(Who.You), MendAt(Who.Teammate(teammateIndex: 1)) } } },
        });
        state.Teammates.Add(new SimPlayer { Hp = secondLives ? 40 : 0, MaxHp = 80 });

        var outcome = SimEngine.Run(state);

        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(yourHp, outcome.Branches.Select(branch => branch.You.Hp).Distinct().Order());
    }
}
