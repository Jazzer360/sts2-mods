using System.Reflection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Summons in a move (decision #592): Living Fog's Bloat adds BloatAmount Gas Bombs and Ovicopter's Lay Eggs three Tough Eggs, each in a counter loop
/// (for (i = 0; i &lt; n; i++)) on its own test of the encounter's next free slot. Each round is read (n on the board as the move is), each add on its
/// free-slot test as it runs, the Minion the move then applies to what it added on the same test as it joins, and the creature's AfterAddedToRoom powers
/// as the enemies' side's turn has them (Tough Egg's Hatch 2). A Gas Bomb (one HP) joins in the enemy turn after a play and in the projection, where it
/// explodes on its next turn; an egg (an HP among several) in the projection only, where it hatches (its hatchling's HP a roll the projection doesn't
/// follow), then nibbles.
/// </summary>
[Collection(GameFightCollection.Name)]
public class MoveSummonTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    private static GameFight Encounter<T>() where T : EncounterModel
    {
        var fight = new GameFight();
        typeof(CombatState).GetField("_encounter", Private)!.SetValue(fight.Combat, ModelDb.Encounter<T>().ToMutable());
        return fight;
    }

    /// <summary>A monster of type T standing in <paramref name="slot"/>, about to make <paramref name="moveId"/>.</summary>
    private static Creature Enemy<T>(GameFight fight, string? slot, string moveId) where T : MonsterModel
    {
        var creature = fight.Combat.CreateCreature(ModelDb.Monster<T>().ToMutable(), CombatSide.Enemy, slot: slot);
        fight.Combat.AddCreature(creature);
        var monster = creature.Monster!;
        monster.SetUpForCombat();
        var move = (MoveState)monster.MoveStateMachine!.States[moveId];
        typeof(MonsterModel).GetProperty(nameof(MonsterModel.NextMove))!.SetValue(monster, move);
        monster.MoveStateMachine.ForceCurrentState(move);
        monster.MoveStateMachine.StateLog.Add(move);
        return creature;
    }

    private static Projection Project(GameFight fight, out IReadOnlyDictionary<Creature, int> ids)
    {
        var input = SimAdapter.ProjectionStart(fight.Me, fight.Combat)!;
        ids = input.Ids;
        return SimEngine.Project(input.State, input.Turns, input.Rules, input.Joining);
    }

    private static List<MoveSpawnAction> Adds(IEnumerable<SimAction> move) =>
        move.SelectMany(action => action is WhenAction when ? when.Then : new[] { action }).OfType<MoveSpawnAction>().ToList();

    [Fact]
    public void LivingFogsGasBombJoinsAfterAPlayInTheEncountersFreeSlot()
    {
        // BloatMove: for (i = 0; i < BloatAmount (1); i++) a Gas Bomb in GetNextSlot while it isn't empty, then its attack. The bomb (7 HP, one value) joins
        // in the enemy turn after a play, standing in a slot, with the Minion its AfterAddedToRoom gives it; it makes no move this turn (the attack is the
        // fog's alone). Before: nothing joined.
        var fight = Encounter<LivingFogNormal>();
        var fog = Enemy<LivingFog>(fight, "livingFog", "BLOAT_MOVE");
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var bomb = Assert.Single(Adds(state.Enemy(ids[fog])!.Move!)).Spawn;
        Assert.Equal(("GasBomb", SimSpawnSlot.Free, false), (bomb.Monster, bomb.Slot, bomb.Hp.Count > 1));
        Assert.Equal(1, bomb.Powers[PowerId.Minion]);
        var outcome = SimEngine.Run(state);
        Assert.Empty(outcome.UnmodelledReasons);
        var branch = Assert.Single(outcome.Branches);
        var joined = branch.Enemies.Single(enemy => enemy.Id != ids[fog]);
        Assert.Equal((bomb.Hp[0], true, 1), (joined.Hp, joined.InSlot, joined.Powers[PowerId.Minion]));
        Assert.Equal(5, outcome.TakenMax);
    }

    [Fact]
    public void ANewGasBombExplodesOnItsNextTurnInTheProjection()
    {
        // Its first move is its only one, Explode (8 to you), certain: the turn after your next turn's start shows it with the fog's Super Gas Blast. Before:
        // the projection had no bomb, 8 damage short.
        var fight = Encounter<LivingFogNormal>();
        Enemy<LivingFog>(fight, "livingFog", "BLOAT_MOVE");
        var projection = Project(fight, out var ids);
        var bomb = ids.Values.Max() + 1;
        Assert.Equal(new[] { 8 }, projection.Of(turn: 0, enemyId: bomb, move: "EXPLODE_MOVE")!.Lands);
        Assert.Null(projection.Of(turn: 0, enemyId: bomb, move: "EXPLODE_MOVE")!.Unknown);
    }

    [Fact]
    public void NoBombJoinsWithEverySlotTaken()
    {
        // Five bombs already standing in the encounter's five bomb slots: GetNextSlot is empty, so the fog's Bloat adds none.
        var fight = Encounter<LivingFogNormal>();
        var fog = Enemy<LivingFog>(fight, "livingFog", "BLOAT_MOVE");
        for (var i = 1; i <= 5; i++) Enemy<GasBomb>(fight, "bomb" + i, "EXPLODE_MOVE");
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var branch = Assert.Single(SimEngine.Run(state).Branches);
        Assert.DoesNotContain(branch.Enemies, enemy => enemy.AddedBy == ids[fog]);
    }

    [Fact]
    public void OvicoptersEggsJoinTheProjectionHatchAndNibble()
    {
        // LayEggsMove: for (i = 0; i < 3; i++) an egg in the encounter's last free slot while there is one (Slots.LastOrDefault(...) != null), the Minion
        // applied to it on the same test. Each egg joins with Hatch 2 (its AfterAddedToRoom: 2 as the enemies' side's turn has it) and its Minion; its first
        // move is Hatch (no attack; its hatchling's HP a roll the projection doesn't follow), then Nibble. Before: no eggs.
        var fight = Encounter<OvicopterNormal>();
        var ovicopter = Enemy<Ovicopter>(fight, "ovicopter", "LAY_EGGS_MOVE");
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var eggs = Adds(state.Enemy(ids[ovicopter])!.Move!);
        Assert.Equal(3, eggs.Count);
        Assert.All(eggs, egg => Assert.Equal((2, 1, SimSpawnSlot.Free), (egg.Spawn.Powers[PowerId.Hatch], egg.AfterJoin[PowerId.Minion], egg.Spawn.Slot)));
        Assert.All(eggs, egg => Assert.True(egg.ProjectionOnly));
        var projection = Project(fight, out var projectedIds);
        var first = projectedIds.Values.Max() + 1;
        for (var egg = first; egg < first + 3; egg++)
        {
            Assert.NotNull(projection.Of(turn: 0, enemyId: egg, move: "HATCH_MOVE"));
            var nibble = projection.Of(turn: 1, enemyId: egg, move: "NIBBLE_MOVE")!;
            Assert.Null(nibble.Unknown);
            Assert.NotEmpty(nibble.Lands!);
        }
        Assert.Null(projection.ForecastOf(first + 3));
    }

    [Fact]
    public void OnlyAsManyEggsAsTheEncounterHasFreeSlotsJoin()
    {
        // Three of the five egg slots taken: two eggs join, the third round finds no slot.
        var fight = Encounter<OvicopterNormal>();
        Enemy<Ovicopter>(fight, "ovicopter", "LAY_EGGS_MOVE");
        for (var i = 1; i <= 3; i++) Enemy<ToughEgg>(fight, "egg" + i, "NIBBLE_MOVE");
        var projection = Project(fight, out var ids);
        var first = ids.Values.Max() + 1;
        Assert.NotNull(projection.ForecastOf(first));
        Assert.NotNull(projection.ForecastOf(first + 1));
        Assert.Null(projection.ForecastOf(first + 2));
    }

    [Fact]
    public void AfterAPlayTheEggsJoinNot()
    {
        // Their HP among several is a roll the enemy turn after a play doesn't branch on, and they make no move that turn: nothing joins there, as before
        // (a reviewed gap), and the turn stays known.
        var fight = Encounter<OvicopterNormal>();
        Enemy<Ovicopter>(fight, "ovicopter", "LAY_EGGS_MOVE");
        var state = SimAdapter.Build(fight.Me, fight.Combat, out _);
        var outcome = SimEngine.Run(state);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.Single(Assert.Single(outcome.Branches).Enemies);
    }

    [Fact]
    public void ToughEggsHatchSetsItsHpByARollItsBoundsRead()
    {
        // Hatch(): CreatureCmd.SetMaxAndCurrentHp(ScaleHpForMultiplayer(RunRng.Niche.NextInt(HatchlingMinHp, HatchlingMaxHp + 1), ...)): every value between
        // its bounds, read from its code (never the roll), the projection's only (it follows no one's HP); after a play its HP isn't set.
        var fight = new GameFight();
        var egg = Enemy<ToughEgg>(fight, slot: null, moveId: "HATCH_MOVE");
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var set = Assert.Single(state.Enemy(ids[egg])!.Move!.OfType<MoveSetHpAction>());
        var hatchling = (ToughEgg)egg.Monster!;
        Assert.Equal(Enumerable.Range(hatchling.HatchlingMinHp, hatchling.HatchlingMaxHp - hatchling.HatchlingMinHp + 1), set.Rolled!);
        Assert.True(set.Current);
        var before = state.Enemy(ids[egg])!.Hp;
        Assert.Equal(before, Assert.Single(SimEngine.Run(state).Branches).Enemy(ids[egg])!.Hp);
    }

    [Fact]
    public void ToughEggsHatchIsTwoAsTheEnemiesSideTurnHasIt()
    {
        // AfterAddedToRoom: Hatch 1 on the players' side's turn, 2 on the enemies' (CombatState.CurrentSide). Asked with the side given; with none, a gap.
        GameModels.EnsureLoaded();
        var egg = ModelDb.Monster<ToughEgg>();
        Assert.Equal(2, SimAdapter.StartingPowers(typeof(ToughEgg), egg, side: CombatSide.Enemy)[PowerId.Hatch]);
        Assert.Equal(1, SimAdapter.StartingPowers(typeof(ToughEgg), egg, side: CombatSide.Player)[PowerId.Hatch]);
        var gaps = new List<string>();
        Assert.False(SimAdapter.StartingPowers(typeof(ToughEgg), egg, gaps).Has(PowerId.Hatch));
        Assert.NotEmpty(gaps);
    }

    [Fact]
    public void EveryCounterLoopsBoundOfItsOwnIsWrittenByNoCode()
    {
        // A move's counter loop is read with its bound as the move is read (decision #592), the projection's later turns too: a bound that's a number of the
        // monster's own must be one no code of the game writes (Living Fog's BloatAmount has a setter no one calls), or a later turn would keep a stale count.
        GameModels.EnsureLoaded();
        var assembly = typeof(MonsterModel).Assembly;
        var bounds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var monster in MonsterCode.Monsters(assembly.GetTypes()))
            foreach (var move in MonsterCode.Moves(monster))
                foreach (var loop in ModelPrograms.Of(monster, move.Name).All().OfType<LoopStep>())
                    if (SimAdapter.CountedBound(loop) is { Right: QueryValue { Name: var property } })
                        bounds[monster.Name + ".set_" + property] = $"{monster.Name}.{move.Name}";
        Assert.Contains(nameof(LivingFog) + ".set_BloatAmount", bounds.Keys);
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var written = new List<string>();
        foreach (var type in assembly.GetTypes())
            foreach (var method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
            {
                List<CodeOp> code;
                try { code = RuntimeCode.Read(method); } catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or NotSupportedException) { continue; }
                foreach (var call in code)
                    if (call.IsCall && call.Member is { } member && bounds.TryGetValue(member.DeclaringType + "." + member.Name, out var reader))
                        written.Add($"{member.DeclaringType}.{member.Name} in {type.Name}.{method.Name} (read by {reader})");
            }
        Assert.True(written.Count == 0, "A counter loop's bound a move reads written by the game's code (follow it, or leave the loop a gap):\n" + string.Join("\n", written));
    }
}
