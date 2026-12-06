using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A move's steps the simulator can't build (SimAdapter.MoveGaps) against what the projection follows (decision #603): a power made first whose one
/// set-up is its aim is built (The Insatiable's Sandpit, a copy aimed at each player), and every other left-out step whose power the projection follows
/// leaves the projection unknown past its enemies' turn's end (SimAdapter.LeftOutFollowed), each one the scan finds reviewed here.
/// </summary>
[Collection(GameFightCollection.Name)]
public class LeftOutStepTests
{
    /// <summary>
    /// The moves whose left-out steps the projection follows: it's unknown past the enemies' turn's end each makes (MoveLeftOutAction). None since Test
    /// Subject's Respawn is built on its count of respawns (decision #607).
    /// </summary>
    private static readonly Dictionary<string, string> ProjectionStopsAt = new();

    /// <summary>
    /// The moves' stores to one of their powers' state a read model keeps that can't be built (SimAdapter.PowerStoreGap, decision #607), each with why: the
    /// state stays as it was in the simulation.
    /// </summary>
    private static readonly Dictionary<string, string> PowerStatesNotBuilt = new()
    {
        ["DecimillipedeSegment.ReattachMove: Power.ReattachPower.Data.isReviving"] = "its Reattach's DoReattach on its other segments living (GetOtherSegments), a condition the move's steps don't ask yet: its heal on the same test is a reviewed gap too (EnemyMoveTests), so its revival isn't followed and nothing hits it after (TRACKER: moves the enemy turn doesn't follow yet)",
    };

    [Fact]
    public void EveryStoreToAPowersStateIsBuiltOrReviewed()
    {
        // A power's own method a move calls is read as its steps (decision #420); a store there to that power's state a read model keeps (Adaptable's
        // isReviving, which its ShouldAllowHitting reads) is built (MovePowerFieldAction) or reviewed here, never left out silently.
        GameModels.EnsureLoaded();
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var monster in MonsterCode.Monsters(typeof(MonsterModel).Assembly.GetTypes()))
            foreach (var move in MonsterCode.Moves(monster))
            {
                var program = ModelPrograms.Of(monster, move.Name);
                foreach (var store in program.All().OfType<StoreStep>())
                    if (SimAdapter.PowerStoreGap(store, program, monster) is { } gap) found[$"{monster.Name}.{move.Name}: {store.Field}"] = gap;
            }
        var unreviewed = found.Keys.Where(entry => !PowerStatesNotBuilt.ContainsKey(entry)).Select(entry => $"{entry} ({found[entry]})").ToList();
        Assert.True(unreviewed.Count == 0, "Stores to a power's state the enemy turn can't build, unreviewed:\n" + string.Join("\n", unreviewed));
        var stale = PowerStatesNotBuilt.Keys.Where(entry => !found.ContainsKey(entry)).ToList();
        Assert.True(stale.Count == 0, "Reviewed, but built now:\n" + string.Join("\n", stale));
    }

    [Fact]
    public void TheTestSubjectsRespawnIsBuiltOnItsCountOfRespawns()
    {
        // RespawnMove: Respawns++, Adaptable's DoRevive (isReviving false), then switch (Respawns): case 1, Revive(SecondFormHp) (SetMaxHp, Heal) and Painful
        // Stabs; case 2, Revive(ThirdFormHp), Nemesis, Adaptable and Painful Stabs taken off. Each step is built on the count as the move's own store leaves
        // it (decision #607): nothing left out, so a projection isn't stopped past it.
        GameModels.EnsureLoaded();
        var fight = new GameFight();
        var creature = fight.Combat.CreateCreature(ModelDb.Monster<TestSubject>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(creature);
        var monster = creature.Monster!;
        monster.SetUpForCombat();
        var respawn = (MoveState)monster.MoveStateMachine!.States["RESPAWN_MOVE"];
        int? IdOf(MegaCrit.Sts2.Core.Entities.Creatures.Creature candidate) => candidate == creature ? 0 : candidate == fight.Me.Creature ? Who.You : null;
        var gaps = new List<string>();
        var move = SimAdapter.MoveOf(monster, hitsPerAttack: Array.Empty<int>(), IdOf, fight.Combat, gaps, given: respawn);
        Assert.NotNull(move);
        Assert.Empty(gaps);
        Assert.DoesNotContain(move!, action => action is MoveLeftOutAction);
        Assert.Contains(move!, action => action is MoveStoreAction { Field: "Monster.TestSubject.Respawns", Amount: 1, Adds: true, Counter: true });
        var built = move!.OfType<WhenAction>().SelectMany(when => when.Then).ToList();
        Assert.Contains(built, action => action is MovePowerFieldAction { Power.Name: nameof(MegaCrit.Sts2.Core.Models.Powers.AdaptablePower), Key: "AdaptablePower.Data.isReviving", Value: 0 });
        var secondForm = typeof(TestSubject).GetProperty("SecondFormHp")!.GetValue(monster);
        var thirdForm = typeof(TestSubject).GetProperty("ThirdFormHp")!.GetValue(monster);
        Assert.Equal(new[] { Convert.ToInt32(secondForm), Convert.ToInt32(thirdForm) }, built.OfType<MoveHealAction>().Select(heal => heal.Amount));
        Assert.Equal(new[] { Convert.ToInt32(secondForm), Convert.ToInt32(thirdForm) }, built.OfType<MoveSetHpAction>().Select(set => set.Amount));
        Assert.Equal(new[] { PowerId.PainfulStabs, PowerId.Nemesis }, built.OfType<MovePowerAction>().Select(power => power.Power));
        Assert.Equal(new[] { PowerId.Adaptable, PowerId.PainfulStabs }, built.OfType<MoveRemovePowerAction>().Select(removed => removed.Power));
        Assert.Null(SimAdapter.LeftOutFollowed(typeof(TestSubject), "RespawnMove", typeof(TestSubject)));
    }

    [Fact]
    public void EveryLeftOutStepTheProjectionFollowsIsReviewed()
    {
        GameModels.EnsureLoaded();
        var stops = new SortedSet<string>(StringComparer.Ordinal);
        var notFollowed = new HashSet<string>(StringComparer.Ordinal);
        var unreviewed = new List<string>();
        foreach (var monster in MonsterCode.Monsters(typeof(MonsterModel).Assembly.GetTypes()))
            foreach (var move in MonsterCode.Moves(monster))
            {
                var held = false;
                foreach (var (step, gap) in SimAdapter.MoveGaps(ModelPrograms.Of(monster, move.Name), monster))
                {
                    if (SimAdapter.StepPower(step) is not { } power) continue;
                    if (SimAdapter.LeftOutNotFollowed.ContainsKey(power)) notFollowed.Add(power);
                    else if (SimModels.Has(power) || ReadModels.CheckedByOtherCode.Contains(power)) held = true;
                }
                var leftOut = SimAdapter.LeftOutFollowed(monster, move.Name, monster);
                if (leftOut != null) stops.Add($"{monster.Name}.{move.Name}");
                // A power the simulator holds on a left-out step is either reviewed as outside the projection or leaves it unknown.
                if (held && leftOut == null) unreviewed.Add($"{monster.Name}.{move.Name}");
            }
        Assert.True(unreviewed.Count == 0, "Left-out steps of a power the projection follows that don't leave it unknown:\n" + string.Join("\n", unreviewed));
        Assert.True(stops.SetEquals(ProjectionStopsAt.Keys), "The moves the projection stops past (review each: model its step, or say why it can't be):\n" + string.Join("\n", stops));
        var stale = SimAdapter.LeftOutNotFollowed.Keys.Where(power => !notFollowed.Contains(power)).ToList();
        Assert.True(stale.Count == 0, "Reviewed as not followed, but no left-out step gives it:\n" + string.Join("\n", stale));
    }

    [Fact]
    public void TheInsatiablesLiquifyAimsASandpitAtEachPlayer()
    {
        // LiquifyMove: foreach target, (SandpitPower)ModelDb.Power<SandpitPower>().ToMutable() with its Target the player, then PowerCmd.Apply(sandpit,
        // base.Creature, SandpitAmount, base.Creature, null): a copy on The Insatiable aimed at each player, 4 below Dread.
        var fight = new GameFight(teammates: 1);
        var creature = fight.Combat.CreateCreature(ModelDb.Monster<TheInsatiable>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(creature);
        var monster = creature.Monster!;
        monster.SetUpForCombat();
        var liquify = (MoveState)monster.MoveStateMachine!.States["LIQUIFY_GROUND_MOVE"];
        var teammate = fight.Teammates[0].Creature;
        int? IdOf(MegaCrit.Sts2.Core.Entities.Creatures.Creature candidate) =>
            candidate == creature ? 0 : candidate == fight.Me.Creature ? Who.You : candidate == teammate ? Who.Teammate(teammateIndex: 0) : null;
        var gaps = new List<string>();
        var move = SimAdapter.MoveOf(monster, hitsPerAttack: Array.Empty<int>(), IdOf, fight.Combat, gaps, given: liquify);
        Assert.NotNull(move);
        Assert.Empty(gaps);
        var sandpits = move!.OfType<MovePowerAction>().ToList();
        Assert.Equal(2, sandpits.Count);
        Assert.All(sandpits, sandpit =>
        {
            Assert.Equal(PowerId.Sandpit, sandpit.Power);
            Assert.Equal(4, sandpit.Amount);
            Assert.Equal(new[] { 0 }, sandpit.To);
        });
        Assert.Equal(new int?[] { Who.You, Who.Teammate(teammateIndex: 0) }, sandpits.Select(sandpit => sandpit.AimedAt));
        Assert.DoesNotContain(move!, action => action is MoveLeftOutAction);
    }
}
