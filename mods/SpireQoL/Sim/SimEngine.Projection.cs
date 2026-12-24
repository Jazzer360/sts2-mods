namespace SpireQoL.Sim;

/// <summary>
/// One enemy's move in a projected turn (decision #304): its attacks' hits (each its base and the captured terms on each player, as the adapter reads
/// the intent on screen), its code's steps (SimAdapter.MoveOf: what it does before a later hit) and whether every intent it shows is an attack (a move
/// whose code isn't read is its hits alone then, as the intent on screen is).
/// </summary>
public sealed record ProjectedMove(string Id)
{
    /// <summary>Its hits, in order (each attack intent's Repeats); null: it doesn't attack.</summary>
    public IReadOnlyList<IntentHit>? Intent { get; init; }

    /// <summary>Its steps as its code runs them; null: not read.</summary>
    public IReadOnlyList<SimAction>? Actions { get; init; }

    /// <summary>Every intent it shows is an attack: unread, it's its hits alone.</summary>
    public bool OnlyAttacks { get; init; }

    /// <summary>
    /// The monster's own property its one attack's hit count adds (decision #418: Test Subject's Multi Claw, BaseMultiClawCount + ExtraMultiClawCount),
    /// by its key in an enemy's fields; null: its hits are as read. Once a move of its own set it in the projection (MoveStoreAction), its hits are
    /// <see cref="Intent"/>'s count less <see cref="HitsFieldAtRead"/> plus what it holds then.
    /// </summary>
    public string? HitsFrom { get; init; }

    /// <summary>That property's value as the move was read.</summary>
    public int HitsFieldAtRead { get; init; }
}

/// <summary>An enemy's moves in a projected turn: each it can make, with its chance (one at 1 when its rules make it certain: IntentForecast).</summary>
public sealed record ProjectedChoice(int EnemyId, IReadOnlyList<(ProjectedMove Move, double Chance)> Options);

/// <summary>
/// An enemy's move rules for a projection (decision #309): its graph with each condition as the simulator's (IntentReader.Graph, decision #195), the
/// move on screen and the state after it (a stun's named move for a stunned one), its moves so far (that one last), and each of its moves read as
/// the intent on screen is (one behind a hidden intent, or whose attack can't be read, is left out: its turn is unknown). Pure data, shared.
/// </summary>
public sealed record ProjectedRules(MoveGraph Graph, string Current, string? CurrentFollowUp, IReadOnlyList<string> Log, IReadOnlyDictionary<string, ProjectedMove> Moves)
{
    /// <summary>
    /// The rules of a creature that joins in the projection (decision #378): its machine new, no move on screen (Current names no state, so its first
    /// roll is from its initial state) and none so far.
    /// </summary>
    public static ProjectedRules Joining(MoveGraph graph, IReadOnlyDictionary<string, ProjectedMove> moves) =>
        new(graph, Current: "", CurrentFollowUp: null, Log: Array.Empty<string>(), moves);
}

/// <summary>
/// What a projected move hits you for, each hit in order (decision #304): as it lands (the damage math at that hit, with no plays of yours in between),
/// and as its intent reads when your turn before it starts (what the game shows then: the forecast audit's). Null where it isn't known, with why.
/// </summary>
public sealed record ProjectedHits(IReadOnlyList<int>? Lands, IReadOnlyList<int>? AtYourTurnStart)
{
    public string? Unknown { get; init; }

    /// <summary>
    /// A roll before it changed what it counts (decision #308): another enemy's random pick, a random target. Its numbers count only what's certain
    /// (as its intent reads when your turn starts, on what every outcome shares); the forecast audit names it when the game's intent differs.
    /// </summary>
    public string? Uncertain { get; init; }

    /// <summary>
    /// The creatures the move adds to the fight as it's made (decision #846: Ovicopter's eggs, one for each round that finds a slot free), where every
    /// outcome that makes it agrees and the monster lives through it (a creature its death adds isn't one its move added), and no other creature may have
    /// died by then through an HP loss the projection doesn't follow (decision #848: a poisoned or Doomed egg); null otherwise. What settles a
    /// power the move puts on the creature it adds, on the add's own test (its Minion on each egg): it lands where one joins.
    /// </summary>
    public int? CreaturesAdded { get; init; }
}

/// <summary>
/// The auto-plays of yours that happened as your turn ended (decision #588), as the forecast check holds them (decision #86): how many cards were
/// auto-played, and each pick from your hand among them (Stampede's, Simpleton's: SimState.AutoPicks), in order. With <paramref name="TeammatePicks"/>,
/// your teammates' picks from their hands too (decision #748: SimState.TeammateAutoPicks), each teammate's in order; null: theirs aren't held.
/// </summary>
public sealed record AutoPlaysHeld(int Played, IReadOnlyList<SimPick> Picks, IReadOnlyList<SimTeammatePick>? TeammatePicks = null)
{
    /// <summary>
    /// A branch made these plays: as many, the same picks. One whose picks went unknown part-way (a pick changed a hand: AutoPlaysUnknown) made them
    /// as far as it followed them.
    /// </summary>
    public bool Holds(SimState state) => state.AutoPlaysUnknown
        ? state.AutoPlayed <= Played && Picks.Count >= state.AutoPicks.Count && Picks.Take(state.AutoPicks.Count).SequenceEqual(state.AutoPicks) && TeammatesHeld(state, asFarAsFollowed: true)
        : state.AutoPlayed == Played && Picks.SequenceEqual(state.AutoPicks) && TeammatesHeld(state, asFarAsFollowed: false);

    /// <summary>
    /// A branch that made every one of these plays, the same picks in order. What it lost track of after them (AutoPlaysUnknown set by a card made into
    /// your hand on the enemy's turn, or by the last pick's own cards) is no auto-play that happened: decision #589.
    /// </summary>
    public bool FollowedEvery(SimState state) => state.AutoPlayed == Played && Picks.SequenceEqual(state.AutoPicks) && TeammatesHeld(state, asFarAsFollowed: false);

    /// <summary>A branch whose teammates made these picks, yours not asked (the forecast check's hold of theirs: decision #748).</summary>
    public bool TeammatesHold(SimState state) => TeammatesHeld(state, asFarAsFollowed: state.AutoPlaysUnknown);

    /// <summary>
    /// Each teammate's picks in the branch are theirs here, in order (decision #748: the game runs each player's turn end in turn, so only each one's own
    /// order is compared); as far as the branch followed them, where its picks went unknown part-way. From a teammate's first pick of the cards their hand
    /// could hold (SimEngine.UnseenPick, decision #892) on, which cards they picked isn't told apart: whatever they auto-played after is held.
    /// </summary>
    private bool TeammatesHeld(SimState state, bool asFarAsFollowed)
    {
        if (TeammatePicks == null) return true;
        foreach (var player in TeammatePicks.Select(pick => pick.Player).Concat(state.TeammateAutoPicks.Select(pick => pick.Player)).Distinct())
        {
            var held = TeammatePicks.Where(pick => pick.Player == player).ToList();
            var made = state.TeammateAutoPicks.Where(pick => pick.Player == player).ToList();
            var unseen = made.FindIndex(pick => pick.Pick == SimEngine.UnseenPick);
            if (unseen >= 0) made.RemoveRange(unseen, made.Count - unseen);
            if (asFarAsFollowed || unseen >= 0 ? held.Count < made.Count || !held.Take(made.Count).SequenceEqual(made) : !held.SequenceEqual(made)) return false;
        }
        return true;
    }

    /// <summary>
    /// A branch that made these plays only as far as it followed them: your hand changed in a way it doesn't follow before the last of them (a pick that
    /// drew or made cards it can't name), so what came after isn't the simulator's (decision #589: the forecast check's skip).
    /// </summary>
    public bool LostTrack(SimState state) => Holds(state) && !FollowedEvery(state);
}

/// <summary>Each projected turn's moves' hits (decision #304): by turn (0: the one after the intent on screen), enemy id and move id.</summary>
public sealed class Projection
{
    public List<Dictionary<int, Dictionary<string, ProjectedHits>>> Turns { get; } = new();

    /// <summary>
    /// The enemies on the board it worked out as dead before your next turn, their deaths followed (decision #909: SimEngine.CertainDeaths); empty: none. Their
    /// own later moves are still what they would do if they lived.
    /// </summary>
    public IReadOnlySet<int> Deaths { get; internal set; } = new HashSet<int>();

    /// <summary>What it cost (SimWork's counts at its end, as SimOutcome's), and the cap that stopped it if one did (the projection is unknown past it).</summary>
    public int Steps { get; internal set; }
    public int Stepped { get; internal set; }
    public int Copies { get; internal set; }
    public int PeakHeld { get; internal set; }
    public string? CapHit { get; internal set; }

    /// <summary>A move's hits in a projected turn, or null: not projected (past where it was known).</summary>
    public ProjectedHits? Of(int turn, int enemyId, string move) =>
        turn < Turns.Count && Turns[turn].TryGetValue(enemyId, out var moves) && moves.TryGetValue(move, out var hits) ? hits : null;

    /// <summary>
    /// Each enemy whose moves the projection worked out from its rules on the projected state (decision #309): its forecast turns, the first random
    /// pick ending them, as IntentForecast.Forecast gives them from the game's lambdas as they answer now.
    /// </summary>
    public Dictionary<int, List<ForecastTurn>> Moves { get; } = new();

    /// <summary>An enemy's forecast turns as the projection worked them out, or null: it had no rules read (the forecast as read now stands).</summary>
    public List<ForecastTurn>? ForecastOf(int enemyId) => Moves.TryGetValue(enemyId, out var turns) ? turns : null;

    /// <summary>
    /// The enemies whose next roll asks what the projection couldn't tell (decision #411: a random branch's weight read from its code, on a number it
    /// forgot or a teammate's move it doesn't know): their forecast ends before it, never with the weights as they stand now.
    /// </summary>
    public HashSet<int> UnknownRolls { get; } = new();

    /// <summary>
    /// The enemy's first projected roll (the move it makes the turn after the intent on screen: the intent check's) is one the projection couldn't tell:
    /// its forecast ends before it. One that ends at a later roll still gave its first (decision #644).
    /// </summary>
    public bool FirstRollUnknown(int enemyId) => UnknownRolls.Contains(enemyId) && ForecastOf(enemyId) is not { Count: > 0 };

    /// <summary>
    /// The enemy's turns the Intent Forecast shows (decision #645): the ones the projection rolled from its rules, and nothing else. Where it rolled none
    /// (its first roll unknown, a stun or a death the projection sees taking that turn, the branches not agreeing, the search stopped at its cap before the
    /// roll) or read no rules of it, the forecast ends before its first turn: never the game's lambdas as they answer now, which ask the board as it stands
    /// before your turn's end and the enemy turn change it.
    /// </summary>
    public IReadOnlyList<ForecastTurn> Shown(int enemyId) => ForecastOf(enemyId) ?? (IReadOnlyList<ForecastTurn>)Array.Empty<ForecastTurn>();
}

public static partial class SimEngine
{
    /// <summary>
    /// The Intent Forecast's later turns, projected from the board (decisions #304, #308): this turn's end with no more plays and the enemy turn (as
    /// Run), the enemies' turn end; then for each forecast turn your next turn (its start: every listener's turn-start code, your block cleared, your
    /// hand left out, since what you'd draw isn't known: YourTurnStart, decision #306; its end with no plays: your powers, relics and orbs as their
    /// code says), the enemies' turn start, each enemy's forecast move (a branch for each move of a random pick, with its chance; its code's steps
    /// before its hits) and their turn's end. It follows only what the forecast shows (SimState.Forecasting): every creature's powers and what they
    /// keep, the enemies' moves and stuns; no one's HP, block or death (but through the enemy turn ending yours now: decisions #571, #909), no hand, draw,
    /// energy or orb, so branches that differ only there are one.
    /// Where a roll leaves what it follows apart, each phase ends on what every outcome shares (Certain): a number changed in only some counts as it
    /// was. Each move's hits on you are read as they land and as its intent reads when your turn starts; where a roll changed them they count only
    /// what's certain (ProjectedHits.Uncertain). What the simulator can't follow there (SimState.Unmodelled, UnmodelledAtTheirTurnEnd, a move whose
    /// code isn't read) leaves the turn unknown.
    /// An extra turn your side takes as this turn ends (Hook.ShouldTakeExtraTurn: Extra Turn, Pael's Eye) comes before the enemies act: run with no plays
    /// (TakeExtraTurns, decision #906).
    /// An enemy whose death before your next turn is certain (decision #909: CertainDeaths) dies there: its powers go, its death sets off what it sets off,
    /// and the others' moves and hits are what they are without it. Its own later moves stay the ones it would make if it lived (decision #308), and so
    /// does everything where a death comes in only some outcomes.
    /// </summary>
    /// <param name="turns">Each forecast turn's moves, by enemy (IntentForecast's turns after the intent on screen, its rules as the game's lambdas
    /// answer now); a living enemy with none that turn (past its first random pick) makes no move the projection counts.</param>
    /// <param name="rules">The enemies whose moves the projection works out itself (decision #309), by id: each turn's move rolled as your turn
    /// starts (after Hook.BeforeSideTurnStart, as CombatManager.StartTurn's PrepareForNextTurn), from its rules asked of the projected state
    /// (IntentForecast.NextInProjection), in place of its moves in <paramref name="turns"/>.</param>
    /// <param name="joining">The move rules of each monster a move or a death can add (decision #378), by its class (SimEnemy.Monster): a creature
    /// that joins in the projection rolls its moves from them as one on the board does (JoinedRolls).</param>
    /// <param name="held">The auto-plays of yours that happened as this turn ended (decision #588: the forecast audit's projection, once the turn's end
    /// is over): only the branches that made them go on past it. None made them: the projection is unknown from there, with why.</param>
    /// <param name="listenersOfSkipsUnknown">A listener on the board that hears what a command the projection goes past sets off, and whose code there may
    /// change what it follows, leaves it unknown from there (decision #867: SimState.ListenersOfSkipsUnknown; the forecast audit's).</param>
    public static Projection Project(SimState start, IReadOnlyList<IReadOnlyList<ProjectedChoice>> turns, IReadOnlyDictionary<int, ProjectedRules>? rules = null,
        IReadOnlyDictionary<string, ProjectedRules>? joining = null, AutoPlaysHeld? held = null, bool listenersOfSkipsUnknown = false) =>
        Project(start, turns, rules, new SimWork(), joining, held, listenersOfSkipsUnknown);

    /// <summary>The projection with <paramref name="work"/>: SimJob's on a worker (its cancellation and background gate, decision #107).</summary>
    internal static Projection Project(SimState start, IReadOnlyList<IReadOnlyList<ProjectedChoice>> turns, IReadOnlyDictionary<int, ProjectedRules>? rules, SimWork work,
        IReadOnlyDictionary<string, ProjectedRules>? joining = null, AutoPlaysHeld? held = null, bool listenersOfSkipsUnknown = false)
    {
        try
        {
            var projection = ProjectOnce(start, turns, rules, work, joining, held, listenersOfSkipsUnknown, dying: null, out var mayDie)!;
            // Only where a loss that would kill came before your next turn is there anything more to work out (decision #909).
            if (mayDie && projection.CapHit == null && CertainDeaths(start, held, work) is { } dying
                && ProjectOnce(start, turns, rules, work, joining, held, listenersOfSkipsUnknown, dying, out _) is { CapHit: null } followed)
                projection = WithTheDyingAsIfTheyLive(followed, projection, dying);
            (projection.Steps, projection.Stepped, projection.Copies, projection.PeakHeld) = (work.Steps, work.Stepped, work.Copies, work.PeakHeld);
            return projection;
        }
        finally
        {
            work.Release();
        }
    }

    /// <summary>
    /// The enemies on the board that are dead in every outcome before your next turn with no more plays (decision #909), or null for none: this turn's end
    /// and the enemy turn as Run runs them, every outcome apart, where the projection's phases end on what the outcomes share. None where an outcome isn't
    /// followed whole, a cap stopped it, or the fight is won in every one; and never one its death keeps in the fight or brings back (Illusion's,
    /// Reattach's, Adaptable's, Steam Eruption's), whose next moves aren't followed from there. Where an extra turn comes first, those dead by this
    /// turn's end: what you'd do in it isn't known.
    /// </summary>
    private static HashSet<int>? CertainDeaths(SimState start, AutoPlaysHeld? held, SimWork work)
    {
        var first = SimState.StartOfRun(start, work);
        first.Log = false;
        MarkUnread(first);
        var branches = new BranchSet(first);
        try
        {
            Fighting(branches, static fighting => AutoPostPlay(fighting));
            if (held != null) HoldTo(branches, held);
            EndOfTurn(branches);
            if (!branches.States.Any(branch => branch.PlayerIds.Any(player => branch.Player(player)?.ExtraTurnFrom != null)))
            {
                Fighting(branches, static fighting => EnemyTurnStart(fighting));
                PickTheirSpawns(branches);
                EnemyTurn(branches);
                Fighting(branches, static fighting => EnemyTurnEnd(fighting));
            }
        }
        catch (SimCapped)
        {
            return null;
        }
        if (branches.States.Any(branch => branch.Unmodelled != null || branch.UnmodelledAtTheirTurnEnd != null) || branches.States.All(FightOver)) return null;
        var dying = new HashSet<int>();
        foreach (var enemy in start.Enemies)
            if (enemy.Alive && branches.States.All(branch => branch.Enemy(enemy.Id) is { Alive: false, KeptDead: false, Revived: false, Escaped: false })) dying.Add(enemy.Id);
        return dying.Count > 0 ? dying : null;
    }

    /// <summary>
    /// A projection that followed the certain deaths (<paramref name="followed"/>), with each dying enemy's own turns as they'd go if it lived (decision #308:
    /// <paramref name="asIfTheyLive"/>, the projection that followed none).
    /// </summary>
    private static Projection WithTheDyingAsIfTheyLive(Projection followed, Projection asIfTheyLive, HashSet<int> dying)
    {
        followed.Deaths = dying;
        while (followed.Turns.Count < asIfTheyLive.Turns.Count) followed.Turns.Add(new Dictionary<int, Dictionary<string, ProjectedHits>>());
        foreach (var id in dying)
        {
            if (asIfTheyLive.Moves.TryGetValue(id, out var turns)) followed.Moves[id] = turns;
            else followed.Moves.Remove(id);
            if (asIfTheyLive.UnknownRolls.Contains(id)) followed.UnknownRolls.Add(id);
            else followed.UnknownRolls.Remove(id);
            for (var turn = 0; turn < followed.Turns.Count; turn++)
            {
                if (turn < asIfTheyLive.Turns.Count && asIfTheyLive.Turns[turn].TryGetValue(id, out var moves)) followed.Turns[turn][id] = moves;
                else followed.Turns[turn].Remove(id);
            }
        }
        return followed;
    }

    /// <summary>
    /// Once this turn's end and the enemy turn after it are over: the certain deaths all came where the projection followed them (<paramref name="dying"/>),
    /// no other enemy on the board died of one, and the simulator followed it all. Else the deaths aren't followed at all, as before decision #909.
    /// </summary>
    private static bool TheirDeathsCame(SimState state, SimState start, HashSet<int> dying)
    {
        if (state.Unmodelled != null || state.UnmodelledAtTheirTurnEnd != null) return false;
        foreach (var enemy in start.Enemies)
            if (enemy.Alive && state.Enemy(enemy.Id) is not { Escaped: true } && state.Enemy(enemy.Id) is { Alive: true } == dying.Contains(enemy.Id)) return false;
        return true;
    }

    /// <summary>
    /// One pass of the projection, <paramref name="dying"/>'s deaths followed (decision #909; null: none). <paramref name="mayDie"/>: an enemy may have died
    /// by your next turn of a loss it didn't follow. Null where the deaths couldn't be followed (TheirDeathsCame).
    /// </summary>
    private static Projection? ProjectOnce(SimState start, IReadOnlyList<IReadOnlyList<ProjectedChoice>> turns, IReadOnlyDictionary<int, ProjectedRules>? rules, SimWork work,
        IReadOnlyDictionary<string, ProjectedRules>? joining, AutoPlaysHeld? held, bool listenersOfSkipsUnknown, HashSet<int>? dying, out bool mayDie)
    {
        mayDie = false;
        var projection = new Projection();
        var rolling = rules?.ToDictionary(entry => entry.Key, entry => new MoveRoll(entry.Value)) ?? new Dictionary<int, MoveRoll>();
        // Each creature whose class is a roll (decision #599): each candidate's own moves, rolled from its rules.
        var classRolls = new Dictionary<int, List<CandidateRoll>>();
        // An enemy whose moves the projection rolls (its own rules, or its candidates'); the others' moves are given (decision #827: GiveMoves).
        bool Rolls(int enemyId) => rolling.ContainsKey(enemyId) || classRolls.ContainsKey(enemyId);
        var turnCount = rolling.Count > 0 || joining is { Count: > 0 } ? Math.Max(turns.Count, IntentForecast.MaxTurns) : turns.Count;
        var onBoard = new HashSet<int>();
        foreach (var enemy in start.Enemies) onBoard.Add(enemy.Id);
        if (turnCount == 0) return projection;
        foreach (var id in rolling.Keys) projection.Moves[id] = new List<ForecastTurn>();
        var first = start.Clone();
        first.Work = work;
        first.Log = false; // no breakdown: only the hits are read
        first.Forecasting = true;
        first.FollowsEnemyHp = true;
        first.DiesForCertain = dying;
        first.KeepsAutoPlaysApart = held != null;
        first.ListenersOfSkipsUnknown = listenersOfSkipsUnknown;
        MarkUnread(first);
        var branches = new BranchSet(first);
        var uncertain = new Dictionary<int, string>();
        var hitFields = HitFields(turns, rules, joining);
        var doubts = new RollDoubts();
        try
        {
            // This turn, with no more plays: as Run without a play; held to the auto-plays that happened, where they're known (decision #588).
            Certainly(branches, uncertain, hitFields, doubts, () =>
            {
                Fighting(branches, () => AutoPostPlay(branches));
                if (held != null) HoldTo(branches, held);
            });
            Certainly(branches, uncertain, hitFields, doubts, () => EndOfTurn(branches));
            // An extra turn that gave is taken before the enemies act (decision #906).
            TakeExtraTurns(branches, phase => Certainly(branches, uncertain, hitFields, doubts, phase));
            JoinedRolls(branches.States, joining, onBoard, rolling, classRolls, projection, rolledAtAdd: true);
            Certainly(branches, uncertain, hitFields, doubts, () => Fighting(branches, () => EnemyTurnStart(branches)));
            Certainly(branches, uncertain, hitFields, doubts, () => TheirTurn(branches, choices: null, row: null, Rolls));
            foreach (var enemy in branches.States[0].Enemies) mayDie |= enemy.MayHaveDiedUnfollowed;
            if (dying != null && !TheirDeathsCame(branches.States[0], start, dying)) return null;
            for (var turn = 0; turn < turnCount; turn++)
            {
                // Your next turn starts (CombatManager.StartTurn for the players, its listeners' code: decision #306): what its intents read then.
                // The enemies whose rules are read roll their moves there, after its BeforeSideTurnStart (decision #309).
                var given = turn < turns.Count ? turns[turn] : Array.Empty<ProjectedChoice>();
                IReadOnlyList<ProjectedChoice> choices = given;
                Certainly(branches, uncertain, hitFields, doubts, () => YourTurnStart(branches, rolled: () =>
                {
                    JoinedRolls(branches.States, joining, onBoard, rolling, classRolls, projection, rolledAtAdd: false);
                    choices = Rolled(branches.States, given, rolling, classRolls, projection, turn, doubts);
                }));
                if (turn == 0)
                {
                    choices = StunnedSinceTheirRoll(branches.States, choices, rolling, projection);
                    // Past your next turn's start, what you'd play changes the enemies' HP: no one's is followed (decisions #308, #571, #937).
                    foreach (var following in branches.States) following.FollowsEnemyHp = false;
                }
                if (choices.Count == 0) break;
                var state = branches.States[0];
                var row = new Dictionary<int, Dictionary<string, ProjectedHits>>();
                projection.Turns.Add(row);
                var unknown = state.Unmodelled ?? state.UnmodelledAtTheirTurnEnd;
                foreach (var choice in choices)
                    row[choice.EnemyId] = choice.Options.ToDictionary(option => option.Move.Id,
                        option => unknown != null ? new ProjectedHits(Lands: null, AtYourTurnStart: null) { Unknown = unknown }
                            : IntentReads(state, choice.EnemyId, option.Move, uncertain.GetValueOrDefault(choice.EnemyId)),
                        StringComparer.Ordinal);
                if (unknown != null)
                {
                    // Past what the simulator follows, the later moves are rolled from the rules as the game's lambdas answer now, as before.
                    for (var later = turn + 1; later < turnCount; later++) Rolled(states: null, Array.Empty<ProjectedChoice>(), rolling, classRolls, projection, later, doubts);
                    break;
                }
                // Its end with no plays, the enemies' turn start, their moves, their turn's end.
                Certainly(branches, uncertain, hitFields, doubts, () => EndOfTurn(branches));
                JoinedRolls(branches.States, joining, onBoard, rolling, classRolls, projection, rolledAtAdd: true);
                Certainly(branches, uncertain, hitFields, doubts, () => Fighting(branches, () => EnemyTurnStart(branches)));
                Certainly(branches, uncertain, hitFields, doubts, () => TheirTurn(branches, choices, row, Rolls));
            }
        }
        catch (SimCapped)
        {
            // Past the cap the projection is unknown: a turn not finished keeps only what was read before it stopped.
            foreach (var row in projection.Turns)
                foreach (var moves in row.Values)
                    foreach (var move in moves.Keys.ToList())
                        if (moves[move].Lands == null && moves[move].Unknown == null) moves[move] = moves[move] with { Unknown = "the projection stopped at its cap" };
            projection.CapHit = work.CapHit ?? "the work cap";
        }
        finally
        {
            work.EndStep();
        }
        return projection;
    }

    /// <summary>
    /// Where an enemy's moves stand in a projection whose rules it reads (decision #309): the move it made last (the one on screen at first), the
    /// moves so far, and whether its forecast is over (its first random pick made, a stun taking its next move, rules that can't say).
    /// </summary>
    private sealed class MoveRoll
    {
        public MoveRoll(ProjectedRules rules) => (Rules, Last, Log) = (rules, rules.Current, rules.Log.ToList());

        public ProjectedRules Rules { get; }
        public string Last { get; set; }
        public List<string> Log { get; }
        public bool Over { get; set; }

        /// <summary>The state its next move is rolled from: the move after the last one (the initial state when it names none).</summary>
        public string From => Last == Rules.Current && Rules.CurrentFollowUp is { } followUp ? followUp
            : Rules.Graph.Nodes.GetValueOrDefault(Last) is MoveNodeMove { FollowUp: { } next } ? next : Rules.Graph.InitialId;
    }

    /// <summary>
    /// Each creature that joined the fight in the projection since the board (a move's add, a death's spawn) whose monster's rules were read
    /// (<paramref name="joining"/>, decision #378) rolls its moves from here as one on the board does: its machine new (MonsterModel.SetUpForCombat),
    /// so its first roll is its initial state's (MonsterMoveStateMachine.RollMove: a move it starts on stays until it's made) with no moves so far
    /// (ProjectedRules.Joining). One that joined on the players' side (<paramref name="rolledAtAdd"/>: CombatManager.AfterCreatureAdded rolls it as it
    /// joins) has made that roll already: it's its move in the enemy turn that follows, which the simulator gives a creature joining then none of
    /// (a death's spawn makes no move the turn it joins), and its next roll follows it; a random one there ends its forecast. One that joined on the
    /// enemies' side rolls at your turn's start (Creature.PrepareForNextTurn). A creature of a monster with no rules read makes no move counted.
    /// One whose class is a roll (decision #599: SimEnemy.ClassCandidates) rolls each candidate's moves from that monster's rules (<paramref name="classRolls"/>).
    /// Only a death adds a creature on the players' side in the game's code (decision #826): one certain by your turn's end, which the projection follows
    /// (decision #909). Its rules are read on one in no slot, so a Wriggler's, which ask its slot, may roll another of its moves; nothing it does reaches
    /// another enemy's moves or hits, and it's on no board yet to show its own.
    /// </summary>
    private static void JoinedRolls(List<SimState> states, IReadOnlyDictionary<string, ProjectedRules>? joining, HashSet<int> onBoard, Dictionary<int, MoveRoll> rolling,
        Dictionary<int, List<CandidateRoll>> classRolls, Projection projection, bool rolledAtAdd)
    {
        foreach (var state in states)
        {
            foreach (var enemy in state.Enemies)
            {
                if (enemy is { Alive: true, ClassCandidates: { } candidates } && !onBoard.Contains(enemy.Id) && !classRolls.ContainsKey(enemy.Id))
                {
                    classRolls[enemy.Id] = CandidateRolls(candidates, joining);
                    // Met on the players' side, it rolled each candidate's first move as it joined, which isn't followed (decision #826). No projection
                    // reaches it: a creature's class is a roll only where branches added different monsters, and on the players' side only a death's
                    // queued creature joins, the same one in every branch (only a death they all share is followed: decision #909).
                    if (rolledAtAdd) foreach (var each in states) each.Unmodelled ??= ClassRolledOnYourSide;
                    continue;
                }
                if (joining is not { Count: > 0 }) continue;
                if (!enemy.Alive || onBoard.Contains(enemy.Id) || rolling.ContainsKey(enemy.Id)) continue;
                if (!joining.TryGetValue(enemy.Monster, out var rules)) continue;
                var roll = new MoveRoll(rules);
                rolling[enemy.Id] = roll;
                projection.Moves[enemy.Id] = new List<ForecastTurn>();
                if (!rolledAtAdd) continue;
                // On a branch past what the simulator follows, a condition that asks the board isn't known (decision #644).
                var first = IntentForecast.NextInProjection(rules.Graph, roll.From, roll.Log, state, enemy.Id,
                    state.Unmodelled == null && state.UnmodelledAtTheirTurnEnd == null ? null : IntentForecast.AsksTheBoard);
                if (first is not { Count: 1 })
                {
                    roll.Over = true;
                    state.MutableEnemy(enemy.Id)!.NextMoveId = null;
                    continue;
                }
                roll.Last = first[0].Move;
                roll.Log.Add(first[0].Move);
                var joined = state.MutableEnemy(enemy.Id)!;
                joined.NextMoveId = first[0].Move;
                joined.CanTransitionAway = RolledCanTransitionAway(rules.Graph, first);
            }
        }
    }

    internal static string OffItsGivenMoves(string name) => $"{name} was stunned, and what it does after its stunned move isn't the forecast's: its move rules aren't read";

    internal const string ClassRolledOnYourSide ="a creature whose class is a roll joined on your side, rolling its first move as it joined";

    /// <summary>One monster a creature whose class is a roll may be (decision #599), its chance, and where its own moves stand (null: its rules aren't read).</summary>
    private sealed record CandidateRoll(string Monster, double Chance, MoveRoll? Roll);

    /// <summary>
    /// The candidates' rolls of a creature whose class is a roll as it's first met (decision #599), each from its monster's rules as one joining (its machine
    /// new), its first roll at your turn's start (JoinedRolls: one met on the players' side is unknown).
    /// </summary>
    private static List<CandidateRoll> CandidateRolls(IReadOnlyList<(string Monster, double Chance)> candidates, IReadOnlyDictionary<string, ProjectedRules>? joining)
    {
        var rolls = new List<CandidateRoll>(candidates.Count);
        foreach (var (monster, chance) in candidates)
        {
            var roll = joining != null && joining.TryGetValue(monster, out var rules) ? new MoveRoll(rules) : null;
            rolls.Add(new CandidateRoll(monster, chance, roll));
        }
        return rolls;
    }

    /// <summary>
    /// The move of a creature whose class is a roll this projected turn (decision #599): each candidate's next move from its own rules (asked of none of the
    /// states, as a creature of none of them can't answer for it: a condition or a weight that asks the board isn't known), its chance the candidate's
    /// times the move's, each named by its candidate (Monster:MOVE); its next move not known to the others. A candidate whose move can't be told (its rules
    /// not read, a condition not known, past its own first random pick) makes the turn unknown, with why: never left out. None for one dead or stunned (it
    /// makes its stunned move).
    /// </summary>
    private static ProjectedChoice? CandidatesMove(List<SimState> states, int enemyId, List<CandidateRoll> candidates)
    {
        // One there by a chance (decision #601) is in the branches that have it only: the others make no move of its.
        var creature = states.Select(state => state.Enemy(enemyId)).FirstOrDefault(enemy => enemy != null);
        if (creature is not { Alive: true } || states.Any(state => state.Enemy(enemyId) is { Stunned: true })) return null;
        string? unknown = null;
        var options = new List<(ProjectedMove Move, double Chance)>();
        foreach (var candidate in candidates)
        {
            var roll = candidate.Roll;
            var next = roll == null || roll.Over || IntentForecast.AsksTheState(roll.Rules.Graph) ? null
                : IntentForecast.NextInProjection(roll.Rules.Graph, roll.From, roll.Log, state: null, enemyId);
            if (next is not { Count: > 0 })
            {
                unknown ??= $"a roll decided which monster {creature.Name} is, and a {candidate.Monster}'s move then " + (roll == null ? "isn't read" : roll.Over ? "comes after its first random pick" : "can't be told");
                continue;
            }
            foreach (var (move, chance) in next)
                options.Add(((roll!.Rules.Moves.GetValueOrDefault(move) ?? new ProjectedMove(move)) with { Id = candidate.Monster + ":" + move }, candidate.Chance * chance));
            if (next.Count > 1) roll!.Over = true; // its first random pick: what it does after it isn't known
            else
            {
                roll!.Last = next[0].Move;
                roll.Log.Add(next[0].Move);
            }
        }
        NextMoveIs(states, enemyId, move: null);
        if (unknown != null)
        {
            foreach (var state in states) state.Unmodelled ??= unknown;
            return null;
        }
        return new ProjectedChoice(enemyId, options);
    }

    /// <summary>
    /// Each enemy's moves this projected turn (decision #309): an enemy whose rules are read rolls them as the game does as your turn starts, from the
    /// state after its last move (a stun's named move after its stunned one), its conditions asked of the projected <paramref name="states"/> (as the
    /// game's lambdas answer now where one isn't read, or the states are unknown or null), each move read as its intent is; the others take theirs
    /// from <paramref name="given"/>. A random pick is the last turn of its forecast; so is a stun that takes its next move (the forecast can't show
    /// it) and a roll the branches don't agree on. A roll that asks what an earlier roll left apart (<paramref name="doubts"/>, decision #643), or the
    /// board past a turn the simulator couldn't follow (decision #644), isn't known: the enemy's forecast ends before it (Projection.UnknownRolls). Each
    /// enemy's rolled turn is kept in <paramref name="projection"/>.Moves.
    /// </summary>
    private static IReadOnlyList<ProjectedChoice> Rolled(List<SimState>? states, IReadOnlyList<ProjectedChoice> given, Dictionary<int, MoveRoll> rolling,
        Dictionary<int, List<CandidateRoll>> classRolls, Projection projection, int turn, RollDoubts doubts)
    {
        var choices = given.Where(choice => !rolling.ContainsKey(choice.EnemyId)).ToList();
        var known = states is { Count: > 0 } && states.All(state => state.Unmodelled == null && state.UnmodelledAtTheirTurnEnd == null);
        // The enemies roll in the fight's order (CombatManager.StartTurn: each enemy's PrepareForNextTurn), each next move what a later one's rules can
        // ask (decision #411: SimEnemy.NextMoveId); the random rolls so far, each outcome with its chance, for a later one that asks them.
        List<(double Chance, List<(int Enemy, string Move)> Moves)>? outcomes = null;
        // One there by a chance (decision #601) may be missing from the first branch: it rolls after the ones it has.
        var order = (states is { Count: > 0 } ? states[0].Enemies.Select(enemy => enemy.Id) : Enumerable.Empty<int>()).Concat(rolling.Keys)
            .Concat(classRolls.Keys).Concat(given.Select(choice => choice.EnemyId)).Distinct().ToList();
        foreach (var enemyId in order)
        {
            // One whose class is a roll (decision #599): a pick among its candidates' moves, on the states the simulator follows.
            if (classRolls.TryGetValue(enemyId, out var candidates))
            {
                if (known && CandidatesMove(states!, enemyId, candidates) is { } picked) choices.Add(picked);
                continue;
            }
            if (!rolling.TryGetValue(enemyId, out var roll))
            {
                // One whose rules aren't read takes its forecast move: certain, it's its next move; else not known. Stunned, its next move is the
                // stun's STUNNED one (decision #832: a stun it hasn't made, the roll keeps); off the moves the forecast gave it, not known (decision #827).
                if (given.FirstOrDefault(choice => choice.EnemyId == enemyId) is { } choice && known)
                    foreach (var state in states!)
                    {
                        var enemy = state.Enemy(enemyId);
                        if (enemy == null) continue;
                        var nextMove = enemy.Stunned ? SimEngine.StunnedMoveId : choice.Options.Count == 1 && !enemy.OffItsForecast ? choice.Options[0].Move.Id : null;
                        if (enemy.NextMoveId != nextMove) state.MutableEnemy(enemyId)!.NextMoveId = nextMove;
                    }
                continue;
            }
            if (roll.Over)
            {
                // Its next move past its last roll the projection follows: a stun it then gained or a move set since (SimEngine.Stun, SetMove) is no longer
                // its next once this roll is made, which isn't followed.
                if (known) NotRolled(states!, enemyId, roll.Rules.Graph);
                continue;
            }
            var asks = IntentForecast.AsksTheState(roll.Rules.Graph);
            IReadOnlyList<(string Move, double Chance)>? next = null;
            List<IReadOnlyList<(string Move, double Chance)>>? inEach = null;
            // What an earlier roll left apart that its rules ask (decision #643): known neither way.
            var askedApart = false;
            bool Doubted(SimCondition condition)
            {
                if (!doubts.Asks(condition, enemyId)) return false;
                askedApart = true;
                return true;
            }
            // Past a turn the simulator couldn't follow (decision #644): a condition that asks the board may have changed there (#570: Fabricate projected
            // with four bots alive, its side counted as it stood before them), so it's known neither way; one decided when the rules were read stands.
            bool PastTheUnknown(SimCondition condition)
            {
                if (!IntentForecast.AsksTheBoard(condition)) return false;
                askedApart = true;
                return true;
            }
            if (known) (next, inEach) = RolledIn(states!, outcomes, roll, enemyId, doubts.Any ? Doubted : null);
            // Past what the simulator follows: the game's lambdas as they answer now where nothing that turn could change what they ask, unless a weight
            // asks the state (never as read now).
            else if (!asks) next = IntentForecast.NextInProjection(roll.Rules.Graph, roll.From, roll.Log, state: null, enemyId, PastTheUnknown);
            if (next is not { Count: > 0 })
            {
                roll.Over = true;
                if (asks || askedApart) projection.UnknownRolls.Add(enemyId);
                if (known) NotRolled(states!, enemyId, roll.Rules.Graph);
                continue;
            }
            projection.Moves[enemyId].Add(new ForecastTurn(next));
            if (next.Count > 1)
            {
                roll.Over = true; // the first random pick ends it
                if (known)
                {
                    NextMoveIs(states!, enemyId, move: null);
                    TakesTheRolledFlag(states!, enemyId, RolledCanTransitionAway(roll.Rules.Graph, next));
                    outcomes = WithOutcomes(outcomes, enemyId, inEach!);
                }
            }
            else
            {
                roll.Last = next[0].Move;
                roll.Log.Add(next[0].Move);
                if (states != null) foreach (var state in states) if (state.Enemy(enemyId) is { NextAfterStun: not null }) state.MutableEnemy(enemyId)!.NextAfterStun = null; // its stun's named move is rolled
                // A stunned move of its own rolled (decision #647): it's the move given, its stun made there; its next move as this roll leaves it is the
                // stun's STUNNED one all the same (decision #832: Creature.StunInternal's id, whatever code it runs).
                if (known)
                {
                    NextMoveIs(states!, enemyId, next[0].Move);
                    TakesTheRolledFlag(states!, enemyId, RolledCanTransitionAway(roll.Rules.Graph, next));
                }
                if (states != null)
                    foreach (var state in states)
                        if (state.Enemy(enemyId) is { Stunned: true, StunnedMove.OwnMove: { } own } && own == next[0].Move)
                        {
                            StunSpent(state, enemyId);
                            if (known) state.MutableEnemy(enemyId)!.NextMoveId = SimEngine.StunnedMoveId;
                        }
            }
            choices.Add(new ProjectedChoice(enemyId, next.Select(option =>
                (roll.Rules.Moves.GetValueOrDefault(option.Move) ?? new ProjectedMove(option.Move), option.Chance)).ToList()));
        }
        return choices;
    }

    /// <summary>
    /// The rolled moves as your next turn's start leaves them (decision #937): one it stunned after the roll (Mercury Hourglass taking a Ceremonial Beast to
    /// its Plow's threshold) shows the stun in place of its rolled move, as its own stunned move where it has one (SimStunnedMove.OwnMove), else nothing
    /// (the forecast doesn't draw a stunned turn: AgreedRoll). Its forecast ends there. Stunned in only some outcomes, its move isn't known.
    /// </summary>
    private static IReadOnlyList<ProjectedChoice> StunnedSinceTheirRoll(List<SimState> states, IReadOnlyList<ProjectedChoice> choices, Dictionary<int, MoveRoll> rolling, Projection projection)
    {
        List<ProjectedChoice>? kept = null;
        for (var i = 0; i < choices.Count; i++)
        {
            var enemyId = choices[i].EnemyId;
            if (!rolling.TryGetValue(enemyId, out var roll) || !states.Any(state => state.Enemy(enemyId) is { Stunned: true })) { kept?.Add(choices[i]); continue; }
            kept ??= choices.Take(i).ToList();
            roll.Over = true;
            var shown = projection.Moves[enemyId];
            shown.RemoveAt(shown.Count - 1);
            var own = states[0].Enemy(enemyId)?.StunnedMove?.OwnMove;
            if (own == null || !states.All(state => state.Enemy(enemyId) is { Stunned: true, StunnedMove.OwnMove: { } theirs } && theirs == own)) continue;
            shown.Add(new ForecastTurn(new[] { (own, 1.0) }));
            kept.Add(new ProjectedChoice(enemyId, new[] { (roll.Rules.Moves.GetValueOrDefault(own) ?? new ProjectedMove(own), 1.0) }));
        }
        return kept ?? choices;
    }

    /// <summary>The most outcomes of earlier random rolls a later enemy's rules are asked in (decision #411); past it, its roll isn't known.</summary>
    private const int MostOutcomes = 64;

    /// <summary>
    /// An enemy's roll on the projected <paramref name="states"/> (every branch agreeing, alive and not stunned): once for each outcome of the random
    /// rolls before it this turn when its rules ask its teammates' next moves (decision #411: each outcome's moves set as their next, its chance its
    /// share), else once. The roll over all of them, and in each outcome (one entry when they weren't asked); null when it can't be said.
    /// <paramref name="doubted"/>: what an earlier roll left apart (decision #643), asked of no state.
    /// </summary>
    private static (IReadOnlyList<(string Move, double Chance)>? Next, List<IReadOnlyList<(string Move, double Chance)>>? InEach) RolledIn(List<SimState> states,
        List<(double Chance, List<(int Enemy, string Move)> Moves)>? outcomes, MoveRoll roll, int enemyId, Func<SimCondition, bool>? doubted)
    {
        if (outcomes == null || !IntentForecast.AsksTeammatesMoves(roll.Rules.Graph))
        {
            var once = AgreedRoll(states, roll, enemyId, doubted);
            return (once, once == null ? null : Enumerable.Repeat(once, outcomes?.Count ?? 1).ToList());
        }
        if (outcomes.Count > MostOutcomes) return (null, null);
        var spread = new Dictionary<string, double>(StringComparer.Ordinal);
        var inEach = new List<IReadOnlyList<(string Move, double Chance)>>();
        foreach (var (chance, moves) in outcomes)
        {
            foreach (var (other, move) in moves) NextMoveIs(states, other, move);
            var these = AgreedRoll(states, roll, enemyId, doubted);
            foreach (var (other, _) in moves) NextMoveIs(states, other, move: null);
            if (these == null) return (null, null);
            inEach.Add(these);
            foreach (var (move, share) in these) spread[move] = spread.GetValueOrDefault(move) + chance * share;
        }
        var next = spread.Where(entry => entry.Value > 0).OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => (entry.Key, entry.Value)).ToList();
        return (next, inEach);
    }

    /// <summary>
    /// An enemy's roll from its rules asked of each branch; null where a branch has it dead, or the branches don't agree. A stun it gained after its
    /// move is its STUNNED move (decision #647): the move of its own it is (SimStunnedMove.OwnMove), else null (the forecast doesn't draw a stunned turn).
    /// </summary>
    private static IReadOnlyList<(string Move, double Chance)>? AgreedRoll(List<SimState> states, MoveRoll roll, int enemyId, Func<SimCondition, bool>? doubted)
    {
        IReadOnlyList<(string Move, double Chance)>? next = null;
        foreach (var state in states)
        {
            var enemy = state.Enemy(enemyId);
            if (enemy is not { Alive: true }) return null;
            var from = enemy.NextAfterStun ?? roll.From;
            var these = !enemy.Stunned ? IntentForecast.NextInProjection(roll.Rules.Graph, from, roll.Log, state, enemyId, doubted)
                : enemy.StunnedMove?.OwnMove is { } own ? new[] { (own, 1.0) } : null;
            if (these == null || next != null && !these.SequenceEqual(next)) return null;
            next = these;
        }
        return next;
    }

    /// <summary>The outcomes so far, each followed by each of an enemy's random roll's moves in it (its roll in that outcome: <paramref name="inEach"/>).</summary>
    private static List<(double Chance, List<(int Enemy, string Move)> Moves)> WithOutcomes(List<(double Chance, List<(int Enemy, string Move)> Moves)>? outcomes,
        int enemyId, List<IReadOnlyList<(string Move, double Chance)>> inEach)
    {
        outcomes ??= new List<(double, List<(int, string)>)> { (1.0, new List<(int, string)>()) };
        var more = new List<(double Chance, List<(int Enemy, string Move)> Moves)>();
        for (var i = 0; i < outcomes.Count; i++)
            foreach (var (move, share) in inEach[Math.Min(i, inEach.Count - 1)])
                more.Add((outcomes[i].Chance * share, new List<(int, string)>(outcomes[i].Moves) { (enemyId, move) }));
        return more;
    }

    /// <summary>
    /// An enemy's next move in every branch where its roll stops being followed (decision #832): a stun it hasn't made yet is its STUNNED move, which
    /// the roll keeps (MonsterMoveStateMachine.FindNextMoveState: it can't transition away before it's made); else not known. Whether that unknown move
    /// can transition away (decision #836): any of its rules' moves can, unless one of them must be made once first (MoveNodeMove.MustPerformOnce), then
    /// not known.
    /// </summary>
    private static void NotRolled(List<SimState> states, int enemyId, MoveGraph graph)
    {
        var anyMove = graph.Nodes.Values.Any(node => node is MoveNodeMove { MustPerformOnce: true }) ? null : (bool?)true;
        foreach (var state in states)
        {
            var enemy = state.Enemy(enemyId);
            if (enemy == null) continue;
            var move = enemy.Stunned ? SimEngine.StunnedMoveId : null;
            if (enemy.NextMoveId != move) state.MutableEnemy(enemyId)!.NextMoveId = move;
        }
        TakesTheRolledFlag(states, enemyId, anyMove);
    }

    /// <summary>
    /// Whether a rolled next move can transition away (MoveState.CanTransitionAway, decision #836): it isn't made yet, so false for one it must make once
    /// first (MoveNodeMove.MustPerformOnce: Reattach after a Decimillipede segment's Dead move), true for any other; a random pick's moves agreeing, else
    /// not known; a move the graph doesn't hold, not known.
    /// </summary>
    internal static bool? RolledCanTransitionAway(MoveGraph graph, IReadOnlyList<(string Move, double Chance)> next)
    {
        bool? agreed = null;
        foreach (var (move, _) in next)
        {
            var node = graph.Nodes.GetValueOrDefault(move) as MoveNodeMove;
            if (node == null) return null;
            var each = !node.MustPerformOnce;
            if (agreed != null && agreed != each) return null;
            agreed = each;
        }
        return agreed;
    }

    /// <summary>
    /// An enemy's next move's flag as its roll leaves it, in every branch (decision #836): a stunned one's STUNNED move keeps its own (false until made:
    /// SimEngine.Stun), which the roll doesn't replace.
    /// </summary>
    private static void TakesTheRolledFlag(List<SimState> states, int enemyId, bool? canTransitionAway)
    {
        foreach (var state in states)
            if (state.Enemy(enemyId) is { Stunned: false } enemy && enemy.CanTransitionAway != canTransitionAway)
                state.MutableEnemy(enemyId)!.CanTransitionAway = canTransitionAway;
    }

    /// <summary>An enemy's next move in every branch (SimEnemy.NextMoveId: decision #411); null: not known.</summary>
    private static void NextMoveIs(List<SimState> states, int enemyId, string? move)
    {
        foreach (var state in states) if (state.Enemy(enemyId) is { } enemy && enemy.NextMoveId != move) state.MutableEnemy(enemyId)!.NextMoveId = move;
    }

    /// <summary>
    /// The enemies' turn in a projection: each living enemy's forecast move (<paramref name="choices"/>; null: the intents on screen), their moves,
    /// each move's hits as they landed (<paramref name="row"/>; a stun is spent at its stunned move: StunSpent), their turn's end, and what their
    /// turn leaves for yours (TheirTurnIsOver). <paramref name="rolled"/>: whether the projection rolls an enemy's moves (GiveMoves).
    /// </summary>
    private static void TheirTurn(BranchSet branches, IReadOnlyList<ProjectedChoice>? choices, Dictionary<int, Dictionary<string, ProjectedHits>>? row, Func<int, bool> rolled)
    {
        if (choices != null) GiveMoves(branches, choices, rolled);
        PickTheirSpawns(branches);
        EnemyTurn(branches);
        if (choices != null && row != null) Landed(branches.States, choices, row);
        Fighting(branches, () => EnemyTurnEnd(branches));
        branches.Do(TheirTurnIsOver);
    }

    /// <summary>
    /// One phase of a projection, ending on what every outcome shares (decision #308): branches left apart by a roll in what the projection follows
    /// become one (Certain), each followed number as every branch has it, or as it was before the phase where they differ. An enemy whose hits on
    /// you a roll changed there (its damage math or its stun differing between the branches) counts only what's certain from here, with why.
    /// <paramref name="hitFields"/>: the enemies' own fields a projected move's hits read (HitFields). What the branches disagree on that a move rule can
    /// ask is kept in <paramref name="doubts"/> (decision #643) before they become one.
    /// </summary>
    private static void Certainly(BranchSet branches, Dictionary<int, string> uncertain, IReadOnlySet<string> hitFields, RollDoubts doubts, Action phase)
    {
        if (branches.States.Count != 1) { phase(); return; }
        var before = branches.States[0].Clone();
        WhetherPresent(branches);
        phase();
        if (branches.States.Count <= 1) return;
        foreach (var enemy in branches.States[0].Enemies)
        {
            if (uncertain.ContainsKey(enemy.Id)) continue;
            if (RollChangesItsHits(branches.States, enemy.Id, hitFields)) uncertain[enemy.Id] = $"a roll changes what {enemy.Name}'s hits count: only what's certain counts";
        }
        doubts.Note(branches.States);
        branches.States = new List<SimState> { Certain(before, branches.States) };
    }

    /// <summary>
    /// What a roll left apart in a projection that an enemy's move rules can ask (decision #643; #541: a random hit as your turn ended took a Slumbering
    /// Beetle's stack in some branches only, so it woke in those): each enemy's own powers and fields the branches disagreed on, its HP, and whether they
    /// disagreed on who's alive. Certain puts each back as it was before the phase, which a later roll would read as certain: a condition or a weight that
    /// asks one is known neither way, so that enemy's forecast ends before the roll (Projection.UnknownRolls). Kept for the rest of the projection: the
    /// one state it goes on with holds the value as it was. A creature there in some branches only is the projection's chance of it (decision #601), not this.
    /// </summary>
    private sealed class RollDoubts
    {
        private readonly Dictionary<int, HashSet<PowerId>> _powers = new();
        private readonly Dictionary<int, HashSet<string>> _fields = new();
        private readonly HashSet<int> _hp = new();
        private bool _whoIsAlive;

        /// <summary>Anything noted: a roll asks none of it otherwise.</summary>
        public bool Any => _whoIsAlive || _powers.Count > 0 || _fields.Count > 0 || _hp.Count > 0;

        /// <summary>What the branches a phase left disagree on, each enemy against the first branch's, before Certain makes them one.</summary>
        public void Note(List<SimState> states)
        {
            foreach (var enemy in states[0].Enemies)
                for (var i = 1; i < states.Count; i++)
                {
                    var other = states[i].Enemy(enemy.Id);
                    if (other == null) continue;
                    if (other.Alive != enemy.Alive) _whoIsAlive = true;
                    if (other.Hp != enemy.Hp) _hp.Add(enemy.Id);
                    NoteApart(_powers, enemy.Id, enemy.Powers, other.Powers);
                    NoteApart(_fields, enemy.Id, enemy.Fields, other.Fields);
                }
        }

        private static void NoteApart<TName>(Dictionary<int, HashSet<TName>> apart, int enemyId, NamedSet<TName> one, NamedSet<TName> other) where TName : IEquatable<TName>
        {
            if (ReferenceEquals(one, other)) return;
            foreach (var entry in one.Items)
                if (other[entry.Name] != entry.Amount || other.DataOf(entry.Name) != entry.Data || !other.Has(entry.Name)) Add(apart, enemyId, entry.Name);
            foreach (var entry in other.Items)
                if (!one.Has(entry.Name)) Add(apart, enemyId, entry.Name);
        }

        private static void Add<TName>(Dictionary<int, HashSet<TName>> apart, int enemyId, TName name)
        {
            if (!apart.TryGetValue(enemyId, out var names)) apart[enemyId] = names = new HashSet<TName>();
            names.Add(name);
        }

        /// <summary>The condition, asked as the enemy <paramref name="enemyId"/>'s move rules ask it, reads something a roll left apart.</summary>
        public bool Asks(SimCondition condition, int enemyId) => condition switch
        {
            CountCondition { Counted: SimCounted.MonsterPower, Power: { } power } => _powers.TryGetValue(enemyId, out var powers) && powers.Contains(power),
            CountCondition { Counted: SimCounted.MonsterHp } => _hp.Contains(enemyId),
            CountCondition { Counted: SimCounted.MonsterAlive } => _whoIsAlive,
            CountCondition { Counted: SimCounted.MonsterState or SimCounted.MonsterCounter, Field: { } field } => _fields.TryGetValue(enemyId, out var fields) && fields.Contains(field),
            // Its side's living creatures: who's alive, and where it counts only those holding a power, who holds it.
            CountCondition { Counted: SimCounted.MonsterSideAlive } count => _whoIsAlive || count.Power is { } held && _powers.Values.Any(powers => powers.Contains(held)),
            CountCondition { Counted: SimCounted.FreeSlots } => _whoIsAlive,
            NotCondition not => Asks(not.Inner, enemyId),
            AllCondition all => all.Parts.Any(part => Asks(part, enemyId)),
            AnyCondition any => any.Parts.Any(part => Asks(part, enemyId)),
            _ => false,
        };
    }

    /// <summary>
    /// The branches that made the auto-plays that happened as the turn ended (decision #588), their weights scaled back to the whole; their picks no
    /// longer kept apart after it. None made them (another source, a pick the simulator gave no branch): every branch goes on unknown, with why; a
    /// pick that changed your hand before the last of them (AutoPlaysHeld.LostTrack, the forecast check's own skip) leaves what came after it unknown too.
    /// </summary>
    private static void HoldTo(BranchSet branches, AutoPlaysHeld held)
    {
        var kept = new List<SimState>();
        var total = 0.0;
        var keptWeight = 0.0;
        foreach (var branch in branches.States)
        {
            total += branch.Weight;
            if (!held.Holds(branch)) continue;
            kept.Add(branch);
            keptWeight += branch.Weight;
        }
        if (kept.Count == 0)
        {
            foreach (var branch in branches.States) branch.Unmodelled ??= "an auto-play as your turn ended that no branch made";
            kept = branches.States;
        }
        else
        {
            foreach (var branch in kept)
            {
                branch.Weight *= total / keptWeight;
                if (held.LostTrack(branch)) branch.Unmodelled ??= "an auto-play as your turn ended that changed your hand";
            }
        }
        foreach (var branch in kept) branch.KeepsAutoPlaysApart = false;
        branches.States = kept;
    }

    /// <summary>
    /// The branches don't agree on an enemy's damage math on you (a probe of its hits), its stun, or what can change that math later: a power of its own
    /// (decision #604: a Ritual a roll gave some branches gives Strength only as its turn ends, after the probe; LaterMathPower), one of yours in that
    /// math (decision #608: Vulnerable a roll left on you for more turns in some branches), or a field of its own a projected move's hits read
    /// (<paramref name="hitFields"/>): a roll changed its hits.
    /// </summary>
    private static bool RollChangesItsHits(List<SimState> states, int enemyId, IReadOnlySet<string> hitFields)
    {
        int[]? agreed = null;
        SimState? firstState = null;
        SimEnemy? first = null;
        foreach (var state in states)
        {
            var enemy = state.Enemy(enemyId);
            if (enemy == null) return true;
            var probe = new[] { HitOnYou(state, enemyId, ProbeHit), HitOnYou(state, enemyId, ProbeHitTwo), enemy.Stunned ? 1 : 0, enemy.NextAfterStun?.GetHashCode() ?? 0 };
            if (agreed == null) (agreed, firstState, first) = (probe, state, enemy);
            else if (!agreed.SequenceEqual(probe) || LaterMathDiffers(first!, enemy) || HitFieldsDiffer(first!, enemy, hitFields)
                || YourLaterMathDiffers(firstState!, state, enemyId)) return true;
        }
        return false;
    }

    /// <summary>
    /// The enemies' own fields a projected move's hits read (decision #608): a hit's base (IntentHit.BaseFrom, decision #337) and a hit count
    /// (ProjectedMove.HitsFrom, decision #418), of every move the projection can give (its turns, its rules, the rules of those that join). Their keys
    /// name the monster's class, so one set serves every enemy. What a field says about its next pick (Fabricator's last bot) isn't one.
    /// </summary>
    private static HashSet<string> HitFields(IReadOnlyList<IReadOnlyList<ProjectedChoice>> turns, IReadOnlyDictionary<int, ProjectedRules>? rules,
        IReadOnlyDictionary<string, ProjectedRules>? joining)
    {
        var fields = new HashSet<string>(StringComparer.Ordinal);
        void Add(ProjectedMove move)
        {
            if (move.HitsFrom is { } count) fields.Add(count);
            if (move.Intent != null) foreach (var hit in move.Intent) if (hit.BaseFrom is { } from) fields.Add(from);
        }
        foreach (var turn in turns) foreach (var choice in turn) foreach (var (move, _) in choice.Options) Add(move);
        if (rules != null) foreach (var each in rules.Values) foreach (var move in each.Moves.Values) Add(move);
        if (joining != null) foreach (var each in joining.Values) foreach (var move in each.Moves.Values) Add(move);
        return fields;
    }

    /// <summary>Two branches' copies of an enemy differ in a field of its own a projected move's hits read, which Certain would put back as it was.</summary>
    private static bool HitFieldsDiffer(SimEnemy one, SimEnemy other, IReadOnlySet<string> hitFields)
    {
        if (ReferenceEquals(one.Fields, other.Fields) || hitFields.Count == 0) return false;
        foreach (var field in hitFields)
            if (one.Fields.Has(field) != other.Fields.Has(field) || one.Fields[field] != other.Fields[field]) return true;
        return false;
    }

    /// <summary>
    /// Two branches differ in a power of yours the simulator acts on as turns go by (LaterMathPower: Vulnerable wearing off) that is in the enemy's damage
    /// math on you (its probe changes without it), by its amount or its own data, which Certain would put back as it was: its later hits differ where the
    /// probe now agrees (Vulnerable 1 against 2). One out of that math (Frail, Weak on you) changes none of its hits.
    /// </summary>
    private static bool YourLaterMathDiffers(SimState one, SimState other, int enemyId)
    {
        var mine = one.You.Powers;
        var theirs = other.You.Powers;
        if (ReferenceEquals(mine, theirs)) return false;
        foreach (var entry in mine.Items)
            if (LaterMathPower(entry.Name) && (theirs[entry.Name] != entry.Amount || theirs.DataOf(entry.Name) != entry.Data) && InItsMathOnYou(one, enemyId, entry.Name)) return true;
        foreach (var entry in theirs.Items)
            if (LaterMathPower(entry.Name) && !mine.Has(entry.Name) && InItsMathOnYou(other, enemyId, entry.Name)) return true;
        return false;
    }

    /// <summary>The power on you is in the enemy's damage math on you: the probe of its hits changes with it taken off (put back after).</summary>
    private static bool InItsMathOnYou(SimState state, int enemyId, PowerId power)
    {
        var with = (HitOnYou(state, enemyId, ProbeHit), HitOnYou(state, enemyId, ProbeHitTwo));
        var you = state.You;
        var kept = you.Powers;
        you.Powers = kept.Without(power);
        try
        {
            return (HitOnYou(state, enemyId, ProbeHit), HitOnYou(state, enemyId, ProbeHitTwo)) != with;
        }
        finally
        {
            you.Powers = kept;
        }
    }

    /// <summary>
    /// Two branches' copies of an enemy differ in a power of its own that can change its damage math on a later turn (LaterMathPower: its amount or its
    /// own data), which Certain would put back as it was. Its fields aren't compared: most say what it picks next (Fabricator's last bot), not its hits.
    /// </summary>
    private static bool LaterMathDiffers(SimEnemy one, SimEnemy other)
    {
        if (ReferenceEquals(one.Powers, other.Powers)) return false;
        foreach (var entry in one.Powers.Items)
            if (LaterMathPower(entry.Name) && (other.Powers[entry.Name] != entry.Amount || other.Powers.DataOf(entry.Name) != entry.Data)) return true;
        foreach (var entry in other.Powers.Items)
            if (LaterMathPower(entry.Name) && !one.Powers.Has(entry.Name)) return true;
        return false;
    }

    /// <summary>
    /// A power the simulator acts on as turns go by (a model on its hooks: Ritual's Strength at its turn's end, Weak wearing off): one that can change a
    /// later hit of its holder's. A power held as data alone changes none (one another class's code checks for that changes the math, Debilitate's, does so
    /// at once, which the probe sees).
    /// </summary>
    private static bool LaterMathPower(PowerId power) => SimModels.Has(power.Name);

    /// <summary>Two hits that tell an added term from a multiplied one apart in a probe of the damage math.</summary>
    private static readonly IntentHit ProbeHit = new(Base: 10), ProbeHitTwo = new(Base: 17);

    /// <summary>
    /// What every branch shares (decision #308: the projection counts only what's certain): one state, its weight theirs together, each creature's
    /// powers, relics and what they keep, and each enemy's stun and HP (followed in the first enemy turn only: decision #571), entry by entry as every
    /// branch has it, or as it was before (<paramref name="before"/>) where they differ; each enemy's HP loss not followed the most any branch lost that the
    /// one state doesn't hold (decision #848). What isn't followed is the first branch's. An unknown in any branch stays.
    /// </summary>
    internal static SimState Certain(SimState before, List<SimState> states)
    {
        var result = states[0];
        // Each branch's weight as the phase left it, read before the first's becomes the whole (a creature's candidates take their shares from them).
        var weights = states.Select(state => state.Weight).ToList();
        result.Weight = weights.Sum();
        result.Unmodelled ??= states.Select(state => state.Unmodelled).FirstOrDefault(why => why != null);
        foreach (var id in result.PlayerIds)
            if (states.Any(state => state.Player(id)?.ExtraTurnFrom != result.Player(id)?.ExtraTurnFrom)) result.Unmodelled ??= "a roll decides whether an extra turn comes before the enemies act";
        result.UnmodelledAtTheirTurnEnd ??= states.Select(state => state.UnmodelledAtTheirTurnEnd).FirstOrDefault(why => why != null);
        // A death the projection follows (decision #909) that comes later in some outcomes: when it came isn't known, so none is followed (TheirDeathsCame).
        if (result.DiesForCertain is { } dying)
            foreach (var id in dying)
                if (states.Any(state => state.Enemy(id)?.Alive != result.Enemy(id)?.Alive)) result.Unmodelled ??= "a death that comes at another point in some outcomes";
        // A creature another branch has and the first doesn't: each branch's as it has it or not, then put in the first's place (decision #601).
        var lacking = LackedByTheFirst(states);
        if (lacking != null) foreach (var (id, inEach) in lacking) AddInIdOrder(result, inEach.First(other => other != null)!.Clone());
        for (var i = 0; i < result.Enemies.Count; i++)
        {
            var enemy = result.Enemies[i];
            var others = lacking != null && lacking.TryGetValue(enemy.Id, out var inEach) ? inEach : states.Select(state => state.Enemy(enemy.Id)).ToList();
            var was = before.Enemy(enemy.Id);
            // A creature missing from some (decision #601): one that joined in some branches only (Fabricate's two bots against Fabricating Strike's one),
            // or one already there by a chance, is one creature there with the chance of the branches that have it, whose class is a roll among theirs.
            if (others.Any(other => other == null))
            {
                if (PresentInSome(result, i, was, others, weights) is { } why) result.Unmodelled ??= why;
                continue;
            }
            // Another monster in some (decision #379: Fabricator's random bot): one creature whose class is a roll, what they share (decision #598).
            if (others.Any(other => other!.Monster != enemy.Monster))
            {
                var present = others.Select(other => other!).ToList();
                if (ClassNotShared(present) is { } why) result.Unmodelled ??= why;
                else ClassRolledIn(result, i, was, present, weights);
                continue;
            }
            var powers = CertainSet(was?.Powers ?? PowerSet.Empty, others.Select(other => other!.Powers));
            var fields = CertainSet(was?.Fields ?? NamedCounts.Empty, others.Select(other => other!.Fields));
            var stun = (enemy.Stunned, enemy.NextAfterStun, enemy.StunnedMove);
            if (others.Any(other => other!.Stunned != enemy.Stunned || other.NextAfterStun != enemy.NextAfterStun || other.StunnedMove != enemy.StunnedMove))
                stun = (was?.Stunned ?? false, was?.NextAfterStun, was?.StunnedMove);
            // Its HP where it's followed (decision #571) as every branch has it, or as it was.
            var hp = others.All(other => other!.Hp == enemy.Hp) ? enemy.Hp : was?.Hp ?? enemy.Hp;
            // What a branch lost that the one state doesn't hold (decision #848): its own losses not followed, and what its HP lacks of the HP kept.
            var notFollowed = 0;
            foreach (var other in others) notFollowed = (int)Math.Max(notFollowed, Math.Clamp((long)other!.HpLossNotFollowed + hp - other.Hp, 0L, int.MaxValue));
            // Off the moves the forecast gave it (decision #827) as every branch has it, or as it was: a stun only some made is none, as above.
            var off = others.All(other => other!.OffItsForecast == enemy.OffItsForecast) ? enemy.OffItsForecast : was?.OffItsForecast ?? false;
            // Changed only where something differs, so an enemy the branches share isn't copied for nothing (decision #545).
            if (ReferenceEquals(powers, enemy.Powers) && ReferenceEquals(fields, enemy.Fields) && stun == (enemy.Stunned, enemy.NextAfterStun, enemy.StunnedMove) && hp == enemy.Hp
                && off == enemy.OffItsForecast && notFollowed == enemy.HpLossNotFollowed) continue;
            enemy = result.MutableEnemyAt(i);
            enemy.Hp = hp;
            enemy.HpLossNotFollowed = notFollowed;
            enemy.OffItsForecast = off;
            (enemy.Powers, enemy.Fields) = (powers, fields);
            (enemy.Stunned, enemy.NextAfterStun, enemy.StunnedMove) = stun;
        }
        foreach (var id in result.PlayerIds)
        {
            var was = before.Player(id);
            var others = states.Select(state => state.Player(id)!).ToList();
            var powers = CertainSet(was?.Powers ?? PowerSet.Empty, others.Select(other => other.Powers));
            var relics = CertainSet(was?.Relics ?? RelicSet.Empty, others.Select(other => other.Relics));
            var fields = CertainSet(was?.Fields ?? NamedCounts.Empty, others.Select(other => other.Fields));
            var player = result.Player(id)!;
            var lastPlays = SharedLastPlays(player.LastPlays, others.Select(other => other.LastPlays));
            var apart = player.OrbsOrArrowsApart || lastPlays != null && OrbsOrArrowsApart(states, id);
            // Their pets as they were, where a roll left them apart (decision #936).
            if (was != null && others.Any(other => other.OstyHp != player.OstyHp || other.WuppyHp != player.WuppyHp || !other.OstyPowers.Items.SequenceEqual(player.OstyPowers.Items)))
            {
                var kept = result.MutablePlayer(id);
                (kept.OstyHp, kept.OstyMaxHp, kept.OstyShields, kept.OstyPowers, kept.WuppyHp, kept.WuppyPowers) = (was.OstyHp, was.OstyMaxHp, was.OstyShields, was.OstyPowers, was.WuppyHp, was.WuppyPowers);
                player = result.Player(id)!;
            }
            if (ReferenceEquals(powers, player.Powers) && ReferenceEquals(relics, player.Relics) && ReferenceEquals(fields, player.Fields) && ReferenceEquals(lastPlays, player.LastPlays)
                && apart == player.OrbsOrArrowsApart) continue;
            var mutable = result.MutablePlayer(id);
            mutable.OrbsOrArrowsApart = apart;
            (mutable.Powers, mutable.Relics, mutable.Fields, mutable.LastPlays) = (powers, relics, fields, lastPlays);
        }
        return result;
    }

    /// <summary>
    /// The creatures some branch has that the first doesn't, by id, each branch's (null where it hasn't it), in the order they're first met; null for none.
    /// </summary>
    private static Dictionary<int, List<SimEnemy?>>? LackedByTheFirst(List<SimState> states)
    {
        Dictionary<int, List<SimEnemy?>>? lacking = null;
        for (var i = 1; i < states.Count; i++)
            foreach (var enemy in states[i].Enemies)
            {
                if (states[0].Enemy(enemy.Id) != null || lacking?.ContainsKey(enemy.Id) == true) continue;
                lacking ??= new Dictionary<int, List<SimEnemy?>>();
                lacking[enemy.Id] = states.Select(state => state.Enemy(enemy.Id)).ToList();
            }
        return lacking;
    }

    /// <summary>A creature put in a state's enemies before the first with a greater id: where it would stand had it joined there.</summary>
    private static void AddInIdOrder(SimState state, SimEnemy enemy)
    {
        var at = state.Enemies.FindIndex(other => other.Id > enemy.Id);
        if (at < 0) at = state.Enemies.Count;
        state.Enemies.Insert(at, enemy);
        ListenerStamps.Changed();
    }

    /// <summary>The most creatures there by a chance a projection runs a phase with and without (decision #601): each doubles the phase's branches.</summary>
    private const int MostPresentByAChance = 3;

    /// <summary>
    /// The creature at <paramref name="index"/> of <paramref name="result"/>, which some branches have and others don't (<paramref name="others"/>, each
    /// branch's, null where it hasn't it), as one there with the chance of the branches that have it (decision #601: SimEnemy.PresentChance), whose class
    /// is a roll among theirs (ClassRolledIn, its candidates' chances each given it's there); null when it is, else why it can't be: one in the fight
    /// in every branch before the phase that some left (no step takes a creature out of the fight), or creatures that can't be one (ClassNotShared).
    /// </summary>
    private static string? PresentInSome(SimState result, int index, SimEnemy? was, List<SimEnemy?> others, List<double> weights)
    {
        if (was is { PresentChance: >= 1 }) return "a roll decides which enemies are in the fight";
        var present = new List<SimEnemy>();
        var theirs = new List<double>();
        for (var i = 0; i < others.Count; i++)
        {
            var other = others[i];
            if (other == null) continue;
            present.Add(other);
            theirs.Add(weights[i]);
        }
        if (ClassNotShared(present) is { } why) return why;
        ClassRolledIn(result, index, was, present, theirs);
        var total = weights.Sum();
        result.MutableEnemyAt(index).PresentChance = total > 0 ? theirs.Sum() / total : (double)present.Count / others.Count;
        return null;
    }

    /// <summary>
    /// A projection's phase starts from one state (Certainly): each creature there only by a chance (decision #601: SimEnemy.PresentChance) makes it two
    /// branches, one with the creature (its weight times the chance) and one without it (the rest), so the phase works out what it does and what reads it
    /// (a count of the fight's creatures, a random target, a loop over every enemy) both ways, and ends on what they share (Certain), the creature again
    /// there by the chance of the branches that have it. The one without it keeps its id taken (SimState.EnemyIdsFrom). Past
    /// <see cref="MostPresentByAChance"/> of them, the state is unknown, with why.
    /// </summary>
    private static void WhetherPresent(BranchSet branches)
    {
        var state = branches.States[0];
        List<int>? maybe = null;
        foreach (var enemy in state.Enemies) if (enemy.PresentChance < 1) (maybe ??= new List<int>()).Add(enemy.Id);
        if (maybe == null) return;
        if (maybe.Count > MostPresentByAChance)
        {
            state.Unmodelled ??= $"a roll decides whether {maybe.Count} creatures are in the fight";
            return;
        }
        var states = new List<SimState> { state };
        foreach (var id in maybe)
        {
            var next = new List<SimState>(states.Count * 2);
            foreach (var each in states)
            {
                var chance = each.Enemy(id)!.PresentChance;
                // Without it first, from the state as it is; then with it, the last option (SimState.Branch).
                var without = each.Branch(last: false);
                without.Weight *= 1 - chance;
                var place = without.Enemies.FindIndex(enemy => enemy.Id == id);
                if (without.Enemies[place].Shared) without.Enemies[place].Released();
                without.Enemies.RemoveAt(place);
                ListenerStamps.Changed();
                without.EnemyIdsFrom = Math.Max(without.EnemyIdsFrom, id + 1);
                var with = each.Branch(last: true);
                with.Weight *= chance;
                with.MutableEnemy(id)!.PresentChance = 1;
                next.Add(with);
                next.Add(without);
            }
            states = next;
        }
        branches.States = states;
    }

    /// <summary>
    /// Why the branches' creatures of the same id, each another monster, can't be one whose class is a roll (decision #598), or null when they can: a
    /// monster whose own code acts in the fight (a model of its hooks, or hooks not read), or creatures that differ in more than what's shared of them
    /// (their powers, fields, stun, next move and HP): where they stand, whether they live, what their death adds or does.
    /// </summary>
    private static string? ClassNotShared(List<SimEnemy> others)
    {
        var first = others[0];
        var names = string.Join(" or ", others.Select(other => other.Name).Distinct());
        foreach (var monster in others.Select(other => other.Monster).Distinct())
            if (SimModels.Monster(monster) != null || SimModels.MonsterUnreadReason(monster) != null)
                return $"a roll decides which monster joined ({names}), and its own code acts in the fight";
        foreach (var other in others)
            if (other.Alive != first.Alive || other.InSlot != first.InSlot || other.Hittable != first.Hittable || other.Escaped != first.Escaped || other.KeptDead != first.KeptDead
                || other.AddedBy != first.AddedBy || other.DeathSetsOffFatal != first.DeathSetsOffFatal || other.Spawns != null || other.Rules != null || other.SetMoves != null)
                return $"a roll decides which monster joined ({names}), and they differ in more than their powers";
        return null;
    }

    /// <summary>
    /// The creature at <paramref name="index"/> of <paramref name="result"/> as one whose class is a roll (decision #598, SimEnemy.ClassRolled): of no
    /// monster, named as each branch names it, with the powers and fields every branch's has alike (each as it was before the phase, <paramref name="was"/>,
    /// where they differ), its stun and next move where they agree, its HP a roll where theirs differ or any is one. The monsters it may be, each with its
    /// share of <paramref name="weights"/> (each branch's, in the order of <paramref name="others"/>; one already of a rolled class its own candidates'
    /// shares of it), are its candidates (SimEnemy.ClassCandidates, decision #599): the projection makes its moves from theirs.
    /// </summary>
    private static void ClassRolledIn(SimState result, int index, SimEnemy? was, List<SimEnemy> others, List<double> weights)
    {
        // Everything read before the copy is made: the first of them is the result's own creature, which the copy takes the place of.
        var first = others[0];
        var name = string.Join(" or ", others.Select(other => other.Name).Distinct());
        var total = weights.Sum();
        var candidates = new List<(string Monster, double Chance)>();
        void Add(string monster, double share)
        {
            var at = candidates.FindIndex(candidate => candidate.Monster == monster);
            if (at < 0) candidates.Add((monster, share));
            else candidates[at] = (monster, candidates[at].Chance + share);
        }
        for (var i = 0; i < others.Count; i++)
        {
            var share = total > 0 ? weights[i] / total : 1.0 / others.Count;
            if (others[i].ClassCandidates is { } theirs) foreach (var (monster, chance) in theirs) Add(monster, share * chance);
            else Add(others[i].Monster, share);
        }
        var powers = CertainSet(was?.Powers ?? PowerSet.Empty, others.Select(other => other.Powers));
        var fields = CertainSet(was?.Fields ?? NamedCounts.Empty, others.Select(other => other.Fields));
        var stunAgreed = others.All(other => other.Stunned == first.Stunned && other.NextAfterStun == first.NextAfterStun && other.StunnedMove == first.StunnedMove);
        var nextAgreed = others.All(other => other.NextMoveId == first.NextMoveId);
        var hpRolled = others.Any(other => other.HpRolled || other.Hp != first.Hp || other.MaxHp != first.MaxHp);
        var leastHp = others.Min(other => other.Hp);
        var enemy = result.MutableEnemyAt(index);
        (enemy.Monster, enemy.ClassRolled, enemy.Name, enemy.Powers, enemy.Fields) = ("", true, name, powers, fields);
        enemy.ClassCandidates = candidates;
        if (!stunAgreed) (enemy.Stunned, enemy.NextAfterStun, enemy.StunnedMove) = (was?.Stunned ?? false, was?.NextAfterStun, was?.StunnedMove);
        if (!nextAgreed) enemy.NextMoveId = null;
        // The least of theirs, as any rolled HP is held (SimEnemy.HpRolled).
        if (hpRolled) (enemy.HpRolled, enemy.Hp) = (true, leastHp);
    }

    /// <summary>
    /// The entries every set has alike, in the order they first come; where they differ (in amount, data or being there at all), the entry as it
    /// was before (<paramref name="was"/>), or none when it wasn't there. The first set itself when they're all alike.
    /// </summary>
    private static NamedSet<TName> CertainSet<TName>(NamedSet<TName> was, IEnumerable<NamedSet<TName>> sets) where TName : IEquatable<TName>
    {
        var all = sets.ToList();
        var first = all[0];
        if (all.All(set => ReferenceEquals(set, first) || set.Items.SequenceEqual(first.Items))) return first;
        var result = NamedSet<TName>.Empty;
        foreach (var name in all.SelectMany(set => set.Items.Select(entry => entry.Name)).Distinct())
        {
            var alike = all.All(set => set.Has(name) == first.Has(name) && set[name] == first[name] && set.DataOf(name) == first.DataOf(name));
            var source = alike ? first : was;
            if (source.Has(name)) result = result.With(name, source[name], source.DataOf(name));
        }
        return result;
    }

    /// <summary>
    /// A stunned enemy makes its stunned move in a projected run (CreatureCmd.Stun's STUNNED move, MustPerformOnceBeforeTransitioning): its stun is
    /// spent there, and its named move (SimEnemy.NextAfterStun) is where its next roll starts (decision #647). A stun it gains after its move this turn
    /// (its own move's, Bowlbug Rock's Headbutt; your Thorns taking it past Shriek's threshold) stays: the game's STUNNED move can't transition away
    /// before it's made (MonsterMoveStateMachine.FindNextMoveState), so it's its next turn's move. Only a projection spends it here; Run's outcome
    /// keeps the stun it ends with, marked made (SimEnemy.StunMade, decision #651), so a stun gained after it is told apart as its next move.
    /// </summary>
    private static void StunSpent(SimState state, int enemyId)
    {
        // Made, the STUNNED move can transition away (MoveState.PerformMove), so a stun from here on takes (decision #829).
        if (!state.Forecasting)
        {
            if (state.Enemy(enemyId) is { StunMade: false } or { CanTransitionAway: not true })
            {
                var made = state.MutableEnemy(enemyId)!;
                (made.StunMade, made.CanTransitionAway) = (true, true);
            }
            return;
        }
        var enemy = state.MutableEnemy(enemyId)!;
        (enemy.Stunned, enemy.StunnedMove, enemy.MoveIsStunned, enemy.CanTransitionAway) = (false, null, false, true);
        // A stun it gained in the projection (SimEngine.Stun), not the one it held as the projection started: its given moves no longer follow (decision #827).
        if (enemy.StunnedThisTurn) enemy.OffItsForecast = true;
    }

    /// <summary>A stunned move of its own (MoveStunAction.StunnedAs) run as a stun's: nothing here, its code given where its turn is rolled (decision #647).</summary>
    private static readonly Func<SimState, int, IEnumerable<SimState>> NoStunnedCode = (state, _) => new[] { state };

    /// <summary>
    /// The enemies' turn is over in a projected run: the block they have now stays on them through your turn (the game clears it as their next turn
    /// starts, which EnemyTurn does), so nothing of your turn's is put back (Run's TurnEndBlockBack is for the outcome); each move's projection is cleared.
    /// </summary>
    private static void TheirTurnIsOver(SimState state)
    {
        for (var i = 0; i < state.Enemies.Count; i++)
        {
            if (state.Enemies[i] is { TurnEndBlock: -1, TurnEndBlockBroken: false, ProjectedMove: null, MoveUnknown: null, MoveNotForecast: false, LandedOnYou: null, LandedUnknown: false, KeptDead: false })
                continue; // nothing to copy it for (decision #545)
            var enemy = state.MutableEnemyAt(i);
            (enemy.TurnEndBlock, enemy.TurnEndBlockBroken) = (-1, false);
            (enemy.ProjectedMove, enemy.MoveUnknown, enemy.MoveNotForecast, enemy.LandedOnYou, enemy.LandedUnknown) = (null, null, false, null, false);
            // A dead one kept in the fight made its move read from the board (decision #431); it has no forecast for the later turns, so it makes none there.
            enemy.KeptDead = false;
        }
    }

    /// <summary>Each hit of a move on you as its intent reads on <paramref name="state"/> (what the game shows as your turn starts).</summary>
    private static IReadOnlyList<int> HitsOnYou(SimState state, int enemyId, ProjectedMove move) =>
        ((state.Enemy(enemyId) is { } enemy ? HitsOf(enemy, move) : move.Intent) ?? (IReadOnlyList<IntentHit>)Array.Empty<IntentHit>()).Select(hit => HitOnYou(state, enemyId, hit)).ToList();

    /// <summary>One hit of a move on you through the damage math now (a Move from the enemy: its Strength and Weak, your Vulnerable...), as IntentDamage.</summary>
    private static int HitOnYou(SimState state, int enemyId, IntentHit hit) =>
        CalcDamage(state, BaseOf(state.Enemy(enemyId), hit), new DamageCtx(enemyId, Who.You, SimProps.Move, Card: null, Play: null), hit.TermsOn(Who.You));

    /// <summary>
    /// Each living enemy's move this projected turn: its one move, or a branch for each move of a random pick with its chance as the branch's share;
    /// one with no move given makes none the projection counts (SimEnemy.MoveNotForecast: what it would do isn't certain). One whose moves are given
    /// (<paramref name="rolled"/> says no) and that made the stunned move of a stun it gained in the projection (SimEnemy.OffItsForecast) makes a move
    /// that isn't known (decision #827): the forecast's walk went on from the move on screen, the game's from the stun's follow-up.
    /// </summary>
    private static void GiveMoves(BranchSet branches, IReadOnlyList<ProjectedChoice> choices, Func<int, bool> rolled)
    {
        branches.Do(state =>
        {
            for (var i = 0; i < state.Enemies.Count; i++)
            {
                var enemy = state.Enemies[i];
                if (!enemy.Alive || enemy.Stunned) continue; // a stun since the roll takes its move: it makes its stunned move
                var choice = choices.FirstOrDefault(each => each.EnemyId == enemy.Id);
                if (choice != null && OffItsGivenMove(enemy, rolled))
                {
                    var off = state.MutableEnemyAt(i);
                    (off.ProjectedMove, off.MoveUnknown, off.MoveNotForecast) = (null, OffItsGivenMoves(off.Name), false);
                }
                else if (choice is { Options.Count: 1 }) Give(state.MutableEnemyAt(i), choice.Options[0].Move);
                else if (choice == null) state.MutableEnemyAt(i).MoveNotForecast = true;
            }
        });
        foreach (var choice in choices)
        {
            if (choice.Options.Count < 2) continue;
            branches.Each(state =>
            {
                var enemy = state.Enemy(choice.EnemyId);
                if (enemy is not { Alive: true, Stunned: false } || OffItsGivenMove(enemy, rolled)) return new[] { state };
                var options = choice.Options;
                var outcomes = new SimState[options.Count];
                for (var i = 0; i < options.Count; i++)
                {
                    // The last option is the branch it rolls from (decision #502: a copy fewer, as every roll's; each copy is made from it before it changes).
                    var branch = state.Branch(last: i == options.Count - 1);
                    Give(branch.MutableEnemy(choice.EnemyId)!, options[i].Move);
                    branch.Weight *= options[i].Chance;
                    outcomes[i] = branch;
                }
                return outcomes;
            });
        }
    }

    /// <summary>An enemy whose moves are given (not <paramref name="rolled"/>) that a stun gained in the projection took off them (decision #827).</summary>
    private static bool OffItsGivenMove(SimEnemy enemy, Func<int, bool> rolled) => enemy.OffItsForecast && !rolled(enemy.Id);

    /// <summary>
    /// An enemy makes <paramref name="move"/> this projected turn: its hits, its code's steps (unknown when they aren't read and it isn't only attacks).
    /// <paramref name="enemy"/> is its state's to change (SimState.MutableEnemy).
    /// </summary>
    private static void Give(SimEnemy enemy, ProjectedMove move)
    {
        enemy.ProjectedMove = move.Id;
        enemy.MoveUnknown = move.Actions == null && !move.OnlyAttacks ? $"{enemy.Name}'s {move.Id} isn't read from its code" : null;
        enemy.MoveNotForecast = false;
        enemy.Intent = HitsOf(enemy, move);
        enemy.Hits = new List<int>(new int[enemy.Intent?.Count ?? 0]);
        enemy.TeammateHits = new();
        enemy.Move = OnCreature(move.Actions, enemy.Id);
        enemy.IntendsToAttack = move.Intent is { Count: > 0 };
        enemy.Stunned = false; // a stun takes one move: the forecast's moves come after it
        enemy.MoveIsStunned = false;
        (enemy.StunnedMove, enemy.NextAfterStun) = (null, null);
        enemy.MoveBlock = 0;
        (enemy.LandedOnYou, enemy.LandedUnknown) = (null, false);
    }

    /// <summary>
    /// A move read before its monster joined (decision #599: SimAdapter.MonsterRules) as the creature <paramref name="id"/> makes it: each step on itself
    /// (Who.Itself) on that creature. The same list where no step names it (a board creature's moves, read with its id).
    /// </summary>
    internal static IReadOnlyList<SimAction>? OnCreature(IReadOnlyList<SimAction>? actions, int id)
    {
        if (actions == null) return null;
        for (var i = 0; i < actions.Count; i++)
            if (NamesItself(actions[i])) return actions.Select(action => OnCreature(action, id)).ToList();
        return actions;
    }

    private static bool NamesItself(SimAction action) => action switch
    {
        MovePowerAction power => power.To.Contains(Who.Itself),
        MoveBlockAction block => block.To.Contains(Who.Itself),
        MoveHealAction heal => heal.To.Contains(Who.Itself),
        MoveSetHpAction set => set.To.Contains(Who.Itself),
        MoveKillAction kill => kill.To.Contains(Who.Itself),
        MoveEscapeAction escape => escape.To.Contains(Who.Itself),
        MoveRemovePowerAction removal => removal.To.Contains(Who.Itself),
        MoveRemovePowersAction removals => removals.To.Contains(Who.Itself),
        WhenAction conditional => conditional.Then.Any(NamesItself),
        _ => false,
    };

    private static SimAction OnCreature(SimAction action, int id)
    {
        IReadOnlyList<int> Swapped(IReadOnlyList<int> to) => to.Select(creature => creature == Who.Itself ? id : creature).ToList();
        return action switch
        {
            MovePowerAction power => power with { To = Swapped(power.To) },
            MoveBlockAction block => block with { To = Swapped(block.To) },
            MoveHealAction heal => heal with { To = Swapped(heal.To) },
            MoveSetHpAction set => set with { To = Swapped(set.To) },
            MoveKillAction kill => kill with { To = Swapped(kill.To) },
            MoveEscapeAction escape => escape with { To = Swapped(escape.To) },
            MoveRemovePowerAction removal => removal with { To = Swapped(removal.To) },
            MoveRemovePowersAction removals => removals with { To = Swapped(removals.To) },
            WhenAction conditional when NamesItself(conditional) => conditional with { Then = conditional.Then.Select(inner => OnCreature(inner, id)).ToList() },
            _ => action,
        };
    }

    /// <summary>
    /// A projected move's hits as its intent reads as your turn starts, or why they aren't known (decision #933: a rolled HP that Undying Sigil's test of the
    /// attacker splits). Only what this intent reads: the turn itself isn't unknown for it, and says so where the hit lands.
    /// </summary>
    private static ProjectedHits IntentReads(SimState state, int enemyId, ProjectedMove move, string? uncertain)
    {
        var hits = HitsOnYou(state, enemyId, move);
        var unknown = state.Unmodelled;
        state.Unmodelled = null;
        return unknown != null ? new ProjectedHits(Lands: null, AtYourTurnStart: null) { Unknown = unknown } : new ProjectedHits(Lands: null, hits) { Uncertain = uncertain };
    }

    /// <summary>
    /// A projected move's hits: as read, or, when its hit count adds a property of its own a move of its set since (ProjectedMove.HitsFrom, decision
    /// #418), that many more or fewer of the same hit (none below one, as AttackIntent's hits).
    /// </summary>
    private static List<IntentHit>? HitsOf(SimEnemy enemy, ProjectedMove move)
    {
        var read = move.Intent;
        var field = move.HitsFrom;
        if (read is not { Count: > 0 } || field == null || !enemy.Fields.Has(field)) return move.Intent?.ToList();
        var count = Math.Max(1, read.Count - move.HitsFieldAtRead + enemy.Fields[field]);
        return Enumerable.Repeat(read[0], count).ToList();
    }

    /// <summary>
    /// A creature of the branch other than <paramref name="but"/> (the one making the move: dead, it makes none) may have died by now through an HP loss the
    /// projection didn't follow (decision #848: SimEnemy.MayHaveDiedUnfollowed).
    /// </summary>
    private static bool MayHaveDiedUnfollowed(SimState branch, int but)
    {
        foreach (var other in branch.Enemies) if (other.Id != but && other.MayHaveDiedUnfollowed) return true;
        return false;
    }

    /// <summary>A projected move's hit on you, as it lands (EnemyTurn's Attack, before your block): kept on the enemy, with whether the branch was known then.</summary>
    private static void LandsOnYou(SimState state, int enemyId, int amount)
    {
        var enemy = state.MutableEnemy(enemyId)!;
        var landed = enemy.LandedOnYou ?? Array.Empty<int>();
        var more = new int[landed.Length + 1];
        landed.CopyTo(more, 0);
        more[^1] = amount;
        enemy.LandedOnYou = more;
        if (state.Unmodelled != null) enemy.LandedUnknown = true;
    }

    /// <summary>
    /// Each projected move's hits on you as they landed, where every branch that gave its enemy that move agrees; where a roll before them (another
    /// enemy's random pick) left them apart, only what's certain counts: its hits as its intent read when your turn started (ProjectedHits.Uncertain,
    /// decision #308). Unknown where what came before them isn't followed, or it made no move.
    /// </summary>
    private static void Landed(List<SimState> states, IReadOnlyList<ProjectedChoice> choices, Dictionary<int, Dictionary<string, ProjectedHits>> row)
    {
        foreach (var choice in choices)
        {
            if (!row.TryGetValue(choice.EnemyId, out var moves)) continue;
            foreach (var (move, _) in choice.Options)
            {
                if (!moves.TryGetValue(move.Id, out var hits) || hits.Unknown != null) continue;
                // Its hits as it makes them (HitsOf: a count a move of its own changed since it was read).
                var count = states.Select(branch => branch.Enemy(choice.EnemyId)).FirstOrDefault(enemy => enemy?.ProjectedMove == move.Id)?.Intent?.Count ?? move.Intent?.Count ?? 0;
                int[]? agreed = null;
                string? unknown = null, uncertain = null;
                var made = false;
                int? added = null;
                var addedKnown = true;
                foreach (var branch in states)
                {
                    var enemy = branch.Enemy(choice.EnemyId);
                    if (enemy == null) continue;
                    // Given no move, its move not known (decision #827: off the moves the forecast gave it).
                    if (enemy is { ProjectedMove: null, MoveUnknown: { } why })
                    {
                        unknown ??= why;
                        continue;
                    }
                    if (enemy.ProjectedMove != move.Id) continue;
                    made = true;
                    // The creatures it added: those that joined during the turn (after the ones acting in it) with it as the one that added them, while it lives.
                    // Not known where another creature may have died by then through an HP loss the projection didn't follow (decision #848): its death, which
                    // the projection works out none of, could free a slot, or set off what changes the board the add's test reads.
                    var joined = branch.Unmodelled != null || !enemy.Alive || MayHaveDiedUnfollowed(branch, but: choice.EnemyId) ? (int?)null
                        : branch.Enemies.Skip(branch.EnemiesActing).Count(other => other.AddedBy == choice.EnemyId);
                    if (joined == null || added != null && added != joined) addedKnown = false;
                    added = joined;
                    if (enemy.LandedUnknown) { unknown = branch.Unmodelled is { } reason ? $"what comes before its hits isn't followed: {reason}" : "what comes before its hits isn't followed"; break; }
                    var landed = enemy.LandedOnYou ?? Array.Empty<int>();
                    if (agreed == null) agreed = landed;
                    else if (!agreed.SequenceEqual(landed)) uncertain = "a roll before its hits changes them: only what's certain counts";
                }
                if (!made && count > 0) unknown ??= "it doesn't make its move";
                if (agreed != null && agreed.Length != count) uncertain ??= "not every hit lands in every outcome: only what's certain counts";
                var creaturesAdded = unknown == null && addedKnown ? added : null;
                moves[move.Id] = unknown != null ? hits with { Unknown = unknown }
                    : uncertain != null ? hits with { Lands = hits.AtYourTurnStart, Uncertain = hits.Uncertain ?? uncertain, CreaturesAdded = creaturesAdded }
                    : hits with { Lands = agreed ?? Array.Empty<int>(), CreaturesAdded = creaturesAdded };
            }
        }
    }
}
