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
    public void ACardsHooksTheEngineDoesntRunAreUnknownWhereTheyActOrReviewed(string branch)
    {
        // Decision #515: Midnight's AfterCardExhausted (base.EnergyCost.AddThisCombat(-1) through its ReduceCostBy, on every exhaust) changes only card costs:
        // a cost read after it is unknown. Kingly Punch's AfterCardDrawn (its Damage's BaseValue += Increase) changes only its own values: an auto-play from the
        // hand after it is unknown. Normality's ShouldPlay asks its copy's pile: unknown where it's asked of its owner's card. Drum of Battle's (its energy as
        // it's exhausted, an engine rule of its own: CardEnergy.Rules) is reviewed, never run beside that rule. Decision #524: each unknown where its code acts.
        if (!File.Exists(PathOf(branch))) return;
        var code = BranchCode.Of(PathOf(branch));
        var midnight = Reading(code, CardId.Midnight.Name);
        Assert.True(midnight.Whole, string.Join("; ", midnight.Gaps));
        Assert.Contains(midnight.Hooks, hook => hook.Hook == "AfterCardExhausted" && hook.Unknown != null);
        var exhausted = Assert.Single(midnight.Spec.Hooks, program => program.Hook == HookName.AfterCardExhausted);
        var costs = Assert.IsType<UnknownStep>(Assert.Single(exhausted.Steps));
        Assert.Equal(UnknownScope.Costs, costs.Scope);
        Assert.Null(costs.When);
        var punch = Assert.IsType<UnknownStep>(Assert.Single(Assert.Single(Reading(code, CardId.KinglyPunch.Name).Spec.Hooks).Steps));
        Assert.Equal(UnknownScope.AutoPlays, punch.Scope);
        // Decision #524: where its code acts, its own draw (card == this).
        Assert.Equal(new HookFactValue(HookFact.EventIsThisCard), Assert.IsType<HookTest>(punch.When).Test);
        // Normality's ShouldPlay: true for another player's card (read), unknown from its test of its own pile on.
        var normality = Assert.IsType<HookWays>(Assert.Single(Reading(code, CardId.Normality.Name).Spec.Hooks).Returns);
        Assert.Collection(normality.Ways,
            notOwners =>
            {
                Assert.True(notOwners.When is HookNot { Inner: HookTest { Test: HookFactValue { Fact: HookFact.PlayIsOwners } } }, notOwners.When.ToString());
                Assert.Equal(new HookConstant(1m), notOwners.Value);
            },
            rest => Assert.IsType<HookUnknown>(rest.Value));
        // Enthralled's: true wherever an auto-play asks it (its autoPlayType never None there), whatever its pile: run.
        var enthralled = Reading(code, CardId.Enthralled.Name);
        Assert.True(enthralled.Whole, string.Join("; ", enthralled.Gaps));
        Assert.Equal(new HookConstant(1m), Assert.Single(enthralled.Spec.Hooks).Returns);
        Assert.Equal("ShouldPlay: read", Assert.Single(enthralled.Hooks).ToString());
        // Pinpoint's AfterCardPlayed: its cost, unknown only where its owner plays a Skill (cardPlay.Card.Owner == base.Owner, its Type Skill).
        var pinpoint = Assert.IsType<UnknownStep>(Assert.Single(Assert.Single(Reading(code, CardId.Pinpoint.Name).Spec.Hooks).Steps));
        Assert.Equal(UnknownScope.Costs, pinpoint.Scope);
        Assert.True(pinpoint.When is HookMath { Operation: HookOperation.And, Left: HookTest { Test: HookFactValue { Fact: HookFact.PlayIsOwners } },
            Right: HookTest { Test: HookMath { Left: HookFactValue { Fact: HookFact.CardType }, Right: HookConstant { Value: (int)SimCardType.Skill } } } }, pinpoint.When?.ToString());
        var drum = Reading(code, CardId.DrumOfBattle.Name);
        Assert.True(drum.Whole);
        Assert.Empty(drum.Spec.Hooks);
        Assert.StartsWith(HookReader.Reviewed, Assert.Single(drum.Hooks, hook => hook.Hook == "AfterCardExhausted").NotRun);
        // Every card read whole with a program runs it only where the engine runs a read card's hook (Void's AfterCardDrawn, Regret's BeforeSideTurnEnd,
        // the cards acting in hand: decisions #503, #505, #506; a ShouldPlay that reads without its copy's facts: decision #524), or as unknown where it acts.
        static bool AnswersUnknown(HookValue? value) => value is HookUnknown || value is HookWays ways && ways.Ways.Any(way => way.Value is HookUnknown);
        foreach (var reading in HookReader.Cards(code.Assembly.GetTypes()).Select(type => HookReader.ReadCard(type, code.Read)).Where(each => each.Whole))
            foreach (var program in reading.Spec.Hooks)
                Assert.True(HookReader.CardListens.Contains(program.Hook.ToString()) && program.Steps.All(step => step is not UnknownStep)
                    || program.Steps.Count > 0 && program.Steps.All(step => step is UnknownStep) || AnswersUnknown(program.Returns)
                    || program.Hook == HookName.ShouldPlay && program.Steps.Count == 0 && !ModelSpec.ReadsTheCopy(program), $"{reading.Spec.Name}.{program.Hook}");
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