using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Powers one of whose hooks the reader stopped in, so none of them ran and nothing was marked unknown (decision #903): Sword Sage's replays on every
/// Sovereign Blade, Soulbound's Souls when its applier makes one.
/// </summary>
public class PartlyReadPowerTests
{
    private static SimEnemy Enemy(int hp, int id = 1) => new() { Id = id, Name = "E1", Hp = hp, Hits = new() { 5 } };

    private static SimHandCard Blade(int id, string name = "SovereignBlade") => new()
    {
        Id = id, Name = name, IsAttack = true, Cost = 2, Card = new SimCard(name, SimCardType.Attack),
        Plays =
        {
            new SimPlay
            {
                Name = name, IsAttack = true, TargetId = 1, HandCard = id, HandDelta = -1,
                Card = new SimCardPlay(new SimCard(name, SimCardType.Attack), Who.You, Target: 1, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
                Body = { Attack(baseDamage: 10) with { TargetId = 1 } },
            },
        },
    };

    private static SimScript SwordSage(int amount) => Play(Card("SwordSage", SimCardType.Power), target: Who.None, plays: 1,
        new ApplyPowerAction(PowerId.SwordSage, amount) { To = ApplyPowerAction.Where.You });

    [Fact]
    public void SwordSageGivesTheSovereignBladeStampedePlaysAnotherPlay()
    {
        // SwordSagePower.AfterPowerAmountChanged: its own landing adds the amount to BaseReplayCount of every Sovereign Blade its owner has; Stampede plays
        // the one in your hand as your turn ends, so it hits once more per amount.
        var state = new SimState { Enemies = { Enemy(hp: 90) } };
        state.You.Stampede = 1;
        state.You.AutoHand = new() { Blade(id: 11) };
        Assert.Equal(80, SimEngine.Run(state).HpAtTurnEndMax(enemyId: 1));
        var sage = SimEngine.Run(state, SwordSage(amount: 1));
        Assert.Equal(70, sage.HpAtTurnEndMax(enemyId: 1));
        Assert.False(sage.AnyUnmodelled);
        Assert.Equal(60, SimEngine.Run(state, SwordSage(amount: 2)).HpAtTurnEndMax(enemyId: 1));
        // Only a Sovereign Blade.
        state.You.AutoHand = new() { Blade(id: 11, name: "Bludgeon") };
        Assert.Equal(80, SimEngine.Run(state, SwordSage(amount: 1)).HpAtTurnEndMax(enemyId: 1));
    }

    [Fact]
    public void SwordSageIsUnknownOnlyWhereABladeInAPileCouldBePlayed()
    {
        // A card drawn into an auto-play this turn (its Auto) that's a Sovereign Blade plays with replays its profile doesn't have; any other card's is the same.
        var state = new SimState { Enemies = { Enemy(hp: 90) } };
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("other") { Auto = Blade(id: 12, name: "Bludgeon") }, Count: 2) } };
        Assert.False(SimEngine.Run(state, SwordSage(amount: 1)).AnyUnmodelled);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("blade") { Auto = Blade(id: 12) }, Count: 2) } };
        Assert.True(SimEngine.Run(state, SwordSage(amount: 1)).AnyUnmodelled);
    }

    private static SimScript MakesACard(string name) => Play(Card("Maker", SimCardType.Skill), target: Who.None, plays: 1,
        new CardEventAction(CardEvent.Generated, Count: 1) { Card = new SimCard(name, SimCardType.Skill) });

    [Fact]
    public void ASoulYouMakeGivesTheTeammateYouSoulboundTheirs()
    {
        // SoulboundPower.AfterCardGeneratedForCombat: creator.Creature == base.Applier && card is Soul && !IsAddingSoul: its amount of Souls into its owner's
        // draw pile, made by its owner (so their own Pillar of Creation hears each), and its own Souls set off no more of itself.
        var teammate = Who.Teammate(0);
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 50) } };
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, Powers = PowerSet.Empty.With(PowerId.Soulbound, amount: 2, data: DataCreature.Of(Who.You)).With(PowerId.PillarOfCreation, amount: 3) });
        var after = Assert.Single(After(state, MakesACard("Soul")));
        Assert.Null(after.Unmodelled);
        Assert.Equal(6, after.Player(teammate)!.Block);
        // Another card, or one someone else made, sets it off for nobody.
        Assert.Equal(0, Assert.Single(After(state, MakesACard("Shiv"))).Player(teammate)!.Block);
        var theirs = new SimState { Enemies = { Enemy(id: 1, hp: 50) } };
        theirs.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, Powers = PowerSet.Empty.With(PowerId.Soulbound, amount: 2, data: DataCreature.Of(Who.Teammate(0))).With(PowerId.PillarOfCreation, amount: 3) });
        Assert.Equal(0, Assert.Single(After(theirs, MakesACard("Soul"))).Player(teammate)!.Block);
    }
}
