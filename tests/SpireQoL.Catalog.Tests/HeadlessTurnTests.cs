using System.Diagnostics;
using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Sim;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The end of your turn and the enemies' turn run by the game's own code and held to the simulator's (TurnsAgainstTheGame, TurnSweep). A sample picked by
/// each case's name runs with the rest of the tests; the whole sweep with SPIREQOL_PLAY_SWEEP set to one of its kinds (docs/DEVELOPMENT.md).
/// </summary>
[Collection(GameFightCollection.Name)]
public class HeadlessTurnTests(ITestOutputHelper output)
{
    [Fact]
    public void AnEnemysTurnIsRunByTheGame()
    {
        GameModels.EnsureLoaded();
        using var fight = new HeadlessFight(ModelDb.Character<Ironclad>(), "SEED", new (MonsterModel, int?)[] { (ModelDb.Monster<Nibbit>(), 100) }, joined: true);
        var move = Attacks(fight.Combat.Enemies[0].Monster!);
        var hp = fight.Me.Creature.CurrentHp;
        fight.EndYourTurn();
        Assert.Equal(CombatSide.Enemy, fight.Side);
        HeadlessFight.StartTurn();
        Assert.Equal((CombatSide.Player, 2), (fight.Side, fight.Combat.RoundNumber));
        Assert.True(fight.Me.Creature.CurrentHp < hp, $"{move.Id} took nothing");
        HeadlessFight.StartTurn();
        Assert.Equal(PlayerTurnPhase.Play, fight.Me.PlayerCombatState!.Phase);
    }

    [Fact]
    public void AWrongPredictionIsFound()
    {
        GameModels.EnsureLoaded();
        using var fight = new HeadlessFight(ModelDb.Character<Ironclad>(), "SEED", new (MonsterModel, int?)[] { (ModelDb.Monster<Nibbit>(), 100) }, joined: true);
        Attacks(fight.Combat.Enemies[0].Monster!);
        var checks = TurnsAgainstTheGame.Check(fight, turns: 1, onceRead: () => fight.Apply(ModelDb.Power<StrengthPower>(), fight.Combat.Enemies[0], 2)).ToList();
        Assert.Equal(PlayResult.Differs, checks[0].Check.Result);
        Assert.Contains(checks[0].Check.Lines, line => line.Contains("Incoming Damage", StringComparison.Ordinal));
    }

    /// <summary>Its first move that attacks, made its next.</summary>
    private static MoveState Attacks(MonsterModel monster)
    {
        var move = monster.MoveStateMachine!.States.Values.OfType<MoveState>().First(state => state.Intents.OfType<AttackIntent>().Any());
        monster.SetMoveImmediate(move, forceTransition: true);
        return move;
    }

    [Theory]
    [InlineData(typeof(TerrorEel), typeof(ShriekPower), false)]
    [InlineData(typeof(TerrorEel), typeof(ShriekPower), true)]
    [InlineData(typeof(CeremonialBeast), typeof(PlowPower), false)]
    [InlineData(typeof(CeremonialBeast), typeof(PlowPower), true)]
    public void AStunAtAnHpThresholdLeadsToTheMoveItNames(Type monster, Type threshold, bool asYourTurnStarts)
    {
        // Taken there by its poison as its own turn starts, its next roll is the stun's (decision #930); by Mercury Hourglass as yours does, the stun takes the
        // move it had just rolled (decision #937).
        GameModels.EnsureLoaded();
        var encounter = TurnSweep.EncountersAll.First(encounter => encounter.AllPossibleMonsters.Any(possible => possible.GetType() == monster));
        using var fight = new HeadlessFight(ModelDb.Character<Ironclad>(), "SEED", encounter);
        fight.Me.Creature.SetMaxHpInternal(500);
        fight.Me.Creature.SetCurrentHpInternal(500);
        var enemy = fight.Combat.Enemies.First(enemy => enemy.Monster!.GetType() == monster);
        while (enemy.Powers.All(power => power.GetType() != threshold)) Assert.All(TurnsAgainstTheGame.Check(fight, turns: 1), Agrees);
        if (asYourTurnStarts) fight.Me.AddRelicInternal(ModelDb.Relic<MercuryHourglass>().ToMutable(), silent: true);
        else fight.Apply(ModelDb.Power<PoisonPower>(), enemy, 4);
        enemy.SetCurrentHpInternal(enemy.Powers.First(power => power.GetType() == threshold).Amount + 2);
        var checks = TurnsAgainstTheGame.Check(fight, turns: 1).ToList();
        // A stun as your turn starts leaves the forecast no move of its to hold: it says none, where it said the one rolled.
        if (asYourTurnStarts) Assert.Equal(new[] { PlayResult.Agrees, PlayResult.NotPlayable }, checks.Select(check => check.Check.Result));
        else Assert.All(checks, Agrees);
        Assert.Equal(asYourTurnStarts, enemy.IsStunned);
        Assert.All(TurnsAgainstTheGame.Check(fight, turns: 1), Agrees);

        static void Agrees(TurnCheck check) => Assert.True(check.Check.Result is PlayResult.Agrees or PlayResult.AgreesInPart, $"{check.Part} {check.Check.Result} {string.Join(" | ", check.Check.Lines)}");
    }

    /// <summary>
    /// The move a stun's code names as its next (CreatureCmd.Stun's nextMoveId) is read for every power that stuns (decision #930): a constant, a state its
    /// monster keeps, or the one after its last. One a new power names another way fails here before it's met.
    /// </summary>
    [Fact]
    public void AMonstersOwnDebuffIsOnThatMonster()
    {
        // Applied to base.Creature: the enemy's. Rocket's Surrounded goes to GetOpponentsOf(base.Creature): yours.
        foreach (var (power, monster) in new (PowerModel, string)[] { (ModelDb.Power<ImbalancedPower>(), "BowlbugRock"), (ModelDb.Power<SlowPower>(), "BygoneEffigy"), (ModelDb.Power<PlowPower>(), "CeremonialBeast"), (ModelDb.Power<ShriekPower>(), "TerrorEel") })
        {
            Assert.Equal(new[] { CombatSide.Enemy }, PowerReach.SidesOf(power));
            Assert.Equal(monster, PowerReach.MonsterOf(power)?.GetType().Name);
        }
        Assert.Contains(CombatSide.Player, PowerReach.SidesOf(ModelDb.Power<SurroundedPower>()));
    }

    [Fact]
    public void EveryStunsNextMoveIsRead()
    {
        GameModels.EnsureLoaded();
        var stuns = ModelDb.AllPowers.Select(power => power.GetType().Name).Select(name => SimModels.Get(name)).OfType<ReadModel>()
            .Select(read => (read.Name, Stuns: read.Spec.Steps().OfType<StunStep>().ToList())).Where(read => read.Stuns.Count > 0).ToList();
        Assert.Contains(stuns, read => read.Name == nameof(PlowPower) && read.Stuns.Any(stun => stun.NextMoveOf != null));
        Assert.Contains(stuns, read => read.Name == nameof(FlutterPower) && read.Stuns.All(stun => stun.NextFollowsLast));
        var stunning = ModelDb.AllPowers.Where(power => PowerReach.Stuns(power.GetType())).Select(power => power.GetType().Name).Order(StringComparer.Ordinal);
        Assert.Equal(stunning, stuns.Select(read => read.Name).Order(StringComparer.Ordinal));
    }

    /// <summary>How many of each kind's cases the sample runs: one in this many.</summary>
    private const int OneIn = 8;

    private static readonly string[] KindNames = { "turn-encounters", "turn-moves", "turn-powers", "turn-relics", "turn-orbs", "turn-cards", "turn-replays", "turn-mixes" };

    public static TheoryData<string> Kinds() => new(KindNames);

    /// <summary>Some of each kind's cases, picked by their names (PlayCase.StableHash): the same ones each time, whatever comes before them.</summary>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void TheTurnsOfASampleAreWhatTheSimulatorSays(string kind)
    {
        GameModels.EnsureLoaded();
        Hold(CasesOf(kind, mixes: 1500).Where(turn => PlayCase.StableHash(turn.ToString()) % OneIn == 0));
    }

    private static IEnumerable<TurnCase> CasesOf(string kind, int mixes) => kind switch
    {
        "turn-encounters" => TurnSweep.Encounters(),
        "turn-moves" => TurnSweep.Moves(),
        "turn-powers" => TurnSweep.Powers(),
        "turn-relics" => TurnSweep.Relics(),
        "turn-orbs" => TurnSweep.Orbs(),
        "turn-cards" => TurnSweep.Hands(),
        "turn-replays" => TurnSweep.Replays(),
        "turn-mixes" => TurnSweep.Mixes(mixes),
        _ => throw new ArgumentException($"SPIREQOL_PLAY_SWEEP's turns are {string.Join(", ", KindNames)}, not {kind}"),
    };

    /// <summary>The whole sweep of the kind SPIREQOL_PLAY_SWEEP names, or this process's shard of it.</summary>
    [Fact]
    public void TheWholeTurnSweepAgrees()
    {
        var kind = Environment.GetEnvironmentVariable("SPIREQOL_PLAY_SWEEP");
        if (kind == null || !kind.StartsWith("turn", StringComparison.Ordinal)) return;
        var shard = (Environment.GetEnvironmentVariable("SPIREQOL_PLAY_SWEEP_SHARD") ?? "0/1").Split('/').Select(int.Parse).ToArray();
        var only = Environment.GetEnvironmentVariable("SPIREQOL_PLAY_SWEEP_ONLY") is { Length: > 0 } text ? new Regex(text) : null;
        GameModels.EnsureLoaded();
        var cases = CasesOf(kind, mixes: int.Parse(Environment.GetEnvironmentVariable("SPIREQOL_PLAY_SWEEP_MIXES") ?? "4000"));
        Hold(cases.Where((_, index) => index % shard[1] == shard[0]).Where(turn => only?.IsMatch(turn.ToString()) != false), Environment.GetEnvironmentVariable("SPIREQOL_PLAY_SWEEP_OUT"));
    }

    /// <summary>Each case run; every part that isn't held to the game is counted, and one that differs fails.</summary>
    private void Hold(IEnumerable<TurnCase> cases, string? writeTo = null)
    {
        GameModels.EnsureLoaded();
        var counts = new SortedDictionary<(TurnPart, PlayResult), int>();
        var differ = new List<string>();
        var watch = Stopwatch.StartNew();
        using var file = writeTo == null ? null : new StreamWriter(writeTo) { AutoFlush = true };
        foreach (var turn in cases)
        {
            List<TurnCheck> checks;
            try { checks = turn.Run(); }
            catch (Exception failure) { checks = new() { new TurnCheck(0, TurnPart.EnemiesTurn, new PlayCheck(PlayResult.GameFailed, new[] { $"the board: {failure.Message} {PlayAgainstTheGame.Where(failure)}" })) }; }
            foreach (var (number, part, check) in checks)
            {
                counts[(part, check.Result)] = counts.GetValueOrDefault((part, check.Result)) + 1;
                if (check.Result is PlayResult.Agrees or PlayResult.AgreesInPart or PlayResult.NotPlayable) continue;
                var line = $"{check.Result} {part} {turn} turn {number} ({check.Branches}): {string.Join(" | ", check.Lines)}";
                file?.WriteLine(line);
                if (check.Result == PlayResult.Differs) differ.Add(line);
                else if (file == null) output.WriteLine(line);
            }
        }
        var summary = $"{string.Join(", ", counts.Select(count => $"{count.Key.Item1} {count.Key.Item2} {count.Value}"))} in {watch.Elapsed.TotalSeconds:0.0} s";
        file?.WriteLine($"Total {summary}");
        output.WriteLine(summary);
        Assert.True(differ.Count == 0, $"{differ.Count} turns the game's code ends in a state the simulator doesn't give ({summary}):\n{string.Join("\n", differ.Take(40))}");
        Assert.True(counts.GetValueOrDefault((TurnPart.EnemiesTurn, PlayResult.Agrees)) > 0, $"nothing was held to the game: {summary}");
    }
}
