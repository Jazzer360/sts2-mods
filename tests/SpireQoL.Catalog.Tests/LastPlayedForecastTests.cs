using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// History Course in the Intent Forecast (decision #910), with the game's own relic, cards and monsters: as your next turn starts it plays a copy of the last
/// Attack you played this turn, and the enemies' later turns are what they are after it.
/// </summary>
[Collection(GameFightCollection.Name)]
public sealed class LastPlayedForecastTests : IDisposable
{
    private readonly GameFight _fight = new(teammates: 1);
    private readonly IDisposable _inProgress;
    private readonly Creature _shield;

    public LastPlayedForecastTests()
    {
        GameFight.Log.Clear();
        _inProgress = _fight.InProgress();
        // SHIELD_SLAM_MOVE's 6 each turn while its Turret Operator lives.
        _shield = Enemy<LivingShield>("SHIELD_SLAM_MOVE");
    }

    public void Dispose()
    {
        _inProgress.Dispose();
        GameFight.Log.Clear();
    }

    private Creature Enemy<T>(string moveId, int hp = 60) where T : MonsterModel
    {
        var creature = _fight.Combat.CreateCreature(ModelDb.Monster<T>().ToMutable(), CombatSide.Enemy, slot: null);
        _fight.Combat.AddCreature(creature);
        creature.SetMaxHpInternal(60);
        creature.SetCurrentHpInternal(hp);
        var monster = creature.Monster!;
        monster.SetUpForCombat();
        var move = (MoveState)monster.MoveStateMachine!.States[moveId];
        typeof(MonsterModel).GetProperty(nameof(MonsterModel.NextMove))!.SetValue(monster, move);
        monster.MoveStateMachine.ForceCurrentState(move);
        monster.MoveStateMachine.StateLog.Add(move);
        return creature;
    }

    private static void HistoryCourse(Player player) => player.AddRelicInternal(ModelDb.Relic<HistoryCourse>().ToMutable());

    /// <summary>A card played this turn, or <paramref name="turnsAgo"/>, gone to the discard pile.</summary>
    private CardModel Played(CardModel canonical, Player? player = null, int turnsAgo = 0)
    {
        var owner = player ?? _fight.Me;
        var card = _fight.Combat.CreateCard(canonical, owner);
        PileType.Discard.GetPile(owner).AddInternal(card);
        Logged(card, owner, turnsAgo);
        return card;
    }

    private void Played<T>(Player? player = null, int turnsAgo = 0) where T : CardModel => Played(ModelDb.Card<T>(), player, turnsAgo);

    /// <summary>A play's line in the fight's log, on the player's turn it was made on (CombatHistoryEntry's turn numbers, read as it's made).</summary>
    private void Logged(CardModel card, Player player, int turnsAgo = 0)
    {
        var play = new CardPlay { Card = card, Player = player, Target = _shield, ResultPile = PileType.Discard, Resources = default, IsAutoPlay = false, PlayIndex = 0, PlayCount = 1 };
        var turn = typeof(PlayerCombatState).GetProperty(nameof(PlayerCombatState.TurnNumber))!;
        var now = player.PlayerCombatState!.TurnNumber;
        turn.SetValue(player.PlayerCombatState, now - turnsAgo);
        GameFight.Log.Add(new CardPlayFinishedEntry(play, _fight.Combat.RoundNumber - turnsAgo, CombatSide.Player, CombatManager.Instance.History, _fight.Combat.Players));
        turn.SetValue(player.PlayerCombatState, now);
    }

    /// <summary>The shield's later turns: each move with what lands on you, or why it isn't known, its later turns then "?".</summary>
    private string Turns()
    {
        var input = SimAdapter.ProjectionStart(_fight.Me, _fight.Combat)!;
        var projection = SimEngine.Project(input.State, input.Turns, input.Rules, input.Joining);
        var id = input.Ids[_shield];
        return string.Join(" | ", projection.Shown(id).Select((turn, index) => string.Join(" or ", turn.Moves.Select(option =>
            projection.Of(index, id, option.Move) is { Lands: { } lands } hits ? string.Join("+", lands) + (hits.Uncertain != null ? " certain" : "") : projection.Of(index, id, option.Move)?.Unknown ?? "?"))));
    }

    private const string Unchanged = "16 | 19 | 22";
    private const string WeakOnce = "12 | 19 | 22";

    [Fact]
    public void TheLastAttackYouPlayedPlaysAgainAsYourNextTurnStarts()
    {
        Played<Neutralize>();
        Assert.Equal(Unchanged, Turns()); // without the relic
        HistoryCourse(_fight.Me);
        Assert.Equal(WeakOnce, Turns()); // Neutralize's 1 Weak, gone as the enemies' turn ends
        Played<DefendSilent>();
        Assert.Equal(WeakOnce, Turns()); // an Attack only
        Played<StrikeSilent>();
        Assert.Equal(Unchanged, Turns()); // the last one
    }

    [Fact]
    public void ACardOfAnotherTurnAnotherPlayerOrACopyIsntTheOne()
    {
        HistoryCourse(_fight.Me);
        Assert.Equal(Unchanged, Turns()); // none played: nothing is
        Played<Neutralize>(turnsAgo: 1);
        Played<Neutralize>(player: _fight.Teammates[0]);
        var copy = _fight.Combat.CreateCard(ModelDb.Card<Neutralize>(), _fight.Me).CreateDupe(_fight.Me);
        Logged(copy, _fight.Me);
        Assert.Equal(Unchanged, Turns());
    }

    [Fact]
    public void ATeammatesRelicReplaysTheirs()
    {
        HistoryCourse(_fight.Teammates[0]);
        Played<Neutralize>();
        Assert.Equal(Unchanged, Turns());
        Played<Neutralize>(player: _fight.Teammates[0]);
        Assert.Equal(WeakOnce, Turns());
    }

    [Fact]
    public void OneOfTwoEnemiesIsHitAtRandom()
    {
        HistoryCourse(_fight.Me);
        Enemy<TurretOperator>("UNLOAD_MOVE");
        Assert.Equal("6 | 6 | 6", Turns());
        Played<Neutralize>();
        Assert.Equal("6 certain | 6 certain | 6 certain", Turns()); // Weak in half the outcomes: only what they share counts (decision #308)
        Played<CrushUnder>();
        Assert.DoesNotContain("certain", Turns()); // every enemy: no roll
    }

    [Fact]
    public void AnAttackStampedePlaysFromYourHandIsTheOneReplayed()
    {
        HistoryCourse(_fight.Me);
        Played<StrikeSilent>();
        ModelDb.Power<StampedePower>().ToMutable().ApplyInternal(_fight.Me.Creature, amount: 1);
        InHand<Neutralize>();
        // Neutralize goes from your hand as your turn ends: 1 Weak for this turn, and its copy's for the next.
        Assert.Equal("12 | 19 | 22", Turns());
        InHand<Neutralize>();
        Assert.Equal("12 | 19 | 22", Turns()); // either copy: the same card
        InHand<StrikeSilent>();
        Assert.Contains(SimEngine.ReplayApart, Turns()); // one or the other: a roll
    }

    private void InHand<T>() where T : CardModel => PileType.Hand.GetPile(_fight.Me).AddInternal(_fight.Combat.CreateCard(ModelDb.Card<T>(), _fight.Me));

    [Fact]
    public void EveryAttackIsReplayedOrSaysWhyNot()
    {
        HistoryCourse(_fight.Me);
        var replayed = new List<string>();
        var unread = new List<string>();
        foreach (var canonical in ModelDb.AllCards.Where(card => card.Type == CardType.Attack))
        {
            GameFight.Log.Clear();
            var card = Played(canonical);
            var (keywords, pile, name) = (card.Keywords.ToList(), card.Pile, canonical.GetType().Name);
            var replay = SimAdapter.ProjectionStart(_fight.Me, _fight.Combat)!.State.You.LastPlays!.Single().ThisTurn;
            // Read off a copy of the mod's own: the card in the pile is as it was.
            Assert.Equal((keywords, pile), (card.Keywords.ToList(), card.Pile), (one, two) => one.Item1.SequenceEqual(two.Item1) && one.Item2 == two.Item2);
            card.Pile!.RemoveInternal(card);
            if (replay.Unknown is { } why)
            {
                if (why.EndsWith("isn't built", StringComparison.Ordinal) || why.EndsWith("couldn't be read", StringComparison.Ordinal)) unread.Add($"{name}: {why}");
                continue;
            }
            Assert.NotNull(replay.Card);
            foreach (var play in replay.Card.Plays)
            {
                Assert.True(play.Card!.Card is { Dupe: true, ExhaustsSelf: false }, name);
                Assert.DoesNotContain(play.After, action => action is CardEventAction { Event: CardEvent.Exhausted });
            }
            if (replay.Card.Plays.All(play => SimEngine.WaysItMayGo(play, replay, out _).Asked == null)) replayed.Add(name);
        }
        Assert.Empty(unread);
        // Followed: hits, block, powers, draws and what the simulator counts itself; what only moves cards between your hand and piles (Headbutt, Photon Cut), orbs and
        // arrows (Ball Lightning, Sky Shot), a test of a kill (Feed), and hits or damage a number then decides, where nothing on the board counts them
        // (Whirlwind's X, Perfected Strike's Strikes).
        Assert.Superset(new HashSet<string>
        {
            nameof(Bash), nameof(BodySlam), nameof(PommelStrike), nameof(SwordBoomerang), nameof(Neutralize), nameof(Rampage),
            nameof(Headbutt), nameof(PhotonCut), nameof(BallLightning), nameof(Feed), nameof(Whirlwind), nameof(PerfectedStrike),
        }, replayed.ToHashSet());
        // Not: Osty's, what a card exhausted or discarded may do, the card it draws, a power or block of a number worked out on this board, what it turns into.
        Assert.Empty(replayed.Intersect(new[] { nameof(FiendFire), nameof(DaggerThrow), nameof(Pillage), nameof(Misery), nameof(Snap), nameof(MourningBlow) }));
        Assert.InRange(replayed.Count, 200, int.MaxValue); // most of them: a reader that lost its way would leave them unknown without a word
    }
}
