namespace SpireQoL.Sim;

/// <summary>
/// The players' next turn's start in a projection (decision #306): CombatManager.StartTurn for the players' side, each player's SetupPlayerTurn in
/// it, read from the listeners' own code and run in the game's order and listener order.
/// </summary>
public static partial class SimEngine
{
    /// <summary>The hooks of a player's SetupPlayerTurn, in the order it runs them (Hook.AfterEnergyReset, BeforeHandDraw, AfterPlayerTurnStart).</summary>
    private static readonly (string Hook, Func<SimModel, SimState, int, int, IEnumerable<SimState>> Call)[] SetupPlayerTurnHooks =
    {
        (nameof(SimModel.AfterEnergyReset), (model, state, owner, player) => model.AfterEnergyReset(state, owner, player)),
        (nameof(SimModel.AfterEnergyResetLate), (model, state, owner, player) => model.AfterEnergyResetLate(state, owner, player)),
        (nameof(SimModel.BeforeHandDraw), (model, state, owner, player) => model.BeforeHandDraw(state, owner, player)),
        (nameof(SimModel.BeforeHandDrawLate), (model, state, owner, player) => model.BeforeHandDrawLate(state, owner, player)),
        (nameof(SimModel.AfterPlayerTurnStartEarly), (model, state, owner, player) => model.AfterPlayerTurnStartEarly(state, owner, player)),
        (nameof(SimModel.AfterPlayerTurnStart), (model, state, owner, player) => model.AfterPlayerTurnStart(state, owner, player)),
        (nameof(SimModel.AfterPlayerTurnStartLate), (model, state, owner, player) => model.AfterPlayerTurnStartLate(state, owner, player)),
    };

    /// <summary>
    /// The players' next turn starts in a projection (CombatManager.StartTurn for their side, decision #306), as the game runs it:
    ///  1. It's their side's turn (SimState.SideStarting): a new turn's counts, each player's hand left out (what they'd draw is a roll: no card in
    ///     hand acts as that turn ends, none is Ethereal, none auto-plays, and a draw gives nothing the projection follows: SimState.HandLeftOut).
    ///     A listener with no model whose code acts there makes the state after it unknown (YourTurnStartGaps).
    ///  2. Hook.BeforeSideTurnStart, its participants the living players and their pets.
    ///  3. Each player's block cleared unless a listener's ShouldClearBlock keeps it (Creature.AfterTurnStart: Barricade, Blur), then Hook.AfterBlockCleared
    ///     for each creature of their side (BlockCleared, decision #567).
    ///  4. Each living player's SetupPlayerTurn: Hook.AfterEnergyReset (then Late), Hook.BeforeHandDraw (then Late), the hand's draw (left out),
    ///     Hook.AfterPlayerTurnStart (Early, its own, Late), the hook's player that player.
    ///  5. Hook.AfterSideTurnStart, then Late.
    ///  6. Each player's orbs' turn-start passives (OrbQueue.AfterTurnStart: Plasma's energy).
    ///  7. Each living player's auto-pre-play phase (CombatManager.RunAutoPrePlayPhase): Hook.AfterAutoPrePlayPhaseEntered, the hook's player that
    ///     player (Mayhem's auto-play: decision #466); its Early and Late passes aren't run (no read model answers them), its CheckForEmptyHand isn't
    ///     told (the hand is left out).
    /// The deaths these cause are handled after each hook, as the turn's end's are. The enemies' next moves are rolled after
    /// Hook.BeforeSideTurnStart (PrepareForNextTurn: <paramref name="rolled"/>, decision #309).
    /// </summary>
    private static void YourTurnStart(BranchSet branches, Action? rolled = null)
    {
        branches.Do(YourNextTurnStarts);
        Fighting(branches, () =>
        {
            HookStep(branches, nameof(SimModel.BeforeSideTurnStart), (model, owner, branch) => model.BeforeSideTurnStart(branch, owner));
            DeathCheck(branches);
        });
        rolled?.Invoke();
        branches.Do(ClearPlayersBlock);
        BlockCleared(branches);
        var players = branches.States.Count > 0 ? branches.States[0].PlayerIds : Array.Empty<int>();
        if (branches.States.Count > 0 && branches.States[0].ExtraTurnPlayers is { } takingExtra) players = takingExtra;
        foreach (var player in players)
        {
            foreach (var (hook, call) in SetupPlayerTurnHooks)
                Fighting(branches, () =>
                {
                    // SetupPlayerTurn does nothing for a dead player.
                    HookStep(branches, hook, (model, owner, branch) => branch.TakesPart(player) ? call(model, branch, owner, player) : new[] { branch });
                    DeathCheck(branches);
                    // Its hand's draw comes after Hook.BeforeHandDraw: left out (decision #306), but what it sets off a listener may hear (decision #867).
                    if (hook == nameof(SimModel.BeforeHandDrawLate))
                        branches.Do(branch => { if (branch.TakesPart(player)) SkipHeard(branch, SimModels.DrawTells, player, "the hand's draw as a turn starts", powerTold: null, handDraw: true, draws: branch.Player(player) is { } drawer ? RoomIn(drawer) : 0, aDraw: true); });
                });
        }
        Fighting(branches, () =>
        {
            HookStep(branches, nameof(SimModel.AfterSideTurnStart), (model, owner, branch) => model.AfterSideTurnStart(branch, owner));
            DeathCheck(branches);
            HookStep(branches, nameof(SimModel.AfterSideTurnStartLate), (model, owner, branch) => model.AfterSideTurnStartLate(branch, owner));
            DeathCheck(branches);
        });
        foreach (var player in players) Fighting(branches, () => OrbPassives(branches, player, OrbTrigger.TurnStart));
        foreach (var player in players)
            Fighting(branches, () =>
            {
                // RunAutoPrePlayPhase does nothing for a dead player; its CheckForEmptyHand isn't told (the hand is left out).
                HookStep(branches, nameof(SimModel.AfterAutoPrePlayPhaseEntered),
                    (model, owner, branch) => branch.TakesPart(player) ? model.AfterAutoPrePlayPhaseEntered(branch, owner, player) : new[] { branch });
                DeathCheck(branches);
            });
        branches.Do(state => { state.SideStarting = TurnSide.None; state.PowersAsTurnStarted = null; });
    }

    /// <summary>
    /// The players' next turn starts (CombatManager.StartTurn's start for their side): it's their side's turn, a new turn's counts (the player turn that
    /// ended the last one: PlayerTurnCountsMoveOn), each player's hand
    /// left out (decision #304), and a listener the simulator doesn't follow there makes the state unknown (YourTurnStartGaps).
    /// </summary>
    private static void YourNextTurnStarts(SimState state)
    {
        state.EnemyTurnNow = false;
        state.SideStarting = TurnSide.Players;
        state.HandLeftOut = true;
        // An extra turn is the same round's (CombatManager.SwitchSides), and adds to the turn count of the players taking it alone (decision #906).
        TurnNumbersMoveOn(state);
        if (state.ExtraTurnPlayers == null) state.RoundNumber++;
        TurnCountsStartOver(state);
        PlayerTurnCountsMoveOn(state);
        foreach (var id in state.PlayerIds)
        {
            var player = state.MutablePlayer(id);
            player.HandCount = player.MaybeSkipped = player.MayRetain = player.RetainIfUpgraded = player.MaybeFlushed = 0;
            player.TurnEndCards = new();
            player.ExhaustingInHand = new();
            player.Fading = player.UpgradableAtTurnEnd = player.GiveBackRead = 0;
            player.KeywordFading = Array.Empty<SimCard>();
            player.FadingCleared();
            player.Stampede = player.Simpleton = 0;
            player.AutoHand = player.UnplayableHand = null;
            player.Unseen = null;
            player.HandListsStale = false;
            HandCopiesGo(player, SimCopyPile.Unknown);
            if (state.TurnIsFor(id)) LastPlaysMoveOn(player);
        }
        state.PowersAsTurnStarted = PowersAsTheyStand(state);
        YourTurnStartGaps(state);
        TurnsSkippedCodeHeard(state, (name, enemyOwner) => SimModels.YourTurnStartSkipped(name, enemyOwner) is { } gap ? (gap.Tells, gap.PowerTold, gap.NotIntoTheDeck, gap.About) : null, "turn's-start code");
    }

    /// <summary>The turn number of each player taking the turn that starts goes up (CombatManager.SwitchSides: PlayerCombatState.IncrementTurnNumber).</summary>
    private static void TurnNumbersMoveOn(SimState state)
    {
        if (state.TeammateTurnNumbers == null && state.ExtraTurnPlayers == null)
        {
            state.TurnNumber++;
            return;
        }
        var numbers = new int[state.Teammates.Count];
        for (var i = 0; i < numbers.Length; i++) numbers[i] = state.TurnNumberOf(Who.Teammate(i)) + (state.TurnIsFor(Who.Teammate(i)) ? 1 : 0);
        if (state.TurnIsFor(Who.You)) state.TurnNumber++;
        state.TeammateTurnNumbers = Array.TrueForAll(numbers, number => number == state.TurnNumber) ? null : numbers;
    }

    /// <summary>
    /// Every power of the players' side as their turn starts (Creature.BeforeTurnStart on each of the side's creatures: each power's AmountOnTurnStart
    /// set to its amount, decision #585): each player's set and each living pet's, by id.
    /// </summary>
    private static (int Owner, PowerSet Powers)[] PowersAsTheyStand(SimState state)
    {
        var sets = new List<(int Owner, PowerSet Powers)>(state.PlayerIds.Length);
        foreach (var id in state.PlayerIds)
        {
            sets.Add((id, PowersOf(state, id)));
            foreach (var kind in PetKinds)
                if (state.Player(id)!.PetHp(kind) > 0) sets.Add((Who.PetOf(id, kind), PowersOf(state, Who.PetOf(id, kind))));
        }
        return sets.ToArray();
    }

    /// <summary>
    /// Each player's block as their turn starts (Creature.AfterTurnStart: ClearBlock unless a listener's ShouldClearBlock says no, that listener then told
    /// AfterPreventingBlockClear: Sturdy Clamp's block down to 10, decision #706; the first turn keeps it, which a projection never reaches).
    /// </summary>
    private static void ClearPlayersBlock(SimState state)
    {
        foreach (var id in state.PlayerIds)
            if (state.TurnIsFor(id) && !KeepsBlock(state, id)) state.MutablePlayer(id).Block = 0;
    }

    /// <summary>
    /// Hook.AfterBlockCleared as the players' next turn starts (CombatManager.StartTurn, decision #567): once every creature of their side had its block
    /// cleared, told to every listener for each of them in turn (CombatState.Allies: every player in their order, then each one's pets while they live),
    /// before any player's SetupPlayerTurn: Block Next Turn's, Self-Forming Clay's and Toric Toughness's block, Horn Cleat's and Captain's Wheel's on their
    /// turn, Sparkling Rouge's Strength and Dexterity on its owner's third. Nothing runs, and nothing is made, where no listener answers it. The deaths
    /// each causes are handled after it. A projection changes no one's HP (decision #308), so the side's creatures are the first branch's.
    /// </summary>
    private static void BlockCleared(BranchSet branches)
    {
        if (branches.States.Count == 0 || !AnyListens(branches, nameof(SimModel.AfterBlockCleared))) return;
        var state = branches.States[0];
        foreach (var player in state.PlayerIds)
            if (state.TurnIsFor(player)) Fighting(branches, player, TellBlockCleared);
        if (state.ExtraTurnPlayers != null) return; // an extra turn is its players' alone: their pets don't start it
        foreach (var player in state.PlayerIds)
            foreach (var kind in PetKinds)
                if (state.Player(player)!.PetHp(kind) > 0) Fighting(branches, Who.PetOf(player, kind), TellBlockCleared);
    }

    private static readonly Action<BranchSet, int> TellBlockCleared = static (fighting, creature) =>
    {
        HookStep(fighting, nameof(SimModel.AfterBlockCleared), (model, owner, branch) => model.AfterBlockCleared(branch, owner, creature));
        DeathCheck(fighting);
    };

    /// <summary>
    /// Each listener on the board whose code a projection goes past as a side's turn starts or ends (<paramref name="skipped"/>: its Tells, null where it
    /// isn't gone past for an owner of that kind; decision #308): what its commands set off, a listener on the board may hear (SkipHeard, decision #867).
    /// The players' powers, relics and pets' powers, and each living enemy's powers.
    /// </summary>
    private static void TurnsSkippedCodeHeard(SimState state, Func<string, bool, (IReadOnlyList<string>? Tells, string? PowerTold, bool NotIntoTheDeck, SkipAbout About)?> skipped, string what)
    {
        if (!state.ListenersOfSkipsUnknown) return;
        void Heard(string name, int owner)
        {
            if (skipped(name, Who.IsEnemy(owner)) is { Tells: { } tells } gap) SkipHeard(state, tells, owner, $"{name}'s {what}", gap.PowerTold, notIntoTheDeck: gap.NotIntoTheDeck, about: gap.About);
        }
        foreach (var id in state.PlayerIds)
        {
            var player = state.Player(id)!;
            foreach (var entry in player.Powers.Items) Heard(entry.Name.Name, id);
            foreach (var entry in player.Relics.Items) Heard(entry.Name.Name, id);
            foreach (var kind in PetKinds)
                foreach (var entry in player.PetPowers(kind).Items) Heard(entry.Name.Name, Who.PetOf(id, kind));
        }
        foreach (var enemy in state.Enemies)
            if (enemy.Alive)
                foreach (var entry in enemy.Powers.Items) Heard(entry.Name.Name, enemy.Id);
    }

    /// <summary>
    /// A listener on the board with no model whose code acts as the players' next turn starts (SimModels.YourTurnStartGap, decision #306): the
    /// simulator doesn't follow it there, so the state after it is unknown, with why. The players' powers, relics and pets' powers, and each living
    /// enemy's powers.
    /// </summary>
    private static void YourTurnStartGaps(SimState state)
    {
        if (state.Unmodelled != null) return;
        foreach (var id in state.PlayerIds)
        {
            var player = state.Player(id)!;
            foreach (var entry in player.Powers.Items) if (SimModels.YourTurnStartGap(entry.Name.Name, enemyOwner: false) is { } why) { state.Unmodelled = why; return; }
            foreach (var entry in player.Relics.Items) if (SimModels.YourTurnStartGap(entry.Name.Name, enemyOwner: false) is { } why) { state.Unmodelled = why; return; }
            foreach (var kind in PetKinds)
                foreach (var entry in player.PetPowers(kind).Items) if (SimModels.YourTurnStartGap(entry.Name.Name, enemyOwner: false) is { } why) { state.Unmodelled = why; return; }
        }
        foreach (var enemy in state.Enemies)
        {
            if (!enemy.Alive) continue;
            foreach (var entry in enemy.Powers.Items) if (SimModels.YourTurnStartGap(entry.Name.Name, enemyOwner: true) is { } why) { state.Unmodelled = why; return; }
        }
    }
}
