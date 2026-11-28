using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Suck's Strength, as the enemy turn gives it: 300 generated fights, enemies with Suck (and some without) attacking with one to four hits, you and
/// sometimes a teammate with block, an Osty (who takes the HP past block with Die For You), Intangible or Buffer, some with a card of yours played
/// first (an attack on an enemy: not Suck's owner's attack). Each simulated, and every branch's enemies' Strength and HP, each player's and Osty's HP
/// and block, and the times Suck acted, written out. Recorded with the hand-written model (Cases/suck-parity.txt, SPIREQOL_RECORD_SUCK=path writes
/// it): read from its code (decision #422) it must give the same, but where a hit kills an Osty (OstyKilled, reviewed).
/// </summary>
public class SuckParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "suck-parity.txt");

    [Fact]
    public void TheEnemyTurnIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_SUCK") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var expected = File.ReadAllLines(ParityPath);
        Assert.Equal(expected.Length, actual.Count);
        var changed = new List<string>();
        for (var scenario = 0; scenario < actual.Count; scenario++)
        {
            var reviewed = OstyKilled.Contains(scenario);
            // A reviewed scenario: the same but for the enemies' Strength, which differs.
            var same = reviewed
                ? WithoutStrength(Distinct(actual[scenario])) == WithoutStrength(Distinct(expected[scenario])) && Distinct(actual[scenario]) != Distinct(expected[scenario])
                : Distinct(actual[scenario]) == Distinct(expected[scenario]);
            if (!same) changed.Add($"{expected[scenario]}\n  now: {actual[scenario]}{(reviewed ? " (reviewed: only its Strength differs)" : "")}");
        }
        Assert.True(changed.Count == 0, $"the outcomes changed in {changed.Count} of {actual.Count} scenarios:\n{string.Join("\n", changed.Take(20))}");
    }

    /// <summary>
    /// Scenarios reviewed (decision #422): a hit kills an Osty. His result is one of the attack's (AttackCommand.Results: Die For You's unblocked
    /// redirect, his owner's result beside it taken out), so Suck's code counts the hit; the hand-written model heard each result through
    /// AfterDamageReceived, which the game doesn't tell of a result that killed its receiver, and missed it. Read from its code, Suck gives its amount
    /// more for each such hit (SuckTests.AHitThatKillsOstyCounts): a fix. Held to differing.
    /// </summary>
    private static readonly HashSet<int> OstyKilled = new() { 66, 108, 151, 198, 202, 226, 227, 252, 277, 291, 299 };

    private static string WithoutStrength(string line) => System.Text.RegularExpressions.Regex.Replace(line, @" str -?\d+", "");

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where Suck acts, and where it doesn't: Strength gained in some, none in others, Osty in some.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("suck 1", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("suck 0", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("osty", StringComparison.Ordinal) && line.Contains("suck 1", StringComparison.Ordinal));
    }

    /// <summary>A line as compared: each outcome's branches as the distinct ends they have (branches that end the same may merge or not).</summary>
    private static string Distinct(string line) =>
        string.Join(" || ", line.Split(" || ").Select(part => string.Join(" | ", part.Split(" | ").Distinct().Order(StringComparer.Ordinal))));

    /// <summary>One generated fight: the enemy turn's branches, as text.</summary>
    private static string Outcome(int index)
    {
        var random = new Random(4200 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 4);
        for (var i = 0; i < enemies; i++)
        {
            var hits = Enumerable.Range(0, random.Next(0, 5)).Select(_ => random.Next(1, 11)).ToList();
            var enemy = new SimEnemy { Id = i, Name = $"E{i}", Hp = random.Next(5, 40), Hits = hits, Intent = hits.Select(hit => new IntentHit(Base: hit)).ToList(), IntendsToAttack = hits.Count > 0 };
            state.Enemies.Add(enemy);
            if (random.Next(4) != 0) SimEngine.SetPowers(state, i, enemy.Powers.With(PowerId.Suck, amount: random.Next(1, 5)));
            if (random.Next(4) == 0) SimEngine.SetPowers(state, i, enemy.Powers.With(PowerId.Strength, amount: random.Next(-2, 4)));
        }
        state.You.Hp = random.Next(20, 60);
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 3;
        state.You.Block = random.Next(3) == 0 ? 0 : random.Next(0, 14);
        if (random.Next(4) == 0) state.You.WithOsty(hp: random.Next(0, 12));
        if (random.Next(8) == 0) state.You.Powers = state.You.Powers.With(PowerId.Intangible, 1);
        else if (random.Next(8) == 0) state.You.Powers = state.You.Powers.With(PowerId.Buffer, 1);
        if (random.Next(3) == 0)
        {
            var teammate = new SimPlayer { Hp = random.Next(10, 40), MaxHp = 60, HandCount = 2, Energy = 2, Block = random.Next(0, 10) };
            if (random.Next(3) == 0) teammate.WithOsty(hp: random.Next(0, 10));
            state.Teammates.Add(teammate);
        }
        SimOutcome outcome;
        if (random.Next(3) == 0)
        {
            var play = new SimPlay { Name = "Played", IsAttack = true, Card = new SimCardPlay(new SimCard("Played", SimCardType.Attack) { Energy = 1 }, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false) };
            play.HitTarget = SimPlay.Target.Single;
            play.Hits = random.Next(1, 3);
            play.TargetId = random.Next(enemies);
            for (var i = 0; i < enemies; i++) play.HitDamage[i] = random.Next(1, 8);
            outcome = SimEngine.Run(state, play);
        }
        else outcome = SimEngine.Run(state);
        var text = new StringBuilder();
        if (state.You.OstyHp > 0 || state.Teammates.Any(teammate => teammate.OstyHp > 0)) text.Append("osty; ");
        var ends = outcome.Branches.Select(branch =>
        {
            var end = new StringBuilder();
            foreach (var enemy in state.Enemies)
                end.Append(branch.Enemy(enemy.Id) is { } after ? $"e{enemy.Id} {after.Hp} str {after.Powers[PowerId.Strength]}; " : $"e{enemy.Id} -; ");
            end.Append($"you {branch.You.Hp}/{branch.You.Block} osty {branch.You.OstyHp}; ");
            foreach (var teammate in branch.Teammates) end.Append($"mate {teammate.Hp}/{teammate.Block} osty {teammate.OstyHp}; ");
            end.Append($"suck {(branch.Fired.Has(PowerId.Suck.Name) ? 1 : 0)}");
            if (branch.Unmodelled != null) end.Append(" ?" + branch.Unmodelled);
            return end.ToString();
        });
        text.Append(string.Join(" | ", ends));
        return text.ToString();
    }
}
