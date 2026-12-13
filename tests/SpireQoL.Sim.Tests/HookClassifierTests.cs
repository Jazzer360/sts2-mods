using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The classifiers a read model's programs are sorted by (ModelSpec: UsesApplier, WaitsOnCopyInHand, ValuesIn, TermFieldsOfAPlay's alternatives), held on
/// programs written here: the catalog tests run them over every model of the installed game (read-models.json), which the simulator's tests, and so
/// mutation testing, don't run, so each rule they follow is held here too, case by case.
/// </summary>
public class HookClassifierTests
{
    private static HookFactValue Fact(HookFact fact) => new(fact);

    private static HookMath And(HookValue left, HookValue right) => new(HookOperation.And, left, right);

    private static HookMath Or(HookValue left, HookValue right) => new(HookOperation.Or, left, right);

    /// <summary>A power whose one hook's step waits on <paramref name="when"/>, or whose step is <paramref name="step"/>.</summary>
    private static ModelSpec Power(HookValue? when = null, HookStep? step = null) => new("Power", ModelKind.Power, new[]
    {
        new HookProgram(HookName.AfterCardPlayed, new[] { step ?? new GainBlockStep(new HookConstant(3m), new HookConstant(0m)) { When = when } }),
    });

    // ---- UsesApplier: its code asks who applied it (base.Applier)

    [Theory]
    [InlineData(HookFact.DeadIsApplier)]
    [InlineData(HookFact.HasApplier)]
    [InlineData(HookFact.ApplierIsPlayer)]
    [InlineData(HookFact.PlayIsAppliers)]
    public void AFactAboutItsApplierUsesIt(HookFact fact)
    {
        Assert.True(Power(when: Fact(fact)).UsesApplier());
        // Wherever it's read: a returned value's too.
        var returned = new ModelSpec("Power", ModelKind.Power, new[] { new HookProgram(HookName.ModifyDamageAdditive, Array.Empty<HookStep>()) { Returns = Fact(fact) } });
        Assert.True(returned.UsesApplier());
    }

    [Fact]
    public void AFactAboutItsApplierAsEitherCreatureUsesIt()
    {
        var applier = new HookCreature(HookWho.Applier);
        var owner = new HookCreature(HookWho.Owner);
        Assert.True(Power(when: Fact(HookFact.SameCreature) with { Creature = applier, Other = owner }).UsesApplier());
        Assert.True(Power(when: Fact(HookFact.SameCreature) with { Creature = owner, Other = applier }).UsesApplier());
        Assert.False(Power(when: Fact(HookFact.SameCreature) with { Creature = owner, Other = owner }).UsesApplier());
    }

    [Fact]
    public void APowerItAppliesAsItsApplierUsesIt()
    {
        var byApplier = new ApplyPowerStep("StrengthPower", HookTarget.Owner, new HookConstant(1m)) { By = new HookCreature(HookWho.Applier) };
        Assert.True(Power(step: byApplier).UsesApplier());
        Assert.False(Power(step: byApplier with { By = new HookCreature(HookWho.Owner) }).UsesApplier());
        Assert.False(Power(step: byApplier with { By = null }).UsesApplier());
    }

    [Fact]
    public void NothingAboutItsApplierDoesntUseIt() => Assert.False(Power(when: Fact(HookFact.CopyInHand)).UsesApplier());

    // ---- WaitsOnCopyInHand: a step's condition holds only for a copy in its owner's hand

    [Fact]
    public void ACopyInHandAmongTheTestsThatAllHoldWaitsOnIt()
    {
        var inHand = Fact(HookFact.CopyInHand);
        var other = Fact(HookFact.TargetIsOwner);
        Assert.True(ModelSpec.WaitsOnCopyInHand(inHand));
        Assert.True(ModelSpec.WaitsOnCopyInHand(new HookTest("test", inHand)));
        Assert.True(ModelSpec.WaitsOnCopyInHand(And(inHand, other)));
        Assert.True(ModelSpec.WaitsOnCopyInHand(And(other, inHand)));
        Assert.True(ModelSpec.WaitsOnCopyInHand(new HookNot(new HookNot(inHand))));
    }

    [Fact]
    public void ACopyInHandOnlyOneOfTheWaysOrNegatedDoesntWaitOnIt()
    {
        var inHand = Fact(HookFact.CopyInHand);
        var other = Fact(HookFact.TargetIsOwner);
        Assert.False(ModelSpec.WaitsOnCopyInHand(null));
        Assert.False(ModelSpec.WaitsOnCopyInHand(other));
        Assert.False(ModelSpec.WaitsOnCopyInHand(Or(inHand, other)));
        Assert.False(ModelSpec.WaitsOnCopyInHand(new HookNot(inHand)));
        Assert.False(ModelSpec.WaitsOnCopyInHand(And(other, other)));
    }

    // ---- ValuesIn: a value and every value inside it

    private static IReadOnlyList<string> FieldsIn(HookValue value) => ModelSpec.ValuesIn(value).OfType<HookField>().Select(field => field.Field).ToList();

    [Fact]
    public void EveryValueInsideAValueIsAmongItsValues()
    {
        HookField Field(string name) => new(name);
        Assert.Empty(ModelSpec.ValuesIn(null));
        Assert.Equal(new[] { "a", "b" }, FieldsIn(new HookMath(HookOperation.Add, Field("a"), Field("b"))));
        Assert.Equal(new[] { "a" }, FieldsIn(new HookNot(Field("a"))));
        Assert.Equal(new[] { "a" }, FieldsIn(new HookTest("test", Field("a"))));
        Assert.Equal(new[] { "a", "b", "c", "d" }, FieldsIn(new HookWays(new[] { new HookWay(Field("a"), Field("b")), new HookWay(Field("c"), Field("d")) })));
        Assert.Equal(new[] { "a" }, FieldsIn(new HookOrbValue(Field("a"))));
        Assert.Equal(new[] { "a" }, FieldsIn(new HookCount(HookItems.Players, Field("a"))));
        Assert.Equal(new[] { "a" }, FieldsIn(new HookFirst(HookItems.Players, Field("a"))));
        Assert.Equal(new[] { "a", "b", "c", "d" }, FieldsIn(new HookSum(Field("a"), Field("b"), Field("c"), Field("d"))));
        Assert.Equal(new[] { "a", "b" }, FieldsIn(new HookModifiedDamage(new HookCreature(HookWho.Owner), Field("a"), Field("b"))));
        Assert.Equal(new[] { "a", "b" }, FieldsIn(new HookPreviewedHpLoss(new HookCreature(HookWho.Owner), Field("a"), Field("b"))));
        // The set it adds to is one of its own fields.
        Assert.Equal(new[] { "kept", "a" }, FieldsIn(new HookKeptAdd("kept", Field("a"))));
        var binding = new HookBinding("bound", Field("a"));
        Assert.Equal(new[] { "a" }, FieldsIn(new HookBound("bound") { Binding = binding }));
        // The value itself comes first, then what's inside it, in order.
        var math = new HookMath(HookOperation.Add, Field("a"), new HookNot(Field("b")));
        Assert.Equal(new HookValue[] { math, Field("a"), math.Right, Field("b") }, ModelSpec.ValuesIn(math).ToArray());
    }

    // ---- TermFieldsOfAPlay: the fields a damage term reads on a way a damage from the card played can take

    /// <summary>A damage term of <paramref name="hook"/> that returns 2 (or <paramref name="value"/>) where <paramref name="when"/> holds, else 1.</summary>
    private static IReadOnlyList<string> TermFields(HookValue when, HookName hook = HookName.ModifyDamageMultiplicative, HookValue? value = null) =>
        ModelSpec.TermFieldsOfAPlay(new[]
        {
            new HookProgram(hook, Array.Empty<HookStep>())
            {
                Returns = new HookWays(new[] { new HookWay(when, value ?? new HookConstant(2m)), new HookWay(new HookConstant(1m), new HookConstant(1m)) }),
            },
        }).Order(StringComparer.Ordinal).ToList();

    private static HookValue OutsideThePlay => new HookNot(Fact(HookFact.SourceInPlay));

    /// <summary><paramref name="value"/> inside <paramref name="times"/> tests (each a level deeper in the alternatives).</summary>
    private static HookValue Wrapped(HookValue value, int times)
    {
        for (var i = 0; i < times; i++) value = new HookTest("test", value);
        return value;
    }

    [Fact]
    public void AWayThatHoldsOnlyOutsideThePlayReadsNoField()
    {
        Assert.Empty(TermFields(And(OutsideThePlay, new HookField("out"))));
        Assert.Equal(new[] { "in" }, TermFields(Or(And(OutsideThePlay, new HookField("out")), new HookField("in"))));
    }

    [Fact]
    public void ATestTwelveLevelsDownIsStillReadAsItsAlternatives()
    {
        // At depth 12 the And is still split into its parts (the outside-the-play one left out); at 13 it's one condition, which isn't outside the play.
        Assert.Empty(TermFields(Wrapped(And(OutsideThePlay, new HookField("out")), times: 12)));
        Assert.Equal(new[] { "out" }, TermFields(Wrapped(And(OutsideThePlay, new HookField("out")), times: 13)));
    }

    /// <summary>The Or of <paramref name="values"/>, as a chain.</summary>
    private static HookValue AnyOf(IEnumerable<HookValue> values) => values.Reverse().Aggregate((HookValue?)null, (rest, value) => rest == null ? value : Or(value, rest))!;

    [Fact]
    public void AnAndOfAlternativesIsSplitUpToSixtyFourOfThem()
    {
        // 8 alternatives by 8: 64, each pair its own; the 8 holding the outside-the-play one are left out, the rest read.
        var left = AnyOf(new[] { OutsideThePlay }.Concat(Enumerable.Range(1, 7).Select(number => (HookValue)new HookField("left" + number))));
        var right = AnyOf(Enumerable.Range(1, 8).Select(number => (HookValue)new HookField("right" + number)));
        var split = TermFields(And(left, right));
        Assert.Equal(15, split.Count);
        Assert.DoesNotContain(split, field => !field.StartsWith("left", StringComparison.Ordinal) && !field.StartsWith("right", StringComparison.Ordinal));
        // 8 by 9 is past it: one alternative of every condition, which holds the outside-the-play one, so none is read.
        var past = AnyOf(Enumerable.Range(1, 9).Select(number => (HookValue)new HookField("right" + number)));
        Assert.Empty(TermFields(And(left, past)));
    }

    [Fact]
    public void AWayThatLeavesTheDamageAsItIsReadsNoField()
    {
        // Its 1 multiplied, its 0 added: what it tests changes no play's damage. A cap's 1 is a cap, so read.
        Assert.Empty(TermFields(new HookField("when"), HookName.ModifyDamageMultiplicative, new HookConstant(1m)));
        Assert.Empty(TermFields(new HookField("when"), HookName.ModifyDamageAdditive, new HookConstant(0m)));
        Assert.Equal(new[] { "when" }, TermFields(new HookField("when"), HookName.ModifyDamageAdditive, new HookConstant(1m)));
        Assert.Equal(new[] { "when" }, TermFields(new HookField("when"), HookName.ModifyDamageCap, new HookConstant(1m)));
    }
}
