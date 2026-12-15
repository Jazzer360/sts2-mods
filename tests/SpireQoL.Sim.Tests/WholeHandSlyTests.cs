using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A discard of your whole hand with a Sly card in it (decision #579: Calculated Gamble, Storm of Steel; CardCmd.DiscardAndDraw): every card is discarded and
/// its event told, then the draws of the same DiscardAndDraw, then each Sly card plays itself (AutoPlay, AutoPlayType.SlyDiscard: its play from your discard
/// pile, at a random enemy where it's aimed). Where your hand's cards aren't every card it takes, or a draw shuffles the Sly card into your draw pile first,
/// unknown.
/// </summary>
public class WholeHandSlyTests
{
    private static readonly SimDrawCard Plain = new("plain");

    /// <summary>A Sly card that deals 4 to the enemy it's played at, with its play built at each of <paramref name="enemyIds"/>.</summary>
    private static SimDrawCard Sly(int[] enemyIds)
    {
        var fromPile = new SimHandCard { Name = "Flick", IsAttack = true };
        fromPile.Plays.AddRange(enemyIds.Select(Hit));
        return new SimDrawCard("sly") { Sly = true, FromPile = fromPile };
    }

    private static SimPlay Hit(int enemyId) => new()
    {
        Name = "Flick", IsAttack = true, AutoPlay = true, HandDelta = 0, TargetId = enemyId,
        Card = new SimCardPlay(new SimCard("Flick", SimCardType.Attack), Who.You, Target: enemyId, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
        Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [enemyId] = 4 }, Fixed = true }) { TargetId = enemyId } },
    };

    private static SimState Board(int handCount, int drawPile, int enemies = 1)
    {
        var state = new SimState();
        for (var id = 1; id <= enemies; id++) state.Enemies.Add(new SimEnemy { Id = id, Name = $"E{id}", Hp = 50 });
        state.You.Hp = 50;
        state.You.HandCount = handCount;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Plain, Count: drawPile) } };
        return state;
    }

    /// <summary>Calculated Gamble's body: your whole hand discarded, then as many drawn, the Sly cards in it playing themselves after the draws.</summary>
    private static SimPlay Gamble(params SimDrawGroup[] hand) => new()
    {
        Name = "CalculatedGamble", HandCard = 7, HandDelta = -1,
        Body =
        {
            new TakeFromHandAction(HandTakeWay.Each)
            {
                Event = CardEvent.Discarded, PickedFrom = hand, SlyInHand = true,
                ThenDraws = new SimAction[] { new CardEventAction(CardEvent.Drawn, Count: 0) { Indirect = true, JoinsHand = true, CountFrom = SimCount.CardsTaken } },
            },
        },
    };

    [Fact]
    public void ASlyCardYourWholeHandsDiscardTakesPlaysItselfAfterTheDraws()
    {
        // A plain card and a Sly card in your hand, 3 cards in your draw pile: both discarded, 2 drawn, then the Sly card hits the enemy for 4. Your discard
        // pile holds the plain card, the Sly card after its play and the Gamble.
        var board = Board(handCount: 1 + 2, drawPile: 3);
        var play = Gamble(new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(Sly(enemyIds: [1]), Count: 1));
        Assert.Empty(SimEngine.Run(board, play).UnmodelledReasons);
        var after = Assert.Single(ThePlay.Leaves(board, play));
        Assert.Equal(46, after.Enemy(id: 1)!.Hp);
        Assert.Equal(2, after.You.HandCount);
        Assert.Equal(1, after.You.Draw!.Count);
        Assert.Equal(3, after.You.Draw.DiscardCount);
    }

    [Fact]
    public void ItsPlayAtARandomEnemyIsABranchPerEnemy()
    {
        // Two enemies: CardCmd.AutoPlay with no target picks one at random, each equally likely.
        var outcome = SimEngine.Run(Board(handCount: 1 + 1, drawPile: 3, enemies: 2), Gamble(new SimDrawGroup(Sly(enemyIds: [1, 2]), Count: 1)));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Equal(new[] { (46, 50), (50, 46) }, outcome.Branches.Select(branch => (branch.Enemy(id: 1)!.Hp, branch.Enemy(id: 2)!.Hp)).Order());
        Assert.All(outcome.Branches, branch => Assert.Equal(0.5, branch.Weight, precision: 6));
    }

    [Fact]
    public void HeldToTheGamesPlayItIsTheEnemyTheGameAimedItAt()
    {
        // The play check's run (decision #738): the game logged the Sly card's play at the second enemy, so the branch where it hit the first is left out.
        var board = Board(handCount: 1 + 1, drawPile: 3, enemies: 2);
        var play = Gamble(new SimDrawGroup(Sly(enemyIds: [1, 2]), Count: 1));
        var held = board.WithMadeAutoPlays(new[] { new SimMadeAutoPlay(HandId: 0, new[] { "sly" }, Target: 2) });
        var branch = Assert.Single(ThePlay.Leaves(held, play));
        Assert.Null(branch.Unmodelled);
        Assert.Equal((50, 46), (branch.Enemy(id: 1)!.Hp, branch.Enemy(id: 2)!.Hp));
    }

    [Fact]
    public void HeldToAPlayNoBranchMakesItIsUnknown()
    {
        // The game logged a play of a card the discard didn't take (made during the play, say): no branch plays it, so the play is unknown, never passed.
        var board = Board(handCount: 1 + 1, drawPile: 3, enemies: 2);
        var play = Gamble(new SimDrawGroup(Sly(enemyIds: [1, 2]), Count: 1));
        var held = board.WithMadeAutoPlays(new[] { new SimMadeAutoPlay(HandId: 0, new[] { "another" }, Target: 2) });
        Assert.All(ThePlay.Leaves(held, play), branch => Assert.Equal(SimEngine.AutoPlayNotFollowed, branch.Unmodelled));
    }

    [Fact]
    public void ItsDrawsComeFirstSoTheSlyCardsOwnPlayFindsTheDrawPileAsTheyLeftIt()
    {
        // A Sly card that draws 2 as it plays (Reflex), 2 cards in your draw pile: the Gamble draws both, then the Sly card's draws shuffle your discard pile
        // (the plain card discarded; the Sly card is being played) in and draw 1. Played before the draws, it would have drawn both, and the Gamble's 2 after
        // a shuffle of both cards.
        var reflex = new SimDrawCard("reflex")
        {
            Sly = true,
            FromPile = new SimHandCard
            {
                Name = "Reflex",
                Plays =
                {
                    new SimPlay
                    {
                        Name = "Reflex", AutoPlay = true, HandDelta = 0,
                        Card = new SimCardPlay(new SimCard("Reflex", SimCardType.Skill), Who.You, Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
                        Body = { new CardEventAction(CardEvent.Drawn, Count: 2) { JoinsHand = true } },
                    },
                },
            },
        };
        var outcome = SimEngine.Run(Board(handCount: 1 + 2, drawPile: 2), Gamble(new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(reflex, Count: 1)));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.All(ThePlay.Leaves(Board(handCount: 1 + 2, drawPile: 2), Gamble(new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(reflex, Count: 1))), branch => Assert.Equal(2 + 1, branch.You.HandCount));
        Assert.All(outcome.Branches, branch => Assert.Equal(0, branch.You.Draw!.Count));
    }

    [Fact]
    public void ADrawThatShufflesTheSlyCardIntoYourDrawPileIsUnknown()
    {
        // One card in your draw pile: the Gamble's second draw shuffles your discard pile in, the Sly card with it, before it plays itself.
        var outcome = SimEngine.Run(Board(handCount: 1 + 2, drawPile: 1), Gamble(new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(Sly(enemyIds: [1]), Count: 1)));
        Assert.All(outcome.Branches, branch => Assert.Contains("shuffled into your draw pile", branch.Unmodelled));
        Assert.All(outcome.Branches, branch => Assert.Equal(50, branch.Enemy(id: 1)!.Hp));
    }

    [Fact]
    public void AHandWhoseCardsArentEveryCardItTakesIsUnknown()
    {
        // Three cards in your hand, two of them read: which play themselves isn't known.
        var outcome = SimEngine.Run(Board(handCount: 1 + 3, drawPile: 5), Gamble(new SimDrawGroup(Plain, Count: 1), new SimDrawGroup(Sly(enemyIds: [1]), Count: 1)));
        Assert.All(outcome.Branches, branch => Assert.Equal(SimEngine.SlyUnfollowed, branch.Unmodelled));
    }

    [Fact]
    public void WithoutASlyCardItsDrawsStillRun()
    {
        // Your hand's Sly card left it before the discard (the adapter saw it as the play started): the draws run all the same, nothing plays itself.
        var outcome = SimEngine.Run(Board(handCount: 1 + 2, drawPile: 3), Gamble(new SimDrawGroup(Plain, Count: 2)));
        Assert.Empty(outcome.UnmodelledReasons);
        var after = Assert.Single(outcome.Branches);
        Assert.Equal(2, Assert.Single(ThePlay.Leaves(Board(handCount: 1 + 2, drawPile: 3), Gamble(new SimDrawGroup(Plain, Count: 2)))).You.HandCount);
        Assert.Equal(50, after.Enemy(id: 1)!.Hp);
    }
}
