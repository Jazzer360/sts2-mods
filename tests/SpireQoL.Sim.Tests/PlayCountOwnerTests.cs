using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Who decides a card play's count (decision #191): the classes whose ModifyCardPlayCount the simulator reads from their code decide it as the play starts,
/// on the fight's log as the chain left it, so the adapter leaves their part of the game's count out (CardPlays.ModelledReplays) and counts only the rest
/// (an enchantment's replays, a class the simulator doesn't read). A class asked by name that the simulator doesn't run that hook for keeps its part.
/// </summary>
public class PlayCountOwnerTests
{
    [Theory]
    [InlineData("EchoFormPower")]
    [InlineData("BurstPower")]
    [InlineData("DuplicationPower")]
    [InlineData("TagTeamPower")]
    [InlineData("ThrowingAxe")]
    public void AClassWhoseModifyCardPlayCountIsReadDecidesItsPartOfTheCount(string name) => Assert.True(SimModels.DecidesPlayCount(name));

    [Theory]
    [InlineData("StrengthPower")] // read, but no ModifyCardPlayCount of its own
    [InlineData("NotAGameClass")] // no model at all: the game's count is the adapter's to read
    public void AClassThatDoesntRunTheHookInTheSimulatorLeavesItToTheGame(string name) => Assert.False(SimModels.DecidesPlayCount(name));
}
