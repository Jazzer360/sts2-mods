using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Pael's Eye (decompile v0.113.1): unused and with no card played this turn (auto-plays don't count), its
/// BeforeSideTurnEndEarly exhausts your whole hand, before every other end-of-turn effect. Each card exhausted sets off
/// Feel No Pain, Charon's Ashes and Forgotten Soul; nothing is left in hand to act at end of turn (Burn, Regret).
/// </summary>
public class SimPaelsEyeTests
{
    private static SimEnemy Enemy(int id, int hp, params int[] hits) => new() { Id = id, Name = $"E{id}", Hp = hp, Hits = hits.ToList() };

    private static SimState Armed()
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 50, hits: 10) } };
        ScriptBuilder.GivePaelsEye(state);
        state.You.HandCount = 3;
        state.You.FeelNoPain = 3;
        state.You.TurnEndCards.Add(new TurnEndCard("Burn", "Burn", Amount: 2));
        return state;
    }

    [Fact]
    public void ItExhaustsYourHandFirst()
    {
        // Three exhausts: 9 block from Feel No Pain; the Burn is exhausted before it can burn you.
        var outcome = SimEngine.Run(Armed());
        Assert.Equal(1, outcome.TakenMax);
    }

    [Fact]
    public void ACardYouPlayDisarmsIt()
    {
        // Played: the hand (2 left) stays, the Burn burns you (2), no Feel No Pain block.
        var outcome = SimEngine.Run(Armed(), new SimPlay { Name = "Defend", HandDelta = -1 });
        Assert.Equal(12, outcome.TakenMax);
    }

    [Fact]
    public void AnAutoPlayDoesnt()
    {
        var outcome = SimEngine.Run(Armed(), new SimPlay { Name = "Strike", HandDelta = -1, AutoPlay = true });
        Assert.Equal(4, outcome.TakenMax); // two cards left to exhaust: 6 block
    }

    [Fact]
    public void OrichalcumLooksBeforeItsBlock()
    {
        // Orichalcum checks your block in BeforeSideTurnEndVeryEarly, before Pael's Eye exhausts your hand (Early): with no block
        // then, it arms, and gives its 6 on top of Feel No Pain's 9.
        var state = Armed();
        state.You.TurnEndCards.Clear();
        state.WithRelic(Who.You, RelicId.Orichalcum, "Block", value: 6);
        Assert.Equal(0, SimEngine.Run(state).TakenMax);
    }

    /// <summary>Pael's Eye armed, Burning Sticks unused, and a hand of <paramref name="cards"/> held card by card (the hand an end-of-turn pick takes from).</summary>
    private static SimState KnownHand(params SimCardType[] cards)
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 50, hits: 10) } };
        ScriptBuilder.GivePaelsEye(state);
        state.You.Relics = state.You.Relics.With(RelicId.BurningSticks, amount: 0, data: 1);
        state.You.HandCount = cards.Length;
        state.You.AutoHand = cards.Select((type, index) => new SimHandCard { Id = index + 1, Name = $"card{index}", IsAttack = type == SimCardType.Attack, Card = new SimCard($"card{index}", type) }).ToList();
        return state;
    }

    [Fact]
    public void ItsExhaustOfAKnownHandIsAboutEachCard()
    {
        // Decision #614. A hand of an Attack and a Skill: Burning Sticks copies the Skill Pael's Eye exhausts (its test of the card's type, unknown before), and the
        // copy stays in your hand (the loop takes the hand as it starts).
        var outcome = SimEngine.Run(KnownHand(SimCardType.Attack, SimCardType.Skill));
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.All(outcome.Branches, branch => Assert.Equal(1, branch.You.HandCount));
        // Attacks only: nothing for it to copy.
        var attacks = SimEngine.Run(KnownHand(SimCardType.Attack, SimCardType.Attack));
        Assert.Empty(attacks.UnmodelledReasons);
        Assert.All(attacks.Branches, branch => Assert.Equal(0, branch.You.HandCount));
    }

    [Fact]
    public void ItsExhaustOfAHandNotHeldCardByCardStaysUnknownToATypeTest()
    {
        // A card the hand's lists don't hold (an Unplayable card beside them with no Simpleton to list it): which card each exhaust is can't be named.
        var state = KnownHand(SimCardType.Attack, SimCardType.Skill);
        state.You.HandCount = 3;
        Assert.Contains(SimEngine.Run(state).UnmodelledReasons, reason => reason.Contains("isn't known", StringComparison.Ordinal));
        // And a hand not held at all (no end-of-turn pick on the board), as before.
        var unheld = KnownHand(SimCardType.Skill);
        unheld.You.AutoHand = null;
        Assert.NotEmpty(SimEngine.Run(unheld).UnmodelledReasons);
    }

    [Fact]
    public void CharonsAshesFiresPerCard()
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 9, hits: 10) } };
        ScriptBuilder.GivePaelsEye(state);
        state.You.HandCount = 3;
        state.WithRelic(Who.You, RelicId.CharonsAshes, "Damage", value: 3);
        Assert.True(SimEngine.Run(state).DeadInAll(enemyId: 1));
    }

    /// <summary>Pael's Eye's crossed tab on the play: its extra turn given up, judged on the turn's outcome (decisions #483, #486).</summary>
    private static SourceTab? TabOf(SimState state, SimPlay play)
    {
        var tabs = new CardTabs { Chances = true };
        tabs.Add(new[] { new TabSource(RelicId.PaelsEye.Name, RelicId.PaelsEye.Name, Who.You, OutcomePass: 1, Shows: TabShows.GivesUp) }, state, SimEngine.Run(state),
            new[] { SimEngine.Run(state, play) });
        return tabs.Tabs.GetValueOrDefault("proc:" + RelicId.PaelsEye.Name);
    }

    [Fact]
    public void ACardAfterAnAutoPlayGivesUpTheExtraTurn()
    {
        // Its code counts only the plays that aren't auto-plays (AnyCardsPlayedThisTurn: !e.CardPlay.IsAutoPlay): after an auto-play this turn, your first
        // card still gives the extra turn up. The hand-written model's tab wanted no play started this turn, auto-plays counted, and missed it
        // (PaelsEyeParityTests' recording: no tab there, and no extra turn after the card).
        var state = PlayedBoard.After(Armed(), new[] { new SimPlay { Name = "Strike", HandDelta = -1, AutoPlay = true } });
        Assert.Equal(RelicId.PaelsEye.Name, SimEngine.Run(state).ExtraTurnFrom(Who.You));
        var tab = TabOf(state, new SimPlay { Name = "Defend", HandDelta = -1 });
        Assert.NotNull(tab);
        Assert.True(tab!.Crossed);
        // An auto-play gives nothing up.
        Assert.Null(TabOf(state, new SimPlay { Name = "Strike", HandDelta = -1, AutoPlay = true }));
    }

    [Fact]
    public void WhisperingEarringsFirstTurnCountsAsPlayed()
    {
        // AnyCardsPlayedThisTurn: on its owner's turn 1 with Whispering Earring, it's as if a card was played: no extra turn, nothing to give up.
        var state = Armed();
        state.TurnNumber = 1;
        state.You.Relics = state.You.Relics.With(RelicId.WhisperingEarring, amount: 0);
        Assert.Null(SimEngine.Run(state).ExtraTurnFrom(Who.You));
        Assert.Null(TabOf(state, new SimPlay { Name = "Defend", HandDelta = -1 }));
        state.TurnNumber = 2;
        Assert.Equal(RelicId.PaelsEye.Name, SimEngine.Run(state).ExtraTurnFrom(Who.You));
    }

    [Fact]
    public void AWonFightGivesNothingUp()
    {
        // The card that kills the last enemy: no extra turn comes either way, so no warning (the hand-written model's tab fired there).
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 5, hits: 10) } };
        ScriptBuilder.GivePaelsEye(state);
        state.You.HandCount = 2;
        Assert.Null(TabOf(state, new SimPlay { Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 1, HitDamage = { [1] = 6 }, Hits = 1, HandCard = 1, HandDelta = -1 }));
    }
}
