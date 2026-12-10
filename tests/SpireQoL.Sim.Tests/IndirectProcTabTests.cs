using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The Indirect procs setting hides the tabs of what a card's draws, exhausts, discards and made cards set off; the game still does it, so the play
/// check holds the play to it (decision #639: 2.0.1's reports with the setting off, Speedster's damage on Game Piece's draw reported as unexplained).
/// </summary>
public class IndirectProcTabTests
{
    private static SimState State()
    {
        var state = new SimState();
        state.Enemies.Add(Enemy(id: 0, hp: 100));
        state.You.Powers = state.You.Powers.With(PowerId.Speedster, amount: 3).With(PowerId.Afterimage, amount: 1);
        return state;
    }

    /// <summary>A Skill that draws one card (a card's own draw is indirect: its procs are what the setting hides), with Speedster and Afterimage on you.</summary>
    private static CardTabs TabsOf(bool indirect)
    {
        var state = State();
        var play = Play(Card("Backflip", SimCardType.Skill), target: Who.None, plays: 1, new CardEventAction(CardEvent.Drawn, Count: 1) { Indirect = true });
        var outcomes = new[] { SimEngine.Run(state, play) };
        var sources = new List<TabSource>
        {
            new(PowerId.Speedster.Name, PowerId.Speedster.Name, Owner: null, OutcomePass: 2),
            new(PowerId.Afterimage.Name, PowerId.Afterimage.Name, Owner: null, OutcomePass: 2),
        };
        var tabs = new CardTabs { Indirect = indirect, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, SimEngine.Run(state), outcomes);
        return tabs;
    }

    [Fact]
    public void WithTheSettingOffAnIndirectProcIsHeldByThePlayCheckAlone()
    {
        var tabs = TabsOf(indirect: false);
        Assert.True(tabs.Tabs.ContainsKey("proc:AfterimagePower")); // the play itself: direct, shown
        Assert.False(tabs.Tabs.ContainsKey("proc:SpeedsterPower"));
        var speedster = tabs.AuditOnly["proc:SpeedsterPower"];
        Assert.Equal(TabKind.Damage, speedster.Counted);
        Assert.Equal((3, 3), (speedster.AuditMin, speedster.AuditMax));
        Assert.Null(speedster.Number);
    }

    [Fact]
    public void WithTheSettingOnTheIndirectProcIsAShownTab()
    {
        var tabs = TabsOf(indirect: true);
        Assert.Equal(3, tabs.Tabs["proc:SpeedsterPower"].Number);
        Assert.Empty(tabs.AuditOnly);
    }

    /// <summary>The step of each report's card before the Sadness it makes (Sorrowful Strike's attack, Rummage's draws, Vitriol's Weak).</summary>
    private static SimAction FirstStepOf(string card) => card switch
    {
        "SorrowfulStrike" => Attack(baseDamage: 13),
        "Rummage" => new CardEventAction(CardEvent.Drawn, Count: 3) { Indirect = true },
        _ => new ApplyPowerAction(PowerId.Weak, Amount: 2) { Debuff = true },
    };

    [Theory]
    [InlineData("SorrowfulStrike", SimCardType.Attack, 1)]
    [InlineData("Rummage", SimCardType.Skill, 1)]
    [InlineData("Vitriol", SimCardType.Skill, 2)]
    public void ACardsOwnSadnessSetsOffAllIsWellForThePlayCheckWithTheSettingOff(string card, SimCardType type, int sadness)
    {
        // 2.0.1's #422 (Sorrowful Strike), #580 (Rummage) and #581 (Vitriol), each play as the card-plays snapshot builds it: All Is Well's 4 block
        // on each Sadness the card makes into your hand (AllIsWellPower.AfterCardGeneratedForCombat, Unpowered) is a made card's, indirect. With
        // the setting off its tab is the play check's alone, its range the game's block, so the check holds the play to it; with it on, shown.
        foreach (var indirect in new[] { false, true })
        {
            var state = new SimState();
            state.Enemies.Add(Enemy(id: 0, hp: 300));
            state.You.Powers = state.You.Powers.With(PowerId.AllIsWell, amount: 4);
            var made = new CardEventAction(CardEvent.Generated, sadness) { Card = new SimCard(CardId.Sadness.Name, SimCardType.Status), JoinsHand = true, Indirect = true };
            var play = Play(Card(card, type), target: card == "Rummage" ? Who.None : 0, plays: 1, FirstStepOf(card), made);
            var outcomes = new[] { SimEngine.Run(state, play) };
            var tabs = new CardTabs { Indirect = indirect, Chances = true, ProcNumbers = true };
            tabs.Add(new List<TabSource> { new(PowerId.AllIsWell.Name, PowerId.AllIsWell.Name, Owner: null, OutcomePass: 2) }, state, SimEngine.Run(state), outcomes);
            if (indirect)
            {
                Assert.Equal(4 * sadness, tabs.Tabs["proc:AllIsWellPower"].Number);
                Assert.Empty(tabs.AuditOnly);
                continue;
            }
            Assert.Empty(tabs.Tabs);
            var allIsWell = tabs.AuditOnly["proc:AllIsWellPower"];
            Assert.Equal(TabKind.Block, allIsWell.Counted);
            Assert.Equal((4 * sadness, 4 * sadness), (allIsWell.AuditMin, allIsWell.AuditMax));
        }
    }
}
