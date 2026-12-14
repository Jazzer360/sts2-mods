using System.Collections.Immutable;
namespace SpireQoL.Sim;

/// <summary>
/// The Fool's arrows (ArrowCmd, decompile v0.114.0). A shot spends one of its player's available arrows before its attack (TryShootArrow:
/// AfterArrowShot runs even with none, Covering Fire), then impales its target after the attack (ImpaleTarget: the shooter's Impaled on it, applied
/// where they have none, the arrow added, AfterArrowImpaled), and a target the attack killed lets the arrow go at once. Impaled is read from its code
/// (decision #477): one copy per applier (InstancedPerApplier), each with its own arrows (its data's list, by count) and hit counter; its applier's
/// powered hits from their cards count it down and pull an arrow out at 0 (AfterDamageReceived), its owner's death pulls every one out (AfterDeath),
/// and Recall, Uproot and Wrest pull every arrow of their player's out. Each arrow that comes out is its owner's to shoot again (RetrieveArrow) and
/// sets off AfterArrowDislodged (Yah, Twine).
/// </summary>
public sealed record ShootAction : SimAction;

/// <summary>The shot's arrow impales the play's target, after the shot's attack (ArrowCmd.ImpaleTarget).</summary>
public sealed record ImpaleAction : SimAction;

/// <summary>Every arrow of the play's player in the play's target comes out (Recall, Uproot, Wrest: ArrowCmd.DislodgeArrow while impaled by theirs).</summary>
public sealed record DislodgeAllAction : SimAction;

public static partial class SimEngine
{
    /// <summary>The Fool's arrows in a creature (ImpaledPower: a copy for each player whose arrows are in it).</summary>
    public static readonly PowerId Impaled = PowerId.Impaled;

    /// <summary>The creature is impaled by anyone's arrow (ArrowCmd.CreatureIsImpaledByArrow: it has Impaled).</summary>
    public static bool IsImpaled(SimState state, int enemy) => PowersOf(state, enemy).Has(Impaled);

    /// <summary>
    /// Impaled as read from its code (decision #477), its own count of the arrows in it (the list ArrowCmd.DislodgeArrow takes from: its
    /// DislodgeArrowStep's), and its hit counter (the field its hook sets back just before it pulls an arrow out: HitCounter = 3; null where none is);
    /// null where it isn't read (a game whose Impaled the reader doesn't read whole, or none: main's).
    /// </summary>
    internal static (ReadModel Model, string Arrows, string? Counter)? ImpaledRead()
    {
        var model = SimModels.Get(Impaled.Name) as ReadModel;
        if (model is not { HasCopies: true }) return null;
        string? arrows = null, counter = null;
        foreach (var program in model.Spec.Hooks)
            for (var i = 0; i < program.Steps.Count; i++)
            {
                var dislodge = program.Steps[i] as DislodgeArrowStep;
                if (dislodge == null) continue;
                arrows ??= dislodge.Arrows;
                if (i > 0 && program.Steps[i - 1] is StoreFieldStep reset) counter ??= reset.Field;
            }
        return arrows == null ? null : (model, arrows, counter);
    }

    /// <summary>The creature is impaled by a player's arrow (ArrowCmd.CreatureIsImpaledByPlayersArrow: a copy of Impaled that player applied).</summary>
    public static bool IsImpaledBy(SimState state, int enemy, int player)
    {
        if (!IsImpaled(state, enemy)) return false;
        var impaledRead = ImpaledRead();
        if (impaledRead == null)
        {
            state.Unmodelled ??= "whose arrows are in a creature: Impaled isn't read from its code";
            return false;
        }
        var impaled = impaledRead.Value;
        return impaled.Model.CopiesAppliedBy(state, enemy, player).Count > 0;
    }

    private static void RunShoot(BranchSet branches)
    {
        branches.Each(branch =>
        {
            var target = branch.CurrentPlay?.Target ?? Who.None;
            var shooter = branch.CurrentPlay?.Owner ?? Who.You;
            branch.ArrowAwayAt = Who.None;
            var hasArrow = branch.Player(shooter) is { Arrows: > 0 } && branch.Enemy(target) is { Alive: true };
            if (hasArrow)
            {
                branch.MutablePlayer(shooter).Arrows--;
                branch.ArrowAwayAt = target;
            }
            // Its result, for what the card does only when the shot had an arrow (Hobbling Shot's debuffs: ShotHadArrowCondition).
            branch.PlayTests = branch.PlayTests.With(ShotKey, hasArrow ? 1 : 2);
            // At a dead target nothing is shot (ArrowCmd.ShootArrowAtTarget returns before TryShootArrow): no one is told.
            if (branch.Enemy(target) is { Alive: false }) return new[] { branch };
            return Hook(branch, nameof(SimModel.AfterArrowShot), (model, owner, copy) => model.AfterArrowShot(copy, owner, shooter));
        });
    }

    /// <summary>
    /// ArrowCmd.ImpaleTarget, after the shot's attack: the shooter's Impaled on the target (PowerCmd.Apply of one, by the shooter, where they have none
    /// there: its listeners told), the arrow added to it (AddArrow), then Hook.AfterArrowImpaled. A target the attack killed is out of the fight
    /// (CreatureCmd.Kill, inside the attack): nothing lands on it (Creature.CanReceivePowers), yet the arrow is added to the instance made for it, the
    /// hook told, and the arrow pulled straight out again (DislodgeArrow): its shooter's to shoot, AfterArrowDislodged told.
    /// </summary>
    private static void RunImpale(BranchSet branches)
    {
        branches.Each(branch =>
        {
            var target = branch.ArrowAwayAt;
            branch.ArrowAwayAt = Who.None;
            var enemy = branch.Enemy(target);
            if (enemy == null) return new[] { branch };
            var shooter = branch.CurrentPlay?.Owner ?? Who.You;
            if (!enemy.Alive)
            {
                var told = Hook(branch, nameof(SimModel.AfterArrowImpaled), (model, owner, hooked) => model.AfterArrowImpaled(hooked, owner, target, shooter));
                return Then(told.ToList(), after =>
                {
                    if (after.Player(shooter) == null) return new[] { after };
                    after.MutablePlayer(shooter).Arrows++;
                    Raise(after, CardEvent.ArrowDislodged, shooter);
                    return DrainPending(after);
                });
            }
            var impaledRead = ImpaledRead();
            if (impaledRead == null)
            {
                branch.Unmodelled ??= "an arrow impales a creature: Impaled isn't read from its code";
                return new[] { branch };
            }
            var impaled = impaledRead.Value;
            var applied = impaled.Model.CopiesAppliedBy(branch, target, shooter).Count > 0
                ? new[] { branch }
                : ApplyAndTell(branch, shooter, target, Impaled, amount: 1, debuff: false);
            return Then(applied.ToList(), withPower =>
            {
                if (impaled.Model.CopiesAppliedBy(withPower, target, shooter) is [var copy, ..])
                    impaled.Model.SetCopyField(withPower, target, copy, impaled.Arrows, FieldsOf(withPower, target)[impaled.Model.CopyFieldKey(copy, impaled.Arrows)] + 1);
                return Hook(withPower, nameof(SimModel.AfterArrowImpaled), (model, owner, hooked) => model.AfterArrowImpaled(hooked, owner, target, shooter));
            });
        });
    }

    /// <summary>
    /// Recall's, Uproot's and Wrest's loop (while ArrowCmd.CreatureIsImpaledByPlayersArrow(target, player): ArrowCmd.DislodgeArrow(target, player)): each
    /// arrow of the play's player in its target out, the copy of Impaled holding them gone with the last (ImpaledPower.RemoveIfNoArrows).
    /// </summary>
    private static void RunDislodgeAll(BranchSet branches) =>
        branches.Each(branch =>
        {
            var play = branch.CurrentPlay;
            if (play is not { Target: >= 0 } || !IsImpaled(branch, play.Target)) return new[] { branch };
            var impaledRead = ImpaledRead();
            if (impaledRead == null)
            {
                branch.Unmodelled ??= "arrows pulled out of a creature: Impaled isn't read from its code";
                return new[] { branch };
            }
            var impaled = impaledRead.Value;
            var copies = impaled.Model.CopiesAppliedBy(branch, play.Target, play.Owner);
            if (copies.Count == 0) return new[] { branch };
            var copy = copies[0];
            var arrows = FieldsOf(branch, play.Target)[impaled.Model.CopyFieldKey(copy, impaled.Arrows)];
            for (var i = 0; i < arrows; i++) DislodgeArrow(branch, play.Target, impaled.Model, copy, impaled.Arrows);
            impaled.Model.RemoveCopy(branch, play.Target, copy);
            return DrainPending(branch);
        });

    /// <summary>
    /// ArrowCmd.DislodgeArrow of a copy of Impaled (decision #477): its first arrow taken off (its own count one less), Hook.AfterArrowDislodged told for the
    /// arrow's owner (its applier's player) once the hit or the action it's inside is over (Raise), and the arrow theirs to shoot again (RetrieveArrow).
    /// Nothing where it holds none.
    /// </summary>
    internal static void DislodgeArrow(SimState state, int holder, ReadModel impaled, int copy, string arrows)
    {
        var count = FieldsOf(state, holder)[impaled.CopyFieldKey(copy, arrows)];
        if (count <= 0) return;
        impaled.SetCopyField(state, holder, copy, arrows, count - 1);
        var owner = impaled.CopyApplier(state, holder, copy);
        if (!Who.IsPlayer(owner) || state.Player(owner) == null) return;
        state.MutablePlayer(owner).Arrows++;
        Raise(state, CardEvent.ArrowDislodged, owner);
    }

    /// <summary>
    /// How many of your card's plays, from the first, start with <paramref name="target"/> still Impaled (by anyone's arrow where
    /// <paramref name="byAnyone"/>, else by yours) while each play hits it <paramref name="hitsPerPlay"/> times (Ki Hop: KiHop.OnPlay checks wasImpaled
    /// before its hit), run through Impaled's read model (decision #479): each play of <paramref name="card"/> is your powered hits on it from the board
    /// <paramref name="board"/> holds (its copies of Impaled as read), which its AfterDamageReceived counts down, pulling your arrow out at 0 and the copy
    /// with your last. A teammate's copy keeps it Impaled whatever you hit. Null where it isn't known (Impaled not read, a play that branches).
    /// </summary>
    public static int? PlaysStartingImpaled(SimState board, int target, bool byAnyone, SimCard card, int hitsPerPlay, int plays)
    {
        if (ImpaledRead() == null) return null;
        var state = board.Clone();
        for (var playIndex = 0; playIndex < plays; playIndex++)
        {
            if (!(byAnyone ? IsImpaled(state, target) : IsImpaledBy(state, target, Who.You))) return playIndex;
            if (playIndex == plays - 1 || hitsPerPlay <= 0) break;
            var hits = new AttackAction(hitsPerPlay, SimPlay.Target.Single, new DamageSpec(Base: 1, SimProps.Move));
            // One play at a time (its PlayCount 1: the replays are this loop's).
            var script = new SimScript { Name = card.Name, Actions = { new CardPlayAction(new SimCardPlay(card, Who.You, target, PlayIndex: 0, PlayCount: 1, AutoPlay: false), new SimAction[] { hits }) } };
            RunScriptTo(state, script, out var after, out var truncated);
            if (truncated || after is not [{ Unmodelled: null }]) return null;
            state = after[0];
        }
        return plays;
    }


    // ------------------------------------------------------------------ events raised inside damage

    /// <summary>
    /// A card event raised where hooks can't branch (inside a hit or a death: an arrow knocked loose), run once the hit or action
    /// is over (DrainPending).
    /// </summary>
    /// <param name="source">The model raising it, when its tab counts what it gives (a draw or energy tab: decision #132).</param>
    internal static void Raise(SimState state, CardEvent cardEvent, int player, int count = 1, string? source = null, int? amount = null)
    {
        // The same event for the same player from the same source raised just before adds up (one entry); anything raised between them keeps them
        // apart, each told in its place (decision #835).
        if (state.Pending.Length > 0 && state.Pending[^1] is PendingEvent last && last.Event == cardEvent && last.Player == player && last.Source == source
            && last.Amount == amount)
        {
            state.Pending = state.Pending.SetItem(state.Pending.Length - 1, last with { Count = last.Count + count });
            return;
        }
        state.Pending = state.Pending.Add(new PendingEvent(cardEvent, player, source, count) { Amount = amount });
    }

    /// <summary>
    /// The HPs a creature joining now can start with (decision #597: Creature.SetUniqueMonsterHpValue, as CombatState.CreateCreature makes it), as indexes
    /// into <paramref name="hps"/>: a value of its monster's range no enemy in the fight has as its max HP (each compared before the multiplayer scaling,
    /// with the max HP after it, as the game compares them), or the whole range when none is left (Rng.NextInt over it). In the fight: the living (not
    /// escaped), the dead their powers keep there, and <paramref name="dying"/>, whose death adds it (removed only after its AfterDeath); one its death
    /// added before it doesn't count where it was made before them (SimSpawn.UniqueFromEarlier false: Surprise's Fat Gremlin). With the range read
    /// (SimSpawn.RangeHp) every enemy counts, so a death in the turn frees its value; without it (a state written before it), the values the board left
    /// free stand in for it (SimSpawn.Hp), and only the creatures that joined in the simulation count. <paramref name="rolled"/>: an enemy in the fight
    /// whose max HP is a roll (decision #593), so which values are free isn't known, where the range has more than one.
    /// </summary>
    internal static List<int> JoiningHps(SimState state, SimSpawn spawn, int? dying, out IReadOnlyList<int> hps, out SimEnemy? rolled)
    {
        var whole = spawn.RangeHp != null;
        hps = spawn.RangeHp ?? spawn.Hp;
        var raw = whole ? spawn.RangeRawHp ?? hps : spawn.RawHp ?? hps;
        rolled = null;
        var taken = new HashSet<int>();
        foreach (var enemy in state.Enemies)
        {
            if (!(enemy.Alive && !enemy.Escaped || enemy.KeptDead || enemy.Id == dying)) continue;
            // The board's, left out by the adapter already (a state written without the range).
            if (!whole && enemy.AddedBy == null) continue;
            if (!spawn.UniqueFromEarlier && dying != null && enemy.AddedBy == dying) continue;
            // One whose max HP was a roll when its HP was set (Fur Coat's 1: decision #594) keeps it one.
            if (enemy.HpRolled || enemy.AddedBy != null && enemy.MaxHp == null) rolled ??= enemy;
            else if (enemy.MaxHp is { } maxHp) taken.Add(maxHp);
        }
        if (hps.Count <= 1) rolled = null;
        var free = new List<int>(hps.Count);
        for (var i = 0; i < hps.Count; i++) if (!taken.Contains(raw[i])) free.Add(i);
        if (free.Count == 0) for (var i = 0; i < hps.Count; i++) free.Add(i);
        return free;
    }

    /// <summary>
    /// Whether a creature joining now holds a next move that can transition away (decision #830: what a stun on it asks, SimEngine.StunTakes), as
    /// CreatureCmd.Add leaves it on both branches: on the enemies' turn the move a new monster holds before its first roll; on the players' turn its
    /// first move, which CombatManager.AfterCreatureAdded rolls as it joins (CombatState.CurrentSide == Player). Null where its spawn didn't read it.
    /// </summary>
    internal static bool? JoinsCanTransitionAway(SimState state, SimSpawn spawn) =>
        state.EnemiesSideNow ? spawn.UnrolledCanTransitionAway : spawn.RolledCanTransitionAway;

    /// <summary>
    /// A creature an enemy's death adds (SimEnemy.Spawns, the next of its source's: Infested's Wrigglers, Stock's next Axebot, Surprise's gremlins),
    /// with the next id (the adapter numbers enemies in the game's order, so a creature added last is next), a branch per HP it can start with, each
    /// its share (Creature.SetUniqueMonsterHpValue: one made as it's added has none the creatures its death added before it joined with, unless
    /// none is left: SimSpawn.UniqueFromEarlier). It joins doing nothing this turn (its first move attacks no one: SpawnTests), hittable at once:
    /// later hits in the same play and random targets count it.
    /// </summary>
    internal static IEnumerable<SimState> Spawn(SimState state, PendingSpawn pending)
    {
        var spawn = pending.Of(state.Enemy(pending.Dead));
        if (spawn == null) return new[] { state };
        if (spawn.Unread != null || spawn.Hp.Count == 0)
        {
            state.Unmodelled ??= $"a creature {state.Enemy(pending.Dead)!.Name}'s death adds isn't read ({spawn.Unread ?? "no HP"})";
            return new[] { state };
        }
        // Read with its source's amount on the board (Stock's next Axebot): asked as the death runs (decision #315), another amount isn't the creature read.
        if (spawn.ReadAtAmount is { } readAt && state.Enemy(pending.Dead)!.Powers[pending.Source] != readAt)
        {
            state.Unmodelled ??= $"a creature {state.Enemy(pending.Dead)!.Name}'s death adds was read with its {pending.Source.Name} at {readAt}, now {state.Enemy(pending.Dead)!.Powers[pending.Source]}";
            return new[] { state };
        }
        // Creature.SetUniqueMonsterHpValue leaves out the max HP of every creature on its side: one whose HP is a roll (decision #593) leaves which
        // values are free unknown.
        var free = JoiningHps(state, spawn, pending.Dead, out var hps, out var rolled);
        if (rolled != null)
        {
            // One whose max HP was a roll when its HP was set (Fur Coat's 1: decision #594) keeps it one.
            if (!HpRollRead(state, rolled, $"a {spawn.Name} joining takes an HP none on its side has"))
                state.Unmodelled ??= $"the max HP of {rolled.Name} is a roll, and a {spawn.Name} joining takes an HP none on its side has";
            return new[] { state };
        }
        var weight = state.Weight / free.Count;
        var added = free.Select((index, place) =>
        {
            var copy = state.Branch(last: place == free.Count - 1);
            copy.Weight = weight;
            var inSlot = JoinsSlot(copy, spawn.Slot);
            copy.Enemies.Add(new SimEnemy
            {
                Id = copy.NextEnemyId(), Name = spawn.Name, Monster = spawn.Monster ?? "", Hp = hps[index], Powers = SpawnPowers(copy, spawn.Powers),
                AddedBy = pending.Dead, InSlot = inSlot, Fields = spawn.Fields, NextMoveId = spawn.NextMoveId, MaxHp = hps[index], Spawns = spawn.Spawns,
                CanTransitionAway = JoinsCanTransitionAway(copy, spawn),
            });
            return copy;
        }).ToList();
        var joined = Then(added, branch => AddedToCombat(branch, branch.Enemies[^1].Id, spawn.JoinUnread, spawn.JoinPowers));
        // The orders of the same starting HPs among interchangeable creatures are one (decision #580): the merge after this spawn (DrainPending's Then)
        // makes Infested's 120 orders of four HPs the 5 sets of them.
        for (var i = 0; i < joined.Count; i++) InterchangeableInHpOrder(joined[i], pending.Dead);
        return joined;
    }

    /// <summary>
    /// The creatures <paramref name="dead"/>'s death added that are interchangeable (SimEnemy.SameButHp: the same monster, powers, fields, moves and
    /// spawns, each joined untouched at the HP it started with) given their starting HPs in the enemies' order, lowest first (decision #580). Each
    /// starting HP is a branch, its share (decision #276): Infested's four Wrigglers 5 × 4 × 3 × 2 orders of 17 to 21, which never merged, so each later
    /// random hit (a Lightning orb) split all 120. Which of them holds which HP tells them apart only through their place in that order: a random target
    /// is any of them alike, and an attack on every enemy hits each the same, one after another. The order matters only where one's death changes what
    /// a later hit in the same pass does to another of them, through a power on them that listens to a death (Crab Rage: an ally's death gives it block);
    /// a group with such a power keeps every order. What's shown per enemy is for the creatures on the board (none of these): their HP, death chances and
    /// aims are unchanged, and the outcomes' HP lost, deaths and chances are the same over the sets as over the orders (SpawnOrderTests).
    /// </summary>
    private static void InterchangeableInHpOrder(SimState state, int dead)
    {
#if DEBUG
        if (KeepsSpawnOrders) return;
#endif
        var enemies = state.Enemies;
        var joined = enemies[^1];
        if (joined.AddedBy != dead) return;
        foreach (var entry in joined.Powers.Items)
            if (SimModels.Get(entry.Name.Name) is { } model && model.Overrides(nameof(SimModel.AfterDeath))) return;
        int count = 0, inOrder = 0, last = int.MinValue;
        for (var i = 0; i < enemies.Count; i++)
        {
            if (enemies[i].AddedBy != dead || !enemies[i].SameButHp(joined)) continue;
            count++;
            if (enemies[i].Hp >= last) inOrder++;
            last = enemies[i].Hp;
        }
        if (count < 2 || inOrder == count) return;
        var places = new int[count];
        var hps = new int[count];
        count = 0;
        for (var i = 0; i < enemies.Count; i++)
        {
            if (enemies[i].AddedBy != dead || !enemies[i].SameButHp(joined)) continue;
            places[count] = i;
            hps[count++] = enemies[i].Hp;
        }
        Array.Sort(hps);
        for (var i = 0; i < count; i++)
        {
            if (state.Enemies[places[i]].Hp == hps[i]) continue;
            var enemy = state.MutableEnemyAt(places[i]);
            enemy.Hp = hps[i];
            enemy.MaxHp = hps[i];
        }
    }

#if DEBUG
    /// <summary>
    /// The test switch that keeps every order of interchangeable creatures' starting HPs apart (decision #580: SpawnOrderTests compares the outcomes with
    /// and without it), for what runs inside the using alone (an AsyncLocal, as SimState.Guarding's). The Debug build only.
    /// </summary>
    internal static bool KeepsSpawnOrders => _keepingSpawnOrders > 0 && KeepSpawnOrdersHere.Value;

    private static readonly AsyncLocal<bool> KeepSpawnOrdersHere = new();

    private static int _keepingSpawnOrders;

    /// <summary>Every order kept for what runs inside the using (a test's own runs), merged again after.</summary>
    internal static IDisposable KeepingSpawnOrders()
    {
        Interlocked.Increment(ref _keepingSpawnOrders);
        KeepSpawnOrdersHere.Value = true;
        return new SpawnOrdersMerged();
    }

    private sealed class SpawnOrdersMerged : IDisposable
    {
        public void Dispose()
        {
            KeepSpawnOrdersHere.Value = false;
            Interlocked.Decrement(ref _keepingSpawnOrders);
        }
    }
#endif

    /// <summary>
    /// Hook.AfterCreatureAddedToCombat (CreatureCmd.Add, once the creature has joined and set itself up): every listener told in their order, each on
    /// the states the ones before it left (Philosopher's Stone's Strength on the enemy, read from its code). A listener the simulator doesn't run
    /// there (<paramref name="unread"/>: the adapter's SimSpawn.JoinUnread) makes what follows unknown; Fur Coat's 1 HP is read (decision #594). The
    /// fight's own listeners come last, as CombatState's listener order has them (its modifiers, a Dread act's dominion): each power they give the
    /// creature (<paramref name="fightPowers"/>: SimSpawn.JoinPowers, decision #695) lands applied by no one, heard as any application is, unless the
    /// creature has the power that keeps it off as that listener runs (decision #701: Waterfall Giant's dominion gives no Minion Explosive), tested on
    /// each branch.
    /// </summary>
    internal static IEnumerable<SimState> AddedToCombat(SimState state, int creature, string? unread = null, IReadOnlyList<SimJoinPower>? fightPowers = null)
    {
        if (unread != null) state.Unmodelled ??= unread;
        IEnumerable<SimState> states = new[] { state };
        foreach (var (model, owner) in Listeners(state))
        {
            if (!model.Overrides(nameof(SimModel.AfterCreatureAddedToCombat))) continue;
            states = Then(states.ToList(), branch => model.AfterCreatureAddedToCombat(branch, owner, creature));
        }
        if (fightPowers != null)
            foreach (var given in fightPowers)
                states = Then(states.ToList(), branch => given.Without is { } without && PowersOf(branch, creature).Has(without)
                    ? new[] { branch }
                    : ApplyAndTell(branch, Who.None, creature, given.Power, given.Amount, SimModels.IsDebuffAt(given.Power, given.Amount)));
        return states;
    }

    /// <summary>
    /// The powers a creature added to the fight gives itself (its AfterAddedToRoom's PowerCmd.Apply, each a new one on an enemy): in a fight of
    /// more than one player, each scaled for the players as PowerCmd.Apply scales it (SimModels.ScaledForPlayers, read from its class's code).
    /// </summary>
    private static PowerSet SpawnPowers(SimState state, PowerSet powers)
    {
        if (state.Teammates.Count == 0) return powers;
        var scaled = powers;
        foreach (var entry in powers.Items) scaled = scaled.With(entry.Name, SimModels.ScaledForPlayers(state, entry.Name, entry.Amount), entry.Data);
        return scaled;
    }

    /// <summary>
    /// What was raised during a hit or an action, told in the order it was raised, each with what it sets off before the next (decision #835), as the
    /// game tells each as it's raised: a power's listeners (Hook.AfterPowerAmountChanged), a card made into a draw pile, a card event through every
    /// listener, a creature a death adds (CreatureCmd.Add inside its Hook.AfterDeath). A death whose creatures are still to join is still being told
    /// (SimEnemy.DeathBeingTold: its powers stay on it in the fight until its AfterDeath is over), so what's told before they join (Gremlin Horn's draw
    /// on a Phrog Parasite's death, its Speedster's hit, a death that sets off: Infested comes after the relic in the game's listener order) finds the
    /// fight held open by its powers (Infested's ShouldStopCombatFromEnding) and the creatures not there yet.
    /// </summary>
    internal static IEnumerable<SimState> DrainPending(SimState state)
    {
        if (!state.HasPending) return new[] { state };
        var raised = state.Pending;
        state.Pending = ImmutableArray<PendingRaised>.Empty;
        foreach (var item in raised)
            if (item is PendingSpawn spawn && state.Enemy(spawn.Dead) is { DeathBeingTold: false }) state.MutableEnemy(spawn.Dead)!.DeathBeingTold = true;
        var states = new List<SimState> { state };
        for (var i = 0; i < raised.Length; i++)
        {
            var item = raised[i];
            if (item is PendingSpawn spawn)
            {
                // The creatures a death brings in come whatever else ended: they can keep the fight going. Its death is told once its last has joined.
                states = Then(states, branch => Spawn(branch, spawn));
                if (!LaterSpawnOf(raised, i, spawn.Dead))
                    foreach (var branch in states)
                        if (branch.Enemy(spawn.Dead) is { DeathBeingTold: true }) branch.MutableEnemy(spawn.Dead)!.DeathBeingTold = false;
            }
            else if (item is PendingDeaths deaths)
            {
                // The deaths after one that added creatures, told once they've joined, whatever else ended.
                foreach (var branch in states) DeathsAfterTheyJoined(branch, deaths.MainDied);
            }
            else
            {
                // A hit that ended the fight: what it raised reaches no one (each is a combat hook's dispatch or a command that returns once the fight
                // is ending, its guard at its start: AfterArrowDislodged, AfterPowerAmountChanged, a card made; decisions #301, #469).
                if (states.TrueForAll(FightOver)) continue;
                states = Then(states, TellRaised(item));
            }
            // What it set off, told before the next thing raised with it.
            if (states.Exists(branch => branch.HasPending)) states = Then(states, DrainPending);
        }
        return states;
    }

    /// <summary>Whether a creature <paramref name="dead"/>'s death adds was raised after the <paramref name="at"/>th.</summary>
    private static bool LaterSpawnOf(ImmutableArray<PendingRaised> raised, int at, int dead)
    {
        for (var i = at + 1; i < raised.Length; i++)
            if (raised[i] is PendingSpawn later && later.Dead == dead) return true;
        return false;
    }

    /// <summary>One thing raised told on a branch: a power's listeners, a card made into a draw pile, or a card event through every listener.</summary>
    private static Func<SimState, IEnumerable<SimState>> TellRaised(PendingRaised item)
    {
        switch (item)
        {
            case PendingPower (var power, var amount, var applier, var target, var debuff):
                return branch => Tell(branch, power, amount, applier, target, debuff);
            case PendingMade made:
                return branch => MadeIntoDrawPile(branch, made);
            case PendingEvent raisedEvent:
            {
                var (cardEvent, player, source, count) = raisedEvent;
                var tally = source != null && SimModels.Get(source) is { } model ? TallyFor(model.Name, model.Tab, cardEvent, player) : null;
                // An arrow knocked loose is heard with the play in progress as its source (Epic Retrieval's energy, read from its code as a card listener:
                // decision #529).
                return branch => ProcCardEvent(branch, cardEvent, count, player, indirect: false, tally, amount: raisedEvent.Amount);
            }
            default:
                throw new InvalidOperationException($"nothing tells a {item.GetType().Name} raised");
        }
    }
}
