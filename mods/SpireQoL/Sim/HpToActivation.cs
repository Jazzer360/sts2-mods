namespace SpireQoL.Sim;

/// <summary>
/// Relic Counters' HP to activation rows (decision #433, the owner's rules of 2026-11-28): how much HP you still need to lose to reach a relic's
/// threshold, so you can let damage through to land on it. Red Skull's row always shows (its Strength at or below its threshold, read from its code:
/// ReadModel.LowHpThreshold); Meat on the Bone's shows the heal it gives after the fight too, and only while the trade pays: dropping exactly to its
/// threshold and taking its heal (no more than your max HP) ends the fight above your HP now. Each is active at or below its threshold. Pure, so its
/// tests run what the tray shows; the thresholds and the heal are each relic's code's.
/// </summary>
public static class HpToActivation
{
    /// <summary>A row: the HP left to lose (0 when active), whether the relic is active (at or below its threshold), and its label.</summary>
    public readonly record struct Row(int ToLose, bool Active, string Label);

    /// <summary>Red Skull's row, from your HP and its threshold: always shown.</summary>
    public static Row Strength(int hp, int threshold) =>
        hp <= threshold ? new Row(ToLose: 0, Active: true, Label: "active") : new Row(hp - threshold, Active: false, $"lose {hp - threshold} HP");

    /// <summary>
    /// Meat on the Bone's threshold as its code works it out (MeatOnTheBone.WillHealOnCombatFinished, the same on both branches):
    /// <c>(int)(MaxHp × (HpThreshold / 100))</c>, healing at or below it.
    /// </summary>
    public static int HealThreshold(int maxHp, decimal hpThresholdPercent) => (int)(maxHp * (hpThresholdPercent / 100m));

    /// <summary>
    /// Meat on the Bone's row, from your HP, max HP, its threshold and its heal (its HealVar, given in AfterCombatVictoryEarly while you're at or below
    /// the threshold): active at or below it; above it, shown only while ending the fight at the threshold and healed (no more than your max HP) is above
    /// your HP now, even by 1; null where reaching it costs more than it heals back.
    /// </summary>
    public static Row? Heal(int hp, int maxHp, int threshold, int heal)
    {
        if (hp <= threshold) return new Row(ToLose: 0, Active: true, $"heals {heal}");
        return Math.Min(threshold + heal, maxHp) > hp ? new Row(hp - threshold, Active: false, $"lose {hp - threshold} HP: heals {heal}") : null;
    }
}
