using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Unceasing Top, the one model of Hook.AfterHandEmptied, as a card's play shows it and the turn ends with it: 300 generated fights, simulated, read into
/// its tab by the rules the game shows them by (CardTabs: every tab's key, crossing, number, chance, and what the play check holds the play to), with
/// every branch's hand, draw pile and draws written out. Recorded with the hand-written model (Cases/unceasing-top-parity.txt;
/// SPIREQOL_RECORD_HAND_EMPTIED=folder writes it), before the engine told the hook where the game checks your hand (decision #436). Read from its code
/// (decision #573), with its settings row's display configuration (TabShows.Unnumbered: a plain tab with no number, the owner's call), it gives the same
/// in every scenario but the amount its tab keeps for the audits: the cards it drew, its draw's tally, where the hand-written model's trigger kept none.
/// Recorded again for decision #709, the hand after the turn's end alone (its tabs' amounts kept as they were): the plain cards drawn keep no Retain.
/// </summary>
public class HandEmptiedParityTests
{
    private const int Scenarios = 300;
    private const string File = "unceasing-top-parity.txt";

    private static string CasePath(string name) => Path.Combine(AppContext.BaseDirectory, "Cases", name);

    [Fact]
    public void UnceasingTopIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {UnceasingTop(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_HAND_EMPTIED") is { Length: > 0 } folder)
        {
            ParityRecording.Write(Path.Combine(folder, File), actual, CasePath(File), Same);
            return;
        }
        var expected = System.IO.File.ReadAllLines(CasePath(File));
        var differ = actual.Zip(expected).Where(pair => !Same(pair.Second, pair.First)).ToList();
        // Reviewed (decision #573): the read model tallies the cards its draw gives (SimEngine.TallyFor), which its tab keeps as its amount for the audits
        // and doesn't show (a trigger's tab by its row); the hand-written model's trigger kept none. The tab, its number and every branch are the recording's.
        var reviewed = differ.Count(pair => Same(pair.Second, Untallied(pair.First)));
        var changed = differ.Where(pair => !Same(pair.Second, Untallied(pair.First))).Select(pair => $"{pair.Second}\n  now: {pair.First}").ToList();
        Assert.True(expected.Length == actual.Count && changed.Count == 0, $"{File}: changed in {changed.Count} of {actual.Count} scenarios:\n{string.Join("\n", changed.Take(6))}");
        Assert.True(reviewed > 0, "no scenario's tab kept its draw's tally");
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where the model acts, and where it doesn't: a play that empties your hand, one that doesn't, an auto-play at the
        // turn's end that empties it, a teammate beside you (whose top hears only their own plays: CheckForEmptyHand asks the card's owner).
        var lines = Enumerable.Range(0, Scenarios).Select(UnceasingTop).ToList();
        Assert.Contains(lines, line => line.Contains("proc:UnceasingTop ", StringComparison.Ordinal));
        Assert.Contains(lines, line => !line.Contains("proc:UnceasingTop ", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("play 3", StringComparison.Ordinal) && line.Contains("top 1", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("mate hand", StringComparison.Ordinal));
    }

    [Fact]
    public void APotionUsedWithYourHandEmptyDraws()
    {
        // PotionModel.OnUseWrapper ends with CombatManager.CheckForEmptyHand for its owner, after AfterPotionUsed (decision #436): with your hand empty,
        // any potion sets Unceasing Top off; with a card in it, none does.
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 30, Hits = new() { 5 } } } };
        state.You.Hp = 50;
        state.You.MaxHp = 50;
        state.You.Potions = 1;
        state.You.Relics = state.You.Relics.With(RelicId.UnceasingTop, amount: 0);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } };
        var potion = new SimPlay { Name = "BlockPotion", TargetId = Who.You, Potion = new SimPotionUse("BlockPotion", Who.You, Target: Who.You), Body = { new GainBlockAction(Times: 1, Base: 12, SimProps.Unpowered) } };
        var drawn = Assert.Single(SimEngine.Run(state, potion).Branches);
        Assert.True(drawn.Fired.Has(RelicId.UnceasingTop.Name));
        Assert.Equal(1, drawn.You.Drawn);
        state.You.HandCount = 1;
        Assert.False(Assert.Single(SimEngine.Run(state, potion).Branches).Fired.Has(RelicId.UnceasingTop.Name));
    }

    [Fact]
    public void PurityWithACardLeftIsYourChoiceAndAloneEmptiesYourHand()
    {
        // A dev review (report 20261204-235357-caf964): Purity with Royal Gamble beside it in your hand; the owner exhausted Royal Gamble, Purity exhausted
        // itself, the hand emptied and Unceasing Top drew. How many Purity exhausts is yours (decision #406: up to 3, none allowed): with a card it could
        // take, what follows is unknown (the outcome carries why, and the play check counts it), never Unceasing Top's draw or its absence as certain.
        // With no other card in your hand it takes none, certainly, and its own exhaust empties your hand: Unceasing Top draws (CheckForEmptyHand once
        // the card has resolved).
        var state = new SimState { TurnNumber = 3, Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 116, Hits = { 12, 12, 12 } } } };
        state.You.Hp = 56;
        state.You.MaxHp = 81;
        state.You.Energy = 2;
        state.You.HandCount = 2;
        state.You.Relics = state.You.Relics.With(RelicId.UnceasingTop, amount: 0);
        state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 11) } };
        var card = new SimCard(CardId.Purity.Name, SimCardType.Skill) { ExhaustsSelf = true };
        var purity = new SimPlay
        {
            Name = CardId.Purity.Name, TargetId = Who.None, HandCard = 7, HandDelta = -1,
            Card = new SimCardPlay(card, Who.You, Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
            Body = { new TakeFromHandAction(HandTakeWay.Pick) { Event = CardEvent.Exhausted, Most = 3, Leaves = true, ChoosesHowMany = true } },
            After = { new CardEventAction(CardEvent.Exhausted, Count: 1) { Card = card } },
        };
        var chosen = SimEngine.Run(state, purity);
        Assert.All(chosen.Branches, branch => Assert.Equal("you choose how many cards it takes from your hand", branch.Unmodelled));
        state.You.HandCount = 1;
        var alone = Assert.Single(SimEngine.Run(state, purity).Branches);
        Assert.Null(alone.Unmodelled);
        Assert.True(alone.Fired.Has(RelicId.UnceasingTop.Name));
        Assert.Equal(1, alone.You.Drawn);
        Assert.Equal(10, alone.You.Draw!.Count);
    }

    /// <summary>A line with its Unceasing Top tab's amount as the hand-written model's trigger kept it (none).</summary>
    private static string Untallied(string line) =>
        System.Text.RegularExpressions.Regex.Replace(line, @"proc:UnceasingTop plain amount \d+ \d+-\d+;", "proc:UnceasingTop plain amount 0 0-0;");

    /// <summary>A recorded line and the line now, compared with each outcome's branches as the distinct ends they have (branches that end the same may merge or not).</summary>
    private static bool Same(string recorded, string now) => Distinct(recorded) == Distinct(now);

    private static string Distinct(string line) =>
        string.Join(" || ", line.Split(" || ").Select(part => string.Join(" | ", part.Split(" | ").Distinct().Order(StringComparer.Ordinal))));

    /// <summary>A play from your hand: the card leaves it, then draws <paramref name="draws"/> (CardEventAction(Drawn)).</summary>
    private static SimPlay HandPlay(string name, int handCard, int draws, int damage, int target) => new()
    {
        Name = name, IsAttack = damage > 0, HandCard = handCard, HandDelta = -1 + draws, Draws = draws, TargetId = damage > 0 ? target : Who.None,
        Card = new SimCardPlay(new SimCard(name, damage > 0 ? SimCardType.Attack : SimCardType.Skill), Who.You, damage > 0 ? target : Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false),
        Body = damage > 0
            ? new List<SimAction> { ScriptBuilder.Attack(baseDamage: damage) with { TargetId = target }, new CardEventAction(CardEvent.Drawn, draws) }
            : new List<SimAction> { new CardEventAction(CardEvent.Drawn, draws) },
    };

    /// <summary>A Strike in your hand as the adapter builds one for an auto-play (Stampede's at the turn's end).</summary>
    private static SimHandCard Strike(int id) => new()
    {
        Id = id, Name = "StrikeIronclad", IsAttack = true, Cost = 1, LocalCost = 1, Card = new SimCard("StrikeIronclad", SimCardType.Attack),
        Plays = { new SimPlay { Name = "StrikeIronclad", IsAttack = true, TargetId = 0, HandCard = id, HandDelta = -1,
            Card = new SimCardPlay(new SimCard("StrikeIronclad", SimCardType.Attack), Who.You, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: true),
            Body = { ScriptBuilder.Attack(baseDamage: 6) with { TargetId = 0 } } } },
    };

    /// <summary>One generated fight with Unceasing Top and a play: its tabs and every branch's end, as text.</summary>
    private static string UnceasingTop(int index)
    {
        var random = new Random(6900 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 3);
        for (var i = 0; i < enemies; i++)
        {
            var enemy = new SimEnemy { Id = i, Name = $"E{i}", Hp = random.Next(10, 50), Hits = Enumerable.Range(0, random.Next(0, 3)).Select(_ => random.Next(1, 12)).ToList() };
            enemy.Intent = enemy.Hits.Select(hit => new IntentHit(Base: hit)).ToList();
            enemy.IntendsToAttack = enemy.Hits.Count > 0;
            state.Enemies.Add(enemy);
        }
        state.You.Hp = random.Next(20, 60);
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = random.Next(1, 4);
        if (random.Next(5) != 0) state.You.Relics = state.You.Relics.With(RelicId.UnceasingTop, amount: 0);
        // A draw pile read (some plain cards, or none left), or none read (draws counted as they come).
        switch (random.Next(3))
        {
            case 0: state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: random.Next(1, 6)) } }; break;
            case 1: state.You.Draw = new SimDrawPile(); break;
        }
        if (random.Next(3) == 0)
        {
            var teammate = new SimPlayer { Hp = random.Next(20, 50), MaxHp = 60, HandCount = random.Next(0, 3), Energy = 2 };
            if (random.Next(2) == 0) teammate.Relics = teammate.Relics.With(RelicId.UnceasingTop, amount: 0);
            state.Teammates.Add(teammate);
        }
        var kind = random.Next(4);
        var target = random.Next(enemies);
        SimPlay? play = kind switch
        {
            0 => HandPlay("StrikeIronclad", handCard: 7, draws: 0, damage: random.Next(3, 10), target),
            1 => HandPlay("PommelStrike", handCard: 7, draws: random.Next(1, 3), damage: random.Next(3, 10), target),
            2 => HandPlay("Defend", handCard: 7, draws: 0, damage: 0, target),
            _ => null,
        };
        // Stampede plays a Strike from your hand as your turn ends: the last one empties it.
        if (kind == 3)
        {
            state.You.Stampede = 1;
            state.You.AutoHand = Enumerable.Range(0, state.You.HandCount).Select(card => Strike(id: 20 + card)).ToList();
        }
        var outcomes = new[] { play == null ? SimEngine.Run(state) : SimEngine.Run(state, play) };
        var baseline = SimEngine.Run(state);
        // Its settings row's display configuration, as the game shows it (decision #573: a plain tab with no amount).
        var shows = TabRowsFile.ShowsOf(RelicId.UnceasingTop.Name);
        var sources = new List<TabSource> { new(RelicId.UnceasingTop.Name, RelicId.UnceasingTop.Name, Owner: null, OutcomePass: 1, shows) };
        if (state.Teammates.Count > 0 && state.Teammates[0].Relics.Has(RelicId.UnceasingTop))
            sources.Add(new TabSource(RelicId.UnceasingTop.Name, RelicId.UnceasingTop.Name, Who.Teammate(teammateIndex: 0), OutcomePass: 1, shows));
        var text = new StringBuilder();
        text.Append($"play {kind}; ");
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, outcomes);
        TabParityText.AppendTabs(text, tabs);
        text.Append("| ends ");
        text.Append(string.Join(" | ", outcomes[0].Branches.Select(branch =>
        {
            var end = new StringBuilder();
            foreach (var enemy in state.Enemies) end.Append(branch.Enemy(enemy.Id) is { } after ? $"e{enemy.Id} {after.Hp}; " : $"e{enemy.Id} -; ");
            end.Append($"you {branch.You.Hp} hand {branch.You.HandCount} drawn {branch.You.Drawn} pile {branch.You.Draw?.Count.ToString() ?? "-"} top {branch.FiredAny[RelicId.UnceasingTop.Name]}; ");
            foreach (var teammate in branch.Teammates)
                end.Append($"mate hand {teammate.HandCount} mate top {branch.FiredAny[SimKeys.Owned(RelicId.UnceasingTop.Name, Who.Teammate(teammateIndex: 0))]}; ");
            if (branch.Unmodelled != null) end.Append(" ?" + branch.Unmodelled);
            return end.ToString();
        })));
        return text.ToString();
    }
}
