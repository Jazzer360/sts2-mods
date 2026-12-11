namespace SpireQoL.Sim;

/// <summary>
/// A game command the simulator mirrors (docs/CARD_PROGRAMS.md B1): the game's hooks its simulated version runs, in order, each
/// once where it first runs. A hook counts when the simulator runs it for its models, or runs a listener of it in place (Thorns'
/// BeforeDamageReceived, Juggernaut's AfterBlockGained). <see cref="Runs"/> names the simulator code that runs it.
/// </summary>
public sealed record SimPipeline(string Name, string GameCommand, string Runs, IReadOnlyList<string> Hooks);

/// <summary>
/// Every pipeline the simulator mirrors, with its hooks in the order its code runs them. PipelineParityTests (catalog tests) reads
/// each game command's Hook calls on both game branches and lists every difference (a hook missing, one extra, or one out of order);
/// each is modelled or reviewed there. A change to the code named in <see cref="SimPipeline.Runs"/> updates its row.
/// </summary>
public static class SimPipelines
{
    public static readonly IReadOnlyList<SimPipeline> All = new SimPipeline[]
    {
        new("CreatureCmd.GainBlock", "CreatureCmd.GainBlock", "SimEngine.BlockOnce, SimEngine.ProcBlockFor", new[]
        {
            "ModifyBlock",               // CalcBlock
            "AfterModifyingBlockAmount", // the sources whose term changed the amount (Vambrace, Pael's Legion)
            "AfterBlockGained",          // GainBlock: the models (Juggernaut, Beacon of Hope: decision #559)
        }),
        new("CreatureCmd.Damage", "CreatureCmd.Damage", "SimEngine.Damage, after its caller's ModifiedDamage (HitOnce, ProcHitOn, RunDamage)", new[]
        {
            "ModifyDamage",                     // CalcDamage in the caller; the caps again in Damage for amounts given as final numbers
            "AfterModifyingDamageAmount",       // Slow, Intangible flash
            "BeforeDamageReceived",             // Thorns hits the dealer back...
            "ModifyHpLost",                     // ...then HpLossFor: BeforeOsty, BeforeOstyLate, AfterOsty, AfterOstyLate, worked out on what it left (beta, v0.115.0)...
            "AfterModifyingHpLostBeforeOsty",   // ...then the results applied, the sources that changed it told (TellHpLoss; main: as made, BranchRules.DamageWorkedOutFirst)...
            "AfterModifyingHpLostAfterOsty",    // ...BeforeOsty's, then AfterOsty's
            "AfterBlockBroken",                 // Burrowed, Hand Drill
            "AfterCurrentHpChanged",            // its HP lost (TellHpChanged: Red Skull asks its owner's HP on any change)
            "AfterDamageGiven",
            "AfterDamageReceived",
            "AfterDeath",                       // AllyDeaths, in the caller
        }),
        new("CreatureCmd.Damage on a player", "CreatureCmd.Damage", "SimEngine.Lands (every damage to a player: DamagePlayer, an enemy's hit in SimEngine.EnemyTurn)", new[]
        {
            "ModifyDamage",                     // IntentDamage, or the game's final numbers
            "BeforeDamageReceived",             // every listener's (the player's Thorns, read from its code)...
            "ModifyPreBlockDamageTarget",       // ...then what it does worked out on what that left (beta, v0.115.0): Wuppy takes it before block...
            "ModifyHpLost",                     // ...the BeforeOsty phase on the player (HpLossOnPlayer)...
            "ModifyUnblockedDamageTarget",      // ...Osty what gets past it (Die For You), the AfterOsty phase on him, his overkill's on the player
            "AfterModifyingHpLostBeforeOsty",   // the results applied: the HP-loss changes told (TellHpLoss; main: as made, BranchRules.DamageWorkedOutFirst)...
            "AfterModifyingHpLostAfterOsty",
            "ShouldDie",                        // Lose: Fairy in a Bottle, Lizard Tail...
            "AfterPreventingDeath",             // ...heal from 0
            "AfterCurrentHpChanged",            // the results loop: the player's (PlayerDamaged: its HP lost), then Osty's (TellOstyHit; main: Osty's first)...
            "AfterDamageGiven",                 // ...each result's hooks in turn...
            "AfterDamageReceived",              // every listener's in order (Flame Barrier and Reflect, read from their code)
            "AfterDeath",                       // the player it killed, once the damage is over (SimEngine.PlayerDeaths, decision #454)
        }),
        new("AttackCommand.Execute", "AttackCommand.Execute", "SimEngine.RunAttack", new[]
        {
            "BeforeAttack",
            "AfterAttack",
        }),
        new("PowerCmd.Apply", "PowerCmd.Apply", "SimEngine.ApplyPower, SimEngine.RunApplyPower", new[]
        {
            "ModifyPowerAmountGiven",               // Snecko Skull (it flashes here), Unsettling Lamp
            "ModifyPowerAmountReceived",            // Artifact takes a debuff...
            "AfterModifyingPowerAmountReceived",    // ...and loses a charge
            "AfterPowerAmountChanged",              // AfterPowerApplied
        }),
        new("CardPileCmd.Draw", "CardPileCmd.Draw", "SimEngine.DrawOne", new[]
        {
            "ShouldDraw",           // DrawStopper: the listeners in order, read (decision #702), AfterPreventingDraw told to the one that said no
            "ModifyShuffleOrder",   // the discard pile shuffled in (SimDrawPile.Shuffled: Perfect Fit on top)...
            "AfterShuffle",         // ...and its event (CardEvent.Shuffled)
            "AfterCardDrawn",       // CardEvent.Drawn: every listener's AfterCardDrawnEarly (Hellraiser's), then every listener's AfterCardDrawn: Iteration, Pagestorm, Void
        }),
        new("CardCmd.Exhaust", "CardCmd.Exhaust", "SimEngine.FireCardEvent (CardEvent.Exhausted)", new[]
        {
            "AfterCardExhausted",
        }),
        new("CardCmd.Discard", "CardCmd.Discard", "SimEngine.FireCardEvent (CardEvent.Discarded)", new[]
        {
            "AfterCardDiscarded",
        }),
        new("PlayerCmd.GainEnergy", "PlayerCmd.GainEnergy", "SimEngine.CountEvent (CardEvent.EnergyGained)", Array.Empty<string>()),
        new("OrbCmd.Channel", "OrbCmd.Channel", "SimEngine.ChannelOrb", new[]
        {
            "AfterOrbEvoked",       // full slots: the front orb's evoke (Thunder, in Evoke)
            "AfterOrbChanneled",    // Metronome
        }),
    };
}
