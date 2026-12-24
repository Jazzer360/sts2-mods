using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Cards that act on what their own draw gives (decision #118, decompile: the result of CardPileCmd.Draw): Escape Plan gains its
/// block only when it draws a Skill; Pillage draws again while it draws an Attack and your hand has room; Scrape discards what it
/// drew unless it costs 0 (an X cost isn't 0). Each draw is a branch per profile, which carries the type or the cost while such a
/// card is in your hand, so the chance of each outcome is exact.
/// </summary>
public class SimDrawnCardTests
{
    private static readonly SimDrawCard Skill = new("skill") { Type = SimCardType.Skill };
    private static readonly SimDrawCard Attack = new("attack") { Type = SimCardType.Attack };
    private static readonly SimDrawCard FreeCard = new("free") { Free = true };
    private static readonly SimDrawCard Burn = new("burn") { Free = false, TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };
    private static readonly SimDrawCard SlyCard = new("sly") { Free = false, Sly = true };

    private static SimDrawPile Pile(params (SimDrawCard Card, int Count)[] rest) => new() { Rest = rest.Select(cardCount => new SimDrawGroup(cardCount.Card, cardCount.Count)).ToList() };

    private static SimState You(SimDrawPile pile, int hand = 5)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50, Hits = new() { 10 } } } };
        state.You.HandCount = hand;
        state.You.Hp = 50;
        state.You.Draw = pile;
        return state;
    }

    /// <summary>A card played from your hand whose draw it acts on.</summary>
    private static SimPlay Playing(string name, DrawnCardAction action) => new() { Name = name, HandCard = 7, HandDelta = -1 + action.Count, Body = { action } };

    private static DrawnCardAction EscapePlan => new(Count: 1) { BlockIf = SimCardType.Skill, Block = new GainBlockAction(Times: 1, Base: 3, SimProps.Move) };

    [Fact]
    public void EscapePlanBlocksOnlyWhenItDrawsASkill()
    {
        // One Skill in four: a quarter of the outcomes have its 3 block, so the enemy's 10 takes 7 there and 10 in the rest.
        var outcome = SimEngine.Run(You(Pile((Skill, 1), (Attack, 3))), Playing("EscapePlan", EscapePlan));
        Assert.Equal(0.25, outcome.Branches.Where(branch => branch.Taken == 7).Sum(branch => branch.Weight), 9);
        Assert.Equal(0.75, outcome.Branches.Where(branch => branch.Taken == 10).Sum(branch => branch.Weight), 9);
    }

    [Fact]
    public void EscapePlanIntoAFullHandDrawsNothingAndGainsNothing()
    {
        var outcome = SimEngine.Run(You(Pile((Skill, 4)), hand: 11), Playing("EscapePlan", EscapePlan));
        Assert.All(outcome.Branches, branch => Assert.Equal(10, branch.Taken));
    }

    [Fact]
    public void PillageDrawsAgainWhileItDrawsAnAttack()
    {
        // Two Attacks and two Skills: it stops at the first Skill. 1 card: 1/2; 2: 2/4 * 2/3 = 1/3; 3: 2/4 * 1/3 * 2/2 = 1/6.
        var outcome = SimEngine.Run(You(Pile((Attack, 2), (Skill, 2)), hand: 5), Playing("Pillage", new DrawnCardAction(Count: 1) { DrawAgainIf = SimCardType.Attack }));
        double Drew(int drawn) => outcome.Branches.Where(branch => branch.You.Draw!.RestCount == 4 - drawn).Sum(branch => branch.Weight);
        Assert.Equal(0.5, Drew(drawn: 1), 9);
        Assert.Equal(1.0 / 3, Drew(drawn: 2), 9);
        Assert.Equal(1.0 / 6, Drew(drawn: 3), 9);
    }

    [Fact]
    public void PillageStopsAtAFullHand()
    {
        // Nine in hand with Pillage: it leaves (8), then draws Attacks until the hand holds 10.
        var outcome = SimEngine.Run(You(Pile((Attack, 6)), hand: 9), Playing("Pillage", new DrawnCardAction(Count: 1) { DrawAgainIf = SimCardType.Attack }));
        Assert.All(outcome.Branches, branch => Assert.Equal(4, branch.You.Draw!.RestCount));
    }

    [Fact]
    public void ScrapeDiscardsWhatItDrewUnlessItCostsZero()
    {
        // Draws 2 from a free card and a Burn: the Burn is discarded, so it doesn't burn you at the end of your turn.
        var outcome = SimEngine.Run(You(Pile((FreeCard, 1), (Burn, 1))), Playing("Scrape", new DrawnCardAction(Count: 2) { DiscardUnlessFree = true }));
        var state = Assert.Single(outcome.Branches);
        Assert.Equal(10, state.Taken);                 // the enemy's 10, no Burn
        Assert.Empty(state.You.TurnEndCards);
        Assert.Equal(1, state.PlayEvents[CardEvent.Discarded]);
    }

    [Fact]
    public void ScrapeAsksWhatTheDrawnCardCostsInYourHand()
    {
        // Scrape asks GetWithModifiers(All) once the card is in your hand (decision #381): an Attack that cost 1 in your draw pile costs 0 there under
        // Free Attack (its Late pass: the card in hand), so it's kept; without it, it's discarded.
        var attack = new SimDrawCard("attack 1") { Free = false, LocalCost = 1, Costed = new SimCard("Strike", SimCardType.Attack) };
        var freeAttack = You(Pile((attack, 1)));
        freeAttack.You.Powers = freeAttack.You.Powers.With(PowerId.FreeAttack, 1);
        var kept = Assert.Single(SimEngine.Run(freeAttack, Playing("Scrape", new DrawnCardAction(Count: 1) { DiscardUnlessFree = true })).Branches);
        Assert.Equal(0, kept.PlayEvents[CardEvent.Discarded]);
        var discarded = Assert.Single(SimEngine.Run(You(Pile((attack, 1))), Playing("Scrape", new DrawnCardAction(Count: 1) { DiscardUnlessFree = true })).Branches);
        Assert.Equal(1, discarded.PlayEvents[CardEvent.Discarded]);
        // A pass the simulator doesn't run: as the game showed it, the branch unknown.
        var unknown = You(Pile((attack, 1)));
        unknown.CostsUnknown = "a cost pass isn't run";
        Assert.All(SimEngine.Run(unknown, Playing("Scrape", new DrawnCardAction(Count: 1) { DiscardUnlessFree = true })).Branches,
            branch => Assert.Equal(unknown.CostsUnknown, branch.Unmodelled));
    }

    [Fact]
    public void ScrapesDiscardsJoinYourDiscardPile()
    {
        // CardCmd.Discard puts each card it takes into your discard pile (decision #442): the Burn Scrape discards is there, the free card it keeps isn't.
        var scrape = Playing("Scrape", new DrawnCardAction(Count: 1) { DiscardUnlessFree = true });
        var burned = Assert.Single(ThePlay.Leaves(You(Pile((Burn, 1))), scrape));
        var kept = Assert.Single(ThePlay.Leaves(You(Pile((FreeCard, 1))), scrape));
        Assert.Equal(kept.You.Draw!.DiscardCount + 1, burned.You.Draw!.DiscardCount);
    }

    /// <summary>A Sly card that costs energy and deals 4 to the enemy it's played at, its play built at <paramref name="enemyId"/>.</summary>
    private static SimDrawCard SlyHitting(int enemyId) => new("sly hitting") { Free = false, Sly = true, FromPile = new SimHandCard
    {
        Name = "Flick", IsAttack = true,
        Plays =
        {
            new SimPlay
            {
                Name = "Flick", IsAttack = true, AutoPlay = true, HandDelta = 0, TargetId = enemyId,
                Card = new SimCardPlay(new SimCard("Flick", SimCardType.Attack), Who.You, Target: enemyId, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
                Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [enemyId] = 4 }, Fixed = true }) { TargetId = enemyId } },
            },
        },
    } };

    [Fact]
    public void ASlyCardScrapeDiscardsPlaysItself()
    {
        // CardCmd.Discard (DiscardAndDraw with no draws): each card into your discard pile with its event, then each one Sly in your hand as the discard began
        // plays itself (AutoPlay, AutoPlayType.SlyDiscard) from your discard pile, back there after its play. A Sly card that costs energy is discarded, hits
        // the enemy for 4, and leaves your hand one card smaller than the free card Scrape keeps.
        var board = You(Pile((SlyHitting(enemyId: 1), 1), (FreeCard, 1)));
        var scrape = Playing("Scrape", new DrawnCardAction(Count: 1) { DiscardUnlessFree = true });
        Assert.Empty(SimEngine.Run(board, scrape).UnmodelledReasons);
        var leaves = ThePlay.Leaves(board, scrape);
        Assert.Equal(2, leaves.Count);
        var played = Assert.Single(leaves, branch => branch.Enemy(id: 1)!.Hp == 46);
        var kept = Assert.Single(leaves, branch => branch.Enemy(id: 1)!.Hp == 50);
        Assert.Equal(kept.You.HandCount - 1, played.You.HandCount);
        Assert.Equal(kept.You.Draw!.DiscardCount + 1, played.You.Draw!.DiscardCount);
        Assert.Equal(1, played.PlayEvents[CardEvent.Discarded]);
        Assert.Equal(0.5, played.Weight, precision: 9);
    }

    [Fact]
    public void ASlyCardScrapeDiscardsWithNoPlayBuiltIsUnknown()
    {
        // Its play from the discard pile wasn't built (SimDrawCard.FromPile): what it does isn't known.
        var outcome = SimEngine.Run(You(Pile((SlyCard, 1), (FreeCard, 1))), Playing("Scrape", new DrawnCardAction(Count: 1) { DiscardUnlessFree = true }));
        Assert.Contains(outcome.Branches, branch => branch.Unmodelled != null);
        Assert.Contains(outcome.Branches, branch => branch.Unmodelled == null);
    }

    // ---- against the textbook odds (decision #120): every pile makeup and hand size, not just ones worked out by hand

    /// <summary>
    /// Pillage's chance of drawing each number of Attacks, worked out the plain way: it has drawn t Attacks so far; the next card
    /// is a non-Attack with chance k / (cards left), which stops it, else an Attack, and it goes on, until the hand is full (room
    /// draws) or the piles are empty.
    /// </summary>
    private static Dictionary<int, double> PillageOdds(int attacks, int others, int room)
    {
        var distribution = new Dictionary<int, double>();
        var chanceStillDrawing = 1.0;
        for (var attacksDrawn = 0; chanceStillDrawing > 0; attacksDrawn++)
        {
            var left = attacks + others - attacksDrawn;
            if (attacksDrawn == room || left == 0) { distribution[attacksDrawn] = distribution.GetValueOrDefault(attacksDrawn) + chanceStillDrawing; break; }
            distribution[attacksDrawn] = distribution.GetValueOrDefault(attacksDrawn) + chanceStillDrawing * others / left;
            chanceStillDrawing *= (double)(attacks - attacksDrawn) / left;
        }
        return distribution.Where(entry => entry.Value > 0).ToDictionary(entry => entry.Key, entry => entry.Value);
    }

    private static double Choose(int total, int chosen) => chosen < 0 || chosen > total ? 0 : Enumerable.Range(1, chosen).Aggregate(1.0, (product, index) => product * (total - chosen + index) / index);

    private static void SameOdds(Dictionary<int, double> expected, SimOutcome outcome, string what)
    {
        var distribution = DrawnChance.Distribution(outcome)!;
        Assert.True(Math.Abs(distribution.Values.Sum() - 1) < 1e-9, $"{what}: the chances add to {distribution.Values.Sum()}");
        foreach (var drawn in expected.Keys.Union(distribution.Keys))
            Assert.True(Math.Abs(expected.GetValueOrDefault(drawn) - distribution.GetValueOrDefault(drawn)) < 1e-9,
                $"{what}: {drawn} drawn, expected {expected.GetValueOrDefault(drawn)}, simulated {distribution.GetValueOrDefault(drawn)}");
    }

    [Fact]
    public void PillageMatchesTheTextbookOddsForEveryPileAndHand()
    {
        // The hand counts Pillage; it leaves first, so the hand has room for 11 - hand draws.
        for (var attacks = 0; attacks <= 8; attacks++)
        for (var others = 0; others <= 6; others++)
        for (var hand = 1; hand <= 10; hand++)
        {
            if (attacks + others == 0) continue;
            var pile = new List<(SimDrawCard, int)>();
            if (attacks > 0) pile.Add((Attack, attacks));
            if (others > 0) pile.Add((Skill, others));
            var outcome = SimEngine.Run(You(Pile(pile.ToArray()), hand), Playing("Pillage", new DrawnCardAction(Count: 1) { DrawAgainIf = SimCardType.Attack }));
            SameOdds(PillageOdds(attacks, others, 11 - hand), outcome, $"{attacks} Attacks, {others} others, hand {hand}");
        }
    }

    [Fact]
    public void PillageWithAttacksOfSeveralKindsHasTheSameOddsAndStaysCheap()
    {
        // 12 Attacks of four kinds (a Burn-like one among them) and 8 others, an empty hand: up to 10 draws. Drawn in every order,
        // that's 4^10 paths; merged draw by draw, it's the sets drawn. The odds don't depend on the kinds.
        var burnAttack = new SimDrawCard("burn attack") { Type = SimCardType.Attack, TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };
        var kinds = new[] { Attack, new SimDrawCard("attack 2") { Type = SimCardType.Attack }, new SimDrawCard("attack 3") { Type = SimCardType.Attack }, burnAttack };
        var mixed = SimEngine.Run(You(Pile((kinds[0], 3), (kinds[1], 3), (kinds[2], 3), (kinds[3], 3), (Skill, 8)), hand: 1),
            Playing("Pillage", new DrawnCardAction(Count: 1) { DrawAgainIf = SimCardType.Attack }));
        SameOdds(PillageOdds(attacks: 12, others: 8, room: 10), mixed, "four kinds of Attack");
        Assert.True(mixed.Copies < 5000, $"{mixed.Copies} state copies");
    }

    [Fact]
    public void ScrapeMatchesTheTextbookOddsForEveryPile()
    {
        // Draws 4 (with an empty hand, all fit): f free cards among them with chance C(F, f) C(X, 4 - f) / C(F + X, 4), or all
        // of a smaller pile.
        for (var free = 0; free <= 7; free++)
        for (var others = 0; others <= 7; others++)
        {
            var total = free + others;
            if (total == 0) continue;
            var draws = Math.Min(4, total);
            var pile = new List<(SimDrawCard, int)>();
            if (free > 0) pile.Add((FreeCard, free));
            if (others > 0) pile.Add((Burn, others));
            var outcome = SimEngine.Run(You(Pile(pile.ToArray()), hand: 1), Playing("Scrape", new DrawnCardAction(Count: 4) { DiscardUnlessFree = true }));
            var expected = Enumerable.Range(0, draws + 1).ToDictionary(freeDrawn => freeDrawn, freeDrawn => Choose(free, freeDrawn) * Choose(others, draws - freeDrawn) / Choose(total, draws));
            SameOdds(expected.Where(entry => entry.Value > 0).ToDictionary(entry => entry.Key, entry => entry.Value), outcome, $"{free} free, {others} others");
        }
    }

    [Fact]
    public void EscapePlanMatchesTheShareOfSkills()
    {
        for (var skills = 0; skills <= 6; skills++)
        for (var others = 0; others <= 6; others++)
        {
            if (skills + others == 0) continue;
            var pile = new List<(SimDrawCard, int)>();
            if (skills > 0) pile.Add((Skill, skills));
            if (others > 0) pile.Add((Attack, others));
            var outcome = SimEngine.Run(You(Pile(pile.ToArray())), Playing("EscapePlan", EscapePlan));
            Assert.Equal((double)skills / (skills + others), DrawnChance.ChanceOfAny(DrawnChance.Distribution(outcome)!), 9);
        }
    }

    [Fact]
    public void PillageWithIterationDrawsItsExtraCardsWithoutCountingThem()
    {
        // Iteration draws 2 more on your first Status this turn: a Status stops Pillage (not an Attack), and the 2 it chains
        // aren't Pillage's (CardPileCmd.Draw returns only its own card), so they neither count nor carry it on. 1 Attack, 1 Status,
        // 2 Attacks: it draws the Status first half the time (0 Attacks counted), else the Attack, then the Status (1).
        var status = new SimDrawCard("status") { Type = SimCardType.Status, Status = true };
        var state = You(Pile((Attack, 1), (status, 1)), hand: 1);
        state.You.Powers = state.You.Powers.With(PowerId.Iteration, amount: 2, data: 0);
        state.You.Draw!.Rest.Add(new SimDrawGroup(new SimDrawCard("attack b") { Type = SimCardType.Attack }, Count: 2));
        var outcome = SimEngine.Run(state, Playing("Pillage", new DrawnCardAction(Count: 1) { DrawAgainIf = SimCardType.Attack }));
        // Attacks: 3 in 4. Draws Attacks until the Status: 0 with 1/4, 1 with 3/4 * 1/3, 2 with 3/4 * 2/3 * 1/2, 3 with 1/4.
        SameOdds(new() { [0] = 0.25, [1] = 0.25, [2] = 0.25, [3] = 0.25 }, outcome, "with Iteration");
        // Iteration's 2 follow the Status: drawn first, it leaves 1 card in the pile; any later, it empties it.
        Assert.Equal(0.25, outcome.Branches.Where(branch => branch.You.Draw!.RestCount == 1).Sum(branch => branch.Weight), 9);
        Assert.Equal(0.75, outcome.Branches.Where(branch => branch.You.Draw!.RestCount == 0).Sum(branch => branch.Weight), 9);
    }

    // ---- Hellraiser (decision #121): a Strike you draw plays itself at once

    /// <summary>A Strike as the adapter builds its auto-play in the draw pile: 6 damage at each enemy it could be aimed at, its plays its own.</summary>
    private static SimDrawCard HellStrike(params int[] targets) => new("strike") { Type = SimCardType.Attack, Tags = new[] { SimCardTag.Strike }, Auto = new SimHandCard
    {
        Id = 31, Name = "StrikeIronclad", IsAttack = true, Plays = targets.Select(target => new SimPlay
        {
            Name = "StrikeIronclad", IsAttack = true, AutoPlay = true, HandCard = 31, HandDelta = -1, TargetId = target,
            Card = new SimCardPlay(new SimCard("StrikeIronclad", SimCardType.Attack), Who.You, target, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
            Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [target] = 6 }, Fixed = true }) },
        }).ToList(),
    } };

    private static SimState Hellraised(SimDrawPile pile, int hand = 1, int enemies = 1)
    {
        var state = You(pile, hand);
        for (var id = 2; id <= enemies; id++) state.Enemies.Add(new SimEnemy { Id = id, Name = "E" + id, Hp = 50, Hits = new() { 10 } });
        state.You.Powers = state.You.Powers.With(PowerId.Hellraiser, amount: 1, data: 0);
        return state;
    }

    [Fact]
    public void HellraiserPlaysADrawnStrikeAtARandomEnemy()
    {
        // A draw of 1 from a pile of only Strikes, two enemies: it plays itself at either, half each, and leaves your hand.
        var outcome = SimEngine.Run(Hellraised(Pile((HellStrike(targets: [1, 2]), 3)), hand: 3, enemies: 2),
            new SimPlay { Name = "Draw1", HandCard = 7, HandDelta = -1, Body = { new CardEventAction(CardEvent.Drawn, Count: 1) } });
        Assert.All(outcome.Branches, branch => Assert.Null(branch.Unmodelled));
        Assert.Equal(0.5, outcome.Branches.Where(branch => branch.Enemies[0].Hp == 44 && branch.Enemies[1].Hp == 50).Sum(branch => branch.Weight), 9);
        Assert.Equal(0.5, outcome.Branches.Where(branch => branch.Enemies[1].Hp == 44 && branch.Enemies[0].Hp == 50).Sum(branch => branch.Weight), 9);
        Assert.All(outcome.Branches, branch => Assert.Equal(1, branch.AutoPlayed));
    }

    [Fact]
    public void PillageWithHellraiserKeepsDrawingPastAStrikeThatPlayedItself()
    {
        // Pillage's draw is still the Strike (an Attack) after it plays itself, and your hand has the room it left: it draws on.
        // One Strike, one Skill: the Strike first (half): 1 Attack, 6 damage; the Skill first: none.
        var outcome = SimEngine.Run(Hellraised(Pile((HellStrike(targets: 1), 1), (Skill, 1))),
            Playing("Pillage", new DrawnCardAction(Count: 1) { DrawAgainIf = SimCardType.Attack }));
        Assert.All(outcome.Branches, branch => Assert.Null(branch.Unmodelled));
        SameOdds(new() { [0] = 0.5, [1] = 0.5 }, outcome, "with Hellraiser");
        Assert.Equal(0.5, outcome.Branches.Where(branch => branch.Enemies[0].Hp == 44).Sum(branch => branch.Weight), 9);
        // The Strike played: whichever came first, both cards were drawn in the Strike-first branch, one in the other.
        Assert.Equal(0.5, outcome.Branches.Where(branch => branch.You.Draw!.RestCount == 0).Sum(branch => branch.Weight), 9);
    }

    [Theory]
    [InlineData(false, 0, 1, null)] // in your discard pile already: your hand loses nothing more, and it's there once
    [InlineData(true, 0, 1, SimEngine.DrawnPlayedElsewhere)] // the second draw shuffled it into your draw pile, which the discard takes it from: not followed
    public void ScrapeDiscardsAStrikeHellraiserPlayedFromWhereItWent(bool shuffled, int drawLeft, int inHand, string? unknown)
    {
        // Decision #940. The Strike is drawn, plays itself (6 damage) and costs energy, so Scrape discards it (CardPileCmd.Add from the pile it's in); the card
        // that costs 0 stays in your hand.
        var strike = HellStrike(targets: 1) with { Free = false };
        var pile = shuffled ? new SimDrawPile { Top = { strike }, Discard = { new SimDrawGroup(FreeCard, Count: 1) } } : new SimDrawPile { Top = { strike, FreeCard } };
        var played = ThePlay.Leaves(Hellraised(pile, hand: 1), new SimPlay { Name = "Scrape", HandCard = 7, HandDelta = -1, Body = { new DrawnCardAction(Count: 2) { DiscardUnlessFree = true } } });
        if (unknown != null)
        {
            Assert.Contains(played, branch => branch.Unmodelled == unknown);
            return;
        }
        var branch = Assert.Single(played);
        Assert.Null(branch.Unmodelled);
        Assert.Equal((44, inHand, drawLeft), (branch.Enemies[0].Hp, branch.You.HandCount, branch.You.Draw!.Count));
        Assert.Equal(1, Assert.Single(branch.You.Draw.Discard, group => group.Card.Key == strike.Key).Count); // as the card it was drawn as (decision #941)
        Assert.Equal(2, branch.You.Draw.DiscardCount); // and Scrape
        Assert.Equal(1, branch.PlayEvents[CardEvent.Discarded]);
    }

    /// <summary>
    /// A card that draws 1 as the adapter builds it in the draw pile for once it's in your hand (SimAdapter.FillDrawPile): its own
    /// id, which its plays carry, so a copy drawn plays from your hand (each copy takes the plays as its own: SimHandCard.CopyWithId).
    /// </summary>
    private static SimDrawCard DrawingStrike(int id, SimAction? draw = null) => new("drawing strike") { Type = SimCardType.Attack, Tags = new[] { SimCardTag.Strike }, Pickable = true, Auto = new SimHandCard
    {
        Id = id, Name = "PommelStrike", IsAttack = true, Cost = 1,
        Plays = { new SimPlay { Name = "PommelStrike", IsAttack = true, AutoPlay = true, HandCard = id, HandDelta = 0, Draws = 1, Body = { draw ?? new CardEventAction(CardEvent.Drawn, Count: 1) } } },
    } };

    /// <summary>A card from your hand that draws 1 (its draw counted out of its hand delta at CardResolved).</summary>
    private static SimPlay DrawOneFromHand => new() { Name = "Draw1", HandCard = 7, HandDelta = 0, Draws = 1, Body = { new CardEventAction(CardEvent.Drawn, Count: 1) } };

    [Fact]
    public void AStrikeHellraiserPlaysHasItsOwnSlotAndThePlayThatDrewIts()
    {
        // In game, a full hand of 10 with the card that draws: it leaves your hand (9) and draws the Strike (10); the Strike plays
        // itself, leaving your hand too (9), so its own draw has room (10). Both have left while both are still counted in the hand
        // (each until it resolves): the Strike's draw sees two fewer cards, not one, and not none.
        var state = Hellraised(Pile((DrawingStrike(id: 31), 1), (Skill, 3)), hand: 10);
        var played = ThePlay.Leaves(state, DrawOneFromHand);
        var strikeFirst = played.Where(branch => branch.AutoPlayed == 1).ToList();
        Assert.Equal(0.25, strikeFirst.Sum(branch => branch.Weight), precision: 9);
        Assert.All(strikeFirst, branch => Assert.Equal(2, branch.You.Drawn));
        Assert.All(played, branch => Assert.Equal(10, branch.You.HandCount));
    }

    [Fact]
    public void ACardDrawnThisTurnThatStampedePicksPlaysFromYourHand()
    {
        // A full hand: the card that draws leaves it and draws the card that draws (10). At the end of the turn Stampede plays that
        // one from your hand: it leaves (9), and its draw has room (10).
        var state = You(Pile((DrawingStrike(id: 31), 2)), hand: 10);
        state.You.Stampede = 1;
        state.You.AutoHand = new();
        var outcome = SimEngine.Run(state, DrawOneFromHand);
        Assert.All(outcome.Branches, branch => Assert.Equal(1, branch.AutoPlayed));
        Assert.All(outcome.Branches, branch => Assert.Equal(2, branch.You.Drawn));
    }

    [Fact]
    public void AStrikeHellraiserPlayedIsntInYourHandForStampede()
    {
        // A Strike Stampede could pick, drawn and played at once by Hellraiser: it has left your hand (its play carries its id in the followed hand: -1000 less the draws so far, as it joined),
        // so Stampede finds nothing to play as your turn ends. One play of it, 6 damage.
        var state = Hellraised(Pile((HellStrike(targets: 1) with { Pickable = true }, 2)), hand: 3);
        state.You.Stampede = 1;
        state.You.AutoHand = new();
        var outcome = SimEngine.Run(state, new SimPlay { Name = "Draw1", HandCard = 7, HandDelta = -1, Body = { new CardEventAction(CardEvent.Drawn, Count: 1) } });
        Assert.All(outcome.Branches, branch => Assert.Equal(1, branch.AutoPlayed));
        Assert.All(outcome.Branches, branch => Assert.Equal(44, branch.Enemies[0].Hp));
    }

    /// <summary>
    /// A Strike drawn past Sloth's limit (one card a turn: the card that drew it is the one): a listener's ShouldPlay says no, so CardCmd.AutoPlay sends it to
    /// your discard pile unplayed (MoveToResultPileWithoutPlaying, decision #820). It has left your hand all the same, so as your turn ends Stampede has no
    /// card to pick and Regret counts the hand without it: 2 (Regret and the other card), the card that drew it played, the Strike in and out.
    /// </summary>
    [Fact]
    public void AStrikeHellraiserCantPlayIsntInYourHandForStampedeEither()
    {
        var state = Hellraised(Pile((HellStrike(targets: 1) with { Pickable = true }, 2)), hand: 3);
        state.You.Powers = state.You.Powers.With(PowerId.Sloth, amount: 1);
        state.You.Stampede = 1;
        state.You.AutoHand = new();
        state.You.TurnEndCards.Add(new TurnEndCard(CardId.Regret.Name, "Regret", Amount: 0));
        state.You.Cards = state.You.Cards.With(CardId.Regret, amount: 1);
        var outcome = SimEngine.Run(state, new SimPlay { Name = "Draw1", HandCard = 7, HandDelta = -1, Body = { new CardEventAction(CardEvent.Drawn, Count: 1) } });
        Assert.All(outcome.Branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(outcome.Branches, branch => Assert.Equal(0, branch.AutoPlayed));
        Assert.All(outcome.Branches, branch => Assert.Equal(50, branch.Enemies[0].Hp));
        Assert.All(outcome.Branches, branch => Assert.Equal(50 - 10 - 2, branch.You.Hp)); // the enemy's 10, Regret's 2
    }

    /// <summary>
    /// The Strike Sloth keeps from playing goes to your discard pile (CardCmd.AutoPlay's MoveToResultPileWithoutPlaying, decision #820): a second draw from
    /// the draw pile it emptied shuffles it in and draws it again (refused again), two draws where the pile held one card.
    /// </summary>
    [Fact]
    public void AStrikeHellraiserCantPlayIsInYourDiscardPileForTheNextDrawToShuffleIn()
    {
        var state = Hellraised(Pile((HellStrike(targets: 1), 1)), hand: 3);
        state.You.Powers = state.You.Powers.With(PowerId.Sloth, amount: 1);
        var played = ThePlay.Leaves(state, new SimPlay { Name = "Draw2", HandCard = 7, HandDelta = -1, Body = { new CardEventAction(CardEvent.Drawn, Count: 2) } });
        var branch = Assert.Single(played);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(0, branch.AutoPlayed);
        Assert.Equal(2, branch.You.Drawn);
        Assert.Equal("strike", Assert.Single(branch.You.Draw!.Discard, group => group.Card.Key == "strike").Card.Key);
        Assert.Equal(50, branch.Enemies[0].Hp);
    }

    [Fact]
    public void ADrawInsideADrawThatActsOnItKeepsTheOuterOnesRecord()
    {
        // Pillage draws a Strike that plays itself (Hellraiser) and acts on what it draws: its own draw is recorded apart, and
        // Pillage still reads its own last card (the Strike, an Attack: it draws on, a Skill, and stops).
        var strike = DrawingStrike(id: 31, draw: new DrawnCardAction(Count: 1));
        var outcome = SimEngine.Run(Hellraised(Pile((strike, 1), (Skill, 2))), Playing("Pillage", new DrawnCardAction(Count: 1) { DrawAgainIf = SimCardType.Attack }));
        Assert.All(outcome.Branches, branch => Assert.Null(branch.Unmodelled));
        var strikeFirst = outcome.Branches.Where(branch => branch.AutoPlayed == 1).ToList();
        Assert.Equal(1.0 / 3, strikeFirst.Sum(branch => branch.Weight), precision: 9);
        Assert.All(strikeFirst, branch => Assert.Equal(3, branch.You.Drawn));
    }

    [Fact]
    public void YourCardInPlayDoesntTakeATeammatesSlot()
    {
        // You play a card from your hand that makes your teammate draw: their full hand of 10 has no room, whatever you're playing.
        var state = You(Pile((Skill, 3)), hand: 5);
        state.Teammates.Add(new SimPlayer { Hp = 40, HandCount = 10, Draw = Pile((Skill, 3)) });
        var played = ThePlay.Leaves(state, new SimPlay { Name = "Feed", HandCard = 7, HandDelta = -1, Body = { new CardEventAction(CardEvent.Drawn, Count: 1) { Player = Who.Teammate(0) } } });
        Assert.All(played, branch => Assert.Equal(0, branch.Teammates[0].Drawn));
        Assert.All(played, branch => Assert.Equal(10, branch.Teammates[0].HandCount));
    }

    private const string InfinitePlays = "HellraiserPower.Data.infiniteAutoPlaysThisTurn";

    /// <summary>A draw of 1 from a card that doesn't play.</summary>
    private static SimPlay DrawOne => new() { Name = "Draw1", HandCard = 7, HandDelta = -1, Body = { new CardEventAction(CardEvent.Drawn, Count: 1) } };

    [Theory]
    [InlineData(8, true)]
    [InlineData(9, false)]
    public void HellraisersCapStopsItsAutoPlaysWhileEveryEnemyShowsInfiniteHp(int playedSoFar, bool plays)
    {
        // HellraiserPower.AfterCardDrawnEarly (decision #718, read from its code): while every hittable enemy's HP bar shows infinite (Hardened Shell
        // spent), it counts its auto-plays and stops at 9 a turn: the 9th still plays, the 10th stays in your hand. (Its AfterSideTurnEnd resets the count.)
        var state = Hellraised(Pile((HellStrike(targets: 1), 2)));
        state.Enemies[0].HpShownInfinite = true;
        SimEngine.SetField(state, Who.You, InfinitePlays, playedSoFar);
        var outcome = SimEngine.Run(state, DrawOne);
        Assert.All(outcome.Branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(outcome.Branches, branch => Assert.Equal(plays ? 1 : 0, branch.AutoPlayed));
        Assert.All(outcome.Branches, branch => Assert.Equal(plays ? 44 : 50, branch.Enemies[0].Hp));
        Assert.All(outcome.Branches, branch => Assert.Equal(0, SimEngine.FieldsOf(branch, Who.You)[InfinitePlays]));
    }

    [Fact]
    public void HellraisersCapIsOnlyWhileNoEnemyCanBeHurt()
    {
        // An enemy whose HP bar is plain: its code resets the count (ResetInfiniteAutoPlayData) and plays the Strike, whatever the count was.
        var state = Hellraised(Pile((HellStrike(targets: 1), 2)));
        SimEngine.SetField(state, Who.You, InfinitePlays, 9);
        var outcome = SimEngine.Run(state, DrawOne);
        Assert.All(outcome.Branches, branch => Assert.Equal(1, branch.AutoPlayed));
        Assert.All(outcome.Branches, branch => Assert.Equal(44, branch.Enemies[0].Hp));
    }

    [Theory]
    [InlineData(5, false, 45)]
    [InlineData(20, true, 35)]
    public void HardenedShellSpentMidPlayCountsTowardsHellraisersCap(int shell, bool plays, int hpAfter)
    {
        // HardenedShellPower.AfterDamageReceived sets its owner's HP bar to infinite once the HP it lets go this turn is spent (decision #718:
        // HpShownStep): with the cap's 9 auto-plays made, a hit that spends it stops the Strike the play then draws; one that doesn't, doesn't.
        var state = Hellraised(Pile((HellStrike(targets: 1), 2)));
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.HardenedShell, amount: shell);
        SimEngine.SetField(state, Who.You, InfinitePlays, 9);
        var hitThenDraw = new SimPlay
        {
            Name = "PommelStrike", IsAttack = true, TargetId = 1, HandCard = 7, HandDelta = 0, Draws = 1,
            Body = { new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [1] = 9 }, Fixed = true }), new CardEventAction(CardEvent.Drawn, Count: 1) },
        };
        var outcome = SimEngine.Run(state, hitThenDraw);
        Assert.All(outcome.Branches, branch => Assert.Null(branch.Unmodelled));
        Assert.All(outcome.Branches, branch => Assert.Equal(plays ? 1 : 0, branch.AutoPlayed));
        Assert.All(outcome.Branches, branch => Assert.Equal(hpAfter, branch.Enemies[0].Hp));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HellraisersStrikeLeavesYourHandBeforeConfusedRollsItsCost(bool confused)
    {
        // Hook.AfterCardDrawn runs every listener's AfterCardDrawnEarly before any AfterCardDrawn (decision #718): a Strike of 2 plays itself first, so
        // Confused's roll of its cost never comes, and Scrape (which discards a card it drew that isn't free) sees what it would without Confused.
        var strike = HellStrike(targets: 1) with { Free = false, LocalCost = 2, Costed = new SimCard("StrikeIronclad", SimCardType.Attack) };
        var state = Hellraised(Pile((strike, 2)));
        if (confused) state.You.Powers = state.You.Powers.With(PowerId.Confused, amount: 1);
        var outcome = SimEngine.Run(state, Playing("Scrape", new DrawnCardAction(Count: 1) { DiscardUnlessFree = true }));
        Assert.All(outcome.Branches, branch => Assert.Null(branch.Unmodelled));
        Assert.Single(outcome.Branches);
        Assert.Equal(1, outcome.Branches[0].AutoPlayed);
        Assert.Equal(44, outcome.Branches[0].Enemies[0].Hp);
    }

    [Fact]
    public void ATeammatesDrawnTagIsntReadSoTheirStrikeIsUnknown()
    {
        // A draw hook's test of the drawn card's tag where the draw isn't one the simulation reads (no drawn card: a teammate's draw it doesn't follow):
        // unknown (ReadModel.DrawnTagUnread), never taken as no Strike.
        var state = Hellraised(Pile((Skill, 2)));
        state.DrawnCard = null;
        var model = SimModels.Get(PowerId.Hellraiser.Name)!;
        Assert.All(model.AfterCardDrawnEarly(state, Who.You, Who.You), branch => Assert.Equal(ReadModel.DrawnTagUnread, branch.Unmodelled));
    }

    [Fact]
    public void HellraiserWithAStrikeWhosePlayIsntBuiltIsNotModelled()
    {
        var bare = new SimDrawCard("bare strike") { Type = SimCardType.Attack, Tags = new[] { SimCardTag.Strike } };
        var outcome = SimEngine.Run(Hellraised(Pile((bare, 2))),
            new SimPlay { Name = "Draw1", HandCard = 7, HandDelta = -1, Body = { new CardEventAction(CardEvent.Drawn, Count: 1) } });
        Assert.All(outcome.Branches, branch => Assert.NotNull(branch.Unmodelled));
    }

    // ---- the chance tab (decision #119)

    [Fact]
    public void EscapePlansTabIsTheChanceItDrawsASkill()
    {
        var outcome = SimEngine.Run(You(Pile((Skill, 1), (Attack, 3))), Playing("EscapePlan", EscapePlan));
        var distribution = DrawnChance.Distribution(outcome)!;
        Assert.Equal(0.25, DrawnChance.ChanceOfAny(distribution), 9);
    }

    [Fact]
    public void PillagesTabIsTheMostLikelyNumberOfAttacks()
    {
        // Two Attacks and two Skills: 0 Attacks 1/2, 1 Attack 1/3, 2 Attacks 1/6.
        var outcome = SimEngine.Run(You(Pile((Attack, 2), (Skill, 2))), Playing("Pillage", new DrawnCardAction(Count: 1) { DrawAgainIf = SimCardType.Attack }));
        var distribution = DrawnChance.Distribution(outcome)!;
        Assert.Equal(0.5, distribution[0], 9);
        Assert.Equal(1.0 / 3, distribution[1], 9);
        Assert.Equal(1.0 / 6, distribution[2], 9);
        Assert.Equal((0, 0.5), (DrawnChance.MostLikely(distribution).Tally, Math.Round(DrawnChance.MostLikely(distribution).Chance, 9)));
    }

    [Fact]
    public void ScrapesTabCountsTheCardsThatCostZeroAndATieGoesHigher()
    {
        // Draws 1 from one free card and one that isn't: 0 or 1 free, half each: the tie goes to 1.
        var outcome = SimEngine.Run(You(Pile((FreeCard, 1), (Burn, 1))), Playing("Scrape", new DrawnCardAction(Count: 1) { DiscardUnlessFree = true }));
        var (tally, chance) = DrawnChance.MostLikely(DrawnChance.Distribution(outcome)!);
        Assert.Equal(1, tally);
        Assert.Equal(0.5, chance, 9);
    }

    [Fact]
    public void TheTabsChanceIsOfTheOutcomesThatDrew()
    {
        // The draw happened in half the rolls (an eighth drew none that counts, three eighths drew one): the chance is of the draws, not of
        // every outcome.
        var distribution = new SortedDictionary<int, double> { [0] = 0.125, [1] = 0.375 };
        Assert.Equal(0.75, DrawnChance.ChanceOfAny(distribution), 9);
        var (tally, chance) = DrawnChance.MostLikely(distribution);
        Assert.Equal(1, tally);
        Assert.Equal(0.75, chance, 9);
    }

    [Fact]
    public void APlayWithoutSuchADrawHasNoTab()
    {
        var outcome = SimEngine.Run(You(Pile((Skill, 2))), new SimPlay { Name = "Strike", HandCard = 7, HandDelta = -1 });
        Assert.Null(DrawnChance.Distribution(outcome));
    }

    [Fact]
    public void TheOddsTallyFlagsChancesFarFromWhatHappened()
    {
        var fair = new OddsTally();
        for (var i = 0; i < 100; i++) fair.Add(new SimChance(Low: 0.5, High: 0.5, Seen: true), i % 2 == 0);
        Assert.False(fair.Drifted);
        var off = new OddsTally();
        for (var i = 0; i < 100; i++) off.Add(new SimChance(Low: 0.1, High: 0.1, Seen: true), happened: true);
        Assert.True(off.Drifted);
    }
}
