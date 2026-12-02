using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The bonuses the players' next turn pays, read from the game's code as bonuses judged on the turn's outcome (decision #483): Pocketwatch's draws
/// (ModifyHandDraw's `count + Cards`, read as a DrawStep of Cards, its condition with its BeforeSideTurnStart's store of this turn's count as last turn's
/// put in place: decision #484), Pael's Tears' energy (AfterSideTurnStart's GainEnergy on the flag its BeforeSideTurnEnd keeps from its owner's energy:
/// decision #485), Pael's Eye's extra turn (its ShouldTakeExtraTurnEarly, and its BeforeSideTurnEndEarly's loop exhausting its owner's hand: decision #486).
/// Each reads whole on the installed game's code.
/// </summary>
public class NextTurnBonusReadTests
{
    private static ModelSpec SpecOf(Type type)
    {
        var reading = HookReader.Read(type, RuntimeCode.Read);
        Assert.True(reading.Whole, $"{type.Name}: {string.Join("; ", reading.Gaps)}");
        return reading.Spec;
    }

    /// <summary>The fields a value reads.</summary>
    private static IEnumerable<string> FieldsOf(HookValue value) =>
        new ModelSpec("", ModelKind.Relic, Array.Empty<HookProgram>()) { Payouts = new[] { new Payout("", value) } }.Values().OfType<HookField>().Select(field => field.Field);

    [Fact]
    public void PocketwatchsDrawsAreItsCountThisTurnWithinItsLimit()
    {
        var payout = Assert.Single(SpecOf(typeof(Pocketwatch)).Payouts!);
        Assert.Equal("ModifyHandDraw", payout.Hook);
        Assert.True(payout.NextTurn);
        Assert.Null(payout.DuringTheTurn);
        Assert.Equal(new HookVar("Cards") { Canonical = 3m }, payout.Amount);
        // Its count this turn, as the turn ends: last turn's then (BeforeSideTurnStart's store, put in place).
        Assert.Equal(new[] { "_cardsPlayedThisTurn" }, FieldsOf(payout.AtTheTurnsEnd!).Distinct());
    }

    [Fact]
    public void PaelsTearsEnergyIsTheFlagItsTurnsEndKeeps()
    {
        var spec = SpecOf(typeof(PaelsTears));
        var payout = Assert.Single(spec.Payouts!);
        Assert.Equal("AfterSideTurnStart", payout.Hook);
        Assert.Equal(new[] { "HadLeftoverEnergy" }, FieldsOf(payout.AtTheTurnsEnd!).Distinct());
        // Its BeforeSideTurnEnd keeps whether its owner has energy left (HookFact.OwnerEnergy).
        var store = Assert.IsType<StoreFieldStep>(Assert.Single(spec.Of(HookName.BeforeSideTurnEnd)!.Steps));
        Assert.Equal("HadLeftoverEnergy", store.Field);
        Assert.Equal(new HookMath(HookOperation.Greater, new HookFactValue(HookFact.OwnerEnergy), new HookConstant(0m)), store.Value);
    }

    [Fact]
    public void PaelsEyesExtraTurnAndItsHandsExhaust()
    {
        var spec = SpecOf(typeof(PaelsEye));
        var payout = Assert.Single(spec.Payouts!);
        Assert.True(payout.ExtraTurn);
        Assert.Equal(nameof(HookName.ShouldTakeExtraTurnEarly), payout.Hook);
        Assert.IsType<ExhaustHandStep>(Assert.Single(spec.Of(HookName.BeforeSideTurnEndEarly)!.Steps));
        // Its question to the fight's log: its owner's card plays finished this turn that aren't auto-plays.
        Assert.Contains(spec.Values().OfType<HookHistory>(), history => history.Query is { Kind: HistoryKind.CardPlayFinished, Scope: HistoryScope.ThisTurn, Details: HistoryDetail.NotAutoPlay });
        // Whispering Earring's turn 1 counts as a card played.
        Assert.Contains(spec.Values().OfType<HookFactValue>(), fact => fact is { Fact: HookFact.CreatureHasRelic, Of: nameof(WhisperingEarring) });
    }
}
