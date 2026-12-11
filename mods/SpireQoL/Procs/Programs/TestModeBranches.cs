namespace SpireQoL.Procs.Programs;

/// <summary>
/// The game's test-mode branches (decision #574): code that tests <c>TestMode.IsOn</c> (or <c>IsOff</c>) does one thing in the game's own tests and another
/// in a fight. Where both ways make the same game commands on the same creatures, and only how a fight shows them differs (Rolling Boulder: in a fight
/// each creature's hit is a callback of the boulder's scene node, made for the creatures the test way hits at once), the test way is read as what the
/// code does and the other dropped. Anywhere else the branch is left as the code has it (its test unknown where a step depends on it).
/// </summary>
internal static class TestModeBranches
{
    /// <summary>What reading a method's test-mode branches gave: its steps, and the verdict (null where its steps test nothing of test mode).</summary>
    internal sealed record Reading(List<ProgramStep> Steps, string? Verdict);

    /// <summary>Whether a test says the game is in test mode when it holds (TestMode.IsOn: true; TestMode.IsOff: false); null for any other test.</summary>
    internal static bool? TestModeWhenHolds(ProgramValue test) =>
        test is QueryValue { Of: null, Arguments.Count: 0, Type: var type, Name: var name } && type.EndsWith("TestMode", StringComparison.Ordinal)
            ? name switch { "IsOn" or "get_IsOn" => true, "IsOff" or "get_IsOff" => false, _ => null }
            : null;

    /// <summary>
    /// Whether a condition can hold outside the game's test mode (decision #775): false for a way only test mode takes (Large Capsule's Strike for the test
    /// character, Scroll Boxes' pool for it), which no player's game reaches; true for a condition that tests nothing of test mode.
    /// </summary>
    internal static bool CanHoldOutsideTestMode(ProgramCondition condition) => !condition.Answered(Answer(testMode: false)).IsNever;

    /// <summary>A test's answer with the game in test mode (<paramref name="testMode"/>) or not; null for a test that isn't of it.</summary>
    private static Func<ProgramValue, bool?> Answer(bool testMode) => test => TestModeWhenHolds(test) is { } on ? on == testMode : null;

    private static bool Tests(ProgramCondition? condition) => condition != null && condition.Literals.Any(literal => TestModeWhenHolds(literal.Test) != null);

    private static bool TestsInside(ProgramStep step) => Tests(step.Condition)
        || step is LoopStep loop && loop.Body.Any(TestsInside)
        || step is UnknownStep { Callback: { } callback } unknown && (Tests(unknown.CallbackCondition) || callback.Any(TestsInside));

    /// <summary>The step with its condition answered for one way (test mode or not).</summary>
    private static ProgramStep On(ProgramStep step, bool testMode) =>
        step.Condition == null ? step : step with { Condition = Simplest(step.Condition.Answered(Answer(testMode))) };

    private static ProgramCondition? Simplest(ProgramCondition condition) => condition.IsAlways ? null : condition;

    /// <summary>Which way a step runs on: test mode only (true), a fight only (false), either (null); never on neither (a step no way reaches isn't read).</summary>
    private static bool? WayOf(ProgramCondition? condition)
    {
        if (!Tests(condition)) return null;
        var onTest = !condition!.Answered(Answer(testMode: true)).IsNever;
        var inAFight = !condition.Answered(Answer(testMode: false)).IsNever;
        return onTest && !inAFight ? true : inAFight && !onTest ? false : null;
    }

    /// <summary>
    /// A method's steps with its test-mode branch read (the test way, where the two ways do the same), and the verdict: "same: ..." where they do,
    /// "differ: ..." where they don't (the steps as the code has them), null where nothing of it tests test mode.
    /// </summary>
    internal static Reading Read(List<ProgramStep> steps)
    {
        if (!steps.Any(TestsInside)) return new Reading(steps, null);
        var testWay = new List<ProgramStep>();
        var fightWay = new List<ProgramStep>();
        foreach (var step in steps)
        {
            // A callback left over, made on a fight's way only: what it runs is the fight's (its own condition, if any, is where it's left over).
            if (step is UnknownStep { Callback: { } callback } leftOver && WayOf(leftOver.CallbackCondition) == false)
            {
                if (callback.Any(TestsInside)) return new Reading(steps, "differ: a test of test mode inside a callback");
                var made = leftOver.CallbackCondition!.Answered(Answer(testMode: false));
                fightWay.AddRange(callback.Select(inner => (ProgramStep)new Shown(inner with { Condition = Simplest(inner.Condition == null ? made : made.And(inner.Condition)) }, leftOver.Shown)));
                continue;
            }
            if (step is LoopStep loop && loop.Body.Any(TestsInside)) return new Reading(steps, "differ: a test of test mode inside a loop");
            if (step is UnknownStep { Callback: { } } && TestsInside(step)) return new Reading(steps, "differ: a callback made on a way the test of test mode doesn't decide");
            switch (WayOf(step.Condition))
            {
                case true: testWay.Add(On(step, testMode: true)); break;
                case false: fightWay.Add(On(step, testMode: false)); break;
                default:
                    if (Tests(step.Condition)) return new Reading(steps, "differ: a step on a test of test mode it runs on either way of");
                    break;
            }
        }
        if (testWay.Count == 0 && fightWay.Count == 0) return new Reading(steps, "same: nothing either way does is read");
        if (testWay.Count != fightWay.Count) return new Reading(steps, $"differ: {testWay.Count} step(s) in test mode, {fightWay.Count} in a fight");
        for (var i = 0; i < testWay.Count; i++)
            if (Differs(testWay[i], fightWay[i]) is { } why) return new Reading(steps, $"differ: {why}");
        // The two ways do the same: the test way, with its test answered; the fight's way (and its callback) dropped.
        var read = new List<ProgramStep>();
        foreach (var step in steps)
        {
            if (step is UnknownStep { Callback: { } } leftOver && WayOf(leftOver.CallbackCondition) == false) continue;
            switch (WayOf(step.Condition))
            {
                case true: read.Add(On(step, testMode: true) with { FromTestMode = true }); break;
                case false: break;
                default: read.Add(step); break;
            }
        }
        return new Reading(read, $"same: {string.Join(", ", testWay.Select(step => step is CommandStep command ? command.Command.FullName : step.GetType().Name))} either way");
    }

    /// <summary>A step a scene node's callback runs, with the values the code handed that node (what its creature parameter stands for).</summary>
    private sealed record Shown(ProgramStep Step, IReadOnlyList<ProgramValue> Given) : ProgramStep(Step.Offset);

    /// <summary>Why the test way's step and the fight's differ in what they do; null where they do the same.</summary>
    private static string? Differs(ProgramStep test, ProgramStep fight)
    {
        var given = fight is Shown shown ? shown.Given : Array.Empty<ProgramValue>();
        if (fight is Shown inner) fight = inner.Step;
        if (test.GetType() != fight.GetType()) return $"{test.GetType().Name} in test mode, {fight.GetType().Name} in a fight";
        if (test.Condition?.ToString() != fight.Condition?.ToString()) return $"on {test.Condition?.ToString() ?? "every way"} in test mode, {fight.Condition?.ToString() ?? "every way"} in a fight";
        if (test is not CommandStep testCommand || fight is not CommandStep fightCommand)
            return test.ToString() == fight.ToString() ? null : $"{test} in test mode, {fight} in a fight";
        if (testCommand.Command.FullName != fightCommand.Command.FullName) return $"{testCommand.Command.FullName} in test mode, {fightCommand.Command.FullName} in a fight";
        if (testCommand.Values.Count != fightCommand.Values.Count || testCommand.Builder.Count != fightCommand.Builder.Count) return $"{testCommand.Command.FullName}'s arguments";
        for (var i = 0; i < testCommand.Values.Count; i++)
        {
            var (testValue, fightValue) = (testCommand.Values[i], fightCommand.Values[i]);
            if (testValue.ToString() == fightValue.ToString()) continue;
            // The same creatures: the fight's is each creature a scene node calls back with (its callback's parameter), the node made for the test way's.
            if (fightValue.Parts().Any(part => part is ParameterValue) && given.Any(value => value.ToString() == testValue.ToString())) continue;
            return $"{testCommand.Command.FullName}'s argument {i + 1}: {testValue} in test mode, {fightValue} in a fight";
        }
        return null;
    }
}
