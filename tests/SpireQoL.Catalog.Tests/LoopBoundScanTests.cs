using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Every read counter loop whose body can change its own bound (decision #756), on both branches: the game's for (int i = 0; i &lt; base.Amount; i++)
/// compares i with the bound each time round, so the loop reads it before each round (RepeatStep.BoundEachRound) unless the code kept it in a local first,
/// which is a reviewed reason here. The body changes the bound where it changes the power's own amount (a decrement, a removal, an amount set, its own class
/// applied to its owner), stores to the field the bound reads, or plays a card (whose play can change anything). A class of that shape a game update adds
/// is read each round, or fails here until its reason is reviewed.
/// </summary>
public class LoopBoundScanTests
{
    /// <summary>The loops whose body changes their bound and that work their rounds out once, each with why that's the code's.</summary>
    private static readonly Dictionary<string, string> WorkedOutOnce = new(StringComparer.Ordinal)
    {
        ["PoisonPower"] = "its bound kept in a local before the loop (int num2 = Math.Min(base.Amount, TriggerCount)): each tick's decrement doesn't change how many ticks there are",
        ["ImpaledPower"] = "a while loop that takes one arrow off the count it tests each round (DislodgeAllArrows: while (Arrows.Count > 0)): its body runs that count's times, worked out as it starts",
    };

    private static IEnumerable<(string Model, RepeatStep Loop)> Loops(IEnumerable<ModelSpec> specs)
    {
        foreach (var spec in specs.Where(spec => spec.Unread == null))
            foreach (var step in spec.Steps())
                if (step is RepeatStep loop)
                    yield return (spec.Name, loop);
    }

    /// <summary>Whether a step of the loop's body can change what its bound reads.</summary>
    private static bool ChangesItsBound(string model, RepeatStep loop)
    {
        var bound = ModelSpec.ValuesIn(loop.Times).ToList();
        var readsAmount = bound.Any(value => value is HookFactValue { Fact: HookFact.Amount });
        var fields = bound.OfType<HookField>().Select(field => field.Field).ToHashSet(StringComparer.Ordinal);
        var body = new ModelSpec(model, ModelKind.Power, new[] { new HookProgram(HookName.AfterSideTurnEnd, loop.Steps) }).Steps();
        return body.Any(step => step switch
        {
            AutoPlayFromHandStep or AutoPlayItselfStep or AutoPlayDrawnStep or AutoPlayFromDrawStep or AutoPlayLastPlayedStep => true,
            DecrementPowerStep or RemovePowerStep or SetAmountStep => readsAmount,
            ApplyPowerStep apply => readsAmount && apply.Power == model && apply.Target == HookTarget.Owner,
            StoreFieldStep store => fields.Contains(store.Field),
            DislodgeArrowStep dislodge => fields.Contains(dislodge.Arrows),
            _ => false,
        });
    }

    [Fact]
    public void EveryLoopWhoseBodyChangesItsBoundReadsItEachRoundOrIsReviewed()
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var path in new[] { BranchCode.BetaPath, BranchCode.MainPath })
        {
            if (!File.Exists(path)) continue;
            var branch = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path)));
            foreach (var (model, loop) in Loops(BranchCode.Of(path).Specs()))
            {
                if (!ChangesItsBound(model, loop)) continue;
                found.Add(model);
                if (loop.BoundEachRound) continue;
                if (!WorkedOutOnce.ContainsKey(model)) problems.Add($"{branch}: {model}'s loop changes its bound and works its rounds out once, with no reviewed reason");
            }
        }
        if (found.Count == 0) return; // no decompile here
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        // The scan sees the loops it's for: Stampede's and Simpleton's picks (a card played), read each round; and the reviewed ones are still there.
        Assert.Contains("StampedePower", found);
        Assert.Contains("SimpletonPower", found);
        foreach (var model in WorkedOutOnce.Keys) Assert.Contains(model, found);
    }

    [Fact]
    public void StampedesAndSimpletonsLoopsReadTheirAmountEachRound()
    {
        // Both branches: main's Stampede picks with another stream (Rng.Shuffle), the same pick; main has no Simpleton.
        foreach (var (path, name, attacksOnly, cheapest) in new[]
        {
            (BranchCode.BetaPath, "StampedePower", true, false), (BranchCode.BetaPath, "SimpletonPower", false, true), (BranchCode.MainPath, "StampedePower", true, false),
        })
        {
            if (!File.Exists(path)) continue;
            var spec = Assert.Single(BranchCode.Of(path).Specs(), spec => spec.Name == name);
            var program = Assert.Single(spec.Hooks);
            Assert.Equal(HookName.AfterAutoPostPlayPhaseEntered, program.Hook);
            var loop = Assert.IsType<RepeatStep>(Assert.Single(program.Steps));
            Assert.True(loop.BoundEachRound);
            Assert.Equal(new HookFactValue(HookFact.Amount), loop.Times);
            Assert.Equal(new HookFactValue(HookFact.EventIsOwners), Assert.IsType<HookTest>(loop.When).Test);
            // Its pick's null tests are the step's own: the play has no condition of its own.
            var pick = Assert.IsType<AutoPlayFromHandStep>(Assert.Single(loop.Steps));
            Assert.Null(pick.When);
            Assert.Equal((attacksOnly, cheapest), (pick.AttacksOnly, pick.Cheapest));
        }
    }
}
