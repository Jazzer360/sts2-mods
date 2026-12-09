using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A made card's event carries the card (Hook.AfterCardGeneratedForCombat's card: its class and type), however it's made: a hook tests the
/// card's facts (its id, its type), never a kind of event for one card. All Is Well asks `card is Sadness`, Smokestack `card.Type == Status`.
/// </summary>
public class MadeCardEventTests
{
    private static readonly SimCard Sadness = new(CardId.Sadness.Name, SimCardType.Status);
    private static readonly SimCard Dazed = new(CardId.Dazed.Name, SimCardType.Status);
    private static readonly SimCard Shiv = new(CardId.Shiv.Name, SimCardType.Attack);

    private static SimState State()
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 100) } };
        state.You.HandCount = 2;
        return state;
    }

    private static SimState Power(SimState state, PowerId power, int amount)
    {
        state.You.Powers = state.You.Powers.With(power, amount);
        return state;
    }

    private static SimState After(SimState state, params SimAction[] body) =>
        Assert.Single(ScriptBuilder.After(state, Play(Card("Maker", SimCardType.Skill), target: Who.None, plays: 1, body)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMadeCardIsHeardByItsIdAndType(bool joinsHand)
    {
        // Made into your hand (one at a time, each taking a slot) or anywhere else: the hooks hear the card either way.
        var state = Power(Power(Power(State(), PowerId.AllIsWell, amount: 4), PowerId.Smokestack, amount: 3), PowerId.PillarOfCreation, amount: 2);
        var after = After(state,
            new CardEventAction(CardEvent.Generated, Count: 1) { Card = Sadness, JoinsHand = joinsHand, Indirect = true },
            new CardEventAction(CardEvent.Generated, Count: 1) { Card = Dazed, JoinsHand = joinsHand, Indirect = true },
            new CardEventAction(CardEvent.Generated, Count: 1) { Card = Shiv, JoinsHand = joinsHand, Indirect = true });
        Assert.Equal(3 * 2 + 4, after.You.Block); // Pillar of Creation on each, All Is Well on the Sadness
        Assert.Equal(94, after.Enemy(id: 0)!.Hp);  // Smokestack on the Dazed and the Sadness: both Statuses (Sadness: base(-1, CardType.Status, ...))
        Assert.Equal(3, after.PlayEvents[CardEvent.Generated]);
    }

    private static readonly SimCardPool Colorless = new(new[] { new SimPoolCard("Finesse", SimCardType.Skill, Array.Empty<SimCardTag>()), new SimPoolCard("Panache", SimCardType.Power, Array.Empty<SimCardTag>()) });
    private static readonly SimCardPool Statuses = new(new[] { new SimPoolCard(CardId.Dazed.Name, SimCardType.Status, Array.Empty<SimCardTag>()), new SimPoolCard(CardId.Sadness.Name, SimCardType.Status, Array.Empty<SimCardTag>()) });
    private static readonly SimCardPool OnlySadness = new(new[] { new SimPoolCard(CardId.Sadness.Name, SimCardType.Status, Array.Empty<SimCardTag>()) });
    private static readonly SimCardPool DazedAndSkills = new(Statuses.Cards.Take(1).Concat(Colorless.Cards).ToList());

    private static SimState MadeFrom(SimCardPool? pool) =>
        Assert.Single(ScriptBuilder.After(Power(Power(State(), PowerId.AllIsWell, amount: 4), PowerId.Smokestack, amount: 3),
            Play(Card("Status maker", SimCardType.Status), target: Who.None, plays: 1, new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, Pool = pool })));

    [Fact]
    public void AMadeCardOfAClassTheCodeDoesntNameIsWhatEveryCardOfItsPoolIs()
    {
        // Decision #685: a card made by a roll (no class read) is never the played card. Its pool settles what every card of it answers: a colorless roll is
        // neither a Sadness (All Is Well) nor a Status (Smokestack), whatever was played; a roll of Statuses is a Status, a Sadness only where every card is one.
        var colorless = MadeFrom(Colorless);
        Assert.Null(colorless.Unmodelled);
        Assert.Equal(0, colorless.You.Block);
        Assert.Equal(100, colorless.Enemy(id: 0)!.Hp);
        var statuses = MadeFrom(Statuses);
        Assert.Equal(97, statuses.Enemy(id: 0)!.Hp);
        Assert.NotNull(statuses.Unmodelled); // Dazed or Sadness: All Is Well's question isn't settled
        var sadness = MadeFrom(OnlySadness);
        Assert.Null(sadness.Unmodelled);
        Assert.Equal(4, sadness.You.Block);
        Assert.Equal(97, sadness.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void AMadeCardWhosePoolDiffersOrIsntReadIsUnknown()
    {
        // A pool of a Dazed and Skills can't say whether Smokestack hits (All Is Well: no Sadness there, settled); no pool read can't say either (it was
        // silently "not a Status").
        var mixed = MadeFrom(DazedAndSkills);
        Assert.Equal(ReadModel.MadeTypeUnread, mixed.Unmodelled);
        Assert.NotNull(MadeFrom(pool: null).Unmodelled);
    }
}
