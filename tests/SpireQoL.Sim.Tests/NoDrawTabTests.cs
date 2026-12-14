using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// No Draw's tab, from its read model's log (decision #710): NoDrawPower.ShouldDraw stops its owner's draws but the hand draw and flashes as it does
/// (SimEngine.DrawPrevented logs it), so its read model has a trigger tab (HookReader.TabOf), and CardTabs.FromLog shows it as the hand-built tab
/// showed it (CardPredictions, gone): plain, no number, no chance, on a card whose every outcome at some aim had a draw stopped.
/// </summary>
public class NoDrawTabTests
{
    private static SimState Board(bool noDraw, bool fiddle = false)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 40, Hits = new() { 6 } } } };
        state.You.Hp = 50;
        state.You.MaxHp = 50;
        state.You.HandCount = 3;
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 6) } };
        if (noDraw) state.You.Powers = state.You.Powers.With(PowerId.NoDraw, amount: 1);
        if (fiddle) state.You.Relics = state.You.Relics.With(RelicId.Fiddle, amount: 0);
        return state;
    }

    /// <summary>A card drawing <paramref name="cards"/> (Battle Trance's 3; Defend's none), played from your hand.</summary>
    private static SimPlay Card(string name, int cards) => new()
    {
        Name = name, TargetId = Who.None, HandCard = 7, HandDelta = -1 + cards, Draws = cards,
        Card = new SimCardPlay(new SimCard(name, SimCardType.Skill), Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = { new CardEventAction(CardEvent.Drawn, cards) },
    };

    private static CardTabs Tabs(SimState state, SimPlay play, string source)
    {
        var tabs = new CardTabs { Chances = true, ProcNumbers = true };
        tabs.Add(new[] { new TabSource(source, source, Owner: null, OutcomePass: 2) }, state, SimEngine.Run(state), new[] { SimEngine.Run(state, play) });
        return tabs;
    }

    [Fact]
    public void BattleTranceUnderNoDrawShowsItsTabPlain()
    {
        Assert.Equal(TabKind.Trigger, SimModels.Get(PowerId.NoDraw.Name)?.Tab);
        var tab = Assert.Single(Tabs(Board(noDraw: true), Card("BattleTrance", cards: 3), PowerId.NoDraw.Name).Tabs).Value;
        Assert.Equal("proc:" + PowerId.NoDraw.Name, tab.Key);
        Assert.False(tab.Crossed);
        Assert.Null(tab.Number);
        Assert.Null(tab.Chance);
        Assert.False(tab.Aimed);
        // A card that draws nothing has nothing to stop; without No Draw, nothing stops the draws.
        Assert.Empty(Tabs(Board(noDraw: true), Card("Defend", cards: 0), PowerId.NoDraw.Name).Tabs);
        Assert.Empty(Tabs(Board(noDraw: false), Card("BattleTrance", cards: 3), PowerId.NoDraw.Name).Tabs);
    }

    [Fact]
    public void UnceasingTopsDrawAsAPlayEmptiesYourHandIsStoppedByNoDraw()
    {
        // Issues #630 to #632 (Slice, the last card in your hand, with Bullet Time's No Draw on: "draws: predicted 1, actual 0"): Unceasing Top's
        // draw (its AfterHandEmptied, CombatManager.CheckForEmptyHand once the card has resolved) goes through CardPileCmd.Draw, whose Hook.ShouldDraw
        // No Draw answers no (decision #702): nothing drawn, No Draw flashing, its tab on the card.
        var state = Board(noDraw: true);
        state.You.HandCount = 1;
        state.You.Relics = state.You.Relics.With(RelicId.UnceasingTop, amount: 0);
        var slice = Card("Slice", cards: 0);
        var played = SimEngine.Run(state, slice);
        Assert.All(played.Branches, after =>
        {
            Assert.True(after.Fired.Has(RelicId.UnceasingTop.Name));
            Assert.True(after.Flashed.Has(PowerId.NoDraw.Name));
            Assert.Equal(0, after.You.Drawn);
        });
        Assert.Equal("proc:" + PowerId.NoDraw.Name, Assert.Single(Tabs(state, slice, PowerId.NoDraw.Name).Tabs).Value.Key);
    }

    [Fact]
    public void FiddleStoppingTheDrawsGivesNoTab()
    {
        // Fiddle stops its owner's draws during their turn too, but flashes only as the game tells it it stopped one (AfterPreventingDraw): no tab, as
        // before (decision #710: whether it should have one is the owner's call).
        Assert.Null(SimModels.Get(RelicId.Fiddle.Name)?.Tab);
        Assert.Empty(Tabs(Board(noDraw: false, fiddle: true), Card("BattleTrance", cards: 3), RelicId.Fiddle.Name).Tabs);
    }
}
