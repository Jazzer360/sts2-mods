using System.Reflection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.ValueProps;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Intent Details: the block a move gives its own enemy, read from the move's code (MovePowers.ReadBlock: CreatureCmd.GainBlock on
/// base.Creature, its amount a constant or a number the monster keeps). Block it gives another creature isn't its own.
/// </summary>
public class MoveBlockTests
{
    private static List<MovePowers.BlockCall> Of(string monster, string method)
    {
        GameModels.EnsureLoaded();
        var type = typeof(MegaCrit.Sts2.Core.Models.MonsterModel).Assembly.GetTypes().Single(otherType => otherType.Name == monster && otherType.Namespace == "MegaCrit.Sts2.Core.Models.Monsters");
        var otherMethod = type.GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
        return MovePowers.ReadBlock(otherMethod);
    }

    [Fact]
    public void AConstant() => Assert.Equal(18m, Assert.Single(Of("Crusher", "GuardedStrikeMove")).Constant);

    [Fact]
    public void ANumberTheMonsterKeeps() => Assert.Equal("get_EbbBlock", Assert.Single(Of("Aeonglass", "EbbMove")).Getter?.Name);

    [Fact]
    public void BlockGivenToAnotherCreatureIsntItsOwn() => Assert.Empty(Of("Guardbot", "GuardMove"));

    [Fact]
    public void AMoveWithoutBlock() => Assert.Empty(Of("Aeonglass", "EyeLasersMove"));

    /// <summary>
    /// Written for the tests, never in the game: a monster whose move gives itself block in a method of its own it calls (decision #843), as Fabricator's
    /// moves give their bots Minion in SpawnBot. Read from its compiled code, never made.
    /// </summary>
    private abstract class BraceBot : MegaCrit.Sts2.Core.Models.MonsterModel
    {
        private const decimal BraceAmount = 9m;

        protected async Task BraceMove(IReadOnlyList<Creature> targets)
        {
            await Brace();
            await CreatureCmd.GainBlock(Creature, 4m, ValueProp.Move, null);
        }

        private async Task Brace() => await CreatureCmd.GainBlock(Creature, BraceAmount, ValueProp.Move, null);

        protected override MonsterMoveStateMachine GenerateMoveStateMachine() => throw new NotSupportedException();
    }

    [Fact]
    public void BlockAMoveGivesInItsMonstersOwnMethodsIsRead()
    {
        GameModels.EnsureLoaded();
        var move = typeof(BraceBot).GetMethod("BraceMove", BindingFlags.Instance | BindingFlags.NonPublic)!;
        // In the order the code gives it: Brace's 9 (one call down), then the move's own 4.
        Assert.Equal(new decimal?[] { 9m, 4m }, MovePowers.ReadBlock(move).Select(call => call.Constant));
    }
}
