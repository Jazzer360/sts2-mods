using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Chemical X as a fight gives it: 300 generated fights, Chemical X on you, on a teammate, on both or on no one, sometimes a teammate, a play or two
/// before (your Strike, your X-cost Whirlwind, a teammate's Whirlwind), then the last: your Whirlwind (energy X) at none to three energy, your Stardust
/// (star X), your Strike, your Whirlwind auto-played, your Whirlwind played twice, a teammate's Whirlwind. Its tabs by the rules the game shows them
/// by (CardTabs), each branch's firings of it (yours and the teammate's) and the enemy after the last play, and what you take as the turn ends,
/// are written out. Recorded with the hand-written model (Cases/chemical-x-parity.txt, SPIREQOL_RECORD_CHEMICAL_X=path writes it). Read from its
/// code (decision #489), the tabs are the same in every scenario, and so is the rest but a card played twice, which sets it off on each play (a fix).
/// </summary>
public class ChemicalXParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "chemical-x-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHandWrittenModelGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_CHEMICAL_X") is { Length: > 0 } recordTo)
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
            // Read from its code (decision #489), it acts where its X pass changes the X of the card played, which each play's OnPlay resolves
            // (CardModel.ResolveEnergyXValue, as its BeforeCardPlayed flashes on each play): a card played twice sets it off twice, where the hand-written
            // model fired on the first play only. Its tab, and everything else, are the recording's.
            if (actual[scenario].Contains(" then Your Whirlwind twice:", StringComparison.Ordinal)
                && actual[scenario].Replace("you fired 2", "you fired 1", StringComparison.Ordinal) == expected[scenario])
            {
                reviewed++;
                continue;
            }
            changed.Add($"{expected[scenario]}\n  now: {actual[scenario]}");
        }
        Assert.True(changed.Count == 0, $"the outcomes changed in {changed.Count} of {actual.Count} scenarios:\n{string.Join("\n", changed.Take(8))}");
        Assert.True(reviewed > 0, "no scenario's replay set it off once more");
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where Chemical X acts: its tab on your X-cost card (energy or stars, played, auto-played or twice), none on your
        // Strike, none on a teammate's X-cost card, and a teammate's own on theirs.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        foreach (var card in new[] { "Your Whirlwind", "Your Stardust", "Your auto-played Whirlwind", "Your Whirlwind twice" })
            Assert.Contains(lines, line => line.StartsWith("on you", StringComparison.Ordinal) && line.Contains($"then {card}:", StringComparison.Ordinal)
                && line.Contains("proc:" + RelicId.ChemicalX.Name, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("on you", StringComparison.Ordinal) && line.Contains("then Your Strike:", StringComparison.Ordinal)
            && !line.Contains("proc:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("on you", StringComparison.Ordinal) && line.Contains("then Teammate's Whirlwind:", StringComparison.Ordinal)
            && !line.Contains("proc:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("then Teammate's Whirlwind:", StringComparison.Ordinal) && line.Contains("teammate fired 1", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("on no one", StringComparison.Ordinal) && line.Contains("then Your Whirlwind:", StringComparison.Ordinal));
    }

    /// <summary>A card played from its owner's hand: a Strike, or an X-cost Whirlwind (energy) or Stardust (stars), auto-played or played twice.</summary>
    private static SimPlay FromHand(string name, int owner, int spent = 1, bool costsX = false, bool starCostX = false, int plays = 1, bool autoPlay = false)
    {
        var play = new SimPlay { Name = name, TargetId = 0, HandCard = 1, HandDelta = owner == Who.You && !autoPlay ? -1 : 0, IsAttack = true, Plays = plays, AutoPlay = autoPlay };
        var card = new SimCard(name, SimCardType.Attack) { Energy = starCostX ? 0 : spent, CostsX = costsX, Stars = starCostX ? spent : 0, StarCostX = starCostX };
        play.Card = new SimCardPlay(card, owner, Target: 0, PlayIndex: 0, PlayCount: plays, AutoPlay: autoPlay);
        if (spent > 0 && !starCostX && !autoPlay) play.Before.Add(new CardEventAction(CardEvent.EnergySpent, spent) { Player = owner });
        // Its hits as the adapter reads them: the X its play resolves (through Hook.ModifyXValue, live), one for a Strike.
        play.Body.Add(new AttackAction(Hits: costsX || starCostX ? Math.Max(0, spent) : 1, SimPlay.Target.Single, new DamageSpec(Base: 5, SimProps.Move)));
        return play;
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(8700 + index);
        var state = new SimState { TurnNumber = 2 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 200, Hits = new List<int> { 9 }, Intent = new() { new(Base: 9) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.HandCount = 6;
        var energy = random.Next(0, 4);
        state.You.Energy = energy;
        var teammate = random.Next(3) != 0;
        if (teammate) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        var holders = random.Next(teammate ? 4 : 2);
        var onYou = holders is 1 or 3;
        var onTeammate = holders is 2 or 3;
        if (onYou) state.You.Relics = state.You.Relics.With(RelicId.ChemicalX, amount: 0, data: 0);
        if (onTeammate) state.Teammates[0].Relics = state.Teammates[0].Relics.With(RelicId.ChemicalX, amount: 0, data: 0);
        SimPlay Before() => random.Next(teammate ? 3 : 2) switch
        {
            0 => FromHand("Your Strike", Who.You, spent: 0),
            1 => FromHand("Your Whirlwind", Who.You, spent: 0, costsX: true),
            _ => FromHand("Teammate's Whirlwind", Who.Teammate(teammateIndex: 0), spent: 2, costsX: true),
        };
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Before()).ToList();
        var last = random.Next(teammate ? 6 : 5) switch
        {
            0 => FromHand("Your Whirlwind", Who.You, spent: energy, costsX: true),
            1 => FromHand("Your Stardust", Who.You, spent: random.Next(0, 4), starCostX: true),
            2 => FromHand("Your Strike", Who.You, spent: Math.Min(1, energy)),
            3 => FromHand("Your auto-played Whirlwind", Who.You, spent: energy, costsX: true, autoPlay: true),
            4 => FromHand("Your Whirlwind twice", Who.You, spent: energy, costsX: true, plays: 2),
            _ => FromHand("Teammate's Whirlwind", Who.Teammate(teammateIndex: 0), spent: 2, costsX: true),
        };
        var on = (onYou, onTeammate) switch { (true, true) => "on both", (true, false) => "on you", (false, true) => "on the teammate", _ => "on no one" };
        return (state, $"{on} energy {energy}{(teammate ? " teammate" : "")}", before, last);
    }

    /// <summary>One generated fight: the plays, the last play's tabs, each branch's firings and enemy, and what you take, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, on, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder($"{on}: " + string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        var outcome = SimEngine.Run(state, last);
        var baseline = SimEngine.Run(state);
        var sources = new List<TabSource>();
        foreach (var player in state.PlayerIds)
            foreach (var relic in state.Player(player)!.Relics.Items) sources.Add(new TabSource(relic.Name.Name, relic.Name.Name, player, OutcomePass: 1, Shows: TabRowsFile.ShowsOf(relic.Name.Name)));
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, new[] { outcome });
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Chance != null ? " chance " + tab.Chance : "")}; ");
        text.Append("| ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played)
        {
            text.Append($"you fired {branch.FiredAny[RelicId.ChemicalX.Name]}");
            if (branch.Teammates.Count > 0) text.Append($" teammate fired {branch.FiredAny[SimKeys.Logged(RelicId.ChemicalX.Name, Who.Teammate(teammateIndex: 0))]}");
            text.Append($" enemy {branch.Enemies[0].Hp} share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}; ");
        }
        text.Append("| ");
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
