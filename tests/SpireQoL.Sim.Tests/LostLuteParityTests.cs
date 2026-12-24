using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Lost Lute as a fight gives it: 300 generated fights, its power on you at one or two stacks or none, sometimes on a teammate too, melodies (Wah,
/// Cho, Ki) started earlier this turn or none, your draw pile's known top cards and a rest of a few kinds (a hit, a block, a Wah Skill, a card not
/// built) or empty with a discard pile to shuffle in, a play or two before (a plain card, or a melody where the pile's order is known), then the
/// last: a Wah Attack, a Cho or Ki Skill, a card with two melodies, one played twice, a plain Attack, a teammate's Wah. Its tabs by the rules the game
/// shows them by (CardTabs), and each branch's enemies, your block, piles and auto-plays, are written out. Recorded with the hand-written model
/// (Cases/lost-lute-parity.txt, SPIREQOL_RECORD_LOST_LUTE=path writes it): read from its code it gives the same in every scenario.
/// Recorded again (12 scenarios) when several cards auto-played off the draw pile were taken before the first of them is played, as the game takes them.
/// </summary>
public class LostLuteParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "lost-lute-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_LOST_LUTE") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Lost Lute acts: its tab, one card auto-played or more, a branch per card of the rest, a shuffle.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("proc:" + PowerId.LostLute.Name, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("auto 1;", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("auto 2;", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("auto 3;", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("w 0.", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Your plain Attack", StringComparison.Ordinal) && line.Contains("auto 0;", StringComparison.Ordinal));
    }

    private static SimPlay AutoPlayed(string name, SimCardType type, params SimAction[] body)
    {
        var play = new SimPlay { Name = name, AutoPlay = true, HandDelta = 0, TargetId = type == SimCardType.Attack ? 0 : Who.None, IsAttack = type == SimCardType.Attack };
        var card = name == "WahStep" ? new SimCard(name, type) { Tags = new() { SimCardTag.Wah } } : new SimCard(name, type);
        play.Card = new SimCardPlay(card, Who.You, play.TargetId, PlayIndex: 0, PlayCount: 1, AutoPlay: true);
        play.Body.AddRange(body);
        return play;
    }

    private static SimDrawCard Strike() => new("strike")
    {
        FromPile = new SimHandCard
        {
            Name = "StrikeIronclad", IsAttack = true,
            Plays = { AutoPlayed("StrikeIronclad", SimCardType.Attack, new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = new Dictionary<int, decimal> { [0] = 6 }, Fixed = true })) },
        },
    };

    private static SimDrawCard Defend() => new("defend") { FromPile = new SimHandCard { Name = "DefendIronclad", Plays = { AutoPlayed("DefendIronclad", SimCardType.Skill, new GainBlockAction(Times: 1, Base: 5, SimProps.Move)) } } };

    private static SimDrawCard WahStep() => new("wah step") { FromPile = new SimHandCard { Name = "WahStep", Plays = { AutoPlayed("WahStep", SimCardType.Skill, new GainBlockAction(Times: 1, Base: 2, SimProps.Move)) } } };

    private static SimDrawCard Unbuilt() => new("unbuilt");

    private static SimDrawCard AnyCard(Random random) => random.Next(7) switch { 0 or 1 => Strike(), 2 or 3 => Defend(), 4 or 5 => WahStep(), _ => Unbuilt() };

    /// <summary>A card played from its owner's hand, with the melodies given.</summary>
    private static SimPlay FromHand(string name, SimCardType type, int owner, int plays, params SimCardTag[] tags)
    {
        var target = type == SimCardType.Attack ? 0 : Who.None;
        var play = new SimPlay { Name = name, TargetId = target, HandCard = 1, HandDelta = -1, Plays = plays, IsAttack = type == SimCardType.Attack };
        play.Card = new SimCardPlay(new SimCard(name, type) { Tags = tags.ToHashSet() }, owner, Target: target, PlayIndex: 0, PlayCount: plays, AutoPlay: false);
        if (type == SimCardType.Attack) play.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 3, SimProps.Move)));
        return play;
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(9900 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 3);
        for (var i = 0; i < enemies; i++) state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = 300, Hits = new List<int> { 5 }, IntendsToAttack = true });
        state.You.Hp = 50;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 5;
        var lute = random.Next(3);
        if (lute > 0) state.You.Powers = state.You.Powers.With(PowerId.LostLute, lute);
        var teammate = random.Next(3) == 0;
        if (teammate)
        {
            state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
            if (random.Next(2) == 0) state.Teammates[0].Powers = state.Teammates[0].Powers.With(PowerId.LostLute, amount: 1);
        }
        foreach (var tag in new[] { SimCardTag.Wah, SimCardTag.Cho, SimCardTag.Ki })
            if (random.Next(3) == 0) state.You.Turn = state.You.Turn.Add(SimKeys.Plays(PlayStage.Started, tag), delta: 1);
        // Your draw pile: its known top, a rest of a few kinds, or nothing but a discard pile to shuffle in.
        var pile = new SimDrawPile();
        var shape = random.Next(4);
        if (shape != 3) for (var i = random.Next(0, 4); i > 0; i--) pile.Top.Add(AnyCard(random));
        if (shape is 1 or 2) for (var i = random.Next(1, 3); i > 0; i--) pile.Rest.Add(new SimDrawGroup(AnyCard(random), Count: random.Next(1, 3)));
        if (shape == 3 || random.Next(3) == 0) pile.Discard.Add(new SimDrawGroup(random.Next(2) == 0 ? Strike() : Defend(), Count: random.Next(1, 3)));
        state.You.Draw = pile;
        // The plays before: plain ones, or a melody where nothing it plays is a roll (the pile's rest empty).
        SimPlay Pick(bool last)
        {
            var pick = random.Next(last ? 8 : 3);
            if (!last && pick == 2 && pile.Rest.Count > 0) pick = 0;
            return pick switch
            {
                0 => FromHand("Your plain Attack", SimCardType.Attack, Who.You, plays: 1),
                1 => FromHand("Your plain Skill", SimCardType.Skill, Who.You, plays: 1),
                2 => FromHand("Your Wah Attack", SimCardType.Attack, Who.You, plays: 1, SimCardTag.Wah),
                3 => FromHand("Your Cho Skill", SimCardType.Skill, Who.You, plays: 1, SimCardTag.Cho),
                4 => FromHand("Your Ki Skill", SimCardType.Skill, Who.You, plays: 1, SimCardTag.Ki),
                5 => FromHand("Your Wah and Cho Attack", SimCardType.Attack, Who.You, plays: 1, SimCardTag.Wah, SimCardTag.Cho),
                6 => FromHand("Your Ki Attack played twice", SimCardType.Attack, Who.You, plays: 2, SimCardTag.Ki),
                _ => teammate ? FromHand("Teammate's Wah Attack", SimCardType.Attack, Who.Teammate(teammateIndex: 0), plays: 1, SimCardTag.Wah)
                    : FromHand("Your Wah Attack", SimCardType.Attack, Who.You, plays: 1, SimCardTag.Wah),
            };
        }
        var before = Enumerable.Range(0, random.Next(0, 2)).Select(_ => Pick(last: false)).ToList();
        return (state, before, Pick(last: true));
    }

    /// <summary>One generated fight: the plays, the last play's tabs, and each branch's enemies, your block, piles and auto-plays, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder(string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        var outcome = SimEngine.Run(state, last);
        var baseline = SimEngine.Run(state);
        var sources = new List<TabSource>();
        foreach (var player in state.PlayerIds)
            foreach (var power in state.Player(player)!.Powers.Items) sources.Add(new TabSource(power.Name.Name, power.Name.Name, player, OutcomePass: 2));
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, new[] { outcome });
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Number is { } number ? $" {tab.Counted} {number}" : "")}{(tab.Chance != null ? " chance " + tab.Chance : "")} amount {tab.Amount}; ");
        text.Append("| ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played)
        {
            text.Append(System.FormattableString.Invariant($"w {branch.Weight:0.####} "));
            foreach (var enemy in branch.Enemies) text.Append($"e{enemy.Id} {enemy.Hp} ");
            text.Append($"block {branch.You.Block} draw {branch.You.Draw?.Count} discard {branch.You.Draw?.DiscardCount} auto {branch.AutoPlayed}; ");
        }
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
