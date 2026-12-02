using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Every monster's code read into programs (decision #195): each move (the method a MoveState performs) and each hook body (the game's
/// virtual methods it overrides) of every monster on both game branches is read with nothing the reader couldn't follow, and each command
/// in it is translated into the enemy turn's action (SimAdapter.MoveCommandsTranslated) or is a named gap with why
/// (MoveCommandsNotTranslated). A monster a game update adds, or a command it calls that nothing names, fails here before anyone fights it.
/// </summary>
public class MonsterProgramTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    /// <summary>Every move and hook of every monster on the branch, each with its program.</summary>
    private static List<(string Name, bool IsMove, ModelProgram Program)> Programs(BranchCode code)
    {
        var programs = new List<(string, bool, ModelProgram)>();
        foreach (var monster in MonsterCode.Monsters(code.Assembly.GetTypes()))
        {
            foreach (var move in MonsterCode.Moves(monster)) programs.Add(($"{monster.Name}.{move.Name}", true, ProgramReader.Read(monster, code.Read, move.Name)));
            foreach (var hook in MonsterCode.Hooks(monster)) programs.Add(($"{monster.Name}.{hook.Name}", false, ProgramReader.Read(monster, code.Read, hook.Name)));
        }
        return programs;
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryMoveAndHookIsReadAndEachCommandTranslatedOrANamedGap(string branch)
    {
        if (!File.Exists(PathOf(branch))) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(PathOf(branch));
        var programs = Programs(code);
        var unread = programs.SelectMany(entry => entry.Program.Unknowns.Select(reason => $"{entry.Name}: {reason}")).ToList();
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (name, _, program) in programs)
            foreach (var command in program.Commands)
                if (!SimAdapter.MoveCommandsTranslated.ContainsKey(command.Command.FullName) && !SimAdapter.MoveCommandsNotTranslated.ContainsKey(command.Command.FullName))
                    missing.Add($"{command.Command.FullName} ({name})");
        Assert.True(unread.Count == 0, $"Monster code the reader can't follow ({branch}):\n" + string.Join("\n", unread));
        Assert.True(missing.Count == 0, $"Commands a monster's move or hook calls with no translation and no named gap ({branch}):\n" + string.Join("\n", missing));
        // The reader finds the moves and hooks by their shape: a game update that changes the shape loses them all at once.
        Assert.True(programs.Count(entry => entry.IsMove) > 300, $"only {programs.Count(entry => entry.IsMove)} moves found ({branch})");
        Assert.True(programs.Count(entry => !entry.IsMove) > 80,$"only {programs.Count(entry => !entry.IsMove)} hooks found ({branch})");
    }

    [Fact]
    public void EveryTranslationAndGapIsACommandAMonsterCalls()
    {
        var called = new HashSet<string>(StringComparer.Ordinal);
        foreach (var branch in new[] { "beta", "main" })
        {
            if (!File.Exists(PathOf(branch))) return;
            var code = BranchCode.Of(PathOf(branch));
            foreach (var (_, _, program) in Programs(code))
                foreach (var command in program.Commands) called.Add(command.Command.FullName);
        }
        var stale = SimAdapter.MoveCommandsTranslated.Keys.Concat(SimAdapter.MoveCommandsNotTranslated.Keys).Where(command => !called.Contains(command)).ToList();
        Assert.True(stale.Count == 0, "Named, but no monster's move or hook calls it on either branch:\n" + string.Join("\n", stale));
        Assert.Empty(SimAdapter.MoveCommandsTranslated.Keys.Intersect(SimAdapter.MoveCommandsNotTranslated.Keys));
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void APowersOwnMethodAMoveCallsIsReadAsItsSteps(string branch)
    {
        // A power's own method a monster's move calls is read as the move's steps, its this the power the call is on (decision #420).
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var monsters = MonsterCode.Monsters(code.Assembly.GetTypes()).ToDictionary(type => type.Name);
        ModelProgram Read(string monster, string move) => ProgramReader.Read(monsters[monster], code.Read, move);
        // Decimillipede's Reattach: ReattachPower.DoReattach on its own Reattach, a heal of that power's owner by its amount while another segment lives,
        // and its own data's isReviving set back, on the move's live-fight test.
        var reattach = Read("DecimillipedeSegment", "ReattachMove");
        Assert.DoesNotContain(reattach.Commands, command => command.Command.FullName == "ReattachPower.DoReattach");
        var heal = Assert.Single(reattach.Commands);
        Assert.Equal("CreatureCmd.Heal", heal.Command.FullName);
        Assert.Equal("this.Creature.GetPower<ReattachPower>().Owner", heal.Values[0].ToString());
        Assert.Equal("this.Creature.GetPower<ReattachPower>().Amount", heal.Values[1].ToString());
        Assert.Contains("GetOtherSegments", heal.Condition?.ToString());
        Assert.Contains("IsLiveCombat", heal.Condition?.ToString());
        Assert.Contains(reattach.All().OfType<StoreStep>(), store => store.Field == ProgramReader.OwnPowerPrefix + "ReattachPower.Data.isReviving");
        // Gremlin Merc's Gimme: ThieveryPower.Steal on each Thievery it has, your gold lost (its amount, no more than you have) and its own Gold counted up.
        var gimme = Read("GremlinMerc", "GimmeMove");
        Assert.DoesNotContain(gimme.Commands, command => command.Command.FullName == "ThieveryPower.Steal");
        var steals = Assert.Single(gimme.Steps.OfType<LoopStep>());
        Assert.Contains("GetPowerInstances", steals.Items?.ToString());
        var loseGold = Assert.Single(steals.Body.OfType<CommandStep>());
        Assert.Equal("PlayerCmd.LoseGold", loseGold.Command.FullName);
        Assert.Equal("each.Target.Player", loseGold.Values[1].ToString());
        Assert.Contains(steals.Body.OfType<StoreStep>(), store => store.Field == ProgramReader.OwnPowerPrefix + "ThieveryPower.DynamicVars.Gold");
        // Thieving Hopper's Thievery: SwipePower.Steal of each card it takes on the Swipe it makes, the card's owner its target, the card kept, and the card's
        // deck version taken out of your deck, the run's map history noting it (a change no other reading names: a step, never dropped); then the Swipe applied.
        var thievery = Read("ThievingHopper", "ThieveryMove");
        Assert.DoesNotContain(thievery.Commands, command => command.Command.FullName == "SwipePower.Steal");
        var swipes = thievery.Steps.OfType<LoopStep>().Single(loop => loop.Body.OfType<CommandStep>().Any(command => command.Command.FullName == "PowerCmd.Apply"));
        Assert.Equal(new[] { "Power.SwipePower.Target", "Power.SwipePower.StolenCard" }, swipes.Body.OfType<StoreStep>().Select(store => store.Field));
        Assert.Equal(new[] { "CardPileCmd.RemoveFromDeck", "PlayerMapPointHistoryEntry.MarkLootStolen", "PowerCmd.Apply" }, swipes.Body.OfType<CommandStep>().Select(command => command.Command.FullName));
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void AMovesProgramIsItsCode(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var monsters = MonsterCode.Monsters(code.Assembly.GetTypes()).ToDictionary(type => type.Name);
        // Byrdonis' Peck: one attack of PeckDamage, PeckRepeat hits.
        var peck = Assert.Single(ProgramReader.Read(monsters["Byrdonis"], code.Read, "PeckMove").Commands);
        Assert.Equal("DamageCmd.Attack", peck.Command.FullName);
        Assert.Equal("PeckRepeat", peck.HitCountValue?.ToString()?.Replace("this.", "", StringComparison.Ordinal));
        // Axebot's Hammer Uppercut: its attack, then Weak and Frail on its targets, in that order.
        Assert.Equal(new[] { "DamageCmd.Attack", "PowerCmd.Apply<WeakPower>", "PowerCmd.Apply<FrailPower>" },
            ProgramReader.Read(monsters["Axebot"], code.Read, "HammerUppercutMove").Commands.Select(command => command.Name));
    }

    [Fact]
    public void AHooksStoresAndModelActionsAreSteps()
    {
        if (!File.Exists(BranchCode.BetaPath)) return;
        var code = BranchCode.Of(BranchCode.BetaPath);
        var queen = MonsterCode.Monsters(code.Assembly.GetTypes()).Single(type => type.Name == "Queen");
        // Queen's AfterDeath: when her Amalgam dies, she notes it (HasAmalgamDied, read by her conditional move branch) and switches Burn
        // Bright for Me to Enrage (SetMoveImmediate).
        var program = ProgramReader.Read(queen, code.Read, "AfterDeath");
        Assert.Contains(program.All().OfType<StoreStep>(), store => store.Field == "HasAmalgamDied" && store.Value.ToString() == "1");
        Assert.Contains(program.Commands, command => command.Command.FullName == "MonsterModel.SetMoveImmediate");
        // A store to another object's property (Surprise's heistPower.Target = ...) isn't the model's own state: it's the set-up of the power it made
        // (decision #458), "Made.HeistPower.Target".
        var surprise = code.Models().Single(type => type.Name == "SurprisePower");
        Assert.All(ProgramReader.Read(surprise, code.Read, "AfterDeath").All().OfType<StoreStep>(), store => Assert.Equal(ProgramReader.MadeMonsterPrefix + "HeistPower.Target", store.Field));
        // base.AfterAddedToRoom() is MonsterModel's own code (nothing), not a step.
        Assert.DoesNotContain(ProgramReader.Read(code.Assembly.GetTypes().Single(type => type.Name == "Byrdonis" && type.Namespace == "MegaCrit.Sts2.Core.Models.Monsters"), code.Read, "AfterAddedToRoom").Commands,
            command => command.Command.DeclaringType == "MonsterModel");
    }
}
