using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card's X passes (decision #489): an X-cost card's OnPlay resolves its X on each play (CardModel.ResolveEnergyXValue on the energy it captured,
/// ResolveStarXValue on the stars it spent), through every listener's ModifyXValue in turn; a listener whose pass changes it acts on that play (its tab).
/// One rule for every listener (SimEngine.XPassesActed): Chemical X read from its code, and a relic of the tests' own whose pass changes only an X below 2
/// (ReadModelsFile.XFloor). Chemical X's BeforeCardPlayed flashes on each play of its owner's X-cost card.
/// </summary>
public class SimXPassTests
{
    private static readonly RelicId XFloor = new(ReadModelsFile.XFloor.Name);

    private static SimState Board(RelicId relic, bool onTeammate = false)
    {
        var state = new SimState { TurnNumber = 2 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 200, Hits = new List<int> { 5 }, Intent = new() { new(Base: 5) }, IntendsToAttack = true });
        state.You.Hp = 50;
        state.You.MaxHp = 60;
        state.You.Energy = 3;
        state.You.HandCount = 5;
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        if (onTeammate) state.Teammates[0].Relics = state.Teammates[0].Relics.With(relic, amount: 0, data: 0);
        else state.You.Relics = state.You.Relics.With(relic, amount: 0, data: 0);
        state.Vars[$"{(onTeammate ? Who.Teammate(teammateIndex: 0) : Who.You)}:{relic.Name}:Increase"] = 2;
        return state;
    }

    /// <summary>A Whirlwind (X energy) or a Stardust (X stars) spending <paramref name="spent"/>, or a Strike, by <paramref name="owner"/>.</summary>
    private static SimPlay Card(string name, int owner, int spent, bool costsX = false, bool starCostX = false, int plays = 1)
    {
        var play = new SimPlay { Name = name, TargetId = 0, HandCard = 1, HandDelta = owner == Who.You ? -1 : 0, IsAttack = true, Plays = plays };
        play.Card = new SimCardPlay(new SimCard(name, SimCardType.Attack) { Energy = starCostX ? 0 : spent, CostsX = costsX, Stars = starCostX ? spent : 0, StarCostX = starCostX },
            owner, Target: 0, PlayIndex: 0, PlayCount: plays, AutoPlay: false);
        play.Body.Add(new AttackAction(Hits: Math.Max(1, spent), SimPlay.Target.Single, new DamageSpec(Base: 5, SimProps.Move)));
        return play;
    }

    private static SimState Played(SimState state, SimPlay play)
    {
        SimEngine.RunScriptTo(state, SimScript.Of(play), out var played, out _);
        return Assert.Single(played);
    }

    [Fact]
    public void ChemicalXActsOnItsOwnersXCostCardsOnly()
    {
        Assert.Equal(1, Played(Board(RelicId.ChemicalX), Card("Whirlwind", Who.You, spent: 2, costsX: true)).FiredAny[RelicId.ChemicalX.Name]);
        Assert.Equal(1, Played(Board(RelicId.ChemicalX), Card("Stardust", Who.You, spent: 1, starCostX: true)).FiredAny[RelicId.ChemicalX.Name]);
        // At no X too: its pass adds to 0 (the game's ResolveEnergyXValue on 0 energy).
        Assert.Equal(1, Played(Board(RelicId.ChemicalX), Card("Whirlwind", Who.You, spent: 0, costsX: true)).FiredAny[RelicId.ChemicalX.Name]);
        // A card that doesn't cost X never resolves an X: no pass is asked.
        Assert.Equal(0, Played(Board(RelicId.ChemicalX), Card("Strike", Who.You, spent: 1)).FiredAny[RelicId.ChemicalX.Name]);
        // A teammate's X card: its pass leaves their X as it is (base.Owner != card.Owner).
        Assert.Equal(0, Played(Board(RelicId.ChemicalX), Card("Whirlwind", Who.Teammate(teammateIndex: 0), spent: 2, costsX: true)).FiredAny[RelicId.ChemicalX.Name]);
        // A teammate's own Chemical X on their X card, under their name.
        var theirs = Played(Board(RelicId.ChemicalX, onTeammate: true), Card("Whirlwind", Who.Teammate(teammateIndex: 0), spent: 2, costsX: true));
        Assert.Equal(1, theirs.FiredAny[SimKeys.Logged(RelicId.ChemicalX.Name, Who.Teammate(teammateIndex: 0))]);
    }

    [Fact]
    public void ChemicalXActsAndFlashesOnEachPlayOfAReplay()
    {
        // Each play's OnPlay resolves the X again, after its own BeforeCardPlayed (CardModel.OnPlayWrapper): two plays, two firings, two flashes.
        var played = Played(Board(RelicId.ChemicalX), Card("Whirlwind", Who.You, spent: 2, costsX: true, plays: 2));
        Assert.Equal(2, played.FiredAny[RelicId.ChemicalX.Name]);
        Assert.Equal(2, played.FlashedAny[RelicId.ChemicalX.Name]);
        Assert.Equal(0, Played(Board(RelicId.ChemicalX), Card("Strike", Who.You, spent: 1, plays: 2)).FlashedAny[RelicId.ChemicalX.Name]);
    }

    [Fact]
    public void APassActsOnlyWhereItChangesTheX()
    {
        // XFloor raises an X below 2: it acts on a Whirlwind for 1, not on one for 2 or more.
        Assert.Equal(1, Played(Board(XFloor), Card("Whirlwind", Who.You, spent: 1, costsX: true)).FiredAny[XFloor.Name]);
        Assert.Equal(0, Played(Board(XFloor), Card("Whirlwind", Who.You, spent: 2, costsX: true)).FiredAny[XFloor.Name]);
        Assert.Equal(1, Played(Board(XFloor), Card("Stardust", Who.You, spent: 0, starCostX: true)).FiredAny[XFloor.Name]);
    }

    [Fact]
    public void EachPassIsAskedOnTheXTheOnesBeforeItLeft()
    {
        // Chemical X before XFloor in the listener order (its relic first): a Whirlwind for 0 is 2 after Chemical X's pass, so XFloor's changes nothing.
        var state = Board(RelicId.ChemicalX);
        state.You.Relics = state.You.Relics.With(XFloor, amount: 0, data: 0);
        var played = Played(state, Card("Whirlwind", Who.You, spent: 0, costsX: true));
        Assert.Equal(1, played.FiredAny[RelicId.ChemicalX.Name]);
        Assert.Equal(0, played.FiredAny[XFloor.Name]);
    }

    [Fact]
    public void ItsTabIsAPlainTriggerOnTheXCostCard()
    {
        var state = Board(RelicId.ChemicalX);
        var tabs = new CardTabs { Chances = true };
        var play = Card("Whirlwind", Who.You, spent: 2, costsX: true);
        tabs.Add(new[] { new TabSource(RelicId.ChemicalX.Name, RelicId.ChemicalX.Name, Who.You, OutcomePass: 1) }, state, SimEngine.Run(state), new[] { SimEngine.Run(state, play) });
        Assert.True(tabs.Tabs.TryGetValue("proc:" + RelicId.ChemicalX.Name, out var tab) && !tab.Crossed && tab.Chance == null);
        var strike = new CardTabs { Chances = true };
        strike.Add(new[] { new TabSource(RelicId.ChemicalX.Name, RelicId.ChemicalX.Name, Who.You, OutcomePass: 1) }, state, SimEngine.Run(state), new[] { SimEngine.Run(state, Card("Strike", Who.You, spent: 1)) });
        Assert.Empty(strike.Tabs);
    }
}
