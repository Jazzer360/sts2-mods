using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Your pick from your hand to discard or exhaust (decision #441, decision #188's picks as branches: Acrobatics', Survivor's, Burning Pact's, True Grit+'s
/// CardSelectCmd.FromHand, then CardCmd.Discard or CardCmd.Exhaust): each way of picking (decision #440) is followed, the card picked leaving what your hand
/// follows of it (its Burn, its Ethereal exhaust, Drum of Battle's energy as it's exhausted), and a Sly card discarded plays itself (CardCmd.DiscardAndDraw's
/// AutoPlay of each Sly card once every card is discarded), as its play from your discard pile is built, or unknown where it isn't. Cleanse's pick from
/// your draw pile the same way.
/// </summary>
public class PickFromHandTests
{
    private static readonly SimDrawCard Plain = new("plain");
    private static readonly SimDrawCard Burn = new("burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };
    private static readonly SimDrawCard Ethereal = new("ethereal") { Fading = true };

    /// <summary>A board with <paramref name="handCount"/> cards in your hand, the card played among them.</summary>
    private static SimState Board(int handCount)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = handCount;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Plain, Count: 3) } };
        return state;
    }

    /// <summary>A card that discards or exhausts one card you pick from your hand (Survivor's, Burning Pact's body), your hand's cards by profile.</summary>
    private static SimPlay Picks(CardEvent cardEvent, params SimDrawGroup[] hand) => new()
    {
        Name = "Survivor", HandCard = 7, HandDelta = -1,
        Body = { new TakeFromHandAction(HandTakeWay.Pick) { Event = cardEvent, Most = 1, PickedFrom = hand } },
    };

    [Fact]
    public void ADiscardOfAPlainCardOrTheBurnIsEachOutcome()
    {
        // Survivor with a plain card and a Burn in your hand: discarding the plain card, the Burn burns you for 2 as your turn ends; discarding the Burn, it
        // doesn't (before: the plain card was taken for you, 2 certainly).
        var state = Board(handCount: 1 + 2);
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        var outcome = SimEngine.Run(state, Picks(CardEvent.Discarded, new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(Burn, Count: 1)));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(2, outcome.TakenMax);
    }

    [Fact]
    public void AnExhaustAmongOnlyFollowedCardsIsEachOutcome()
    {
        // Burning Pact with a Burn and an Ethereal card in your hand: either is exhausted (before: unknown, every card it could take being followed).
        var state = Board(handCount: 1 + 2);
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        state.You.Fading = 1;
        var outcome = SimEngine.Run(state, Picks(CardEvent.Exhausted, new SimDrawGroup(Burn, Count: 1), new SimDrawGroup(Ethereal, Count: 1)));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(0, outcome.TakenMin);
        Assert.Equal(2, outcome.TakenMax);
    }

    [Fact]
    public void ADrumOfBattleExhaustedGivesItsEnergyInItsWayOfPicking()
    {
        // Burning Pact with a plain card and Drum of Battle: exhausting the Drum gives 2 energy, the plain card none.
        var drum = new SimDrawCard("drum") { Exhausting = new ExhaustingCard(HandCard: 0, Energy: 2, SimCardType.Skill, SimExhaustTimes.PlayCount) };
        var state = Board(handCount: 1 + 2);
        state.You.ExhaustingInHand = new() { new ExhaustingCard(HandCard: 21, Energy: 2, SimCardType.Skill, SimExhaustTimes.PlayCount) };
        var outcome = SimEngine.Run(state, Picks(CardEvent.Exhausted, new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(drum, Count: 1)));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(new[] { 0, 2 }, outcome.Branches.Select(branch => branch.You.Energy).Order());
        Assert.All(outcome.Branches, branch => Assert.Single(branch.Choices));
    }

    [Fact]
    public void ASlyCardDiscardedPlaysItselfAsItsPlayIsBuilt()
    {
        // Acrobatics' discard with a plain card and a Sly card that deals 4 when it plays: discarding the Sly card, it plays itself at the enemy.
        var hit = new SimPlay
        {
            Name = "Flick", IsAttack = true, AutoPlay = true, HandDelta = 0, TargetId = 1,
            Card = new SimCardPlay(new SimCard("Flick", SimCardType.Attack), Who.You, Target: 1, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
            Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [1] = 4 }, Fixed = true }) { TargetId = 1 } },
        };
        var sly = new SimDrawCard("sly") { Sly = true, FromPile = new SimHandCard { Name = "Flick", IsAttack = true, Plays = { hit } } };
        var outcome = SimEngine.Run(Board(handCount: 1 + 2), Picks(CardEvent.Discarded, new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(sly, Count: 1)));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(new[] { 46, 50 }, outcome.Branches.Select(branch => branch.Enemy(id: 1)!.Hp).Order());
    }

    [Fact]
    public void ASlyCardWhosePlayIsntBuiltIsUnknownInItsWayOfPicking()
    {
        // The Sly card's play isn't built: the way that discards it is unknown, never silently a card that does nothing.
        var sly = new SimDrawCard("sly") { Sly = true };
        var outcome = SimEngine.Run(Board(handCount: 1 + 2), Picks(CardEvent.Discarded, new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(sly, Count: 1)));
        Assert.Equal(1, outcome.Branches.Count(branch => branch.Unmodelled != null));
        Assert.Equal(1, outcome.Branches.Count(branch => branch.Unmodelled == null));
    }

    [Fact]
    public void CleansesPickFromYourDrawPileIsEachWayOfPicking()
    {
        // Cleanse over a plain card and Drum of Battle in your draw pile: exhausting the Drum gives 2 energy (before: a card, never a particular one).
        var drum = new SimDrawCard("drum") { Exhausting = new ExhaustingCard(HandCard: 0, Energy: 2, SimCardType.Skill, SimExhaustTimes.PlayCount) };
        var state = Board(handCount: 1);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Plain, Count: 2), new SimDrawGroup(drum, Count: 1) } };
        var play = new SimPlay
        {
            Name = "Cleanse", HandCard = 7, HandDelta = -1,
            Body = { new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Exhausted, Most = 1, FromDrawPile = true } },
        };
        var outcome = SimEngine.Run(state, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(new[] { 0, 2 }, outcome.Branches.Select(branch => branch.You.Energy).Order());
        Assert.All(outcome.Branches, branch => Assert.Equal(2, branch.You.Draw!.Count));
    }
}
