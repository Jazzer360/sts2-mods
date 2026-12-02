using MegaCrit.Sts2.Core.Models.Relics;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A card's X pass read from its code (decision #489): Hook.ModifyXValue's listeners, each one's return on the X so far (originalValue: HookFact.XSoFar)
/// for the card played. Chemical X reads whole on the installed game: `base.Owner != card.Owner ? originalValue : originalValue + Increase`, and a pass
/// that changes the X of the card played acts on that play, its tab a trigger.
/// </summary>
public class XPassReadTests
{
    [Fact]
    public void ChemicalXReadsWholeItsXPassOnTheCardPlayed()
    {
        var reading = HookReader.Read(typeof(ChemicalX), RuntimeCode.Read);
        Assert.True(reading.Whole, string.Join("; ", reading.Hooks.Where(hook => !hook.Read).Select(hook => $"{hook.Hook}: {hook.Gap}")));
        var pass = Assert.Single(reading.Spec.Hooks, hook => hook.Hook == HookName.ModifyXValue);
        Assert.NotNull(pass.Returns);
        var facts = new ModelSpec(reading.Spec.Name, reading.Spec.Kind, new[] { pass }).Values().OfType<HookFactValue>().Select(fact => fact.Fact).ToHashSet();
        Assert.Contains(HookFact.XSoFar, facts);
        Assert.Contains(HookFact.PlayIsOwners, facts);
        Assert.Equal(TabKind.Trigger, reading.Spec.Tab);
    }

    [Fact]
    public void ChemicalXsPassAddsItsIncreaseToItsOwnersCardsOnly()
    {
        var model = Assert.IsType<ReadModel>(SimModels.Get(RelicId.ChemicalX.Name));
        var state = new SimState();
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60 });
        state.You.Relics = state.You.Relics.With(RelicId.ChemicalX, amount: 0, data: 0);
        state.Vars[$"{Who.You}:{RelicId.ChemicalX.Name}:Increase"] = 2;
        var whirlwind = new SimCard("Whirlwind", SimCardType.Attack) { CostsX = true, Energy = 3 };
        Assert.Equal(5, model.ModifyXValue(state, Who.You, new SimCardPlay(whirlwind, Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false), xSoFar: 3));
        Assert.Equal(3, model.ModifyXValue(state, Who.You, new SimCardPlay(whirlwind, Who.Teammate(teammateIndex: 0), Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false), xSoFar: 3));
    }
}
