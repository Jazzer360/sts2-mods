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
        // A later move (Intent Forecast, decision #841): SpawnBot's tests hold whenever the move is made (a live fight, the Fabricator alive, nothing before
        // them in Fabricate that can hurt it), so each bot's Minion is shown as for the move about to happen.
        Assert.Equal("MinionPower 1, MinionPower 1", Shown(MovePowers.Of(fabricator, Move(fabricator, "FABRICATE_MOVE"), now: false)));
        // Fabricating Strike asks after its attack, which Thorns may answer with a kill (decision #760): not settled for a later turn.
        Assert.Equal("MinionPower ?", Shown(MovePowers.Of(fabricator, Move(fabricator, "FABRICATING_STRIKE_MOVE"), now: false)));
        // The projection's bot doesn't settle it either (decision #846): it follows no enemy's HP past the enemy turn ending yours.
        Assert.Equal("MinionPower ?", Shown(MovePowers.Of(fabricator, Move(fabricator, "FABRICATING_STRIKE_MOVE"), now: false, creaturesAdded: 1)));
    }

    [Fact]
    public void ALaterLayEggsGivesMinionWhereTheProjectionLaysAnEgg()
    {
        // Ovicopter's Lay Eggs gives each egg Minion only where a slot is free as it lays it: the board then, which the projection of that turn follows
        // (decision #846: the eggs it lays there). With none known (no projection), it's left open.
        var fight = new GameFight();
        var creature = fight.Combat.CreateCreature(ModelDb.Monster<Ovicopter>().ToMutable(), CombatSide.Enemy, slot: null);
        fight.Combat.AddCreature(creature);
        var ovicopter = creature.Monster!;
        ovicopter.SetUpForCombat();
        var layEggs = Move(ovicopter, "LAY_EGGS_MOVE");
        Assert.Equal("MinionPower ?", Shown(MovePowers.Of(ovicopter, layEggs, now: false)));
        Assert.Equal("MinionPower 1", Shown(MovePowers.Of(ovicopter, layEggs, now: false, creaturesAdded: 2)));
        Assert.Equal("", Shown(MovePowers.Of(ovicopter, layEggs, now: false, creaturesAdded: 0)));
    }

    /// <summary>What lands whenever a branch's monster's move is made (MoveBranches.LandingLater), as each power's place among its applications; null: not settled.</summary>
    private static int[]? LandingLater(BranchCode code, string monster, string move, params string[] powers)
    {
        var type = code.Monsters().Single(candidate => candidate.Name == monster);
        return MoveBranches.LandingLater(ProgramReader.Read(type, code.Read, move), targets: "targets", powers)?.ToArray();
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void ALaterMovesTestsThatHoldWheneverItsMadeAreSettled(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        GameModels.EnsureLoaded();
        var code = BranchCode.Of(path);
        // SpawnBot: if (CombatState.IsLiveCombat() && !Creature.IsDead): both hold as Fabricate is made, before any of its steps can hurt the Fabricator.
        Assert.Equal(new[] { 0, 1 }, LandingLater(code, nameof(Fabricator), "FabricateMove", nameof(MinionPower), nameof(MinionPower)));
        // After Fabricating Strike's attack, beta's SpawnBot asks whether the Fabricator is dead, which isn't known for a later turn (Thorns may kill it);
        // main's asks only for the live fight, so its bot gets Minion whatever the attack did.
        var strike = LandingLater(code, nameof(Fabricator), "FabricatingStrikeMove", nameof(MinionPower));
        if (branch == "main") Assert.Equal(new[] { 0 }, strike);
        else Assert.Null(strike);
        // A free slot for each egg is the board's then.
        Assert.Null(LandingLater(code, nameof(Ovicopter), "LayEggsMove", nameof(MinionPower)));
    }
}
