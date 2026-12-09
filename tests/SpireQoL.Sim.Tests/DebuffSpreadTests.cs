using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A spread of the play's target's debuffs onto the other enemies (Misery.OnPlay, decision #293): before its attack the code takes each power on
/// the target whose amount is a debuff (TypeForCurrentAmount == Debuff, PowerModel.GetTypeForAmount: its Type, or a counter that can go below 0
/// below 0, read from each class's code: ReadModels/power-rules.json), with its amount; after it, onto every hittable enemy but the target, enemy
/// by enemy, each as PowerCmd applies it (ModifyAmount of one already there, Apply of a clone: Artifact takes a debuff either way).
/// </summary>
public class DebuffSpreadTests
{
    private static SimEnemy Enemy(int id, int hp = 50) => new() { Id = id, Name = $"E{id}", Hp = hp };

    /// <summary>The state right after the play: the enemies' turn's end ticks their Vulnerable and Weak down (WeakPower.AfterSideTurnEnd).</summary>
    private static SimState AfterThePlay(SimState state, SimPlay play)
    {
        SimEngine.ApplyPlayTo(state, play, out var branches, out _);
        return Assert.Single(branches);
    }

    private static SimPlay Misery(int damage = 7) => new()
    {
        Name = "Misery", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = 0,
        Body = { new KeepTargetDebuffsAction(), ScriptBuilder.Attack(baseDamage: damage, mode: SimPlay.Target.Single), new SpreadKeptDebuffsAction() },
    };

    [Fact]
    public void TheTargetsDebuffsGoOntoEveryOtherEnemy()
    {
        // Vulnerable 2 and Weak 1 on the target, Strength 3 (a buff) not taken; Weak 1 already on the other stacks to 2; the target keeps its own.
        var state = new SimState { Enemies = { Enemy(id: 0), Enemy(id: 1), Enemy(id: 2) } };
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Vulnerable, amount: 2).With(PowerId.Weak, amount: 1).With(PowerId.Strength, amount: 3);
        state.Enemies[1].Powers = PowerSet.Empty.With(PowerId.Weak, amount: 1);
        var branch = AfterThePlay(state, Misery());
        Assert.Null(branch.Unmodelled);
        Assert.Equal(2, branch.Enemy(id: 1)!.Powers[PowerId.Vulnerable]);
        Assert.Equal(2, branch.Enemy(id: 1)!.Powers[PowerId.Weak]);
        Assert.Equal(0, branch.Enemy(id: 1)!.Powers[PowerId.Strength]);
        Assert.Equal(2, branch.Enemy(id: 2)!.Powers[PowerId.Vulnerable]);
        Assert.Equal(1, branch.Enemy(id: 2)!.Powers[PowerId.Weak]);
        Assert.Equal(2, branch.Enemy(id: 0)!.Powers[PowerId.Vulnerable]);
        Assert.Equal(1, branch.Enemy(id: 0)!.Powers[PowerId.Weak]);
    }

    [Fact]
    public void StrengthBelowZeroIsADebuffAndArtifactTakesTheFirst()
    {
        // StrengthPower can go below 0 and is a counter: -2 is a debuff (GetTypeForAmount). The other enemy's Artifact takes the first debuff
        // spread (Vulnerable, the target's first), and the Strength lands.
        var state = new SimState { Enemies = { Enemy(id: 0), Enemy(id: 1) } };
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Vulnerable, amount: 1).With(PowerId.Strength, amount: -2);
        state.Enemies[1].Powers = PowerSet.Empty.With(PowerId.Artifact, amount: 1);
        var branch = Assert.Single(SimEngine.Run(state, Misery()).Branches);
        Assert.Equal(0, branch.Enemy(id: 1)!.Powers[PowerId.Vulnerable]);
        Assert.Equal(-2, branch.Enemy(id: 1)!.Powers[PowerId.Strength]);
        Assert.False(branch.Enemy(id: 1)!.Powers.Has(PowerId.Artifact));
    }

    [Fact]
    public void TheDebuffsAreTakenBeforeTheAttackAndSpreadAfterIt()
    {
        // The target dies to the attack: its debuffs, taken before it, still spread; an enemy the attack killed isn't hittable and gets none.
        var state = new SimState { Enemies = { Enemy(id: 0, hp: 5), Enemy(id: 1) } };
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Vulnerable, amount: 3);
        var branch = AfterThePlay(state, Misery(damage: 10));
        Assert.False(branch.Enemy(id: 0)!.Alive);
        Assert.Equal(3, branch.Enemy(id: 1)!.Powers[PowerId.Vulnerable]);
    }

    [Fact]
    public void APiercingWailedTargetsLossSpreadsAsPiercingWail()
    {
        // Piercing Wail's power is a debuff (TemporaryStrengthPower.Type: its class's IsPositive is false, decision #670), so Misery's
        // TypeForCurrentAmount takes it, adds its 6 to the Strength it took (InternallyAppliedPower: -6 + 6, none spread) and spreads Piercing Wail
        // itself (decision #672): its BeforeApplied lands Strength -6 on the other enemy, the power kept beside it, given back as the enemies' turn ends.
        var state = new SimState { Enemies = { Enemy(id: 0), Enemy(id: 1) } };
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Vulnerable, amount: 1).With(PowerId.Strength, amount: -6).With(PowerId.PiercingWail, amount: 6);
        Assert.True(SimModels.IsDebuffAt(PowerId.PiercingWail, amount: 6));
        Assert.Equal(PowerId.Strength, SimModels.AppliesInside(PowerId.PiercingWail));
        var branch = AfterThePlay(state, Misery());
        Assert.Null(branch.Unmodelled);
        var other = branch.Enemy(id: 1)!.Powers;
        Assert.Equal(1, other[PowerId.Vulnerable]);
        Assert.Equal(-6, other[PowerId.Strength]);
        Assert.Equal(6, other[PowerId.PiercingWail]);
        Assert.Equal(new[] { PowerId.Vulnerable, PowerId.Strength, PowerId.PiercingWail }, other.Items.Select(entry => entry.Name));
        // The target keeps its own.
        Assert.Equal(-6, branch.Enemy(id: 0)!.Powers[PowerId.Strength]);
    }

    [Fact]
    public void ALastingLossBesideAPiercingWailSpreadsOnlyItsOwnPart()
    {
        // Strength -8 on the target, 6 of it Piercing Wail's: Misery keeps Strength -8 + 6 = -2 and Piercing Wail 6, so the other enemy gets the
        // lasting -2 and Piercing Wail's -6 (Strength -8 there too), and only the -6 comes back as the enemies' turn ends.
        var state = new SimState { Enemies = { Enemy(id: 0), Enemy(id: 1) } };
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Strength, amount: -8).With(PowerId.PiercingWail, amount: 6);
        var branch = AfterThePlay(state, Misery());
        Assert.Null(branch.Unmodelled);
        Assert.Equal(-8, branch.Enemy(id: 1)!.Powers[PowerId.Strength]);
        Assert.Equal(6, branch.Enemy(id: 1)!.Powers[PowerId.PiercingWail]);
    }

    [Fact]
    public void AStrengthLossTurnedIntoAGainSpreadsAsAGainThatArtifactLetsThrough()
    {
        // An enemy at Strength 3 Piercing Wailed is at -3: Misery keeps -3 + 6 = 3 and spreads it as Strength 3 (no debuff, so the other enemy's
        // Artifact lets it through: ArtifactPower tests GetTypeForAmount) and then Piercing Wail, whose Strength -6 Artifact takes.
        var state = new SimState { Enemies = { Enemy(id: 0), Enemy(id: 1) } };
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Strength, amount: -3).With(PowerId.PiercingWail, amount: 6);
        state.Enemies[1].Powers = PowerSet.Empty.With(PowerId.Artifact, amount: 1);
        var branch = AfterThePlay(state, Misery());
        Assert.Null(branch.Unmodelled);
        Assert.Equal(3, branch.Enemy(id: 1)!.Powers[PowerId.Strength]);
        Assert.False(branch.Enemy(id: 1)!.Powers.Has(PowerId.PiercingWail));
        Assert.False(branch.Enemy(id: 1)!.Powers.Has(PowerId.Artifact));
    }

    [Fact]
    public void APiercingWailAlreadyThereGetsMore()
    {
        // The other enemy already Piercing Wailed: PowerCmd.FindExistingInstanceForStacking finds it, so Misery's ModifyAmount adds 6 to it, and its
        // AfterPowerAmountChanged lands 6 more Strength loss: Piercing Wail 12, Strength -12.
        var state = new SimState { Enemies = { Enemy(id: 0), Enemy(id: 1) } };
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Strength, amount: -6).With(PowerId.PiercingWail, amount: 6);
        state.Enemies[1].Powers = PowerSet.Empty.With(PowerId.Strength, amount: -6).With(PowerId.PiercingWail, amount: 6);
        var branch = AfterThePlay(state, Misery());
        Assert.Equal(-12, branch.Enemy(id: 1)!.Powers[PowerId.Strength]);
        Assert.Equal(12, branch.Enemy(id: 1)!.Powers[PowerId.PiercingWail]);
    }

    [Fact]
    public void AGainIsNoDebuffToSpread()
    {
        // Flex Potion's (IsPositive true) is a buff, taken by nothing.
        Assert.False(SimModels.IsDebuffAt(PowerId.FlexPotion, amount: 2));
        var flexed = new SimState { Enemies = { Enemy(id: 0), Enemy(id: 1) } };
        flexed.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Vulnerable, amount: 1).With(PowerId.Strength, amount: 2).With(PowerId.FlexPotion, amount: 2);
        var flexedBranch = AfterThePlay(flexed, Misery());
        Assert.Null(flexedBranch.Unmodelled);
        Assert.Equal(1, flexedBranch.Enemy(id: 1)!.Powers[PowerId.Vulnerable]);
        Assert.False(flexedBranch.Enemy(id: 1)!.Powers.Has(PowerId.FlexPotion));
    }

    [Fact]
    public void NoDebuffsOnTheTargetSpreadsNothing()
    {
        var state = new SimState { Enemies = { Enemy(id: 0), Enemy(id: 1) } };
        state.Enemies[0].Powers = PowerSet.Empty.With(PowerId.Strength, amount: 2);
        var branch = Assert.Single(SimEngine.Run(state, Misery()).Branches);
        Assert.Equal(0, branch.Enemy(id: 1)!.Powers.Count);
    }
}
