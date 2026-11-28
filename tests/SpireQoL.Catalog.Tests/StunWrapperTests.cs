using System.Reflection;
using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A delegate the code keeps and runs is an unknown step naming it, never nothing (decision #435): CreatureCmd.Stun's wrapper, the STUNNED move a stun
/// sets, runs `await stunMove(c)`, whatever move the stun was given. The simulation reads the move it holds where that's the monster's own
/// (SimAdapter.Performer, decision #428), so the wrapper's own program is read only for a stun whose move isn't (a card's: nothing to do), and Intent
/// Details' chips read the wrapper's own code (MovePowers), not its program. An event a model raises (an event's StateChanged) is no such step.
/// </summary>
public class StunWrapperTests
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void TheStunsWrapperRunsTheMoveItHoldsAsAnUnknownStep(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var command = code.Assembly.GetTypes().Single(type => type.Name == "CreatureCmd" && type.Namespace == "MegaCrit.Sts2.Core.Commands");
        var wrapper = command.GetNestedTypes(All).SelectMany(nested => nested.GetMethods(All)).Concat(command.GetMethods(All))
            .Single(method => method.Name.Contains("Wrapper", StringComparison.Ordinal) && !method.Name.Contains("MoveNext", StringComparison.Ordinal));
        var program = ProgramReader.ReadMethod(wrapper.DeclaringType!, wrapper, code.Read);
        var held = Assert.Single(program.All().OfType<SpireQoL.Procs.Programs.UnknownStep>());
        Assert.StartsWith(ProgramReader.HeldDelegateReason, held.Reason, StringComparison.Ordinal);
        Assert.Contains("stunMove", held.Reason, StringComparison.Ordinal);
    }
}
