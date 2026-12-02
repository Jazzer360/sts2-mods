using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Pael's Tears as a fight gives it: 300 generated fights, you with Pael's Tears at none to three energy, sometimes a teammate, sometimes an enemy a
/// Strike kills, a play or two before (your Strike for 1, your free Skill, a teammate's Strike), then the last (your Strike for 1, your Skill for 2,
/// your free Skill, your card for 1 that gives 2 back, a teammate's Strike). Its tabs by the rules the game shows them by (CardTabs), each branch's
/// energy after the last play, and what you take as the turn ends, are written out. Recorded with the hand-written model
/// (Cases/paels-tears-parity.txt, SPIREQOL_RECORD_PAELS_TEARS=path writes it). Read from its code (decision #485), its tab is judged on the turn's
/// outcome (decision #483): the same in every scenario but the reviewed ones (Reviewed), where only the tab differs.
/// </summary>
public class PaelsTearsParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "paels-tears-parity.txt");

    /// <summary>
    /// Why the tab of a scenario changed on purpose, from its board (decision #485), or null: the play wins the fight, so no next turn comes and nothing
    /// is given up, where the hand-written model's tab fired on the play that spent your last energy.
    /// </summary>
    private static string? Reviewed(string line) => line.Contains(" lethal:", StringComparison.Ordinal) ? "the play wins the fight: no next turn comes, so no energy is given up" : null;

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_PAELS_TEARS") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var reviewed = TurnOutcomeParity.Hold(actual, ParityPath, Reviewed);
        Assert.All(reviewed, difference => Assert.DoesNotContain("proc:", difference.Now, StringComparison.Ordinal));
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where Pael's Tears acts: its tab on your play that spends your last energy, none on one that leaves some.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.StartsWith("energy 1", StringComparison.Ordinal) && line.Contains("then Your Strike:", StringComparison.Ordinal)
            && line.Contains("proc:" + RelicId.PaelsTears.Name, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("energy 3", StringComparison.Ordinal) && line.Contains("then Your Strike:", StringComparison.Ordinal)
            && !line.Contains("proc:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("energy 1", StringComparison.Ordinal) && line.Contains("then Your Recycler:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("lethal", StringComparison.Ordinal) && line.StartsWith("energy 1", StringComparison.Ordinal)
            && line.Contains("then Your Strike:", StringComparison.Ordinal));
    }

    /// <summary>A card played from its owner's hand: what it costs, its hit or block, and the energy it gives back.</summary>
    private static SimPlay FromHand(string name, int owner, bool attack, int cost, int givesBack = 0)
    {
        var target = attack ? 0 : Who.None;
        var play = new SimPlay { Name = name, TargetId = target, HandCard = 1, HandDelta = owner == Who.You ? -1 : 0, IsAttack = attack };
        play.Card = new SimCardPlay(new SimCard(name, attack ? SimCardType.Attack : SimCardType.Skill) { Energy = cost }, owner, Target: target, PlayIndex: 0, PlayCount: 1,
            AutoPlay: false);
        if (cost > 0) play.Before.Add(new CardEventAction(CardEvent.EnergySpent, cost) { Player = owner });
        if (attack) play.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6, SimProps.Move)));
        else play.Body.Add(new GainBlockAction(Times: 1, Base: 5, SimProps.Move));
        if (givesBack > 0) play.Body.Add(new CardEventAction(CardEvent.EnergyGained, givesBack) { Player = owner });
        return play;
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(8600 + index);
        var state = new SimState { TurnNumber = random.Next(1, 4) };
        var lethal = random.Next(5) == 0;
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = lethal ? 5 : 80, Hits = new List<int> { 9 }, Intent = new() { new(Base: 9) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        var energy = random.Next(0, 4);
        state.You.Energy = energy;
        state.You.HandCount = 6;
        state.You.Relics = state.You.Relics.With(RelicId.PaelsTears, amount: 0, data: 0);
        var teammates = random.Next(3) == 0 ? 1 : 0;
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        var spent = 0;
        SimPlay? Before()
        {
            var pick = random.Next(teammates > 0 ? 3 : 2);
            if (pick == 0 && spent < energy) { spent++; return FromHand("Your Strike", Who.You, attack: true, cost: 1); }
            if (pick == 2) return FromHand("Teammate's Strike", Who.Teammate(teammateIndex: 0), attack: true, cost: 1);
            return FromHand("Your free Skill", Who.You, attack: false, cost: 0);
        }
        // Before the last: none at a board a Strike kills (PlayedBoard.After holds one board).
        var before = lethal ? new List<SimPlay>() : Enumerable.Range(0, random.Next(0, 3)).Select(_ => Before()!).ToList();
        var left = energy - spent;
        var last = random.Next(teammates > 0 ? 5 : 4) switch
        {
            0 when left >= 1 => FromHand("Your Strike", Who.You, attack: true, cost: 1),
            1 when left >= 2 => FromHand("Your big Skill", Who.You, attack: false, cost: 2),
            2 when left >= 1 => FromHand("Your Recycler", Who.You, attack: false, cost: 1, givesBack: 2),
            4 => FromHand("Teammate's Strike", Who.Teammate(teammateIndex: 0), attack: true, cost: 1),
            _ => FromHand("Your free Skill", Who.You, attack: false, cost: 0),
        };
        return (state, $"energy {energy}{(teammates > 0 ? " teammate" : "")}{(lethal ? " lethal" : "")}", before, last);
    }

    /// <summary>One generated fight: the plays, the last play's tabs, and each branch's energy, and what you take, as text.</summary>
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
        foreach (var branch in played) text.Append($"energy {branch.You.Energy} enemy {branch.Enemies[0].Hp} share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}; ");
        text.Append("| ");
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
