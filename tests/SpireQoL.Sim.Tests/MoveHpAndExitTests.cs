using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A monster's move's HP, deaths, escapes and powers taken away, read from its code (decision #417; decompile v0.114.0: CreatureCmd.Heal,
/// CreatureCmd.SetMaxHp / SetMaxAndCurrentHp, CreatureCmd.Kill, CreatureCmd.Escape, PowerCmd.Remove): each runs as its step does in the enemy turn, so
/// what comes after it in the turn (a later enemy's hit, the fight ending, a hit reading the power) sees the board the game has then.
/// </summary>
public class MoveHpAndExitTests
{
    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.Enemies.AddRange(enemies);
        return state;
    }

    private static SimEnemy Mover(int id, int hp, int? maxHp, params SimAction[] move) => new() { Id = id, Name = $"Mover{id}", Hp = hp, MaxHp = maxHp, Move = move };

    private static SimEnemy Biter(int id, int hit) => new() { Id = id, Name = $"Biter{id}", Hp = 30, Hits = new() { hit } };

    [Fact]
    public void AHealIsCappedAtTheEnemysMaxHp()
    {
        // Knowledge Demon's Ponder heals 30: from 50 of 70, to 70.
        var branch = Assert.Single(SimEngine.Run(Fight(Mover(id: 0, hp: 50, maxHp: 70, new MoveHealAction(Amount: 30, To: new[] { 0 })))).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal(70, branch.Enemy(id: 0)!.Hp);
        var partial = Assert.Single(SimEngine.Run(Fight(Mover(id: 0, hp: 20, maxHp: 70, new MoveHealAction(Amount: 30, To: new[] { 0 })))).Branches);
        Assert.Equal(50, partial.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void AHealOfAnEnemyWhoseMaxHpIsntReadIsUnknown()
    {
        var outcome = SimEngine.Run(Fight(Mover(id: 0, hp: 50, maxHp: null, new MoveHealAction(Amount: 30, To: new[] { 0 }))));
        Assert.True(outcome.AnyUnmodelled);
    }

    [Fact]
    public void SettingMaxHpLowersTheHpAboveIt()
    {
        // Creature.SetMaxHpInternal lowers the HP to the max with nothing told (CreatureCmd.SetMaxHp tells no HP change): known, not a gap.
        var branch = Assert.Single(SimEngine.Run(Fight(Mover(id: 0, hp: 60, maxHp: 70, new MoveSetHpAction(Amount: 40, To: new[] { 0 }, Current: false)))).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal((40, 40), (branch.Enemy(id: 0)!.MaxHp!.Value, branch.Enemy(id: 0)!.Hp));
    }

    [Fact]
    public void SettingTheHpLowerIsToldAsItsChange()
    {
        // CreatureCmd.SetMaxAndCurrentHp to 25 from 60 of 70: SetMaxHp lowers the HP to the new max unheard, then SetCurrentHp has no change to tell
        // (decision #424; HpChangeSignTests holds what is told), so a lower HP set is known, as a heal is.
        var branch = Assert.Single(SimEngine.Run(Fight(Mover(id: 0, hp: 60, maxHp: 70, new MoveSetHpAction(Amount: 25, To: new[] { 0 }, Current: true)))).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal((25, 25), (branch.Enemy(id: 0)!.MaxHp!.Value, branch.Enemy(id: 0)!.Hp));
    }

    [Fact]
    public void SettingMaxAndCurrentHpSetsBoth()
    {
        var branch = Assert.Single(SimEngine.Run(Fight(Mover(id: 0, hp: 10, maxHp: 20, new MoveSetHpAction(Amount: 45, To: new[] { 0 }, Current: true)))).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.Equal((45, 45), (branch.Enemy(id: 0)!.MaxHp!.Value, branch.Enemy(id: 0)!.Hp));
    }

    [Fact]
    public void AnHpARollSetsIsARollFromThere()
    {
        // Tough Egg's hatch (decision #592): its hatchling's HP a roll between bounds read from its code. The enemy turn after a play doesn't branch on it
        // (decision #593): the HP is set as a roll (the least stands for none), and the turn stays known while nothing reads or changes it.
        var rolled = new MoveSetHpAction(Amount: 19, To: new[] { 0 }, Current: true) { Rolled = new[] { 19, 20, 21, 22 } };
        var branch = Assert.Single(SimEngine.Run(Fight(Mover(id: 0, hp: 15, maxHp: 15, rolled), Biter(id: 1, hit: 5))).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.True(branch.Enemy(id: 0)!.HpRolled);
        Assert.Equal((19, 19), (branch.Enemy(id: 0)!.MaxHp!.Value, branch.Enemy(id: 0)!.Hp));
        Assert.Equal(5, branch.Taken);
    }

    [Fact]
    public void AnHpSetToANumberIsKnownAgain()
    {
        // SetMaxAndCurrentHp to a number on a creature whose HP was a roll: both known from there (decision #593).
        var mover = Mover(id: 0, hp: 19, maxHp: 19, new MoveSetHpAction(Amount: 30, To: new[] { 0 }, Current: true));
        mover.HpRolled = true;
        var branch = Assert.Single(SimEngine.Run(Fight(mover)).Branches);
        Assert.Null(branch.Unmodelled);
        Assert.False(branch.Enemy(id: 0)!.HpRolled);
        Assert.Equal(30, branch.Enemy(id: 0)!.Hp);
    }

    [Fact]
    public void AHealOrAMaxHpSetOfAnHpThatsARollIsUnknown()
    {
        // What a heal or a max HP set leaves of an HP that's a roll depends on the roll (decision #593).
        foreach (var change in new SimAction[] { new MoveHealAction(Amount: 5, To: new[] { 0 }), new MoveSetHpAction(Amount: 20, To: new[] { 0 }, Current: false) })
        {
            var mover = Mover(id: 0, hp: 19, maxHp: 19, change);
            mover.HpRolled = true;
            Assert.Contains("is a roll", Assert.Single(SimEngine.Run(Fight(mover)).Branches).Unmodelled);
        }
    }

    [Fact]
    public void AnHpTestOfAnHpThatsARollIsUnknown()
    {
        // A move that tests its own HP (a conditional move's CurrentHp: SimCounted.MonsterHp) can't tell it when it's a roll (decision #593).
        var test = new WhenAction(new CountCondition(SimCounted.MonsterHp, SimCompare.Equal, Than: 0), new SimAction[] { new MoveHealAction(Amount: 1, To: new[] { 1 }) });
        var mover = Mover(id: 0, hp: 19, maxHp: 19, test);
        mover.HpRolled = true;
        Assert.Contains("is a roll", Assert.Single(SimEngine.Run(Fight(mover, Biter(id: 1, hit: 5))).Branches).Unmodelled);
    }

    [Fact]
    public void AMonsterThatKillsItselfIsDeadForTheRestOfTheTurn()
    {
        // Gas Bomb explodes and dies: the enemy after it still attacks, and the bomb is dead with its death handled.
        var branch = Assert.Single(SimEngine.Run(Fight(Mover(id: 0, hp: 10, maxHp: 10, new MoveKillAction(To: new[] { 0 })), Biter(id: 1, hit: 5))).Branches);
        Assert.False(branch.Enemy(id: 0)!.Alive);
        Assert.True(branch.Enemy(id: 0)!.DeathHandled);
        Assert.Equal(50 - 5, branch.You.Hp);
    }

    [Fact]
    public void TheLastMonsterKillingItselfEndsTheFight()
    {
        // Waterfall Giant's Explode: its attack, then its own death; with no one else left, the fight is over.
        var giant = Mover(id: 0, hp: 10, maxHp: 10, new MoveAttackAction(FirstHit: 0, Hits: 1), new MoveKillAction(To: new[] { 0 }));
        giant.Hits = new() { 7 };
        var branch = Assert.Single(SimEngine.Run(Fight(giant)).Branches);
        Assert.False(branch.Enemy(id: 0)!.Alive);
        Assert.Equal(50 - 7, branch.You.Hp);
    }

    [Fact]
    public void AnEscapedMonsterLeavesWithItsPowersAndNoDeath()
    {
        // Fat Gremlin flees: gone from the fight with its powers, no death's hooks.
        var gremlin = Mover(id: 0, hp: 15, maxHp: 15, new MoveEscapeAction(To: new[] { 0 }));
        gremlin.Powers = gremlin.Powers.With(PowerId.Strength, amount: 2);
        var branch = Assert.Single(SimEngine.Run(Fight(gremlin, Biter(id: 1, hit: 4))).Branches);
        var gone = branch.Enemy(id: 0)!;
        Assert.Equal((false, true, 0), (gone.Alive, gone.Escaped, gone.Powers[PowerId.Strength]));
        Assert.Equal(50 - 4, branch.You.Hp);
    }

    [Fact]
    public void APowerTakenAwayBeforeAnAttackIsntInIt()
    {
        // A power off the monster before its hit lands (the hit worked out through the damage pipeline as it lands): its Strength gone, the hit its base.
        var mover = Mover(id: 0, hp: 30, maxHp: 30, new MoveRemovePowerAction(PowerId.Strength, To: new[] { 0 }), new MoveAttackAction(FirstHit: 0, Hits: 1));
        mover.Powers = mover.Powers.With(PowerId.Strength, amount: 3);
        mover.Intent = new List<IntentHit> { new(Base: 6) };
        mover.Hits = new() { 9 };
        var branch = Assert.Single(SimEngine.Run(Fight(mover)).Branches);
        Assert.Equal(0, branch.Enemy(id: 0)!.Powers[PowerId.Strength]);
        Assert.Equal(50 - 6, branch.You.Hp);
    }
}

/// <summary>
/// A move's loop taking off its creature every power its filter of their classes lets through (decision #423; decompile v0.114.0: ToughEgg.HatchMove's
/// foreach over Powers.Where(p =&gt; !(p is MinionPower) &amp;&amp; !(p is ImpaledPower)), PowerCmd.Remove(item)): every power it holds as the step runs, a
/// play's included, but the kept classes.
/// </summary>
public class MoveRemovePowersTests
{
    [Fact]
    public void EveryPowerButTheKeptClassesGoes()
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 50;
        var egg = new SimEnemy { Id = 0, Name = "ToughEgg", Hp = 15, MaxHp = 15,
            Move = new SimAction[] { new MoveRemovePowersAction(Kept: new[] { PowerId.Minion, PowerId.Impaled }, To: new[] { 0 }) } };
        egg.Powers = egg.Powers.With(PowerId.Weak, amount: 2).With(PowerId.Minion, amount: 1).With(PowerId.Vulnerable, amount: 1).With(PowerId.Strength, amount: 3);
        // The Ovicopter that laid it: a Minion alone is no fight to go on with (CombatManager.IsEnding).
        state.Enemies.Add(egg);
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "Ovicopter", Hp = 40 });
        var after = Assert.Single(SimEngine.Run(state).Branches).Enemy(id: 0)!;
        Assert.Equal(new[] { PowerId.Minion }, after.Powers.Items.Select(power => power.Name));
    }
}
