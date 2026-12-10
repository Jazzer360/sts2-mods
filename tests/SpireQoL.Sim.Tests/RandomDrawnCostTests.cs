using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A drawn card's cost set at random (decision #525, decompile, beta and main alike): ConfusedPower.AfterCardDrawn sets each card its owner draws whose
/// cost isn't below 0 to Rng.CombatEnergyCosts.NextInt(4) for the combat (CardEnergyCost.SetThisCombat: an absolute local modifier after its others),
/// and Slither.AfterCardDrawn does the same to its own card as it's drawn into your hand (both read from their code: decisions #719, #725). Where the simulation reads the drawn card's cost later
/// (Simpleton's cheapest card at the turn's end, Scrape's test of what it drew), each cost from 0 to 3 is a branch, a quarter each; an X cost keeps
/// its own; where nothing reads it, nothing branches.
/// </summary>
public class RandomDrawnCostTests
{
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

    private static SimDrawPile Pile(params (SimDrawCard Card, int Count)[] rest) => new() { Rest = rest.Select(cardCount => new SimDrawGroup(cardCount.Card, cardCount.Count)).ToList() };

    /// <summary>A card played from your hand that draws one (Acrobatics-like).</summary>
    private static SimPlay DrawsOne => new() { Name = "Acrobatics", HandCard = 7, HandDelta = 0, Draws = 1, Body = { new CardEventAction(CardEvent.Drawn, Count: 1) } };

    /// <summary>Scrape: draws <paramref name="count"/>, then discards what it drew that doesn't cost 0 in your hand.</summary>
    private static SimPlay Scrape(int count) => new() { Name = "Scrape", HandCard = 7, HandDelta = -1 + count, Body = { new DrawnCardAction(Count: count) { DiscardUnlessFree = true } } };

    /// <summary>A card of 2 in your draw pile as Scrape's profile keeps it (decision #381: its cost before global modifiers, its facts).</summary>
    private static SimDrawCard CostsTwo(bool slither = false) =>
        new(slither ? "slither attack 2" : "attack 2") { Free = false, LocalCost = 2, Costed = new SimCard("Strike", SimCardType.Attack), Enchantment = slither ? Slither : null };

    /// <summary>The enchantment's class, read from its code (decision #725): it listens from its card's place in your piles.</summary>
    private const string Slither = "Slither";

    private static SimState Board(SimDrawPile pile, bool confused, int hand = 2, int slithered = 0)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = hand;
        state.You.Draw = pile;
        if (confused) state.You.Powers = state.You.Powers.With(PowerId.Confused, 1);
        // Your cards' Slithers listen from their cards' places (SimReaders.Cards), as many as there are enchanted copies.
        if (slithered > 0) state.You.Cards = state.You.Cards.Add(new CardId(Slither), delta: slithered);
        return state;
    }

    private static double Discarded(SimOutcome outcome) => outcome.Branches.Where(branch => branch.PlayEvents[CardEvent.Discarded] > 0).Sum(branch => branch.Weight);

    [Fact]
    public void ConfusedMakesACardScrapeDrawsFreeAQuarterOfTheTime()
    {
        // A card of 2: Scrape discards it. Confused sets it to 0, 1, 2 or 3 as it's drawn: kept only at 0, a quarter of the time.
        var plain = SimEngine.Run(Board(Pile((CostsTwo(), 3)), confused: false), Scrape(count: 1));
        Assert.Equal(1, Discarded(plain), precision: 9);
        var confused = SimEngine.Run(Board(Pile((CostsTwo(), 3)), confused: true), Scrape(count: 1));
        Assert.False(confused.AnyUnmodelled);
        Assert.Equal(0.75, Discarded(confused), precision: 9);
        Assert.Equal(1, confused.Branches.Sum(branch => branch.Weight), precision: 9);
    }

    [Fact]
    public void ConfusedOnEveryCardScrapeDrawsGivesTheBinomialOddsAndStaysCheap()
    {
        // Four cards of 2 drawn under Confused: each is free with chance 1/4, apart from the others. The free ones Scrape keeps: C(4, k) (1/4)^k (3/4)^(4-k).
        var outcome = SimEngine.Run(Board(Pile((CostsTwo(), 6)), confused: true, hand: 1), Scrape(count: 4));
        Assert.False(outcome.AnyUnmodelled);
        var distribution = DrawnChance.Distribution(outcome)!;
        double Binomial(int kept) => Enumerable.Range(1, kept).Aggregate(1.0, (product, index) => product * (4 - kept + index) / index) * Math.Pow(0.25, kept) * Math.Pow(0.75, 4 - kept);
        for (var kept = 0; kept <= 4; kept++) Assert.Equal(Binomial(kept), distribution.GetValueOrDefault(kept), precision: 9);
        // Merged draw by draw (the record keeps each card's cost, in any order): the multisets of costs, not 4^4 orders.
        Assert.True(outcome.Copies < 400, $"{outcome.Copies} state copies");
    }

    [Fact]
    public void SlitherMakesItsOwnCardScrapeDrawsFreeAQuarterOfTheTime()
    {
        // Slither's card rolls its own cost as it's drawn into your hand, without Confused; another card keeps its cost.
        var outcome = SimEngine.Run(Board(Pile((CostsTwo(slither: true), 1)), confused: false, slithered: 1), Scrape(count: 1));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0.75, Discarded(outcome), precision: 9);
        // With another card of 2 beside it: the Slither card is drawn half the time (kept a quarter of that), the other never kept.
        var mixed = SimEngine.Run(Board(Pile((CostsTwo(slither: true), 1), (CostsTwo(), 1)), confused: false, slithered: 1), Scrape(count: 1));
        Assert.False(mixed.AnyUnmodelled);
        Assert.Equal(7.0 / 8, Discarded(mixed), precision: 9);
    }

    [Fact]
    public void SlitherRollsAfterConfusedSoItsRollStandsAndTheCostsStayFour()
    {
        // Both roll the drawn Slither card's cost (Confused among your powers, Slither from its card's place after them: CombatState.IterateHookListeners);
        // the last roll stands, each cost a quarter as before, the branches merged back to one per cost.
        var outcome = SimEngine.Run(Board(Pile((CostsTwo(slither: true), 1)), confused: true, slithered: 1), Scrape(count: 1));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(0.75, Discarded(outcome), precision: 9);
        Assert.Equal(1, outcome.Branches.Sum(branch => branch.Weight), precision: 9);
        Assert.True(outcome.Branches.Count <= 4, $"{outcome.Branches.Count} branches");
    }

    [Fact]
    public void ASlitherWithNoListenerOnTheBoardRollsNothing()
    {
        // A profile naming Slither with no Slither among your piles' listeners: nothing listens, nothing rolls (the listener is what acts, not the profile).
        var outcome = SimEngine.Run(Board(Pile((CostsTwo(slither: true), 1)), confused: false), Scrape(count: 1));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(1, Discarded(outcome), precision: 9);
    }

    [Fact]
    public void ConfusedSetsTheCostSimpletonsPickReads()
    {
        // Simpleton plays your cheapest card as your turn ends: a Defend of 1 in your hand, a Strike of 2 drawn. Without Confused, the Defend. Under
        // Confused the Strike costs 0 (a quarter: the Strike), 1 (a quarter: a tie, half each) or 2 or 3 (the Defend): the Strike 3/8 of the time.
        SimState Simpleton(bool confused)
        {
            var state = Board(Pile((new SimDrawCard("strike") { Pickable = true, Auto = Strike(id: 0, cost: 2) }, 3)), confused);
            state.You.Simpleton = 1;
            state.You.AutoHand = new() { Defend(id: 12, cost: 1) };
            return state;
        }
        var plain = SimEngine.Run(Simpleton(confused: false), DrawsOne);
        Assert.Equal(50, plain.HpAtTurnEndMin(enemyId: 1));
        var confused = SimEngine.Run(Simpleton(confused: true), DrawsOne);
        Assert.False(confused.AnyUnmodelled);
        Assert.Equal(3.0 / 8, confused.Branches.Where(branch => branch.Enemy(id: 1)!.Hp == 44).Sum(branch => branch.Weight), precision: 9);
        Assert.Equal(5.0 / 8, confused.Branches.Where(branch => branch.Enemy(id: 1)!.Hp == 50).Sum(branch => branch.Weight), precision: 9);
    }

    [Fact]
    public void WhereNothingReadsTheCostNothingBranches()
    {
        // No Simpleton and no Scrape (the hand followed for another auto-play): what the card costs isn't read this turn, so a draw under Confused is
        // the draw alone, the drawn card in your hand as it was in the pile.
        var state = Board(Pile((new SimDrawCard("strike") { Pickable = true, Auto = Strike(id: 0, cost: 2) }, 3)), confused: true);
        state.You.AutoHand = new() { Defend(id: 12, cost: 1) };
        var outcome = SimEngine.Run(state, DrawsOne);
        Assert.False(outcome.AnyUnmodelled);
        var branch = Assert.Single(outcome.Branches);
        Assert.Equal(2, branch.You.AutoHand!.Single(card => card.Name == "Strike").LocalCost);
    }

    [Fact]
    public void AnXCostKeepsItsOwnAndACardReadBeforeTheRuleIsUnknown()
    {
        // An X cost: GetWithModifiers gives its base whatever its modifiers, so Confused changes nothing Simpleton reads (one branch).
        var xCard = new SimHandCard { Id = 0, Name = "Whirlwind", IsAttack = true, Cost = 999999999, Card = new SimCard("Whirlwind", SimCardType.Attack),
            Plays = { CardPlay(new SimCard("Whirlwind", SimCardType.Attack), handCard: 0, target: 1, Attack(baseDamage: 5) with { TargetId = 1 }) } };
        var state = Board(Pile((new SimDrawCard("x") { Pickable = true, Auto = xCard }, 2)), confused: true);
        state.You.Simpleton = 1;
        state.You.AutoHand = new() { Defend(id: 12, cost: 1) };
        var outcome = SimEngine.Run(state, DrawsOne);
        Assert.False(outcome.AnyUnmodelled);
        Assert.All(outcome.Branches, branch => Assert.Equal(50, branch.Enemy(id: 1)!.Hp));
        // A card with no cost before global modifiers read (an old replay case): its roll can't be followed, the branch unknown.
        var old = Strike(id: 0, cost: 2);
        old.LocalCost = null;
        state.You.Draw = Pile((new SimDrawCard("old strike") { Pickable = true, Auto = old }, 2));
        Assert.All(SimEngine.Run(state, DrawsOne).Branches, branch => Assert.Equal(SimEngine.DrawnCostUnread, branch.Unmodelled));
    }
}
