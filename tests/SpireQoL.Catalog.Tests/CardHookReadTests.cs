using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A card's own hooks read from its code (decision #500): each card class's hooks (the game's hook methods it overrides, not its OnPlay) read as a
/// power's are, `this` a card of its class in its owner's piles, on both branches' code. The engine runs a read card's AfterCardDrawn and
/// BeforeSideTurnEnd (HookReader.CardListens); any other hook a card overrides is a gap until it does.
/// </summary>
public class CardHookReadTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private static string PathOf(string branch) => branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;

    private static ModelReading Reading(BranchCode code, string card) =>
        HookReader.ReadCard(HookReader.Cards(code.Assembly.GetTypes()).Single(type => type.Name == card), code.Read);

    [Theory]
    [MemberData(nameof(Branches))]
    public void VoidReadsWholeAsItsEnergyLostWhenItsTheCardDrawn(string branch)
    {
        // if (card == this) { await Cmd.Wait(0.25f); await PlayerCmd.LoseEnergy(base.DynamicVars.Energy.IntValue, base.Owner); }
        if (!File.Exists(PathOf(branch))) return;
        var reading = Reading(BranchCode.Of(PathOf(branch)), CardId.Void.Name);
        Assert.True(reading.Whole, string.Join("; ", reading.Gaps));
        Assert.Equal(ModelKind.Card, reading.Spec.Kind);
        var program = Assert.Single(reading.Spec.Hooks);
        Assert.Equal(HookName.AfterCardDrawn, program.Hook);
        var loss = Assert.IsType<LoseEnergyStep>(Assert.Single(program.Steps));
        Assert.Equal(new HookVar("Energy") { Canonical = 1m }, loss.Amount);
        Assert.Equal(new HookFactValue(HookFact.EventIsThisCard), Assert.IsType<HookTest>(loss.When).Test);
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void ACardsHooksTheEngineDoesntRunForACardAreGaps(string branch)
    {
        // Midnight's AfterCardExhausted reads whole, but the engine runs no read card's there; Drum of Battle's (its energy as it's exhausted, an engine
        // rule of its own: CardEnergy.Rules) is a gap either way, so it's never counted twice.
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var midnight = Reading(code, CardId.Midnight.Name);
        Assert.Contains(midnight.Hooks, hook => hook.Hook == "AfterCardExhausted" && hook.Gap == "gap: the engine runs no read card's AfterCardExhausted" && hook.Capability == ReaderCapability.EffectNotRun);
        Assert.False(Reading(code, CardId.DrumOfBattle.Name).Whole);
        // The cards a branch reads whole with a program to run are the ones the engine runs: Void (Regret's own pile's count isn't read yet).
        var read = HookReader.Cards(code.Assembly.GetTypes()).Select(type => HookReader.ReadCard(type, code.Read)).Where(each => each.Whole && each.Spec.Hooks.Count > 0)
            .Select(each => each.Spec.Name).Order(StringComparer.Ordinal);
        Assert.Equal(new[] { CardId.Void.Name }, read);
    }
}
