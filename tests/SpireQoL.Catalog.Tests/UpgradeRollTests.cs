using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #683: a CardCmd.Upgrade of a roll of your discard pile's cards that can be upgraded (Drain Power's TakeRandom of the pile's IsUpgradable cards) is
/// read with its count, so the simulator follows each way the roll goes. Read from the code on both branches.
/// </summary>
public class UpgradeRollTests
{
    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void EveryRollOfAPilesUpgradableCardsIsRead(string branch)
    {
        // Every card's and potion's CardCmd.Upgrade of a roll (TakeRandom, NextItem, a shuffle) of a pile: Drain Power's of the discard pile's IsUpgradable
        // cards is read with its count (its Cards var); none other on either branch (Tune's is a power's, of your hand: on hold with the hand-by-card refactor).
        var code = BranchCode.Of(branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath);
        var cardBase = code.Assembly.GetType("MegaCrit.Sts2.Core.Models.CardModel")!;
        var potionBase = code.Assembly.GetType("MegaCrit.Sts2.Core.Models.PotionModel")!;
        var rolls = new List<string>();
        foreach (var type in code.Assembly.GetTypes().Where(type => !type.IsAbstract && (cardBase.IsAssignableFrom(type) || potionBase.IsAssignableFrom(type))))
        {
            var program = potionBase.IsAssignableFrom(type) ? PotionPrograms.AsPlay(ProgramReader.Read(type, code.Read, "OnUse")) : ProgramReader.Read(type, code.Read);
            foreach (var command in program.All().OfType<CommandStep>().Where(step => step.Command.FullName == "CardCmd.Upgrade" && SimAdapter.UpgradesRandomCards(step, program)))
                rolls.Add(type.Name + ": " + (SimAdapter.UpgradeRollOf(command, program)?.ToString() ?? "not read"));
        }
        Assert.Equal(new[] { "DrainPower: Cards" }, rolls);
    }
}
