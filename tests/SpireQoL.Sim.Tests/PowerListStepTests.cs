using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A creature added to or taken out of a list of another power's own data on a creature (decision #451: Covered's InterceptPower.AddCoveredCreature on its
/// applier's Intercept, that method's List.Add under its own !Contains test): the list is its count (the power's "Data.list.Count" state, which its own
/// code reads) and how many times it holds each creature, so the code's test of the list and a List.Remove are what the game's list does.
/// </summary>
public class PowerListStepTests
{
    private const string List = "Data.coveredCreatures";
    private static readonly HookCreature Owner = new(HookWho.Owner);
    private static readonly HookCreature Applier = new(HookWho.Applier);

    /// <summary>Its applier's list holds its owner (InterceptPower's coveredCreatures.Contains(base.Owner)).</summary>
    private static readonly HookFactValue Holds = new(HookFact.ListHolds) { Of = PowerId.Intercept.Name + "." + List, Creature = Applier, Other = Owner };

    /// <summary>A power adding its owner to its applier's Intercept's list as it lands (with the list's own test, or none) and taking them out as it goes.</summary>
    private static ReadModel Model(bool tested) => new(new ModelSpec("ListForTestsPower", ModelKind.Power, new[]
    {
        new HookProgram(HookName.AfterApplied, new HookStep[] { new PowerListStep(PowerId.Intercept.Name, Applier, List, Owner, Adds: true) { When = tested ? new HookNot(Holds) : null } }),
        new HookProgram(HookName.AfterRemoved, new HookStep[] { new PowerListStep(PowerId.Intercept.Name, Applier, List, Owner, Adds: false) }),
    }));

    /// <summary>You and a teammate, the power on the teammate applied by you.</summary>
    private static SimState Board()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } } };
        state.You.Hp = 50;
        state.Teammates.Add(new SimPlayer { Hp = 50 });
        var teammate = Who.Teammate(teammateIndex: 0);
        SimEngine.SetPowers(state, teammate, SimEngine.PowersOf(state, teammate).With(new PowerId("ListForTestsPower"), amount: 1, data: DataCreature.Of(Who.You)));
        return state;
    }

    private static int Count(SimState state) => SimEngine.FieldsOf(state, Who.You)[CoveredBoard.CoveredCount];
    private static int Held(SimState state) => SimEngine.FieldsOf(state, Who.You)[CoveredBoard.CoversKey(Who.Teammate(teammateIndex: 0))];

    [Fact]
    public void AnAddUnderTheListsOwnTestHoldsACreatureOnce()
    {
        // AddCoveredCreature: if (!coveredCreatures.Contains(c)) coveredCreatures.Add(c). Twice: once in the list.
        var model = Model(tested: true);
        var state = Board();
        model.AfterApplied(state, Who.Teammate(teammateIndex: 0), Who.You, amount: 1);
        model.AfterApplied(state, Who.Teammate(teammateIndex: 0), Who.You, amount: 1);
        Assert.Equal(1, Count(state));
        Assert.Equal(1, Held(state));
    }

    [Fact]
    public void AnAddWithNoTestHoldsItTwiceAndARemoveTakesOne()
    {
        // List.Add with no test of the list adds it again; List.Remove takes one of them out, the other still there.
        var model = Model(tested: false);
        var state = Board();
        model.AfterApplied(state, Who.Teammate(teammateIndex: 0), Who.You, amount: 1);
        model.AfterApplied(state, Who.Teammate(teammateIndex: 0), Who.You, amount: 1);
        Assert.Equal(2, Count(state));
        model.AfterRemoved(state, Who.Teammate(teammateIndex: 0), amount: 1, data: DataCreature.Of(Who.You));
        Assert.Equal(1, Count(state));
        Assert.Equal(1, Held(state));
    }

    [Fact]
    public void ARemoveOfACreatureItDoesntHoldDoesNothing()
    {
        var model = Model(tested: false);
        var state = Board();
        model.AfterRemoved(state, Who.Teammate(teammateIndex: 0), amount: 1, data: DataCreature.Of(Who.You));
        Assert.Equal(0, Count(state));
        Assert.Equal(0, Held(state));
    }
}
