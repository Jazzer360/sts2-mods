using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A read model matches two values by what they are, never by which objects they are (decision #778). The game's read models are read live, where one
/// object can stand in two places (a condition's ways, a binding's read); the simulator's tests load them from read-models.json, where every place holds
/// its own copy. A payout finding its command by its condition, and the steps on one condition logging one firing, decide the same either way.
/// </summary>
public class ReadModelLoadedMatchTests
{
    /// <summary>A condition holding ways (a HookWays: its list of ways is compared by reference by the records' own equality).</summary>
    private static HookValue WaysCondition() => new HookTest("AfterCardPlayed:0010", new HookWays(new[]
    {
        new HookWay(new HookFactValue(HookFact.PlayIsOwners), new HookConstant(1m)),
        new HookWay(new HookConstant(1m), new HookConstant(0m)),
    }));

    private static ModelSpec Loaded(ModelSpec spec) => Assert.Single(HookProgramJson.Read(HookProgramJson.Write(new[] { spec })));

    private static List<string> Matches(ModelSpec spec)
    {
        var matches = new List<string>();
        _ = new ReadModel(spec, matches);
        return matches;
    }

    private static SimCardPlay Played() => new(new SimCard("Played", SimCardType.Skill), Owner: Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false);

    private static SimState Run(ModelSpec spec)
    {
        var state = new SimState { You = new SimPlayer { Hp = 50 }, Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 40 } } };
        state.You.Powers = state.You.Powers.With(new PowerId(spec.Name), amount: 1);
        return Assert.Single(new ReadModel(spec).AfterCardPlayed(state, Who.You, Played()));
    }

    [Fact]
    public void TheStepsOnOneConditionLogOneFiringReadLiveOrLoaded()
    {
        // if (<ways>) { GainEnergy(1); GainStars(1) }: one condition, one object, live; two copies, loaded. One firing either way.
        var condition = WaysCondition();
        var live = new ModelSpec("TestOneConditionPower", ModelKind.Power, new[] { new HookProgram(HookName.AfterCardPlayed, new HookStep[]
        {
            new GainEnergyStep(new HookConstant(1m)) { When = condition },
            new GainStarsStep(new HookConstant(1m)) { When = condition },
        }) });
        var loaded = Loaded(live);
        Assert.False(ReferenceEquals(loaded.Hooks[0].Steps[0].When, loaded.Hooks[0].Steps[1].When));
        Assert.Equal(Matches(live), Matches(loaded));
        Assert.Contains("AfterCardPlayed GainStarsStep 1: the condition of 0", Matches(loaded));
        Assert.Equal(1, Run(live).Fired["TestOneConditionPower"]);
        Assert.Equal(1, Run(loaded).Fired["TestOneConditionPower"]);
    }

    [Fact]
    public void APayoutFindsItsCommandByItsConditionReadLiveOrLoaded()
    {
        // if (<ways>) GainBlock(6) as the turn ends, paid on that condition: the payout's amount is the command's 6, loaded too (not 1, as no command found).
        var condition = WaysCondition();
        var live = new ModelSpec("TestPaysBlockRelic", ModelKind.Relic, new[] { new HookProgram(HookName.BeforeSideTurnEnd, new HookStep[]
        {
            new GainBlockStep(new HookConstant(6m), new HookConstant((int)SimProps.Unpowered)) { When = condition },
        }) }) { Payouts = new[] { new Payout(nameof(HookName.BeforeSideTurnEnd), condition) } };
        var loaded = Loaded(live);
        Assert.False(ReferenceEquals(loaded.Payouts![0].Condition, loaded.Hooks[0].Steps[0].When));
        Assert.Contains("payout in BeforeSideTurnEnd: step 0's amount", Matches(live));
        Assert.Equal(Matches(live), Matches(loaded));
    }

    [Fact]
    public void TwoValuesAreAlikeByWhatTheyAre()
    {
        Assert.True(HookBindings.Alike(WaysCondition(), WaysCondition()));
        Assert.True(HookBindings.Alike(null, null));
        Assert.False(HookBindings.Alike(WaysCondition(), null));
        // The same test at another place in the code is another test (asked apart).
        Assert.False(HookBindings.Alike(WaysCondition(), new HookTest("AfterCardPlayed:0020", ((HookTest)WaysCondition()).Test)));
        // A read of a binding is alike to the value it reads, and to another read of it.
        var binding = new HookBinding("num", WaysCondition());
        var (read, again) = (new HookBound("num") { Binding = binding }, new HookBound("num") { Binding = binding });
        Assert.False(Equals(read, again));
        Assert.True(HookBindings.Alike(read, again));
        Assert.True(HookBindings.Alike(read, WaysCondition()));
    }
}
