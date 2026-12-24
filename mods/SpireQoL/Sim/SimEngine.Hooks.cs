namespace SpireQoL.Sim;

/// <summary>
/// The terms of the damage or block math that the simulator doesn't model (docs/SIMULATOR.md "Pipelines"): every other
/// source's term, read from the game for one card and target (fixed for the turn), plus the card's enchantment's. Applied
/// in the game's order with the modelled sources' terms (Hook.ModifyDamage, Hook.ModifyBlock).
/// </summary>
public sealed record CapturedTerms
{
    public static readonly CapturedTerms None = new();

    /// <summary>The card's enchantment (applied to the base first: EnchantDamageAdditive, then EnchantDamageMultiplicative).</summary>
    public decimal EnchantAdd { get; init; }
    public decimal EnchantMul { get; init; } = 1m;
    /// <summary>Unmodelled sources: the sum of their additive terms, the products of their multipliers, the smallest cap.</summary>
    public decimal Add { get; init; }
    public decimal Mul { get; init; } = 1m;
    public decimal Late { get; init; } = 1m;
    public decimal Cap { get; init; } = decimal.MaxValue;
}

/// <summary>
/// What a hook listener is, in the order CombatState.IterateHookListeners lists a creature's (allies, then enemies): its powers, then
/// for a player their relics (not melted), potions, orbs and the cards in every pile, or for a monster the monster itself. The
/// simulator has models for powers, relics, cards and the monsters whose hooks read from their code (decision #427); no potion or orb class
/// acts on a hook in a way the order changes (docs/SIMULATOR.md "Listener order").
/// </summary>
public enum ListenerKind { Power, Relic, Potion, Orb, Card, Monster }

/// <summary>
/// The listeners kept on a state (SimState.ListenerCache) and what they were built from (SimEngine.ListenerStampsOf): a dead enemy whose powers still
/// listen as its own move runs, where you are among the players, and each player's and enemy's stamp (ListenerStamps), in listener order. The same
/// again: the same listeners. Never changed: a state whose listeners differ gets another.
/// </summary>
internal sealed record ListenersKept(List<(SimModel Model, int Owner)> Listeners, long[] BuiltFrom);

public static partial class SimEngine
{
    /// <summary>
    /// The models listening for hooks, in the game's order (CombatState.IterateHookListeners): each player in player order (their
    /// powers, then their relics, then the cards in their piles: SimPlayer.Cards), then each enemy (its powers, then its monster where its hooks are read:
    /// decision #427). Only modelled names;
    /// with each one's owner. A dead enemy's powers aren't listening: the game removes a creature's powers at its death
    /// (Creature.RemoveAllPowersAfterDeath, in CreatureCmd.Kill), for every model, so no model asks whether its owner lives. The hit that
    /// killed it and its own death are told to them still (<see cref="ListenersWith"/>): the game runs both before the removal; on beta, so is the
    /// rest of a move it died during (SimState.PerformingMove). A player out of the fight (SimPlayer.HooksDeactivated: Player.DeactivateHooks as
    /// CreatureCmd.Kill puts them out) isn't listening either, but for the powers that stayed on them (an Illusion in the fight keeps buffs). A power
    /// that stays past its owner's death (it overrides ShouldPowerBeRemovedAfterOwnerDeath) is never modelled (DeathListenerTests).
    /// </summary>
    internal static List<(SimModel Model, int Owner)> Listeners(SimState state)
    {
        // Kept on the state until what it was built from changes (TRACKER §24 item 14): while the thread has given no stamp since the state's listeners
        // were last found current, nothing has (one comparison); otherwise each creature's stamp is compared with the one it was built from.
        if (state.ListenerCache is { } cached)
        {
            if (state.ListenersCheckedAt == ListenerStamps.Last) return KeptListeners(state, cached.Listeners);
            if (SameStamps(state, cached.BuiltFrom))
            {
                state.ListenersCheckedAt = ListenerStamps.Now;
                return KeptListeners(state, cached.Listeners);
            }
        }
        var result = AnyModelled(state) ? BuildListeners(state, kinds: null, alsoDead: null) : NoListeners;
        state.ListenerCache = new ListenersKept(result, ListenerStampsOf(state));
        state.ListenersCheckedAt = ListenerStamps.Now;
        return result;
    }

#if DEBUG
    /// <summary>
    /// The kept listeners, held to a fresh build under the test switch (SimState.GuardBranches, as the branch reuse guard holds a teammate's kept key):
    /// a change the stamps missed (ListenerStamps) fails here, naming both lists.
    /// </summary>
    private static List<(SimModel Model, int Owner)> KeptListeners(SimState state, List<(SimModel Model, int Owner)> cached)
    {
        if (!SimState.GuardBranches) return cached;
        // Built into a list kept for the check, so the check makes nothing where the hot path makes nothing (HotPathAllocationTests).
        var fresh = _guardBuild ??= new();
        fresh.Clear();
        if (AnyModelled(state)) BuildListeners(state, kinds: null, alsoDead: null, into: fresh);
        if (!fresh.SequenceEqual(cached))
            throw new InvalidOperationException("the kept listeners differ from the board's (a change to what they're built from gave no stamp: ListenerStamps): kept "
                + string.Join(", ", cached.Select(listener => $"{listener.Model.Name}@{listener.Owner}")) + "; now "
                + string.Join(", ", fresh.Select(listener => $"{listener.Model.Name}@{listener.Owner}")));
        return cached;
    }

    [ThreadStatic] private static List<(SimModel Model, int Owner)>? _guardBuild;
#else
    private static List<(SimModel Model, int Owner)> KeptListeners(SimState state, List<(SimModel Model, int Owner)> cached) => cached;
#endif

    /// <summary>Stamps before the players' and enemies': a dead enemy still listening, and where you are among the players.</summary>
    private const int BoardStamps = 2;

    /// <summary>
    /// The dead enemy whose powers still listen as its own move runs (Listening: SimState.PerformingMove, beta's rule), or long.MinValue for none: a
    /// move starting or ending changes the listeners only for an enemy dead during it.
    /// </summary>
    private static long DeadStillListening(SimState state) =>
        state.PerformingMove is { } id && (state.MainRules & MainRule.PowersGoAtDeath) == 0 && state.Enemy(id) is { Alive: false } ? id : long.MinValue;

    /// <summary>What the listeners are built from, as numbers (ListenersKept.BuiltFrom): the board's, then each player's and enemy's stamp.</summary>
    private static long[] ListenerStampsOf(SimState state)
    {
        var teammates = state.Teammates;
        var enemies = state.Enemies;
        var stamps = new long[BoardStamps + 1 + teammates.Count + enemies.Count];
        stamps[0] = DeadStillListening(state);
        stamps[1] = state.TeammatesBeforeMe;
        stamps[BoardStamps] = state.You.ListenerStamp;
        var next = BoardStamps + 1;
        for (var index = 0; index < teammates.Count; index++) stamps[next++] = teammates[index].ListenerStamp;
        for (var index = 0; index < enemies.Count; index++) stamps[next++] = enemies[index].ListenerStamp;
        return stamps;
    }

    private static bool SameStamps(SimState state, long[] stamps)
    {
        var teammates = state.Teammates;
        var enemies = state.Enemies;
        if (stamps.Length != BoardStamps + 1 + teammates.Count + enemies.Count || stamps[0] != DeadStillListening(state) || stamps[1] != state.TeammatesBeforeMe
            || stamps[BoardStamps] != state.You.ListenerStamp) return false;
        var next = BoardStamps + 1;
        for (var index = 0; index < teammates.Count; index++) if (stamps[next++] != teammates[index].ListenerStamp) return false;
        for (var index = 0; index < enemies.Count; index++) if (stamps[next++] != enemies[index].ListenerStamp) return false;
        return true;
    }

    /// <summary>
    /// The listeners, with the powers of <paramref name="dead"/> too when it's a dead enemy: what the hit that killed it (its AfterBlockBroken,
    /// AfterDamageGiven, AfterDamageReceived) and its own AfterDeath are told to, as the game tells them before its powers go.
    /// </summary>
    internal static List<(SimModel Model, int Owner)> ListenersWith(SimState state, int dead) =>
        state.Enemy(dead) is { Alive: false } enemy && !Listening(state, enemy, alsoDead: null) && AnyModelled(state) ? BuildListeners(state, kinds: null, alsoDead: dead) : Listeners(state);

    /// <summary>
    /// An enemy's powers are listening: it lives, it's the one whose killing hit or death is being told (ListenersWith), or it died during its own
    /// move, which is still running (SimState.PerformingMove: beta keeps its powers to the move's end, MainRule.PowersGoAtDeath takes them at its death).
    /// </summary>
    private static bool Listening(SimState state, SimEnemy enemy, int? alsoDead) =>
        enemy.Alive || enemy.Id == alsoDead || enemy.Id == state.PerformingMove && (state.MainRules & MainRule.PowersGoAtDeath) == 0;

    /// <summary>The listeners as the order test reads them (ListenerOrderTests): each one's kind, name and owner, in listener order.</summary>
    internal static List<(ListenerKind Kind, string Name, int Owner)> ListenerOrder(SimState state)
    {
        var kinds = new List<ListenerKind>();
        var listeners = BuildListeners(state, kinds, alsoDead: null);
        return listeners.Select((listener, index) => (kinds[index], listener.Model.Name, listener.Owner)).ToList();
    }

    /// <param name="kinds">Gets each listener's kind, in step with the list, when given.</param>
    /// <param name="alsoDead">A dead enemy whose powers still listen (its killing hit, its own death).</param>
    /// <param name="into">An empty list to build them into (the test switch's check of the kept ones: KeptListeners), rather than a new one.</param>
    private static List<(SimModel Model, int Owner)> BuildListeners(SimState state, List<ListenerKind>? kinds, int? alsoDead, List<(SimModel Model, int Owner)>? into = null)
    {
        // Sized as the list it replaces (the cache's), so it isn't grown as it's filled: it's built again whenever what it's built from changes.
        var list = into ?? new List<(SimModel, int)>(Math.Max(state.ListenerCache?.Listeners.Count ?? 0, 4));
        // Over the set's entries themselves: no iterator or delegate for each set.
        void Add<TName>(NamedSet<TName> names, int owner, ListenerKind kind) where TName : ISimName<TName>
        {
            foreach (var entry in names.Items)
            {
                // A card's model listens only from a player's piles, and a power's or relic's never from there; so does an enchantment's that listens (decision #725).
                var model = kind == ListenerKind.Card ? SimModels.CardListener(entry.Name.Name) : SimModels.Get(entry.Name.Name);
                if (model == null || model.ListensAsACard != (kind == ListenerKind.Card)) continue;
                list.Add((model, owner));
                kinds?.Add(kind);
            }
        }
        var playerIds = state.PlayerIds;
        foreach (var id in playerIds)
        {
            var player = state.Player(id)!;
            // A player out of the fight (Player.IsActiveForHooks false): their relics, potions, orbs and cards listen no more; their creature is still in the
            // fight, so the powers that stayed on it as they died (an Illusion's answer: ComesOffAtDeath) still do (CombatState.IterateHookListeners adds
            // every creature's powers first). None stays but where an Illusion is in the fight.
            Add(player.Powers, id, ListenerKind.Power);
            if (player.HooksDeactivated) continue;
            Add(player.Relics, id, ListenerKind.Relic);
            // Their potions and orbs come here: none has a model (no potion's or orb's hook changes with its place in the order).
            Add(player.Cards, id, ListenerKind.Card);
        }
        // The players' pets come after every player (CombatState's allies: PlayerCmd.AddPet adds them as they join), each player's in turn, their
        // powers as any creature's. A dead pet's are the ones that stay on it (PetDied takes the others off, as Creature.RemoveAllPowersAfterDeath).
        foreach (var id in playerIds)
        {
            var player = state.Player(id)!;
            foreach (var kind in PetKinds) Add(player.PetPowers(kind), Who.PetOf(id, kind), ListenerKind.Power);
        }
        foreach (var enemy in state.Enemies)
        {
            if (!Listening(state, enemy, alsoDead)) continue;
            Add(enemy.Powers, enemy.Id, ListenerKind.Power);
            // The monster itself, right after its creature's powers (decision #427: Queen's AfterDeath), where its class's hooks are read.
            if (SimModels.Monster(enemy.Monster) is { } monster)
            {
                list.Add((monster, enemy.Id));
                kinds?.Add(ListenerKind.Monster);
            }
        }
        return list;
    }

    private static readonly List<(SimModel Model, int Owner)> NoListeners = new();

    /// <summary>Whether any creature or player holds a modelled power, relic or card (most fights' cheap path: nothing to call).</summary>
    private static bool AnyModelled(SimState state)
    {
        static bool Any<TName>(NamedSet<TName> named) where TName : ISimName<TName>
        {
            foreach (var entry in named.Items) if (SimModels.Has(entry.Name.Name)) return true;
            return false;
        }
        static bool AnyCard(CardSet cards)
        {
            foreach (var entry in cards.Items) if (SimModels.CardListener(entry.Name.Name) != null) return true;
            return false;
        }
        static bool AnyOf(SimPlayer player) => Any(player.Powers) || Any(player.Relics) || AnyCard(player.Cards) || Any(player.OstyPowers) || Any(player.WuppyPowers);
        if (AnyOf(state.You)) return true;
        foreach (var player in state.Teammates) if (AnyOf(player)) return true;
        foreach (var enemy in state.Enemies) if (Any(enemy.Powers) || SimModels.Monster(enemy.Monster) != null) return true;
        return false;
    }

    /// <summary>
    /// Runs a hook on every listener, in order, on each branch (a listener's random effect branches; identical results
    /// merge). The listeners are the ones present when the hook starts (the game builds the list first).
    /// </summary>
    /// <param name="enemiesSide">The enemies' side's turn is ending or starting (SimEngine.EnemiesSideStep): a listener that can't act there
    /// (SimModel.MayActOnTheEnemiesSide) is passed over, as one that doesn't override the hook is.</param>
    internal static IEnumerable<SimState> Hook(SimState state, string hook, Func<SimModel, int, SimState, IEnumerable<SimState>> call, bool enemiesSide = false) =>
        Hook(state, hook, call, CallWithoutFacts, enemiesSide);

    private static readonly Func<SimModel, int, SimState, Func<SimModel, int, SimState, IEnumerable<SimState>>, IEnumerable<SimState>> CallWithoutFacts =
        static (model, owner, state, call) => call(model, owner, state);

    /// <summary>
    /// The same, with the hook's own facts passed beside a static <paramref name="call"/> (the gainer, the amount and the card of a block gain), so a hook
    /// run as often as every block gain makes no closure over them (TRACKER §24 item 18).
    /// </summary>
    internal static IEnumerable<SimState> Hook<TFacts>(SimState state, string hook, TFacts facts, Func<SimModel, int, SimState, TFacts, IEnumerable<SimState>> call, bool enemiesSide = false)
    {
        // While the hook has left one branch (most listeners never branch), each listener runs on it here, as Then would on a set of one: no closure,
        // list or merge table for it (decision #517). Once one branches, the rest run through Then on every branch.
        SimState? one = state;
        // The last result that left one branch (one's), returned as it is (no array made for the hook's); null while no listener changed the state.
        IEnumerable<SimState>? oneResult = null;
        List<SimState>? states = null;
        // The owner whose cards' copies a pass over every copy has run (decision #550): their other classes run by it are passed over (their cards lie together
        // in the list, after the owner's relics).
        var copiesRunFor = Who.None;
        foreach (var (simModel, owner) in Listeners(state))
        {
            if (!simModel.Overrides(hook) || enemiesSide && !simModel.MayActOnTheEnemiesSide(state, hook, owner)) continue;
            if (simModel.ListensAsACard && simModel.RunsForEachPileCopy(hook))
            {
                if (owner == copiesRunFor) continue;
                copiesRunFor = owner;
            }
            // An enemy killed since the hook started (by an earlier listener): the game removed its powers (CreatureCmd.Kill); a player put out of the
            // fight since: their hooks are off (Player.DeactivateHooks).
            if (one != null)
            {
                if (!StillListening(one, owner)) continue;
                var result = call(simModel, owner, one, facts);
                if (result is Untouched) continue;
                if (result is IReadOnlyList<SimState> { Count: 1 } single)
                {
                    one = single[0];
                    oneResult = result;
                    continue;
                }
                // Then's merge of one branch's results.
                states = new List<SimState>();
                var seen = new BranchMerge();
                MergeAll(states, ref seen, result);
                one = states.Count == 1 ? states[0] : null;
                oneResult = states;
                continue;
            }
            states = OnEachBranch(states!, simModel, owner, facts, call);
            if (states.Count == 1)
            {
                // Merged back to one: the rest run on it alone, as on a set of one.
                one = states[0];
                oneResult = states;
            }
        }
        // Never Untouched itself: its caller may have changed the state before it (a block gain's block).
        return one == null ? states! : oneResult ?? new[] { one };
    }

    /// <summary>
    /// Hook's listener on every branch once the hook has branched, as Then runs it (each branch's results merged in turn), with no closure (decisions
    /// #541, #561). The branches are merged already (a hook merges after each listener), so a listener that left every one untouched leaves the set as
    /// it is: a merge would find nothing.
    /// </summary>
    private static List<SimState> OnEachBranch<TFacts>(List<SimState> states, SimModel model, int owner, TFacts facts, Func<SimModel, int, SimState, TFacts, IEnumerable<SimState>> call)
    {
        List<SimState>? next = null;
        var seen = new BranchMerge();
        for (var i = 0; i < states.Count; i++)
        {
            var branch = states[i];
            var result = StillListening(branch, owner) ? call(model, owner, branch, facts) : null;
            if (next == null)
            {
                if (result is null or Untouched) continue;
                // The first branch it changed: the ones before it, untouched, are the merged results so far.
                next = new List<SimState>(states.Count);
                for (var before = 0; before < i; before++) MergeLater(next, ref seen, states[before]);
            }
            if (result is null or Untouched) MergeLater(next, ref seen, branch);
            else MergeAll(next, ref seen, result);
        }
        return next ?? states;
    }

    // ------------------------------------------------------------------ pipelines

    /// <summary>
    /// Hook.ModifyDamage for one hit: the base, the enchantment, every listener's additive term, then multipliers, late
    /// multipliers and the smallest cap, with the captured terms of unmodelled sources in their places; the game's int cast.
    /// </summary>
    public static int CalcDamage(SimState state, decimal baseDamage, DamageCtx damage, CapturedTerms? captured = null) => CalcDamage(state, baseDamage, damage, captured, modifiers: null);

    /// <param name="modifiers">Gets the modelled sources whose term changed the amount (the game's modifiers list), when given.</param>
    public static int CalcDamage(SimState state, decimal baseDamage, DamageCtx damage, CapturedTerms? captured, List<(SimModel Model, int Owner)>? modifiers) =>
        (int)ModifyDamage(state, baseDamage, damage, captured, modifiers);

    /// <summary>
    /// Hook.ModifyDamage's own value, before anything casts it: Max(0, the amount) as a decimal. A hit's damage is its int cast (CalcDamage); the
    /// preview of a poison tick sums these and casts once (PoisonPreview).
    /// </summary>
    internal static decimal ModifyDamage(SimState state, decimal baseDamage, DamageCtx damage, CapturedTerms? captured, List<(SimModel Model, int Owner)>? modifiers)
    {
        var sources = new TermSources(modifiers);
        return ModifyDamage(state, baseDamage, damage, captured, ref sources);
    }

    private static decimal ModifyDamage(SimState state, decimal baseDamage, DamageCtx damage, CapturedTerms? captured, ref TermSources modifiers)
    {
        var terms = captured ?? CapturedTerms.None;
        var num = baseDamage;
        num += terms.EnchantAdd;
        num *= terms.EnchantMul;
        var listeners = Listeners(state);
        foreach (var (model, owner) in listeners) { var term = model.ModifyDamageAdditive(state, owner, damage); num += term; if (term != 0m) modifiers.Add(model, owner); }
        num += terms.Add;
        foreach (var (model, owner) in listeners) { var term = model.ModifyDamageMultiplicative(state, owner, damage); num *= term; if (term != 1m) modifiers.Add(model, owner); }
        num *= terms.Mul;
        foreach (var (model, owner) in listeners) { var term = model.ModifyDamageMultiplicativeLate(state, owner, damage); num *= term; if (term != 1m) modifiers.Add(model, owner); }
        num *= terms.Late;
        var cap = terms.Cap;
        (SimModel Model, int Owner)? capper = null;
        foreach (var (model, owner) in listeners) { var term = model.ModifyDamageCap(state, owner, damage); if (term < cap) { cap = term; capper = (model, owner); } }
        if (num > cap) { num = cap; if (capper is { } capping) modifiers.Add(capping.Model, capping.Owner); }
        return Math.Max(0m, num);
    }

    /// <summary>
    /// The modelled sources whose term changed an amount (the game's modifiers list, for AfterModifyingDamageAmount and AfterModifyingBlockAmount), kept
    /// where asked: the list given, or one made only once a term changes the amount (decision #561: a proc's every hit and gain made one).
    /// </summary>
    internal struct TermSources
    {
        private bool _kept;

        /// <summary>Into <paramref name="list"/>; none kept where it's null.</summary>
        public TermSources(List<(SimModel Model, int Owner)>? list)
        {
            _kept = list != null;
            List = list;
        }

        /// <summary>None so far, kept once one comes.</summary>
        public static TermSources Kept() => new() { _kept = true };

        public List<(SimModel Model, int Owner)>? List { get; private set; }

        public void Add(SimModel model, int owner)
        {
            if (_kept) (List ??= new List<(SimModel Model, int Owner)>()).Add((model, owner));
        }
    }

    /// <summary>
    /// CreatureCmd.Damage's first steps (SimPipelines): Hook.ModifyDamage (<see cref="CalcDamage(SimState, decimal, DamageCtx, CapturedTerms?)"/>),
    /// then AfterModifyingDamageAmount for each modelled source whose term changed the amount (Slow, Hard to Kill and Intangible
    /// flash), for every damage: a card's hits, a proc's, a card's damage that isn't an attack.
    /// </summary>
    internal static int ModifiedDamage(SimState state, decimal baseDamage, DamageCtx damage, CapturedTerms? captured)
    {
        if (Listeners(state).Count == 0) return CalcDamage(state, baseDamage, damage, captured);
        var modifiers = TermSources.Kept();
        var amount = (int)ModifyDamage(state, baseDamage, damage, captured, ref modifiers);
        if (modifiers.List is { } changed) foreach (var (model, owner) in changed) model.AfterModifyingDamageAmount(state, owner, damage.Card);
        return amount;
    }

    /// <summary>Hook.ModifyBlock: the base, the enchantment, additive terms, then multipliers; the game's int cast.</summary>
    public static int CalcBlock(SimState state, decimal baseBlock, BlockCtx block, CapturedTerms? captured = null) => CalcBlock(state, baseBlock, block, captured, modifiers: null);

    public static int CalcBlock(SimState state, decimal baseBlock, BlockCtx block, CapturedTerms? captured, List<(SimModel Model, int Owner)>? modifiers)
    {
        var sources = new TermSources(modifiers);
        return CalcBlock(state, baseBlock, block, captured, ref sources);
    }

    /// <summary>CalcBlock, its sources kept as <paramref name="modifiers"/> asks (TermSources.Kept: a list made only once a term changes the block).</summary>
    internal static int CalcBlock(SimState state, decimal baseBlock, BlockCtx block, CapturedTerms? captured, ref TermSources modifiers)
    {
        var terms = captured ?? CapturedTerms.None;
        var num = baseBlock;
        num += terms.EnchantAdd;
        num *= terms.EnchantMul;
        var listeners = Listeners(state);
        foreach (var (model, owner) in listeners) { var term = model.ModifyBlockAdditive(state, owner, block); num += term; if (term != 0m) modifiers.Add(model, owner); }
        num += terms.Add;
        foreach (var (model, owner) in listeners) { var term = model.ModifyBlockMultiplicative(state, owner, block); num *= term; if (term != 1m) modifiers.Add(model, owner); }
        num *= terms.Mul;
        return Math.Max(0, (int)Math.Max(0m, num));
    }

    // ------------------------------------------------------------------ creature access

    /// <summary>A creature's powers by id (enemy id, You, Teammate(k), a player's pet).</summary>
    public static PowerSet PowersOf(SimState state, int id) => Who.IsEnemy(id)
        ? state.Enemy(id)?.Powers ?? PowerSet.Empty
        : Who.IsPet(id) ? state.Player(Who.PetOwnerOf(id))?.PetPowers(Who.PetKindOf(id)) ?? PowerSet.Empty
        : state.Player(id)?.Powers ?? PowerSet.Empty;

    /// <summary>Sets a creature's powers (a teammate or an enemy shared between branches is copied first, unless they're the ones it has).</summary>
    public static void SetPowers(SimState state, int id, PowerSet powers)
    {
        if (Who.IsEnemy(id)) { if (state.Enemy(id) is { } enemy && !ReferenceEquals(enemy.Powers, powers)) state.MutableEnemy(id)!.Powers = powers; }
        else if (Who.IsPet(id))
        {
            if (state.Player(Who.PetOwnerOf(id)) == null) return;
            var owner = state.MutablePlayer(Who.PetOwnerOf(id));
            if (Who.PetKindOf(id) == PetKind.Osty) owner.OstyPowers = powers;
            else owner.WuppyPowers = powers;
        }
        else if (state.Player(id) != null) state.MutablePlayer(id).Powers = powers;
    }

    /// <summary>The pets the simulator keeps, in the order a player's join the fight (Osty, then Wuppy: no hook today answers both).</summary>
    private static readonly PetKind[] PetKinds = { PetKind.Osty, PetKind.Wuppy };

    /// <summary>A pet's HP by its id (0: none, or dead).</summary>
    internal static int PetHp(SimState state, int pet) => Who.IsPet(pet) ? state.Player(Who.PetOwnerOf(pet))?.PetHp(Who.PetKindOf(pet)) ?? 0 : 0;

    /// <summary>
    /// A pet died (its HP to 0), as CreatureCmd.Kill takes it: it stays in the fight when a listener keeps it (Hook.ShouldCreatureBeRemovedFromCombatAfterDeath:
    /// Die For You keeps its Osty, Wuppy's Loyalty its Wuppy, read from their code), with the powers that stay on their dead owner
    /// (Creature.RemoveAllPowersAfterDeath keeps one whose ShouldPowerBeRemovedAfterOwnerDeath is false); one no listener keeps leaves with them all
    /// (an Osty gone: a summon adds a new one).
    /// </summary>
    internal static void PetDied(SimState state, int pet)
    {
        var powers = PowersOf(state, pet);
        var kept = false;
        foreach (var (model, owner) in Listeners(state))
            if (model.Overrides(nameof(SimModel.ShouldCreatureBeRemovedFromCombatAfterDeath)) && !model.ShouldCreatureBeRemovedFromCombatAfterDeath(state, owner, pet)) kept = true;
        var staying = powers;
        foreach (var entry in powers.Items)
            if (!kept || ComesOffAtDeath(state, pet, entry.Name)) staying = staying.Without(entry.Name);
        if (!ReferenceEquals(staying, powers)) SetPowers(state, pet, staying);
        if (!kept && Who.PetKindOf(pet) == PetKind.Osty && state.Player(Who.PetOwnerOf(pet)) is { OstyShields: true }) state.MutablePlayer(Who.PetOwnerOf(pet)).OstyShields = false;
    }

    /// <summary>
    /// Creature.RemoveAllPowersAfterDeath's test of <paramref name="power"/> on <paramref name="dying"/> as it dies: it comes off unless its own
    /// ShouldPowerBeRemovedAfterOwnerDeath says no (StaysOnDeadOwner: Adaptable, Reattach, Die For You) or a listener in the fight answers
    /// Hook.ShouldPowerBeRemovedOnDeath no (Illusion's, for every buff and temporary debuff, whoever dies). The hook asks CombatState.IterateHookListeners:
    /// every creature the fight holds, its powers whether it lives or not (a dead player's that stayed, an enemy kept dead, the dying one), then a player's
    /// relics and cards while their hooks are on, or the monster. Its answers are pure, so which says no first doesn't matter: the kept listeners
    /// (<see cref="Listeners"/>: the players', their pets', the living enemies', no copy made) that override it, then the dead the fight still holds that they
    /// leave out (<see cref="DeadStillInTheFight"/>).
    /// </summary>
    internal static bool ComesOffAtDeath(SimState state, int dying, PowerId power)
    {
        if (SimModels.Get(power.Name)?.StaysOnDeadOwner(state, dying) == true) return false;
        foreach (var (model, owner) in Listeners(state))
            if (model.Overrides(nameof(SimModel.ShouldPowerBeRemovedOnDeath)) && !model.ShouldPowerBeRemovedOnDeath(state, owner, power, dying)) return false;
        foreach (var enemy in state.Enemies)
        {
            if (!DeadStillInTheFight(state, enemy, dying)) continue;
            foreach (var entry in enemy.Powers.Items)
                if (SimModels.Get(entry.Name.Name) is { ListensAsACard: false } listener && listener.Overrides(nameof(SimModel.ShouldPowerBeRemovedOnDeath))
                    && !listener.ShouldPowerBeRemovedOnDeath(state, enemy.Id, power, dying)) return false;
            if (SimModels.Monster(enemy.Monster) is { } monster && monster.Overrides(nameof(SimModel.ShouldPowerBeRemovedOnDeath))
                && !monster.ShouldPowerBeRemovedOnDeath(state, enemy.Id, power, dying)) return false;
        }
        return true;
    }

    /// <summary>
    /// An enemy the fight still holds that the listeners leave out (CombatState.IterateHookListeners asks every creature the fight holds, alive or not): one
    /// kept dead (SimEnemy.KeptDead) or <paramref name="dying"/>, its powers no longer listening. A player out of the fight keeps the powers that stayed on
    /// them listening, which the listeners have; an enemy dead and gone is out of the fight.
    /// </summary>
    private static bool DeadStillInTheFight(SimState state, SimEnemy enemy, int dying) =>
        !Listening(state, enemy, alsoDead: null) && (enemy.KeptDead || enemy.Id == dying);

    /// <summary>A player's relic counters by id.</summary>
    public static RelicSet RelicsOf(SimState state, int id) => state.Player(id)?.Relics ?? RelicSet.Empty;

    public static void SetRelics(SimState state, int id, RelicSet relics)
    {
        if (state.Player(id) != null) state.MutablePlayer(id).Relics = relics;
    }

    public static int PowerOn(SimState state, int id, PowerId power) => PowersOf(state, id)[power];

    /// <summary>The creature has the power (Creature.HasPower&lt;T&gt;): its entry (a power kept in copies, any copy's: decision #477, Impaled's).</summary>
    public static bool HasPower(SimState state, int id, PowerId power) => PowersOf(state, id).Has(power);

    /// <summary>What a creature's models read from their code keep of their own (SimPlayer.Fields, SimEnemy.Fields), by id.</summary>
    public static NamedCounts FieldsOf(SimState state, int id) => Who.IsEnemy(id) ? state.Enemy(id)?.Fields ?? NamedCounts.Empty : state.Player(id)?.Fields ?? NamedCounts.Empty;

    /// <summary>Sets one of them (a teammate shared between branches is copied first).</summary>
    public static void SetField(SimState state, int id, string key, int value) => SetFields(state, id, FieldsOf(state, id).With(key, value));

    /// <summary>
    /// Sets them all (a teammate or an enemy shared between branches is copied first, unless they're the ones it has). A pet keeps none (FieldsOf: none):
    /// a power on it setting one to anything but none makes the simulation unknown, never a number silently dropped (TRACKER §22 "Pets, the rest";
    /// the adapter makes a board with such a power on a pet unknown too: SimAdapter.PetPowerUnread).
    /// </summary>
    public static void SetFields(SimState state, int id, NamedCounts fields)
    {
        if (Who.IsEnemy(id)) { if (state.Enemy(id) is { } enemy && !ReferenceEquals(enemy.Fields, fields)) state.MutableEnemy(id)!.Fields = fields; }
        else if (state.Player(id) != null) state.MutablePlayer(id).Fields = fields;
        else if (Who.IsPet(id))
            foreach (var entry in fields.Items)
                if (entry.Amount != 0 || entry.Data != 0)
                {
                    state.Unmodelled ??= $"a power on a pet keeps a number of its own ({entry.Name}), which the simulator doesn't keep for a pet";
                    return;
                }
    }

    /// <summary>
    /// Whether hits on every enemy in the order a fight shows them (DamageStep.InScreenOrder, decision #574) could land differently in another order: two
    /// or more enemies alive where their HP is followed (a play's turn; a projection's first enemy turn), as a hit's death or reaction could change a later
    /// hit. A projection past that follows no one's HP (decisions #308, #571), and as your next turn starts no death (decision #937): there the order changes
    /// nothing it follows.
    /// </summary>
    internal static bool HitsInScreenOrderMatter(SimState state) =>
        (!state.Forecasting || state.FollowsEnemyHp && state.SideStarting != TurnSide.Players) && state.Enemies.Count(enemy => enemy.Alive) > 1;

    /// <summary>
    /// An enemy whose HP is a roll (SimEnemy.HpRolled, decision #593: a creature that joined with an HP among several, a hatch's roll) has that HP read or
    /// changed while it lives: what follows is unknown, with <paramref name="what"/> as why (decision #92: never a value the game doesn't keep). True when
    /// it was; nothing for one whose HP is known, or a dead one (its HP 0, known).
    /// </summary>
    internal static bool HpRollRead(SimState state, SimEnemy enemy, string what)
    {
        if (!enemy.HpRolled || enemy.Hp <= 0) return false;
        state.Unmodelled ??= $"the HP of {enemy.Name} is a roll, and {what}";
        return true;
    }

    /// <summary>
    /// A pick of the enemy with the least HP asked of a projection where an HP loss it didn't follow leaves enemies' HP a range (decision #855): the pick
    /// <paramref name="picked"/> stands over <paramref name="other"/> only where it holds less than the least the other may hold (as little, with the pick
    /// first in the order), and no loss not followed may have killed it; else which enemy it is isn't known, with why. True when it wasn't. Each other
    /// candidate is asked: the range of every enemy's HP, not only its two ends, decides a pick.
    /// </summary>
    internal static bool LeastHpPickSplits(SimState state, SimEnemy picked, SimEnemy other, bool pickedFirst)
    {
        if (!picked.MayHaveDiedUnfollowed && (picked.Hp < other.HpAtTheLeast || picked.Hp == other.HpAtTheLeast && pickedFirst)) return false;
        state.Unmodelled ??= HpRangeSplitsAPick;
        return true;
    }

    /// <summary>Why a projection's pick of the enemy with the least HP isn't known (decision #855: LeastHpPickSplits).</summary>
    internal const string HpRangeSplitsAPick = "a pick of the enemy with the least HP, which an HP loss the forecast doesn't follow may have changed by then";

    /// <summary>
    /// CreatureCmd.Heal: a player heals up to their max HP (no hook changes a heal; one who died, or whose HP isn't known, doesn't), then
    /// Hook.AfterCurrentHpChanged is told the amount asked, however much it healed (decision #342: Red Skull takes its Strength back above its
    /// threshold). An enemy heals up to its max HP the same (decision #417: SimEnemy.MaxHp, read on the board); one whose max HP isn't read makes the
    /// simulation unknown with why, never a guess (decision #92).
    /// </summary>
    public static void Heal(SimState state, int creature, int amount)
    {
        if (amount <= 0 || state.Forecasting && (!state.FollowsEnemyHp || !Who.IsEnemy(creature))) return; // a projection follows no one's HP (decision #308) but its first enemy turn's enemies' (#571)
        if (state.Player(creature) is { } player)
        {
            if (player.Died || player.Hp == int.MaxValue) return;
            var healed = state.MutablePlayer(creature);
            healed.Hp = (int)Math.Min(healed.MaxHp, (long)healed.Hp + amount);
            TellHpChanged(state, creature, amount);
            return;
        }
        // A dead enemy kept in the fight comes back (decision #431: Creature.HealInternal, Decimillipede's Reattach), its powers as they stayed on it; a
        // death of it after is told. Once the fight is ending CreatureCmd.Heal returns for anyone but a player (decision #469).
        var enemy = state.Enemy(creature);
        if (enemy == null || !enemy.Alive && !enemy.KeptDead || FightOver(state)) return;
        if (enemy.MaxHp == null)
        {
            state.Unmodelled ??= "an enemy's heal (its max HP isn't read)";
            return;
        }
        var max = enemy.MaxHp.Value;
        if (!state.FollowsHpOf(enemy) || HpRollRead(state, enemy, "a heal changes it")) return;
        var wasDead = !enemy.Alive;
        enemy = state.MutableEnemy(creature)!;
        // A dead one's HP is 0 in the game whatever killed it (Creature.LoseHpInternal stops at 0), where the simulator keeps the overkill.
        enemy.Hp = (int)Math.Min(max, (long)Math.Max(0, enemy.Hp) + amount);
        if (wasDead && enemy.Alive) (enemy.KeptDead, enemy.StartedAlive, enemy.DeathHandled) = (false, true, false);
        TellHpChanged(state, creature, amount);
    }

    /// <summary>
    /// What <paramref name="creature"/> lacks of its max HP now (its MaxHp less its CurrentHp, a dead one's 0: MoveHealAction.ToMax); an enemy whose max HP
    /// isn't read lacks 1, so the heal is asked and makes the simulation unknown, with why (Heal).
    /// </summary>
    internal static int LacksOfMax(SimState state, int creature)
    {
        if (state.Player(creature) is { } player) return Math.Max(0, player.MaxHp - Math.Max(0, player.Hp));
        return state.Enemy(creature) is { MaxHp: { } max } enemy ? Math.Max(0, max - Math.Max(0, enemy.Hp)) : 1;
    }

    /// <summary>
    /// Hook.AfterCurrentHpChanged: <paramref name="creature"/>'s HP changed by <paramref name="delta"/>, told to every listener in the game's order
    /// (decision #424), wherever the game tells it: a damage result's HP lost (CreatureCmd.Damage's results loop, -UnblockedDamage, before
    /// AfterDamageGiven), a kill's (CreatureCmd.Kill: all the HP left, before the death's hooks), a heal's amount asked however much it healed
    /// (CreatureCmd.Heal, decision #342), and an HP set (CreatureCmd.SetCurrentHp: the new HP less the old). Any creature's: an enemy's, a player's, a
    /// pet's (Red Skull asks its owner's HP on any change; Necro Mastery acts on its Osty's loss). Nothing is told of 0, and a fight with no listener
    /// does no work here. An enemy's own powers hear its change though it died of it (the game kills it after the hooks).
    /// </summary>
    internal static void TellHpChanged(SimState state, int creature, int delta)
    {
        if (delta == 0 || !Listens(state, nameof(SimModel.AfterCurrentHpChanged))) return;
        foreach (var (model, owner) in Who.IsEnemy(creature) ? ListenersWith(state, creature) : Listeners(state))
            if (model.Overrides(nameof(SimModel.AfterCurrentHpChanged))) model.AfterCurrentHpChanged(state, owner, creature, delta);
    }

    /// <summary>
    /// PowerCmd.Decrement: PowerCmd.ModifyAmount of the power by -1, with no applier (decision #633). Its amount changes (<see cref="DecrementAmount"/>),
    /// Hook.AfterPowerAmountChanged's listeners hear the offset that landed (AfterPowerApplied, the power still on at its new amount), then it goes
    /// once ShouldRemoveDueToAmount says so (<see cref="RemoveIfSpent"/>: at exactly 0 for a power whose AllowNegative is set, at 0 or less for any
    /// other), on each branch the listeners left. Nothing for a power the creature doesn't have.
    /// </summary>
    public static IEnumerable<SimState> DecrementPower(SimState state, int id, PowerId power, DecrementTold told = DecrementTold.OnEachBranch) =>
        DecrementAmount(state, id, power, out var changed, out var debuff) ? TellDecrement(state, id, power, changed, debuff, told) : new[] { state };

    /// <summary>
    /// PowerCmd.Decrement where the hook running it can't branch (a card play's count, its result location, the amount passes' after-hooks): as
    /// <see cref="DecrementPower"/>, its listeners told on this state; one whose answer branches leaves what follows unknown (decision #633), never a
    /// branch dropped.
    /// </summary>
    public static void DecrementPowerHere(SimState state, int id, PowerId power) => DecrementPower(state, id, power, DecrementTold.Here);

    /// <summary>
    /// PowerCmd.Decrement inside a hit or a death, where hooks can't branch: the amount changes now and goes once spent, and its listeners hear it once
    /// the hit is over (SimState.PendingPowers, drained as SimEngine.ApplyInHit's are: decision #633).
    /// </summary>
    public static void DecrementPowerInHit(SimState state, int id, PowerId power) => DecrementPower(state, id, power, DecrementTold.AfterTheHit);

    /// <summary>Where a decrement's listeners are told (decision #633): on each branch they make, on the state given, or once the hit is over.</summary>
    public enum DecrementTold { OnEachBranch, Here, AfterTheHit }

    /// <summary>
    /// A decrement's change heard and the power gone once spent (PowerCmd.ModifyAmount after the amount is set): Hook.AfterPowerAmountChanged's listeners
    /// told of <paramref name="changed"/> by no one when it isn't 0, where <paramref name="told"/> says, then RemoveIfSpent; inside a hit the power goes
    /// first and the listeners hear it after, as an application there (ApplyInHit). A copy of a power kept in copies, set by its own model, is told
    /// here the same (its entry is the copies' total, which RemoveIfSpent leaves).
    /// </summary>
    public static IEnumerable<SimState> TellDecrement(SimState state, int id, PowerId power, int changed, bool debuff, DecrementTold told)
    {
        if (changed == 0 || told == DecrementTold.AfterTheHit)
        {
            RemoveIfSpent(state, id, power);
            if (changed != 0) state.Pending = state.Pending.Add(new PendingPower(power, changed, Who.None, id, debuff));
            return new[] { state };
        }
        var heard = Tell(state, power, changed, Who.None, id, debuff);
        if (told == DecrementTold.Here)
        {
            foreach (var branch in heard)
                if (!ReferenceEquals(branch, state))
                {
                    state.Unmodelled ??= $"a listener's answer to {power.Name} going down branches where its hook can't";
                    break;
                }
            RemoveIfSpent(state, id, power);
            return new[] { state };
        }
        var branches = heard as IReadOnlyList<SimState> ?? heard.ToList();
        foreach (var branch in branches) RemoveIfSpent(branch, id, power);
        return branches;
    }

    /// <summary>
    /// PowerCmd.ModifyAmount's change of a power already on the creature by -1 with no applier (PowerCmd.Decrement), up to the amount set: every
    /// Hook.BeforePowerAmountChanged listener told of the offset; no Hook.ModifyPowerAmountGiven (the game asks it only of an applier); the offset
    /// through Hook.ModifyPowerAmountReceived (AmountReceived: Artifact takes a decrement that lands as a debuff, a Shrink's on its holder, read from its
    /// code), its type at the offset (PowerModel.GetTypeForAmount: SimModels.IsDebuffAt); the fight's log told (PowerReceivedEntry); the amount set,
    /// below 0 too (one whose AllowNegative isn't set goes once spent: RemoveIfSpent), its orbs' values following (Focus: decision #631).
    /// <paramref name="changed"/>: the offset that landed. False: nothing to change.
    /// </summary>
    private static bool DecrementAmount(SimState state, int id, PowerId power, out int changed, out bool debuff)
    {
        changed = 0;
        debuff = false;
        if (!HasPower(state, id, power)) return false;
        changed = DecrementOffset(state, id, power, out debuff);
        var powers = PowersOf(state, id);
        if (!powers.Has(power)) return false;
        if (changed == 0) return true;
        SetPowers(state, id, powers.With(power, powers[power] + changed, powers.DataOf(power)));
        OrbValuesFollow(state, id, SimModels.Get(power.Name));
        return true;
    }

    /// <summary>
    /// PowerCmd.ModifyAmount's passes for a decrement of a power on the creature (a copy's too, its model setting the copy): Hook.BeforePowerAmountChanged
    /// of -1 by no one, the offset through Hook.ModifyPowerAmountReceived, the fight's log (PowerReceivedEntry). The offset that landed; its type at -1.
    /// </summary>
    public static int DecrementOffset(SimState state, int id, PowerId power, out bool debuff)
    {
        const int offset = -1;
        debuff = SimModels.IsDebuffAt(power, offset);
        foreach (var (model, owner) in Listeners(state))
            if (model.Overrides(nameof(SimModel.BeforePowerAmountChanged))) model.BeforePowerAmountChanged(state, owner, power, offset, id, Who.None);
        var changed = AmountReceived(state, Who.None, id, power, offset, debuff);
        if (state.History.Count > 0) Record(state, new HistoryEvent(HistoryKind.PowerReceived, Who.None) { Power = power });
        return changed;
    }

    /// <summary>
    /// PowerModel.ShouldRemoveDueToAmount after an amount change: a power whose AllowNegative is set (read from its code: SimModels.AllowsNegative) goes
    /// at exactly 0, any other at 0 or less (PowerCmd.Remove: RemovePower, its AfterRemoved told with the amount it had).
    /// </summary>
    private static void RemoveIfSpent(SimState state, int id, PowerId power)
    {
        var powers = PowersOf(state, id);
        if (!powers.Has(power)) return;
        var left = powers[power];
        if (SimModels.AllowsNegative(power) ? left == 0 : left <= 0) RemovePower(state, id, power);
    }

    /// <summary>
    /// PowerCmd.Remove: the power off the creature (RemoveInternal), then its AfterRemoved told to it alone, its old owner the creature and
    /// <paramref name="amount"/> the amount it had as it went (its entry's, unless given: one PowerCmd.ModifyAmount left at 0 or below). Nothing for
    /// one it doesn't have. One in the orbs' value pipeline (Focus) gone moves its player's orbs' values back as it goes (decision #631: the game's
    /// read it live), before its AfterRemoved.
    /// </summary>
    public static void RemovePower(SimState state, int id, PowerId power, int? amount = null)
    {
        var powers = PowersOf(state, id);
        if (!powers.Has(power)) return;
        var had = amount ?? powers[power];
        var data = powers.DataOf(power);
        SetPowers(state, id, powers.Without(power));
        var model = SimModels.Get(power.Name);
        OrbValuesFollow(state, id, model);
        if (model != null && model.Overrides(nameof(SimModel.AfterRemoved))) model.AfterRemoved(state, id, had, data);
    }

    /// <summary>
    /// PowerModel.AfterRemoved of a power already off <paramref name="id"/> (a copy of one kept in copies, the copy's amount), with the Data it had
    /// (decision #454: its applier, where a read power keeps one).
    /// </summary>
    public static void TellRemoved(SimState state, int id, PowerId power, int amount, int data)
    {
        if (SimModels.Get(power.Name) is { } model && model.Overrides(nameof(SimModel.AfterRemoved))) model.AfterRemoved(state, id, amount, data);
    }
}

public static partial class SimEngine
{
    /// <summary>A hook on every branch as one step, or nothing when no branch has a listener (so fights without models cost the same).</summary>
    private static void HookStep(BranchSet branches, string hook, Func<SimModel, int, SimState, IEnumerable<SimState>> call, bool enemiesSide = false)
    {
        if (!AnyListens(branches, hook)) return;
        HookOnEach(branches, new HookCall(hook, call, enemiesSide));
    }

    /// <summary>A hook as a step runs it on each branch (SimEngine.Hook's arguments), passed to the step beside it: no closure (decision #543).</summary>
    private readonly record struct HookCall(string Hook, Func<SimModel, int, SimState, IEnumerable<SimState>> Call, bool EnemiesSide);

    private static bool AnyListens(BranchSet branches, string hook)
    {
        foreach (var branch in branches.States) if (Listens(branch, hook)) return true;
        return false;
    }

    /// <summary>HookStep's step on every branch, with no closure (decision #543).</summary>
    private static void HookOnEach(BranchSet branches, HookCall hook)
    {
        // A combat hook reaches no one once the fight is ending (Hook.IterateCombatHookListeners, decision #301); the few the game dispatches to
        // every listener whatever the fight's state still run.
        if (!HooksAfterTheFightEnds.ContainsKey(hook.Hook) && AnyEnding(branches))
        {
            NotReachedOnceWon(branches, hook.Hook);
            WhileFighting(branches, hook, static (fighting, hookCall) => fighting.Each(hookCall, RunHook));
        }
        else branches.Each(hook, RunHook);
    }

    private static readonly Func<SimState, HookCall, IEnumerable<SimState>> RunHook = static (branch, hook) => Hook(branch, hook.Hook, hook.Call, hook.EnemiesSide);

    /// <summary>
    /// A hook of the players' turn's end that a branch's turn's end never reaches, its fight won by an earlier part of it (decision #490): each read
    /// model's payout decided there is not at stake (ReadModel.TurnEndNotReached), as one asked once the fight is won is (decision #487). A turn's end
    /// that never began (the fight won by the play) was marked as it would have begun (SimEngine.NoTurnEnds).
    /// </summary>
    private static void NotReachedOnceWon(BranchSet branches, string hook)
    {
        foreach (var branch in branches.States)
        {
            if (branch.SideEnding != TurnSide.Players || !FightOver(branch)) continue;
            foreach (var (model, owner) in Listeners(branch))
                if (model is ReadModel read) read.TurnEndNotReached(hook, branch, owner);
        }
    }

    /// <summary>Some listener in this state overrides the hook.</summary>
    private static bool Listens(SimState state, string hook)
    {
        foreach (var (model, _) in Listeners(state)) if (model.Overrides(hook)) return true;
        return false;
    }
}
