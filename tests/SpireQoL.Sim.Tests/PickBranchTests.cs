using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A pick its player makes inside a play, where what follows reads which card it took (decision #437): a branch per card it could be (SimEngine.Choose),
/// each followed through the turn, never a roll: a chance over them is the least and the most any way of picking gives, exact where every way gives the
/// same, and nothing is unknown. Transfigure's pick from your hand (its cost and replay on the one card), Touch of Insanity's (free this combat, offered
/// only cards that cost), Liquid Memories' pick from your discard pile (free as it joins your hand), and a pick from your discard pile onto your draw
/// pile's top among cards the simulation follows (Wah Ki, Cosmic Indifference).
/// </summary>
public class PickBranchTests
{
    private static SimEnemy Foe(int hp) => new() { Id = 1, Name = "E1", Hp = hp, Hits = new() { 5 } };

    /// <summary>A card's play from your hand, as the adapter builds one: its body each of its plays, its card play once (a replay one play more).</summary>
    private static SimPlay CardPlay(SimCard card, int handCard, int target, SimAction body) => new()
    {
        Name = card.Name, IsAttack = card.Type == SimCardType.Attack, TargetId = target, HandCard = handCard, HandDelta = -1,
        Card = new SimCardPlay(card, Who.You, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false), Body = { body },
    };

    private static SimHandCard Strike(int id, int cost) => new()
    {
        Id = id, Name = "Strike", IsAttack = true, Cost = cost, LocalCost = cost, Card = new SimCard("Strike", SimCardType.Attack),
        Plays = { CardPlay(new SimCard("Strike", SimCardType.Attack), id, target: 1, Attack(baseDamage: 6) with { TargetId = 1 }) },
    };

    private static SimHandCard Defend(int id, int cost) => new()
    {
        Id = id, Name = "Defend", Cost = cost, LocalCost = cost, Card = new SimCard("Defend", SimCardType.Skill),
        Plays = { CardPlay(new SimCard("Defend", SimCardType.Skill), id, target: Who.None, Block(baseBlock: 5)) },
    };

    private static SimScript Transfigure() => Play(Card("Transfigure", SimCardType.Skill), target: Who.None, plays: 1,
        new ChangeCostsAction(CostsOf.Picked, CostChange.Add, Amount: 1), new AddReplaysAction(ReplaysTo.PickedFromHand, Count: 1));

    [Fact]
    public void TransfiguresPickOfTheOnlyCardStampedeCouldPlayIsItsOutcome()
    {
        // Transfigure.OnPlay: the card picked from your hand gets EnergyCost.AddThisCombat(1) and BaseReplayCount++. With only a Strike to pick, Stampede
        // plays it twice at the turn's end: 12 damage, certainly (it was unknown before: your pick).
        var state = new SimState { Enemies = { Foe(hp: 50) } };
        state.You.Stampede = 1;
        state.You.HandCount = 1;
        state.You.AutoHand = new() { Strike(id: 11, cost: 1) };
        var outcome = SimEngine.Run(state, Transfigure());
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(38, outcome.HpAtTurnEndMax(enemyId: 1));
        Assert.Equal(38, outcome.HpAtTurnEndMin(enemyId: 1));
    }

    [Fact]
    public void TransfiguresPickAmongCardsThatDifferIsEachOutcomeAndAChanceAsWideAsThePick()
    {
        // A Strike and a Defend: picking the Strike, Stampede plays it twice (12, the enemy of 12 HP dies); picking the Defend, once (6). Which is yours: the
        // enemy dies in some way of picking and not in another, so its chance of dying is anywhere from 0 to 100%, and nothing is unknown.
        var state = new SimState { Enemies = { Foe(hp: 12) } };
        state.You.Stampede = 1;
        state.You.HandCount = 2;
        state.You.AutoHand = new() { Strike(id: 11, cost: 1), Defend(id: 12, cost: 1) };
        var outcome = SimEngine.Run(state, Transfigure());
        Assert.False(outcome.AnyUnmodelled);
        Assert.True(outcome.DeadInAny(enemyId: 1));
        Assert.False(outcome.DeadInAll(enemyId: 1));
        var chance = outcome.DeadChanceRange(enemyId: 1);
        Assert.Equal(0, chance.Low, precision: 9);
        Assert.Equal(1, chance.High, precision: 9);
        Assert.True(double.IsNaN(outcome.DeadChance(enemyId: 1)));
        // Without Transfigure, Stampede's roll between them has an exact chance: it plays the Strike once, 6 of 12.
        Assert.Equal(0, SimEngine.Run(state).DeadChanceRange(enemyId: 1).High, precision: 9);
    }

    [Fact]
    public void TransfiguresCostAndReplayLandOnTheOneCardItPicks()
    {
        // Simpleton plays your cheapest card. Picking the Strike, it costs 2 and the Defend (1) is played once; picking the Defend, the Strike is played
        // once. Never the Defend played twice: the replay and the cost are on the same card.
        var state = new SimState { Enemies = { Foe(hp: 50) } };
        state.You.Simpleton = 1;
        state.You.HandCount = 2;
        state.You.AutoHand = new() { Strike(id: 11, cost: 1), Defend(id: 12, cost: 1) };
        var outcome = SimEngine.Run(state, Transfigure());
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(5, outcome.Most(branch => branch.BlockAtEnemyTurn));
        Assert.Equal(44, outcome.HpAtTurnEndMin(enemyId: 1));
        // A card in your hand the simulation doesn't follow (a third card) is a way of picking too: neither cost changes, and Simpleton's roll is a roll.
        state.You.HandCount = 3;
        var another = SimEngine.Run(state, Transfigure());
        Assert.False(another.AnyUnmodelled);
        Assert.Contains(another.Branches, branch => branch.Choices.Count == 1 && branch.Weight < 1.0 / 3 + 1e-9);
    }

    [Fact]
    public void TouchOfInsanitysFreeCardIsEachCardThatCosts()
    {
        // TouchOfInsanity.OnUse: the card picked from your hand among those that cost energy or stars, SetToFreeThisCombat. A Strike of 2 and a Defend of 1:
        // free, the Strike is Simpleton's pick (it kills the enemy of 6); the Defend free, the Defend. A card that costs nothing isn't offered.
        var state = new SimState { Enemies = { Foe(hp: 6) } };
        state.You.Simpleton = 1;
        state.You.HandCount = 2;
        state.You.AutoHand = new() { Strike(id: 11, cost: 2), Defend(id: 12, cost: 1) };
        var potion = new SimScript { Name = "TouchOfInsanity", Actions = { new ChangeCostsAction(CostsOf.Picked, CostChange.Free, Amount: 0) } };
        var outcome = SimEngine.Run(state, potion);
        Assert.False(outcome.AnyUnmodelled);
        Assert.True(outcome.DeadInAny(enemyId: 1));
        Assert.False(outcome.DeadInAll(enemyId: 1));
        // With a free Defend beside the Strike, only the Strike is offered: it's free, and Simpleton's pick between two free cards is a roll, half each.
        state.You.AutoHand = new() { Strike(id: 11, cost: 2), Defend(id: 12, cost: 0) };
        var offered = SimEngine.Run(state, potion);
        Assert.All(offered.Branches, branch => Assert.Empty(branch.Choices));
        Assert.Equal(0.5, offered.DeadChanceRange(enemyId: 1).Low, precision: 9);
        Assert.True(offered.DeadChanceRange(enemyId: 1).Exact);
    }

    [Fact]
    public void LiquidMemoriesCardIsFreeAsItJoinsYourHand()
    {
        // LiquidMemories.OnUse: the card picked from your discard pile is SetToFreeThisTurn, then CardPileCmd.Add to your hand. A Strike of 2 there, your hand
        // a Defend of 1: Simpleton's cheapest is the Strike now, free (it kills the enemy of 6); before, Simpleton played the Defend.
        var state = new SimState { Enemies = { Foe(hp: 6) } };
        state.You.Simpleton = 1;
        state.You.HandCount = 1;
        state.You.AutoHand = new() { Defend(id: 12, cost: 1) };
        var strike = new SimDrawCard("strike") { Pickable = true, Auto = Strike(id: 0, cost: 2) };
        state.You.Draw = new SimDrawPile { Discard = { new SimDrawGroup(strike, Count: 1) } };
        var take = new TakeToHandAction(1, new Dictionary<string, int> { ["strike"] = 1 }) { FromDiscard = true, JoinsHand = true };
        var potion = new SimScript { Name = "LiquidMemories", Actions = { new ChangeCostsAction(CostsOf.Picked, CostChange.Free, Amount: 0) { FromPile = true }, take } };
        var outcome = SimEngine.Run(state, potion);
        Assert.False(outcome.AnyUnmodelled);
        Assert.True(outcome.DeadInAll(enemyId: 1));
    }

    [Fact]
    public void APickFromYourDiscardPileOntoYourDrawPileAmongFollowedCardsIsEachOfThem()
    {
        // Wah Ki's pick from a discard pile of a Burn and two Ethereal cards, then a draw: the Burn drawn burns you for 2 as the turn ends, an Ethereal card
        // drawn fades. Each is a way of picking: you lose 0 or 2, neither unknown.
        var burn = new SimDrawCard("burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };
        var ethereal = new SimDrawCard("ethereal") { Fading = true };
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.HandCount = 5;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile { Discard = { new SimDrawGroup(burn, Count: 1), new SimDrawGroup(ethereal, Count: 2) } };
        var wahKi = new SimPlay { Name = "WahKi", HandCard = 7, HandDelta = 0, Draws = 1, Body = { new PickDiscardOntoDrawTopAction(), new CardEventAction(CardEvent.Drawn, 1) } };
        var outcome = SimEngine.Run(state, wahKi);
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(2, outcome.TakenMax);
        var burned = outcome.Chance(branch => branch.Taken > 0);
        Assert.Equal(0, burned.Low, precision: 9);
        Assert.Equal(1, burned.High, precision: 9);
    }

    [Fact]
    public void IAmInvinciblePickedOntoYourDrawPileIsAWayOfPickingBesideAPlainCard()
    {
        // Cosmic Indifference's pick from a discard pile of plain cards and an I Am Invincible (decision #410: it plays itself from the top as your turn
        // ends, 10 block). A plain card on top, or I Am Invincible: your block is 0 or 10 as the enemy's 5 lands, each a way of picking (unknown before).
        var invincible = new SimDrawCard("invincible") { InvincibleBlock = 10 };
        var state = new SimState { Enemies = { Foe(hp: 50) } };
        state.You.HandCount = 3;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile { Discard = { new SimDrawGroup(new SimDrawCard("plain"), Count: 2), new SimDrawGroup(invincible, Count: 1) } };
        var cosmic = new SimPlay { Name = "CosmicIndifference", HandCard = 7, HandDelta = -1, Body = { new PickDiscardOntoDrawTopAction() } };
        var outcome = SimEngine.Run(state, cosmic);
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(5, outcome.TakenMax);
        Assert.Equal(2, outcome.Branches.Count);
    }

    /// <summary>A card that puts one card from your hand on top of your draw pile (Thinking Ahead's, Glimmer's pick), its hand's cards by their profiles.</summary>
    private static SimPlay PutBack(params SimDrawGroup[] hand) => new()
    {
        Name = "ThinkingAhead", HandCard = 7, HandDelta = -1, Body = { new TakeFromHandAction(HandTakeWay.Pick) { OntoDrawTop = hand } },
    };

    [Fact]
    public void APickFromYourHandOntoYourDrawPileAmongFollowedCardsIsEachOfThem()
    {
        // A hand of a Burn and an Ethereal card besides the card played: the Burn put back no longer burns you as the turn ends (the Ethereal card fades);
        // the Ethereal card put back, the Burn burns you for 2. Each a way of picking (unknown before: the cards followed might be all it could take).
        var burn = new SimDrawCard("burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };
        var ethereal = new SimDrawCard("ethereal") { Fading = true };
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.HandCount = 3;
        state.You.Hp = 50;
        state.You.TurnEndCards.Add(new TurnEndCard("Burn", "Burn", Amount: 2));
        state.You.Fading = 1;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
        var outcome = SimEngine.Run(state, PutBack(new SimDrawGroup(burn, Count: 1), new SimDrawGroup(ethereal, Count: 1)));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(2, outcome.TakenMax);
        Assert.Equal(new[] { "burn", "ethereal" }, outcome.Branches.Select(branch => branch.You.Draw!.Top[0].Key).Order());
    }

    [Fact]
    public void IAmInvinciblePutBackFromYourHandIsAWayOfPickingBesideAPlainCard()
    {
        // Thinking Ahead with a plain card and an I Am Invincible in your hand: either goes on top; I Am Invincible there gives its 10 block as the turn ends.
        var invincible = new SimDrawCard("invincible") { InvincibleBlock = 10 };
        var state = new SimState { Enemies = { Foe(hp: 50) } };
        state.You.HandCount = 3;
        state.You.Hp = 50;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
        var outcome = SimEngine.Run(state, PutBack(new SimDrawGroup(new SimDrawCard("plain"), Count: 1), new SimDrawGroup(invincible, Count: 1)));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(5, outcome.TakenMax);
    }

    [Fact]
    public void AChanceOverAPickIsTheLeastAndTheMostAnyWayOfPickingGives()
    {
        // Two picks, each after a roll of its own (half the weight each): in the first roll's, option A kills and B doesn't; in the second's, A doesn't and
        // B does. Picking after each roll, the player can make it 0 or 100%: a pick shared by both rolls would have said 50% whatever they pick.
        static SimState Branch(long point, int option, bool kills)
        {
            var state = new SimState { Weight = 0.25, Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = kills ? 0 : 5, DiedBeforeActing = kills } } };
            state.Choices = new[] { new SimChoice(point, option, Options: 2) };
            return state;
        }
        var outcome = new SimOutcome { Branches = { Branch(point: 1, option: 0, kills: true), Branch(point: 1, option: 1, kills: false), Branch(point: 2, option: 0, kills: false), Branch(point: 2, option: 1, kills: true) } };
        var chance = outcome.DeadChanceRange(enemyId: 1);
        Assert.Equal(0, chance.Low, precision: 9);
        Assert.Equal(1, chance.High, precision: 9);
        // A pick that changes nothing: exact.
        var same = new SimOutcome { Branches = { Branch(point: 1, option: 0, kills: true), Branch(point: 1, option: 1, kills: true) } };
        Assert.True(same.DeadChanceRange(enemyId: 1).Exact);
        Assert.Equal(1, same.DeadChance(enemyId: 1), precision: 9);
    }
}
