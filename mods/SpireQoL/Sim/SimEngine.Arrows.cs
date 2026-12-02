using System.Collections.Immutable;
namespace SpireQoL.Sim;

/// <summary>
/// The Fool's arrows (ArrowCmd, decompile v0.113.1). A shot spends one of your available arrows before its attack
/// (TryShootArrow: AfterArrowShot runs even with none, Covering Fire), then impales its target after the attack (ImpaleTarget:
/// your Impaled on it, the arrow added, AfterArrowImpaled), and a target the attack killed lets the arrow go at once. Your
/// Impaled on an enemy ("ImpaledPower": Amount = your arrows in it, Data = its HitCounter) loses an arrow every third powered hit
/// of yours (ImpaledPower.AfterDamageReceived) and all of them when it dies (AfterDeath); Recall, Uproot and Wrest pull every one
/// out. Each arrow that comes loose is yours to shoot again (RetrieveArrow) and sets off AfterArrowDislodged (Yah, Twine).
/// Teammates' arrows in an enemy are "ImpaledPowerOther": they make it Impaled and go back to them when it dies (their hit counter
/// isn't kept).
/// </summary>
public sealed record ShootAction : SimAction;

/// <summary>The shot's arrow impales the play's target, after the shot's attack (ArrowCmd.ImpaleTarget).</summary>
public sealed record ImpaleAction : SimAction;

/// <summary>Every arrow of yours in the play's target comes out (Recall, Uproot, Wrest: ArrowCmd.DislodgeArrow while impaled).</summary>
public sealed record DislodgeAllAction : SimAction;

public static partial class SimEngine
{
    /// <summary>Your arrows in an enemy (ImpaledPower), and a teammate's (the simulator's own entry: ImpaledPowerOther).</summary>
    public static readonly PowerId Impaled = PowerId.Impaled, ImpaledOther = new("ImpaledPowerOther");

    /// <summary>The enemy is impaled by anyone's arrow (ArrowCmd.CreatureIsImpaledByArrow).</summary>
    public static bool IsImpaled(SimState state, int enemy)
    {
        var powers = PowersOf(state, enemy);
        return powers.Has(Impaled) || powers.Has(ImpaledOther);
    }

    private static void RunShoot(BranchSet branches)
    {
        branches.Each(branch =>
        {
            var target = branch.CurrentPlay?.Target ?? Who.None;
            branch.ArrowAwayAt = Who.None;
            var hasArrow = branch.You.Arrows > 0 && branch.Enemy(target) is { Alive: true };
            if (hasArrow)
            {
                branch.You.Arrows--;
                branch.ArrowAwayAt = target;
            }
            // Its result, for what the card does only when the shot had an arrow (Hobbling Shot's debuffs: ShotHadArrowCondition).
            branch.PlayTests = branch.PlayTests.With(ShotKey, hasArrow ? 1 : 2);
            return Hook(branch, nameof(SimModel.AfterArrowShot), (model, owner, copy) => model.AfterArrowShot(copy, owner, Who.You));
        });
    }

    private static void RunImpale(BranchSet branches)
    {
        branches.Each(branch =>
        {
            var target = branch.ArrowAwayAt;
            branch.ArrowAwayAt = Who.None;
            if (branch.Enemy(target) is not { } enemy) return new[] { branch };
            var powers = enemy.Powers;
            enemy.Powers = powers.Has(Impaled) ? powers.With(Impaled, powers[Impaled] + 1) : powers.With(Impaled, amount: 1, data: 3);
            var states = Hook(branch, nameof(SimModel.AfterArrowImpaled), (model, owner, copy) => model.AfterArrowImpaled(copy, owner, target, Who.You));
            // Killed by the shot's own attack: the arrow comes straight out.
            return Then(states.ToList(), copy => copy.Enemy(target) is { Alive: false } ? Dislodge(copy, target, count: 1) : new[] { copy });
        });
    }

    private static void RunDislodgeAll(BranchSet branches) =>
        branches.Each(branch => branch.CurrentPlay?.Target is { } target && target >= 0 ? Dislodge(branch, target, PowerOn(branch, target, Impaled)) : new[] { branch });

    /// <summary>Arrows of yours out of an enemy (ArrowCmd.DislodgeArrow): back to you, each through AfterArrowDislodged.</summary>
    internal static IEnumerable<SimState> Dislodge(SimState state, int enemy, int count)
    {
        count = Math.Min(count, PowerOn(state, enemy, Impaled));
        if (count <= 0) return new[] { state };
        TakeArrows(state, enemy, count);
        return ProcCardEvent(state, CardEvent.ArrowDislodged, count, Who.You, indirect: false);
    }

    /// <summary>
    /// How many of a card's plays, from the first, start with the target still Impaled while each play hits it
    /// <paramref name="hitsPerPlay"/> times (Ki Hop: KiHop.OnPlay checks wasImpaled before its hit). Your powered hits count your
    /// Impaled down from <paramref name="counter"/>; at 0 one of your arrows comes loose and it starts again at 3, and the power
    /// goes with your last arrow (ImpaledPower.AfterDamageReceived). A teammate's arrow keeps it Impaled whatever you hit.
    /// </summary>
    public static int PlaysStartingImpaled(bool teammateArrow, int yourArrows, int counter, int hitsPerPlay, int plays)
    {
        if (teammateArrow) return plays;
        if (yourArrows <= 0) return 0;
        counter = Math.Max(1, counter);
        var arrows = yourArrows;
        for (var playIndex = 0; playIndex < plays; playIndex++)
        {
            if (arrows <= 0) return playIndex;
            for (var hit = 0; hit < hitsPerPlay && arrows > 0; hit++)
            {
                if (--counter > 0) continue;
                counter = 3;
                arrows--;
            }
        }
        return plays;
    }

    /// <summary>Takes arrows out of an enemy's Impaled (gone with the last) and gives them back to you.</summary>
    internal static void TakeArrows(SimState state, int enemy, int count)
    {
        var powers = PowersOf(state, enemy);
        var left = powers[Impaled] - count;
        SetPowers(state, enemy, left > 0 ? powers.With(Impaled, left) : powers.Without(Impaled));
        state.You.Arrows += count;
    }

    // ------------------------------------------------------------------ events raised inside damage

    /// <summary>
    /// A card event raised where hooks can't branch (inside a hit or a death: an arrow knocked loose), run once the hit or action
    /// is over (DrainPending).
    /// </summary>
    /// <param name="source">The model raising it, when its tab counts what it gives (a draw or energy tab: decision #132).</param>
    internal static void Raise(SimState state, CardEvent cardEvent, int player, int count = 1, string? source = null)
    {
        // The same event for the same player from the same source adds up (one entry, in the order first raised).
        for (var i = 0; i < state.Pending.Length; i++)
        {
            var pending = state.Pending[i];
            if (pending.Event != cardEvent || pending.Player != player || pending.Source != source) continue;
            state.Pending = state.Pending.SetItem(i, pending with { Count = pending.Count + count });
            return;
        }
        state.Pending = state.Pending.Add(new PendingEvent(cardEvent, player, source, count));
    }

    /// <summary>
    /// A creature an enemy's death adds (SimEnemy.Spawns, the next of its source's: Infested's Wrigglers, Stock's next Axebot, Surprise's gremlins),
    /// with the next id (the adapter numbers enemies in the game's order, so a creature added last is next), a branch per HP it can start with, each
    /// its share (Creature.SetUniqueMonsterHpValue: one made as it's added has none the creatures its death added before it joined with, unless
    /// none is left: SimSpawn.UniqueFromEarlier). It joins doing nothing this turn (its first move attacks no one: SpawnTests), hittable at once:
    /// later hits in the same play and random targets count it.
    /// </summary>
    internal static IEnumerable<SimState> Spawn(SimState state, PendingSpawn pending)
    {
        if (pending.Of(state.Enemy(pending.Dead)) is not { } spawn) return new[] { state };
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
        var raw = spawn.RawHp ?? spawn.Hp;
        var taken = spawn.UniqueFromEarlier ? state.Enemies.Where(enemy => enemy.AddedBy == pending.Dead).Select(enemy => enemy.Hp).ToHashSet() : null;
        var free = Enumerable.Range(0, spawn.Hp.Count).Where(index => taken?.Contains(raw[index]) != true).ToList();
        if (free.Count == 0) free = Enumerable.Range(0, spawn.Hp.Count).ToList();
        var added = free.Select((index, place) =>
        {
            var copy = place == free.Count - 1 ? state : state.Clone();
            copy.Weight = state.Weight / free.Count;
            var inSlot = JoinsSlot(copy, spawn.Slot);
            copy.Enemies.Add(new SimEnemy
            {
                Id = copy.Enemies.Max(enemy => enemy.Id) + 1, Name = spawn.Name, Monster = spawn.Monster ?? "", Hp = spawn.Hp[index], Powers = SpawnPowers(copy, spawn.Powers),
                AddedBy = pending.Dead, InSlot = inSlot, Fields = spawn.Fields, NextMoveId = spawn.NextMoveId, MaxHp = spawn.Hp[index],
            });
            return copy;
        }).ToList();
        return Then(added, branch => AddedToCombat(branch, branch.Enemies[^1].Id, spawn.JoinUnread));
    }

    /// <summary>
    /// Hook.AfterCreatureAddedToCombat (CreatureCmd.Add, once the creature has joined and set itself up): every listener told in their order, each on
    /// the states the ones before it left (Philosopher's Stone's Strength on the enemy, read from its code). A listener the simulator doesn't run
    /// there (<paramref name="unread"/>: the adapter's SimSpawn.JoinUnread, Fur Coat's) makes what follows unknown.
    /// </summary>
    internal static IEnumerable<SimState> AddedToCombat(SimState state, int creature, string? unread = null)
    {
        if (unread != null) state.Unmodelled ??= unread;
        IEnumerable<SimState> states = new[] { state };
        foreach (var (model, owner) in Listeners(state))
        {
            if (!model.Overrides(nameof(SimModel.AfterCreatureAddedToCombat))) continue;
            states = Then(states.ToList(), branch => model.AfterCreatureAddedToCombat(branch, owner, creature));
        }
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

    /// <summary>The events raised during a hit or an action, each through every listener.</summary>
    internal static IEnumerable<SimState> DrainPending(SimState state)
    {
        if (!state.HasPending) return new[] { state };
        var pending = state.Pending;
        var intoDraw = state.PendingIntoDraw;
        var spawns = state.PendingSpawns;
        var powers = state.PendingPowers;
        state.Pending = ImmutableArray<PendingEvent>.Empty;
        state.PendingIntoDraw = ImmutableArray<PendingMade>.Empty;
        state.PendingSpawns = ImmutableArray<PendingSpawn>.Empty;
        state.PendingPowers = ImmutableArray<PendingPower>.Empty;
        IEnumerable<SimState> states = new[] { state };
        foreach (var spawn in spawns) states = Then(states.ToList(), branch => Spawn(branch, spawn));
        // A hit that ended the fight: what it raised reaches no one (each is a combat hook's dispatch or a command that returns once the fight is
        // ending, its guard at its start: AfterArrowDislodged, AfterPowerAmountChanged, a card made; decisions #301, #469). The creatures a death brings in come first: they can
        // keep it going.
        if (states.All(FightOver)) return states;
        // The powers that landed: each one's listeners told in the order they landed (Hook.AfterPowerAmountChanged).
        foreach (var (power, amount, applier, target, debuff) in powers) states = Then(states.ToList(), branch => Tell(branch, power, amount, applier, target, debuff));
        foreach (var made in intoDraw) states = Then(states.ToList(), branch => MadeIntoDrawPile(branch, made));
        foreach (var (cardEvent, player, source, count) in pending)
        {
            var tally = source != null && SimModels.Get(source) is { } model ? TallyFor(model.Name, model.Tab, cardEvent, player) : null;
            states = Then(states.ToList(), branch => ProcCardEvent(branch, cardEvent, count, player, indirect: false, tally));
            // Epic Retrieval: its own energy for each of its player's arrows its play knocks loose (the game passes the card as the source).
            if (cardEvent == CardEvent.ArrowDislodged)
                states = Then(states.ToList(), branch => branch.CurrentPlay is { ArrowEnergy: > 0 } play && play.Owner == player
                    ? ProcCardEvent(branch, CardEvent.EnergyGained, play.ArrowEnergy * count, player, indirect: false) : new[] { branch });
        }
        return Then(states.ToList(), DrainPending);
    }
}
