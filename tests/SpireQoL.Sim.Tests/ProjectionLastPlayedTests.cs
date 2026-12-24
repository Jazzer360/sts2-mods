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

    private static SimReplay Of(SimHandCard card) => new(card, Unknown: null);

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
        Assert.Contains("asks the cards in your hand or piles", Reads(Board(Of(Card("Headbutt", aimed: true, new TakeFromHandAction(HandTakeWay.Each))))));
        Assert.StartsWith(SimEngine.ReplayTargetUnbuilt, Reads(Board(Of(Card("Neutralize", aimed: true, Weak())), enemies: 3)));
        var unread = Board(SimReplay.None);
        unread.You.LastPlays = null;
        Assert.StartsWith(SimEngine.ReplayNotRead, Reads(unread));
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
