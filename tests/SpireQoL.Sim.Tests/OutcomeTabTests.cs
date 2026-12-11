using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Tabs judged on how the turn ends (SimModel.OutcomeTab): each source's rule against ending the turn now, on its own model. The
/// feature, the settings check and the play check all find these sources through the models (JudgedOnOutcome).
/// </summary>
public class OutcomeTabTests
{
    private static SimModel Model(string name) => SimModels.Get(name) ?? throw new InvalidOperationException(name + " isn't modelled");

    private static SimState You(int hp, RelicId? relic = null, int amount = 0, int data = 0) =>
        new() { You = { Hp = hp, Relics = relic is { } otherRelic ? RelicSet.Empty.With(otherRelic, amount, data) : RelicSet.Empty } };

    private static SimOutcome Ended(params SimState[] branches) => new() { Branches = branches.ToList() };

    [Fact]
    public void EverySourceJudgedOnTheTurnsOutcomeHasItsRuleOnItsModel()
    {
        var expected = new[]
        {
            "ArtOfWar", "AsleepPower", "BurrowedPower", "CloakClasp", "CrabRagePower", "DemonTongue", "EmotionChip", "ExplosivePower", "ExtraTurnUntilAPlayForTestsRelic", "FakeOrichalcum", "FlutterPower",
            "GremlinHorn", "HailstormPower", "HandDrill", "ImbalancedPower", "InfestedPower", "ObsidianVice", "Orichalcum", "PaelsEye", "PaelsTears", "ParryingShield", "PaysForAHandForTestsRelic", "PlowPower", "Pocketwatch", "RavenousPower", "RedSkull", "RippleBasin",
            "RupturePower", "ScreamingFlagon", "SelfFormingClay", "ShriekPower", "SlipperyPower", "SlumberPower", "SteamEruptionPower", "StockPower",
            "SurprisePower", "TheGambitPower",
        };
        Assert.Equal(expected, SimModels.Names.Where(name => Model(name).JudgedOnOutcome).Order());
    }

    [Fact]
    public void WhatTheEnemyTurnOrYourTurnsEndSetsOffIsntHeldToThePlay()
    {
        // A dev review report: Manifest Authority+'s block made the Bowlbug's hit fully blocked (its Imbalanced tab), and the play check
        // reported Imbalanced not flashing during the play, which it can't: it acts in the enemy turn. Parrying Shield fires as your
        // turn ends. Rules the play itself sets off (a kill's Gremlin Horn) are held to it.
        var enemy = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 20 } } };
        Assert.False(Model("ImbalancedPower").OutcomeTab(enemy, Ended(enemy), owner: 1)!.InPlay);
        Assert.False(Model("ParryingShield").OutcomeTab(You(hp: 30), Ended(You(hp: 30)), Who.You)!.InPlay);
        Assert.True(Model("GremlinHorn").OutcomeTab(You(hp: 30), Ended(), Who.You)!.InPlay);
    }

    [Fact]
    public void RedSkullShowsWhenThePlayTakesYouToItsThresholdFromAbove()
    {
        // At 30 HP of 41 with the threshold at 20 (RedSkull.ModifyStrengthIfNecessary: above it while CurrentHp > MaxHp × 50 / 100, 20.5, read from its
        // code: HookOutcome.GivesAtLowHp): losing 10 or more in every branch of an aim gives the Strength.
        static SimState At(int hp)
        {
            var state = You(hp, RelicId.RedSkull);
            state.You.MaxHp = 41;
            return state;
        }
        var rule = Model("RedSkull").OutcomeTab(At(hp: 30), Ended(), Who.You)!;
        Assert.False(rule.Harmful);
        Assert.True(rule.SetOff(new SimOutcome { PlayHpLostMin = 10 }));
        Assert.False(rule.SetOff(new SimOutcome { PlayHpLostMin = 9 }));
        // Already at the threshold, its bonus is a heal's to give up (RedSkullWarnsOnAPlayThatHealsYouPastItsThreshold), never a teammate's; none
        // with your max HP not known.
        Assert.True(Model("RedSkull").OutcomeTab(At(hp: 20), Ended(), Who.You)!.Harmful);
        Assert.Null(Model("RedSkull").OutcomeTab(At(hp: 30), Ended(), Who.Teammate(teammateIndex: 0)));
        Assert.Null(Model("RedSkull").OutcomeTab(You(hp: 30, RelicId.RedSkull), Ended(), Who.You));
    }

    /// <summary>You at <paramref name="hp"/> of 41 with Red Skull's Strength given (its threshold 20.5: at or below it).</summary>
    private static SimState GivenRedSkull(int hp)
    {
        var state = You(hp, RelicId.RedSkull);
        state.Enemies.Add(ScriptBuilder.Enemy(id: 0, hp: 50)); // a fight going on: with no enemy it's ending, and PowerCmd.Apply takes nothing back (IsEnding)
        state.You.MaxHp = 41;
        state.Vars[$"{Who.You}:{RelicId.RedSkull.Name}:HpThreshold"] = 50;
        state.Vars[$"{Who.You}:{RelicId.RedSkull.Name}:StrengthPower"] = 3;
        state.You.Powers = state.You.Powers.With(PowerId.Strength, amount: 3);
        if (SimModels.Get(RelicId.RedSkull.Name) is ReadModel read)
            foreach (var (_, key) in read.OwnFields) SimEngine.SetField(state, Who.You, key, value: 1);
        return state;
    }

    private static SimOutcome Healed(SimState start, int heal) =>
        SimEngine.Run(start, ScriptBuilder.Play(ScriptBuilder.Card("Bandage", SimCardType.Skill), target: Who.None, plays: 1, new HealAction(Amount: heal)));

    [Fact]
    public void RedSkullWarnsOnAPlayThatHealsYouPastItsThreshold()
    {
        // RedSkull.ModifyStrengthIfNecessary, on every HP change: above MaxHp × HpThreshold / 100 (20.5 of 41, read from its code) with its Strength
        // given, it flashes and takes the Strength back (PowerCmd.Apply of -Strength). At 19 HP a heal of 1 keeps it (20), a heal of 2 gives it up (21):
        // a crossed tab, the play's own (its flash during the play), judged on your HP as the play leaves it (decision #432).
        var start = GivenRedSkull(hp: 19);
        var rule = Model("RedSkull").OutcomeTab(start, Ended(), Who.You)!;
        Assert.True(rule.Harmful);
        Assert.True(rule.InPlay);
        Assert.False(rule.SetOff(Healed(start, heal: 1)));
        var past = Healed(start, heal: 2);
        Assert.True(rule.SetOff(past));
        Assert.Equal(0, past.Branches.Single().You.Powers[PowerId.Strength]);
        // Every outcome takes it past: the play check holds the play to Red Skull's flash.
        Assert.True(rule.HeldEvery!(past));
        Assert.True(rule.ChanceOf!(past).Certain);
        // A play that heals nothing (a Strike) gives up nothing.
        Assert.False(rule.SetOff(SimEngine.Run(start)));
    }

    [Fact]
    public void RedSkullsWarningCarriesTheChanceOfTheOutcomesThatHealPastIt()
    {
        // Half the outcomes leave you above the threshold, half at it: the warning's chance (decision #159), its own key where its row has one.
        var start = GivenRedSkull(hp: 19);
        var outcome = new SimOutcome
        {
            Branches = { start, start },
            PlayEnds = new[] { new SimOutcome.PlayEnd(Hp: 25, MaxHp: 41, Weight: 0.5, Known: true), new SimOutcome.PlayEnd(Hp: 19, MaxHp: 41, Weight: 0.5, Known: true) },
        };
        var rule = Model("RedSkull").OutcomeTab(start, Ended(), Who.You)!;
        Assert.True(rule.SetOff(outcome));
        Assert.False(rule.HeldEvery!(outcome));
        var tabs = new CardTabs { Chances = true };
        tabs.Add(new[] { new TabSource(RelicId.RedSkull.Name, RelicId.RedSkull.Name, Owner: null, OutcomePass: 1, Shows: TabShows.Default | TabShows.CrossedOwnKey) },
            start, Ended(start), new[] { outcome });
        var tab = Assert.Single(tabs.Tabs.Values);
        Assert.Equal("proc:RedSkull:crossed", tab.Key);
        Assert.True(tab.Crossed);
        Assert.Equal("50%", tab.Chance);
        Assert.Equal(RelicId.RedSkull.Name, CardTabs.SourceClassOf(tab.Key));
        Assert.Equal(new[] { false }, tabs.FiresBy[RelicId.RedSkull.Name].Every);
        Assert.Equal(new[] { true }, tabs.FiresBy[RelicId.RedSkull.Name].Any);
        // Its max HP raised by the play raises its threshold with it (MaxHp × HpThreshold / 100 as it stands): 21 of 43 is at it (21.5).
        Assert.False(rule.SetOff(new SimOutcome { Branches = { start }, PlayEnds = new[] { new SimOutcome.PlayEnd(Hp: 21, MaxHp: 43, Weight: 1, Known: true) } }));
    }

    [Fact]
    public void DemonTongueShowsOnlyWhileUnusedThisTurn()
    {
        // DemonTongue.AfterDamageReceived: once a turn (!_triggeredThisTurn), it heals the HP you lose on your turn: a play that costs HP sets it off
        // while it's unused, never once it's used (its own field, read from the game).
        static bool SetOff(bool used)
        {
            var start = You(hp: 30, RelicId.DemonTongue);
            SimEngine.SetField(start, Who.You, "DemonTongue._triggeredThisTurn", used ? 1 : 0);
            var rule = Model("DemonTongue").OutcomeTab(start, Ended(start), Who.You)!;
            return rule.SetOff(SimEngine.Run(start, new SimPlay { Name = "Bloodletting", HpCost = 3, HpCostTimes = 1 }));
        }
        Assert.True(SetOff(used: false));
        Assert.False(SetOff(used: true));
    }

    [Fact]
    public void ImbalancedShowsOnlyWhenEndingTheTurnNowWouldntStunIt()
    {
        // Read from its code (decision #271): stunned by a hit of its fully blocked, in its turn.
        var blocked = new SimState { Enemies = { new SimEnemy { Id = 0, Hp = 10, StunnedThisTurn = true } } };
        var hit = new SimState { Enemies = { new SimEnemy { Id = 0, Hp = 10 } } };
        Assert.Null(Model("ImbalancedPower").OutcomeTab(hit, Ended(blocked), owner: 0));
        var rule = Model("ImbalancedPower").OutcomeTab(hit, Ended(hit), owner: 0)!;
        Assert.True(rule.SetOff(Ended(blocked)));
        Assert.False(rule.SetOff(Ended(blocked, hit))); // one branch not blocked: no guarantee
    }

    [Fact]
    public void ADeathThatSetsSomethingOffWarnsOnAPlayThatCanKill()
    {
        var rule = Model("ExplosivePower").OutcomeTab(new SimState(), Ended(), owner: 1)!;
        Assert.True(rule.Harmful);
        Assert.True(rule.SetOff(new SimOutcome { KilledByPlayInAny = { 1 } }));
        Assert.False(rule.SetOff(new SimOutcome { KilledByPlayInAny = { 0 } }));
        // Stock (read from its code, decision #276): its death adds the next Axebot while its Amount > 0, and a Stock on the board has stock left (a
        // counter power goes at 0, and Axebot applies none at 0): a warning wherever it's on an enemy.
        var stocked = new SimState { Enemies = { new SimEnemy { Id = 1, Hp = 5, Powers = PowerSet.Empty.With(PowerId.Stock, amount: 2) } } };
        Assert.True(Model("StockPower").OutcomeTab(stocked, Ended(), owner: 1)!.SetOff(new SimOutcome { KilledByPlayInAny = { 1 } }));
    }

    [Fact]
    public void YourRelicsRulesAreYoursAndCompostsEnergyIsLogged()
    {
        Assert.Null(Model("HandDrill").OutcomeTab(new SimState(), Ended(), Who.Teammate(teammateIndex: 0)));
        Assert.NotNull(Model("HandDrill").OutcomeTab(new SimState(), Ended(), Who.You));
        // Compost (v0.115.0): every death not held back gives its energy, whoever dies, so its tab is the energy its code logs, not a kill reward.
        Assert.Equal(((TabKind?)TabKind.Energy, false), (Model("CompostPower").Tab, Model("CompostPower").JudgedOnOutcome));
    }
}
