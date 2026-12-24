using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A teammate's end-of-turn auto-play from a hand left out of what's shown (Stampede's, Simpleton's; decision #892): each card their hand could hold, as you
/// know their cards (SimPlayer.Unseen), is followed as its own branches, never one `?` for the lot. What every one of them gives is certain; a chance is the
/// least to the most any of them gives; a death shows only where some card really leads to it.
/// </summary>
public class TeammateUnseenPickTests
{
    private static readonly int Mate = Who.Teammate(teammateIndex: 0);

    private static SimEnemy Enemy(int id, int hp, params int[] hits) => new() { Id = id, Name = $"E{id}", Hp = hp, MaxHp = hp, Hits = hits.ToList() };

    /// <summary>One play of a teammate's Attack from their hand at one enemy.</summary>
    private static SimPlay AttackAt(string name, int damage, int target, params SimAction[] body) => new()
    {
        Name = name, IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = target, HitDamage = { [target] = damage }, Hits = 1, HandCard = SimUnseenCards.HandId, HandDelta = -1,
        Body = body.ToList(), Card = new SimCardPlay(new SimCard(name, SimCardType.Attack), Mate, target, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
    };

    private static SimHandCard Attack(string name, int damage, int cost, int[] targets, params SimAction[] body) =>
        new() { Id = SimUnseenCards.HandId, Name = name, IsAttack = true, Cost = cost, Plays = targets.Select(target => AttackAt(name, damage, target, body)).ToList() };

    /// <summary>A teammate's Skill: 5 block for them.</summary>
    private static SimHandCard Defend(int cost) => new()
    {
        Id = SimUnseenCards.HandId, Name = "Defend", Cost = cost,
        Plays =
        {
            new SimPlay
            {
                Name = "Defend", HandCard = SimUnseenCards.HandId, HandDelta = -1,
                Card = new SimCardPlay(new SimCard("Defend", SimCardType.Skill), Mate, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
            },
        },
    };

    private static SimUnseenCards Unseen(int others, params (SimHandCard Card, int Count)[] cards) =>
        new(cards.Select((card, kind) => new SimUnseenCard(kind, card.Card, card.Count, SimUnseenPlace.MaybeInHand)).ToList()) { Others = others };

    /// <summary>You at 30 HP, and a teammate holding <paramref name="hand"/> cards with Stampede, the cards it could be.</summary>
    private static SimState Board(int hand, int stampede, SimUnseenCards unseen, params SimEnemy[] enemies)
    {
        var state = new SimState();
        state.You.Hp = state.You.MaxHp = 30;
        foreach (var enemy in enemies) state.Enemies.Add(enemy);
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 40, HandCount = hand, Stampede = stampede, DrawPileCount = 10, DiscardPileCount = 0, Unseen = unseen });
        return state;
    }

    [Fact]
    public void WhereNoCardOfTheirsChangesYourDamageItsCertain()
    {
        // The owner's boards: a big enemy hitting you for 12, none of their Attacks near killing it. It was `?`, 0 to 100%, dead or alive.
        var unseen = Unseen(others: 6, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4), (Attack("Bash", damage: 8, cost: 2, targets: [1]), 1));
        var outcome = SimEngine.Run(Board(hand: 5, stampede: 1, unseen, Enemy(id: 1, hp: 100, hits: 12)));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal((12, 12), (outcome.TakenMin, outcome.TakenMax));
        var only = Assert.Single(TurnOutcomes.Of(outcome, hpIfUnknown: 30));
        Assert.True(only.Chance is { Exact: true, Low: 1 });
        Assert.Equal(new SimChance(Low: 0, High: 0, Seen: false), outcome.Chance(branch => branch.Died));
        // What differs is the enemy's HP: each card, or none of them.
        Assert.Equal(new[] { 92, 94, 100 }, outcome.Branches.Select(branch => branch.Enemy(id: 1)!.Hp).Order());
    }

    [Fact]
    public void AChanceIsTheLeastToTheMostAnyCardOfTheirsGives()
    {
        // The enemy at 7 HP dies to their Bash (8), not to their Strike (6): any chance from none to all, as which is in their hand isn't known.
        var unseen = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4), (Attack("Bash", damage: 8, cost: 2, targets: [1]), 1));
        var outcome = SimEngine.Run(Board(hand: 3, stampede: 1, unseen, Enemy(id: 1, hp: 7, hits: 40)));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(new SimChance(Low: 0, High: 1, Seen: true), outcome.Chance(branch => branch.Died));
        // Neither Attack of theirs kills it at 9: you die for certain, and at 6 either does: you live for certain.
        Assert.True(SimEngine.Run(Board(hand: 3, stampede: 1, unseen, Enemy(id: 1, hp: 9, hits: 40))).Chance(branch => branch.Died) is { Low: 1, High: 1 });
        Assert.True(SimEngine.Run(Board(hand: 3, stampede: 1, unseen, Enemy(id: 1, hp: 6, hits: 40))).Chance(branch => branch.Died) is { Low: 0, High: 0 });
    }

    [Fact]
    public void TheTargetOfEachCardIsARollAsEver()
    {
        // Either Attack kills whichever of the two it's aimed at, one in two each: the chance is exact though the card isn't known.
        var unseen = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1, 2]), 4), (Attack("Bash", damage: 8, cost: 2, targets: [1, 2]), 1));
        var outcome = SimEngine.Run(Board(hand: 3, stampede: 1, unseen, Enemy(id: 1, hp: 5, hits: 40), Enemy(id: 2, hp: 5, hits: 3)));
        var died = outcome.Chance(branch => branch.Died);
        Assert.Equal(0.5, died.Low, precision: 9);
        Assert.Equal(0.5, died.High, precision: 9);
        // Cards that end the same are one way of picking (decision #443): a branch per target is left, and no pick.
        unseen = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1, 2]), 4), (Attack("Bash", damage: 6, cost: 2, targets: [1, 2]), 1));
        outcome = SimEngine.Run(Board(hand: 3, stampede: 1, unseen, Enemy(id: 1, hp: 5, hits: 40), Enemy(id: 2, hp: 5, hits: 3)));
        Assert.Equal(2, outcome.Branches.Count);
        Assert.All(outcome.Branches, branch => Assert.Empty(branch.Choices));
    }

    [Theory]
    [InlineData(3, 2, false)] // three cards in hand, two that aren't Attacks: one is an Attack for certain
    [InlineData(3, 3, true)]  // three that aren't: their hand may be those
    public void TheyPlayNothingOnlyWhereTheirHandCouldHoldNoAttack(int hand, int others, bool maybeNone)
    {
        var outcome = SimEngine.Run(Board(hand, stampede: 1, Unseen(others, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4)), Enemy(id: 1, hp: 5, hits: 4)));
        Assert.True(outcome.DeadInAny(enemyId: 1));
        Assert.Equal(!maybeNone, outcome.DeadInAll(enemyId: 1));
    }

    [Fact]
    public void ASkillTheyCouldHoldCountsAsNoAttack()
    {
        // With Simpleton on them too the board reads their Skills' plays: Stampede still doesn't take one.
        var unseen = Unseen(others: 1, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4), (Defend(cost: 1), 1));
        Assert.False(SimEngine.Run(Board(hand: 2, stampede: 1, unseen, Enemy(id: 1, hp: 5, hits: 4))).DeadInAll(enemyId: 1));
        Assert.True(SimEngine.Run(Board(hand: 3, stampede: 1, unseen, Enemy(id: 1, hp: 5, hits: 4))).DeadInAll(enemyId: 1));
    }

    [Fact]
    public void WithNoAttackOfTheirsUnseenNothingIsPlayed()
    {
        var outcome = SimEngine.Run(Board(hand: 5, stampede: 2, Unseen(others: 9), Enemy(id: 1, hp: 5, hits: 4)));
        Assert.False(outcome.AnyUnmodelled);
        Assert.False(outcome.DeadInAny(enemyId: 1));
        Assert.Single(outcome.Branches);
    }

    [Fact]
    public void ASecondPickTakesACardThatsLeft()
    {
        // One Bash and Strikes: 8 + 6 at the most, never 16, and 12 at the least.
        var unseen = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4), (Attack("Bash", damage: 8, cost: 2, targets: [1]), 1));
        var outcome = SimEngine.Run(Board(hand: 4, stampede: 2, unseen, Enemy(id: 1, hp: 100, hits: 4)));
        Assert.Equal(new[] { 86, 88 }, outcome.Branches.Select(branch => branch.Enemy(id: 1)!.Hp).Distinct().Order());
        // Strike then Bash and Bash then Strike end the same: one way of the two is kept.
        Assert.Equal(2, outcome.Branches.Count);
    }

    [Fact]
    public void AHandThatHeldNoAttackHoldsNoneForTheNextPick()
    {
        // No Attack for the first pick: none for the second either (nothing came into their hand between them), so never one card alone from a hand of three.
        var unseen = Unseen(others: 5, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4));
        var outcome = SimEngine.Run(Board(hand: 3, stampede: 2, unseen, Enemy(id: 1, hp: 100, hits: 4)));
        Assert.Equal(new[] { 88, 94, 100 }, outcome.Branches.Select(branch => branch.Enemy(id: 1)!.Hp).Order());
        // Of a hand of two with one card that's no Attack at the least: one Attack or none.
        Assert.Equal(3, outcome.Branches.Count);
    }

    [Fact]
    public void ThePicksDontFollowTheRollsBetweenThem()
    {
        // Two picks at two enemies: whichever Attack they hold, the first enemy (5 HP, 40 damage) takes one of the two hits three times in four (the second
        // target is a roll among those left standing). A pick that chose its card by where the first landed would widen it.
        var unseen = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1, 2]), 4), (Attack("Bash", damage: 8, cost: 2, targets: [1, 2]), 1));
        var died = SimEngine.Run(Board(hand: 4, stampede: 2, unseen, Enemy(id: 1, hp: 5, hits: 40), Enemy(id: 2, hp: 100, hits: 3))).Chance(branch => branch.Died);
        Assert.Equal(0.25, died.Low, precision: 9);
        Assert.Equal(0.25, died.High, precision: 9);
    }

    [Fact]
    public void SimpletonTakesOneOfTheirCheapestTheirHandCouldHold()
    {
        // Three cards in hand of a free Strike, two Bashes for 2 and one card for 3: the one for 3 is never the cheapest (two cheaper ones are with it for
        // certain), a Bash only where the Strike isn't there.
        var unseen = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 0, targets: [1]), 1), (Attack("Bash", damage: 8, cost: 2, targets: [1]), 2), (Attack("Bludgeon", damage: 32, cost: 3, targets: [1]), 1));
        var state = Board(hand: 3, stampede: 0, unseen, Enemy(id: 1, hp: 100, hits: 4));
        state.Teammates[0].Simpleton = 1;
        Assert.Equal(new[] { 92, 94 }, SimEngine.Run(state).Branches.Select(branch => branch.Enemy(id: 1)!.Hp).Order());
        // One in hand: any of them.
        state.Teammates[0].HandCount = 1;
        Assert.Equal(new[] { 68, 92, 94 }, SimEngine.Run(state).Branches.Select(branch => branch.Enemy(id: 1)!.Hp).Order());
    }

    [Fact]
    public void ACardNobodyCouldKnowOfLeavesThePickUnknown()
    {
        var unseen = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4)) with { Unknown = SimUnseenCards.MadeUnknown };
        Assert.Equal(new[] { SimUnseenCards.MadeUnknown }, SimEngine.Run(Board(hand: 3, stampede: 1, unseen, Enemy(id: 1, hp: 5, hits: 4))).UnmodelledReasons);
        // With no card in their hand there's nothing to pick, whatever it might have been.
        Assert.False(SimEngine.Run(Board(hand: 0, stampede: 1, unseen, Enemy(id: 1, hp: 5, hits: 4))).AnyUnmodelled);
    }

    [Fact]
    public void ACardWhosePlayIsntBuiltIsUnknownAloneWhereItsPicked()
    {
        // The others still count: the enemy at 5 HP dies to their Strike, and what the other card does is the `?` in the range.
        var unseen = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4), (Attack("Odd", damage: 0, cost: 1, targets: []), 1));
        var outcome = SimEngine.Run(Board(hand: 3, stampede: 1, unseen, Enemy(id: 1, hp: 5, hits: 4)));
        Assert.Equal(new[] { "Odd auto-played at end of turn: its play isn't simulated" }, outcome.UnmodelledReasons);
        Assert.True(outcome.DeadInAny(enemyId: 1));
    }

    [Fact]
    public void ACardThatDrawsLeavesTheNextPickAnyCardTheirPilesCouldGive()
    {
        // Pommel Strike (9, draws a card) then a pick: the draw pile's cards may be in their hand already, so the draw adds none. Their discard pile's Bludgeon,
        // known there, comes in only once their draw pile runs out and it's shuffled in.
        var draws = new CardEventAction(CardEvent.Drawn, Count: 1) { Player = Mate };
        var unseen = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 1), (Attack("PommelStrike", damage: 9, cost: 1, targets: [1], draws), 1));
        unseen = unseen with { Cards = [..unseen.Cards, new SimUnseenCard(Kind: 2, Attack("Bludgeon", damage: 32, cost: 3, targets: [1]), Count: 1, SimUnseenPlace.DiscardPile)] };
        var state = Board(hand: 2, stampede: 2, unseen, Enemy(id: 1, hp: 100, hits: 4));
        state.Teammates[0].DrawPileCount = 1;
        state.Teammates[0].DiscardPileCount = 1;
        int[] Left() => SimEngine.Run(state).Branches.Select(branch => branch.Enemy(id: 1)!.Hp).Distinct().Order().ToArray();
        Assert.Equal(new[] { 85 }, Left()); // Strike and Pommel Strike, in either order
        state.Teammates[0].DrawPileCount = 0;
        Assert.Equal(new[] { 59, 85 }, Left()); // Pommel Strike first: it drew the Bludgeon, which the second pick may take
        Assert.False(SimEngine.Run(state).AnyUnmodelled);
    }

    [Fact]
    public void AnUpgradeOfTheirHandLeavesThePickUnknown()
    {
        var state = Board(hand: 3, stampede: 1, Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4)), Enemy(id: 1, hp: 5, hits: 4));
        SimEngine.UpgradeCards(state, Mate, UpgradedPiles.Hand, "Armaments");
        Assert.Equal(new[] { SimEngine.UnseenChangedWhy }, SimEngine.Run(state).UnmodelledReasons);
    }

    [Fact]
    public void AnUpgradeOfTheirWholeHandIsWhatTheBoardReadOfTheCardsUpgraded()
    {
        // Decision #922: Blessing of the Forge thrown at them, the cards their hand could hold read upgraded beside them: a Strike+ (9) for the Strike (6).
        var before = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4));
        var after = Unseen(others: 0, (Attack("Strike", damage: 9, cost: 1, targets: [1]), 4));
        var state = Board(hand: 3, stampede: 1, before, Enemy(id: 1, hp: 9, hits: 4));
        SimEngine.UpgradeCards(state, Mate, UpgradedPiles.Hand, "Blessing of the Forge", unseen: new UnseenUpgrade(before, after));
        var outcome = SimEngine.Run(state);
        Assert.False(outcome.AnyUnmodelled);
        Assert.True(outcome.DeadInAll(enemyId: 1));
        // Their hand no longer as the board read it (a card drawn since): not followed.
        state = Board(hand: 3, stampede: 1, before with { Others = 1 }, Enemy(id: 1, hp: 9, hits: 4));
        SimEngine.UpgradeCards(state, Mate, UpgradedPiles.Hand, "Blessing of the Forge", unseen: new UnseenUpgrade(before, after));
        Assert.Equal(new[] { SimEngine.UnseenChangedWhy }, SimEngine.Run(state).UnmodelledReasons);
    }

    [Fact]
    public void CostsChangedInTheirHandLeaveWhichIsCheapestToAnyOfTheCards()
    {
        // Simpleton plays the cheapest: a Strike at 1 before a Bash at 2 where their hand holds both for certain. One of them free this turn, it could be either.
        SimState Simple(bool changed)
        {
            var unseen = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 1), (Attack("Bash", damage: 8, cost: 2, targets: [1]), 1));
            var state = Board(hand: 2, stampede: 0, unseen with { CostsUnknown = changed }, Enemy(id: 1, hp: 100, hits: 4));
            state.Teammates[0].Simpleton = 1;
            return state;
        }
        Assert.Equal(new[] { 94 }, SimEngine.Run(Simple(changed: false)).Branches.Select(branch => branch.Enemy(id: 1)!.Hp).Distinct());
        var outcome = SimEngine.Run(Simple(changed: true));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(new[] { 92, 94 }, outcome.Branches.Select(branch => branch.Enemy(id: 1)!.Hp).Distinct().Order());
    }

    [Fact]
    public void ATakeOfSomeKindFromTheirHandIsNoneToAllOfIt()
    {
        // Second Wind in a teammate's hand of three: how many of the other two are not Attacks is not known, so 3 block for none, one or two of them.
        var play = new SimPlay { Name = "Second Wind", HandCard = SimUnseenCards.HandId, HandDelta = -1, Card = new SimCardPlay(new SimCard("SecondWind", SimCardType.Skill), Mate, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: true) };
        play.Body.Add(new TakeFromHandAction(HandTakeWay.Each) { Event = CardEvent.Exhausted, AnyNumber = true, EachCard = new SimAction[] { new GainBlockAction(Times: 1, Base: 3, SimProps.Move) { To = Mate } } });
        var unseen = Unseen(others: 0, (new SimHandCard { Id = SimUnseenCards.HandId, Name = "SecondWind", Cost = 1, Plays = { play } }, 3));
        var state = Board(hand: 3, stampede: 0, unseen, Enemy(id: 1, hp: 100));
        state.Teammates[0].Simpleton = 1;
        var outcome = SimEngine.Run(state);
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(new[] { (0, 0), (1, 3), (2, 6) }, outcome.Branches.Select(branch => (branch.Teammates[0].ExhaustPile, branch.Teammates[0].Block)).Distinct().Order());
    }

    [Fact]
    public void ACardOfTheirHandAfflictedAsItsDrawnLeavesThePickUnknown()
    {
        // Chains of Binding on them (decision #891): a card they draw is Bound, and which of the cards their hand could hold it is nobody else knows, so
        // neither is whether an auto-play of it is refused.
        var state = Board(hand: 2, stampede: 1, Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4)), Enemy(id: 1, hp: 5, hits: 4));
        SimEngine.AfflictDrawnCard(state, Mate, SimAffliction.Bound);
        Assert.Equal(new[] { SimEngine.UnseenChangedWhy }, SimEngine.Run(state).UnmodelledReasons);
    }

    [Fact]
    public void TheStatesFingerprintHasEveryCardTheirHandCouldHold()
    {
        // SimState.FullKey keeps the cards' own fingerprint once worked out (decision #894, SimFingerprint): the same for two lists that hold the same, another
        // for one that differs anywhere, a list made from another by a change (its Cards, a flag) its own.
        SimUnseenCards Cards(int damage) => Unseen(others: 1, (Attack("Strike", damage, cost: 1, targets: [1, 2]), 4), (Defend(cost: 1), 1));
        SimState Of(SimUnseenCards unseen) => Board(hand: 3, stampede: 1, unseen, Enemy(id: 1, hp: 5, hits: 4));
        var unseen = Cards(damage: 6);
        var key = Of(unseen).FullKey();
        Assert.Equal(key, Of(unseen).FullKey());
        Assert.Equal(key, Of(Cards(damage: 6)).FullKey());
        Assert.NotEqual(key, Of(Cards(damage: 7)).FullKey());
        foreach (var changed in new[] { unseen with { Others = 2 }, unseen with { Played = true }, unseen with { Unknown = SimUnseenCards.MadeUnknown }, unseen.Picked(unseen.Cards[0]) })
            Assert.NotEqual(key, Of(changed).FullKey());
    }

    [Fact]
    public void MoreWaysThanTheSimulatorFollowsAreUnknown()
    {
        var kinds = Enumerable.Range(start: 1, count: 40).Select(damage => (Attack($"Attack{damage}", damage, cost: 1, targets: [1, 2, 3]), 1)).ToArray();
        var state = Board(hand: 5, stampede: 3, Unseen(others: 0, kinds), Enemy(id: 1, hp: 100, hits: 4), Enemy(id: 2, hp: 100, hits: 4), Enemy(id: 3, hp: 100, hits: 4));
        Assert.Equal(new[] { SimEngine.UnseenTooMany }, SimEngine.Run(state).UnmodelledReasons);
    }

    [Fact]
    public void WhatsShownKeepsTheCardsTheirHandCouldHoldAndTheChecksUseTheHand()
    {
        // The checks' state holds their hand (decision #25): their Strike, exactly. What's shown holds what you know: a Strike or a Bash.
        var state = Board(hand: 1, stampede: 1, Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4), (Attack("Bash", damage: 8, cost: 2, targets: [1]), 1)), Enemy(id: 1, hp: 7, hits: 4));
        state.Teammates[0].AutoHand = new() { Attack("Strike", damage: 6, cost: 1, targets: [1]) };
        Assert.False(SimEngine.Run(state).DeadInAny(enemyId: 1));
        var shown = SimEngine.Run(state.WithoutTeammateHands());
        Assert.True(shown.DeadInAny(enemyId: 1));
        Assert.False(shown.DeadInAll(enemyId: 1) || shown.AnyUnmodelled);
    }

    [Fact]
    public void TheHoverGathersTheCardsThatEndTheSameForYouAndSaysItsARange()
    {
        // Four kinds of Attack: three leave the enemy up (12 HP lost, one row for the three), one kills it.
        var unseen = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 2), (Attack("Bash", damage: 8, cost: 2, targets: [1]), 1),
            (Attack("IronWave", damage: 5, cost: 1, targets: [1]), 1), (Attack("Bludgeon", damage: 32, cost: 3, targets: [1]), 1));
        var outcome = SimEngine.Run(Board(hand: 5, stampede: 1, unseen, Enemy(id: 1, hp: 30, hits: 12)));
        var ways = TurnOutcomes.Of(outcome, hpIfUnknown: 30);
        Assert.Equal(new[] { 12, 0 }, ways.Select(way => way.Taken));
        Assert.All(ways, way => Assert.Equal("0–100%", way.Chance.Text()));
        Assert.Equal("could be the most likely", TurnOutcomes.FirstIs(ways));
        Assert.True(TurnOutcomes.RangeOverATeammatesHand(outcome, ways));
        // None near a kill: one way, certain, and no range to explain.
        var big = SimEngine.Run(Board(hand: 5, stampede: 1, unseen, Enemy(id: 1, hp: 300, hits: 12)));
        var certain = Assert.Single(TurnOutcomes.Of(big, hpIfUnknown: 30));
        Assert.Equal((12, "100%"), (certain.Taken, certain.Chance.Text()));
        Assert.False(TurnOutcomes.RangeOverATeammatesHand(big, new[] { certain }));
    }

    [Fact]
    public void TheCheckHoldsATeammatesPicksToWhateverTheyPlayed()
    {
        // Which card they picked isn't told apart here, so whatever they auto-played is held (AutoPlaysHeld): never "no branch did".
        var unseen = Unseen(others: 0, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4), (Attack("Bash", damage: 8, cost: 2, targets: [1]), 1));
        var outcome = SimEngine.Run(Board(hand: 5, stampede: 1, unseen, Enemy(id: 1, hp: 100, hits: 12)));
        var played = new SimTeammatePick(Mate, new SimPick(new HandCardKey("Strike", Digest: 9), Target: 1));
        Assert.All(outcome.Branches, branch => Assert.True(new AutoPlaysHeld(Played: 0, Array.Empty<SimPick>(), new[] { played }).TeammatesHold(branch)));
        Assert.All(outcome.Branches, branch => Assert.True(new AutoPlaysHeld(Played: 0, Array.Empty<SimPick>(), new[] { played, played }).TeammatesHold(branch)));
    }

    [Fact]
    public void TheStateCarriesThemThroughAReport()
    {
        var unseen = Unseen(others: 2, (Attack("Strike", damage: 6, cost: 1, targets: [1]), 4)) with { OthersDiscarded = 1 };
        var state = Board(hand: 3, stampede: 1, unseen, Enemy(id: 1, hp: 5, hits: 4));
        var read = SimState.FromJson(state.ToJson());
        Assert.Equal(SimEngine.Run(state).Branches.Select(branch => branch.Key()), SimEngine.Run(read).Branches.Select(branch => branch.Key()));
        Assert.Equal(2, read.Teammates[0].Unseen!.Others);
    }
}
