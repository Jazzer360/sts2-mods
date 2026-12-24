using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A copy of the last Attack a player played this turn, replayed as their next one starts, in the Intent Forecast's projection (decision #910: History Course's
/// AfterAutoPrePlayPhaseEntered, CardCmd.AutoPlay(CardPlaysFinished.LastOrDefault(...).CardPlay.Card.CreateDupe(player), null)). Told by the Weak it puts on an
/// enemy: its 8 reads 6 on the turn the copy was played before (Weak goes as the enemies' turn ends), and 8 again after.
/// </summary>
public class ProjectionLastPlayedTests
{
    private const int One = 0;
    private const int Two = 1;

    private static readonly HistoryQuery Asked = ((ReadModel)SimModels.Get("HistoryCourse")!).ReplaysLastPlayed.Single();

    /// <summary>An Attack aimed at an enemy (or none), as the adapter builds a copy of one: a play at each enemy it can hit.</summary>
    private static SimHandCard Card(string name, bool aimed, params SimAction[] body) => new()
    {
        Name = name, IsAttack = true, Plays = (aimed ? new[] { One, Two } : new[] { Who.None }).Select(target => Copy(name, target, body)).ToList(),
    };

    private static SimPlay Copy(string name, int target, SimAction[] body)
    {
        var card = new SimCard(name, SimCardType.Attack) { Dupe = true };
        return new SimPlay { Name = name, TargetId = target, IsAttack = true, AutoPlay = true, HandDelta = 0, Body = body.ToList(), Card = new SimCardPlay(card, Who.You, target, PlayIndex: 0, PlayCount: 1, AutoPlay: true) };
    }

    private static SimAction Weak(ApplyPowerAction.Where to = ApplyPowerAction.Where.Target) => new ApplyPowerAction(PowerId.Weak, Amount: 1) { To = to, Debuff = true };

    private static SimState Board(SimReplay replay, int enemies = 1)
    {
        var state = new SimState { TurnNumber = 3, RoundNumber = 3, History = new[] { Asked } };
        state.You.Hp = state.You.MaxHp = 80;
        state.You.Relics = RelicSet.Empty.With(RelicId.HistoryCourse, amount: 1);
        state.You.LastPlays = new[] { new SimLastPlay(Asked, ThisTurn: replay, LastTurn: SimReplay.None) };
        for (var id = 0; id < enemies; id++) state.Enemies.Add(new SimEnemy { Id = id, Name = $"E{id}", Hp = 60, MaxHp = 60 });
        return state;
    }

    /// <summary>The card's replay, what it leaves out told to no listener that matters (its card moves' hooks, SimReplay.LeftOutTells).</summary>
    private static SimReplay Of(SimHandCard card) => new(card, Unknown: null) { LeftOutTells = new[] { "AfterCardChangedPiles", "AfterCardExhausted" }, NotIntoTheDeck = true };

    /// <summary>An attack whose damage counts something a turn's start doesn't follow (your discard pile, Ashen Strike's exhaust pile's).</summary>
    private static AttackAction CountsAPile(int hits = 1) => new(hits, SimPlay.Target.Single,
        new DamageSpec(Base: 6, SimProps.Move) { Multiplied = new SimMultiplier(new CountCondition(SimCounted.ExhaustPile, SimCompare.Equal, Than: 0), Per: 3) });

    private static SimAction When(SimCondition condition, params SimAction[] then) => new WhenAction(condition, then);

    /// <summary>A board where a card auto-played as your turn ends (Stampede) comes from your hand, each Attack there with how it would be replayed.</summary>
    private static SimState Stampeding(SimReplay before, params (SimHandCard Copy, bool Read, int Grows)[] hand)
    {
        var state = Board(before);
        state.You.Stampede = 1;
        state.You.AutoHand = new();
        var ahead = new List<SimReplayAhead>();
        foreach (var (copy, read, grows) in hand)
        {
            var id = 11 + state.You.AutoHand.Count;
            var card = new SimCard(copy.Name, SimCardType.Attack) { HandId = id, Grows = grows };
            var play = new SimPlay
            {
                Name = copy.Name, TargetId = One, IsAttack = true, AutoPlay = true, HandCard = id, Body = { Attack(baseDamage: 6) },
                Card = new SimCardPlay(card, Who.You, One, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
            };
            var held = new SimHandCard { Id = id, Name = copy.Name, IsAttack = true, Cost = 1, Card = card, Plays = { play } };
            state.You.AutoHand.Add(held);
            if (read) ahead.Add(new SimReplayAhead(held, Of(copy)));
        }
        state.You.HandCount = hand.Length;
        state.You.ReplaysAhead = ahead;
        return state;
    }

    /// <summary>What the first enemy's 8 reads as each of your next two turns starts, or why it isn't known.</summary>
    private static string Reads(SimState state)
    {
        var jab = new ProjectedMove("JAB") { Intent = new[] { new IntentHit(Base: 8) }, Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) }, OnlyAttacks = true };
        var turns = Enumerable.Range(0, 2).Select(_ => state.Enemies.Select(enemy => new ProjectedChoice(enemy.Id, new[] { (jab, 1.0) })).ToArray()).ToArray();
        var projection = SimEngine.Project(state, turns);
        return string.Join(", ", Enumerable.Range(0, 2).Select(turn => projection.Of(turn, One, "JAB")).Select(hits => hits == null ? "none" :
            hits.Unknown ?? string.Join("+", hits.AtYourTurnStart!) + (hits.Uncertain != null ? " (certain only)" : "")));
    }

    [Fact]
    public void ItsQuestionIsReadFromTheRelicsCode() =>
        Assert.Equal(new HistoryQuery(HistoryKind.CardPlayFinished, HistoryScope.LastPlayerTurn, HistoryWhose.Owner) { CardType = SimCardType.Attack, Details = HistoryDetail.NotACopy }, Asked);

    [Fact]
    public void ACopyOfTheLastAttackPlaysAsYourNextTurnStarts()
    {
        Assert.Equal("8, 8", Reads(Board(SimReplay.None)));
        Assert.Equal("6, 8", Reads(Board(Of(Card("Neutralize", aimed: true, Attack(baseDamage: 3), Weak())))));
        // What was played on the turn before this one was replayed as this one started: it isn't again.
        var before = Board(SimReplay.None);
        before.You.LastPlays = new[] { new SimLastPlay(Asked, ThisTurn: SimReplay.None, LastTurn: Of(Card("Neutralize", aimed: true, Weak()))) };
        Assert.Equal("8, 8", Reads(before));
    }

    [Fact]
    public void AimedAtOneEnemyOfTwoItsTargetIsARoll()
    {
        // CardCmd.AutoPlay with no target: a random hittable enemy, so only what every outcome shares counts (decision #308).
        Assert.Equal("8 (certain only), 8 (certain only)", Reads(Board(Of(Card("Neutralize", aimed: true, Weak())), enemies: 2)));
        Assert.Equal("6, 8", Reads(Board(Of(Card("Cleave", aimed: false, Weak(ApplyPowerAction.Where.AllEnemies))), enemies: 2)));
    }

    [Fact]
    public void OneThatCantBeReadOrRunThereLeavesTheTurnUnknown()
    {
        Assert.StartsWith("Whirlwind costs X", Reads(Board(new SimReplay(Card: null, "Whirlwind costs X"))));
        Assert.Contains("asks the cards in your hand or piles", Reads(Board(Of(Card("FiendFire", aimed: true, new TakeFromHandAction(HandTakeWay.Each) { Event = CardEvent.Exhausted })))));
        Assert.StartsWith(SimEngine.ReplayTargetUnbuilt, Reads(Board(Of(Card("Neutralize", aimed: true, Weak())), enemies: 3)));
        var unread = Board(SimReplay.None);
        unread.You.LastPlays = null;
        Assert.StartsWith(SimEngine.ReplayNotRead, Reads(unread));
    }

    [Fact]
    public void WhatOnlyMovesCardsIsLeftOutUnlessAListenerOnTheBoardHearsIt()
    {
        // Headbutt's card from the discard pile onto the draw pile, Photon Cut's from the hand: neither pile is followed there (decision #308).
        var headbutt = Of(Card("Headbutt", aimed: true, Weak(), new PickDiscardOntoDrawTopAction(), new TakeFromHandAction(HandTakeWay.Pick)));
        Assert.Equal("6, 8", Reads(Board(headbutt)));
        // Charon's Ashes hits every enemy as a card is exhausted: a hook the card's commands tell.
        var ashes = Board(headbutt);
        ashes.You.Relics = ashes.You.Relics.With(RelicId.CharonsAshes, amount: 1);
        Assert.Contains("CharonsAshes hears AfterCardExhausted", Reads(ashes));
        // What its commands tell wasn't read.
        Assert.Contains("isn't read", Reads(Board(headbutt with { LeftOutTells = null })));
        // A discard may play a Sly card, an exhaust the card's own effect: not left out.
        Assert.Contains("asks the cards", Reads(Board(Of(Card("DaggerThrow", aimed: true, new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Discarded })))));
    }

    [Fact]
    public void ATestNotKnownThereGoesBothWays()
    {
        // Feed's Max HP on a kill: whether it kills isn't known, and nothing followed changes either way.
        Assert.Equal("6, 8", Reads(Board(Of(Card("Feed", aimed: true, Attack(baseDamage: 10), Weak(), When(new AttackKilledCondition(), new GainMaxHpAction(Amount: 3)))))));
        // Weak on that same test: one way gives it, the other doesn't.
        Assert.Contains("asks numbers worked out as the board was read", Reads(Board(Of(Card("Bully", aimed: true, Attack(baseDamage: 10), When(new AttackKilledCondition(), Weak()))))));
    }

    [Fact]
    public void ANumberNotKnownThereIsFollowedWhereItChangesNothing()
    {
        var strike = Of(Card("AshenStrike", aimed: true, CountsAPile(), Weak()));
        Assert.Equal("6, 8", Reads(Board(strike)));
        // Whether it hits at all: Curl Up is gone after the first hit's card, and there may be none.
        var whirlwind = Of(Card("Whirlwind", aimed: true, Attack(baseDamage: 5, hits: 3))) with { NumbersUnknown = true };
        Assert.Equal("8, 8", Reads(Board(whirlwind)));
        var curled = Board(whirlwind);
        curled.Enemies[0].Powers = PowerSet.Empty.With(PowerId.CurlUp, amount: 5);
        Assert.Contains("asks numbers worked out as the board was read", Reads(curled));
        // A power it gives beside hits that aren't known may be of that number too.
        Assert.Contains("asks numbers", Reads(Board(Of(Card("Malaise", aimed: true, Attack(baseDamage: 5), Weak())) with { NumbersUnknown = true })));
    }

    [Fact]
    public void AStepTheBoardDecidedATurnEarlierIsUnknown() =>
        Assert.Contains("asks numbers worked out as the board was read", Reads(Board(Of(Card("Decided", aimed: true, new FirstPlayOnly(new[] { Weak() }) { LaterPlays = new SimAction[] { new NotModelledAction("later") } })))));

    [Fact]
    public void ItsOrbsAreChanneledAsYourOrbsStandThen()
    {
        var state = Board(Of(Card("ColdSnap", aimed: true, Attack(baseDamage: 6), Weak(), new OrbAction(OrbAction.Op.Channel) { Orb = OrbKind.Frost })));
        state.You.OrbCapacity = 3;
        Assert.Equal("6, 8", Reads(state));
        // Where a roll earlier in the projection left the orbs apart, which ones it finds isn't known; a card that asks none of them plays all the same.
        state.You.OrbsOrArrowsApart = true;
        Assert.Contains("asks orbs or arrows a roll decided", Reads(state));
        var plain = Board(Of(Card("Neutralize", aimed: true, Weak())));
        plain.You.OrbsOrArrowsApart = true;
        Assert.Equal("6, 8", Reads(plain));
    }

    [Fact]
    public void AnAttackAutoPlayedFromYourHandIsReplayedAsReadThere()
    {
        var none = SimReplay.None;
        var weak = Card("Neutralize", aimed: true, Weak());
        var plain = Card("StrikeIronclad", aimed: true, Attack(baseDamage: 6));
        Assert.Equal("6, 8", Reads(Stampeding(none, (weak, Read: true, Grows: 0))));
        // It takes the place of the one you played.
        Assert.Equal("8, 8", Reads(Stampeding(Of(weak), (plain, Read: true, Grows: 0))));
        // One of two copies: either is the same card. One of two cards: a roll.
        Assert.Equal("6, 8", Reads(Stampeding(none, (weak, Read: true, Grows: 0), (weak, Read: true, Grows: 0))));
        Assert.StartsWith(SimEngine.ReplayApart, Reads(Stampeding(none, (weak, Read: true, Grows: 0), (plain, Read: true, Grows: 0))));
        // Not read, or changed by its own play (Rampage's damage).
        Assert.StartsWith(SimEngine.ReplaysAnAutoPlay, Reads(Stampeding(none, (weak, Read: false, Grows: 0))));
        Assert.StartsWith(SimEngine.ReplaysAnAutoPlay, Reads(Stampeding(none, (weak, Read: true, Grows: 5))));
    }

    [Fact]
    public void WhatItDrawsIsLeftOutAsTheTurnsOwnDraw() =>
        Assert.Equal("6, 8", Reads(Board(Of(Card("PommelStrike", aimed: true, Weak(), new CardEventAction(CardEvent.Drawn, Count: 1))))));

    [Fact]
    public void AnUnplayableOnePlaysNothing()
    {
        Assert.Equal("8, 8", Reads(Board(Of(new SimHandCard { Name = "Unplayable", IsAttack = true }))));
    }

    [Fact]
    public void AnExtraTurnReplaysItAndTheTurnAfterDoesnt()
    {
        // The extra turn is your next one, its copy played before the enemies act: its Weak is gone by your turn after.
        var state = Board(Of(Card("Neutralize", aimed: true, Weak())));
        state.You.Powers = PowerSet.Empty.With(PowerId.ExtraTurn, amount: 1);
        Assert.Equal("8, 8", Reads(state));
    }

    [Fact]
    public void AnAttackAutoPlayedAsYourTurnEndsIsTheOneItReplays()
    {
        // StampedePower.AfterAutoPostPlayPhaseEntered plays an Attack from your hand after yours: that's the last one, whose copy's play wasn't read.
        var state = Board(Of(Card("Neutralize", aimed: true, Weak())));
        state.You.Stampede = 1;
        var strike = new SimCard("StrikeIronclad", SimCardType.Attack);
        state.You.AutoHand = new()
        {
            new SimHandCard { Id = 11, Name = "StrikeIronclad", IsAttack = true, Cost = 1, Card = strike,
                Plays = { new SimPlay { Name = "StrikeIronclad", TargetId = One, IsAttack = true, AutoPlay = true, HandCard = 11, Body = { Attack(baseDamage: 6) }, Card = new SimCardPlay(strike, Who.You, One, PlayIndex: 0, PlayCount: 1, AutoPlay: true) } } },
        };
        state.You.HandCount = 1;
        Assert.StartsWith(SimEngine.ReplaysAnAutoPlay, Reads(state));
    }
}
