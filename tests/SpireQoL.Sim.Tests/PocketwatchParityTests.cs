using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Pocketwatch as a fight gives it: 300 generated fights, you with Pocketwatch (its limit 3) at none to four cards played this turn, sometimes a
/// teammate, sometimes Stampede with a Strike in hand (a card it auto-plays as your turn ends, which Pocketwatch counts), sometimes an enemy a Strike
/// kills, a play or two before (your Strike, your Defend, a teammate's Strike), then the last (your Strike, your Defend, a Strike played twice, an
/// auto-played Strike, a teammate's Strike). Its tabs by the rules the game shows them by (CardTabs), each branch's count after the last play, and
/// what you take as the turn ends, are written out. Recorded with the hand-written model (Cases/pocketwatch-parity.txt,
/// SPIREQOL_RECORD_POCKETWATCH=path writes it). Read from its code (decision #484), its tab is judged on the turn's outcome (decision #483): the same
/// in every scenario but the reviewed ones (Reviewed), where only the tab differs.
/// </summary>
public class PocketwatchParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "pocketwatch-parity.txt");

    /// <summary>
    /// Why the tab of a scenario changed on purpose, from its board (decision #484), or null: the play wins the fight (no next turn, so nothing to give up,
    /// where the hand-written model's tab fired on the play that took the count past its limit); or Stampede plays your Strike as your turn ends, which
    /// counts too (the owner's example: a card within the limit whose turn ends past it is crossed, and one that passes it where ending now passes it
    /// anyway isn't).
    /// </summary>
    private static string? Reviewed(string line) =>
        line.Contains(" lethal:", StringComparison.Ordinal) ? "the play wins the fight: no next turn comes, so no draws are given up"
        : line.Contains(" Stampede", StringComparison.Ordinal) ? "Stampede's Strike played as your turn ends counts toward the limit: judged on the turn's outcome"
        : null;

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_POCKETWATCH") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var reviewed = TurnOutcomeParity.Hold(actual, ParityPath, Reviewed);
        // Each reviewed change is one of its two kinds, and both happen.
        Assert.Contains(reviewed, difference => difference.Why.StartsWith("the play wins", StringComparison.Ordinal) && !difference.Now.Contains("proc:", StringComparison.Ordinal));
        Assert.Contains(reviewed, difference => difference.Why.StartsWith("Stampede", StringComparison.Ordinal) && difference.Now.Contains("proc:Pocketwatch crossed", StringComparison.Ordinal));
        Assert.Contains(reviewed, difference => difference.Why.StartsWith("Stampede", StringComparison.Ordinal) && !difference.Now.Contains("proc:", StringComparison.Ordinal));
    }

    [Fact]
    public void ACardWithinTheLimitIsCrossedWhereTheTurnsEndPassesIt()
    {
        // The owner's example (2026-12-02): two cards played, Stampede to play a third as your turn ends. Ending now keeps the draws (3 played); a third
        // card now leaves the turn at 4, past the limit, though the play itself doesn't pass it.
        var state = new SimState { TurnNumber = 2 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 80, Hits = new List<int> { 9 }, Intent = new() { new(Base: 9) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.HandCount = 4;
        Counted(state, count: 2);
        state.You.Stampede = 1;
        var auto = FromHand("Stampede's Strike", Who.You, attack: true);
        auto.HandCard = 11;
        state.You.AutoHand = new() { new SimHandCard { Id = 11, Name = "Strike", IsAttack = true, Cost = 1, Plays = { auto } } };
        var tabs = new CardTabs { Chances = true };
        var play = FromHand("Your Defend", Who.You, attack: false);
        tabs.Add(new[] { new TabSource(RelicId.Pocketwatch.Name, RelicId.Pocketwatch.Name, Who.You, OutcomePass: 1, Shows: TabRowsFile.ShowsOf(RelicId.Pocketwatch.Name)) },
            state, SimEngine.Run(state), new[] { SimEngine.Run(state, play) });
        Assert.True(tabs.Tabs.TryGetValue("proc:" + RelicId.Pocketwatch.Name, out var tab) && tab.Crossed && tab.Chance == null);
        // The play itself stays within it.
        SimEngine.RunScriptTo(state, SimScript.Of(play), out var played, out _);
        Assert.Equal(3, CountOf(Assert.Single(played)));
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where Pocketwatch acts: its tab on the play that takes the count past its limit, none on one within it.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.StartsWith("count 3:", StringComparison.Ordinal) && line.Contains("then Your Strike:", StringComparison.Ordinal)
            && line.Contains("proc:" + RelicId.Pocketwatch.Name, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("count 1", StringComparison.Ordinal) && line.Contains("then Your Strike:", StringComparison.Ordinal)
            && !line.Contains("proc:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("Stampede", StringComparison.Ordinal) && line.StartsWith("count 2", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("lethal", StringComparison.Ordinal) && line.StartsWith("count 3", StringComparison.Ordinal));
    }

    /// <summary>A Strike or a Defend played from its owner's hand (or auto-played, or twice).</summary>
    private static SimPlay FromHand(string name, int owner, bool attack, int plays = 1, bool autoPlay = false)
    {
        var target = attack ? 0 : Who.None;
        var play = new SimPlay
        {
            Name = name, TargetId = target, HandCard = 1, HandDelta = owner == Who.You ? -1 : 0, IsAttack = attack, Plays = plays, AutoPlay = autoPlay,
        };
        play.Card = new SimCardPlay(new SimCard(name, attack ? SimCardType.Attack : SimCardType.Skill) { Energy = 1 }, owner, Target: target, PlayIndex: 0, PlayCount: plays,
            AutoPlay: autoPlay);
        if (attack) play.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6, SimProps.Move)));
        else play.Body.Add(new GainBlockAction(Times: 1, Base: 5, SimProps.Move));
        return play;
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(8500 + index);
        var state = new SimState { TurnNumber = random.Next(1, 4) };
        var lethal = random.Next(5) == 0;
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = lethal ? 5 : 80, Hits = new List<int> { 9 }, Intent = new() { new(Base: 9) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 6;
        var count = random.Next(0, 5);
        Counted(state, count);
        var teammates = random.Next(3) == 0 ? 1 : 0;
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        var stampede = random.Next(3) == 0;
        if (stampede)
        {
            state.You.Stampede = 1;
            var auto = FromHand("Stampede's Strike", Who.You, attack: true);
            auto.HandCard = 11;
            state.You.AutoHand = new() { new SimHandCard { Id = 11, Name = "Strike", IsAttack = true, Cost = 1, Plays = { auto } } };
        }
        SimPlay Before() => random.Next(teammates > 0 ? 3 : 2) switch
        {
            0 => FromHand("Your Strike", Who.You, attack: true),
            1 => FromHand("Your Defend", Who.You, attack: false),
            _ => FromHand("Teammate's Strike", Who.Teammate(teammateIndex: 0), attack: true),
        };
        // Before the last: none at a board a Strike kills (PlayedBoard.After holds one board), and none that passes the limit.
        var before = lethal ? new List<SimPlay>() : Enumerable.Range(0, random.Next(0, 3)).Select(_ => Before()).ToList();
        var last = random.Next(teammates > 0 ? 5 : 4) switch
        {
            0 => FromHand("Your Strike", Who.You, attack: true),
            1 => FromHand("Your Defend", Who.You, attack: false),
            2 => FromHand("Your Strike twice", Who.You, attack: true, plays: 2),
            3 => FromHand("Your auto-played Strike", Who.You, attack: true, autoPlay: true),
            _ => FromHand("Teammate's Strike", Who.Teammate(teammateIndex: 0), attack: true),
        };
        return (state, $"count {count}{(teammates > 0 ? " teammate" : "")}{(stampede ? " Stampede" : "")}{(lethal ? " lethal" : "")}", before, last);
    }

    /// <summary>Pocketwatch on you with <paramref name="count"/> cards played this turn, as the adapter reads it: its own count (_cardsPlayedThisTurn).</summary>
    private static void Counted(SimState state, int count)
    {
        state.You.Relics = state.You.Relics.With(RelicId.Pocketwatch, amount: count, data: 0);
        state.You.Fields = state.You.Fields.With(CountKey, count);
    }

    private static string CountKey => RelicId.Pocketwatch.Name + "._cardsPlayedThisTurn";

    /// <summary>The cards played this turn Pocketwatch has counted, in a branch.</summary>
    private static int CountOf(SimState branch) => branch.You.Fields[CountKey];

    /// <summary>One generated fight: the plays, the last play's tabs, and each branch's count, and what you take, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, on, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder($"{on}: " + string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        var outcome = SimEngine.Run(state, last);
        var baseline = SimEngine.Run(state);
        var sources = state.You.Relics.Items.Select(relic => new TabSource(relic.Name.Name, relic.Name.Name, Who.You, OutcomePass: 1, Shows: TabRowsFile.ShowsOf(relic.Name.Name))).ToList();
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, new[] { outcome });
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Chance != null ? " chance " + tab.Chance : "")}; ");
        text.Append("| ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played) text.Append($"count {CountOf(branch)} enemy {branch.Enemies[0].Hp} share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}; ");
        text.Append("| ");
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
