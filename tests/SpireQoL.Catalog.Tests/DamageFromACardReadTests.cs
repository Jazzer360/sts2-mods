using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// CreatureCmd.Damage(ctx, target, amount, props, cardSource, cardPlay) deals its damage by its cardSource's owner (cardSource?.Owner.Creature) as that card's
/// (decision #507). A model's damage from its own card (a card's `this`, an enchantment's base.Card) is read so (DamageStep.FromThisCard); any other card as
/// the source is a gap, never no dealer; a null source is no dealer. No power or relic in either branch passes a card today, so relics of the tests' own hold it.
/// </summary>
public class DamageFromACardReadTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    [Fact]
    public void ARelicsDamageFromTheCardPlayedIsAGap()
    {
        var reading = HookReader.Read(typeof(MegaCrit.TestRelics.CardSting), RuntimeCode.Read);
        Assert.Contains(reading.Hooks, hook => hook.Hook == "AfterCardPlayed" && hook.Gap != null && hook.Gap.Contains("damage from the card", StringComparison.Ordinal));
    }

    [Fact]
    public void ARelicsDamageFromNoCardHasNoDealer()
    {
        var reading = HookReader.Read(typeof(MegaCrit.TestRelics.SourcelessSting), RuntimeCode.Read);
        Assert.True(reading.Whole, string.Join("; ", reading.Gaps));
        var damage = Assert.IsType<DamageStep>(Assert.Single(Assert.Single(reading.Spec.Hooks).Steps));
        Assert.True(damage.NoDealer);
        Assert.False(damage.FromThisCard);
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void CorruptedsDamageIsFromItsCard(string branch)
    {
        // Corrupted.OnPlay: CreatureCmd.Damage(ctx, base.Card.Owner.Creature, 2m, Unblockable | Unpowered | Move, base.Card, cardPlay): dealt by its card's owner,
        // from its card (the engine's LoseHp: dealer the owner, card the one played), where it read as having no dealer.
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var spec = BranchCode.Of(path).Specs().Single(read => read.Name == nameof(MegaCrit.Sts2.Core.Models.Enchantments.Corrupted));
        var damage = Assert.IsType<DamageStep>(Assert.Single(Assert.Single(spec.Hooks, program => program.Hook == HookName.OnPlay).Steps));
        Assert.True(damage.FromThisCard);
        Assert.False(damage.NoDealer);
        Assert.Equal(HookTarget.Owner, damage.Target);
    }
}
