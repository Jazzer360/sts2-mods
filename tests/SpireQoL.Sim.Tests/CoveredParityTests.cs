using System.Text;
using Xunit;
using static SpireQoL.Sim.Tests.ScriptBuilder;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Covered (Intercept's power on the teammate it covers), as a fight gives it: 300 generated multiplayer fights, you and one to three teammates, some
/// covered already by you or by a teammate (a copy of Covered each, its coverer's Intercept counting each player it covers), enemies hitting each player,
/// some with an Intercept of yours played first on a teammate (once or twice, on one covered already or not). Each simulated, and every branch's
/// players' HP and block, Intercept, the players it counts and Covered written out. Recorded with the hand-written model (Cases/covered-parity.txt,
/// SPIREQOL_RECORD_COVERED=path writes it): read from its code (decision #451) it gave the same in every scenario. Recorded again with decision #454,
/// where 139 scenarios changed, each for one of two reasons the hand-written model had neither of: Covered's AfterRemoved is read (105: the coverer's
/// list of the players it covers empties as their Covered goes at the enemies' turn's end), and a player's death is told to AfterDeath (34: a coverer
/// killed in the enemies' turn takes their Covered off, so the players they covered take the hits after it).
/// </summary>
public class CoveredParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "covered-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_COVERED") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var expected = File.ReadAllLines(ParityPath);
        Assert.Equal(expected.Length, actual.Count);
        var changed = new List<string>();
        for (var scenario = 0; scenario < actual.Count; scenario++)
            if (Distinct(actual[scenario]) != Distinct(expected[scenario])) changed.Add($"{expected[scenario]}\n  now: {actual[scenario]}");
        Assert.True(changed.Count == 0, $"the outcomes changed in {changed.Count} of {actual.Count} scenarios:\n{string.Join("\n", changed.Take(20))}");
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where Covered acts: a covered player hit for nothing, an Intercept given by an application, a second one counted once.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("played", StringComparison.Ordinal) && line.Contains("intercept 1 counts 1", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("counts 2", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("covered 2", StringComparison.Ordinal));
    }

    /// <summary>A line as compared: each outcome's branches as the distinct ends they have (branches that end the same may merge or not).</summary>
    private static string Distinct(string line) =>
        string.Join(" || ", line.Split(" || ").Select(part => string.Join(" | ", part.Split(" | ").Distinct().Order(StringComparer.Ordinal))));

    /// <summary>
    /// <paramref name="coverer"/> covers <paramref name="covered"/> (an Intercept played on them before the board was read), as the read model holds it
    /// (CoveredBoard: a copy of Covered with its applier, the coverer's Intercept's list). The recording was made with the hand-written model's form: the
    /// coverers a bit each in Covered's Data, beside the same Intercept and count.
    /// </summary>
    private static void Cover(SimState state, int covered, int coverer) => CoveredBoard.Cover(state, covered, coverer);

    /// <summary>One generated fight: the enemy turn's branches, as text.</summary>
    private static string Outcome(int index)
    {
        var random = new Random(7200 + index);
        var state = new SimState { TurnNumber = 1 };
        state.You.Hp = random.Next(4, 40);
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 3;
        state.You.Block = random.Next(3) == 0 ? 0 : random.Next(0, 10);
        var teammates = random.Next(1, 4);
        for (var i = 0; i < teammates; i++)
            state.Teammates.Add(new SimPlayer { Hp = random.Next(4, 40), MaxHp = 60, HandCount = 2, Energy = 2, Block = random.Next(3) == 0 ? 0 : random.Next(0, 8) });
        var players = new[] { Who.You }.Concat(Enumerable.Range(0, teammates).Select(teammate => Who.Teammate(teammate))).ToList();
        var enemies = random.Next(1, 3);
        for (var i = 0; i < enemies; i++)
        {
            var hits = Enumerable.Range(0, random.Next(0, 3)).Select(_ => random.Next(1, 9)).ToList();
            var enemy = new SimEnemy { Id = i, Name = $"E{i}", Hp = 40, Hits = hits, Intent = hits.Select(hit => new IntentHit(Base: hit)).ToList(), IntendsToAttack = hits.Count > 0 };
            for (var teammate = 0; teammate < teammates; teammate++) enemy.TeammateHits.Add(random.Next(3) == 0 ? new() : hits.ToList());
            state.Enemies.Add(enemy);
        }
        // Covers before the board is read: a teammate covered by another player, sometimes by two.
        foreach (var covered in players.Skip(1))
            for (var cover = random.Next(0, 3); cover > 0; cover--)
                if (random.Next(3) != 0 && players.Where(player => player != covered).ToList() is var others) Cover(state, covered, others[random.Next(others.Count)]);
        var text = new StringBuilder();
        SimOutcome outcome;
        if (random.Next(3) != 0)
        {
            // Your Intercept on a teammate: Covered on them, applied by you (once, or twice: Burst).
            var target = Who.Teammate(random.Next(teammates));
            var plays = random.Next(4) == 0 ? 2 : 1;
            text.Append($"played on {target} x{plays}; ");
            var play = Play(Card("Intercept", SimCardType.Skill), target, plays: plays,
                new ApplyPowerAction(PowerId.Covered, Amount: 1) { To = ApplyPowerAction.Where.Creature, Creature = target });
            // As the play leaves it, before the enemies' turn (whose end takes Covered and Intercept off).
            SimEngine.RunScriptTo(state.Clone(), play, out var afterPlay, out _);
            text.Append("after the play: " + string.Join(" | ", afterPlay.Select(branch => Players(branch, players))) + " || ");
            outcome = SimEngine.Run(state, play);
        }
        else outcome = SimEngine.Run(state);
        text.Append(string.Join(" | ", outcome.Branches.Select(branch => Players(branch, players))));
        return text.ToString();
    }

    /// <summary>Each player's HP and block, Intercept, the players it counts and Covered, and why the branch is unknown where it is.</summary>
    private static string Players(SimState branch, IReadOnlyList<int> players)
    {
        var end = new StringBuilder();
        foreach (var player in players)
            end.Append(branch.Player(player) is { } after
                ? $"p{player} {after.Hp}/{after.Block} intercept {after.Powers[PowerId.Intercept]} counts {after.Fields[CoveredBoard.CoveredCount]} covered {after.Powers[PowerId.Covered]}; "
                : $"p{player} -; ");
        if (branch.Unmodelled != null) end.Append(" ?" + branch.Unmodelled);
        return end.ToString();
    }
}
