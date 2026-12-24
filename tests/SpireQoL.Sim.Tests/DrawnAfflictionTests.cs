using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The card a draw hook is told of afflicted (decision #891, decompile v0.115.0, beta and main alike): ChainsOfBindingPower.AfterCardDrawn puts Bound on a
/// card its owner draws on their turn while the fight's log has fewer CardAfflictedEntry of theirs with Bound this turn than its amount, unless the card
/// has an affliction (AfflictionModel.CanAfflict). Its ShouldPlay then refuses the card, auto-played, once a Bound card of theirs was played this turn
/// (BeforeCardPlayed). Read from its code (AfflictDrawnCardStep, SimEngine.AfflictDrawnCard).
/// </summary>
public class DrawnAfflictionTests
{
    private static SimPlay CardPlay(SimCard card, int handCard, int target, SimAction body) => new()
    {
        Name = card.Name, IsAttack = card.Type == SimCardType.Attack, TargetId = target, HandCard = handCard, HandDelta = -1,
        Card = new SimCardPlay(card, Who.You, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false), Body = { body },
    };

    private static SimHandCard Strike(int id) => new()
    {
        Id = id, Name = "Strike", IsAttack = true, Cost = 1, LocalCost = 1, Card = new SimCard("Strike", SimCardType.Attack),
        Plays = { CardPlay(new SimCard("Strike", SimCardType.Attack), id, target: 1, Attack(baseDamage: 6) with { TargetId = 1 }) },
    };

    private static SimDrawCard StrikeProfile(bool afflicted = false) => new(afflicted ? "strike|afflicted" : "strike")
    {
        Type = SimCardType.Attack, Pickable = true, Auto = Strike(id: 0), Free = false, LocalCost = 1, Costed = new SimCard("Strike", SimCardType.Attack), Afflicted = afflicted,
    };

    /// <summary>Its question to the fight's log, seeded as the adapter seeds a model's (HistoryLedger.QueriesFor): none given Bound this turn yet.</summary>
    private static readonly HistoryQuery GivenBound = new(HistoryKind.CardAfflicted, HistoryScope.ThisTurn, HistoryWhose.Owner) { Affliction = SimAffliction.Bound };

    private static SimState Board(int chains, params SimDrawGroup[] pile)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } }, History = new[] { GivenBound } };
        state.You.Hp = 50;
        state.You.HandCount = 1;
        var draw = new SimDrawPile();
        foreach (var group in pile) draw.Rest.Add(group);
        state.You.Draw = draw;
        state.You.AutoHand = new();
        if (chains > 0) state.You.Powers = state.You.Powers.With(PowerId.ChainsOfBinding, chains);
        return state;
    }

    /// <summary>A Skill of yours, <paramref name="bound"/> or not, that draws <paramref name="cards"/>.</summary>
    private static SimPlay Draws(int cards, bool bound)
    {
        var card = new SimCard("Backflip", SimCardType.Skill) { Affliction = bound ? SimAffliction.Bound : SimAffliction.None };
        var play = CardPlay(card, handCard: 7, target: Who.None, new CardEventAction(CardEvent.Drawn, Count: cards));
        play.Draws = cards;
        return play;
    }

    private static List<SimState> After(SimState state, SimPlay play)
    {
        SimEngine.ApplyPlayTo(state, play, out var branches, out var truncated);
        Assert.False(truncated);
        return branches;
    }

    private static int BoundIn(SimState state) => state.You.AutoHand!.Count(card => card.Card!.Affliction == SimAffliction.Bound);

    [Theory]
    [InlineData(1, 3, 1)] // its amount a turn, by the fight's log
    [InlineData(2, 3, 2)]
    [InlineData(3, 2, 2)]
    [InlineData(0, 2, 0)] // no Chains of Binding: none
    public void ItsAmountOfCardsDrawnATurnAreBound(int chains, int cards, int bound)
    {
        var after = Assert.Single(After(Board(chains, new SimDrawGroup(StrikeProfile(), Count: 5)), Draws(cards, bound: false)));
        Assert.Null(after.Unmodelled);
        Assert.Equal(cards, after.You.AutoHand!.Count);
        Assert.Equal(bound, BoundIn(after));
        // Its plays are the Bound card's: what a listener's ShouldPlay asks as it's auto-played.
        Assert.All(after.You.AutoHand!, card => Assert.All(card.Plays, play => Assert.Equal(card.Card!.Affliction, play.Card!.Card.Affliction)));
    }

    [Fact]
    public void ACardWithAnAfflictionRefusesItAndDoesntCount()
    {
        // Both cards drawn, one with an affliction already: only the other is Bound, whichever is drawn first, though the amount is 1.
        var pile = new[] { new SimDrawGroup(StrikeProfile(), Count: 1), new SimDrawGroup(StrikeProfile(afflicted: true), Count: 1) };
        var branches = After(Board(chains: 1, pile), Draws(cards: 2, bound: false));
        Assert.All(branches, branch => Assert.Equal(1, BoundIn(branch)));
        Assert.All(branches, branch => Assert.Null(branch.Unmodelled));
    }

    [Theory]
    [InlineData(1, true, 50)] // drawn Bound after a Bound card was played: Simpleton's auto-play of it is refused
    [InlineData(1, false, 44)] // the turn's first Bound card played: it plays
    [InlineData(0, true, 44)]
    public void ABoundCardDrawnIsRefusedOnceABoundCardWasPlayed(int chains, bool boundPlayed, int hp)
    {
        var state = Board(chains, new SimDrawGroup(StrikeProfile(), Count: 1));
        state.You.Simpleton = 1;
        var outcome = SimEngine.Run(state, Draws(cards: 1, boundPlayed));
        Assert.False(outcome.AnyUnmodelled);
        Assert.Equal(hp, outcome.HpAtTurnEndMin(enemyId: 1));
        Assert.Equal(hp, outcome.HpAtTurnEndMax(enemyId: 1));
    }
}
