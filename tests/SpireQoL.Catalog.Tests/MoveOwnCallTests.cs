using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The powers a move applies in the monster's own methods it calls (decision #838): MovePowers read only a move's own body, so Fabricator's moves,
/// whose SpawnBot (two calls down) gives each bot it makes Minion, showed no power on their Summon intent. The reader now follows the walk the catalog's
/// scan of every power a move gives uses (MonsterCode.OwnCalls), the same three calls deep, on both branches' code.
/// </summary>
[Collection(GameFightCollection.Name)]
public class MoveOwnCallTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    /// <summary>The methods the walk reaches from a branch's monster's move, each as "Caller>Callee" for each call it follows (callers first).</summary>
    private static List<string> Reached(BranchCode code, string monster, string move)
    {
        var type = code.Monsters().Single(candidate => candidate.Name == monster);
        var walk = MonsterCode.OwnCalls(MonsterCode.Moves(type).Single(method => method.Name == move), body => code.Read(body)
            .Select((instruction, at) => (at, instruction)).Where(each => each.instruction.IsCall).Select(each => (each.at, code.Callee(body, each.instruction))));
        return walk.All().SelectMany(reached => reached.Calls.Select(call => $"{reached.Method.Name}>{call.Called.Method.Name}")).ToList();
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void AMovesWalkFollowsEachCallToItsMonstersOwnMethodsAsTheGameMakesIt(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(path);
        // FabricateMove: SpawnDefensiveBot, then SpawnAggroBot, each calling SpawnBot: SpawnBot is reached once for each call.
        Assert.Equal(new[] { "FabricateMove>SpawnDefensiveBot", "FabricateMove>SpawnAggroBot", "SpawnDefensiveBot>SpawnBot", "SpawnAggroBot>SpawnBot" },
            Reached(code, nameof(Fabricator), "FabricateMove"));
        // Its own getters are its own methods too (the attack's damage).
        Assert.Equal(new[] { "FabricatingStrikeMove>get_FabricatingStrikeDamage", "FabricatingStrikeMove>SpawnAggroBot", "SpawnAggroBot>SpawnBot" },
            Reached(code, nameof(Fabricator), "FabricatingStrikeMove"));
        // Only the monster's own methods: the game's commands and MonsterModel's own (get_Creature, its attack's FromMonster) aren't followed.
        Assert.Equal(new[] { "DisintegrateMove>get_DisintegrateDamage" }, Reached(code, nameof(Fabricator), "DisintegrateMove"));
    }

    private static MoveState Move(MonsterModel monster, string moveId) => (MoveState)monster.MoveStateMachine!.States[moveId];

    private static string Shown(IEnumerable<MovePowers.Applied> powers) =>
        string.Join(", ", powers.Select(applied => $"{applied.Power.Name} {(applied.Maybe ? "?" : applied.Amount?.ToString(System.Globalization.CultureInfo.InvariantCulture))}"));

    [Fact]
    public void APowerAMoveGivesInItsMonstersOwnMethodsIsOnItsIntent()
    {
        // SpawnBot: if (CombatState.IsLiveCombat() && !Creature.IsDead) { target = CreatureCmd.Add(bot); PowerCmd.Apply<MinionPower>(target, 1) }.
        var fight = new GameFight();
        var creature = fight.Combat.CreateCreature(ModelDb.Monster<Fabricator>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(creature);
        var fabricator = creature.Monster!;
        fabricator.SetUpForCombat();
        // Each call's Apply is on a branch of SpawnBot (decision #109): read as only some ways through the move apply it.
        var calls = MovePowers.CallsOf(SimAdapter.PerformOf(Move(fabricator, "FABRICATE_MOVE"))!);
        Assert.Equal(new[] { nameof(MinionPower), nameof(MinionPower) }, calls.Select(call => call.Power.Name));
        Assert.All(calls, call => Assert.False(call.Certain));
        // The move about to happen: its branch read from its code with the monster now (MoveBranches.FromCode: a live fight, the Fabricator alive), each
        // bot it makes given Minion 1, as the forecast audit holds it to.
        Assert.Equal("MinionPower 1, MinionPower 1", Shown(MovePowers.Of(fabricator, Move(fabricator, "FABRICATE_MOVE"))));
        Assert.Equal("MinionPower 1", Shown(MovePowers.Of(fabricator, Move(fabricator, "FABRICATING_STRIKE_MOVE"))));
        Assert.Equal("", Shown(MovePowers.Of(fabricator, Move(fabricator, "DISINTEGRATE_MOVE"))));
        // A later move (Intent Forecast): its branch isn't settled from the board now, so the power is shown once, without a number (Ovicopter's Lay Eggs alike).
        Assert.Equal("MinionPower ?", Shown(MovePowers.Of(fabricator, Move(fabricator, "FABRICATE_MOVE"), now: false)));
    }
}
