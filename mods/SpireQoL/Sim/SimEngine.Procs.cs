namespace SpireQoL.Sim;

/// <summary>
/// What proc models do (docs/SIMULATOR.md "Models"): gain block, deal damage, or only fire, each logged under the model's name
/// with the block or damage it caused (the play log the tabs and the audit read).
/// </summary>
public static partial class SimEngine
{
    /// <summary>
    /// Block for a player from a relic or power (CreatureCmd.GainBlock without a card, its hooks in SimPipelines), <paramref name="times"/>
    /// separate gains, each through the block pipeline (Dexterity and Frail only for powered block), AfterModifyingBlockAmount for the
    /// sources that changed it, then the gain and every listener's AfterBlockGained (Juggernaut, Beacon of Hope: SimEngine.GainBlock). Logged with the
    /// block gained.
    /// </summary>
    public static IEnumerable<SimState> ProcBlock(SimState state, int owner, string name, decimal baseBlock, SimProps props, int times = 1, string? label = null) =>
        ProcBlockFor(state, owner, name, owner, baseBlock, props, times, label);

    /// <summary>
    /// The same, gained by another player (Covering Fire's block for your teammates, a teammate's Beacon of Hope's share of theirs for you), logged under its
    /// owner; block you gain as your turn ends is in Incoming Damage's breakdown under its source's name, whoever's it is.
    /// </summary>
    public static IEnumerable<SimState> ProcBlockFor(SimState state, int owner, string name, int gainer, decimal baseBlock, SimProps props, int times = 1, string? label = null)
    {
        if (!Who.IsPlayer(gainer)) return new[] { state };
        // One gain (nearly every one) runs on the state given, with no closure (decision #561); several chain through Then.
        return times == 1 ? ProcBlockOnce(state, owner, name, gainer, baseBlock, props, label) : ProcBlockTimes(state, owner, name, gainer, baseBlock, props, times, label);
    }

    private static IEnumerable<SimState> ProcBlockTimes(SimState state, int owner, string name, int gainer, decimal baseBlock, SimProps props, int times, string? label)
    {
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < times; i++) states = Then(states, branch => ProcBlockOnce(branch, owner, name, gainer, baseBlock, props, label));
        return states;
    }

    /// <summary>One of ProcBlockFor's gains, on one branch.</summary>
    private static IEnumerable<SimState> ProcBlockOnce(SimState branch, int owner, string name, int gainer, decimal baseBlock, SimProps props, string? label)
    {
        if (!branch.TakesPart(gainer)) return new[] { branch };
        var modifiers = TermSources.Kept();
        var amount = CalcBlock(branch, baseBlock, new BlockCtx(gainer, props, Card: null, Play: null), captured: null, ref modifiers);
        branch.LogFired(name, amount, owner);
        if (amount <= 0) return new[] { branch };
        if (modifiers.List is { } changed) foreach (var (model, listenerOwner) in changed) model.AfterModifyingBlockAmount(branch, listenerOwner, amount, play: null);
        return GainBlock(branch, amount, gainer == Who.You && branch.Log && branch.EndOfTurnNow ? label ?? Title(branch, owner, name) : null, gainer);
    }

    /// <summary>
    /// Block an enemy's power gives it (CreatureCmd.GainBlock(base.Owner) on an enemy: Sneaky's on your Attack), through the block math, while
    /// it lives. Logged with no amount: an enemy's block
    /// is no resource of yours, so its tab is crossed, a trigger (decision #132).
    /// </summary>
    public static IEnumerable<SimState> EnemyBlock(SimState state, int enemy, string name, decimal baseBlock, SimProps props)
    {
        if (state.Enemy(enemy) is not { Alive: true }) return new[] { state };
        var amount = CalcBlock(state, baseBlock, new BlockCtx(enemy, props, Card: null, Play: null));
        state.MutableEnemy(enemy)!.Block += amount;
        state.LogFired(name, amount: 0, enemy);
        return new[] { state };
    }

    /// <summary>
    /// The name a source's block or damage gets in Incoming Damage's breakdown (SimState.EndOfTurnBlock, EndOfTurnDamage): your end of
    /// turn only, when the simulation keeps one; the game's name for it (or the label given).
    /// </summary>
    private static string? Breakdown(SimState state, int owner, string name, string? label) =>
        state.Log && state.EndOfTurnNow && owner == Who.You ? label ?? Title(state, owner, name) : null;

    /// <summary>A relic's or power's name as the game shows it (SimState.Titles), or its class name.</summary>
    public static string Title(SimState state, int owner, string name) => state.Titles.TryGetValue($"{owner}:{name}", out var title) ? title : name;

    /// <summary>A card's name as the game shows it (SimState.Titles' "card:Name", where the board read it: I Am Invincible's), or its class name.</summary>
    public static string CardTitle(SimState state, string name) => state.Titles.TryGetValue("card:" + name, out var title) ? title : name;

    /// <summary>A player's last orb is evoked and goes (OrbCmd.EvokeLast: Consuming Shadow); it stays once the fight is ending (OrbCmd.Evoke's guard).</summary>
    public static IEnumerable<SimState> EvokeLast(SimState state, int player)
    {
        if (FightOver(state)) return new[] { state };
        var simPlayer = state.MutablePlayer(player);
        if (simPlayer.Orbs.Count == 0) return new[] { state };
        var orb = simPlayer.Orbs[^1];
        simPlayer.OwnOrbs().RemoveAt(simPlayer.Orbs.Count - 1);
        return Evoke(state, orb, player);
    }

    /// <summary>One proc hit on an enemy from <paramref name="dealer"/>: the damage pipeline (no card), then the damage. Returns the damage.</summary>
    private static int ProcHitOn(SimState state, int? dealer, SimEnemy enemy, decimal baseDamage, SimProps props)
    {
        enemy = state.Enemy(enemy.Id)!; // as the hits before it left it (a list of targets taken first: decision #545)
        if (!enemy.Alive) return 0;
        var amount = ModifiedDamage(state, baseDamage, new DamageCtx(dealer, enemy.Id, props, Card: null, Play: null), captured: null);
        if (amount > 0) Damage(state, enemy, amount, dealer, props);
        return amount;
    }

    /// <summary>Damage to every hittable enemy, <paramref name="times"/> times (Gravity, Letter Opener...). Logged with the total.</summary>
    public static IEnumerable<SimState> ProcDamageAll(SimState state, int owner, string name, decimal baseDamage, SimProps props, int times = 1, bool noDealer = false, string? label = null)
    {
        if (Breakdown(state, owner, name, label) is { } shown && baseDamage > 0 && state.Targetable.Any()) for (var i = 0; i < times; i++) state.EndOfTurnDamage.Add((shown + " (all)", (int)baseDamage));
        for (var i = 0; i < times; i++)
        {
            var total = 0;
            var any = false;
            foreach (var enemy in state.Targetable.ToList())
            {
                any = true;
                total += ProcHitOn(state, noDealer ? null : owner, enemy, baseDamage, props);
            }
            if (any) state.LogFired(name, total, owner);
        }
        AllyDeaths(state);
        return new[] { state };
    }

    /// <summary>Damage to a random hittable enemy, <paramref name="times"/> times: a branch per target each time. Logged per hit.</summary>
    public static IEnumerable<SimState> ProcDamageRandom(SimState state, int owner, string name, decimal baseDamage, SimProps props, int times = 1, bool noDealer = false, string? label = null)
    {
        if (Breakdown(state, owner, name, label) is { } shown && baseDamage > 0) for (var i = 0; i < times; i++) state.EndOfTurnDamage.Add((shown, (int)baseDamage));
        return times == 1 ? ProcHitRandom(state, owner, name, baseDamage, props, noDealer) : ProcHitsRandom(state, owner, name, baseDamage, props, times, noDealer);
    }

    /// <summary>Several of them, chained through Then: a method of its own, so that one hit makes no closure (decision #561).</summary>
    private static IEnumerable<SimState> ProcHitsRandom(SimState state, int owner, string name, decimal baseDamage, SimProps props, int times, bool noDealer)
    {
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < times; i++) states = Then(states, branch => ProcHitRandom(branch, owner, name, baseDamage, props, noDealer));
        return states;
    }

    /// <summary>
    /// One proc hit on a random hittable enemy (RandomTargets'): a branch per target, the last of them <paramref name="state"/> itself (decision #498),
    /// each hit through the damage pipeline on its own branch, logged, its deaths run; <paramref name="state"/> alone with none. No closure or delegate
    /// (decision #528): a read Juggernaut's roll on every block gain (decision #559).
    /// </summary>
    private static SimState[] ProcHitRandom(SimState state, int owner, string name, decimal baseDamage, SimProps props, bool noDealer)
    {
        Span<int> targets = stackalloc int[state.Enemies.Count];
        var count = RandomTargets(state, targets);
        if (count == 0) return new[] { state };
        var branches = new SimState[count];
        var weight = state.Weight / count;
        for (var i = 0; i < count; i++)
        {
            var branch = count == 1 ? state : state.Branch(last: i == count - 1);
            if (count > 1) branch.Weight = weight;
            branch.LogFired(name, ProcHitOn(branch, noDealer ? null : owner, branch.Enemy(targets[i])!, baseDamage, props), owner);
            AllyDeaths(branch);
            branches[i] = branch;
        }
        return branches;
    }

    /// <summary>Damage to one enemy (Strangle on its owner). Logged with the damage.</summary>
    public static IEnumerable<SimState> ProcDamageOn(SimState state, int owner, string name, int target, decimal baseDamage, SimProps props, int times = 1, bool noDealer = false)
    {
        for (var i = 0; i < times; i++)
        {
            var enemy = state.Enemy(target);
            if (enemy is not { Alive: true }) break;
            state.LogFired(name, ProcHitOn(state, noDealer ? null : owner, enemy, baseDamage, props), owner);
        }
        AllyDeaths(state);
        return new[] { state };
    }

    /// <summary>
    /// Damage to a player from a creature's proc (Galvanic: the enemy's power hits you; Constrict: a debuff on you hits you), through
    /// the damage pipeline on that player, blocked unless Unblockable. Logged with the damage; <paramref name="label"/> names it
    /// in Incoming Damage's breakdown (default: the source's class name). A hook's CreatureCmd.Damage passes no card (its cardSource is
    /// null): the one path for damage to a player (DamagePlayer, decision #219).
    /// </summary>
    public static IEnumerable<SimState> ProcDamagePlayer(SimState state, int owner, string name, int player, decimal baseDamage, SimProps props, bool noDealer = false, string? label = null)
    {
        DamagePlayer(state, label ?? name, player, baseDamage, props, noDealer ? null : owner, card: null, fired: (name, owner));
        return new[] { state };
    }

    /// <summary>
    /// CreatureCmd.LoseMaxHp of <paramref name="creature"/> (a model's: Paper Cuts on the player its owner's attack got through to): with HP above the new
    /// max, that much is lost first as a damage (Unblockable, Unpowered, no dealer: the one path for damage to a player), then the max is set, at least
    /// 1, and HP above it comes down to it (Creature.SetMaxHpInternal). A projection follows no one's HP (decision #308); a creature that isn't a
    /// player (the simulator keeps no enemy's max HP) is unknown. With <paramref name="card"/> (a card's play: Brightest Flame, decision #341) the HP
    /// lost is its card's damage (dealt by the card's owner, Unblockable, Unpowered and Move: CreatureCmd.Damage with a cardSource), as the HP a card costs.
    /// </summary>
    public static IEnumerable<SimState> LoseMaxHp(SimState state, int owner, string name, int creature, int amount, string? label = null, SimCard? card = null)
    {
        if (card != null && amount > 0 && !state.Forecasting && Who.IsPlayer(creature) && state.Player(creature) is { Died: false, Hp: > 0 } cardOwner && cardOwner.MaxHp != int.MaxValue)
        {
            var cardMax = cardOwner.MaxHp - amount;
            if (cardMax < cardOwner.Hp) LoseHp(state, name, cardOwner.Hp - cardMax, creature, card);
            if (state.Player(creature) is not null)
            {
                var mutable = state.MutablePlayer(creature);
                mutable.MaxHp = Math.Max(1, cardMax);
                if (mutable.Hp > mutable.MaxHp) mutable.Hp = mutable.MaxHp;
            }
            return new[] { state };
        }
        if (amount <= 0) return new[] { state };
        if (state.Forecasting)
        {
            // A projection follows no one's HP (decision #308): an enemy's max HP lost is kept as a loss it didn't follow, all of it (decision #848).
            if (Who.IsEnemy(creature)) state.LosesUnfollowed(creature, amount);
            return new[] { state };
        }
        var player = state.Player(creature);
        if (!Who.IsPlayer(creature) || player == null)
        {
            state.Unmodelled ??= $"{name} takes max HP from a creature whose max HP the simulator doesn't keep";
            return new[] { state };
        }
        if (player.Hp <= 0 || player.Died || player.MaxHp == int.MaxValue) return new[] { state };
        var newMax = player.MaxHp - amount;
        var states = newMax < player.Hp ? ProcDamagePlayer(state, owner, name, creature, player.Hp - newMax, SimProps.Unblockable | SimProps.Unpowered, noDealer: true, label: label) : new[] { state };
        foreach (var branch in states)
            if (branch.Player(creature) is { } after)
            {
                after.MaxHp = Math.Max(1, newMax);
                if (after.Hp > after.MaxHp) after.Hp = after.MaxHp;
            }
        return states;
    }

    /// <summary>
    /// Damage to <paramref name="player"/>'s Osty from a creature's proc (an enemy's Thorns as Osty attacks it), while he lives: CreatureCmd.Damage of
    /// him, so the damage math with him as its target; his player's block takes it first unless it's Unblockable (a pet's damage is blocked by its
    /// owner's block: GetDamageResults' target.PetOwner?.Creature, the blockRedirect result), BeforeDamageReceived, the HP-loss pipeline on him, his HP;
    /// then his result in the fight's log and told to the hooks (Necro Mastery's AfterCurrentHpChanged, AfterDamageGiven, AfterDamageReceived), and
    /// on beta the player's block result after it (DamageResults.AllResults: Reflect hits back what their block took); main has none. Logged with
    /// the damage, as every proc's is.
    /// </summary>
    public static IEnumerable<SimState> ProcDamageOsty(SimState state, int owner, string name, int player, decimal baseDamage, SimProps props, bool noDealer = false)
    {
        if (state.Player(player) is not { OstyHp: > 0 }) return new[] { state };
        var dealer = noDealer ? (int?)null : owner;
        var damage = new DamageCtx(dealer, Who.OstyOf(player), props, Card: null, Play: null);
        var modifiers = TermSources.Kept();
        var amount = (int)ModifyDamage(state, baseDamage, damage, captured: null, ref modifiers);
        state.LogFired(name, amount, owner);
        if (modifiers.List is { } changed) foreach (var (model, listener) in changed) model.AfterModifyingDamageAmount(state, listener, card: null);
        if (amount <= 0) return new[] { state };
        // BeforeDamageReceived first, then what it does worked out on what it left and applied (beta, v0.115.0: CreatureCmd.GetDamageResults again after
        // the hook, the HP-loss changes told as the results are applied; main tells each as it's made: MainRule.HpLossToldAsMade).
        var toldAsMade = (state.MainRules & MainRule.HpLossToldAsMade) != 0;
        foreach (var (model, listener) in Listeners(state)) model.BeforeDamageReceived(state, listener, damage, amount);
        var blocked = props.Has(SimProps.Unblockable) ? 0 : Math.Min(state.Player(player)!.Block, amount);
        var notes = default(HpLossNotes);
        var rest = amount - blocked;
        var lost = rest <= 0 ? 0 : Listeners(state).Count == 0 ? rest : Math.Max(0, (int)HpLossFor(state, damage, rest, out notes));
        if (blocked > 0)
        {
            var petOwner = state.MutablePlayer(player);
            petOwner.Block -= Math.Min(petOwner.Block, blocked);
        }
        TellHpLoss(state, notes);
        var hpBefore = state.Player(player)!.OstyHp;
        var ostyLost = OstyDrops(state, player, lost);
        // His result's WasFullyBlocked: not Unblockable, his player's block took some, no HP lost past the pipeline; the block redirect's the same.
        RecordOstyHit(state, player, props, ostyLost, fullyBlocked: !props.Has(SimProps.Unblockable) && blocked > 0 && lost == 0);
        if (!toldAsMade && blocked > 0) RecordDamageReceived(state, player, props, lost: 0, fullyBlocked: lost == 0);
        TellOstyHit(state, player, dealer, props, card: null, ostyLost, killed: hpBefore > 0 && lost >= hpBefore);
        // The block redirect's result (WasFullyBlocked: its player's block took some and Osty lost no HP).
        if (!toldAsMade && blocked > 0) PlayerDamaged(state, player, dealer, props, blocked, lost: 0, card: null, fullyBlocked: lost == 0, hpLost: 0);
        return new[] { state };
    }

    /// <summary>Card events a proc causes (Dark Embrace's draw...): each through every listener, as an indirect event.</summary>
    /// <param name="onEach">Called for each event that happens (each card drawn: a full hand or empty piles give fewer), before
    /// its listeners: a draw or energy tab counting its source's (decision #132).</param>
    /// <param name="card">The card each event is about, when known (a made card's class and type: Hook.AfterCardGeneratedForCombat's card).</param>
    public static IEnumerable<SimState> ProcCardEvent(SimState state, CardEvent cardEvent, int count, int player, bool indirect = true, Action<SimState>? onEach = null, SimCard? card = null, bool causedByEthereal = false, int? amount = null,
        SimCardPool? pool = null)
    {
        if (cardEvent == CardEvent.Drawn && state.HandLeftOut) return DrawLeftOut(state, player, count);
        // Your draws come from your draw pile (decision #90): which card matters.
        if (cardEvent == CardEvent.Drawn && DrawsStopped(state, player)) return DrawPrevented(state, player);
        if (cardEvent == CardEvent.Drawn && DrawsFromPile(state, player)) return DrawCards(state, player, count, indirect, onEach);
        // A teammate's from their piles' counts (decision #730): their hand's room and their piles bound them, and each joins their hand.
        if (cardEvent == CardEvent.Drawn && CountsPiles(state, player)) return DrawCountedCards(state, player, count, indirect, onEach);
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < count; i++) states = Then(states, branch => { onEach?.Invoke(branch); return FireCardEvent(branch, cardEvent, player, indirect, card, causedByEthereal: causedByEthereal, amount: amount, pool: pool); });
        return states;
    }

    /// <summary>
    /// A draw on a projection's later turn, which leaves your hand out (decision #304): it gives nothing the projection follows, as the turn's own hand draw.
    /// What it sets off, a listener may hear (decision #867).
    /// </summary>
    private static SimState[] DrawLeftOut(SimState state, int player, int count)
    {
        SkipHeard(state, SimModels.DrawTells, player, "a draw a projection leaves out", powerTold: null, draws: state.Player(player) is { } drawer ? Math.Min(count, RoomIn(drawer)) : 0, aDraw: true);
        return new[] { state };
    }

    /// <summary>
    /// The amount a draw or energy tab shows (decision #132): <paramref name="source"/>'s count of what it gave, one per card drawn
    /// or energy gained, when the event is the kind its tab counts; null otherwise.
    /// </summary>
    internal static Action<SimState>? TallyFor(string source, TabKind? tab, CardEvent cardEvent, int owner) =>
        (tab, cardEvent) is (TabKind.Draw, CardEvent.Drawn) or (TabKind.Energy, CardEvent.EnergyGained)
            ? branch => branch.LogAmount(source, amount: 1, owner)
            : null;

    /// <summary>
    /// One card event's bookkeeping and its listeners (AfterCardEvent), about <paramref name="card"/> when it's known (SimState.EventCard
    /// while they run; a card event inside a listener's sets its own and gives the outer one back). A draw's card is its profile
    /// (<paramref name="drawn"/>, SimState.DrawnCard: from the draw pile; null, a draw whose card isn't read), never an outer draw's.
    /// </summary>
    /// <param name="drawnId">For a draw: the drawn card's id in its owner's hand (SimState.DrawnCardId).</param>
    internal static List<SimState> FireCardEvent(SimState state, CardEvent cardEvent, int player, bool indirect, SimCard? card = null, SimDrawCard? drawn = null, bool causedByEthereal = false, int? amount = null,
        SimCardPool? pool = null, int drawnId = 0)
    {
        var outerCard = state.EventCard;
        var outerPool = state.EventPool;
        var outerDrawn = state.DrawnCard;
        var outerDrawnId = state.DrawnCardId;
        var outerLeftHand = state.DrawnCardLeftHand;
        state.EventCard = card;
        state.EventPool = pool;
        if (cardEvent == CardEvent.Drawn)
        {
            state.DrawnCard = drawn;
            state.DrawnCardId = drawnId;
            state.DrawnCardLeftHand = false;
        }
        CountEvent(state, cardEvent, player, amount);
        var was = state.IndirectNow;
        var outerEthereal = state.EtherealNow;
        state.IndirectNow = indirect || was;
        state.EtherealNow = causedByEthereal;
        List<SimState> after;
        // Hook.AfterCardDrawn: every listener's AfterCardDrawnEarly (Hellraiser's auto-play of a drawn Strike), then every listener's AfterCardDrawn. With
        // no early listener, the one pass as any card event's.
        if (cardEvent == CardEvent.Drawn && Listens(state, nameof(SimModel.AfterCardDrawnEarly)))
        {
            var early = Hook(state, nameof(SimModel.AfterCardDrawnEarly), (model, owner, branch) => model.AfterCardDrawnEarly(branch, owner, player));
            after = Then(early, branch => Hook(branch, nameof(SimModel.AfterCardEvent), (model, owner, listening) => model.AfterCardEvent(listening, owner, cardEvent, player)));
        }
        else after = Hook(state, nameof(SimModel.AfterCardEvent), (model, owner, branch) => model.AfterCardEvent(branch, owner, cardEvent, player)).ToList();
        foreach (var branch in after)
        {
            branch.IndirectNow = was;
            branch.EtherealNow = outerEthereal;
            branch.EventCard = outerCard;
            branch.EventPool = outerPool;
            branch.DrawnCard = outerDrawn;
            if (cardEvent != CardEvent.Drawn) continue;
            branch.DrawnCardId = outerDrawnId;
            branch.DrawnCardLeftHand = outerLeftHand;
        }
        return after;
    }

    /// <summary>Bookkeeping of one card event: the play's event counts, and the player's energy.</summary>
    internal static void CountEvent(SimState state, CardEvent cardEvent, int player, int? amount = null)
    {
        // The play's own events (Unceasing Top: a play that draws or creates nothing for its player); a teammate's draws and
        // cards (Huddle Up, Blade Symphony) aren't the player's.
        if (player == (state.CurrentPlay?.Owner ?? Who.You))
        {
            state.PlayEvents = state.PlayEvents.Add(cardEvent);
            state.LogFired(SimKeys.PlayEvent(cardEvent));
        }
        if (!Who.IsPlayer(player)) return;
        RecordCardEvent(state, cardEvent, player, amount); // the game's log has it before its After hook (decision #191)
        var simPlayer = state.MutablePlayer(player);
        if (cardEvent == CardEvent.Exhausted) simPlayer.ExhaustPile++;
        if (cardEvent == CardEvent.EnergySpent) simPlayer.Energy--;
        else if (cardEvent == CardEvent.EnergyGained) simPlayer.Energy++;
    }

    /// <summary>A player's turn counters (SimPlayer.Turn) by id.</summary>
    public static NamedCounts TurnOf(SimState state, int id) => state.Player(id)?.Turn ?? NamedCounts.Empty;
}
