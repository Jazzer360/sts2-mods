using System.Reflection;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Intent Forecast (decision #72) reads every enemy's move rules (IntentReader): each enemy in the installed game builds its
/// move state machine (as a fight copy does) and the reader turns it into the forecast model. A new enemy, or a new kind of
/// move state the forecast doesn't know, fails here before anyone fights it.
/// </summary>
public class IntentRulesTests
{
    private static readonly MethodInfo Generate =
        typeof(MonsterModel).GetMethod("GenerateMoveStateMachine", BindingFlags.Instance | BindingFlags.NonPublic)!;

    [Fact]
    public void EveryEnemysMoveRulesAreRead()
    {
        GameModels.EnsureLoaded();
        var monsters = ModelDb.All.OfType<MonsterModel>().ToList();
        Assert.True(monsters.Count > 100, "the game's enemies didn't load");
        var unread = new List<string>();
        foreach (var monster in monsters)
        {
            MonsterMoveStateMachine machine;
            var mutable = (MonsterModel)monster.ToMutable();
            try { machine = (MonsterMoveStateMachine)Generate.Invoke(mutable, null)!; }
            catch (Exception ex) { unread.Add($"{monster.GetType().Name}: rules not built ({(ex.InnerException ?? ex).Message})"); continue; }
            if (IntentReader.Graph(machine) == null) unread.Add($"{monster.GetType().Name}: rules not read");
            // With the simulator's conditions (decision #645): the projection rolls from these, and an enemy whose rules it can't read shows no forecast.
            else if (IntentReader.Graph(machine, mutable) == null) unread.Add($"{monster.GetType().Name}: rules not read with the simulator's conditions");
        }
        Assert.True(unread.Count == 0, "Enemies whose move rules the forecast can't read:\n" + string.Join("\n", unread));
    }

    [Fact]
    public void EveryMoveAMonsterMustMakeOnceFirstIsMarkedInItsRules()
    {
        // MoveState.MustPerformOnceBeforeTransitioning read into the graph (MoveNodeMove.MustPerformOnce, decision #836): a rolled move that holds off a stun
        // until it's made. Every move state of every enemy's machine, marked as the game has it.
        GameModels.EnsureLoaded();
        var marked = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var monster in ModelDb.All.OfType<MonsterModel>())
        {
            var mutable = (MonsterModel)monster.ToMutable();
            MonsterMoveStateMachine machine;
            try { machine = (MonsterMoveStateMachine)Generate.Invoke(mutable, null)!; }
            catch (TargetInvocationException) { continue; } // EveryEnemysMoveRulesAreRead names it
            if (IntentReader.Graph(machine, mutable) is not { } graph) continue;
            foreach (var move in machine.States.Values.OfType<MoveState>())
            {
                if (graph.Nodes.GetValueOrDefault(move.Id) is not MoveNodeMove node) continue;
                Assert.True(node.MustPerformOnce == move.MustPerformOnceBeforeTransitioning, $"{monster.GetType().Name}'s {move.Id}: read {node.MustPerformOnce}");
                if (node.MustPerformOnce) marked.Add($"{monster.GetType().Name}: {move.Id}");
            }
        }
        Assert.Equal(new[]
        {
            "CeremonialBeast: STUN_MOVE", "DecimillipedeSegmentBack: REATTACH_MOVE", "DecimillipedeSegmentFront: REATTACH_MOVE", "DecimillipedeSegmentMiddle: REATTACH_MOVE",
            "MockReattachMonster: REATTACH_MOVE", "TestSubject: RESPAWN_MOVE", "WaterfallGiant: ABOUT_TO_BLOW_MOVE",
        }, marked);
    }

    /// <summary>Every enemy's moves, each with its monster (a fight copy, so amounts read as in a fight).</summary>
    private static IEnumerable<(MonsterModel Monster, MoveState Move)> EveryMove()
    {
        GameModels.EnsureLoaded();
        foreach (var canon in ModelDb.All.OfType<MonsterModel>())
        {
            var monster = canon.ToMutable();
            MonsterMoveStateMachine machine;
            try { machine = (MonsterMoveStateMachine)Generate.Invoke(monster, null)!; } catch { continue; }
            foreach (var move in machine.States.Values.OfType<MoveState>()) yield return ((MonsterModel)monster, move);
        }
    }

    [Fact]
    public void AMovesPowersAreReadFromItsCode()
    {
        // Corpse Slug's Goop: PowerCmd.Apply<FrailPower>(..., GoopFrailAmt) with GoopFrailAmt 2.
        var goop = EveryMove().Single(monsterMove => monsterMove.Monster.GetType().Name == "CorpseSlug" && monsterMove.Move.Id == "GOOP_MOVE");
        var applied = MovePowers.Of(goop.Monster, goop.Move);
        Assert.Equal("FrailPower 2", string.Join(", ", applied.Select(otherApplied => $"{otherApplied.Power.Name} {otherApplied.Amount}")));
    }

    [Fact]
    public void AMovesAmountMadeOfTwoNumbersIsTheirProduct()
    {
        // A dev review report: Axebot's Boot Up applies BootUpStrGain * RespawnCount Strength (showed 2, applied 8). The amount is the
        // product of the two numbers the monster keeps, not the second alone.
        var bootUp = EveryMove().Single(monsterMove => monsterMove.Monster.GetType().Name == "Axebot" && monsterMove.Move.Id == "BOOT_UP_MOVE");
        // The last Axebot of the stock (StockAmount 0: RespawnCount 2), so the product isn't the second number alone.
        bootUp.Monster.GetType().GetProperty("StockAmount")!.SetValue(bootUp.Monster, 0);
        int Number(string getter) => Convert.ToInt32(bootUp.Monster.GetType().GetProperty(getter, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!.GetValue(bootUp.Monster));
        var strength = Assert.Single(MovePowers.Of(bootUp.Monster, bootUp.Move), applied => applied.Power.Name == "StrengthPower");
        Assert.Equal(Number("BootUpStrGain") * Number("RespawnCount"), strength.Amount);
    }

    [Fact]
    public void EveryBuffAndDebuffMoveNamesItsPowers()
    {
        // A buff or debuff intent whose move applies no power the reader finds (a power applied another way): listed, so a
        // new pattern is seen. Moves whose amount isn't readable show the icon alone and aren't listed.
        var missing = new List<string>();
        var counted = 0;
        foreach (var (monster, move) in EveryMove())
        {
            var kinds = move.Intents.Select(abstractIntent => abstractIntent.GetType().Name).ToList();
            if (!kinds.Any(kind => kind.Contains("Buff") || kind.Contains("Debuff"))) continue;
            counted++;
            var id = $"{monster.GetType().Name}.{move.Id}";
            if (MovePowers.Of(monster, move).Count == 0 && !WithoutPowers.ContainsKey(id)) missing.Add($"{monster.GetType().Name}.{move.Id} ({string.Join(", ", kinds)})");
        }
        Assert.True(counted > 50, $"only {counted} buff or debuff moves found");
        Assert.True(missing.Count == 0, $"{missing.Count} buff/debuff moves with no power read:\n" + string.Join("\n", missing));
    }

    /// <summary>Buff and debuff moves that apply no power, reviewed from their code.</summary>
    private static readonly Dictionary<string, string> WithoutPowers = new()
    {
        ["KnowledgeDemon.CURSE_OF_KNOWLEDGE_MOVE"] = "a choice of curse cards for each player, not a power",
    };
}
