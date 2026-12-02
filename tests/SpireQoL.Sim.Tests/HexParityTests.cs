using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Hex as a fight gives it: 300 generated fights, Hex cast on you by Spectral Knight or on no one, your hand's cards Ethereal only through Hex, Ethereal
/// of their own, and neither, Charon's Ashes and Feel No Pain hearing each Ethereal exhaust, sometimes Stampede with a Strike in your hand, a play or two
/// before (your Strike at the caster or the other enemy, a Hexed card played, Sculpting Strike's pick, a draw from a pile with Hexed cards), then the last
/// (a Strike at either, a Hexed Strike, a Defend). Each branch's enemies and block after the last play, and what you take and each enemy's death as the
/// turn ends, are written out. Recorded with the adapter's count of the cards Ethereal only through Hex and the enemy that cast it (Cases/hex-parity.txt,
/// SPIREQOL_RECORD_HEX=path writes it).
/// </summary>
public class HexParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "hex-parity.txt");

    [Fact]
    public void TheFightIsWhatTheHexCountGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_HEX") is { Length: > 0 } recordTo)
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
        // The recording is only a proof where Hex acts: its cards exhausting while its caster lives, kept once a play kills it, and the cards Ethereal of
        // their own exhausting either way.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.StartsWith("hex 2", StringComparison.Ordinal) && line.Contains("Strike at the caster", StringComparison.Ordinal)
            && line.Contains("caster dead 1", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("hex 2", StringComparison.Ordinal) && line.Contains("then Defend", StringComparison.Ordinal)
            && line.Contains("other dead 1", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("Draw", StringComparison.Ordinal) && line.StartsWith("hex", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("Stampede", StringComparison.Ordinal) && line.StartsWith("hex", StringComparison.Ordinal));
    }

    /// <summary>Hexed cards in your hand: Ethereal only through Hex, cast by <paramref name="caster"/> (decision #481: Hex on you, the cards by their facts).</summary>
    private static void Hexed(SimState state, int caster, int cards) => SimHexTests.Hexed(state, caster, cards);

    /// <summary>A Hexed card in your draw pile: Ethereal only through Hex once drawn.</summary>
    private static SimDrawCard HexedInDrawPile() => new("hexed defend") { Fading = true, KeywordFading = SimHexTests.HexedCard() };

    /// <summary>A Hexed card played from your hand: it's no longer there to exhaust.</summary>
    private static SimPlay HexedLeaves(SimPlay play)
    {
        play.FadingDelta = -1;
        play.KeywordFadingLeaves = SimHexTests.HexedCard();
        return play;
    }

    private static SimPlay Strike(string name, int target, int damage) => new()
    {
        Name = name, IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = target, HitDamage = { [target] = damage }, Hits = 1, HandCard = 1, HandDelta = -1,
    };

    private static SimPlay Defend() => new() { Name = "Defend", HandCard = 2, HandDelta = -1, TargetId = Who.None, Body = { new GainBlockAction(Times: 1, Base: 5, SimProps.Move) } };

    private static SimPlay SculptingStrike() => new() { Name = "SculptingStrike", HandCard = 3, HandDelta = -1, Body = { new EtherealInHandAction() } };

    private static SimPlay Draw() => new() { Name = "Draw", HandCard = 4, HandDelta = -1, Draws = 1, Body = { new CardEventAction(CardEvent.Drawn, 1) } };

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(8410 + index);
        var state = new SimState { TurnNumber = 1 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "SpectralKnight", Hp = random.Next(3, 14), Hits = new List<int> { random.Next(5, 12) }, Intent = new() { new(Base: 8) }, IntendsToAttack = true });
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "MagiKnight", Hp = random.Next(3, 16), Hits = new List<int> { random.Next(10, 30) }, Intent = new() { new(Base: 20) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        if (random.Next(3) != 0) state.WithRelic(Who.You, RelicId.CharonsAshes, "Damage", value: 3);
        if (random.Next(3) == 0) state.You.Powers = state.You.Powers.With(PowerId.FeelNoPain, amount: 3);
        var hex = random.Next(4) != 0;
        var hexed = hex ? random.Next(0, 4) : 0;
        var own = random.Next(0, 3);
        var plain = random.Next(0, 3);
        state.You.HandCount = hexed + own + plain + 3;
        state.You.Fading = hexed + own;
        if (hex) Hexed(state, caster: 0, hexed);
        if (random.Next(3) == 0)
            state.You.Draw = new SimDrawPile { Rest = { new SimDrawGroup(hex ? HexedInDrawPile() : new SimDrawCard("defend"), Count: random.Next(1, 3)), new SimDrawGroup(new SimDrawCard("plain"), Count: random.Next(1, 3)) } };
        if (random.Next(4) == 0)
        {
            state.You.Stampede = 1;
            state.You.AutoHand = new()
            {
                new SimHandCard { Id = 11, Name = "Strike", IsAttack = true, Cost = 1, Plays = { AutoStrike(target: 0), AutoStrike(target: 1) } },
            };
        }
        SimPlay Before() => random.Next(hexed > 0 ? 5 : 4) switch
        {
            0 => Strike("Strike at the caster", target: 0, damage: 9),
            1 => Strike("Strike at the other", target: 1, damage: 9),
            2 => SculptingStrike(),
            3 when state.You.Draw != null => Draw(),
            3 => Defend(),
            _ => HexedLeaves(Strike("Hexed Strike at the other", target: 1, damage: 6)),
        };
        var before = Enumerable.Range(0, random.Next(0, 3)).Select(_ => Before()).ToList();
        // At most one Hexed card played before the last, and the last only where one is left.
        var playedHexed = before.Count(play => play.KeywordFadingLeaves != null);
        if (playedHexed > 1) before = before.Where(play => play.KeywordFadingLeaves == null).ToList();
        var last = random.Next(hexed - Math.Min(1, playedHexed) > 0 ? 4 : 3) switch
        {
            0 => Strike("Strike at the caster", target: 0, damage: 9),
            1 => Strike("Strike at the other", target: 1, damage: 9),
            2 => Defend(),
            _ => HexedLeaves(Strike("Hexed Strike at the caster", target: 0, damage: 6)),
        };
        return (state, hex ? $"hex {hexed} own {own} plain {plain}" : $"no hex own {own} plain {plain}", before, last);
    }

    private static SimPlay AutoStrike(int target)
    {
        var play = Strike("Stampede's Strike", target, damage: 9);
        play.HandCard = 11;
        return play;
    }

    /// <summary>One generated fight: the plays, each branch's enemies and block after the last, and what you take and each enemy's death, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, on, before, last) = Scenario(index);
        // The plays before and the last as one script: a draw before the last branches.
        var script = new SimScript { Name = "plays" };
        foreach (var play in before.Append(last)) script.Actions.AddRange(SimScript.Of(play).Actions);
        var text = new StringBuilder($"{on}{(start.You.Stampede > 0 ? " Stampede" : "")}{(start.You.Draw != null ? " drawing" : "")}: "
                                     + string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        SimEngine.RunScriptTo(start, script, out var played, out _);
        foreach (var branch in played)
            text.Append($"enemies {branch.Enemies[0].Hp},{branch.Enemies[1].Hp} block {branch.You.Block} fading {branch.You.Fading} share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}; ");
        text.Append("| ");
        var outcome = SimEngine.Run(start, script);
        text.Append($"caster dead {outcome.DeadChance(enemyId: 0).ToString("0.####", CultureInfo.InvariantCulture)} other dead {outcome.DeadChance(enemyId: 1).ToString("0.####", CultureInfo.InvariantCulture)} ");
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
