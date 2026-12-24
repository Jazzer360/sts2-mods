namespace SpireQoL.Sim;

/// <summary>
/// The fight's end inside a turn (decision #301): once no primary enemy is alive and nothing stops the fight from ending (FightEnding:
/// CombatManager.IsEnding), a game command with a guard at its start returns there (its IsEnding or IsOverOrEnding guard) and one with none goes on
/// as it does (decision #469: CommandsFollowedAsTheFightEnds), its combat hooks reach no one
/// (Hook.IterateCombatHookListeners: CombatManager.ShouldSkipCombatEffect), a card's later plays don't happen (OnPlayWrapper's loop breaks) and no
/// end of turn or enemy turn follows. A branch whose fight is ending is set aside untouched from then on; the death sequence that ended it still
/// runs (AfterDeath, AfterDamageReceived and the rest Hook dispatches to every listener), and so does AfterCardPlayed.
/// </summary>
public static partial class SimEngine
{
    /// <summary>
    /// The hook dispatches the simulator runs as steps that still reach every listener while the fight is ending, each with why: the game's Hook
    /// method loops over IterateHookListeners itself, not IterateCombatHookListeners (FightEndTests read it on both branches). Every other
    /// dispatch the simulator runs as a step (HookDispatches) reaches no one then.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> HooksAfterTheFightEnds = new Dictionary<string, string>
    {
        [nameof(SimModel.AfterCardPlayed)] = "Hook.AfterCardPlayed loops over every listener (and its Late) whatever the fight's state",
        [nameof(SimModel.AfterCardPlayedLate)] = "Hook.AfterCardPlayed loops over every listener for its Late pass too, whatever the fight's state",
        [nameof(SimModel.AfterPlayResolved)] = "not a game hook: the simulator's own, for a tab judged on what the play leaves",
        [nameof(SimModel.BeforePotionUsed)] = "Hook.BeforePotionUsed loops over the run's listeners (RunState.IterateHookListeners) whatever the fight's state",
        [nameof(SimModel.AfterPotionUsed)] = "Hook.AfterPotionUsed loops over the run's listeners (RunState.IterateHookListeners) whatever the fight's state",
        [nameof(SimModel.AfterPotionProcured)] = "Hook.AfterPotionProcured loops over the run's listeners (RunState.IterateHookListeners) whatever the fight's state",
        [nameof(SimModel.AfterGoldGained)] = "Hook.AfterGoldGained loops over the run's listeners (RunState.IterateHookListeners) whatever the fight's state",
    };

    /// <summary>
    /// The game's Hook methods behind each dispatch the simulator runs as a step (HookStep), for FightEndTests to read their loop: a simulator hook
    /// standing for several (AfterCardEvent: a card drawn, exhausted, discarded or made, stars gained, a shuffle) names each.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string[]> HookDispatches = new Dictionary<string, string[]>
    {
        [nameof(SimModel.BeforeCardPlayed)] = new[] { "BeforeCardPlayed" },
        [nameof(SimModel.AfterCardPlayed)] = new[] { "AfterCardPlayed" },
        [nameof(SimModel.AfterCardPlayedLate)] = new[] { "AfterCardPlayed" },
        [nameof(SimModel.BeforeAttack)] = new[] { "BeforeAttack" },
        [nameof(SimModel.AfterAttack)] = new[] { "AfterAttack" },
        [nameof(SimModel.AfterCardEvent)] = new[] { "AfterCardDrawn", "AfterCardExhausted", "AfterCardDiscarded", "AfterCardGeneratedForCombat", "AfterStarsGained", "AfterShuffle" },
        [nameof(SimModel.AfterCardDrawnEarly)] = new[] { "AfterCardDrawn" },
        [nameof(SimModel.BeforeSideTurnEndVeryEarly)] = new[] { "BeforeSideTurnEnd" },
        [nameof(SimModel.BeforeSideTurnEndEarly)] = new[] { "BeforeSideTurnEnd" },
        [nameof(SimModel.BeforeSideTurnEnd)] = new[] { "BeforeSideTurnEnd" },
        [nameof(SimModel.AfterSideTurnEnd)] = new[] { "AfterSideTurnEnd" },
        [nameof(SimModel.AfterSideTurnEndLate)] = new[] { "AfterSideTurnEnd" },
        [nameof(SimModel.BeforeSideTurnStart)] = new[] { "BeforeSideTurnStart" },
        [nameof(SimModel.AfterSideTurnStart)] = new[] { "AfterSideTurnStart" },
        [nameof(SimModel.AfterSideTurnStartLate)] = new[] { "AfterSideTurnStart" },
        [nameof(SimModel.AfterBlockCleared)] = new[] { "AfterBlockCleared" },
        [nameof(SimModel.BeforePotionUsed)] = new[] { "BeforePotionUsed" },
        [nameof(SimModel.AfterPotionUsed)] = new[] { "AfterPotionUsed" },
        [nameof(SimModel.AfterPotionProcured)] = new[] { "AfterPotionProcured" },
        [nameof(SimModel.AfterGoldGained)] = new[] { "AfterGoldGained" },
        [nameof(SimModel.AfterHandEmptied)] = new[] { "AfterHandEmptied" },
        [nameof(SimModel.AfterAutoPostPlayPhaseEntered)] = new[] { "AfterAutoPostPlayPhaseEntered" },
    };

    /// <summary>
    /// The fight in this branch is over: it had enemies, and FightEnding holds (no primary enemy alive, nothing stopping the end). A board with no
    /// enemy at all is no fight's (the simulator's own tests of a player alone), never one that ended.
    /// </summary>
    internal static bool FightOver(SimState state) => state.Enemies.Count > 0 && FightEnding(state);

    /// <summary>A step on the branches whose fight goes on (WhileFighting), or on all when no fight is ending.</summary>
    private static void Fighting(BranchSet branches, Action step) => Fighting(branches, step, static (_, action) => action());

    /// <summary>Fighting, the step given the branch set: a static lambda makes no closure (decision #543).</summary>
    private static void Fighting(BranchSet branches, Action<BranchSet> step) => Fighting(branches, step, static (fighting, action) => action(fighting));

    /// <summary>Fighting, with what the step needs passed beside it (a player's id): a static lambda makes no closure.</summary>
    private static void Fighting<TArg>(BranchSet branches, TArg arg, Action<BranchSet, TArg> step)
    {
        if (AnyEnding(branches)) WhileFighting(branches, arg, step);
        else step(branches, arg);
    }

    /// <summary>Some branch's fight is ending (asked before a step, so a fight going on everywhere costs no allocation).</summary>
    private static bool AnyEnding(BranchSet branches)
    {
        foreach (var branch in branches.States)
            if (FightOver(branch)) return true;
        return false;
    }

    /// <summary>
    /// Cards made once the fight is ending (decision #473): CardPileCmd.AddGeneratedCardsToCombat logs each one (CombatHistory.CardGenerated, for its
    /// creator) before CardPileCmd.Add returns at its start (IsEnding) and Hook.AfterCardGeneratedForCombat reaches no one (both branches). So no
    /// pile gets it and nothing hears it, but the fight's log has it, and so does the play's count of the cards made into its player's piles (what the
    /// play audit holds to the game's log). <paramref name="owner"/>: whose pile it was for; one made by someone else into the pile of the player whose
    /// play is under way is that play's too.
    /// </summary>
    internal static void MadeAsTheFightEnds(SimState state, int creator, int owner, int count, SimCard? card, SimCardPool? pool = null)
    {
        var outerCard = state.EventCard;
        var outerPool = state.EventPool;
        state.EventCard = card;
        state.EventPool = pool;
        for (var i = 0; i < count; i++)
        {
            CountEvent(state, CardEvent.Generated, creator);
            if (creator != owner && owner == (state.CurrentPlay?.Owner ?? Who.You)) state.LogFired(SimKeys.PlayEvent(CardEvent.Generated));
        }
        state.EventCard = outerCard;
        state.EventPool = outerPool;
    }

    /// <summary>
    /// The play makes cards the simulation doesn't log once the fight is ending (decision #473's open part): a make under a condition of the card's
    /// code (WhenAction) or on its first play only (FirstPlayOnly), whose container doesn't run then, or one you may skip (its pick isn't followed).
    /// </summary>
    public static bool MakesUnloggedAsTheFightEnds(SimPlay play) => play.Body.Any(action => UnloggedAsTheFightEnds(action, nested: false));

    private static bool UnloggedAsTheFightEnds(SimAction action, bool nested) => action switch
    {
        CardEventAction { Event: CardEvent.Generated, LoggedAsTheFightEnds: true } made => nested || made.YouMaySkip,
        WhenAction whenAction => whenAction.Then.Any(inner => UnloggedAsTheFightEnds(inner, nested: true)),
        FirstPlayOnly firstPlay => firstPlay.Actions.Concat(firstPlay.LaterPlays ?? Array.Empty<SimAction>()).Any(inner => UnloggedAsTheFightEnds(inner, nested: true)),
        _ => false,
    };

    /// <summary>A play's cards made, on its branches whose fight is ending: logged only (<see cref="MadeAsTheFightEnds(SimState, int, int, int, SimCard?, SimCardPool?)"/>).</summary>
    private static void MadeAsTheFightEnds(BranchSet branches, CardEventAction made)
    {
        foreach (var branch in branches.States)
        {
            if (!FightOver(branch) || made.FirstPlayOnly && branch.CurrentPlay is { PlayIndex: > 0 }) continue;
            var creator = made.Player ?? branch.CurrentPlay?.Owner ?? Who.You;
            MadeAsTheFightEnds(branch, creator, made.IntoHandOf ?? creator, CountOf(branch, made.CountFrom, made.Count, made.IntoHandOf), made.Card, made.Pool);
        }
    }

    /// <summary>
    /// Runs <paramref name="step"/> on the branches whose fight goes on: one whose fight is ending (FightEnding) is set aside untouched, as the
    /// game's commands and combat hooks do nothing then, and kept after the others.
    /// </summary>
    private static void WhileFighting(BranchSet branches, Action step) => WhileFighting(branches, step, static (_, action) => action());

    /// <summary>WhileFighting, with what the step needs passed beside it (decision #543).</summary>
    private static void WhileFighting<TArg>(BranchSet branches, TArg arg, Action<BranchSet, TArg> step)
    {
        List<SimState>? over = null;
        foreach (var branch in branches.States)
            if (FightOver(branch)) (over ??= new List<SimState>()).Add(branch);
        if (over == null)
        {
            step(branches, arg);
            return;
        }
        if (over.Count == branches.States.Count) return;
        var ending = new HashSet<SimState>(over, ReferenceEqualityComparer.Instance);
        branches.States = branches.States.Where(branch => !ending.Contains(branch)).ToList();
        branches.Aside += over.Count;
        try
        {
            step(branches, arg);
        }
        finally
        {
            // Stopped at a cap or not, the branches set aside are kept (as they are), after the ones the step ran on.
            branches.Aside -= over.Count;
            branches.States.AddRange(over);
        }
    }
}
