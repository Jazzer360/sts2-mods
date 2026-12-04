namespace SpireQoL.Diagnostics;

internal static partial class CoverageLedger
{
    /// <summary>
    /// The adapter's and the procs' name gates on a power or relic class (its name in Sim/Adapter or Procs: Snapshots/model-kinds.txt "name gates"), each
    /// reviewed from the class's code and the gate's own (decision #557): why the name stays rather than a reading of the class. A gate a hand-written model
    /// keeps goes with its model and needs none. HookGapTests fails a gate with no review here and a review with no gate.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> NameGates = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["JuggernautPower"] = "your Juggernaut is the engine's rule inside a block gain (SimEngine.GainBlock: a hit on a random enemy for each gain, logged for its tab and the play "
            + "check), kept by name in SelfPowers so a card's application of it lands: the simulator runs no read model's AfterBlockGained. Reading it means running that hook "
            + "for read models, its hit a branch per enemy as HitRandom's, then freeze, read and parity on the Beacon of Hope and Juggernaut scenario: a round of its own (TRACKER §22)",
        ["ThornsPower"] = "Temporary Thorns (Cho Barbs) read as Thorns (SimPowerName): TemporaryThornsPower's BeforeApplied and AfterPowerAmountChanged give its owner real Thorns, "
            + "which the read Thorns model answers; its AfterSideTurnEnd takes them back at the other side's turn end. The engine runs no read BeforeApplied with its amount, "
            + "and nothing after the enemies' turn end reads the Thorns but a projection's later turns (TRACKER §22)",
        ["PoisonPower"] = "the key of the scan's table of commands a card calls (CommandsTranslated, held by StepTranslationTests): PoisonPower.Trigger is the game's method "
            + "Outbreak calls, translated by the case for any read power's own command (ModelCommandAction), not a rule of Poison's",
        ["StretchPower"] = "two card shapes the translation reads (decision #269): Blossom Shot's Stretch from its attack's results, applied after the attack for the "
            + "damage it dealt (AttackAction.StretchFromDamage), and Cho Ki's Stretch put back for its replays (CardEffects.KeepsStretchForReplays). Each is a step's shape, "
            + "not a rule of Stretch's; Stretch itself is read from its code",
        ["FreeAttackPower"] = FreeCardSources,
        ["FreeSkillPower"] = FreeCardSources,
        ["FreePowerPower"] = FreeCardSources,
        ["MummifiedHand"] = RandomCostSources,
        ["Bookmark"] = RandomCostSources,
        ["JeweledMask"] = RandomCostSources,
        ["ConfusedPower"] = RandomCostSources + "; and a reviewed draw reaction (SimAdapter.DrawReactions and RandomDrawnCosts, held by DrawScanTests): its AfterCardDrawn "
            + "sets a drawn card's cost outside a command (CardEnergyCost.SetThisCombat), followed as a branch per cost where it's read (decision #525)",
        ["ChainsOfBindingPower"] = "a reviewed draw reaction (SimAdapter.DrawReactions, held by DrawScanTests): what its AfterCardDrawn reads of a drawn card, for the draw "
            + "profile; its Bound (CardCmd.AfflictAndPreview) isn't translated, playability read live, nothing at the turn's end",
        ["HellraiserPower"] = "a reviewed draw reaction (SimAdapter.DrawReactions, held by DrawScanTests): its AfterCardDrawnEarly auto-play of a drawn Strike is the "
            + "engine's (SimEngine.HellraiserPlays, decision #121); the simulator runs no read model's AfterCardDrawnEarly",
        ["MinionPower"] = MoveRuleShape + "Ovicopter's Lay Eggs, a Minion on each egg it lays while a slot is free, in a loop of 3 (FromCode reads no application in a loop)",
        ["StrengthPower"] = MoveRuleShape + "Queen's Burn Bright for Me, Strength to each living ally in a loop over them, its amount a local by the Dread ascension",
        ["PainfulStabsPower"] = MoveRuleShape + TestSubjectRespawn,
        ["NemesisPower"] = MoveRuleShape + TestSubjectRespawn,
        ["SwipePower"] = MoveRuleShape + "Thieving Hopper's Thievery, a Swipe for each card it steals, in a loop over its targets with a roll for the card",
    };

    private const string FreeCardSources = "the free-card tab's sources (Procs/FreeCards, decisions #54, #531): which of your cards it makes free, by type (its BeforeCardPlayed's "
        + "and TryModifyEnergyCostInCombatLate's test), and the cost a card would have without them through the simulator's cost rule (SimEngine.LiveCost without these "
        + "classes). The power is read from its code for every simulation (decision #380); the tab's own type test stands beside the reading, as decision #531 left the tab";

    private const string RandomCostSources = "the free-card tab's table of the classes that change a card's cost in your hand by a roll (FreeCards.RandomCostSources, "
        + "NotRandomCosts: decision #531, the owner's call): which costs a player couldn't have seen behind a free power's 0. FreeCardsScanTests finds every class "
        + "whose code rolls a card's cost and holds it to the table, so a new one fails the catalog tests. What a player could know, not a rule of what the class does";

    private const string MoveRuleShape = "a MoveBranches rule's shape: the powers its move's code applies, in order, which MoveBranchTests holds to the move's code, and "
        + "which fails once MoveBranches.FromCode reads the move. The move: ";

    private const string TestSubjectRespawn = "Test Subject's Respawn, Painful Stabs on its first respawn and Nemesis on its second, by its Respawns count, which the move "
        + "stores before it tests it (FromCode would ask the count before the store)";
}
