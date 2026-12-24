namespace SpireQoL.Sim;

/// <summary>
/// Orbs as actions (OrbCmd): channel (into full slots the front orb is evoked first), evoke the front orb, evoke every orb twice,
/// gain or lose slots (Focus is a power: SimEngine.ApplyPower moves the orbs' values with it). A channelled orb's values come from its owner's state when it's channelled (its Focus,
/// Infused Core), and every channel goes through AfterOrbChanneled (Metronome). Models channel through <see cref="SimEngine.ChannelOrb"/>
/// (Storm, Trash to Treasure).
/// </summary>
public sealed record OrbAction(OrbAction.Op Kind) : SimAction
{
    public enum Op { Channel, EvokeFront, EvokeAllTwice, Slots }

    /// <summary>Channel: the orb's kind (values from its owner's Focus when it's channelled).</summary>
    public OrbKind Orb { get; init; }
    /// <summary>Channel: fixed values instead (a play built as a summary).</summary>
    public SimOrb? Values { get; init; }
    /// <summary>Channel and EvokeFront: how many times.</summary>
    public int Times { get; init; } = 1;
    /// <summary>
    /// Channel: its count follows a count of the fight's log as the simulation goes, read once as the action starts (Voltaic: the Lightning
    /// channeled this fight, stored before its loop: decision #191).
    /// </summary>
    public LoggedAmount? TimesLogged { get; init; }
    /// <summary>EvokeFront: the orb stays after its last evoke (OrbCmd.EvokeNext with dequeue false: Dualcast's first, Shatter's).</summary>
    public bool Keeps { get; init; }
    /// <summary>Slots: gained (OrbCmd.AddSlots, up to 10) or lost (OrbCmd.RemoveSlots: orbs past the new capacity drop from the back).</summary>
    public int Slots { get; init; }
    /// <summary>Whose orbs (Channel): you, or a targeted teammate (Ignition).</summary>
    public int To { get; init; } = Who.You;
}

/// <summary>
/// OrbCmd.Passive of each of the play's owner's orbs of <paramref name="Kind"/>, <paramref name="Times"/> times each, with no target (Darkness' Dark orbs: its read
/// Passive, decision #214), as SimEngine.RunOrbPassive runs it: the orb's own Passive, read from its code, not through TriggerPassive (no trigger-count hooks).
/// </summary>
public sealed record OrbPassiveAction(OrbKind Kind, int Times) : SimAction
{
    /// <summary>At the play's target (OrbCmd.Passive given cardPlay.Target: Tesla Coil's Lightning, decision #365), not with none.</summary>
    public bool AtTarget { get; init; }
}

/// <summary>An orb a hook is told of, or whose own program runs: whose it is, its slot (-1: out of the slots, as it's evoked or channelled) and its kind.</summary>
public readonly record struct OrbCtx(int Player, int Index, OrbKind Kind);

public static partial class SimEngine
{
    /// <summary>
    /// A newly channelled orb for a player (OrbCmd.Channel's new orb): its fields as its class starts them and its values through the game's
    /// pipeline (Focus, Infused Core), from its code (decision #214). A kind whose code isn't read (another mod's, or a class a game update made
    /// unreadable) is an orb that does nothing here; acting, it makes the simulation unknown.
    /// </summary>
    public static SimOrb FreshOrb(SimState state, OrbKind kind, int player)
    {
        if (SimModels.Orb(kind) is { } model) return model.NewOrb(state, player);
        if (kind != OrbKind.Unknown) state.Unmodelled ??= SimModels.OrbUnreadReason(kind);
        return new SimOrb { Kind = kind };
    }

    /// <summary>A listener of the state answers this hook (none: the engine has nothing to tell).</summary>
    private static bool AnyListens(SimState state, string hook)
    {
        foreach (var (model, _) in Listeners(state)) if (model.Overrides(hook)) return true;
        return false;
    }

    /// <summary>OrbModel.ModifyOrbValue: Hook.ModifyOrbValue on a value of <paramref name="orb"/>, every listener's term in turn (Focus, Infused Core).</summary>
    internal static decimal OrbValue(SimState state, OrbCtx orb, decimal value)
    {
        foreach (var (model, owner) in Listeners(state))
            if (model.Overrides(nameof(SimModel.ModifyOrbValue))) value = model.ModifyOrbValue(state, owner, orb, value);
        return value;
    }

    /// <summary>A player's orbs' values worked out again from their getters' code (something the pipeline reads changed: Focus).</summary>
    internal static void OrbValuesAgain(SimState state, int player)
    {
        if (state.Player(player) is not { Orbs.Count: > 0 }) return;
        var orbs = state.MutablePlayer(player).OwnOrbs();
        for (var index = 0; index < orbs.Count; index++) SimModels.Orb(orbs[index].Kind)?.ValuesAgain(state, player, index, orbs[index]);
    }

    /// <summary>
    /// A power changed on a creature (landed, more or less of it, gone): one in the orbs' value pipeline (Focus: its ModifyOrbValue, read from its code)
    /// on a player has that player's orbs worked out again, as the game's orb values read it live (OrbModel.PassiveVal through Hook.ModifyOrbValue).
    /// Whatever changed it: PowerCmd.Apply (decision #620), a decrement or a removal (PowerCmd.Decrement, PowerCmd.Remove). Nothing for any other power.
    /// </summary>
    internal static void OrbValuesFollow(SimState state, int creature, SimModel? powerModel)
    {
        if (powerModel?.Overrides(nameof(SimModel.ModifyOrbValue)) == true) OrbValuesAgain(state, creature);
    }

    /// <summary>An orb's name in Incoming Damage's breakdown: its kind, "(evoked)" for an evoke's, "all" for damage to every enemy (Glass (evoked, all)).</summary>
    private static string OrbLabel(OrbKind kind, bool evoke, bool all) =>
        kind + (evoke && all ? " (evoked, all)" : evoke ? " (evoked)" : all ? " (all)" : "");

    /// <summary>
    /// An orb's own CreatureCmd.Damage on the creature it was given (decision #365: OrbCmd.Passive at Tesla Coil's target; its code's `target` when one is
    /// given), alive or not, as the game deals it to the creature named.
    /// </summary>
    internal static IEnumerable<SimState> OrbDamageAt(SimState state, OrbCtx orb, bool evoke, int target, int amount, SimProps props)
    {
        if (state.Enemy(target) is { } enemy)
        {
            if (state.Log && enemy.Alive) state.EndOfTurnDamage.Add((OrbLabel(orb.Kind, evoke, all: false), amount));
            Damage(state, enemy, amount, orb.Player, props);
        }
        return DeathWaits(state) ? DeathsOfTheHit(state) : new[] { state };
    }

    /// <summary>
    /// The deaths an orb's CreatureCmd.Damage caused run as it ends (CreatureCmd.Kill inside it: Hook.AfterDeath), then what they raised (Stock's
    /// next Axebot joins), before the orb's next command: a later evoke of the same play hits the creature that came in (Multi-Cast).
    /// </summary>
    private static IEnumerable<SimState> DeathsOfTheHit(SimState state)
    {
        AllyDeaths(state);
        return DrainPending(state);
    }

    /// <summary>A death not yet run, or something raised waiting (only then a step more: an orb's hit that kills no one costs nothing).</summary>
    private static bool DeathWaits(SimState state)
    {
        if (state.HasPending) return true;
        foreach (var enemy in state.Enemies)
            if (enemy.StartedAlive && !enemy.Alive && !enemy.DeathHandled) return true;
        return false;
    }

    /// <summary>
    /// An orb's own CreatureCmd.Damage (its Passive's, its Evoke's: OrbModel's owner deals it, Unpowered) on its targets: a roll over the
    /// hittable enemies (a branch each), every one, or the one with the least HP. Its passive's in Incoming Damage's breakdown, an evoke's
    /// there at your end of turn and in the play audit's damage with no card during a play; an evoke's targets kept for AfterOrbEvoked.
    /// </summary>
    internal static IEnumerable<SimState> OrbDamage(SimState state, OrbCtx orb, bool evoke, HookTarget target, int amount, SimProps props)
    {
        var hit = OrbHits(state, orb, evoke, target, amount, props);
        if (hit is SimState[] { Length: 1 } one && !DeathWaits(one[0])) return one;
        var states = hit as IReadOnlyCollection<SimState> ?? hit.ToList();
        foreach (var branch in states)
            if (DeathWaits(branch)) return Then(states, DeathsOfTheHit);
        return states;
    }

    private static IEnumerable<SimState> OrbHits(SimState state, OrbCtx orb, bool evoke, HookTarget target, int amount, SimProps props)
    {
        var player = orb.Player;
        var listed = evoke ? state.Log && state.EndOfTurnNow && player == Who.You : state.Log;
        // Made only for the breakdown that lists it (a card simulation keeps none): the enum's name boxes and joins a string.
        var label = listed ? OrbLabel(orb.Kind, evoke, all: target == HookTarget.AllEnemies) : "";
        // What an evoke during a play dealt is logged on each branch once its hit is over (the play audit's damage with no card).
        var inPlay = evoke && state.CurrentPlay != null && !state.EndOfTurnNow;
        var dealtBefore = state.AttackDealt;
        // The targets as the hit starts (SimState.Targetable's ids, in order), without an iterator, a list or a closure (decision #528).
        Span<int> targetable = stackalloc int[state.Enemies.Count];
        var count = RandomTargets(state, targetable);
        switch (target)
        {
            case HookTarget.RandomEnemy:
            {
                if (listed && count > 0) state.EndOfTurnDamage.Add((label, amount));
                var hit = HitRandom(state, targetable[..count], amount, player, props);
                if (count == 0) return hit;
                for (var i = 0; i < hit.Length; i++)
                {
                    OrbDealt(hit[i], inPlay, dealtBefore);
                    if (evoke && hit[i].OrbTargets != null) hit[i].OrbTargets = new[] { targetable[i] };
                }
                return hit;
            }
            case HookTarget.AllEnemies:
            {
                var targets = targetable[..count].ToArray();
                if (listed && targets.Length > 0) state.EndOfTurnDamage.Add((label, amount));
                foreach (var id in targets) if (state.Enemy(id) is { } enemy) Damage(state, enemy, amount, player, props);
                OrbDealt(state, inPlay, dealtBefore);
                if (evoke && state.OrbTargets != null) state.OrbTargets = targets;
                return new[] { state };
            }
            default:
            {
                // The one with the least HP, the first of them on a tie (OrderBy's stable order).
                SimEnemy? weakest = null;
                for (var i = 0; i < count; i++)
                {
                    var enemy = state.Enemy(targetable[i]);
                    if (enemy == null) continue;
                    HpRollRead(state, enemy, "an orb's pick of the enemy with the least HP reads it"); // decision #593
                    if (weakest == null || enemy.Hp < weakest.Hp) weakest = enemy;
                }
                // In a projection, enemies' HP may be a range by then (decision #855): a pick the range could change isn't known.
                if (weakest != null && state.Forecasting && state.AnyEnemyLossNotFollowed())
                {
                    var pastThePick = false;
                    for (var i = 0; i < count; i++)
                    {
                        if (targetable[i] == weakest.Id) pastThePick = true;
                        else if (state.Enemy(targetable[i]) is { } other && LeastHpPickSplits(state, weakest, other, pickedFirst: pastThePick)) break;
                    }
                }
                if (listed && weakest != null) state.EndOfTurnDamage.Add((label, amount));
                if (weakest != null) Damage(state, weakest, amount, player, props);
                OrbDealt(state, inPlay, dealtBefore);
                if (evoke && state.OrbTargets != null) state.OrbTargets = weakest != null ? new[] { weakest.Id } : Array.Empty<int>();
                return new[] { state };
            }
        }
    }

    /// <summary>An evoke during a play: what its hit dealt on this branch, for the play audit (SimKeys.OrbEvokeDamage).</summary>
    private static void OrbDealt(SimState branch, bool inPlay, int dealtBefore)
    {
        if (inPlay && branch.AttackDealt > dealtBefore) branch.LogFired(SimKeys.OrbEvokeDamage, branch.AttackDealt - dealtBefore);
    }

    /// <summary>
    /// An orb's own CreatureCmd.GainBlock (Frost's: its owner's, or another player's with Hibernate), Unpowered: in Incoming Damage's breakdown for
    /// yours (an evoke's at your end of turn), and an evoke's during a play for the play audit.
    /// </summary>
    internal static IEnumerable<SimState> OrbBlock(SimState state, OrbCtx orb, bool evoke, int gainer, int amount)
    {
        if (!Who.IsPlayer(gainer) || !state.TakesPart(gainer)) return new[] { state };
        // Through the block's own hooks, as any gain (Hook.ModifyBlock: Shadowmeld doubles an orb's block too, decision #921).
        var modifiers = TermSources.Kept();
        amount = CalcBlock(state, amount, new BlockCtx(gainer, SimProps.Unpowered, Card: null, Play: null), captured: null, ref modifiers);
        if (amount > 0 && modifiers.List is { } changed) foreach (var (model, listenerOwner) in changed) model.AfterModifyingBlockAmount(state, listenerOwner, amount, play: null);
        if (evoke && state.CurrentPlay != null && !state.EndOfTurnNow && amount > 0) state.LogFired(SimKeys.OrbEvokeBlock, amount, gainer);
        var listed = !evoke || state.Log && state.EndOfTurnNow;
        return GainBlock(state, amount, listed && gainer == Who.You ? OrbLabel(orb.Kind, evoke, all: false) : null, gainer);
    }

    /// <summary>
    /// OrbCmd.Channel for a player: with no slots yet a character that gets one on its first channel does; full slots evoke the
    /// front orb first (its owner's Thunder, its Frost block to them); then the orb goes in and AfterOrbChanneled runs. Nothing once the fight is
    /// ending (its IsOverOrEnding guard).
    /// </summary>
    public static IEnumerable<SimState> ChannelOrb(SimState state, SimOrb orb, int player)
    {
        if (!state.TakesPart(player) || FightOver(state)) return new[] { state };
        var simPlayer = state.MutablePlayer(player);
        if (simPlayer.OrbCapacity == 0 && simPlayer.SlotOnFirstChannel) simPlayer.OrbCapacity = 1;
        IEnumerable<SimState> states = new[] { state };
        if (simPlayer.OrbCapacity > 0 && simPlayer.Orbs.Count >= simPlayer.OrbCapacity)
        {
            var front = simPlayer.Orbs[0];
            simPlayer.OwnOrbs().RemoveAt(0);
            states = Evoke(state, front, player);
        }
        return Then(states.ToList(), branch =>
        {
            var nextPlayer = branch.MutablePlayer(player);
            if (nextPlayer.OrbCapacity <= 0) return new[] { branch };
            nextPlayer.OwnOrbs().Add(orb.Clone());
            // During a play: one more orb channeled, for the play audit (it counts the game's OrbChanneledEntry, every player's).
            if (branch.CurrentPlay != null && !branch.EndOfTurnNow) branch.LogFired(SimKeys.PlayOrbChanneled);
            // OrbChanneledEntry, before AfterOrbChanneled (decision #191: Voltaic counts your Lightning).
            if (branch.History.Count > 0) Record(branch, new HistoryEvent(HistoryKind.OrbChanneled, player) { Orb = orb.Kind });
            return Hook(branch, nameof(SimModel.AfterOrbChanneled), (model, owner, copy) => model.AfterOrbChanneled(copy, owner, player));
        });
    }

    /// <summary>
    /// OrbCmd.Evoke of an orb out of its slots (OrbCmd removes it first): its Evoke's code, then Hook.AfterOrbEvoked with what it acted on (Thunder
    /// hits the living ones again). An orb whose code isn't read does nothing (another mod's: the audit matches any orb).
    /// </summary>
    /// <param name="player">Whose orb it is: their Thunder hits again, and a teammate's Frost blocks for them, not you.</param>
    private static IEnumerable<SimState> Evoke(SimState state, SimOrb orb, int player = Who.You)
    {
        var model = SimModels.Orb(orb.Kind);
        if (model == null)
        {
            // Another mod's orb does nothing here (the audit matches any orb); one of the game's whose code isn't read makes it unknown (decision #92).
            if (orb.Kind != OrbKind.Unknown) state.Unmodelled ??= SimModels.OrbUnreadReason(orb.Kind);
            return new[] { state };
        }
        var ctx = new OrbCtx(player, Index: -1, orb.Kind);
        if (!AnyListens(state, nameof(SimModel.AfterOrbEvoked)))
            return model.RunOrb(HookName.Evoke, state, player, index: -1, orb);
        state.OrbTargets = Array.Empty<int>();
        return Then(model.RunOrb(HookName.Evoke, state, player, index: -1, orb).ToList(), branch =>
        {
            var told = Hook(branch, nameof(SimModel.AfterOrbEvoked), (listener, owner, copy) => listener.AfterOrbEvoked(copy, owner, ctx)).ToList();
            foreach (var after in told) after.OrbTargets = null;
            return told;
        });
    }

    /// <summary>
    /// One player's orb passives at the turn's end (OrbQueue.BeforeTurnEnd: each orb in order, front first, whose class's BeforeTurnEndOrbTrigger
    /// calls OrbModel.TriggerPassive), or as their next turn starts in a projection (OrbQueue.AfterTurnStart, AfterTurnStartOrbTrigger: Plasma's
    /// energy, decision #306), as <paramref name="at"/> says: Hook.ModifyOrbPassiveTriggerCount for it (Gold-Plated Cables on the front one), the listeners that changed it
    /// told (AfterModifyingOrbPassiveTriggerCount), then its Passive's code that many times. Yours, or a teammate's (their Frost blocks for them).
    /// </summary>
    private static void OrbPassives(BranchSet branches, int player, OrbTrigger at = OrbTrigger.TurnEnd)
    {
        var maxOrbs = branches.States.Max(branch => branch.Player(player)!.Orbs.Count);
        for (var i = 0; i < maxOrbs; i++)
        {
            var index = i;
            ReadModel? ModelAt(SimState state) => state.Player(player) is { } simPlayer && index < simPlayer.Orbs.Count ? SimModels.Orb(simPlayer.Orbs[index].Kind) : null;
            bool Acts(SimState state)
            {
                var simPlayer = state.Player(player);
                if (simPlayer == null || index >= simPlayer.Orbs.Count) return false;
                if (ModelAt(state) is { } model) return model.PassiveAt == at;
                // An orb whose code isn't read (another mod's): what its passive does isn't modelled.
                state.Unmodelled ??= simPlayer.Orbs[index].Kind == OrbKind.Unknown ? (at == OrbTrigger.TurnEnd ? "an orb the simulator doesn't know acts at the end of the turn" : "an orb the simulator doesn't know acts as your turn starts") : SimModels.OrbUnreadReason(simPlayer.Orbs[index].Kind);
                return false;
            }
            OrbCtx Ctx(SimState state) => new(player, index, state.Player(player)!.Orbs[index].Kind);
            int Triggers(SimState state)
            {
                if (!Acts(state)) return 0;
                var ctx = Ctx(state);
                var count = 1;
                foreach (var (model, owner) in Listeners(state))
                    if (model.Overrides(nameof(SimModel.ModifyOrbPassiveTriggerCounts))) count = model.ModifyOrbPassiveTriggerCounts(state, owner, ctx, count);
                return count;
            }
            // TriggerPassive's count, then AfterModifyingOrbPassiveTriggerCount for each listener whose term changed it (none listening: nothing to tell).
            if (branches.States.Any(branch => AnyListens(branch, nameof(SimModel.ModifyOrbPassiveTriggerCounts))))
                branches.Do(branch =>
            {
                if (!Acts(branch)) return;
                var ctx = Ctx(branch);
                var count = 1;
                foreach (var (model, owner) in Listeners(branch))
                {
                    if (!model.Overrides(nameof(SimModel.ModifyOrbPassiveTriggerCounts))) continue;
                    var before = count;
                    count = model.ModifyOrbPassiveTriggerCounts(branch, owner, ctx, count);
                    if (count != before) model.AfterModifyingOrbPassiveTriggerCount(branch, owner, ctx);
                }
            });
            var maxTriggers = branches.States.Max(Triggers);
            for (var triggerIndex = 0; triggerIndex < maxTriggers; triggerIndex++)
            {
                var trigger = triggerIndex;
                branches.Each(branch => trigger < Triggers(branch) && ModelAt(branch) is { } model
                    ? model.RunOrb(HookName.Passive, branch, player, index, evoked: null) : new[] { branch });
            }
        }
    }

    /// <summary>The orbs a random orb can be (OrbModel._validOrbs), each equally likely (Rng.NextItem).</summary>
    public static readonly OrbKind[] RandomOrbs = { OrbKind.Lightning, OrbKind.Frost, OrbKind.Dark, OrbKind.Plasma, OrbKind.Glass };

    /// <summary>
    /// OrbCmd.Channel of an orb of this kind, with its values as channelled; a random orb (OrbKind.Random: OrbModel.GetRandomOrb) is a
    /// branch per orb it can be, each its share. Identical branches merge in the step that runs it.
    /// </summary>
    public static IEnumerable<SimState> ChannelKind(SimState state, OrbKind kind, int player)
    {
        if (kind != OrbKind.Random) return ChannelOrb(state, FreshOrb(state, kind, player), player);
        var branches = new List<SimState>();
        var weight = state.Weight / RandomOrbs.Length;
        for (var i = 0; i < RandomOrbs.Length; i++)
        {
            var branch = state.Branch(last: i == RandomOrbs.Length - 1);
            branch.Weight = weight;
            branches.AddRange(ChannelOrb(branch, FreshOrb(branch, RandomOrbs[i], player), player));
        }
        return branches;
    }

    /// <summary>
    /// OrbCmd.Passive set off by a card (OrbPassiveAction, decision #214): each of its owner's orbs of the kind, front first, its Passive the action's times
    /// in a row (OrbModel.Passive with no target: the game's countAffectedByHooks false skips Hook.ModifyOrbPassiveTriggerCount), as its read program runs
    /// it at the turn's end. An orb whose code isn't read makes the simulation unknown.
    /// </summary>
    private static void RunOrbPassive(BranchSet branches, OrbPassiveAction orbPassiveAction)
    {
        var maxOrbs = branches.States.Max(branch => branch.Player(branch.CurrentPlay?.Owner ?? Who.You)?.Orbs.Count ?? 0);
        for (var i = 0; i < maxOrbs; i++)
        {
            var index = i;
            for (var time = 0; time < orbPassiveAction.Times; time++)
                branches.Each(branch =>
                {
                    var player = branch.CurrentPlay?.Owner ?? Who.You;
                    if (branch.Player(player) is not { } simPlayer || index >= simPlayer.Orbs.Count || simPlayer.Orbs[index].Kind != orbPassiveAction.Kind) return new[] { branch };
                    if (SimModels.Orb(orbPassiveAction.Kind) is { } model) return model.RunOrb(HookName.Passive, branch, player, index, evoked: null, given: orbPassiveAction.AtTarget ? branch.CurrentPlay?.Target : null);
                    branch.Unmodelled ??= SimModels.OrbUnreadReason(orbPassiveAction.Kind);
                    return new[] { branch };
                });
        }
    }

    /// <summary>
    /// OrbCmd.Passive of a player's front orb with no target, the trigger-count hooks left out (Loop's AfterPlayerTurnStart: decision #587): the orb's own
    /// Passive, read from its code, as its turn-end trigger runs it (OrbPassives); nothing with no orb. An orb whose code isn't read makes it unknown.
    /// The read step's guard (ReadModel.StoppedOnceTheFightEnds) leaves it out once the fight is ending, as OrbCmd.Passive's IsOverOrEnding does.
    /// </summary>
    public static IEnumerable<SimState> FrontOrbPassive(SimState state, int player)
    {
        var simPlayer = state.Player(player);
        if (simPlayer is not { Orbs.Count: > 0 }) return new[] { state };
        var kind = simPlayer.Orbs[0].Kind;
        if (SimModels.Orb(kind) is { } model) return model.RunOrb(HookName.Passive, state, player, index: 0, evoked: null);
        state.Unmodelled ??= kind == OrbKind.Unknown ? "an orb the simulator doesn't know acts as your turn starts" : SimModels.OrbUnreadReason(kind);
        return new[] { state };
    }

    /// <summary>
    /// OrbCmd.Passive of each of a player's orbs in turn, front first, with no target (Emotion Chip's AfterPlayerTurnStart: decision #590): each orb's
    /// own Passive, read from its code, once, or (<paramref name="countedByHooks"/>: OrbModel.TriggerPassive) Hook.ModifyOrbPassiveTriggerCount's count
    /// of times, the listeners whose term changed it told (AfterModifyingOrbPassiveTriggerCount), as the turn's end's trigger runs it (OrbPassives).
    /// Each OrbCmd.Passive does nothing once the fight is ending (IsOverOrEnding). An orb whose code isn't read makes it unknown.
    /// </summary>
    public static IEnumerable<SimState> EveryOrbPassive(SimState state, int player, bool countedByHooks)
    {
        var orbs = state.Player(player)?.Orbs.Count ?? 0;
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < orbs; i++)
        {
            var index = i;
            states = Then(states, branch => OrbPassiveOf(branch, player, index, countedByHooks));
        }
        return states;
    }

    /// <summary>OrbCmd.Passive of one orb of a player's (EveryOrbPassive): its count of passives, then each.</summary>
    private static IEnumerable<SimState> OrbPassiveOf(SimState state, int player, int index, bool countedByHooks)
    {
        if (FightOver(state)) return new[] { state };
        var simPlayer = state.Player(player);
        if (simPlayer == null || index >= simPlayer.Orbs.Count) return new[] { state };
        var kind = simPlayer.Orbs[index].Kind;
        var model = SimModels.Orb(kind);
        if (model == null)
        {
            state.Unmodelled ??= kind == OrbKind.Unknown ? "an orb the simulator doesn't know acts" : SimModels.OrbUnreadReason(kind);
            return new[] { state };
        }
        var count = 1;
        if (countedByHooks)
        {
            var ctx = new OrbCtx(player, index, kind);
            foreach (var (listener, owner) in Listeners(state))
            {
                if (!listener.Overrides(nameof(SimModel.ModifyOrbPassiveTriggerCounts))) continue;
                var before = count;
                count = listener.ModifyOrbPassiveTriggerCounts(state, owner, ctx, count);
                if (count != before) listener.AfterModifyingOrbPassiveTriggerCount(state, owner, ctx);
            }
        }
        IEnumerable<SimState> states = new[] { state };
        for (var time = 0; time < count; time++)
            states = Then(states, branch => model.RunOrb(HookName.Passive, branch, player, index, evoked: null));
        return states;
    }

    private static void RunOrb(BranchSet branches, OrbAction orbAction)
    {
        switch (orbAction.Kind)
        {
            // A count that follows the log, read once as the action starts (its loop's bound is stored before it goes round): each branch its own.
            case OrbAction.Op.Channel when orbAction.TimesLogged is { } logged:
                branches.Each(branch =>
                {
                    var times = orbAction.Times + (int)logged.More(branch, branch.CurrentPlay?.Owner ?? Who.You);
                    IEnumerable<SimState> states = new[] { branch };
                    for (var time = 0; time < times; time++)
                        states = Then(states, copy => orbAction.Values is { } values ? ChannelOrb(copy, values, orbAction.To) : ChannelKind(copy, orbAction.Orb, orbAction.To));
                    return states;
                });
                break;
            case OrbAction.Op.Channel:
                for (var time = 0; time < orbAction.Times; time++)
                    branches.Each(branch => orbAction.Values is { } values ? ChannelOrb(branch, values, orbAction.To) : ChannelKind(branch, orbAction.Orb, orbAction.To));
                break;
            case OrbAction.Op.EvokeFront:
                for (var time = 0; time < orbAction.Times; time++)
                {
                    var last = time == orbAction.Times - 1;
                    branches.Each(branch =>
                    {
                        // OrbCmd.Evoke returns at its start once the fight is ending, before its dequeue: the orb stays (Multi-Cast's kill).
                        if (branch.You.Orbs.Count == 0 || FightOver(branch)) return new[] { branch };
                        var orb = branch.You.Orbs[0];
                        if (last && !orbAction.Keeps) branch.You.OwnOrbs().RemoveAt(0);
                        return Evoke(branch, orb);
                    });
                }
                break;
            case OrbAction.Op.EvokeAllTwice:
                // Front orb first, each evoked twice (then gone). One step per evoke, so identical branches merge and the branch
                // cap holds (one step for all of them was 4^16 copies with 4 enemies and 8 Lightning orbs).
                for (var i = branches.States.Max(branch => branch.You.Orbs.Count); i > 0; i--)
                {
                    branches.Each(branch => branch.You.Orbs.Count == 0 || FightOver(branch) ? new[] { branch } : Evoke(branch, branch.You.Orbs[0]));
                    branches.Each(branch =>
                    {
                        if (branch.You.Orbs.Count == 0 || FightOver(branch)) return new[] { branch };
                        var orb = branch.You.Orbs[0];
                        branch.You.OwnOrbs().RemoveAt(0);
                        return Evoke(branch, orb);
                    });
                }
                break;
            case OrbAction.Op.Slots:
                branches.Do(branch =>
                {
                    if (branch.Player(orbAction.To) == null) return;
                    var player = branch.MutablePlayer(orbAction.To);
                    player.OrbCapacity = Math.Clamp(player.OrbCapacity + orbAction.Slots, 0, Math.Max(MaxOrbSlots, player.OrbCapacity));
                    while (player.Orbs.Count > player.OrbCapacity) player.OwnOrbs().RemoveAt(player.Orbs.Count - 1);
                });
                break;
        }
    }

}
