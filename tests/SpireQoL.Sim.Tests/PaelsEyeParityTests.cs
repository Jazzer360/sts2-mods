using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Pael's Eye as a fight gives it: 300 generated fights, you with Pael's Eye unused or used this combat, none to five cards in hand, sometimes Feel No
/// Pain, sometimes a Burn in hand, sometimes a teammate, sometimes an enemy a Strike kills, a play or two before (your Strike, your auto-played Strike, a
/// teammate's Strike), then the last (your Strike, your Defend, your auto-played Strike, a teammate's Strike). Its tabs by the rules the game shows them
/// by (CardTabs), each branch's hand after the last play, and each outcome's extra turn, block and what you take as the turn ends, are written out.
/// Recorded with the hand-written model (Cases/paels-eye-parity.txt, SPIREQOL_RECORD_PAELS_EYE=path writes it). Read from its code (decision #486), its
/// tab is judged on the turn's outcome (decision #483): the same in every scenario but the reviewed ones (Reviewed), where only the tab differs.
/// </summary>
public class PaelsEyeParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "paels-eye-parity.txt");

    /// <summary>
    /// Why the tab of a scenario changed on purpose, from its board (decision #486), or null: the play wins the fight, so no extra turn comes and nothing is
    /// given up, where the hand-written model's tab fired on your first card played; or an auto-play of yours came before your card, which the hand-written
    /// model's tab took as a card played this turn (it asked for no play started), so it missed that your card gives the extra turn up (its code counts
    /// only the plays that aren't auto-plays: the extra turn is gone after your card in both recordings).
    /// </summary>
    private static string? Reviewed(string line)
    {
        if (line.Contains(" lethal:", StringComparison.Ordinal)) return "the play wins the fight: no extra turn comes, so none is given up";
        var then = line.IndexOf(" then ", StringComparison.Ordinal);
        return then > 0 && line[..then].Contains("Your auto-played Strike", StringComparison.Ordinal) && line[then..] is var last
               && (last.StartsWith(" then Your Strike:", StringComparison.Ordinal) || last.StartsWith(" then Your Defend:", StringComparison.Ordinal))
            ? "your card after an auto-play of yours gives the extra turn up (its code counts the plays that aren't auto-plays), which the hand-written model's tab missed"
            : null;
    }

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_PAELS_EYE") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var reviewed = TurnOutcomeParity.Hold(actual, ParityPath, Reviewed);
        // A won fight loses the tab; your card after an auto-play gains it (a fix), both kinds happen.
        Assert.All(reviewed, difference => Assert.Equal(difference.Why.StartsWith("your card", StringComparison.Ordinal), difference.Now.Contains("proc:PaelsEye crossed", StringComparison.Ordinal)));
        Assert.Contains(reviewed, difference => difference.Why.StartsWith("your card", StringComparison.Ordinal));
        Assert.Contains(reviewed, difference => difference.Why.StartsWith("the play wins", StringComparison.Ordinal));
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where Pael's Eye acts: its tab on your first card played, none on an auto-play, and its extra turn.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.StartsWith("unused", StringComparison.Ordinal) && line.Contains(":  then Your Strike:", StringComparison.Ordinal)
            && line.Contains("proc:" + RelicId.PaelsEye.Name, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("unused", StringComparison.Ordinal) && line.Contains(":  then Your auto-played Strike:", StringComparison.Ordinal)
            && !line.Contains("proc:", StringComparison.Ordinal) && line.Contains("extra turn " + RelicId.PaelsEye.Name, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("used", StringComparison.Ordinal) && line.Contains("then Your Strike:", StringComparison.Ordinal)
            && !line.Contains("proc:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("lethal", StringComparison.Ordinal) && line.StartsWith("unused", StringComparison.Ordinal)
            && line.Contains(":  then Your Strike:", StringComparison.Ordinal));
    }

    /// <summary>A Strike or a Defend played from its owner's hand (or auto-played).</summary>
    private static SimPlay FromHand(string name, int owner, bool attack, bool autoPlay = false)
    {
        var target = attack ? 0 : Who.None;
        var play = new SimPlay { Name = name, TargetId = target, HandCard = 1, HandDelta = owner == Who.You ? -1 : 0, IsAttack = attack, AutoPlay = autoPlay };
        play.Card = new SimCardPlay(new SimCard(name, attack ? SimCardType.Attack : SimCardType.Skill) { Energy = 1 }, owner, Target: target, PlayIndex: 0, PlayCount: 1,
            AutoPlay: autoPlay);
        if (attack) play.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6, SimProps.Move)));
        else play.Body.Add(new GainBlockAction(Times: 1, Base: 5, SimProps.Move));
        return play;
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(8700 + index);
        var state = new SimState { TurnNumber = random.Next(2, 5) };
        var lethal = random.Next(5) == 0;
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = lethal ? 5 : 80, Hits = new List<int> { 12 }, Intent = new() { new(Base: 12) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        var hand = random.Next(0, 6);
        state.You.HandCount = hand + 1;
        if (random.Next(3) == 0) state.You.FeelNoPain = 3;
        var burn = hand > 0 && random.Next(3) == 0;
        if (burn) state.You.TurnEndCards.Add(new TurnEndCard("Burn", "Burn", Amount: 2));
        var unused = random.Next(4) != 0;
        Pael(state, unused);
        var teammates = random.Next(3) == 0 ? 1 : 0;
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        SimPlay Before() => random.Next(teammates > 0 ? 3 : 2) switch
        {
            0 => FromHand("Your Strike", Who.You, attack: true),
            1 => FromHand("Your auto-played Strike", Who.You, attack: true, autoPlay: true),
            _ => FromHand("Teammate's Strike", Who.Teammate(teammateIndex: 0), attack: true),
        };
        // Before the last: none at a board a Strike kills (PlayedBoard.After holds one board).
        var before = lethal ? new List<SimPlay>() : Enumerable.Range(0, random.Next(0, 3)).Select(_ => Before()).ToList();
        var last = random.Next(teammates > 0 ? 4 : 3) switch
        {
            0 => FromHand("Your Strike", Who.You, attack: true),
            1 => FromHand("Your Defend", Who.You, attack: false),
            2 => FromHand("Your auto-played Strike", Who.You, attack: true, autoPlay: true),
            _ => FromHand("Teammate's Strike", Who.Teammate(teammateIndex: 0), attack: true),
        };
        return (state, $"{(unused ? "unused" : "used")} hand {hand + 1}{(state.You.FeelNoPain > 0 ? " Feel No Pain" : "")}{(burn ? " Burn" : "")}"
                       + $"{(teammates > 0 ? " teammate" : "")}{(lethal ? " lethal" : "")}", before, last);
    }

    /// <summary>Pael's Eye on you, unused this combat (no card played this turn yet) or used, as the adapter reads it: its own fields.</summary>
    private static void Pael(SimState state, bool unused) => ScriptBuilder.GivePaelsEye(state, Who.You, unused);

    /// <summary>One generated fight: the plays, the last play's tabs, and each branch's hand, and each outcome's extra turn, block and damage, as text.</summary>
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
        foreach (var branch in played) text.Append($"hand {branch.You.HandCount} enemy {branch.Enemies[0].Hp} share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}; ");
        text.Append("| ");
        foreach (var branch in outcome.Branches)
            text.Append($"extra turn {branch.You.ExtraTurnFrom ?? "none"} block {branch.BlockAtEnemyTurn} taken {branch.Taken}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
