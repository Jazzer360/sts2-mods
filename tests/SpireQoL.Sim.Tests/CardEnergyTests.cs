using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A card's own energy in the simulator (decision #117): what it gains reaches your energy, so Pael's Tears warns only when the play
/// really leaves you with none, and the play check can hold your energy after the play to the prediction. Rules from the decompile:
/// Sunder (PlayerCmd.GainEnergy when its attack's results show a kill), Double Energy (GainEnergy(PlayerCombatState.Energy) after
/// its cost is spent), Epic Retrieval (AfterArrowDislodged, source this card: energy per arrow its play knocks loose).
/// </summary>
public class CardEnergyTests
{
    private static SimState State(int hp = 100, int energy = 3)
    {
        var state = new SimState { Enemies = { Enemy(id: 0, hp) } };
        state.You.Energy = energy;
        return state;
    }

    private static SimState WithTears(SimState state)
    {
        state.You.Relics = state.You.Relics.With(RelicId.PaelsTears, amount: 0, data: 0);
        return state;
    }

    /// <summary>A play as the adapter builds it: its cost spent first, the card's actions, then the card resolved.</summary>
    private static SimScript Spending(SimCard card, int cost, params SimAction[] body)
    {
        var script = Play(card, target: 0, plays: 1, body);
        if (cost > 0) script.Actions.Insert(0, new CardEventAction(CardEvent.EnergySpent, cost));
        script.Actions.Add(new CardResolvedAction(HandDelta: 0, HandCard: 0, AutoPlay: false, Draws: 0, FadingDelta: 0, IsAttack: false));
        return script;
    }

    private static SimState One(SimState state, SimScript script) => Assert.Single(After(state, script));

    /// <summary>Pael's Tears' crossed tab on the play, judged on the turn's outcome (decisions #483, #485): your turn ends with no energy where ending now wouldn't.</summary>
    private static bool TearsCrossed(SimState state, SimScript play)
    {
        var tabs = new CardTabs();
        tabs.Add(new[] { new TabSource(RelicId.PaelsTears.Name, RelicId.PaelsTears.Name, Who.You, OutcomePass: 1, Shows: TabShows.GivesUp) }, state, SimEngine.Run(state), new[] { SimEngine.Run(state, play) });
        return tabs.Tabs.TryGetValue("proc:" + RelicId.PaelsTears.Name, out var tab) && tab.Crossed;
    }

    [Fact]
    public void APlainGainReachesYourEnergyAndKeepsPaelsTearsBonus()
    {
        // Your last energy on a 1-cost card that gains 2 (Production): 2 left, so Pael's Tears keeps its bonus.
        var state = WithTears(State(energy: 1));
        var production = Spending(new SimCard("Production", SimCardType.Skill) { Energy = 1 }, cost: 1, new CardEventAction(CardEvent.EnergyGained, Count: 2));
        Assert.Equal(2, One(state, production).You.Energy);
        Assert.False(TearsCrossed(state, production));
    }

    [Fact]
    public void SundersEnergyComesOnlyWithItsKill()
    {
        // Your last 3 energy on Sunder: the kill gives 3 back (no Pael's Tears warning); no kill, none back (the warning stands).
        var sunder = new SimCard("Sunder", SimCardType.Attack) { Energy = 3 };
        // Another enemy keeps the fight going (decision #301: with the last one dead, PlayerCmd.GainEnergy gives nothing).
        var board = WithBystander(WithTears(State(hp: 10)));
        var play = Spending(sunder, cost: 3, Attack(baseDamage: 24), new WhenAction(new AttackKilledCondition(), new SimAction[] { new CardEventAction(CardEvent.EnergyGained, Count: 3) }));
        var kills = One(board, play);
        Assert.False(kills.Enemy(id: 0)!.Alive);
        Assert.Equal(3, kills.You.Energy);
        Assert.False(TearsCrossed(board, play));
        var alive = WithTears(State(hp: 50));
        Assert.Equal(0, One(alive, play).You.Energy);
        Assert.True(TearsCrossed(alive, play));
    }

    [Fact]
    public void DoubleEnergyGainsWhatYouHaveOnceItsCostIsSpent()
    {
        var after = One(State(energy: 4), Spending(new SimCard("DoubleEnergy", SimCardType.Skill) { Energy = 1 }, cost: 1, new GainEnergyAsHeldAction()));
        Assert.Equal(6, after.You.Energy);
        // With nothing left after its cost, there's nothing to double.
        var withOne = WithTears(State(energy: 1));
        var doubled = Spending(new SimCard("DoubleEnergy", SimCardType.Skill) { Energy = 1 }, cost: 1, new GainEnergyAsHeldAction());
        Assert.Equal(0, One(withOne, doubled).You.Energy);
        Assert.True(TearsCrossed(withOne, doubled));
    }

    /// <summary>An Epic Retrieval of <paramref name="owner"/>'s as the adapter reads its play: its own Energy among its values (SimCard.Vars), its hit at enemy 0.</summary>
    private static SimScript EpicRetrieval(int owner = Who.You, bool upgraded = false) => new()
    {
        Name = "EpicRetrieval",
        Actions =
        {
            new CardEventAction(CardEvent.EnergySpent, Count: 2) { Player = owner },
            new CardPlayAction(new SimCardPlay(new SimCard(CardId.EpicRetrieval.Name, SimCardType.Attack) { Energy = 2, Upgraded = upgraded, Vars = new Dictionary<string, decimal> { ["Energy"] = upgraded ? 4 : 3 } },
                owner, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false), new SimAction[] { Attack(baseDamage: 9) }),
        },
    };

    [Fact]
    public void EpicRetrievalGainsPerArrowItsPlayKnocksLoose()
    {
        // Read from its code as a card listener (decision #529): AfterArrowDislodged, power.Applier == base.Owner.Creature && source == this, its Energy.
        // Two of your arrows in an enemy it kills: both come loose (ImpaledPower.AfterDeath), 3 energy each. The fight goes on: the last enemy's death
        // would end it, and its energy with it (decision #301).
        var state = WithBystander(State(hp: 5, energy: 2));
        state.You.Cards = state.You.Cards.With(CardId.EpicRetrieval, amount: 1);
        ScriptBuilder.Impale(state, enemyId: 0, applier: Who.You, arrows: 2, hitCounter: 3);
        var after = One(state, EpicRetrieval());
        Assert.Equal(2, after.You.Arrows);
        Assert.Equal(6, after.You.Energy);
        Assert.Null(after.Unmodelled);
        // An upgraded copy gives its own Energy (the copy played, not its class's).
        Assert.Equal(8, One(state, EpicRetrieval(upgraded: true)).You.Energy);
        // Another card knocking them loose gives nothing, though an Epic Retrieval is in your piles.
        var other = One(state, Spending(new SimCard("Strike", SimCardType.Attack) { Energy = 2 }, cost: 2, Attack(baseDamage: 9)));
        Assert.Equal(0, other.You.Energy);
        // Its hit knocking none loose gives nothing.
        var none = WithBystander(State(hp: 50, energy: 2));
        none.You.Cards = none.You.Cards.With(CardId.EpicRetrieval, amount: 1);
        Assert.Equal(0, One(none, EpicRetrieval()).You.Energy);
    }

    [Fact]
    public void EpicRetrievalGainsOnlyForItsOwnersArrows()
    {
        // A teammate's arrows its kill knocks loose (ImpaledPower.AfterDeath dislodges every copy's): the applier isn't its owner, so nothing for yours,
        // and nothing for the teammate (the source isn't their card).
        var state = WithBystander(State(hp: 5, energy: 2));
        state.You.Cards = state.You.Cards.With(CardId.EpicRetrieval, amount: 1);
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 3, Cards = CardSet.Empty.With(CardId.EpicRetrieval, amount: 1) });
        ScriptBuilder.Impale(state, enemyId: 0, applier: Who.Teammate(teammateIndex: 0), arrows: 2, hitCounter: 3);
        var after = One(state, EpicRetrieval());
        Assert.Equal(0, after.You.Energy);
        Assert.Equal(3, after.Teammates[0].Energy);
        Assert.Equal(2, after.Teammates[0].Arrows);
        // The teammate's own Epic Retrieval knocking their arrows loose gives them its Energy for each.
        var theirs = One(state, EpicRetrieval(owner: Who.Teammate(teammateIndex: 0)));
        Assert.Equal(7, theirs.Teammates[0].Energy);
        Assert.Equal(2, theirs.You.Energy);
    }
}
