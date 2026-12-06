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
    /// <summary>The moves whose left-out steps the projection follows: it's unknown past the enemies' turn's end each makes (MoveLeftOutAction).</summary>
    private static readonly Dictionary<string, string> ProjectionStopsAt = new()
    {
        ["TestSubject.RespawnMove"] = "Nemesis on its second respawn and Adaptable taken off it then, on its count of respawns the move adds one to first: the reader doesn't build a step on a field the move stores first (TRACKER: a move step left out)",
    };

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
