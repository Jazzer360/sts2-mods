using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A pick from your hand to discard on a replay's later plays (CardModel.OnPlayWrapper runs OnPlay once per play: Survivor's pick after its block,
/// Acrobatics' and Prepared's after their draws; decompile v0.114.0): each play picks from the hand the plays before it left (SimState.PlayHandChanges,
/// kept from the card play's first play to its end), and each play's discards set off what a discard sets off (AfterCardDiscarded: Tough Bandages).
/// </summary>
public class ReplayedPickTests
{
    private static readonly SimDrawCard Plain = new("plain");
    private static readonly SimDrawCard Burn = new("burn") { TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };

    private static SimState Board(int handCount, int drawPile = 6)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.You.HandCount = handCount;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Plain, Count: drawPile) } };
        // Tough Bandages: 3 block for each card you discard.
        state.You.Relics = state.You.Relics.With(RelicId.ToughBandages, 0, 1);
        state.Vars[$"{Who.You}:{RelicId.ToughBandages}:Block"] = 3;
        return state;
    }

    private static int DiscardedOf(SimState branch, string key) => branch.You.Draw!.Discard.Where(group => group.Card.Key == key).Sum(group => group.Count);

    private static TakeFromHandAction DiscardPick(int most, params SimDrawGroup[] hand) =>
        new(HandTakeWay.Pick) { Event = CardEvent.Discarded, Most = most, Leaves = true, PickedFrom = hand };

    [Fact]
    public void SurvivorReplayedPicksFromWhatTheFirstPlayLeft()
    {
        // Survivor played twice with a plain card and a Burn in your hand: the first play's pick is either, the second's the one left, so both are discarded
        // in every way of picking (never the Burn twice), the Burn no longer in your hand as your turn ends, and Tough Bandages blocks for each discard.
        var state = Board(handCount: 1 + 2);
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        var play = new SimPlay { Name = "Survivor", HandCard = 7, HandDelta = -1, Plays = 2, Body = { DiscardPick(most: 1, new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(Burn, Count: 1)) } };
        var outcome = SimEngine.Run(state, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.All(outcome.Branches, branch =>
        {
            Assert.Equal(1, DiscardedOf(branch, "plain"));
            Assert.Equal(1, DiscardedOf(branch, "burn"));
            Assert.Empty(branch.You.TurnEndCards);
            Assert.Equal(0, branch.You.HandCount);
            Assert.Equal(2 * 3, branch.You.Block);
        });
    }

    /// <summary>A Sly card that hits enemy 1 for 4 as its discard plays it (its play from the pile).</summary>
    private static readonly SimDrawCard SlyHitting = new("sly hitting") { Sly = true, FromPile = new SimHandCard
    {
        Name = "Flick", IsAttack = true,
        Plays =
        {
            new SimPlay
            {
                Name = "Flick", IsAttack = true, AutoPlay = true, HandDelta = 0, TargetId = 1,
                Card = new SimCardPlay(new SimCard("Flick", SimCardType.Attack), Who.You, Target: 1, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
                Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [1] = 4 }, Fixed = true }) { TargetId = 1 } },
            },
        },
    } };

    [Fact]
    public void ASlyCardTheLaterPlayPicksPlaysItself()
    {
        // Survivor played twice with a plain card and a Sly card in your hand: whichever play picks the Sly card, it plays itself (CardCmd.Discard's
        // AutoPlay), once: the enemy loses 4 in every way of picking.
        var state = Board(handCount: 1 + 2);
        var play = new SimPlay { Name = "Survivor", HandCard = 7, HandDelta = -1, Plays = 2, Body = { DiscardPick(most: 1, new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(SlyHitting, Count: 1)) } };
        var outcome = SimEngine.Run(state, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(2, outcome.Branches.Count);
        Assert.All(outcome.Branches, branch => Assert.Equal(50 - 4, branch.Enemy(id: 1)!.Hp));
    }

    [Fact]
    public void AcrobaticsReplayedPicksAmongTheCardsEveryEarlierPlayDrew()
    {
        // Acrobatics (draw 3, then discard a card you pick) played twice with a Burn in your hand: each play draws three plain cards and discards one card;
        // the Burn is discarded at most once, by either play, and each play's discard blocks.
        var state = Board(handCount: 1 + 1);
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        var play = new SimPlay
        {
            Name = "Acrobatics", HandCard = 7, HandDelta = -1, Plays = 2,
            Body = { new CardEventAction(CardEvent.Drawn, Count: 3) { Indirect = true, JoinsHand = true }, DiscardPick(most: 1, new SimDrawGroup(Burn, Count: 1)) },
        };
        var outcome = SimEngine.Run(state, play);
        Assert.Empty(outcome.UnmodelledReasons);
        // The Burn kept (two plain cards discarded), or discarded by the first play or by the second.
        Assert.Contains(outcome.Branches, branch => DiscardedOf(branch, "burn") == 0);
        Assert.Contains(outcome.Branches, branch => DiscardedOf(branch, "burn") == 1);
        Assert.All(outcome.Branches, branch =>
        {
            Assert.True(DiscardedOf(branch, "burn") <= 1);
            Assert.Equal(2, DiscardedOf(branch, "plain") + DiscardedOf(branch, "burn"));
            // A Burn left in your hand goes to the play pile as it acts at your turn's end (decision #704).
            Assert.Equal(0, branch.You.HandCount); // the cards drawn are plain, keeping no Retain: the flush empties your hand (decision #709)
            Assert.Equal(DiscardedOf(branch, "burn") == 0 ? 1 : 0, branch.You.TurnEndCards.Count);
            // Two discards' block, less the Burn's 2 as your turn ends where it stayed in your hand.
            Assert.Equal(2 * 3 - (DiscardedOf(branch, "burn") == 0 ? 2 : 0), branch.You.Block);
        });
        // As the plays leave it: each drew 3 and discarded 1.
        Assert.All(ThePlay.Leaves(state, play), branch => Assert.Equal(1 + 3 - 1 + 3 - 1, branch.You.HandCount));
    }

    [Fact]
    public void PreparedReplayedDiscardsItsCountEachPlayFromTheHandLeft()
    {
        // Prepared+ (draw 2, then discard 2 you pick) played twice with a Burn and a plain card in your hand: four cards discarded, the Burn at most once.
        var state = Board(handCount: 1 + 2);
        state.You.TurnEndCards.Add(Burn.TurnEnd!);
        var play = new SimPlay
        {
            Name = "Prepared", HandCard = 7, HandDelta = -1, Plays = 2,
            Body = { new CardEventAction(CardEvent.Drawn, Count: 2) { Indirect = true, JoinsHand = true }, DiscardPick(most: 2, new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(Burn, Count: 1)) },
        };
        var outcome = SimEngine.Run(state, play);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.All(outcome.Branches, branch =>
        {
            Assert.True(DiscardedOf(branch, "burn") <= 1);
            Assert.Equal(4, DiscardedOf(branch, "plain") + DiscardedOf(branch, "burn"));
            Assert.Equal(0, branch.You.HandCount); // a Burn left acts and leaves (decision #704); the plain cards keep no Retain (decision #709)
            Assert.Equal(4 * 3 - (DiscardedOf(branch, "burn") == 0 ? 2 : 0), branch.You.Block);
        });
        // As the plays leave it: each drew 2 and discarded 2.
        Assert.All(ThePlay.Leaves(state, play), branch => Assert.Equal(1 + 2 - 1 + 2 - 2 + 2 - 2, branch.You.HandCount));
    }
}
