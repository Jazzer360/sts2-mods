using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Decision #400. A temporary Strength power read from its base class's hooks (TemporaryStrengthPower.AfterSideTurnEnd: participants.Contains(base.Owner):
/// Flash(); PowerCmd.Remove(this); PowerCmd.Apply&lt;StrengthPower&gt;(base.Owner, -Sign * base.Amount)): the game's instance keeps its Amount once it's off
/// (PowerModel.RemoveInternal), so the Strength given back is the amount it had. And an enemy move's step on a test its code made once, before an earlier
/// step changed what it tests (WhenAction.AskedAtMoveStart: Entomancer's Pheromone Spit).
/// </summary>
public class TemporaryPowerTests
{
    private static SimEnemy Attacker(int hit) =>
        new() { Id = 0, Name = "E0", Hp = 40, Hits = new() { hit }, Intent = new List<IntentHit> { new(Base: hit) }, IntendsToAttack = true };

    private static SimState AfterTheTurn(SimState state) => Assert.Single(SimEngine.Run(state).Branches);

    [Fact]
    public void PiercingWailOnAnEnemyGivesItsStrengthBackAsItsTurnEnds()
    {
        // Piercing Wail's -6 (PiercingWailPower 6, IsPositive false: Sign -1) weakens this turn's attack (10 - 6 = 4), then gives the 6 back.
        var enemy = Attacker(hit: 10);
        enemy.Powers = PowerSet.Empty.With(PowerId.Strength, amount: -6).With(PowerId.PiercingWail, amount: 6);
        var state = new SimState { Enemies = { enemy } };
        state.You.Hp = 60;
        var after = AfterTheTurn(state);
        Assert.Null(after.Unmodelled);
        Assert.Equal(4, after.Taken);
        Assert.False(after.Enemy(id: 0)!.Powers.Has(PowerId.PiercingWail));
        Assert.Equal(0, after.Enemy(id: 0)!.Powers[PowerId.Strength]);
        Assert.Null(after.RemovedByItsHook);
    }

    [Fact]
    public void FlexPotionOnYouTakesItsStrengthAwayAsYourTurnEnds()
    {
        // Flex Potion's 5 (IsPositive true: Sign 1): as your turn ends it takes the 5 away (-1 * 5), your own Strength left.
        var state = new SimState { Enemies = { Attacker(hit: 0) } };
        state.You.Hp = 60;
        state.You.Powers = PowerSet.Empty.With(PowerId.Strength, amount: 7).With(PowerId.FlexPotion, amount: 5);
        var after = AfterTheTurn(state);
        Assert.Null(after.Unmodelled);
        Assert.False(after.You.Powers.Has(PowerId.FlexPotion));
        Assert.Equal(2, after.You.Powers[PowerId.Strength]);
    }

    /// <summary>
    /// Piercing Wail as its card lands it (decision #496): PowerCmd.Apply&lt;PiercingWailPower&gt;(6) on every hittable enemy, its BeforeApplied's
    /// Strength -6 (SimAdapter.PowerTo: the Strength, its Temporary the class), the power itself kept by the Strength that landed.
    /// </summary>
    private static SimScript Wail(int amount) =>
        ScriptBuilder.Play(ScriptBuilder.Card("Piercing Wail", SimCardType.Skill), target: Who.None, plays: 1,
            new ApplyPowerAction(PowerId.Strength, -amount) { To = ApplyPowerAction.Where.AllEnemies, Debuff = true, Temporary = PowerId.PiercingWail });

    [Fact]
    public void PiercingWailPlayedGivesItsStrengthBackAsTheEnemiesTurnEnds()
    {
        // Its -6 weakens this turn's attack (10 - 6 = 4) and the game's PiercingWailPower 6 on the enemy gives it back as the enemies' turn ends
        // (TemporaryStrengthPower.AfterSideTurnEnd). Landed as Strength alone, the enemy kept its -6 into the turns after.
        var state = new SimState { Enemies = { Attacker(hit: 10) } };
        state.You.Hp = 60;
        var afterPlay = Assert.Single(ScriptBuilder.After(state, Wail(amount: 6))).Enemy(id: 0)!;
        Assert.Equal(-6, afterPlay.Powers[PowerId.Strength]);
        Assert.Equal(6, afterPlay.Powers[PowerId.PiercingWail]);
        var after = Assert.Single(SimEngine.Run(state, Wail(amount: 6)).Branches);
        Assert.Null(after.Unmodelled);
        Assert.Equal(4, after.Taken);
        Assert.False(after.Enemy(id: 0)!.Powers.Has(PowerId.PiercingWail));
        Assert.Equal(0, after.Enemy(id: 0)!.Powers[PowerId.Strength]);
    }

    [Fact]
    public void PiercingWailOnStrengthTheEnemyHadGivesBackWhatItTook()
    {
        // An enemy with Strength 6: the Wail takes it to 0 (StrengthPower goes, ShouldRemoveDueToAmount), and its turn's end gives the 6 back.
        var enemy = Attacker(hit: 10);
        enemy.Powers = PowerSet.Empty.With(PowerId.Strength, amount: 6);
        var state = new SimState { Enemies = { enemy } };
        state.You.Hp = 60;
        var after = Assert.Single(SimEngine.Run(state, Wail(amount: 6)).Branches);
        Assert.Equal(10, after.Taken);
        Assert.Equal(6, after.Enemy(id: 0)!.Powers[PowerId.Strength]);
    }

    [Fact]
    public void ArtifactTakesTheWholeWail()
    {
        // ArtifactPower takes the debuff (one charge): no Strength lands, so no PiercingWailPower either, and nothing is given back.
        var enemy = Attacker(hit: 10);
        enemy.Powers = PowerSet.Empty.With(PowerId.Artifact, amount: 1);
        var state = new SimState { Enemies = { enemy } };
        state.You.Hp = 60;
        var afterPlay = Assert.Single(ScriptBuilder.After(state, Wail(amount: 6))).Enemy(id: 0)!;
        Assert.False(afterPlay.Powers.Has(PowerId.Strength));
        Assert.False(afterPlay.Powers.Has(PowerId.PiercingWail));
        Assert.False(afterPlay.Powers.Has(PowerId.Artifact));
        var after = Assert.Single(SimEngine.Run(state, Wail(amount: 6)).Branches);
        Assert.Equal(10, after.Taken);
        Assert.False(after.Enemy(id: 0)!.Powers.Has(PowerId.Strength));
    }

    [Fact]
    public void SetupStrikesStrengthCountsForTheRestOfYourTurnThenGoes()
    {
        // SetupStrikePower 2 on you (IsPositive true): its Strength raises the hit after it in the same turn (a replay's, an auto-play's: 5 + 2), and
        // your turn's end takes it away. Landed as nothing before, the hit after it dealt 5.
        var state = new SimState { Enemies = { Attacker(hit: 0) } };
        state.You.Hp = 60;
        var play = ScriptBuilder.Play(ScriptBuilder.Card("Setup Strike"), target: 0, plays: 1,
            new ApplyPowerAction(PowerId.Strength, Amount: 2) { To = ApplyPowerAction.Where.You, Temporary = PowerId.SetupStrike },
            ScriptBuilder.Attack(baseDamage: 5));
        var afterPlay = Assert.Single(ScriptBuilder.After(state, play));
        Assert.Equal(33, afterPlay.Enemy(id: 0)!.Hp);
        Assert.Equal(2, afterPlay.You.Powers[PowerId.SetupStrike]);
        var after = Assert.Single(SimEngine.Run(state, play).Branches);
        Assert.False(after.You.Powers.Has(PowerId.SetupStrike));
        Assert.Equal(0, after.You.Powers[PowerId.Strength]);
    }

    [Fact]
    public void AHooksTemporaryStrengthLossIsKeptAndGivenBack()
    {
        // A read hook's PowerCmd.Apply of a temporary Strength loss (Monarch's Gaze's MonarchsGazeStrengthDownPower, read as the Strength it gives:
        // HookReader's ApplyPowerStep with its Temporary): the power is kept by the Strength that landed, and gives it back as the enemies' turn ends.
        var step = new ApplyPowerStep(PowerId.Strength.Name, HookTarget.AllEnemies, new HookConstant(-3m)) { Debuff = true, Temporary = PowerId.MonarchsGazeStrengthDown.Name };
        var model = new ReadModel(new ModelSpec("TestGazingPower", ModelKind.Power, new[] { new HookProgram(HookName.AfterCardPlayed, new HookStep[] { step }) }));
        var state = new SimState { Enemies = { Attacker(hit: 10) } };
        state.You.Hp = 60;
        state.You.Powers = state.You.Powers.With(new PowerId("TestGazingPower"), amount: 1);
        var played = new SimCardPlay(new SimCard("Played", SimCardType.Skill), Owner: Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        var afterHook = Assert.Single(model.AfterCardPlayed(state, Who.You, played));
        Assert.Equal(-3, afterHook.Enemy(id: 0)!.Powers[PowerId.Strength]);
        Assert.Equal(3, afterHook.Enemy(id: 0)!.Powers[PowerId.MonarchsGazeStrengthDown]);
        afterHook.You.Powers = afterHook.You.Powers.Without(new PowerId("TestGazingPower"));
        var after = Assert.Single(SimEngine.Run(afterHook).Branches);
        Assert.Equal(7, after.Taken);
        Assert.False(after.Enemy(id: 0)!.Powers.Has(PowerId.MonarchsGazeStrengthDown));
        Assert.Equal(0, after.Enemy(id: 0)!.Powers[PowerId.Strength]);
    }

    /// <summary>
    /// An enemy's move applying a temporary Strength or Dexterity power (decision #499): SimAdapter.Moves translates PowerCmd.Apply of the class into its
    /// stat with the class as MovePowerAction.Temporary, as a card's. No move in the game does this today, so the move is made up.
    /// </summary>
    private static SimEnemy Flexing(int hit, int flex) => new()
    {
        Id = 0, Name = "E0", Hp = 40, Hits = new() { hit }, Intent = new List<IntentHit> { new(Base: hit) }, IntendsToAttack = true,
        Move = new SimAction[] { new MovePowerAction(PowerId.Strength, flex, To: new[] { 0 }, Debuff: false) { Temporary = PowerId.FlexPotion }, new MoveAttackAction(FirstHit: 0, Hits: 1) },
    };

    [Fact]
    public void AMovesTemporaryStrengthRaisesItsHitAndGoesAsTheEnemiesTurnEnds()
    {
        // FlexPotionPower 4 on itself before its attack: the hit after it is 10 + 4, and the power itself is on it, so its AfterSideTurnEnd takes the 4
        // away as the enemies' turn ends. Landed as the class alone (before), its BeforeApplied unread, the hit was 10 and no Strength came.
        var state = new SimState { Enemies = { Flexing(hit: 10, flex: 4) } };
        state.You.Hp = 60;
        var after = AfterTheTurn(state);
        Assert.Null(after.Unmodelled);
        Assert.Equal(14, after.Taken);
        Assert.False(after.Enemy(id: 0)!.Powers.Has(PowerId.FlexPotion));
        Assert.Equal(0, after.Enemy(id: 0)!.Powers[PowerId.Strength]);
    }

    [Fact]
    public void AMovesTemporaryStrengthLossOnYouIsKeptPastTheEnemiesTurn()
    {
        // PiercingWailPower 3 on you from an enemy's move: Strength -3 and the power kept by it, its turn's end yours (past the enemy turn: still on).
        var enemy = Attacker(hit: 5);
        enemy.Move = new SimAction[]
        {
            new MoveAttackAction(FirstHit: 0, Hits: 1),
            new MovePowerAction(PowerId.Strength, Amount: -3, To: new[] { Who.You }, Debuff: true) { Temporary = PowerId.PiercingWail },
        };
        var state = new SimState { Enemies = { enemy } };
        state.You.Hp = 60;
        var after = AfterTheTurn(state);
        Assert.Null(after.Unmodelled);
        Assert.Equal(5, after.Taken);
        Assert.Equal(-3, after.You.Powers[PowerId.Strength]);
        Assert.Equal(3, after.You.Powers[PowerId.PiercingWail]);
        // Artifact on you takes the debuff whole: neither the Strength nor the power.
        state.You.Powers = PowerSet.Empty.With(PowerId.Artifact, amount: 1);
        var blocked = AfterTheTurn(state);
        Assert.False(blocked.You.Powers.Has(PowerId.Strength));
        Assert.False(blocked.You.Powers.Has(PowerId.PiercingWail));
        Assert.False(blocked.You.Powers.Has(PowerId.Artifact));
    }

    /// <summary>
    /// A temporary Focus power as its card lands it (decision #620: read from TemporaryFocusPower.BeforeApplied, PowerCmd.Apply&lt;FocusPower&gt;(target, Sign
    /// × amount, applier)): the Focus, the power itself kept by the Focus that landed; your orbs' values move with it (the game's read Focus live:
    /// OrbModel.PassiveVal through Hook.ModifyOrbValue); its AfterSideTurnEnd, read from its code, takes the Focus back as your turn ends, after the orbs'
    /// passives.
    /// </summary>
    private static SimScript Hotfix(int amount) =>
        ScriptBuilder.Play(ScriptBuilder.Card("Hotfix", SimCardType.Skill), target: Who.None, plays: 1,
            new OrbAction(OrbAction.Op.Channel) { Orb = OrbKind.Lightning },
            new ApplyPowerAction(PowerId.Focus, amount) { To = ApplyPowerAction.Where.You, Temporary = PowerId.Hotfix });

    private static SimState Defect()
    {
        var state = new SimState { Enemies = { Attacker(hit: 0) } };
        state.You.Hp = 60;
        state.You.OrbCapacity = 3;
        return state;
    }

    [Fact]
    public void HotfixsFocusMovesYourOrbsForTheRestOfTheTurnThenGoes()
    {
        // Lightning channelled at Focus 0 (3 passive, 8 evoke), then Hotfix's 2: the orb is 5 and 10 at once, and its passive as your turn ends hits
        // for 5 (40 - 5). Then HotfixPower's AfterSideTurnEnd takes the 2 back: Focus 0, the orb 3 and 8 again, the power gone.
        var afterPlay = Assert.Single(ScriptBuilder.After(Defect(), Hotfix(amount: 2)));
        Assert.Equal(2, afterPlay.You.Focus);
        Assert.Equal(2, afterPlay.You.Powers[PowerId.Hotfix]);
        Assert.Equal((5, 10), (afterPlay.You.Orbs[0].Passive, afterPlay.You.Orbs[0].Evoke));
        var after = Assert.Single(SimEngine.Run(Defect(), Hotfix(amount: 2)).Branches);
        Assert.Null(after.Unmodelled);
        Assert.Equal(35, after.Enemy(id: 0)!.Hp);
        Assert.False(after.You.Powers.Has(PowerId.Hotfix));
        Assert.Equal(0, after.You.Focus);
        Assert.Equal((3, 8), (after.You.Orbs[0].Passive, after.You.Orbs[0].Evoke));
    }

    [Fact]
    public void HyperbeamsFocusLossOnTheBoardComesBackAsYourTurnEnds()
    {
        // Hyperbeam's HyperbeamFocusDownPower 3 already on you (IsPositive false: Sign -1) with the Focus -3 it gave: your turn's end gives the 3 back.
        // Its AfterPowerAmountChanged unread before (the Focus "applied by someone else"), its turn's end wasn't run, and you kept the -3.
        var state = Defect();
        state.You.Powers = PowerSet.Empty.With(PowerId.Focus, amount: -3).With(PowerId.HyperbeamFocusDown, amount: 3);
        var after = AfterTheTurn(state);
        Assert.Null(after.Unmodelled);
        Assert.False(after.You.Powers.Has(PowerId.HyperbeamFocusDown));
        Assert.Equal(0, after.You.Focus);
    }

    [Fact]
    public void ArtifactTakesHyperbeamsFocusLossWhole()
    {
        // Hyperbeam's power is a debuff (IsPositive false): Artifact takes it whole, so no Focus is lost and no power is kept. Landed as plain Focus (before decision #620),
        // the Focus was lost whatever you had.
        var state = Defect();
        state.You.Powers = PowerSet.Empty.With(PowerId.Artifact, amount: 1);
        var play = ScriptBuilder.Play(ScriptBuilder.Card("Hyperbeam", SimCardType.Skill), target: Who.None, plays: 1,
            new ApplyPowerAction(PowerId.Focus, -3) { To = ApplyPowerAction.Where.You, Debuff = true, Temporary = PowerId.HyperbeamFocusDown });
        var afterPlay = Assert.Single(ScriptBuilder.After(state, play));
        Assert.False(afterPlay.You.Powers.Has(PowerId.Focus));
        Assert.False(afterPlay.You.Powers.Has(PowerId.HyperbeamFocusDown));
        Assert.False(afterPlay.You.Powers.Has(PowerId.Artifact));
    }

    [Theory]
    [InlineData(1, 2, 1)]
    [InlineData(2, 3, 1)]
    [InlineData(3, 3, 2)]
    public void AStepAskedAtTheMovesStartIsntChangedByTheStepBeforeIt(int hive, int hiveAfter, int strength)
    {
        // Pheromone Spit: below 3 Personal Hive, one more and 1 Strength; else 2 Strength. The hive at 2 becomes 3 after its first step, and the Strength
        // steps are still decided by the 2 it had.
        var below = new CountCondition(SimCounted.MonsterPower, SimCompare.Less, Than: 3) { Power = PowerId.PersonalHive };
        var enemy = new SimEnemy { Id = 0, Name = "Entomancer", Hp = 40, Hits = new(), IntendsToAttack = false };
        enemy.Powers = PowerSet.Empty.With(PowerId.PersonalHive, hive);
        enemy.Move = new SimAction[]
        {
            new WhenAction(below, new SimAction[] { new MovePowerAction(PowerId.PersonalHive, Amount: 1, To: new[] { 0 }, Debuff: false) }),
            new WhenAction(below, new SimAction[] { new MovePowerAction(PowerId.Strength, Amount: 1, To: new[] { 0 }, Debuff: false) }) { AskedAtMoveStart = true },
            new WhenAction(new NotCondition(below), new SimAction[] { new MovePowerAction(PowerId.Strength, Amount: 2, To: new[] { 0 }, Debuff: false) }) { AskedAtMoveStart = true },
        };
        var state = new SimState { Enemies = { enemy } };
        state.You.Hp = 60;
        var after = AfterTheTurn(state).Enemy(id: 0)!;
        Assert.Equal(hiveAfter, after.Powers[PowerId.PersonalHive]);
        Assert.Equal(strength, after.Powers[PowerId.Strength]);
    }
}
