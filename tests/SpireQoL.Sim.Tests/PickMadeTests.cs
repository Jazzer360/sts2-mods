using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The play as you picked (decision #438): the play audit gives the simulation the cards the game shows you picked inside the play
/// (SimState.MadePicks, from the game's log of each choice), and a pick then follows only the options they match (SimEngine.Choose), so what
/// it holds the play to is that pick's outcome, not every way of picking: a listener only your pick sets off fires in every outcome, and a pick
/// no option matches is unknown, never a guess.
/// </summary>
public class PickMadeTests
{
    private static SimEnemy Foe(int hp) => new() { Id = 1, Name = "E1", Hp = hp, Hits = new() { 5 } };

    private static IReadOnlyList<IReadOnlyList<SimPickedCard>> Picked(params SimPickedCard[] cards) => new[] { (IReadOnlyList<SimPickedCard>)cards };

    /// <summary>Wah Ki's pick from your discard pile onto your draw pile's top, then its draw.</summary>
    private static SimPlay WahKi() => new() { Name = "WahKi", HandCard = 7, HandDelta = 0, Draws = 1, Body = { new PickDiscardOntoDrawTopAction(), new CardEventAction(CardEvent.Drawn, 1) } };

    private static SimState PagestormWithBurnAndEthereal()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.HandCount = 5;
        state.You.Hp = 50;
        state.You.Powers = state.You.Powers.With(PowerId.Pagestorm, amount: 1, data: 0);
        var burn = new SimDrawCard("burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };
        var ethereal = new SimDrawCard("ethereal") { Ethereal = true };
        state.You.Draw = new SimDrawPile { Discard = { new SimDrawGroup(burn, Count: 1), new SimDrawGroup(ethereal, Count: 1) }, Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
        return state;
    }

    [Fact]
    public void AListenerOnlyThePickYouMadeSetsOffFiresInEveryOutcomeOfThatPick()
    {
        // Wah Ki picking the Ethereal card of a discard pile of a Burn and an Ethereal card: drawn, Pagestorm draws one more (PagestormPower.AfterCardDrawn).
        // Every way of picking: Pagestorm fires in some outcomes only, and the Burn drawn burns you in others. As you picked the Ethereal card: it fires in
        // every outcome, and nothing burns you; no pick is left to make.
        var state = PagestormWithBurnAndEthereal();
        var every = SimEngine.Run(state, WahKi());
        Assert.False(every.PlayFiredEvery.Has(PowerId.Pagestorm.Name));
        Assert.True(every.PlayFiredAny.Has(PowerId.Pagestorm.Name));
        var picked = SimEngine.Run(state.WithMadePicks(Picked(new SimPickedCard(HandId: 0, Profile: "ethereal"))), WahKi());
        Assert.False(picked.AnyUnmodelled);
        Assert.True(picked.PlayFiredEvery.Has(PowerId.Pagestorm.Name));
        Assert.Equal(0, picked.TakenMax);
        Assert.All(picked.Branches, branch => Assert.Empty(branch.Choices));
        // The Burn picked: Pagestorm in none, and the Burn burns you for 2 in every outcome.
        var burned = SimEngine.Run(state.WithMadePicks(Picked(new SimPickedCard(HandId: 0, Profile: "burn"))), WahKi());
        Assert.False(burned.PlayFiredAny.Has(PowerId.Pagestorm.Name));
        Assert.Equal(2, burned.TakenMin);
    }

    private static SimPlay CardPlay(SimCard card, int handCard, int target, SimAction body) => new()
    {
        Name = card.Name, IsAttack = card.Type == SimCardType.Attack, TargetId = target, HandCard = handCard, HandDelta = -1,
        Card = new SimCardPlay(card, Who.You, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false), Body = { body },
    };

    private static SimHandCard Strike(int id) => new()
    {
        Id = id, Name = "Strike", IsAttack = true, Cost = 1, LocalCost = 1, Card = new SimCard("Strike", SimCardType.Attack),
        Plays = { CardPlay(new SimCard("Strike", SimCardType.Attack), id, target: 1, Attack(baseDamage: 6) with { TargetId = 1 }) },
    };

    private static SimHandCard Defend(int id) => new()
    {
        Id = id, Name = "Defend", Cost = 1, LocalCost = 1, Card = new SimCard("Defend", SimCardType.Skill),
        Plays = { CardPlay(new SimCard("Defend", SimCardType.Skill), id, target: Who.None, Block(baseBlock: 5)) },
    };

    private static SimScript Transfigure() => Play(Card("Transfigure", SimCardType.Skill), target: Who.None, plays: 1,
        new ChangeCostsAction(CostsOf.Picked, CostChange.Add, Amount: 1), new AddReplaysAction(ReplaysTo.PickedFromHand, Count: 1));

    [Fact]
    public void TransfiguresPickYouMadeIsItsOnlyOutcome()
    {
        // Transfigure with Stampede and a Strike and a Defend: picking the Strike, Stampede plays it twice and the enemy of 12 dies; picking the Defend, it
        // lives. As picked (the Strike, by its id in your hand): dead in every outcome. A card the simulation doesn't follow picked (a third card): neither.
        var state = new SimState { Enemies = { Foe(hp: 12) } };
        state.You.Stampede = 1;
        state.You.HandCount = 3;
        state.You.AutoHand = new() { Strike(id: 11), Defend(id: 12) };
        Assert.False(SimEngine.Run(state, Transfigure()).DeadInAll(enemyId: 1));
        var strike = SimEngine.Run(state.WithMadePicks(Picked(new SimPickedCard(HandId: 11, Profile: null))), Transfigure());
        Assert.False(strike.AnyUnmodelled);
        Assert.True(strike.DeadInAll(enemyId: 1));
        Assert.True(strike.DeadChanceRange(enemyId: 1).Exact);
        var another = SimEngine.Run(state.WithMadePicks(Picked(new SimPickedCard(HandId: 13, Profile: null))), Transfigure());
        Assert.False(another.AnyUnmodelled);
        Assert.All(another.Branches, branch => Assert.All(branch.You.AutoHand!, card => Assert.Equal(1, card.LocalCost)));
        Assert.False(another.DeadInAny(enemyId: 1));
    }

    [Fact]
    public void APickNoOptionMatchesIsUnknown()
    {
        // The game shows a card picked that none of the pick's options is (a profile it didn't follow): the play as you picked it can't be told, so it's
        // unknown (the audit counts why), never one of the options guessed.
        var state = PagestormWithBurnAndEthereal();
        var outcome = SimEngine.Run(state.WithMadePicks(Picked(new SimPickedCard(HandId: 0, Profile: "something else"))), WahKi());
        Assert.True(outcome.AnyUnmodelled);
    }
}
