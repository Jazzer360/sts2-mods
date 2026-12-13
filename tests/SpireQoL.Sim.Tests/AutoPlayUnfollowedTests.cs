using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Where an auto-play of your piles' cards (AutoPlayCardsAction, decision #360) meets what the board didn't read card by card, the branch carries the reason
/// and counts as unknown (decision #92: `?`), never a guess; and where a card it picks can't play (no enemy left to hit), it goes to the discard pile
/// unplayed, as CardCmd.AutoPlay sends it. The cases the coverage report found no test running (SimEngine.AutoPlays).
/// </summary>
public class AutoPlayUnfollowedTests
{
    private const string Key = "Card#0";
    private static readonly IReadOnlyList<string> Listed = new[] { Key };
    private static readonly IReadOnlyList<string> CantTell = new[] { Key + "?" };

    private static SimState Board()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.HandCount = 5;
        state.You.Hp = 50;
        state.You.PileAutoPlays = new SimPileAutoPlays(Listed) { FromHand = true };
        state.You.Draw = new SimDrawPile();
        return state;
    }

    private static SimPlay Card(AutoPlayCardsAction action) => new()
    {
        Name = "Card", HandCard = 7, HandDelta = -1, TargetId = Who.None,
        Card = new SimCardPlay(new SimCard("Card", SimCardType.Skill) { HandId = 7 }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { action },
    };

    private static SimPlay StrikeAt(int target, int handCard) => new()
    {
        Name = "StrikeIronclad", IsAttack = true, AutoPlay = true, HandDelta = -1, HandCard = handCard, TargetId = target,
        Card = new SimCardPlay(new SimCard("StrikeIronclad", SimCardType.Attack) { HandId = handCard }, Who.You, target, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
        Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [target] = 6 }, Fixed = true }) },
    };

    private static SimHandCard InHand(int id, IReadOnlyList<string>? autoPlayedBy, params SimPlay[] plays)
    {
        var card = new SimHandCard { Id = id, Name = "StrikeIronclad", IsAttack = true, AutoPlayedBy = autoPlayedBy };
        card.Plays.AddRange(plays);
        return card;
    }

    private static SimState Played(SimState state, AutoPlayCardsAction action) => Assert.Single(ThePlay.Leaves(state, Card(action)));

    [Fact]
    public void ARandomCardOfAHandNotFollowedIsUnknown()
    {
        // The Fool where your hand isn't followed card by card (its cards not read for the auto-play).
        var state = Board();
        state.You.AutoHand = null;
        var branch = Played(state, new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Random, Count: 1));
        Assert.Contains("a hand that changed in a way not simulated", branch.Unmodelled);
    }

    [Fact]
    public void ARandomCardOfYourHandItsFilterCantBeAskedOfIsUnknown()
    {
        var state = Board();
        state.You.AutoHand = new() { InHand(id: 5, CantTell, StrikeAt(target: 1, handCard: 5)) };
        var branch = Played(state, new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Random, Count: 1));
        Assert.Contains("a card in your hand its filter can't be asked of", branch.Unmodelled);
    }

    [Fact]
    public void ARandomCardOfADrawPileNotFollowedByCardIsUnknown()
    {
        var state = Board();
        state.You.Draw = null;
        var branch = Played(state, new AutoPlayCardsAction(Key, SimPile.Draw, AutoPlayWay.Random, Count: 1));
        Assert.Contains("a draw pile the simulator doesn't know card by card", branch.Unmodelled);
    }

    [Fact]
    public void ARandomCardOfAnotherPileIsUnknown()
    {
        var branch = Played(Board(), new AutoPlayCardsAction(Key, SimPile.Exhaust, AutoPlayWay.Random, Count: 1));
        Assert.Contains("a random auto-play from your Exhaust pile isn't followed", branch.Unmodelled);
    }

    [Fact]
    public void ACardOfYourHandWhosePlayIsntBuiltLeavesYourHandUnknown()
    {
        // A card it picks whose play the adapter didn't build: its play is unknown, and so is what your hand holds after it.
        var state = Board();
        state.You.AutoHand = new() { InHand(id: 5, Listed) };
        var branch = Played(state, new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Random, Count: 1));
        Assert.Contains("auto-played from your hand, a play that isn't simulated", branch.Unmodelled);
        Assert.True(branch.AutoPlaysUnknown);
        Assert.Equal(1, branch.AutoPlayed);
    }

    [Fact]
    public void ACardOfYourHandWithNoEnemyLeftToHitGoesToTheDiscardPileUnplayed()
    {
        // The Fool picking a Strike whose enemy can't be hit: CardCmd.AutoPlay sends it to the discard pile unplayed, the enemy untouched.
        var state = Board();
        state.Enemies[0].Hittable = false;
        state.You.AutoHand = new() { InHand(id: 5, Listed, StrikeAt(target: 1, handCard: 5)) };
        var branch = Played(state, new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Random, Count: 1));
        Assert.Null(branch.Unmodelled);
        Assert.Equal(50, branch.Enemy(id: 1)!.Hp);
        Assert.Equal(5 - 1 - 1, branch.You.HandCount); // the card played, and the Strike gone to the discard pile
        // Both in your discard pile (decision #820), the Strike as a card of unknown kind there: its play carries no profile.
        Assert.Equal(2, branch.You.Draw!.DiscardCount);
        // No card play logged for it (CombatHistory.CardPlayStarted is OnPlayWrapper's): no auto-play (decision #823).
        Assert.Equal(0, branch.AutoPlayed);
    }

    [Fact]
    public void ACardOfYourHandAtThePlaysTargetWithNoPlayBuiltThereIsUnknown()
    {
        // Given the play's target, CardCmd.AutoPlay plays it there, alive or not: the Strike's play is built only at enemy 2, not the play's enemy 1.
        var state = Board();
        state.You.AutoHand = new() { InHand(id: 5, Listed, StrikeAt(target: 2, handCard: 5)) };
        var card = new SimPlay
        {
            Name = "Card", HandCard = 7, HandDelta = -1, TargetId = 1,
            Card = new SimCardPlay(new SimCard("Card", SimCardType.Skill) { HandId = 7 }, Who.You, Target: 1, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Random, Count: 1) { AtTarget = true } },
        };
        var branch = Assert.Single(ThePlay.Leaves(state, card));
        Assert.Equal(SimEngine.AtTargetUnbuilt, branch.Unmodelled);
        Assert.True(branch.AutoPlaysUnknown);
        Assert.Equal(1, branch.AutoPlayed);
    }

    [Fact]
    public void AListInsideAnothersIsUnknown()
    {
        var state = Board();
        state.You.PileAutoPlays = new SimPileAutoPlays(Listed) { FromHand = true, Listed = new SimListedCards(Array.Empty<int>(), Array.Empty<SimDrawGroup>(), Left: 0) };
        var branch = Played(state, new AutoPlayCardsAction(Key, SimPile.Discard, AutoPlayWay.Shuffled, Count: 2));
        Assert.Contains("an auto-play of a list inside another's", branch.Unmodelled);
    }

    [Fact]
    public void EachCardOfYourHandItsFilterCantBeAskedOfIsUnknown()
    {
        // Cho Chorus with a card in your hand whose Wah, Cho or Ki couldn't be read.
        var state = Board();
        state.You.AutoHand = new() { InHand(id: 5, CantTell, StrikeAt(target: 1, handCard: 5)) };
        var branch = Played(state, new AutoPlayCardsAction(Key, SimPile.Hand, AutoPlayWay.Each, Count: 0));
        Assert.Contains("a card in your hand its filter can't be asked of", branch.Unmodelled);
        Assert.Equal(50, branch.Enemy(id: 1)!.Hp);
    }

    [Fact]
    public void AShuffledListOfADiscardPileItsFilterCantBeAskedOfIsUnknown()
    {
        // Beat Down with a card in your discard pile whose type couldn't be read.
        var state = Board();
        state.You.Draw = new SimDrawPile { Discard = { new SimDrawGroup(new SimDrawCard("unknown") { AutoPlayedBy = CantTell }, Count: 1) } };
        var branch = Played(state, new AutoPlayCardsAction(Key, SimPile.Discard, AutoPlayWay.Shuffled, Count: 3));
        Assert.Contains("a card in your discard pile its filter can't be asked of", branch.Unmodelled);
    }

    [Fact]
    public void AListOfAPileNotFollowedThatWayIsUnknown()
    {
        // A list of your draw pile (no card does that today): not followed card by card there.
        var branch = Played(Board(), new AutoPlayCardsAction(Key, SimPile.Draw, AutoPlayWay.Each, Count: 0));
        Assert.Contains("an auto-play of cards in your Draw pile the simulator doesn't follow card by card here", branch.Unmodelled);
    }

    [Fact]
    public void AnExhaustPilesCardItsFilterCantBeAskedOfIsUnknown()
    {
        // Eidolon with a card in your exhaust pile whose filter couldn't be asked of it.
        var state = Board();
        state.You.ExhaustCards = ScriptBuilder.ExhaustList(new SimDrawCard("unknown") { AutoPlayedBy = CantTell });
        state.You.ExhaustPile = 1;
        var branch = Played(state, new AutoPlayCardsAction(Key, SimPile.Exhaust, AutoPlayWay.Each, Count: 0));
        Assert.Contains("a card in your exhaust pile its filter can't be asked of", branch.Unmodelled);
    }
}
