using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The listeners kept on a state (SimEngine.Listeners, TRACKER §24 item 14) are checked by stamps (ListenerStamps): each player and enemy is given a new
/// one whenever what it listens with changes, and while its thread has given none since the state was last checked, the check is one comparison. Every
/// change a listener list is built from rebuilds it here, to the list a fresh build makes; a change of amount alone keeps it. Under the test switch
/// (SimState.GuardBranches, which check.ps1 runs the whole suite under) the kept list is held to a fresh build at every use, so a change that gives no
/// stamp fails.
/// </summary>
public class ListenerCacheTests
{
    private static SimEnemy Enemy(int id, int hp) => new() { Id = id, Name = $"E{id}", Hp = hp, Hits = new() { 5 } };

    private static SimState Board()
    {
        var state = new SimState { Enemies = { Enemy(id: 1, hp: 30), Enemy(id: 2, hp: 30) } };
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.Strength, amount: 2);
        state.Enemies[1].Powers = state.Enemies[1].Powers.With(PowerId.Strength, amount: 1);
        state.You.Thorns = 3;
        // Relics too: a player out of the fight keeps the powers that stayed on them listening, their relics not (decision #712).
        state.You.Relics = state.You.Relics.With(RelicId.Kunai, amount: 0);
        state.Teammates.Add(new SimPlayer { Hp = 30, Thorns = 1, Relics = RelicSet.Empty.With(RelicId.Shuriken, amount: 0) });
        return state;
    }

    /// <summary>The kept listeners, as a fresh build lists them (each one's name and owner).</summary>
    private static void AssertCurrent(SimState state)
    {
        var kept = SimEngine.Listeners(state).Select(listener => (listener.Model.Name, listener.Owner)).ToList();
        var fresh = SimEngine.ListenerOrder(state).Select(listener => (listener.Name, listener.Owner)).ToList();
        Assert.Equal(fresh, kept);
    }

    [Fact]
    public void AnAmountAloneKeepsTheListeners()
    {
        var state = Board();
        var first = SimEngine.Listeners(state);
        state.You.Thorns = 5;
        state.MutableEnemy(id: 1)!.Powers = state.Enemy(id: 1)!.Powers.With(PowerId.Strength, amount: 4);
        state.MutableTeammate(teammateIndex: 0).Thorns = 4;
        Assert.Same(first, SimEngine.Listeners(state));
        AssertCurrent(state);
    }

    [Fact]
    public void EveryChangeTheyAreBuiltFromRebuildsThem()
    {
        var changes = new (string What, Action<SimState> Change)[]
        {
            ("your new power", state => state.You.Powers = state.You.Powers.With(PowerId.Strength, amount: 1)),
            ("your power gone", state => state.You.Thorns = 0),
            ("your relic", state => state.You.Relics = state.You.Relics.With(RelicId.HandDrill, amount: 0)),
            ("your card", state => state.You.Cards = state.You.Cards.With(CardId.Regret, amount: 1)),
            ("Osty's power", state => state.You.OstyPowers = state.You.OstyPowers.With(PowerId.Strength, amount: 1)),
            ("Wuppy's power", state => state.You.WuppyPowers = state.You.WuppyPowers.With(PowerId.Strength, amount: 1)),
            ("your hooks off", state => state.You.HooksDeactivated = true),
            ("a teammate's new power", state => state.MutableTeammate(teammateIndex: 0).Powers = state.Teammates[0].Powers.With(PowerId.Strength, amount: 1)),
            ("a teammate's hooks off", state => state.MutableTeammate(teammateIndex: 0).HooksDeactivated = true),
            ("an enemy's new power", state => state.MutableEnemy(id: 2)!.Powers = state.Enemy(id: 2)!.Powers.With(PowerId.Thorns, amount: 1)),
            ("an enemy's death", state => state.MutableEnemy(id: 1)!.Hp = 0),
            ("an enemy joining", state => state.Enemies.Add(new SimEnemy { Id = 3, Name = "E3", Hp = 9, Powers = PowerSet.Empty.With(PowerId.Strength, amount: 1) })),
        };
        foreach (var (what, change) in changes)
        {
            var state = Board();
            var before = SimEngine.Listeners(state).Select(listener => (listener.Model.Name, listener.Owner)).ToList();
            change(state);
            Assert.True(!before.SequenceEqual(SimEngine.ListenerOrder(state).Select(listener => (listener.Name, listener.Owner))), $"{what} changes no listener");
            AssertCurrent(state);
        }
    }

    [Fact]
    public void ADeadEnemyListensWhileItsOwnMoveRuns()
    {
        // Beta keeps the powers of an enemy killed during its own move to the move's end (SimState.PerformingMove): a move starting or ending changes
        // its listeners only while it's dead.
        var state = Board();
        state.MutableEnemy(id: 1)!.Hp = 0;
        AssertCurrent(state);
        state.PerformingMove = 1;
        ListenerStamps.Changed();
        Assert.Contains(SimEngine.Listeners(state), listener => listener.Owner == 1);
        AssertCurrent(state);
        state.PerformingMove = null;
        ListenerStamps.Changed();
        Assert.DoesNotContain(SimEngine.Listeners(state), listener => listener.Owner == 1);
        AssertCurrent(state);
    }

    [Fact]
    public void ACopysChangeLeavesTheStateItCameFrom()
    {
        var state = Board();
        var first = SimEngine.Listeners(state);
        var copy = state.Clone();
        copy.You.Powers = copy.You.Powers.With(PowerId.Strength, amount: 1);
        copy.MutableEnemy(id: 1)!.Hp = 0;
        AssertCurrent(copy);
        Assert.Same(first, SimEngine.Listeners(state));
        AssertCurrent(state);
    }

#if DEBUG
    [Fact]
    public void TheTestSwitchFailsAChangeThatGaveNoStamp()
    {
        // A set written around its property (no stamp): the one comparison takes the kept list as current, and the switch's fresh build tells it apart.
        var state = Board();
        SimEngine.Listeners(state);
        typeof(SimPlayer).GetField("_powers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(state.You, state.You.Powers.With(PowerId.Strength, amount: 1));
        using (SimState.Guarding())
        {
            var failure = Assert.Throws<InvalidOperationException>(() => SimEngine.Listeners(state));
            Assert.Contains("kept listeners", failure.Message);
        }
    }

    [Fact]
    public void ACreatureThereByAChanceListensOnlyInTheBranchWithIt()
    {
        // A projection's phase from one state makes a creature there by a chance (decision #601) a branch with it and one without (SimEngine.WhetherPresent).
        // The one without is a copy that keeps the listeners last found current at the thread's last stamp: taking the creature out gives a stamp, or that
        // copy would hear the creature's powers. Held to a fresh build at every use under the test switch.
        var state = new SimState { TurnNumber = 1, Enemies = { Enemy(id: 1, hp: 30), Enemy(id: 2, hp: 30) } };
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.Enemies[1].PresentChance = 0.5;
        state.Enemies[1].Powers = state.Enemies[1].Powers.With(PowerId.Strength, amount: 2);
        var jab = new ProjectedMove("JAB") { Intent = new List<IntentHit> { new(Base: 5) }, Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) }, OnlyAttacks = true };
        using var guard = SimState.Guarding();
        SimEngine.Listeners(state); // found current at the thread's last stamp, as the projection starts from it
        var projection = SimEngine.Project(state, new IReadOnlyList<ProjectedChoice>[] { new[] { new ProjectedChoice(EnemyId: 1, new[] { (jab, 1.0) }) } });
        Assert.Equal(new[] { 5 }, projection.Of(turn: 0, enemyId: 1, move: "JAB")!.Lands);
    }
#endif
}
