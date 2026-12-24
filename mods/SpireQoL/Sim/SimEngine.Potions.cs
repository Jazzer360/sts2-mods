namespace SpireQoL.Sim;

/// <summary>A potion's use (decision #313): PotionModel.OnUseWrapper's steps, in its order.</summary>
public static partial class SimEngine
{
    /// <summary>
    /// A potion drunk or thrown (PotionModel.OnUseWrapper): it leaves its owner's belt (RemoveBeforeUse: one potion fewer, a Fairy in a Bottle
    /// fewer to hold back a death), Hook.BeforePotionUsed, its OnUse (the body), the game's log of it (History.PotionUsed), then
    /// Hook.AfterPotionUsed, only while its owner lives (the wrapper's !Owner.Creature.IsDead). No card play is in progress: what a card play
    /// counts or reacts to doesn't run.
    /// </summary>
    private static void RunPotionUse(BranchSet branches, PotionUseAction potionUseAction)
    {
        var use = potionUseAction.Use;
        branches.Do(branch =>
        {
            if (branch.Player(use.Owner) == null) return;
            var player = branch.MutablePlayer(use.Owner);
            player.Potions = Math.Max(0, player.Potions - 1);
            if (use.Fairy) player.Fairies = Math.Max(0, player.Fairies - 1);
            // Its own takes and tests (decision #335: its body is the card translation's), as a play's start clears a card play's.
            branch.PlayTaken = 0; branch.TakeMatching = NamedCounts.Empty; branch.AttackKilled = false; branch.PlayTests = NamedCounts.Empty;
        });
        HookStep(branches, nameof(SimModel.BeforePotionUsed), (model, owner, branch) => model.BeforePotionUsed(branch, owner, use));
        foreach (var action in potionUseAction.Body) Run(branches, action);
        // The wrapper goes on only while its owner lives: the log and AfterPotionUsed are skipped for a potion whose owner died during it.
        bool OwnerDead(SimState branch) => branch.Player(use.Owner) is not { Died: false, Hp: > 0 };
        branches.Do(branch => { if (!OwnerDead(branch) && branch.History.Count > 0) Record(branch, new HistoryEvent(HistoryKind.PotionUsed, use.Owner)); });
        RunWithout(branches, OwnerDead,() => HookStep(branches, nameof(SimModel.AfterPotionUsed), (model, owner, branch) => model.AfterPotionUsed(branch, owner, use)));
        // Then CombatManager.CheckForEmptyHand for its owner, still inside the wrapper's living-owner test (decision #436).
        RunWithout(branches, OwnerDead, () => HandEmptied(branches, use.Owner));
    }

    /// <summary>
    /// The phase of the players' turn as the simulation stands (PlayerCombatState.Phase, HookFact.TurnPhase: decision #436): their next turn starting in a
    /// projection Start (its auto-pre-play phase's check isn't told: the hand is left out), the enemies' turn None, the players' turn's end End, the turn
    /// end's auto-plays AutoPostPlay, else Play. In an extra turn others take, a player's stays Start from its start to its end (CombatManager.StartTurn sets
    /// everyone's; only the players taking it go on from there, and only theirs move on as it ends: decision #927).
    /// </summary>
    internal static SimTurnPhase TurnPhaseOf(SimState state, int player) =>
        state.SideStarting == TurnSide.Players || !state.TurnIsFor(player) ? SimTurnPhase.Start
        : state.SideEnding == TurnSide.Players ? SimTurnPhase.End
        : state.EnemiesSideNow ? SimTurnPhase.None
        : state.EndOfTurnNow ? SimTurnPhase.AutoPostPlay
        : SimTurnPhase.Play;

    /// <summary>
    /// CombatManager.CheckForEmptyHand for <paramref name="player"/> (decision #436), where the game's code calls it: once a card's play has resolved (the
    /// card in its pile: CardModel.OnPlayWrapper's end, its owner's), once a potion's use has (PotionModel.OnUseWrapper, after AfterPotionUsed, while
    /// its owner lives), and as a turn's auto-pre-play phase starts (the next turn's, in a projection: its hand left out, so not told). Hook.AfterHandEmptied
    /// is told to every listener on the branches where the fight goes on (its turn state in progress), no card or potion of that player's is still
    /// being played (IsExecutingCardOrPotionEffect: a play inside another's) and their hand holds nothing; the hook's own code asks the turn's phase.
    /// </summary>
    private static void HandEmptied(BranchSet branches, int player)
    {
        bool NotEmptied(SimState branch) => FightOver(branch) || branch.Player(player) is not { HandCount: 0, PlayingFromHand: 0 };
        if (branches.States.All(NotEmptied)) return;
        RunWithout(branches, NotEmptied, () => HookStep(branches, nameof(SimModel.AfterHandEmptied), (model, owner, branch) => model.AfterHandEmptied(branch, owner, player)));
    }

    /// <summary>
    /// PotionCmd.TryToProcure for the play's owner (ProcurePotionAction, decision #362): a potion into their belt where it has room (AddPotionInternal fails
    /// on a full one), then Hook.AfterPotionProcured there; a branch with a full belt has nothing happen.
    /// </summary>
    private static void RunProcurePotion(BranchSet branches)
    {
        static int Owner(SimState branch) => branch.CurrentPlay?.Owner ?? Who.You;
        var procured = new HashSet<SimState>(ReferenceEqualityComparer.Instance);
        branches.Do(branch =>
        {
            if (branch.Player(Owner(branch)) is not { } player || player.Potions >= player.PotionSlots) return;
            branch.MutablePlayer(Owner(branch)).Potions++;
            procured.Add(branch);
        });
        // The hook runs for the branches that procured; the others are set aside meanwhile.
        RunWithout(branches, branch => !procured.Contains(branch), () => HookStep(branches, nameof(SimModel.AfterPotionProcured), (model, owner, branch) => model.AfterPotionProcured(branch, owner, Owner(branch))));
    }

    /// <summary>Runs <paramref name="step"/> on the branches <paramref name="aside"/> doesn't hold, the others set aside meanwhile (their share still counted).</summary>
    private static void RunWithout(BranchSet branches, Func<SimState, bool> aside, Action step)
    {
        if (!branches.States.Any(aside))
        {
            step();
            return;
        }
        var setAside = branches.States.Where(aside).ToList();
        branches.States = branches.States.Where(branch => !aside(branch)).ToList();
        branches.Aside += setAside.Count;
        try
        {
            step();
        }
        finally
        {
            branches.Aside -= setAside.Count;
            branches.States.AddRange(setAside);
        }
    }
}
