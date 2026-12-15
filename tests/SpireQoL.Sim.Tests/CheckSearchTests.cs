using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The play check's searches run on workers, never on the game's thread (decision #881): the play alone as it went (the after-play check) and the end of the
/// turn from the board it left (the lethal and preview checks) are SimJobs started as the play is first checked (ProcAudit.CheckSearches), the play waiting
/// for them as it waits for its prediction's. The play alone searched as a job (SimSearch.PlayOnly) is what the check searched inline before
/// (SimEngine.ApplyPlayTo), and the mod's code outside the simulator searches inline only where a reviewed reason says why.
/// </summary>
public class CheckSearchTests
{
    /// <summary>Each branch as the check compares it: its state's key, its share of the rolls, and what it didn't follow, in key order.</summary>
    private static List<(long Key, double Weight, string? Unmodelled)> Branches(IEnumerable<SimState> branches) =>
        branches.Select(branch => (branch.Key(), branch.Weight, branch.Unmodelled)).OrderBy(branch => branch.Item1).ToList();

    private static SimOutcome Searched(SimState start, SimPlay play)
    {
        var job = SimJob.Start(SimSearch.PlayOnly(start, play), "check search test");
        // Up to a minute, as the other tests' waits on a search: the searches queue behind the other tests' on the shared workers; a hang still fails.
        Assert.True(job.Ready.Wait(TimeSpan.FromMinutes(1)), "the search never finished");
        return job.Latest!;
    }

    [Fact]
    public void ThePlayAloneOnAWorkerIsWhatTheCheckSearchedInline()
    {
        // A hit at a random enemy among two: a branch per enemy, the same on the worker as inline.
        var start = new SimState();
        start.Enemies.Add(new SimEnemy { Id = 0, Name = "E", Hp = 20, Hits = new() { 5 } });
        start.Enemies.Add(new SimEnemy { Id = 1, Name = "F", Hp = 12, Hits = new() { 3 } });
        var play = new SimPlay { HitTarget = SimPlay.Target.Random, TargetId = Who.None, Hits = 1, HitDamage = { [0] = 6, [1] = 6 } };
        SimEngine.ApplyPlayTo(start, play, out var inline, out var truncated);
        var searched = Searched(start, play);
        Assert.False(truncated);
        Assert.False(searched.Truncated);
        Assert.Equal(2, inline.Count);
        Assert.Equal(Branches(inline), Branches(searched.Branches));
    }

    [Fact]
    public void TheDevilsHeldPlayOnAWorkerIsWhatTheCheckSearchedInline()
    {
        // The play decision #880 named: The Devil's dev review play held to the seven cards the game played (4,475 steps, about half a second on the game's
        // thread in Release). On a worker it gives the branches the frame's search gave.
        var (state, play) = SimPerformanceTests.CapCase("the-devil-work-cap.json");
        var made = new[] { "StrikeFool", "KiWhip", "WahBlast", "ChoBarbs", "KiRest", "RainShot", "Jest" }.Select(name =>
        {
            var card = state.You.Draw!.Rest.First(group => group.Card.Key.StartsWith(name + "+", StringComparison.Ordinal)).Card;
            var aimed = card.FromPile!.Plays.FirstOrDefault(cardPlay => cardPlay.TargetId >= 0);
            return new SimMadeAutoPlay(HandId: 0, new[] { card.Key }, aimed?.TargetId ?? Who.None);
        }).ToList();
        var held = state.WithMadeAutoPlays(made);
        SimEngine.ApplyPlayTo(held, play, out var inline, out var truncated);
        var searched = Searched(held, play);
        Assert.False(truncated);
        Assert.False(searched.Truncated);
        Assert.NotEmpty(inline);
        Assert.All(searched.Branches, branch => Assert.Null(branch.Unmodelled));
        Assert.Equal(Branches(inline), Branches(searched.Branches));
    }

    /// <summary>
    /// The mod's code outside the simulator that searches on the thread it runs on (SimEngine.ApplyPlayTo, RunScriptTo, Run, Project, a SimSearch's
    /// SearchAll), by its type and member, with why it's left there: everything else hands its searches to a SimJob (decisions #107, #881).
    /// </summary>
    private static readonly Dictionary<string, string> Reviewed = new(StringComparer.Ordinal)
    {
        ["SimInputs.HandChangesThePlay"] = "the play check in multiplayer with Count teammates' hands off, only for a play with issues: the play alone, from your board with and without their hands; to move to the play's searches (TRACKER)",
        ["ProcAudit.CheckPotion"] = "a potion's use as you picked, checked as its action finishes, inside the game's callback; to move to a search the potion waits for (TRACKER)",
        ["ProcAudit.BaselineHasIt"] = "the end of turn without the play, only where a simulator tab's power set off with no tab; to move to the play's searches (TRACKER)",
        ["PotionTabsFeature.WorkedOut"] = "a potion drunk before its tag's search was over: that search worked out once, for the check; to move to a search the potion waits for (TRACKER)",
    };

    private static readonly Regex Searching = new(@"^(SimEngine\.(ApplyPlayTo|RunScriptTo|Run|Project)|.*\.SearchAll)$", RegexOptions.CultureInvariant);

    [Fact]
    public void TheModSearchesOnItsOwnThreadOnlyWhereReviewed()
    {
        var root = RepoFiles.Root();
        var mod = Path.Combine(root, "mods", "SpireQoL");
        var simulator = Path.Combine(mod, "Sim") + Path.DirectorySeparatorChar;
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(mod, "*.cs", SearchOption.AllDirectories))
        {
            if (file.StartsWith(simulator, StringComparison.Ordinal) || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file));
            foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (call.Expression is not MemberAccessExpressionSyntax member || !Searching.IsMatch(member.ToString())) continue;
                var owner = call.Ancestors().OfType<BaseTypeDeclarationSyntax>().First().Identifier.Text;
                var inside = call.Ancestors().OfType<MemberDeclarationSyntax>().First(declaration => declaration is not BaseTypeDeclarationSyntax) switch
                {
                    MethodDeclarationSyntax method => method.Identifier.Text,
                    PropertyDeclarationSyntax property => property.Identifier.Text,
                    var other => other.Kind().ToString(),
                };
                found.Add($"{owner}.{inside}");
            }
        }
        // Both ways: a new search on the mod's thread is reviewed here, and one moved to a worker leaves the list.
        Assert.Equal(Reviewed.Keys.OrderBy(reviewed => reviewed, StringComparer.Ordinal), found);
    }
}
