using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Players;
using SpireQoL.Combat;
using SpireQoL.Sim;
using Sts2Mods.Core.Features;
using Sts2Mods.Core.Game;
using Sts2Mods.Core.Ui;
using SkipReason = SpireQoL.Telemetry.SkipReason;

namespace SpireQoL.Diagnostics;

/// <summary>
/// Checks Incoming Damage's forecast against what actually happened, and logs a mismatch to the
/// game log (godot.log, lines start with [SpireQoL] [audit]) so forecast bugs surface.
///
/// The forecast from the last frame of your turn (before ending the turn starts, so it covers all
/// end-of-turn effects) is frozen. When your next turn starts, the combat history recorded in
/// between is split by whose turn each entry happened on (the entry's own CurrentSide):
///  - your end of turn (player side): block gained there vs the forecast's end-of-turn block;
///  - your end of turn + the enemy turn: HP you and Osty lost vs the forecast. Entries from your
///    next turn (Poison ticking on you at its start, etc.) are left out.
/// It also checks the outcome simulator enemy by enemy (Sim/SimEngine; the forecast's own run):
///  - dead before it acted: predicted in every branch but it acted, or in no branch but it died first;
///  - its HP when your end of turn was over, against the branches' range;
///  - damage instances that got through its block during your end of turn (what Slumber and Asleep
///    count), against the branches' range;
///  - Imbalanced: whether it set off its stun (its code's test: any hit it dealt that a block took whole, any player's), when every branch
///    agreed (its Flash() in the simulation, decision #273).
/// Only what no branch allows is reported, so a random target never causes a report.
/// A one-line summary per combat gives the match rate. Read-only: it only reads the history.
/// </summary>
public sealed class ForecastAudit : IFeature, IFrameFeature
{
    public string Id => "forecast-audit";
    public string DisplayName => "Forecast Audit (log only)";
    public bool EnabledByDefault => true;

    public void Apply(Harmony harmony)
    {
    }

    public void Attach(OverlayHost host)
    {
    }

    private TurnEndModel? _last;      // forecast on the latest frame of your turn
    private int _lastHistoryCount;    // history size at that frame
    private int _lastTurn;
    private int _lastRound;           // the fight's round at that frame (an extra turn stays in its round)
    private bool _wasPlayerTurn;

    /// <summary>The game's action executor, watched for each action's end (decision #757).</summary>
    private MegaCrit.Sts2.Core.GameActions.ActionExecutor? _executor;

    /// <summary>
    /// An action is about to finish (ActionExecutor.JustBeforeActionFinishedExecuting, a game callback): where your turn's end begins as it leaves the
    /// queue (TurnEndBoard), the board now is the last of your turn, read here, since no frame comes between (decision #757: Void Form's play ends your
    /// turn, and Afterimage's block after it was in no frame's board).
    /// </summary>
    private void OnActionFinishing(MegaCrit.Sts2.Core.GameActions.GameAction action)
    {
        try
        {
            if (_history == null || !Sts2State.InCombat
                || !TurnEndBoard.ReadAsActionFinishes(Sts2State.IsPlayerTurn, CombatManager.Instance.AllPlayersReadyToEndTurn()) || FightRestore.WentBack) return;
            if (TurnEndModel.Live() is not { } live) return;
            _last = live;
            _lastHistoryCount = _history.Entries.Count();
            _lastTurn = Sts2State.TurnNumber;
            _lastRound = Sts2State.Combat?.RoundNumber ?? _lastRound;
            if (Sts2State.Me is { } me) _lastTurns = TurnEndModel.TurnsOf(me, live.Teammates);
        }
        catch (Exception ex)
        {
            // Called from the game's action code: an exception here would surface there.
            Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, "forecast-audit:action-end");
        }
    }

    /// <summary>
    /// Your creature, watched for its Died event (Creature.InvokeDiedEvent: raised only when nothing prevents the death). HP 0 alone
    /// isn't a death: Fairy in a Bottle and Lizard Tail heal you from 0 a few frames later (Hook.ShouldDie, AfterPreventingDeath).
    /// </summary>
    private MegaCrit.Sts2.Core.Entities.Creatures.Creature? _watched;
    /// <summary>When the frozen turn is checked, with your death since the freeze (decision #565).</summary>
    private readonly ForecastCheckTiming _timing = new();

    private void Watch(MegaCrit.Sts2.Core.Entities.Creatures.Creature? creature)
    {
        if (ReferenceEquals(creature, _watched)) return;
        if (_watched != null)
        {
            _watched.Died -= OnYouDied;
            _watched.Revived -= OnYouRevived;
        }
        _watched = creature;
        _timing.Reset();
        if (creature == null) return;
        creature.Died += OnYouDied;
        creature.Revived += OnYouRevived;
    }

    private void OnYouDied(MegaCrit.Sts2.Core.Entities.Creatures.Creature creature) => _timing.OnYouDied();

    /// <summary>A teammate of yours still alive (multiplayer): the fight goes on past your death.</summary>
    private static bool TeammateAlive(Player me) => Sts2State.Combat is { } combat && combat.Players.Any(player => player != me && player.Creature.IsAlive);
    private void OnYouRevived(MegaCrit.Sts2.Core.Entities.Creatures.Creature creature) => _timing.OnYouRevived();

    private TurnEndModel? _frozen;
    /// <summary>
    /// The forecast with teammates' hands had no result yet when your turn ended (decision #104: the audit waits a few milliseconds
    /// at most): the shown forecast it belongs to and its exploration, pinned; the frozen forecast is built from it when the turn
    /// is checked.
    /// </summary>
    private (TurnEndModel From, SimJob Job)? _frozenPending;

    /// <summary>The frozen forecast to check: frozen as your turn ended, or built now from its exploration (null: it never had a result).</summary>
    private TurnEndModel? Frozen() => _frozen ?? (_frozenPending is { } fromJob ? fromJob.From.FullFrom(fromJob.Job) : null);

    private bool HasFrozen => _frozen != null || _frozenPending != null;

    private void Unfreeze(bool cancel, bool keepProjection = false)
    {
        if (cancel)
        {
            _frozen?.Job?.Cancel();
            _frozenPending?.Job.Cancel();
        }
        _frozen = null;
        _frozenPending = null;
        if (keepProjection) return;
        DropProjection();
    }

    /// <summary>The projection's search, checked by now or never to be: nobody reads it.</summary>
    private void DropProjection()
    {
        _projectedJob?.Cancel();
        (_projectedJob, _projectedIds, _projectionDue) = (null, null, false);
        StartHolding(null);
    }

    /// <summary>What the projection was started from as your turn ended, kept to start it again held to the auto-plays that happened (decision #588).</summary>
    private SimAdapter.ProjectionInput? _projectionInput;

    /// <summary>The history after the freeze read so far (an index into it), whether the enemy turn has begun there, and your auto-plays before it.</summary>
    private int _heldScanAt;
    private bool _turnEndOver;
    private readonly List<CardPlayStartedEntry> _turnEndAutoPlays = new();
    /// <summary>Your teammates' auto-plays before it (decision #748), with each one's place among your teammates.</summary>
    private readonly List<(int Teammate, CardPlayStartedEntry Started)> _turnEndTeammateAutoPlays = new();

    /// <summary>The projection was held to the turn's end's auto-plays (started again, or left as it was: none came, or one it can't hold).</summary>
    private bool _heldDecided;

    /// <summary>Why the projection can't be held to what came after the freeze (a teammate's card, a card once the enemy turn began); null: it can.</summary>
    private SkipReason? _projectionUnheld;

    private void StartHolding(SimAdapter.ProjectionInput? input)
    {
        _projectionInput = input;
        _heldScanAt = _frozenAt;
        _turnEndOver = _heldDecided = false;
        _turnEndAutoPlays.Clear();
        _turnEndTeammateAutoPlays.Clear();
        _projectionUnheld = null;
    }

    /// <summary>
    /// The projection held to what came after the freeze (decision #588). Your auto-plays as the turn ended (Stampede's, Simpleton's, I Am Invincible, Howl
    /// from Beyond: SimEngine.AutoPostPlay) are the projection's own first part, a branch per pick, as the forecast's: once that part is over (the enemy turn
    /// has begun, or <paramref name="final"/>: the check is due), the projection is started again from the same board held to the plays that happened
    /// (AutoPlaysHeld, the forecast check's own test: decision #86), with the whole enemy turn to finish where the enemy turn's frames see it. A teammate's
    /// card as the turn ended, or any card once the enemy turn began, isn't one the projection follows: the check is skipped with why. Read a frame's new
    /// entries at a time, nothing allocated once it's decided.
    /// </summary>
    private void HoldProjection(CombatHistory history, Player me, bool final)
    {
        if (_projectedJob == null || _projectionInput is not { } input) return;
        var entries = history.Entries as IReadOnlyList<CombatHistoryEntry> ?? history.Entries.ToList();
        for (; _heldScanAt < entries.Count; _heldScanAt++)
        {
            var entry = entries[_heldScanAt];
            if (!_turnEndOver && SideOf(entry) == CombatSide.Enemy) _turnEndOver = true;
            if (entry is not CardPlayStartedEntry started) continue;
            if (_turnEndOver) _projectionUnheld ??= SkipReason.ProjectionCardPlayedAfter;
            else if (!started.CardPlay.IsAutoPlay) _projectionUnheld ??= SkipReason.ProjectionTeammatePlayed;
            else if (started.CardPlay.Card.Owner != me)
            {
                // A teammate's auto-play (their Stampede's or Simpleton's pick: decision #748), held as yours are where it's one of your teammates'.
                var teammate = started.CardPlay.Card.Owner is { } owner && Sts2State.Combat is { } combat ? SimAdapter.TeammateIndex(owner.Creature, me, combat) : -1;
                if (teammate < 0) _projectionUnheld ??= SkipReason.ProjectionTeammatePlayed;
                else if (started.CardPlay.IsFirstInSeries) _turnEndTeammateAutoPlays.Add((teammate, started));
            }
            else if (started.CardPlay.IsFirstInSeries) _turnEndAutoPlays.Add(started);
        }
        if (_heldDecided || !_turnEndOver && !final) return;
        _heldDecided = true;
        if (_projectionUnheld != null || _turnEndAutoPlays.Count == 0 && _turnEndTeammateAutoPlays.Count == 0) return;
        _projectedJob.Pinned = false;
        _projectedJob.Cancel();
        _projectedJob = SimAdapter.StartProjection(input, "the forecast audit's projection, held to your turn's end's auto-plays",
            AutoPlaysHeldBy(input.State, _turnEndAutoPlays, input.Ids, _turnEndTeammateAutoPlays.Count > 0 ? _turnEndTeammateAutoPlays : null), audit: true);
        _projectedJob.Pinned = true;
    }

    /// <summary>
    /// Your auto-plays as the turn ended (each the first of its series), as the forecast's branches record them (decision #86): how many, and each pick
    /// from the hand the forecast started from (by its identity there: SimAdapter.HandId), at the creature it was aimed at.
    /// </summary>
    private static AutoPlaysHeld AutoPlaysHeldBy(SimState start, IReadOnlyList<CardPlayStartedEntry> autoPlays, IReadOnlyDictionary<MegaCrit.Sts2.Core.Entities.Creatures.Creature, int> ids,
        IReadOnlyList<(int Teammate, CardPlayStartedEntry Started)>? teammateAutoPlays = null)
    {
        var picks = PicksFrom(start.You.AutoHand, autoPlays, ids);
        // A teammate's (decision #748): each from their hand as the forecast started from it (theirs is read into the check's state: decision #25).
        List<SimTeammatePick>? teammatePicks = null;
        if (teammateAutoPlays is { Count: > 0 })
        {
            teammatePicks = new List<SimTeammatePick>();
            foreach (var group in teammateAutoPlays.GroupBy(autoPlay => autoPlay.Teammate))
                if (group.Key < start.Teammates.Count)
                    teammatePicks.AddRange(PicksFrom(start.Teammates[group.Key].AutoHand, group.Select(autoPlay => autoPlay.Started).ToList(), ids)
                        .Select(pick => new SimTeammatePick(Who.Teammate(group.Key), pick)));
        }
        return new AutoPlaysHeld(autoPlays.Count, picks, teammatePicks);
    }

    /// <summary>The auto-plays that were picks from <paramref name="hand"/> (by each card's identity there: SimAdapter.HandId), each at the creature it was aimed at.</summary>
    private static List<SimPick> PicksFrom(List<SimHandCard>? hand, IReadOnlyList<CardPlayStartedEntry> autoPlays, IReadOnlyDictionary<MegaCrit.Sts2.Core.Entities.Creatures.Creature, int> ids)
    {
        var keys = hand?.ToDictionary(handCard => handCard.Id, handCard => handCard.Key);
        return keys == null ? new List<SimPick>() : autoPlays.Where(started => keys.ContainsKey(SimAdapter.HandId(started.CardPlay.Card)))
            .Select(started => new SimPick(keys[SimAdapter.HandId(started.CardPlay.Card)], SimAdapter.BoardIds.AimOf(ids, started.CardPlay.Card, started.CardPlay.Target))).ToList();
    }

    /// <summary>
    /// The teammates' auto-plays among <paramref name="entries"/> (each the first of its series), with each one's place among your teammates (SimAdapter's
    /// order, SimState.Teammates'): -1 for a card of no teammate's.
    /// </summary>
    private static List<(int Teammate, CardPlayStartedEntry Started)> TeammateAutoPlaysOf(IEnumerable<CombatHistoryEntry> entries, Player me, IReadOnlyList<Player> teammates) =>
        entries.OfType<CardPlayStartedEntry>()
            .Where(started => started.CardPlay.IsAutoPlay && started.CardPlay.IsFirstInSeries && started.CardPlay.Card.Owner is { } owner && owner != me)
            .Select(started => (IndexOf(teammates, started.CardPlay.Card.Owner!), started)).ToList();

    private static int IndexOf(IReadOnlyList<Player> players, Player player)
    {
        for (var i = 0; i < players.Count; i++)
            if (ReferenceEquals(players[i], player)) return i;
        return -1;
    }

    /// <summary>Checks the frozen turn, or counts it as not checked when its forecast never had a result.</summary>
    private void CheckFrozen(CombatHistory history, Player me, bool youDied = false)
    {
        // Its bonuses of your next turn's start (decision #483), held once that turn's play starts; none after your death. A search still on its way after the
        // whole enemy turn (frozen pending: decision #747) gets the audit's own wait (SimWait), as the projection's does, then counts as having no result.
        if (_frozen == null && _frozenPending is { } pending && pending.Job.Latest == null) SimWait.Ready(pending.Job, ownBudget: true);
        var frozen = Frozen();
        if (youDied) StopWatchingBonuses();
        else BonusesDue(frozen);
        if (frozen is { } forecast)
        {
            try { Compare(forecast, history, _frozenAt, me, youDied); }
            finally { _unknown = null; }
        }
        else
        {
            Skip(SkipReason.ForecastNoResult);
            _frozenPending?.Job.Cancel();
        }
        // The projection made a turn earlier, held to what its moves dealt in this window (decision #610).
        CheckLandings(history, me, youDied);
        // The projection is held to the moves the game rolls for your new turn, which it does only once its side's BeforeSideTurnStart is over
        // (CombatManager.StartTurn: the players' phase Start, then each enemy's PrepareForNextTurn); that hook can take frames, so it's checked
        // on the first frame of your turn past it (MovesRolled), never against the moves the enemies just made.
        var due = !youDied && _projectedJob != null;
        Unfreeze(cancel: false, keepProjection: due);
        _projectionDue = due;
    }

    /// <summary>A projection frozen as your turn ended, waiting for the game to roll the enemies' moves for your new turn.</summary>
    private bool _projectionDue;

    /// <summary>
    /// The game has rolled the enemies' moves for your new turn: CombatManager.StartTurn sets the players' phase to Start after its
    /// Hook.BeforeSideTurnStart, and calls each enemy's PrepareForNextTurn right after, with no wait between (on both branches); until then the
    /// phase is None.
    /// </summary>
    private static bool MovesRolled(Player me) => ProjectedIntentCheck.MoveRolled(TurnPointOf(me));

    /// <summary>Where your turn is, as the intent check reads it (PlayerCombatState.Phase; none without a combat state: not rolled).</summary>
    private static ProjectedIntentCheck.TurnPoint TurnPointOf(Player me) => me.PlayerCombatState?.Phase switch
    {
        PlayerTurnPhase.Start => ProjectedIntentCheck.TurnPoint.Starting,
        PlayerTurnPhase.AutoPrePlay => ProjectedIntentCheck.TurnPoint.AutoPlaying,
        PlayerTurnPhase.Play => ProjectedIntentCheck.TurnPoint.Playing,
        PlayerTurnPhase.AutoPostPlay or PlayerTurnPhase.End => ProjectedIntentCheck.TurnPoint.Ending,
        _ => ProjectedIntentCheck.TurnPoint.NotRolled,
    };

    /// <summary>
    /// The Intent Forecast's projection of the enemies' next moves (decision #304), started from the board as your turn ended and searched on a
    /// worker (SimJob) through the enemy turn, with each enemy's simulator id in it.
    /// </summary>
    private SimJob? _projectedJob;
    private IReadOnlyDictionary<MegaCrit.Sts2.Core.Entities.Creatures.Creature, int>? _projectedIds;

    /// <summary>
    /// The Intent Forecast's projection (decision #304), frozen as your turn ended, against each enemy's intent as your next turn starts: the move
    /// the game rolled, when the forecast gave it, must read what the projection said its intent would read then (each hit's GetSingleDamage, the
    /// game's own damage math on the board now). What it couldn't hold is counted by reason, never a pass: what the simulator can't follow, a card
    /// played after your turn ended (a teammate's), an enemy's death that wasn't certain (a projection works out no other: decisions #308, #909), a move the
    /// forecast didn't give, an extra turn (no roll: decision #888). An enemy it had dying for certain that lives is a mismatch.
    /// Where a roll before it changed what it counts, the projection counted only what's certain, and a mismatch says so (intent-projection-roll).
    /// </summary>
    private void CheckProjection(CombatHistory history, Player me)
    {
        _landingsHeld = null;
        // An extra turn (yours, or a teammate's): the enemies had no turn and rolled nothing (decision #888), so there's no move to hold.
        if (Sts2State.Combat is { } current && !ProjectedIntentCheck.EnemiesTurnCame(_frozenRound, current.RoundNumber))
        {
            Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionExtraTurn);
            return;
        }
        // What came after the freeze, read to its end now if the enemy turn's frames didn't (an extra turn has none).
        HoldProjection(history, me, final: true);
        if (_projectedJob is not { } job || _projectedIds is not { } ids || Sts2State.Combat is not { } combat) return;
        // Its search had the whole enemy turn; one still on its way now gets the audit's own wait (SimWait), then counts as not checked.
        if (!SimWait.Ready(job, ownBudget: true))
        {
            Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionStillOnItsWay);
            return;
        }
        if (job.Ready.IsFaulted || job.Projected is not { } projection)
        {
            Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionFailed);
            ModEntry.Log.Warn($"[audit] [intent] the projection's search failed: {job.Ready.Exception?.GetBaseException().Message}");
            return;
        }
        var projected = (Projection: projection, Ids: ids);
        // Your auto-plays as the turn ended are the projection's own (decision #588: held to the ones that happened); a teammate's card, or one played
        // once the enemy turn began, isn't one it followed.
        if (_projectionUnheld is { } unheld)
        {
            Telemetry.Audits.Skipped(Telemetry.Audits.Intent, unheld);
            return;
        }
        // The enemies that died since (your Thorns, its poison), held to the ones the projection had dying for certain (decision #909). Any other's death (a
        // roll's) isn't in it, so neither is what it sets off. One its death's code brought straight back died too (the Waterfall Giant, alive at
        // 999999999 HP with its move set to About to Blow).
        var died = _aliveAtFreeze.Where(entry => !entry.Key.IsAlive).Select(entry => entry.Value).ToHashSet();
        foreach (var hit in history.Entries.Skip(_frozenAt).OfType<DamageReceivedEntry>())
            if (hit.Result.WasTargetKilled && _aliveAtFreeze.TryGetValue(hit.Receiver, out var killed)) died.Add(killed);
        switch (ProjectedIntentCheck.Deaths(projected.Projection.Deaths, died))
        {
            case ProjectedIntentCheck.DeathHold.OneLived:
                var lived = _aliveAtFreeze.First(entry => projected.Projection.Deaths.Contains(entry.Value) && !died.Contains(entry.Value)).Key;
                var livedName = lived.Monster?.GetType().Name ?? "an enemy";
                var livedDetails = $"{livedName}: projected to die before your turn, it lives at {lived.CurrentHp} HP (turn {_frozenTurn + 1})";
                ModEntry.Log.Detail($"[audit] [intent] projection: {livedDetails}");
                Telemetry.Audits.Done(Telemetry.Audits.Intent, false, livedName);
                Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("intent", $"Intent forecast's projection had an enemy die that lived: {livedName}",
                    new[] { "intent-projection-death", livedName }, livedDetails);
                return;
            case ProjectedIntentCheck.DeathHold.AnotherDied:
                Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionEnemyDied);
                return;
        }
        var targets = combat.PlayerCreatures.ToList();
        _landingsHeld = new List<Landing>();
        _landingsRead = false;
        _aliveAtLanding = projected.Ids.Keys.Where(creature => creature.IsAlive).ToList();
        foreach (var (creature, id) in projected.Ids)
        {
            if (!creature.IsAlive || creature.Monster?.NextMove is not { } move || projected.Projection.Turns.Count == 0) continue;
            var name = creature.Monster.GetType().Name;
            if (move.Intents.Any(intent => intent is MegaCrit.Sts2.Core.MonsterMoves.Intents.HiddenIntent or MegaCrit.Sts2.Core.MonsterMoves.Intents.UnknownIntent)) continue; // nothing shown
            // Stunned in the enemy turn: its move is the stun's (STUNNED), not a roll. Where that is a move of its own in every way the forecast reads
            // (decision #586: Bowlbug Rock's Headbutt your block took whole stunning it into its Dizzy, its code, its follow-up and its intent), the
            // projection is held to that move; else (a stun's code that's none of its moves) the forecast can't give it, and ends before it (decision #647).
            var moveId = move.Id;
            if (creature.IsStunned)
            {
                if (SimAdapter.StunnedAs(creature.Monster, move) is not { } own)
                {
                    Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionMoveNotGiven, name);
                    continue;
                }
                moveId = own;
            }
            if (!projected.Projection.Turns[0].ContainsKey(id)) continue;
            // Its roll asked what the projection couldn't tell (decision #411): the forecast showed none, so there's nothing to hold the game's to. One
            // whose forecast ends at a later roll gave this one (decision #644): held to it.
            if (projected.Projection.FirstRollUnknown(id))
            {
                Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionRollUnfollowed, name);
                continue;
            }
            // The moves it rolled from the enemy's rules on the projected state (decision #309): the game's roll must be one of them.
            var gameMove = moveId == move.Id ? move.Id : $"{move.Id} ({moveId})";
            if (projected.Projection.ForecastOf(id) is { Count: > 0 } rolled && !rolled[0].Moves.Any(option => option.Move == moveId))
            {
                var rolledDetails = $"{name}: projected {string.Join(" or ", rolled[0].Moves.Select(option => option.Move))}, the game rolled {gameMove} (turn {_frozenTurn + 1})";
                ModEntry.Log.Detail($"[audit] [intent] projection: {rolledDetails}");
                Telemetry.Audits.Done(Telemetry.Audits.Intent, false, name);
                Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("intent", $"Intent forecast's projected move differs from the move the game rolled: {name}",
                    new[] { "intent-projection-move", name, moveId }, rolledDetails);
                continue;
            }
            if (projected.Projection.Of(turn: 0, id, moveId) is not { } hits)
            {
                Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionMoveNotGiven, name);
                continue;
            }
            if (hits.AtYourTurnStart is not { } predicted)
            {
                Telemetry.Audits.Skipped(Telemetry.Audits.Intent, hits.Unknown is { } unknown ? SkipReason.ProjectionUnknown.With(unknown) : SkipReason.ProjectionNotProjected, name);
                continue;
            }
            HoldLanding(creature, name, move.Id, moveId, gameMove, hits, IntentReading(creature, move, targets));
            // Its numbers are what the intent reads once your turn's start is over (decision #869): held to it as your turn's play begins.
            _intentsDue ??= new List<IntentDue>();
            _intentsDue.Add(new IntentDue(creature, name, move.Id, moveId, gameMove, predicted, hits.Uncertain, _frozenTurn + 1));
        }
        _intentsDueAt = history.Entries.Count();
    }

    /// <summary>A projected move the game rolled, its intent held to the projection's numbers as your turn's play begins (decision #869).</summary>
    private sealed record IntentDue(MegaCrit.Sts2.Core.Entities.Creatures.Creature Creature, string Name, string GameMoveId, string MoveId, string GameMove,
        IReadOnlyList<int> Projected, string? Uncertain, int Turn);

    /// <summary>The rolled moves whose intents are due as your turn's play begins, and the history's length at the roll.</summary>
    private List<IntentDue>? _intentsDue;
    private int _intentsDueAt;

    /// <summary>
    /// The rolled moves' intents against the projection's numbers, as your turn's play begins (decision #869): the projection follows your turn's start
    /// whole (ProjectedIntentCheck), so it's read where that start is over, never as the moves are rolled with its AfterSideTurnStart still to run (#642:
    /// Conductor's Baton's power on you as the Torch Head Amalgam's tackle was rolled, 22, gone as your turn's play began, the projection's 30). A card
    /// played since the roll, an enemy's death or a move set since then is something the projection doesn't follow there: not checked, with why.
    /// </summary>
    private void CheckIntentsDue(CombatHistory history)
    {
        if (_intentsDue is not { } due || Sts2State.Combat is not { } combat) return;
        _intentsDue = null;
        var since = history.Entries.Skip(_intentsDueAt).ToList();
        // A copy replayed as the turn starts (decision #910: only History Course's plays are a copy's) is one the projection played too: one it doesn't follow leaves its later turns unknown.
        var cardPlayed = since.OfType<CardPlayStartedEntry>().Any(started => !started.CardPlay.Card.IsDupe);
        var died = _aliveAtLanding.Any(creature => !creature.IsAlive) || since.OfType<DamageReceivedEntry>().Any(hit => hit.Result.WasTargetKilled && _aliveAtLanding.Contains(hit.Receiver));
        var targets = combat.PlayerCreatures.ToList();
        foreach (var held in due)
        {
            var move = held.Creature.Monster?.NextMove;
            switch (ProjectedIntentCheck.Held(died, sameMove: move?.Id == held.GameMoveId, cardPlayed))
            {
                case ProjectedIntentCheck.Hold.EnemyDied:
                    Telemetry.Audits.Skipped(Telemetry.Audits.Intent, held.Creature.IsAlive ? SkipReason.ProjectionEnemyDied : SkipReason.ProjectionItsEnemyDied, held.Name);
                    continue;
                case ProjectedIntentCheck.Hold.MoveChanged: Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionMoveChangedAtTurnStart, held.Name); continue;
                case ProjectedIntentCheck.Hold.CardPlayed: Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionCardPlayedAtTurnStart, held.Name); continue;
            }
            var shown = IntentReading(held.Creature, move!, targets);
            var matched = shown.SequenceEqual(held.Projected);
            // A roll before it changed what it counts (decision #308: another enemy's random pick, a random target): the projection counted only
            // what's certain, so the game's intent can differ in the outcome that changed it. Named, so a report says which it was.
            var certainOnly = held.Uncertain is { } why ? $"; only what's certain counted: {why}" : "";
            var details = $"{held.Name} {held.GameMove}: projected [{string.Join(", ", held.Projected)}] as your turn's play began, the game's intent [{string.Join(", ", shown)}] (turn {held.Turn}){certainOnly}";
            ModEntry.Log.Detail($"[audit] [intent] projection: {details}{(matched ? ", matched" : "")}");
            Telemetry.Audits.Done(Telemetry.Audits.Intent, matched, held.Name);
            if (matched) continue;
            Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("intent", held.Uncertain != null
                    ? $"Intent forecast counted only what's certain and the game's intent differs: {held.Name}"
                    : $"Intent forecast's projected damage differs from the intent the game showed: {held.Name}",
                new[] { held.Uncertain != null ? "intent-projection-roll" : "intent-projection", held.Name, held.MoveId }, details);
        }
    }

    /// <summary>The rolled moves' intents still held where your turn's play never began (the fight ended, a restore): each counted as not checked, with <paramref name="reason"/>.</summary>
    private void DropIntentsDue(SkipReason reason)
    {
        foreach (var held in _intentsDue ?? new List<IntentDue>()) Telemetry.Audits.Skipped(Telemetry.Audits.Intent, reason, held.Name);
        _intentsDue = null;
    }

    /// <summary>What an enemy's intent reads now: each hit's GetSingleDamage (the game's own damage math on the board now), as many as it repeats.</summary>
    internal static List<int> IntentReading(MegaCrit.Sts2.Core.Entities.Creatures.Creature creature, MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MoveState move,
        List<MegaCrit.Sts2.Core.Entities.Creatures.Creature> targets)
    {
        var shown = new List<int>();
        foreach (var attack in move.Intents.OfType<MegaCrit.Sts2.Core.MonsterMoves.Intents.AttackIntent>())
        {
            var single = attack.GetSingleDamage(targets, creature);
            for (var hit = 0; hit < Math.Max(1, attack.Repeats); hit++) shown.Add(single);
        }
        return shown;
    }

    /// <summary>
    /// A projected move the game rolled, held to what it deals a turn later (decision #610): the hits the Intent Forecast showed as they land, its
    /// intent as your turn's play began (null: not read yet) and the move it was then, and whether a roll before it left only what's certain counted.
    /// </summary>
    private sealed class Landing
    {
        public required MegaCrit.Sts2.Core.Entities.Creatures.Creature Creature { get; init; }
        public required string Name { get; init; }
        public required string GameMoveId { get; init; }
        public required string MoveId { get; init; }
        public required string GameMove { get; init; }
        public required IReadOnlyList<int> Lands { get; init; }
        public string? Uncertain { get; init; }
        public List<int>? AtPlay { get; set; }
        public int Turn { get; init; }
    }

    /// <summary>The projection's moves the game rolled as your turn started, until your turn ends (then read against their intents then).</summary>
    private List<Landing>? _landingsHeld;
    /// <summary>Their intents were read as your turn's play began (after your turn's start, which the projection follows).</summary>
    private bool _landingsRead;
    /// <summary>The projection's enemies alive as they were held: one that died on your turn changes what the others do, which a projection doesn't work out.</summary>
    private List<MegaCrit.Sts2.Core.Entities.Creatures.Creature> _aliveAtLanding = new();
    /// <summary>The ones your turn didn't change, checked in its window (that turn's forecast check's own).</summary>
    private List<Landing>? _landingsDue;
    /// <summary>Main only (no IntendedHpLoss): something could change the HP a hit takes as your turn ended, so a hit's damage before block can't be read back.</summary>
    private bool _hpLossChanged;

    private void HoldLanding(MegaCrit.Sts2.Core.Entities.Creatures.Creature creature, string name, string gameMoveId, string moveId, string gameMove, ProjectedHits hits, List<int> shown)
    {
        if (hits.Lands is not { } lands)
        {
            if (shown.Count > 0) Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionLandedUnknown.With(hits.Unknown ?? "not projected"), name);
            return;
        }
        // A move that deals you nothing, shown as nothing, holds nothing to check.
        if (lands.Count == 0 && shown.Count == 0) return;
        _landingsHeld?.Add(new Landing { Creature = creature, Name = name, GameMoveId = gameMoveId, MoveId = moveId, GameMove = gameMove, Lands = lands, Uncertain = hits.Uncertain, Turn = _frozenTurn + 1 });
    }

    /// <summary>The held moves' intents as your turn's play begins: your turn's start is the projection's own, your plays aren't.</summary>
    private void ReadLandings()
    {
        if (_landingsRead || _landingsHeld is not { } held || Sts2State.Combat is not { } combat) return;
        _landingsRead = true;
        var targets = combat.PlayerCreatures.ToList();
        foreach (var landing in held)
            if (landing.Creature.IsAlive && landing.Creature.Monster?.NextMove is { } move && move.Id == landing.GameMoveId)
                landing.AtPlay = IntentReading(landing.Creature, move, targets);
    }

    /// <summary>
    /// Your turn ended (<paramref name="frozen"/>: its forecast frozen, so its window will be checked): the held moves whose intents read as they did as
    /// your turn's play began are due in that window; one your turn changed is left out (a projection follows none of your plays), and so is one whose
    /// enemy died, or whose hits counted what the enemies do before them where another died (ProjectedIntentCheck.AtTurnEnd, decision #907).
    /// </summary>
    private void LandingsAtTurnEnd(Player me, bool frozen)
    {
        var held = _landingsHeld;
        (_landingsHeld, _landingsDue) = (null, null);
        if (held is not { Count: > 0 }) return;
        if (!frozen || Sts2State.Combat is not { } combat)
        {
            foreach (var landing in held) Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ModelsNotRead.Under("projection as it lands"), landing.Name);
            return;
        }
        var died = _aliveAtLanding.Any(creature => !creature.IsAlive);
        var targets = combat.PlayerCreatures.ToList();
        var due = new List<Landing>();
        foreach (var landing in held)
        {
            var alive = landing.Creature.IsAlive;
            var sameIntent = alive && landing.AtPlay is { } atPlay && landing.Creature.Monster?.NextMove is { } move && move.Id == landing.GameMoveId
                && IntentReading(landing.Creature, move, targets).SequenceEqual(atPlay);
            switch (ProjectedIntentCheck.AtTurnEnd(itsEnemyDied: !alive, sameIntent, anotherDied: died, landsAsItReads: landing.AtPlay?.SequenceEqual(landing.Lands) == true))
            {
                case ProjectedIntentCheck.LandingHold.Compare: due.Add(landing); break;
                case ProjectedIntentCheck.LandingHold.ItsEnemyDied: Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionLandedItsEnemyDied, landing.Name); break;
                case ProjectedIntentCheck.LandingHold.IntentChanged: Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionLandedIntentChanged, landing.Name); break;
                case ProjectedIntentCheck.LandingHold.AnotherDied: Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionLandedAnotherDied, landing.Name); break;
            }
        }
        _landingsDue = due;
        _hpLossChanged = BeforeBlockOf == null && HpLossChanged(me, combat);
    }

    /// <summary>
    /// Each held move's hits on you in its turn's window (the forecast check's own: your turn's end and the enemy turn), each before your block, against
    /// the hits the Intent Forecast showed as they land (decision #610). A mismatch is reported like the projection's others (intent-projection-landed,
    /// or -roll where only what's certain was counted); what can't be held is counted by reason.
    /// </summary>
    private void CheckLandings(CombatHistory history, Player me, bool youDied)
    {
        var due = _landingsDue;
        _landingsDue = null;
        if (due is not { Count: > 0 }) return;
        var (window, _, sawEnemy) = WindowFrom(history, _frozenAt);
        SkipReason? all = youDied ? SkipReason.ProjectionLandedYouDied
            : !sawEnemy ? SkipReason.ProjectionLandedExtraTurn
            // Your turn's end's auto-plays (Stampede's, Simpleton's) aren't the projection's: it's past the turn its own picks were held to (decision #588).
            : window.OfType<CardPlayStartedEntry>().Any() ? SkipReason.ProjectionLandedCardPlayed
            : window.OfType<DamageReceivedEntry>().Any(hit => hit.Result.WasTargetKilled && hit.Receiver.Side == CombatSide.Enemy) ? SkipReason.ProjectionEnemyDied
            : null;
        if (all is { } reason)
        {
            // The dead one itself makes no hit to hold; the others' enemy turn went on without it, which the projection doesn't work out.
            foreach (var landing in due)
                Telemetry.Audits.Skipped(Telemetry.Audits.Intent, reason == SkipReason.ProjectionEnemyDied && !landing.Creature.IsAlive ? SkipReason.ProjectionLandedItsEnemyDied : reason, landing.Name);
            return;
        }
        foreach (var landing in due)
        {
            var hits = window.OfType<DamageReceivedEntry>()
                .Where(hit => hit.Dealer == landing.Creature && hit.Result.Props.HasFlag(MegaCrit.Sts2.Core.ValueProps.ValueProp.Move) && SideOf(hit) == CombatSide.Enemy).ToList();
            var dealt = HitsOnYouBeforeBlock(hits, me);
            if (dealt == null)
            {
                Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionLandedRedirected, landing.Name);
                continue;
            }
            if (dealt.Any(amount => amount == null))
            {
                Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionLandedHpLossUnread, landing.Name);
                continue;
            }
            var landed = dealt.Select(amount => amount!.Value).ToList();
            var differs = LandedCheck.Differs(landing.Lands, landed);
            var certainOnly = landing.Uncertain is { } why ? $"; only what's certain counted: {why}" : "";
            var details = $"{landing.Name} {landing.GameMove}: shown as it lands [{string.Join(", ", landing.Lands)}] as turn {landing.Turn} started, " +
                          $"it dealt [{string.Join(", ", landed)}] before your block{(differs != null ? $" ({differs})" : "")}{certainOnly}";
            ModEntry.Log.Detail($"[audit] [intent] projection as it lands: {details}{(differs == null ? ", matched" : "")}");
            Telemetry.Audits.Done(Telemetry.Audits.Intent, differs == null, landing.Name);
            if (differs == null) continue;
            Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("intent", landing.Uncertain != null
                    ? $"Intent forecast counted only what's certain and its attack dealt otherwise: {landing.Name}"
                    : $"Intent forecast's damage as it lands differs from what its attack dealt: {landing.Name}",
                new[] { landing.Uncertain != null ? "intent-projection-landed-roll" : "intent-projection-landed", landing.Name, landing.MoveId }, details);
        }
    }

    /// <summary>
    /// A move's hits on you, each before your block (null: one is unknown), from its entries in the window (<paramref name="hits"/>); null where a creature took a
    /// share that can't be read: a hit on a pet itself, or on main any share (no OriginalTarget there). On beta each hit on you is your result, then the shares
    /// others took of it (DamageResults.AllResults' order, each result's OriginalTarget you): Osty's and Wuppy's, told by their redirect hooks (decision #612).
    /// </summary>
    private List<int?>? HitsOnYouBeforeBlock(List<DamageReceivedEntry> hits, Player me)
    {
        if (BeforeBlockOf is not { } intendedOf || OriginalTargetOf is not { } originalOf)
        {
            if (hits.Any(hit => !hit.Receiver.IsPlayer)) return null;
            return hits.Where(hit => hit.Receiver == me.Creature)
                .Select(hit => LandedCheck.BeforeBlock(hit.Result.BlockedDamage, intendedHpLoss: null, hit.Result.UnblockedDamage, hit.Result.OverkillDamage, _hpLossChanged)).ToList();
        }
        var dealt = new List<int?>();
        int? blocked = null, intended = null;
        var shares = new List<LandedCheck.Share>();
        void Close()
        {
            if (blocked is { } yourBlock && intended is { } yourHp) dealt.Add(LandedCheck.BeforeBlockWithShares(yourBlock, yourHp, shares));
            (blocked, intended) = (null, null);
            shares.Clear();
        }
        foreach (var hit in hits)
        {
            if (hit.Receiver == me.Creature)
            {
                Close();
                (blocked, intended) = (hit.Result.BlockedDamage, intendedOf(hit.Result));
                continue;
            }
            var meant = originalOf(hit.Result);
            if (meant == me.Creature && blocked != null) shares.Add(new LandedCheck.Share(ShareWayOf(hit.Receiver), intendedOf(hit.Result)));
            // A teammate's hit, or a share of one: theirs. A hit on a pet itself, or a share with no hit on you before it: not one to read.
            else if (meant != me.Creature && meant.IsPlayer) continue;
            else return null;
        }
        Close();
        return dealt;
    }

    /// <summary>How a creature takes a share of a hit meant for its owner, by the redirect hook its powers' classes answer (WuppysLoyaltyPower's, DieForYouPower's).</summary>
    private static LandedCheck.ShareWay ShareWayOf(MegaCrit.Sts2.Core.Entities.Creatures.Creature creature)
    {
        bool before = false, after = false;
        foreach (var power in creature.Powers)
        {
            var type = power.GetType();
            before |= Answers(type, nameof(MegaCrit.Sts2.Core.Models.AbstractModel.ModifyPreBlockDamageTarget));
            after |= Answers(type, nameof(MegaCrit.Sts2.Core.Models.AbstractModel.ModifyUnblockedDamageTarget));
        }
        return before == after ? LandedCheck.ShareWay.Unknown : before ? LandedCheck.ShareWay.BeforeBlock : LandedCheck.ShareWay.AfterBlock;
    }

    private static bool Answers(Type type, string hook) =>
        type.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).Any(method => method.Name == hook && method.DeclaringType != typeof(MegaCrit.Sts2.Core.Models.AbstractModel));

    /// <summary>A hit's damage before block on beta: what the block took and the HP it meant to take after it (IntendedHpLoss: before ModifyHpLost).</summary>
    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int IntendedHpLossOf(MegaCrit.Sts2.Core.Entities.Creatures.DamageResult result) => result.IntendedHpLoss;

    private static readonly Func<MegaCrit.Sts2.Core.Entities.Creatures.DamageResult, int>? BeforeBlockOf =
        BetaOnly.Gate<Func<MegaCrit.Sts2.Core.Entities.Creatures.DamageResult, int>>(IntendedHpLossOf);

    /// <summary>The creature a hit's result was meant for on beta (DamageResult.OriginalTarget: Osty or Wuppy may take its place).</summary>
    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static MegaCrit.Sts2.Core.Entities.Creatures.Creature OriginalTargetOfResult(MegaCrit.Sts2.Core.Entities.Creatures.DamageResult result) => result.OriginalTarget;

    private static readonly Func<MegaCrit.Sts2.Core.Entities.Creatures.DamageResult, MegaCrit.Sts2.Core.Entities.Creatures.Creature>? OriginalTargetOf =
        BetaOnly.Gate<Func<MegaCrit.Sts2.Core.Entities.Creatures.DamageResult, MegaCrit.Sts2.Core.Entities.Creatures.Creature>>(OriginalTargetOfResult);

    private static readonly Dictionary<Type, Sim.HpLossReach> HpLossReachOf = new();

    /// <summary>
    /// Something in the fight could change the HP a hit an enemy deals you takes (decision #611): a ModifyHpLost hook of its own whose code can act on that hit
    /// (Tungsten Rod, your Intangible or Buffer; not an enemy's Hardened Shell, kept to its owner's hits, nor your Boot, kept to the hits you deal). A class
    /// whose passes don't read acts on any hit.
    /// </summary>
    private static bool HpLossChanged(Player me, CombatState combat)
    {
        foreach (var listener in me.RunState.IterateHookListeners(combat))
        {
            var type = listener.GetType();
            if (!HpLossReachOf.TryGetValue(type, out var reach)) HpLossReachOf[type] = reach = ReachOf(type);
            if (reach == Sim.HpLossReach.None) continue;
            var owner = OwnerCreatureOf(listener);
            if (LandedCheck.ActsOnAHitOnYou(reach, ownedByYou: owner == null || owner == me.Creature, ownedByAnEnemy: owner == null || owner.Side == CombatSide.Enemy)) return true;
        }
        return false;
    }

    /// <summary>A class's HP-loss passes' reach, read from their code (HookReader); one with such a hook that doesn't read reaches anyone.</summary>
    private static Sim.HpLossReach ReachOf(Type type)
    {
        var passes = type.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
            .Any(method => method.Name.StartsWith("ModifyHpLost", StringComparison.Ordinal) && method.DeclaringType != typeof(MegaCrit.Sts2.Core.Models.AbstractModel));
        if (!passes) return Sim.HpLossReach.None;
        try
        {
            var reading = Sim.HookReader.Read(type, Procs.Programs.RuntimeCode.Read);
            if (reading.Hooks.Any(hook => hook.Hook.StartsWith("ModifyHpLost", StringComparison.Ordinal) && hook.Gap != null)) return Sim.HpLossReach.Anyone;
            return Sim.HpLossReaches.Of(reading.Spec.Hooks) is var reach and not Sim.HpLossReach.None ? reach : Sim.HpLossReach.Anyone;
        }
        catch
        {
            return Sim.HpLossReach.Anyone;
        }
    }

    /// <summary>The creature a listener's own tests name as its owner: a power's, a relic's or a card's player's; null for any other.</summary>
    private static MegaCrit.Sts2.Core.Entities.Creatures.Creature? OwnerCreatureOf(MegaCrit.Sts2.Core.Models.AbstractModel listener) => listener switch
    {
        MegaCrit.Sts2.Core.Models.PowerModel power => power.Owner,
        MegaCrit.Sts2.Core.Models.RelicModel relic => relic.Owner?.Creature,
        MegaCrit.Sts2.Core.Models.CardModel card => card.Owner?.Creature,
        _ => null,
    };

    private int _frozenAt;
    private int _frozenTurn;
    private int _frozenRound;
    /// <summary>
    /// The players' turn numbers added up on your turn's last frame (_lastTurns: as read each frame) and as the turn was frozen, with the teammates counted
    /// (decision #912): an extra turn raises only its players', so yours alone doesn't tell a teammate's.
    /// </summary>
    private int _lastTurns, _frozenTurns;
    private IReadOnlyList<Player> _frozenTeammates = Array.Empty<Player>();

    /// <summary>The projection's enemies alive as it was frozen, with their simulator ids.</summary>
    private Dictionary<MegaCrit.Sts2.Core.Entities.Creatures.Creature, int> _aliveAtFreeze = new();

    private CombatHistory? _history;
    private int _checked;
    private int _matched;
    /// <summary>
    /// Decision #92, rule 1: turns not checked, by reason (a gap, not a pass), and what the forecasts didn't model, by reason
    /// (rule 2): both in the combat summary, so the logs show which gaps come up and how often.
    /// </summary>
    private static readonly Dictionary<string, int> Skips = new(), Gaps = new(), BoardCounts = new();

    private static readonly OddsTally FightOdds = new();
    private static readonly OddsTally _sessionOdds = new();
    private static bool _driftReported;

    private void Odds(string what, SimChance chance, bool happened)
    {
        if (chance.High <= 0 || chance.Low >= 1) return; // certain either way: the checks above hold those
        ModEntry.Log.Detail($"[audit] [odds] turn {_frozenTurn}: {what}: predicted {chance.Text()}, {(happened ? "happened" : "didn't")}");
        FightOdds.Add(chance, happened);
        _sessionOdds.Add(chance, happened);
        if (!_sessionOdds.Drifted || _driftReported) return;
        _driftReported = true;
        Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("odds", $"Forecast odds: what happened is far from the chances shown ({_sessionOdds.Text()})",
            new[] { "odds-drift" }, $"Over this session, the chances shown (your death, enemies' before they act, the most likely outcome) don't match what happened: {_sessionOdds.Text()}. " +
            "Each chance is logged as [audit] [odds] in the game log.", new Dictionary<string, string>(), new Dictionary<string, string> { ["check"] = "odds" });
    }

    private Dictionary<MegaCrit.Sts2.Core.Entities.Creatures.Creature, Features.IntentDetailsFeature.Shown> _intentsShown = new(ReferenceEqualityComparer.Instance);

    /// <summary>The creatures on the board when the intents were shown (as your turn ended): one the enemy turn spawns isn't among them.</summary>
    private HashSet<MegaCrit.Sts2.Core.Entities.Creatures.Creature> _onBoard = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The enemies' side's creatures that joined the fight in the frozen turn (decision #596), in the order they joined: none of <see cref="_onBoard"/>,
    /// seen as the game adds them (CombatManager.AddCreature raises CreaturesChanged, as does a creature's removal after its death: one that joins and
    /// dies in the turn is kept here), through your turn's end and the enemy turn, never your next turn's start.
    /// </summary>
    private readonly List<MegaCrit.Sts2.Core.Entities.Creatures.Creature> _joined = new();
    private bool _joinedEnemySide, _joinedClosed;
    private CombatManager? _joinedWatched;

    private void WatchJoins()
    {
        var manager = CombatManager.Instance;
        if (ReferenceEquals(manager, _joinedWatched)) return;
        if (_joinedWatched != null) _joinedWatched.CreaturesChanged -= OnCreaturesChanged;
        _joinedWatched = manager;
        manager.CreaturesChanged += OnCreaturesChanged;
    }

    private void StartJoins(CombatState combat)
    {
        _joined.Clear();
        _joinedEnemySide = _joinedClosed = false;
        // One that joined after the forecast was made, on your turn's last frame.
        NoteJoins(combat.Enemies);
    }

    /// <summary>Raised inside the game's own code (CombatManager.AddCreature, RemoveCreature): nothing thrown here may reach it.</summary>
    private void OnCreaturesChanged(CombatState state)
    {
        try
        {
            if (!HasFrozen || _joinedClosed) return;
            if (state.CurrentSide == CombatSide.Enemy) _joinedEnemySide = true;
            else if (_joinedEnemySide)
            {
                // Your next turn: what joins now isn't the frozen turn's.
                _joinedClosed = true;
                return;
            }
            NoteJoins(state.Enemies);
        }
        catch (Exception exception)
        {
            ModEntry.Log.Detail($"[audit] joined creatures: not followed ({exception.GetType().Name}: {exception.Message})");
            Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(exception, "forecast-audit-joined");
        }
    }

    private void NoteJoins(IReadOnlyList<MegaCrit.Sts2.Core.Entities.Creatures.Creature> enemies)
    {
        foreach (var creature in enemies)
            if (!_onBoard.Contains(creature) && !_joined.Contains(creature, ReferenceEqualityComparer.Instance)) _joined.Add(creature);
    }

    /// <summary>
    /// The creatures that joined in the frozen turn, as they stood when its enemy turn was over (<paramref name="windowEnd"/>: the history's first entry past
    /// it): what your next turn's start did to them so far (its hits, its powers) is taken back out.
    /// </summary>
    private List<JoinedCreature> JoinedCreatures(CombatHistory history, int windowEnd)
    {
        var result = new List<JoinedCreature>();
        if (_joined.Count == 0) return result;
        var after = history.Entries.Skip(windowEnd).ToList();
        var slots = Sts2State.Combat?.Encounter?.Slots;
        foreach (var creature in _joined)
        {
            var monster = creature.Monster;
            var hp = creature.CurrentHp + after.OfType<DamageReceivedEntry>().Where(hit => hit.Result.Receiver == creature).Sum(hit => hit.Result.UnblockedDamage);
            PowerSet? powers = null;
            if (hp > 0)
            {
                powers = SimReaders.Powers(creature, _ => null);
                foreach (var received in after.OfType<PowerReceivedEntry>().Where(received => received.Actor == creature))
                {
                    var power = PowerId.Of(received.Power.GetType().Name);
                    var amount = powers[power] - (int)received.Amount;
                    powers = amount == 0 ? powers.Without(power) : powers.With(power, amount);
                }
            }
            var inSlot = creature.SlotName != null && slots?.Contains(creature.SlotName) == true;
            result.Add(new JoinedCreature(monster?.GetType().Name ?? "", monster == null ? "creature" : TurnEndModel.SafeTitle(monster), inSlot, hp, creature.MaxHp, powers));
        }
        return result;
    }

    /// <summary>
    /// Intent Details against the enemy turn (decision #98): each enemy that made the move its intent showed, the block it gained
    /// during that move and the powers it applied (the history entries between the enemy's previous move and its own move entry).
    /// A power Artifact took leaves no entry: not reported.
    /// </summary>
    private List<string> IntentIssues(List<CombatHistoryEntry> window)
    {
        var issues = new List<string>();
        var start = window.FindIndex(entry => SideOf(entry) == CombatSide.Enemy);
        if (start < 0) return issues;
        for (var i = start; i < window.Count; i++)
        {
            if (window[i] is not MonsterPerformedMoveEntry monsterPerformedMoveEntry || monsterPerformedMoveEntry.Monster.Creature is not { } creature || !_intentsShown.TryGetValue(creature, out var shown)) continue;
            var span = window.Skip(start).Take(i - start + 1).ToList();
            start = i + 1;
            if (monsterPerformedMoveEntry.Move.Id != shown.MoveId) continue; // another move than the intent showed (stunned, changed): nothing to compare
            var name = monsterPerformedMoveEntry.Monster.GetType().Name;
            if (shown.Block is { } block)
            {
                var gained = span.OfType<BlockGainedEntry>().Where(blockGainedEntry => blockGainedEntry.Receiver == creature).Sum(blockGainedEntry => blockGainedEntry.Amount);
                if (gained != block) issues.Add($"intent block: {name}'s {shown.MoveId} showed {block}, it gained {gained}");
            }
            // Intent Forecast shows a later move's own amounts, without the block math (decision #399): held to the same move when it's made.
            if (shown.ForecastBlock is { } forecastBlock)
            {
                var gained = span.OfType<BlockGainedEntry>().Where(blockGainedEntry => blockGainedEntry.Receiver == creature).Sum(blockGainedEntry => blockGainedEntry.Amount);
                if (gained != forecastBlock) issues.Add($"intent forecast block: {name}'s {shown.MoveId} forecast {forecastBlock}, it gained {gained}");
            }
            var applied = span.OfType<PowerReceivedEntry>().Where(powerReceivedEntry => powerReceivedEntry.Applier == creature).ToList();
            // A move can apply a power with no applier, to its own monster (Devoted Sculptor's Ritual: PowerCmd.Apply(..., null)) or to
            // you (Slimed Berserker's Leeching Hug: Weak, applier null): counted for the powers the intent showed, when it's on its
            // monster or gives some (powers ticking down lose some). Not for "applied, not shown": ticking powers have no applier either.
            var ownless = span.OfType<PowerReceivedEntry>()
                .Where(powerReceivedEntry => powerReceivedEntry.Applier == null && (powerReceivedEntry.Actor == creature || powerReceivedEntry.Amount > 0)).ToList();
            var artifact = span.OfType<PowerReceivedEntry>().Any(powerReceivedEntry => powerReceivedEntry.Power is MegaCrit.Sts2.Core.Models.Powers.ArtifactPower && powerReceivedEntry.Amount < 0);
            foreach (var power in shown.Powers)
            {
                if (power.Maybe) continue; // only on some branches, shown as ? (decision #109): nothing promised either way
                var same = applied.Concat(ownless).Where(powerReceivedEntry => powerReceivedEntry.Power.GetType() == power.Power).ToList();
                if (same.Count == 0)
                {
                    if (!artifact) issues.Add($"intent power: {name}'s {shown.MoveId} showed {power.Power.Name}, it applied none");
                }
                else if (power.Amount is { } amount && same.All(powerReceivedEntry => powerReceivedEntry.Amount != amount))
                    issues.Add($"intent power: {name}'s {shown.MoveId} showed {power.Power.Name} {amount}, it applied {string.Join(", ", same.Select(powerReceivedEntry => powerReceivedEntry.Amount))}");
            }
            // A power on a creature the move made is held like any other (decision #842): MovePowers reads the monster's own methods a move calls
            // (decision #838), so the Fabricator's and the Ovicopter's Minion on what they make is shown, and one it doesn't read is a gap to report.
            // A power the enemy gives itself through one of its own powers' code (Suck's Strength after its attack: AfterAttack) isn't the move's:
            // Intent Details shows what the move's code applies, and the simulator follows the power's (the projected damage holds it to that).
            var ownPowers = creature.Powers.Select(power => power.GetType()).ToList();
            bool FromItsOwnPower(PowerReceivedEntry powerReceivedEntry) =>
                powerReceivedEntry.Actor == creature && ownPowers.Any(own => own != powerReceivedEntry.Power.GetType() && ProcAudit.PowersAppliedInCode(own).Contains(powerReceivedEntry.Power.GetType()));
            foreach (var type in applied.Where(powerReceivedEntry => !FromItsOwnPower(powerReceivedEntry))
                         .Select(powerReceivedEntry => powerReceivedEntry.Power.GetType()).Distinct().Where(type => shown.Powers.All(power => power.Power != type)))
                issues.Add($"intent power: {name}'s {shown.MoveId} applied {type.Name}, not shown");
        }
        return issues;
    }

    private static void CountIn(Dictionary<string, int> counts, string reason) => counts[reason] = (counts.TryGetValue(reason, out var count) ? count : 0) + 1;

    // ---- the bonuses your next turn's start pays (decision #483)

    /// <summary>
    /// Your relics with a bonus your next turn's start pays, judged on the turn's outcome (ReadModel.PaysAsTheNextTurnStarts: Pocketwatch's draws, Pael's
    /// Tears' energy), watched for their flash from your turn's end until your next turn's play phase: each one's code flashes as it pays, and only then
    /// (Pocketwatch.AfterModifyingHandDraw, told only to a listener whose ModifyHandDraw changed the count; PaelsTears.AfterSideTurnStart on its kept flag).
    /// </summary>
    private readonly List<MegaCrit.Sts2.Core.Models.RelicModel> _bonusRelics = new();
    private readonly HashSet<MegaCrit.Sts2.Core.Models.RelicModel> _bonusFlashed = new(ReferenceEqualityComparer.Instance);

    /// <summary>What the frozen forecast said of each watched relic's bonus (paid in every branch, in some), or why it can't say; held as your next turn's play starts.</summary>
    private List<(MegaCrit.Sts2.Core.Models.RelicModel Relic, bool Every, bool Some, SkipReason? NotChecked)>? _bonusDue;

    /// <summary>Why the frozen forecast whose bonuses are held was unknown, for their stream lines (decision #687); null where it was known.</summary>
    private IReadOnlyList<string>? _bonusUnknown;

    /// <summary>Why the forecast being checked (<see cref="Compare"/>) was unknown, for its stream lines (decision #687); null outside it, or where it was known.</summary>
    private IReadOnlyList<string>? _unknown;

    private void OnBonusFlashed(MegaCrit.Sts2.Core.Models.RelicModel relic, IEnumerable<MegaCrit.Sts2.Core.Entities.Creatures.Creature> _) => _bonusFlashed.Add(relic);

    /// <summary>As your turn ends: your relics with a bonus your next turn's start pays, watched for their flash.</summary>
    private void WatchBonuses(Player me)
    {
        // An extra turn others took ends with your next turn still to come: the bonuses due then are this forecast's from here (decision #927).
        foreach (var (relic, _, _, _) in _bonusDue ?? new())
            Telemetry.DevEvents.Post(new Telemetry.CheckSkipped(Telemetry.Audits.Forecast, _frozenTurn, SkipReason.ExtraTurnOfOthersFirst.Under("next turn's bonus"), relic.GetType().Name) { Unknown = _bonusUnknown });
        StopWatchingBonuses();
        foreach (var relic in me.Relics)
        {
            if (SimModels.Get(relic.GetType().Name) is not ReadModel { PaysAsTheNextTurnStarts: true }) continue;
            relic.Flashed += OnBonusFlashed;
            _bonusRelics.Add(relic);
        }
    }

    private void StopWatchingBonuses()
    {
        foreach (var relic in _bonusRelics) relic.Flashed -= OnBonusFlashed;
        _bonusRelics.Clear();
        _bonusFlashed.Clear();
        _bonusDue = null;
        _bonusUnknown = null;
    }

    /// <summary>As the frozen turn is checked: what its forecast said of each watched relic's bonus, held once your next turn's play starts (CheckBonuses).</summary>
    private void BonusesDue(TurnEndModel? forecast)
    {
        if (_bonusRelics.Count == 0) return;
        _bonusDue = new();
        _bonusUnknown = forecast is { Outcome.AnyUnmodelled: true } ? Telemetry.CheckSkipped.UnknownOf(forecast.Outcome.UnmodelledReasons) : null;
        foreach (var relic in _bonusRelics)
        {
            var name = relic.GetType().Name;
            SkipReason? notChecked = forecast == null ? SkipReason.ForecastNoResult
                : forecast.Outcome.Truncated ? SkipReason.ForecastStoppedAtCap
                : forecast.Outcome.AnyUnmodelled ? SkipReason.ForecastMetUnmodelled
                : null;
            _bonusDue.Add((relic, forecast?.Outcome.PaidInEvery(name, owner: null) == true, forecast?.Outcome.PaidInSome(name, owner: null) == true, notChecked));
        }
    }

    /// <summary>
    /// Your next turn's play has started: each watched relic's bonus as the forecast frozen at your turn's end said (paid in every branch, in none), against
    /// whether it flashed as the turn started. One paid in some branches only is a chance, never a mismatch.
    /// </summary>
    private void CheckBonuses()
    {
        const string BonusCheck = "next turn's bonus";
        foreach (var (relic, every, some, notChecked) in _bonusDue ?? new())
        {
            var name = relic.GetType().Name;
            if (notChecked != null) { Telemetry.DevEvents.Post(new Telemetry.CheckSkipped(Telemetry.Audits.Forecast, _frozenTurn, notChecked.Under(BonusCheck), name) { Unknown = _bonusUnknown }); continue; }
            var flashed = _bonusFlashed.Contains(relic);
            if (some && !every) { Telemetry.DevEvents.Post(new Telemetry.CheckSkipped(Telemetry.Audits.Forecast, _frozenTurn, SkipReason.PaidInSomeOutcomes.Under(BonusCheck), name) { Unknown = _bonusUnknown }); continue; }
            var matched = every == flashed;
            var details = $"{name}: the forecast at your turn {_frozenTurn}'s end had it {(every ? "paid" : "not paid")} as your next turn starts; it {(flashed ? "flashed" : "didn't flash")}";
            ModEntry.Log.Detail($"[audit] [bonus] {details}{(matched ? ", matched" : "")}");
            // The turn whose forecast it was (_frozenTurn), not the turn just begun.
            Telemetry.DevEvents.Post(new Telemetry.CheckDone(Telemetry.Audits.Forecast, _frozenTurn, matched, name) { Unknown = _bonusUnknown });
            if (!matched) Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("forecast", $"Forecast audit: next turn's bonus: {name} {(every ? "not paid" : "paid")}",
                new[] { "next turn's bonus", name }, details);
        }
        StopWatchingBonuses();
    }

    /// <summary>A turn (or part of one) not checked: counted for the combat summary, and in the session's counts (decision #108).</summary>
    private void Skip(SkipReason reason, int? turn = null)
    {
        CountIn(Skips, reason.Text);
        Telemetry.DevEvents.Post(new Telemetry.CheckSkipped(Telemetry.Audits.Forecast, turn ?? _frozenTurn, reason, Detail: null) { Unknown = _unknown });
    }

    public void OnFrame(OverlayHost host)
    {
        var me = Sts2State.Me;
        Watch(me?.Creature);
        if (me == null || !Sts2State.InCombat)
        {
            Summarize();
            Unfreeze(cancel: true);
            (_landingsHeld, _landingsDue) = (null, null);
            StopWatchingBonuses();
            _wasPlayerTurn = false;
            _history = null;
            return;
        }

        var executor = MegaCrit.Sts2.Core.Runs.RunManager.Instance?.ActionExecutor;
        if (executor != null && !ReferenceEquals(executor, _executor))
        {
            if (_executor != null) _executor.JustBeforeActionFinishedExecuting -= OnActionFinishing;
            _executor = executor;
            _executor.JustBeforeActionFinishedExecuting += OnActionFinishing;
        }

        var history = CombatManager.Instance.History;
        if (!ReferenceEquals(history, _history))
        {
            Summarize();
            _history = history;
            Unfreeze(cancel: true);
            (_landingsHeld, _landingsDue) = (null, null);
            DropIntentsDue(SkipReason.ProjectionPlayNeverBegan);
        }

        var playerTurn = Sts2State.IsPlayerTurn;
        // The fight's state went back (decision #852): what's held from before it isn't the restored fight's, and no turn of it is checked from here on,
        // each counted where the audit would have frozen it.
        if (FightRestore.WentBack)
        {
            StopForARestore();
            if (_wasPlayerTurn && !playerTurn) Skip(FightRestore.Reason, Sts2State.TurnNumber);
            _wasPlayerTurn = playerTurn;
            return;
        }
        // The frozen turn, once its enemy turn is over (the players' next turn), or at your death with no teammate alive (ForecastCheckTiming, decision
        // #565): with a teammate alive the enemies' later hits land on them, and you're held to your death as the next turn starts.
        // (The players are looked up only after your death: the game's list of them is made anew on every call.)
        // Your turn ended (or you died) before its play began: the rolled moves' intents held for it are never read (decision #869).
        if (!playerTurn && _wasPlayerTurn) DropIntentsDue(SkipReason.ProjectionPlayNeverBegan);
        var teammateAlive = HasFrozen && _timing.YouDied && TeammateAlive(me);
        if (_timing.Due(HasFrozen, teammateAlive, playerTurn, HasFrozen ? TurnEndModel.TurnsOf(me, _frozenTeammates) : 0, _frozenTurns) != ForecastCheckTiming.Check.NotYet)
            CheckFrozen(history, me, youDied: _timing.YouDied);
        if (playerTurn)
        {
            if (_projectionDue && MovesRolled(me))
            {
                CheckProjection(history, me);
                DropProjection();
            }
            if (_intentsDue != null && ProjectedIntentCheck.IntentDue(TurnPointOf(me))) CheckIntentsDue(history);
            // The projection's moves the game rolled, as your turn's play begins: your plays from here on aren't the projection's (decision #610).
            if (me.PlayerCombatState is { Phase: PlayerTurnPhase.Play }) ReadLandings();
            // Your next turn's start is over once its play phase starts (CombatManager.RunAutoPrePlayPhase, after AfterSideTurnStart): its bonuses paid.
            if (_bonusDue != null && me.PlayerCombatState is { Phase: PlayerTurnPhase.Play }) CheckBonuses();
            // The board changed on this frame and its forecast has no result yet (decision #104): its search, pending, frozen as your turn ends and
            // checked once it has one (decision #747), as a play check finishes a search that outlived its play.
            _last = TurnEndModel.Compute() ?? TurnEndModel.Pending(_last);
            _lastHistoryCount = history.Entries.Count();
            _lastTurn = Sts2State.TurnNumber;
            _lastRound = Sts2State.Combat?.RoundNumber ?? _lastRound;
            if (_last != null) _lastTurns = TurnEndModel.TurnsOf(me, _last.Teammates);
        }
        else if (_wasPlayerTurn && _last == null)
        {
            // No board read on your turn's last frame (the models still being read as the mod loaded): nothing to hold.
            Skip(SkipReason.ModelsNotRead, _lastTurn);
            LandingsAtTurnEnd(me, frozen: false);
        }
        else if (_wasPlayerTurn && _last != null)
        {
            // Ending the turn just started: freeze the last forecast. A death before it (you were dead all turn, a teammate playing on) isn't this
            // turn's: the forecast was made with you dead (a dev review: "you died" reported as the next turn began).
            _timing.Froze();
            _frozen = _last.Full; // teammates' hands included (decision #25: the check uses everything that isn't a roll)
            if (_frozen == null && _last.PendingFull is { } pendingJob)
            {
                // Its first result is still on its way (decision #104): kept exploring, and built when the turn is checked.
                _frozenPending = (_last, pendingJob);
                pendingJob.Pinned = true;
            }
            // What each enemy's intent showed (Intent Details): its block and the powers its move applies (decision #98).
            _onBoard = new HashSet<MegaCrit.Sts2.Core.Entities.Creatures.Creature>(_last.Ids.Keys, ReferenceEqualityComparer.Instance);
            // The creatures that join from here on, held to the forecast's (decision #596).
            WatchJoins();
            if (Sts2State.Combat is { } joinedCombat) StartJoins(joinedCombat);
            _intentsShown = _last.Ids.Keys.Select(creature => (creature, Features.IntentDetailsFeature.For(creature))).Where(creature => creature.Item2 != null)
                .ToDictionary(otherCreature => otherCreature.creature, creature => creature.Item2!, (IEqualityComparer<MegaCrit.Sts2.Core.Entities.Creatures.Creature>)ReferenceEqualityComparer.Instance);
            // Its exploration goes on after the board changes (decision #87): the check compares against all of it.
            if (_frozen?.Job is { } frozenJob) frozenJob.Pinned = true;
            _frozenAt = _lastHistoryCount;
            _frozenTurn = _lastTurn;
            _frozenRound = _lastRound;
            (_frozenTurns, _frozenTeammates) = (_lastTurns, _last.Teammates);
            // The projection made a turn earlier, held to this turn's window where your turn didn't change it (decision #610).
            LandingsAtTurnEnd(me, frozen: HasFrozen);
            WatchBonuses(me);
            // The Intent Forecast's projection from the same board (decision #304), checked as your next turn starts.
            // Its start is read here, on the game's thread; the search runs on a worker through the enemy turn (decision #107).
            if (_projectionDue) Telemetry.Audits.Skipped(Telemetry.Audits.Intent, SkipReason.ProjectionNeverRolled);
            DropProjection();
            if (Sts2State.Combat is { } combat && SimAdapter.ProjectionStart(me, combat, _last.FullState, _last.Ids) is { } input)
            {
                _projectedJob = SimAdapter.StartProjection(input, "the forecast audit's projection", audit: true);
                _projectedJob.Pinned = true;
                _projectedIds = input.Ids;
                _aliveAtFreeze = input.Ids.Where(entry => entry.Key.IsAlive).ToDictionary(entry => entry.Key, entry => entry.Value);
                StartHolding(input);
            }
        }
        // The enemy turn: once your turn's end is over, the projection is held to the auto-plays it made (decision #588), with the turn to finish.
        else if (!_heldDecided && _projectedJob != null) HoldProjection(history, me, final: false);
        // The enemies' side's turn seen (on a frame, should nothing join in it): a creature joining on the players' side after it is your next turn's.
        if (HasFrozen && !playerTurn && Sts2State.Combat?.CurrentSide == CombatSide.Enemy) _joinedEnemySide = true;
        _wasPlayerTurn = playerTurn;
    }

    /// <summary>
    /// The fight's state went back (decision #852): the turn frozen before it, the projection and the moves held to what they deal, and the bonuses due are
    /// dropped, each counted as not checked. Nothing is held after the first call, so it counts each once.
    /// </summary>
    private void StopForARestore()
    {
        if (HasFrozen) Skip(FightRestore.Reason);
        if (_projectionDue || _projectedJob != null) Telemetry.Audits.Skipped(Telemetry.Audits.Intent, FightRestore.Reason);
        foreach (var landing in (_landingsHeld ?? new List<Landing>()).Concat(_landingsDue ?? new List<Landing>()))
            Telemetry.Audits.Skipped(Telemetry.Audits.Intent, FightRestore.Reason, landing.Name);
        Unfreeze(cancel: true);
        (_landingsHeld, _landingsDue) = (null, null);
        DropIntentsDue(FightRestore.Reason);
        StopWatchingBonuses();
        _last = null;
    }

    private void Summarize()
    {
        static string List(Dictionary<string, int> counts) => string.Join(", ", counts.OrderByDescending(entry => entry.Value).Select(entry => $"{entry.Key} ×{entry.Value}"));
        if (_checked > 0) ModEntry.Log.Detail($"[audit] combat summary: {_checked} enemy turns forecast, {_matched} matched.");
        if (Skips.Count > 0) ModEntry.Log.Detail($"[audit] combat summary: enemy turns not checked: {List(Skips)}.");
        if (Gaps.Count > 0) ModEntry.Log.Detail($"[audit] combat summary: not modelled in the forecast: {List(Gaps)}.");
        if (BoardCounts.Count > 0) ModEntry.Log.Detail($"[audit] combat summary: the board's number used in the forecast: {List(BoardCounts)}.");
        if (FightOdds.Count > 0) ModEntry.Log.Detail($"[audit] combat summary: chances: {FightOdds.Text()} (this session: {_sessionOdds.Text()}).");
        FightOdds.Count = FightOdds.Happened = 0;
        FightOdds.Low = FightOdds.High = FightOdds.Variance = 0;
        _checked = _matched = 0;
        Skips.Clear();
        Gaps.Clear();
        BoardCounts.Clear();
    }

    /// <summary>The side whose turn an entry happened on (CombatHistoryEntry.CurrentSide is private).</summary>
    private static CombatSide SideOf(CombatHistoryEntry entry) => Sts2State.Private(entry, ReflectedMembers.HistorySide, CombatSide.Player);

    /// <summary>
    /// The frozen turn's window: your end of turn (player side), then the enemy turn, stopping at your next turn; its end of turn on its own, and
    /// whether an enemy turn came at all.
    /// </summary>
    private static (List<CombatHistoryEntry> Window, List<CombatHistoryEntry> EndOfTurn, bool SawEnemy) WindowFrom(CombatHistory history, int from)
    {
        var window = new List<CombatHistoryEntry>();
        var endOfTurn = new List<CombatHistoryEntry>();
        var sawEnemy = false;
        foreach (var entry in history.Entries.Skip(from))
        {
            var side = SideOf(entry);
            if (side == CombatSide.Enemy) sawEnemy = true;
            else if (sawEnemy) break;
            window.Add(entry);
            if (!sawEnemy) endOfTurn.Add(entry);
        }
        return (window, endOfTurn, sawEnemy);
    }

    /// <summary>
    /// Each simulated teammate's HP lost this round against the forecast's range (worst branch to best),
    /// on every game: a teammate is simulated through its own code path (not the one their game checks for
    /// themselves), and Teammate Incoming Damage shows it. Skipped when a teammate auto-played a card at end
    /// of turn (Stampede: a random card) that the forecast couldn't be held to (<paramref name="autoPlaysHeld"/>
    /// false: decision #748). What's shown leaves their hand out (decision #25); when that range
    /// differs, the line says so, and an HP loss only the cards in their hand explain is logged, not reported.
    /// </summary>
    private string TeammateIssues(TurnEndModel forecast, List<DamageReceivedEntry> damage, List<CombatHistoryEntry> endOfTurn, List<string> issues, bool autoPlaysHeld)
    {
        var outcome = forecast.Outcome;
        var line = "";
        for (var teammateIndex = 0; teammateIndex < forecast.Teammates.Count && outcome.Branches.Count > 0 && teammateIndex < outcome.Branches[0].Teammates.Count; teammateIndex++)
        {
            var mate = forecast.Teammates[teammateIndex];
            var name = SafeCharacter(mate);
            // Overkill counts, as yours does (decision #93: the forecast isn't capped by their HP).
            var actual = damage.Where(otherDamage => otherDamage.Result.Receiver == mate.Creature).Sum(otherDamage => otherDamage.Result.UnblockedDamage + otherDamage.Result.OverkillDamage);
            var (min, max) = (outcome.TeammateTakenMin(teammateIndex), outcome.TeammateTakenMax(teammateIndex));
            line += $"; teammate {name} HP lost {actual} (predicted {(min == max ? $"{max}" : $"{min}-{max}")})";
            var shown = teammateIndex < forecast.TeammateView.Count ? forecast.TeammateView[teammateIndex] : null;
            if (shown != null && (shown.TakenMin != min || shown.TakenMax != max))
                line += $" (shown without their hand: {(shown.TakenMin == shown.TakenMax ? $"{shown.TakenMax}" : $"{shown.TakenMin}-{shown.TakenMax}")})";
            if (!autoPlaysHeld && endOfTurn.OfType<CardPlayStartedEntry>().Any(cardPlayStartedEntry => cardPlayStartedEntry.CardPlay.IsAutoPlay && cardPlayStartedEntry.CardPlay.Card.Owner == mate))
            {
                line += " (auto-played a card: not checked)";
                Skip(SkipReason.TeammateAutoPlayed);
                continue;
            }
            if (actual > max || actual < min) issues.Add($"teammate {name} HP lost: forecast {(min == max ? $"{max}" : $"{min}-{max}")}, actual {actual}");
            // Their Osty (Teammate Incoming Damage shows what he absorbs).
            if (mate.Osty is { } osty)
            {
                var ostyActual = damage.Where(otherDamage => otherDamage.Result.Receiver == osty).Sum(otherDamage => otherDamage.Result.UnblockedDamage);
                var (oMin, oMax) = (outcome.TeammateOstyTakenMin(teammateIndex), outcome.TeammateOstyTakenMax(teammateIndex));
                line += $", their Osty {ostyActual} (predicted {(oMin == oMax ? $"{oMax}" : $"{oMin}-{oMax}")})";
                if (ostyActual > oMax || ostyActual < oMin) issues.Add($"teammate {name} Osty HP lost: forecast {(oMin == oMax ? $"{oMax}" : $"{oMin}-{oMax}")}, actual {ostyActual}");
            }
        }
        return line;
    }

    /// <summary>What the check of the forecast on screen is called, where a teammate's pick from a hand you can't see is due (decision #892).</summary>
    private const string UnseenKind = "shown without their hand";

    /// <summary>
    /// Every card a teammate's Stampede or Simpleton could take from the hand they really hold is one of those what's shown followed (UnseenCheck.Missing);
    /// one that isn't is a report of its own. False where no such pick is due, or what's shown was unknown (counted).
    /// </summary>
    private bool CheckUnseenCards(TurnEndModel forecast)
    {
        var due = false;
        for (var teammateIndex = 0; teammateIndex < forecast.FullState.Teammates.Count; teammateIndex++)
        {
            var mate = forecast.FullState.Teammates[teammateIndex];
            if (mate.Died || !UnseenCheck.Due(mate)) continue;
            if (mate.Unseen is not { Unknown: null } || mate.AutoHand == null)
            {
                Skip((mate.Unseen?.Unknown != null ? SkipReason.TeammateCardUnknown : SkipReason.TeammatePickUnread).Under(UnseenKind));
                return false;
            }
            due = true;
            if (UnseenCheck.Missing(mate) is not { } missing) continue;
            var name = $"{missing.Name}{(missing.Card?.Upgraded == true ? "+" : "")}";
            ModEntry.Log.Detail($"[audit] turn {_frozenTurn}: {UnseenKind}: a teammate's hand held {name}, not one of the cards what's shown follows.");
            Telemetry.DevEvents.Post(new Telemetry.CheckDone(Telemetry.Audits.Forecast, _frozenTurn, false, UnseenKind) { Unknown = _unknown });
            Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("forecast", $"Forecast audit: {UnseenKind}: a teammate held {name}, not one of the cards what's shown follows",
                new[] { UnseenKind, "card", missing.Name },
                $"As your turn {_frozenTurn} ended, a teammate with Stampede or Simpleton held {name}. The cards their hand could hold, as shown: " +
                string.Join(", ", mate.Unseen.Cards.Select(card => $"{card.Count} {card.Card.Name}{(card.Card.Card?.Upgraded == true ? "+" : "")} ({card.Place})")),
                new Dictionary<string, string> { ["sim_state"] = forecast.FullState.ToJson() }, new Dictionary<string, string> { ["check"] = UnseenKind });
            return false; // what was shown never followed it: its range promises nothing about this turn
        }
        return due;
    }

    /// <summary>What happened against what was on screen as you ended your turn, where a teammate's pick from a hand you can't see was due (UnseenCheck.Outside); null: nothing wrong.</summary>
    private string? ShownIssue(TurnEndModel forecast, List<DamageReceivedEntry> damage, Dictionary<int, (int Hp, int Through, bool Died, bool DiedBeforeItsMove)> actuals, int taken, bool youDied)
    {
        if (forecast.ShownOutcome is not { } shown) { Skip(SkipReason.ForecastNoResult.Under(UnseenKind)); return null; }
        if (shown.Truncated || shown.AnyUnmodelled) { Skip((shown.Truncated ? SkipReason.ForecastStoppedAtCap : SkipReason.ForecastMetUnmodelled).Under(UnseenKind)); return null; }
        // A card of their hand that acts as the turn ends is left out of what's shown by design (decision #25).
        if (!UnseenCheck.OnlyPicksLeftOut(forecast.FullState)) { Skip(SkipReason.TeammateHandChangesIt.Under(UnseenKind)); return null; }
        var teammatesTaken = forecast.Teammates.Select(mate => damage.Where(hit => hit.Result.Receiver == mate.Creature).Sum(hit => hit.Result.UnblockedDamage + hit.Result.OverkillDamage)).ToList();
        var enemies = forecast.State.Enemies.Where(enemy => enemy.Hp > 0 && actuals.ContainsKey(enemy.Id)).Select(enemy => (enemy.Id, enemy.Name, actuals[enemy.Id].DiedBeforeItsMove)).ToList();
        var issue = UnseenCheck.Outside(shown, forecast.State.You.Died ? shown.TakenMin : taken, youDied, teammatesTaken, enemies);
        if (issue == null) Telemetry.DevEvents.Post(new Telemetry.CheckDone(Telemetry.Audits.Forecast, _frozenTurn, true, UnseenKind) { Unknown = _unknown });
        return issue;
    }

    private static string SafeCharacter(Player player)
    {
        try { return player.Character.GetType().Name; } catch { return "?"; }
    }

    /// <param name="youDied">You died before your next turn (the fight ended): the enemy turn stopped there, so your HP lost is
    /// checked as a death against the forecast's, and the enemies left to act didn't.</param>
    private void Compare(TurnEndModel forecast, CombatHistory history, int from, Player me, bool youDied = false)
    {
        // The frozen forecast's search result; it isn't needed after this.
        forecast = forecast.Refreshed();
        var shownForecast = forecast;
        var shownChances = forecast.Outcome; // the chances as they stood when you ended your turn, before the history narrows them
        // What it didn't model (rule 2): logged and counted, whatever the check finds, and on each of its stream lines (decision #687).
        var unmodelled = forecast.Outcome.UnmodelledReasons;
        _unknown = Telemetry.CheckSkipped.UnknownOf(unmodelled);
        foreach (var reason in unmodelled) CountIn(Gaps, reason);
        if (forecast.Outcome.AnyUnmodelled) ModEntry.Log.Detail($"[audit] [gaps] turn {_frozenTurn}: the forecast didn't model: {string.Join("; ", forecast.Outcome.UnmodelledReasons)}");
        // A count of the fight's log the forecast took at the board's number, without a ? (decision #675): counted and logged, nothing shown.
        if (forecast.Outcome.BoardCountsUsed is { Count: > 0 } boardCounts)
        {
            foreach (var reason in boardCounts) CountIn(BoardCounts, reason);
            ModEntry.Log.Detail($"[audit] [board count] turn {_frozenTurn}: the forecast used the board's number for: {string.Join("; ", boardCounts)}");
        }
        if (forecast.Job is { } job)
        {
            job.Pinned = false;
            job.Cancel();
        }
        var (window, endOfTurn, sawEnemy) = WindowFrom(history, from);

        // What's shown follows every card a teammate's hand could hold (decision #892): the cards it really holds must be among them.
        var unseenHeld = CheckUnseenCards(forecast);

        // A teammate's end-of-turn pick from their hand (Stampede, Simpleton) is predicted from their hand (decision #25: the check uses
        // it), a branch per card it can be; one whose hand couldn't be read into the forecast (no auto-play hand built) isn't, so what it
        // did to the enemies can't be held to it (issue #430). Counted, not reported.
        var mates = forecast.Teammates.Where((player, index) => (player.Creature.HasPower<MegaCrit.Sts2.Core.Models.Powers.StampedePower>() || (SimAdapter.SimpletonOf?.Invoke(player.Creature) ?? 0) > 0)
                                                              && (index >= forecast.FullState.Teammates.Count || forecast.FullState.Teammates[index].AutoHand == null)).ToList();
        if (mates.Count > 0 && endOfTurn.OfType<CardPlayStartedEntry>().Any(cardPlayStartedEntry => cardPlayStartedEntry.CardPlay.IsAutoPlay && mates.Contains(cardPlayStartedEntry.CardPlay.Card.Owner)))
        {
            ModEntry.Log.Detail($"[audit] [outcome] turn {_frozenTurn}: not checked (a teammate's Stampede or Simpleton played a card at end of turn from a hand the forecast couldn't read)");
            Skip(SkipReason.TeammatePickUnread);
            return;
        }

        // No enemy turn came (an extra turn: Hook.ShouldTakeExtraTurn, The Hanged Man's Extra Turn, Pael's Eye): your turn's end is what's compared
        // (decision #912). The forecast predicted it (decision #319: some player's extra turn in some branch), or it's a mismatch: an extra turn it didn't
        // see coming.
        var extraTurnPredicted = forecast.Outcome.Branches.Any(branch => branch.PlayerIds.Any(player => branch.Player(player)?.ExtraTurnFrom != null));
        if (!sawEnemy && !youDied)
        {
            if (!extraTurnPredicted && !forecast.Outcome.Truncated && !forecast.Outcome.AnyUnmodelled)
            {
                ReportExtraTurn(forecast, "an extra turn came, which no branch of the forecast had");
                return;
            }
            if (HoldExtraTurn(forecast, endOfTurn, me) is { } unheld)
            {
                ModEntry.Log.Detail($"[audit] [outcome] turn {_frozenTurn}: not checked (an extra turn: {unheld.Text})");
                Skip(unheld);
            }
            return;
        }
        // The enemies acted, where every branch had an extra turn coming: what was shown said they wouldn't (Incoming Damage showed only +1 turn).
        if (forecast.Outcome.Branches.Count > 0 && forecast.Outcome.Branches.All(branch => branch.PlayerIds.Any(player => branch.Player(player)?.ExtraTurnFrom != null)))
        {
            if (!forecast.Outcome.Truncated && !forecast.Outcome.AnyUnmodelled)
            {
                ReportExtraTurn(forecast, "the forecast had an extra turn coming in every branch, and the enemies acted");
                return;
            }
            ModEntry.Log.Detail($"[audit] [outcome] turn {_frozenTurn}: not checked (an extra turn forecast where something wasn't modelled, and the enemies acted)");
            Skip(SkipReason.ExtraTurnEnemiesActed);
            return;
        }
        // Some branches had one: the enemies acted, so only the others are what happened.
        if (extraTurnPredicted && forecast.Narrowed(branch => branch.PlayerIds.All(player => branch.Player(player)?.ExtraTurnFrom == null)) is { } withoutExtraTurn)
            forecast = withoutExtraTurn;

        var osty = me.Osty;
        var damage = window.OfType<DamageReceivedEntry>().ToList();
        // A hit that kills you (Fairy in a Bottle, Lizard Tail bring you back) takes only the HP you had left; the
        // forecast isn't capped by your HP, so the overkill counts too (Creature.LoseHpInternal: OverkillDamage).
        var actualTaken = damage.Where(otherDamage => otherDamage.Result.Receiver == me.Creature).Sum(otherDamage => otherDamage.Result.UnblockedDamage + otherDamage.Result.OverkillDamage);
        var actualOsty = osty == null ? 0 : damage.Where(otherDamage => otherDamage.Result.Receiver == osty).Sum(otherDamage => otherDamage.Result.UnblockedDamage);
        var actualBlockGain = endOfTurn.OfType<BlockGainedEntry>().Where(blockGainedEntry => blockGainedEntry.Actor == me.Creature).Sum(blockGainedEntry => blockGainedEntry.Amount);

        // Cards of yours auto-played at end of turn: the simulator plays Stampede's, Simpleton's, Howl from Beyond and
        // I Am Invincible (SimEngine.AutoPostPlay), Stampede's and Simpleton's picks a branch each. The history shows which
        // cards were picked and what they hit, so only the branches that picked the same are checked (decision #86). The turn
        // isn't checked when a pick that happened changed your hand before the last of them (it drew or made cards: what came
        // after isn't simulated; decision #589), or when the count matches no branch (another source).
        var issues = new List<string>();
        var autoPlays = endOfTurn.OfType<CardPlayStartedEntry>().Where(cardPlayStartedEntry => cardPlayStartedEntry.CardPlay.IsAutoPlay && cardPlayStartedEntry.CardPlay.IsFirstInSeries && cardPlayStartedEntry.CardPlay.Card.Owner == me).ToList();
        if (autoPlays.Count > 0 && autoPlays[0] is var auto)
        {
            // Your hand as the forecast saw it: each card by its identity, and what it is (picks are by what it is: SimPick); the projection is held the same way (decision #588).
            var hand = forecast.State.You.AutoHand?.ToDictionary(handCard => handCard.Id, handCard => handCard.Key);
            var held = AutoPlaysHeldBy(forecast.State, autoPlays, forecast.Ids);
            var picks = held.Picks;
            bool Picked(SimState state) => held.Holds(state);
            string Predicted() => $"HP lost {actualTaken} (predicted {(forecast.TakenMin == forecast.Taken ? $"{forecast.Taken}" : $"{forecast.TakenMin}-{forecast.Taken}")})";
            var narrowed = forecast.Narrowed(Picked);
            if (narrowed == null && hand != null && picks.Count == autoPlays.Count && forecast.State.You.Stampede + forecast.State.You.Simpleton > 0)
            {
                // Every auto-play was a pick from your hand, and no branch made those picks: the simulator's picks are wrong.
                var names = string.Join(", ", autoPlays.Select(cardPlayStartedEntry => $"{cardPlayStartedEntry.CardPlay.Card.GetType().Name}{(cardPlayStartedEntry.CardPlay.Target is { } creature ? $" at {creature.Monster?.GetType().Name ?? "you"}" : "")}"));
                issues.Add($"auto-play: you auto-played {names}, and no branch picked that");
            }
            else if (narrowed == null)
            {
                ModEntry.Log.Detail($"[audit] [outcome] turn {_frozenTurn}: not checked (you auto-played {auto.CardPlay.Card.GetType().Name} at end of turn, which no branch did); {Predicted()}");
                Skip(SkipReason.TurnEndAutoPlayNoBranch);
                return;
            }
            else if (narrowed.Outcome.Branches.FirstOrDefault(held.LostTrack) is { } lostTrack)
            {
                // The pick it stopped at (the last one in that branch). A branch that made every auto-play that happened is checked, whatever it lost
                // track of in your hand after them (decision #589: a card made into it on the enemy's turn changes no auto-play of this one).
                var last = lostTrack.AutoPicks.LastOrDefault();
                var changer = autoPlays.FirstOrDefault(cardPlayStartedEntry => last != null && hand != null && hand.TryGetValue(SimAdapter.HandId(cardPlayStartedEntry.CardPlay.Card), out var picked) && picked == last.Card)?.CardPlay.Card ?? auto.CardPlay.Card;
                ModEntry.Log.Detail($"[audit] [outcome] turn {_frozenTurn}: not checked (you auto-played {changer.GetType().Name} at end of turn, which changed your hand); {Predicted()}");
                Skip(SkipReason.TurnEndAutoPlayChangedHand);
                return;
            }
            else
            {
                forecast = narrowed;
            }
        }
        // A teammate's auto-plays as the turn ended (their Stampede's or Simpleton's picks from their hand, which the check's forecast reads: decision #25)
        // are held as yours are (decision #748): only the branches whose teammates picked the same cards at the same targets are checked. Where none did,
        // or a card was of no teammate the forecast knows, their HP isn't checked (TeammateIssues), as before.
        var teammatesHeld = false;
        var teammateAutoPlays = TeammateAutoPlaysOf(endOfTurn, me, forecast.Teammates);
        if (teammateAutoPlays.Count > 0 && teammateAutoPlays.All(autoPlay => autoPlay.Teammate >= 0))
        {
            var heldMates = AutoPlaysHeldBy(forecast.State, Array.Empty<CardPlayStartedEntry>(), forecast.Ids, teammateAutoPlays);
            if (forecast.Narrowed(heldMates.TeammatesHold) is { } teammatesNarrowed)
            {
                forecast = teammatesNarrowed;
                teammatesHeld = true;
            }
            else ModEntry.Log.Detail($"[audit] [outcome] turn {_frozenTurn}: a teammate auto-played {string.Join(", ", teammateAutoPlays.Select(autoPlay => autoPlay.Started.CardPlay.Card.GetType().Name))} at end of turn, which no branch did");
        }

        // A branch the forecast didn't model (decision #92, rule 2) is unknown both ways: what happened may be that branch, so
        // nothing can be called wrong. The gap is counted above; the check is skipped and counted too (rule 1).
        if (forecast.Outcome.AnyUnmodelled)
        {
            ModEntry.Log.Detail($"[audit] [outcome] turn {_frozenTurn}: not checked (a branch the forecast didn't model: {string.Join("; ", forecast.Outcome.UnmodelledReasons)}); HP lost {actualTaken} (predicted {(forecast.TakenMin == forecast.Taken ? $"{forecast.Taken}" : $"{forecast.TakenMin}-{forecast.Taken}")})");
            Skip(SkipReason.ForecastBranchNotModelled);
            return;
        }
        // The search stopped at its memory cap (decision #107): it showed ? for your damage and promised nothing past what was
        // settled, so there's nothing to check it against. Skipped and counted (rule 1); the cap itself is reported by SimJob.
        if (forecast.Outcome.Truncated)
        {
            ModEntry.Log.Detail($"[audit] [outcome] turn {_frozenTurn}: not checked (the forecast's search stopped at its memory cap); HP lost {actualTaken}");
            Skip(SkipReason.ForecastMemoryCap);
            return;
        }

        // The creatures that joined (decision #596): a move's add, a death's spawn. Where branches differ in them (Fabricator's pick of a bot), the forecast
        // is held to the branches whose creatures joined, as an auto-play's pick is; where none has them, that's a mismatch, never a skip. Your death ends
        // the enemy turn: what would have joined after it never did.
        if (!youDied)
        {
            var joined = JoinedCreatures(history, from + window.Count);
            var onBoard = forecast.State.Enemies.Select(enemy => enemy.Id).ToHashSet();
            if (forecast.Outcome.Branches.Any(branch => JoinedCheck.JoinedIn(branch, onBoard).Count > 0) || joined.Count > 0)
            {
                if (forecast.Narrowed(branch => JoinedCheck.Differs(branch, onBoard, joined) == null) is { } joinedBranches) forecast = joinedBranches;
                else if (forecast.Outcome.Branches.Count > 0) issues.Add($"joined creature: {JoinedCheck.Differs(forecast.Outcome.Branches[0], onBoard, joined)}");
            }
        }

        // Less than forecast is expected when random-target end-of-turn damage was left out: it may
        // have killed an attacker (the forecast stays on the safe side on purpose).
        // The forecast is the worst branch; a random target can make it come in lower (down to TakenMin).
        // Your death ends the enemy turn: hits after it never come, so it's the death that's checked (the forecast's worst
        // branch, or any branch when a roll decides it).
        // Dead on the board as your turn ended (a teammate playing on: decision #565): the enemies hit only the living, and Incoming Damage shows
        // nothing for you, so there's nothing of yours to hold; your teammates and the enemies are checked as ever.
        var deadOnTheBoard = forecast.State.You.Died;
        if (!deadOnTheBoard)
        {
            if (youDied)
            {
                if (!forecast.Dies && !forecast.Outcome.Branches.Any(branch => branch.Died)) issues.Add($"your death: forecast you survive (HP lost {forecast.Taken}), but you died (HP lost {actualTaken})");
            }
            else if (actualTaken > forecast.Taken || actualTaken < forecast.TakenMin) issues.Add($"HP lost: forecast {forecast.Taken}, actual {actualTaken}");
            if (actualOsty > forecast.OstyTaken || actualOsty < forecast.OstyTakenMin) issues.Add($"Osty HP lost: forecast {forecast.OstyTaken}, actual {actualOsty}");
        }
        // Your end-of-turn block: any branch's, since a roll can decide it (I Am Invincible on top of a draw pile whose order isn't
        // known). Every branch keeps its own breakdown (the forecast runs with Log on).
        var blockGains = forecast.Outcome.Branches.Count == 0 ? new List<int> { forecast.BlockGain }
            : forecast.Outcome.Branches.Select(branch => branch.EndOfTurnBlock.Sum(source => source.Amount)).Distinct().Order().ToList();
        if (!blockGains.Contains(actualBlockGain)) issues.Add($"end-of-turn block: forecast {string.Join(" or ", blockGains)}, actual {actualBlockGain}");
        // Teammates (multiplayer, decision #24): each one's HP lost against their range over the branches.
        var teamLine = TeammateIssues(forecast, damage, endOfTurn, issues, teammatesHeld);
        var enemyIssues = EnemyIssues(forecast, window, endOfTurn, me, out var outcomeLine, out var actuals);
        issues.AddRange(enemyIssues.Select(enemyIssue => enemyIssue.Issue));
        issues.AddRange(IntentIssues(window));
        // Each number above is checked against its own range over the branches; together they must
        // also come from one branch (one set of random targets explains everything that happened).
        var outcome = forecast.Outcome;
        if (issues.Count == 0 && !youDied && outcome.Branches.Count > 1)
        {
            bool Explains(SimState state) =>
                (deadOnTheBoard || state.Taken == actualTaken && (osty == null || state.OstyTaken == actualOsty)) && state.AutoPlayed == autoPlays.Count
                && actuals.All(entry => state.Enemy(entry.Key) is { } enemy && enemy.HpAtTurnEnd == entry.Value.Hp && enemy.UnblockedAtTurnEnd == entry.Value.Through && enemy.DiedBeforeActing == entry.Value.Died);
            if (!outcome.Branches.Any(Explains))
                issues.Add($"no single branch: each result is possible on its own, but none of the {outcome.Branches.Count} branches gives them all (HP lost {actualTaken}; {outcomeLine})");
        }
        if (issues.Count == 0 && unseenHeld && ShownIssue(shownForecast, damage, actuals, actualTaken, youDied) is { } shownIssue) issues.Add($"{UnseenKind}: {shownIssue}");
        // The chances (decision #95): each one between 0 and 100% with what happened, totalled per fight and over the session.
        foreach (var (_, id) in forecast.Ids)
            if (forecast.State.Enemy(id) is { Hp: > 0 } simEnemy && actuals.TryGetValue(id, out var act))
                Odds($"{simEnemy.Name} dies before acting", shownChances.DeathSkullChance(id), act.DiedBeforeItsMove);
        if (!deadOnTheBoard) Odds("you die", shownChances.YouDieChance(), youDied);
        // The most likely outcome Incoming Damage showed (decision #155): what you lost (or your death), as it said.
        if (!deadOnTheBoard && forecast.Outcomes.Count > 1 && forecast.MostLikely is { } likely)
            Odds($"the most likely outcome ({(likely.Dies ? "you die" : $"lose {likely.Taken} HP")})", likely.Chance, youDied ? likely.Dies : !likely.Dies && actualTaken == likely.Taken);

        // Every enemy turn, matched or not: predicted vs actual per enemy, so patterns show before they're reports.
        ModEntry.Log.Detail($"[audit] [outcome] turn {_frozenTurn}:{(youDied ? " you died;" : deadOnTheBoard ? " you dead all turn;" : "")} HP lost {actualTaken} (predicted {(forecast.TakenMin == forecast.Taken ? $"{forecast.Taken}" : $"{forecast.TakenMin}-{forecast.Taken}")}); {outcomeLine}{teamLine}");

        _checked++;
        Telemetry.DevEvents.Post(new Telemetry.CheckDone(Telemetry.Audits.Forecast, _frozenTurn, issues.Count == 0, issues.Count == 0 ? null : issues[0].Split(':')[0]) { Unknown = _unknown });
        if (issues.Count == 0)
        {
            _matched++;
            return;
        }

        var log = ModEntry.Log;
        log.Detail($"[audit] turn {_frozenTurn} enemy turn: {string.Join("; ", issues)}.");
        log.Detail($"[audit]   forecast: block {forecast.CurrentBlock} + end of turn {List(forecast.EndOfTurnBlock)}; blockable {List(forecast.Blockable)}; " +
                 $"unblockable {List(forecast.Unblockable)}; your end-of-turn damage {List(forecast.EndOfTurnDamage)}; " +
                 $"skipped (poison {forecast.SkippedPoisoned}, end of turn {forecast.SkippedEndOfTurn}), cancelled hits {forecast.CancelledHits}, Osty HP {forecast.OstyHp}.");
        foreach (var entry in window)
            if (entry is DamageReceivedEntry or BlockGainedEntry)
                log.Detail($"[audit]   actual: {entry.HumanReadableString}");

        // One report per issue, grouped by what was wrong and the encounter.
        var reporter = Sts2Mods.Core.Diagnostics.ErrorReporter.Instance;
        if (reporter is not { Enabled: true }) return;
        var encounter = Sts2State.Combat?.Encounter?.GetType().Name ?? "unknown";
        var breakdown = $"block {forecast.CurrentBlock} + end of turn {List(forecast.EndOfTurnBlock)}\nblockable {List(forecast.Blockable)}\nunblockable {List(forecast.Unblockable)}\n" +
                        $"your end-of-turn damage {List(forecast.EndOfTurnDamage)}\nskipped: poison {forecast.SkippedPoisoned}, end of turn {forecast.SkippedEndOfTurn}; cancelled hits {forecast.CancelledHits}; Osty HP {forecast.OstyHp}";
        var prediction = Prediction(forecast);
        var fullWindow = string.Join("\n", window.Select((entry, index) => $"#{from + index} {ProcAudit.Describe(entry)}{(SideOf(entry) == CombatSide.Enemy ? " (enemy turn)" : "")}"));
        foreach (var issue in issues)
        {
            var kind = issue.Split(':')[0];
            // Enemy outcome issues group by the monster too; amounts are left out of the fingerprint.
            var monster = enemyIssues.FirstOrDefault(enemyIssue => enemyIssue.Issue == issue).Monster;
            var fingerprint = monster != null ? new[] { kind, encounter, monster } : new[] { kind, encounter };
            reporter.Mismatch("forecast", $"Forecast audit: {issue} ({encounter}, turn {_frozenTurn})", fingerprint,
                $"Enemy turn after your turn {_frozenTurn}.\nIssue: {issue}\nAll issues: {string.Join("; ", issues)}\n\nForecast:\n{breakdown}\n\nSimulator, per enemy (over {forecast.Outcome.Branches.Count} branch(es){(forecast.Outcome.Truncated ? ", truncated" : "")}):\n{prediction}",
                new Dictionary<string, string> { ["audit_window"] = fullWindow, ["sim_state"] = forecast.State.ToJson() },
                new Dictionary<string, string> { ["check"] = kind, ["encounter"] = encounter, ["monster"] = monster ?? "" });
        }
    }

    /// <summary>
    /// Your turn's end where the extra turn the forecast had came (decision #912): what it did to each player, your block and the enemies, up to the extra
    /// turn's start, must be one of the forecast's branches that had it (ExtraTurnCheck). Why it couldn't be held, or null: it was.
    /// </summary>
    private SkipReason? HoldExtraTurn(TurnEndModel forecast, List<CombatHistoryEntry> endOfTurn, Player me)
    {
        if (forecast.Outcome.AnyUnmodelled) return SkipReason.ForecastBranchNotModelled;
        if (forecast.Outcome.Truncated) return SkipReason.ForecastMemoryCap;
        if (BeforeTheExtraTurn(endOfTurn, me) is not { } ended) return SkipReason.ExtraTurn;
        // Auto-plays as the turn ended, yours and your teammates', held as the enemy turn's check holds them (decisions #86, #748).
        var branches = forecast.Outcome.Branches.ToList();
        var autoPlays = ended.OfType<CardPlayStartedEntry>().Where(started => started.CardPlay.IsAutoPlay && started.CardPlay.IsFirstInSeries && started.CardPlay.Card.Owner == me).ToList();
        var teammateAutoPlays = TeammateAutoPlaysOf(ended, me, forecast.Teammates);
        if (teammateAutoPlays.Any(autoPlay => autoPlay.Teammate < 0)) return SkipReason.TeammateAutoPlayed;
        if (autoPlays.Count > 0 || teammateAutoPlays.Count > 0)
        {
            var held = AutoPlaysHeldBy(forecast.State, autoPlays, forecast.Ids, teammateAutoPlays.Count > 0 ? teammateAutoPlays : null);
            branches = branches.Where(held.Holds).ToList();
            if (branches.Count == 0) return SkipReason.TurnEndAutoPlayNoBranch;
            if (branches.Any(held.LostTrack)) return SkipReason.TurnEndAutoPlayChangedHand;
        }
        var damage = ended.OfType<DamageReceivedEntry>().ToList();
        (int Taken, int OstyTaken)? Lost(Player player, SimPlayer start) => start.Died ? null
            : (damage.Where(hit => hit.Result.Receiver == player.Creature).Sum(hit => hit.Result.UnblockedDamage + hit.Result.OverkillDamage),
               player.Osty is { } osty ? damage.Where(hit => hit.Result.Receiver == osty).Sum(hit => hit.Result.UnblockedDamage) : 0);
        var players = new List<(int Taken, int OstyTaken)?> { Lost(me, forecast.State.You) };
        for (var i = 0; i < forecast.Teammates.Count && i < forecast.State.Teammates.Count; i++) players.Add(Lost(forecast.Teammates[i], forecast.State.Teammates[i]));
        var enemies = new List<(int Id, string Name, int Hp, int Through)>();
        foreach (var (creature, id) in forecast.Ids)
            if (forecast.State.Enemy(id) is { Hp: > 0 } start)
            {
                var (hp, through, _) = AtTurnEnd(forecast.Outcome, creature, start, ended);
                enemies.Add((id, start.Name, hp, through));
            }
        var came = new TurnEndCame(players, ended.OfType<BlockGainedEntry>().Where(gained => gained.Actor == me.Creature).Sum(gained => gained.Amount), enemies);
        if (ExtraTurnCheck.Differs(branches, came) is { } issue)
        {
            ReportExtraTurn(forecast, issue);
            return null;
        }
        _checked++;
        _matched++;
        Telemetry.DevEvents.Post(new Telemetry.CheckDone(Telemetry.Audits.Forecast, _frozenTurn, true, null) { Unknown = _unknown });
        ModEntry.Log.Detail($"[audit] [outcome] turn {_frozenTurn}: an extra turn came, and your turn's end was as forecast: HP lost {players[0]?.Taken ?? 0}, block gained {came.BlockGained}; " +
                            string.Join("; ", enemies.Select(enemy => $"{enemy.Name} HP {enemy.Hp}, through {enemy.Through}")));
        return null;
    }

    /// <summary>
    /// The entries logged before the extra turn that now runs: each keeps the players' turn numbers, and CombatManager.SwitchSides raises the ones taking it
    /// before anything of it. Null where the numbers can't be read.
    /// </summary>
    private List<CombatHistoryEntry>? BeforeTheExtraTurn(List<CombatHistoryEntry> entries, Player me)
    {
        var before = new List<CombatHistoryEntry>();
        foreach (var entry in entries)
        {
            if (Sts2State.Private(entry, ReflectedMembers.PlayerTurnNumbers, fallback: null!) is not { } numbers) return null;
            if (_frozenTeammates.Append(me).Sum(player => numbers.GetValueOrDefault(player.NetId)) <= _frozenTurns) before.Add(entry);
        }
        return before;
    }

    /// <summary>
    /// An extra turn the forecast got wrong (decision #319): whether one came is what Incoming Damage shows then, so it's a mismatch of its own,
    /// counted and reported with the start state; so is a turn's end before one that no branch had (decision #912).
    /// </summary>
    private void ReportExtraTurn(TurnEndModel forecast, string issue)
    {
        _checked++;
        Telemetry.DevEvents.Post(new Telemetry.CheckDone(Telemetry.Audits.Forecast, _frozenTurn, false, "extra turn") { Unknown = _unknown });
        ModEntry.Log.Detail($"[audit] turn {_frozenTurn} enemy turn: extra turn: {issue}.");
        var reporter = Sts2Mods.Core.Diagnostics.ErrorReporter.Instance;
        if (reporter is not { Enabled: true }) return;
        var encounter = Sts2State.Combat?.Encounter?.GetType().Name ?? "unknown";
        reporter.Mismatch("forecast", $"Forecast audit: extra turn: {issue} ({encounter}, turn {_frozenTurn})", issue.Contains(':') ? new[] { "extra turn", issue.Split(':')[0], encounter } : new[] { "extra turn", encounter },
            $"Enemy turn after your turn {_frozenTurn}.\nIssue: extra turn: {issue}",
            new Dictionary<string, string> { ["sim_state"] = forecast.State.ToJson() },
            new Dictionary<string, string> { ["check"] = "extra turn", ["encounter"] = encounter, ["monster"] = "" });
    }

    /// <summary>
    /// The simulator's per-enemy predictions against what the history shows (see the class summary).
    /// Returns each issue with the monster it's about. Only a finished search gets here: a capped one is skipped first (decision #107),
    /// so every range below covers every outcome.
    /// </summary>
    private static List<(string Issue, string? Monster)> EnemyIssues(TurnEndModel forecast, List<CombatHistoryEntry> window, List<CombatHistoryEntry> endOfTurn, Player me, out string summary,
        out Dictionary<int, (int Hp, int Through, bool Died, bool DiedBeforeItsMove)> actuals)
    {
        var result = new List<(string, string?)>();
        actuals = new Dictionary<int, (int Hp, int Through, bool Died, bool DiedBeforeItsMove)>();
        var parts = new List<string>();
        summary = "";
        var outcome = forecast.Outcome;
        if (outcome.Branches.Count == 0) return result;
        foreach (var (creature, id) in forecast.Ids)
        {
            var start = forecast.State.Enemy(id);
            if (start == null || start.Hp <= 0) continue;
            var monster = creature.Monster?.GetType().Name ?? "enemy";
            var name = start.Name;

            // What happened: HP lost and instances through its block during your end of turn; whether it
            // died before its move; its first hit on you.
            var (hpAtTurnEnd, through, revived) = AtTurnEnd(outcome, creature, start, endOfTurn);
            var killAt = window.FindIndex(entry => entry is DamageReceivedEntry damage && damage.Result.Receiver == creature && damage.Result.WasTargetKilled);
            var moveAt = window.FindIndex(entry => entry is MonsterPerformedMoveEntry monsterPerformedMoveEntry && ReferenceEquals(monsterPerformedMoveEntry.Monster, creature.Monster));
            // Killed during its own attack (your Thorns hits back before each hit lands, ThornsPower.BeforeDamageReceived;
            // the move is logged once it ends): its hit still lands, so it acted.
            var hitAfterKill = killAt >= 0 && window.Skip(killAt + 1).Take(moveAt > killAt ? moveAt - killAt - 1 : int.MaxValue)
                .Any(entry => entry is DamageReceivedEntry damage && damage.Dealer == creature);
            var diedBeforeActing = killAt >= 0 && (moveAt < 0 || killAt < moveAt) && !hitAfterKill && !revived;
            string Range(int low, int high) => low == high ? $"{low}" : $"{low}-{high}";
            parts.Add($"{name} HP {start.Hp}→{hpAtTurnEnd} (pred {Range(outcome.HpAtTurnEndMin(id), outcome.HpAtTurnEndMax(id))}), through {through} (pred {Range(outcome.UnblockedAtTurnEndMin(id), outcome.UnblockedAtTurnEndMax(id))}), " +
                      $"died before acting {(diedBeforeActing ? "yes" : "no")} (pred {(outcome.DeadInAll(id) ? "always" : outcome.DeadInAny(id) ? "sometimes" : "never")})");

            // The Death Skull's meaning (decision #295): killed before its move, whether its own death's code brought it back or not.
            actuals[id] = (hpAtTurnEnd, through, diedBeforeActing, killAt >= 0 && (moveAt < 0 || killAt < moveAt) && !hitAfterKill);
            if (outcome.DeadInAll(id) && !diedBeforeActing)
                result.Add(($"enemy death: {name} predicted dead before acting, but it lived to act (or outlived you)", monster));
            if (!outcome.DeadInAny(id) && diedBeforeActing)
                result.Add(($"enemy death: {name} predicted alive, but it died before acting", monster));

            int hpAtTurnEndMin = outcome.HpAtTurnEndMin(id), hpAtTurnEndMax = outcome.HpAtTurnEndMax(id);
            if (hpAtTurnEnd < hpAtTurnEndMin || hpAtTurnEnd > hpAtTurnEndMax)
                result.Add(($"enemy HP at turn end: {name} predicted {(hpAtTurnEndMin == hpAtTurnEndMax ? $"{hpAtTurnEndMin}" : $"{hpAtTurnEndMin}-{hpAtTurnEndMax}")}, actual {hpAtTurnEnd}", monster));
            // Your end of turn's hits on it, against the simulator's count when your end of turn is over (its turn's hits on it, Necro
            // Mastery's when it hits Osty, come later in both).
            int ulo = outcome.UnblockedAtTurnEndMin(id), uhi = outcome.UnblockedAtTurnEndMax(id);
            if (through < ulo || through > uhi)
                result.Add(($"hits through block: {name} predicted {(ulo == uhi ? $"{ulo}" : $"{ulo}-{uhi}")}, actual {through}", monster));

            // Imbalanced's stun: ImbalancedPower.AfterDamageGiven's `dealer == base.Owner && result.WasFullyBlocked`, told of every result of every
            // damage it deals (CreatureCmd.Damage: each player's, a redirect's), each one the fight's log keeps (DamageReceivedEntry).
            if (start.Powers.Has(PowerId.Imbalanced))
            {
                var setOff = window.OfType<DamageReceivedEntry>().Any(damage => damage.Dealer == creature && damage.Result.WasFullyBlocked);
                if (outcome.FlashedInAll(PowerId.Imbalanced.Name, id) && !setOff)
                    result.Add(($"Imbalanced: {name} predicted to set off its stun (a hit of its fully blocked), but no hit of its was", monster));
                if (!outcome.FlashedInAny(PowerId.Imbalanced.Name, id) && setOff)
                    result.Add(($"Imbalanced: {name} predicted not to set off its stun, but a hit of its was fully blocked", monster));
            }
        }
        summary = string.Join("; ", parts);
        return result;
    }

    /// <summary>
    /// An enemy as your turn's end left it: its HP, the hits that got through its block, and whether its own death's code brought it back. Its hits count up
    /// to the one that kills it, unless it came back, as the simulator follows (the Waterfall Giant with Steam Eruption: alive at 999999999 HP, its max:
    /// decision #276), when its HP is that less the hits after. One that comes back later, in its own move (Test Subject's Respawn, its heal in its own turn:
    /// decision #607), counts as dead before acting, as the simulator has it.
    /// </summary>
    private static (int Hp, int Through, bool Revived) AtTurnEnd(SimOutcome outcome, MegaCrit.Sts2.Core.Entities.Creatures.Creature creature, SimEnemy start, List<CombatHistoryEntry> endOfTurn)
    {
        var hits = endOfTurn.OfType<DamageReceivedEntry>().Where(damage => damage.Result.Receiver == creature).ToList();
        var killHit = hits.FindIndex(damage => damage.Result.WasTargetKilled);
        var revived = killHit >= 0 && creature.IsAlive && outcome.InSome(branch => branch.Enemy(start.Id) is { Revived: true });
        if (killHit >= 0 && !revived) hits = hits.Take(killHit + 1).ToList();
        var hp = revived ? creature.MaxHp - hits.Skip(killHit + 1).Sum(damage => damage.Result.UnblockedDamage) : start.Hp - hits.Sum(damage => damage.Result.UnblockedDamage);
        return (Math.Max(0, hp), hits.Count(damage => damage.Result.UnblockedDamage > 0), revived);
    }

    /// <summary>Per enemy: the simulator's start state and predicted outcomes, for reports.</summary>
    private static string Prediction(TurnEndModel forecast)
    {
        var outcome = forecast.Outcome;
        var lines = new List<string>();
        foreach (var (_, id) in forecast.Ids)
        {
            var enemy = forecast.State.Enemy(id);
            if (enemy == null) continue;
            lines.Add($"{enemy.Name}: HP {enemy.Hp}, block {enemy.Block}, poison {enemy.PoisonStacks} (next tick {enemy.Poison}), hits [{string.Join(", ", enemy.Hits)}]" +
                      $" → HP at turn end {outcome.HpAtTurnEndMin(id)}-{outcome.HpAtTurnEndMax(id)}, hits through block {outcome.UnblockedAtTurnEndMin(id)}-{outcome.UnblockedAtTurnEndMax(id)}, " +
                      $"dead before acting {(outcome.DeadInAll(id) ? "always" : outcome.DeadInAny(id) ? "sometimes" : "never")}" +
                      $"{(enemy.Powers.Has(PowerId.Imbalanced) ? $", Imbalanced set off {(outcome.FlashedInAll(PowerId.Imbalanced.Name, id) ? "always" : outcome.FlashedInAny(PowerId.Imbalanced.Name, id) ? "sometimes" : "never")}" : "")}");
        }
        var player = forecast.State.You;
        lines.Add($"you: block {player.Block}, orbs [{string.Join(", ", player.Orbs.Select(orb => $"{orb.Kind} {orb.Passive}/{orb.Evoke}"))}] (slots {player.OrbCapacity}), Juggernaut {player.Juggernaut}, Plating {player.Plating}, " +
                  $"hand {player.HandCount}, Ethereal exhausting {player.Fading}");
        return string.Join("\n", lines);
    }

    private static string List(IEnumerable<Source> sources)
    {
        var listed = string.Join(", ", sources.Select(source => $"{source.Name} {source.Amount}"));
        return listed.Length == 0 ? "none" : listed;
    }
}
