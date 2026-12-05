using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Emotion Chip as your next turn starts, read from its code (decision #590). EmotionChip.AfterPlayerTurnStart, both branches: `if (player != base.Owner)
/// return; ... if (!LostHpInPreviousTurn) return; Flash(); foreach (OrbModel orb in base.Owner.PlayerCombatState.OrbQueue.Orbs) await OrbCmd.Passive(choiceContext,
/// orb, null, countAffectedByHooks: true)`, its LostHpInPreviousTurn the fight's log: `Entries.OfType&lt;DamageReceivedEntry&gt;().Any(e =&gt; e.Receiver ==
/// base.Owner.Creature &amp;&amp; !e.Result.WasFullyBlocked &amp;&amp; e.HappenedLastPlayerTurn(base.Owner))`. The log's last player turn is the one before the
/// player's turn number now (PlayerCombatState.TurnNumber goes up as the side switches to the players): your turn and the enemies' turn after it.
/// </summary>
public class EmotionChipTests
{
    /// <summary>Its question to the fight's log, as HistoryQueryReader reads its code.</summary>
    private static readonly HistoryQuery LostHpLastTurn = new(HistoryKind.DamageReceived, HistoryScope.LastPlayerTurn, HistoryWhose.Owner) { Details = HistoryDetail.NotFullyBlocked };

    private static ReadModel EmotionChip => Assert.IsType<ReadModel>(SimModels.Get(RelicId.EmotionChip.Name));

    private static SimOrb Frost() => new() { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 };

    private static SimOrb Lightning() => new() { Kind = OrbKind.Lightning, Passive = 3, Evoke = 8 };

    private static SimState Board(int lastTurnLosses, params SimOrb[] orbs)
    {
        var state = new SimState { History = new[] { LostHpLastTurn } };
        state.You.Hp = 50;
        state.You.MaxHp = 50;
        state.You.OrbCapacity = 3;
        state.You.Orbs = orbs.ToList();
        state.You.Relics = state.You.Relics.With(RelicId.EmotionChip, 0);
        state.You.Fight = state.You.Fight.With(LostHpLastTurn.Key, lastTurnLosses);
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 40, MaxHp = 40 });
        return state;
    }

    [Fact]
    public void ItsQuestionReadsAsTheLastPlayerTurnsHitsNotFullyBlocked()
    {
        // Its read hook asks the ledger's question (the catalog's HistoryLedgerTests hold the reading and the seed to the game's code).
        Assert.Equal("history:DamageReceived/last player turn/Owner/NotFullyBlocked", LostHpLastTurn.Key);
        Assert.Contains(LostHpLastTurn, EmotionChip.Spec.Values().OfType<HookHistory>().Select(history => history.Query));
    }

    [Fact]
    public void AHitNotFullyBlockedLastTurnSetsOffEveryOrbsPassiveFrontFirst()
    {
        // A Frost and a Lightning: the Frost's 2 block, then the Lightning's 3 on the one enemy.
        var after = Assert.Single(EmotionChip.AfterPlayerTurnStart(Board(lastTurnLosses: 1, Frost(), Lightning()), Who.You, Who.You));
        Assert.Null(after.Unmodelled);
        Assert.Equal(2, after.You.Block);
        Assert.Equal(37, after.Enemies[0].Hp);
    }

    [Fact]
    public void NothingWithNoHitLastTurnOrOnATeammatesTurn()
    {
        var none = Assert.Single(EmotionChip.AfterPlayerTurnStart(Board(lastTurnLosses: 0, Frost()), Who.You, Who.You));
        Assert.Null(none.Unmodelled);
        Assert.Equal(0, none.You.Block);
        var state = Board(lastTurnLosses: 1, Frost());
        state.Teammates.Add(new SimPlayer { Hp = 60, MaxHp = 60 });
        Assert.Equal(0, Assert.Single(EmotionChip.AfterPlayerTurnStart(state, Who.You, Who.Teammate(0))).You.Block);
    }

    [Fact]
    public void ItsTriggerCountIsTheHooks()
    {
        // countAffectedByHooks: OrbModel.TriggerPassive, Hook.ModifyOrbPassiveTriggerCount's count of passives. Gold-Plated Cables adds one to the front orb's.
        var state = Board(lastTurnLosses: 1, Frost(), Frost());
        state.You.Relics = state.You.Relics.With(RelicId.GoldPlatedCables, 0);
        var after = Assert.Single(EmotionChip.AfterPlayerTurnStart(state, Who.You, Who.You));
        Assert.Null(after.Unmodelled);
        Assert.Equal(2 * 2 + 2, after.You.Block);
    }

    [Fact]
    public void TheLedgerCountsThisPlayerTurnsHitsAndMovesThemOnAsTheNextStarts()
    {
        // A hit your block takes whole doesn't count (WasFullyBlocked); one that gets through does, in the player turn going on, which is the last one
        // once the players' next turn starts.
        var state = Board(lastTurnLosses: 0);
        state.You.Block = 10;
        var enemy = state.MutableEnemyAt(0);
        enemy.Hits.Add(4);
        enemy.IntendsToAttack = true;
        var blocked = Assert.Single(SimEngine.Run(state, new SimPlay { Name = "Nothing", TargetId = 0 }).Branches);
        Assert.Equal(0, blocked.You.Fight[LostHpLastTurn.ThisPlayerTurnKey]);
        state.You.Block = 2;
        var through = Assert.Single(SimEngine.Run(state, new SimPlay { Name = "Nothing", TargetId = 0 }).Branches);
        Assert.Equal(1, through.You.Fight[LostHpLastTurn.ThisPlayerTurnKey]);
        Assert.Equal(0, through.You.Fight[LostHpLastTurn.Key]);
        SimEngine.PlayerTurnCountsMoveOn(through);
        Assert.Equal(1, through.You.Fight[LostHpLastTurn.Key]);
        Assert.Equal(0, through.You.Fight[LostHpLastTurn.ThisPlayerTurnKey]);
    }

    private static ProjectedMove Jab(int damage) => new("JAB")
    {
        Intent = new List<IntentHit> { new(Base: damage) },
        Actions = new SimAction[] { new MoveAttackAction(FirstHit: 0, Hits: 1) },
        OnlyAttacks = true,
    };

    [Fact]
    public void TheEnemiesTurnsAfterYourNextTurnsStartAreFollowed()
    {
        // Unread, its hook left every turn after your next turn's start unknown in the Intent Forecast ("EmotionChip's AfterPlayerTurnStart isn't read
        // (gap: a loop)"). Read, the enemy's jab is followed through it, the chip's passives set off by the jab that got through.
        var state = Board(lastTurnLosses: 0, Frost(), Lightning());
        var enemy = state.Enemies[0];
        enemy.Hits.Add(5);
        enemy.Intent = new List<IntentHit> { new(Base: 5) };
        enemy.IntendsToAttack = true;
        var turn = new[] { new ProjectedChoice(EnemyId: 0, new[] { (Jab(damage: 5), 1.0) }) };
        var projection = SimEngine.Project(state, new IReadOnlyList<ProjectedChoice>[] { turn, turn });
        for (var later = 0; later < 2; later++)
        {
            var hits = projection.Of(turn: later, enemyId: 0, move: "JAB")!;
            Assert.True(hits.Unknown == null, hits.Unknown);
            Assert.Equal(new[] { 5 }, hits.Lands);
        }
    }
}
