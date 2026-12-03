using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Pael's Tears read from its code (decision #485), its tab judged on the turn's outcome (decision #483): its BeforeSideTurnEnd keeps whether its owner
/// has energy left as their turn ends, and its AfterSideTurnStart pays 2 energy on it. What your turn's end does after the play counts: a Void drawn
/// then takes energy (the owner's call of 2026-12-02), so a play that leaves you energy can still give the bonus up, by the chance of that draw.
/// </summary>
public class PaelsTearsTests
{
    private static readonly PowerId DrawsAsTheTurnEnds = new(ReadModelsFile.DrawsAsTheTurnEnds.Name);

    /// <summary>You with Pael's Tears and <paramref name="energy"/>, drawing one card as your turn ends from a pile of a Void and a Skill.</summary>
    private static SimState Board(int energy)
    {
        var state = new SimState { TurnNumber = 2, Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        state.You.Energy = energy;
        state.You.HandCount = 3;
        state.You.Relics = state.You.Relics.With(RelicId.PaelsTears, amount: 0, data: 0);
        state.You.Powers = state.You.Powers.With(DrawsAsTheTurnEnds, amount: 1);
        state.You.Cards = state.You.Cards.With(CardId.Void, amount: 1); // its own AfterCardDrawn (read from its code: decision #500)
        state.You.Draw = new SimDrawPile
        {
            Rest = { new SimDrawGroup(new SimDrawCard("void") { Type = SimCardType.Status, Listens = CardId.Void.Name }, Count: 1), new SimDrawGroup(new SimDrawCard("skill") { Type = SimCardType.Skill }, Count: 1) },
        };
        return state;
    }

    private static SimPlay Defend(int cost)
    {
        var play = new SimPlay { Name = "Defend", HandCard = 1, HandDelta = -1, TargetId = Who.None, Body = { new GainBlockAction(Times: 1, Base: 5, SimProps.Move) } };
        play.Card = new SimCardPlay(new SimCard("Defend", SimCardType.Skill) { Energy = cost }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        if (cost > 0) play.Before.Add(new CardEventAction(CardEvent.EnergySpent, cost));
        return play;
    }

    private static SourceTab? TabOf(SimState state, SimPlay play)
    {
        var tabs = new CardTabs { Chances = true };
        tabs.Add(new[] { new TabSource(RelicId.PaelsTears.Name, RelicId.PaelsTears.Name, Who.You, OutcomePass: 1, Shows: TabShows.GivesUp) }, state, SimEngine.Run(state),
            new[] { SimEngine.Run(state, play) });
        return tabs.Tabs.GetValueOrDefault("proc:" + RelicId.PaelsTears.Name);
    }

    [Fact]
    public void AVoidDrawnAfterYourTurnEndsCanTakeYourLastEnergy()
    {
        // 2 energy: ending now leaves 1 after the Void at worst, so the bonus is paid either way. A 1-cost card leaves 1, and the Void drawn as the
        // turn ends (one draw in two) takes it: crossed, at 50%.
        var tab = TabOf(Board(energy: 2), Defend(cost: 1));
        Assert.NotNull(tab);
        Assert.True(tab!.Crossed);
        Assert.Equal("50%", tab.Chance);
        // A free card leaves 2: no draw takes it all.
        Assert.Null(TabOf(Board(energy: 2), Defend(cost: 0)));
    }

    [Fact]
    public void ItIsTheTurnsEndThatPaysIt()
    {
        // Ending now with 1 energy pays it unless the Void comes: paid in half the outcomes.
        Assert.False(SimEngine.Run(Board(energy: 1)).PaidInEvery(RelicId.PaelsTears.Name, owner: null));
        Assert.True(SimEngine.Run(Board(energy: 1)).PaidInSome(RelicId.PaelsTears.Name, owner: null));
        // A 1-cost card leaves none: never paid, half the outcomes given up against ending now (decision #522: crossed, at the 50% it lowers it by).
        var tab = TabOf(Board(energy: 1), Defend(cost: 1));
        Assert.NotNull(tab);
        Assert.True(tab!.Crossed);
        Assert.Equal("50%", tab.Chance);
        // A free card leaves the chance as it was: nothing given up (its row shows no bonus set up).
        Assert.Null(TabOf(Board(energy: 1), Defend(cost: 0)));
    }
}
