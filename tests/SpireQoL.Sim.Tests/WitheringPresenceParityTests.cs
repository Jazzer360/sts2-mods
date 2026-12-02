using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Withering Presence as a fight gives it: 300 generated fights, an Aeonglass with one copy for each player (each counting its Target's cards: your
/// copy at one to six cards left, a teammate's at four or more, so a teammate's never completes its count here: the hand-written model followed only
/// yours), sometimes none of yours, one or two teammates or none, your hand of a few cards up to a full one, the Wither's profile read at the board
/// (it hurts you as your turn ends), read Ethereal, or not read, Pillar of Creation on you or not, a play or two before (your Skill, your Attack, one
/// played twice, a teammate's card), then the last. Its tabs by the rules the game shows them by (CardTabs), and each branch's hand, your copy's cards
/// left, the cards acting in your hand as the turn ends, the cards fading, your block, the cards the play logged as made and what you take are written
/// out. Recorded with the hand-written model (Cases/withering-presence-parity.txt, SPIREQOL_RECORD_WITHERING_PRESENCE=path writes it): read from its
/// code it gives the same in every scenario.
/// </summary>
public class WitheringPresenceParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "withering-presence-parity.txt");

    /// <summary>A copy's key as a read model keeps it ("Name@id": its amount, its applier as Data), and one of its own fields.</summary>
    private static string CopyKey(int copy) => PowerId.WitheringPresence.Name + "@" + copy.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private const string CardsLeft = HookField.VarPrefix + "CardsLeft";

    private const string TargetPlayer = "Target.Player";

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_WITHERING_PRESENCE") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Withering Presence acts: its tab, a Wither joining a hand with room, one into a full hand, its count
        // starting over, its Wither hurting you as your turn ends, and a play that only counts it down.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("proc:" + PowerId.WitheringPresence.Name, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("left 6 ", StringComparison.Ordinal) && line.Contains("made 1", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("hand 10 ", StringComparison.Ordinal) && line.Contains("made 1", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("turn end 1 ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("fading 1 ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("left 3 ", StringComparison.Ordinal) && line.Contains("made 0", StringComparison.Ordinal));
    }

    /// <summary>
    /// The copies on the Aeonglass, each its Target's player and its cards left, given to either model: the hand-written one kept your copy's count as
    /// its Data (the adapter read only yours), the read one keeps each copy's own fields.
    /// </summary>
    private static void GiveWitheringPresence(SimState state, IReadOnlyList<(int Player, int Left)> copies)
    {
        if (copies.Count == 0) return;
        var yours = copies.FirstOrDefault(copy => copy.Player == Who.You);
        var powers = SimEngine.PowersOf(state, id: 0);
        if (yours.Left > 0) powers = powers.With(PowerId.WitheringPresence, amount: 6, data: yours.Left);
        else if (SimModels.Get(PowerId.WitheringPresence.Name) is ReadModel) powers = powers.With(PowerId.WitheringPresence, amount: 6);
        SimEngine.SetPowers(state, id: 0, powers);
        var fields = SimEngine.FieldsOf(state, id: 0);
        for (var i = 0; i < copies.Count; i++)
            fields = fields.With(CopyKey(i + 1), amount: 6, DataCreature.Of(id: 0))
                .With(CopyKey(i + 1) + "." + CardsLeft, copies[i].Left)
                .With(CopyKey(i + 1) + "." + TargetPlayer, copies[i].Player);
        SimEngine.SetFields(state, id: 0, fields);
    }

    /// <summary>Your copy's cards left in a branch: its Data (the hand-written model) or the copy aimed at you (the read one); "none" without one.</summary>
    private static string YourCardsLeft(SimState branch)
    {
        if (!SimEngine.PowersOf(branch, id: 0).Has(PowerId.WitheringPresence)) return "none";
        if (SimModels.Get(PowerId.WitheringPresence.Name) is not ReadModel) return SimEngine.PowersOf(branch, id: 0).DataOf(PowerId.WitheringPresence).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var fields = SimEngine.FieldsOf(branch, id: 0);
        for (var copy = 1; fields.Has(CopyKey(copy)); copy++)
            if (fields[CopyKey(copy) + "." + TargetPlayer] == Who.You) return fields[CopyKey(copy) + "." + CardsLeft].ToString(System.Globalization.CultureInfo.InvariantCulture);
        return "none";
    }

    /// <summary>A card played from its owner's hand.</summary>
    private static SimPlay FromHand(string name, SimCardType type, int owner, int plays = 1)
    {
        var target = type == SimCardType.Attack ? 1 : Who.None;
        var play = new SimPlay { Name = name, TargetId = target, HandCard = 1, HandDelta = owner == Who.You ? -1 : 0, Plays = plays, IsAttack = type == SimCardType.Attack };
        play.Card = new SimCardPlay(new SimCard(name, type) { Energy = 1 }, owner, Target: target, PlayIndex: 0, PlayCount: plays, AutoPlay: false);
        if (type == SimCardType.Attack) play.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 3, SimProps.Move)));
        else play.Body.Add(new GainBlockAction(Times: 1, Base: 2, SimProps.Move));
        return play;
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(10100 + index);
        var state = new SimState { TurnNumber = 1 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "Aeonglass", Hp = 300, Hits = new List<int> { 5 }, IntendsToAttack = true });
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "E1", Hp = 300, Hits = new List<int> { 4 }, IntendsToAttack = true });
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = random.Next(4) == 0 ? 10 : random.Next(2, 9);
        if (random.Next(3) == 0) state.You.Powers = state.You.Powers.With(PowerId.PillarOfCreation, amount: 3);
        state.You.MadeCards = random.Next(4) switch
        {
            0 => null,
            1 => new Dictionary<string, SimDrawCard> { [CardId.Wither.Name] = new("wither") { Fading = true } },
            _ => new Dictionary<string, SimDrawCard> { [CardId.Wither.Name] = new("wither") { TurnEnd = new TurnEndCard(CardId.Wither.Name, "Wither", Amount: 3) } },
        };
        var teammates = random.Next(3);
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        var copies = new List<(int Player, int Left)>();
        if (random.Next(5) != 0) copies.Add((Who.You, random.Next(1, 7)));
        for (var i = 0; i < teammates; i++) copies.Add((Who.Teammate(teammateIndex: i), random.Next(4, 7)));
        GiveWitheringPresence(state, copies.OrderBy(_ => random.Next()).ToList());
        SimPlay Pick()
        {
            var pick = random.Next(teammates > 0 ? 5 : 4);
            return pick switch
            {
                0 or 1 => FromHand("Your Skill", SimCardType.Skill, Who.You),
                2 => FromHand("Your Attack", SimCardType.Attack, Who.You),
                3 => FromHand("Your Attack played twice", SimCardType.Attack, Who.You, plays: 2),
                _ => FromHand("Teammate's Skill", SimCardType.Skill, Who.Teammate(teammateIndex: random.Next(teammates))),
            };
        }
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Pick()).ToList();
        return (state, before, Pick());
    }

    /// <summary>One generated fight: the plays, the last play's tabs, and each branch's hand, count, cards in hand, block and what you take, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder(string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        var outcome = SimEngine.Run(state, last);
        var baseline = SimEngine.Run(state);
        var sources = new List<TabSource>();
        foreach (var enemy in state.Enemies)
            foreach (var power in enemy.Powers.Items) sources.Add(new TabSource(power.Name.Name, power.Name.Name, enemy.Id, OutcomePass: 2));
        foreach (var power in state.You.Powers.Items) sources.Add(new TabSource(power.Name.Name, power.Name.Name, Who.You, OutcomePass: 2));
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, new[] { outcome });
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Number is { } number ? $" {tab.Counted} {number}" : "")} amount {tab.Amount}; ");
        text.Append("| ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played)
            text.Append($"hand {branch.You.HandCount} left {YourCardsLeft(branch)} turn end {branch.You.TurnEndCards.Count} fading {branch.You.Fading} block {branch.You.Block} "
                + $"made {branch.Fired[SimKeys.PlayEvent(CardEvent.Generated)]}; ");
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
