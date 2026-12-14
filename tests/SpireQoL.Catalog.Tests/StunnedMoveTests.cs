using System.Reflection;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The id of the move every stun sets (decision #832): Creature.StunInternal makes new MoveState("STUNNED", stunMove, new StunIntent()) on both
/// branches, whatever code the stun runs, so a stunned enemy's next move (SimEnemy.NextMoveId) is SimEngine.StunnedMoveId until the roll after it's
/// made. A branch that names it otherwise fails here.
/// </summary>
public class StunnedMoveTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryStunSetsAMoveOfTheIdTheSimulatorGivesIt(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var creature = code.Assembly.GetType("MegaCrit.Sts2.Core.Entities.Creatures.Creature")!;
        var stun = creature.GetMethod("StunInternal", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        var ops = code.Read(stun);
        // The id the MoveState it makes is given: its first argument, the last text loaded before that constructor's call.
        var made = ops.FindIndex(instruction => instruction.IsCall && instruction.Member is { Name: ".ctor", DeclaringType: "MoveState" });
        Assert.True(made > 0, $"{branch}: StunInternal makes no MoveState");
        Assert.Equal(SimEngine.StunnedMoveId, ops.Take(made).Last(instruction => instruction.Text != null).Text);
    }
}
