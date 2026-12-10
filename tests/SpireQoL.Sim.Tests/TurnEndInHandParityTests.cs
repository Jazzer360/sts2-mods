using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The cards that act in your hand as your turn ends, as a fight gives them: 300 generated fights for each group, you with a hand of 4 to 10 cards (11 in two of the first
/// group's, one past the game's limit: the same proof either way), none to two copies of each of the group's cards in it, four at most (each its own class and value), sometimes a Regret or a Burn among them, Ethereal cards among the rest, Dark
/// Embrace and Feel No Pain on you or not, Buffer, Intangible or Tungsten Rod sometimes, your HP sometimes low enough for them to kill you, copies among the
/// cards of your draw pile, sometimes a teammate with one of their own in hand, a play or two before (a Defend, a teammate's draw), then the last (a card
/// drawing one or two, a Defend, a teammate's draw). Each outcome's HP, block, what was taken and what no block could stop, yours and your teammate's, its
/// share and what's unknown are written out. Recorded with the engine's own rule for them (SimEngine.HandAtTurnEnd, gone since decision #506: Cases/{group}-parity.txt,
/// SPIREQOL_RECORD_TURN_END_IN_HAND=folder writes each); read from their code, the same. Recorded again for decision #709, the hand after the turn's end alone:
/// the plain cards drawn keep no Retain, so fewer may stay through the flush (none more, nothing else changed).
/// </summary>
public class TurnEndInHandParityTests
{
    private const int Scenarios = 300;

    /// <summary>A card of a group: its class, title, the value its OnTurnEndInHand deals, its type; its label in the recording (its class, or its title for a copy made stronger).</summary>
    private sealed record GroupCard(string Card, string Title, int Amount, SimCardType Type)
    {
        public string Label => Title.Contains('+', StringComparison.Ordinal) ? Title : Card;
    }

    /// <summary>Bad Luck and Beckon: their HpLoss's BaseValue, Unblockable | Unpowered | Move, from themselves.</summary>
    private static readonly GroupCard[] HpLoss =
    {
        new(CardId.BadLuck.Name, "Bad Luck", Amount: 13, SimCardType.Curse),
        new(CardId.Beckon.Name, "Beckon", Amount: 6, SimCardType.Status),
    };

    /// <summary>
    /// Burn, Decay, Infection, Toxic and Wither: their DamageVar (its BaseValue, Unpowered | Move) from themselves; a Wither Aeonglass made stronger
    /// (FakeUpgrade: +3 each, titled Wither+1) beside a plain one.
    /// </summary>
    private static readonly GroupCard[] Damage =
    {
        new(CardId.Burn.Name, "Burn", Amount: 2, SimCardType.Status),
        new(CardId.Decay.Name, "Decay", Amount: 2, SimCardType.Curse),
        new(CardId.Infection.Name, "Infection", Amount: 3, SimCardType.Status),
        new(CardId.Toxic.Name, "Toxic", Amount: 5, SimCardType.Status),
        new(CardId.Wither.Name, "Wither", Amount: 3, SimCardType.Status),
        new(CardId.Wither.Name, "Wither+1", Amount: 6, SimCardType.Status),
    };

    public static TheoryData<string> Groups => new() { "bad-luck-beckon", "burn-decay-infection-toxic-wither" };

    private static GroupCard[] Group(string group) => group switch
    {
        "bad-luck-beckon" => HpLoss,
        "burn-decay-infection-toxic-wither" => Damage,
        _ => throw new ArgumentException(group),
    };

    private static int Seed(string group) => group switch { "bad-luck-beckon" => 9300, _ => 9400 };

    private static string ParityPath(string group) => Path.Combine(AppContext.BaseDirectory, "Cases", $"{group}-parity.txt");

    [Theory]
    [MemberData(nameof(Groups))]
    public void TheFightIsWhatTheEnginesOwnRuleGave(string group)
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(group, scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_TURN_END_IN_HAND") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(Path.Combine(recordTo, $"{group}-parity.txt"), actual, ParityPath(group));
            return;
        }
        var expected = File.ReadAllLines(ParityPath(group));
        Assert.Equal(expected.Length, actual.Count);
        var changed = Enumerable.Range(0, Scenarios).Where(scenario => actual[scenario] != expected[scenario])
            .Select(scenario => $"{expected[scenario]}\n  now: {actual[scenario]}").ToList();
        Assert.True(changed.Count == 0, $"the outcomes changed in {changed.Count} of {Scenarios} scenarios:\n{string.Join("\n", changed.Take(8))}");
    }

    [Theory]
    [MemberData(nameof(Groups))]
    public void TheScenariosShowEachWay(string group)
    {
        // The recording is only a proof where the cards act: each class in hand, more than one copy, one drawn by the play, a teammate's, one under an
        // HP-loss pass, one beside a Regret, and one that kills you.
        var lines = Enumerable.Range(0, Scenarios).Select(scenario => Outcome(group, scenario)).ToList();
        foreach (var card in Group(group))
        {
            Assert.Contains(lines, line => line.Contains($"{card.Label} 1 ", StringComparison.Ordinal) && !line.Contains("unblockable 0 hand", StringComparison.Ordinal));
            Assert.Contains(lines, line => line.Contains($"{card.Label} 2 ", StringComparison.Ordinal) && line.Contains("ethereal", StringComparison.Ordinal));
            Assert.Contains(lines, line => line.Contains($"pile {card.Label}", StringComparison.Ordinal) && line.Contains("then Your Draw", StringComparison.Ordinal));
        }
        Assert.Contains(lines, line => line.Contains("teammate with", StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(line, "mate hp \\d+ mate unblockable [1-9]|mate hp \\d+ mate block \\d+ mate taken [1-9]"));
        Assert.Contains(lines, line => line.Contains("regret", StringComparison.Ordinal) && line.Contains("dark embrace", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("intangible", StringComparison.Ordinal) && line.Contains("buffer", StringComparison.Ordinal) == false);
        Assert.Contains(lines, line => line.Contains("| hp 0 ", StringComparison.Ordinal));
    }

    /// <summary>A copy in hand as the adapter reads it: what it deals as the turn ends, its card.</summary>
    private static TurnEndCard InHand(GroupCard card) => new(card.Card, card.Title, card.Amount) { Source = new SimCard(card.Card, card.Type) };

    private static TurnEndCard Regret => new(CardId.Regret.Name, "Regret", Amount: 0) { Source = new SimCard(CardId.Regret.Name, SimCardType.Curse) };

    private static TurnEndCard Burn => new(CardId.Burn.Name, "Burn", Amount: 2) { Source = new SimCard(CardId.Burn.Name, SimCardType.Status) };

    /// <summary>A copy's profile in a pile: it acts in hand as the turn ends (a Regret's listens as its class too).</summary>
    private static SimDrawCard Profile(TurnEndCard card) =>
        new((card.Title.Contains('+', StringComparison.Ordinal) ? card.Title : card.Card).ToLowerInvariant()) { TurnEnd = card, Listens = card.Card == CardId.Regret.Name ? CardId.Regret.Name : null, Status = card.Source?.Type == SimCardType.Status };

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
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(string group, int index)
    {
        var cards = Group(group);
        var random = new Random(Seed(group) + index);
        var state = new SimState { TurnNumber = 1 + random.Next(3) };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 80, Hits = new List<int> { 6 }, Intent = new() { new(Base: 6) }, IntendsToAttack = true });
        state.You.Hp = random.Next(5) == 0 ? 4 + random.Next(12) : 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        var on = new StringBuilder();
        var inHand = new List<TurnEndCard>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var card in cards)
        {
            // At most four in hand, beside a Regret or a Burn and the rest: a hand of ten at most.
            var copies = Math.Min(random.Next(0, 3), 4 - inHand.Count);
            counts[card.Label] = copies;
            for (var i = 0; i < copies; i++) inHand.Insert(random.Next(inHand.Count + 1), InHand(card));
        }
        if (random.Next(4) == 0 && cards.All(card => card.Card != CardId.Regret.Name)) { inHand.Insert(random.Next(inHand.Count + 1), Regret); on.Append("regret "); }
        if (random.Next(4) == 0 && cards.All(card => card.Card != CardId.Burn.Name)) { inHand.Insert(random.Next(inHand.Count + 1), Burn); on.Append("burn "); }
        var ethereal = random.Next(0, 3);
        // Room for the Defends of yours the plays take out of it, beside the cards that stay.
        var hand = Math.Max(inHand.Count + ethereal + 3, 1 + random.Next(10));
        state.You.HandCount = hand;
        state.You.TurnEndCards = inHand;
        if (ethereal > 0)
        {
            state.You.Fading = ethereal;
            state.You.FadingTypes = Enumerable.Range(0, ethereal).Select(_ => random.Next(2) == 0 ? SimCardType.Skill : SimCardType.Status).ToList();
        }
        on.Insert(0, $"hp {state.You.Hp} hand {hand} " + string.Concat(cards.Select(card => $"{card.Label} {counts[card.Label]} ")));
        if (ethereal > 0) on.Append($"ethereal {ethereal} ");
        if (random.Next(3) == 0) { state.You.Powers = state.You.Powers.With(PowerId.DarkEmbrace, amount: 1); on.Append("dark embrace "); }
        if (random.Next(4) == 0) { state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3); on.Append("feel no pain "); }
        switch (random.Next(6))
        {
            case 0: state.You.Powers = state.You.Powers.With(PowerId.Buffer, amount: 1); on.Append("buffer "); break;
            case 1: state.You.Powers = state.You.Powers.With(PowerId.Intangible, amount: 1); on.Append("intangible "); break;
            case 2: state.You.Relics = state.You.Relics.With(RelicId.TungstenRod, amount: 0); on.Append("tungsten rod "); break;
        }
        var pile = new SimDrawPile();
        var regrets = inHand.Count(card => card.Card == CardId.Regret.Name);
        foreach (var card in cards)
        {
            var inPile = random.Next(0, 2);
            if (inPile == 0) continue;
            pile.Rest.Add(new SimDrawGroup(Profile(InHand(card)), inPile));
            on.Append($"pile {card.Label} ");
        }
        pile.Rest.Add(new SimDrawGroup(Plain, 1 + random.Next(4)));
        state.You.Draw = pile;
        if (regrets > 0) state.You.Cards = state.You.Cards.With(CardId.Regret, amount: regrets);
        var teammate = random.Next(4) == 0;
        if (teammate)
        {
            var mate = new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 2 + random.Next(4), Energy = 1 };
            var theirs = cards[random.Next(cards.Length)];
            mate.TurnEndCards.Add(InHand(theirs));
            state.Teammates.Add(mate);
            on.Append($"teammate with {theirs.Label} hand {mate.HandCount} ");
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

    /// <summary>One generated fight: the plays, then each outcome's HP, block, what was taken and what no block could stop (yours and your teammate's), its share.</summary>
    private static string Outcome(string group, int index)
    {
        var (start, on, before, last) = Scenario(group, index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder($"{on}: " + string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": | ");
        var outcome = SimEngine.Run(state, last);
        foreach (var branch in outcome.Branches.OrderBy(branch => branch.You.Hp).ThenBy(branch => branch.UnblockableTaken).ThenBy(branch => branch.You.Block)
                     .ThenBy(branch => branch.Teammates.Count > 0 ? branch.Teammates[0].Hp : 0))
        {
            text.Append($"hp {branch.You.Hp} block {branch.You.Block} taken {branch.Taken} unblockable {branch.UnblockableTaken} hand {branch.You.HandCount}");
            if (branch.Teammates.Count > 0) text.Append($" mate hp {branch.Teammates[0].Hp} mate block {branch.Teammates[0].Block} mate taken {branch.Teammates[0].Taken} mate unblockable {branch.Teammates[0].UnblockableTaken}");
            text.Append($" share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}");
            if (branch.Unmodelled != null) text.Append(" ?" + branch.Unmodelled);
            text.Append("; ");
        }
        return text.ToString();
    }
}
