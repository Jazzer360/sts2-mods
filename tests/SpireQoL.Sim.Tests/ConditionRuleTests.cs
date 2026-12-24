using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Conditions apart from effects (decision #190): an action is the effect its command has, and a condition guards it from outside
/// (WhenAction), asked by the engine on each branch as it runs. An action that carries what to do on a condition of its own (a kill
/// reward on the attack, Timber's kill attack inside its hit, a draw's count per play index) is the shape that rule replaced, so no
/// action holds a condition or other actions except the reviewed ones below, and the members it removed don't come back.
/// </summary>
public class ConditionRuleTests
{
    /// <summary>Action members that hold a condition or actions, each with why it isn't a condition fused into an effect.</summary>
    private static readonly Dictionary<string, string> Reviewed = new()
    {
        ["WhenAction.Condition"] = "the one guard: any condition, any effect",
        ["WhenAction.Then"] = "what it guards",
        ["AskAction.Condition"] = "a test the code stores before its first command, asked there",
        ["CardPlayAction.Body"] = "the card's play itself",
        ["CardPlayAction.OwnExhaust"] = "the card's own exhaust once its plays are over, where its result location is the exhaust pile (decision #915): no condition",
        ["PotionUseAction.Body"] = "the potion's use itself (decision #313)",
        ["TakeFromHandAction.EachCard"] = "a loop's other commands, once per card taken (Second Wind's block): no condition",
        ["TakeFromHandAction.UnfollowedExhaust"] = "the play's own exhaust of what acts when exhausted (Thrash's Attacks: decision #450), run in the take's place where the simulation doesn't hold your hand's cards: no condition of the game's",
        ["TakeFromHandAction.ActingWhenExhausted"] = "the play's own exhaust of what acts when exhausted (Drum of Battle), decided from the hand the take finds and given after its cards' reactions (decision #732): no condition of the game's",
        ["TakeFromHandAction.ThenDraws"] = "the same CardCmd.DiscardAndDraw's draws, run inside it between its discards and its Sly cards' plays (decision #579): no condition",
        ["FirstPlayOnly.Actions"] = "the test shorthand's totals and the first play's own (Swift's draw, the forged blade): a test of the play's index, still apart from a SimCondition (TRACKER 20)",
        ["FirstPlayOnly.LaterPlays"] = "a replay's later plays' own, where a test the board decides for the first play stands (decision #311: unknown, with the board's answer)",
        ["DrawnCardAction.Block"] = "Escape Plan's block on the drawn card's type: still fused with its draw (TRACKER 20, docs/CARD_PROGRAMS.md A5)",
    };

    [Fact]
    public void OnlyTheGuardHoldsAConditionOrActions()
    {
        var found = new List<string>();
        foreach (var kind in SimJson.ActionKinds)
            foreach (var property in kind.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                var type = property.PropertyType;
                var holds = typeof(SimCondition).IsAssignableFrom(type) || typeof(SimAction).IsAssignableFrom(type)
                            || type.IsGenericType && type.GetGenericArguments().Any(argument => typeof(SimAction).IsAssignableFrom(argument) || typeof(SimCondition).IsAssignableFrom(argument));
                if (holds) found.Add(kind.Name + "." + property.Name);
            }
        var unreviewed = found.Where(member => !Reviewed.ContainsKey(member)).ToList();
        Assert.True(unreviewed.Count == 0, "an action holding a condition or actions of its own (decision #190: guard it with a WhenAction):\n" + string.Join("\n", unreviewed));
        var stale = Reviewed.Keys.Where(member => !found.Contains(member)).ToList();
        Assert.True(stale.Count == 0, "reviewed, but no longer there:\n" + string.Join("\n", stale));
    }

    /// <summary>
    /// The members decisions #190 and #193 removed: a condition fused into an effect, a card-level switch standing for a step's condition, and
    /// the actions built from the board's counts then put in the program's order and guarded after the fact (PlayOrder, Guard).
    /// </summary>
    private static readonly Regex Removed = new(
        @"\b(KillRewards|KillReward|OnKillHitAll|HitEveryEnemy|GainsStarsOnKill|HitsAllOnKill|DrawsOnACondition|DrawsDependOnTarget|DrawCountsByPlay"
        + @"|PlayOrder|GuardedFromFacts|ArrangeWithSteps|LaterAttacks|TeammatesShivCards|UseCardPrograms)\b|\.OnKill\b|\bByPlay\s*=|PlayConditions\.Guard",
        RegexOptions.Compiled);

    /// <summary>
    /// What a play's facts count on the board before the play: whether an attack, a block, a power, a take, a draw or an HP cost happens at
    /// all. The adapter builds each action from its step (decision #193), its condition asked where the code asks it, so it never reads these.
    /// </summary>
    private static readonly Regex PresenceFromTheBoard = new(
        @"\b[Ff]acts\.(AttackHits|BlockGains|HitsOn|CanHit|ExhaustsOthers|TakenToHand|StarGains|LosesHp|HpLoss|EnemyDebuffs|EnemyTemporaryDebuffs|Channels|Discards|Transforms|TransformsCertain|LeavesHand|OwnDraws|Draws|TotalExhausts|OstyAttacks)\b",
        RegexOptions.Compiled);

    [Fact]
    public void TheAdapterNeverDecidesOnTheBoardWhetherAStepHappens()
    {
        var found = RepoFiles.Sources("mods/SpireQoL/Sim/Adapter")
            .SelectMany(file => file.Lines.Select((line, index) => (file.Path, Line: index + 1, Text: line)))
            .Where(line => !line.Text.TrimStart().StartsWith("//", StringComparison.Ordinal) && PresenceFromTheBoard.IsMatch(line.Text))
            .Select(line => $"{line.Path}:{line.Line}: {line.Text.Trim()}").ToList();
        Assert.True(found.Count == 0, "the adapter reading on the board whether a step happens (decision #193: build the step's action, its condition guards it):\n" + string.Join("\n", found));
    }

    [Fact]
    public void TheFusedMembersDontComeBack()
    {
        var found = RepoFiles.Sources("mods/SpireQoL").Concat(RepoFiles.Sources("tests"))
            .Where(file => !file.Path.EndsWith("ConditionRuleTests.cs", StringComparison.Ordinal))
            .SelectMany(file => file.Lines.Select((line, index) => (file.Path, Line: index + 1, Text: line)))
            .Where(line => Removed.IsMatch(line.Text))
            .Select(line => $"{line.Path}:{line.Line}: {line.Text.Trim()}").ToList();
        Assert.True(found.Count == 0, "a condition fused into an effect again (decision #190: a SimCondition guarding a WhenAction):\n" + string.Join("\n", found));
    }
}
