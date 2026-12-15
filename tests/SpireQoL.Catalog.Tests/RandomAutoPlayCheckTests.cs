using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Every card whose random auto-plays or Sly discards the play check once skipped (decision #879: Havoc, Hidden Daggers, Beat Down, Calculated Gamble,
/// Survivor, Catastrophe, The Fool, The Devil, counted from the dev sessions before decision #738), on the game's own board and cards: the prediction shown
/// is a branch per card the roll could take, and the play check's run held to the cards the game shows auto-played (SimAdapter.MadeAutoPlaysOf, with your
/// picks: SimState.WithMadePicks) is the one branch that played them, with nothing unknown, so every check holds the play to it. Where the game's outcome
/// isn't that branch's it's reported, though another pick's branch had it.
/// </summary>
[Collection(GameFightCollection.Name)]
public class RandomAutoPlayCheckTests
{
    private static Creature Enemy(GameFight gameFight)
    {
        var enemy = gameFight.Combat.CreateCreature(ModelDb.Monster<MegaCrit.Sts2.Core.Models.Monsters.Axebot>().ToMutable(), MegaCrit.Sts2.Core.Combat.CombatSide.Enemy, slot: null);
        gameFight.Combat.AddCreature(enemy);
        enemy.SetMaxHpInternal(100);
        enemy.SetCurrentHpInternal(100);
        return enemy;
    }

    private static GameFight Fight()
    {
        GameModels.EnsureLoaded();
        var gameFight = new GameFight();
        gameFight.Me.PlayerCombatState!.Energy = 3;
        return gameFight;
    }

    /// <summary>A play's prediction as shown, and as the play check makes it again held to the cards the game auto-played.</summary>
    private sealed record Checked(List<SimState> Shown, List<SimState> Held, IReadOnlyDictionary<Creature, int> Ids)
    {
        public SimState Only => Assert.Single(Held);
    }

    /// <summary>The play of <paramref name="played"/>, shown and held to <paramref name="autoPlayed"/> (and <paramref name="picks"/>), each with nothing unknown.</summary>
    private static Checked Check(GameFight gameFight, CardModel played, (CardModel Card, Creature? Target)[] autoPlayed, List<List<CardModel>>? picks = null)
    {
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out var ids);
        var play = SimAdapter.Play(played, gameFight.Me, gameFight.Combat, ids, targetId: Who.None);
        SimEngine.ApplyPlayTo(start, play, out var shown, out _);
        Assert.All(shown, branch => Assert.Null(branch.Unmodelled));
        var made = SimAdapter.MadeAutoPlaysOf(autoPlayed, ids);
        Assert.NotNull(made);
        var held = start;
        if (picks != null)
        {
            var profiles = SimAdapter.DrawProfilesOf(ids);
            held = held.WithMadePicks(picks.Select(cards => (IReadOnlyList<SimPickedCard>)cards
                .Select(card => new SimPickedCard(SimAdapter.HandId(card), profiles != null && profiles.TryGetValue(card, out var profile) ? profile.Key : null)).ToList()).ToList());
        }
        SimEngine.ApplyPlayTo(held.WithMadeAutoPlays(made!), play, out var heldBranches, out _);
        Assert.All(heldBranches, branch => Assert.Null(branch.Unmodelled));
        return new Checked(shown, heldBranches, ids);
    }

    [Fact]
    public void BeatDownsAttacksAreHeldInTheOrderTheGamePlayedThem()
    {
        // Bash then Strike: the Strike hits a Vulnerable enemy (8 + 9); the other order is 6 + 8.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var beatDown = gameFight.Add<BeatDown>();
        var strike = gameFight.Add<StrikeIronclad>(PileType.Discard);
        var bash = gameFight.Add<Bash>(PileType.Discard);
        gameFight.Add<DefendIronclad>(PileType.Discard);
        var check = Check(gameFight, beatDown, new (CardModel, Creature?)[] { (bash, enemy), (strike, enemy) });
        Assert.Equal(new[] { 83, 86 }, check.Shown.Select(branch => branch.Enemy(check.Ids[enemy])!.Hp).Order());
        Assert.Equal(83, check.Only.Enemy(check.Ids[enemy])!.Hp);
    }

    [Fact]
    public void CatastrophesRandomCardsAreTheGamesCards()
    {
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var catastrophe = gameFight.Add<Catastrophe>();
        var defend = gameFight.Add<DefendIronclad>(PileType.Draw);
        var strike = gameFight.Add<StrikeIronclad>(PileType.Draw);
        var check = Check(gameFight, catastrophe, new (CardModel, Creature?)[] { (defend, null), (strike, enemy) });
        Assert.Equal(2, check.Shown.Count);
        Assert.Equal((5, 94), (check.Only.You.Block, check.Only.Enemy(check.Ids[enemy])!.Hp));
    }

    [Fact]
    public void TheFoolsRandomHandCardsAreTheGamesCards()
    {
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var fool = gameFight.Add<TheFool>();
        var defend = gameFight.Add<DefendIronclad>();
        var strike = gameFight.Add<StrikeIronclad>();
        var check = Check(gameFight, fool, new (CardModel, Creature?)[] { (defend, null), (strike, enemy) });
        Assert.Equal(2, check.Shown.Count);
        Assert.Equal((5, 94), (check.Only.You.Block, check.Only.Enemy(check.Ids[enemy])!.Hp));
    }

    [Theory]
    [InlineData(false, 5)]
    [InlineData(true, 8)]
    public void TheDevilsTopCardIsTheGamesCardUpgradedByTheDevilPlus(bool upgraded, int block)
    {
        // Your Strike exhausted, one card played off the top of your draw pile: the game played the Defend (upgraded by The Devil+ before its play).
        var gameFight = Fight();
        Enemy(gameFight);
        var devil = gameFight.Add<TheDevil>(upgraded: upgraded);
        gameFight.Add<StrikeIronclad>();
        var defend = gameFight.Add<DefendIronclad>(PileType.Draw);
        gameFight.Add<StrikeIronclad>(PileType.Draw);
        var check = Check(gameFight, devil, new (CardModel, Creature?)[] { (defend, null) });
        Assert.Equal(2, check.Shown.Count);
        Assert.Equal(block, check.Only.You.Block);
    }

    [Fact]
    public void CalculatedGamblesSlyCardIsFollowedWithNothingToRoll()
    {
        // Your whole hand discarded, its Sly Tactician playing itself (decision #579): one outcome, the energy it gives.
        var gameFight = Fight();
        Enemy(gameFight);
        var gamble = gameFight.Add<CalculatedGamble>();
        var tactician = gameFight.Add<Tactician>();
        gameFight.Add<StrikeIronclad>();
        gameFight.Add<DefendIronclad>(PileType.Draw);
        gameFight.Add<StrikeIronclad>(PileType.Draw);
        gameFight.Add<StrikeIronclad>(PileType.Draw);
        var check = Check(gameFight, gamble, new (CardModel, Creature?)[] { (tactician, null) });
        Assert.Equal(4, Assert.Single(check.Shown).You.Energy);
        Assert.Equal(4, check.Only.You.Energy);
    }

    [Fact]
    public void SurvivorsPickOfASlyCardIsHeldToItsPlay()
    {
        // You picked the Sly Tactician to discard: it played itself (1 energy); the Strike picked gives none.
        var gameFight = Fight();
        Enemy(gameFight);
        var survivor = gameFight.Add<Survivor>();
        var tactician = gameFight.Add<Tactician>();
        gameFight.Add<StrikeIronclad>();
        var check = Check(gameFight, survivor, new (CardModel, Creature?)[] { (tactician, null) }, new List<List<CardModel>> { new() { tactician } });
        Assert.Equal(new[] { 2, 3 }, check.Shown.Select(branch => branch.You.Energy).Order());
        Assert.Equal((8, 3), (check.Only.You.Block, check.Only.You.Energy));
    }

    [Fact]
    public void HiddenDaggersPickOfASlyCardIsHeldToItsPlay()
    {
        // You picked the Sly Ricochet and a Strike to discard: Ricochet played itself at the enemy (3 hits of 4).
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var daggers = gameFight.Add<HiddenDaggers>();
        var ricochet = gameFight.Add<Ricochet>();
        var strike = gameFight.Add<StrikeIronclad>();
        gameFight.Add<DefendIronclad>();
        var check = Check(gameFight, daggers, new (CardModel, Creature?)[] { (ricochet, enemy) }, new List<List<CardModel>> { new() { ricochet, strike } });
        Assert.Equal(new[] { 88, 100 }, check.Shown.Select(branch => branch.Enemy(check.Ids[enemy])!.Hp).Order());
        Assert.Equal(88, check.Only.Enemy(check.Ids[enemy])!.Hp);
    }

    [Fact]
    public void AnOutcomeIsHeldToTheBranchOfTheCardsTheGamePlayedAndReportedWhereItIsntThatBranchs()
    {
        // Havoc+ over a Strike and a Defend, the game showing the Defend played: the state after the play is held to the held branch (ProcAudit.StateDifferences,
        // the after-play check's comparison). The Defend's outcome passes; the Strike's, which the shown prediction had as a branch, is reported, as is an
        // outcome no branch had.
        var gameFight = Fight();
        var enemy = Enemy(gameFight);
        var havoc = gameFight.Add<Havoc>(upgraded: true);
        gameFight.Add<StrikeIronclad>(PileType.Draw);
        var defend = gameFight.Add<DefendIronclad>(PileType.Draw);
        var check = Check(gameFight, havoc, new (CardModel, Creature?)[] { (defend, null) });
        var start = SimAdapter.Build(gameFight.Me, gameFight.Combat, out _).You;
        List<string> Differences(SimState after) => Diagnostics.ProcAudit.StateDifferences(check.Only, after, check.Ids, check.Ids, start, drawn: null, "after play");
        var defended = check.Shown.Single(branch => branch.You.Block == 5);
        var struck = check.Shown.Single(branch => branch.You.Block == 0);
        Assert.Empty(Differences(defended));
        Assert.Contains(Differences(struck), difference => difference.Contains("enemy HP", StringComparison.Ordinal));
        Assert.Contains(Differences(struck), difference => difference.Contains("your block", StringComparison.Ordinal));
        var noBranch = defended.Clone();
        noBranch.You.Block = 7;
        Assert.Equal("after play your block: predicted 5, actual 7", Assert.Single(Differences(noBranch)));
    }
}
