using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A monster's own true-or-false its move rules ask is asked of the simulated state, not decided as it stands on the board (decision #427), on the
/// game's own monsters: the Intent Forecast follows it as a move of its own changes it (Frog Knight's Beetle Charge setting HasBeetleCharged) and as
/// a play changes it (Bowlbug Rock's IsOffBalance, which Imbalanced sets when your block takes its Headbutt whole, and its Dizzy clears).
/// </summary>
[Collection(GameFightCollection.Name)]
public class MonsterFlagTests
{
    /// <summary>A monster of type T in the fight, its next move <paramref name="moveId"/>, made last (its machine's log), as the game's turn leaves it.</summary>
    private static Creature Enemy<T>(GameFight fight, string moveId) where T : MonsterModel
    {
        var creature = fight.Combat.CreateCreature(ModelDb.Monster<T>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(creature);
        var monster = creature.Monster!;
        monster.SetUpForCombat();
        var move = (MoveState)monster.MoveStateMachine!.States[moveId];
        typeof(MonsterModel).GetProperty(nameof(MonsterModel.NextMove))!.SetValue(monster, move);
        monster.MoveStateMachine.ForceCurrentState(move);
        monster.MoveStateMachine.StateLog.Add(move);
        // Its AfterAddedToRoom's powers (Bowlbug Rock's Imbalanced), which a fight built here doesn't run.
        if (monster is BowlbugRock) ModelDb.Power<MegaCrit.Sts2.Core.Models.Powers.ImbalancedPower>().ToMutable().ApplyInternal(creature, amount: 1m);
        return creature;
    }

    /// <summary>The projection of the board over <paramref name="turns"/> later turns (more than the Intent Forecast's three, where a test needs them).</summary>
    private static (Projection Projection, int Id) Project(GameFight fight, Creature enemy, int turns)
    {
        var input = SimAdapter.ProjectionStart(fight.Me, fight.Combat)!;
        var given = input.Turns.Concat(Enumerable.Repeat<IReadOnlyList<ProjectedChoice>>(Array.Empty<ProjectedChoice>(), Math.Max(0, turns - input.Turns.Count))).ToList();
        return (SimEngine.Project(input.State, given, input.Rules, input.Joining), input.Ids[enemy]);
    }

    /// <summary>Each later turn's move, while certain ("?" for a turn with more than one).</summary>
    private static string Moves(Projection projection, int enemyId) =>
        string.Join(" | ", projection.ForecastOf(enemyId)!.Select(turn => turn.Moves.Count == 1 ? turn.Moves[0].Move : "?"));

    /// <summary>
    /// The creature stunned as CreatureCmd.Stun(creature, stunMove) stuns it: Creature.StunInternal's STUNNED move, its code the game's wrapper around
    /// the monster's own <paramref name="stunMove"/> (its closure made here as the game makes it), its follow-up <paramref name="followUp"/>; set as
    /// SetMoveImmediate sets it, without its creature node (none outside the game).
    /// </summary>
    private static void Stun(Creature creature, string stunMove, string followUp)
    {
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        var monster = creature.Monster!;
        var own = (Func<IReadOnlyList<Creature>, Task>)Delegate.CreateDelegate(typeof(Func<IReadOnlyList<Creature>, Task>), monster, monster.GetType().GetMethod(stunMove, all)!);
        var closure = typeof(MegaCrit.Sts2.Core.Commands.CreatureCmd).GetNestedTypes(all)
            .First(type => type.GetMethods(all).Any(method => method.Name.Contains("<Stun>g__Wrapper", StringComparison.Ordinal)));
        var made = Activator.CreateInstance(closure, nonPublic: true)!;
        closure.GetField("creature", all)!.SetValue(made, creature);
        closure.GetField("stunMove", all)!.SetValue(made, own);
        var wrapper = (Func<IReadOnlyList<Creature>, Task>)Delegate.CreateDelegate(typeof(Func<IReadOnlyList<Creature>, Task>), made,
            closure.GetMethods(all).First(method => method.Name.Contains("<Stun>g__Wrapper", StringComparison.Ordinal)));
        var stunned = new MoveState("STUNNED", wrapper, new MegaCrit.Sts2.Core.MonsterMoves.Intents.StunIntent())
        {
            FollowUpStateId = followUp, MustPerformOnceBeforeTransitioning = true,
        };
        typeof(MonsterModel).GetProperty(nameof(MonsterModel.NextMove))!.SetValue(monster, stunned);
        monster.MoveStateMachine!.ForceCurrentState(stunned);
    }

    private static void SetFlag(MonsterModel monster, string name, bool value) =>
        monster.GetType().GetProperty(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)!.SetValue(monster, value);

    [Fact]
    public void FrogKnightsBeetleChargeSetsTheFlagItsBranchAsks()
    {
        // Below half HP, its HALF_HEALTH branch after For the Queen picks Beetle Charge unless HasBeetleCharged; Beetle Charge sets it (HasBeetleCharged =
        // true, a store the projection keeps: MoveStoreAction). From Beetle Charge on screen with the flag clear (it's set as the move runs): Tongue Lash,
        // Strike Down Evil, For the Queen, then Tongue Lash, the branch asking the flag the charge set. Decided as it stood on the board, it charged again.
        var fight = new GameFight();
        fight.Me.Creature.SetMaxHpInternal(999);
        fight.Me.Creature.SetCurrentHpInternal(999);
        var knight = Enemy<FrogKnight>(fight, "BEETLE_CHARGE");
        knight.SetCurrentHpInternal(knight.MaxHp / 2 - 1);
        var (projection, id) = Project(fight, knight, turns: 4);
        Assert.Equal("TONGUE_LASH | STRIKE_DOWN_EVIL | FOR_THE_QUEEN | TONGUE_LASH", Moves(projection, id));
    }

    [Fact]
    public void FrogKnightsBranchAsksTheFlagAsTheGameHasIt()
    {
        // For the Queen on screen, below half HP: the branch next is Beetle Charge with the flag clear, Tongue Lash once it charged (seeded from the game's
        // monster: MoveConditions.CounterFields).
        foreach (var (charged, next) in new[] { (false, "BEETLE_CHARGE"), (true, "TONGUE_LASH") })
        {
            var fight = new GameFight();
            fight.Me.Creature.SetMaxHpInternal(999);
            fight.Me.Creature.SetCurrentHpInternal(999);
            var knight = Enemy<FrogKnight>(fight, "FOR_THE_QUEEN");
            knight.SetCurrentHpInternal(knight.MaxHp / 2 - 1);
            SetFlag(knight.Monster!, "HasBeetleCharged", charged);
            var (projection, id) = Project(fight, knight, turns: 1);
            Assert.Equal(next, Moves(projection, id).Split(" | ")[0]);
        }
    }

    [Fact]
    public void BowlbugRocksBranchAsksTheFlagItsDizzyCleared()
    {
        // Stunned after a Headbutt your block took whole (Imbalanced set IsOffBalance; its stun's move is its Dizzy, which clears it, then its Headbutt):
        // the Headbutt's follow-up branch asks IsOffBalance of the projected state, so the Headbutt after it is a Headbutt again where nothing blocks it
        // whole. Decided as it stood on the board (set), the branch went to Dizzy.
        var fight = new GameFight();
        fight.Me.Creature.SetMaxHpInternal(999);
        fight.Me.Creature.SetCurrentHpInternal(999);
        var bowlbug = Enemy<BowlbugRock>(fight, "HEADBUTT_MOVE");
        var monster = (BowlbugRock)bowlbug.Monster!;
        monster.IsOffBalance = true;
        Stun(bowlbug, "DizzyMove", followUp: "HEADBUTT_MOVE");
        var (projection, id) = Project(fight, bowlbug, turns: 3);
        Assert.Equal("HEADBUTT_MOVE | HEADBUTT_MOVE | HEADBUTT_MOVE", Moves(projection, id));
    }

    [Fact]
    public void BowlbugRocksStunnedMoveIsItsDizzy()
    {
        // Its Headbutt's stun (CreatureCmd.Stun(base.Creature, DizzyMove), its follow-up the Headbutt it made) is its Dizzy in every way the forecast reads
        // (decision #586): the same code, the same move after it, the same intent. The forecast audit holds the projection's Dizzy to it.
        var fight = new GameFight();
        var bowlbug = Enemy<BowlbugRock>(fight, "HEADBUTT_MOVE");
        Stun(bowlbug, "DizzyMove", followUp: "HEADBUTT_MOVE");
        Assert.Equal("DIZZY_MOVE", SimAdapter.StunnedAs(bowlbug.Monster!, bowlbug.Monster!.NextMove!));
        // A stun going on to another move, or holding the code of a move with other intents, is none of its moves.
        Stun(bowlbug, "DizzyMove", followUp: "DIZZY_MOVE");
        Assert.Null(SimAdapter.StunnedAs(bowlbug.Monster!, bowlbug.Monster!.NextMove!));
        Stun(bowlbug, "HeadbuttMove", followUp: "POST_HEADBUTT");
        Assert.Null(SimAdapter.StunnedAs(bowlbug.Monster!, bowlbug.Monster!.NextMove!));
    }

    [Fact]
    public void BowlbugRocksHeadbuttTakenWholeByAPlaysBlockStunsIt()
    {
        // The play changes the flag: with no block, its Headbutt lands and the next is a Headbutt again; with block enough to take it whole, Imbalanced
        // sets IsOffBalance and its Headbutt's branch after it asks the flag set: its Dizzy, then a Headbutt (Dizzy cleared it). The game's move there is
        // the stun's (STUNNED: its code the same DizzyMove, its follow-up the Headbutt it was making, its intent a stun), so what happens is the same
        // (SimAdapter.StunnedAs: decision #586).
        foreach (var (block, next) in new[] { (0, "HEADBUTT_MOVE | HEADBUTT_MOVE | HEADBUTT_MOVE"), (999, "DIZZY_MOVE | HEADBUTT_MOVE | HEADBUTT_MOVE") })
        {
            var fight = new GameFight();
            fight.Me.Creature.SetMaxHpInternal(999);
            fight.Me.Creature.SetCurrentHpInternal(999);
            var bowlbug = Enemy<BowlbugRock>(fight, "HEADBUTT_MOVE");
            var input = SimAdapter.ProjectionStart(fight.Me, fight.Combat)!;
            input.State.You.Block = block;
            var projection = SimEngine.Project(input.State, input.Turns, input.Rules, input.Joining);
            Assert.Equal(next, Moves(projection, input.Ids[bowlbug]));
        }
    }

    /// <summary>Knowledge Demon's count of its Curses of Knowledge (its private _curseOfKnowledgeCounter, which its CurseOfKnowledgeCounter property sets).</summary>
    private static void SetCurses(MonsterModel monster, int curses) =>
        typeof(KnowledgeDemon).GetField("_curseOfKnowledgeCounter", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(monster, curses);

    [Fact]
    public void KnowledgeDemonsBranchAsksTheCursesItsCurseCounted()
    {
        // Its cycle: Curse of Knowledge, Slap, Knowledge Overwhelming, Ponder, then a branch on its count of curses (_curseOfKnowledgeCounter < 3: Curse of
        // Knowledge again, else Slap). Its Curse adds one to the count as it runs (CurseOfKnowledgeCounter++, on the live fight: decision #750), so from its
        // third Curse on screen (2 before it) the branch four turns on goes to Slap; from its first (0), to another Curse. Decided as the board stood (2 < 3),
        // it cursed a fourth time, which the game's code can't (a fourth set throws).
        foreach (var (curses, after) in new[] { (2, "SLAP_MOVE"), (0, "CURSE_OF_KNOWLEDGE_MOVE") })
        {
            var fight = new GameFight();
            fight.Me.Creature.SetMaxHpInternal(999);
            fight.Me.Creature.SetCurrentHpInternal(999);
            var demon = Enemy<KnowledgeDemon>(fight, "CURSE_OF_KNOWLEDGE_MOVE");
            SetCurses(demon.Monster!, curses);
            var (projection, id) = Project(fight, demon, turns: 4);
            Assert.Equal($"SLAP_MOVE | KNOWLEDGE_OVERWHELMING_MOVE | PONDER_MOVE | {after}", Moves(projection, id));
        }
    }

    [Fact]
    public void KnowledgeDemonsBranchAsksTheCursesAsTheGameHasThem()
    {
        // Ponder on screen: the branch next asks the count as the game's monster has it (seeded: MoveConditions.CounterFields), its Curse past two, else Slap.
        foreach (var (curses, next) in new[] { (2, "CURSE_OF_KNOWLEDGE_MOVE"), (3, "SLAP_MOVE") })
        {
            var fight = new GameFight();
            fight.Me.Creature.SetMaxHpInternal(999);
            fight.Me.Creature.SetCurrentHpInternal(999);
            var demon = Enemy<KnowledgeDemon>(fight, "PONDER_MOVE");
            SetCurses(demon.Monster!, curses);
            var (projection, id) = Project(fight, demon, turns: 1);
            Assert.Equal(next, Moves(projection, id).Split(" | ")[0]);
        }
    }
}
