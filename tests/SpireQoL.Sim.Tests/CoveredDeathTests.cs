using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A player's death told to the AfterDeath listeners in a simulation (CreatureCmd.Kill: Hook.AfterDeath once the damage's results loop is over), and
/// Covered as its code ends: its AfterDeath takes it off as the player who gave it dies, its AfterRemoved takes its owner off that player's Intercept
/// unless another copy on its owner has the same applier, and takes the Intercept off once it covers no one (InterceptPower.IsCovering); Intercept's
/// AfterRemoved takes off every teammate's Covered its owner gave.
/// </summary>
public class CoveredDeathTests
{
    /// <summary>An enemy whose one hit goes through the damage pipeline as it lands (its intent), for every player alike.</summary>
    private static SimEnemy Attacker(int id, int hit, int teammates) => new()
    {
        Id = id, Name = $"E{id}", Hp = 50, Hits = new() { hit }, Intent = new List<IntentHit> { new(Base: hit) }, IntendsToAttack = true,
        TeammateHits = Enumerable.Range(0, teammates).Select(_ => new List<int> { hit }).ToList(),
    };

    private static SimState Board(int teammates, params SimEnemy[] enemies)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 40;
        state.You.MaxHp = 70;
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 0 });
        state.Enemies.AddRange(enemies);
        return state;
    }

    [Fact]
    public void YourCoverEndsAsTheTeammateCoveringYouDies()
    {
        // Teammate 0 covers you and has 5 HP: the first enemy's 10 is nothing to you (Covered) and 20 to them (Intercept: one covered, doubled), which
        // kills them; their death takes your Covered off (CoveredPower.AfterDeath: creature == base.Applier), so the second enemy's 7 lands on you.
        var state = Board(teammates: 1, Attacker(id: 1, hit: 10, teammates: 1), Attacker(id: 2, hit: 7, teammates: 1));
        state.Teammates[0].Hp = 5;
        CoveredBoard.Cover(state, covered: Who.You, coverer: Who.Teammate(teammateIndex: 0));
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.True(after.Teammates[0].Died);
        Assert.Null(after.Unmodelled);
        Assert.Equal(7, after.You.Taken);
        Assert.False(after.You.Powers.Has(PowerId.Covered));
    }

    [Fact]
    public void ACoveredTeammateAfterTheirCovererInTheSameHitIsStillCoveredForIt()
    {
        // One hit is one CreatureCmd.Damage of every living player, its deaths killed after its results loop: teammate 1, covered by teammate 0, takes
        // nothing of the hit that kills teammate 0, then the next enemy's 6 in full.
        var state = Board(teammates: 2, Attacker(id: 1, hit: 10, teammates: 2), Attacker(id: 2, hit: 6, teammates: 2));
        state.Teammates[0].Hp = 5;
        CoveredBoard.Cover(state, covered: Who.Teammate(teammateIndex: 1), coverer: Who.Teammate(teammateIndex: 0));
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.True(after.Teammates[0].Died);
        Assert.Null(after.Unmodelled);
        Assert.Equal(6, after.Teammates[1].Taken);
        Assert.Equal(16, after.You.Taken);
    }

    [Fact]
    public void ADeathAFairyHoldsBackLeavesTheCoverOn()
    {
        // CoveredPower.AfterDeath: !wasRemovalPrevented. Their Fairy in a Bottle heals them from 0: no death, the cover stays.
        var state = Board(teammates: 1, Attacker(id: 1, hit: 10, teammates: 1), Attacker(id: 2, hit: 7, teammates: 1));
        state.Teammates[0].Hp = 5;
        state.Teammates[0].Fairies = 1;
        state.Teammates[0].FairyHeal = 18;
        CoveredBoard.Cover(state, covered: Who.You, coverer: Who.Teammate(teammateIndex: 0));
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.False(after.Teammates[0].Died);
        Assert.Equal(0, after.You.Taken);
    }

    [Fact]
    public void TwoCoverersOneDiesTheOtherStillCovers()
    {
        // Covered twice on you (teammates 0 and 1): teammate 0's death takes its copy off and you off its Intercept; teammate 1's copy still zeroes the
        // second enemy's hit, and teammate 1's Intercept still counts you.
        var state = Board(teammates: 2, Attacker(id: 1, hit: 10, teammates: 2), Attacker(id: 2, hit: 7, teammates: 2));
        state.Teammates[0].Hp = 5;
        CoveredBoard.Cover(state, covered: Who.You, coverer: Who.Teammate(teammateIndex: 0));
        CoveredBoard.Cover(state, covered: Who.You, coverer: Who.Teammate(teammateIndex: 1));
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.True(after.Teammates[0].Died);
        Assert.Null(after.Unmodelled);
        Assert.Equal(0, after.You.Taken);
        Assert.Equal(20 + 14, after.Teammates[1].Taken);
    }

    /// <summary>A copy of <paramref name="power"/> on <paramref name="holder"/> applied by <paramref name="applier"/>, as the adapter reads an instanced power.</summary>
    private static void Copy(SimState state, PowerId power, int holder, int applier)
    {
        var powers = SimEngine.PowersOf(state, holder);
        var copies = powers[power];
        SimEngine.SetPowers(state, holder, powers.With(power, copies + 1, DataCreature.Of(applier)));
        SimEngine.SetFields(state, holder, SimEngine.FieldsOf(state, holder).With(power.Name + "@" + (copies + 1), 1, DataCreature.Of(applier)));
    }

    [Fact]
    public void InterceptGoingTakesOffTheCoverItsOwnerGaveOnly()
    {
        // InterceptPower.AfterRemoved: every Covered on its owner's side whose applier is its owner, PowerCmd.Remove'd (each copy's own AfterRemoved finds
        // no Intercept on its applier then). Teammate 1's copy from teammate 0 stays.
        var state = Board(teammates: 2, Attacker(id: 1, hit: 4, teammates: 2));
        CoveredBoard.Cover(state, covered: Who.Teammate(teammateIndex: 0), coverer: Who.You);
        CoveredBoard.Cover(state, covered: Who.Teammate(teammateIndex: 1), coverer: Who.You);
        CoveredBoard.Cover(state, covered: Who.Teammate(teammateIndex: 1), coverer: Who.Teammate(teammateIndex: 0));
        SimEngine.RemovePower(state, Who.You, PowerId.Intercept);
        Assert.Null(state.Unmodelled);
        Assert.False(state.Teammates[0].Powers.Has(PowerId.Covered));
        Assert.Equal(1, state.Teammates[1].Powers[PowerId.Covered]);
        Assert.Equal(DataCreature.Of(Who.Teammate(teammateIndex: 0)), SimEngine.FieldsOf(state, Who.Teammate(teammateIndex: 1)).DataOf(PowerId.Covered.Name + "@2"));
        Assert.Equal(1, state.Teammates[0].Powers[PowerId.Intercept]);
    }

    [Fact]
    public void ACoveredCopyGoingTakesItsOwnerOffItsAppliersInterceptAndTheInterceptWithTheLast()
    {
        // CoveredPower.AfterRemoved, told the copy's applier: you covered teammates 0 and 1. Teammate 0's copy going takes them off your Intercept's list,
        // which still covers teammate 1; teammate 1's going empties it, and your Intercept goes (IsCovering false).
        var state = Board(teammates: 2, Attacker(id: 1, hit: 4, teammates: 2));
        CoveredBoard.Cover(state, covered: Who.Teammate(teammateIndex: 0), coverer: Who.You);
        CoveredBoard.Cover(state, covered: Who.Teammate(teammateIndex: 1), coverer: Who.You);
        var covered = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Covered.Name));
        covered.RemoveCopy(state, Who.Teammate(teammateIndex: 0), copy: 1);
        Assert.Equal(1, SimEngine.FieldsOf(state, Who.You)[CoveredBoard.CoveredCount]);
        Assert.Equal(0, SimEngine.FieldsOf(state, Who.You)[CoveredBoard.CoversKey(Who.Teammate(teammateIndex: 0))]);
        Assert.True(state.You.Powers.Has(PowerId.Intercept));
        covered.RemoveCopy(state, Who.Teammate(teammateIndex: 1), copy: 1);
        Assert.False(state.You.Powers.Has(PowerId.Intercept));
        Assert.Null(state.Unmodelled);
    }

    [Fact]
    public void AnotherCopyFromTheSameCovererKeepsTheOwnerOnItsList()
    {
        // Two of your Intercepts on teammate 0 (two copies, one place on your list): the first copy going leaves them there, as another copy has you as applier.
        var state = Board(teammates: 1, Attacker(id: 1, hit: 4, teammates: 1));
        CoveredBoard.Cover(state, covered: Who.Teammate(teammateIndex: 0), coverer: Who.You);
        CoveredBoard.Cover(state, covered: Who.Teammate(teammateIndex: 0), coverer: Who.You);
        var covered = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Covered.Name));
        covered.RemoveCopy(state, Who.Teammate(teammateIndex: 0), copy: 1);
        Assert.Equal(1, SimEngine.FieldsOf(state, Who.You)[CoveredBoard.CoveredCount]);
        Assert.True(state.You.Powers.Has(PowerId.Intercept));
    }

    [Fact]
    public void TankGoingTakesBackTheGuardItGave()
    {
        // TankPower.AfterRemoved: every Guarded on its owner's side its owner applied, PowerCmd.Remove'd, each copy on its own; another applier's stays.
        var state = Board(teammates: 2, Attacker(id: 1, hit: 4, teammates: 2));
        var tank = Who.Teammate(teammateIndex: 0);
        SimEngine.SetPowers(state, tank, SimEngine.PowersOf(state, tank).With(PowerId.Tank, amount: 1));
        Copy(state, PowerId.Guarded, holder: Who.You, applier: tank);
        Copy(state, PowerId.Guarded, holder: Who.Teammate(teammateIndex: 1), applier: tank);
        Copy(state, PowerId.Guarded, holder: Who.Teammate(teammateIndex: 1), applier: Who.You);
        SimEngine.RemovePower(state, tank, PowerId.Tank);
        Assert.Null(state.Unmodelled);
        Assert.False(state.You.Powers.Has(PowerId.Guarded));
        Assert.Equal(1, state.Teammates[1].Powers[PowerId.Guarded]);
    }

    [Fact]
    public void YourGuardEndsAsTheTeammateWhoGaveItDies()
    {
        // GuardedPower.AfterDeath: creature == base.Applier, PowerCmd.Remove(this). Teammate 0 (5 HP) guards you: the first enemy's 10 is 5 to you and
        // kills them, so the second enemy's 8 lands in full.
        var state = Board(teammates: 1, Attacker(id: 1, hit: 10, teammates: 1), Attacker(id: 2, hit: 8, teammates: 1));
        state.Teammates[0].Hp = 5;
        Copy(state, PowerId.Guarded, holder: Who.You, applier: Who.Teammate(teammateIndex: 0));
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.True(after.Teammates[0].Died);
        Assert.Null(after.Unmodelled);
        Assert.Equal(5 + 8, after.You.Taken);
    }

    [Fact]
    public void CoverAndInterceptGoAsTheEnemiesTurnEndsKnown()
    {
        // Each one's AfterSideTurnEnd takes it off, its AfterRemoved run as its code runs it: nothing unknown after the enemies' turn ends.
        var state = Board(teammates: 1, Attacker(id: 1, hit: 4, teammates: 1));
        CoveredBoard.Cover(state, covered: Who.Teammate(teammateIndex: 0), coverer: Who.You);
        var after = Assert.Single(SimEngine.Run(state).Branches);
        Assert.False(after.Teammates[0].Powers.Has(PowerId.Covered));
        Assert.False(after.You.Powers.Has(PowerId.Intercept));
        Assert.Null(after.UnmodelledAtTheirTurnEnd);
    }
}
