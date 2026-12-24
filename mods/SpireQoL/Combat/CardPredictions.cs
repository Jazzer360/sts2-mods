using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Cards;
using SpireQoL.Procs;
using SpireQoL.Sim;
using Sts2Mods.Core.Game;

namespace SpireQoL.Combat;

/// <summary>
/// The prediction for every card in your hand (decision #48, docs/SIMULATOR.md): each card's prediction (CardPrediction), its play simulated
/// once per target against ending the turn now, and the proc tabs that come from it, with everything kept between frames (the
/// simulations, reused results while nothing changes: decision #114, held tabs while a result is on its way: decision #105). Proc
/// Indicators draws the tabs; the play check (ProcAudit), the error reports and Shuffle Warning read the same predictions here. Its tab
/// rules: the models that fired during the play (the play log) with the block, damage, draws or energy they gave; the tabs judged on
/// how the turn ends (SimModel.OutcomeTab); lethal (decision #87); cards coming back; free cards. A good effect needs every branch of
/// some aim, a warning one branch of any aim.
/// </summary>
public sealed class CardPredictions
{
    private readonly QolContext _ctx;

    public CardPredictions(QolContext ctx) => _ctx = ctx;

    private readonly HashSet<string> _warned = new();

    // Per-frame context.
    private Player _me = null!;
    private ICombatState _cs = null!;
    private bool _indirect;

    /// <summary>The card being finished: its proc tabs and what the play check holds it to, from its simulations (CardTabs).</summary>
    private readonly CardTabs _cardTabs = new();
    /// <summary>The card being finished: the sources its tabs are worked out from, and each source class's game model (its icon, its type).</summary>
    private readonly List<TabSource> _tabSources = new();
    private readonly Dictionary<string, AbstractModel> _tabSourceModels = new(StringComparer.Ordinal);

    /// <summary>Each card's prediction from the last frame it was in hand (kept after it leaves; ProcAudit).</summary>
    public IReadOnlyDictionary<CardModel, CardPrediction> LastPredictions => _lastPredictions;

    private readonly Dictionary<CardModel, CardPrediction> _lastPredictions = new(ReferenceEqualityComparer.Instance);

    public IReadOnlyDictionary<CardModel, CardPrediction> PreviousPredictions => _previousPredictions;

    /// <summary>Last frame's prediction and this frame's swap places every frame: two dictionaries, none made per frame.</summary>
    private Dictionary<CardModel, CardPrediction> _previousPredictions = new(ReferenceEqualityComparer.Instance);

    private Dictionary<CardModel, CardPrediction> _predictions = new(ReferenceEqualityComparer.Instance);
    /// <summary>The frame _predictions were filled on (worked out or reused).</summary>
    private ulong _predictionsFrame = ulong.MaxValue;
    /// <summary>Last frame's FrameKey, kept while the board probe sees nothing change.</summary>
    private long _lastFrameKey;
    /// <summary>The board probe _lastFrameKey was worked out from.</summary>
    private int _lastFrameKeyProbe;

    /// <summary>
    /// This frame's prediction for a card in your hand, when they've been worked out (or reused) this frame: Shuffle Warning, which runs
    /// after Proc Indicators, reads them instead of building them again. Null otherwise.
    /// </summary>
    internal CardPrediction? PredictionThisFrame(CardModel card) =>
        _predictionsFrame == Godot.Engine.GetProcessFrames() && _predictions.TryGetValue(card, out var prediction) ? prediction : null;

    /// <summary>
    /// This frame's predictions for your hand: each card's tabs (every one, before the settings hide any), or null when there's no
    /// hand to predict (outside your turn). Once a frame, from Proc Indicators.
    /// </summary>
    public IReadOnlyList<(CardModel Card, List<TabSpec> Tabs)>? Update()
    {
        // Keep last frame's prediction for the audit, even on frames where nothing is computed (the
        // hand just emptied, the turn is ending).
        if (_predictions.Count > 0 || _previousPredictions.Count > 0)
        {
            (_previousPredictions, _predictions) = (_predictions, _previousPredictions);
            _predictions.Clear();
        }

        var me = Sts2State.Me;
        var combat = Sts2State.Combat;
        if (me == null || combat == null || !Sts2State.IsYourTurn) return null; // none in an extra turn others take: you can't play a card in it (decision #927)
        var hand = Sts2State.Hand(me);
        FreeCards.Observe(me, hand);
        if (hand.Count == 0) return null;
        // The models are still being read (the mod just loaded): every card's tabs are pending, never worked out without them.
        if (!SimWait.Models()) return null;

        _me = me;
        _cs = combat;
        _indirect = _ctx.Settings.ProcIndirect;

        // Nothing changed since a frame whose every result was final: its prediction and tabs again, without reading each card again
        // (decision #114). In dev mode once a second such a frame is worked out anyway and checked against what would have been reused.
        // The forecast's start, not its result (decision #166): every card's search starts from it alongside the forecast's own.
        var begun = Start();
        // The frame key reads every card through the game's hooks (its play count, whether it can be played): on a frame where the
        // board probe saw nothing change (decision #130), last frame's key stands.
        var probe = BoardProbe.Hash(me, combat);
        var probeSame = begun != null && _lastFrameKey != 0 && _lastFrameKeyProbe == probe;
        var key = begun == null ? 0 : probeSame ? _lastFrameKey : FrameKey(begun, hand);
        _lastFrameKey = key;
        _lastFrameKeyProbe = probe;
        var reuse = _reuse.Decide(key != 0 && key == _reuseKey);
        if (reuse == FrameReuse.Reuse) return Reuse(combat);
        var checkReuse = reuse == FrameReuse.WorkOutAndCheck;
        if (checkReuse && probeSame) _reuse.Compare(FrameKey(begun!, hand) == key, "its frame key changed while the board probe didn't");

        List<(CardModel Card, Prepared Prepared)> pending;
        var onPrepared = key != 0 && key == _preparedKey && !checkReuse;
        if (onPrepared)
        {
            // The board and hand last frame had, with searches of theirs still running (decision #405): last frame's predictions and searches
            // again, each card's play not read again, each prediction kept for this frame as Prepare keeps it (its pending mark set again by Finish).
            pending = _prepared;
            foreach (var (card, prepared) in pending)
            {
                prepared.Prediction.SimPending = false;
                _predictions[card] = prepared.Prediction;
                _lastPredictions[card] = prepared.Prediction;
            }
            _predictionsFrame = Godot.Engine.GetProcessFrames();
        }
        else
        {
            // Sources: your powers, your relics, and powers on enemies (theirs, or ones you applied).
            var sources = Sources(me, combat);
            pending = new List<(CardModel Card, Prepared Prepared)>();
            _finishedOnPrepared.Clear();
            foreach (var card in hand)
            {
                // Nothing happens on play for a card that can't be played (Unplayable statuses and
                // curses, blocked cards, cards whose own condition isn't met). Cards you just can't
                // afford yet still show, since energy can come mid-turn.
                if (!CardPlays.CanPlayThisTurn(card)) continue;
                if (Prepare(card, sources, record: true) is not { } prepared) continue;
                pending.Add((card, prepared));
            }
            _preparedKey = key;
            _prepared = pending;
        }

        // Every card's simulations (one per target) and the forecast's run in parallel across CPU cores, all started before any wait
        // (decision #166); the frame waits for them together within its few milliseconds (SimWait, decision #104), so tabs usually
        // appear on the frame they belong to. What isn't ready by then shows when it is, a frame or a few later (SimPending); a
        // simulation that missed its frame never makes a later one wait.
        if (!onPrepared)
        {
            _preparedJobs = pending.Where(cardPrepared => cardPrepared.Prepared.Sim != null).SelectMany(cardPrepared => cardPrepared.Prepared.Sim!.Jobs).ToList();
            if (begun != null) _preparedJobs.Add(begun.Job);
        }
        SimWait.All(_preparedJobs);

        // Held (decision #105): a card whose simulation, or the turn forecast it compares with, has no result for this board yet keeps
        // the tabs it showed this turn until it has one, instead of losing them for a few frames (flicker on every hit of a busy
        // play). Each card switches as soon as its own result is in. A card with nothing to hold shows what it has.
        var forecastPending = TurnEnd() == null;
        foreach (var card in hand)
            if (!IsPrepared(pending, card))
            {
                _lastTabs.Remove(card);
                _lastShown.Remove(card);
            }
        var final = !forecastPending;
        var shown = new List<(CardModel Card, List<TabSpec> Tabs)>();
        var result = new List<(CardModel Card, List<TabSpec> Tabs)>(pending.Count);
        foreach (var (card, otherPrepared) in pending)
        {
            if ((forecastPending || otherPrepared.Sim is { IsCompleted: false }) && Held(card, combat) is { } held)
            {
                _heldFrames++;
                final = false;
                result.Add((card, held));
                continue;
            }
            if (otherPrepared.Sim is { IsCompleted: false }) final = false;
            // A card whose searches and forecast are over keeps its tabs while the board is the one it was prepared on and another card's search
            // still runs: finished again on every such frame, 70 KB a frame through a long search in the 2026-12-08 dev review (decision #678).
            List<TabSpec> tabs;
            if (onPrepared && !forecastPending && otherPrepared.Sim is not { IsCompleted: false } && _finishedOnPrepared.TryGetValue(card, out var finished))
                tabs = finished;
            else
            {
                tabs = Finish(card, otherPrepared);
                if (!forecastPending && otherPrepared.Sim is not { IsCompleted: false }) _finishedOnPrepared[card] = tabs;
            }
            _lastTabs[card] = (_ctx.Decor.Frame, tabs, combat, Sts2State.TurnNumber);
            _lastShown[card] = (otherPrepared, begun, TurnEnd());
            if (_lastTabs.Count > 300)
            {
                _lastTabs.Clear();
                _lastShown.Clear();
            }
            shown.Add((card, tabs));
            result.Add((card, tabs));
        }

        if (checkReuse) CheckReuse(shown);
        // Reusable only once every result is final: a pending simulation or forecast changes the tabs with nothing else changing.
        _reuseKey = final ? key : 0;
        if (final)
        {
            _preparedKey = 0;
            _finishedOnPrepared.Clear();
        }
        _reuseTabs = shown;
        return result;
    }

    // ------------------------------------------------------------------ reuse while nothing changes (decision #114)

    private long _reuseKey;
    /// <summary>The frame key the cards were last prepared for, while a search of theirs ran (0: none), and what they were prepared as.</summary>
    private long _preparedKey;
    private List<(CardModel Card, Prepared Prepared)> _prepared = new();
    /// <summary>The searches of the cards prepared, and the forecast's, waited for on each frame on that board.</summary>
    private List<SimJob> _preparedJobs = new();
    /// <summary>The tabs of each card prepared whose searches and forecast were over as it was finished (decision #678): kept for the frames on that board.</summary>
    private readonly Dictionary<CardModel, List<TabSpec>> _finishedOnPrepared = new(ReferenceEqualityComparer.Instance);

    /// <summary>The card is one of those prepared (by a loop: a lambda over it was a closure a card a frame).</summary>
    private static bool IsPrepared(List<(CardModel Card, Prepared Prepared)> pending, CardModel card)
    {
        foreach (var (preparedCard, _) in pending)
            if (ReferenceEquals(preparedCard, card)) return true;
        return false;
    }
    private List<(CardModel Card, List<TabSpec> Tabs)> _reuseTabs = new();
    private readonly ReuseCheck _reuse = new("the card predictions");

    /// <summary>
    /// What this frame's tabs depend on: the board (the turn forecast's state key: every creature, power, relic, orb, pile and
    /// count the simulator reads), the fight and turn, the settings that change tabs, and each card in hand with what it shows
    /// and can do (its numbers, cost, keywords, affliction, plays, whether it can be played now). Not where you aim: a tab that
    /// needs aim is worked out for every target (decision #55). Aim-dependent tabs would need the target in this key.
    /// </summary>
    private long FrameKey(TurnEndModel.ForecastStart begun, IReadOnlyList<CardModel> hand)
    {
        var hashCode = new HashCode();
        hashCode.Add(begun.StateKey);
        hashCode.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_cs));
        hashCode.Add(Sts2State.TurnNumber);
        hashCode.Add(_indirect);
        hashCode.Add(_ctx.Settings.ProcNumbers);
        foreach (var card in hand)
        {
            hashCode.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(card));
            AddCardNumbers(ref hashCode, card);
            try { hashCode.Add(card.EnergyCost.GetWithModifiers(CostModifiers.All)); } catch { hashCode.Add(-99); }
            foreach (var cardKeyword in BoardReads.Keywords(card)) hashCode.Add(cardKeyword);
            hashCode.Add(card.Affliction?.GetType().Name);
            hashCode.Add(CardPlays.Count(card));
            hashCode.Add(CardPlays.CanPlayThisTurn(card));
        }
        var key = hashCode.ToHashCode();
        return key == 0 ? 1 : key;
    }

    /// <summary>Last frame's prediction and tabs again: kept for the audits (PreviousPredictions, LastTabs) as a frame of their own.</summary>
    private List<(CardModel Card, List<TabSpec> Tabs)> Reuse(ICombatState combat)
    {
        foreach (var entry in _previousPredictions) _predictions[entry.Key] = entry.Value;
        _predictionsFrame = Godot.Engine.GetProcessFrames();
        foreach (var (card, tabs) in _reuseTabs) _lastTabs[card] = (_ctx.Decor.Frame, tabs, combat, Sts2State.TurnNumber);
        return _reuseTabs;
    }

    /// <summary>Dev mode: a frame worked out where the last one's tabs would have been reused; a difference means the key missed something.</summary>
    private void CheckReuse(List<(CardModel Card, List<TabSpec> Tabs)> now)
    {
        foreach (var (card, tabs) in now)
        {
            var before = _reuseTabs.FirstOrDefault(reuseTab => ReferenceEquals(reuseTab.Card, card)).Tabs;
            _reuse.Compare(before == null || before.SequenceEqual(tabs), "reused tabs went stale with no change the frame key sees",
                () => $"{card.GetType().Name}: reused [{string.Join(", ", before!.Select(tab => tab.Key))}], now [{string.Join(", ", tabs.Select(tab => tab.Key))}]");
        }
    }

    /// <summary>The tabs the card last showed from a result of its own, this turn of this fight; null when there are none to hold.</summary>
    private List<TabSpec>? Held(CardModel card, ICombatState combat)
        => _lastTabs.TryGetValue(card, out var last) && ReferenceEquals(last.Combat, combat) && last.Turn == Sts2State.TurnNumber ? last.Tabs : null;

    /// <summary>Card frames shown with held tabs since the last call (the combat summary: decision #105).</summary>
    internal int TakeHeldFrames()
    {
        var heldFrames = _heldFrames;
        _heldFrames = 0;
        return heldFrames;
    }

    private int _heldFrames;

    /// <summary>
    /// Each card's proc tabs from the last frame it was in hand with a result of its own (not held: decision #105), as this feature
    /// gave them to the card (every one, before the settings hide any), with the frame, fight and turn: what ProcAudit holds against its prediction as the play begins (decision #103).
    /// </summary>
    public IReadOnlyDictionary<CardModel, (long Frame, List<TabSpec> Tabs, ICombatState Combat, int Turn)> LastTabs => _lastTabs;

    private readonly Dictionary<CardModel, (long Frame, List<TabSpec> Tabs, ICombatState Combat, int Turn)> _lastTabs = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// What each card's LastTabs were worked out from: its prepared prediction (its searches), the frame's forecast start and the forecast (null while it
    /// had none): what the shown-tabs check finishes where a search was still running (decision #583: FinishShownLater).
    /// </summary>
    private readonly Dictionary<CardModel, (Prepared Prepared, TurnEndModel.ForecastStart? Start, TurnEndModel? Forecast)> _lastShown = new(ReferenceEqualityComparer.Instance);

    /// <summary>A card's prediction, the proc sources this frame, and its running simulations.</summary>
    private sealed record Prepared(CardPrediction Prediction, List<AbstractModel> Sources, SimBatch? Sim);


    /// <summary>
    /// The proc sources (each with a tab when its model fires): your powers and relics, powers on every living enemy, and every
    /// living teammate's powers and relics (decision #75: what your card sets off for a teammate gets a tab like your own).
    /// </summary>
    private static List<AbstractModel> Sources(Player me, ICombatState combat)
    {
        var sources = new List<AbstractModel>();
        sources.AddRange(me.Creature.Powers);
        sources.AddRange(me.Relics); // each relic's tab has its own switch (Tabs "proc:<Relic>")
        // All living enemies: an untargetable one's powers still fire.
        foreach (var enemy in combat.Enemies.Where(creature => creature.IsAlive)) sources.AddRange(enemy.Powers);
        foreach (var mate in SimAdapter.Teammates(me, combat))
        {
            if (!mate.Creature.IsAlive) continue;
            sources.AddRange(mate.Creature.Powers);
            sources.AddRange(mate.Relics.Where(relic => !relic.IsMelted));
        }
        return sources;
    }

    /// <summary>
    /// A power's creature, or null for a canonical stand-in (WithOwnPowers: a power the card gives you that you don't have yet,
    /// which reads as yours). Reading Owner on a canonical model throws (AbstractModel.AssertMutable: issue #426).
    /// </summary>
    internal static Creature? OwnerOf(PowerModel power) => power.IsMutable ? power.Owner : null;

    /// <summary>The simulator's id of the teammate a source belongs to (their power or relic), or null for yours and enemies'.</summary>
    private static int? TeammateOf(AbstractModel src, Player me, ICombatState combat)
    {
        var owner = src switch
        {
            PowerModel power when OwnerOf(power) is { IsPlayer: true } creature => creature.Player,
            RelicModel relic => relic.Owner,
            _ => null,
        };
        if (owner == null || owner == me) return null;
        var teammateIndex = SimAdapter.Teammates(me, combat).IndexOf(owner);
        return teammateIndex < 0 ? null : Who.Teammate(teammateIndex);
    }

    /// <summary>
    /// One card's prediction, up to its simulations (started, not awaited): the same code for the tabs on screen and for the
    /// audit's prediction at resolution (PredictNow). record: keep its prediction for the audit and the play queue.
    /// </summary>
    private Prepared? Prepare(CardModel card, List<AbstractModel> sources, bool record)
    {
        CardPrediction prediction;
        try
        {
            prediction = CardPrediction.For(card, _me, CardPlays.Count(card));
        }
        catch (Exception ex)
        {
            if (_warned.Add(card.GetType().Name))
            {
                ModEntry.Log.Warn($"proc prediction failed for {card.GetType().Name}: {ex.Message}");
                Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, "play-prediction:" + card.GetType().Name);
            }
            return null;
        }

        if (record)
        {
            _predictions[card] = prediction;
            _predictionsFrame = Godot.Engine.GetProcessFrames();
            _lastPredictions[card] = prediction;
            if (_lastPredictions.Count > 300) _lastPredictions.Clear();
        }
        SimBatch? sim = null;
        try
        {
            sim = StartSim(card, prediction);
        }
        catch (Exception ex)
        {
            SimFailed(card, ex);
        }
        return new Prepared(prediction, WithOwnPowers(card, sources), sim);
    }

    /// <summary>
    /// The sources plus each power the card gives you that you don't have yet and that has a tab: it lands during the play and
    /// can fire on that same play (Pale Blue Dot played as your 5th card draws next turn at once). The power's canonical model
    /// stands in for it (its icon and name; no owner, so it reads as yours).
    /// </summary>
    private static List<AbstractModel> WithOwnPowers(CardModel card, List<AbstractModel> sources)
    {
        List<AbstractModel>? result = null;
        foreach (var applied in Diagnostics.CardCoverage.PowersApplied(card.GetType()))
        {
            if (!typeof(PowerModel).IsAssignableFrom(applied) || SimReaders.IsDebuffType(applied)) continue;
            // A temporary power lands as the stat it gives (SimAdapter.TemporaryStatOf: Cho Barbs' Thorns), whose tab it is.
            var type = SimAdapter.TemporaryStatTypeOf(applied) ?? applied;
            if (SimModels.Get(type.Name)?.Tab == null) continue;
            if (card.Owner?.Creature.Powers.Any(power => power.GetType() == type) != false) continue;
            if (ModelDb.GetById<PowerModel>(ModelDb.GetId(type)) is not { } canon) continue;
            (result ??= new List<AbstractModel>(sources)).Add(canon);
        }
        return result ?? sources;
    }

    /// <summary>A prepared card's tabs, once its simulations are done.</summary>
    private List<TabSpec> Finish(CardModel card, Prepared prepared)
    {
        var tabs = new Dictionary<string, TabSpec>();
        var lethal = false;
        var lethalAimed = false;
        string? lethalChance = null;
        try
        {
            lethal = prepared.Sim != null && FinishSim(prepared.Prediction, prepared.Sources, prepared.Sim, tabs, out lethalAimed, out lethalChance);
        }
        catch (Exception ex)
        {
            SimFailed(card, ex);
        }
        var list = tabs.Values.ToList();
        if (lethal) list.Add(new TabSpec("lethal", GameIcons.Skull(), Aimed: lethalAimed, NumberText: lethalChance));
        // Cards of yours this play brings back to your hand by their own hooks (decision #549: Make It So, Right Hand Hand, Whistling Arrows, read from their
        // code), from its simulation's log: plain, one per card class, where every outcome at some aim brings one back (the aim marker where not every aim
        // does), the returning card as the icon.
        if (prepared.Prediction.OutcomeByAim is { Count: > 0 } returnsByAim)
            foreach (var (returned, aimed) in CardTabs.Returned(returnsByAim.Values.ToArray()))
                if (_me.PlayerCombatState?.AllCards.FirstOrDefault(other => other.GetType().Name == returned) is { } returning)
                    list.Add(new TabSpec(SimKeys.ReturnedPrefix + returned, Icon: null, Card: returning, Aimed: aimed));
        // Free Attack, Free Skill, Free Power: the energy this play saves (or "?" when you couldn't know the cost); crossed when
        // the card already costs 0 or is X-cost, so playing it throws the free card away.
        foreach (var use in FreeCards.Uses(card, _me, _start?.State))
        {
            var numbers = _ctx.Settings.ProcNumbers;
            list.Add(new TabSpec(FreeCards.Prefix + use.Power.GetType().Name, GameIcons.Power(use.Power), Crossed: use.Wasted,
                Number: numbers ? use.Saved : null, Kind: TabAmount.EnergySaved, Amount: use.Saved ?? 0, NumberText: numbers && use.Hidden ? "?" : null));
        }
        return list;
    }

    /// <summary>
    /// The audit's prediction for a card as its play begins to resolve (decision #28): from the board right
    /// now, with nothing pending ahead of it, through the same code as the tabs, simulations run inline.
    /// Null when it can't be built (outside your turn, the card's prediction failed). With the forecast it was made on (the shown-tabs check's board).
    /// </summary>
    public (List<TabSpec> Tabs, CardPrediction Prediction, TurnEndModel Forecast)? PredictNow(CardModel card)
    {
        var self = this;
        var me = Sts2State.Me;
        var combat = Sts2State.Combat;
        if (me == null || combat == null) return null;
        using var answers = BoardReads.Open();
        if (TurnEndModel.ComputeLive() is not { } live) return null;
        var (savedMe, savedCs, savedTe, savedStart, savedFrame, savedStartFrame) = (self._me, self._cs, self._turnEnd, self._start, self._turnEndFrame, self._startFrame);
        self._me = me;
        self._cs = combat;
        self._indirect = self._ctx.Settings.ProcIndirect;
        self._turnEnd = live.Model;
        self._start = live.Start;
        self._turnEndFrame = self._startFrame = self._ctx.Decor.Frame;
        self._noCache = true;
        try
        {
            if (self.Prepare(card, Sources(me, combat), record: false) is not { } prepared) return null;
            if (prepared.Sim is { IsCompleted: false } batch) SimWait.All(batch.Jobs, ownBudget: true);
            var tabs = self.Finish(card, prepared);
            var picksBoard = (Me: me, Combat: combat, live.Model, live.Start);
            prepared.Prediction.AsPicked = (made, autoPlays) => self.FinishAsPicked(card, prepared, picksBoard, made, autoPlays, tabs);
            // Still running past its wait (decision #298): it goes on in the background, from the start state it was given, and the play check
            // reads it once it's done, with this board's objects and forecast, as any other.
            if (prepared.Prediction.SimPending && prepared.Sim is { } running && self._uncached.Remove(running))
            {
                var board = (Me: me, Combat: combat, live.Model, live.Start);
                prepared.Prediction.FinishLater = last =>
                {
                    // Never waited for on the game's thread (decision #677): it waited two seconds 600 frames after the play, a 2 s freeze after The
                    // Fool's and The Devil's plays (2026-12-08 dev review). Still running at the last ask, it's stopped and checked as pending; one
                    // stopped before it was over (cancelled: it never finishes) leaves nothing to finish later, and is checked as pending at once
                    // (decision #680), rather than at the last ask.
                    switch (running.Ask(last))
                    {
                        case SimBatch.LateAsk.Running: return null;
                        case SimBatch.LateAsk.Stopped:
                            prepared.Prediction.FinishLater = null;
                            return null;
                    }
                    var saved = (self._me, self._cs, self._turnEnd, self._start, self._turnEndFrame, self._startFrame);
                    (self._me, self._cs, self._turnEnd, self._start, self._turnEndFrame, self._startFrame) = (board.Me, board.Combat, board.Model, board.Start, self._ctx.Decor.Frame, self._ctx.Decor.Frame);
                    self._noCache = true;
                    try
                    {
                        prepared.Prediction.SimPending = false;
                        prepared.Prediction.FinishLater = null;
                        return WithFreeCardTabsOf(self.Finish(card, prepared), tabs);
                    }
                    finally
                    {
                        self._noCache = false;
                        (self._me, self._cs, self._turnEnd, self._start, self._turnEndFrame, self._startFrame) = saved;
                    }
                };
            }
            return (tabs, prepared.Prediction, live.Model);
        }
        finally
        {
            // Uncached: nothing reads these simulations again.
            self._uncached.ForEach(batch => batch.Cancel());
            self._uncached.Clear();
            self._noCache = false;
            (self._me, self._cs, self._turnEnd, self._start, self._turnEndFrame, self._startFrame) = (savedMe, savedCs, savedTe, savedStart, savedFrame, savedStartFrame);
        }
    }

    /// <summary>
    /// The play check's prediction made again as you picked inside the play (decision #438: CardPrediction.AsPicked) and as its auto-plays went (decision
    /// #738): each aim's simulation run again, inline, from its start state with the picks the game shows (<paramref name="made"/>) and the cards it shows
    /// auto-played (<paramref name="autoPlays"/>), and finished on the board the prediction was made on, into a copy of the prediction, its free-card tabs
    /// the ones <paramref name="asPlayed"/> had. Null where it had no simulation. Its searches still running past the frame's wait go on in the background
    /// (decision #880), as the play's own prediction's do (decision #298): the copy is pending, and its FinishLater reads them once they're over, never
    /// waiting for them (decision #677), on the same board.
    /// </summary>
    private (List<TabSpec> Tabs, CardPrediction Prediction)? FinishAsPicked(CardModel card, Prepared prepared,
        (Player Me, ICombatState Combat, TurnEndModel Model, TurnEndModel.ForecastStart Start) board, IReadOnlyList<IReadOnlyList<SimPickedCard>> made,
        IReadOnlyList<SimMadeAutoPlay> autoPlays, List<TabSpec> asPlayed)
    {
        if (prepared.Prediction.Sim is not { } inputs || inputs.PlayByTarget.Count == 0) return null;
        var start = inputs.Start.WithMadePicks(made).WithMadeAutoPlays(autoPlays);
        var name = card.GetType().Name;
        var batch = new SimBatch(inputs.PlayByTarget.Select(aimed => SimJob.Start(SimSearch.Of(start, aimed.Value), $"{name} (target {aimed.Key}, as picked)")).ToArray());
        var copy = prepared.Prediction.Copy();
        var held = prepared with { Prediction = copy, Sim = batch };
        var runsOn = false;
        try
        {
            var tabs = FinishOn(board, () => WithFreeCardTabsOf(Finish(card, held), asPlayed), wait: batch);
            if (copy.SimPending && !batch.IsCompleted)
            {
                runsOn = true;
                copy.FinishLater = last =>
                {
                    switch (batch.Ask(last))
                    {
                        case SimBatch.LateAsk.Running: return null;
                        case SimBatch.LateAsk.Stopped:
                            copy.FinishLater = null;
                            return null;
                    }
                    copy.SimPending = false;
                    copy.FinishLater = null;
                    return FinishOn(board, () => WithFreeCardTabsOf(Finish(card, held), asPlayed), wait: null);
                };
            }
            return (tabs, copy);
        }
        finally
        {
            if (!runsOn) batch.Cancel();
        }
    }

    /// <summary>
    /// <paramref name="finish"/> run on <paramref name="board"/>, the board a prediction was made on (its player, fight, forecast and start), uncached, after
    /// the frame's wait for <paramref name="wait"/>'s searches where given; this instance's own board put back after.
    /// </summary>
    private List<TabSpec> FinishOn((Player Me, ICombatState Combat, TurnEndModel Model, TurnEndModel.ForecastStart Start) board, Func<List<TabSpec>> finish, SimBatch? wait)
    {
        var saved = (_me, _cs, _turnEnd, _start, _turnEndFrame, _startFrame, _noCache);
        (_me, _cs, _turnEnd, _start, _turnEndFrame, _startFrame) = (board.Me, board.Combat, board.Model, board.Start, _ctx.Decor.Frame, _ctx.Decor.Frame);
        _noCache = true;
        try
        {
            if (wait != null) SimWait.All(wait.Jobs, ownBudget: true);
            return finish();
        }
        finally
        {
            (_me, _cs, _turnEnd, _start, _turnEndFrame, _startFrame, _noCache) = saved;
        }
    }

    /// <summary>
    /// <paramref name="finished"/> with the free-card tabs of <paramref name="asMade"/>: they read your powers as they stand (FreeCards.Uses), which a
    /// play has spent by the time its prediction is finished later; the ones made with the prediction are what it showed (decisions #438, #583).
    /// </summary>
    private static List<TabSpec> WithFreeCardTabsOf(List<TabSpec> finished, IReadOnlyList<TabSpec> asMade)
    {
        finished.RemoveAll(tab => tab.Key.StartsWith(FreeCards.Prefix, StringComparison.Ordinal));
        finished.AddRange(asMade.Where(tab => tab.Key.StartsWith(FreeCards.Prefix, StringComparison.Ordinal)));
        return finished;
    }

    /// <summary>
    /// The shown-tabs check's other side (decision #583): the tabs <paramref name="card"/> showed on its last frame in hand (<paramref name="shownTabs"/>,
    /// from <paramref name="shown"/>), as that frame would have shown them once its searches were over: its searches kept running past the board's
    /// change (SimJob.Pinned) and its prediction finished into a copy, on that frame's forecast, or the play's own (<paramref name="forecastNow"/>) where
    /// that frame had none yet and the board is the same (its key). The finisher answers null while a search runs, and never waits; called with true (the
    /// last ask) it stops a search still running (decision #677); a search stopped before it was over, by that or before, gives a copy still pending with no tabs, at once (decision #680). Null when that frame's prediction isn't <paramref name="shown"/>, it had no searches, a search of its was stopped before the play began,
    /// or its board isn't the play's.
    /// </summary>
    internal Func<bool, (List<TabSpec> Tabs, CardPrediction Prediction)?>? FinishShownLater(CardModel card, CardPrediction shown, IReadOnlyList<TabSpec> shownTabs,
        TurnEndModel forecastNow)
    {
        if (!_lastShown.TryGetValue(card, out var entry) || !ReferenceEquals(entry.Prepared.Prediction, shown) || entry.Prepared.Sim is not { } batch
            || entry.Start is not { } start || start.StateKey != forecastNow.StateKey || batch.Jobs.Any(job => job.Cancelled && !job.Ready.IsCompleted))
            return null;
        var me = Sts2State.Me;
        var combat = Sts2State.Combat;
        if (me == null || combat == null) return null;
        foreach (var job in batch.Jobs) job.Pinned = true;
        var forecast = entry.Forecast ?? forecastNow;
        var self = this;
        return last =>
        {
            // Never waited for on the game's thread (decision #677); still running at the last ask, it's stopped and the check not finished.
            switch (batch.Ask(last))
            {
                case SimBatch.LateAsk.Running: return null;
                case SimBatch.LateAsk.Stopped:
                    // Stopped before it was over (decision #680): never finished, said at once (its prediction still pending, no tabs).
                    var stopped = shown.Copy();
                    stopped.SimPending = true;
                    return (new List<TabSpec>(), stopped);
            }
            foreach (var job in batch.Jobs) job.Pinned = false;
            var saved = (self._me, self._cs, self._turnEnd, self._start, self._turnEndFrame, self._startFrame);
            (self._me, self._cs, self._turnEnd, self._start, self._turnEndFrame, self._startFrame) = (me, combat, forecast, start, self._ctx.Decor.Frame, self._ctx.Decor.Frame);
            self._noCache = true;
            try
            {
                var copy = shown.Copy();
                copy.SimPending = false;
                return (WithFreeCardTabsOf(self.Finish(card, entry.Prepared with { Prediction = copy }), shownTabs), copy);
            }
            finally
            {
                self._noCache = false;
                (self._me, self._cs, self._turnEnd, self._start, self._turnEndFrame, self._startFrame) = saved;
            }
        };
    }

    private void SimFailed(CardModel card, Exception ex)
    {
        if (!_warned.Add("sim:" + card.GetType().Name)) return;
        ModEntry.Log.Warn($"outcome simulation failed for {card.GetType().Name}: {ex.Message}");
        Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, "sim:" + card.GetType().Name);
    }


    // ------------------------------------------------------------------ outcome simulation

    // Simulations for this game state, per card and target (the state rarely changes between frames).
    private long _simKey;

    // Card simulations run in parallel on worker threads (the simulator is plain C#, no game types): the frame reads the game and
    // builds every card's inputs, starts all their simulations at once, and waits for them a few milliseconds at most (SimWait).
    // Results are cached until the state changes. One simulation's memory is bounded (SimWork.MaxHeldStates, shared: decision #107)
    // and its work counted by SimPerformanceTests.
    private readonly Dictionary<string, SimBatch> _simCache = new();
    /// <summary>Simulations made without the cache (the play audit's), cancelled once read.</summary>
    private readonly List<SimBatch> _uncached = new();

    /// <summary>Runs the outcome simulator for this card (once per possible target for single-target cards) against "end your turn now".</summary>
    private SimBatch? StartSim(CardModel card, CardPrediction prediction)
    {
        var forecast = Start();
        if (forecast == null) return null;

        // A card aimed at any enemy, or at any teammate (AnyAlly: one simulation per living teammate, Who.Teammate),
        // is simulated once per target; a tab that needs some aim shows when one target gives it.
        var targets = card.TargetType switch
        {
            TargetType.AnyEnemy => forecast.Ids.Where(entry => entry.Key.IsAlive && BoardReads.Hittable(entry.Key)).Select(entry => entry.Value).ToList(),
            TargetType.AnyAlly => Enumerable.Range(0, forecast.Teammates.Count).Select(Who.Teammate).ToList(),
            _ => new List<int> { Who.None },
        };
        if (targets.Count == 0) targets.Add(Who.None); // aimed at an enemy with none to aim at: at no one

        var stateKey = forecast.StateKey;
        if (!_noCache && stateKey != _simKey)
        {
            _simKey = stateKey;
            foreach (var old in _simCache.Values) old.Cancel(); // the board changed: their explorations stop
            _simCache.Clear();
        }
        // The card's own numbers too: upgrading it in hand (Blessing of the Forge, Armaments) or a value that grows (Claw)
        // changes its play without changing the board.
        var cacheKey = $"{card.GetHashCode()}|{prediction.Plays}|{prediction.Energy}|{BoardCountsKey(card)}|{CardNumbers(card)}";
        // The plays are built here (they read the game); only the simulation runs off the main thread.
        var inputs = new SimInputs
        {
            Start = forecast.State, StartKey = forecast.StateKey, Ids = forecast.Ids, Allies = forecast.Teammates.Select(player => player.Creature).ToList(),
            FullStart = ReferenceEquals(forecast.FullState, forecast.State) ? null : forecast.FullState,
        };
        foreach (var target in targets) inputs.PlayByTarget[target] = SimAdapter.Play(card, _me, _cs, forecast.Ids, target, plays: prediction.Plays);
        prediction.Sim = inputs;
        if (_noCache || !_simCache.TryGetValue(cacheKey, out var task))
        {
            var start = forecast.State;
            var name = card.GetType().Name;
            task = new SimBatch(targets.Select(target => SimJob.Start(SimSearch.Of(start, inputs.PlayByTarget[target]), $"{name} (target {target})")).ToArray());
            if (!_noCache) _simCache[cacheKey] = task;
            else _uncached.Add(task);
        }
        return task;
    }

    /// <summary>
    /// What the card's program gives on the board that the board's key may not show (its draws, hits, block gains, made cards: BoardCounts),
    /// for the simulation cache: a play built differently is simulated again.
    /// </summary>
    private static string BoardCountsKey(CardModel card)
    {
        try
        {
            var hand = Sts2State.Hand(card.Owner).Count;
            return $"{Procs.Programs.BoardCounts.CardsDrawn(card, hand)}|{Procs.Programs.BoardCounts.HitsPerPlay(card, card.CombatState!, target: null)}|"
                   + $"{Procs.Programs.BoardCounts.BlockGainCount(card)}|{Procs.Programs.MadeCards.Summary(card).Made}";
        }
        catch
        {
            return "?";
        }
    }

    /// <summary>CardNumbers as a hash, for the key worked out every frame: the same numbers, no string built.</summary>
    private static void AddCardNumbers(ref HashCode hashCode, CardModel card)
    {
        try
        {
            hashCode.Add(card.CurrentUpgradeLevel);
            hashCode.Add(card.Enchantment?.GetType());
            hashCode.Add(card.Enchantment?.Amount);
            foreach (var entry in card.DynamicVars) { hashCode.Add(entry.Key); hashCode.Add(entry.Value.BaseValue); }
        }
        catch
        {
            hashCode.Add(-1);
        }
    }

    /// <summary>The card's upgrade level, enchantment and every dynamic value, for the simulation cache.</summary>
    private static string CardNumbers(CardModel card)
    {
        try
        {
            var text = new System.Text.StringBuilder();
            text.Append(card.CurrentUpgradeLevel).Append('|').Append(card.Enchantment?.GetType().Name).Append(card.Enchantment?.Amount);
            foreach (var entry in card.DynamicVars) text.Append('|').Append(entry.Key).Append('=').Append(entry.Value.BaseValue);
            return text.ToString();
        }
        catch
        {
            return "?";
        }
    }

    /// <summary>
    /// The chance tab of a card that acts on what it draws (decision #119): the chance in the middle ("40%", with a ? when its search
    /// stopped at a cap or met something not modelled), and for Pillage and Scrape the most likely number above the chance (Attacks drawn,
    /// cards drawn that cost 0; a tie goes to the higher). From the first aim's outcomes: what a draw gives doesn't depend on the aim.
    /// </summary>
    private static void DrawnTab(CardPrediction prediction, SimOutcome[] outcomes, Dictionary<string, TabSpec> tabs)
    {
        if (outcomes.Length == 0 || SimAdapter.DrawnCardReaderOf(prediction.Card.GetType()) is not { } reader) return;
        if (DrawnChance.Distribution(outcomes[0]) is not { } distribution) return;
        // A pick of yours deciding what it draws (decision #446): its shares aren't a chance, so the tab carries `?` and no chance is checked.
        var pickDecides = DrawnChance.PickDecides(outcomes[0]);
        prediction.Drawn = pickDecides ? null : distribution;
        var unsure = outcomes[0].Truncated || outcomes[0].AnyUnmodelled || pickDecides;
        string Pct(double share) => new SimChance(share, share, share > 0).Text() + (unsure ? "?" : "");
        if (!reader.Counts)
        {
            tabs["drawn"] = new TabSpec("drawn", Icon: null, Text: Pct(DrawnChance.ChanceOfAny(distribution)));
            return;
        }
        var (tally, chance) = DrawnChance.MostLikely(distribution);
        tabs["drawn"] = new TabSpec("drawn", Icon: null, Text: Pct(chance), NumberText: tally.ToString());
    }

    /// <summary>
    /// Reads a card's simulations into its tabs; returns whether it's lethal (some aim makes an enemy surely more likely to die
    /// before it acts than ending the turn now does: decision #87), in <paramref name="lethalAimed"/> whether only some aims are,
    /// and in <paramref name="lethalChance"/> the chance ("40%", "40–55%" while exploring; null when certain).
    /// </summary>
    private bool FinishSim(CardPrediction prediction, List<AbstractModel> sources, SimBatch task, Dictionary<string, TabSpec> tabs, out bool lethalAimed,
        out string? lethalChance)
    {
        lethalAimed = false;
        lethalChance = null;
        var forecast = TurnEnd();
        // The forecast it compares with still on its way: its simulation tabs are as pending as with its own search running (decision #583: the
        // shown-tabs check took tabs drawn on such a frame for finished ones).
        if (forecast == null)
        {
            prediction.SimPending = true;
            return false;
        }
        if (!task.IsCompleted)
        {
            prediction.SimPending = true;
            return false;
        }
        // Rethrown with the worker's stack kept (`throw fault` replaced it with this line: a dev review's two reports said only "FinishSim, line 620").
        if (task.Fault is { } fault) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(fault).Throw();
        var outcomes = task.Latest;
        _cardTabs.Clear();
        _cardTabs.Indirect = _indirect;
        _cardTabs.Chances = _ctx.Settings.Chances;
        _cardTabs.ProcNumbers = _ctx.Settings.ProcNumbers;
        _tabSources.Clear();
        _tabSourceModels.Clear();
        var baseline = forecast.Outcome;
        if (outcomes.Any(outcome => outcome.Truncated || outcome.Branches.Count > 1)) prediction.RandomOutcome = true;
        prediction.SimIncomplete = outcomes.Any(outcome => outcome.Truncated);
        prediction.Unmodelled = outcomes.SelectMany(outcome => outcome.UnmodelledReasons).Distinct().ToList();
        prediction.BoardCountsUsed = outcomes.Any(outcome => outcome.Branches.Any(branch => branch.BoardCountUsed != null))
            ? outcomes.SelectMany(outcome => outcome.BoardCountsUsed).Distinct().ToList() : Array.Empty<string>();
        if (!_noCache) Diagnostics.DamageFormulaAudit.Check(prediction.Card, prediction, forecast.Ids, outcomes);
        DrawnTab(prediction, outcomes, tabs);

        // ---- the play log: each source whose model fired during the play
        // A source's owner in the simulation: an enemy's id for its powers, a teammate's for theirs; null for yours (or an enemy no
        // longer in the fight).
        bool SimOwner(AbstractModel src, out int? owner)
        {
            owner = TeammateOf(src, _me, _cs);
            if (src is not PowerModel power || OwnerOf(power) is not { IsEnemy: true } enemyOwner) return true;
            if (!forecast.Ids.TryGetValue(enemyOwner, out var eid)) return false;
            owner = eid;
            return true;
        }
        // The sources (CardTabs: the play log's tabs in this order, then the rules judged on how the turn ends, enemies' powers first, then
        // relics, then players' powers), each with its owner in the simulation.
        foreach (var src in sources)
        {
            if (!SimOwner(src, out var ownerId)) continue;
            var pass = src is PowerModel power && OwnerOf(power) is { IsEnemy: true } ? 0 : src is RelicModel ? 1 : 2;
            _tabSources.Add(new TabSource(src.GetType().Name, SimReaders.ModelName(src), ownerId, pass,
                Shows: Menu.SettingsCatalog.ShowsOf(src.GetType().Name)));
            _tabSourceModels.TryAdd(src.GetType().Name, src);
        }
        _cardTabs.Add(_tabSources, prediction.Sim!.Start, baseline, outcomes);
        foreach (var (key, tab) in _cardTabs.Tabs)
        {
            var src = _tabSourceModels[CardTabs.SourceClassOf(key)];
            tabs[key] = new TabSpec(key, IconOf(src), tab.Crossed, tab.Number, CountsOf(tab.Counted), tab.Amount, tab.AuditMin, tab.AuditMax, NumberText: tab.Chance, Aimed: tab.Aimed);
        }
        // What indirect procs do while the Indirect procs setting hides their tabs: never shown, held by the play check (decision #639).
        foreach (var (key, tab) in _cardTabs.AuditOnly)
            tabs[key] = new TabSpec(key, IconOf(_tabSourceModels[CardTabs.SourceClassOf(key)]), tab.Crossed, Kind: CountsOf(tab.Counted), Amount: tab.Amount,
                AuditMin: tab.AuditMin, AuditMax: tab.AuditMax, AuditOnly: true);

        // What the audits hold the play to, per aim (decisions #87, #95): the tabbed sources it sets off in every outcome and in
        // some, and each enemy's chance of dying before it acts.
        if (prediction.Sim?.PlayByTarget.Keys.ToList() is { } aims && aims.Count == outcomes.Length)
        {
            IReadOnlyDictionary<int, IReadOnlyCollection<Type>> By(Func<(bool[] Every, bool[] Any), bool[]> at) =>
                aims.Select((aim, index) => (aim, index)).ToDictionary(aimed => aimed.aim, aimed => (IReadOnlyCollection<Type>)_cardTabs.FiresBy
                    .Where(fired => at(fired.Value)[aimed.index]).Select(fired => _tabSourceModels[fired.Key].GetType()).Distinct().ToList());
            prediction.FiresEveryByAim = By(fired => fired.Every);
            prediction.FiresAnyByAim = By(fired => fired.Any);
            prediction.AfterThePlayByAim = _cardTabs.AfterThePlay.Count == 0 ? null
                : aims.Select((aim, index) => (aim, index)).ToDictionary(aimed => aimed.aim, aimed => (IReadOnlyCollection<Type>)_cardTabs.AfterThePlay
                    .Where(after => after.Value[aimed.index]).Select(after => _tabSourceModels[after.Key].GetType()).Distinct().ToList());
            prediction.FlashUnknown = _cardTabs.FlashUnknown.Count == 0 ? Array.Empty<string>() : _cardTabs.FlashUnknown.ToList();
            var enemies = forecast.Ids.Values.Distinct().ToList();
            prediction.DeathByAim = aims.Select((aim, index) => (aim, index)).ToDictionary(aimed => aimed.aim,
                aimed => (IReadOnlyDictionary<int, SimChance>)enemies.ToDictionary(id => id, id => outcomes[aimed.index].DeadChanceRange(id)));
            prediction.OutcomeByAim = aims.Select((aim, index) => (aim, index)).ToDictionary(aimed => aimed.aim, aimed => outcomes[aimed.index]);

        }


        // Lethal (decision #87): the card raises an enemy's chance of dying before it acts, for sure: its explored deaths (Low)
        // beat everything ending the turn now could give (High). Certain kills always count; a chance only with chances on.
        var chances = _ctx.Settings.ShowDeathChance;
        SimChance? Lethal(SimOutcome outcome)
        {
            SimChance? best = null;
            foreach (var id in forecast.Ids.Values)
            {
                var chance = outcome.DeadChanceRange(id);
                if (!(chance.Certain || chances) || chance.Low <= 0 || chance.Low <= baseline.DeadChanceRange(id).High) continue;
                if (best == null || chance.Low > best.Value.Low) best = chance;
            }
            return best;
        }
        var perAim = outcomes.Select(Lethal).ToList();
        if (perAim.All(chance => chance == null)) return false;
        var top = perAim.Where(chance => chance != null).Select(chance => chance!.Value).OrderByDescending(chance => chance.Low).First();
        lethalChance = top.Certain ? null : top.ShortText();
        // Aimed: some aim doesn't give it (or not as surely as the best one).
        lethalAimed = outcomes.Length > 1 && perAim.Any(chance => chance == null || chance.Value.Low < top.Low);
        return true;
    }

    private static Godot.Texture2D? IconOf(AbstractModel src) => src switch
    {
        RelicModel relic => GameIcons.Relic(relic),
        PowerModel power => GameIcons.Power(power),
        _ => null,
    };

    /// <summary>What a proc tab's amount counts, for the play check.</summary>
    private static TabAmount? CountsOf(TabKind? counted) => counted switch
    {
        TabKind.Block => TabAmount.Block, TabKind.Damage => TabAmount.Damage, TabKind.Summon => TabAmount.Summon,
        TabKind.Draw => TabAmount.CardsDrawn, TabKind.Energy => TabAmount.EnergyGained, // decision #132
        TabKind.CardsMade => TabAmount.CardsMade, // decision #161
        _ => null,
    };

    /// <summary>
    /// A tab shown because of some targets but not all of them (decision #55): the card is aimed at several enemies or teammates
    /// (one simulation each) and at least one of them doesn't give it. It gets the aim marker.
    /// </summary>


    /// <summary>PredictNow is running: the simulation cache (keyed to this frame's state) is left alone.</summary>
    private bool _noCache;

    private TurnEndModel? _turnEnd;
    private TurnEndModel.ForecastStart? _start;
    private long _turnEndFrame = -1;
    private long _startFrame = -1;

    /// <summary>The Incoming Damage simulation for this frame (computed once, shared by every card): its result, waited for.</summary>
    private TurnEndModel? TurnEnd()
    {
        if (_turnEndFrame != _ctx.Decor.Frame)
        {
            _turnEnd = TurnEndModel.Compute();
            _turnEndFrame = _ctx.Decor.Frame;
        }
        return _turnEnd;
    }

    /// <summary>The forecast's start for this frame (decision #166): the board the card searches start from, not waited for.</summary>
    private TurnEndModel.ForecastStart? Start()
    {
        if (_startFrame != _ctx.Decor.Frame)
        {
            _start = TurnEndModel.Begin();
            _startFrame = _ctx.Decor.Frame;
        }
        return _start;
    }
}
