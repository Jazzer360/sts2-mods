using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Stratagem as a fight gives it: 300 generated fights, its power on you at one or two stacks or none, sometimes a teammate with it too and a draw pile
/// of their own, your hand from empty to full, your draw pile a few cards of a few kinds (a Strike, a Defend, a Burn) or none, your discard pile a few or
/// none, a play or two before that shuffles nothing (your Strike, your Defend, a teammate's Strike), then the last: a card that draws one, two or three,
/// a Strike, a teammate's card that draws two. Its tabs by the rules the game shows them by (CardTabs), each branch's hands and piles after the play,
/// and each outcome's damage as your turn ends, are written out. Recorded with the hand-written model (Cases/stratagem-parity.txt,
/// SPIREQOL_RECORD_STRATAGEM=path writes it): read from its code (decision #488) the tabs are the same in every scenario, and what the simulation did
/// is the same but where Stratagem acts, its pick now followed (a fix).
/// </summary>
public class StratagemParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "stratagem-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_STRATAGEM") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var expected = File.ReadAllLines(ParityPath);
        Assert.Equal(expected.Length, actual.Count);
        var changed = new List<string>();
        var reviewed = 0;
        for (var scenario = 0; scenario < actual.Count; scenario++)
        {
            if (actual[scenario] == expected[scenario]) continue;
            // Read from its code, Stratagem's pick is followed (decision #488): the cards its owner picks from their draw pile join their hand (the rest
            // to the discard pile once it's full), a branch per way of picking, and what follows reads the piles it left (the draws after the shuffle,
            // a Burn picked burning as the turn ends). The hand-written model only showed its tab. Where the recording shows it acting, what follows may
            // differ; its tabs, and every scenario where it didn't act, are the recording's.
            if (Acted(expected[scenario]) && Tabs(expected[scenario]) == Tabs(actual[scenario]) && Acted(actual[scenario]))
            {
                reviewed++;
                continue;
            }
            changed.Add($"{expected[scenario]}\n  now: {actual[scenario]}");
        }
        Assert.True(changed.Count == 0, $"the outcomes changed in {changed.Count} of {actual.Count} scenarios:\n{string.Join("\n", changed.Take(8))}");
        Assert.True(reviewed > 0, "no scenario's pick changed what follows it");
    }

    /// <summary>A scenario's line up to what the simulation did: its board, the plays and the last play's tabs.</summary>
    private static string Tabs(string line) => line[..line.IndexOf("| ", StringComparison.Ordinal)];

    /// <summary>Stratagem acted in some branch of the last play (yours or a teammate's).</summary>
    private static bool Acted(string line) => line[line.IndexOf("| ", StringComparison.Ordinal)..].Contains(" stratagem", StringComparison.Ordinal);

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where Stratagem acts: its tab on a draw that shuffles, none on one that doesn't, a teammate's shuffle.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("proc:" + PowerId.Stratagem.Name, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Your draw", StringComparison.Ordinal) && line.Contains("you stratagem", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Your draw", StringComparison.Ordinal) && line.Contains(" on you", StringComparison.Ordinal)
            && !line.Contains("you stratagem", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Teammate's draw", StringComparison.Ordinal) && line.Contains("teammate stratagem", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("hand 10", StringComparison.Ordinal) && line.Contains("you stratagem", StringComparison.Ordinal));
    }

    private static SimDrawCard Strike() => new("strike") { Type = SimCardType.Attack };
    private static SimDrawCard Defend() => new("defend") { Type = SimCardType.Skill };
    private static SimDrawCard Burn() => new("burn") { Type = SimCardType.Status, Status = true, TurnEnd = new TurnEndCard("Burn", "Burn", Amount: 2) };

    private static SimDrawCard AnyCard(Random random) => random.Next(3) switch { 0 => Strike(), 1 => Defend(), _ => Burn() };

    /// <summary>A pile of a few cards of a few kinds, or none, and a discard pile of a few or none.</summary>
    private static SimDrawPile Pile(Random random)
    {
        static List<SimDrawGroup> Merged(IEnumerable<SimDrawGroup> groups) => groups.GroupBy(group => group.Card.Key)
            .Select(same => new SimDrawGroup(same.First().Card, same.Sum(group => group.Count))).OrderBy(group => group.Card.Key, StringComparer.Ordinal).ToList();
        var rest = Enumerable.Range(0, random.Next(0, 3)).Select(_ => new SimDrawGroup(AnyCard(random), Count: random.Next(1, 3))).ToList();
        var discard = Enumerable.Range(0, random.Next(0, 3)).Select(_ => new SimDrawGroup(AnyCard(random), Count: random.Next(1, 4))).ToList();
        return new SimDrawPile { Rest = Merged(rest), Discard = Merged(discard) };
    }

    /// <summary>A card played from its owner's hand: a Strike, a Defend, or one that draws.</summary>
    private static SimPlay FromHand(string name, int owner, SimCardType type, int draws = 0)
    {
        var target = type == SimCardType.Attack ? 0 : Who.None;
        // Where it lands once played, as the adapter reads it (its discard pile, a shuffle's).
        var lands = type == SimCardType.Attack ? Strike() : draws > 0 ? new SimDrawCard("drawer") { Type = SimCardType.Skill } : Defend();
        var play = new SimPlay { Name = name, TargetId = target, HandCard = 1, HandDelta = owner == Who.You ? -1 : 0, IsAttack = type == SimCardType.Attack, PileProfile = lands };
        play.Card = new SimCardPlay(new SimCard(name, type) { Energy = 1 }, owner, Target: target, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        if (type == SimCardType.Attack) play.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6, SimProps.Move)));
        else if (draws == 0) play.Body.Add(new GainBlockAction(Times: 1, Base: 5, SimProps.Move));
        if (draws > 0) play.Body.Add(new CardEventAction(CardEvent.Drawn, draws) { Player = owner });
        return play;
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(4400 + index);
        var state = new SimState { TurnNumber = 2 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 300, Hits = new List<int> { 9 }, Intent = new() { new(Base: 9) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = random.Next(0, 4) == 0 ? 10 : random.Next(1, 9);
        var stratagem = random.Next(3);
        if (stratagem > 0) state.You.Powers = state.You.Powers.With(PowerId.Stratagem, amount: stratagem);
        state.You.Draw = Pile(random);
        var teammate = random.Next(3) == 0;
        if (teammate)
        {
            state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = random.Next(1, 8), Energy = 2, Draw = Pile(random) });
            if (random.Next(2) == 0) state.Teammates[0].Powers = state.Teammates[0].Powers.With(PowerId.Stratagem, amount: 1);
        }
        SimPlay Before() => random.Next(teammate ? 3 : 2) switch
        {
            0 => FromHand("Your Strike", Who.You, SimCardType.Attack),
            1 => FromHand("Your Defend", Who.You, SimCardType.Skill),
            _ => FromHand("Teammate's Strike", Who.Teammate(teammateIndex: 0), SimCardType.Attack),
        };
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Before()).ToList();
        var last = random.Next(teammate ? 5 : 4) switch
        {
            0 => FromHand("Your draw 1", Who.You, SimCardType.Skill, draws: 1),
            1 => FromHand("Your draw 2", Who.You, SimCardType.Skill, draws: 2),
            2 => FromHand("Your draw 3", Who.You, SimCardType.Skill, draws: 3),
            3 => FromHand("Your Strike", Who.You, SimCardType.Attack),
            _ => FromHand("Teammate's draw 2", Who.Teammate(teammateIndex: 0), SimCardType.Skill, draws: 2),
        };
        var on = $"{(stratagem > 0 ? $"Stratagem {stratagem} on you" : "none on you")} hand {state.You.HandCount} draw {Describe(state.You.Draw)}"
            + (teammate ? $" teammate{(state.Teammates[0].Powers.Has(PowerId.Stratagem) ? " with Stratagem" : "")} hand {state.Teammates[0].HandCount} draw {Describe(state.Teammates[0].Draw!)}" : "");
        return (state, on, before, last);
    }

    private static string Describe(SimDrawPile pile) =>
        string.Join("+", pile.Rest.Select(group => $"{group.Count} {group.Card.Key}")) + " / " + string.Join("+", pile.Discard.Select(group => $"{group.Count} {group.Card.Key}"));

    /// <summary>One generated fight: the plays, the last play's tabs, each branch's hands and piles, and each outcome's damage, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, on, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder($"{on}: " + string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        var outcome = SimEngine.Run(state, last);
        var baseline = SimEngine.Run(state);
        var sources = new List<TabSource>();
        foreach (var player in state.PlayerIds)
            foreach (var power in state.Player(player)!.Powers.Items) sources.Add(new TabSource(power.Name.Name, power.Name.Name, player, OutcomePass: 2));
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, new[] { outcome });
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Chance != null ? " chance " + tab.Chance : "")}; ");
        text.Append("| ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played)
        {
            text.Append($"share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)} hand {branch.You.HandCount} draw {branch.You.Draw?.Count} discard {branch.You.Draw?.DiscardCount}");
            if (branch.FiredAny.Has(PowerId.Stratagem.Name)) text.Append(" you stratagem");
            if (branch.Teammates.Count > 0)
            {
                var mate = branch.Teammates[0];
                text.Append($" teammate hand {mate.HandCount} draw {mate.Draw?.Count} discard {mate.Draw?.DiscardCount}");
                if (branch.FiredAny.Has(SimKeys.Logged(PowerId.Stratagem.Name, Who.Teammate(teammateIndex: 0)))) text.Append(" teammate stratagem");
            }
            text.Append("; ");
        }
        text.Append("| ");
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken} fading {branch.You.Fading}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
