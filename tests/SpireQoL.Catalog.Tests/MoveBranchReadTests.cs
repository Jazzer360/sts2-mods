using System.Reflection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The powers a move with branches gives, read from its code (decision #377: MoveBranches.FromCode, each PowerCmd.Apply on its condition asked of the
/// monster now), against what the per-move rules picked by hand, on real monsters in each state that decides it. A move whose condition reads a field
/// of its own the move stores first (Test Subject's Respawns) reads what the store leaves (decision #568).
/// </summary>
[Collection(GameFightCollection.Name)]
public class MoveBranchReadTests
{
    private static Creature Monster<T>(GameFight fight) where T : MonsterModel
    {
        var creature = fight.Combat.CreateCreature(ModelDb.Monster<T>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(creature);
        creature.Monster!.SetUpForCombat();
        return creature;
    }

    private static (MethodInfo Perform, List<MovePowers.Applied> All) Move(Creature creature, string moveId)
    {
        var move = (MoveState)creature.Monster!.MoveStateMachine!.States[moveId];
        var perform = SimAdapter.PerformOf(move)!;
        var all = MovePowers.CallsOf(perform).Select(call => new MovePowers.Applied(call.Power, call.Constant, Maybe: !call.Certain)).ToList();
        return (perform, all);
    }

    private static string Text(IEnumerable<MovePowers.Applied>? applied) =>
        applied == null ? "none read" : string.Join(", ", applied.Select(each => $"{each.Power.Name} {each.Amount}"));

    private static string Read(Creature creature, string moveId)
    {
        var (perform, all) = Move(creature, moveId);
        return Text(MoveBranches.FromCode(creature.Monster!, perform, all));
    }

    [Fact]
    public void EntomancersSpitIsReadFromItsCodeAsItsRuleHadIt()
    {
        // Its Personal Hive below 3 (it joins with 1): +1 Personal Hive and +1 Strength; at 3, or none: +2 Strength.
        var fight = new GameFight();
        var entomancer = Monster<Entomancer>(fight);
        Assert.Equal("StrengthPower 2", Read(entomancer, "PHEROMONE_SPIT_MOVE"));
        var hive = ModelDb.Power<PersonalHivePower>().ToMutable();
        hive.ApplyInternal(entomancer, amount: 1m);
        Assert.Equal("PersonalHivePower 1, StrengthPower 1", Read(entomancer, "PHEROMONE_SPIT_MOVE"));
        hive.SetAmount(3);
        Assert.Equal("StrengthPower 2", Read(entomancer, "PHEROMONE_SPIT_MOVE"));
    }

    [Fact]
    public void CeremonialBeastsPlowIsReadFromItsCodeAsItsRuleHadIt()
    {
        // Strength while it still has Plow (beta: the condition is in its code; main's always gives it, a power on every path).
        var fight = new GameFight();
        var beast = Monster<CeremonialBeast>(fight);
        Assert.Equal("", Read(beast, "PLOW_MOVE"));
        ModelDb.Power<PlowPower>().ToMutable().ApplyInternal(beast, amount: 150m);
        Assert.Matches(@"^StrengthPower [1-9]\d*$", Read(beast, "PLOW_MOVE"));
    }

    [Fact]
    public void TestSubjectsRespawnReadsTheCountItStoresFirst()
    {
        // RespawnMove: Respawns++, then switch (Respawns): case 1, PowerCmd.Apply<PainfulStabsPower>(1); case 2, PowerCmd.Apply<NemesisPower>(1). Its first
        // respawn (Respawns 0 now) gives Painful Stabs, its second (1 now) Nemesis, a third nothing, as its rule had it (decision #568).
        var fight = new GameFight();
        var subject = Monster<TestSubject>(fight);
        Assert.Equal("PainfulStabsPower 1", Read(subject, "RESPAWN_MOVE"));
        SetRespawns(subject, count: 1);
        Assert.Equal("NemesisPower 1", Read(subject, "RESPAWN_MOVE"));
        SetRespawns(subject, count: 2);
        Assert.Equal("", Read(subject, "RESPAWN_MOVE"));
    }

    [Fact]
    public void OvicoptersMinionInItsCounterLoopIsReadFromItsCodeAsItsRuleHadIt()
    {
        // LayEggsMove: for (i = 0; i < 3; i++) { slot = Encounter?.Slots.LastOrDefault(free); if (slot != null) { CreatureCmd.Add<ToughEgg>, PowerCmd.Apply<MinionPower>(1) } }:
        // read from its code (decision #595: a counter loop's round runs, its condition asked for the first round), Minion where a slot is free, as the
        // per-move rule it replaced picked it; none with every slot taken, or no encounter.
        var fight = new GameFight();
        var lone = Monster<Ovicopter>(fight);
        Assert.Equal("", Read(lone, "LAY_EGGS_MOVE"));
        var encounter = new GameFight();
        typeof(CombatState).GetField("_encounter", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(encounter.Combat, ModelDb.Encounter<MegaCrit.Sts2.Core.Models.Encounters.OvicopterNormal>().ToMutable());
        var ovicopter = encounter.Combat.CreateCreature(ModelDb.Monster<Ovicopter>().ToMutable(), CombatSide.Enemy, slot: "ovicopter");
        encounter.Combat.AddCreature(ovicopter);
        ovicopter.Monster!.SetUpForCombat();
        Assert.Equal("MinionPower 1", Read(ovicopter, "LAY_EGGS_MOVE"));
        foreach (var slot in new[] { "egg1", "egg2", "egg3", "egg4", "egg5" })
        {
            var egg = encounter.Combat.CreateCreature(ModelDb.Monster<ToughEgg>().ToMutable(), CombatSide.Enemy, slot: slot);
            encounter.Combat.AddCreature(egg);
        }
        Assert.Equal("", Read(ovicopter, "LAY_EGGS_MOVE"));
        Assert.DoesNotContain("Ovicopter.LayEggsMove", MoveBranches.Rules.Keys);
    }

    [Fact]
    public void ALaterLayEggsLaysEachEggOnTheFreeSlotTestTheProjectionAsks()
    {
        // Decision #846: a later Lay Eggs' Minion is settled by the eggs the projection has it lay (ProjectedHits.CreaturesAdded), so its steps must be
        // followed there: each round's egg on its free-slot test, with Minion as it joins, nothing left out.
        GameModels.EnsureLoaded();
        var encounter = new GameFight();
        typeof(CombatState).GetField("_encounter", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(encounter.Combat, ModelDb.Encounter<MegaCrit.Sts2.Core.Models.Encounters.OvicopterNormal>().ToMutable());
        var creature = encounter.Combat.CreateCreature(ModelDb.Monster<Ovicopter>().ToMutable(), CombatSide.Enemy, slot: "ovicopter");
        encounter.Combat.AddCreature(creature);
        var monster = creature.Monster!;
        monster.SetUpForCombat();
        int? IdOf(Creature candidate) => candidate == creature ? 0 : candidate == encounter.Me.Creature ? Who.You : null;
        var gaps = new List<string>();
        var move = SimAdapter.MoveOf(monster, hitsPerAttack: Array.Empty<int>(), IdOf, encounter.Combat, gaps, given: (MoveState)monster.MoveStateMachine!.States["LAY_EGGS_MOVE"]);
        Assert.NotNull(move);
        Assert.Empty(gaps);
        var aSlotIsFree = new NotCondition(new CountCondition(SimCounted.FreeSlots, SimCompare.Equal, Than: 0));
        Assert.Equal(3, move!.Count);
        Assert.All(move, action =>
        {
            var round = Assert.IsType<WhenAction>(action);
            Assert.Equal(aSlotIsFree, round.Condition);
            var egg = Assert.IsType<MoveSpawnAction>(Assert.Single(round.Then));
            Assert.Equal(SimSpawnSlot.Free, egg.Spawn.Slot);
            Assert.True(egg.AfterJoin.Has(PowerId.Minion));
        });
    }

    private static void SetRespawns(Creature subject, int count) =>
        typeof(TestSubject).GetProperty("Respawns", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.SetValue(subject.Monster, count);
}
