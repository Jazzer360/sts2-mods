namespace SpireQoL.Sim.Models;

// Enemy powers that change their attack during your turn (decompile v0.113.1). Their intent is worked out when it lands, so a
// Strength change here is what the attack deals.

// Ravenous is read from its code (ReadModel, decision #251).

/// <summary>
/// PossessStrengthPower and PossessSpeedPower (The Lost's, decision #326): AfterPowerAmountChanged counts what its owner took of the power from each
/// player (an application by its owner, on a player, of less than 0: stolen[player] += amount), and AfterDeath, as its owner dies, gives each player
/// back what was taken (PowerCmd.Apply of -stolen, no applier). Hand-written: the reader doesn't read a dictionary of its own data keyed by creature,
/// nor a loop over it; the adapter reads each player's entry into the fields (OwnData).
/// </summary>
public abstract class PossessPowerModel : SimModel
{
    /// <summary>The power it takes and gives back (Strength, Dexterity).</summary>
    protected abstract PowerId Taken { get; }

    /// <summary>Its own data's dictionary of what it took from each player.</summary>
    protected abstract string StolenData { get; }

    public override IReadOnlyList<string> OwnData => new[] { StolenData };

    public override IEnumerable<SimState> AfterPowerApplied(SimState state, int owner, PowerId power, int amount, int applier, int target, bool debuff)
    {
        // applier == base.Owner, power.Owner.IsPlayer, power is the one it takes, amount < 0: StolenX[power.Owner] += amount.
        if (applier != owner || !Who.IsPlayer(target) || power != Taken || amount >= 0) return One(state);
        var key = SimKeys.PerCreature(Name, StolenData, target);
        SimEngine.SetField(state, owner, key, SimEngine.FieldsOf(state, owner)[key] + amount);
        return One(state);
    }

    public override void AfterDeath(SimState state, int owner, int dead, bool removalPrevented)
    {
        // wasRemovalPrevented || creature != base.Owner returns; then PowerCmd.Apply(item.Key, -item.Value, applier: null) for each player it took from,
        // in the fight's order.
        if (removalPrevented || dead != owner) return;
        foreach (var player in state.PlayerIds)
        {
            var stolen = SimEngine.FieldsOf(state, owner)[SimKeys.PerCreature(Name, StolenData, player)];
            if (stolen != 0) SimEngine.ApplyInHit(state, Who.None, player, Taken, -stolen, debuff: SimModels.IsDebuffAt(Taken, -stolen));
        }
    }
}

/// <summary>
/// DampenPower (Magi Knight's, on a player, decision #328): its AfterDeath, as one of its casters dies (unless the removal is prevented: a dead enemy
/// kept in the fight is already unknown), takes it off its casters, and with none left PowerCmd.Remove(this); its AfterRemoved upgrades again each
/// card its AfterApplied took the upgrades off (CardCmd.Upgrade, as many times as it had). The command runs no hook, so what it changes is what the
/// simulation reads of those cards later (decision #723): the card being played, if it's one of them (its own later steps and plays read it upgraded,
/// which isn't followed: unknown; one played from anywhere but your hand may be one), the cards of your hand each as the board reads its upgraded copy
/// (decision #924: what it does as the turn ends, what Stampede could pick), and those of your piles as an upgrade of some of them, which ones not followed
/// (SimEngine.UpgradeCards, random: a card drawn that could have been one is unknown; nothing else). Its AfterApplied (the downgrade as it lands, in
/// the enemies' turn) changes only cards, which nothing after it in a simulation plays. Hand-written: the reader reads neither its own data (a set of
/// casters, a dictionary of cards) nor the loops over them; the adapter reads both (OwnData: the cards by their count, and each in your hand by its id).
/// </summary>
public sealed class DampenPower : SimModel
{
    private const string Casters = "casters";
    internal const string Downgraded = "downgradedCardsToOldUpgradeLevels";

    public override IReadOnlyList<string> OwnData => new[] { Casters, Downgraded };

    public override void AfterDeath(SimState state, int owner, int dead, bool removalPrevented)
    {
        // if (wasRemovalPrevented) return; if (casters.Contains(creature)) { casters.Remove(creature); if (casters.Count == 0) await PowerCmd.Remove(this); }
        if (removalPrevented) return;
        var casterKey = SimKeys.PerCreature(Name, Casters, dead);
        if (SimEngine.FieldsOf(state, owner)[casterKey] == 0) return;
        SimEngine.SetField(state, owner, casterKey, 0);
        foreach (var enemy in state.Enemies)
            if (SimEngine.FieldsOf(state, owner)[SimKeys.PerCreature(Name, Casters, enemy.Id)] != 0) return;
        SimEngine.RemovePower(state, owner, ThisPower);
    }

    public override void AfterRemoved(SimState state, int owner, int amount, int data)
    {
        // foreach ((card, levels) in downgradedCardsToOldUpgradeLevels) for (i = 0; i < levels; i++) CardCmd.Upgrade(card);
        var fields = SimEngine.FieldsOf(state, owner);
        if (fields[SimKeys.OwnDataCount(Name, Downgraded)] <= 0) return;
        if (state.CurrentPlay is { } play && play.Owner == owner && (play.Card.HandId == 0 || fields[SimKeys.PerHandCard(Name, Downgraded, play.Card.HandId)] > 0))
        {
            state.Unmodelled ??= "Dampen goes and gives the card being played its upgrades back during its play: what it does after isn't followed";
            return;
        }
        SimEngine.UpgradeCards(state, owner, UpgradedPiles.Hand | UpgradedPiles.Draw | UpgradedPiles.Discard | UpgradedPiles.Exhaust, source: "Dampen", random: true,
            givenBack: handCard => fields[SimKeys.PerHandCard(Name, Downgraded, handCard)]);
    }
}

/// <summary>PossessStrengthPower: the Strength The Lost takes from each player, back as it dies.</summary>
public sealed class PossessStrengthPower : PossessPowerModel
{
    protected override PowerId Taken => PowerId.Strength;
    protected override string StolenData => "stolenStrength";
}

/// <summary>PossessSpeedPower: the Dexterity its owner takes from each player, back as it dies.</summary>
public sealed class PossessSpeedPower : PossessPowerModel
{
    protected override PowerId Taken => PowerId.Dexterity;
    protected override string StolenData => "stolenDexterity";
}

/// <summary>
/// SandpitPower (The Insatiable's: one copy on it for each player, aimed at that player, each with its own countdown: decision #321). Its
/// AfterSideTurnStartLate, as the enemies' side's turn starts: PowerCmd.Decrement of each copy. A copy at 0 goes (ShouldRemoveDueToAmount), and its
/// AfterRemoved, unless its holder or the player it's aimed at is dead already, kills that player and their Osty (CreatureCmd.Kill with force: no
/// Fairy in a Bottle or Lizard Tail) before any enemy moves. Its other hooks only move creatures on screen and change the music. Hand-written
/// (decision #321): the reader reads its countdown but not its AfterRemoved (a loop over its target's creatures, a property of its own) or its
/// AfterApplied (a field only its looks read).
/// </summary>
public sealed class SandpitPower : SimModel
{
    /// <summary>One copy per player it's aimed at (PowerInstanceType.Instanced), each counting down on its own (SimEngine.AimedAt).</summary>
    public override bool Instanced => true;

    public override IEnumerable<SimState> AfterSideTurnStartLate(SimState state, int owner)
    {
        // if (side == CombatSide.Enemy) await PowerCmd.Decrement(this): each copy, the copies applied one per player in player order.
        if (!state.EnemiesSideNow) return One(state);
        IEnumerable<SimState> branches = One(state);
        foreach (var player in SimEngine.AimedAt(state, owner, ThisPower))
            branches = branches.SelectMany(branch => SimEngine.ModifyAimedCopy(branch, owner, ThisPower, player, offset: -1, applier: null)).ToList();
        return branches;
    }

    public override void AfterAimedCopyRemoved(SimState state, int owner, int aimedAt, int amount)
    {
        // if (oldOwner.IsDead || base.Target.IsDead) return; then each of its target's creatures that's a player or an Osty, killed with force.
        if (state.Enemy(owner) is not { Alive: true }) return;
        var player = state.Player(aimedAt);
        if (player is not { Hp: > 0, Died: false }) return;
        SimEngine.KillPlayer(state, aimedAt, forced: true);
        if (player.OstyHp > 0) SimEngine.OstyLoses(state, aimedAt, player.OstyHp);
    }
}
