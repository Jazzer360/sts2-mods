using System.Collections.Immutable;

namespace SpireQoL.Sim;

/// <summary>An enemy's intent against you right after a play (SimOutcome.IntentsAfterPlay): a hit's damage before and after, and its hits.</summary>
public sealed record IntentAfterPlay(int Before, int Least, int Most, int Hits, bool DeadInAll, bool DeadInSome)
{
    /// <summary>The play changes what the intent shows: a hit's damage, or the enemy dies in every branch.</summary>
    public bool Changed => DeadInAll || Least != Before || Most != Before;
}

/// <summary>The branches still possible after the simulation, with helpers for guarantees and the worst case.</summary>
public sealed class SimOutcome
{
    public List<SimState> Branches = new();
    /// <summary>
    /// The search stopped at its memory cap (decision #107): Branches are where it stopped, part-way through the turn, each with its
    /// share of the rolls. What's settled in them stands (an enemy's death: Chance's lasting); everything else is unknown.
    /// </summary>
    public bool Truncated;
    /// <summary>Which cap stopped it ("the memory cap", "the work cap"), or null.</summary>
    public string? CapHit;

    /// <summary>
    /// The chance something happens: exact when the search finished; otherwise from what's settled (Low) up to that plus every
    /// unknown branch (High). A branch with something not modelled (decision #92) is unknown too.
    /// </summary>
    /// <param name="lasting">Once it happens nothing undoes it (an enemy's death): a branch unknown past that point still counts it.</param>
    public SimChance Chance(Func<SimState, bool> happens, bool lasting = false)
    {
        if (Branches.Count == 0) return new SimChance(Low: 0, Truncated ? 1 : 0, Seen: false);
        bool Known(SimState state) => (state.Unmodelled == null && !Truncated) || (lasting && happens(state));
        var seen = Branches.Any(branch => Known(branch) && happens(branch));
        var total = Branches.Sum(branch => branch.Weight);
        if (total <= 0) return new SimChance(Low: 0, High: 0, seen);
        if (AnyChoices(Branches))
        {
            // A pick of the player's among them (decision #437): the least any way of picking gives, up to the most (with every unknown branch).
            var (least, most) = ChoiceBounds(Branches, branch => branch.Choices,
                branch => Known(branch) && happens(branch) ? branch.Weight : 0, branch => !Known(branch) || happens(branch) ? branch.Weight : 0);
            return new SimChance(Math.Min(1, least / total), Math.Min(1, most / total), seen);
        }
        var unknown = Branches.Where(branch => !Known(branch)).Sum(branch => branch.Weight);
        var chance = Branches.Where(branch => Known(branch) && happens(branch)).Sum(branch => branch.Weight) / total;
        return new SimChance(chance, Math.Min(1, chance + unknown / total), seen);
    }

    /// <summary>Some branch made a pick of the player's (SimState.Choices, decision #437). By index: no enumerator.</summary>
    internal static bool AnyChoices(IReadOnlyList<SimState> branches)
    {
        for (var i = 0; i < branches.Count; i++)
            if (branches[i].Choices.Count > 0) return true;
        return false;
    }

    /// <summary>
    /// The least and the most of a sum over branches where the player picks among some of them (decision #437: SimChoice): for each pick, every option's
    /// branches summed on their own (the picks they make after it the same way), and the option that gives the least (<paramref name="low"/>) or the most
    /// (<paramref name="high"/>) taken, times the options (each option's branches hold an equal share of the pick's weight). Branches with no pick add
    /// what they hold. Exact where every way of picking gives the same.
    /// </summary>
    internal static (double Low, double High) ChoiceBounds<T>(IReadOnlyList<T> items, Func<T, IReadOnlyList<SimChoice>> choicesOf, Func<T, double> low,
        Func<T, double> high) => ChoiceBounds(items, depth: 0, choicesOf, low, high);

    private static (double Low, double High) ChoiceBounds<T>(IReadOnlyList<T> items, int depth, Func<T, IReadOnlyList<SimChoice>> choicesOf, Func<T, double> low,
        Func<T, double> high)
    {
        double least = 0, most = 0;
        Dictionary<long, (int Options, SortedDictionary<int, List<T>> ByOption)>? picks = null;
        foreach (var item in items)
        {
            var choices = choicesOf(item);
            if (choices.Count <= depth)
            {
                least += low(item);
                most += high(item);
                continue;
            }
            var choice = choices[depth];
            picks ??= new();
            if (!picks.TryGetValue(choice.Point, out var pick)) picks[choice.Point] = pick = (choice.Options, new SortedDictionary<int, List<T>>());
            if (!pick.ByOption.TryGetValue(choice.Option, out var branches)) pick.ByOption[choice.Option] = branches = new List<T>();
            branches.Add(item);
        }
        if (picks == null) return (least, most);
        foreach (var (options, byOption) in picks.Values)
        {
            var pickLeast = double.MaxValue;
            var pickMost = double.MinValue;
            foreach (var branches in byOption.Values)
            {
                var (optionLeast, optionMost) = ChoiceBounds(branches, depth + 1, choicesOf, low, high);
                pickLeast = Math.Min(pickLeast, optionLeast);
                pickMost = Math.Max(pickMost, optionMost);
            }
            least += options * pickLeast;
            most += options * pickMost;
        }
        return (least, most);
    }

    /// <summary>
    /// The chance the play's log holds something (a warning tab's corner: decision #159), from every branch merged into each (Fired) up
    /// to some (FiredAny). A model that fired stays fired, so a branch the simulation couldn't follow past that point counts it (a dev
    /// review: Neow's Fury's hit on Personal Hive showed 0%?, its pick from your discard pile not modelled after the Dazed were made).
    /// </summary>
    public SimChance LoggedChance(Func<PlayLog, bool> fired) =>
        new(Chance(branch => fired(branch.Fired), lasting: true).Low, Chance(branch => fired(branch.FiredAny), lasting: true).High, Seen: true);

    // ---- the four questions every query below asks, each over the branches

    /// <summary>It holds in every branch, and the search finished (one stopped at a cap guarantees nothing it didn't reach).</summary>
    public bool InEvery(Func<SimState, bool> holds) => !Truncated && Branches.All(holds);

    /// <summary>It holds in some branch (a possibility: warnings need only one).</summary>
    public bool InSome(Func<SimState, bool> holds) => Branches.Any(holds);

    /// <summary>The smallest value over the branches (the guarantee for something good).</summary>
    public int Fewest(Func<SimState, int> valueOf) => Branches.Min(valueOf);

    /// <summary>The largest value over the branches (the worst case for something bad).</summary>
    public int Most(Func<SimState, int> valueOf) => Branches.Max(valueOf);

    /// <summary>Some branch has something not modelled (decision #92): what's shown carries the ?.</summary>
    /// <remarks>By index: the forecast's widgets read it every frame, and LINQ's Any boxed the list's enumerator each time (decision #177).</remarks>
    public bool AnyUnmodelled
    {
        get
        {
            for (var i = 0; i < Branches.Count; i++)
                if (Branches[i].Unmodelled != null) return true;
            return false;
        }
    }

    /// <summary>Why, over the branches: the gaps to model.</summary>
    public IReadOnlyList<string> UnmodelledReasons => Branches.Where(branch => branch.Unmodelled != null).Select(branch => branch.Unmodelled!).Distinct().ToList();

    /// <summary>The counts of the fight's log the branches couldn't follow and took at the board's number (SimState.BoardCountUsed, decision #675): diagnostics only.</summary>
    public IReadOnlyList<string> BoardCountsUsed => Branches.Where(branch => branch.BoardCountUsed != null).Select(branch => branch.BoardCountUsed!).Distinct().ToList();

    /// <summary>The chance the enemy dies before it acts.</summary>
    /// <remarks>A search stopped at a cap before the enemy turn (decision #107): an enemy already dead there counts (no revive comes
    /// before it acts), so the range's floor is the deaths already settled.</remarks>
    public SimChance DeadChanceRange(int enemyId) => Chance(branch => branch.Enemy(enemyId) is { DiedBeforeActing: true } || (Truncated && !branch.EnemyTurnNow && branch.Enemy(enemyId) is { Alive: false, StartedAlive: true }), lasting: true);

    /// <summary>
    /// The Death Skull's chance (decision #295): the enemy dies before it would act, dead then (DeadChanceRange) or brought straight back by its own
    /// death's code (the Waterfall Giant: SimEnemy.RevivedBeforeActing). The lethal tag keeps DeadChanceRange's meaning: dead when it would act.
    /// </summary>
    public SimChance DeathSkullChance(int enemyId) => Chance(branch => branch.Enemy(enemyId) is { } enemy && (enemy.DiedBeforeActing || enemy.RevivedBeforeActing)
        || (Truncated && !branch.EnemyTurnNow && branch.Enemy(enemyId) is { Alive: false, StartedAlive: true }), lasting: true);

    /// <summary>The chance the enemy turn kills you (nothing left to save you).</summary>
    public SimChance YouDieChance() => Chance(branch => branch.Died);

    /// <summary>
    /// What gives <paramref name="player"/> another turn before the enemies act (SimPlayer.ExtraTurnFrom, decision #319), when it does in every
    /// branch of a finished search; null otherwise (none, only in some, or a search stopped at its cap before the players' turn was over).
    /// </summary>
    public string? ExtraTurnFrom(int player)
    {
        if (Truncated || Branches.Count == 0) return null;
        var source = Branches[0].Player(player)?.ExtraTurnFrom;
        if (source == null) return null;
        for (var i = 1; i < Branches.Count; i++)
            if (Branches[i].Player(player)?.ExtraTurnFrom == null) return null;
        return source;
    }

    /// <summary>Some branch gives <paramref name="player"/> another turn before the enemies act (SimPlayer.ExtraTurnFrom).</summary>
    public bool ExtraTurnInSome(int player) => InSome(branch => branch.Player(player)?.ExtraTurnFrom != null);

    /// <summary>
    /// The simulator's work, the same on every machine (the performance tests limit these, not time): steps applied to the
    /// branch set, branches stepped over all steps, state copies, the most copies one step made, and the most states held at once.
    /// </summary>
    public int Steps, Stepped, Copies, MaxStepCopies, PeakHeld;

    /// <summary>
    /// The branch shown as the turn's outcome: the most HP you lose, then Osty; among those, the least block you'd have (a roll
    /// can decide your end-of-turn block: I Am Invincible on top of a draw pile whose order isn't known), so what's shown never
    /// counts block you might not get.
    /// </summary>
    public SimState Worst => Branches.OrderByDescending(branch => branch.Taken).ThenByDescending(branch => branch.OstyTaken).ThenBy(branch => branch.BlockAtEnemyTurn).First();
    public int TakenMin => Fewest(branch => branch.Taken);
    public int TakenMax => Most(branch => branch.Taken);
    public int OstyTakenMin => Fewest(branch => branch.OstyTaken);
    public int OstyTakenMax => Most(branch => branch.OstyTaken);
    /// <summary>Teammate k's HP lost: the worst branch and the best.</summary>
    public int TeammateTakenMax(int teammateIndex) => Most(branch => branch.Teammates[teammateIndex].Taken);
    public int TeammateTakenMin(int teammateIndex) => Fewest(branch => branch.Teammates[teammateIndex].Taken);
    /// <summary>What teammate k's Osty takes: the worst branch and the best.</summary>
    public int TeammateOstyTakenMax(int teammateIndex) => Most(branch => branch.Teammates[teammateIndex].OstyTaken);
    public int TeammateOstyTakenMin(int teammateIndex) => Fewest(branch => branch.Teammates[teammateIndex].OstyTaken);
    /// <summary>A payout decided where it's paid (SimState.Payouts: decision #239) held in every branch (the search finished) / in some branch.</summary>
    public bool PaidInEvery(string model, int? owner) => InEvery(branch => branch.Payouts.Has(SimKeys.Logged(model, owner)));
    public bool PaidInSome(string model, int? owner) => InSome(branch => branch.Payouts.Has(SimKeys.Logged(model, owner)));
    /// <summary>Teammate k in the branch where they lose the most HP: their Incoming Damage.</summary>
    public SimPlayer TeammateWorst(int teammateIndex) => Branches.Select(branch => branch.Teammates[teammateIndex]).OrderByDescending(player => player.Taken).First();

    /// <summary>
    /// Each attacking enemy's intent against you right after the play, before your end of turn (Play Preview): a hit's damage as the
    /// game would show it then (its Weak, Strength, your Vulnerable...), least and most over the play's branches, before the play,
    /// and whether the play kills it in every branch or some. Empty when the play's search didn't finish.
    /// </summary>
    public IReadOnlyDictionary<int, IntentAfterPlay> IntentsAfterPlay = new Dictionary<int, IntentAfterPlay>();

    /// <summary>Enemies the play itself kills (before your end of turn) in some branch / in every branch.</summary>
    public HashSet<int> KilledByPlayInAny = new();
    public HashSet<int> KilledByPlayInAll = new();
    /// <summary>The play breaks some enemy's block in every branch (Hand Drill).</summary>
    public bool PlayBreaksBlockInAll;
    /// <summary>
    /// Enemies stunned this turn as the play ends, in every branch (the play's own stun or an earlier one; decision #570): a stun judged on how the
    /// turn ends (StunnedInAll) that isn't here in every branch comes after the play in some (Shriek at its own poison tick).
    /// </summary>
    public HashSet<int> PlayStunnedInAll = new();
    /// <summary>Block gains during the play (each sets off Juggernaut): the most over branches.</summary>
    public int PlayBlockGainsMax;

    /// <summary>
    /// Stunned this turn (Burrowed, Flutter, Plow, Shriek, Imbalanced) for a turn of its, in every branch: alive when its move comes, the stun made
    /// there; or one gained after its move started (your Thorns taking a Terror Eel past Shriek as it attacks, Bowlbug Rock's Headbutt), which takes
    /// its next turn (decision #647), alive as the run ends. One that dies after it in the same turn loses no turn to it (decision #652).
    /// </summary>
    public bool StunnedInAll(int enemyId) => InEvery(branch => StunTakesATurn(branch.Enemy(enemyId)));

    private static bool StunTakesATurn(SimEnemy? enemy) => enemy is { StunnedThisTurn: true, DiedBeforeActing: false } && (enemy.StunMade || enemy.Alive);
    /// <summary>Its next move, rolled as your next turn starts, attacks in every branch / in some (SimEngine.NextMoveAttacks, decision #307).</summary>
    public bool NextAttacksInAll(int enemyId) => InEvery(branch => SimEngine.NextMoveAttacks(branch, enemyId) == true);
    public bool NextAttacksInSome(int enemyId) => InSome(branch => SimEngine.NextMoveAttacks(branch, enemyId) == true);
    /// <summary>A power on it killed it during your turn (KillStep: The Gambit) in every branch.</summary>
    public bool KilledByItsPowerInAll(int enemyId) => InEvery(branch => branch.Enemy(enemyId) is { KilledByItsPower: true });
    /// <summary>A model acted (its acting log or its code's flash: SimState.FiredAny, FlashedAny) in some branch, over the whole turn (its owner: SimKeys.Logged).</summary>
    public bool ActedInAny(string model, int? owner) => InSome(branch => Acted(branch, model, owner));

    /// <summary>A model acted in this branch, over the whole turn so far (its acting log or its code's flash).</summary>
    public static bool Acted(SimState branch, string model, int? owner) => branch.FiredAny.Has(SimKeys.Logged(model, owner)) || branch.FlashedAny.Has(SimKeys.Logged(model, owner));
    /// <summary>The play kills some enemy in every branch (not always the same one).</summary>
    public bool PlayKillsInAll;
    /// <summary>The play's HP loss of yours, in the branch where it's smallest (SimState.PlayHpReached, PlayHpLosses, PlayHpLost).</summary>
    public int PlayHpReachedMin, PlayHpLossesMin, PlayHpLostMin;

    /// <summary>
    /// Your HP and max HP as the play leaves them, in each of its branches right after it, with the branch's share of the rolls and whether it's known
    /// (no step not modelled): what a tab judged on the HP the play leaves you on reads (decision #432: Red Skull's Strength taken back by a heal past its
    /// threshold), exact though later branches merge or split. Empty with no play, or when the search stopped before the play was over.
    /// </summary>
    public IReadOnlyList<PlayEnd> PlayEnds = Array.Empty<PlayEnd>();

    /// <summary>One branch of the play as it leaves you (SimOutcome.PlayEnds).</summary>
    public readonly record struct PlayEnd(int Hp, int MaxHp, double Weight, bool Known)
    {
        /// <summary>The picks of the player's its branch made (SimState.Choices, decision #437).</summary>
        public IReadOnlyList<SimChoice> Choices { get; init; } = Array.Empty<SimChoice>();
    }

    /// <summary>
    /// The chance the play leaves you where <paramref name="holds"/> holds (PlayEnds), as Chance works one out: from the known branches up to those plus
    /// every unknown one; unknown when the search stopped before the play was over.
    /// </summary>
    public SimChance PlayEndChance(Func<PlayEnd, bool> holds)
    {
        if (PlayEnds.Count == 0) return new SimChance(Low: 0, Truncated ? 1 : 0, Seen: false);
        double total = 0, held = 0, unknown = 0;
        var seen = false;
        foreach (var end in PlayEnds)
        {
            total += end.Weight;
            if (!end.Known) unknown += end.Weight;
            else if (holds(end)) { held += end.Weight; seen = true; }
        }
        if (total <= 0) return new SimChance(Low: 0, High: 0, seen);
        if (PlayEnds.Any(end => end.Choices.Count > 0))
        {
            // A pick of the player's among them (decision #437): the least any way of picking gives, up to the most.
            var (least, most) = ChoiceBounds(PlayEnds, end => end.Choices, end => end.Known && holds(end) ? end.Weight : 0, end => !end.Known || holds(end) ? end.Weight : 0);
            return new SimChance(Math.Min(1, least / total), Math.Min(1, most / total), seen);
        }
        return new SimChance(held / total, Math.Min(1, (held + unknown) / total), seen);
    }
    /// <summary>What fired during the play (its log): the counts in every branch (smallest), and in some branch (largest).</summary>
    public NamedCounts PlayFiredEvery = NamedCounts.Empty, PlayFiredAny = NamedCounts.Empty;
    /// <summary>
    /// The powers the play changed in some branch, by class name (decision #479): on any creature, a pet's or one the play brought in, an amount, a Data or
    /// one of the power's own fields (a copy's, Impaled's arrows and hit counter) that differs from the start (SimEngine.PowersChanged). What the play
    /// audit holds a power's change in the game to, where it named the powers a play may touch. Empty with no play.
    /// </summary>
    public IReadOnlyCollection<string> PlayPowersChanged = Array.Empty<string>();
    /// <summary>Where read models' code flashed during the play (SimState.Flashed, decision #199): in every branch, and in some.</summary>
    public NamedCounts PlayFlashedEvery = NamedCounts.Empty, PlayFlashedAny = NamedCounts.Empty;
    /// <summary>The first hit of the card's attack on each enemy (enemy enemyId: damage), the same in every branch; empty when it isn't.</summary>
    public IReadOnlyDictionary<int, int> PlayFirstHits = System.Collections.Immutable.ImmutableSortedDictionary<int, int>.Empty;

    /// <summary>The enemy is dead before it acts in every branch.</summary>
    public bool DeadInAll(int enemyId) => InEvery(branch => branch.Enemy(enemyId) is { DiedBeforeActing: true }); // a death that happened stands, modelled past it or not
    public bool DeadInAny(int enemyId) => InSome(branch => branch.Enemy(enemyId) is { DiedBeforeActing: true });
    /// <summary>The chance it dies before acting (NaN when the search stopped at its cap: unknown).</summary>
    public double DeadChance(int enemyId)
    {
        if (Truncated) return double.NaN;
        // A pick of the player's (decision #437): a chance only where every way of picking gives the same.
        if (AnyChoices(Branches)) return DeadChanceRange(enemyId) is { Exact: true } exact ? exact.Low : double.NaN;
        var total = Branches.Sum(branch => branch.Weight);
        return total <= 0 ? double.NaN : Branches.Where(branch => branch.Enemy(enemyId) is { DiedBeforeActing: true }).Sum(branch => branch.Weight) / total;
    }

    /// <summary>Damage instances through its block during your turn: fewest and most over branches.</summary>
    public int UnblockedMin(int enemyId) => Fewest(branch => branch.Enemy(enemyId)?.UnblockedInstances ?? 0);
    public int UnblockedMax(int enemyId) => Most(branch => branch.Enemy(enemyId)?.UnblockedInstances ?? 0);

    /// <summary>The same, counted until your end of turn is over (not its turn): what the outcome audit sees in your end of turn.</summary>
    public int UnblockedAtTurnEndMin(int enemyId) => Fewest(branch => branch.Enemy(enemyId)?.UnblockedAtTurnEnd ?? 0);
    public int UnblockedAtTurnEndMax(int enemyId) => Most(branch => branch.Enemy(enemyId)?.UnblockedAtTurnEnd ?? 0);

    /// <summary>
    /// A read model's own Flash() ran (SimState.Flashed, decision #199), over the whole run, in every branch: what the forecast audit holds a power
    /// that acts in the enemy turn to (Imbalanced's, on its code's test).
    /// </summary>
    public bool FlashedInAll(string model, int? owner) => InEvery(branch => branch.Flashed.Has(SimKeys.Logged(model, owner)));
    /// <summary>A read model's own Flash() ran in some branch (SimState.FlashedAny).</summary>
    public bool FlashedInAny(string model, int? owner) => InSome(branch => branch.FlashedAny.Has(SimKeys.Logged(model, owner)));

    /// <summary>Its HP when your end of turn is over: lowest and highest over branches.</summary>
    public int HpAtTurnEndMin(int enemyId) => Fewest(branch => branch.Enemy(enemyId)?.HpAtTurnEnd ?? 0);
    public int HpAtTurnEndMax(int enemyId) => Most(branch => branch.Enemy(enemyId)?.HpAtTurnEnd ?? 0);
}

/// <summary>
/// The outcome simulator: plays a card (optionally), your end of turn, then the enemy turn, in the
/// game's order, on plain state. Every random target is explored as a branch (enemies killed
/// earlier aren't targets any more), and branches that end up identical are merged. Predictions
/// read guarantees ("in every branch") for good outcomes and possibilities ("in any branch") or
/// the worst branch for bad ones.
///
/// Order (v0.111.0 decompile, CombatManager.DoTurnEnd and the hooks it calls):
///  1. BeforeSideTurnEnd: Orichalcum (if you had no block), Plating, Cloak Clasp, Ripple Basin;
///     Hailstorm, The Bomb, Screaming Flagon, Stone Calendar (all enemies).
///  2. Orb passives, front first (Lightning: random enemy; Frost: block; Dark: grows its evoke;
///     Glass: every enemy, 1 less per trigger).
///  3. Cards in hand: Burn/Decay... (blockable), Bad Luck/Regret (HP loss); Ethereal cards exhaust
///     (Feel No Pain block, Charon's Ashes all enemies, Forgotten Soul random enemy).
///  4. Debuffs on you (Constrict, Magic Bomb, Disintegration; Demise).
///  5. AfterSideTurnEnd: Consuming Shadow evokes (last orb first), Parrying Shield (random enemy).
///  6. Enemy turn, enemy by enemy: poison tick, block cleared (unless Barricade), then each hit:
///     your Thorns before it, your block, Osty, HP-loss effects, then Flame Barrier and Reflect.
/// Every block gain runs its listeners' AfterBlockGained (Juggernaut on a random enemy, Beacon of Hope's share: read from their code).
/// </summary>
public static partial class SimEngine
{
    /// <summary>OrbQueue.maxCapacity: OrbCmd.AddSlots stops here.</summary>
    public const int MaxOrbSlots = 10;

    /// <summary>This card (none: just end the turn), then the end of the turn and the enemy turn, from the board as it is (decision #28).</summary>
    public static SimOutcome Run(SimState start, SimPlay? play = null) => Run(start, play == null ? null : SimScript.Of(play), work: null);

    public static SimOutcome Run(SimState start, SimScript play) => Run(start, play, work: null);

    /// <summary>
    /// One search (decision #107): every step advances all branches together, and branches that reach the same state merge
    /// (adding their shares of the rolls), so the work grows with the distinct states, not the orders of random targets. Bounded by
    /// the memory cap (SimWork.Hold): past it the search stops where it is, and the outcome is Truncated. <paramref name="work"/>
    /// carries the cancellation and the background gate (SimJob). <paramref name="playOnly"/>: the play and its own results alone, no end of
    /// turn or enemy turn after it (a potion's use for its tags: decision #318); its branches are the states right after the play.
    /// </summary>
    internal static SimOutcome Run(SimState start, SimScript? play, SimWork? work, bool playOnly = false)
    {
        work ??= new SimWork();
        var first = SimState.StartOfRun(start, work);
        MarkUnread(first);
        var branches = new BranchSet(first);
        var aliveAtStart = new List<int>(start.Enemies.Count);
        foreach (var enemy in start.Enemies) if (enemy.Alive) aliveAtStart.Add(enemy.Id);
        SimOutcome? outcome = null;
        try
        {
            try
            {
                if (play != null) RunScript(branches, play);
                AutoPlaysHeldToTheEnd(branches);
                // The play is over in every branch: its own results are exact from here, even if the end of turn hits the cap.
                outcome = PlayResults(branches.States, start, aliveAtStart, complete: true);
                if (play != null) outcome.PlayEnds = PlayEndsOf(branches.States);
                if (play != null) outcome.PlayPowersChanged = PowersChanged(start, branches.States);
                if (!playOnly)
                {
                    // A play that won the fight has no end of turn after it, nor an enemy turn (decision #301).
                    Fighting(branches, static fighting => AutoPostPlay(fighting));
                    EndOfTurn(branches);
                    Fighting(branches, static fighting => EnemyTurnStart(fighting));
                    // The enemy turn of a branch whose fight is over moves no one (each move asks FightEnding first): it only marks the dead.
                    PickTheirSpawns(branches);
                    EnemyTurn(branches);
                    // Then the enemies' side's turn ends, while the fight goes on (CombatManager.ExecuteEnemyTurn: EndEnemyTurn after the last move).
                    Fighting(branches, static fighting => EnemyTurnEnd(fighting));
                    foreach (var branch in branches.States) TurnEndBlockBack(branch); // not a step of the search: no work counted
                }
            }
            catch (SimCapped)
            {
                foreach (var branch in branches.States) { TurnEndBlockBack(branch); branch.SideEnding = TurnSide.None; TheirTurnEndUnknownApart(branch); }
                // Stopped at a cap: the branches where it stopped, each part-way through (BranchSet keeps them whole).
                outcome ??= PlayResults(branches.States, start, aliveAtStart, complete: false);
                outcome.Truncated = true;
                outcome.CapHit = work.CapHit ?? "the work cap";
            }
            outcome.Branches = Detached(branches.States);
            work.EndStep();
            outcome.Steps = work.Steps;
            outcome.Stepped = work.Stepped;
            outcome.Copies = work.Copies;
            outcome.MaxStepCopies = work.MaxStepCopies;
            outcome.PeakHeld = work.PeakHeld;
            return outcome;
        }
        finally
        {
            work.Release();
        }
    }

    /// <summary>Your HP and max HP in each branch right after the play (SimOutcome.PlayEnds): one small array per simulation with a play, off the frame.</summary>
    private static SimOutcome.PlayEnd[] PlayEndsOf(List<SimState> states)
    {
        var ends = new SimOutcome.PlayEnd[states.Count];
        for (var i = 0; i < states.Count; i++)
            ends[i] = new SimOutcome.PlayEnd(states[i].You.Hp, states[i].You.MaxHp, states[i].Weight, Known: states[i].Unmodelled == null) { Choices = states[i].Choices };
        return ends;
    }

    /// <summary>
    /// The powers a play changed in some branch (SimOutcome.PlayPowersChanged, decision #479), by class name: each creature's powers right after the play
    /// against the start (yours, each teammate's, their pets', each enemy's, one the play brought in against none), an entry whose amount or Data differs,
    /// and a field of a power's own (its key's model a power on that creature before or after: a copy's arrows and hit counter) that differs. Sets shared
    /// with the start are skipped by reference; nothing is allocated where no power changed.
    /// </summary>
    private static IReadOnlyCollection<string> PowersChanged(SimState start, List<SimState> states)
    {
        List<string>? changed = null;
        foreach (var branch in states)
        {
            // One that landed and went in the play (decision #859: Impaled on a target Explosive Arrows kills) is no difference on the board after it.
            foreach (var landed in branch.PowersLanded)
                if (changed?.Contains(landed) != true) (changed ??= new List<string>()).Add(landed);
            PowersChangedOn(start.You.Powers, branch.You.Powers, start.You.Fields, branch.You.Fields, ref changed);
            PowersChangedOn(start.You.OstyPowers, branch.You.OstyPowers, NamedCounts.Empty, NamedCounts.Empty, ref changed);
            PowersChangedOn(start.You.WuppyPowers, branch.You.WuppyPowers, NamedCounts.Empty, NamedCounts.Empty, ref changed);
            for (var i = 0; i < branch.Teammates.Count; i++)
            {
                var before = i < start.Teammates.Count ? start.Teammates[i] : null;
                var after = branch.Teammates[i];
                PowersChangedOn(before?.Powers ?? PowerSet.Empty, after.Powers, before?.Fields ?? NamedCounts.Empty, after.Fields, ref changed);
                PowersChangedOn(before?.OstyPowers ?? PowerSet.Empty, after.OstyPowers, NamedCounts.Empty, NamedCounts.Empty, ref changed);
                PowersChangedOn(before?.WuppyPowers ?? PowerSet.Empty, after.WuppyPowers, NamedCounts.Empty, NamedCounts.Empty, ref changed);
            }
            foreach (var enemy in branch.Enemies)
            {
                var before = start.Enemy(enemy.Id);
                PowersChangedOn(before?.Powers ?? PowerSet.Empty, enemy.Powers, before?.Fields ?? NamedCounts.Empty, enemy.Fields, ref changed);
            }
        }
        return changed ?? (IReadOnlyCollection<string>)Array.Empty<string>();
    }

    /// <summary>One creature's power changes (PowersChanged): its entries and its powers' own fields, before against after, added to <paramref name="changed"/>.</summary>
    private static void PowersChangedOn(PowerSet before, PowerSet after, NamedCounts fieldsBefore, NamedCounts fieldsAfter, ref List<string>? changed)
    {
        static void Add(ref List<string>? into, string name)
        {
            into ??= new List<string>();
            if (!into.Contains(name)) into.Add(name);
        }
        if (!ReferenceEquals(before, after))
        {
            foreach (var entry in after.Items)
                if (!before.Has(entry.Name) || before[entry.Name] != entry.Amount || before.DataOf(entry.Name) != entry.Data) Add(ref changed, entry.Name.Name);
            foreach (var entry in before.Items)
                if (!after.Has(entry.Name)) Add(ref changed, entry.Name.Name);
        }
        if (ReferenceEquals(fieldsBefore, fieldsAfter)) return;
        foreach (var entry in fieldsAfter.Items)
            if (fieldsBefore[entry.Name] != entry.Amount || fieldsBefore.DataOf(entry.Name) != entry.Data)
                if (FieldsPower(entry.Name, before, after) is { } power) Add(ref changed, power);
        foreach (var entry in fieldsBefore.Items)
            if (!fieldsAfter.Has(entry.Name) && FieldsPower(entry.Name, before, after) is { } power) Add(ref changed, power);
    }

    /// <summary>The power a field key belongs to (its model's name, a power on the creature before or after); null for any other field.</summary>
    private static string? FieldsPower(string key, PowerSet before, PowerSet after)
    {
        var end = key.IndexOfAny(FieldModelEnds);
        if (end <= 0) return null;
        var model = key.AsSpan(0, end);
        foreach (var entry in after.Items) if (model.SequenceEqual(entry.Name.Name)) return entry.Name.Name;
        foreach (var entry in before.Items) if (model.SequenceEqual(entry.Name.Name)) return entry.Name.Name;
        return null;
    }

    /// <summary>Where a field key's model name ends: "Model.Field", "Model@copy.Field", "Model.data&gt;id" (SimKeys, ReadModel.FieldKey).</summary>
    private static readonly char[] FieldModelEnds = { '.', '@', '>' };

    /// <summary>
    /// The play's own results over its branches (kills, block breaks and gains, reactions, its log). Not <paramref name="complete"/>
    /// (the search stopped before the play was over): only what can happen in some branch, no guarantees.
    /// </summary>
    private static SimOutcome PlayResults(List<SimState> states, SimState start, List<int> aliveAtStart, bool complete)
    {
        // Loops, not LINQ: worked out once a search, every turn forecast's included (decision #544); the same values in the same orders as before.
        // Kills during the play itself (its hits, orbs, procs, Juggernaut), for kill-reactive tabs: in some branch (each branch's in turn, in the order
        // of the enemies alive at the start), in every branch (in that order), and some kill in every branch.
        var killedInAny = new HashSet<int>();
        var killsInEvery = complete && states.Count > 0;
        foreach (var branch in states)
        {
            var killedHere = false;
            foreach (var id in aliveAtStart)
                if (branch.Enemy(id) is not { Died: false })
                {
                    killedInAny.Add(id);
                    killedHere = true;
                }
            killsInEvery &= killedHere;
        }
        var killedInAll = new HashSet<int>();
        if (complete && states.Count > 0)
            foreach (var id in aliveAtStart)
                if (KilledInEvery(states, id)) killedInAll.Add(id);
        // Enemies stunned as the play ends, in every branch.
        var stunnedInAll = new HashSet<int>();
        if (complete && states.Count > 0)
            foreach (var enemy in states[0].Enemies)
            {
                var stunned = true;
                foreach (var branch in states)
                    if (branch.Enemy(enemy.Id) is not { StunnedThisTurn: true }) { stunned = false; break; }
                if (stunned) stunnedInAll.Add(enemy.Id);
            }
        // Some enemy's block broken by the play, in every branch (Hand Drill).
        var breaksBlock = complete;
        if (complete)
            foreach (var branch in states)
                if (!BreaksBlock(branch, start)) { breaksBlock = false; break; }
        // Block gains during the play (each sets off Juggernaut): the most in any branch.
        var gainsMax = 0;
        for (var i = 0; i < states.Count; i++)
        {
            var gains = states[i].You.BlockGains - start.You.BlockGains;
            gainsMax = i == 0 ? gains : Math.Max(gainsMax, gains);
        }
        // The least in any branch, once the play is over in every branch.
        int hpReached = 0, hpLosses = 0, hpLost = 0;
        if (complete)
            for (var i = 0; i < states.Count; i++)
            {
                var branch = states[i];
                hpReached = i == 0 ? branch.PlayHpReached : Math.Min(hpReached, branch.PlayHpReached);
                hpLosses = i == 0 ? branch.PlayHpLosses : Math.Min(hpLosses, branch.PlayHpLosses);
                hpLost = i == 0 ? branch.PlayHpLost : Math.Min(hpLost, branch.PlayHpLost);
            }
        // The play's log over its branches: in every branch (each merged one keeps its smallest), and in some branch.
        var everyLog = complete && states.Count > 0;
        var firedEvery = everyLog ? states[0].Fired : PlayLog.Empty;
        var flashedEvery = everyLog ? states[0].Flashed : PlayLog.Empty;
        var firedAny = PlayLog.Empty;
        var flashedAny = PlayLog.Empty;
        for (var i = 0; i < states.Count; i++)
        {
            var branch = states[i];
            if (everyLog && i > 0)
            {
                firedEvery = SimState.MergeLog(firedEvery, branch.Fired, every: true);
                flashedEvery = SimState.MergeLog(flashedEvery, branch.Flashed, every: true);
            }
            firedAny = SimState.MergeLog(firedAny, branch.FiredAny, every: false);
            flashedAny = SimState.MergeLog(flashedAny, branch.FlashedAny, every: false);
        }
        // The first hit of the card's attack on each enemy, when nothing random came before it (the damage-formula audit).
        var firstHits = System.Collections.Immutable.ImmutableSortedDictionary<int, int>.Empty;
        if (complete && states.Count > 0)
        {
            firstHits = states[0].FirstHits;
            foreach (var branch in states)
                if (!ReferenceEquals(branch.FirstHits, states[0].FirstHits) && !branch.FirstHits.SequenceEqual(states[0].FirstHits))
                {
                    firstHits = System.Collections.Immutable.ImmutableSortedDictionary<int, int>.Empty;
                    break;
                }
        }
        return new SimOutcome
        {
            KilledByPlayInAny = killedInAny,
            KilledByPlayInAll = killedInAll,
            PlayKillsInAll = killsInEvery,
            PlayBreaksBlockInAll = breaksBlock,
            PlayStunnedInAll = stunnedInAll,
            PlayBlockGainsMax = gainsMax,
            PlayHpReachedMin = hpReached,
            PlayHpLossesMin = hpLosses,
            PlayHpLostMin = hpLost,
            PlayFiredEvery = firedEvery.Counts,
            PlayFiredAny = firedAny.Counts,
            PlayFlashedEvery = flashedEvery.Counts,
            PlayFlashedAny = flashedAny.Counts,
            PlayFirstHits = firstHits,
            IntentsAfterPlay = complete ? IntentsAfter(states, start) : new Dictionary<int, IntentAfterPlay>(),
        };
    }

    /// <summary>The enemy <paramref name="id"/> is dead or gone in every branch (PlayResults).</summary>
    private static bool KilledInEvery(List<SimState> states, int id)
    {
        foreach (var branch in states)
            if (branch.Enemy(id) is { Died: false }) return false;
        return true;
    }

    /// <summary>Some enemy's block is broken in this branch that wasn't at the start (PlayResults: Hand Drill).</summary>
    private static bool BreaksBlock(SimState branch, SimState start)
    {
        foreach (var enemy in branch.Enemies)
            if (enemy.BlockBroken && start.Enemy(enemy.Id) is { BlockBroken: false }) return true;
        return false;
    }

    /// <summary>
    /// Each attacking enemy's hit on you as its intent reads right after the play, in every branch (SimOutcome.IntentsAfterPlay):
    /// the intent's own numbers through the damage math (IntentDamage), as the game recalculates the intent it shows.
    /// </summary>
    private static Dictionary<int, IntentAfterPlay> IntentsAfter(List<SimState> states, SimState start)
    {
        var result = new Dictionary<int, IntentAfterPlay>();
        if (states.Count == 0) return result;
        foreach (var enemy in start.Enemies)
        {
            if (!enemy.Alive || enemy.Intent is not { Count: > 0 }) continue;
            var before = IntentDamage(start, enemy, hit: 0, Who.You);
            int? least = null, most = null;
            var dead = 0;
            foreach (var branch in states)
            {
                var after = branch.Enemy(enemy.Id);
                if (after is not { Alive: true })
                {
                    dead++;
                    continue;
                }
                var amount = HitOnYouAfterPlay(branch, after);
                least = least == null ? amount : Math.Min(least.Value, amount);
                most = most == null ? amount : Math.Max(most.Value, amount);
            }
            result[enemy.Id] = new IntentAfterPlay(before, least ?? 0, most ?? 0, enemy.Intent.Count, DeadInAll: dead == states.Count, DeadInSome: dead > 0);
        }
        return result;
    }

    /// <summary>
    /// An enemy's first hit on you as its intent reads after the play: its intent's through the damage math; once a move the play set took the intent
    /// away (SetMove: the Waterfall Giant Steam Eruption brings back About to Blow), that move's hits as its turn deals them, none (0) for a move that
    /// doesn't attack.
    /// </summary>
    private static int HitOnYouAfterPlay(SimState branch, SimEnemy enemy) =>
        enemy.Intent is { Count: > 0 } ? IntentDamage(branch, enemy, hit: 0, Who.You) : enemy.Hits.Count > 0 ? enemy.Hits[0] : 0;

    // ------------------------------------------------------------------ branching

    /// <summary>
    /// A pick its player makes (decision #437): each of the <paramref name="offered"/> options followed as its own branches (<paramref name="each"/> on a
    /// copy, the option's number given), each with an equal share of the state's weight and the pick recorded (SimState.Choices: the state's key as it
    /// was made, the option), so a chance over them is the least and the most any way of picking gives, and their branches never merge. One option: no
    /// pick to make.
    /// </summary>
    /// <remarks>
    /// <paramref name="offered"/>: what each option is (null: another card), so where the game shows the picks you made (SimState.MadePicks: the play
    /// audit's, decision #438) only the options they match are followed: one, the pick made; more, a pick still yours among them; none, unknown (the
    /// simulation can't tell which option you took). Each option is matched to a card of a choice the game logged, in order: the next unmatched card
    /// of the choice the last pick matched in, or of a later one (a choice the game logged that no pick here stands for is passed over).
    /// </remarks>
    internal static IEnumerable<SimState> Choose(SimState state, IReadOnlyList<SimChoiceOption?> offered, Func<SimState, int, IEnumerable<SimState>> each)
    {
        if (state.MadePicks == null || offered.Count == 0) return ChooseAmong(state, offered.Count, each);
        if (offered.Count == 1)
        {
            // One way: the pick takes it, and the card the game shows for it is matched like any (decision #443: a branch that picked the same cards in
            // another order has matched as many), so a later pick isn't offered it again.
            var only = MadeMatch(state, offered, option: 0);
            if (only == null)
            {
                state.Unmodelled ??= PickNotOffered;
                return new[] { state };
            }
            (state.MadePickAt, state.MadePickUsed) = (only.Value.At, only.Value.Used);
            return each(state, 0);
        }
        List<(int Option, int At, long Used)>? matched = null;
        for (var option = 0; option < offered.Count; option++)
            if (MadeMatch(state, offered, option) is { } match) (matched ??= new()).Add((option, match.At, match.Used));
        if (matched == null)
        {
            state.Unmodelled ??= PickNotOffered;
            return new[] { state };
        }
        return ChooseAmong(state, matched.Count, (branch, index) =>
        {
            (branch.MadePickAt, branch.MadePickUsed) = (matched[index].At, matched[index].Used);
            return each(branch, matched[index].Option);
        });
    }

    internal const string PickNotOffered = "the card you picked inside the play is none of the cards the simulation offered its pick";

    /// <summary>
    /// The card of a choice the game logged (SimState.MadePicks) that option <paramref name="option"/> of <paramref name="offered"/> matches, from where the
    /// branch's picks have matched so far: the choice it's in and that choice's cards matched with it; null where none is.
    /// </summary>
    private static (int At, long Used)? MadeMatch(SimState state, IReadOnlyList<SimChoiceOption?> offered, int option)
    {
        var made = state.MadePicks!;
        for (var at = state.MadePickAt; at < made.Count; at++)
        {
            var used = at == state.MadePickAt ? state.MadePickUsed : 0;
            var cards = made[at];
            for (var cardIndex = 0; cardIndex < cards.Count && cardIndex < 64; cardIndex++)
            {
                if ((used & (1L << cardIndex)) != 0) continue;
                var card = cards[cardIndex];
                // Another card: one none of the offered options is.
                var isIt = offered[option] is { } kind ? kind.Is(card) : !offered.Any(other => other != null && other.Is(card));
                if (isIt) return (at, used | (1L << cardIndex));
            }
        }
        return null;
    }

    /// <summary>Choose's branches: each of <paramref name="options"/> on a copy with its share of the weight and the pick recorded; one option, no pick.</summary>
    private static IEnumerable<SimState> ChooseAmong(SimState state, int options, Func<SimState, int, IEnumerable<SimState>> each)
    {
        if (options <= 1) return each(state, 0);
        var point = state.Key();
        var result = new List<SimState>();
        var weight = state.Weight / options;
        var choices = state.Choices;
        for (var option = 0; option < options; option++)
        {
            var branch = state.Branch(last: option == options - 1);
            branch.Weight = weight;
            branch.Choices = [..choices, new SimChoice(point, option, options)];
            result.AddRange(each(branch, option));
        }
        return result;
    }

    /// <summary>
    /// Ways of picking that end the same are one (decision #443). A way of picking (every branch whose picks, SimState.Choices, are one path, none picking
    /// again after it) whose branches are, apart from their picks (SimState.KeyApartFromChoices), another way's, each with the same share of its way's
    /// rolls, where the two ways part at a pick both made and no roll comes between that pick and either one's last, adds nothing a pick can reach:
    /// whatever the player picks, the other way gives the same. So it's left out, its logs merged into the other's, and its last pick has one option
    /// fewer: the pick's other options' branches take its share (each option still holds an equal share of the pick's weight) and, one option left, the
    /// pick isn't recorded. SimOutcome.ChoiceBounds gives what it gave, from fewer branches. Two orders of picking the same cards (Prepared+, Hidden
    /// Daggers) end so; a way equal to another only after some of its rolls stays, since a way is compared whole. Where the picks you made are known
    /// (decision #438), how far a branch matched them is in its key, so a way left is the same as you picked.
    /// </summary>
    internal static List<SimState> MergeEqualPicks(List<SimState> states)
    {
        if (states.Count < 2 || !SimOutcome.AnyChoices(states)) return states;
        var keys = new List<long>(states.Count);
        var distinct = new HashSet<long>();
        var anySame = false;
        for (var i = 0; i < states.Count; i++)
        {
            var picked = states[i].Choices.Count > 0;
            keys.Add(picked ? states[i].KeyApartFromChoices() : 0);
            if (picked && !distinct.Add(keys[i])) anySame = true;
        }
        // Ways that end the same hold the same states: none alike, nothing to merge.
        if (!anySame) return states;
        var merged = false;
        while (LeaveOutEqualWay(states, keys)) merged = true;
        if (!merged) return states;
        // A way whose pick lost its record may now be the same branch as another (the same state, the same picks): merged as a step's are.
        var next = new List<SimState>(states.Count);
        var seen = new Dictionary<long, SimState>();
        foreach (var state in states) Merge(next, seen, state);
        return next;
    }

    /// <summary>
    /// A way of picking (MergeEqualPicks): the branches whose picks are one path, and how each ends: its key apart from its picks and its share of the
    /// way's rolls (its weight times each pick's options along the path, so ways reached through picks of different sizes compare alike).
    /// </summary>
    private sealed record PickedWay(IReadOnlyList<SimChoice> Path, List<int> Branches, List<(long Key, double Share)> Ends)
    {
        /// <summary>The states it ends in, as one number: two ways that end the same have the same one, so only those are compared (hundreds of ways otherwise, each with every other).</summary>
        public long EndsKey;
    }

    /// <summary>One way MergeEqualPicks leaves out, if there is one (<paramref name="keys"/>: each branch's key apart from its picks, kept in step).</summary>
    private static bool LeaveOutEqualWay(List<SimState> states, List<long> keys)
    {
        var ways = WholeWays(states, keys);
        var alike = new Dictionary<long, List<PickedWay>>(ways.Count);
        foreach (var way in ways)
            if (alike.TryGetValue(way.EndsKey, out var same)) same.Add(way);
            else alike[way.EndsKey] = new List<PickedWay> { way };
        if (alike.Count == ways.Count) return false;
        foreach (var left in ways)
        {
            var same = alike[left.EndsKey];
            if (same.Count < 2) continue;
            foreach (var other in same)
            {
                if (ReferenceEquals(other, left) || !SameEnds(left, other) || !Parted(states, left.Path, other.Path)) continue;
                LeaveOut(states, keys, left, other);
                return true;
            }
        }
        return false;
    }

    /// <summary>The first so many picks of a path, as one number.</summary>
    private static long PathKey(IReadOnlyList<SimChoice> path, int length)
    {
        var key = new BranchKey();
        for (var i = 0; i < length; i++) { key.Add(path[i].Point); key.Add(path[i].Option); }
        return key.Value;
    }

    /// <summary>The ways of picking among the branches that are whole here: no branch picks again after one.</summary>
    private static List<PickedWay> WholeWays(List<SimState> states, List<long> keys)
    {
        var ways = new List<PickedWay>();
        var byPath = new Dictionary<long, PickedWay>();
        for (var i = 0; i < states.Count; i++)
        {
            var path = states[i].Choices;
            if (path.Count == 0) continue;
            var pathKey = PathKey(path, path.Count);
            if (!byPath.TryGetValue(pathKey, out var way)) ways.Add(byPath[pathKey] = way = new PickedWay(path, new List<int>(), new List<(long Key, double Share)>()));
            way.Branches.Add(i);
            way.Ends.Add((keys[i], ShareOfItsWay(states[i])));
        }
        if (ways.Count < 2) return ways;
        var goneOn = new HashSet<PickedWay>(ReferenceEqualityComparer.Instance);
        foreach (var way in ways)
            for (var length = 1; length < way.Path.Count; length++)
                if (byPath.TryGetValue(PathKey(way.Path, length), out var shorter)) goneOn.Add(shorter);
        var whole = goneOn.Count == 0 ? ways : ways.Where(way => !goneOn.Contains(way)).ToList();
        foreach (var way in whole)
        {
            way.Ends.Sort((first, second) => first.Key.CompareTo(second.Key));
            var ends = new BranchKey();
            foreach (var (key, _) in way.Ends) ends.Add(key);
            way.EndsKey = ends.Value;
        }
        return whole;
    }

    /// <summary>
    /// A branch's share of its way of picking's rolls: its weight times each pick's options along its path (the ways of picking hold equal shares of their
    /// branch's weight, decision #437, which this takes back out), so branches reached through picks of different sizes compare alike. Its weight where it
    /// made no pick.
    /// </summary>
    internal static double ShareOfItsWay(SimState state)
    {
        var share = state.Weight;
        var path = state.Choices;
        for (var depth = 0; depth < path.Count; depth++) share *= path[depth].Options;
        return share;
    }

    /// <summary>Two ways end the same: the same states (apart from their picks), each with the same share of its way's rolls.</summary>
    private static bool SameEnds(PickedWay way, PickedWay other)
    {
        if (way.Ends.Count != other.Ends.Count) return false;
        for (var i = 0; i < way.Ends.Count; i++)
        {
            var (key, share) = way.Ends[i];
            var (otherKey, otherShare) = other.Ends[i];
            if (key != otherKey || Math.Abs(share - otherShare) > 1e-9 * Math.Max(share, otherShare)) return false;
        }
        return true;
    }

    /// <summary>
    /// Two ways part at a pick both made, taking different options of it, and from there to each one's last pick every branch past a pick goes on to
    /// the next (no roll between): whatever the player picks there, the least or the most the picks give is over both (MergeEqualPicks).
    /// </summary>
    private static bool Parted(List<SimState> states, IReadOnlyList<SimChoice> path, IReadOnlyList<SimChoice> otherPath)
    {
        var common = 0;
        while (common < path.Count && common < otherPath.Count && path[common] == otherPath[common]) common++;
        if (common >= path.Count || common >= otherPath.Count || otherPath[common].Point != path[common].Point) return false;
        for (var depth = common + 1; depth < path.Count; depth++)
            if (!AllGoOn(states, path, depth)) return false;
        for (var depth = common + 1; depth < otherPath.Count; depth++)
            if (!AllGoOn(states, otherPath, depth)) return false;
        return true;
    }

    /// <summary>Every branch that made the picks of <paramref name="path"/> before <paramref name="depth"/> made its pick at depth next (none ended or rolled first).</summary>
    private static bool AllGoOn(List<SimState> states, IReadOnlyList<SimChoice> path, int depth)
    {
        for (var i = 0; i < states.Count; i++)
        {
            var choices = states[i].Choices;
            if (HasPrefix(choices, path, depth) && (choices.Count <= depth || choices[depth].Point != path[depth].Point)) return false;
        }
        return true;
    }

    private static bool HasPrefix(IReadOnlyList<SimChoice> choices, IReadOnlyList<SimChoice> path, int length)
    {
        if (choices.Count < length) return false;
        for (var i = 0; i < length; i++)
            if (choices[i] != path[i]) return false;
        return true;
    }

    /// <summary>
    /// A way left out of its last pick (MergeEqualPicks): its branches' logs merged into <paramref name="kept"/>'s branches of the same state (a log is
    /// held over every branch), and the pick's other options' branches take its share, renumbered among one option fewer; one option left, the pick
    /// isn't recorded on them.
    /// </summary>
    private static void LeaveOut(List<SimState> states, List<long> keys, PickedWay way, PickedWay kept)
    {
        var path = way.Path;
        var at = path.Count - 1;
        var pick = path[at];
        foreach (var index in way.Branches)
            foreach (var other in kept.Branches)
                if (keys[other] == keys[index]) { states[other].MergeResults(states[index]); break; }
        for (var i = way.Branches.Count - 1; i >= 0; i--)
        {
            states.RemoveAt(way.Branches[i]);
            keys.RemoveAt(way.Branches[i]);
        }
        var options = pick.Options - 1;
        foreach (var state in states)
        {
            var choices = state.Choices;
            if (!HasPrefix(choices, path, at) || choices.Count <= at || choices[at].Point != pick.Point) continue;
            state.Weight = state.Weight * pick.Options / options;
            var next = new List<SimChoice>(choices);
            if (options == 1) next.RemoveAt(at);
            else next[at] = new SimChoice(pick.Point, choices[at].Option > pick.Option ? choices[at].Option - 1 : choices[at].Option, options);
            state.Choices = next.ToArray();
        }
    }

    /// <summary>
    /// Chains a branching effect inside one step (several random hits of one proc, a model's hook after another's,
    /// Forgotten Soul after Feel No Pain): identical results merge, as between steps.
    /// </summary>
    internal static List<SimState> Then(IEnumerable<SimState> states, Func<SimState, IEnumerable<SimState>> step)
    {
        // Lists are walked by index and the merge table is made at the second branch: most chains run on one branch and leave one, and this is
        // run for every listener of every hook, so neither an enumerator nor a table is made for them.
        var next = new List<SimState>();
        var seen = new BranchMerge();
        if (states is IReadOnlyList<SimState> list)
            for (var i = 0; i < list.Count; i++)
            {
                MergeAll(next, ref seen, step(list[i]));
                AskRoom(next, list.Count - i - 1);
            }
        else
            foreach (var state in states)
            {
                MergeAll(next, ref seen, step(state));
                AskRoom(next, left: 0);
            }
        return next;
    }

    /// <summary>
    /// A chain inside one step that has made many branches asks the memory cap as it goes (decision #676: SimWork.Room), with the ones it has still to
    /// step: past it the search stops, its step's branch kept as far as it got (BranchSet.Each), as at the work cap.
    /// </summary>
    private static void AskRoom(List<SimState> next, int left)
    {
        if (next.Count + left < SimWork.RoomAskedFrom) return;
        var work = next[0].Work;
        if (work == null) return;
        if (!work.Room(next.Count + left)) throw new SimCapped();
    }

    /// <summary>One branch's results merged, as Then merges them: Then on that one branch, with no closure.</summary>
    internal static List<SimState> Merged(IEnumerable<SimState> branches)
    {
        var next = new List<SimState>();
        var seen = new BranchMerge();
        MergeAll(next, ref seen, branches);
        return next;
    }

    internal static void MergeAll(List<SimState> next, ref BranchMerge seen, IEnumerable<SimState> branches)
    {
        if (branches is IReadOnlyList<SimState> list)
            for (var i = 0; i < list.Count; i++) seen.Add(next, list[i]);
        else
            foreach (var branch in branches) seen.Add(next, branch);
    }

    /// <summary>Merge, with nothing keyed until a second branch comes (the first is keyed then: nothing changes it in between).</summary>
    internal static void MergeLater(List<SimState> next, ref BranchMerge seen, SimState state) => seen.Add(next, state);

    /// <summary>Adds a branch to a step's results, or merges it into the identical one there (both shares of the rolls).</summary>
    private static void Merge(List<SimState> next, Dictionary<long, SimState> seen, SimState state)
    {
        var key = state.Key();
        if (seen.TryGetValue(key, out var same))
        {
            MergeInto(same, state);
            return;
        }
        seen[key] = state;
        next.Add(state);
    }

    /// <summary>A branch merged into the identical one already kept: both shares of the rolls.</summary>
    private static void MergeInto(SimState same, SimState state)
    {
        same.Weight += state.Weight;
        same.MergeResults(state); // not in the key: the guarantee is the smallest
    }

    /// <summary>
    /// A listener's result that left its one branch as it found it (a read model's hook none of whose steps ran, its tests changing nothing: ReadModel.RunInOrder).
    /// Over branches already merged, a merge after such a listener would find nothing to merge, so a hook's listener loop and a read model's steps pass it over
    /// (decision #561). One branch, as any result; made only where the run made its one-branch list anyway.
    /// </summary>
    internal sealed class Untouched : IReadOnlyList<SimState>
    {
        private readonly SimState _state;

        public Untouched(SimState state) => _state = state;

        public SimState this[int index] => index == 0 ? _state : throw new ArgumentOutOfRangeException(nameof(index));

        public int Count => 1;

        public IEnumerator<SimState> GetEnumerator()
        {
            yield return _state;
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>
    /// The merge table of a chain inside a step (Then, a hook's listeners, a read model's steps and loops), on the stack of the one that merges: the keys of its
    /// first branches kept in place (a chain leaves a few: a roll's targets), a table made only past them (decision #561). Branches merge exactly as a
    /// table merges them: one is kept in its place, the identical ones after it added to it. Nothing is keyed while one branch has come.
    /// </summary>
    internal struct BranchMerge
    {
        private const int InPlace = 8;
        private InPlaceKeys _keys;
        /// <summary>How many of the results are keyed in place (all of them, once a second has come, until a table takes over).</summary>
        private int _count;
        private Dictionary<long, SimState>? _table;

        [System.Runtime.CompilerServices.InlineArray(InPlace)]
        private struct InPlaceKeys
        {
            private long _first;
        }

        /// <summary>Adds <paramref name="state"/> to <paramref name="next"/> (the results so far, all merged through this), or merges it into the identical one there.</summary>
        public void Add(List<SimState> next, SimState state)
        {
            if (_table != null)
            {
                Merge(next, _table, state);
                return;
            }
            if (next.Count == 0)
            {
                next.Add(state);
                return;
            }
            if (_count == 0)
            {
                _keys[0] = next[0].Key();
                _count = 1;
            }
            var key = state.Key();
            for (var i = 0; i < _count; i++)
                if (_keys[i] == key)
                {
                    MergeInto(next[i], state);
                    return;
                }
            if (_count < InPlace)
            {
                _keys[_count++] = key;
                next.Add(state);
                return;
            }
            _table = new Dictionary<long, SimState>(InPlace * 2);
            for (var i = 0; i < _count; i++) _table[_keys[i]] = next[i];
            _table[key] = state;
            next.Add(state);
        }
    }

    /// <summary>The search stopped at the memory cap (SimWork.Hold): Run keeps the branches where it stopped.</summary>
    internal sealed class SimCapped : Exception
    {
    }

    internal sealed class BranchSet
    {
        public List<SimState> States;
        /// <summary>Branches set aside while a WhenAction's actions run on the others (they're held too).</summary>
        public int Aside;
        /// <summary>Inside another branch set's step (an auto-play's own play): the outer set counts what's held.</summary>
        private readonly bool _nested;
        /// <summary>
        /// Each's merge table and its list for a step that doesn't return a list, kept for the next step (decision #542): a branch set is one search's
        /// (or one auto-play's inside it), stepped on that search's thread alone, so they're never shared with another search or thread.
        /// </summary>
        private Dictionary<long, SimState>? _seen;
        private List<SimState>? _mine;
        /// <summary>A step under way: an Each inside it (none today) makes scratch of its own.</summary>
        private bool _stepping;

        public BranchSet(SimState state, bool nested = false)
        {
            States = new List<SimState> { state };
            _nested = nested;
        }

        private SimWork? Work => States.Count > 0 ? States[0].Work : null;

        private void Count()
        {
            var work = Work;
            if (work == null) return;
            work.StartStep();
            work.Steps++;
            work.Stepped += States.Count;
            // The work cap's steps (decision #676), nested steps too: the step isn't taken, and the search stops where it is (as at the copies' cap).
            if (work.Steps > work.StepCap)
            {
                work.CapHit ??= "the work cap";
                throw new SimCapped();
            }
        }

        /// <summary>
        /// Applies a step that may branch, merging identical results. The memory cap is checked between branches, the work cap at
        /// every copy: when one is hit, the branches stepped so far and those not yet stepped are kept as they are (every share of
        /// the rolls stays; a branch stopped part-way is kept as far as it got, with its own share), and the search stops (SimCapped).
        /// </summary>
        public void Each(Func<SimState, IEnumerable<SimState>> step) => Each(step, static (branch, stepOf) => stepOf(branch));

        /// <summary>Each, with what the step needs passed beside it (a static lambda makes no closure: decision #543).</summary>
        public void Each<TArg>(TArg arg, Func<SimState, TArg, IEnumerable<SimState>> step)
        {
            Count();
            var work = _nested ? null : Work;
            var next = new List<SimState>(States.Count);
            // The merge table is taken only once a second branch comes (the first is keyed then: nothing changes it in between), as MergeLater does.
            Dictionary<long, SimState>? seen = null;
            var inner = _stepping;
            _stepping = true;
            try
            {
                for (var i = 0; i < States.Count; i++)
                {
                    var parent = States[i];
                    var weight = parent.Weight;
                    IReadOnlyList<SimState> children = Array.Empty<SimState>();
                    try
                    {
                        // A list is whole once the step returns (merged as it stands, with no copy); anything else is walked into a list first, so a
                        // stop part-way through it keeps none of its children.
                        var stepped = step(parent, arg);
                        if (stepped is IReadOnlyList<SimState> list) children = list;
                        else
                        {
                            var mine = inner ? new List<SimState>() : _mine ??= new List<SimState>();
                            mine.Clear();
                            foreach (var state in stepped) mine.Add(state);
                            children = mine;
                        }
                    }
                    catch (SimCapped) when (!_nested)
                    {
                        // The work cap, part-way through this branch: it stays as far as it got (what happened in it stands: the last option of a roll it
                        // was in, which had it), its children go.
                        States[i] = parent = parent.AsFarAsItGot();
                        parent.Weight = weight;
                        throw Stop(next, i);
                    }
                    for (var j = 0; j < children.Count; j++)
                    {
                        var state = children[j];
                        if (seen == null)
                        {
                            if (next.Count == 0) { next.Add(state); continue; }
                            seen = inner ? new Dictionary<long, SimState>() : _seen ??= new Dictionary<long, SimState>();
                            seen.Clear();
                            seen[next[0].Key()] = next[0];
                        }
                        Merge(next, seen, state);
                    }
                    if (work != null && !work.Hold(next.Count + States.Count + Aside)) throw Stop(next, i + 1);
                    // Inside another set's step (an auto-play's own play): what it makes is asked of the memory cap as it goes (decision #676); past it the
                    // outer set keeps its branch as far as it got and stops, as at the work cap.
                    if (_nested && next.Count + States.Count >= SimWork.RoomAskedFrom && Work is { } outer && !outer.Room(next.Count + States.Count + Aside))
                        throw new SimCapped();
                }
            }
            finally
            {
                _stepping = inner;
            }
            // Ways of picking that end the same are one (decision #443).
            States = MergeEqualPicks(next);
            work?.Hold(States.Count + Aside);
        }

        /// <summary>The search stops here (the caller throws what this returns): what's stepped and every branch from <paramref name="from"/> on not yet stepped.</summary>
        private SimCapped Stop(List<SimState> next, int from)
        {
            if (Work is { } work) work.CapHit ??= "the work cap";
            next.AddRange(States.Skip(from));
            States = next;
            return new SimCapped();
        }

        public void Do(Action<SimState> step)
        {
            Count();
            foreach (var state in States) step(state);
        }
    }

    // ------------------------------------------------------------------ primitives

    /// <summary>
    /// Damage to an enemy (CreatureCmd.Damage, its hooks in SimPipelines), in the game's order: the damage caps (Hard to Kill,
    /// Intangible: the damage math applies them, amounts given as final numbers get them here, the cap flashing when it changes
    /// one), BeforeDamageReceived (Thorns hits the dealer back), what the hit does worked out on what that left (its block's share, the HP-loss
    /// pipeline: Hardened Shell, Slippery, The Boot...; v0.115.0 works it out again after the hook: CreatureCmd.GetDamageResults), the results applied: its
    /// block, its HP, AfterBlockBroken when its block broke (Burrowed, Hand Drill), then AfterDamageGiven and AfterDamageReceived
    /// (Envenom, Mighty Wings, Asleep, Slumber, Plow, Shriek, Flutter, The Gambit...), even when its block took it all. Returns the HP
    /// it lost (overkill included).
    /// </summary>
    /// <param name="dealer">Who deals it (you by default; Who.YourOsty for Osty's hits).</param>
    /// <param name="props">The damage's props: a card's hit is a powered Move; procs, orbs and the like are Unpowered.</param>
    /// <param name="deferred">One target among several of one damage (decision #402: CreatureCmd.Damage with every target): its results' hooks
    /// (AfterBlockBroken, AfterDamageGiven, AfterDamageReceived) wait here until every target's damage is dealt (TellDeferred).</param>
    internal static int Damage(SimState state, SimEnemy enemy, int amount, int? dealer = Who.You, SimProps props = SimProps.Unpowered, SimCard? card = null,
        List<DeferredHit>? deferred = null)
    {
        // The enemy as this state has it now (decision #545): a caller's reference may be one a change since replaced (a list of targets taken
        // before an earlier one's damage), and each hook below may replace it again, so it's taken from the state after each, and changed through
        // MutableEnemy.
        var id = enemy.Id;
        enemy = state.Enemy(id)!;
        if (amount <= 0 || !enemy.Alive) return 0;
        var listeners = Listeners(state);
        if (!AnyListensToDamage(listeners)) return PlainDamage(state, enemy, amount, props);
        var ctx = new DamageCtx(dealer, enemy.Id, props, card, state.CurrentPlay);
        // The smallest cap (Hook.ModifyDamage's last term); the one that set it flashes when it lowers the amount (AfterModifyingDamageAmount).
        var cap = decimal.MaxValue;
        (SimModel Model, int Owner)? capper = null;
        foreach (var (model, listenerOwner) in listeners)
        {
            var term = model.ModifyDamageCap(state, listenerOwner, ctx);
            if (term < cap) (cap, capper) = (term, (model, listenerOwner));
        }
        if (amount > cap)
        {
            amount = (int)cap;
            capper!.Value.Model.AfterModifyingDamageAmount(state, capper.Value.Owner, card);
        }
        // Hook.BeforeDamageReceived first (Thorns hits the dealer back), then what the hit does worked out on what it left: its block's share and the
        // HP the pipeline leaves. Beta (v0.115.0) works the results out again after the hook (CreatureCmd.GetDamageResults, a dry run: the one before
        // it only picks the hit's effects) and applies them, the HP-loss changes told as they're applied (ApplyDamageResults); main works them out as
        // it applies them, each HP-loss change told as it's made (MainRule.HpLossToldAsMade).
        foreach (var (simModel, listenerOwner) in listeners) simModel.BeforeDamageReceived(state, listenerOwner, ctx, amount);
        enemy = state.Enemy(id)!;
        if (!enemy.Alive) return 0;
        var hadBlock = enemy.Block > 0;
        var absorbed = props.Has(SimProps.Unblockable) ? 0 : Math.Min(enemy.Block, amount);
        var notes = default(HpLossNotes);
        var toHp = amount - absorbed > 0 ? Math.Max(0, (int)HpLossFor(state, ctx, amount - absorbed, out notes)) : 0;
        enemy = state.MutableEnemy(id)!;
        enemy.Block -= Math.Min(enemy.Block, absorbed);
        var blockBroken = hadBlock && absorbed > 0 && enemy.Block == 0;
        if (blockBroken) enemy.BlockBroken = true;
        TellHpLoss(state, notes);
        enemy = state.MutableEnemy(id)!;
        var hpBefore = enemy.Hp;
        if (toHp > 0)
        {
            // An HP that's a roll (decision #593) isn't followed: what the damage leaves isn't known, where HP is followed.
            if (!state.Forecasting || state.FollowsEnemyHp) HpRollRead(state, enemy, "damage reaches it");
            // A projection follows no one's HP (decision #308) past its first enemy turn (#571), nor a death there: what it didn't follow is kept (#848).
            if (state.EnemyLoses(enemy.Hp, toHp)) enemy.Hp -= toHp;
            else enemy.LosesUnfollowed(toHp);
            enemy.UnblockedInstances++; // UnblockedDamage is 0 when Hardened Shell stops it
        }
        state.AttackDealt += absorbed + toHp;
        // After the HP loss, before the damage hooks (the game's results loop in CreatureCmd.Damage). A hit that killed it is told to its
        // own powers too: the game kills it after these hooks.
        // DamageResult.WasFullyBlocked (CreatureCmd.GetDamageResults): not Unblockable, block before it or block that took some, no HP past the pipeline.
        var fullyBlocked = !props.Has(SimProps.Unblockable) && (hadBlock || absorbed > 0) && toHp == 0;
        var hit = new DamageEvent(dealer, enemy.Id, props, card, absorbed + Math.Min(toHp, Math.Max(0, hpBefore)), absorbed, toHp, hpBefore > 0 && enemy.Hp <= 0, fullyBlocked);
        RecordAttackResult(state, enemy.Id, toHp);
        var result = new DeferredHit(id, hit, blockBroken, dealer);
        // Its kill waits for the damage's end (CreatureCmd.Kill after the results loop): one with several targets is raised by its caller for them all.
        if (deferred != null)
        {
            if (hit.Killed) enemy.KilledInDamage = state.DamagesRunning;
            deferred.Add(result);
            return toHp;
        }
        state.DamagesRunning++;
        if (hit.Killed) enemy.KilledInDamage = state.DamagesRunning;
        AfterTheHit(state, result);
        state.DamagesRunning--;
        return toHp;
    }

    /// <summary>
    /// One target's damage result as CreatureCmd.Damage's results loop tells it, once the damage is dealt: AfterBlockBroken when its block broke, then
    /// AfterDamageGiven and AfterDamageReceived.
    /// </summary>
    /// <param name="EnemyId">The target, by id: the hooks before its results' may change it (decision #545), so it's read from the state as they're told.</param>
    internal readonly record struct DeferredHit(int EnemyId, DamageEvent Hit, bool BlockBroken, int? Dealer);

    private static void AfterTheHit(SimState state, DeferredHit result)
    {
        var id = result.EnemyId;
        if (result.BlockBroken) foreach (var (model, listenerOwner) in ListenersWith(state, id)) model.AfterBlockBroken(state, listenerOwner, id, result.Dealer);
        // Its HP lost (the result's UnblockedDamage: no more than it had), told before the damage hooks (decision #424).
        TellHpChanged(state, id, -(result.Hit.Total - result.Hit.Blocked));
        foreach (var (listener, listenerOwner) in ListenersWith(state, id)) listener.AfterDamageGiven(state, listenerOwner, result.Hit);
        // A target the hit killed isn't told it (CreatureCmd.Damage: `!WasTargetKilled || !IsDead`, else it's among the killed), on both branches.
        if (result.Hit.Killed && !state.Enemy(id)!.Alive) return;
        foreach (var (listener, listenerOwner) in ListenersWith(state, id)) listener.AfterDamageReceived(state, listenerOwner, result.Hit);
    }

    /// <summary>The results of one damage with several targets, each in turn, once every target's damage is dealt (decision #402).</summary>
    internal static void TellDeferred(SimState state, List<DeferredHit> results)
    {
        foreach (var result in results) AfterTheHit(state, result);
    }

    private static bool AnyListensToDamage(List<(SimModel Model, int Owner)> listeners)
    {
        foreach (var (model, _) in listeners) if (model.ListensToDamage) return true;
        return false;
    }

    /// <summary>Damage with no models listening (most fights): block, then HP; nothing else can react.</summary>
    private static int PlainDamage(SimState state, SimEnemy enemy, int amount, SimProps props)
    {
        enemy = state.MutableEnemy(enemy.Id)!;
        var hadBlock = enemy.Block > 0;
        var absorbed = props.Has(SimProps.Unblockable) ? 0 : Math.Min(enemy.Block, amount);
        enemy.Block -= absorbed;
        if (hadBlock && enemy.Block == 0) enemy.BlockBroken = true;
        var toHp = amount - absorbed;
        if (toHp > 0)
        {
            if (!state.Forecasting || state.FollowsEnemyHp) HpRollRead(state, enemy, "damage reaches it"); // decision #593
            if (state.EnemyLoses(enemy.Hp, toHp)) enemy.Hp -= toHp;
            else enemy.LosesUnfollowed(toHp);
            enemy.UnblockedInstances++;
        }
        else toHp = 0;
        state.AttackDealt += absorbed + toHp;
        RecordAttackResult(state, enemy.Id, toHp);
        return toHp;
    }

    /// <summary>
    /// A damage result of the attack in progress (decision #421: AttackCommand.Results, what its AfterAttack listeners read), on <paramref name="receiver"/>
    /// at its current hit, with the HP it took past block; none outside an attack, or while no listener asks them (SimModel.ReadsAttackResults).
    /// </summary>
    internal static void RecordAttackResult(SimState state, int receiver, int unblocked) => RecordAttackResult(state, receiver, unblocked, listeners: null);

    /// <param name="listeners">The listeners as they stand, where the caller has them (decision #502); null: asked here.</param>
    private static void RecordAttackResult(SimState state, int receiver, int unblocked, List<(SimModel Model, int Owner)>? listeners)
    {
        if (state.CurrentAttack == 0) return;
        bool asked = false, eachHit = false;
        foreach (var (model, _) in listeners ?? Listeners(state))
        {
            asked |= model.ReadsAttackResults;
            eachHit |= model.ReadsAttackHits;
        }
        if (asked) state.AttackResults = new AttackResult(state.CurrentHit, receiver, unblocked, state.AttackResults) { EachHit = eachHit };
    }

    /// <summary>
    /// The models whose HP-loss terms changed a damage's (whole-number) amount, to be told as its results are applied (beta's CreatureCmd.ApplyDamageResults,
    /// after Hook.BeforeDamageReceived and the results worked out again: v0.115.0): BeforeOsty's (Hook.AfterModifyingHpLostBeforeOsty: Hardened Shell) and AfterOsty's
    /// (AfterModifyingHpLostAfterOsty: most flash, Buffer loses a stack). Null: none.
    /// </summary>
    internal readonly record struct HpLossNotes(List<(SimModel Model, int Owner)>? BeforeOsty, List<(SimModel Model, int Owner)>? AfterOsty);

    /// <summary>
    /// Hook.ModifyHpLost* as main's CreatureCmd.Damage runs it (MainRule.HpLossToldAsMade), each change told as it's made: every listener's
    /// BeforeOsty then BeforeOstyLate term, the models that changed it there told (AfterModifyingHpLostBeforeOsty: Hardened Shell), then every AfterOsty
    /// and AfterOstyLate term and theirs (AfterModifyingHpLostAfterOsty: most flash, Buffer loses a stack).
    /// </summary>
    internal static decimal HpLossPipeline(SimState state, DamageCtx ctx, decimal amount)
    {
        var listeners = Listeners(state);
        List<(SimModel Model, int Owner)>? changed = null;
        amount = HpLossPhase(state, ctx, amount, listeners, afterOsty: false, ref changed);
        TellHpLoss(state, new HpLossNotes(changed, null));
        changed = null;
        amount = HpLossPhase(state, ctx, amount, listeners, afterOsty: true, ref changed);
        TellHpLoss(state, new HpLossNotes(null, changed));
        return amount;
    }

    /// <summary>
    /// The HP a damage's <paramref name="amount"/> past block comes to (Hook.ModifyHpLost*, every listener's BeforeOsty, BeforeOstyLate, AfterOsty and
    /// AfterOstyLate terms in order), with nothing told: beta's CreatureCmd.GetDamageResults dry run (v0.114.0), the models that changed it in
    /// <paramref name="notes"/> for when the results are applied (<see cref="TellHpLoss"/>).
    /// </summary>
    internal static decimal HpLossAmount(SimState state, DamageCtx ctx, decimal amount, out HpLossNotes notes)
    {
        var listeners = Listeners(state);
        List<(SimModel Model, int Owner)>? beforeOsty = null, afterOsty = null;
        amount = HpLossPhase(state, ctx, amount, listeners, afterOsty: false, ref beforeOsty);
        amount = HpLossPhase(state, ctx, amount, listeners, afterOsty: true, ref afterOsty);
        notes = new HpLossNotes(beforeOsty, afterOsty);
        return amount;
    }

    /// <summary>One half of the HP-loss terms (BeforeOsty and BeforeOstyLate, or AfterOsty and AfterOstyLate), the models that changed the amount kept.</summary>
    private static decimal HpLossPhase(SimState state, DamageCtx ctx, decimal amount, List<(SimModel Model, int Owner)> listeners, bool afterOsty, ref List<(SimModel Model, int Owner)>? changed)
    {
        for (var late = 0; late < 2; late++)
            foreach (var (model, listenerOwner) in listeners)
            {
                var before = amount;
                amount = (afterOsty, late) switch
                {
                    (false, 0) => model.ModifyHpLostBeforeOsty(state, listenerOwner, ctx, amount),
                    (false, _) => model.ModifyHpLostBeforeOstyLate(state, listenerOwner, ctx, amount),
                    (true, 0) => model.ModifyHpLostAfterOsty(state, listenerOwner, ctx, amount),
                    _ => model.ModifyHpLostAfterOstyLate(state, listenerOwner, ctx, amount),
                };
                if (decimal.Truncate(before) != decimal.Truncate(amount)) (changed ??= new()).Add((model, listenerOwner));
            }
        return amount;
    }

    /// <summary>Main's CreatureCmd.Damage tells each HP-loss change as it's made, working the results out as it applies them (MainRule.HpLossToldAsMade).</summary>
    private static bool ToldAsMade(SimState state) => (state.MainRules & MainRule.HpLossToldAsMade) != 0;

    /// <summary>
    /// The HP a damage past block comes to as the running game's CreatureCmd.Damage works it out: beta's dry run, its changes in <paramref name="notes"/>
    /// to tell as the results are applied; main's pipeline, its changes told as they're made (<paramref name="notes"/> empty).
    /// </summary>
    internal static decimal HpLossFor(SimState state, DamageCtx ctx, decimal amount, out HpLossNotes notes)
    {
        notes = default;
        return ToldAsMade(state) ? HpLossPipeline(state, ctx, amount) : HpLossAmount(state, ctx, amount, out notes);
    }

    /// <summary>
    /// The HP a previewed damage would take (CreatureCmd.GetDamageResultsPreview, v0.115.0: PoisonPower's preview of a tick at DamagePreviewTiming.Poison,
    /// decision #761): its amount past the creature's block (none for an Unblockable one) through the HP-loss pipeline, nothing told; its results' TotalDamage
    /// and OverkillDamage summed are that whole amount. A redirect (Wuppy, Osty) takes only powered hits, so none takes a poison tick.
    /// </summary>
    internal static decimal PreviewedHpLoss(SimState state, decimal amount, DamageCtx damage)
    {
        var block = damage.Props.Has(SimProps.Unblockable) ? 0 : state.Enemy(damage.Target)?.Block ?? state.Player(damage.Target)?.Block ?? 0;
        var past = Math.Max(0m, amount - block);
        return past <= 0 ? Math.Min(amount, block) : Math.Min(amount, block) + Math.Max(0, (int)HpLossAmount(state, damage, past, out _));
    }

    /// <summary>The models that changed a damage's HP loss told, as its results are applied (Hook.AfterModifyingHpLostBeforeOsty, then AfterOsty).</summary>
    internal static void TellHpLoss(SimState state, HpLossNotes notes)
    {
        if (notes.BeforeOsty != null) foreach (var (simModel, listenerOwner) in notes.BeforeOsty) simModel.AfterModifyingHpLost(state, listenerOwner, afterOsty: false);
        if (notes.AfterOsty != null) foreach (var (simModel, listenerOwner) in notes.AfterOsty) simModel.AfterModifyingHpLost(state, listenerOwner, afterOsty: true);
    }

    /// <summary>
    /// Whether CreatureCmd.Stun stuns <paramref name="enemy"/> (decision #829): Creature.StunInternal sets its STUNNED move with an unforced
    /// MonsterModel.SetMoveImmediate, which changes nothing while its next move can't transition away (MoveState.CanTransitionAway: a move it must make
    /// once first and hasn't, the Waterfall Giant's About to Blow, the Ceremonial Beast's stun, a stun not yet made). Not known (SimEnemy.CanTransitionAway
    /// null): the stun is followed and the branch is unknown.
    /// </summary>
    internal static bool StunTakes(SimState state, SimEnemy enemy)
    {
        if (enemy.CanTransitionAway == false) return false;
        if (enemy.CanTransitionAway == null) state.Unmodelled ??= StunNotKnown(enemy.Name);
        return true;
    }

    internal static string StunNotKnown(string name) => $"{name} is stunned only if its next move can transition away, which isn't known";

    /// <summary>
    /// The id of the move every stun sets (Creature.StunInternal: new MoveState("STUNNED", ...), on both branches: StunnedMoveTests), whatever code it
    /// runs: a stunned enemy's next move until the roll after it's made (decision #832: SimEnemy.NextMoveId).
    /// </summary>
    internal const string StunnedMoveId = "STUNNED";

    internal static void Stun(SimEnemy enemy)
    {
        enemy.Stunned = true;
        enemy.StunnedThisTurn = true;
        enemy.StunMade = false; // a new stun waits for its STUNNED move (decision #651)
        enemy.NextMoveId = StunnedMoveId; // its next move is the stun's now (Creature.StunInternal), what a teammate's rules ask of it (decision #832)
        // The STUNNED move is made once before it transitions away (Creature.StunInternal's MustPerformOnceBeforeTransitioning): until it's made, another
        // stun or an unforced switch changes nothing (decision #829).
        enemy.CanTransitionAway = false;
    }

    /// <summary>
    /// CreatureCmd.Stun with its stunned move and the move after it (Creature.StunInternal: a STUNNED move whose code is <paramref name="move"/>, its
    /// follow-up <paramref name="next"/>, or the move it was to make when none is named: decision #307).
    /// </summary>
    internal static void Stun(SimEnemy enemy, string? next, SimStunnedMove? move)
    {
        Stun(enemy);
        enemy.StunnedMove = move;
        // Kept only for an enemy whose move rules were read (SimEnemy.Rules): nothing else asks it.
        if (enemy.Rules != null) enemy.NextAfterStun = next ?? enemy.Rules.Current;
    }

    /// <summary>
    /// Whether the enemy's next move, rolled as your next turn starts (CombatManager.StartTurn's PrepareForNextTurn), attacks, from its move rules on
    /// this state (decision #307: IntentForecast's walk, its conditional branches asked of the simulated state): after a stun it made in the enemy
    /// turn, the move the stun named; else what follows the move on screen. A stun it holds and hasn't made (one gained in the enemy turn after its
    /// move started: decision #651) is its next move: the STUNNED one, which can't transition away before it's made (decision #647), a stun's intent:
    /// no attack. Null when it can't be told: no rules read, it's dead, a branch not read, or a roll between moves that attack and moves that don't.
    /// The game's intents are untouched: only the simulation asks it, of a run's outcome.
    /// </summary>
    internal static bool? NextMoveAttacks(SimState state, int enemyId)
    {
        var enemy = state.Enemy(enemyId);
        if (enemy is not { Alive: true, Rules: not null }) return null;
        var rules = enemy.Rules;
        if (enemy.Stunned && !enemy.StunMade) return false;
        var next = enemy.NextAfterStun is { } after ? IntentForecast.NextFrom(rules.Graph, after, rules.Log, state, enemyId) : IntentForecast.NextOn(rules.Graph, rules.Current, rules.Log, state, enemyId);
        if (next is not { Count: > 0 }) return null;
        var attacking = 0;
        foreach (var (move, _) in next) if (rules.Attacks.Contains(move)) attacking++;
        return attacking == next.Count ? true : attacking == 0 ? false : null;
    }

    /// <summary>
    /// Its next move set (MonsterModel.SetMoveImmediate, forced: NextMove is that move, in place of a stunned one too, so a stun earlier in the turn
    /// no longer stands): its hits and its steps are that move's (Waterfall Giant's AboutToBlow: none), what its intent showed gone; its next move's id
    /// and whether it can transition away that move's, as read (null where they aren't: decisions #411, #427).
    /// </summary>
    internal static void SetMove(SimEnemy enemy, SimMove move)
    {
        enemy.Stunned = false;
        enemy.MoveIsStunned = false;
        enemy.StunnedThisTurn = false;
        enemy.StunMade = false;
        enemy.NextMoveId = move.Id;
        enemy.CanTransitionAway = move.CanTransitionAway;
        enemy.Hits = move.Hits.ToList();
        enemy.TeammateHits = new List<List<int>>();
        enemy.Intent = null;
        enemy.Move = move.Actions;
        enemy.IntendsToAttack = move.Hits.Count > 0;
    }

    /// <summary>
    /// One hit on a random living enemy: a branch per possible target, the last of them <paramref name="state"/> itself (decision #498: a copy
    /// fewer, as every other roll's last option; each copy is made from it before it's hit). Run now, not as it's enumerated.
    /// </summary>
    private static IReadOnlyList<SimState> HitRandom(SimState state, Func<SimEnemy, int> amount, int? dealer = Who.You, SimProps props = SimProps.Unpowered)
    {
        Span<int> targets = stackalloc int[state.Enemies.Count];
        var count = RandomTargets(state, targets);
        if (count == 0) return new[] { state };
        if (count == 1)
        {
            var enemy = state.Enemy(targets[0])!;
            Damage(state, enemy, amount(enemy), dealer, props);
            return new[] { state };
        }
        var branches = new SimState[count];
        var weight = state.Weight / count;
        for (var i = 0; i < count; i++)
        {
            var branch = state.Branch(last: i == count - 1);
            branch.Weight = weight;
            var enemy = branch.Enemy(targets[i])!;
            Damage(branch, enemy, amount(enemy), dealer, props);
            branches[i] = branch;
        }
        return branches;
    }

    /// <summary>
    /// One hit of <paramref name="amount"/> on a random living enemy out of <paramref name="targets"/> (RandomTargets'): branch i hits targets[i], the
    /// last of them <paramref name="state"/> itself (decision #498), each copy made from it before it's hit; <paramref name="state"/> alone with none.
    /// A fixed amount and no callback, so an orb's or Juggernaut's roll makes no closure or delegate (decision #528): what each branch does after its
    /// hit, the caller does over the branches, as nothing else runs on a branch between its hit and that.
    /// </summary>
    private static SimState[] HitRandom(SimState state, ReadOnlySpan<int> targets, int amount, int? dealer, SimProps props)
    {
        if (targets.Length <= 1)
        {
            if (targets.Length == 1) Damage(state, state.Enemy(targets[0])!, amount, dealer, props);
            return new[] { state };
        }
        var branches = new SimState[targets.Length];
        var weight = state.Weight / targets.Length;
        for (var i = 0; i < targets.Length; i++)
        {
            var branch = state.Branch(last: i == targets.Length - 1);
            branch.Weight = weight;
            Damage(branch, branch.Enemy(targets[i])!, amount, dealer, props);
            branches[i] = branch;
        }
        return branches;
    }

    /// <summary>
    /// The targets of a random hit (SimState.Targetable's ids, in order) into <paramref name="targets"/>, at least as long as the enemy list, without an
    /// iterator or a list: a roll on every orb, Juggernaut and random hit. How many there are.
    /// </summary>
    private static int RandomTargets(SimState state, Span<int> targets)
    {
        var enemies = state.Enemies;
        var count = 0;
        for (var i = 0; i < enemies.Count; i++)
            if (enemies[i].Hittable && enemies[i].Alive) targets[count++] = enemies[i].Id;
        return count;
    }

    /// <summary>Unpowered damage from you to every hittable enemy (orbs, procs), each its own amount.</summary>
    private static void HitAll(SimState state, Func<SimEnemy, int> amount)
    {
        foreach (var enemy in state.Targetable.ToList()) Damage(state, enemy, amount(state.Enemy(enemy.Id)!)); // as an earlier one's damage left it (decision #545)
    }

    /// <summary>
    /// A block gain once its amount is worked out (CreatureCmd.GainBlock, decompile v0.114.0, main the same): the block lands (amount &gt; 0) and the
    /// fight's log has it (<paramref name="logged"/>, where the caller's gain is one the log's questions count: a card play's block step), then every
    /// listener's AfterBlockGained in order, told even of no block (Juggernaut's hit on a random enemy and Beacon of Hope's half to every other living
    /// player, read from their code: decision #559). Nothing once the fight is ending (CombatManager.IsOverOrEnding, the command's first test).
    /// </summary>
    /// <param name="player">Who gains it (Who.You, Who.Teammate(k)).</param>
    /// <param name="card">The gain's card (cardPlay?.Card: a card play's block step's; none for a hook's).</param>
    internal static IEnumerable<SimState> GainBlock(SimState state, int amount, string? log, int player = Who.You, SimCard? card = null, HistoryEvent? logged = null)
    {
        // CombatManager.IsOverOrEnding: no block once the fight is won (a card's second block step after its first's Juggernaut hit killed the last enemy).
        if (FightOver(state)) return new[] { state };
        if (amount > 0)
        {
            var simPlayer = state.MutablePlayer(player);
            simPlayer.Block += amount;
            simPlayer.BlockGains++;
            if (player != Who.You) simPlayer.BlockGained += amount;
            if (player == Who.You && log != null && state.Log) state.EndOfTurnBlock.Add((log, amount));
            if (logged is { } entry) Record(state, entry);
        }
        return Listens(state, nameof(SimModel.AfterBlockGained))
            ? Hook(state, nameof(SimModel.AfterBlockGained), new BlockGained(player, amount, card), TellBlockGained)
            : new[] { state };
    }

    /// <summary>A block gain's facts, passed beside its hook's call so that a gain makes no closure (decision #561).</summary>
    private readonly record struct BlockGained(int Gainer, int Amount, SimCard? Card);

    private static readonly Func<SimModel, int, SimState, BlockGained, IEnumerable<SimState>> TellBlockGained =
        static (model, owner, state, gain) => model.AfterBlockGained(state, owner, gain.Gainer, gain.Amount, gain.Card);

    /// <summary>
    /// What a damage past a player's block does to their HP and their Osty's, as CreatureCmd.GetDamageResults works it out (decompile v0.115.0; main's
    /// CreatureCmd.Damage the same, each phase told as it's made): Hook.ModifyHpLost's BeforeOsty phase on the player; then, for a powered attack while
    /// their Osty lives with Die For You (Hook.ModifyUnblockedDamageTarget: DieForYouPower), the AfterOsty phase with Osty as the target and his HP
    /// taking it (Creature.LoseHpInternal), what he can't take (his overkill) through the AfterOsty phase again on the player; otherwise the AfterOsty
    /// phase on the player. The models whose phase changed the amount are kept to be told as the results are applied (Hook.AfterModifyingHpLostBeforeOsty,
    /// then AfterOsty for the first AfterOsty phase, before the player's HP, and for the overkill's, after it), or told at once on main.
    /// </summary>
    private readonly record struct PlayerHpLoss(int ToOsty, bool OstyKilled, int Lost, List<(SimModel Model, int Owner)>? BeforeOsty,
        List<(SimModel Model, int Owner)>? FirstAfterOsty, List<(SimModel Model, int Owner)>? OverkillAfterOsty);

    private static PlayerHpLoss HpLossOnPlayer(SimState state, List<(SimModel Model, int Owner)> listeners, int player, int through, bool redirect, int ostyHp,
        int? dealer, SimProps props, SimCard? card, bool tellNow)
    {
        if (through <= 0) return default;
        if (listeners.Count == 0)
        {
            var taken = redirect ? Math.Min(ostyHp, through) : 0;
            return new PlayerHpLoss(taken, redirect && through >= ostyHp, through - taken, null, null, null);
        }
        var play = card == null ? null : state.CurrentPlay;
        var onPlayer = new DamageCtx(dealer, player, props, card, play);
        List<(SimModel Model, int Owner)>? beforeOsty = null, firstAfter = null, overkillAfter = null;
        void Tell(ref List<(SimModel Model, int Owner)>? changed, bool afterOsty)
        {
            if (!tellNow || changed == null) return;
            TellHpLoss(state, afterOsty ? new HpLossNotes(null, changed) : new HpLossNotes(changed, null));
            changed = null;
        }
        var amount = HpLossPhase(state, onPlayer, through, listeners, afterOsty: false, ref beforeOsty);
        Tell(ref beforeOsty, afterOsty: false);
        if (!redirect)
        {
            amount = HpLossPhase(state, onPlayer, amount, listeners, afterOsty: true, ref firstAfter);
            Tell(ref firstAfter, afterOsty: true);
            return new PlayerHpLoss(0, false, Math.Max(0, (int)amount), beforeOsty, firstAfter, null);
        }
        var onOsty = onPlayer with { Target = OstyId(player) };
        var toOsty = (int)Math.Clamp(HpLossPhase(state, onOsty, amount, listeners, afterOsty: true, ref firstAfter), 0m, 999999999m);
        Tell(ref firstAfter, afterOsty: true);
        var killed = toOsty >= ostyHp;
        var overkill = killed ? toOsty - ostyHp : 0;
        var lost = 0;
        if (overkill > 0)
        {
            lost = Math.Max(0, (int)HpLossPhase(state, onPlayer, overkill, listeners, afterOsty: true, ref overkillAfter));
            Tell(ref overkillAfter, afterOsty: true);
        }
        return new PlayerHpLoss(Math.Min(toOsty, ostyHp), killed, lost, beforeOsty, firstAfter, overkillAfter);
    }

    /// <summary>Hook.BeforeDamageReceived of a damage to a player (Thorns hits the dealer back, read from its code; the damage still lands).</summary>
    private static void TellReceived(SimState state, List<(SimModel Model, int Owner)> listeners, int player, int amount, SimProps props, int? dealer, SimCard? card)
    {
        if (listeners.Count == 0) return;
        var damage = new DamageCtx(dealer, player, props, card, card == null ? null : state.CurrentPlay);
        foreach (var (model, owner) in listeners) model.BeforeDamageReceived(state, owner, damage, amount);
    }

    /// <summary>
    /// After a damage landed on a player (their HP already lower): AfterDamageGiven and AfterDamageReceived (Beating Remnant counts, Flame Barrier and
    /// Reflect hit back...), told of the player's result whatever it came to: CreatureCmd.Damage tells every result, one Wuppy, Osty or the HP-loss
    /// pipeline left at 0 included (its results loop), but AfterDamageReceived of one that killed them. The fight's log has it already (RecordDamageReceived).
    /// </summary>
    /// <param name="hpLost">The HP their result took (its UnblockedDamage), told to Hook.AfterCurrentHpChanged first.</param>
    /// <param name="killed">The result took them from above 0 to 0 (its WasTargetKilled; a death held back too, at 0 until CreatureCmd.Kill heals
    /// them): it isn't told to AfterDamageReceived (CreatureCmd.Damage: !WasTargetKilled || !IsDead, else they're among the killed), on both branches.</param>
    private static void PlayerDamaged(SimState state, int player, int? dealer, SimProps props, int blocked, int lost, SimCard? card, bool fullyBlocked, int hpLost, bool killed = false)
    {
        // One check of the listener cache for the result's record and the hooks told first (decision #502): nothing between them changes a set.
        var listeners = Listeners(state);
        RecordAttackResult(state, player, lost, listeners);
        if (listeners.Count == 0) return;
        TellHpChanged(state, player, -hpLost);
        var hit = new DamageEvent(dealer, player, props, card, blocked + lost, blocked, lost, Killed: killed, fullyBlocked);
        foreach (var (model, listenerOwner) in listeners) model.AfterDamageGiven(state, listenerOwner, hit);
        if (killed) return;
        foreach (var (simModel, listenerOwner) in Listeners(state)) simModel.AfterDamageReceived(state, listenerOwner, hit);
    }

    /// <summary>Counts HP loss of yours for the play's HP-loss tabs (SimState.PlayHpReached...): <paramref name="reaching"/> got
    /// past your block to the HP-loss modifiers, <paramref name="lost"/> is what you lost after them.</summary>
    private static void PlayHp(SimState state, int reaching, int lost)
    {
        if (reaching > 0) state.PlayHpReached++;
        if (lost <= 0) return;
        state.PlayHpLosses++;
        state.PlayHpLost += lost;
    }

    /// <summary>What a damage did as it landed on a player (CreatureCmd.Damage's results for them): its amount past the pre-block redirect (Wuppy), their block's, Osty's and their HP's.</summary>
    internal readonly record struct PlayerHit(int Amount, int Blocked, int ToOsty, int Lost);

    /// <summary>
    /// CreatureCmd.Damage landing on a player once its amount is worked out, for every damage to a player (decision #219), in the game's order:
    /// Hook.BeforeDamageReceived first (Thorns hits the dealer back, read from its code; the damage still lands), then what it does worked out on what
    /// that left (v0.115.0: CreatureCmd.GetDamageResults again after the hook), then the results applied: the creature Hook.ModifyPreBlockDamageTarget names first (Wuppy's
    /// Loyalty, read from its code: a powered attack while Wuppy lives; only what it doesn't take goes on), their block unless it's Unblockable
    /// (Creature.DamageBlockInternal), the one Hook.ModifyUnblockedDamageTarget names for what got past it (Die For You's Osty, read from its code), the
    /// HP-loss pipeline, their HP, then the hit's reactions (Flame Barrier and Reflect hit back, read from their code). The same for every player
    /// (decision #93). <paramref name="label"/> names it in Incoming Damage's breakdown, and yours feeds your play's HP-loss tabs; null for an enemy's
    /// attack in the enemy turn, which names its hits by its enemy.
    /// </summary>
    internal static PlayerHit Lands(SimState state, string? label, int player, int amount, SimProps props, int? dealer, SimCard? card)
    {
        // A dead player isn't hit while another lives (AttackCommand's targets are the living ones, and CreatureCmd.Damage skips a dead target).
        if (state.Player(player) is { Died: true } && AnyPlayerAlive(state)) return CountedOnTheDead(state, label, player, amount, props, dealer, card);
        // A damage this one sets off (Thorns hitting back, a death's) is a command of its own, its kills its own.
        var together = state.PlayersHitTogether;
        state.PlayersHitTogether = false;
        var listeners = Listeners(state);
        var yours = player == Who.You;
        var unblockable = props.Has(SimProps.Unblockable);
        // Hook.BeforeDamageReceived first (Thorns hits the dealer back), then what the hit does worked out on what it left: Wuppy's share, the block's,
        // Osty's, the HP the pipeline leaves. Beta (v0.115.0) works the results out again after the hook (CreatureCmd.GetDamageResults, a dry run: the one
        // before it only picks the hit's effects) and applies them (ApplyDamageResults), the HP-loss changes told then; main tells each as it's made
        // (MainRule.HpLossToldAsMade). The listeners asked again once the hook ran (Thorns hitting back may have killed); with none, nothing ran.
        var toldAsMade = ToldAsMade(state);
        if (listeners.Count > 0)
        {
            TellReceived(state, listeners, player, amount, props, dealer, card);
            listeners = Listeners(state);
        }
        var before = state.Player(player)!;
        var blockBefore = before.Block;
        // Hook.ModifyPreBlockDamageTarget: a creature that takes the damage whole before the player's block (Wuppy's Loyalty, read from its code), its
        // HP as Creature.LoseHpInternal takes it; only what it can't take (its overkill) goes on.
        var preBlock = RedirectTarget(state, listeners, preBlock: true, player, amount, props, dealer, card);
        var toPreBlock = 0;
        var preBlockKilled = false;
        var past = amount;
        if (preBlock != Who.None)
        {
            var petHp = PetHp(state, preBlock);
            toPreBlock = Math.Min(petHp, amount);
            preBlockKilled = petHp > 0 && amount >= petHp;
            past = preBlockKilled ? amount - petHp : 0;
        }
        var blocked = unblockable ? 0 : Math.Min(before.Block, past);
        var through = past - blocked;
        // Hook.ModifyUnblockedDamageTarget: who takes what got past the block (Die For You's Osty, read from its code).
        var receiver = RedirectTarget(state, listeners, preBlock: false, player, through, props, dealer, card);
        var redirect = receiver != player;
        // Working out what it does changes no set the listeners are built from (decision #502: a check of the listener cache fewer on every hit on a player).
        var hpLoss = HpLossOnPlayer(state, listeners, player, through, redirect, redirect ? PetHp(state, receiver) : 0, dealer, props, card, tellNow: toldAsMade);
        var lost = hpLoss.Lost;
        var simPlayer = state.MutablePlayer(player);
        if (toPreBlock > 0)
        {
            if (!state.Forecasting) simPlayer.WuppyHp = Math.Max(0, simPlayer.WuppyHp - toPreBlock);
            simPlayer.WuppyTaken += toPreBlock; // not their Incoming Damage: it never reaches them
        }
        if (unblockable)
        {
            if (yours && label != null && state.Log) state.Unblockable.Add((label, past));
        }
        else
        {
            simPlayer.Incoming += past;
            if (yours && label != null && state.Log) state.Blockable.Add((label, past));
        }
        simPlayer.Block -= Math.Min(simPlayer.Block, blocked);
        // The results applied (beta's ApplyDamageResults): the BeforeOsty phase's changes told, Osty's HP, the first AfterOsty phase's, the player's HP,
        // the overkill's AfterOsty phase's (main told each as it was made).
        TellHpLoss(state, new HpLossNotes(hpLoss.BeforeOsty, null));
        var toOsty = OstyDrops(state, player, hpLoss.ToOsty);
        TellHpLoss(state, new HpLossNotes(null, hpLoss.FirstAfterOsty));
        simPlayer = state.MutablePlayer(player);
        simPlayer.OstyTaken += toOsty;
        if (!unblockable) simPlayer.Through += through - toOsty;
        // The HP the player's result took (its UnblockedDamage: no more than they had; all of it where their HP isn't known).
        var hpLost = simPlayer.Hp == int.MaxValue || simPlayer.Died ? lost : Math.Min(lost, Math.Max(0, simPlayer.Hp));
        // Its result took them to 0 (Creature.LoseHpInternal's killed: above 0 before, the loss at least that), where their HP is followed.
        var killed = !state.Forecasting && simPlayer.Hp != int.MaxValue && !simPlayer.Died && simPlayer.HeldBackDeathsToTell == 0 && simPlayer.Hp > 0 && lost >= simPlayer.Hp;
        Lose(state, player, lost);
        TellHpLoss(state, new HpLossNotes(null, hpLoss.OverkillAfterOsty));
        if (unblockable) state.MutablePlayer(player).UnblockableTaken += lost;
        if (yours && label != null) PlayHp(state, through - toOsty, lost);
        // Each result in the fight's log, then each told to the hooks (the results loop): beta's results are the player's, the pre-block redirect's
        // (Wuppy's), then Osty's (DamageResults.AllResults: the original, the pre-block redirect, the unblocked redirect); main's Osty's, then the
        // player's (main has no pre-block redirect).
        var ostyFirst = toldAsMade && redirect;
        // DamageResult.WasFullyBlocked: not Unblockable, block before it or block that took some, no HP lost past the pipeline (Osty's when he takes it).
        // The redirects' own results (Osty's unblocked one, Wuppy's before the block) never have it set.
        var fullyBlocked = !unblockable && (blocked > 0 || blockBefore > 0) && hpLoss.ToOsty == 0 && lost == 0;
        if (ostyFirst) RecordOstyHit(state, player, props, toOsty, fullyBlocked: false);
        RecordDamageReceived(state, player, props, lost, fullyBlocked);
        if (preBlock != Who.None) RecordDamageReceived(state, preBlock, props, toPreBlock, fullyBlocked: false);
        if (redirect && !ostyFirst) RecordOstyHit(state, player, props, toOsty, fullyBlocked: false);
        if (ostyFirst) TellOstyHit(state, player, dealer, props, card, toOsty, hpLoss.OstyKilled);
        PlayerDamaged(state, player, dealer, props, blocked, lost, card, fullyBlocked, hpLost, killed);
        if (preBlock != Who.None) PetDamaged(state, preBlock, dealer, props, card, toPreBlock, preBlockKilled);
        if (redirect && !ostyFirst) TellOstyHit(state, player, dealer, props, card, toOsty, hpLoss.OstyKilled);
        // The death the damage brought (one Fairy in a Bottle or Lizard Tail holds back too): told as the damage ends (CreatureCmd.Kill after its
        // results), or, for an enemy's hit on every living player, once every player's result is in (DamageOnEveryPlayerEnds).
        state.PlayersHitTogether = together;
        if (!together) PlayerDeath(state, player);
        else if (state.Player(player) is { } hitPlayer && (hitPlayer.Died && !hitPlayer.DeathTold || hitPlayer.HeldBackDeathsToTell > 0)) state.DeathsAwaitingTheirDamage |= SimState.DeathBit(player);
        return new PlayerHit(past, blocked, toOsty, lost);
    }

    /// <summary>
    /// A damage on a dead player while another lives: nothing in the fight (the game hits only the living), and no one told. For you, what Incoming
    /// Damage shows on a turn you die is counted as it was, through what you had: the hit's amount, your block taking what it can, the HP-loss terms
    /// worked out with nothing told (beta's dry run), your HP-loss tabs' counts. A teammate's counts stop at their death, as their attacks' did.
    /// </summary>
    private static PlayerHit CountedOnTheDead(SimState state, string? label, int player, int amount, SimProps props, int? dealer, SimCard? card)
    {
        if (player != Who.You || amount <= 0) return default;
        var unblockable = props.Has(SimProps.Unblockable);
        var you = state.MutablePlayer(player);
        var blocked = unblockable ? 0 : Math.Min(you.Block, amount);
        var through = amount - blocked;
        var lost = through <= 0 ? 0 : Math.Max(0, (int)HpLossAmount(state, new DamageCtx(dealer, player, props, card, card == null ? null : state.CurrentPlay), through, out _));
        you = state.MutablePlayer(player);
        if (unblockable)
        {
            if (label != null && state.Log) state.Unblockable.Add((label, amount));
            you.UnblockableTaken += lost;
        }
        else
        {
            you.Incoming += amount;
            if (label != null && state.Log) state.Blockable.Add((label, amount));
            you.Through += through;
        }
        you.Block -= blocked;
        you.Taken += lost;
        if (label != null) PlayHp(state, through, lost);
        return new PlayerHit(amount, blocked, ToOsty: 0, lost);
    }

    /// <summary>
    /// Hook.ModifyPreBlockDamageTarget (<paramref name="preBlock"/>: every listener in turn on the target so far, from none) or
    /// Hook.ModifyUnblockedDamageTarget (from the player) for a damage to <paramref name="player"/>: the creature that takes it. Who.None for no
    /// pre-block one; the player for no unblocked one. A creature the simulator keeps no HP for (a game update's) makes the simulation unknown.
    /// </summary>
    private static int RedirectTarget(SimState state, List<(SimModel Model, int Owner)> listeners, bool preBlock, int player, int amount, SimProps props, int? dealer, SimCard? card)
    {
        var hook = preBlock ? nameof(SimModel.ModifyPreBlockDamageTarget) : nameof(SimModel.ModifyUnblockedDamageTarget);
        var target = preBlock ? Who.None : player;
        // Made once a listener answers the hook (Wuppy's Loyalty, Die For You): every damage to a player asks, and most boards have none.
        DamageCtx? damage = null;
        foreach (var (model, owner) in listeners)
        {
            if (!model.Overrides(hook)) continue;
            damage ??= new DamageCtx(dealer, player, props, card, card == null ? null : state.CurrentPlay);
            target = preBlock ? model.ModifyPreBlockDamageTarget(state, owner, damage, target, amount) : model.ModifyUnblockedDamageTarget(state, owner, damage with { Target = target }, amount);
        }
        if (target == Who.None || target == player) return target;
        // The pets the simulator keeps take what's redirected (Wuppy before the block, Osty after it), each their player's.
        if (Who.IsPet(target) && Who.PetOwnerOf(target) == player && Who.PetKindOf(target) == (preBlock ? PetKind.Wuppy : PetKind.Osty)) return target;
        state.Unmodelled ??= $"a damage redirected to a creature the simulator doesn't follow there ({hook})";
        return preBlock ? Who.None : player;
    }

    /// <summary>
    /// A pet's own result of a damage redirected to it before its player's block (Wuppy's), told once the results are applied, as CreatureCmd.Damage's
    /// results loop tells each: Hook.AfterCurrentHpChanged with its loss, AfterDamageGiven, then AfterDamageReceived unless it killed it.
    /// </summary>
    private static void PetDamaged(SimState state, int pet, int? dealer, SimProps props, SimCard? card, int lost, bool killed)
    {
        RecordAttackResult(state, pet, lost);
        if (Listeners(state).Count == 0) return;
        TellHpChanged(state, pet, -lost);
        var hit = new DamageEvent(dealer, pet, props, card, lost, Blocked: 0, Unblocked: lost, Killed: killed);
        foreach (var (model, owner) in Listeners(state)) model.AfterDamageGiven(state, owner, hit);
        if (!killed) foreach (var (model, owner) in Listeners(state)) model.AfterDamageReceived(state, owner, hit);
        // Then its death (CreatureCmd.Kill after the results loop): AfterDeath told it, then whether it stays.
        else PetDeath(state, pet);
    }

    /// <summary>Blockable damage to a player from no one (a card's damage to you: SimPlay.DamageToYou), Unpowered.</summary>
    private static void LandBlockable(SimState state, string name, int amount)
    {
        if (amount > 0) Lands(state, name, Who.You, amount, SimProps.Unpowered, dealer: null, card: null);
    }

    /// <summary>
    /// The deaths an end-of-turn step caused run their hooks before the next step (CreatureCmd.Damage ends in CreatureCmd.Kill, which runs
    /// Hook.AfterDeath as the creature dies: Explosive's damage meets the block its players have then), and what those hooks and the step's
    /// hits raised (Gremlin Horn's draw and energy) runs then too, as the game runs each command to its end before the next: a Burn drawn
    /// there is in the hand when DoTurnEnd lists the cards that act in it. Only when one is waiting (no extra step otherwise).
    /// </summary>
    private static void DeathCheck(BranchSet branches)
    {
        if (branches.States.Any(branch => branch.Enemies.Any(enemy => enemy.StartedAlive && !enemy.Alive && !enemy.DeathHandled))) branches.Do(AllyDeaths);
        if (branches.States.Any(branch => branch.HasPending)) branches.Each(DrainPending);
    }

    /// <summary>Damage to every hittable enemy (Inferno and the like: Unpowered, their block first), dealt by <paramref name="dealer"/>.</summary>
    internal static void DamageAllEnemies(SimState state, int amount, int dealer)
    {
        foreach (var enemy in state.Targetable.ToList()) Damage(state, enemy, amount, dealer);
    }

    /// <summary>
    /// A player loses HP (after block and the HP-loss modifiers). Taken counts it all; their HP, when tracked, goes down, and
    /// at 0 something prevents death if it can (CreatureCmd.Kill → Hook.ShouldDie: Fairy in a Bottle first, then
    /// ShouldDieLate: Lizard Tail), healing them from 0 once the death held back is told (<see cref="HeldBackDeaths"/>); the rest of
    /// that hit is lost. With nothing left, they die. The same for every player, with their own potions and relics (decision #93). A
    /// player whose death is being held back is at 0 until then, and nothing more is taken (the game's damage skips a dead target).
    /// </summary>
    private static void Lose(SimState state, int player, int lost)
    {
        var simPlayer = state.MutablePlayer(player);
        simPlayer.Taken += lost;
        if (lost <= 0 || simPlayer.Hp == int.MaxValue || simPlayer.Died || state.Forecasting) return;
        if (simPlayer.HeldBackDeathsToTell > 0) return;
        simPlayer.Hp -= lost;
        if (simPlayer.Hp > 0) return;
        AtZero(state, player, forced: false);
    }

    /// <summary>
    /// The deaths held back of <paramref name="player"/>, as CreatureCmd.Kill takes each after the damage: Hook.AfterDeath with wasRemovalPrevented
    /// true, every listener in the game's order, then Hook.AfterPreventingDeath told to the preventer alone: Fairy in a Bottle's heals them from 0
    /// (CreatureCmd.Heal, Hook.AfterCurrentHpChanged told the HP it gave them), a listener whose ShouldDieLate held it back runs its own code (Lizard
    /// Tail's flash, its use and its heal from 0: decision #715).
    /// </summary>
    private static void HeldBackDeaths(SimState state, int player)
    {
        if (state.Player(player) is not { HeldBackDeathsToTell: > 0 }) return;
        while (state.Player(player) is { HeldBackDeathsToTell: > 0 })
        {
            state.MutablePlayer(player).HeldBackDeathsToTell--;
            TellDeath(state, player, removalPrevented: true);
        }
        var saved = state.MutablePlayer(player);
        var heal = saved.HeldBackHeal;
        var preventer = saved.HeldBackBy;
        var preventerOwner = saved.HeldBackByOwner;
        saved.HeldBackHeal = 0;
        saved.HeldBackBy = null;
        if (saved.Died) return;
        if (heal > 0)
        {
            saved.Hp = heal;
            TellHpChanged(state, player, heal);
        }
        if (preventer != null && SimModels.Get(preventer) is { } model) model.AfterPreventingDeath(state, preventerOwner, player);
    }

    /// <summary>
    /// CreatureCmd.Kill of a player (The Gambit's): Creature.LoseHpInternal of all their HP (Taken counts it, as any HP they lose), then
    /// Hook.ShouldDie unless <paramref name="forced"/> (Fairy in a Bottle, then Lizard Tail, healing them from 0), else they die. Nothing on a
    /// player already dead. HP not tracked (int.MaxValue, a test's board): they die, nothing counted.
    /// </summary>
    internal static void KillPlayer(SimState state, int player, bool forced)
    {
        if (state.Forecasting) return; // a projection follows no one's death (decision #308)
        var simPlayer = state.MutablePlayer(player);
        if (simPlayer.Died) return;
        var hp = simPlayer.Hp;
        if (hp != int.MaxValue) simPlayer.Taken += Math.Max(0, hp);
        simPlayer.Hp = 0;
        // Creature.LoseHpInternal of all their HP, told (decision #424), before the death's check.
        if (hp != int.MaxValue && hp > 0) TellHpChanged(state, player, -hp);
        AtZero(state, player, forced);
        // Their death told as the kill runs it (Hook.AfterDeath inside CreatureCmd.Kill: decision #454), a held-back one healed after.
        PlayerDeaths(state);
    }

    /// <summary>
    /// CreatureCmd.Kill of each creature of a list in turn (DoomPower.DoomKill: the doomed it worked out first), each not dead yet: an enemy dies and
    /// its death's hooks run before the next is killed (CreatureCmd.Kill runs Hook.AfterDeath as it dies: AllyDeaths, a main enemy's Minions with
    /// it), so they run before the kill tells its list (Hook.AfterDiedToDoom, after DoomKill's foreach); a player loses all their HP unless something
    /// holds the death back (KillPlayer); a living pet dies as any pet's death goes (KillPet). A projection follows no one's death (decision #308): an
    /// enemy's is kept as a loss it didn't follow, all its HP (decision #848: SimEnemy.HpLossNotFollowed).
    /// </summary>
    internal static void KillEach(SimState state, IReadOnlyList<int> creatures)
    {
        if (state.Forecasting)
        {
            foreach (var creature in creatures) if (Who.IsEnemy(creature)) state.LosesUnfollowed(creature, int.MaxValue);
            return;
        }
        foreach (var creature in creatures)
        {
            if (Who.IsPet(creature)) KillPet(state, creature);
            else if (Who.IsPlayer(creature)) KillPlayer(state, creature, forced: false);
            else if (state.Enemy(creature) is { Alive: true } enemy)
            {
                var hp = enemy.Hp;
                state.MutableEnemy(creature)!.Hp = 0;
                TellHpChanged(state, creature, -hp);
                AllyDeaths(state);
            }
        }
    }

    /// <summary>
    /// A card's kill of each hittable enemy whose own power answers its question (End of Days: DoomPower.DoomKill of GetDoomedCreatures(HittableEnemies)):
    /// the list worked out first, each killed in turn (its death's hooks as it dies: KillEach), then the listeners told the list (AfterDiedToDoom).
    /// A question the power's code wasn't read for makes it unknown.
    /// </summary>
    private static IEnumerable<SimState> RunKillEach(SimState state, KillEachAction kill)
    {
        var killed = new List<int>();
        foreach (var enemy in state.Targetable)
        {
            if (!PowersOf(state, enemy.Id).Has(kill.Power)) continue;
            var doomed = (SimModels.Get(kill.Power.Name) as ReadModel)?.Answers(kill.Question, state, enemy.Id);
            if (doomed == null)
            {
                state.Unmodelled ??= $"{kill.Power.Name}'s {kill.Question} isn't read from its code: whom the kill takes isn't known";
                return new[] { state };
            }
            if (doomed.Value) killed.Add(enemy.Id);
        }
        if (killed.Count == 0) return new[] { state };
        KillEach(state, killed);
        if (state.Forecasting) return new[] { state }; // no death followed (decision #308), its losses kept (#848)
        if (kill.TellsDiedToDoom) TellDiedToDoom(state, killed);
        return DrainPending(state);
    }

    /// <summary>PowerModel.ShouldOwnerDeathTriggerFatal, as a power class's own question (ModelSpec.Tests) where it declares an answer (decision #622).</summary>
    internal const string FatalQuestion = "ShouldOwnerDeathTriggerFatal";

    /// <summary>
    /// Whether an enemy's death sets off Fatal (its every power answering ShouldOwnerDeathTriggerFatal true: Book Repair Knife's count, The Hunt's and
    /// Feed's test), as the asker runs (decision #622): the adapter's answer where each power's is a constant (SimEnemy.DeathSetsOffFatal: PowerModel's true,
    /// Minion's false); otherwise each power on it now asked its own answer, read from its code (Reattach's AreAllOtherSegmentsDead: every other segment
    /// dead, as the state stands), the rest answering PowerModel's true. Null where no power on it answers it (unknown: its code wasn't read).
    /// </summary>
    internal static bool? DeathSetsOffFatal(SimState state, SimEnemy enemy)
    {
        if (enemy.DeathSetsOffFatal is { } fatal) return fatal;
        bool? answer = null;
        foreach (var entry in enemy.Powers.Items)
            if ((SimModels.Get(entry.Name.Name) as ReadModel)?.Answers(FatalQuestion, state, enemy.Id) is { } asked) answer = (answer ?? true) && asked;
        return answer;
    }

    /// <summary>
    /// Hook.AfterDiedToDoom (DoomPower.DoomKill, after its kills): every listener told the list the kill went over, in the game's order, on the one
    /// state given (a listener that would branch there is an error, never a guess).
    /// </summary>
    internal static void TellDiedToDoom(SimState state, IReadOnlyList<int> creatures)
    {
        if (!Listens(state, nameof(SimModel.AfterDiedToDoom))) return;
        foreach (var (model, owner) in Listeners(state).ToArray())
        {
            if (!model.Overrides(nameof(SimModel.AfterDiedToDoom))) continue;
            if (Who.IsEnemy(owner) && state.Enemy(owner) is not { Alive: true }) continue; // its powers went at its death
            model.AfterDiedToDoom(state, owner, creatures);
        }
    }

    /// <summary>
    /// A player at 0 HP: what prevents their death if it can, unless forced (Hook.ShouldDie: Fairy in a Bottle's ShouldDie first, then every listener's
    /// ShouldDieLate in the game's order, the first that says no the preventer: Lizard Tail's, read from its code, decision #715), the death held back to
    /// be told (SimPlayer.HeldBackDeathsToTell: PlayerDeaths tells it once the damage is over, then its preventer's AfterPreventingDeath); else they die.
    /// </summary>
    private static void AtZero(SimState state, int player, bool forced)
    {
        var simPlayer = state.MutablePlayer(player);
        simPlayer.Hp = 0;
        if (forced)
        {
            simPlayer.Died = true;
        }
        else if (simPlayer.Fairies > 0)
        {
            simPlayer.Fairies--;
            simPlayer.FairiesUsed++;
            simPlayer.HeldBackHeal = simPlayer.FairyHeal;
            simPlayer.HeldBackDeathsToTell++;
        }
        else if (DeathPreventer(state, player) is { } preventer)
        {
            simPlayer = state.MutablePlayer(player);
            simPlayer.HeldBackBy = preventer.Model.Name;
            simPlayer.HeldBackByOwner = preventer.Owner;
            simPlayer.RevivedBy = preventer.Model.Name;
            simPlayer.HeldBackDeathsToTell++;
        }
        else
        {
            simPlayer.Died = true;
        }
    }

    /// <summary>
    /// Hook.ShouldDie's late pass of <paramref name="player"/> at 0 HP (decision #715): the first listener in the game's order whose ShouldDieLate says no
    /// (Lizard Tail, unused), or null. A listener already holding back a death of theirs isn't asked again: the game heals them before anything else
    /// could kill them (its AfterPreventingDeath runs inside the kill), where the simulator tells it once the damage is over.
    /// </summary>
    private static (SimModel Model, int Owner)? DeathPreventer(SimState state, int player)
    {
        var holding = state.Player(player)?.HeldBackBy;
        foreach (var (model, owner) in Listeners(state))
            if (model.Overrides(nameof(SimModel.ShouldDieLate)) && model.Name != holding && !model.ShouldDieLate(state, owner, player)) return (model, owner);
        return null;
    }

    /// <summary>
    /// CreatureCmd.Damage of a player, the one path for every such command a card's or a model's code runs (decision #219): Hook.ModifyDamage with
    /// its caps (CalcDamage), Hook.AfterModifyingDamageAmount for each modelled source that changed the amount, then their block unless it's
    /// Unblockable (Creature.DamageBlockInternal), the HP-loss pipeline and the hit's reactions, each told the command's own dealer, props and card
    /// (its cardSource: the card for an HP cost, none for a hook's): Lands. <paramref name="fired"/>: the model whose command it is, logged with the
    /// amount before the sources that changed it are told (its hook acts, then the command runs). <paramref name="label"/> names it in Incoming
    /// Damage's breakdown. Returns the damage after the math.
    /// </summary>
    internal static int DamagePlayer(SimState state, string label, int player, decimal baseDamage, SimProps props, int? dealer, SimCard? card, (string Name, int Owner)? fired = null)
    {
        var damage = new DamageCtx(dealer, player, props, card, card == null ? null : state.CurrentPlay);
        var modifiers = Listeners(state).Count == 0 ? null : new List<(SimModel Model, int Owner)>();
        var amount = CalcDamage(state, baseDamage, damage, captured: null, modifiers);
        if (fired is { } source) state.LogFired(source.Name, amount, source.Owner);
        if (modifiers != null) foreach (var (model, owner) in modifiers) model.AfterModifyingDamageAmount(state, owner, card);
        if (amount <= 0) return amount;
        Lands(state, label, player, amount, props, dealer, card);
        return amount;
    }

    /// <summary>The props every card's HP cost passes (CreatureCmd.Damage of its owner: Bloodletting's, Offering's, Corrupted's): LoseHpAction's.</summary>
    internal const SimProps HpCostProps = SimProps.Unblockable | SimProps.Unpowered | SimProps.Move;

    // ------------------------------------------------------------------ card play

    /// <summary>A script on its own (the state right after it), for tests of plays.</summary>
    public static void RunScriptTo(SimState state, SimScript script, out List<SimState> branches, out bool truncated)
    {
        var otherBranches = Scratch(state, out var work);
        truncated = Capped(work, () => RunScript(otherBranches, script));
        if (!truncated) AutoPlaysHeldToTheEnd(otherBranches);
        branches = Detached(otherBranches.States);
    }

    /// <summary>This play on its own: the state right after it resolves, per branch.</summary>
    public static void ApplyPlayTo(SimState state, SimPlay play, out List<SimState> branches, out bool truncated)
    {
        var otherBranches = Scratch(state, out var work);
        truncated = Capped(work, () => ApplyPlay(otherBranches, play));
        if (!truncated) AutoPlaysHeldToTheEnd(otherBranches);
        branches = Detached(otherBranches.States);
    }

    /// <summary>
    /// The search is over: its branches stop counting against its work (a copy made from them later, by a check or a test, is
    /// nobody's, and never meets the search's caps).
    /// </summary>
    private static List<SimState> Detached(List<SimState> states)
    {
        foreach (var state in states) state.Work = null;
        return states;
    }

    /// <summary>A branch set of its own for a script on its own (RunScriptTo, ApplyPlayTo).</summary>
    private static BranchSet Scratch(SimState state, out SimWork work)
    {
        work = new SimWork();
        var first = SimState.StartOfRun(state, work);
        MarkUnread(first);
        return new BranchSet(first);
    }

    /// <summary>
    /// A power or relic on the board whose hooks a game update made unreadable (SimModels.UnreadReason): the simulation can't follow what it
    /// does, so it's unknown, with why (decision #92), never exact without it.
    /// </summary>
    private static void MarkUnread(SimState state)
    {
        if (state.Unmodelled != null) return;
        foreach (var id in state.PlayerIds)
        {
            var player = state.Player(id)!;
            foreach (var entry in player.Powers.Items) if (SimModels.UnreadReason(entry.Name.Name) is { } why) { state.Unmodelled = why; return; }
            foreach (var entry in player.Relics.Items) if (SimModels.UnreadReason(entry.Name.Name) is { } why) { state.Unmodelled = why; return; }
            // A card class read from its code (decision #500) in their piles the same.
            foreach (var entry in player.Cards.Items) if (SimModels.UnreadReason(entry.Name.Name) is { } why) { state.Unmodelled = why; return; }
        }
        foreach (var enemy in state.Enemies)
        {
            foreach (var entry in enemy.Powers.Items) if (SimModels.UnreadReason(entry.Name.Name) is { } why) { state.Unmodelled = why; return; }
            // Its monster's own hooks the same (decision #427).
            if (SimModels.MonsterUnreadReason(enemy.Monster) is { } monsterWhy) { state.Unmodelled = monsterWhy; return; }
        }
    }

    /// <summary>Runs <paramref name="search"/> to the end or the memory cap (true), then frees what it held.</summary>
    private static bool Capped(SimWork work, Action search)
    {
        try
        {
            search();
            return false;
        }
        catch (SimCapped)
        {
            return true;
        }
        finally
        {
            work.Release();
        }
    }

    private static void ApplyPlay(BranchSet branches, SimPlay play) => RunScript(branches, SimScript.Of(play));

    /// <summary>Runs a script's actions in order on the branch set.</summary>
    private static void RunScript(BranchSet branches, SimScript script)
    {
        foreach (var action in script.Actions) Run(branches, action);
    }

    /// <summary>
    /// An action on every branch whose fight goes on (decisions #301, #469: a game command with a guard at its start returns there once the fight is ending); the card
    /// resolving and an attack context's end are the simulator's own bookkeeping and run on all (the hooks they tell stop there themselves), and so does an action whose game command has no guard at its start
    /// (<see cref="RunsAsTheFightEnds"/>): it follows the command's own path there.
    /// </summary>
    private static void Run(BranchSet branches, SimAction action)
    {
        if (action is CardResolvedAction or EndAttackContextAction || RunsAsTheFightEnds(action) || !AnyEnding(branches)) RunAction(branches, action);
        else
        {
            // Cards made as the fight ends are logged, and nothing else (decision #473: CardPileCmd.AddGeneratedCardsToCombat).
            if (action is CardEventAction { Event: CardEvent.Generated, LoggedAsTheFightEnds: true, YouMaySkip: false } made) MadeAsTheFightEnds(branches, made);
            RunWhileFighting(branches, action);
        }
    }

    /// <summary>
    /// The actions whose game command doesn't return at its start once the fight is ending (decision #469; <see cref="CommandsFollowedAsTheFightEnds"/>),
    /// each run there as its command goes: OstyCmd.Summon (SimEngine.Summon), CreatureCmd.Heal and GainMaxHp of a player (Osty's heal returns:
    /// HealOsty), CreatureCmd.Damage (an HP cost, a damage: the dead are skipped as its loop skips them, and the fight's log has no entry), and
    /// CreatureCmd.Kill (your Osty, the enemies a Doom kill takes: the living ones its question picks) and LoseMaxHp (a damage, then SetMaxHp).
    /// </summary>
    private static bool RunsAsTheFightEnds(SimAction action) =>
        action is SummonAction or HealAction or GainMaxHpAction or LoseHpAction or DamageAction or KillOstyAction or KillEachAction or LoseMaxHpAction;

    /// <summary>
    /// The game commands with no guard at their start for the fight's end that the simulator runs there as they go (decision #469), each with what
    /// they do then; FightEndTests holds each to its code (no such guard, on both branches), and every other command the simulator translates to
    /// one (a guard at its start, or a reviewed reason).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> CommandsFollowedAsTheFightEnds = new Dictionary<string, string>
    {
        ["OstyCmd.Summon"] = "Hook.ModifySummonAmount and AfterSummon reach no one; Osty alive gains the max HP and isn't healed (CreatureCmd.Heal returns for him); a dead or new Osty is set to it and stays at 0, with no Die For You; the fight's log has the summon",
        ["CreatureCmd.Heal"] = "a player is healed (its guard is IsEnding and not a player); Osty and an enemy aren't",
        ["CreatureCmd.GainMaxHp"] = "SetMaxHp, then that Heal: a player's max HP and heal come",
        ["CreatureCmd.Damage"] = "the damage lands on the living targets with its hooks; CombatHistory.DamageReceived is logged only while the fight isn't ending",
        ["CreatureCmd.Kill"] = "the creature dies, its death told",
        ["CreatureCmd.LoseMaxHp"] = "CreatureCmd.Damage of the HP above the new max, then SetMaxHp",
        // Decision #473: a card made then is in the fight's log and nowhere else (SimEngine.MadeAsTheFightEnds).
        ["CardPileCmd.AddGeneratedCardsToCombat"] = "the fight's log has each card made (CombatHistory.CardGenerated), then CardPileCmd.Add returns (IsEnding) and Hook.AfterCardGeneratedForCombat reaches no one: no pile gets it, nothing hears it",
        ["CardPileCmd.AddGeneratedCardToCombat"] = "it hands the card to AddGeneratedCardsToCombat",
        ["CardPileCmd.AddToCombatAndPreview"] = "each card through AddGeneratedCardToCombat (for a living player), then its preview (the screen only)",
    };

    /// <summary>The action on the branches whose fight goes on (its own method: the fast path above captures nothing).</summary>
    private static void RunWhileFighting(BranchSet branches, SimAction action) => WhileFighting(branches, () => RunAction(branches, action));

    private static void RunAction(BranchSet branches, SimAction action)
    {
        switch (action)
        {
            case FixedHitsAction fixedHitsAction: RunFixedHits(branches, fixedHitsAction); break;
            case HitYouAction hitYouAction: branches.Do(branch => LandBlockable(branch, hitYouAction.Name, hitYouAction.Amount)); break;
            case FirstPlayOnly firstPlayOnly:
                foreach (var simAction in branches.States.Count > 0 && branches.States[0].CurrentPlay is { PlayIndex: > 0 } ? firstPlayOnly.LaterPlays ?? Array.Empty<SimAction>() : firstPlayOnly.Actions) Run(branches, simAction);
                break;
            case CardResolvedAction cardResolvedAction:
                branches.Do(branch => CardResolved(branch, cardResolvedAction));
                HandEmptied(branches, cardResolvedAction.Owner);
                HookStep(branches, nameof(SimModel.AfterPlayResolved), (model, owner, branch) => model.AfterPlayResolved(branch, owner, cardResolvedAction.Owner));
                break;
            case OrbAction orbAction: RunOrb(branches, orbAction); break;
            case ShootAction: RunShoot(branches); break;
            case ImpaleAction: RunImpale(branches); break;
            case DislodgeAllAction: RunDislodgeAll(branches); break;
            case DamageAction damageAction: RunDamage(branches, damageAction); break;
            case ExecuteAction ex: RunExecute(branches, ex); break;
            case StripBlockAction: branches.Do(StripBlock); break;
            // PowerCmd.Remove of the target's power: no guard of its own (a dead creature's goes too), nothing where it has none.
            case RemoveTargetPowerAction removeTargetPowerAction:
                branches.Do(branch => { if (branch.CurrentPlay?.Target is { } target && target != Who.None) RemovePower(branch, target, removeTargetPowerAction.Power); });
                break;
            case RemoveOwnPowerAction removeOwnPowerAction: branches.Do(branch => RemovePower(branch, branch.CurrentPlay?.Owner ?? Who.You, removeOwnPowerAction.Power)); break;
            case ModelCommandAction command: branches.Each(branch => RunModelCommand(branch, command.Power, command.Method)); break;
            case KillEachAction killEachAction: branches.Each(branch => RunKillEach(branch, killEachAction)); break;
            case TriggerPoisonAction: branches.Each(branch => RunModelCommand(branch, PowerId.Poison.Name, "Trigger")); break;
            case KillOstyAction: branches.Do(branch => OstyLoses(branch, Who.You, branch.You.OstyHp)); break;
            case OrbPassiveAction orbPassiveAction: RunOrbPassive(branches, orbPassiveAction); break;
            case GainArrowSlotsAction gainArrowSlotsAction:
                branches.Do(branch => { if (branch.Player(branch.CurrentPlay?.Owner ?? Who.You) != null) branch.MutablePlayer(branch.CurrentPlay?.Owner ?? Who.You).Arrows += gainArrowSlotsAction.Count; });
                break;
            case EtherealInHandAction: branches.Do(branch => EtherealInHand(branch, branch.CurrentPlay?.Owner ?? Who.You)); break;
            case RetainInHandAction { Drawn: true }: branches.Do(branch => RetainDrawn(branch, branch.CurrentPlay?.Owner ?? Who.You)); break;
            case RetainInHandAction: branches.Do(branch => RetainInHand(branch, branch.CurrentPlay?.Owner ?? Who.You)); break;
            // A roll of the discard pile's upgradable cards whose population is read: each way it goes a branch (decision #683).
            case UpgradeCardsAction { RandomCount: { } rolled, Piles: UpgradedPiles.Discard, Picked: false } upgradeRoll:
                branches.Each(branch => UpgradeRandomDiscarded(branch, branch.CurrentPlay?.Owner ?? Who.You, rolled, upgradeRoll.Source)); break;
            case UpgradeCardsAction upgradeCardsAction: branches.Do(branch => UpgradeCards(branch, branch.CurrentPlay?.Owner ?? Who.You, upgradeCardsAction.Piles, upgradeCardsAction.Source, upgradeCardsAction.Random, upgradeCardsAction.Picked)); break;
            case SummonAction summonAction: RunSummon(branches, summonAction); break;
            case HealAction healAction: RunHeal(branches, healAction); break;
            case GainMaxHpAction gainMaxHpAction: RunGainMaxHp(branches, gainMaxHpAction); break;
            case AddReplaysAction addReplaysAction: branches.Each(branch => AddReplays(branch, addReplaysAction)); break;
            case SetAppliedPowerVarAction setAppliedPowerVarAction: branches.Do(branch => SetAppliedPowerVar(branch, setAppliedPowerVarAction)); break;
            case ChangeCostsAction changeCostsAction: branches.Each(branch => ChangeCosts(branch, changeCostsAction)); break;
            case CardPlayAction cardPlayAction: RunCardPlay(branches, cardPlayAction); break;
            case PotionUseAction potionUseAction: RunPotionUse(branches, potionUseAction); break;
            case AttackAction at: RunAttack(branches, at); break;
            case BeginAttackContextAction: BeginAttackContext(branches); break;
            case EndAttackContextAction: EndAttackContext(branches); break;
            case GainBlockAction gainBlockAction: RunBlock(branches, gainBlockAction); break;
            case ApplyPowerAction applyPowerAction: RunApplyPower(branches, applyPowerAction); break;
            case ModifyAimedPowerAction modifyAimedPowerAction: branches.Each(branch => RunModifyAimed(branch, modifyAimedPowerAction)); break;
            case CardEventAction cardEventAction: RunCardEvent(branches, cardEventAction); break;
            case DrawnCardAction drawnCardAction: branches.Each(branch => RunDrawnCard(branch, drawnCardAction)); break;
            case AutoPlayCardsAction autoPlayCardsAction: RunAutoPlayCards(branches, autoPlayCardsAction); break;
            case ProcurePotionAction: RunProcurePotion(branches); break;
            case GainGoldAction: HookStep(branches, nameof(SimModel.AfterGoldGained), (model, owner, branch) => model.AfterGoldGained(branch, owner, branch.CurrentPlay?.Owner ?? Who.You)); break;
            case LoseMelodiesAction: branches.Do(LoseMelodies); break;
            case AutoPlayFromDrawAction autoPlayFromDrawAction:
                branches.Each(branch => AutoPlayFromDraw(branch, branch.CurrentPlay?.Owner ?? Who.You, CountOf(branch, autoPlayFromDrawAction.CountFrom, autoPlayFromDrawAction.Count), autoPlayFromDrawAction.ForceExhaust, autoPlayFromDrawAction.Upgrade));
                break;
            case ShuffleDrawPileAction shuffleDrawPileAction:
                // CardPileCmd.Shuffle: the discard pile into the draw pile, then AfterShuffle (Whittling Knife, Biiig Hug); one only when it's
                // needed (a draw pile shorter than it looks at, a discard pile to shuffle in: ShuffleIfNecessary, Ki Chant's) waits for that.
                branches.Each(branch =>
                {
                    var owner = branch.CurrentPlay?.Owner ?? Who.You;
                    if (!DrawsFromPile(branch, owner)) return new[] { branch };
                    var pile = branch.Player(owner)!.Draw!;
                    if (shuffleDrawPileAction.WhenShorterThan > 0 && (pile.Count >= shuffleDrawPileAction.WhenShorterThan || pile.DiscardCount == 0)) return new[] { branch };
                    // Its draw pile's cards put back on top after it (Ki Chant, decision #703): the discard pile alone shuffled, beneath them. AfterShuffle
                    // runs before they're put back, with them shuffled in (decision #722: SimDrawPile.MixedTop), then they go back on top.
                    var keepsOnTop = shuffleDrawPileAction.KeepsDrawOnTop && shuffleDrawPileAction.WhenShorterThan > 0;
                    branch.MutablePlayer(owner).Draw = keepsOnTop ? pile.ShuffledBeneath() : pile.ShuffledWithDiscard(HandMovedIn(branch, shuffleDrawPileAction.HandIn));
                    var shuffled = ProcCardEvent(branch, CardEvent.Shuffled, count: 1, owner);
                    if (!keepsOnTop) return shuffled;
                    var putBack = shuffled.ToList();
                    foreach (var after in putBack)
                        if (after.Player(owner)?.Draw is { MixedTop: > 0 } mixed) after.MutablePlayer(owner).Draw = mixed.PutBackOnTop();
                    return putBack;
                });
                break;
            case TakeToHandAction takeToHandAction: branches.Each(branch => RunTakeToHand(branch, takeToHandAction)); break;
            case LookAtTopAction lookAtTopAction: branches.Each(branch => RunLookAtTop(branch, lookAtTopAction)); break;
            case ExhaustFromHandAction exhaustFromHandAction: branches.Each(branch => RunExhaustFromHand(branch, exhaustFromHandAction)); break;
            case ExhaustedEnergyAction exhaustedEnergy:
                // Its own play went before its exhaust: an enchantment's replays it may have changed (Glam's, spent by the play) aren't followed, where its
                // hook asks its play count (decision #536: its read shape).
                if (exhaustedEnergy.Card is { ExhaustReplays: > 0, ExhaustTimes: SimExhaustTimes.PlayCount }) branches.Do(branch => branch.Unmodelled ??= OwnExhaustReplaysUnknown);
                branches.Each(branch => ExhaustedEnergy(branch, exhaustedEnergy.Player, exhaustedEnergy.Card, exhaustedEnergy.Energy, exhaustedEnergy.Card.ExhaustTimes, replays: 0));
                break;
            case LeaveHandAction leaveHandAction: branches.Do(branch => RunLeaveHand(branch, leaveHandAction)); break;
            case PickDiscardOntoDrawTopAction: branches.Each(PickDiscardOntoDrawTop); break;
            case TakeFromHandAction takeFromHandAction: RunTakeFromHand(branches, takeFromHandAction); break;
            case NotModelledAction notModelledAction: branches.Do(branch => branch.Unmodelled ??= notModelledAction.Reason); break;
            case KeepTargetDebuffsAction: branches.Do(KeepTargetDebuffs); break;
            case KeepAmountAction keepAmount: branches.Do(branch => KeepAmount(branch, keepAmount)); break;
            case StunTargetAction:
                branches.Do(branch =>
                {
                    if (branch.CurrentPlay?.Target is { } aimed && Who.IsEnemy(aimed) && branch.Enemy(aimed) is { Alive: true } stunned && StunTakes(branch, stunned))
                        Stun(branch.MutableEnemy(aimed)!);
                });
                break;
            case SpreadKeptDebuffsAction: branches.Each(SpreadKeptDebuffs); break;
            case UnreadAction unreadAction: branches.Do(branch => branch.Unmodelled ??= SimState.Unread(unreadAction.Member)); break;
            case GainEnergyAsHeldAction:
                branches.Each(branch => (branch.CurrentPlay?.Owner ?? Who.You) is var playOwner && branch.Player(playOwner) is { Energy: > 0 } player
                    ? ProcCardEvent(branch, CardEvent.EnergyGained, player.Energy, playOwner, indirect: false) : new[] { branch });
                break;
            case WhenAction whenAction: RunWhen(branches, whenAction); break;
            case AskAction askAction: RunAsk(branches, askAction); break;
            case LoseHpAction loseHpAction: branches.Do(branch => LoseHp(branch, branch.CurrentPlay?.Card.Name ?? "HP cost", loseHpAction.Amount, branch.CurrentPlay?.Owner ?? Who.You, branch.CurrentPlay?.Card)); break;
            case LoseMaxHpAction loseMaxHpAction:
                branches.Each(branch => LoseMaxHp(branch, branch.CurrentPlay?.Owner ?? Who.You, branch.CurrentPlay?.Card.Name ?? "max HP", branch.CurrentPlay?.Owner ?? Who.You, loseMaxHpAction.Amount,
                    card: branch.CurrentPlay?.Card));
                break;
            default: throw new NotSupportedException($"No runner for {action.GetType().Name}");
        }
        // Events raised inside its hits or deaths (an arrow knocked loose) run once the action is over.
        if (branches.States.Any(branch => branch.HasPending)) branches.Each(DrainPending);
    }

    // ------------------------------------------------------------------ end of turn

    /// <summary>
    /// The auto-play phase of the players' end of turn (CombatManager.EndPlayerTurnPhaseOneInternal: PlayerTurnPhase.AutoPostPlay,
    /// Hook.AfterAutoPostPlayPhaseEntered for each player ending the turn, in player order), before BeforeSideTurnEnd. For each
    /// player, hook listeners run their powers and relics first (Stampede's and Simpleton's picks from their hand, read from their code: decision #756),
    /// then the cards in their piles (I Am Invincible on top of their draw pile, then every card listener's read hook: Howl from Beyond in their exhaust
    /// pile, decision #553). Auto-played cards cost nothing (CardCmd.AutoPlay); one aimed at an enemy takes a random hittable one. A teammate's Stampede
    /// and Simpleton pick from their hand: followed only with their hand (decision #25); what's shown leaves it out (SimState.WithoutTeammateHands), so
    /// such a pick there is each card their hand could hold (decision #892: AutoPlayUnseen).
    /// </summary>
    private static void AutoPostPlay(BranchSet branches)
    {
        static bool Any(SimPlayer player) => player.InvincibleTop != null || player.Draw?.HasInvincible == true;
        if (!branches.States.Any(branch => Any(branch.You) || branch.Teammates.Any(Any)) && !AnyListens(branches, nameof(SimModel.AfterAutoPostPlayPhaseEntered))) return;
        // Your turn is over: block gained now (the auto-played card's, Daughter of the Wind's on it) is end-of-turn block in the
        // Incoming Damage breakdown, as the forecast check counts it.
        branches.Do(branch => branch.EndOfTurnNow = true);
        foreach (var player in branches.States[0].PlayerIds) AutoPostPlayOf(branches, player);
    }

    /// <summary>One player's auto-plays.</summary>
    private static void AutoPostPlayOf(BranchSet branches, int player)
    {
        SimPlayer PlayerIn(SimState state) => state.Player(player)!;
        bool Alive(SimState state) => state.TakesPart(player);
        // Hook.AfterAutoPostPlayPhaseEntered tells every listener of CombatState.IterateHookListeners in turn, the list built before it tells any (one gained
        // during the phase doesn't act): each creature's powers in the order applied, its relics, then the cards in its piles. Every listener's hook is read
        // from its code and asks whether the phase is its owner's (HookFact.EventIsOwners): the powers' and relics' first (decision #756: Stampede's and
        // Simpleton's picks from their owner's hand, each in a loop to its amount read each round, as the order their powers sit on them gives).
        HookStep(branches, nameof(SimModel.AfterAutoPostPlayPhaseEntered),
            (model, owner, branch) => model.ListensAsACard ? new Untouched(branch) : branch.TakesPart(player) ? model.AfterAutoPostPlayPhaseEntered(branch, owner, player) : new[] { branch });
        // Then the cards in their piles: I Am Invincible on top of their draw pile plays itself (decision #657: a card play of it, CardCmd.AutoPlay). With
        // your draw pile (decision #91): certain when it's known to be on top, else a chance (how many of the unordered rest are copies of it). None once
        // the fight is won earlier in the phase (decision #756: CardPileCmd.AutoPlayFromDrawPile returns at its start once IsOverOrEnding, as a pick's
        // CardCmd.AutoPlay does).
        branches.Each(branch =>
        {
            if (FightOver(branch)) return new[] { branch };
            if (PlayerIn(branch).Draw is { } pile && Alive(branch)) return InvincibleFromPile(branch, player, pile);
            var top = PlayerIn(branch).InvincibleTop;
            if (top == null || !Alive(branch)) return new[] { branch };
            return PlayFromPile(branch, player, top, forceExhaust: false, upgrade: false);
        });
        // Then every card listener's AfterAutoPostPlayPhaseEntered for this player (decision #553: Howl from Beyond playing itself from its owner's exhaust
        // pile, each copy in the game's order of their cards: ReadModel.RunPileCopies; the draw pile, I Am Invincible's, before the exhaust pile).
        HookStep(branches, nameof(SimModel.AfterAutoPostPlayPhaseEntered),
            (model, owner, branch) => !model.ListensAsACard ? new Untouched(branch) : branch.TakesPart(player) ? model.AfterAutoPostPlayPhaseEntered(branch, owner, player) : new[] { branch });
        // The cards their hand could have held are asked by nothing after their phase (decision #892): branches that differ only in them are one.
        if (branches.States.Any(branch => PlayerIn(branch).Unseen != null))
            branches.Each(branch =>
            {
                if (PlayerIn(branch).Unseen != null) branch.MutablePlayer(player).Unseen = null;
                return new[] { branch };
            });
    }

    /// <summary>
    /// I Am Invincible (IAmInvincible.AfterAutoPostPlayPhaseEntered): a copy that's the top card of your draw pile plays itself (CardPileCmd.AutoPlayFromDrawPile:
    /// CardCmd.AutoPlay of it, decision #657), as a pile's card plays (SimEngine.PlayFromPile: free, a listener's ShouldPlay asked of its card, its block through
    /// the block math as it lands, then where its play leaves it). The known top decides it; else the top is any card of the rest, each equally likely: a branch
    /// where it's a copy (their share), and one where it isn't (nothing happens; which card it is stays unknown, close enough for the rest of the turn).
    /// </summary>
    private static IEnumerable<SimState> InvincibleFromPile(SimState state, int player, SimDrawPile pile)
    {
        IEnumerable<SimState> Play(SimState branch, SimDrawCard card, SimDrawPile after)
        {
            branch.MutablePlayer(player).Draw = after;
            return PlayFromPile(branch, player, card, forceExhaust: false, upgrade: false);
        }
        if (pile.Top.Count > 0)
            return pile.Top[0].ActsFromTop ? Play(state, pile.Top[0], pile.WithoutTop()) : new[] { state };
        var total = pile.RestCount;
        var copies = pile.Rest.Select((group, index) => (group, index)).Where(candidate => candidate.group.Card.ActsFromTop).ToList();
        if (total == 0 || copies.Count == 0) return new[] { state };
        var result = new List<SimState>();
        var other = total - copies.Sum(copy => copy.group.Count);
        // The last option is the branch it rolls from (decision #502: a copy fewer, as every roll's; each copy is made from it before it changes).
        var weight = state.Weight;
        var options = copies.Count + (other > 0 ? 1 : 0);
        var made = 0;
        foreach (var (copy, index) in copies)
        {
            var branch = state.Branch(last: ++made == options);
            branch.Weight = weight * copy.Count / total;
            result.AddRange(Play(branch, copy.Card, pile.WithoutOneOf(index)));
        }
        if (other > 0)
        {
            var rest = state.Branch(last: true);
            rest.Weight = weight * other / total;
            result.Add(rest);
        }
        return result;
    }

    /// <summary>
    /// Why a teammate's end-of-turn pick from their hand (Stampede, Simpleton) is unknown: their hand's cards aren't followed (left out of what's shown: decision
    /// #25; or a card they drew joined it: decision #730, SimEngine.DrawCounted), and the cards it could hold (decision #892: SimPlayer.Unseen) weren't read.
    /// </summary>
    internal const string TeammatesPickUnknown = "a teammate's end-of-turn auto-play from their hand, whose cards aren't followed (left out of what's shown, or a card they drew)";

    /// <summary>
    /// A card from its owner's hand that an auto-play doesn't play (a listener's ShouldPlay says no, no enemy to aim at): out of their hand to its result pile
    /// unplayed (decisions #820, #822: CardCmd.AutoPlay's MoveToResultPileWithoutPlaying, UnplayedToResultPile) before what counts the hand after (Regret as the
    /// turn ends) or shuffles that pile in: their discard pile as its play's profile (SimPlay.PileProfile), or their exhaust pile as its exhausted profile
    /// (SimPlay.ExhaustProfile), its exhaust heard; a followed copy goes with it.
    /// </summary>
    internal static IEnumerable<SimState> LeavesHandUnplayed(SimState state, int player, SimHandCard card)
    {
        var simPlayer = state.MutablePlayer(player);
        simPlayer.HandCount = Math.Max(0, simPlayer.HandCount - 1);
        var play = card.Plays.Count > 0 ? card.Plays[0] : null;
        return UnplayedToResultPile(state, player, play?.Card?.Card, exhaustOnNextPlay: false,
            intoExhaustPile: branch => HandCardIntoExhaustPile(branch, player, card.Name, play?.ExhaustProfile, play?.PileProfile),
            intoDiscardPile: branch =>
            {
                HandCopyAutoPlayed(branch.MutablePlayer(player), card.Name, play?.PileProfile);
                UnplayedIntoDiscardPile(branch, player, play?.PileProfile);
            });
    }

    /// <summary>
    /// A read model's auto-play from its owner's hand (decision #756: AutoPlayFromHandStep, Stampede's and Simpleton's CardCmd.AutoPlay of their pick): the
    /// game's random pick among the cards of <paramref name="player"/>'s hand its filter lets through, their Attacks where <paramref name="attacksOnly"/>,
    /// at the lowest live cost where <paramref name="cheapest"/>. A branch per card, by its share (CombatCardSelection.NextItem: each equally
    /// likely; among rolled costs, each card's exact chance: decision #533), and per hittable target for a card aimed at one (SimPlay.TargetId). A card
    /// that changes the hand (it draws or makes cards) still plays; later auto-plays in that branch aren't predicted (CardResolved). One with no play
    /// built ends them too. A pick that read rolled costs leaves each other card it could have taken with its roll unknown (what it didn't pick says
    /// something of every roll together: SimHandCard.WithRollUnknown).
    /// </summary>
    internal static IEnumerable<SimState> AutoPlayFromHand(SimState state, int player, bool attacksOnly, bool cheapest)
    {
        var yours = player == Who.You;
        var hand = state.Player(player)!.AutoHand;
        if (hand == null)
        {
            // A teammate's hand is left out of what's shown (decision #25: SimState.WithoutTeammateHands), or holds a card they drew that isn't read (decision
            // #730): with none in it, nothing to pick; else which card their pick takes, if any, isn't known without their cards (decision #729).
            if (!yours && state.Player(player)!.HandCount <= 0) return new[] { state };
            // The cards it could hold, where the board read them (decision #892): each card their pick could take followed.
            if (!yours && state.Player(player)!.Unseen is { } unseen) return AutoPlayUnseen(state, player, unseen, attacksOnly, cheapest);
            // A pick is due from a hand the board never read for one (a card made during the turn gave the power): unknown, never no play.
            state.Unmodelled ??= yours ? "an end-of-turn auto-play from a hand not read for it" : TeammatesPickUnknown;
            return new[] { state };
        }
        if (state.AutoPlaysUnknown)
        {
            // A pick is due from a hand the simulator lost track of (a card made or brought back cards, one drawn can't be played).
            state.Unmodelled ??= "an end-of-turn auto-play from a hand that changed in a way not simulated";
            return new[] { state };
        }
        // The game's pick among the cards the filter lets through (decision #756: AutoPlayFromHandStep), each as likely: their Attacks (Stampede's; the
        // Unplayable ones aren't in AutoHand), among those at the lowest live cost (Simpleton's: Cheapest, an X cost last).
        var among = attacksOnly ? hand.Where(handCard => handCard.IsAttack).ToList() : hand;
        var picked = cheapest ? Cheapest(state, player, among) : HandPick.Even(among);
        var cards = picked.Cards;
        if (cards.Count == 0) return new[] { state };
        var result = new List<SimState>();
        // The last option is the branch it rolls from (decision #502: a copy fewer, as every roll's; each copy is made from it before it changes).
        var weight = state.Weight;
        for (var i = 0; i < cards.Count; i++)
        {
            var (card, share) = cards[i];
            var branch = state.Branch(last: i == cards.Count - 1);
            branch.Weight = weight * share;
            if (picked.RollsRead)
                branch.MutablePlayer(player).AutoHand = branch.Player(player)!.AutoHand!.Select(handCard =>
                    handCard.RolledCosts != null && handCard.Id != card.Id && cards.Exists(other => other.Card.Id == handCard.Id)
                        ? handCard.WithRollUnknown(RolledCostReadAgain) : handCard).ToList();
            var simPlayer = branch.MutablePlayer(player);
            simPlayer.AutoHand = simPlayer.AutoHand!.Where(handCard => handCard.Id != card.Id).ToList();
            PlayPicked(branch, player, card, target => new SimPick(card.Key, target), result);
        }
        return result;
    }

    /// <summary>
    /// The card an end-of-turn pick took from <paramref name="player"/>'s hand (out of its list already), auto-played (CardCmd.AutoPlay), its branches added
    /// to <paramref name="result"/>: a branch per hittable target for a card aimed at one, each recording <paramref name="pick"/> at its target.
    /// </summary>
    private static void PlayPicked(SimState branch, int player, SimHandCard card, Func<int, SimPick> pick, List<SimState> result)
    {
        // A listener's ShouldPlay says no (Smoggy's Smog cards, decision #475): it goes to the discard pile unplayed (CardCmd.AutoPlay).
        if (RefusesToPlay(branch, card.Plays))
        {
            result.AddRange(LeavesHandUnplayed(branch, player, card));
            return;
        }
        var yours = player == Who.You;
        if (card.Plays.Count == 0)
        {
            if (yours) branch.AutoPlayed++;
            branch.AutoPlaysUnknown = true;
            branch.Unmodelled ??= $"{card.Name} auto-played at end of turn: its play isn't simulated";
            Picked(branch, player, pick(Who.None));
            result.Add(branch);
            return;
        }
        var plays = AtAHittableEnemy(branch, card.Plays);
        if (plays.Count == 0)
        {
            // No target: it goes to the discard pile unplayed (CardCmd.AutoPlay), no card play logged (decision #823).
            result.AddRange(LeavesHandUnplayed(branch, player, card));
            return;
        }
        if (yours) branch.AutoPlayed++;
        var targetWeight = branch.Weight / plays.Count;
        for (var j = 0; j < plays.Count; j++)
        {
            var play = plays[j];
            var copy = branch.Branch(last: j == plays.Count - 1);
            copy.Weight = targetWeight;
            Picked(copy, player, pick(play.TargetId));
            var sub = new BranchSet(copy, nested: true);
            ApplyPlay(sub, play);
            result.AddRange(sub.States);
        }
    }

    /// <summary>
    /// An end-of-turn pick from <paramref name="player"/>'s hand recorded on its branch: yours in SimState.AutoPicks (decision #86), a teammate's in
    /// TeammateAutoPicks (decision #748), so the forecast check and the projection can keep the branches that picked what the game did.
    /// </summary>
    private static void Picked(SimState branch, int player, SimPick pick)
    {
        if (player == Who.You) branch.AutoPicks = [..branch.AutoPicks, pick];
        else branch.TeammateAutoPicks = [..branch.TeammateAutoPicks, new SimTeammatePick(player, pick)];
    }

    /// <summary>
    /// A player's Ethereal cards that exhaust at their turn end (CombatManager.DoTurnEnd: card.Keywords contains Ethereal): without the ones Ethereal only
    /// through a keyword pass that no listener's pass makes Ethereal now (decision #481: Hex's, removed as its caster dies, HexPower.AfterDeath, or its
    /// Hexed taken off).
    /// </summary>
    private static int Exhausting(SimState state, int player, SimPlayer simPlayer)
    {
        var exhausting = simPlayer.Fading;
        foreach (var card in simPlayer.KeywordFading)
            if (!KeywordAdded(state, player, card, SimKeyword.Ethereal)) exhausting--;
        return Math.Max(0, exhausting);
    }

    /// <summary>
    /// A card acting in <paramref name="player"/>'s hand is Ethereal (decision #508): by its own keywords, or by a pass that makes it so now (Hex's on its Hexed
    /// card). ResolveTurnEndCardEffects reads its keywords once it has acted, and exhausts it if so; DoTurnEnd leaves it out of the Ethereal cards before.
    /// </summary>
    internal static bool EtherealAsItActs(SimState state, int player, TurnEndCard card) =>
        card.Ethereal || card.EtherealByPasses is { } facts && KeywordAdded(state, player, facts, SimKeyword.Ethereal);

    /// <summary>
    /// Hook.ModifyKeywordsInCombat on a card of <paramref name="player"/>'s in their hand, held by its facts (decision #481): whether some listener's
    /// TryModifyKeywordsInCombat adds <paramref name="keyword"/> to it, each in the game's order (Hex's Ethereal on its owner's Hexed cards).
    /// </summary>
    internal static bool KeywordAdded(SimState state, int player, SimCard card, SimKeyword keyword)
    {
        var costed = new SimCostedCard(card, player, SimCardPile.Hand);
        foreach (var (model, owner) in Listeners(state))
            if (model.Overrides(nameof(SimModel.TryModifyKeywordsInCombat)) && model.TryModifyKeywordsInCombat(state, owner, costed) == keyword) return true;
        return false;
    }

    /// <summary>
    /// A player's Ethereal cards exhaust as their turn ends (CombatManager.DoTurnEnd: each Ethereal card left in hand, CardCmd.Exhaust, causedByEthereal),
    /// each event about its card (decision #445): Ethereal, of its type where the hand's types are kept (SimPlayer.FadingTypes, every one of them exhausting),
    /// of no known type otherwise (a listener testing it is unknown). Its class isn't known (SimCard.Picked). Each leaves the hand as it exhausts (decision
    /// #704: LeavesHand). DoTurnEnd lists the cards that act in hand and the
    /// Ethereal ones before either goes (decision #508): an Ethereal card that acts in hand isn't among these, it exhausts once it has acted (CardsActInHand).
    /// </summary>
    private static IEnumerable<SimState> EtherealExhausts(SimState state, int player)
    {
        var simPlayer = state.Player(player);
        if (simPlayer == null || !state.TakesPart(player)) return new[] { state };
        var fading = Exhausting(state, player, simPlayer);
        // The Ethereal cards that act in hand (decision #508): counted among the hand's Ethereal cards, exhausted once they act. Their types out of the
        // hand's, one each.
        var acting = 0;
        List<SimCardType>? actingTypes = null;
        foreach (var card in simPlayer.TurnEndCards)
            if (EtherealAsItActs(state, player, card))
            {
                acting++;
                (actingTypes ??= new List<SimCardType>()).Add(card.Source?.Type ?? SimCardType.None);
            }
        var exhausting = fading - acting;
        if (exhausting <= 0) return new[] { state };
        var types = simPlayer.FadingTypes is { } kept && kept.Count == simPlayer.Fading && fading == simPlayer.Fading ? kept : null;
        if (types != null && actingTypes != null)
        {
            var left = new List<SimCardType>(types);
            foreach (var type in actingTypes) if (!left.Remove(type)) { left = null; break; }
            types = left?.Count == exhausting ? left : null;
        }
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < exhausting; i++)
        {
            var card = new SimCard("", types?[i] ?? SimCardType.None) { Picked = true, Ethereal = true };
            // CardCmd.Exhaust returns at its start once the fight is ending (IsOverOrEnding): an exhaust that won it leaves the rest in hand.
            states = Then(states, branch => FightOver(branch)
                ? new[] { branch }
                : ProcCardEvent(LeavesHand(branch, player), CardEvent.Exhausted, count: 1, player, indirect: false, card: card, causedByEthereal: true));
        }
        return states;
    }

    /// <summary>
    /// Your side's turn ends (CombatManager.EndPlayerTurnPhaseOne/Two, decompile v0.113.1):
    ///  1. Hook.BeforeSideTurnEnd: every listener's VeryEarly (Orichalcum checks your block), then Early (Plating, Pael's Eye
    ///     exhausting your hand), then BeforeSideTurnEnd (Hailstorm, The Bomb, Cloak Clasp, Ripple Basin, Screaming Flagon, Stone
    ///     Calendar, Obsidian Vice...), in listener order: players in player order, their powers then their relics.
    ///  2. DoTurnEnd, each player in player order: orb passives (front first), Ethereal cards exhaust (Feel No Pain, Charon's
    ///     Ashes, Forgotten Soul, Dark Embrace react to each), then cards in hand act (Burn, Decay, Regret).
    ///  3. Each player's hand flushed (FlushPlayerHand: the cards without Retain to the discard pile, unless a listener's ShouldFlush keeps it: decision #707).
    ///  4. Hook.AfterSideTurnEnd (Constrict, Magic Bomb, Demise, Consuming Shadow, Parrying Shield, Lunar Pastry), then
    ///     AfterSideTurnEndLate (Disintegration, Insatiable Dominion).
    /// </summary>
    private static void EndOfTurn(BranchSet branches)
    {
        // No end of turn follows a fight that's over (decision #301: the turn loop ends the combat instead); one that ends during it stops there.
        // Where none comes to a player, their payouts of the turn's end are neither given up nor set up (decision #487): a mark, no step of its own.
        foreach (var branch in branches.States) NoTurnEnds(branch);
        if (AnyEnding(branches)) WhileFighting(branches, branches, static (fighting, _) => EndOfTurnSteps(fighting));
        else EndOfTurnSteps(branches);
        branches.Do(branch =>
        {
            (branch.EndOfTurnNow, branch.SideEnding) = (false, TurnSide.None);
            ExtraTurns(branch);
            NextTurnPayouts(branch);
            branch.BlockAtEnemyTurn = branch.You.Block;
            // Changed only where they differ, so an enemy shared with other branches isn't copied for nothing (decision #545).
            for (var i = 0; i < branch.Enemies.Count; i++)
            {
                var enemy = branch.Enemies[i];
                if (enemy.HpAtTurnEnd == Math.Max(0, enemy.Hp) && enemy.UnblockedAtTurnEnd == enemy.UnblockedInstances) continue;
                enemy = branch.MutableEnemyAt(i);
                (enemy.HpAtTurnEnd, enemy.UnblockedAtTurnEnd) = (Math.Max(0, enemy.Hp), enemy.UnblockedInstances);
            }
        });
    }

    private static void EndOfTurnSteps(BranchSet branches)
    {
        branches.Do(branch => (branch.EndOfTurnNow, branch.SideEnding) = (true, TurnSide.Players));
        HookStep(branches, nameof(SimModel.BeforeSideTurnEndVeryEarly), (model, owner, branch) => model.BeforeSideTurnEndVeryEarly(branch, owner));
        HookStep(branches, nameof(SimModel.BeforeSideTurnEndEarly), (model, owner, branch) => model.BeforeSideTurnEndEarly(branch, owner));
        DeathCheck(branches);
        HookStep(branches, nameof(SimModel.BeforeSideTurnEnd), (model, owner, branch) => model.BeforeSideTurnEnd(branch, owner));
        DeathCheck(branches);

        // 2. Each player's DoTurnEnd, in player order.
        // A kill there ends the fight: what's left of the turn's end doesn't run (decision #301). DoTurnEnd asks once, after the orb passives: a fight over
        // then leaves the hand alone, but one the Ethereal exhausts win still has its cards act (DoTurnEndCards asks nothing, both branches: decision #509),
        // their damage to their owner landing as CreatureCmd.Damage goes on once the fight is ending (decision #469).
        foreach (var player in branches.States[0].PlayerIds)
        {
            // Each player's id passed beside the step: no closure (decision #543).
            Fighting(branches, player, static (fighting, owner) => OrbPassives(fighting, owner));
            DeathCheck(branches); // kills by orb passives
            Fighting(branches, player, static (fighting, owner) =>
            {
                fighting.Each(owner, static (branch, handOwner) => EtherealExhausts(branch, handOwner));
                fighting.Each(owner, static (branch, handOwner) => CardsActInHand(branch, handOwner));
            });
            DeathCheck(branches);
        }

        // 3. Each player's hand flushed (EndPlayerTurnPhaseTwoInternal: FlushPlayerHand, decision #707), before AfterSideTurnEnd's draws find its room.
        Fighting(branches, static fighting => fighting.Do(FlushHands));

        // 4. AfterSideTurnEnd (Constrict, Magic Bomb, Demise, Consuming Shadow, Parrying Shield, Lunar Pastry), then
        // AfterSideTurnEndLate (Disintegration, Insatiable Dominion).
        HookStep(branches, nameof(SimModel.AfterSideTurnEnd), (model, owner, branch) => model.AfterSideTurnEnd(branch, owner));
        DeathCheck(branches); // kills by Consuming Shadow's evokes, Parrying Shield, Black Hole
        HookStep(branches, nameof(SimModel.AfterSideTurnEndLate), (model, owner, branch) => model.AfterSideTurnEndLate(branch, owner));

        // Deaths at the end of your turn run their hooks before the enemies act (arrows coming back: Twine's block).
        branches.Do(AllyDeaths);
        if (branches.States.Any(branch => branch.HasPending)) branches.Each(DrainPending);
    }

    // ------------------------------------------------------------------ enemy turn

    /// <summary>
    /// Hook.ShouldClearBlock of <paramref name="creature"/> (Creature.ClearBlock as its side's turn starts): the first listener in the game's order that
    /// says no (Barricade, Burrowed, Blur, Sturdy Clamp, read from their code), or null: its block is cleared.
    /// </summary>
    private static (SimModel Model, int Owner)? BlockClearPreventer(SimState state, int creature)
    {
        foreach (var (model, owner) in Listeners(state))
            if (!model.ShouldClearBlock(state, owner, creature)) return (model, owner);
        return null;
    }

    /// <summary>
    /// Creature.ClearBlock of <paramref name="creature"/> as its side's turn starts, on the state given: whether its block is kept (false: the caller clears
    /// it). Kept, Hook.AfterPreventingBlockClear is told to the listener that kept it, and to it alone (decision #706: Blur's flash, Sturdy Clamp's block
    /// down to 10), before the side's turn goes on.
    /// </summary>
    internal static bool KeepsBlock(SimState state, int creature)
    {
        var found = BlockClearPreventer(state, creature);
        if (found == null) return false;
        var preventer = found.Value;
        preventer.Model.AfterPreventingBlockClear(state, preventer.Owner, creature);
        return true;
    }

    private static void StripBlock(SimState state)
    {
        var enemy = state.Enemy(state.CurrentPlay?.Target ?? Who.None);
        if (enemy is not { Alive: true }) return;
        if (enemy.Block > 0)
        {
            var stripped = state.MutableEnemy(enemy.Id)!;
            stripped.Block = 0;
            stripped.BlockBroken = true;
            foreach (var (model, listenerOwner) in Listeners(state)) model.AfterBlockBroken(state, listenerOwner, enemy.Id, state.CurrentPlay?.Owner);
        }
    }

    /// <summary>
    /// CreatureCmd.LoseBlock: a living creature loses up to <paramref name="amount"/> of its block (Creature.LoseBlockInternal); one whose block that
    /// takes from above 0 to 0 tells every listener's Hook.AfterBlockBroken, <paramref name="remover"/> the breaker (null: no one). Nothing for an
    /// amount of 0 or less.
    /// </summary>
    internal static void LoseBlock(SimState state, int creature, int amount, int? remover)
    {
        if (amount <= 0) return;
        if (state.Enemy(creature) is { } enemy)
        {
            if (!enemy.Alive || enemy.Block <= 0) return;
            enemy = state.MutableEnemy(creature)!;
            enemy.Block = Math.Max(0, enemy.Block - amount);
            if (enemy.Block > 0) return;
            enemy.BlockBroken = true;
        }
        else if (state.Player(creature) is { Died: false, Block: > 0 })
        {
            var player = state.MutablePlayer(creature);
            player.Block = Math.Max(0, player.Block - amount);
            if (player.Block > 0) return;
        }
        else return;
        foreach (var (model, owner) in Listeners(state)) model.AfterBlockBroken(state, owner, creature, remover);
    }

    /// <summary>
    /// An enemy its own death's code brought back (SetHpStep on its dead owner), as CreatureCmd.Kill goes on after AfterDeath: its powers come off but
    /// the ones whose ShouldPowerBeRemovedAfterOwnerDeath is false (Creature.RemoveAllPowersAfterDeath, whatever its HP), and it's in the fight again.
    /// </summary>
    private static void Revive(SimState state, SimEnemy enemy)
    {
        enemy = state.MutableEnemy(enemy.Id)!;
        enemy.Revived = true;
        var powers = enemy.Powers;
        foreach (var entry in powers.Items)
            if (ComesOffAtDeath(state, enemy.Id, entry.Name)) powers = powers.Without(entry.Name);
        enemy.Powers = powers;
    }

    /// <summary>
    /// An enemy its death keeps in the fight dead (SimEnemy.KeptDead: Illusion's, Reattach's, Adaptable's), as CreatureCmd.Kill goes on after AfterDeath:
    /// its powers come off but the ones that stay (Creature.RemoveAllPowersAfterDeath: ComesOffAtDeath), each told its AfterRemoved; the ones that stay
    /// come back with it when it's healed.
    /// </summary>
    private static void KeptDeadLosesPowers(SimState state, int id)
    {
        var powers = PowersOf(state, id);
        List<(PowerId Power, int Amount, int Data)>? removed = null;
        foreach (var entry in powers.Items)
            if (ComesOffAtDeath(state, id, entry.Name)) (removed ??= new()).Add((entry.Name, entry.Amount, entry.Data));
        if (removed == null) return;
        var staying = powers;
        foreach (var (power, _, _) in removed) staying = staying.Without(power);
        SetPowers(state, id, staying);
        foreach (var (power, amount, data) in removed) TellRemoved(state, id, power, amount, data);
    }

    /// <summary>
    /// CombatManager.IsEnding (IsCombatEnding): no primary enemy alive (one without a power whose OwnerIsSecondaryEnemy is true: Minion's) and no
    /// listener's Hook.ShouldStopCombatFromEnding (Infested's, Stock's, Steam Eruption's: their deaths bring creatures in). The game asks the enemies'
    /// HP (Creature.IsAlive), not their kills: an attack on every enemy that killed them all is ending the fight while its results' hooks run, as a
    /// hit on the last one is. Hook.ShouldStopCombatFromEnding asks the powers of every creature in the fight (CombatState.IterateHookListeners): a
    /// dead enemy's too while they're on it, until CreatureCmd.Kill takes them once the damage that killed it is over (<see cref="KillNotYetRun"/>)
    /// and its death's AfterDeath has been told to every listener (SimEnemy.DeathBeingTold: Gremlin Horn's energy on an Infested Parasite's death), and on beta to the end of a move it died during (<see cref="Listening"/>); a dead one kept in the fight (SimEnemy.KeptDead: the Test Subject
    /// waiting to respawn) keeps the powers that stay on it (Adaptable's, which answers true), asked as long as it's there.
    /// </summary>
    internal static bool FightEnding(SimState state)
    {
        if (state.HeldOpenByTheDead) return false;
        foreach (var enemy in state.Enemies)
            if (enemy.Alive && !PowersOf(state, enemy.Id).Has(PowerId.Minion)) return false;
        foreach (var (model, owner) in Listeners(state))
            if (model.Overrides(nameof(SimModel.ShouldStopCombatFromEnding)) && model.ShouldStopCombatFromEnding(state, owner)) return false;
        foreach (var enemy in state.Enemies)
            if ((KillNotYetRun(enemy) || enemy.KeptDead || enemy.DeathBeingTold) && !Listening(state, enemy, alsoDead: null) && DeadHoldsTheFightOpen(state, enemy)) return false;
        return true;
    }

    /// <summary>
    /// A dead enemy whose CreatureCmd.Kill hasn't run yet (the damage that killed it is still going: SimEnemy.DeathHandled not set): its powers are
    /// still on it.
    /// </summary>
    private static bool KillNotYetRun(SimEnemy enemy) => !enemy.Alive && enemy.StartedAlive && !enemy.DeathHandled;

    /// <summary>
    /// A dead enemy's powers or its monster answer ShouldStopCombatFromEnding (what it adds to the game's listeners, in their order), with no list
    /// built: FightEnding is asked before most steps.
    /// </summary>
    private static bool DeadHoldsTheFightOpen(SimState state, SimEnemy enemy)
    {
        foreach (var entry in PowersOf(state, enemy.Id).Items)
            if (SimModels.Get(entry.Name.Name) is { } model && !model.ListensAsACard && model.Overrides(nameof(SimModel.ShouldStopCombatFromEnding))
                && model.ShouldStopCombatFromEnding(state, enemy.Id)) return true;
        return SimModels.Monster(enemy.Monster) is { } monster && monster.Overrides(nameof(SimModel.ShouldStopCombatFromEnding))
            && monster.ShouldStopCombatFromEnding(state, enemy.Id);
    }

    /// <summary>
    /// A player's death, told once the damage that killed them is over (CreatureCmd.Damage kills the creatures its results loop found dead, then
    /// CreatureCmd.Kill runs Hook.AfterDeath, wasRemovalPrevented false): every listener in the game's order, theirs too, on the state given (Covered
    /// goes as the teammate who gave it dies); then they're out of the fight (<see cref="PutOut"/>). A death held back (Fairy in a Bottle, Lizard
    /// Tail) is told first, with wasRemovalPrevented true (CreatureCmd.Kill's other path), then healed, and leaves them in it. A projection follows no
    /// one's death (decision #308).
    /// </summary>
    internal static void PlayerDeaths(SimState state)
    {
        if (state.Forecasting || !AnyPlayerDeathToTell(state)) return;
        foreach (var id in state.PlayerIds)
        {
            // One a damage still running brought: that damage tells it as it ends (SimState.DeathsAwaitingTheirDamage).
            if ((state.DeathsAwaitingTheirDamage & SimState.DeathBit(id)) != 0) continue;
            PlayerDeath(state, id);
        }
    }

    /// <summary>One player's deaths to tell (<see cref="PlayerDeaths"/>): one held back first, then theirs, and they're out of the fight.</summary>
    private static void PlayerDeath(SimState state, int player)
    {
        if (state.Forecasting) return;
        HeldBackDeaths(state, player);
        if (state.Player(player) is not { Died: true, DeathTold: false }) return;
        state.MutablePlayer(player).DeathTold = true;
        TellDeath(state, player, removalPrevented: false);
        if (AnyPlayerAlive(state)) PutOut(state, player);
    }

    /// <summary>
    /// One damage of every living player starts (an enemy's hit, a death's damage on them all: one CreatureCmd.Damage of each): the deaths it brings
    /// wait for its end (SimState.PlayersHitTogether, DeathsAwaitingTheirDamage); those of a damage it's inside wait on. Returns those, for its end.
    /// </summary>
    internal static int DamageOnEveryPlayerStarts(SimState state)
    {
        var outer = state.DeathsAwaitingTheirDamage;
        state.DeathsAwaitingTheirDamage = 0;
        state.PlayersHitTogether = true;
        return outer;
    }

    /// <summary>
    /// The damage of every living player is over: the players it killed are taken in player order (CreatureCmd.Kill after its results loop), a death
    /// held back among them told and healed; the deaths of a damage it was inside (<paramref name="outer"/>) wait on for that one's end.
    /// </summary>
    internal static void DamageOnEveryPlayerEnds(SimState state, int outer)
    {
        state.PlayersHitTogether = false;
        state.DeathsAwaitingTheirDamage = outer;
        PlayerDeaths(state);
    }

    /// <summary>
    /// Some player is alive. With none, the fight is lost (CreatureCmd.Kill: CombatManager.LoseCombat once every player is dead): what the game does
    /// with the dead past that is no part of the fight, so the simulation follows none of it, and goes on counting what would land on them (Incoming
    /// Damage's total, as before).
    /// </summary>
    private static bool AnyPlayerAlive(SimState state)
    {
        if (!state.You.Died) return true;
        foreach (var teammate in state.Teammates) if (!teammate.Died) return true;
        return false;
    }

    /// <summary>Hook.AfterDeath of a player or a pet, every listener in the game's order on the state given (a pet's own powers too: they go after it).</summary>
    private static void TellDeath(SimState state, int creature, bool removalPrevented)
    {
        foreach (var (model, owner) in Listeners(state).ToArray())
        {
            if (!model.Overrides(nameof(SimModel.AfterDeath)) || !StillListening(state, owner)) continue;
            model.AfterDeath(state, owner, creature, removalPrevented);
        }
    }

    /// <summary>
    /// A listener of the list a hook started with is listening still (the game's IterateHookListeners checks each as it goes: CombatState.Contains): an
    /// enemy's powers went at its death, a player out of the fight listens no more (Player.IsActiveForHooks).
    /// </summary>
    private static bool StillListening(SimState state, int owner) =>
        Who.IsEnemy(owner) ? state.Enemy(owner) is { Alive: true } : !Who.IsPlayer(owner) || state.Player(owner) is not { HooksDeactivated: true };

    private static bool AnyPlayerDeathToTell(SimState state)
    {
        static bool ToTell(SimPlayer player) => player.Died && !player.DeathTold || player.HeldBackDeathsToTell > 0;
        if (ToTell(state.You)) return true;
        foreach (var teammate in state.Teammates) if (ToTell(teammate)) return true;
        return false;
    }

    /// <summary>
    /// A dead player out of the fight, as CreatureCmd.Kill puts them out after Hook.AfterDeath: their powers off (Creature.RemoveAllPowersAfterDeath:
    /// no player's power stays past its owner's death), then each told its AfterRemoved; their Osty killed (Kill(player.Osty, force)); their hooks off
    /// (Player.DeactivateHooks: their relics, cards and potions listen no more). On beta, a player killed during their own attack (Creature.IsAttacking:
    /// SimState.AttackingPlayer) keeps their powers and hooks until the attack is over (<see cref="AttackOver"/>); main's rule puts them out at once
    /// (MainRule.PowersGoAtDeath, the same game change as an enemy's move). What CombatManager.HandlePlayerDeath does with a teammate left alive
    /// (their cards out of the fight, their energy and stars set to 0) changes nothing a simulation reads once their hooks are off.
    /// </summary>
    private static void PutOut(SimState state, int player)
    {
        var attacking = state.AttackingPlayer == player && (state.MainRules & MainRule.PowersGoAtDeath) == 0;
        if (!attacking) RemovePowersAtDeath(state, player);
        if (state.Player(player) is { OstyHp: > 0 } owner) OstyLoses(state, player, owner.OstyHp);
        if (!attacking) state.MutablePlayer(player).HooksDeactivated = true;
    }

    /// <summary>
    /// A player's attack is over (AttackCommand.Execute after its hooks): one its own attack's hits got killed is put out now, as beta's
    /// AttackCommand.Execute does (Creature.RemoveAllPowersAfterDeath, each power's AfterRemoved, Player.DeactivateHooks).
    /// </summary>
    internal static void AttackOver(SimState state)
    {
        var attacker = state.AttackingPlayer;
        state.AttackingPlayer = Who.None;
        if (!Who.IsPlayer(attacker) || state.Player(attacker) is not { Died: true, DeathTold: true, HooksDeactivated: false } || !AnyPlayerAlive(state)) return;
        RemovePowersAtDeath(state, attacker);
        state.MutablePlayer(attacker).HooksDeactivated = true;
    }

    /// <summary>
    /// Creature.RemoveAllPowersAfterDeath of a player: every power that doesn't stay (ComesOffAtDeath: a buff or a temporary debuff stays while an
    /// Illusion is in the fight), each copy of a power kept in copies, off at once, then each one's AfterRemoved in the order they were on, told the
    /// amount and Data it had. What stays goes on listening on the dead player (BuildListeners), as the game's listeners hold it.
    /// </summary>
    private static void RemovePowersAtDeath(SimState state, int player)
    {
        var powers = PowersOf(state, player);
        if (powers.Count == 0) return;
        var removed = new List<(PowerId Power, int Amount, int Data)>();
        var staying = PowerSet.Empty;
        foreach (var entry in powers.Items)
        {
            if (!ComesOffAtDeath(state, player, entry.Name))
            {
                staying = staying.With(entry.Name, entry.Amount, entry.Data);
                continue;
            }
            if (SimModels.Get(entry.Name.Name) is ReadModel { HasCopies: true } read)
                foreach (var (amount, data) in read.TakeCopies(state, player)) removed.Add((entry.Name, amount, data));
            else removed.Add((entry.Name, entry.Amount, entry.Data));
        }
        SetPowers(state, player, staying);
        foreach (var (power, amount, data) in removed) TellRemoved(state, player, power, amount, data);
    }

    /// <summary>
    /// The enemies' deaths not yet told, each told its AfterDeath (Crab Rage, Ravenous, Stock...) in the fight's order, the players' first; one a damage still
    /// running killed waits for that damage's end (SimState.DamagesRunning: CreatureCmd.Kill after its results loop), as a player's does. A death that adds
    /// creatures (Infested's Wrigglers) is told whole before the next (CreatureCmd.Kill of its list, each death's AfterDeath in turn): where another is
    /// still to be told, or its main enemy's Minions would be killed, the pass stops after it and goes on once its creatures have joined (PendingDeaths,
    /// decision #835), so the next death's listeners find them in the fight, as the game's do.
    /// </summary>
    private static void AllyDeaths(SimState state) => AllyDeaths(state, mainDiedBefore: false);

    /// <summary>The enemies' deaths not yet told, as <see cref="AllyDeaths(SimState)"/>, a main enemy's death told before the pass stopped carried on.</summary>
    internal static void AllyDeaths(SimState state, bool mainDiedBefore)
    {
        PlayerDeaths(state);
        // AfterDeath, once for each enemy that has died (Crab Rage, Ravenous as models). A main enemy's death kills the enemies left
        // when every one of them is a Minion (CreatureCmd.Kill: isPrimaryEnemy, teammates all IsSecondaryEnemy), whose deaths are
        // handled the same way, in turn.
        bool handled;
        var mainDied = mainDiedBefore;
        do
        {
            handled = false;
            // By place, each taken again after the hooks it sets off, which may change it (decision #545); nothing joins the fight here.
            for (var i = 0; i < state.Enemies.Count; i++)
            {
                var dead = state.Enemies[i];
                // One a damage still running killed: that damage takes it as it ends (SimState.DamagesRunning).
                if (!DeathToTellNow(state, dead)) continue;
                dead = state.MutableEnemyAt(i);
                dead.DeathHandled = true;
                dead.KilledInDamage = 0;
                handled = true;
                if (!PowersOf(state, dead.Id).Has(PowerId.Minion)) mainDied = true;
                // Hook.ShouldCreatureBeRemovedFromCombatAfterDeath, asked as it dies (CreatureCmd.Kill, before AfterDeath): a listener may keep it in the fight. A
                // power that only stays on it (Minion's ShouldPowerBeRemovedAfterOwnerDeath) goes out of the fight with it (CombatState.RemoveCreature): it
                // keeps nothing there (decision #431).
                string? keeper = null;
                foreach (var (model, listenerOwner) in ListenersWith(state, dead.Id))
                    if (model.Overrides(nameof(SimModel.ShouldCreatureBeRemovedFromCombatAfterDeath)) && !model.ShouldCreatureBeRemovedFromCombatAfterDeath(state, listenerOwner, dead.Id))
                        keeper ??= model.Name;
                // Its own powers hear its death (CreatureCmd.Kill runs AfterDeath before RemoveAllPowersAfterDeath); no other dead one's do. Still in the
                // fight with them on while it's told, they hold the fight open for the listeners before them (FightEnding: SimEnemy.DeathBeingTold).
                var (moveBefore, moveIdBefore) = (dead.Move, dead.NextMoveId);
                state.MutableEnemyAt(i).DeathBeingTold = true;
                foreach (var (model, listenerOwner) in ListenersWith(state, dead.Id)) model.AfterDeath(state, listenerOwner, dead.Id, removalPrevented: false);
                if (state.Enemy(dead.Id) is { DeathBeingTold: true }) state.MutableEnemy(dead.Id)!.DeathBeingTold = false;
                dead = state.Enemies[i];
                // Brought back by its own death's code (Steam Eruption's TriggerAboutToBlowState: SetHpStep), it's in the fight again with the powers
                // that stay on their dead owner (CreatureCmd.Kill's RemoveAllPowersAfterDeath runs after AfterDeath, whatever its HP: their
                // ShouldPowerBeRemovedAfterOwnerDeath false), which listen as any living enemy's do.
                if (dead.Alive) Revive(state, dead);
                // Kept in the fight with its next move set by its death's code to one read from it (decision #431: Reattach's DeadState, nothing; decision
                // #563: Adaptable's, the Test Subject's Respawn, built on its count of respawns by decision #607: no attack, dead before acting, healed back), it makes that move as its turn
                // comes (SimEnemy.KeptDead); the powers that stay on it don't listen while it's dead (Reattach's hooks there answer only for its owner)
                // but answer whether the fight ends (Adaptable's ShouldStopCombatFromEnding: FightEnding). Any other kept dead enemy isn't followed.
                else if (keeper != null && (dead.Move != null && !ReferenceEquals(dead.Move, moveBefore) || dead.NextMoveId != null && dead.NextMoveId != moveIdBefore))
                {
                    state.MutableEnemyAt(i).KeptDead = true;
                    // Its powers that don't stay come off (Illusion's revive comes back with its buffs, without its Weak).
                    KeptDeadLosesPowers(state, dead.Id);
                }
                // Kept as the fight ends (Reattach's last segment: every other one dead), it does nothing more.
                else if (keeper != null && !FightEnding(state)) state.Unmodelled ??= $"{keeper} keeps a dead enemy in the fight: what it does there isn't followed";
                // The creatures its death adds join before the next death is told (DrainPending): the rest of the pass waits for them.
                if (AddsCreatures(state, dead.Id) && TellingGoesOn(state, mainDied))
                {
                    WaitForTheCreaturesItAdds(state, mainDied);
                    return;
                }
            }
            // The living ones are listed only once a main enemy died: this runs after every damage (and with no lambda over the state, whose
            // closure would be made on every call).
            if (!mainDied) continue;
            mainDied = false;
            var left = new List<int>();
            var allMinions = true;
            foreach (var enemy in state.Enemies)
            {
                if (!enemy.Alive) continue;
                left.Add(enemy.Id);
                if (!PowersOf(state, enemy.Id).Has(PowerId.Minion)) allMinions = false;
            }
            if (left.Count > 0 && allMinions)
                foreach (var id in left)
                {
                    // CreatureCmd.Kill of each: all its HP lost, told (decision #424).
                    var minion = state.MutableEnemy(id)!;
                    var hp = minion.Hp;
                    minion.Hp = 0;
                    TellHpChanged(state, id, -hp);
                }
        } while (handled);
    }

    /// <summary>Whether <paramref name="dead"/>'s death raised a creature it adds, still to join (SimState.Pending).</summary>
    private static bool AddsCreatures(SimState state, int dead)
    {
        foreach (var raised in state.Pending)
            if (raised is PendingSpawn spawn && spawn.Dead == dead) return true;
        return false;
    }

    /// <summary>A dead enemy whose death is to be told now: not yet told, and not one a damage still running killed (SimState.DamagesRunning).</summary>
    private static bool DeathToTellNow(SimState state, SimEnemy enemy) =>
        !enemy.Alive && !enemy.DeathHandled && enemy.StartedAlive && !(enemy.KilledInDamage > 0 && enemy.KilledInDamage <= state.DamagesRunning);

    /// <summary>
    /// Whether the pass of enemies' deaths does anything more (<see cref="AllyDeaths(SimState, bool)"/>): another dead enemy's death to tell now, or a
    /// main enemy's death that kills the enemies left, every one a Minion.
    /// </summary>
    private static bool TellingGoesOn(SimState state, bool mainDied)
    {
        var anyAlive = false;
        var allMinions = true;
        foreach (var enemy in state.Enemies)
        {
            if (enemy.Alive)
            {
                anyAlive = true;
                if (!PowersOf(state, enemy.Id).Has(PowerId.Minion)) allMinions = false;
                continue;
            }
            if (DeathToTellNow(state, enemy)) return true;
        }
        return mainDied && anyAlive && allMinions;
    }

    /// <summary>
    /// The rest of a pass of enemies' deaths waits for the creatures a death in it adds (decision #835): the deaths still to tell wait as a damage's
    /// kills wait for its end (CreatureCmd.Kill works through its list: a kill set off inside one death, Speedster's on its draw, is told inside it,
    /// the list's others after), one more of SimState.DamagesRunning, each one's SimEnemy.KilledInDamage at it; the pass goes on once the creatures
    /// have joined (PendingDeaths, raised after them: DrainPending).
    /// </summary>
    private static void WaitForTheCreaturesItAdds(SimState state, bool mainDied)
    {
        var waiting = state.DamagesRunning + 1;
        for (var i = 0; i < state.Enemies.Count; i++)
            if (DeathToTellNow(state, state.Enemies[i])) state.MutableEnemyAt(i).KilledInDamage = waiting;
        state.DamagesRunning = waiting;
        state.Pending = state.Pending.Add(new PendingDeaths(mainDied));
    }

    /// <summary>The rest of a pass of enemies' deaths, once the creatures a death in it adds have joined (<see cref="WaitForTheCreaturesItAdds"/>).</summary>
    internal static void DeathsAfterTheyJoined(SimState state, bool mainDied)
    {
        state.DamagesRunning--;
        AllyDeaths(state, mainDied);
    }

    /// <summary>
    /// An enemy's attack's hook in the enemy turn (Hook.BeforeAttack, Hook.AfterAttack: AttackCommand.Execute), every listener in the game's
    /// order, on the one state the enemy turn runs on: a listener that would branch there is an error, never a guess.
    /// </summary>
    private static void EnemyAttackHook(SimState state, string hook, AttackInfo attack)
    {
        if (!Listens(state, hook)) return;
        foreach (var (model, owner) in Listeners(state).ToArray())
        {
            if (!model.Overrides(hook)) continue;
            // Its powers went at its death, unless it died during its own move, which is still running (decision #605: beta keeps them to the move's end,
            // so a Fossil Stalker your Thorns killed mid-attack is told its AfterAttack; main's CreatureCmd.Kill takes them at once).
            if (Who.IsEnemy(owner) && state.Enemy(owner) is { } holder && !Listening(state, holder, alsoDead: null)) continue;
            var after = hook == nameof(SimModel.BeforeAttack) ? model.BeforeAttack(state, owner, attack) : model.AfterAttack(state, owner, attack);
            foreach (var branch in after)
                if (!ReferenceEquals(branch, state)) throw new InvalidOperationException($"{model.Name}: {hook} branched in the enemy turn");
        }
    }

    /// <summary>
    /// A power an enemy's move applies (PowerCmd.Apply: CanReceivePowers, then Artifact), on each creature it names that's alive now. Its
    /// AfterPowerApplied listeners in the simulator all react to their own owner's applications, never an enemy's. A temporary Strength or Dexterity
    /// power lands as its stat and is kept by what landed, as a card's (decision #499: MovePowerAction.Temporary, SimEngine.KeepTemporary).
    /// </summary>
    private static void MovePowers(SimState state, int enemy, MovePowerAction movePowerAction)
    {
        foreach (var to in movePowerAction.To)
        {
            var alive = Who.IsPlayer(to) ? state.Player(to) is { Hp: > 0, Died: false } : state.Enemy(to) is { Alive: true };
            if (!alive) continue;
            // A second copy aimed at a player one is aimed at already is a copy of its own in the game (PowerInstanceType.Instanced), counting on its
            // own; the holder's fields keep one per player: what follows the turn's end is unknown.
            if (movePowerAction.AimedAt is { } aim && AimedAmount(state, to, movePowerAction.Power, aim) != 0)
                state.UnmodelledAtTheirTurnEnd ??= $"a second {movePowerAction.Power.Name} aimed at the same player, which the simulator doesn't keep apart";
            if (!ApplyPower(state, enemy, to, movePowerAction.Power, movePowerAction.Amount, movePowerAction.Debuff, out var landed, cardSource: 0, movePowerAction.Temporary)) continue;
            // A copy aimed at a player as it lands (decision #603: Sandpit's Target, set before its PowerCmd.Apply).
            if (movePowerAction.AimedAt is { } player) AimNewCopy(state, to, movePowerAction.Power, player, landed);
        }
    }

    /// <summary>
    /// The enemies' side's turn starts (CombatManager.StartTurn): the deaths at your end of turn are handled, it's the enemies' turn, then every
    /// listener's BeforeSideTurnStart and AfterSideTurnStart (then Late), its participants the living enemies: Hardened
    /// Shell's budget resets (its BeforeSideTurnStart), each enemy's poison ticks (PoisonPower.AfterSideTurnStart, read from its code) in its place
    /// among the listeners, as the game's listener order has it (its side the enemy turn's: SimState.EnemyTurnNow). A listener whose code acts only for its owner, a player, taking part (a relic's
    /// next turn's start: decision #306) can't act there (SimModel.MayActOnTheEnemiesSide).
    /// </summary>
    private static void EnemyTurnStart(BranchSet branches)
    {
        // Read only where a listener answers it: no step (and no work) without one.
        if (AnyListens(branches, nameof(SimModel.AfterBlockCleared))) branches.Do(BlockClearedOnTheEnemiesSide);
        string[] hooks = { nameof(SimModel.BeforeSideTurnStart), nameof(SimModel.AfterSideTurnStart), nameof(SimModel.AfterSideTurnStartLate) };
        if (!branches.States.Any(branch => hooks.Any(hook => AnyMayActOnTheEnemiesSide(branch, hook)))) return; // EnemyTurn starts it
        branches.Do(StartTheEnemiesTurn);
        EnemiesSideStep(branches, nameof(SimModel.BeforeSideTurnStart), (model, owner, branch) => model.BeforeSideTurnStart(branch, owner));
        EnemiesSideStep(branches, nameof(SimModel.AfterSideTurnStart), (model, owner, branch) => model.AfterSideTurnStart(branch, owner));
        EnemiesSideStep(branches, nameof(SimModel.AfterSideTurnStartLate), (model, owner, branch) => model.AfterSideTurnStartLate(branch, owner));
    }

    /// <summary>
    /// Hook.AfterBlockCleared as the enemies' side's turn starts (decision #567): the game tells every listener once for each enemy, after their blocks
    /// are cleared and before AfterSideTurnStart. The simulator clears their block as their turn opens (TheirTurnOpens), past that place, so it doesn't
    /// run the hook there: a listener that may act there (one on an enemy, or one whose steps don't all wait on the creature told being its owner,
    /// SimModel.MayActOnTheEnemiesSide) makes the state unknown, with why. None does today: every listener's own test is its owner's block, and none is
    /// on an enemy.
    /// </summary>
    private static void BlockClearedOnTheEnemiesSide(SimState state)
    {
        if (state.Unmodelled != null) return;
        foreach (var (model, owner) in Listeners(state))
            if (model.MayActOnTheEnemiesSide(state, nameof(SimModel.AfterBlockCleared), owner))
            {
                state.Unmodelled = $"{model.Name}'s AfterBlockCleared as the enemies' turn starts (the simulator runs it only as the players' turn starts)";
                return;
            }
    }

    private static void StartTheEnemiesTurn(SimState state)
    {
        AllyDeaths(state); // deaths at your end of turn
        state.EnemyTurnNow = true; // Inferno and the like react only on their owner's side's turn
        TurnCountsStartOver(state); // nothing of the players' turn happened "this turn" now (decision #191)
    }

    /// <summary>
    /// The enemies' turn (CombatManager.ExecuteEnemyTurn): it opens (TheirTurnOpens), then each enemy moves in turn (EnemiesMove). What a death or a
    /// hit set off where hooks can't branch (the creatures a death adds, a card event: SimState.HasPending) runs once the step or the hit it came in is
    /// over, before the move goes on (DrainPending, a branch for each way it can go: SimState.MoveStoppedAt), as the game runs it inside that step.
    /// </summary>
    private static void EnemyTurn(BranchSet branches)
    {
        branches.Do(TheirTurnOpens);
        while (branches.States.Any(branch => branch.EnemyTurnNext >= 0))
        {
            branches.Each(branch => branch.EnemyTurnNext >= 0 ? DrainPending(branch) : new[] { branch });
            branches.Do(EnemiesMove);
        }
    }

    private static void TheirTurnOpens(SimState state)
    {
        if (!state.EnemyTurnNow) StartTheEnemiesTurn(state);
        AllyDeaths(state); // deaths in the enemies' turn start
        // The enemies the turn's start killed never act: each one's poison ticked then (PoisonPower.AfterSideTurnStart, read from its code, in
        // the game's listener order: EnemyTurnStart), stunned or not, after Hardened Shell's BeforeSideTurnStart reset its budget. Each tick is
        // damage (PoisonPower.Trigger: CreatureCmd.Damage, Unblockable | Unpowered, no dealer): the HP-loss pipeline caps it (Hardened Shell,
        // Slippery) and the damage hooks hear it (Shriek stuns at its threshold, Asleep wakes, Slumber and Plow count it); its deaths ran their
        // hooks as they happened, before any enemy moves (Ravenous stuns the other Corpse Slug; Crab Rage).
        HashSet<int>? poisoned = null;
        for (var i = 0; i < state.Enemies.Count; i++)
        {
            var enemy = state.Enemies[i];
            if (enemy.Alive || enemy.HpAtTurnEnd <= 0 || enemy.DiedBeforeActing) continue;
            (poisoned ??= new HashSet<int>()).Add(enemy.Id);
            enemy = state.MutableEnemyAt(i);
            enemy.DiedBeforeActing = true;
            if (HitCount(enemy) > 0) state.SkippedPoisoned++;
        }
        // One its own death brought straight back so far (Steam Eruption's revive: every death until now came before any enemy moved) died
        // before acting all the same: the Death Skull's meaning (decision #295).
        for (var i = 0; i < state.Enemies.Count; i++)
            if (state.Enemies[i] is { Revived: true, RevivedBeforeActing: false }) state.MutableEnemyAt(i).RevivedBeforeActing = true;
        // Each enemy's block this turn (CombatManager.StartTurn clears it unless a listener's ShouldClearBlock says no: Creature.ClearBlock, Barricade's
        // and Burrowed's read from their code; its moves' block adds to it): what the damage hitting it back during the turn meets. What your turn left
        // them (the outcome reads it) comes back once the turn is over; its count of hits through block goes on through the turn, as the wake rules
        // want (SimEnemy.UnblockedInstances). It's held through the enemies' turn's end too, which runs on their block of this turn (Plating's).
        for (var i = 0; i < state.Enemies.Count; i++)
        {
            var (left, leftBroken) = (state.Enemies[i].Block, state.Enemies[i].BlockBroken);
            // Kept, its preventer is told (KeepsBlock), which may change it.
            var kept = KeepsBlock(state, state.Enemies[i].Id);
            var enemy = state.Enemies[i];
            var block = (kept ? enemy.Block : 0) + enemy.MoveBlock;
            if (enemy.TurnEndBlock == left && enemy.TurnEndBlockBroken == leftBroken && block == enemy.Block) continue; // nothing to copy it for
            enemy = state.MutableEnemyAt(i);
            (enemy.TurnEndBlock, enemy.TurnEndBlockBroken) = (left, leftBroken);
            enemy.Block = block;
        }
        // The enemies that act are the ones in the fight as the turn starts (CombatManager.ExecuteEnemyTurn's Enemies.ToList()): one a move adds
        // (MoveSpawnAction) joins after them and makes no move this turn.
        state.EnemiesActing = state.Enemies.Count;
        state.PoisonedAtTheirTurnStart = poisoned?.ToArray();
        state.EnemyTurnNext = 0;
        EnemiesMove(state);
    }

    /// <summary>
    /// The enemies move in turn from SimState.EnemyTurnNext, each as its code runs its move (<see cref="RunMove"/>). A step or a hit of a move that set
    /// off what can't run where hooks can't branch (SimState.HasPending: the creatures a death adds, a card event, a power's AfterPowerAmountChanged)
    /// stops the move there (SimState.MoveStoppedAt), and it goes on from that place once that has run (EnemyTurn), as the game runs it inside the step.
    /// </summary>
    private static void EnemiesMove(SimState state)
    {
        if (state.EnemyTurnNext < 0) return;
        var poisoned = state.PoisonedAtTheirTurnStart;
        for (var index = state.EnemyTurnNext; ; index++)
        {
            // A move that stopped for what it set off goes on from where it stopped, its checks made as it started.
            var place = state.MoveStoppedAt;
            state.MoveStoppedAt = null;
            if (place == null)
            {
                if (state.HasPending)
                {
                    state.EnemyTurnNext = index;
                    return;
                }
                if (index >= state.EnemiesActing) break;
                if (!MoveStarts(state, state.Enemies[index], poisoned)) continue;
            }
            var enemy = state.Enemies[index];
            if (RunMove(state, enemy, place) is { } stopped)
            {
                state.MoveStoppedAt = stopped;
                state.EnemyTurnNext = index;
                return;
            }
            state.PerformingMove = null;
            ListenerStamps.Changed(); // a dead enemy's powers it kept listening stop
            // An enemy killed during the enemy turn (your Thorns, Flame Barrier or Reflect hitting back during its attack): its death hooks ran
            // as it died (the damage on it ends in CreatureCmd.Kill); any left run before the next enemy moves. Poison deaths ran theirs at the
            // turn's start, above.
            if (state.Enemies.Any(simEnemy => simEnemy.StartedAlive && !simEnemy.Alive && !simEnemy.DeathHandled)) AllyDeaths(state);
        }
        state.EnemyTurnNext = -1;
        state.PoisonedAtTheirTurnStart = null;
    }

    /// <summary>
    /// Whether <paramref name="enemy"/> makes its move now: not one the turn's start killed, nor one dead since (unless kept in the fight with a move),
    /// nor one whose move isn't followed. A stunned one makes its stunned move here. True: its move runs (SimState.PerformingMove set).
    /// </summary>
    private static bool MoveStarts(SimState state, SimEnemy enemy, int[]? poisoned)
    {
        if (poisoned != null && Array.IndexOf(poisoned, enemy.Id) >= 0) return false;
        if (!enemy.Alive)
        {
            enemy = state.MutableEnemy(enemy.Id)!;
            enemy.DiedBeforeActing = true;
            if (HitCount(enemy) > 0) state.SkippedEndOfTurn++;
            // Dead and kept in the fight, it takes its turn all the same (decision #431: CombatManager.ExecuteEnemyTurn, every enemy in it): its
            // move read (Decimillipede's Reattach), its heal bringing it back.
            if (!enemy.KeptDead || enemy.Move == null) return false;
        }
        // A projected turn's move that isn't read from its code (decision #304): what it does isn't followed, so the branch is unknown from here.
        if (enemy.MoveUnknown is { } unknownMove && !enemy.Stunned)
        {
            state.Unmodelled ??= unknownMove;
            return false;
        }
        // One the forecast doesn't give it (past its first random pick): it isn't certain, so it isn't counted (decision #308).
        if (enemy.MoveNotForecast && !enemy.Stunned) return false;
        // A stunned enemy makes the stunned move: its code when its stun gave one (Slumbering Beetle's WakeUpMove taking its Plating), else nothing;
        // stunned on the board, its move read is the stunned one (SimEnemy.MoveIsStunned: Bowlbug Rock's Dizzy), made as any move is.
        if (enemy.Stunned && !(enemy.MoveIsStunned && enemy.StunnedMove == null))
        {
            if (enemy.StunnedMove is { } stunnedMove && !FightEnding(state))
            {
                var after = stunnedMove.Run(state, enemy.Id).ToList();
                if (after.Count != 1 || !ReferenceEquals(after[0], state)) state.Unmodelled ??= $"{enemy.Name}'s stunned move branches, which the enemy turn doesn't follow";
            }
            StunSpent(state, enemy.Id);
            return false;
        }
        if (enemy.Stunned)
        {
            StunSpent(state, enemy.Id);
            enemy = state.Enemy(enemy.Id)!; // its copy, where spending it made one
        }
        // Its move is made (MoveState.PerformMove sets _performedAtLeastOnce before its code runs), so it can transition away: a stun from here on takes
        // (decision #829).
        if (enemy.CanTransitionAway != true)
        {
            state.MutableEnemy(enemy.Id)!.CanTransitionAway = true;
            enemy = state.Enemy(enemy.Id)!;
        }
        if (HitCount(enemy) == 0 && enemy.Move == null) return false;
        // Its move runs (MonsterModel.PerformMove's IsPerformingMove): killed during it, its powers listen to the move's end on beta.
        state.PerformingMove = enemy.Id;
        ListenerStamps.Changed();
        return true;
    }

    /// <summary>An enemy's move with none read: its intent's attack, every hit of it.</summary>
    private static readonly SimAction[] WholeAttack = { new MoveAttackAction(FirstHit: 0, Hits: int.MaxValue) };

    /// <summary>
    /// One enemy's move as its code runs it (decision #195, MonsterModel.PerformMove), from its start or from where it stopped (<paramref name="from"/>):
    /// each step in turn, to the move's end even when your Thorns killed it during its attack (nothing in PerformMove or PowerCmd.Apply stops there),
    /// while the fight goes on. After a step, or a hit of its attack, that set off what waits (SimState.HasPending), it stops: the place to go on from
    /// once that has run (the game runs it inside that step), or null once the move is over.
    /// </summary>
    private static MovePlace? RunMove(SimState state, SimEnemy enemy, MovePlace? from)
    {
        // What changes of it is read from the state as the move goes (decision #545): its steps and the hooks they set off may change it, and a change
        // may copy it into the state's list in place of the one passed (its id and name never change).
        var id = enemy.Id;
        var landed = from?.Landed ?? 0;
        var hitsLanded = from?.HitsLanded ?? 0;
        IReadOnlyDictionary<WhenAction, bool?>? askedAtStart = from?.AskedAtStart;
        // Where it stopped, while it hasn't got back there: the step at each depth (the last the one to go on with), the attack's next hit (-1: none),
        // and inside a hit on every living player, the next of them and the deaths it holds (MovePlace.InsideTheHit).
        var resumePath = from?.Path.ToArray();
        var resumeHit = from?.NextHit ?? -1;
        var resumeInside = from is { InsideTheHit: true } ? from : null;
        // The attack it stopped inside, as its hooks were told of it as it started: the same one goes on (decision #773).
        var resumeAttack = from?.Attack;
        // Where it stops now: built as the stop returns through the steps it's inside, innermost first.
        int[]? stoppedPath = null;
        var stoppedHit = -1;
        MovePlace? stoppedInsideTheHit = null;
        AttackInfo? stoppedAttack = null;
        // One player takes one hit (CreatureCmd.Damage of each living player: decision #93), through the one damage on a player (Lands):
        // Thorns before it lands, Wuppy, block, Osty, HP, then Flame Barrier and Reflect, each read from its code, hitting the enemy back
        // through the damage on it (its block this turn, the read caps, the HP-loss pipeline, its damage hooks). Yours also feeds the breakdown.
        void TakesHit(int player, int amount)
        {
            var hit = Lands(state, label: null, player, amount, SimProps.Move, id, card: null);
            if (player != Who.You) return;
            landed += hit.Amount;
            hitsLanded++;
        }
        // A teammate takes each hit in their turn order (CreatureCmd.Damage over every living player: a hit still reaches
        // everyone even if one player's Thorns kills the attacker during it), through the game's damage math for them.
        void TeammateTakesHit(int teammateIndex, int hitIndex, int mine)
        {
            if (state.Teammates[teammateIndex].Hp <= 0) return;
            var attacker = state.Enemy(id)!;
            var amount = attacker.Intent != null ? IntentDamage(state, attacker, hitIndex, Who.Teammate(teammateIndex))
                : teammateIndex < attacker.TeammateHits.Count && hitIndex < attacker.TeammateHits[teammateIndex].Count ? attacker.TeammateHits[teammateIndex][hitIndex] : mine;
            TakesHit(Who.Teammate(teammateIndex), amount);
        }
        var players = state.PlayerIds;
        // Its attack (AttackCommand.Execute): none at all once it's dead; else Hook.BeforeAttack, its hits until it dies (CreatureCmd.Damage
        // of a dead dealer deals nothing), Hook.AfterAttack (an enemy's Vigor keeps the attack and is spent by it). A monster's attack has no
        // card (no ModelSource) and its props are a Move. It goes on from hit fromHit of an attack under way (-1: it starts), inside that hit when
        // it stopped there (inside). True: it stopped after its BeforeAttack, a hit, or a player's part of a hit, for what that set off (stoppedHit
        // the next, or the one it's inside: stoppedInsideTheHit).
        // The hit on you: the intent through the damage pipeline as it lands, or the final number.
        int HitOnYou(SimEnemy attacker, int hit) => attacker.Intent != null ? IntentDamage(state, attacker, hit, Who.You) : attacker.Hits[hit];
        // It stopped for what it set off: the place it goes on from keeps its attack.
        bool Stopped(AttackInfo? attack)
        {
            stoppedAttack = attack;
            return true;
        }
        bool Attack(int firstHit, int hits, int fromHit, MovePlace? inside)
        {
            AttackInfo? attack = null;
            var start = firstHit;
            if (fromHit >= 0)
            {
                start = fromHit;
                // Made once as the attack started and kept with the place it stopped at (decision #773): immutable, held by that place alone.
                if (state.CurrentAttack != 0)
                    attack = resumeAttack is { } kept && kept.Id == state.CurrentAttack && kept.Dealer == id ? kept : new AttackInfo(state.CurrentAttack, id, SimProps.Move, Card: null);
            }
            else if (state.Enemy(id)!.Alive)
            {
                state.AttackSerial++;
                state.CurrentAttack = state.AttackSerial;
                state.AttackResults = null;
                attack = new AttackInfo(state.AttackSerial, id, SimProps.Move, Card: null);
                EnemyAttackHook(state, nameof(SimModel.BeforeAttack), attack);
                if (state.HasPending)
                {
                    stoppedHit = firstHit;
                    return Stopped(attack);
                }
            }
            var end = Math.Min(firstHit + hits, HitCount(state.Enemy(id)!));
            for (var hit = start; hit < end; hit++)
            {
                var attacker = state.Enemy(id)!;
                int outerDeaths, firstPlayer, perHit;
                if (hit == start && inside != null)
                {
                    // Its move changed inside the hit (its death set its next move to one with fewer hits: the Test Subject's Respawn, none), so the
                    // hit's number on the players it hasn't reached isn't read from it any more.
                    if (hit >= HitCount(attacker))
                    {
                        if (inside.NextPlayer < players.Length) state.Unmodelled ??= "an enemy's move changed inside its hit: the hit on the players it hasn't reached isn't followed";
                        break;
                    }
                    perHit = HitOnYou(attacker, hit);
                    // Back inside the hit it stopped in: the players it hasn't reached yet, its deaths still held (CreatureCmd.Damage's loop goes on
                    // through its targets whoever died meanwhile, the attacker too).
                    (outerDeaths, firstPlayer) = (inside.OuterDeaths, inside.NextPlayer);
                    state.DeathsAwaitingTheirDamage |= inside.HitDeaths;
                    state.PlayersHitTogether = true;
                }
                else
                {
                    // A dead attacker's hits deal nothing (AttackCommand's loop stops at Attacker.IsDead), asked before its hit's number: its death
                    // may have set its next move, with no hits (the Test Subject's Respawn, its Thorns kill in the owner's Fool run: 2026-12-08).
                    if (!attacker.Alive)
                    {
                        state.CancelledHits++;
                        continue;
                    }
                    perHit = HitOnYou(attacker, hit);
                    state.CurrentHit = hit;
                    if (attacker.ProjectedMove != null) LandsOnYou(state, id, perHit); // a projected turn's hit, for the forecast (decision #304)
                    outerDeaths = DamageOnEveryPlayerStarts(state);
                    firstPlayer = 0;
                }
                for (var place = firstPlayer; place < players.Length; place++)
                {
                    var player = players[place];
                    if (player == Who.You) TakesHit(player, perHit);
                    else TeammateTakesHit(Who.TeammateIndex(player), hit, perHit);
                    // What this player's part set off (a death a hit back brought: the creatures it adds, a card event) runs before the hit goes
                    // on to the next player and before its deaths (inside the hit, as the game runs it): the hit stops here, its deaths held, and
                    // what runs meanwhile is a command of its own.
                    if (state.HasPending)
                    {
                        stoppedHit = hit;
                        stoppedInsideTheHit = new MovePlace(ImmutableArray<int>.Empty, hit, AskedAtStart: null, Landed: 0, HitsLanded: 0)
                        {
                            InsideTheHit = true, NextPlayer = place + 1, OuterDeaths = outerDeaths, HitDeaths = state.DeathsAwaitingTheirDamage,
                        };
                        state.PlayersHitTogether = false;
                        return Stopped(attack);
                    }
                }
                // The players this hit killed die once it's over (CreatureCmd.Damage's Kill after its results loop), after the deaths a damage it
                // set off brought (a hit back's kill): the next hit meets that.
                DamageOnEveryPlayerEnds(state, outerDeaths);
                // What the hit set off runs before the next (inside the hit, in the game): a hit back's chain that kills the attacker ends its attack.
                if (state.HasPending)
                {
                    stoppedHit = hit + 1;
                    return Stopped(attack);
                }
            }
            if (attack == null) return false;
            EnemyAttackHook(state, nameof(SimModel.AfterAttack), attack);
            state.CurrentAttack = 0;
            state.AttackResults = null;
            return false;
        }
        // The steps of one list (the move's, or those of a test that held, at the depth given), from where it stopped when that's in it. True: it
        // stopped (stoppedPath, stoppedHit).
        bool MoveActions(IReadOnlyList<SimAction> actions, int depth)
        {
            var start = 0;
            // The step it starts at is one it stopped inside (a test that held, an attack's hits), or the next to start.
            var inside = false;
            if (resumePath != null)
            {
                start = resumePath[depth];
                inside = depth < resumePath.Length - 1 || resumeHit >= 0;
                if (!inside) resumePath = null;
            }
            for (var index = start; index < actions.Count; index++)
            {
                var action = actions[index];
                if (inside && index == start)
                {
                    bool stoppedInside;
                    if (depth < resumePath!.Length - 1) stoppedInside = MoveActions(((WhenAction)action).Then, depth + 1);
                    else
                    {
                        var attackAction = (MoveAttackAction)action;
                        var fromHit = resumeHit;
                        var insideTheHit = resumeInside;
                        resumePath = null;
                        resumeHit = -1;
                        resumeInside = null;
                        stoppedInside = Attack(attackAction.FirstHit, attackAction.Hits, fromHit, insideTheHit);
                    }
                    if (stoppedInside)
                    {
                        stoppedPath = Prepend(index, stoppedPath);
                        return true;
                    }
                }
                else
                {
                    // The fight is ending (PowerCmd.Apply and the rest stop on CombatManager.IsEnding): no primary enemy alive and nothing
                    // holding the end back (Stock on the Axebot your Thorns killed during its attack: its next Axebot comes in).
                    if (state.Enemy(id)!.Move != null && FightEnding(state)) return false;
                    switch (action)
                    {
                        case MoveAttackAction moveAttackAction:
                            if (Attack(moveAttackAction.FirstHit, moveAttackAction.Hits, fromHit: -1, inside: null))
                            {
                                stoppedPath = Prepend(index, rest: null);
                                return true;
                            }
                            break;
                        case MovePowerAction movePowerAction: MovePowers(state, id, movePowerAction); break;
                        case MoveBlockAction moveBlockAction:
                            foreach (var to in moveBlockAction.To)
                            {
                                if (state.Enemy(to) is not { Alive: true }) continue;
                                var gainer = state.MutableEnemy(to)!;
                                gainer.MoveBlock += moveBlockAction.Amount;
                                gainer.Block += moveBlockAction.Amount;
                            }
                            break;
                        // CreatureCmd.Stun of itself (Creature.StunInternal: nothing once it's dead): its next move is the stunned move.
                        // In a projection, a stunned move of its own (decision #647) is what its next turn rolls.
                        case MoveStunAction moveStunAction when state.Enemy(id)!.Alive:
                            if (!StunTakes(state, state.Enemy(id)!)) break;
                            Stun(state.MutableEnemy(id)!);
                            if (state.Forecasting && moveStunAction.StunnedAs is { } stunnedAs) state.MutableEnemy(id)!.StunnedMove = new SimStunnedMove(stunnedAs, NoStunnedCode, stunnedAs);
                            break;
                        // CreatureCmd.Add of a creature its code names (decision #376): it joins now, after the turn's list of who acts.
                        // One with an HP among several (Two-Tailed Rat's rat, Ovicopter's eggs) joins with its HP a roll (decision #593).
                        case MoveSpawnAction moveSpawnAction: MoveSpawn(state, enemy, moveSpawnAction.Spawn, moveSpawnAction.AfterJoin); break;
                        // HP, deaths, escapes and powers taken away, read from its code (decision #417).
                        case MoveHealAction moveHealAction:
                            foreach (var healed in moveHealAction.To) Heal(state, healed, moveHealAction.ToMax ? LacksOfMax(state, healed) : moveHealAction.Amount);
                            break;
                        case MoveSetHpAction moveSetHpAction: MoveSetHp(state, moveSetHpAction); break;
                        case MoveKillAction moveKillAction: KillEach(state, moveKillAction.To); break;
                        case MoveEscapeAction moveEscapeAction: Escape(state, moveEscapeAction.To); break;
                        case MoveRemovePowerAction moveRemovePowerAction: foreach (var holder in moveRemovePowerAction.To) RemovePower(state, holder, moveRemovePowerAction.Power); break;
                        // Every power but the classes its filter keeps (decision #423: Tough Egg's hatch), as they are now.
                        case MoveRemovePowersAction moveRemovePowersAction: RemoveEveryPowerBut(state, moveRemovePowersAction); break;
                        // A number of their own set on every enemy of a class (decision #416: Call for Backup's count), for the projection's later rolls.
                        case MoveCounterOfEachAction moveCounterOfEachAction when state.Forecasting: MoveCounterOfEach(state, moveCounterOfEachAction); break;
                        // A random pick of the creature it adds (decision #379) is a branch each before the turn (PickSpawns), after a play too (decision
                        // #593: its HP a roll as it joins); one left here wasn't.
                        case MovePickSpawnAction:
                            state.Unmodelled ??= $"{enemy.Name}'s move adds a creature it picks at random on a test of its own, which the enemy turn doesn't branch on";
                            break;
                        // A property of its own its attack's damage reads (decision #337): only a projection has a later turn to read it. A number its
                        // rules count is kept in every run (decision #607): a later step of the same move may ask it (Test Subject's Respawns++, then
                        // its switch on it).
                        case MoveStoreAction moveStoreAction when state.Forecasting || moveStoreAction.Counter: MoveStore(state, id, moveStoreAction); break;
                        // Its own power's state set through the power's method (decision #607: Adaptable's DoRevive), while it holds the power.
                        case MovePowerFieldAction movePowerFieldAction:
                            if (PowersOf(state, id).Has(movePowerFieldAction.Power)) SetField(state, id, movePowerFieldAction.Key, movePowerFieldAction.Value);
                            break;
                        // A step left out whose power the projection follows (decision #603): the state after the enemies' turn's end is unknown.
                        case MoveLeftOutAction moveLeftOutAction when state.Forecasting: state.UnmodelledAtTheirTurnEnd ??= moveLeftOutAction.Reason; break;
                        // A step on its own state (Bowlbug Rock's IsOffBalance: decision #271), asked of it as the step runs.
                        case WhenAction whenAction:
                            var holds = whenAction.AskedAtMoveStart && askedAtStart != null && askedAtStart.TryGetValue(whenAction, out var asked) ? asked
                                : Holds(state, whenAction.Condition, id);
                            if (holds == null) state.Unmodelled ??= $"{enemy.Name}'s move acts on a test the simulator can't tell";
                            else if (holds.Value && MoveActions(whenAction.Then, depth + 1))
                            {
                                stoppedPath = Prepend(index, stoppedPath);
                                return true;
                            }
                            break;
                    }
                }
                // What the step set off runs before the next step (inside it, in the game).
                if (state.HasPending)
                {
                    stoppedPath = Prepend(index + 1, rest: null);
                    stoppedHit = -1;
                    return true;
                }
            }
            return false;
        }
        // The steps the code tested once before an earlier step changed what they test (WhenAction.AskedAtMoveStart): asked now, as the move starts.
        Dictionary<WhenAction, bool?>? askedNow = null;
        if (from == null && enemy.Move != null)
            foreach (var action in enemy.Move)
                if (action is WhenAction { AskedAtMoveStart: true } early) (askedNow ??= new Dictionary<WhenAction, bool?>(ReferenceEqualityComparer.Instance))[early] = Holds(state, early.Condition, id);
        askedAtStart ??= askedNow;
        if (MoveActions(enemy.Move ?? WholeAttack, depth: 0))
        {
            // Read-only once it's kept (MovePlace): the branches that go on from it share what the move asked as it started.
            var stoppedAt = new MovePlace(ImmutableArray.Create(stoppedPath!), stoppedHit, from?.AskedAtStart ?? MovePlace.Frozen(askedNow), landed, hitsLanded) { Attack = stoppedAttack };
            return stoppedInsideTheHit == null ? stoppedAt
                : stoppedAt with { InsideTheHit = true, NextPlayer = stoppedInsideTheHit.NextPlayer, OuterDeaths = stoppedInsideTheHit.OuterDeaths, HitDeaths = stoppedInsideTheHit.HitDeaths };
        }
        if (landed > 0) if (state.Log) state.Blockable.Add((hitsLanded > 1 ? $"{enemy.Name} ({hitsLanded} hits)" : enemy.Name, landed));
        return null;
    }

    /// <summary>A step's place in front of the places inside it (<paramref name="rest"/>; none: it's the innermost).</summary>
    private static int[] Prepend(int index, int[]? rest)
    {
        if (rest == null) return new[] { index };
        var path = new int[rest.Length + 1];
        path[0] = index;
        rest.CopyTo(path, 1);
        return path;
    }

    /// <summary>
    /// A creature an enemy's move adds (CreatureCmd.Add, decision #376): the next id, its HP, the powers its AfterAddedToRoom gives it (scaled for the
    /// players as PowerCmd.Apply scales a new one on an enemy), then Hook.AfterCreatureAddedToCombat's listeners, on the one state the enemy turn runs
    /// on. An HP it could start with among several (a roll) isn't branched on (decision #593): it joins with its HP a roll (SimEnemy.HpRolled), and what
    /// later reads or changes that HP is unknown. A listener that branches there leaves the turn unknown from here: never a pick.
    /// </summary>
    private static void MoveSpawn(SimState state, SimEnemy summoner, SimSpawn spawn, PowerSet afterJoin)
    {
        if (spawn.Unread != null || spawn.Hp.Count == 0)
        {
            state.Unmodelled ??= $"the creature {summoner.Name}'s move adds isn't read ({spawn.Unread ?? "no HP"})";
            return;
        }
        var id = state.NextEnemyId();
        var inSlot = JoinsSlot(state, spawn.Slot);
        // Its HP none in the fight has as it joins (decision #597): a second of its monster in the turn where one value was free rolls over the whole
        // range. A roll where more than one is free, or where an enemy's max HP that's a roll leaves which are free unknown; its least value stands in.
        var free = JoiningHps(state, spawn, dying: null, out var hps, out var rolled);
        var hp = hps[free[0]];
        state.Enemies.Add(new SimEnemy
        {
            Id = id, Name = spawn.Name, Monster = spawn.Monster ?? "", Hp = hp, Powers = SpawnPowers(state, spawn.Powers), AddedBy = summoner.Id,
            InSlot = inSlot, Fields = spawn.Fields, NextMoveId = spawn.NextMoveId, MaxHp = hp, Spawns = spawn.Spawns, HpRolled = free.Count > 1 || rolled != null,
            CanTransitionAway = JoinsCanTransitionAway(state, spawn),
        });
        foreach (var branch in AddedToCombat(state, id, spawn.JoinUnread, spawn.JoinPowers))
            if (!ReferenceEquals(branch, state)) state.Unmodelled ??= $"a creature joining the fight in the enemy turn ({spawn.Name}) branches, which the enemy turn doesn't follow";
        // What the move then applies to the creature it made (Fabricator's Minion: PowerCmd.Apply on CreatureCmd.Add's result), the summoner applying it.
        foreach (var entry in afterJoin.Items)
            if (state.Enemy(id) is { Alive: true }) ApplyPower(state, summoner.Id, id, entry.Name, entry.Amount, debuff: false);
    }

    /// <summary>
    /// The creatures the enemies' moves pick at random to add (decision #379: MovePickSpawnAction, Fabricator's bots), a branch for each pick before
    /// the enemy turn runs, each its share of the chance (RunRng.MonsterAi.NextItem: every option equally likely), never a roll. An enemy's picks are
    /// worked out in its move's order, each from its options less the one its field holds (the last it made: its earlier pick in the same move, or
    /// the one read on the board), the pick stored there; each branch's move adds its pick (MoveSpawnAction). Nothing in the turn but its own picks
    /// changes what it can pick, so branching first is the same as the game's pick as the step runs. A pick nested under a test stays (and is unknown).
    /// </summary>
    private static IEnumerable<SimState> PickSpawns(SimState state)
    {
        List<SimState>? branches = null;
        for (var index = 0; index < state.Enemies.Count; index++)
        {
            var enemy = state.Enemies[index];
            var move = enemy.Move;
            if (!enemy.Alive || enemy.Stunned || move == null || !HasPick(move)) continue;
            branches ??= new List<SimState> { state };
            var next = new List<SimState>();
            foreach (var branch in branches)
            {
                // Each branch's way through this enemy's picks: its move with each pick made, its field after them, and the share of the chance.
                var ways = new List<(List<SimAction> Move, NamedCounts Fields, double Chance, int Picked)> { (new List<SimAction>(), branch.Enemies[index].Fields, 1.0, 0) };
                foreach (var action in move)
                {
                    var pick = PickIn(action, out var guard);
                    if (pick == null)
                    {
                        foreach (var way in ways) way.Move.Add(action);
                        continue;
                    }
                    var picked = new List<(List<SimAction>, NamedCounts, double, int)>();
                    foreach (var (actions, fields, chance, code) in ways)
                    {
                        var last = pick.Field != null && fields.Has(pick.Field) ? fields[pick.Field] : pick.LastNow != null ? MovePickSpawnAction.MonsterCode(pick.LastNow) : (int?)null;
                        var options = pick.Options.Where(option => option.Monster == null || MovePickSpawnAction.MonsterCode(option.Monster) != last).ToList();
                        if (options.Count == 0) options = pick.Options.ToList(); // the game's NextItem of an empty list throws: not a case its sets reach
                        foreach (var option in options)
                        {
                            var spawn = new MoveSpawnAction(option) { AfterJoin = pick.AfterJoin };
                            var chosen = new List<SimAction>(actions) { guard == null ? spawn : new WhenAction(guard, new SimAction[] { spawn }) };
                            var stored = pick.Field != null && option.Monster != null ? fields.With(pick.Field, MovePickSpawnAction.MonsterCode(option.Monster)) : fields;
                            // Every pick in order, for the branch key (SimEnemy.Picked): the field keeps the last alone.
                            var pickedCode = unchecked(code * 31 + MovePickSpawnAction.MonsterCode(option.Monster ?? option.Name));
                            picked.Add((chosen, stored, chance / options.Count, pickedCode));
                        }
                    }
                    ways = picked;
                }
                foreach (var (actions, fields, chance, code) in ways)
                {
                    var copy = ways.Count == 1 ? branch : branch.Clone();
                    var picker = copy.MutableEnemyAt(index);
                    picker.Move = actions;
                    picker.Fields = fields;
                    picker.Picked = code;
                    copy.Weight *= chance;
                    next.Add(copy);
                }
            }
            branches = next;
        }
        return branches ?? (IEnumerable<SimState>)new[] { state };
    }

    /// <summary>A move with a random pick of the creature it adds at its top level, or alone under a test (PickSpawns).</summary>
    private static bool HasPick(IReadOnlyList<SimAction> move)
    {
        for (var i = 0; i < move.Count; i++) if (PickIn(move[i], out _) != null) return true;
        return false;
    }

    /// <summary>
    /// The random pick an action is: the pick itself, or the one pick a test guards (decision #760: Fabricator's SpawnBot while it's alive), its test in
    /// <paramref name="guard"/>, asked as the step runs (the branch's spawn stays under it). Picking first is the same either way: a pick its test then
    /// stops changes only the field of a creature that's dead.
    /// </summary>
    private static MovePickSpawnAction? PickIn(SimAction action, out SimCondition? guard)
    {
        guard = null;
        if (action is MovePickSpawnAction pick) return pick;
        if (action is WhenAction { Then: [MovePickSpawnAction guarded] } when)
        {
            guard = when.Condition;
            return guarded;
        }
        return null;
    }

    /// <summary>
    /// The enemy turn's picks (PickSpawns), as a step only when an enemy's move has one (no step, and nothing made, otherwise): in a projection (decision
    /// #379) and after a play (decision #593), the picked creature joining with its HP a roll where it's among several (SimEnemy.HpRolled).
    /// </summary>
    private static void PickTheirSpawns(BranchSet branches)
    {
        foreach (var state in branches.States)
            foreach (var enemy in state.Enemies)
                if (enemy.Alive && !enemy.Stunned && enemy.Move is { } move && HasPick(move)) { branches.Each(PickSpawns); return; }
    }

    /// <summary>The block your turn left each enemy, put back once the enemies' turn and its end are over (SimEnemy.TurnEndBlock): the outcome reads it.</summary>
    private static void TurnEndBlockBack(SimState state)
    {
        for (var i = 0; i < state.Enemies.Count; i++)
        {
            if (state.Enemies[i].TurnEndBlock < 0) continue;
            var enemy = state.MutableEnemyAt(i);
            (enemy.Block, enemy.BlockBroken) = (enemy.TurnEndBlock, enemy.TurnEndBlockBroken);
            (enemy.TurnEndBlock, enemy.TurnEndBlockBroken) = (-1, false);
        }
    }

    /// <summary>
    /// The enemies' side's turn ends (CombatManager.EndEnemyTurn after the last enemy's move, EndEnemyTurnInternal), while the fight goes on:
    ///  1. Hook.BeforeSideTurnEnd: every listener's VeryEarly, then Early (Plating's block, Regen's heal on an enemy), then BeforeSideTurnEnd, in
    ///     listener order, its side the enemies' (CombatState.CurrentSide) and its participants the enemies in the fight (CreaturesOnCurrentSide).
    ///  2. Each player's PlayerCombatState.EndOfTurnCleanup: their cards' single-turn flags and costs, which nothing a simulation covers reads.
    ///  3. Hook.AfterSideTurnEnd (Weak, Vulnerable and Frail ticking down, Flame Barrier and the other powers of the players' side that last
    ///     through the enemies' turn going, Ritual's and High Voltage's Strength), then AfterSideTurnEndLate.
    /// Every listener hears it, as the game's do: a read model's code tests the side and the participants itself (the facts EnemiesTurn,
    /// CreatureOnEndingSide, TakesPart: Regret's and Pael's Eye's, read since decisions #486 and #503); a hand-written one that answers a turn's end acts
    /// only for its player taking part.
    /// </summary>
    private static void EnemyTurnEnd(BranchSet branches)
    {
        // An unknown met here is the state after it's (SimState.UnmodelledAtTheirTurnEnd, decision #302), not what's read through the enemy turn.
        foreach (var branch in branches.States)
        {
            branch.TheirTurnEndKeptApart = branch.Unmodelled == null;
            branch.SideEnding = TurnSide.Enemies; // the side its hooks are told is ending, and whose creatures take part
            TheirTurnEndGaps(branch);
            if (branch.Forecasting) TurnsSkippedCodeHeard(branch, (name, enemyOwner) => SimModels.TheirTurnEndSkipped(name, enemyOwner) is { } gap ? (gap.Tells, gap.PowerTold) : null, "turn's-end code");
        }
        EnemyTurnEndSteps(branches);
        foreach (var branch in branches.States)
        {
            branch.SideEnding = TurnSide.None;
            TheirTurnEndUnknownApart(branch);
        }
    }

    /// <summary>
    /// A listener on the board with no model whose code acts as the enemies' side's turn ends (SimModels.TheirTurnEndGap, decision #303: Chains of
    /// Binding's clearing of its Bound cards on an enemy): the simulator doesn't follow it there, so the state after that turn's end is unknown, with why.
    /// The players' powers, relics and pets' powers, and each living enemy's powers (the participants' and the listeners' as that turn ends).
    /// </summary>
    private static void TheirTurnEndGaps(SimState state)
    {
        if (state.Unmodelled != null) return;
        foreach (var id in state.PlayerIds)
        {
            var player = state.Player(id)!;
            foreach (var entry in player.Powers.Items) if (SimModels.TheirTurnEndGap(entry.Name.Name, enemyOwner: false, state.Forecasting) is { } why) { state.Unmodelled = why; return; }
            foreach (var entry in player.Relics.Items) if (SimModels.TheirTurnEndGap(entry.Name.Name, enemyOwner: false, state.Forecasting) is { } why) { state.Unmodelled = why; return; }
            foreach (var kind in PetKinds)
                foreach (var entry in player.PetPowers(kind).Items) if (SimModels.TheirTurnEndGap(entry.Name.Name, enemyOwner: false, state.Forecasting) is { } why) { state.Unmodelled = why; return; }
        }
        foreach (var enemy in state.Enemies)
        {
            if (!enemy.Alive) continue;
            foreach (var entry in enemy.Powers.Items) if (SimModels.TheirTurnEndGap(entry.Name.Name, enemyOwner: true, state.Forecasting) is { } why) { state.Unmodelled = why; return; }
        }
    }

    /// <summary>A branch known until the enemies' turn's end: what that end left unknown is the state after it's (SimState.UnmodelledAtTheirTurnEnd).</summary>
    private static void TheirTurnEndUnknownApart(SimState state)
    {
        if (!state.TheirTurnEndKeptApart) return;
        state.TheirTurnEndKeptApart = false;
        // A move's left-out step met earlier in the turn (MoveLeftOutAction) stays unless the turn's end met its own unknown.
        state.UnmodelledAtTheirTurnEnd = state.Unmodelled ?? state.UnmodelledAtTheirTurnEnd;
        state.Unmodelled = null;
    }

    private static void EnemyTurnEndSteps(BranchSet branches)
    {
        EnemiesSideStep(branches, nameof(SimModel.BeforeSideTurnEndVeryEarly), (model, owner, branch) => model.BeforeSideTurnEndVeryEarly(branch, owner));
        EnemiesSideStep(branches, nameof(SimModel.BeforeSideTurnEndEarly), (model, owner, branch) => model.BeforeSideTurnEndEarly(branch, owner));
        DeathCheck(branches);
        EnemiesSideStep(branches, nameof(SimModel.BeforeSideTurnEnd), (model, owner, branch) => model.BeforeSideTurnEnd(branch, owner));
        DeathCheck(branches);
        EnemiesSideStep(branches, nameof(SimModel.AfterSideTurnEnd), (model, owner, branch) => model.AfterSideTurnEnd(branch, owner));
        DeathCheck(branches);
        EnemiesSideStep(branches, nameof(SimModel.AfterSideTurnEndLate), (model, owner, branch) => model.AfterSideTurnEndLate(branch, owner));
        DeathCheck(branches);
    }

    /// <summary>
    /// A turn's-end or turn's-start hook as the enemies' side's turn ends or starts: every listener that may act there (SimModel.MayActOnTheEnemiesSide),
    /// as one step, or nothing when none may in any branch (a player's relic that acts only for its owner taking part never does then).
    /// </summary>
    private static void EnemiesSideStep(BranchSet branches, string hook, Func<SimModel, int, SimState, IEnumerable<SimState>> call)
    {
        var any = false;
        foreach (var branch in branches.States) any |= AnyMayActOnTheEnemiesSide(branch, hook);
        if (!any) return;
        // A listener that can't act there is passed over by the hook itself (as one that doesn't override it), with no closure (decision #543).
        HookStep(branches, hook, call, enemiesSide: true);
    }

    /// <summary>Some listener may act in this hook as the enemies' side's turn ends or starts (SimModel.MayActOnTheEnemiesSide).</summary>
    private static bool AnyMayActOnTheEnemiesSide(SimState branch, string hook)
    {
        foreach (var (model, owner) in Listeners(branch))
            if (model.MayActOnTheEnemiesSide(branch, hook, owner)) return true;
        return false;
    }
}
