using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Phantom Blades as a fight gives it: 300 generated fights, Phantom Blades on you at one to three, on a teammate, or on no one, sometimes a teammate, a
/// play or two before (your Shiv, your Strike, a teammate's Shiv), then the last: your Shiv, your Shiv of two hits, your Shiv played twice, your Shiv
/// auto-played, your Strike, a teammate's Shiv. Each branch's enemy after the last play and what you take as the turn ends are written out (its damage
/// on your first Shiv each turn is all it does in a fight: it has no tab). Recorded with the hand-written model (Cases/phantom-blades-parity.txt,
/// SPIREQOL_RECORD_PHANTOM_BLADES=path writes it); read from its code (decision #492), the same in every scenario.
/// </summary>
public class PhantomBladesParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "phantom-blades-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_PHANTOM_BLADES") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var expected = File.ReadAllLines(ParityPath);
        Assert.Equal(expected.Length, actual.Count);
        var changed = new List<string>();
        for (var scenario = 0; scenario < actual.Count; scenario++)
            if (actual[scenario] != expected[scenario]) changed.Add($"{expected[scenario]}\n  now: {actual[scenario]}");
        Assert.True(changed.Count == 0, $"the outcomes changed in {changed.Count} of {actual.Count} scenarios:\n{string.Join("\n", changed.Take(8))}");
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where Phantom Blades acts: on your first Shiv this turn (more damage), not on a later one, not on a Strike, not on
        // a teammate's Shiv.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.StartsWith("on you 3", StringComparison.Ordinal) && line.Contains(":  then Your Shiv:", StringComparison.Ordinal) && line.Contains("enemy 191", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("on you", StringComparison.Ordinal) && line.Contains(": Your Shiv then Your Shiv:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("on you", StringComparison.Ordinal) && line.Contains("then Your Shiv twice:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("on you", StringComparison.Ordinal) && line.Contains("then Your auto-played Shiv:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("on the teammate", StringComparison.Ordinal) && line.Contains("then Teammate's Shiv:", StringComparison.Ordinal));
    }

    /// <summary>A card played from its owner's hand: a Shiv (of one hit or two), a Strike, played twice or auto-played.</summary>
    private static SimPlay FromHand(string name, int owner, bool shiv, int hits = 1, int plays = 1, bool autoPlay = false)
    {
        var play = new SimPlay { Name = name, TargetId = 0, HandCard = 1, HandDelta = owner == Who.You && !autoPlay ? -1 : 0, IsAttack = true, Plays = plays, AutoPlay = autoPlay };
        var card = new SimCard(name, SimCardType.Attack) { Energy = shiv ? 0 : 1, Tags = shiv ? new() { SimCardTag.Shiv } : new() { SimCardTag.Strike } };
        play.Card = new SimCardPlay(card, owner, Target: 0, PlayIndex: 0, PlayCount: plays, AutoPlay: autoPlay);
        play.Body.Add(new AttackAction(Hits: hits, SimPlay.Target.Single, new DamageSpec(Base: shiv ? 4 : 6, SimProps.Move)));
        return play;
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(8800 + index);
        var state = new SimState { TurnNumber = 2 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 198, Hits = new List<int> { 9 }, Intent = new() { new(Base: 9) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.HandCount = 6;
        var teammate = random.Next(3) != 0;
        if (teammate) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        var holder = random.Next(teammate ? 3 : 2);
        var amount = random.Next(1, 4);
        if (holder == 1) state.You.Powers = state.You.Powers.With(PowerId.PhantomBlades, amount);
        if (holder == 2) state.Teammates[0].Powers = state.Teammates[0].Powers.With(PowerId.PhantomBlades, amount);
        SimPlay Before() => random.Next(teammate ? 3 : 2) switch
        {
            0 => FromHand("Your Shiv", Who.You, shiv: true),
            1 => FromHand("Your Strike", Who.You, shiv: false),
            _ => FromHand("Teammate's Shiv", Who.Teammate(teammateIndex: 0), shiv: true),
        };
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Before()).ToList();
        var last = random.Next(teammate ? 6 : 5) switch
        {
            0 => FromHand("Your Shiv", Who.You, shiv: true),
            1 => FromHand("Your Shiv of two hits", Who.You, shiv: true, hits: 2),
            2 => FromHand("Your Shiv twice", Who.You, shiv: true, plays: 2),
            3 => FromHand("Your auto-played Shiv", Who.You, shiv: true, autoPlay: true),
            4 => FromHand("Your Strike", Who.You, shiv: false),
            _ => FromHand("Teammate's Shiv", Who.Teammate(teammateIndex: 0), shiv: true),
        };
        var on = holder switch { 1 => $"on you {amount}", 2 => $"on the teammate {amount}", _ => "on no one" };
        return (state, on + (teammate ? " teammate" : ""), before, last);
    }

    /// <summary>One generated fight: the plays, each branch's enemy after the last, and what you take, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, on, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder($"{on}: " + string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played) text.Append($"enemy {branch.Enemies[0].Hp} share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}; ");
        text.Append("| ");
        var outcome = SimEngine.Run(state, last);
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
