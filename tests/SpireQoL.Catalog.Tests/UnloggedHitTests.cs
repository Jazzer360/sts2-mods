using System.Reflection;
using SpireQoL.Diagnostics;
using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #742: a play that wins the fight has its hits from the killing hit on missing from the fight's log (CreatureCmd.Damage calls
/// History.DamageReceived only while the fight isn't ending), so the play check reads them as they're told to Hook.AfterDamageGiven, which every hit
/// is, whatever the fight's state. Harmony binds the prefix's parameters to the game's by name: read on both branches, so a game update that renames
/// one fails here, not in a player's game.
/// </summary>
public class UnloggedHitTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    [Theory]
    [MemberData(nameof(Branches))]
    public void ThePrefixBindsToEveryHitToldToAfterDamageGiven(string branch)
    {
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var hook = code.Assembly.GetTypes().Single(type => type.FullName == "MegaCrit.Sts2.Core.Hooks.Hook");
        var told = Assert.Single(hook.GetMethods(All), method => method.Name == "AfterDamageGiven");
        var gameParameters = told.GetParameters().ToDictionary(parameter => parameter.Name!, parameter => parameter.ParameterType.FullName);
        var prefix = typeof(ProcAudit).GetMethod(nameof(ProcAudit.DamageGivenPrefix), All)!;
        foreach (var parameter in prefix.GetParameters())
        {
            Assert.True(gameParameters.TryGetValue(parameter.Name!, out var gameType), $"Hook.AfterDamageGiven has no parameter {parameter.Name} ({branch})");
            Assert.Equal(parameter.ParameterType.FullName, gameType);
        }
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void TheDamageCommandLogsAHitOnlyWhileTheFightIsntEnding(string branch)
    {
        // The premise: CreatureCmd's damage (its async body) reads CombatManager.IsEnding around History.DamageReceived, and tells Hook.AfterDamageGiven.
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var command = code.Assembly.GetTypes().Single(type => type.FullName == "MegaCrit.Sts2.Core.Commands.CreatureCmd");
        var bodies = command.GetNestedTypes(All).Where(type => type.Name.Contains("Damage", StringComparison.Ordinal))
            .SelectMany(type => type.GetMethods(All)).Where(method => method.Name == "MoveNext").ToList();
        bool Calls(MethodInfo body, string name) =>
            code.Read(body).Any(instruction => instruction.IsCall && instruction.Member is { Kind: CodeMemberKind.Method } member && member.Name == name);
        var logs = bodies.Where(body => Calls(body, "DamageReceived")).ToList();
        Assert.NotEmpty(logs);
        Assert.All(logs, body =>
        {
            Assert.True(Calls(body, "get_IsEnding"), $"{body.DeclaringType!.Name} logs a hit without reading CombatManager.IsEnding ({branch})");
            Assert.True(Calls(body, "AfterDamageGiven"), $"{body.DeclaringType!.Name} logs a hit it doesn't tell Hook.AfterDamageGiven ({branch})");
        });
    }
}
