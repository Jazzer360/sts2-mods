using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The game's commands that change a creature's HP, read from CreatureCmd's code (decision #845), where MoveBranches kept a short list by hand: a later
/// move's test of its own life is settled only where no step before it can hurt it (decision #841), so a command missing from the list would settle one a
/// step could kill.
/// </summary>
public class HpCommandTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static readonly string[] HpProperties = { nameof(Creature.CurrentHp), nameof(Creature.MaxHp) };

    /// <summary>Each of these changes a creature's HP on both branches: damage and a kill (HP lost), a heal, HP or max HP set, gained or lost.</summary>
    private static readonly string[] Known =
    {
        "CreatureCmd.Damage", "CreatureCmd.Kill", "CreatureCmd.Heal", "CreatureCmd.SetCurrentHp", "CreatureCmd.SetMaxHp", "CreatureCmd.SetMaxAndCurrentHp",
        "CreatureCmd.GainMaxHp", "CreatureCmd.LoseMaxHp",
    };

    /// <summary>None of these does: a creature added, block, a stun, an animation.</summary>
    private static readonly string[] Unchanging = { "CreatureCmd.Add", "CreatureCmd.GainBlock", "CreatureCmd.LoseBlock", "CreatureCmd.Stun", "CreatureCmd.TriggerAnim" };

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryCommandThatChangesHpIsReadFromItsCode(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(path);
        var commands = code.Assembly.GetType(typeof(CreatureCmd).FullName!)!;
        var creature = code.Assembly.GetType(typeof(Creature).FullName!)!;
        var read = HpCommands.Of(commands, creature, HpProperties, code.Read);
        Assert.All(Known, command => Assert.Contains(command, read));
        Assert.All(Unchanging, command => Assert.DoesNotContain(command, read));
    }

    [Fact]
    public void TheRunningGamesHpCommandsAreRead()
    {
        // What MoveBranches asks in game: the installed game's code, read the same way.
        Assert.All(Known, command => Assert.Contains(command, MoveBranches.HpChanging));
        Assert.Equal(HpCommands.Of(typeof(CreatureCmd), typeof(Creature), HpProperties, Procs.Programs.RuntimeCode.Read).Order(StringComparer.Ordinal),
            MoveBranches.HpChanging.Order(StringComparer.Ordinal));
    }

    private static readonly Regex NamedCommand = new("\"CreatureCmd\\.");

    [Fact]
    public void MoveBranchesNamesNoCreatureCommandByHand()
    {
        // The list this replaced named six commands by hand, and missed Heal and the max HP gains. One named again in a string fails here: read it from the code.
        var source = Path.Combine(HookProgramTests.RepoRoot(), "mods", "SpireQoL", "Sim", "Adapter", "MoveBranches.cs");
        var named = File.ReadAllLines(source).Select((line, index) => (line, index)).Where(each => NamedCommand.IsMatch(each.line)).Select(each => $"MoveBranches.cs:{each.index + 1}").ToList();
        Assert.True(named.Count == 0, "a CreatureCmd command named by hand: " + string.Join(", ", named));
    }
}
