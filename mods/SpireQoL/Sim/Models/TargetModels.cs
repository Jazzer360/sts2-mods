namespace SpireQoL.Sim.Models;

// Damage sources keyed on the target or on positions that change during your turn (decompile v0.113.1).

// Flutter is read from its code (ReadModel, decision #251).

// Hard to Kill and Intangible are read from their code (ReadModel, decision #229).

/// <summary>
/// SurroundedPower (you, Kaiser Crab): Data is the way you face (0 right, 1 left). A dealer behind you (BackAttackLeftPower
/// while you face right, BackAttackRightPower while you face left) deals 1.5×. A card of yours aimed at the crab behind you
/// turns you to face it (BeforeCardPlayed), and so does a death that leaves every enemy on one side (AfterDeath).
/// </summary>
public sealed class SurroundedPower : SimModel
{
    /// <summary>Its Data: which way you face (the game's Facing).</summary>
    public const int FacingRight = 0, FacingLeft = 1;
    private static PowerId BehindPower(int facing) => facing == FacingRight ? PowerId.BackAttackLeft : PowerId.BackAttackRight;

    public override decimal ModifyDamageMultiplicative(SimState state, int owner, DamageCtx damage)
    {
        if (damage.Dealer is not { } dealer || damage.Target != owner) return 1m;
        return SimEngine.PowersOf(state, dealer).Has(BehindPower(SimEngine.PowersOf(state, owner).DataOf(ThisPower))) ? 1.5m : 1m;
    }

    public override IEnumerable<SimState> BeforeCardPlayed(SimState state, int owner, SimCardPlay play)
    {
        if (play.Owner != owner || play.Target < 0) return One(state);
        Face(state, owner, play.Target);
        return One(state);
    }

    /// <summary>
    /// BeforePotionUsed (decision #313): a potion of its owner's with a target (potion.Owner == base.Owner.Player, target != null) turns them to face
    /// it, as a card aimed at it does (UpdateDirection).
    /// </summary>
    public override IEnumerable<SimState> BeforePotionUsed(SimState state, int owner, SimPotionUse use)
    {
        if (use.Owner != owner || use.Target == Who.None) return One(state);
        Face(state, owner, use.Target);
        return One(state);
    }

    /// <summary>UpdateDirection: a target behind you (its back-attack power for the way you face) turns you round; any other leaves you as you are.</summary>
    private void Face(SimState state, int owner, int target)
    {
        var powers = SimEngine.PowersOf(state, owner);
        var facing = powers.DataOf(ThisPower);
        if (SimEngine.PowersOf(state, target).Has(BehindPower(facing))) SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], facing == FacingRight ? FacingLeft : FacingRight));
    }

    /// <summary>
    /// AfterDeath of an enemy: when every hittable enemy left is on one side (all BackAttackLeftPower or all
    /// BackAttackRightPower), you turn to face the first of them if it's behind you.
    /// </summary>
    public override void AfterDeath(SimState state, int owner, int dead, bool removalPrevented)
    {
        // !wasRemovalPrevented && creature.Side != base.Owner.Side.
        if (removalPrevented || state.Enemy(dead) == null || !SimEngine.PowersOf(state, owner).Has(ThisPower)) return;
        var left = state.Targetable.ToList();
        if (left.Count == 0) return;
        if (!left.All(enemy => enemy.Powers.Has(PowerId.BackAttackLeft)) && !left.All(enemy => enemy.Powers.Has(PowerId.BackAttackRight))) return;
        var powers = SimEngine.PowersOf(state, owner);
        var facing = powers.DataOf(ThisPower);
        if (left[0].Powers.Has(BehindPower(facing))) SimEngine.SetPowers(state, owner, powers.With(ThisPower, powers[ThisPower], 1 - facing));
    }
}

// Covered is read from its code (ReadModel, decision #451): powered attacks on its owner deal nothing, each Intercept played on them a copy of its own
// with its applier, whose AfterApplied gives its applier Intercept where they have none and adds its owner to that Intercept's list of the creatures it
// covers (InterceptPower.AddCoveredCreature, its own Contains test: PowerListStep); its AfterRemoved too (decision #454).
// Intercept is read from its code (ReadModel, decision #270): powered attacks on its owner deal × (the creatures it covers + 1), its own data's count;
// its AfterRemoved takes off the Covered its owner gave (decision #454).
