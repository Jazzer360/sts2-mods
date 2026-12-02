using MegaCrit.Sts2.Core.Models.Powers;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A pick from its owner's draw pile into their hand, read from the installed game's code (decision #488): StratagemPower.AfterShuffle's
/// CardSelectCmd.FromCombatPile(choiceContext, PileType.Draw.GetPile(base.Owner.Player), base.Owner.Player, new CardSelectorPrefs(prompt, base.Amount)),
/// then a loop of CardPileCmd.Add(item, PileType.Hand): one PickToHandStep of its Amount, on the shuffle being its owner's, after its flash.
/// </summary>
public class PickToHandReadTests
{
    [Fact]
    public void StratagemReadsWholeAsAPickOfItsAmountIntoTheHand()
    {
        var reading = HookReader.Read(typeof(StratagemPower), RuntimeCode.Read);
        Assert.True(reading.Whole, string.Join("; ", reading.Gaps));
        var program = Assert.Single(reading.Spec.Hooks, hook => hook.Hook == HookName.AfterShuffle);
        Assert.Collection(program.Steps,
            flash => Assert.IsType<FlashStep>(flash),
            step =>
            {
                var pick = Assert.IsType<PickToHandStep>(step);
                Assert.Equal(new HookFactValue(HookFact.Amount), pick.Count);
                Assert.NotNull(pick.When);
            });
        // A plain trigger tab, as the hand-written model's.
        Assert.Equal(TabKind.Trigger, reading.Spec.Tab);
    }
}
