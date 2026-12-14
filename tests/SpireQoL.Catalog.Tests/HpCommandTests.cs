using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The game's commands that change a creature's HP, read from CreatureCmd's code (decision #845), where MoveBranches kept a short list by hand: a later
/// move's test of its own life is settled only where no step before it can hurt it (decision #841), so a command missing from the list would settle one a
/// step could kill. Its calls are followed into the game's other classes (decision #847), so a helper elsewhere that changes HP is read too.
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
        var (read, methods) = HpCommands.Reach(commands, creature, HpProperties, code.Read);
        Assert.All(Known, command => Assert.Contains(command, read));
        Assert.All(Unchanging, command => Assert.DoesNotContain(command, read));
        // Decision #847: the calls are followed out of CreatureCmd and Creature, into the game's other classes (Damage's hooks: Hook.BeforeDamageReceived).
        Assert.Contains(methods, method => method.StartsWith("Hook.", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void TwoClassesFurtherFindNoOtherCommand(string branch)
    {
        // Decision #847: the read stops two classes away from CreatureCmd and Creature (HpCommands.MostClassesAway). Reading two further finds the same
        // commands on both branches: a game update whose helper chain is longer fails here, for a review of the bound, rather than going unread.
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here
        var code = BranchCode.Of(path);
        var commands = code.Assembly.GetType(typeof(CreatureCmd).FullName!)!;
        var creature = code.Assembly.GetType(typeof(Creature).FullName!)!;
        Assert.Equal(HpCommands.Reach(commands, creature, HpProperties, code.Read).Changing.Order(StringComparer.Ordinal),
            HpCommands.Reach(commands, creature, HpProperties, code.Read, mostClassesAway: HpCommands.MostClassesAway + 2).Changing.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ACallThroughAnotherClassToAnHpStoreIsFollowed()
    {
        // Decision #847: a helper of another class that changes a creature's HP through the creature's own methods, one or two classes away from the
        // commands' code, makes its command one that changes HP; so does one reached in an async method's body or a lambda. Three classes away isn't
        // followed (the bound that keeps the read to the commands' own reach), and a helper that only reads the HP changes nothing.
        var (read, _) = HpCommands.Reach(typeof(ReachedCommands), typeof(ReachedBody), new[] { nameof(ReachedBody.Hp) }, Procs.Programs.RuntimeCode.Read);
        Assert.Equal(new[] { "ReachedCommands.Hurt", "ReachedCommands.HurtInALambda", "ReachedCommands.HurtLater", "ReachedCommands.HurtTwoClassesAway" }, read.Order(StringComparer.Ordinal));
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

/// <summary>A creature, for how far HpCommands follows calls (decision #847): its HP kept in a field its setter stores.</summary>
internal sealed class ReachedBody
{
    private int _hp = 10;

    public int Hp
    {
        get => _hp;
        private set => _hp = value;
    }

    internal void LoseHpInternal(int amount) => Hp -= amount;

    internal int Peek() => _hp;
}

/// <summary>Its commands: each a static method that returns a task, as CreatureCmd's.</summary>
internal static class ReachedCommands
{
    public static Task Hurt(ReachedBody body)
    {
        OneClassAway.Hurt(body);
        return Task.CompletedTask;
    }

    public static Task HurtTwoClassesAway(ReachedBody body)
    {
        OneClassAway.ThroughAnother(body);
        return Task.CompletedTask;
    }

    public static Task HurtThreeClassesAway(ReachedBody body)
    {
        OneClassAway.ThroughTwoMore(body);
        return Task.CompletedTask;
    }

    public static async Task HurtLater(ReachedBody body)
    {
        await Task.Yield();
        OneClassAway.Hurt(body);
    }

    public static Task HurtInALambda(ReachedBody body)
    {
        Action hurt = () => OneClassAway.Hurt(body);
        hurt();
        return Task.CompletedTask;
    }

    public static Task Look(ReachedBody body)
    {
        _ = OneClassAway.Look(body);
        return Task.CompletedTask;
    }
}

/// <summary>Helpers of other classes, each a class further from the commands.</summary>
internal static class OneClassAway
{
    internal static void Hurt(ReachedBody body) => body.LoseHpInternal(amount: 1);

    internal static void ThroughAnother(ReachedBody body) => TwoClassesAway.Hurt(body);

    internal static void ThroughTwoMore(ReachedBody body) => TwoClassesAway.ThroughAnother(body);

    internal static int Look(ReachedBody body) => body.Peek();
}

internal static class TwoClassesAway
{
    internal static void Hurt(ReachedBody body) => body.LoseHpInternal(amount: 1);

    internal static void ThroughAnother(ReachedBody body) => ThreeClassesAway.Hurt(body);
}

internal static class ThreeClassesAway
{
    internal static void Hurt(ReachedBody body) => body.LoseHpInternal(amount: 1);
}