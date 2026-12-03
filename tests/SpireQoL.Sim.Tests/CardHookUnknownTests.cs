using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card's own hook the engine doesn't run, neither reviewed, is unknown where it acts (decision #515), on the game's classes as read (read-models.json):
/// Midnight's AfterCardExhausted changes only card costs, so a cost read after an exhaust is unknown (SimState.CostsUnknown, with why); Kingly Punch's
/// AfterCardDrawn changes only its own values, so an auto-play from the hand after a draw is (SimState.AutoPlaysUnknown); Normality's ShouldPlay doesn't
/// read, so an auto-play's ask is (HookUnknown). Where it doesn't act, nothing changes.
/// </summary>
public class CardHookUnknownTests
{
    private static SimHandCard Card(int id, string name, SimCardType type, int cost)
    {
        var attack = type == SimCardType.Attack;
        var play = new SimPlay { Name = name, IsAttack = attack, HandCard = id, HandDelta = -1, TargetId = attack ? 0 : Who.None };
        play.Card = new SimCardPlay(new SimCard(name, type), Who.You, Target: play.TargetId, PlayIndex: 0, PlayCount: 1, AutoPlay: true);
        if (attack) { play.HitTarget = SimPlay.Target.Single; play.HitDamage[0] = 6; play.Hits = 1; }
        else { play.BlockAmount = 5; play.BlockGains = 1; }
        return new SimHandCard { Id = id, Name = name, IsAttack = attack, Cost = cost, LocalCost = cost, Card = new SimCard(name, type), Plays = { play } };
    }

    /// <summary>You, with a card of <paramref name="card"/>'s class in your piles when given, an enemy, and two cards in hand at 1 and 2 energy.</summary>
    private static SimState Board(CardId? card)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50, Hits = new() { 6 } } } };
        state.You.Hp = 40;
        state.You.HandCount = 4;
        if (card is { } listening) state.You.Cards = state.You.Cards.With(listening, amount: 1);
        state.You.AutoHand = new() { Card(id: 11, "Strike", SimCardType.Attack, cost: 1), Card(id: 12, "Defend", SimCardType.Skill, cost: 2) };
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 2) } };
        return state;
    }

    private static SimPlay Event(CardEvent cardEvent) =>
        new() { Name = cardEvent.ToString(), HandCard = 7, HandDelta = 0, Draws = cardEvent == CardEvent.Drawn ? 1 : 0, Body = { new CardEventAction(cardEvent, Count: 1) } };

    /// <summary>The play's branches as it ends.</summary>
    private static List<SimState> Played(SimState state, SimPlay play)
    {
        SimEngine.RunScriptTo(state, SimScript.Of(play), out var branches, out _);
        return branches;
    }

    [Fact]
    public void MidnightsCostAfterAnExhaustLeavesACostReadUnknown()
    {
        Assert.IsType<ReadModel>(SimModels.Get(CardId.Midnight.Name));
        var exhausted = Assert.Single(Played(Board(CardId.Midnight), Event(CardEvent.Exhausted)));
        Assert.Contains("Midnight's AfterCardExhausted isn't followed", exhausted.CostsUnknown);
        // A cost read after it is unknown (Simpleton's pick, Mummified Hand's: SimEngine.HandCost).
        Assert.Null(SimEngine.HandCost(exhausted, Who.You, exhausted.You.AutoHand![0]));
        // Not where it doesn't act (a discard), nor without it in your piles.
        Assert.Null(Assert.Single(Played(Board(CardId.Midnight), Event(CardEvent.Discarded))).CostsUnknown);
        Assert.Null(Assert.Single(Played(Board(card: null), Event(CardEvent.Exhausted))).CostsUnknown);
        Assert.Equal(1, SimEngine.HandCost(Assert.Single(Played(Board(card: null), Event(CardEvent.Exhausted))), Who.You, exhausted.You.AutoHand![0]));
    }

    [Fact]
    public void KinglyPunchsDamageAfterADrawLeavesAnAutoPlayUnknown()
    {
        Assert.IsType<ReadModel>(SimModels.Get(CardId.KinglyPunch.Name));
        Assert.All(Played(Board(CardId.KinglyPunch), Event(CardEvent.Drawn)), branch => Assert.True(branch.AutoPlaysUnknown));
        Assert.All(Played(Board(card: null), Event(CardEvent.Drawn)), branch => Assert.False(branch.AutoPlaysUnknown));
        // An auto-play from your hand after it is unknown.
        var state = Board(CardId.KinglyPunch);
        state.You.Stampede = 1;
        Assert.True(SimEngine.Run(state, Event(CardEvent.Drawn)).AnyUnmodelled);
    }

    [Fact]
    public void NormalitysAnswerToAnAutoPlayIsUnknown()
    {
        Assert.IsType<ReadModel>(SimModels.Get(CardId.Normality.Name));
        var state = Board(CardId.Normality);
        Assert.False(SimEngine.Run(state).AnyUnmodelled);
        state.You.Stampede = 1;
        Assert.Contains(SimEngine.Run(state).Branches, branch => branch.Unmodelled?.Contains("Normality's ShouldPlay isn't followed", StringComparison.Ordinal) == true);
        var plain = Board(card: null);
        plain.You.Stampede = 1;
        Assert.False(SimEngine.Run(plain).AnyUnmodelled);
    }

    [Fact]
    public void CostsLeftUnknownPartWayKeepABranchApart()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        var other = state.Clone();
        other.CostsUnknown = "a cost the simulation doesn't follow";
        Assert.NotEqual(state.Key(), other.Key());
    }
}
