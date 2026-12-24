using MegaCrit.Sts2.Core.Entities.Actions;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Sim;
using Sts2Mods.Core.Game;
using Sts2Mods.Core.Ui;
using SkipReason = SpireQoL.Telemetry.SkipReason;

namespace SpireQoL.Diagnostics;

/// <summary>
/// ProcAudit, part: the potion check (decision #313). A potion of yours drunk or thrown is one UsePotionAction in the game's action queue: as it
/// starts, its use is built from the board then (SimAdapter.Potion, from the same code as its preview), and when it finishes the state it left is
/// compared with the simulator's outcomes of that use, as a card play's state after the play is (StateDifferences): only a state no branch gives is
/// reported (`potion`). A skip has a counted reason: the use's search stopped at a cap, a branch it doesn't model (decision #92), the turn ended,
/// a potion that isn't drunk by a choice of yours, a state that couldn't be read.
/// </summary>
public sealed partial class ProcAudit
{
    private sealed class PotionRecord
    {
        public required string Name { get; init; }
        public SimState? Start { get; set; }
        public IReadOnlyDictionary<Creature, int>? Ids { get; set; }
        public SimPlay? Play { get; set; }
        public SimState? After { get; set; }
        public IReadOnlyDictionary<Creature, int>? AfterIds { get; set; }
        /// <summary>Why it isn't checked (counted), or null.</summary>
        public SkipReason? Skipped { get; set; }
        /// <summary>
        /// Another action that started while the potion waited for your choice (a teammate's play, in multiplayer: Colorless Potion's pick), or null:
        /// its effects are in the state the potion left, so differences are logged, not reported, as a play's are (ProcAudit.Report). Set only where
        /// what it did couldn't be taken back out of that state (decision #741: Gap), with why.
        /// </summary>
        public string? RanDuringPause { get; set; }
        /// <summary>Another action that ran during your choice, and the board around it (decision #741).</summary>
        public ChoiceGap Gap { get; } = new();
        /// <summary>The cards each choice inside the use took, in order (CardSelectCmd.LogChoice: decision #438): its outcomes are the use as you picked.</summary>
        public List<List<CardModel>> Picks { get; } = new();
        /// <summary>The encounter it was used in, for its report: the search it waits for may end once the fight is left.</summary>
        public string Encounter { get; set; } = "";
    }

    /// <summary>The potions whose use as you picked is being searched on a worker (decision #901), with the frames waited: checked once it's over (CheckHeld).</summary>
    private readonly List<(PotionRecord Record, SimBatch Search, int Frames)> _potionsSearched = new();

    /// <summary>Another action starting: noted on each potion of yours waiting for your choice.</summary>
    private void PotionPausedFor(GameAction action)
    {
        foreach (var (potion, record) in _potions)
            if (!ReferenceEquals(potion, action) && potion.State == GameActionState.GatheringPlayerChoice) OtherActionStarting(record.Gap, action, full: false);
    }

    private readonly Dictionary<GameAction, PotionRecord> _potions = new(ReferenceEqualityComparer.Instance);

    /// <summary>A potion of yours starting (UsePotionAction): its use built from the board now, through the same code as its preview.</summary>
    private void PotionStarting(UsePotionAction action)
    {
        // Resumed after a choice inside it: the board another action left meanwhile (decision #741).
        if (_potions.TryGetValue(action, out var resumed))
        {
            Resumed(resumed.Gap, full: false);
            return;
        }
        var me = action.Player;
        var combat = Sts2State.Combat;
        var potion = me.GetPotionAtSlotIndex((int)action.PotionIndex);
        if (potion == null || combat == null) return;
        var record = new PotionRecord { Name = potion.GetType().Name };
        try
        {
            if (!SimAdapter.Usable(potion)) record.Skipped = SkipReason.PotionActsOnItsOwn;
            else if (!SimModels.Loaded) record.Skipped = SkipReason.ModelsNotRead;
            else
            {
                var target = action.TargetId is { } targetId ? combat.Creatures.FirstOrDefault(creature => creature.CombatId == targetId)
                    : potion.TargetType.IsSingleTarget() ? me.Creature : null;
                // Its start as its preview's: with the pile's plays built for a use that auto-plays your draw pile's top (decision #338).
                var aimedAtYou = target == me.Creature;
                record.Start = SimAdapter.Build(me, combat, out var ids, pileAutoPlays: aimedAtYou && SimAdapter.PlaysFromDrawPile(potion, Who.You));
                record.Ids = ids;
                record.Play = SimAdapter.Potion(potion, me, combat, ids, SimAdapter.AimOf(target, me, combat, ids));
            }
        }
        catch (Exception ex)
        {
            ModEntry.Log.Warn($"[audit] couldn't read a potion's use: {ex.Message}");
            record.Skipped = SkipReason.PotionUseUnread;
        }
        _potions[action] = record;
        action.AfterFinished += OnPotionFinished;
        action.BeforeCancelled += OnPotionCancelled;
    }

    private void OnPotionCancelled(GameAction action)
    {
        using var timing = OverlayHost.TimeHook("proc-audit");
        action.AfterFinished -= OnPotionFinished;
        action.BeforeCancelled -= OnPotionCancelled;
        _potions.Remove(action);
    }

    /// <summary>The potion's action is over: the state it left, read now (nothing else has run), then checked.</summary>
    private void OnPotionFinished(GameAction action)
    {
        using var timing = OverlayHost.TimeHook("proc-audit");
        try
        {
            action.AfterFinished -= OnPotionFinished;
            action.BeforeCancelled -= OnPotionCancelled;
            if (!_potions.Remove(action, out var record)) return;
            var me = Sts2State.Me;
            var combat = Sts2State.Combat;
            if (record.Skipped == null && (me == null || combat == null)) record.Skipped = SkipReason.FightEnded;
            else if (record.Skipped == null && !CombatManager.Instance.IsOverOrEnding && combat!.CurrentSide != CombatSide.Player) record.Skipped = SkipReason.TurnEnded;
            else if (record.Skipped == null)
            {
                record.After = SimAdapter.Build(me!, combat!, out var afterIds);
                record.AfterIds = afterIds;
            }
            // Another action ran during your choice: what it did taken back out of the state the potion left, where it can be (decision #741). What the
            // potion did after your choice is the fight's log from there: nothing else runs while it does.
            if (record.Gap.Ran is { } ran)
            {
                string? why = "the state it left wasn't read";
                if (record.After != null && record.AfterIds != null && me != null && _history != null)
                {
                    var hist = _history.Entries.ToList();
                    why = TakeBack(record.Gap, me, record.After, record.AfterIds, hist.Skip(Math.Max(0, record.Gap.ResumedAt)), out var taken);
                    if (why == null) record.After = taken;
                }
                record.RanDuringPause = why == null ? null : $"{ran}; not taken back: {why}";
                if (why == null) ModEntry.Log.Detail($"[audit] [potion] {record.Name}: another action ran during your choice ({ran}): what it did is taken back out of the state the potion left");
            }
            record.Encounter = combat?.Encounter?.GetType().Name ?? "";
            // The fight's state went back (decision #852): the board the use started from isn't the restored fight's.
            if (record.Skipped == null && FightRestore.WentBack) record.Skipped = FightRestore.Reason;
            if (record.Skipped == null && (record.Start == null || record.Play == null || record.Ids == null || record.After == null || record.AfterIds == null))
                record.Skipped = SkipReason.NotCaptured;
            if (record.Skipped != null)
            {
                CheckPotion(record, searched: null);
                return;
            }
            // As you picked inside it (decision #438): a pick follows only the options the cards the game shows match. On a worker (decision #901), never
            // inside the game's callback: checked on a frame after it's over.
            var use = SimSearch.PlayOnly(record.Start!.WithMadePicks(PickedCards(record.Picks, record.Ids)), record.Play!);
            _potionsSearched.Add((record, new SimBatch(new[] { SimJob.Start(use, $"{record.Name} (potion check)") }), 0));
        }
        catch (Exception ex)
        {
            PotionCheckFailed(ex);
        }
    }

    private static void PotionCheckFailed(Exception ex)
    {
        ModEntry.Log.Warn($"[audit] couldn't check a potion: {ex.Message}");
        Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, "audit-potion");
    }

    /// <summary>A potion's check once its use's search is over, or stopped before it was (counted as pending).</summary>
    private static void FinishPotion(PotionRecord record, SimJob search)
    {
        try
        {
            CheckPotion(record, CheckSearches.OutcomeOf(search));
        }
        catch (Exception ex)
        {
            PotionCheckFailed(ex);
        }
    }

    /// <summary>
    /// The state the potion left against its simulated use's outcomes (<paramref name="searched"/>; the closest branch), each difference one issue.
    /// </summary>
    private static void CheckPotion(PotionRecord record, SimOutcome? searched)
    {
        var issues = new List<string>();
        var branches = searched?.Branches;
        var skipped = record.Skipped;
        if (skipped == null)
        {
            if (searched == null) skipped = SkipReason.SimulationPending;
            else if (searched.Truncated || branches!.Count == 0) skipped = SkipReason.SearchStoppedAtCap;
            else if (branches.FirstOrDefault(branch => branch.Unmodelled != null) is { } unknown) skipped = Unmodelled(unknown.Unmodelled!);
        }
        if (skipped != null)
        {
            ModEntry.Log.Detail($"[audit] [potion] {record.Name}: outcome not checked ({skipped})");
            Telemetry.Audits.Skipped(Telemetry.Audits.Potion, skipped, record.Name);
            return;
        }
        var best = branches!.Select(branch => StateDifferences(branch, record.After!, record.Ids!, record.AfterIds!, record.Start!.You, drawn: null, "after potion"))
            .OrderBy(differences => differences.Count).First();
        var note = branches!.Count > 1 ? $" (closest of {branches.Count} branches)" : "";
        issues.AddRange(best.Select(difference => difference + note));
        // Each creature's powers against the simulation's range over the use's outcomes (decision #482), as a play's are.
        issues.AddRange(PowerRangeDifferences(branches!, record.Start!, record.After!, record.Ids!, record.AfterIds!, "after potion"));
        if (issues.Count > 0 && record.RanDuringPause != null)
        {
            ModEntry.Log.Detail($"[audit] [potion] {record.Name}: outcome not checked (another action ran during your choice: {record.RanDuringPause}: {string.Join("; ", issues)})");
            Telemetry.Audits.Skipped(Telemetry.Audits.Potion, SkipReason.AnotherActionDuringChoice, record.Name);
            return;
        }
        ModEntry.Log.Detail($"[audit] [potion] {record.Name}: outcome {(issues.Count == 0 ? "matched" : string.Join("; ", issues))}");
        Telemetry.Audits.Done(Telemetry.Audits.Potion, issues.Count == 0, issues.Count == 0 ? record.Name : issues[0].Split(':')[0]);
        if (issues.Count == 0) return;
        var kind = issues[0].Split(':')[0];
        var extra = new Dictionary<string, string>
        {
            ["sim_state"] = record.Start!.ToJson(), ["sim_state_after"] = record.After!.ToJson(),
            ["potion_use"] = string.Join("\n", record.Play!.Body.Select(simAction => simAction.ToString())),
        };
        var tags = new Dictionary<string, string> { ["potion"] = record.Name, ["check"] = kind, ["encounter"] = record.Encounter };
        Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("potion", $"Potion outcome: {issues[0]} (drank {record.Name})", new[] { "potion-outcome", record.Name, kind },
            $"Drank {record.Name}.\nIssues: {string.Join("; ", issues)}", extra, tags);
    }
}
