using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Cho Limbs' and Coda's own cost as a fight gives it: 300 generated fights, one or two enemies, Simpleton on you, a Cho Limbs or a Coda or both in your
/// piles (sometimes one in a teammate's, who may have played a Wah), a play or two before (your Wah, Cho or Ki, your Strike, a teammate's Wah), then the
/// turn's end with a hand of two or three of a Strike, a Defend, a Cho Limbs (2), a Coda (6 or 3) and a free card: each hand card's live cost, and each
/// branch of Simpleton's pick (its chance, the enemies, your block, what's unknown). The simulator had no rule of its own for them (a board with either
/// had every hand card's cost unknown), so the recording is the game's rule frozen beside the engine: each hand card's cost taken off as its code takes it
/// (OracleCost, from ChoLimbs and Coda's TryModifyEnergyCostInCombat and MelodyCmd) on a board without them as listeners (Cases/melody-cost-parity.txt,
/// SPIREQOL_RECORD_MELODY_COST=path writes it). Their cost pass read from their code as card listeners (decision #540) gives the same.
/// </summary>
public class MelodyCostParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "melody-cost-parity.txt");

    [Fact]
    public void TheFightIsWhatTheGamesRuleGives()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario, oracle: false)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_MELODY_COST") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario, oracle: true)}").ToList(), ParityPath);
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
        // The recording is only a proof where the passes act: Cho Limbs at 0 after a Wah or a Ki and at 2 without, Coda at 6, 4 and 2, a 3-cost Coda at 3,
        // 1 and 0, a teammate's Wah that leaves yours at 2, and a hand where that makes it the cheapest (Cho Limbs at 0 beside a Strike or a Defend at 1).
        var lines = Enumerable.Range(0, Scenarios).Select(scenario => Outcome(scenario, oracle: false)).ToList();
        bool Costs(string line, string cost) => line.Contains($"costs: {cost}", StringComparison.Ordinal) || line.Contains($", {cost},", StringComparison.Ordinal) || line.Contains($", {cost}:", StringComparison.Ordinal);
        foreach (var cost in new[] { "Cho Limbs 0", "Cho Limbs 2", "Coda 6", "Coda 4", "Coda 2", "Coda3 3", "Coda3 1", "Coda3 0" }) Assert.Contains(lines, line => Costs(line, cost));
        Assert.Contains(lines, line => line.Contains("Teammate's Wah", StringComparison.Ordinal) && Costs(line, "Cho Limbs 2"));
        Assert.Contains(lines, line => Costs(line, "Cho Limbs 0") && (Costs(line, "Strike 1") || Costs(line, "Defend 1")) && !Costs(line, "Free 0"));
        Assert.All(lines, line => Assert.DoesNotContain("?", line, StringComparison.Ordinal));
    }

    private static SimCardPlay CardOf(string name, SimCardType type, int owner, params SimCardTag[] tags) =>
        new(new SimCard(name, type) { Tags = tags.ToHashSet(), Energy = 1 }, owner, Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false);

    private static SimHandCard Hand(int id, string name, SimCardType type, int cost, SimPlay play) => new()
    {
        Id = id, Name = name, IsAttack = type == SimCardType.Attack, Cost = cost, LocalCost = cost, Card = new SimCard(name, type), Plays = { play },
    };

    /// <summary>One generated fight: its board (Simpleton's hand on it) and the plays before the turn's end.</summary>
    private static (SimState State, List<SimPlay> Before) Scenario(int index)
    {
        var random = new Random(20000 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 3);
        for (var i = 0; i < enemies; i++)
            state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = new[] { 5, 8, 30, 60 }[random.Next(4)], Hits = new List<int> { 5 }, Intent = new() { new(Base: 5) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.Simpleton = 1;
        var which = random.Next(3);
        if (which != 1) state.You.Cards = state.You.Cards.With(CardId.ChoLimbs, amount: 1 + random.Next(2));
        if (which != 0) state.You.Cards = state.You.Cards.With(CardId.Coda, amount: 1);
        var teammate = random.Next(3) == 0;
        if (teammate)
        {
            var mate = new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 1 };
            if (random.Next(2) == 0) mate.Cards = mate.Cards.With(CardId.ChoLimbs, amount: 1);
            state.Teammates.Add(mate);
        }
        SimPlay Before()
        {
            switch (random.Next(teammate ? 6 : 5))
            {
                case 0:
                {
                    var play = new SimPlay { Name = "Your Wah", TargetId = 0, HandCard = 1, HandDelta = -1, IsAttack = true, Card = CardOf("Your Wah", SimCardType.Attack, Who.You, SimCardTag.Wah) };
                    play.Body.Add(new AttackAction(1, SimPlay.Target.Single, new DamageSpec(Base: 2, SimProps.Move)));
                    return play;
                }
                case 1:
                {
                    var play = new SimPlay { Name = "Your Cho", HandCard = 1, HandDelta = -1, Card = CardOf("Your Cho", SimCardType.Skill, Who.You, SimCardTag.Cho) };
                    play.Body.Add(new GainBlockAction(Times: 1, Base: 3, SimProps.Move));
                    return play;
                }
                case 2:
                {
                    var play = new SimPlay { Name = "Your Ki", HandCard = 1, HandDelta = -1, Card = CardOf("Your Ki", SimCardType.Skill, Who.You, SimCardTag.Ki) };
                    play.Body.Add(new GainBlockAction(Times: 1, Base: 2, SimProps.Move));
                    return play;
                }
                case 3 or 4:
                {
                    var play = new SimPlay { Name = "Your Strike", TargetId = 0, HandCard = 1, HandDelta = -1, IsAttack = true, Card = CardOf("Your Strike", SimCardType.Attack, Who.You) };
                    play.Body.Add(new AttackAction(1, SimPlay.Target.Single, new DamageSpec(Base: 1, SimProps.Move)));
                    return play;
                }
                default:
                {
                    var play = new SimPlay { Name = "Teammate's Wah", TargetId = 0, HandCard = 1, HandDelta = 0, IsAttack = true, Card = CardOf("Teammate's Wah", SimCardType.Attack, Who.Teammate(teammateIndex: 0), SimCardTag.Wah) };
                    play.Body.Add(new AttackAction(1, SimPlay.Target.Single, new DamageSpec(Base: 2, SimProps.Move)));
                    return play;
                }
            }
        }
        var before = Enumerable.Range(0, random.Next(0, 4)).Select(_ => Before()).ToList();
        var at = random.Next(enemies);
        var pool = new List<SimHandCard>
        {
            Hand(id: 11, "Strike", SimCardType.Attack, cost: 1, new SimPlay { Name = "Strike", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = at, HitDamage = { [at] = 6 }, Hits = 1, HandCard = 11, HandDelta = -1 }),
            Hand(id: 12, "Defend", SimCardType.Skill, cost: 1, new SimPlay { Name = "Defend", BlockAmount = 5, BlockGains = 1, HandCard = 12, HandDelta = -1 }),
            Hand(id: 15, "Free", SimCardType.Skill, cost: 0, new SimPlay { Name = "Free", BlockAmount = 1, BlockGains = 1, HandCard = 15, HandDelta = -1 }),
        };
        if (state.You.Cards[CardId.ChoLimbs] > 0)
            pool.Add(Hand(id: 13, CardId.ChoLimbs.Name, SimCardType.Skill, cost: 2, new SimPlay { Name = "Cho Limbs", BlockAmount = 5, BlockGains = 2, HandCard = 13, HandDelta = -1 }));
        if (state.You.Cards[CardId.Coda] > 0)
        {
            // A Coda whose cost something else lowered to 3 (its originalCost: the cost before the listeners' pass) or its own 6.
            var cost = random.Next(2) == 0 ? 6 : 3;
            pool.Add(Hand(id: 14, CardId.Coda.Name, SimCardType.Attack, cost, new SimPlay { Name = cost == 6 ? "Coda" : "Coda3", IsAttack = true, HitTarget = SimPlay.Target.Single, TargetId = at, HitDamage = { [at] = 40 }, Hits = 1, HandCard = 14, HandDelta = -1 }));
        }
        // The cards it may pick from: two or three of them, a Cho Limbs or a Coda among them where you have one.
        var hand = pool.Where(card => card.Name is "ChoLimbs" or "Coda").Take(1).Concat(pool.Where(card => card.Name is not ("ChoLimbs" or "Coda")).OrderBy(_ => random.Next()).Take(1))
            .Concat(pool.OrderBy(_ => random.Next()).Take(random.Next(0, 2))).DistinctBy(card => card.Id).ToList();
        state.You.AutoHand = hand;
        return (state, before);
    }

    /// <summary>
    /// The game's own rule for a hand card's cost (ChoLimbs.TryModifyEnergyCostInCombat: card == this, originalCost above 0, a Wah or a Ki played this
    /// turn by its owner, 2 off; Coda's: 2 * MelodyCmd.MelodiesThisTurn off; both never below 0), frozen beside the engine: a copy of its class in its
    /// owner's piles answers for it.
    /// </summary>
    private static int OracleCost(SimState board, SimHandCard card)
    {
        var cost = card.LocalCost!.Value;
        bool Played(SimCardTag tag) => board.You.Turn[SimKeys.Plays(PlayStage.Started, tag)] > 0;
        if (cost <= 0) return cost;
        if (card.Name == CardId.ChoLimbs.Name && board.You.Cards[CardId.ChoLimbs] > 0 && (Played(SimCardTag.Wah) || Played(SimCardTag.Ki))) return Math.Max(0, cost - 2);
        var melodies = new[] { SimCardTag.Wah, SimCardTag.Cho, SimCardTag.Ki }.Count(Played);
        if (card.Name == CardId.Coda.Name && board.You.Cards[CardId.Coda] > 0 && melodies > 0) return Math.Max(0, cost - 2 * melodies);
        return cost;
    }

    /// <summary>
    /// One generated fight: the plays, each hand card's live cost, then each branch of the turn's end. <paramref name="oracle"/>: the game's rule frozen
    /// beside the engine (OracleCost), on the board without Cho Limbs and Coda as listeners.
    /// </summary>
    private static string Outcome(int index, bool oracle)
    {
        var (start, before) = Scenario(index);
        var board = PlayedBoard.After(start, before);
        if (oracle)
        {
            var costs = board.You.AutoHand!.Select(card => OracleCost(board, card)).ToList();
            board.You.Cards = CardSet.Empty;
            foreach (var mate in board.Teammates) mate.Cards = CardSet.Empty;
            board.You.AutoHand = board.You.AutoHand!.Select((card, place) => Hand(card.Id, card.Name, card.IsAttack ? SimCardType.Attack : SimCardType.Skill, costs[place], card.Plays[0])).ToList();
        }
        var text = new StringBuilder(string.Join(", ", before.Select(play => play.Name)) + " then the turn's end; costs: ");
        text.Append(string.Join(", ", board.You.AutoHand!.Select(card => $"{card.Plays[0].Name} {SimEngine.HandCost(board, Who.You, card)?.ToString() ?? "?"}")));
        text.Append(": ");
        foreach (var branch in SimEngine.Run(board).Branches)
        {
            text.Append($"{branch.Weight:0.###} you block {branch.You.Block}");
            foreach (var enemy in branch.Enemies) text.Append($" E{enemy.Id} {enemy.Hp}");
            if (branch.Unmodelled != null) text.Append(" ?" + branch.Unmodelled);
            text.Append("; ");
        }
        return text.ToString();
    }
}
