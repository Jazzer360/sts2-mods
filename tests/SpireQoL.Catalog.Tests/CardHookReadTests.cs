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
        // The cards a branch reads whole with a program to run are the ones the engine runs: those acting in hand as the turn ends (decisions #503, #505,
        // #506) and Void.
        var read = HookReader.Cards(code.Assembly.GetTypes()).Select(type => HookReader.ReadCard(type, code.Read)).Where(each => each.Whole && (each.Spec.Hooks.Count > 0 || each.Spec.Commands != null))
            .Select(each => each.Spec.Name).Order(StringComparer.Ordinal);
        Assert.Equal(new[] { CardId.BadLuck.Name, CardId.Beckon.Name, CardId.Burn.Name, CardId.Decay.Name, CardId.Infection.Name, CardId.Regret.Name, CardId.Toxic.Name, CardId.Void.Name, CardId.Wither.Name }, read);
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void BadLuckAndBeckonReadWholeAsTheirCopysHpLossFromThemselves(string branch)
    {
        // OnTurnEndInHand (HasTurnEndInHandEffect true): Bad Luck's Cmd.Wait(0.25f) (shown only), then both CreatureCmd.Damage(ctx, base.Owner.Creature,
        // base.DynamicVars.HpLoss.BaseValue, Unblockable | Unpowered | Move, this, null). Decision #505: no hook, so no listener; the HpLoss each copy in hand
        // carries (ReadModel.InHandValue: TurnEndCard.Amount).
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        foreach (var (card, hpLoss) in new[] { (CardId.BadLuck.Name, 13m), (CardId.Beckon.Name, 6m) })
        {
            var reading = Reading(code, card);
            Assert.True(reading.Whole, string.Join("; ", reading.Gaps));
            Assert.Empty(reading.Spec.Hooks);
            var command = Assert.Single(reading.Spec.Commands!);
            Assert.Equal(ReadModel.TurnEndInHandCommand, command.Method);
            var damage = Assert.IsType<DamageStep>(Assert.Single(command.Steps));
            Assert.True(damage.FromThisCard);
            Assert.Equal(HookTarget.Owner, damage.Target);
            Assert.Equal(new HookVar("HpLoss") { Canonical = hpLoss }, damage.Amount);
            Assert.Equal(new HookConstant((int)(SimProps.Unblockable | SimProps.Unpowered | SimProps.Move)), damage.Props);
            Assert.Equal("HpLoss", ModelSpec.InHandValueOf(reading.Spec));
        }
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void RegretReadsWholeAsItsCopysCountAndItsDamageFromItself(string branch)
    {
        // BeforeSideTurnEnd: if (!participants.Contains(base.Owner.Creature)) return; if (base.Pile.Type != PileType.Hand) return; CardsInHand = base.Pile.Cards.Count;
        // OnTurnEndInHand (its HasTurnEndInHandEffect true): CreatureCmd.Damage(ctx, base.Owner.Creature, CardsInHand, Unblockable | Unpowered | Move, this, null);
        // CardsInHand = 0. Decision #503: the copy's pile, its count and its own field, and its damage from itself, its card the copy.
        if (!File.Exists(PathOf(branch))) return;
        var reading = Reading(BranchCode.Of(PathOf(branch)), CardId.Regret.Name);
        Assert.True(reading.Whole, string.Join("; ", reading.Gaps));
        var count = Assert.IsType<StoreFieldStep>(Assert.Single(Assert.Single(reading.Spec.Hooks, program => program.Hook == HookName.BeforeSideTurnEnd).Steps));
        Assert.Equal(new HookFactValue(HookFact.OwnPileCount), count.Value);
        Assert.True(ModelSpec.WaitsOnCopyInHand(count.When));
        var command = Assert.Single(reading.Spec.Commands!);
        Assert.Equal(ReadModel.TurnEndInHandCommand, command.Method);
        var damage = Assert.IsType<DamageStep>(command.Steps[0]);
        Assert.True(damage.FromThisCard);
        Assert.Equal(HookTarget.Owner, damage.Target);
        Assert.Equal(new HookField(count.Field), damage.Amount);
        Assert.Equal(new HookConstant((int)(SimProps.Unblockable | SimProps.Unpowered | SimProps.Move)), damage.Props);
        Assert.Equal(new StoreFieldStep(count.Field, new HookConstant(0m)), command.Steps[1]);
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void TheCardsThatDealTheirDamageInHandReadWholeAsTheirCopysDamage(string branch)
    {
        // OnTurnEndInHand (HasTurnEndInHandEffect true): CreatureCmd.Damage(ctx, base.Owner.Creature, base.DynamicVars.Damage, this, null), its DamageVar's
        // BaseValue and Props (Burn's VFX node and sound shown only). Decision #506: no hook, so no listener; the Damage each copy in hand carries
        // (ReadModel.InHandValue: TurnEndCard.Amount), a Wither's as Aeonglass's FakeUpgrade made it.
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        foreach (var (card, damage) in new[] { (CardId.Burn.Name, 2m), (CardId.Decay.Name, 2m), (CardId.Infection.Name, 3m), (CardId.Toxic.Name, 5m), (CardId.Wither.Name, 3m) })
        {
            var reading = Reading(code, card);
            Assert.True(reading.Whole, card + ": " + string.Join("; ", reading.Gaps));
            Assert.Empty(reading.Spec.Hooks);
            var command = Assert.Single(reading.Spec.Commands!);
            Assert.Equal(ReadModel.TurnEndInHandCommand, command.Method);
            var step = Assert.IsType<DamageStep>(Assert.Single(command.Steps));
            Assert.True(step.FromThisCard);
            Assert.Equal(HookTarget.Owner, step.Target);
            Assert.Equal(new HookVar("Damage") { Canonical = damage }, step.Amount);
            Assert.Equal(new HookVar("Damage.Props") { Canonical = (int)(SimProps.Unpowered | SimProps.Move) }, step.Props);
            Assert.Equal("Damage", ModelSpec.InHandValueOf(reading.Spec));
        }
    }
}