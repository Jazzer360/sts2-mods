using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A read model's bindings (decision #777): a value its code works out once and reads in several places (a local's merged stores: Vulnerable's num) is
/// held once in its program's table (HookProgram.Bound) and read by name (HookBound). Every walk over a program's values sees through a read to its
/// binding's value, as it saw the value itself before: a walk that missed one would read a field, a test or a fact as missing.
/// </summary>
public class HookBindingTests
{
    private static readonly HookValue Unpowered = new HookConstant((int)SimProps.Unpowered);

    /// <summary>A program's binding, and a read of it.</summary>
    private static (HookBinding Binding, HookBound Read) Bind(string name, HookValue value)
    {
        var binding = new HookBinding(name, value);
        return (binding, new HookBound(name) { Binding = binding });
    }

    /// <summary>
    /// A binding holding a field, an owner test and a fact: its owner's play (asked once, at its place) gives the field, any other play its amount.
    /// </summary>
    private static HookValue FieldTestAndFact() => new HookWays(new[]
    {
        new HookWay(new HookTest("TestBoundPower.AfterCardPlayed:0010", new HookFactValue(HookFact.PlayIsOwners)), new HookField("Counter")),
        new HookWay(new HookConstant(1m), new HookFactValue(HookFact.Amount)),
    });

    /// <summary>A power whose AfterCardPlayed gains the block <paramref name="amount"/> works out, with its program's <paramref name="bound"/>.</summary>
    private static ModelSpec Power(HookValue amount, params HookBinding[] bound) => new("TestBoundPower", ModelKind.Power, new[]
    {
        new HookProgram(HookName.AfterCardPlayed, new HookStep[] { new GainBlockStep(amount, Unpowered) }) { Bound = bound.Length > 0 ? bound : null },
    });

    private static SimCardPlay Played(int owner) => new(new SimCard("Played", SimCardType.Skill), Owner: owner, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false);

    [Fact]
    public void ItsValuesAreTheBindingsValues()
    {
        var (binding, read) = Bind("num", FieldTestAndFact());
        var values = Power(read, binding).Values().ToList();
        Assert.Contains(values, value => value is HookField { Field: "Counter" });
        Assert.Contains(values, value => value is HookFactValue { Fact: HookFact.PlayIsOwners });
        Assert.Contains(values, value => value is HookFactValue { Fact: HookFact.Amount });
        Assert.Contains(values, value => value is HookTest);
        Assert.Contains("Counter", Power(read, binding).Fields());
        // The same values, in the same order, as the value written where it's read; the read itself besides.
        Assert.Equal(Power(FieldTestAndFact()).Values().Select(value => value.GetType().Name),
            values.Where(value => value is not HookBound).Select(value => value.GetType().Name));
    }

    [Fact]
    public void ARunWorksItOutAsTheValueItself()
    {
        var (binding, read) = Bind("num", FieldTestAndFact());
        foreach (var owner in new[] { Who.You, Who.Teammate(1) })
        {
            var block = new List<int>();
            foreach (var spec in new[] { Power(FieldTestAndFact()), Power(read, binding) })
            {
                var model = new ReadModel(spec);
                var state = new SimState { You = new SimPlayer { Hp = 50, HandCount = 3, Energy = 3 }, Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 40 } } };
                state.You.Powers = state.You.Powers.With(new PowerId("TestBoundPower"), amount: 3);
                SimEngine.SetField(state, Who.You, "TestBoundPower.Counter", 7);
                block.Add(Assert.Single(model.AfterCardPlayed(state, Who.You, Played(owner))).You.Block);
            }
            Assert.Equal(owner == Who.You ? 7 : 3, block[0]);
            Assert.Equal(block[0], block[1]);
        }
    }

    [Fact]
    public void ADamageTermsFieldsAreItsBindingsWays()
    {
        // A term whose ways are bound: the way that holds only outside the play (Pen Nib's preview in hand) reads no field a play's damage gets, as before.
        var ways = new HookWays(new[]
        {
            new HookWay(new HookMath(HookOperation.And, new HookNot(new HookFactValue(HookFact.SourceInPlay)), new HookField("Outside")), new HookConstant(2m)),
            new HookWay(new HookField("Inside"), new HookConstant(3m)),
            new HookWay(new HookConstant(1m), new HookConstant(1m)),
        });
        var (binding, read) = Bind("term", ways);
        var bound = new HookProgram(HookName.ModifyDamageMultiplicative, Array.Empty<HookStep>()) { Returns = read, Bound = new[] { binding } };
        var written = new HookProgram(HookName.ModifyDamageMultiplicative, Array.Empty<HookStep>()) { Returns = ways };
        Assert.Equal(new[] { "Inside" }, ModelSpec.TermFieldsOfAPlay(new[] { bound }).Order(StringComparer.Ordinal));
        Assert.Equal(ModelSpec.TermFieldsOfAPlay(new[] { written }).Order(StringComparer.Ordinal), ModelSpec.TermFieldsOfAPlay(new[] { bound }).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AnHpLossPassesReachIsItsBindingsWays()
    {
        // if (target != base.Owner) return amount; return 0: bound, still kept to its owner's hits.
        var ways = new HookWays(new[]
        {
            new HookWay(new HookFactValue(HookFact.TargetIsOwner), new HookConstant(0m)),
            new HookWay(new HookConstant(1m), new HookFactValue(HookFact.HpLostSoFar)),
        });
        var (binding, read) = Bind("lost", ways);
        Assert.Equal(HpLossReach.ItsOwner, HpLossReaches.Of(new[] { new HookProgram(HookName.ModifyHpLostAfterOsty, Array.Empty<HookStep>()) { Returns = read, Bound = new[] { binding } } }));
    }

    [Fact]
    public void ALowHpBoundIsReadThroughItsBinding()
    {
        // Red Skull's !(CurrentHp > bound), its condition bound.
        var atMost = new HookNot(new HookMath(HookOperation.Greater, new HookFactValue(HookFact.CreatureHp) { Creature = new HookCreature(HookWho.Owner) }, new HookField("Bound")));
        var (binding, read) = Bind("low", atMost);
        var program = new HookProgram(HookName.AfterCurrentHpChanged, new HookStep[] { new ApplyPowerStep("StrengthPower", HookTarget.Owner, new HookConstant(3m)) { When = read } })
            { Bound = new[] { binding } };
        Assert.Equal(new HookField("Bound"), HookOutcomes.LowHpBound(new[] { program }));
        Assert.True(ModelSpec.WaitsOnCopyInHand(Bind("inHand", new HookFactValue(HookFact.CopyInHand)).Read));
    }

    [Fact]
    public void ATermsKeptFactsAreItsBindings()
    {
        // A damage term whose bound value reads only its own amount and the play's owner: what a set of plays in any order keeps (decision #679).
        var ways = new HookWays(new[]
        {
            new HookWay(new HookFactValue(HookFact.PlayIsOwners), new HookFactValue(HookFact.Amount)),
            new HookWay(new HookConstant(1m), new HookConstant(0m)),
        });
        var (binding, read) = Bind("term", ways);
        var bound = new ReadModel(new ModelSpec("TestBoundPower", ModelKind.Power, new[]
            { new HookProgram(HookName.ModifyDamageAdditive, Array.Empty<HookStep>()) { Returns = read, Bound = new[] { binding } } }));
        var written = new ReadModel(new ModelSpec("TestBoundPower", ModelKind.Power, new[]
            { new HookProgram(HookName.ModifyDamageAdditive, Array.Empty<HookStep>()) { Returns = ways } }));
        Assert.True(written.TermsReadOnlyWhatPlaysKeep);
        Assert.True(bound.TermsReadOnlyWhatPlaysKeep);
        // And a set of plays can't tell its order through it, as through the value itself (its residual read through the binding).
        var state = new SimState { You = new SimPlayer { Hp = 50, HandCount = 3, Energy = 3 }, Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 40 } } };
        state.You.Powers = state.You.Powers.With(new PowerId("TestBoundPower"), amount: 2);
        var candidates = new[] { new PlayFootprint.Candidate(Played(Who.You), Most: 2) };
        Assert.True(PlayFootprint.BlindToOrder(written, state, Who.You, candidates, cards: 2, enemiesHaveBlock: false));
        Assert.True(PlayFootprint.BlindToOrder(bound, state, Who.You, candidates, cards: 2, enemiesHaveBlock: false));
    }

    [Fact]
    public void AFieldACounterReadsThroughABindingIsSeen()
    {
        // A play counter (Count += 1 on each play) whose block reads the counter through a binding: the plays' order changes the block, so no set is blind to it.
        var (binding, read) = Bind("count", new HookWays(new[]
        {
            new HookWay(new HookMath(HookOperation.Greater, new HookField("Count"), new HookConstant(0m)), new HookField("Count")),
            new HookWay(new HookConstant(1m), new HookConstant(0m)),
        }));
        var spec = new ModelSpec("TestBoundPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.AfterCardPlayed, new HookStep[]
            {
                new GainBlockStep(read, Unpowered),
                new StoreFieldStep("Count", new HookMath(HookOperation.Add, new HookField("Count"), new HookConstant(1m))),
            }) { Bound = new[] { binding } },
        });
        var state = new SimState { You = new SimPlayer { Hp = 50, HandCount = 3, Energy = 3 }, Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 40 } } };
        state.You.Powers = state.You.Powers.With(new PowerId("TestBoundPower"), amount: 1);
        var candidates = new[] { new PlayFootprint.Candidate(Played(Who.You), Most: 2), new PlayFootprint.Candidate(Played(Who.Teammate(1)), Most: 2) };
        Assert.Contains("Count", spec.Fields());
        Assert.False(PlayFootprint.BlindToOrder(new ReadModel(spec), state, Who.You, candidates, cards: 2, enemiesHaveBlock: false));
    }

    [Fact]
    public void TheJsonKeepsTheTableAndReadsByName()
    {
        var (binding, read) = Bind("num", FieldTestAndFact());
        var json = HookProgramJson.Write(new[] { Power(read, binding) });
        Assert.Contains("\"Bound\"", json, StringComparison.Ordinal);
        var loaded = Assert.Single(HookProgramJson.Read(json));
        var amount = Assert.IsType<HookBound>(Assert.IsType<GainBlockStep>(Assert.Single(loaded.Hooks[0].Steps)).Amount);
        Assert.Same(loaded.Hooks[0].Bound![0], amount.Binding);
        Assert.Contains(loaded.Values(), value => value is HookField { Field: "Counter" });
        Assert.Equal(json, HookProgramJson.Write(new[] { loaded }));
    }

    [Fact]
    public void AReadOfNoBindingIsAMistakeNotNothing()
    {
        // A walk that meets a read with no binding fails, never reads it as no value.
        Assert.Throws<InvalidOperationException>(() => Power(new HookBound("nowhere")).Values().ToList());
    }

    /// <summary>A local's ways as the hook reader translates them, marked with the local (HookWays.Local).</summary>
    private static HookWays Local(string name, HookValue first, HookValue second) => new(new[]
    {
        new HookWay(new HookTest(name + ":test", new HookFactValue(HookFact.PlayIsOwners)), first),
        new HookWay(new HookConstant(1m), second),
    }) { Local = name };

    [Fact]
    public void ALocalReadTwiceIsBoundOnceAndReadOnceIsWritten()
    {
        // num = owner's play ? Counter : Amount; then twice = num + num (two reads of the same merge, each translated again); once read once.
        HookValue Num() => Local("num@0010", new HookField("Counter"), new HookFactValue(HookFact.Amount));
        var spec = new ModelSpec("TestBoundPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.AfterCardPlayed, new HookStep[]
            {
                new GainBlockStep(new HookMath(HookOperation.Add, Num(), Num()), Unpowered),
                new GainEnergyStep(Local("once@0020", new HookConstant(1m), new HookConstant(2m))),
            }),
        });
        var bound = HookBindings.Bound(spec);
        var program = Assert.Single(bound.Hooks);
        var binding = Assert.Single(program.Bound!);
        Assert.Equal("Local", binding.Name);
        var sum = Assert.IsType<HookMath>(Assert.IsType<GainBlockStep>(program.Steps[0]).Amount);
        Assert.Same(binding, Assert.IsType<HookBound>(sum.Left).Binding);
        Assert.Same(binding, Assert.IsType<HookBound>(sum.Right).Binding);
        Assert.NotSame(sum.Left, sum.Right);
        Assert.IsType<HookWays>(Assert.IsType<GainEnergyStep>(program.Steps[1]).Amount);
        // Written out again, the program is what it was.
        Assert.Equal(HookProgramJson.Write(new[] { spec }), HookProgramJson.Write(new[] { HookBindings.Inlined(bound) }));
    }

    [Fact]
    public void ALocalsDifferentWaysAreDifferentBindings()
    {
        // The same local read where different stores reach it (a mapped copy): two bindings, never one value for both.
        var spec = new ModelSpec("TestBoundPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.AfterCardPlayed, new HookStep[]
            {
                new GainBlockStep(new HookMath(HookOperation.Add, Local("num", new HookConstant(1m), new HookConstant(2m)), Local("num", new HookConstant(1m), new HookConstant(2m))), Unpowered),
                new GainEnergyStep(new HookMath(HookOperation.Add, Local("num", new HookConstant(3m), new HookConstant(4m)), Local("num", new HookConstant(3m), new HookConstant(4m)))),
            }),
        });
        var bound = HookBindings.Bound(spec);
        // The local's merges (its test, the same in both, is a binding of its own: decision #780).
        Assert.Equal(new[] { "Local", "Local#2" }, Assert.Single(bound.Hooks).Bound!.Where(binding => binding.Value is HookWays).Select(binding => binding.Name));
        Assert.Equal(HookProgramJson.Write(new[] { spec }), HookProgramJson.Write(new[] { HookBindings.Inlined(bound) }));
    }

    [Fact]
    public void ABindingInsideABindingIsReadByName()
    {
        // Each later store reading the earlier merge again (Vulnerable's num): the inner merge bound once, the outer reading it twice.
        HookValue Inner() => Local("num@0010", new HookConstant(1.5m), new HookConstant(1.75m));
        HookValue Outer() => Local("num@0020", new HookMath(HookOperation.Add, Inner(), new HookConstant(1m)), Inner());
        var spec = new ModelSpec("TestBoundPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.AfterCardPlayed, new HookStep[] { new GainBlockStep(new HookMath(HookOperation.Multiply, Outer(), Outer()), Unpowered) }),
        });
        var bound = HookBindings.Bound(spec);
        var table = Assert.Single(bound.Hooks).Bound!;
        Assert.Equal(new[] { "Local", "Local#2" }, table.Select(binding => binding.Name));
        Assert.Contains(ModelSpec.ValuesIn(table[1].Value), value => value is HookBound { Name: "Local" });
        Assert.Equal(HookProgramJson.Write(new[] { spec }), HookProgramJson.Write(new[] { HookBindings.Inlined(bound) }));
        var loaded = Assert.Single(HookProgramJson.Read(HookProgramJson.Write(new[] { bound })));
        Assert.Equal(HookProgramJson.Write(new[] { spec }), HookProgramJson.Write(new[] { HookBindings.Inlined(loaded) }));
    }

    [Fact]
    public void AConditionAPayoutSharesStaysItsOwn()
    {
        // A payout decided where it's paid finds its command by its condition (ReadModel.PaidAmount): the condition both hold isn't bound apart.
        var condition = new HookMath(HookOperation.And, new HookFactValue(HookFact.TakesPart),
            new HookMath(HookOperation.Greater, Local("num", new HookField("A"), new HookField("B")), new HookConstant(0m)));
        var spec = new ModelSpec("TestBoundRelic", ModelKind.Relic, new[]
        {
            new HookProgram(HookName.BeforeSideTurnEnd, new HookStep[]
            {
                new GainBlockStep(Local("num", new HookField("A"), new HookField("B")), Unpowered) { When = condition },
                new GainEnergyStep(Local("num", new HookField("A"), new HookField("B"))),
            }),
        }) { Payouts = new[] { new Payout(nameof(HookName.BeforeSideTurnEnd), condition) } };
        var bound = HookBindings.Bound(spec);
        Assert.Same(condition, Assert.Single(bound.Hooks).Steps[0].When);
        Assert.Same(condition, Assert.Single(bound.Payouts!).Condition);
    }

    [Fact]
    public void EveryValueOfEveryStepIsMapped()
    {
        // Each step kind's values (and its steps', in a loop) go through the map: a kind added without them would keep a binding unread, or a read unresolved.
        var marker = new HookConstant(-12345m);
        var replaced = new HookConstant(54321m);
        foreach (var kind in typeof(HookStep).Assembly.GetTypes().Where(type => typeof(HookStep).IsAssignableFrom(type) && !type.IsAbstract))
        {
            var step = (HookStep)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(kind);
            var valued = Settable(kind).Where(property => property.PropertyType == typeof(HookValue)).ToList();
            var stepped = Settable(kind).Where(property => property.PropertyType == typeof(IReadOnlyList<HookStep>)).ToList();
            foreach (var property in valued) Set(step, property, marker);
            foreach (var property in stepped) Set(step, property, new HookStep[] { new DrawStep(marker) });
            var mapped = HookBindings.Mapped(step, value => ReferenceEquals(value, marker) ? replaced : value);
            foreach (var property in valued) Assert.True(ReferenceEquals(property.GetValue(mapped), replaced), $"{kind.Name}.{property.Name} isn't mapped");
            foreach (var property in stepped)
                Assert.True(((IReadOnlyList<HookStep>)property.GetValue(mapped)!).OfType<DrawStep>().All(draw => ReferenceEquals(draw.Count, replaced)), $"{kind.Name}.{property.Name}'s steps aren't mapped");
        }
    }

    [Fact]
    public void EveryValueInsideAValueIsMapped()
    {
        var marker = new HookConstant(-12345m);
        var replaced = new HookConstant(54321m);
        foreach (var kind in typeof(HookValue).Assembly.GetTypes().Where(type => typeof(HookValue).IsAssignableFrom(type) && !type.IsAbstract && type != typeof(HookBound)))
        {
            var value = (HookValue)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(kind);
            var valued = Settable(kind).Where(property => property.PropertyType == typeof(HookValue)).ToList();
            var ways = Settable(kind).Where(property => property.PropertyType == typeof(IReadOnlyList<HookWay>)).ToList();
            foreach (var property in valued) Set(value, property, marker);
            foreach (var property in ways) Set(value, property, new[] { new HookWay(marker, marker) });
            var mapped = HookBindings.Inside(value, inner => ReferenceEquals(inner, marker) ? replaced : inner);
            foreach (var property in valued) Assert.True(ReferenceEquals(property.GetValue(mapped), replaced), $"{kind.Name}.{property.Name} isn't mapped");
            foreach (var property in ways)
                Assert.True(((IReadOnlyList<HookWay>)property.GetValue(mapped)!).All(way => ReferenceEquals(way.When, replaced) && ReferenceEquals(way.Value, replaced)), $"{kind.Name}.{property.Name} isn't mapped");
        }
    }

    private static IEnumerable<System.Reflection.PropertyInfo> Settable(Type kind) =>
        kind.GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public).Where(property => property.SetMethod != null);

    private static void Set(object target, System.Reflection.PropertyInfo property, object value) => property.SetValue(target, value);

    // ---- any value read more than once, by what it is (decision #780)

    /// <summary>The owner's play asked at its place, and the played card an Attack: a test long enough to be worth binding, built anew at each read.</summary>
    private static HookValue OwnersAttack() => new HookTest("TestBoundPower.AfterCardPlayed:0020", new HookMath(HookOperation.And,
        new HookFactValue(HookFact.PlayIsOwners), new HookMath(HookOperation.Equal, new HookFactValue(HookFact.CardType), new HookConstant((int)SimCardType.Attack))));

    /// <summary>A power whose AfterCardPlayed gains block on <paramref name="blockWhen"/> and energy on <paramref name="energyWhen"/>.</summary>
    private static ModelSpec TwoSteps(HookValue blockWhen, HookValue energyWhen) => new("TestBoundPower", ModelKind.Power, new[]
    {
        new HookProgram(HookName.AfterCardPlayed, new HookStep[]
        {
            new GainBlockStep(new HookConstant(3m), Unpowered) { When = blockWhen },
            new GainEnergyStep(new HookConstant(1m)) { When = energyWhen },
        }),
    });

    [Fact]
    public void ATestReadTwiceIsBoundOnceByWhatItIs()
    {
        // Two copies of one test (the reader translates each read anew: two objects, the same content) are one binding, named by its kind (decision #783).
        var spec = TwoSteps(OwnersAttack(), OwnersAttack());
        var bound = HookBindings.Bound(spec);
        var program = Assert.Single(bound.Hooks);
        var binding = Assert.Single(program.Bound!);
        Assert.Equal("Test", binding.Name);
        Assert.IsType<HookTest>(binding.Value);
        Assert.All(program.Steps, step => Assert.Same(binding, Assert.IsType<HookBound>(step.When).Binding));
        Assert.Equal(HookProgramJson.Write(new[] { spec }), HookProgramJson.Write(new[] { HookBindings.Inlined(bound) }));
        var loaded = Assert.Single(HookProgramJson.Read(HookProgramJson.Write(new[] { bound })));
        Assert.Equal(HookProgramJson.Write(new[] { spec }), HookProgramJson.Write(new[] { HookBindings.Inlined(loaded) }));
    }

    [Fact]
    public void TwoTestsAtOnePlaceThatDifferAreTwoBindings()
    {
        // The same place asked of different things (a mapped copy): each its own binding, the second numbered after the first.
        var other = new HookTest("TestBoundPower.AfterCardPlayed:0020", new HookMath(HookOperation.And,
            new HookFactValue(HookFact.PlayIsOwners), new HookMath(HookOperation.Equal, new HookFactValue(HookFact.CardType), new HookConstant((int)SimCardType.Skill))));
        var spec = new ModelSpec("TestBoundPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.AfterCardPlayed, new HookStep[]
            {
                new GainBlockStep(new HookConstant(3m), Unpowered) { When = OwnersAttack() },
                new GainEnergyStep(new HookConstant(1m)) { When = OwnersAttack() },
                new DrawStep(new HookConstant(1m)) { When = other },
                new GainStarsStep(new HookConstant(1m)) { When = other with { } },
            }),
        });
        var bound = HookBindings.Bound(spec);
        Assert.Equal(new[] { "Test", "Test#2" }, Assert.Single(bound.Hooks).Bound!.Select(binding => binding.Name));
        Assert.Equal(HookProgramJson.Write(new[] { spec }), HookProgramJson.Write(new[] { HookBindings.Inlined(bound) }));
    }

    [Fact]
    public void BindingsAreNumberedByKindInTheTablesOrderWithNoNumberSkipped()
    {
        // A test read only inside a sum read twice is written in the sum's binding (read in one place); the next test read twice is the first test kept,
        // so it's "Test", not "Test#2": names by kind and order (decision #783), nothing of the offsets the tests are asked at.
        var inner = new HookTest("TestBoundPower.AfterCardPlayed:0010", new HookMath(HookOperation.And,
            new HookFactValue(HookFact.PlayIsOwners), new HookMath(HookOperation.Equal, new HookFactValue(HookFact.CardType), new HookConstant((int)SimCardType.Skill))));
        HookValue Sum() => new HookMath(HookOperation.Add, inner with { }, new HookField("B"));
        var spec = new ModelSpec("TestBoundPower", ModelKind.Power, new[]
        {
            new HookProgram(HookName.AfterCardPlayed, new HookStep[]
            {
                new GainBlockStep(Sum(), Unpowered),
                new GainEnergyStep(Sum()) { When = OwnersAttack() },
                new DrawStep(new HookConstant(1m)) { When = OwnersAttack() },
            }),
        });
        var bound = HookBindings.Bound(spec);
        var table = Assert.Single(bound.Hooks).Bound!;
        Assert.Equal(new[] { "Math", "Test" }, table.Select(binding => binding.Name));
        Assert.Equal("TestBoundPower.AfterCardPlayed:0020", Assert.IsType<HookTest>(table[1].Value).At);
        Assert.IsType<HookTest>(Assert.IsType<HookMath>(table[0].Value).Left);
        Assert.Equal(HookProgramJson.Write(new[] { spec }), HookProgramJson.Write(new[] { HookBindings.Inlined(bound) }));
    }

    [Fact]
    public void AValueNoLongerThanTheFixedSizeStaysWhereItsRead()
    {
        // not A: no longer, written out, than the fixed size a binding pays for (HookBindings.BindsLongerThan), however often it's read.
        var spec = TwoSteps(new HookNot(new HookField("A")), new HookNot(new HookField("A")));
        Assert.Same(spec, HookBindings.Bound(spec));
    }

    [Fact]
    public void WhetherAValueIsBoundDependsOnItsOwnLengthNeverOnItsName()
    {
        // A not just longer than the fixed size, and one just no longer, each read twice: the first bound and the second not, whether it's the program's
        // first not ("Not") or its twelfth ("Not#12"), which by two reads' length decided differently (decision #786).
        HookValue NotOf(int length)
        {
            var field = "F";
            while (HookBindings.WrittenLength(new HookNot(new HookField(field))) < length) field += "x";
            Assert.Equal(length, HookBindings.WrittenLength(new HookNot(new HookField(field))));
            return new HookNot(new HookField(field));
        }
        foreach (var before in new[] { 0, 11 })
        {
            var others = Enumerable.Range(0, before).SelectMany(other => new[] { new HookNot(new HookField($"Other{other}LongEnoughToBeBoundWhereverItIsRead")), new HookNot(new HookField($"Other{other}LongEnoughToBeBoundWhereverItIsRead")) });
            var spec = new ModelSpec("TestBoundPower", ModelKind.Power, new[]
            {
                new HookProgram(HookName.AfterCardPlayed, others.Select(when => (HookStep)new DrawStep(new HookConstant(1m)) { When = when })
                    .Concat(new HookStep[]
                    {
                        new GainBlockStep(new HookConstant(1m), Unpowered) { When = NotOf(HookBindings.BindsLongerThan + 1) },
                        new GainBlockStep(new HookConstant(2m), Unpowered) { When = NotOf(HookBindings.BindsLongerThan + 1) },
                        new GainEnergyStep(new HookConstant(1m)) { When = NotOf(HookBindings.BindsLongerThan) },
                        new GainEnergyStep(new HookConstant(2m)) { When = NotOf(HookBindings.BindsLongerThan) },
                    }).ToList()),
            });
            var program = Assert.Single(HookBindings.Bound(spec).Hooks);
            Assert.Equal(before + 1, program.Bound!.Count);
            Assert.All(program.Steps.OfType<GainBlockStep>(), step => Assert.IsType<HookBound>(step.When));
            Assert.All(program.Steps.OfType<GainEnergyStep>(), step => Assert.IsType<HookNot>(step.When));
            Assert.Equal(before == 0 ? "Not" : "Not#12", Assert.IsType<HookBound>(program.Steps.OfType<GainBlockStep>().First().When).Name);
        }
    }

    [Fact]
    public void AConstantOrAFactIsNeverBound()
    {
        // The checks that ask whether a value is a constant (or which fact it is) see it where it's read, however often it's read.
        var monster = new HookFactValue(HookFact.CreatureMonsterIs) { Of = "AVeryLongMonsterClassNameThatWouldBeWorthBindingIfItWereBindable", Creature = new HookCreature(HookWho.Target) };
        var spec = TwoSteps(monster, monster with { });
        Assert.Same(spec, HookBindings.Bound(spec));
    }

    [Fact]
    public void ATestOfAPoolsCardsStaysWhereItsRead()
    {
        // Its pool's cards are the reader's (no file holds them): two tests alike in what's written, of different pools' cards, stay apart.
        HookValue Holds(SimPoolSource cards) => new HookTest("TestBoundPower.AfterCardPlayed:0030", new HookMath(HookOperation.And,
            new HookFactValue(HookFact.PlayIsOwners), new HookPoolHolds("Named ColorlessCardPool") { Cards = cards }));
        var (first, second) = (new SimPoolSource(pool: null), new SimPoolSource(pool: null));
        var spec = TwoSteps(Holds(first), Holds(second));
        var bound = HookBindings.Bound(spec);
        var program = Assert.Single(bound.Hooks);
        Assert.Null(program.Bound);
        Assert.Same(first, Assert.Single(ModelSpec.ValuesIn(program.Steps[0].When).OfType<HookPoolHolds>()).Cards);
        Assert.Same(second, Assert.Single(ModelSpec.ValuesIn(program.Steps[1].When).OfType<HookPoolHolds>()).Cards);
    }

    [Fact]
    public void AValueAPayoutSharesStaysItsOwnWhileItsCopiesAreBound()
    {
        // A payout's condition stays the object its step holds (ReadModel.PaidAmount); another step's copy of it is bound, and the payout still finds its step.
        var condition = OwnersAttack();
        var spec = TwoSteps(condition, OwnersAttack()) with { Payouts = new[] { new Payout(nameof(HookName.AfterCardPlayed), condition) } };
        var bound = HookBindings.Bound(spec);
        var program = Assert.Single(bound.Hooks);
        Assert.Same(condition, program.Steps[0].When);
        Assert.Same(condition, Assert.Single(bound.Payouts!).Condition);
        Assert.True(HookBindings.Alike(program.Steps[0].When, program.Steps[1].When));
    }
}
