using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Cards;
using SpireQoL.Combat;
using SpireQoL.Features;
using SpireQoL.Procs;
using SpireQoL.Sim;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.GameActions;
using Sts2Mods.Core.Game;
using Sts2Mods.Core.Ui;
using MegaCrit.Sts2.Core.Models.Cards;
using SkipReason = SpireQoL.Telemetry.SkipReason;

namespace SpireQoL.Diagnostics;

/// <summary>ProcAudit, part: Each play recorded from the game's actions: the window of history it owns, its state before and after, the flashes during it.</summary>
public sealed partial class ProcAudit
{
    // ------------------------------------------------------------------ attribution to play actions

    /// <summary>
    /// One card play as the game ran it: a PlayCardAction, from spending its cost to its last
    /// after-play effect (exhaust, the card moving to its pile, draws its hooks set off). Everything
    /// that happened while it was the running action is attributed to it: history entries (by the
    /// history's Changed event), relic and power flashes, and shuffles (CardPileCmd.Shuffle prefix).
    /// </summary>
    private sealed class PlayRecord
    {
        public required GameAction Action;
        public Creature? Target;
        public IReadOnlyDictionary<string, string>? Before;
        public readonly List<int> Indices = new();
        public readonly List<(int At, AbstractModel Model)> Flashes = new();
        public int Shuffles;
        public SimState? After;
        public Dictionary<Creature, int>? AfterIds;
        public SkipReason? AfterSkipped;
        public bool FightEnded;
        /// <summary>Waiting for your choice (Burning Pact's pick): other players' actions can run meanwhile.</summary>
        public bool Paused;
        /// <summary>
        /// Another action ran while this play waited for your choice (ActionQueueSet.GetReadyAction skips a paused
        /// action, so a teammate's queued play runs) and what it did couldn't be taken back out of the state the play left (decision #741: Gap):
        /// what ran, and why; its effects are inside this play's before/after snapshots.
        /// </summary>
        public string? RanDuringPause;
        /// <summary>Another action that ran during your choice, and the board around it (decision #741).</summary>
        public readonly ChoiceGap Gap = new();
        /// <summary>The play's hits the game didn't log as the fight was ending (decision #742: DamageGivenPrefix).</summary>
        public readonly List<UnloggedHit> Unlogged = new();
        /// <summary>Every power on every creature when the play started and when it finished.</summary>
        public Dictionary<(Creature, string), int>? PowersBefore, PowersAfter;
        /// <summary>Energy, stars, gold, HP, cards and relics when the play started and finished.</summary>
        public PlaySnapshot? FullBefore, FullAfter;
        /// <summary>Waterfall Giants already about to blow when the play began (see <see cref="Blowing"/>).</summary>
        public HashSet<Creature>? BlowingBefore;
        /// <summary>The play ended the fight: the enemies it was simulated against that were dead as it ended (it killed them).</summary>
        public HashSet<Creature>? DeadAtFightEnd;
        /// <summary>
        /// A hand choice whose pick is auto-played (Decisions, Decisions): each card's tabs and prediction on
        /// the last frame of the choice, when they described the auto-plays.
        /// </summary>
        public Dictionary<CardModel, (IReadOnlyList<TabSpec> Tabs, CardPrediction? Prediction)>? Choice;
        /// <summary>
        /// The card and what was predicted for it, taken when its action starts: a card that comes
        /// back to your hand during its play (Feral) gets new tabs and prediction before the check runs.
        /// </summary>
        public CardModel? Card;
        /// <summary>The played card's upgrade level as the play began (Razor Tooth's check).</summary>
        public int UpgradeBefore = -1;
        public IReadOnlyList<TabSpec>? Predicted;
        public CardPrediction? Prediction;
        public long Lag = -1;
        public string? StaleBecause;
        public List<string>? ShownDiff;
        public SkipReason? ShownSkip;
        /// <summary>The shown-tabs check waiting for a simulation still running as the play began (decision #583); null once it's decided.</summary>
        public ShownTabsWait? ShownWaiting;
        /// <summary>The cards each choice inside the play took, in order (CardSelectCmd.LogChoice: decision #438).</summary>
        public readonly List<List<CardModel>> Picks = new();
        /// <summary>
        /// Its prediction made again as you picked and as its auto-plays went (decisions #438, #738: CardPrediction.AsPicked), kept while that run's searches
        /// finish in the background (decision #880); null until it's made.
        /// </summary>
        public (List<TabSpec> Tabs, CardPrediction Prediction)? Held;
        /// <summary>
        /// The searches its snapshot checks read, started on workers as it's first checked (decision #881: CheckSearches), kept while they finish in the
        /// background; null until then.
        /// </summary>
        public CheckSearches? Searches;
        /// <summary>Your turn's end inside the play's action (Void Form: decision #569): what it does isn't the play's.</summary>
        public required TurnEndInPlay TurnEnd;
    }

    /// <summary>The game's turn end is running (TurnEndInPlay.Running), as the combat stands now.</summary>
    private static bool TurnEndRunning() =>
        TurnEndInPlay.Running(Sts2State.Combat is not { } combat || combat.CurrentSide == MegaCrit.Sts2.Core.Combat.CombatSide.Player,
            CombatManager.Instance.EndingPlayerTurnPhaseOne, CombatManager.Instance.EndingPlayerTurnPhaseTwo);

    /// <summary>
    /// Harmony postfix on CardSelectCmd.LogChoice (observes only), which the game calls with the cards each choice took as it returns them: kept on the
    /// play or potion of yours running (decision #438), for its check to hold the simulation's picks to.
    /// </summary>
    private static void ChoicePostfix(IEnumerable<CardModel?> cards)
    {
        using var timing = OverlayHost.TimeHook("proc-audit");
        try
        {
            if (_instance is not { } procAudit || RunManager.Instance?.ActionExecutor?.CurrentlyRunningAction is not { } action) return;
            var taken = cards.OfType<CardModel>().ToList();
            if (procAudit._running.TryGetValue(action, out var play)) play.Picks.Add(taken);
            else if (procAudit._potions.TryGetValue(action, out var potion)) potion.Picks.Add(taken);
        }
        catch
        {
            // diagnostics only
        }
    }

    /// <summary>
    /// The cards each choice took, as the simulation names them (decision #438): each card's id in your hand and its draw-pile profile from the board
    /// read the prediction was made on (<paramref name="ids"/>: its own profiles).
    /// </summary>
    private static IReadOnlyList<IReadOnlyList<SimPickedCard>> PickedCards(List<List<CardModel>> picks, IReadOnlyDictionary<Creature, int>? ids)
    {
        if (picks.Count == 0) return Array.Empty<IReadOnlyList<SimPickedCard>>();
        var profiles = ids == null ? null : SimAdapter.DrawProfilesOf(ids);
        return picks.Select(cards => (IReadOnlyList<SimPickedCard>)cards
            .Select(card => new SimPickedCard(SimAdapter.HandId(card), profiles != null && profiles.TryGetValue(card, out var profile) ? profile.Key : null)).ToList()).ToList();
    }

    /// <summary>
    /// Waterfall Giants about to blow: brought to 0, Steam Eruption keeps one at 999999999 HP, stunned until it explodes and kills
    /// itself (WaterfallGiant.TriggerAboutToBlowState, ExplodeMove). Every check that compares an enemy's HP or death treats it so,
    /// all three rules here (decided once, after it came back several times; a new check of enemy HP or death applies them too):
    ///  1. A play that brings it to 0 brings it back: alive when it would act, as the lethal tag counts it (DeadChanceRange, decisions #295,
    ///     #336), so the lethal check holds it to its board after the play; the after-play HP check skips its 999999999 where the prediction
    ///     read no revive.
    ///  2. One already about to blow before the play is no play's kill: it explodes on its turn whatever the play does (the lethal
    ///     check skips it, with a note).
    ///  3. The forecast check counts its HP only up to the killing hit (ForecastAudit.EnemyIssues); its self-kill after exploding
    ///     isn't a hit, so it acted before dying.
    /// </summary>
    private static HashSet<Creature> Blowing()
    {
        var set = new HashSet<Creature>();
        if (Sts2State.Combat is { } combat)
            foreach (var creature in combat.Enemies)
                if (IsBlowing(creature)) set.Add(creature);
        return set;
    }

    private static bool IsBlowing(Creature creature) =>
        creature.Monster is MegaCrit.Sts2.Core.Models.Monsters.WaterfallGiant giant && Sts2State.Private(giant, ReflectedMembers.IsAboutToBlow, fallback: false);

    /// <summary>Power amounts on every creature in the fight, by creature and power class.</summary>
    private static Dictionary<(Creature, string), int> PowerSnapshot()
    {
        var amounts = new Dictionary<(Creature, string), int>();
        var combat = Sts2State.Combat;
        if (combat == null) return amounts;
        foreach (var creature in combat.Creatures)
            foreach (var power in creature.Powers)
                amounts[(creature, power.GetType().Name)] = amounts.TryGetValue((creature, power.GetType().Name), out var already) ? already + power.Amount : power.Amount;
        return amounts;
    }

    private static ProcAudit? _instance;
    private ActionExecutor? _executor;
    private PlayRecord? _current;
    private readonly Dictionary<GameAction, PlayRecord> _running = new(ReferenceEqualityComparer.Instance);
    private readonly Queue<PlayRecord> _finished = new();
    /// <summary>
    /// Plays whose prediction's simulation was still running as they began (decision #298), with the fight's log as they finished (the fight's
    /// end clears it) and the frames waited: checked once it's done, as any other.
    /// </summary>
    private readonly List<(PlayRecord Record, List<CombatHistoryEntry> Entries, int Frames)> _waiting = new();

    /// <summary>
    /// The frames a play waits for its searches before it's checked as pending (decision #677): about a minute, past what a search stopped at its caps takes
    /// (decision #676: The Fool's and The Devil's, about ten seconds). A search cancelled meanwhile, which never finishes, is said at once (SimBatch.Ask:
    /// decision #680), so this is there only for a search that runs past it.
    /// </summary>
    private const int FramesWaited = 3600;
    private int _attributed;

    public void OnFrame(OverlayHost host)
    {
        _instance = this;
        var me = Sts2State.Me;
        var combat = Sts2State.Combat;
        if (me == null || combat == null)
        {
            if (_waiting.Count > 0 && Sts2State.Me is { } leaving) CheckWaiting(leaving, last: true);
            _waiting.Clear();
            CheckHeld(last: true);
            _finished.Clear();
            _running.Clear();
            _countAtFrame.Clear(); // trimmed by frame below, which skips the frames out of a fight
            _current = null;
            Summarize();
            DetachHistory();
            return;
        }

        // While a hand choice's pick will be auto-played, keep each hand card's tabs and prediction on the play
        // that opened it (they describe the auto-plays; once the choice closes they're back to one play).
        if (CardPlays.ChoiceAutoPlays(me) > 0
            && _running.Values.FirstOrDefault(playRecord => playRecord.Card is DecisionsDecisions) is { } choosing)
        {
            var hand = new Dictionary<CardModel, (IReadOnlyList<TabSpec>, CardPrediction?)>(ReferenceEqualityComparer.Instance);
            foreach (var card in Sts2State.Hand(me))
                hand[card] = (_ctx.Decor.LastInHand.TryGetValue(card, out var tabs) ? tabs.ToList() : new List<TabSpec>(),
                           _ctx.Predictions.LastPredictions.TryGetValue(card, out var prediction) ? prediction : null);
            choosing.Choice = hand;
        }

        var history = CombatManager.Instance.History;
        if (!ReferenceEquals(history, _history))
        {
            CheckWaiting(me, last: true);
            CheckHeld(last: true);
            Summarize();
            DetachHistory();
            _history = history;
            _attributed = history.Entries.Count();
            _history.Changed += OnHistoryChanged;
        }
        var executor = RunManager.Instance?.ActionExecutor;
        if (executor != null && !ReferenceEquals(executor, _executor))
        {
            if (_executor != null) _executor.BeforeActionExecuted -= OnBeforeAction;
            _executor = executor;
            _executor.BeforeActionExecuted += OnBeforeAction;
        }

        // New relics and powers come with a change on the board (the probe: decision #130); subscribing every frame rebuilt the game's
        // player and creature lists each time (a dev review: the play check's garbage while idle).
        var probe = BoardProbe.Hash(me, combat);
        if (probe != _subscribedAt)
        {
            Subscribe(me, combat);
            _subscribedAt = probe;
        }
        _countAtFrame[_ctx.Decor.Frame] = history.Entries.Count();
        _countAtFrame.Remove(_ctx.Decor.Frame - 600); // frames count up by one: the oldest kept is 600 back

        while (_finished.Count > 0)
        {
            var rec = _finished.Dequeue();
            if (_history != null && !ReadyToCheck(rec, last: false))
            {
                _waiting.Add((rec, _history.Entries.ToList(), 0));
                continue;
            }
            if (rec.ShownWaiting != null) (rec.ShownSkip, rec.ShownWaiting) = (SkipReason.ShownNotFinished, null);
            Check(rec, me);
        }
        CheckWaiting(me, last: false);
        CheckHeld(last: false);
    }

    /// <summary>
    /// What's left of a check whose answer is a search still running (decision #901), asked on later frames as the waiting plays are: a play with issues held
    /// by whether a teammate's hand changes it (HandRuns), and the potions whose use is being searched (PotionSearch). Never waited for on the frame;
    /// a search still running after FramesWaited, or as the fight's log goes (<paramref name="last"/>), is stopped and its check counted as pending.
    /// </summary>
    private void CheckHeld(bool last)
    {
        for (var i = 0; i < _found.Count; i++)
        {
            var (found, runs, frames) = _found[i];
            if (runs.Ask(last || frames >= FramesWaited) == SimBatch.LateAsk.Running)
            {
                _found[i] = (found, runs, frames + 1);
                continue;
            }
            _found.RemoveAt(i--);
            FinishReport(found, runs);
        }
        for (var i = 0; i < _potionsSearched.Count; i++)
        {
            var (record, search, frames) = _potionsSearched[i];
            if (search.Ask(last || frames >= FramesWaited) == SimBatch.LateAsk.Running)
            {
                _potionsSearched[i] = (record, search, frames + 1);
                continue;
            }
            _potionsSearched.RemoveAt(i--);
            FinishPotion(record, search.Jobs[0]);
        }
    }

    /// <summary>
    /// The plays waiting on their prediction's simulation (decision #298) or the shown-tabs check's (decision #583): each one done is checked with its
    /// own log; one still running after FramesWaited, or as the fight's log goes (<paramref name="last"/>), has its searches stopped and is checked as a
    /// pending one (its simulator checks counted as not checked, the shown tabs as not finished). Never waited for (decision #677): it waited two seconds
    /// once 600 frames had passed or as the fight's log went, a 2 s freeze on the game's thread after The Fool's and The Devil's plays (2026-12-08 dev review).
    /// </summary>
    private void CheckWaiting(Player me, bool last)
    {
        for (var i = 0; i < _waiting.Count; i++)
        {
            var (rec, entries, frames) = _waiting[i];
            if (!ReadyToCheck(rec, last: last || frames >= FramesWaited))
            {
                _waiting[i] = (rec, entries, frames + 1);
                continue;
            }
            _waiting.RemoveAt(i--);
            Check(rec, me, entries);
        }
    }

    /// <summary>
    /// The play's prediction finished where its simulation was still running as the play began (decision #298), then the shown-tabs check decided once
    /// both its sides are (decision #583). False while one is still running, unless <paramref name="last"/>: then what isn't done stays pending. A
    /// search stopped before it was over never finishes: its finisher is gone once it says so, and the play is checked as pending at once (decision #680).
    /// </summary>
    private static bool ReadyToCheck(PlayRecord rec, bool last)
    {
        if (rec.Prediction?.FinishLater is { } finish)
        {
            if (finish(last) is { } finished) rec.Predicted = finished;
            else if (!last && rec.Prediction.FinishLater != null) return false;
        }
        if (!HeldReady(ref rec.Held, last)) return false;
        if (rec.Searches is { } searches && searches.Batch.Ask(last) == SimBatch.LateAsk.Running) return false;
        if (rec.ShownWaiting is not { } shown) return true;
        if (!shown.TryFinish(AtPlay(rec.Prediction, rec.Predicted), last, out var differences, out var skip)) return false;
        (rec.ShownDiff, rec.ShownSkip, rec.ShownWaiting) = (differences, skip, null);
        return true;
    }

    /// <summary>
    /// The play's prediction made again as it went (<paramref name="held"/>: your picks, its auto-plays) is ready to check (decision #880): none made, or its
    /// run over (its tabs read into it), or stopped (still pending: checked as such). False while its run's searches are still going, unless
    /// <paramref name="last"/>: that ask stops them (decision #677).
    /// </summary>
    internal static bool HeldReady(ref (List<TabSpec> Tabs, CardPrediction Prediction)? held, bool last)
    {
        if (held is not { Prediction.FinishLater: { } finish } running) return true;
        if (finish(last) is { } finished)
        {
            held = (finished, running.Prediction);
            return true;
        }
        return last || running.Prediction.FinishLater == null;
    }

    /// <summary>
    /// The play's side of the shown-tabs check: its tabs once its prediction is finished, null while it's still to be finished later, never finished
    /// where it's pending with nothing left to finish it (its search stopped before it was over, or nothing kept running: decision #680).
    /// </summary>
    private static ShownSide? AtPlay(CardPrediction? prediction, IReadOnlyList<TabSpec>? predicted) => prediction switch
    {
        { SimPending: false } when predicted != null => new ShownSide(predicted, prediction.SimIncomplete),
        { SimPending: true, FinishLater: null } => ShownSide.NeverFinished,
        _ => null,
    };

    private void DetachHistory()
    {
        if (_history != null) _history.Changed -= OnHistoryChanged;
        _history = null;
    }

    private void OnBeforeAction(GameAction action)
    {
        using var timing = OverlayHost.TimeHook("proc-audit");
        try
        {
            // Another action starting while a play of yours waits for a choice (a teammate's play, in multiplayer).
            foreach (var playRecord in _running.Values)
                if (playRecord.Paused && !ReferenceEquals(playRecord.Action, action))
                    OtherActionStarting(playRecord.Gap, action, full: true);
            PotionPausedFor(action);
            // A potion of yours (decision #313): its outcome is checked on its own.
            if (action is UsePotionAction potionAction && potionAction.Player == Sts2State.Me) PotionStarting(potionAction);
            if (action is not PlayCardAction play || play.Player != Sts2State.Me)
            {
                _current = null; // potions, end of turn, other players: not a play of yours
                return;
            }
            if (!_running.TryGetValue(action, out var rec))
            {
                rec = new PlayRecord { Action = action, Target = play.Target, Before = CaptureBefore(), PowersBefore = PowerSnapshot(), FullBefore = PlaySnapshot.Take(play.Player),
                    BlowingBefore = Blowing(), TurnEnd = new TurnEndInPlay(TurnEndRunning()) };
                var card = play.NetCombatCard.ToCardModelOrNull();
                if (card != null)
                {
                    rec.Card = card;
                    rec.UpgradeBefore = card.CurrentUpgradeLevel;
                    // The prediction checked (decision #28): from the board as the play begins to resolve, through
                    // the same code as the tabs, so nothing ahead of it is pending or unknown.
                    if (_ctx.Predictions.PredictNow(card) is { } now)
                    {
                        rec.Predicted = now.Tabs;
                        rec.Prediction = now.Prediction;
                        rec.Lag = 0;
                        (rec.ShownDiff, rec.ShownSkip, rec.ShownWaiting) = ShownCheck(card, now.Tabs, now.Prediction, now.Forecast);
                    }
                    else
                    {
                        // Couldn't be rebuilt: the tabs it last showed in hand, unless a play finished since.
                        _fromHand++;
                        rec.ShownSkip = SkipReason.ShownNoPrediction;
                        rec.Predicted = _ctx.Decor.LastInHand.TryGetValue(card, out var tabs) ? tabs.ToList() : null;
                        rec.Prediction = _ctx.Predictions.LastPredictions.TryGetValue(card, out var prediction) ? prediction : null;
                        rec.Lag = _ctx.Decor.LastSeenFrame.TryGetValue(card, out var seen) ? _ctx.Decor.Frame - seen : -1;
                        if (_history != null) rec.StaleBecause = StaleBecause(_history.Entries.ToList(), card, _history.Entries.Count(), play.Player);
                    }
                }
                _running[action] = rec;
                action.AfterFinished += OnActionFinished;
                action.BeforeCancelled += OnActionCancelled;
                action.BeforePausedForPlayerChoice += OnActionPaused;
            }
            // Also called again when it resumes after a choice (Burning Pact's pick): the board another action left meanwhile.
            else if (rec.Paused) Resumed(rec.Gap, full: true);
            rec.Paused = false;
            _current = rec;
        }
        catch (Exception ex)
        {
            ModEntry.Log.Warn($"[audit] couldn't track an action: {ex.Message}");
            Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, "audit-track");
        }
    }

    private static string DescribeAction(GameAction action)
    {
        try
        {
            if (action is PlayCardAction playCardAction && playCardAction.NetCombatCard.ToCardModelOrNull() is { } card)
                return $"{SafeTitle(card)} ({(playCardAction.Player == Sts2State.Me ? "yours" : "a teammate's")})";
            return action.GetType().Name;
        }
        catch
        {
            return "another action";
        }
    }

    private void OnActionPaused(GameAction action)
    {
        using var timing = OverlayHost.TimeHook("proc-audit");
        if (_running.TryGetValue(action, out var paused)) paused.Paused = true;
        OnHistoryChanged();
        if (_current != null && ReferenceEquals(_current.Action, action)) _current = null;
    }

    private void OnActionCancelled(GameAction action)
    {
        using var timing = OverlayHost.TimeHook("proc-audit");
        Unhook(action);
        _running.Remove(action);
        if (_current != null && ReferenceEquals(_current.Action, action)) _current = null;
    }

    private void Unhook(GameAction action)
    {
        action.AfterFinished -= OnActionFinished;
        action.BeforeCancelled -= OnActionCancelled;
        action.BeforePausedForPlayerChoice -= OnActionPaused;
    }

    private void OnActionFinished(GameAction action)
    {
        using var timing = OverlayHost.TimeHook("proc-audit");
        try
        {
            OnHistoryChanged();
            Unhook(action);
            if (!_running.Remove(action, out var rec)) return;
            if (_current != null && ReferenceEquals(_current.Action, action)) _current = null;
            // The play has fully resolved and nothing else has run: the state it left.
            var me = Sts2State.Me;
            var combat = Sts2State.Combat;
            var ending = CombatManager.Instance.IsOverOrEnding;
            if (ending)
            {
                // The fight is ending (decisions #301, #469): the game logs no damage from the killing hit on (CreatureCmd.Damage guards its entry in
                // the fight's log), so the history's shortfalls aren't checked; but its cleanup comes after this (ActionExecutor runs CheckWinCondition,
                // then EndCombatInternal, once the action is over), so the state the play left is still here to compare, as the simulator follows the
                // fight's end too: the commands with a guard at their start stop, the rest go on.
                rec.FightEnded = true;
                // Who it killed (the lethal and preview checks read it): the creatures are there, dead or not.
                rec.DeadAtFightEnd = rec.Prediction?.Sim?.Ids.Keys.Where(creature => creature.IsDead).ToHashSet();
            }
            if (!ending && me != null && combat != null
                && rec.TurnEnd.StateIsTheTurnEnds(combat.CurrentSide == MegaCrit.Sts2.Core.Combat.CombatSide.Player, TurnEndRunning()))
            {
                // The play ended your turn (decision #126: the enemies' side already; #569: the turn's end ran inside the play's action, Void Form's
                // PlayerCmd.EndTurn): what the end of the turn did is in the state, not the play's.
                rec.AfterSkipped = SkipReason.TurnEnded;
            }
            else if (me != null && combat != null)
            {
                rec.PowersAfter = PowerSnapshot();
                rec.FullAfter = PlaySnapshot.Take(me);
                try
                {
                    rec.After = SimAdapter.Build(me, combat, out var ids);
                    rec.AfterIds = ids;
                }
                catch (Exception ex)
                {
                    // The reason stays the same whatever the exception, so it adds up; the message goes to the log.
                    ModEntry.Log.Warn($"[audit] couldn't read the state after a play: {ex.Message}");
                    rec.AfterSkipped = SkipReason.StateUnread;
                }
            }
            else if (ending) rec.AfterSkipped = SkipReason.FightEnded;
            // Another action ran during your choice: what it did taken back out of the state the play left, where it can be (decision #741).
            if (rec.Gap.Ran != null && me != null) TakeBackFromPlay(rec, me);
            _finished.Enqueue(rec);
        }
        catch (Exception ex)
        {
            ModEntry.Log.Warn($"[audit] couldn't finish an action: {ex.Message}");
            Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, "audit-finish");
        }
    }

    /// <summary>New history entries belong to the play action running when they were added.</summary>
    private void OnHistoryChanged()
    {
        using var timing = OverlayHost.TimeHook("proc-audit");
        // Called from the game's CombatHistory.Changed event: an exception here would surface in the game's code.
        try { HistoryChanged(); }
        catch (Exception ex) { Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, "audit-history"); }
    }

    private void HistoryChanged()
    {
        if (_history == null) return;
        var count = _history.Entries.Count();
        if (count < _attributed) _attributed = count; // cleared
        // Not what your turn's end does inside the play's action (decision #569).
        if (_current != null && count > _attributed && _current.TurnEnd.IsThePlays(TurnEndRunning()))
            for (var i = _attributed; i < count; i++) _current.Indices.Add(i);
        _attributed = count;
    }

    private void OnRelicFlashed(RelicModel relic, IEnumerable<Creature> _) => Flash(relic);

    private void OnPowerFlashed(PowerModel power) => Flash(power);

    private void Flash(AbstractModel model)
    {
        using var timing = OverlayHost.TimeHook("proc-audit");
        // Called from the game's Flashed events.
        try
        {
            if (_history == null || _current == null) return;
            HistoryChanged();
            if (_current.TurnEnd.IsThePlays(TurnEndRunning())) _current.Flashes.Add((_history.Entries.Count(), model));
        }
        catch (Exception ex)
        {
            Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, "audit-flash");
        }
    }

    /// <summary>
    /// Harmony prefix on CardPileCmd.Shuffle (observes only; the game keeps no history entry for a
    /// shuffle): counts it for the play running now.
    /// </summary>
    private static void ShufflePrefix(Player player)
    {
        using var timing = OverlayHost.TimeHook("proc-audit");
        try
        {
            var procAudit = _instance;
            if (procAudit?._current == null || player != Sts2State.Me || CombatManager.Instance.IsOverOrEnding) return;
            procAudit._current.Shuffles++;
        }
        catch
        {
            // diagnostics only
        }
    }

    /// <summary>
    /// The proc tabs the card last showed in hand against the prediction as its play began (decision #103), which the outcome is
    /// checked against: with nothing between them (no history entry since the frame they were drawn, the card's own play start
    /// aside) and both simulations finished, they come from the same board through the same code and must be the same. A
    /// difference is a tab drawn stale (a cache keyed on too little, a frame that didn't refresh), which checking only the
    /// outcome can't see. A simulation of either still running as the play begins goes on in the background (decision #583): the shown frame's
    /// searches kept past the board's change and its prediction finished as that frame would have (CardPredictions.FinishShownLater), the play's as
    /// the play check finishes it (decision #298), compared once both are done (the returned wait). Returns the differences, or why the check was
    /// skipped, or the wait.
    /// </summary>
    private (List<string>? Diff, SkipReason? Skip, ShownTabsWait? Wait) ShownCheck(CardModel card, List<TabSpec> now, CardPrediction nowPrediction,
        TurnEndModel forecastNow)
    {
        // With Proc Tags off no tab is drawn in your hand (its frame doesn't run): nothing shown to hold (decision #861), where tabs it drew before it went
        // off may still be recorded.
        if (!ProcIndicatorsFeature.IsOn(_ctx.Settings.Features)) return (null, SkipReason.ShownProcTagsOff, null);
        if (!_ctx.Predictions.LastTabs.TryGetValue(card, out var last) || !_ctx.Predictions.LastPredictions.TryGetValue(card, out var shownPrediction))
            return (null, SkipReason.ShownNoneRecorded, null);
        // Drawn on the last frame the card was in hand: not held from an earlier board while its simulation ran (decision #105), nor
        // from a frame the feature skipped.
        if (!_ctx.Decor.LastSeenFrame.TryGetValue(card, out var seenAt) || last.Frame != seenAt) return (null, SkipReason.ShownHeld, null);
        if (_history == null || !_countAtFrame.TryGetValue(seenAt, out var drawnAt)) return (null, SkipReason.ShownNoHistoryPosition, null);
        var hist = _history.Entries.ToList();
        for (var entryIndex = Math.Max(0, drawnAt); entryIndex < hist.Count; entryIndex++)
        {
            if (hist[entryIndex] is CardPlayStartedEntry own && ReferenceEquals(own.CardPlay.Card, card)) continue;
            // What changed it, and how many frames back the tabs were drawn: what a fix for the skip needs to know (round 120's tracker note).
            ModEntry.Log.Detail($"[audit] [play] tabs shown: {SafeTitle(card)}'s were drawn {_ctx.Decor.Frame - seenAt} frame(s) back, before {hist[entryIndex].GetType().Name} ({hist.Count - entryIndex} entries since)");
            return (null, SkipReason.ShownBoardChanged, null);
        }
        Func<bool, ShownSide?> shownSide;
        if (shownPrediction.SimPending)
        {
            if (_ctx.Predictions.FinishShownLater(card, shownPrediction, last.Tabs, forecastNow) is not { } later) return (null, SkipReason.ShownNotFinished, null);
            // A copy still pending: a search stopped before it was over, never finished (decision #680).
            shownSide = wait => later(wait) is { } finished ? finished.Prediction.SimPending ? ShownSide.NeverFinished : new ShownSide(finished.Tabs, finished.Prediction.SimIncomplete) : null;
        }
        else
        {
            var drawn = new ShownSide(last.Tabs, shownPrediction.SimIncomplete);
            shownSide = _ => drawn;
        }
        var waiting = new ShownTabsWait(shownSide);
        return waiting.TryFinish(AtPlay(nowPrediction, now), last: false, out var differences, out var skip) ? (differences, skip, null) : (null, null, waiting);
    }

    // History size at each frame, to tell when a card's tabs were computed relative to other plays.
    private readonly Dictionary<long, int> _countAtFrame = new();

    /// <summary>
    /// The card's tabs were last computed before another of your plays finished (you played quickly,
    /// so this card's prediction didn't see that play's effects): returns that play's card, else null.
    /// </summary>
    private string? StaleBecause(List<CombatHistoryEntry> hist, CardModel card, int start, Player me)
    {
        if (!_ctx.Decor.LastSeenFrame.TryGetValue(card, out var frame) || !_countAtFrame.TryGetValue(frame, out var then)) return null;
        for (var entryIndex = Math.Max(0, then); entryIndex < start && entryIndex < hist.Count; entryIndex++)
        {
            // Any player's play (a teammate's too) or a potion that resolved in between.
            if (hist[entryIndex] is CardPlayFinishedEntry { CardPlay: var play } && !ReferenceEquals(play.Card, card))
                return SafeTitle(play.Card);
            if (hist[entryIndex] is PotionUsedEntry potionUsedEntry)
                return SafePotion(potionUsedEntry);
        }
        return null;
    }

    /// <summary>
    /// The window for reports: the history around the play, each entry with its position, in our
    /// own words (the game's draw text says "discarded"), marked when it isn't this play's, and the
    /// relic and power flashes at their positions.
    /// </summary>
    private static List<string> WindowLines(Window window, List<CombatHistoryEntry> hist, Player me)
    {
        var lines = new List<string>();
        var mine = window.Indices.ToHashSet();
        var from = Math.Max(0, window.From - 3);
        var to = Math.Min(hist.Count, window.To + 3);
        for (var i = from; i <= to; i++)
        {
            foreach (var flash in window.Flashes.Where(otherFlash => otherFlash.At == i)) lines.Add($"   ⚡ {flash.Model.GetType().Name} flashed");
            if (i >= to) break;
            lines.Add($"{(mine.Contains(i) ? "" : "(not this play) ")}#{i} {Describe(hist[i])}");
        }
        return lines;
    }

    internal static string Describe(CombatHistoryEntry entry)
    {
        static string NameOf(object? described) => described switch { null => "?", Creature creature => creature.Monster?.GetType().Name ?? creature.Player?.Character?.GetType().Name ?? "creature", _ => described.GetType().Name };
        try
        {
            return entry switch
            {
                CardPlayStartedEntry cardPlayStartedEntry => $"play started: {NameOf(cardPlayStartedEntry.CardPlay.Card)} (play {cardPlayStartedEntry.CardPlay.PlayIndex + 1}/{cardPlayStartedEntry.CardPlay.PlayCount}{(cardPlayStartedEntry.CardPlay.IsAutoPlay ? ", auto-play" : "")}, energy {cardPlayStartedEntry.CardPlay.Resources.EnergyValue})",
                CardPlayFinishedEntry cardPlayFinishedEntry => $"play finished: {NameOf(cardPlayFinishedEntry.CardPlay.Card)}",
                CardDrawnEntry cardDrawnEntry => $"drew {NameOf(cardDrawnEntry.Card)}{(cardDrawnEntry.FromHandDraw ? " (turn draw)" : "")}",
                CardDiscardedEntry cardDiscardedEntry => $"discarded {NameOf(cardDiscardedEntry.Card)}",
                CardExhaustedEntry cardExhaustedEntry => $"exhausted {NameOf(cardExhaustedEntry.Card)}",
                CardGeneratedEntry cardGeneratedEntry => $"created {NameOf(cardGeneratedEntry.Card)}",
                CardAfflictedEntry cardAfflictedEntry => $"afflicted {NameOf(cardAfflictedEntry.Card)} with {NameOf(cardAfflictedEntry.Affliction)}",
                EnergySpentEntry energySpentEntry => $"spent {energySpentEntry.Amount} energy",
                StarsModifiedEntry starsModifiedEntry => $"stars {(starsModifiedEntry.Amount >= 0 ? "+" : "")}{starsModifiedEntry.Amount}",
                BlockGainedEntry blockGainedEntry => $"{NameOf(blockGainedEntry.Actor)} gained {blockGainedEntry.Amount} block{(blockGainedEntry.CardPlay != null ? $" (from {NameOf(blockGainedEntry.CardPlay.Card)})" : "")}",
                DamageReceivedEntry damage => $"{NameOf(damage.Dealer)} → {NameOf(damage.Result.Receiver)}: {damage.Result.TotalDamage} ({damage.Result.BlockedDamage} blocked, {damage.Result.UnblockedDamage} through){(damage.Result.WasTargetKilled ? ", killed" : "")}{(damage.CardSource != null ? $" [card {NameOf(damage.CardSource)}]" : " [no card]")}",
                PowerReceivedEntry powerReceivedEntry => $"{NameOf(powerReceivedEntry.Applier)} → {NameOf(powerReceivedEntry.Actor)}: {NameOf(powerReceivedEntry.Power)} {(powerReceivedEntry.Amount >= 0 ? "+" : "")}{powerReceivedEntry.Amount}",
                OrbChanneledEntry orbChanneledEntry => $"channeled {NameOf(orbChanneledEntry.Orb)}",
                SummonedEntry summonedEntry => $"summoned {summonedEntry.Amount}",
                PotionUsedEntry potionUsedEntry => $"potion {NameOf(potionUsedEntry.Potion)}",
                MonsterPerformedMoveEntry monsterPerformedMoveEntry => $"{NameOf(monsterPerformedMoveEntry.Monster)} move {monsterPerformedMoveEntry.Move.Id}",
                _ => entry.Description,
            };
        }
        catch
        {
            return entry.GetType().Name;
        }
    }

    private IReadOnlyDictionary<string, string>? CaptureBefore()
    {
        try
        {
            return Snapshot.Capture(_ctx);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>The board probe the relics and powers were last subscribed at.</summary>
    private int _subscribedAt;

    private void Subscribe(Player me, ICombatState combat)
    {
        SubscribeAll(combat.Allies);
        SubscribeAll(combat.Enemies);
    }

    /// <summary>
    /// Each creature's powers, and each player's relics: a teammate's relic your card sets off has a tab too (decision #75). By index: the
    /// game's Players and Creatures make lists on every read.
    /// </summary>
    private void SubscribeAll(IReadOnlyList<Creature> creatures)
    {
        for (var i = 0; i < creatures.Count; i++)
        {
            if (creatures[i].Player is { } player)
            {
                var relics = player.Relics;
                for (var j = 0; j < relics.Count; j++)
                    if (_subscribed.Add(relics[j])) relics[j].Flashed += OnRelicFlashed;
            }
            var powers = creatures[i].Powers;
            for (var j = 0; j < powers.Count; j++)
                if (_subscribed.Add(powers[j])) powers[j].Flashed += OnPowerFlashed;
        }
    }

    /// <summary>Checks one finished play of yours (see PlayRecord) and logs and reports what didn't match.</summary>
    private void Check(PlayRecord rec, Player me, List<CombatHistoryEntry>? entries = null)
    {
        if (entries == null && _history == null) return;
        // The fight's state went back (decision #852): the play's window and what it held from its start aren't the restored fight's.
        if (FightRestore.WentBack)
        {
            rec.Searches?.Batch.Cancel();
            NotCheckedAfterARestore(rec.Card is { } played ? SafeTitle(played) : null);
            return;
        }
        var hist = entries ?? _history!.Entries.ToList();
        var indices = rec.Indices.Where(index => index < hist.Count).ToList();
        var start = indices.FirstOrDefault(index => hist[index] is CardPlayStartedEntry { CardPlay: var play } && play.Card.Owner == me && play.IsFirstInSeries && !play.IsAutoPlay, -1);
        if (start < 0) return; // nothing was played (the card couldn't be played after all)
        var card = ((CardPlayStartedEntry)hist[start]).CardPlay.Card;
        // What was predicted when the play's action started (fallback: now, for a card the action
        // couldn't name up front).
        var captured = ReferenceEquals(rec.Card, card);
        var predicted = captured && rec.Predicted != null ? rec.Predicted
            : _ctx.Decor.LastInHand.TryGetValue(card, out var tabs) ? tabs : Array.Empty<TabSpec>();
        var prediction = captured ? rec.Prediction : _ctx.Predictions.LastPredictions.TryGetValue(card, out var otherPrediction) ? otherPrediction : null;
        // A hand choice's pick, auto-played: its tabs and prediction from the choice join the card's own.
        var autoPlays = indices.Select(index => hist[index]).OfType<CardPlayStartedEntry>().Where(cardPlayStartedEntry => cardPlayStartedEntry.CardPlay.IsAutoPlay && cardPlayStartedEntry.CardPlay.Card.Owner == me).ToList();
        CardModel? chosen = null;
        int? chosenFrom = null;
        var target = rec.Target;
        if (rec.Choice != null && autoPlays.Count > 0 && autoPlays.All(cardPlayStartedEntry => ReferenceEquals(cardPlayStartedEntry.CardPlay.Card, autoPlays[0].CardPlay.Card))
            && rec.Choice.TryGetValue(autoPlays[0].CardPlay.Card, out var pick))
        {
            chosen = autoPlays[0].CardPlay.Card;
            chosenFrom = indices.First(index => ReferenceEquals(hist[index], autoPlays[0]));
            predicted = predicted.Concat(pick.Tabs).ToList();
            prediction = prediction != null && pick.Prediction != null ? prediction.Then(pick.Prediction) : pick.Prediction ?? prediction;
            // Its simulated plays share one target; a single-target pick gets a random one each time.
            var targets = autoPlays.Select(cardPlayStartedEntry => cardPlayStartedEntry.CardPlay.Target).Distinct().ToList();
            target = targets.Count == 1 ? targets[0] : null;
        }
        // A pick of yours among the prediction's branches (decision #437): held to the play as you picked (decision #438), its prediction made again with
        // the cards the game shows each choice took, so a proc only some way of picking sets off is held to whether yours did.
        var madePicks = PickedCards(rec.Picks, prediction?.Sim?.Ids);
        // Cards of yours the play auto-played that its prediction doesn't follow (The Fool, Havoc, Beat Down...: which ones was a roll): held to the ones the
        // game shows, in order, at the enemy each was aimed at (decision #738), so the play is checked as they went. Not a hand choice's pick (chosen).
        var unfollowed = chosen == null && prediction?.Sim != null && UnfollowedAutoPlay(prediction, card, chosen, indices.Select(index => hist[index]).ToList(), me);
        var madeAutoPlays = unfollowed ? SimAdapter.MadeAutoPlaysOf(autoPlays.Select(started => (started.CardPlay.Card, started.CardPlay.Target)), prediction!.Sim!.Ids) : null;
        SkipReason? autoPlaysUnread = unfollowed && madeAutoPlays == null ? SkipReason.AutoPlaysNotMadeAgain : null;
        var hasPicks = prediction is { HasPicks: true };
        SkipReason? picksUnread = hasPicks && madePicks.Count == 0 ? SkipReason.PicksNoCardShown : null;
        if (picksUnread == null && (hasPicks || madeAutoPlays != null))
        {
            var picked = hasPicks ? madePicks : Array.Empty<IReadOnlyList<SimPickedCard>>();
            if (captured && (rec.Held ?? prediction!.AsPicked?.Invoke(picked, madeAutoPlays ?? Array.Empty<SimMadeAutoPlay>())) is { } asPicked)
            {
                // Its run's searches still going past the frame's wait (decision #880): the play waits for them, as for its own prediction's (decision #298),
                // and is checked once they're over (ReadyToCheck), or as pending at the last ask.
                if (rec.Held == null && asPicked.Prediction.FinishLater != null)
                {
                    rec.Held = asPicked;
                    _waiting.Add((rec, hist, 0));
                    return;
                }
                (predicted, prediction) = (asPicked.Tabs, asPicked.Prediction);
            }
            else
            {
                if (hasPicks) picksUnread = SkipReason.PicksNotMadeAgain;
                if (madeAutoPlays != null) (madeAutoPlays, autoPlaysUnread) = (null, SkipReason.AutoPlaysNotMadeAgain);
            }
        }
        // Your picks not read: the auto-plays aren't held either (they'd be held in a prediction of every way of picking).
        else if (madeAutoPlays != null) (madeAutoPlays, autoPlaysUnread) = (null, SkipReason.AutoPlaysNotMadeAgain);
        var window = new Window
        {
            Chosen = chosen, ChosenFrom = chosenFrom,
            Card = card, CardName = SafeTitle(card), Predicted = predicted, Prediction = prediction,
            Start = start, From = indices.Min(), To = indices.Max() + 1, Indices = indices,
            Flashes = rec.Flashes, Shuffles = rec.Shuffles, Unlogged = rec.Unlogged,
            Lag = captured ? rec.Lag : _ctx.Decor.LastSeenFrame.TryGetValue(card, out var seen) ? _ctx.Decor.Frame - seen : -1,
            Before = rec.Before, Target = target, UpgradeBefore = captured ? rec.UpgradeBefore : -1,
            After = rec.After, AfterIds = rec.AfterIds, AfterSkipped = rec.AfterSkipped, FightEnded = rec.FightEnded, RanDuringPause = rec.RanDuringPause,
            PowersBefore = rec.PowersBefore, PowersAfter = rec.PowersAfter,
            FullBefore = rec.FullBefore, FullAfter = rec.FullAfter, BlowingBefore = rec.BlowingBefore, DeadAtFightEnd = rec.DeadAtFightEnd,
            StaleBecause = captured ? rec.StaleBecause : StaleBecause(hist, card, start, me),
            ShownDiff = captured ? rec.ShownDiff : null, ShownSkip = captured ? rec.ShownSkip : SkipReason.ShownStartUnseen,
            MadePicks = madePicks, PicksUnread = picksUnread,
            MadeAutoPlays = madeAutoPlays ?? Array.Empty<SimMadeAutoPlay>(), AutoPlaysHeld = madeAutoPlays != null, AutoPlaysUnread = autoPlaysUnread,
        };
        // The searches its snapshot checks read run on workers, never on the game's thread (decision #881: the play alone as it went took half a second there
        // for The Devil's held play): waited for on the audit's own budget once, as its prediction is (SimWait), then in the background past it, the play
        // waiting among the plays waiting for their searches (ReadyToCheck) and checked once they're over.
        if (rec.Searches == null)
        {
            try
            {
                rec.Searches = StartSearches(window, indices.Select(index => hist[index]).ToList());
            }
            catch (Exception ex)
            {
                // Reported as the check's own failure is (Report), and the play checked without them: their checks counted as pending.
                ModEntry.Log.Warn($"[audit] couldn't start the searches checking {window.CardName}: {ex.Message}");
                Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, "audit-check");
                rec.Searches = new CheckSearches(AfterPlay: null, PostPlay: null, Baseline: null);
            }
            if (!SimWait.All(rec.Searches.Batch.Jobs, ownBudget: true))
            {
                _waiting.Add((rec, hist, 0));
                return;
            }
        }
        window.AfterPlayRun = rec.Searches.AfterPlay;
        window.PostPlayRun = rec.Searches.PostPlay;
        window.BaselineRun = rec.Searches.Baseline;
        Report(window, me, hist);
    }
}
