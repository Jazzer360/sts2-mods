using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Toasty Mittens as its owner's turn starts (decision #866; decompile v0.115.0, main the same): ToastyMittens.AfterPlayerTurnStart returns for another
/// player's turn, then its owner picks a card of their hand and exhausts it (CardSelectCmd.FromHand, CardCmd.Exhaust), then gains 1 Strength
/// (PowerCmd.Apply&lt;StrengthPower&gt;(player.Creature, 1, player.Creature)). Only a projection runs it (the players' next turn's start), and a projection
/// leaves the hand out (decision #306): the pick is gone past, and the Strength lands.
/// </summary>
public class ToastyMittensTests
{
    private static ReadModel Model() => Assert.IsType<ReadModel>(SimModels.Get(RelicId.ToastyMittens.Name));

    private static SimState Board()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 40 } } };
        state.You.Hp = 60;
        state.You.Relics = state.You.Relics.With(RelicId.ToastyMittens, 0);
        state.Teammates.Add(new SimPlayer { Hp = 50 });
        return state;
    }

    [Fact]
    public void ItsOwnersTurnStartingGivesThemAStrengthPastThePick()
    {
        var after = Assert.Single(Model().AfterPlayerTurnStart(Board(), owner: Who.You, player: Who.You));
        Assert.Null(after.Unmodelled);
        Assert.Equal(1, SimEngine.PowerOn(after, Who.You, PowerId.Strength));
    }

    [Fact]
    public void ItStacksOnStrengthAlreadyThere()
    {
        var state = Board();
        state.You.Powers = PowerSet.Empty.With(PowerId.Strength, amount: 2);
        var after = Assert.Single(Model().AfterPlayerTurnStart(state, owner: Who.You, player: Who.You));
        Assert.Equal(3, SimEngine.PowerOn(after, Who.You, PowerId.Strength));
    }

    [Fact]
    public void ATeammatesTurnStartingDoesNothing()
    {
        var after = Assert.Single(Model().AfterPlayerTurnStart(Board(), owner: Who.You, player: Who.Teammate(teammateIndex: 0)));
        Assert.Null(after.Unmodelled);
        Assert.Equal(0, SimEngine.PowerOn(after, Who.You, PowerId.Strength));
        Assert.Equal(0, SimEngine.PowerOn(after, Who.Teammate(teammateIndex: 0), PowerId.Strength));
    }
}
