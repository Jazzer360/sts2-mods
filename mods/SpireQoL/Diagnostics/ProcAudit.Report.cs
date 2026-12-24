using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Entities.Players;
using SpireQoL.Sim;
using Sts2Mods.Core.Game;
using SkipReason = SpireQoL.Telemetry.SkipReason;

namespace SpireQoL.Diagnostics;

/// <summary>ProcAudit, part: A play's issues as a log line and an error report, and the combat summary.</summary>
public sealed partial class ProcAudit
{
    private void Report(Window window, Player me, List<CombatHistoryEntry> hist)
    {
        try
        {
            var entries = window.Indices.Select(index => hist[index]).ToList();
            var flashed = window.Flashes.Select(flash => flash.Model).ToList();
            var issues = Compare(window, me, entries, flashed, out var model);
            ShuffleIssues(window, me, entries, flashed, issues, model);
            DrawnIssues(window, me, entries, issues, model);
            // The before/after snapshot checks: they see everything between the play's start and its end.
            var snapshot = new List<string>();
            AfterPlayIssues(window, entries, snapshot, model);
            LethalIssues(window, entries, snapshot, model);
            PreviewIssues(window, entries, snapshot, model);
            PowerChangeIssues(window, me, entries, flashed, snapshot, model);
            EverythingIssues(window, me, entries, flashed, snapshot, model);
            if (window.RanDuringPause != null)
            {
                // Another action ran inside this play (during your choice): its effects are in the snapshots too.
                // The history checks above still ran; these are logged, and counted in the combat summary.
                _interleaved++;
                foreach (var issue in snapshot) model.Skip("", SkipReason.AnotherActionDuringChoice, $"{window.RanDuringPause}: {issue}");
            }
            else issues.AddRange(snapshot);
            if (issues.Count > 0 && window.Target is { IsPlayer: true } ally && ally != me.Creature
                && CardCoverage.TeammateTargetUnmodelled(window.Chosen ?? window.Card))
            {
                // Aimed at a teammate (Ignition's Plasma goes to their orbs): the simulator applies the card to you.
                model.Skip("", SkipReason.AimedAtTeammate, string.Join("; ", issues));
                issues.Clear();
            }
            if (window.StaleBecause != null && issues.Count > 0)
            {
                // Played before the previous card finished: its tabs didn't see that card's effects.
                model.Skip("", SkipReason.StaleTabs, $"{window.StaleBecause} finished first ({string.Join("; ", issues)})");
                issues.Clear();
            }
            if (window.Prediction?.SimPending == true)
            {
                // Its simulation was still running when the frame stopped waiting: every tab the simulator gives may be missing (every
                // proc tab can come from a model's log, its block and damage too: SimDependent, as for a capped search below), so none
                // of those checks can be held to it. Counted as not checked (decision #92).
                var simOnly = issues.Where(SimDependent).ToList();
                foreach (var issue in simOnly) model.Skip("", SkipReason.SimulationPending, issue);
                issues.RemoveAll(simOnly.Contains);
            }
            if (window.PicksUnread != null)
            {
                // A pick of yours among its branches whose prediction couldn't be made again as you picked (decision #438): its tabs are every way of
                // picking, so a proc only some way sets off can't be held to yours. Counted, not reported (decision #92).
                var picked = issues.Where(SimDependent).ToList();
                foreach (var issue in picked) model.Skip("", window.PicksUnread, issue);
                if (picked.Count == 0) model.Skip("tabs", window.PicksUnread);
                issues.RemoveAll(picked.Contains);
            }
            if (window.Prediction is { Sim: null, SimPending: false } && issues.Any(SimDependent))
            {
                // The card's simulation couldn't be built (it threw: reported as a crash on its own): every tab the simulator gives
                // is missing, so those checks would only repeat that crash. Counted, not reported (decision #92).
                var fromSim = issues.Where(SimDependent).ToList();
                foreach (var issue in fromSim) model.Skip("", SkipReason.NoSimulation, issue);
                issues.RemoveAll(fromSim.Contains);
            }
            if (window.Prediction is { } prediction && (prediction.SimIncomplete || prediction.Unmodelled.Count > 0))
            {
                // Its tabs came from simulations stopped at the memory cap, or not modelled (decisions #107, #92): what's shown
                // carries the ?, and what happened may be one of those. Every proc tab can come from the simulator (each model's log),
                // so their checks aren't reported; the snapshot checks run their own simulation and stay.
                var why = prediction.SimIncomplete ? SkipReason.StoppedAtMemoryCap : UnmodelledOr(prediction.Unmodelled, SkipReason.BranchNotModelled);
                var fromSim = issues.Where(SimDependent).ToList();
                foreach (var issue in fromSim) model.Skip("", why, issue);
                issues.RemoveAll(fromSim.Contains);
            }
            var found = new Found(window, me, hist, entries, issues, model);
            // Asked only of a play with issues: the play alone from your board with and without their hands, on workers (decision #901: CheckHeld).
            if (HandRuns(window, issues) is { } runs)
            {
                _found.Add((found, runs, 0));
                return;
            }
            FinishReport(found, handRuns: null);
        }
        catch (Exception ex)
        {
            CheckFailed(window, ex);
        }
    }

    private static void CheckFailed(Window window, Exception ex)
    {
        ModEntry.Log.Warn($"[audit] couldn't check {window.CardName}: {ex.Message}");
        Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, "audit-check");
    }

    /// <summary>What a play's check found, its last filter and its report still to come (FinishReport).</summary>
    private sealed record Found(Window Window, Player Me, List<CombatHistoryEntry> Hist, List<CombatHistoryEntry> Entries, List<string> Issues, ModelLines Model);

    /// <summary>The plays with issues waiting to know whether a teammate's hand changes them (HandRuns), with the frames waited.</summary>
    private readonly List<(Found Found, SimBatch Runs, int Frames)> _found = new();

    /// <summary>
    /// With Count teammates' hands off, the searches that tell whether a teammate's hand changes the play (SimInputs.HandChangesThePlay): the play alone from
    /// the board as shown, then from the board with their hands. Null where nothing asks: no issue the simulator's tabs are behind, or no hand left out.
    /// </summary>
    private static SimBatch? HandRuns(Window window, List<string> issues)
    {
        if (!issues.Any(SimDependent) || window.Prediction?.Sim is not { FullStart: { } full } sim || sim.AimFor(window.Target) is not { } aim) return null;
        var play = sim.PlayByTarget[aim];
        var name = window.Card.GetType().Name;
        return new SimBatch(new[]
        {
            SimJob.Start(SimSearch.PlayOnly(sim.Start, play), $"{name} (target {aim}, the play as shown)"),
            SimJob.Start(SimSearch.PlayOnly(full, play), $"{name} (target {aim}, the play with teammates' hands)"),
        });
    }

    /// <summary>
    /// The end of a play's check: its tabs held to what happened unless a teammate's hand changes the play (<paramref name="handRuns"/>, null where that
    /// isn't asked), then its counts, its log lines and its reports.
    /// </summary>
    private void FinishReport(Found found, SimBatch? handRuns)
    {
        var (window, me, hist, entries, issues, model) = found;
        try
        {
            if (handRuns != null)
            {
                var shownRun = CheckSearches.OutcomeOf(handRuns.Jobs[0]);
                var fullRun = CheckSearches.OutcomeOf(handRuns.Jobs[1]);
                // Count teammates' hands is off and their hand changes the play: its tabs were worked out without what decides it
                // (decision #25), so they can't be held to what happened. The state after the play is checked with it.
                var why = shownRun == null || fullRun == null ? SkipReason.SimulationPending
                    : Combat.SimInputs.HandChangesThePlay(shownRun, fullRun) ? SkipReason.TeammateHandChangesIt : null;
                if (why != null)
                {
                    var fromSim = issues.Where(SimDependent).ToList();
                    foreach (var issue in fromSim) model.Skip("", why, issue);
                    issues.RemoveAll(fromSim.Contains);
                }
            }
            // What the card showed in hand against the same prediction (decision #103): after the filters above, which are about
            // what happened, not about what was shown; this check has its own (ShownCheck).
            if (window.ShownDiff != null) issues.AddRange(window.ShownDiff);
            var turn = Sts2State.TurnNumber;
            // Why its prediction was unknown, on each of its stream lines (decision #687: diagnostics only, ranked across the streams).
            var unknown = Telemetry.CheckSkipped.UnknownOf(window.Prediction?.Unmodelled);
            if (window.ShownSkip != null)
            {
                var shownSkip = window.ShownSkip.Text;
                _skipCounts[shownSkip] = (_skipCounts.TryGetValue(shownSkip, out var skn) ? skn : 0) + 1;
                Telemetry.DevEvents.Post(new Telemetry.CheckSkipped(Telemetry.Audits.Play, turn, window.ShownSkip, window.CardName) { Unknown = unknown });
            }
            foreach (var skip in model.Skips)
            {
                var reason = skip.Reason;
                _skipCounts[reason] = (_skipCounts.TryGetValue(reason, out var skipCount) ? skipCount : 0) + 1;
                // Its group (a gap, nothing to check, or held by the enemy turn's check) is its reason's own (decisions #577, #578).
                Telemetry.DevEvents.Post(new Telemetry.CheckSkipped(Telemetry.Audits.Play, turn, skip.Counted, window.CardName) { Unknown = unknown });
            }
            foreach (var reason in window.Prediction?.Unmodelled ?? Array.Empty<string>())
                _gapCounts[reason] = (_gapCounts.TryGetValue(reason, out var gapCount) ? gapCount : 0) + 1;
            // A count of the fight's log its simulation took at the board's number, without a ? (decision #675): counted and logged, nothing shown.
            foreach (var reason in window.Prediction?.BoardCountsUsed ?? Array.Empty<string>())
            {
                _boardCountCounts[reason] = (_boardCountCounts.TryGetValue(reason, out var usedCount) ? usedCount : 0) + 1;
                ModEntry.Log.Detail($"[audit] [board count] {window.CardName}: {reason}, the board's number used");
            }
            _checked++;
            if (issues.Count == 0) _matched++;
            Telemetry.DevEvents.Post(new Telemetry.CheckDone(Telemetry.Audits.Play, turn, issues.Count == 0, issues.Count == 0 ? window.CardName : issues[0].Split(':')[0]) { Unknown = unknown });
            foreach (var issue in issues)
            {
                var kind = issue.Split(':')[0];
                _issueCounts[kind] = (_issueCounts.TryGetValue(kind, out var issueCount) ? issueCount : 0) + 1;
            }
            var log = ModEntry.Log;
            var tabs = window.Predicted.Count == 0 ? "none" : string.Join(", ", window.Predicted.Select(tab => tab.Text ?? (tab.Amount > 0 ? $"{tab.Key} {tab.Amount}" : tab.Key)));
            if (Sts2State.TurnNumber != _turnPlaysTurn)
            {
                _turnPlays.Clear();
                _turnPlaysTurn = Sts2State.TurnNumber;
            }
            _turnPlays.Add($"{_turnPlays.Count + 1}. {window.CardName}: tabs {tabs} → {(issues.Count == 0 ? "matched" : string.Join("; ", issues))}");
            if (issues.Count > 0)
            {
                log.Detail($"[audit] played {window.CardName}: {string.Join("; ", issues)}. Tabs were: {tabs}.");
                _tabFilter = _ctx.Decor.Filter;
                var lines = WindowLines(window, hist, me);
                foreach (var line in lines) log.Detail($"[audit]   {line}");
                Report(window, issues, tabs, lines, entries.Count, string.Join("\n", _turnPlays));
            }
            foreach (var note in model) log.Detail($"[audit] [model] played {window.CardName}: {note}");
        }
        catch (Exception ex)
        {
            CheckFailed(window, ex);
        }
    }

    /// <summary>
    /// One Sentry report per issue, grouped by what's wrong rather than by amounts: a missing or
    /// silent source groups by that source; block, damage and budget issues group by the card.
    /// </summary>
    private static Func<string, bool>? _tabFilter;

    private static string Hidden(Window window)
    {
        // By a tab's own switch, and the indirect procs the Indirect procs setting hides (decision #639).
        var hidden = window.Predicted.Where(tab => tab.AuditOnly || _tabFilter?.Invoke(tab.Key) == false)
            .Select(tab => tab.AuditOnly ? $"{tab.Key} (indirect)" : tab.Key).ToList();
        return hidden.Count == 0 ? "none" : string.Join(", ", hidden);
    }

    private static void Report(Window otherWindow, List<string> issues, string tabs, List<string> window, int windowSize, string turnPlays)
    {
        var reporter = Sts2Mods.Core.Diagnostics.ErrorReporter.Instance;
        if (reporter is not { Enabled: true }) return;
        var card = otherWindow.Card.GetType().Name;
        var replay = ReplayOf(otherWindow);
        foreach (var issue in issues)
        {
            var colon = issue.IndexOf(':');
            var kind = colon > 0 ? issue[..colon] : issue;
            var rest = colon > 0 ? issue[(colon + 1)..].Trim() : "";
            // "unexplained: 2 more draws than the card's own 1" → effect "draws";
            // "unexplained: powers applied (X, Y)" → effect "powers".
            var effect = rest.Contains(" more ")
                ? rest.Split(" more ")[1].Split(" than ")[0]
                : rest.Split(' ')[0];
            string[] fingerprint = kind switch
            {
                "no tab" or "didn't fire" => new[] { kind, rest.Split(' ')[0] },
                // Which tab on which card: a cache that missed something about this card, or a tab drawn from an old frame.
                "tabs shown" => new[] { kind, card, rest.Split(' ')[0] },
                "power went down" => new[] { kind, rest.Split(' ')[0] },
                // Grouped by the sources that could have done it (amounts and cards left out).
                _ when kind.StartsWith("untracked", StringComparison.Ordinal) => new[] { kind, rest.Contains("could be: ") ? rest[(rest.IndexOf("could be: ", StringComparison.Ordinal) + 10)..].TrimEnd(')') : card },
                // Which powers, and which way an amount was off: different causes, different issues.
                "unexplained" when effect == "powers" => new[] { kind, card, "powers", rest },
                "unexplained" => new[] { kind, card, effect },
                _ when rest.StartsWith("predicted", StringComparison.Ordinal) => new[] { kind, card, Direction(rest) },
                _ => new[] { kind, card },
            };
            var extra = new Dictionary<string, string> { ["audit_window"] = string.Join("\n", window), ["turn_plays"] = turnPlays };
            if (otherWindow.Before != null)
            {
                foreach (var key in new[] { "player", "player_powers", "relics", "orbs", "enemies", "hand" })
                    if (otherWindow.Before.TryGetValue(key, out var before)) extra["before_" + key] = before;
            }
            // Every play check's report replays (decision #853): the start state its prediction followed and the card's play at the aim it was played at.
            if (replay.State != null) extra["sim_state"] = replay.State;
            if (replay.Play != null) extra["sim_play"] = replay.Play;
            if (kind.StartsWith("after play", StringComparison.Ordinal) && otherWindow.Prediction?.Sim != null && otherWindow.After != null)
                extra["sim_state_after"] = otherWindow.After.ToJson();
            var lag = otherWindow.Lag < 0 ? "never seen in hand" : $"{otherWindow.Lag} frame(s)";
            // Tags: the card, the check, and the source the issue names (a relic or power, or the candidates).
            var source = fingerprint.Length > 1 && fingerprint[1] != card ? fingerprint[1] : "";
            var tags = new Dictionary<string, string>
            {
                ["card"] = card, ["check"] = kind, ["source"] = source, ["effect"] = kind == "unexplained" ? effect : "",
                ["encounter"] = Sts2State.Combat?.Encounter?.GetType().Name ?? "",
            };
            reporter.Mismatch("proc", $"Proc audit: {issue} (played {card})", fingerprint,
                $"Played {otherWindow.CardName} ({card}).\nIssue: {issue}\nAll issues this play: {string.Join("; ", issues)}\nTabs before the play: {tabs}" +
                $"\nFrom the card's last frame in hand to its play starting: {lag}" +
                $"\nExpected from the card itself: {(otherWindow.Prediction != null ? Snapshot.PredictionLine(otherWindow.Prediction, otherWindow.Target) : "no prediction")}" +
                $"\nTabs hidden by settings: {Hidden(otherWindow)}" +
                $"\nPlay: {windowSize} history entries from its action (span {otherWindow.From}..{otherWindow.To}), play started at {otherWindow.Start}; shuffles {otherWindow.Shuffles}",
                extra, tags);
        }
    }

    /// <summary>
    /// What a play check's report carries to replay it (decision #853), as JSON: the start state the check followed (teammates' hands included, as the
    /// checks use them: decision #25; with the picks and the auto-plays the game showed inside the play, decisions #438 and #738, where they were the
    /// play's own and not a chosen card's apart) and the card's play at the aim it was played at (its TargetId); null where the play had no simulation.
    /// </summary>
    private static (string? State, string? Play) ReplayOf(Window window)
    {
        if (window.Prediction?.Sim is not { } sim) return (null, null);
        var start = sim.FullStart ?? sim.Start;
        if (window.Chosen == null) start = start.WithMadePicks(window.MadePicks).WithMadeAutoPlays(window.MadeAutoPlays);
        var play = sim.AimFor(window.Target) is { } aim && sim.PlayByTarget.TryGetValue(aim, out var aimed) ? aimed.ToJson() : null;
        return (start.ToJson(), play);
    }

    /// <summary>"predicted 4, actual 0" → "less" (more/less than predicted; amounts left out).</summary>
    private static string Direction(string rest)
    {
        static int Last(string text) => int.TryParse(new string(text.Trim().Reverse().TakeWhile(char.IsDigit).Reverse().ToArray()), out var number) ? number : 0;
        var parts = rest.Split(',');
        if (parts.Length < 2) return "";
        var actual = Last(parts[1]);
        var predicted = parts[0].Replace("predicted", "").Trim();
        var range = predicted.Split('–');
        var low = Last(range[0]);
        var high = Last(range[^1]);
        return actual > high ? "more" : actual < low ? "less" : "";
    }

    /// <summary>A play not checked because the fight's state went back (decision #852): counted for the combat summary and the session.</summary>
    private void NotCheckedAfterARestore(string? card)
    {
        var why = FightRestore.Reason;
        var reason = why.Text;
        _skipCounts[reason] = (_skipCounts.TryGetValue(reason, out var count) ? count : 0) + 1;
        Telemetry.DevEvents.Post(new Telemetry.CheckSkipped(Telemetry.Audits.Play, Sts2State.TurnNumber, why, card));
    }

    private void Summarize()
    {
        // How the simulations did against the frame's wait and their caps (decision #104).
        if (Combat.SimWait.Summary() is { } waits) ModEntry.Log.Detail($"[perf] combat summary: simulations: {waits}.");
        if (_ctx.Predictions.TakeHeldFrames() is > 0 and var held) ModEntry.Log.Detail($"[perf] combat summary: card frames shown with tabs held from an earlier board while simulations ran: {held}.");
        if (Combat.TurnEndModel.TakeHeldFrames() is > 0 and var heldForecast) ModEntry.Log.Detail($"[perf] combat summary: frames showing the forecast held from an earlier board: {heldForecast}.");
        if (SimJob.CapSummary() is { } caps) ModEntry.Log.Detail($"[perf] combat summary: searches stopped by {caps}.");
        // Plays not checked at all are counted too (decision #852: every play after the fight's state went back).
        if (_checked == 0 && _skipCounts.Count == 0) return;
        var issues = _issueCounts.Count == 0 ? "" : $" ({string.Join(", ", _issueCounts.OrderByDescending(entry => entry.Value).Select(entry => $"{entry.Key} ×{entry.Value}"))})";
        if (_checked > 0) ModEntry.Log.Detail($"[audit] combat summary: {_checked} card plays checked ({_fromHand} against the tabs in hand, {_interleaved} with another action during a choice), {_matched} matched{issues}.");
        static string List(Dictionary<string, int> counts) => string.Join(", ", counts.OrderByDescending(entry => entry.Value).Select(entry => $"{entry.Key} ×{entry.Value}"));
        if (_skipCounts.Count > 0) ModEntry.Log.Detail($"[audit] combat summary: card play checks skipped: {List(_skipCounts)}.");
        if (_gapCounts.Count > 0) ModEntry.Log.Detail($"[audit] combat summary: not modelled in played cards' simulations: {List(_gapCounts)}.");
        if (_boardCountCounts.Count > 0) ModEntry.Log.Detail($"[audit] combat summary: the board's number used in played cards' simulations: {List(_boardCountCounts)}.");
        _checked = _matched = _fromHand = _interleaved = 0;
        _issueCounts.Clear();
        _skipCounts.Clear();
        _gapCounts.Clear();
        _boardCountCounts.Clear();
    }
}
