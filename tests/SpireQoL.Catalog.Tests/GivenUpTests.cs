using System.Reflection;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Crossed relic tabs set off during the play are checked by the relic's flash (decision #117). A bonus given up is judged on the turn's outcome
/// (decisions #483, #512: Art of War, Ripple Basin, Pocketwatch, Pael's Tears, Pael's Eye), after the play, so no play check holds it to the relic
/// going dark any more. Each crossed relic's code is held to having a flash, so a game update that changes how one acts fails here instead of
/// reporting every play.
/// </summary>
public class GivenUpTests
{
    private static IEnumerable<(string Name, Type Relic)> CrossedRelics()
    {
        GameModels.EnsureLoaded();
        var relics = typeof(RelicModel).Assembly.GetTypes().Where(type => !type.IsAbstract && typeof(RelicModel).IsAssignableFrom(type)).ToDictionary(type => type.Name);
        foreach (var name in SimModels.Names)
            if (SimModels.Get(name) is { } model && model.HarmfulFor(Who.You) && relics.TryGetValue(name, out var relic))
                yield return (name, relic);
    }

    /// <summary>The names of the methods a relic's hook calls (an async one's state machine included).</summary>
    private static HashSet<string> CallsIn(Type relic, string hook)
    {
        var method = relic.GetMethod(hook, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        if (method == null) return new();
        var body = method.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType
            .GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) ?? (MethodBase)method;
        return SpireQoL.Diagnostics.GameCode.Instructions(body).Select(codeInstruction => (codeInstruction.operand as MethodInfo)?.Name).OfType<string>().ToHashSet();
    }

    [Fact]
    public void ABonusGivenUpIsNoCrossedPlayTab()
    {
        var crossed = CrossedRelics().Select(crossedRelic => crossedRelic.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("BiiigHug", crossed);
        // Judged on the turn's outcome (decision #512): crossed by the rule where the turn gives the bonus up, never by the play's own tab.
        Assert.DoesNotContain("ArtOfWar", crossed);
        Assert.DoesNotContain("RippleBasin", crossed);
    }

    [Fact]
    public void EachCrossedRelicsCodeFlashes()
    {
        foreach (var (name, relic) in CrossedRelics())
        {
            // Some hook of it flashes when it acts (Biiig Hug: AfterShuffle).
            Assert.True(relic.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(method => method.Name.StartsWith("After", StringComparison.Ordinal) || method.Name.StartsWith("Before", StringComparison.Ordinal))
                .Any(method => CallsIn(relic, method.Name).Contains("Flash")), $"{name}: no hook of it flashes, so a flash can't check its tab");
        }
    }
}
