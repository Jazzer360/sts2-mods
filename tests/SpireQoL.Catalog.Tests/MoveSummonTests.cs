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
/// explodes on its next turn; an egg (an HP among several) joins with its HP a roll (decision #593) after a play and in the projection, where it hatches
/// (its hatchling's HP a roll too), then nibbles.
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
        Assert.All(eggs, egg => Assert.True(egg.Spawn.Hp.Count > 1));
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
    public void AfterAPlayTheEggsJoinWithTheirHpARoll()
    {
        // Their HP among several is a roll the enemy turn after a play doesn't branch on (decision #593): each joins with its HP a roll, in its slot, with
        // Hatch 2 and its Minion, and the turn stays known (they make no move that turn). Before: nothing joined after a play, silently.
        var fight = Encounter<OvicopterNormal>();
        var ovicopter = Enemy<Ovicopter>(fight, "ovicopter", "LAY_EGGS_MOVE");
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var outcome = SimEngine.Run(state);
        Assert.Empty(outcome.UnmodelledReasons);
        var eggs = Assert.Single(outcome.Branches).Enemies.Where(enemy => enemy.AddedBy == ids[ovicopter]).ToList();
        Assert.Equal(3, eggs.Count);
        // Hatch 2 as they join, 1 once the enemies' side's turn ends (HatchPower.AfterSideTurnEnd).
        Assert.All(eggs, egg => Assert.Equal((true, true, 1, 1), (egg.HpRolled, egg.InSlot, egg.Powers[PowerId.Hatch], egg.Powers[PowerId.Minion])));
    }

    [Fact]
    public void AfterAPlayTheTwoTailedRatsRatJoinsWithItsHpARoll()
    {
        // Call for Backup: a rat in the encounter's last free slot (decision #416), after a play too, its HP a roll (decision #593). Before: nothing joined.
        var fight = Encounter<TwoTailedRatsNormal>();
        var rat = Enemy<TwoTailedRat>(fight, "third", "CALL_FOR_BACKUP_MOVE");
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var outcome = SimEngine.Run(state);
        Assert.Empty(outcome.UnmodelledReasons);
        var joined = Assert.Single(Assert.Single(outcome.Branches).Enemies, enemy => enemy.AddedBy == ids[rat]);
        Assert.True(joined.HpRolled && joined.InSlot);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FurCoatsMarkedRoomIsDecidedOnTheBoardAndItsRatJoinsAtOneHp(bool marked)
    {
        // FurCoat.AfterCreatureAddedToCombat (decision #594): GetMarkedCoords() is there and holds the room the run is in (RunState.CurrentMapPoint.coord),
        // each decided on the board from the game's objects; in a marked room the rat Call for Backup adds joins at 1 HP, its max HP a roll (not known).
        var fight = Encounter<TwoTailedRatsNormal>();
        var rat = Enemy<TwoTailedRat>(fight, "third", "CALL_FOR_BACKUP_MOVE");
        var map = new MegaCrit.Sts2.Core.Map.MockCraftedActMap(width: 3, height: 3, new MegaCrit.Sts2.Core.Map.MapPoint(0, 0), new MegaCrit.Sts2.Core.Map.MapPoint(0, 2));
        map.Put(col: 1, row: 1);
        fight.Run.Map = map;
        fight.Run.AddVisitedMapCoord(new MegaCrit.Sts2.Core.Map.MapCoord { col = 1, row = 1 });
        var furCoat = (MegaCrit.Sts2.Core.Models.Relics.FurCoat)ModelDb.Relic<MegaCrit.Sts2.Core.Models.Relics.FurCoat>().ToMutable();
        void Saved(string property, object value) => typeof(MegaCrit.Sts2.Core.Models.Relics.FurCoat).GetProperty(property, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(furCoat, value);
        Saved("FurCoatCoordCols", new[] { 1 });
        Saved("FurCoatCoordRows", new[] { marked ? 1 : 2 });
        Saved("FurCoatCoordsSet", true);
        fight.Me.AddRelicInternal(furCoat);
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var read = Assert.IsType<ReadModel>(SimModels.Get(nameof(MegaCrit.Sts2.Core.Models.Relics.FurCoat)));
        var told = read.OwnFields.Where(field => field.Field.StartsWith(HookField.BoardPrefix, StringComparison.Ordinal)).Select(field => state.You.Fields[field.Key]).ToList();
        Assert.Equal(new[] { 1, marked ? 1 : 0 }, told);
        var outcome = SimEngine.Run(state);
        Assert.Empty(outcome.UnmodelledReasons);
        var joined = Assert.Single(Assert.Single(outcome.Branches).Enemies, enemy => enemy.AddedBy == ids[rat]);
        if (marked) Assert.Equal((1, null, false), (joined.Hp, joined.MaxHp, joined.HpRolled));
        else Assert.True(joined.HpRolled);
    }

    [Fact]
    public void AfterAPlayFabricatorsBotsAreABranchEachJoiningWithTheirHpARoll()
    {
        // Fabricate: two bots, each a random one of a set other than the last it made (decision #379), a branch per pick before the enemy turn after a play
        // too (decision #593), each bot with its Minion and its HP a roll. Before: no bot joined after a play, silently.
        var fight = Encounter<FabricatorNormal>();
        var fabricator = Enemy<Fabricator>(fight, "fabricator", "FABRICATE_MOVE");
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var outcome = SimEngine.Run(state);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(outcome.Branches.Count > 1);
        Assert.Equal(1.0, outcome.Branches.Sum(branch => branch.Weight), precision: 9);
        foreach (var branch in outcome.Branches)
        {
            var bots = branch.Enemies.Where(enemy => enemy.AddedBy == ids[fabricator]).ToList();
            Assert.Equal(2, bots.Count);
            Assert.All(bots, bot => Assert.True(bot.HpRolled && bot.Powers[PowerId.Minion] == 1));
        }
    }

    [Fact]
    public void FabricatorsBotsMakeEachCandidatesMoveInTheProjection()
    {
        // Decision #599: Fabricate's bots join as creatures whose class is a roll (decision #598); on the next turn each makes every candidate's move from
        // that bot's own rules (read from the picks' options), a branch each: the defence bot Guard or Noise, the aggro bot Zap (14) or Stab (11). The
        // Fabricator's own Fabricating Strike stays exact. Before: the bots' rules weren't read and they made no move counted, silently.
        var fight = Encounter<FabricatorNormal>();
        Enemy<Fabricator>(fight, "fabricator", "FABRICATE_MOVE");
        var input = SimAdapter.ProjectionStart(fight.Me, fight.Combat)!;
        Assert.Equal(new[] { "Guardbot", "Noisebot", "Stabbot", "Zapbot" }, input.Joining.Keys.Order(StringComparer.Ordinal));
        var projection = Project(fight, out var ids);
        var defence = ids.Values.Max() + 1;
        Assert.NotNull(projection.Of(turn: 0, enemyId: defence, move: "Guardbot:GUARD_MOVE"));
        Assert.NotNull(projection.Of(turn: 0, enemyId: defence, move: "Noisebot:NOISE_MOVE"));
        Assert.Equal(new[] { 14 }, projection.Of(turn: 0, enemyId: defence + 1, move: "Zapbot:ZAP")!.Lands);
        Assert.Equal(new[] { 11 }, projection.Of(turn: 0, enemyId: defence + 1, move: "Stabbot:STAB_MOVE")!.Lands);
        var strike = projection.Of(turn: 0, enemyId: ids.Values.Single(), move: "FABRICATING_STRIKE_MOVE")!;
        Assert.Equal((null, null), (strike.Unknown, strike.Uncertain));
        Assert.Equal(new[] { 18 }, strike.Lands);
    }

    [Fact]
    public void ACertainBotsMoveIsFollowedAfterFabricatingStrike()
    {
        // The last bot made a Zapbot: Fabricating Strike's bot is a Stabbot, certainly; its Stab (11) lands on the next turn. Before: its rules weren't read.
        var fight = Encounter<FabricatorNormal>();
        var fabricator = Enemy<Fabricator>(fight, "fabricator", "FABRICATING_STRIKE_MOVE");
        typeof(Fabricator).GetField("_lastSpawned", Private)!.SetValue(fabricator.Monster, ModelDb.Monster<Zapbot>());
        var projection = Project(fight, out var ids);
        var stab = projection.Of(turn: 0, enemyId: ids.Values.Max() + 1, move: "STAB_MOVE")!;
        Assert.Null(stab.Unknown);
        Assert.Equal(new[] { 11 }, stab.Lands);
    }

    [Fact]
    public void ABoardBotsTurnsAreFollowedPastFabricatorsPickOfTwoBotsOrOne()
    {
        // A Zapbot on the board and the Fabricator about to make Fabricating Strike (its bot a Stabbot: the last it made a Zapbot): three alive, so its
        // next move is a random pick, Fabricate (two bots) or Fabricating Strike (one). The second of Fabricate's bots joins in half the branches: the
        // projection goes on with it there by that chance (decision #601), and the board Zapbot's Zap on the turn after stays exact. Before: that turn was
        // unknown ("a roll decides which enemies are in the fight").
        var fight = Encounter<FabricatorNormal>();
        var fabricator = Enemy<Fabricator>(fight, "fabricator", "FABRICATING_STRIKE_MOVE");
        typeof(Fabricator).GetField("_lastSpawned", Private)!.SetValue(fabricator.Monster, ModelDb.Monster<Zapbot>());
        var zapbot = Enemy<Zapbot>(fight, "bot1", "ZAP");
        var projection = Project(fight, out var ids);
        Assert.Equal(new[] { "FABRICATE_MOVE", "FABRICATING_STRIKE_MOVE" }, projection.ForecastOf(ids[fabricator])![0].Moves.Select(move => move.Move).Order(StringComparer.Ordinal));
        for (var turn = 1; turn < 3; turn++)
        {
            var zap = projection.Of(turn, enemyId: ids[zapbot], move: "ZAP")!;
            Assert.True(zap.Unknown == null, zap.Unknown);
            Assert.Equal(projection.Of(turn: 0, enemyId: ids[zapbot], move: "ZAP")!.Lands, zap.Lands);
        }
    }

    [Fact]
    public void ToughEggsHatchNamesTheEggItselfAsItJoins()
    {
        // Hatch's steps on the egg (Hatch and its other powers taken off, its HP set by a roll) are read before it joins, on Who.Itself (decision #599),
        // and land on it once it has its id. Before: the steps were left out, silently, the egg read with nothing to do.
        var fight = Encounter<OvicopterNormal>();
        Enemy<Ovicopter>(fight, "ovicopter", "LAY_EGGS_MOVE");
        var input = SimAdapter.ProjectionStart(fight.Me, fight.Combat)!;
        var hatch = input.Joining[nameof(ToughEgg)].Moves["HATCH_MOVE"].Actions!;
        Assert.Contains(hatch, action => action is MoveSetHpAction set && set.To.SequenceEqual(new[] { Who.Itself }));
        Assert.Contains(hatch, action => action is MoveRemovePowerAction { Power: var power } removal && power == PowerId.Hatch && removal.To.SequenceEqual(new[] { Who.Itself }));
    }

    [Fact]
    public void ToughEggsHatchSetsItsHpByARollItsBoundsRead()
    {
        // Hatch(): CreatureCmd.SetMaxAndCurrentHp(ScaleHpForMultiplayer(RunRng.Niche.NextInt(HatchlingMinHp, HatchlingMaxHp + 1), ...)): every value between
        // its bounds, read from its code (never the roll). After a play its HP is a roll from there (decision #593), the turn known while nothing reads it.
        var fight = new GameFight();
        var egg = Enemy<ToughEgg>(fight, slot: null, moveId: "HATCH_MOVE");
        var state = SimAdapter.Build(fight.Me, fight.Combat, out var ids);
        var set = Assert.Single(state.Enemy(ids[egg])!.Move!.OfType<MoveSetHpAction>());
        var hatchling = (ToughEgg)egg.Monster!;
        Assert.Equal(Enumerable.Range(hatchling.HatchlingMinHp, hatchling.HatchlingMaxHp - hatchling.HatchlingMinHp + 1), set.Rolled!);
        Assert.True(set.Current);
        var outcome = SimEngine.Run(state);
        Assert.Empty(outcome.UnmodelledReasons);
        Assert.True(Assert.Single(outcome.Branches).Enemy(ids[egg])!.HpRolled);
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
