using System.Text.Json;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Replays recorded situations (Cases/*.json): a simulator start state, usually copied from an error
/// report's "Simulator start state", and what actually happened in the game. Each case reruns the
/// simulator offline and checks that what happened is something it allows:
///  - the replay fails: the simulator's rules are wrong for this situation (fix the rule; the case
///    stays as the regression test);
///  - the replay passes but the game reported a mismatch: the adapter (reading the game) or the audit's
///    comparison is wrong, not the simulator.
/// Expectation fields (all optional): takenMin/takenMax (HP you lose), deadBeforeActing and
/// aliveBeforeActing (enemy ids, every branch), hpAtTurnEnd ({ id: [min, max] }), throughBlock
/// ({ id: [min, max] }), teammateTaken (HP each teammate loses: { teammate index: [min, max] }), youDie (in every branch, or in none),
/// hpAfterPlay ({ id: [min, max] }) and handAfterPlay ([min, max]: the cards in your hand), as the play leaves the board (a case with a "play"),
/// playFiredInAll and playFiredInNone (what the play set off: model names, in every branch or in none; a case with a "play").
/// A case's "play" (a play check's report: its sim_play, decision #853) is played from the state before the turn's end.
/// </summary>
public class ReplayTests
{
    public static IEnumerable<object[]> Cases()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Cases");
        return Directory.Exists(dir)
            ? Directory.GetFiles(dir, "*.json").Order().Select(file => new object[] { Path.GetFileName(file) })
            : Enumerable.Empty<object[]>();
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ReplayMatchesWhatHappened(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cases", file)));
        var root = doc.RootElement;
        var state = SimState.FromJson(root.GetProperty("state").GetRawText());
        // A potion report's (decision #566): the potion drunk first, its powers as its code applies them (Snapshots/potion-uses.txt), the turn after it.
        var potion = root.TryGetProperty("potion", out var drunk) ? Potion(drunk) : null;
        // A play check's report (decision #853): the card's play at the aim it was played at, as the board built it.
        var play = root.TryGetProperty("play", out var played) ? SimPlay.FromJson(played.GetRawText()) : null;
        var outcome = SimEngine.Run(state, potion ?? play);
        var expect = root.GetProperty("expect");
        // Each enemy's intent as the potion leaves it (the potion check's "after potion enemy intent": each hit's damage on you).
        if (potion != null && expect.TryGetProperty("intentAfter", out var intents))
        {
            SimEngine.ApplyPlayTo(state, potion, out var after, out _);
            var branch = Assert.Single(after);
            foreach (var jsonProperty in intents.EnumerateObject())
            {
                var enemy = branch.Enemy(int.Parse(jsonProperty.Name))!;
                var hits = Enumerable.Range(0, enemy.Intent!.Count).Select(hit => SimEngine.IntentDamage(branch, enemy, hit, Who.You)).ToList();
                Assert.Equal(jsonProperty.Value.EnumerateArray().Select(hit => hit.GetInt32()).ToList(), hits);
            }
        }

        // The board as the card's play leaves it (a play check's "after play" lines).
        if (play != null && (expect.TryGetProperty("hpAfterPlay", out _) || expect.TryGetProperty("handAfterPlay", out _)))
        {
            SimEngine.ApplyPlayTo(state, play, out var after, out _);
            if (expect.TryGetProperty("hpAfterPlay", out var hpAfter))
                foreach (var jsonProperty in hpAfter.EnumerateObject())
                {
                    var hp = after.Select(branch => branch.Enemy(int.Parse(jsonProperty.Name))!.Hp).ToList();
                    Assert.Equal((jsonProperty.Value[0].GetInt32(), jsonProperty.Value[1].GetInt32()), (hp.Min(), hp.Max()));
                }
            if (expect.TryGetProperty("handAfterPlay", out var handAfter))
                Assert.Equal((handAfter[0].GetInt32(), handAfter[1].GetInt32()), (after.Min(branch => branch.You.HandCount), after.Max(branch => branch.You.HandCount)));
        }

        if (expect.TryGetProperty("takenMin", out var tmin)) Assert.Equal(tmin.GetInt32(), outcome.TakenMin);
        if (expect.TryGetProperty("takenMax", out var tmax)) Assert.Equal(tmax.GetInt32(), outcome.TakenMax);
        if (expect.TryGetProperty("deadBeforeActing", out var dead))
            foreach (var id in dead.EnumerateArray()) Assert.True(outcome.DeadInAll(id.GetInt32()), $"{file}: enemy {id} should die before acting in every branch");
        if (expect.TryGetProperty("aliveBeforeActing", out var alive))
            foreach (var id in alive.EnumerateArray()) Assert.False(outcome.DeadInAny(id.GetInt32()), $"{file}: enemy {id} should act in every branch");
        if (expect.TryGetProperty("hpAtTurnEnd", out var jsonElement))
        {
            foreach (var jsonProperty in jsonElement.EnumerateObject())
            {
                var id = int.Parse(jsonProperty.Name);
                Assert.Equal(jsonProperty.Value[0].GetInt32(), outcome.HpAtTurnEndMin(id));
                Assert.Equal(jsonProperty.Value[1].GetInt32(), outcome.HpAtTurnEndMax(id));
            }
        }
        if (expect.TryGetProperty("teammateTaken", out var teammates))
        {
            foreach (var jsonProperty in teammates.EnumerateObject())
            {
                var teammateIndex = int.Parse(jsonProperty.Name);
                Assert.Equal(jsonProperty.Value[0].GetInt32(), outcome.TeammateTakenMin(teammateIndex));
                Assert.Equal(jsonProperty.Value[1].GetInt32(), outcome.TeammateTakenMax(teammateIndex));
            }
        }
        if (expect.TryGetProperty("playFiredInAll", out var firedInAll))
            foreach (var model in firedInAll.EnumerateArray()) Assert.True(outcome.PlayFiredEvery.Has(model.GetString()!), $"{file}: the play should set off {model} in every branch");
        if (expect.TryGetProperty("playFiredInNone", out var firedInNone))
            foreach (var model in firedInNone.EnumerateArray()) Assert.False(outcome.PlayFiredAny.Has(model.GetString()!), $"{file}: the play should set off {model} in no branch");
        if (expect.TryGetProperty("youDie", out var youDie))
            Assert.All(outcome.Branches, branch => Assert.Equal(youDie.GetBoolean(), branch.You.Died));
        if (expect.TryGetProperty("throughBlock", out var through))
        {
            foreach (var jsonProperty in through.EnumerateObject())
            {
                var id = int.Parse(jsonProperty.Name);
                Assert.Equal(jsonProperty.Value[0].GetInt32(), outcome.UnblockedMin(id));
                Assert.Equal(jsonProperty.Value[1].GetInt32(), outcome.UnblockedMax(id));
            }
        }
    }

    /// <summary>A potion aimed at its target that applies each of its powers there, as the adapter reads a potion's code.</summary>
    private static SimPlay Potion(JsonElement potion)
    {
        var name = potion.GetProperty("name").GetString()!;
        var target = potion.GetProperty("target").GetInt32();
        var play = new SimPlay { Name = name, TargetId = target, Potion = new SimPotionUse(name, Who.You, target) };
        foreach (var applied in potion.GetProperty("applies").EnumerateArray())
            play.Body.Add(new ApplyPowerAction(new PowerId(applied.GetProperty("power").GetString()!), applied.GetProperty("amount").GetInt32())
                { To = ApplyPowerAction.Where.Creature, Creature = target, Debuff = Who.IsEnemy(target) });
        return play;
    }

    [Fact]
    public void ReportedStateRoundTripsThroughJson()
    {
        // What a report carries (SimState.ToJson) must load back into the same simulation.
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "A", Hp = 12, Block = 3, Hits = new() { 5, 5 } } } };
        state.Enemies[0].Powers = state.Enemies[0].Powers.With(PowerId.HardToKill, amount: 4).With(PowerId.Imbalanced, amount: 1);
        state.You.Orbs = new() { new SimOrb { Kind = OrbKind.Glass, Passive = 5, Evoke = 10, Fields = NamedCounts.Empty.With("_passiveVal", amount: 3) } };
        state.You.Focus = 2;
        state.You.Relics = state.You.Relics.With(RelicId.GoldPlatedCables, amount: 1);
        state.You.OrbCapacity = 3;
        state.You.Juggernaut = 2;
        state.You.Plating = 4;
        state.You.TurnEndCards.Add(new TurnEndCard("Burn", "Burn", Amount: 2));
        SimReviewTests.WithRemnant(state, maxHpLoss: 10, lost: 4);

        var back = SimState.FromJson(state.ToJson());
        var outcome = SimEngine.Run(state);
        var simOutcome = SimEngine.Run(back);
        Assert.Equal(outcome.TakenMax, simOutcome.TakenMax);
        Assert.Equal(outcome.HpAtTurnEndMax(enemyId: 0), simOutcome.HpAtTurnEndMax(enemyId: 0));
        Assert.Equal(outcome.UnblockedMax(enemyId: 0), simOutcome.UnblockedMax(enemyId: 0));
        Assert.Equal(outcome.FlashedInAll(PowerId.Imbalanced.Name, owner: 0), simOutcome.FlashedInAll(PowerId.Imbalanced.Name, owner: 0));
        Assert.Equal(state.ToJson(), back.ToJson());
    }
}
