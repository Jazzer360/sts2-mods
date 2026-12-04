using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What a listener sees of a card exhausted or discarded that no pick of yours took (decision #445): a random card of your hand (True Grit's
/// CombatCardSelection.NextItem of the hand, then CardCmd.Exhaust) is a branch per card it could be, each by its share of the hand, its card event about
/// that card as its profile has it; every card of your hand taken (Fiend Fire's) is each card in turn; a take whose filter is a type tells that type
/// (Thrash's Attack); an Ethereal card exhausting as your turn ends (CombatManager.DoTurnEnd) is told as the card it is (SimPlayer.FadingTypes). A card
/// exhausted or discarded whose type isn't known is unknown to a listener testing its type, never the card played's (Burning Sticks' `card.Type ==
/// CardType.Skill`).
/// </summary>
public class TakenCardTypeTests
{
    private static readonly SimDrawCard Attack = new("attack") { Type = SimCardType.Attack };
    private static readonly SimDrawCard Skill = new("skill") { Type = SimCardType.Skill };

    /// <summary>Burning Sticks unused this fight, your hand <paramref name="handCount"/> cards beside the card played, three plain cards to draw.</summary>
    private static SimState Board(int handCount, bool burningSticks = true)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = 1 + handCount;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
        if (burningSticks) state.You.Relics = state.You.Relics.With(RelicId.BurningSticks, amount: 0, data: 1);
        return state;
    }

    /// <summary>A card of <paramref name="type"/> whose body is <paramref name="take"/> (True Grit's random exhaust, Fiend Fire's whole hand).</summary>
    private static SimPlay Taking(SimCardType type, TakeFromHandAction take) => new()
    {
        Name = "Taker", HandCard = 7, HandDelta = -1, IsAttack = type == SimCardType.Attack,
        Card = new SimCardPlay(new SimCard("Taker", type), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { take },
    };

    private static TakeFromHandAction RandomExhaust(params SimDrawGroup[] hand) => new(HandTakeWay.Random) { Event = CardEvent.Exhausted, Most = 1, PickedFrom = hand.Length == 0 ? null : hand };

    [Fact]
    public void ARandomExhaustIsABranchPerCardWithItsType()
    {
        // True Grit (a Skill) exhausting a random card of a hand of an Attack and a Skill: Burning Sticks copies the Skill in half the rolls (before: the
        // card exhausted was taken as True Grit, and the copy was certain).
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(SimCardType.Skill, RandomExhaust(new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(Skill, Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.PlayFiredAny.Has(RelicId.BurningSticks.Name));
        Assert.False(outcome.PlayFiredEvery.Has(RelicId.BurningSticks.Name));
        var copied = outcome.LoggedChance(fired => fired.Has(RelicId.BurningSticks.Name));
        Assert.Equal(0.5, copied.Low, precision: 6);
        Assert.Equal(0.5, copied.High, precision: 6);
    }

    [Fact]
    public void ARandomExhaustOfAHandOfAttacksNeverCopies()
    {
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(SimCardType.Skill, RandomExhaust(new SimDrawGroup(Attack, Count: 2))));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.False(outcome.PlayFiredAny.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void ARandomExhaustTakesWhatTheSimulationFollowsOfItsCard()
    {
        // Drum of Battle (1 energy when exhausted) beside a plain card: half the rolls exhaust it and give its energy, once (the take's own way, no
        // separate pick of what acts when exhausted before it).
        var drum = new SimDrawCard("drum") { Exhausting = new ExhaustingCard(HandCard: 0, Energy: 1, SimCardType.Skill, SimExhaustTimes.PlayCount), Type = SimCardType.Skill };
        var state = Board(handCount: 2, burningSticks: false);
        state.You.ExhaustingInHand = new() { new ExhaustingCard(HandCard: 3, Energy: 1, SimCardType.Skill, SimExhaustTimes.PlayCount) };
        var outcome = SimEngine.Run(state, Taking(SimCardType.Skill, RandomExhaust(new SimDrawGroup(drum, Count: 1), new SimDrawGroup(new SimDrawCard("plain"), Count: 1))));
        Assert.Empty(outcome.UnmodelledReasons);
        var energies = outcome.Branches.GroupBy(branch => branch.You.Energy).ToDictionary(group => group.Key, group => group.Sum(branch => branch.Weight));
        Assert.Equal(2, energies.Count);
        Assert.Equal(energies[state.You.Energy], energies[state.You.Energy + 1], precision: 6);
    }

    [Fact]
    public void ARandomExhaustWhoseCardsArentReadIsUnknownToATypeTest()
    {
        // The hand's cards not read (a board whose piles weren't): Burning Sticks' test of the card exhausted is unknown, never True Grit's type.
        var outcome = SimEngine.Run(Board(handCount: 2), Taking(SimCardType.Skill, RandomExhaust()));
        Assert.Contains(ReadModel.TakenTypeUnread, outcome.UnmodelledReasons);
    }

    [Fact]
    public void AUsedBurningSticksAsksNothing()
    {
        // Used this fight: its test of the card's type isn't reached, so nothing is unknown.
        var state = Board(handCount: 2);
        state.You.Relics = state.You.Relics.With(RelicId.BurningSticks, amount: 0, data: 0);
        SimEngine.SetField(state, Who.You, RelicId.BurningSticks.Name + ".WasUsedThisCombat", 1);
        var outcome = SimEngine.Run(state, Taking(SimCardType.Skill, RandomExhaust()));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.False(outcome.PlayFiredAny.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void YourWholeHandExhaustedIsEachCard()
    {
        // A Skill exhausting a hand of two Attacks (Fiend Fire's loop over your hand, by a Skill): no Skill exhausted, no copy (before: each card taken as
        // the card played); with a Skill among them, the copy in every way.
        TakeFromHandAction WholeHand(params SimDrawGroup[] hand) => new(HandTakeWay.Each) { Event = CardEvent.Exhausted, Most = 1, PickedFrom = hand };
        var attacks = SimEngine.Run(Board(handCount: 2), Taking(SimCardType.Skill, WholeHand(new SimDrawGroup(Attack, Count: 2))));
        Assert.Empty(attacks.UnmodelledReasons);
        Assert.False(attacks.PlayFiredAny.Has(RelicId.BurningSticks.Name));
        var mixed = SimEngine.Run(Board(handCount: 2), Taking(SimCardType.Attack, WholeHand(new SimDrawGroup(Attack, Count: 1), new SimDrawGroup(Skill, Count: 1))));
        Assert.Empty(mixed.UnmodelledReasons);
        Assert.True(mixed.PlayFiredEvery.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void ATakeOfATypeTellsThatType()
    {
        // A Skill exhausting a random Attack of your hand (Thrash's filter, by a Skill here): no Skill exhausted, nothing unknown.
        var take = new TakeFromHandAction(HandTakeWay.Random) { Event = CardEvent.Exhausted, Most = 1, Filter = "attacks", Matching = 1, TakenType = SimCardType.Attack };
        var state = Board(handCount: 2);
        var outcome = SimEngine.Run(state, Taking(SimCardType.Skill, take));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.False(outcome.PlayFiredAny.Has(RelicId.BurningSticks.Name));
    }

    [Fact]
    public void AnEtherealSkillExhaustedAsYourTurnEndsIsCopied()
    {
        // An Ethereal Skill in your hand exhausts as your turn ends: Burning Sticks copies it (before: no card played then, no type, never a copy).
        var state = Board(handCount: 2);
        state.You.HandCount = 2;
        state.You.Fading = 1;
        state.You.FadingTypes = new[] { SimCardType.Skill };
        var outcome = SimEngine.Run(state);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.Branches.All(branch => SimOutcome.Acted(branch, RelicId.BurningSticks.Name, owner: null)));
    }

    [Fact]
    public void AnEtherealAttackExhaustedAsYourTurnEndsIsntCopied()
    {
        var state = Board(handCount: 2);
        state.You.HandCount = 2;
        state.You.Fading = 1;
        state.You.FadingTypes = new[] { SimCardType.Attack };
        var outcome = SimEngine.Run(state);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.False(outcome.ActedInAny(RelicId.BurningSticks.Name, owner: null));
    }

    [Fact]
    public void AnEtherealCardDrawnBringsItsType()
    {
        // A card played draws an Ethereal Skill: it exhausts as your turn ends, and Burning Sticks copies it.
        var state = Board(handCount: 1);
        state.You.FadingTypes = Array.Empty<SimCardType>();
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("ethereal skill") { Fading = true, Type = SimCardType.Skill }, Count: 2) } };
        var play = new SimPlay
        {
            Name = "Drawer", HandCard = 7, HandDelta = -1,
            Card = new SimCardPlay(new SimCard("Drawer", SimCardType.Attack), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new DrawnCardAction(Count: 1) },
        };
        var outcome = SimEngine.Run(state, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.Branches.All(branch => SimOutcome.Acted(branch, RelicId.BurningSticks.Name, owner: null)));
    }

    [Fact]
    public void AnEtherealCardWhoseTypeIsntKeptIsUnknownToATypeTest()
    {
        // Your hand's Ethereal cards counted without their types (a board where nothing was seen to ask them): Burning Sticks' test is unknown.
        var state = Board(handCount: 2);
        state.You.HandCount = 2;
        state.You.Fading = 1;
        var outcome = SimEngine.Run(state);
        Assert.Contains(ReadModel.PickedTypeUnread, outcome.UnmodelledReasons);
    }
}
