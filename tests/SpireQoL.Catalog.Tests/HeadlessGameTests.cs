using System.Diagnostics;
using System.Text.RegularExpressions;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using Xunit;
using Xunit.Abstractions;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Plays run by the game's own code and held to the simulator's (decision #913: HeadlessGame, PlayAgainstTheGame, PlaySweep). A sample picked by each
/// case's name, the same one every time, runs with the rest of the tests; the whole sweep (every card on every board, and with every power and relic
/// whose code reacts to a play) runs with SPIREQOL_PLAY_SWEEP set, a shard of it in each process (docs/DEVELOPMENT.md).
/// </summary>
[Collection(GameFightCollection.Name)]
public class HeadlessGameTests(ITestOutputHelper output)
{
    private const int BoardsPerCard = 2;
    private const int CardsPerReactor = 10;

    [Fact]
    public void AStrikeIsPlayedByTheGame()
    {
        GameModels.EnsureLoaded();
        using var fight = new HeadlessFight(ModelDb.Character<Ironclad>(), "SEED", new (MonsterModel, int?)[] { (ModelDb.Monster<Axebot>(), 100) });
        var strike = fight.Add<StrikeIronclad>();
        var enemy = fight.Combat.Enemies[0];
        fight.Me.PlayerCombatState!.Energy = 3;
        HeadlessFight.Play(strike, enemy);
        Assert.Equal((94, 2, PileType.Discard), (enemy.CurrentHp, fight.Me.PlayerCombatState.Energy, strike.Pile!.Type));
    }

    [Fact]
    public void AWrongPredictionIsFound()
    {
        // The comparison itself: a board changed between the simulator's reading of it and the game's play differs in what the change does.
        GameModels.EnsureLoaded();
        using var fight = new HeadlessFight(ModelDb.Character<Ironclad>(), "SEED", new (MonsterModel, int?)[] { (ModelDb.Monster<Axebot>(), 100) });
        var strike = fight.Add<StrikeIronclad>();
        fight.Me.PlayerCombatState!.Energy = 3;
        var check = PlayAgainstTheGame.Check(fight, strike, fight.Combat.Enemies[0], onceRead: () => fight.Apply(ModelDb.Power<StrengthPower>(), fight.Me.Creature, 2));
        Assert.Equal(PlayResult.Differs, check.Result);
        Assert.Contains(check.Lines, line => line.Contains("predicted 94, actual 92", StringComparison.Ordinal));
    }

    [Fact]
    public void BraceAppliesItsPowerOnceForEachEnergy()
    {
        // Its loop applies BracePower X times, one PowerCmd.Apply each: what a listener does for each (and what each adds) comes X times.
        GameModels.EnsureLoaded();
        foreach (var board in PlayBoard.All)
        {
            var check = new PlayCase(ModelDb.Card<Brace>(), Upgraded: false, board).Run();
            Assert.True(check.Result == PlayResult.Agrees, $"{board.Name}: {string.Join(" | ", check.Lines)}");
        }
    }

    [Fact]
    public void AReplaysTakeFromThePileFindsWhatTheFirstPlayLeft()
    {
        // Secret Weapon played twice (Duplication) with one Attack in the draw pile: the second play has none to take, and doesn't take the Defend that's
        // the same to every other effect on the board.
        GameModels.EnsureLoaded();
        foreach (var card in new CardModel[] { ModelDb.Card<SecretWeapon>(), ModelDb.Card<SecretTechnique>() })
            foreach (var board in PlayBoard.All)
            {
                var check = new PlayCase(card, Upgraded: true, board, ModelDb.Power<DuplicationPower>()).Run();
                Assert.True(check.Result is PlayResult.Agrees or PlayResult.NotPlayable, $"{card.GetType().Name} on {board.Name}: {string.Join(" | ", check.Lines)}");
            }
    }

    /// <summary>What the sweeps found wrong, each case as it was found, whatever the sample picks.</summary>
    public static TheoryData<string> Found() => new(FoundWrong().Select(play => play.ToString()).ToArray());

    private static IEnumerable<PlayCase> FoundWrong()
    {
        GameModels.EnsureLoaded();
        PlayBoard On(string name) => PlayBoard.All.First(board => board.Name == name);
        // A replay counts the Doom the first play gave (decision #939).
        foreach (var board in PlayBoard.All) yield return new PlayCase(ModelDb.Card<NoEscape>(), Upgraded: false, board, ModelDb.Power<DuplicationPower>());
        // A Strike Hellraiser plays as it's drawn: discarded by the card that drew it, or shuffled in from the discard pile (decisions #940, #941).
        yield return new PlayCase(ModelDb.Card<Scrape>(), Upgraded: false, On("powers"), ModelDb.Power<HellraiserPower>());
        yield return new PlayCase(ModelDb.Card<Reboot>(), Upgraded: true, On("thin draw pile"), ModelDb.Power<HellraiserPower>());
        // Cards upgraded, then played off the draw pile, with a replay on them (decision #942).
        yield return new PlayCase(ModelDb.Card<TheDevil>(), Upgraded: true, On("orbs and Osty"), ModelDb.Power<BurstPower>());
        yield return new PlayCase(ModelDb.Card<TheDevil>(), Upgraded: true, On("thin draw pile"), Relic: ModelDb.Relic<ThrowingAxe>());
    }

    [Theory]
    [MemberData(nameof(Found))]
    public void WhatASweepFoundWrongStaysRight(string name)
    {
        var check = FoundWrong().First(play => play.ToString() == name).Run();
        Assert.True(check.Result is PlayResult.Agrees or PlayResult.NotPlayable, $"{check.Result} {string.Join(" | ", check.Lines)}");
    }

    [Fact]
    public void ADrawAsHellraiserIsPlayedPlaysTheStrikeItDraws()
    {
        // Game Piece draws as a Power is played, with Hellraiser on you by then (decision #943): the Strike drawn plays itself.
        GameModels.EnsureLoaded();
        using var fight = new HeadlessFight(ModelDb.Character<Ironclad>(), "SEED", new (MonsterModel, int?)[] { (ModelDb.Monster<Axebot>(), 100) });
        fight.Me.AddRelicInternal(ModelDb.Relic<GamePiece>().ToMutable(), silent: true);
        for (var i = 0; i < 3; i++) fight.Add<StrikeIronclad>(PileType.Draw);
        var hellraiser = fight.Add<Hellraiser>();
        fight.Me.PlayerCombatState!.Energy = 3;
        var check = PlayAgainstTheGame.Check(fight, hellraiser, target: null);
        Assert.True(check.Result == PlayResult.Agrees, string.Join(" | ", check.Lines));
        Assert.Equal(94, fight.Combat.Enemies[0].CurrentHp);
    }

    [Fact]
    public void EveryCardsPlayIsOneTheSimulatorGives() => Hold(PlaySweep.CardsAlone().GroupBy(play => (play.Card, play.Upgraded)).SelectMany(plays => Sample(plays, BoardsPerCard)));

    [Fact]
    public void WhatReactsToAPlayDoesInItWhatTheSimulatorSays() =>
        Hold(PlaySweep.WithPowers().GroupBy(play => (object)(play.Power, play.On)).Concat(PlaySweep.WithRelics().GroupBy(play => (object)play.Relic!)).SelectMany(plays => Sample(plays, CardsPerReactor)));

    [Fact]
    public void TheWholeSweepAgrees()
    {
        if (Environment.GetEnvironmentVariable("SPIREQOL_PLAY_SWEEP") is not { Length: > 0 } kind || kind.StartsWith("turn", StringComparison.Ordinal)) return;
        var shard = (Environment.GetEnvironmentVariable("SPIREQOL_PLAY_SWEEP_SHARD") ?? "0/1").Split('/').Select(int.Parse).ToArray();
        var only = Environment.GetEnvironmentVariable("SPIREQOL_PLAY_SWEEP_ONLY") is { Length: > 0 } text ? new Regex(text) : null;
        GameModels.EnsureLoaded();
        var cases = kind switch
        {
            "cards" => PlaySweep.CardsAlone(),
            "seeds" => PlaySweep.CardsAlone(seeds: 5),
            "powers" => PlaySweep.WithPowers(),
            "relics" => PlaySweep.WithRelics(),
            _ => throw new ArgumentException($"SPIREQOL_PLAY_SWEEP is cards, seeds, powers or relics, not {kind}"),
        };
        Hold(cases.Where((_, index) => index % shard[1] == shard[0]).Where(play => only?.IsMatch(play.ToString()) != false), Environment.GetEnvironmentVariable("SPIREQOL_PLAY_SWEEP_OUT"));
    }

    /// <summary>Some of these cases, picked by their names: the same ones each time, whatever comes before them.</summary>
    private static IEnumerable<PlayCase> Sample(IEnumerable<PlayCase> plays, int count) => plays.OrderBy(play => PlayCase.StableHash(play.ToString())).Take(count);

    /// <summary>Each case run; every one that isn't held to the game (unknown, not playable, a failure of the game's here) is counted, and one that differs fails.</summary>
    /// <param name="writeTo">Every case's line but the agreeing ones', written as it goes (a whole sweep's).</param>
    private void Hold(IEnumerable<PlayCase> plays, string? writeTo = null)
    {
        GameModels.EnsureLoaded();
        var counts = new SortedDictionary<PlayResult, int>();
        var differ = new List<string>();
        var watch = Stopwatch.StartNew();
        using var file = writeTo == null ? null : new StreamWriter(writeTo) { AutoFlush = true };
        foreach (var play in plays)
        {
            PlayCheck check;
            try { check = play.Run(); }
            catch (Exception failure) { check = new PlayCheck(PlayResult.GameFailed, new[] { "the board: " + failure.Message }); }
            counts[check.Result] = counts.GetValueOrDefault(check.Result) + 1;
            if (check.Result is PlayResult.Agrees or PlayResult.NotPlayable) continue;
            var line = $"{check.Result} {play} ({check.Branches}): {string.Join(" | ", check.Lines)}";
            file?.WriteLine(line);
            if (check.Result == PlayResult.Differs) differ.Add(line);
            else if (file == null) output.WriteLine(line);
        }
        var summary = $"{string.Join(", ", counts.Select(count => $"{count.Key} {count.Value}"))} in {watch.Elapsed.TotalSeconds:0.0} s";
        file?.WriteLine($"Total {summary}");
        output.WriteLine(summary);
        Assert.True(differ.Count == 0, $"{differ.Count} plays the game's code ends in a state the simulator doesn't give ({summary}):\n{string.Join("\n", differ.Take(40))}");
        Assert.True(counts.GetValueOrDefault(PlayResult.Agrees) > 0, $"nothing was held to the game: {summary}");
    }
}
