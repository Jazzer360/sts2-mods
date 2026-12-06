using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The Test Subject's Respawn, built from its code (decision #607): TestSubject.RespawnMove adds one to Respawns, calls Adaptable's DoRevive (isReviving back
/// to false), then on its count (switch (Respawns)): case 1, Revive(SecondFormHp) (CreatureCmd.SetMaxHp, then Heal) and Painful Stabs; case 2,
/// Revive(ThirdFormHp), Nemesis, and Adaptable and Painful Stabs taken off. Each step is on the count as the move's own store leaves it, so the enemy turn
/// follows each respawn, and a projection goes on past it.
/// </summary>
public class TestSubjectRespawnTests
{
    private const string Respawns = "Monster.TestSubject.Respawns";
    private const string IsReviving = "AdaptablePower.Data.isReviving";

    private static SimCondition CountIs(int count) => new CountCondition(SimCounted.MonsterCounter, SimCompare.Equal, Than: count) { Field = Respawns };

    private static WhenAction On(SimCondition condition, SimAction action) => new(condition, new[] { action });

    /// <summary>The Respawn's steps as the adapter builds them (LeftOutStepTests holds them to the game's code), on enemy <paramref name="id"/>.</summary>
    internal static IReadOnlyList<SimAction> Respawn(int id, int secondForm = 200, int thirdForm = 300)
    {
        var second = new AllCondition(new[] { new NotCondition(CountIs(count: 1)), CountIs(count: 2) });
        return new SimAction[]
        {
            new MoveStoreAction(Respawns, Amount: 1, Adds: true, Counter: true),
            On(new CountCondition(SimCounted.MonsterPower, SimCompare.Greater, Than: 0) { Power = PowerId.Adaptable }, new MovePowerFieldAction(PowerId.Adaptable, IsReviving, Value: 0)),
            On(CountIs(count: 1), new MoveSetHpAction(secondForm, new[] { id }, Current: false)),
            On(CountIs(count: 1), new MoveHealAction(secondForm, new[] { id })),
            On(CountIs(count: 1), new MovePowerAction(PowerId.PainfulStabs, Amount: 1, To: new[] { id }, Debuff: false)),
            On(second, new MoveSetHpAction(thirdForm, new[] { id }, Current: false)),
            On(second, new MoveHealAction(thirdForm, new[] { id })),
            On(second, new MovePowerAction(PowerId.Nemesis, Amount: 1, To: new[] { id }, Debuff: false)),
            On(second, new MoveRemovePowerAction(PowerId.Adaptable, new[] { id })),
            On(second, new MoveRemovePowerAction(PowerId.PainfulStabs, new[] { id })),
        };
    }

    /// <summary>A Test Subject lying dead, kept in the fight by its Adaptable (reviving), its next move its Respawn, after <paramref name="respawns"/> respawns.</summary>
    internal static SimEnemy Dead(int id, int respawns, int maxHp = 100)
    {
        var subject = new SimEnemy { Id = id, Name = "Test Subject", Monster = "TestSubject", Hp = 0, MaxHp = maxHp, StartedAlive = false, KeptDead = true, NextMoveId = "RESPAWN_MOVE" };
        subject.Powers = subject.Powers.With(PowerId.Adaptable, amount: 1);
        if (respawns == 1) subject.Powers = subject.Powers.With(PowerId.PainfulStabs, amount: 1);
        subject.Fields = subject.Fields.With(Respawns, respawns).With(IsReviving, 1);
        subject.Move = Respawn(id);
        return subject;
    }

    private static SimState Fight(params SimEnemy[] enemies)
    {
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = 80;
        state.You.MaxHp = 80;
        state.Enemies.AddRange(enemies);
        return state;
    }

    [Fact]
    public void ItsFirstRespawnBringsItBackAtItsSecondFormWithPainfulStabs()
    {
        // Respawns 0 → 1: case 1. Max HP 200, healed to it, Painful Stabs; Adaptable stays, no longer reviving (it can be hit again).
        var branch = Assert.Single(SimEngine.Run(Fight(Dead(id: 0, respawns: 0))).Branches);
        Assert.Null(branch.Unmodelled);
        var subject = branch.Enemy(0)!;
        Assert.True(subject.Alive);
        Assert.False(subject.KeptDead);
        Assert.Equal(200, subject.MaxHp ?? -1);
        Assert.Equal(200, subject.Hp);
        Assert.Equal(1, subject.Fields[Respawns]);
        Assert.Equal(0, subject.Fields[IsReviving]);
        Assert.True(subject.Powers.Has(PowerId.PainfulStabs));
        Assert.True(subject.Powers.Has(PowerId.Adaptable));
        Assert.False(subject.Powers.Has(PowerId.Nemesis));
    }

    [Fact]
    public void ItsSecondRespawnBringsItBackAtItsThirdFormWithNemesisAndNoAdaptable()
    {
        // Respawns 1 → 2: case 2. Max HP 300, healed to it, Nemesis given, Adaptable and Painful Stabs taken off; Nemesis gives Intangible as the
        // enemies' turn ends (its AfterSideTurnEnd: every other turn of its own, the first one on).
        var branch = Assert.Single(SimEngine.Run(Fight(Dead(id: 0, respawns: 1, maxHp: 200))).Branches);
        Assert.Null(branch.Unmodelled);
        var subject = branch.Enemy(0)!;
        Assert.True(subject.Alive);
        Assert.Equal(300, subject.MaxHp ?? -1);
        Assert.Equal(300, subject.Hp);
        Assert.Equal(2, subject.Fields[Respawns]);
        Assert.True(subject.Powers.Has(PowerId.Nemesis));
        Assert.False(subject.Powers.Has(PowerId.Adaptable));
        Assert.False(subject.Powers.Has(PowerId.PainfulStabs));
        Assert.True(subject.Powers.Has(PowerId.Intangible));
    }

    [Fact]
    public void ARespawnDoesntStopTheProjection()
    {
        // Before decision #607 the Respawn's steps on its count were left out, and Nemesis among them made the projection unknown past its enemy turn
        // (decision #603): another enemy's later turns were `?`. Built, its later turns are known on either respawn.
        foreach (var respawns in new[] { 0, 1 })
        {
            var state = Fight(Dead(id: 0, respawns, maxHp: respawns == 0 ? 100 : 200),
                new SimEnemy { Id = 1, Name = "E1", Hp = 60, Hits = new() { 5 }, Intent = new List<IntentHit> { new(Base: 5) }, IntendsToAttack = true });
            var jab = new ProjectedMove("JAB") { Intent = new[] { new IntentHit(Base: 5) }, Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) }, OnlyAttacks = true };
            var turns = new IReadOnlyList<ProjectedChoice>[] { new[] { new ProjectedChoice(EnemyId: 1, new[] { (jab, 1.0) }) }, new[] { new ProjectedChoice(EnemyId: 1, new[] { (jab, 1.0) }) } };
            var projection = SimEngine.Project(state, turns);
            Assert.Equal(new[] { 5 }, projection.Of(turn: 0, enemyId: 1, move: "JAB")!.Lands);
            Assert.Equal(new[] { 5 }, projection.Of(turn: 1, enemyId: 1, move: "JAB")!.Lands);
            Assert.Null(projection.Of(turn: 1, enemyId: 1, move: "JAB")!.Unknown);
        }
    }

    [Fact]
    public void ACountTheMoveStoresIsAskedAsTheStoreLeftIt()
    {
        // Outside a projection too (decision #607): the count's store runs in every simulation, so the switch after it reads the new count. A count not
        // read (none in its fields) leaves the steps on it unknown, never a guess.
        var state = Fight(Dead(id: 0, respawns: 0));
        state.Enemies[0].Fields = state.Enemies[0].Fields.Without(Respawns);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.NotNull(branch.Unmodelled);
    }
}
