using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
namespace SpireQoL.Data;

public enum CounterKind
{
    /// <summary>Counts up to a threshold, then fires. Flash when the game marks it Active.</summary>
    Counter,
    /// <summary>A limit you shouldn't exceed (Velvet Choker). Warn as you approach it.</summary>
    Limit,
    /// <summary>Good while under a threshold (Pocketwatch). No flash; turns red when exceeded.</summary>
    StayUnder,
    /// <summary>Fires on a specific turn (Horn Cleat turn 2). Shown until that turn.</summary>
    OnTurn,
    /// <summary>Armed until first use this combat or turn.</summary>
    OneShot,
    /// <summary>Pael's Tears: good while you still have energy to carry over to next turn.</summary>
    KeepEnergy,
    /// <summary>
    /// Red Skull: the HP you still need to lose to reach its threshold (its Strength), active at or below it (decision #433: Sim.HpToActivation, the
    /// threshold read from its code, ReadModel.LowHpThreshold).
    /// </summary>
    HpToStrength,
    /// <summary>
    /// Meat on the Bone: the HP you still need to lose to reach its threshold and the heal it gives after the fight, only while that ends the fight
    /// higher than now; active at or below it (decision #433: Sim.HpToActivation, its HpThreshold and Heal vars).
    /// </summary>
    HpToHeal,
}

/// <param name="TypeName">The power's class name (e.g. "PanachePower").</param>
/// <param name="Threshold">Steps per cycle (from the decompile; the game shows "left" via DisplayAmount).</param>
/// <param name="Unit">Short noun for the label ("cards", "energy"...).</param>
/// <param name="OnEnemy">Lives on an enemy but counts your plays (Withering Presence).</param>
/// <param name="Countdown">
/// Counts its own amount down to a payout (The Bomb: decision #248): the turns left from its amount and its last tick, read from its code
/// (ReadModel.CountdownAt), and its own Damage; Threshold is the bar's length when the card that makes it can't be read.
/// </param>
public sealed record PowerCounterSpec(string TypeName, int Threshold, string Unit, bool CrossTurn = false, bool OnEnemy = false, bool Countdown = false);

/// <summary>
/// Powers that count down to an effect. The game exposes "steps left" as PowerModel.DisplayAmount.
/// Thresholds are the reset values in each class (v0.111.0).
/// </summary>
public static class PowerSpecs
{
    public static readonly IReadOnlyList<PowerCounterSpec> All = new[]
    {
        new PowerCounterSpec(nameof(OrbitPower), Threshold: 4, "energy", CrossTurn: true),       // every 4 energy spent: gain energy
        new PowerCounterSpec(nameof(AutomationPower), Threshold: 10, "draws", CrossTurn: true),  // every 10 cards drawn: gain energy
        new PowerCounterSpec(nameof(CacophonyPower), Threshold: 33, "draws", CrossTurn: true),   // every 33 cards drawn: damage an enemy
        new PowerCounterSpec(nameof(PanachePower), Threshold: 5, "cards"),                       // every 5 cards this turn: damage all enemies
        // Counts every card played this turn, despite the game's property being named "AttacksPlayedThisTurn".
        new PowerCounterSpec(nameof(PaleBlueDotPower), Threshold: 5, "cards"),                   // 5 cards this turn: draw next turn (once)
        new PowerCounterSpec(nameof(WitheringPresencePower), Threshold: 6, "cards", CrossTurn: true, OnEnemy: true), // every 6 cards: Wither in hand
        new PowerCounterSpec(nameof(TheBombPower), Threshold: 3, "turns", CrossTurn: true, Countdown: true),   // each copy: its Damage to all as its count ends
    };

    private static readonly Dictionary<string, PowerCounterSpec> ByName = All.ToDictionary(powerCounterSpec => powerCounterSpec.TypeName);

    public static PowerCounterSpec? For(string typeName) => ByName.TryGetValue(typeName, out var powerCounterSpec) ? powerCounterSpec : null;
}

/// <param name="TypeName">The relic's class name in the game (e.g. "PenNib").</param>
/// <param name="ThresholdVar">DynamicVars key holding the threshold, or null to use Fixed.</param>
/// <param name="CrossTurn">Keeps counting across turns/combats: always shown, sorted first.</param>
/// <param name="InTray">Show a row in the Relic Counters tray. Off for one-shot relics whose
/// on-card tab (Proc Indicators) already says everything.</param>
/// <param name="TurnTimer">Counts turns on its own (you can't speed it up by playing): shown only
/// in the tray only when turned on in the settings menu (Relics entry; off by default).</param>
public sealed record RelicCounterSpec(
    string TypeName,
    CounterKind Kind,
    string? ThresholdVar = null,
    int Fixed = 0,
    bool CrossTurn = false,
    bool InTray = true,
    bool TurnTimer = false);

/// <summary>
/// Every relic the Relic Counters tray knows about. Thresholds are read live from the relic's
/// DynamicVars, so balance patches are picked up automatically. Source: docs/TRACKER.md §2–3.
/// </summary>
public static class RelicSpecs
{
    public static readonly IReadOnlyList<RelicCounterSpec> All = new[]
    {
        // Counters that carry across turns and combats.
        new RelicCounterSpec(nameof(PenNib), CounterKind.Counter, Fixed: 10, CrossTurn: true),
        new RelicCounterSpec(nameof(Nunchaku), CounterKind.Counter, ValueKeys.Cards, CrossTurn: true),
        new RelicCounterSpec(nameof(TuningFork), CounterKind.Counter, ValueKeys.Cards, CrossTurn: true),
        new RelicCounterSpec(nameof(IronClub), CounterKind.Counter, ValueKeys.Cards, CrossTurn: true),
        new RelicCounterSpec(nameof(GalacticDust), CounterKind.Counter, ValueKeys.Stars, CrossTurn: true),
        new RelicCounterSpec(nameof(JossPaper), CounterKind.Counter, ValueKeys.ExhaustAmount, CrossTurn: true),
        new RelicCounterSpec(nameof(StoneCalendar), CounterKind.Counter, ValueKeys.DamageTurn, CrossTurn: true, TurnTimer: true),
        new RelicCounterSpec(nameof(HappyFlower), CounterKind.Counter, ValueKeys.Turns, CrossTurn: true, TurnTimer: true),
        new RelicCounterSpec(nameof(FakeHappyFlower), CounterKind.Counter, ValueKeys.Turns, CrossTurn: true, TurnTimer: true),
        new RelicCounterSpec(nameof(Pendulum), CounterKind.Counter, ValueKeys.Turns, CrossTurn: true, TurnTimer: true),
        new RelicCounterSpec(nameof(PollinousCore), CounterKind.Counter, ValueKeys.Turns, CrossTurn: true, TurnTimer: true),
        new RelicCounterSpec(nameof(Metronome), CounterKind.Counter, ValueKeys.OrbCount, CrossTurn: true),

        // Per-turn counters.
        new RelicCounterSpec(nameof(Kunai), CounterKind.Counter, ValueKeys.Cards),
        new RelicCounterSpec(nameof(Shuriken), CounterKind.Counter, ValueKeys.Cards),
        new RelicCounterSpec(nameof(OrnamentalFan), CounterKind.Counter, ValueKeys.Cards),
        new RelicCounterSpec(nameof(Kusarigama), CounterKind.Counter, ValueKeys.Cards),
        new RelicCounterSpec(nameof(LetterOpener), CounterKind.Counter, ValueKeys.Cards),
        new RelicCounterSpec(nameof(BrilliantScarf), CounterKind.Counter, ValueKeys.Cards),
        new RelicCounterSpec(nameof(VelvetChoker), CounterKind.Limit, ValueKeys.Cards),
        new RelicCounterSpec(nameof(PaelsTears), CounterKind.KeepEnergy, ValueKeys.Energy, InTray: false), // crossed tab on cards instead
        new RelicCounterSpec(nameof(Pocketwatch), CounterKind.StayUnder, ValueKeys.CardThreshold),

        // HP to activation (decision #433): the HP you still need to lose to reach a threshold, in fights.
        new RelicCounterSpec(nameof(RedSkull), CounterKind.HpToStrength),
        new RelicCounterSpec(nameof(MeatOnTheBone), CounterKind.HpToHeal, ValueKeys.HpThreshold),

        // Fire on a specific turn.
        new RelicCounterSpec(nameof(HornCleat), CounterKind.OnTurn, Fixed: 2, TurnTimer: true),
        new RelicCounterSpec(nameof(Candelabra), CounterKind.OnTurn, Fixed: 2, TurnTimer: true),
        new RelicCounterSpec(nameof(CaptainsWheel), CounterKind.OnTurn, Fixed: 3, TurnTimer: true),
        new RelicCounterSpec(nameof(Chandelier), CounterKind.OnTurn, Fixed: 3, TurnTimer: true),
        new RelicCounterSpec(nameof(SparklingRouge), CounterKind.OnTurn, Fixed: 3, TurnTimer: true),
        // Pael's Flesh: 1 more max energy from turn 3 on (ModifyMaxEnergy while TurnNumber >= 3).
        new RelicCounterSpec(nameof(PaelsFlesh), CounterKind.OnTurn, Fixed: 3, TurnTimer: true),

        // One-shot: armed until first use. Only Pael's Eye gets a tray row (it has no card to
        // mark); the rest are shown on the cards that would use them (Relic Reminders).
        new RelicCounterSpec(nameof(Vambrace), CounterKind.OneShot, InTray: false),
        new RelicCounterSpec(nameof(ThrowingAxe), CounterKind.OneShot, InTray: false),
        new RelicCounterSpec(nameof(BurningSticks), CounterKind.OneShot, InTray: false),
        new RelicCounterSpec(nameof(UnsettlingLamp), CounterKind.OneShot, InTray: false),
        new RelicCounterSpec(nameof(PaelsEye), CounterKind.OneShot, InTray: false), // crossed tab on cards instead
        new RelicCounterSpec(nameof(Permafrost), CounterKind.OneShot, InTray: false),
        new RelicCounterSpec(nameof(MusicBox), CounterKind.OneShot, InTray: false),
        new RelicCounterSpec(nameof(PaelsLegion), CounterKind.OneShot, InTray: false), // the game shows its cooldown on the relic
    };

    private static readonly Dictionary<string, RelicCounterSpec> ByName = All.ToDictionary(relicCounterSpec => relicCounterSpec.TypeName);

    public static RelicCounterSpec? For(string typeName) => ByName.TryGetValue(typeName, out var relicCounterSpec) ? relicCounterSpec : null;
}
