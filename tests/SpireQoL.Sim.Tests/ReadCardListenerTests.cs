using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card read from its code (decision #500: ModelKind.Card) is a listener from its owner's piles, one per class (SimPlayer.Cards), after their powers
/// and relics, as CombatState.IterateHookListeners lists every card: its `card == this` the card drawn being of its class and its owner's
/// (HookFact.EventIsThisCard, the drawn profile's SimDrawCard.Listens), its PlayerCmd.LoseEnergy its owner's energy, never below 0. Held on a card of
/// the tests' own (ReadModelsFile.LosesOnDraw: 2 energy as it's drawn).
/// </summary>
public class ReadCardListenerTests
{
    private static readonly CardId LosesOnDraw = new(ReadModelsFile.LosesOnDraw.Name);
    private static readonly SimDrawCard Itself = new("loses") { Listens = ReadModelsFile.LosesOnDraw.Name };
    private static readonly SimDrawCard Other = new("plain");

    /// <summary>You with <paramref name="energy"/>, the card in your piles, drawing from one of it and one other card.</summary>
    private static SimState Board(int energy)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 50 } } };
        state.You.Energy = energy;
        state.You.HandCount = 3;
        state.You.Cards = state.You.Cards.With(LosesOnDraw, amount: 1);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(Itself, Count: 1), new SimDrawGroup(Other, Count: 1) } };
        return state;
    }

    private static SimPlay DrawOne(int owner = Who.You) =>
        new() { Name = "Draw1", HandCard = 7, HandDelta = 0, Draws = 1, Body = { new CardEventAction(CardEvent.Drawn, Count: 1) { Player = owner } } };

    [Fact]
    public void ItListensAsACardAfterItsOwnersPowersAndRelics()
    {
        var state = Board(energy: 3);
        state.You.Powers = PowerSet.Empty.With(PowerId.Automation, amount: 1, data: 5);
        state.You.Relics = RelicSet.Empty.With(RelicId.PenNib, amount: 3);
        Assert.IsType<ReadModel>(SimModels.Get(LosesOnDraw.Name));
        Assert.True(SimModels.Get(LosesOnDraw.Name)!.ListensAsACard);
        Assert.Equal(new[] { (ListenerKind.Power, PowerId.Automation.Name, Who.You), (ListenerKind.Relic, RelicId.PenNib.Name, Who.You), (ListenerKind.Card, LosesOnDraw.Name, Who.You) },
            SimEngine.ListenerOrder(state));
        // Named as a power, it isn't that card: a card's model listens only from the piles.
        state.You.Cards = CardSet.Empty;
        state.You.Relics = RelicSet.Empty;
        state.You.Powers = PowerSet.Empty.With(new PowerId(LosesOnDraw.Name), amount: 1);
        Assert.Empty(SimEngine.ListenerOrder(state));
    }

    [Fact]
    public void DrawingItTakesItsEnergyAndDrawingAnotherCardDoesnt()
    {
        var outcome = SimEngine.Run(Board(energy: 3), DrawOne());
        Assert.Equal(0.5, outcome.Branches.Where(branch => branch.You.Energy == 1).Sum(branch => branch.Weight), precision: 9);
        Assert.Equal(0.5, outcome.Branches.Where(branch => branch.You.Energy == 3).Sum(branch => branch.Weight), precision: 9);
    }

    [Fact]
    public void ItNeverTakesEnergyBelowZero()
    {
        var outcome = SimEngine.Run(Board(energy: 1), DrawOne());
        Assert.All(outcome.Branches, branch => Assert.InRange(branch.You.Energy, 0, 1));
        Assert.Equal(0.5, outcome.Branches.Where(branch => branch.You.Energy == 0).Sum(branch => branch.Weight), precision: 9);
    }

    [Fact]
    public void ACardOfItsClassAnotherPlayerDrawsIsntThisOne()
    {
        // Your copy's `card == this` doesn't hold for a card a teammate draws: theirs is in their piles, so only their copy's hook is about it.
        var state = Board(energy: 3);
        state.Teammates.Add(new SimPlayer { Hp = 30, Energy = 2, HandCount = 3, Draw = new SimDrawPile { Rest = { new SimDrawGroup(Itself, Count: 1) } } });
        var mine = Assert.Single(SimEngine.Run(state, DrawOne(Who.Teammate(teammateIndex: 0))).Branches);
        Assert.Equal(3, mine.You.Energy);
        Assert.Equal(2, mine.Teammates[0].Energy);
        // With it in their piles, their copy takes their energy.
        state.Teammates[0].Cards = CardSet.Empty.With(LosesOnDraw, amount: 1);
        var theirs = Assert.Single(SimEngine.Run(state, DrawOne(Who.Teammate(teammateIndex: 0))).Branches);
        Assert.Equal(3, theirs.You.Energy);
        Assert.Equal(0, theirs.Teammates[0].Energy);
    }

    [Fact]
    public void ACardClassAGameUpdateMadeUnreadableMakesItsSimulationsUnknown()
    {
        var state = Board(energy: 3);
        state.You.Cards = state.You.Cards.With(new CardId(ReadModelsFile.UnreadableCard.Name), amount: 1);
        Assert.All(SimEngine.Run(state, DrawOne()).Branches, branch => Assert.Equal(ReadModelsFile.UnreadableCard.Unread, branch.Unmodelled));
    }
}
