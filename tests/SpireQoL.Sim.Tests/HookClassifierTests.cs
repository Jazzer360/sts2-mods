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

    /// <summary><paramref name="inner"/> with <paramref name="times"/> Ors around it, each with another field (<paramref name="onTheLeft"/>: the chain on the Or's left).</summary>
    private static HookValue InOrs(HookValue inner, int times, bool onTheLeft)
    {
        for (var i = 0; i < times; i++) inner = onTheLeft ? Or(inner, new HookField("or" + i)) : Or(new HookField("or" + i), inner);
        return inner;
    }

    /// <summary><paramref name="inner"/> with <paramref name="times"/> Ands around it, each with another field (<paramref name="onTheLeft"/>: the chain on the And's left).</summary>
    private static HookValue InAnds(HookValue inner, int times, bool onTheLeft)
    {
        for (var i = 0; i < times; i++) inner = onTheLeft ? And(inner, new HookField("and" + i)) : And(new HookField("and" + i), inner);
        return inner;
    }

    /// <summary><paramref name="inner"/> read through <paramref name="times"/> bindings, each the next's.</summary>
    private static HookValue Bound(HookValue inner, int times)
    {
        for (var i = 0; i < times; i++) inner = new HookBound("bound" + i) { Binding = new HookBinding("bound" + i, inner) };
        return inner;
    }

    private static HookValue OutsideThePlayAndOut => And(OutsideThePlay, new HookField("out"));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachOrIsALevelDownInTheAlternatives(bool onTheLeft)
    {
        // 12 Ors down, the And is still split (the outside-the-play way left out); 13 down, it's one condition read whole.
        Assert.DoesNotContain("out", TermFields(InOrs(OutsideThePlayAndOut, times: 12, onTheLeft)));
        Assert.Contains("out", TermFields(InOrs(OutsideThePlayAndOut, times: 13, onTheLeft)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachAndIsALevelDownInTheAlternatives(bool onTheLeft)
    {
        // The innermost And split at depth 12 holds the outside-the-play condition among the rest: none read; past it, one condition of them all.
        Assert.Empty(TermFields(InAnds(OutsideThePlayAndOut, times: 12, onTheLeft)));
        Assert.Contains("out", TermFields(InAnds(OutsideThePlayAndOut, times: 13, onTheLeft)));
    }

    [Fact]
    public void EachBindingIsALevelDownInTheAlternatives()
    {
        Assert.Empty(TermFields(Bound(OutsideThePlayAndOut, times: 12)));
        Assert.Equal(new[] { "out" }, TermFields(Bound(OutsideThePlayAndOut, times: 13)));
    }

    [Fact]
    public void ANegatedBindingOrTestIsALevelDownInTheAlternatives()
    {
        // Not(binding... (test (test (in the play)))): unwrapped, it's outside the play, so the way's field isn't read; past depth 12, a negated test of a
        // test is left, which isn't, so the field is read.
        HookValue OutsideThroughBindings(int times) => new HookNot(Bound(new HookTest("test", new HookTest("test", Fact(HookFact.SourceInPlay))), times));
        Assert.Empty(TermFields(And(OutsideThroughBindings(times: 11), new HookField("way"))));
        Assert.Equal(new[] { "way" }, TermFields(And(OutsideThroughBindings(times: 12), new HookField("way"))));
        HookValue OutsideThroughTests(int times) => new HookNot(Wrapped(Fact(HookFact.SourceInPlay), times));
        Assert.Empty(TermFields(And(OutsideThroughTests(times: 13), new HookField("way"))));
        Assert.Equal(new[] { "way" }, TermFields(And(OutsideThroughTests(times: 14), new HookField("way"))));
    }

    [Fact]
    public void PastTheCapTheOneAlternativeHoldsBothSidesConditions()
    {
        // The outside-the-play condition on the right of an And past the cap (9 by 8) is still in its one alternative: none read.
        var left = AnyOf(Enumerable.Range(1, 9).Select(number => (HookValue)new HookField("left" + number)));
        var right = AnyOf(new[] { OutsideThePlay }.Concat(Enumerable.Range(1, 7).Select(number => (HookValue)new HookField("right" + number))));
        Assert.Empty(TermFields(And(left, right)));
    }

    [Fact]
    public void ATermsOwnValueIsRead()
    {
        // A term that returns a field (no ways), and a way whose value is one: each is a field its damage reads.
        var direct = new HookProgram(HookName.ModifyDamageAdditive, Array.Empty<HookStep>()) { Returns = new HookField("direct") };
        Assert.Equal(new[] { "direct" }, ModelSpec.TermFieldsOfAPlay(new[] { direct }));
        Assert.Equal(new[] { "value", "when" }, TermFields(new HookField("when"), value: new HookField("value")));
    }

    [Fact]
    public void AHookThatIsntADamageTermReadsNoField()
    {
        var other = new HookProgram(HookName.ModifyBlockAdditive, Array.Empty<HookStep>()) { Returns = new HookField("block") };
        var none = new HookProgram(HookName.ModifyDamageAdditive, Array.Empty<HookStep>());
        Assert.Empty(ModelSpec.TermFieldsOfAPlay(new[] { other, none }));
    }

    // ---- Which copies a card's hook is run for (decisions #503, #549), and the damage of its own it deals in your hand (decision #505)

    private static HookProgram CardHook(HookStep step) => new(HookName.AfterCardPlayed, new[] { step });

    private static GainBlockStep Block(HookValue? when = null) => new(new HookConstant(3m), new HookConstant(0m)) { When = when };

    [Fact]
    public void AHookReadsTheCopyWhereItAsksItsPileOrFieldsOrMovesIt()
    {
        foreach (var fact in new[] { HookFact.CopyInHand, HookFact.CopyPile, HookFact.OwnPileCount })
            Assert.True(ModelSpec.ReadsTheCopy(CardHook(Block(when: Fact(fact)))), fact.ToString());
        Assert.True(ModelSpec.ReadsTheCopy(CardHook(Block(when: new HookField("own")))));
        Assert.True(ModelSpec.ReadsTheCopy(CardHook(new StoreFieldStep("own", new HookConstant(1m)))));
        Assert.True(ModelSpec.ReadsTheCopy(CardHook(new ReturnToHandStep())));
        Assert.True(ModelSpec.ReadsTheCopy(CardHook(new AutoPlayItselfStep())));
        Assert.False(ModelSpec.ReadsTheCopy(CardHook(Block(when: Fact(HookFact.TargetIsOwner)))));
        // One of two steps is enough.
        Assert.True(ModelSpec.ReadsTheCopy(new HookProgram(HookName.AfterCardPlayed, new HookStep[] { Block(), new ReturnToHandStep() })));
    }

    [Fact]
    public void AHookIsFollowedByPileWhereItAsksOnlyItsPileOrMovesIt()
    {
        Assert.True(ModelSpec.FollowedByPile(CardHook(Block(when: Fact(HookFact.CopyPile)))));
        Assert.True(ModelSpec.FollowedByPile(CardHook(new ReturnToHandStep())));
        Assert.True(ModelSpec.FollowedByPile(CardHook(new AutoPlayItselfStep())));
        Assert.True(ModelSpec.FollowedByPile(new HookProgram(HookName.AfterCardPlayed, new HookStep[] { Block(), new ReturnToHandStep() })));
        Assert.False(ModelSpec.FollowedByPile(CardHook(Block())));
        Assert.False(ModelSpec.FollowedByPile(CardHook(Block(when: And(Fact(HookFact.CopyPile), Fact(HookFact.OwnPileCount))))));
        Assert.False(ModelSpec.FollowedByPile(CardHook(Block(when: And(Fact(HookFact.CopyPile), new HookField("own"))))));
        Assert.False(ModelSpec.FollowedByPile(new HookProgram(HookName.AfterCardPlayed, new HookStep[] { new ReturnToHandStep(), new StoreFieldStep("own", new HookConstant(1m)) })));
    }

    private static ModelSpec InHand(ModelKind kind, string method, params HookStep[] steps) =>
        new("Card", kind, Array.Empty<HookProgram>()) { Commands = new[] { new CommandProgram(method, steps) } };

    private static DamageStep ItsDamage(HookValue amount, bool fromThisCard = true) =>
        new(HookTarget.Owner, amount, new HookConstant(0m)) { FromThisCard = fromThisCard };

    [Fact]
    public void ACardsDamageOfItsOwnInYourHandIsItsValue()
    {
        Assert.Equal("HpLoss", ModelSpec.InHandValueOf(InHand(ModelKind.Card, "OnTurnEndInHand", ItsDamage(new HookVar("HpLoss")))));
        // The first damage from the card itself, after one that isn't.
        Assert.Equal("Damage", ModelSpec.InHandValueOf(InHand(ModelKind.Card, "OnTurnEndInHand", ItsDamage(new HookVar("Other"), fromThisCard: false), ItsDamage(new HookVar("Damage")))));
        Assert.Null(ModelSpec.InHandValueOf(InHand(ModelKind.Card, "OnTurnEndInHand", ItsDamage(new HookField("_damage")))));
        Assert.Null(ModelSpec.InHandValueOf(InHand(ModelKind.Card, "OnTurnEndInHand", ItsDamage(new HookVar("Other"), fromThisCard: false))));
        Assert.Null(ModelSpec.InHandValueOf(InHand(ModelKind.Card, "OnPlay", ItsDamage(new HookVar("Damage")))));
        Assert.Null(ModelSpec.InHandValueOf(InHand(ModelKind.Power, "OnTurnEndInHand", ItsDamage(new HookVar("Damage")))));
        Assert.Null(ModelSpec.InHandValueOf(new ModelSpec("Card", ModelKind.Card, Array.Empty<HookProgram>())));
    }

    // ---- The HP its AfterCurrentHpChanged gives a power at or below (HookOutcomes.LowHpBound: Red Skull)

    private static HookValue OwnersHp => Fact(HookFact.CreatureHp) with { Creature = new HookCreature(HookWho.Owner) };

    private static HookProgram GivesStrength(HookName hook, HookValue when) =>
        new(hook, new HookStep[] { new ApplyPowerStep("StrengthPower", HookTarget.Owner, new HookConstant(3m)) { When = when } });

    [Fact]
    public void ALowHpBoundIsReadOnlyFromItsAfterCurrentHpChanged()
    {
        var atMost = new HookMath(HookOperation.LessOrEqual, OwnersHp, new HookField("Bound"));
        Assert.Equal(new HookField("Bound"), HookOutcomes.LowHpBound(new[] { GivesStrength(HookName.AfterCurrentHpChanged, atMost) }));
        Assert.Null(HookOutcomes.LowHpBound(new[] { GivesStrength(HookName.AfterCardPlayed, atMost) }));
        // An And's first bound, its left's.
        var both = And(atMost, new HookMath(HookOperation.LessOrEqual, OwnersHp, new HookField("Other")));
        Assert.Equal(new HookField("Bound"), HookOutcomes.LowHpBound(new[] { GivesStrength(HookName.AfterCurrentHpChanged, both) }));
    }
}
