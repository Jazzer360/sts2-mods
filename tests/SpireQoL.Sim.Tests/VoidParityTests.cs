using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Void as a fight gives it: 300 generated fights, you at none to three energy with a hand of 3 to 10 cards, Voids among the other cards of your draw
/// and discard piles (none to three, a Dazed or two, plain cards), Automation (one or two cards from its energy), Iteration and Pagestorm on you or not,
/// sometimes a teammate with a Void of their own, a Defend or two before, then the last play (a card of yours that draws one to three, one that draws
/// two played twice, a teammate's that draws two). Each branch's energy, hand and piles after the last play and its share are written out, and what's
/// unknown. Recorded with the hand-written model (Cases/void-parity.txt, SPIREQOL_RECORD_VOID=path writes it); read from its code (decision #500), the same.
/// </summary>
public class VoidParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "void-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_VOID") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Void acts: some branch loses its energy to a Void drawn, after Automation's energy where it gives some,
        // and a teammate's Void takes theirs.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("voids 1", StringComparison.Ordinal) && line.Contains("energy 2 ", StringComparison.Ordinal) && line.Contains("you 1 ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("automation", StringComparison.Ordinal) && line.Contains("voids 2", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("iteration", StringComparison.Ordinal) && line.Contains("pagestorm", StringComparison.Ordinal) && line.Contains("voids 3", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("hand 10", StringComparison.Ordinal) && line.Contains("voids", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Teammate's Draw 2", StringComparison.Ordinal) && line.Contains("mate 0 ", StringComparison.Ordinal));
    }

    /// <summary>A Void's profile as the adapter reads it on this board: it loses its Energy as it's drawn, a Status for Iteration, Ethereal for Pagestorm.</summary>
    private static SimDrawCard VoidCard(bool iteration, bool pagestorm) =>
        new($"void{iteration}{pagestorm}") { EnergyLostOnDraw = 1, Listens = CardId.Void.Name, Fading = true, Status = iteration, Ethereal = pagestorm };

    private static SimDrawCard Dazed(bool iteration, bool pagestorm) => new($"dazed{iteration}{pagestorm}") { Fading = true, Status = iteration, Ethereal = pagestorm };

    private static readonly SimDrawCard Plain = new("plain");

    /// <summary>A card of <paramref name="owner"/>'s from their hand that costs <paramref name="cost"/>, draws <paramref name="draws"/> and plays <paramref name="plays"/> times.</summary>
    private static SimPlay Card(string name, int owner, int cost, int draws, int plays = 1)
    {
        // Its hand change the card and what it draws (SimPlay.HandDelta), as the adapter builds a play; it goes to your discard pile as a plain card.
        var play = new SimPlay { Name = name, TargetId = Who.None, HandCard = 1, HandDelta = owner == Who.You ? -1 + draws * plays : 0, Draws = draws * plays, PileProfile = Plain };
        play.Card = new SimCardPlay(new SimCard(name, SimCardType.Skill) { Energy = cost }, owner, Target: Who.None, PlayIndex: 0, PlayCount: plays, AutoPlay: false);
        if (cost > 0) play.Before.Add(new CardEventAction(CardEvent.EnergySpent, cost) { Player = owner });
        if (draws == 0) play.Body.Add(new GainBlockAction(Times: 1, Base: 5, SimProps.Move));
        for (var i = 0; i < plays && draws > 0; i++) play.Body.Add(new CardEventAction(CardEvent.Drawn, draws) { Player = owner });
        return play;
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(9100 + index);
        var state = new SimState { TurnNumber = 1 + random.Next(3) };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 80, Hits = new List<int> { 6 }, Intent = new() { new(Base: 6) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        var energy = random.Next(0, 4);
        state.You.Energy = energy;
        var hand = new[] { 3, 5, 8, 9, 10 }[random.Next(5)];
        state.You.HandCount = hand;
        var on = new StringBuilder($"energy {energy} hand {hand}");
        if (random.Next(3) == 0)
        {
            var automation = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Automation.Name));
            var cardsLeft = 1 + random.Next(3);
            state.You.Powers = state.You.Powers.With(PowerId.Automation, amount: 1 + random.Next(2), data: 0);
            SimEngine.SetField(state, Who.You, automation.HasCopies ? automation.CopyFieldKey(1, "Data.cardsLeft") : automation.FieldKey("Data.cardsLeft"), cardsLeft);
            on.Append($" automation {cardsLeft}");
        }
        var iteration = random.Next(3) == 0;
        if (iteration)
        {
            state.You.Powers = state.You.Powers.With(PowerId.Iteration, amount: 1, data: 0);
            state.History = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Iteration.Name)).Spec.Values().OfType<HookHistory>().Select(history => history.Query).Distinct().ToList();
            on.Append(" iteration");
        }
        var pagestorm = random.Next(3) == 0;
        if (pagestorm)
        {
            state.You.Powers = state.You.Powers.With(PowerId.Pagestorm, amount: 1, data: 0);
            on.Append(" pagestorm");
        }
        var voids = random.Next(0, 4);
        var dazed = random.Next(0, 3);
        var plain = random.Next(0, 5);
        if (voids + dazed + plain == 0) plain = 1;
        var discardVoids = random.Next(0, 2);
        var discardPlain = random.Next(0, 3);
        var pile = new SimDrawPile();
        if (voids > 0) pile.Rest.Add(new SimDrawGroup(VoidCard(iteration, pagestorm), voids));
        if (dazed > 0) pile.Rest.Add(new SimDrawGroup(Dazed(iteration, pagestorm), dazed));
        if (plain > 0) pile.Rest.Add(new SimDrawGroup(Plain, plain));
        if (discardVoids > 0) pile.Discard.Add(new SimDrawGroup(VoidCard(iteration, pagestorm), discardVoids));
        if (discardPlain > 0) pile.Discard.Add(new SimDrawGroup(Plain, discardPlain));
        state.You.Draw = pile;
        if (voids + discardVoids > 0) state.You.Cards = state.You.Cards.With(CardId.Void, amount: voids + discardVoids);
        on.Append($" voids {voids}+{discardVoids} dazed {dazed} plain {plain}+{discardPlain}");
        var teammate = random.Next(4) == 0;
        if (teammate)
        {
            state.Teammates.Add(new SimPlayer
            {
                Hp = 40, MaxHp = 60, HandCount = 4, Energy = 1,
                Draw = new SimDrawPile { Rest = { new SimDrawGroup(VoidCard(iteration: false, pagestorm: false), 1), new SimDrawGroup(Plain, 2) } },
                Cards = CardSet.Empty.With(CardId.Void, amount: 1),
            });
            on.Append(" teammate");
        }
        var spent = 0;
        var before = new List<SimPlay>();
        for (var i = random.Next(0, 3); i > 0; i--)
            if (spent < energy && random.Next(2) == 0) { spent++; before.Add(Card("Your Defend", Who.You, cost: 1, draws: 0)); }
        var left = energy - spent;
        var last = random.Next(teammate ? 5 : 4) switch
        {
            0 => Card("Your Draw 1", Who.You, cost: 0, draws: 1),
            1 when left >= 1 => Card("Your Draw 2", Who.You, cost: 1, draws: 2),
            2 => Card("Your Draw 3", Who.You, cost: 0, draws: 3),
            3 => Card("Your Draw 2 twice", Who.You, cost: 0, draws: 2, plays: 2),
            4 => Card("Teammate's Draw 2", Who.Teammate(teammateIndex: 0), cost: 0, draws: 2),
            _ => Card("Your Draw 1", Who.You, cost: 0, draws: 1),
        };
        return (state, on.ToString(), before, last);
    }

    /// <summary>One generated fight: the plays, then each branch's energy, hand and piles after the last, and its share.</summary>
    private static string Outcome(int index)
    {
        var (start, on, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder($"{on}: " + string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": | ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played.OrderBy(branch => branch.You.Energy).ThenBy(branch => branch.You.HandCount).ThenBy(branch => branch.You.Draw?.Count ?? -1))
        {
            text.Append($"you {branch.You.Energy} hand {branch.You.HandCount} draw {branch.You.Draw?.Count} discard {branch.You.Draw?.DiscardCount}");
            if (branch.Teammates.Count > 0) text.Append($" mate {branch.Teammates[0].Energy} hand {branch.Teammates[0].HandCount}");
            text.Append($" share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}");
            if (branch.Unmodelled != null) text.Append(" ?" + branch.Unmodelled);
            text.Append("; ");
        }
        return text.ToString();
    }
}
