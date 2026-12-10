using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Regret as a fight gives it: 300 generated fights, you with a hand of 1 to 10 cards, none to three Regrets in it, sometimes a Burn, Ethereal cards
/// among the rest (a Skill or a Status), Dark Embrace and Feel No Pain on you or not, Buffer, Intangible or Tungsten Rod sometimes, Regrets among the
/// cards of your draw pile, sometimes a teammate with a Regret of their own in hand, a play or two before (a Defend, a teammate's draw), then the last
/// (a card drawing one or two, a Defend, a teammate's draw). Each outcome's HP, what was taken and what no block could stop, yours and your
/// teammate's, its share and what's unknown are written out. Recorded with the hand-written model (Cases/regret-parity.txt, SPIREQOL_RECORD_REGRET=path
/// writes it); read from its code (decision #503), the same. Recorded again for decision #709, the hand after the turn's end alone: the plain cards
/// drawn keep no Retain, so fewer may stay through the flush (none more, nothing else changed).
/// </summary>
public class RegretParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "regret-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_REGRET") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath);
            return;
        }
        var expected = File.ReadAllLines(ParityPath);
        Assert.Equal(expected.Length, actual.Count);
        var changed = Enumerable.Range(0, Scenarios).Where(scenario => actual[scenario] != expected[scenario])
            .Select(scenario => $"{expected[scenario]}\n  now: {actual[scenario]}").ToList();
        Assert.True(changed.Count == 0, $"the outcomes changed in {changed.Count} of {Scenarios} scenarios:\n{string.Join("\n", changed.Take(8))}");
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where Regret acts: its HP loss with Regrets in hand, more than one of them, one drawn by the play, a teammate's,
        // and one under an HP-loss pass.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.StartsWith("hand ", StringComparison.Ordinal) && line.Contains("regrets 1 ", StringComparison.Ordinal) && !line.Contains("unblockable 0 ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("regrets 3 ", StringComparison.Ordinal) && line.Contains("ethereal", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("regrets 0 ", StringComparison.Ordinal) && !line.Contains("burn", StringComparison.Ordinal) && line.Contains("then Your Draw", StringComparison.Ordinal)
            && System.Text.RegularExpressions.Regex.IsMatch(line, @"\| hp \d+ taken \d+ unblockable [1-9]"));
        Assert.Contains(lines, line => line.Contains("teammate regret", StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(line, "mate unblockable [1-9]"));
        Assert.Contains(lines, line => line.Contains("dark embrace", StringComparison.Ordinal) && line.Contains("regrets 2 ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("intangible", StringComparison.Ordinal) && line.Contains("regrets 2 ", StringComparison.Ordinal));
    }

    private static SimCard RegretCard => new(CardId.Regret.Name, SimCardType.Curse);

    /// <summary>A Regret in hand as the adapter reads it: it acts in hand as the turn ends, its count 0 until its BeforeSideTurnEnd.</summary>
    private static TurnEndCard InHand => new(CardId.Regret.Name, "Regret", Amount: 0) { Source = RegretCard };

    /// <summary>A Regret's profile in a pile: it acts in hand as the turn ends, and listens as its class.</summary>
    private static SimDrawCard Profile => new("regret") { TurnEnd = InHand, Listens = CardId.Regret.Name };

    private static readonly SimDrawCard Plain = new("plain");

    /// <summary>A card of <paramref name="owner"/>'s from their hand that costs nothing and draws <paramref name="draws"/> (none: it blocks 5).</summary>
    private static SimPlay Card(string name, int owner, int draws)
    {
        var play = new SimPlay { Name = name, TargetId = Who.None, HandCard = 1, HandDelta = owner == Who.You ? -1 + draws : 0, Draws = draws, PileProfile = Plain };
        play.Card = new SimCardPlay(new SimCard(name, SimCardType.Skill), owner, Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        if (draws == 0) play.Body.Add(new GainBlockAction(Times: 1, Base: 5, SimProps.Move));
        else play.Body.Add(new CardEventAction(CardEvent.Drawn, draws) { Player = owner });
        return play;
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(9200 + index);
        var state = new SimState { TurnNumber = 1 + random.Next(3) };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 80, Hits = new List<int> { 6 }, Intent = new() { new(Base: 6) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        var regrets = random.Next(0, 4);
        var burn = random.Next(4) == 0;
        var ethereal = random.Next(0, 3);
        // Room for the Defends of yours the plays take out of it, beside the cards that stay.
        var hand = Math.Max(regrets + (burn ? 1 : 0) + ethereal + 3, 1 + random.Next(10));
        state.You.HandCount = hand;
        for (var i = 0; i < regrets; i++) state.You.TurnEndCards.Add(InHand);
        if (burn) state.You.TurnEndCards.Insert(random.Next(state.You.TurnEndCards.Count + 1), new TurnEndCard(CardId.Burn.Name, "Burn", Amount: 2) { Source = new SimCard(CardId.Burn.Name, SimCardType.Status) });
        if (ethereal > 0)
        {
            state.You.Fading = ethereal;
            state.You.FadingTypes = Enumerable.Range(0, ethereal).Select(_ => random.Next(2) == 0 ? SimCardType.Skill : SimCardType.Status).ToList();
        }
        var on = new StringBuilder($"hand {hand} regrets {regrets} ");
        if (burn) on.Append("burn ");
        if (ethereal > 0) on.Append($"ethereal {ethereal} ");
        if (random.Next(3) == 0) { state.You.Powers = state.You.Powers.With(PowerId.DarkEmbrace, amount: 1); on.Append("dark embrace "); }
        if (random.Next(4) == 0) { state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3); on.Append("feel no pain "); }
        switch (random.Next(6))
        {
            case 0: state.You.Powers = state.You.Powers.With(PowerId.Buffer, amount: 1); on.Append("buffer "); break;
            case 1: state.You.Powers = state.You.Powers.With(PowerId.Intangible, amount: 1); on.Append("intangible "); break;
            case 2: state.You.Relics = state.You.Relics.With(RelicId.TungstenRod, amount: 0); on.Append("tungsten rod "); break;
        }
        var pileRegrets = random.Next(0, 3);
        var plain = 1 + random.Next(4);
        var pile = new SimDrawPile();
        if (pileRegrets > 0) pile.Rest.Add(new SimDrawGroup(Profile, pileRegrets));
        pile.Rest.Add(new SimDrawGroup(Plain, plain));
        state.You.Draw = pile;
        if (pileRegrets > 0) on.Append($"pile regrets {pileRegrets} ");
        if (regrets + pileRegrets > 0) state.You.Cards = state.You.Cards.With(CardId.Regret, amount: regrets + pileRegrets);
        var teammate = random.Next(4) == 0;
        if (teammate)
        {
            var mateRegret = random.Next(2) == 0;
            var mate = new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 2 + random.Next(4), Energy = 1 };
            if (mateRegret)
            {
                mate.TurnEndCards.Add(InHand);
                mate.Cards = CardSet.Empty.With(CardId.Regret, amount: 1);
            }
            state.Teammates.Add(mate);
            on.Append(mateRegret ? $"teammate regret hand {mate.HandCount} " : "teammate ");
        }
        SimPlay Any() => random.Next(teammate ? 4 : 3) switch
        {
            0 => Card("Your Draw 1", Who.You, draws: 1),
            1 => Card("Your Draw 2", Who.You, draws: 2),
            2 => Card("Your Defend", Who.You, draws: 0),
            _ => Card("Teammate's Draw 1", Who.Teammate(teammateIndex: 0), draws: 1),
        };
        // Before the last, plays that don't branch (PlayedBoard.After holds one board): a Defend, or a teammate's draw (no pile of theirs read).
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => teammate && random.Next(2) == 0 ? Card("Teammate's Draw 1", Who.Teammate(teammateIndex: 0), draws: 1) : Card("Your Defend", Who.You, draws: 0)).ToList();
        return (state, on.ToString().TrimEnd(), before, Any());
    }

    /// <summary>One generated fight: the plays, then each outcome's HP, what was taken and what no block could stop (yours and your teammate's), its share.</summary>
    private static string Outcome(int index)
    {
        var (start, on, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder($"{on}: " + string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": | ");
        var outcome = SimEngine.Run(state, last);
        foreach (var branch in outcome.Branches.OrderBy(branch => branch.You.Hp).ThenBy(branch => branch.UnblockableTaken).ThenBy(branch => branch.Teammates.Count > 0 ? branch.Teammates[0].Hp : 0))
        {
            text.Append($"hp {branch.You.Hp} taken {branch.Taken} unblockable {branch.UnblockableTaken} hand {branch.You.HandCount}");
            if (branch.Teammates.Count > 0) text.Append($" mate hp {branch.Teammates[0].Hp} mate unblockable {branch.Teammates[0].UnblockableTaken}");
            text.Append($" share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}");
            if (branch.Unmodelled != null) text.Append(" ?" + branch.Unmodelled);
            text.Append("; ");
        }
        return text.ToString();
    }
}
