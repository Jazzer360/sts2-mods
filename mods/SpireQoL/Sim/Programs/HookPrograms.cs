using System.Text.Json.Serialization;

namespace SpireQoL.Sim;

/// <summary>
/// The game hooks a model read from its code can answer (decision #195), each where the simulator runs the same hook for every model
/// (SimModel): the card play's, the card events' (AfterCardEvent by its event), a power landing, and the damage and block math.
/// </summary>
public enum HookName
{
    BeforeCardPlayed,
    AfterCardPlayed,
    AfterCardDrawn,
    /// <summary>
    /// Hook.AfterCardDrawn's first pass (AfterCardDrawnEarly): every listener's, before any listener's AfterCardDrawn, its card the one drawn
    /// (SimState.DrawnCard: Hellraiser auto-plays a drawn Strike before Confused rolls its cost or Chains of Binding binds it).
    /// </summary>
    AfterCardDrawnEarly,
    AfterCardExhausted,
    AfterCardDiscarded,
    AfterCardGeneratedForCombat,
    AfterShuffle,
    AfterStarsSpent,
    AfterStarsGained,
    AfterEnergySpent,
    AfterArrowDislodged,
    AfterPowerAmountChanged,
    BeforeSideTurnEndVeryEarly,
    BeforeSideTurnEndEarly,
    BeforeSideTurnEnd,
    AfterSideTurnEnd,
    AfterSideTurnEndLate,
    ModifyCardPlayCount,
    AfterModifyingCardPlayCount,
    AfterDamageGiven,
    AfterDamageReceived,
    AfterDeath,
    ModifyDamageAdditive,
    ModifyDamageMultiplicative,
    ModifyDamageMultiplicativeLate,
    ModifyBlockAdditive,
    ModifyBlockMultiplicative,
    /// <summary>
    /// Hook.AfterModifyingBlockAmount(modifiedAmount, cardSource, cardPlay): told to the listeners whose term changed a block (CreatureCmd.GainBlock),
    /// with the amount it came to and its card play (Pael's Legion keeps the play whose block it doubled).
    /// </summary>
    AfterModifyingBlockAmount,
    /// <summary>PowerModel.AfterApplied: a new instance of the power landed (a copy of an instanced one: each application).</summary>
    AfterApplied,
    /// <summary>
    /// PowerModel.BeforeApplied(target, amount, applier, cardSource): a new instance of the power is about to land (PowerCmd.Apply, after the amount's
    /// passes), told to that power alone.
    /// </summary>
    BeforeApplied,
    /// <summary>
    /// Hook.BeforePowerAmountChanged(power, amount, target, applier, cardSource): a power is about to land or change (PowerCmd.Apply, ModifyAmount), told
    /// to every listener before the amount's passes; a new instance isn't on its target yet, so it isn't told of itself.
    /// </summary>
    BeforePowerAmountChanged,
    /// <summary>
    /// Hook.BeforeSideTurnStart as a side's turn starts: the enemies' (its participants the living enemies), or the players' next turn in a projection
    /// (its participants the living players and their pets: SimState.SideStarting).
    /// </summary>
    BeforeSideTurnStart,
    /// <summary>Hook.AfterSideTurnStart as a side's turn starts (the enemies', or the players' in a projection).</summary>
    AfterSideTurnStart,
    /// <summary>Hook.AfterSideTurnStart's second pass (AfterSideTurnStartLate) as a side's turn starts.</summary>
    AfterSideTurnStartLate,
    /// <summary>Hook.AfterOrbChanneled: an orb was channeled for a player (its player the hook's).</summary>
    AfterOrbChanneled,
    /// <summary>A command of the model's own another class calls (PoisonPower.Trigger, which Outbreak calls on each enemy's poison): ModelSpec.Commands.</summary>
    OwnCommand,
    /// <summary>Hook.ModifyHpLost's passes (SimEngine.HpLossPipeline): each a Modify hook on the HP the hit would take, in the game's order.</summary>
    ModifyHpLostBeforeOsty,
    ModifyHpLostBeforeOstyLate,
    ModifyHpLostAfterOsty,
    ModifyHpLostAfterOstyLate,
    /// <summary>Hook.AfterModifyingHpLostBeforeOsty and AfterOsty: told to the models whose pass changed the HP lost (a flash, Buffer's stack).</summary>
    AfterModifyingHpLostBeforeOsty,
    AfterModifyingHpLostAfterOsty,
    /// <summary>Hook.ModifyOrbValue: an orb's value as each listener in turn leaves it (FocusPower, InfusedCore), HookFact.OrbValueSoFar the amount so far.</summary>
    ModifyOrbValue,
    /// <summary>Hook.ModifyOrbPassiveTriggerCount (each listener's ModifyOrbPassiveTriggerCounts): how many times an orb's passive goes off (Gold-Plated Cables).</summary>
    ModifyOrbPassiveTriggerCounts,
    /// <summary>Hook.AfterModifyingOrbPassiveTriggerCount: told to the listeners whose term changed the count (a flash).</summary>
    AfterModifyingOrbPassiveTriggerCount,
    /// <summary>Hook.AfterOrbEvoked: an orb was evoked, with the creatures its evoke acted on (Thunder hits the living ones again).</summary>
    AfterOrbEvoked,
    /// <summary>An orb's own Passive (OrbModel.Passive), run each time OrbModel.TriggerPassive goes off: ModelKind.Orb's program.</summary>
    Passive,
    /// <summary>An orb's own Evoke (OrbModel.Evoke), run by OrbCmd's evoke: ModelKind.Orb's program.</summary>
    Evoke,
    /// <summary>
    /// An enchantment's own OnPlay (EnchantmentModel.OnPlay), run by the engine after each play's own effects (CardModel.OnPlayWrapper):
    /// ModelKind.Enchantment's program.
    /// </summary>
    OnPlay,
    /// <summary>Hook.BeforeAttack: an attack (AttackCommand) is about to make its hits (SimEngine.RunAttack): its attacker, props and card.</summary>
    BeforeAttack,
    /// <summary>Hook.AfterAttack: an attack made its hits.</summary>
    AfterAttack,
    /// <summary>Hook.ModifyDamage's cap (ModifyDamageCap): the most a damage can be, the smallest of the listeners' (SimEngine's caps).</summary>
    ModifyDamageCap,
    /// <summary>Hook.AfterModifyingDamageAmount: told to the listeners whose term changed a damage (a flash).</summary>
    AfterModifyingDamageAmount,
    /// <summary>
    /// Hook.BeforeDamageReceived: a damage worked out, about to meet its target's block (CreatureCmd.Damage, after Hook.ModifyDamage), on any creature:
    /// its dealer, target, props and card (Thorns hits the dealer back).
    /// </summary>
    BeforeDamageReceived,
    /// <summary>Hook.AfterArrowShot: a player tried a shot (ArrowCmd.TryShootArrow: with an arrow or with none), from a card or not: its shooter the hook's player.</summary>
    AfterArrowShot,
    /// <summary>Hook.AfterArrowImpaled: a player's arrow impaled a creature (ArrowCmd.ImpaleTarget), after the shot's attack: its shooter the hook's player.</summary>
    AfterArrowImpaled,
    /// <summary>
    /// Hook.ModifyPreBlockDamageTarget: the creature a damage hits instead, before its target's block, as each listener in turn leaves it (from none:
    /// Wuppy's Loyalty takes a powered attack on its player); a creature-valued return (HookFact.CreatureId).
    /// </summary>
    ModifyPreBlockDamageTarget,
    /// <summary>Hook.ModifyUnblockedDamageTarget: the creature that takes what got past the block, as each listener in turn leaves it (Die For You's Osty).</summary>
    ModifyUnblockedDamageTarget,
    /// <summary>Hook.ShouldAllowHitting: whether a creature can be hit and receive powers (Creature.IsHittable, CanReceivePowers): 1 it can.</summary>
    ShouldAllowHitting,
    /// <summary>
    /// Hook.ShouldPlay: whether a card auto-played plays (CardCmd.AutoPlay moves it to its result pile unplayed when a listener says no: Smoggy's Smog
    /// cards, decision #475): 1 it does. The card asked is the auto-play's card (HookArgs.Play).
    /// </summary>
    ShouldPlay,
    /// <summary>Hook.ShouldCreatureBeRemovedFromCombatAfterDeath: whether a creature leaves the fight as it dies (CreatureCmd.Kill): 1 it does.</summary>
    ShouldCreatureBeRemovedFromCombatAfterDeath,
    /// <summary>PowerModel.ShouldPowerBeRemovedAfterOwnerDeath: whether the power comes off its owner as it dies (Creature.RemoveAllPowersAfterDeath).</summary>
    ShouldPowerBeRemovedAfterOwnerDeath,
    /// <summary>
    /// Hook.ShouldPowerBeRemovedOnDeath: asked of every listener in the fight for each power on a creature as it dies (Creature.RemoveAllPowersAfterDeath):
    /// 1 it comes off; any listener's 0 keeps it on the dead creature (Illusion's: every buff and every temporary debuff).
    /// </summary>
    ShouldPowerBeRemovedOnDeath,
    /// <summary>
    /// Hook.AfterBlockBroken: a creature's block went to 0 under a damage or a block loss (CreatureCmd.Damage's results, CreatureCmd.LoseBlock): its
    /// target, and who broke it (the damage's dealer, the loss's card's player).
    /// </summary>
    AfterBlockBroken,
    /// <summary>Hook.ShouldClearBlock: whether a creature's block is cleared as its side's turn starts (CombatManager.StartTurn): 1 it is.</summary>
    ShouldClearBlock,
    /// <summary>
    /// Hook.ModifyCardPlayResultLocation: where a played card goes once its plays are over, as each listener in turn leaves it (CardModel.OnPlayWrapper,
    /// before the first play): a location-valued return (HookFact.ResultLocationSoFar the location so far).
    /// </summary>
    ModifyCardPlayResultLocation,
    /// <summary>Hook.AfterModifyingCardPlayResultLocation: told to the listeners whose return changed the location (Rebound's stack used, Nostalgia's flash).</summary>
    AfterModifyingCardPlayResultLocation,
    /// <summary>
    /// Hook.ModifyPowerAmountGiven's passes (PowerCmd.Apply, SimEngine.AmountGiven): each listener's additive term on the amount so far, then each one's
    /// multiplicative one; its power the one given, its giver the applier, its target the creature it lands on.
    /// </summary>
    ModifyPowerAmountGivenAdditive,
    ModifyPowerAmountGivenMultiplicative,
    /// <summary>Hook.AfterModifyingPowerAmountGiven: told to the listeners whose term changed a power's amount given (Snecko Skull's flash).</summary>
    AfterModifyingPowerAmountGiven,
    /// <summary>
    /// Hook.ModifyPowerAmountReceived's pass (PowerCmd.Apply and ModifyAmount, after the amount given: SimEngine.AmountReceived): each listener's
    /// TryModifyPowerAmountReceived on the amount so far, its out value the amount where it answers true (HookProgram.Modifies); its power the one
    /// landing, its target the creature it lands on, its applier who gives it.
    /// </summary>
    TryModifyPowerAmountReceived,
    /// <summary>Hook.AfterModifyingPowerAmountReceived: told to the listeners whose Try answered true (Ruined Helmet's flag spent).</summary>
    AfterModifyingPowerAmountReceived,
    /// <summary>
    /// Hook.ModifyEnergyCostInCombat's two passes (CardEnergyCost.GetWithModifiers, after the card's local modifiers) and Hook.ModifyStarCost's:
    /// each listener's Try on the cost so far (HookFact.CostSoFar), its out value the cost where it answers true (HookProgram.Modifies); its card the
    /// one costed (its pile HookFact.CardPile). The energy passes run wherever a simulation reads a hand card's cost (SimEngine.HandCost: decision
    /// #334), the star cost pass wherever it reads a hand card's star cost (SimEngine.HandStarCost: decision #386).
    /// </summary>
    TryModifyEnergyCostInCombat,
    TryModifyEnergyCostInCombatLate,
    TryModifyStarCost,
    /// <summary>
    /// Hook.ShouldStopCombatFromEnding: whether the fight goes on with no primary enemy alive (CombatManager.IsEnding: Infested's, Stock's and Steam
    /// Eruption's, whose deaths bring creatures in): 1 it stops it ending.
    /// </summary>
    ShouldStopCombatFromEnding,
    /// <summary>
    /// PowerModel.AfterRemoved(oldOwner): the power came off its owner (PowerCmd.Remove: RemoveInternal, then AfterRemoved; its amount as it was),
    /// told to that power alone, never to every listener.
    /// </summary>
    AfterRemoved,
    /// <summary>
    /// The players' next turn's start, each player's in turn (CombatManager.SetupPlayerTurn, run in a projection: decision #306): Hook.AfterEnergyReset
    /// (AfterEnergyReset, then Late), Hook.BeforeHandDraw (then Late), the hand's draw (left out: a roll), Hook.AfterPlayerTurnStart (Early, its own,
    /// Late); the hook's player that player (HookFact.EventIsOwners).
    /// </summary>
    AfterEnergyReset,
    AfterEnergyResetLate,
    BeforeHandDraw,
    BeforeHandDrawLate,
    AfterPlayerTurnStartEarly,
    AfterPlayerTurnStart,
    AfterPlayerTurnStartLate,
    /// <summary>
    /// Hook.AfterDiedToDoom: the creatures a Doom kill killed (DoomPower.DoomKill tells every listener the list it killed), HookItems.Told inside it
    /// (Book Repair Knife heals for each enemy whose death set off Fatal).
    /// </summary>
    AfterDiedToDoom,
    /// <summary>
    /// Hook.BeforePotionUsed and AfterPotionUsed (PotionModel.OnUseWrapper, decision #313): a potion of the hook's player is about to act, and
    /// acted; the hook's player its owner (potion.Owner: HookFact.EventIsOwners).
    /// </summary>
    BeforePotionUsed,
    AfterPotionUsed,
    /// <summary>Hook.AfterPotionProcured (PotionCmd.TryToProcure, decision #362): a potion joined its owner's belt; the hook's player its owner (potion.Owner: HookFact.EventIsOwners).</summary>
    AfterPotionProcured,
    /// <summary>Hook.AfterGoldGained (PlayerCmd.GainGold, decision #362): a player gained gold, more than none after ModifyGoldGained; the hook's player theirs.</summary>
    AfterGoldGained,
    /// <summary>
    /// Hook.AfterHandEmptied (CombatManager.CheckForEmptyHand, decision #436): the hook's player's hand holds nothing once their card's play or potion's
    /// use has resolved (SimEngine.HandEmptied); the hook's player theirs, the turn's phase HookFact.TurnPhase.
    /// </summary>
    AfterHandEmptied,
    /// <summary>
    /// Hook.ShouldTakeExtraTurn's two passes (CombatManager.SwitchFromPlayerToEnemySide, as the players' turn is over): whether the hook's player
    /// takes another turn before the enemies act, every listener's Early first; 1 they do. The hook's player is the one asked (HookFact.EventIsOwners).
    /// </summary>
    ShouldTakeExtraTurnEarly,
    ShouldTakeExtraTurn,
    /// <summary>
    /// Hook.AfterTakingExtraTurn (CombatManager.SwitchFromPlayerToEnemySide): the extra turn it gave the hook's player begins, told to the listener that gave
    /// it alone (Extra Turn goes down by one, Pael's Eye is used for the fight): run in a projection (decision #906), whose simulated turns go on past it.
    /// </summary>
    AfterTakingExtraTurn,
    /// <summary>
    /// Hook.AfterCreatureAddedToCombat: a creature joined the fight mid-fight (CreatureCmd.Add: a death that brings creatures in, SimEngine.Spawn),
    /// told to every listener; the creature added is HookWho.Asked and HookTarget.Added.
    /// </summary>
    AfterCreatureAddedToCombat,
    /// <summary>
    /// Hook.AfterCurrentHpChanged(creature, delta) (decision #425): a creature's HP changed, told to every listener wherever the game tells it
    /// (SimEngine.TellHpChanged, decision #424: a damage result's HP lost, a kill's, a heal's amount asked, an HP set); the creature is
    /// HookWho.Asked, the change HookFact.HpChange. Runs on the state given (inside a hit, a kill or a heal).
    /// </summary>
    AfterCurrentHpChanged,
    /// <summary>
    /// Hook.AfterAutoPrePlayPhaseEntered (CombatManager.RunAutoPrePlayPhase, decision #466): a player's auto-pre-play phase as their next turn starts,
    /// after the side's turn-start hooks and their orbs' passives, run in a projection; the hook's player theirs (HookFact.EventIsOwners).
    /// </summary>
    AfterAutoPrePlayPhaseEntered,
    /// <summary>
    /// Hook.ModifyKeywordsInCombat (CardModel.GetKeywordsWithSources with its Global source: CardModel.Keywords, decision #481): each listener's
    /// TryModifyKeywordsInCombat on a card, its return read as the keyword it adds (SimKeyword; None where it adds none); its card the one asked, as a
    /// cost hook's (HookArgs.Costed). The engine asks it wherever a simulation reads the keywords of a card it holds by its facts (SimEngine.KeywordAdded:
    /// a hand card Ethereal only through it, as its owner's turn ends).
    /// </summary>
    TryModifyKeywordsInCombat,
    /// <summary>
    /// Hook.ModifyXValue (CardModel.ResolveEnergyXValue and ResolveStarXValue, which an X-cost card's OnPlay calls, decision #489): each listener's X
    /// pass on the X so far (HookFact.XSoFar), its return the X it leaves; its card the card played (HookArgs.Play). The X a play's program uses is the
    /// game's own, read live through Hook.ModifyXValue (ProgramEvaluator.XValue); the engine asks each read pass of every play of an X-cost card
    /// (SimEngine.XPassesActed) whether it changes that X, and a pass that does acts on that play (its tab).
    /// </summary>
    ModifyXValue,
    /// <summary>
    /// Hook.AfterCardPlayed's second pass (AfterCardPlayedLate: CardModel.OnPlayWrapper, after every listener's AfterCardPlayed, for each play), told to
    /// every listener; its card play the one played (HookArgs.Play). Only cards' own hooks override it (Make It So's and Right Hand Hand's return to
    /// their owner's hand: decision #549).
    /// </summary>
    AfterCardPlayedLate,
    /// <summary>
    /// Hook.AfterAutoPostPlayPhaseEntered (CombatManager.EndPlayerTurnPhaseOneInternal, decision #553): a player's auto-post-play phase as the players'
    /// turn ends, before BeforeSideTurnEnd, told to every listener for each player ending the turn in turn; the hook's player theirs
    /// (HookFact.EventIsOwners). Only cards' own hooks are run on it (Howl from Beyond playing itself from its owner's exhaust pile).
    /// </summary>
    AfterAutoPostPlayPhaseEntered,
    /// <summary>
    /// Hook.AfterBlockGained(creature, amount, props, cardSource) (CreatureCmd.GainBlock, after the block landed and the fight's log has it, decision #559):
    /// told to every listener for every block gain, its creature HookWho.Asked, its amount the block it came to (HookFact.BlockModified, 0 for none):
    /// Juggernaut's hit on a random enemy.
    /// </summary>
    AfterBlockGained,
    /// <summary>
    /// Hook.AfterBlockCleared(creature) (CombatManager.StartTurn, decision #567): as a side's turn starts, after every creature of that side had its
    /// block cleared (Creature.AfterTurnStart) and before the players' SetupPlayerTurn, told to every listener once for each creature of the side in
    /// the fight's order, its creature HookWho.Asked: Block Next Turn's, Self-Forming Clay's and Toric Toughness's block, Horn Cleat's and Captain's
    /// Wheel's on their turn, Sparkling Rouge's Strength and Dexterity on its owner's third turn.
    /// </summary>
    AfterBlockCleared,
    /// <summary>
    /// Hook.ShouldDraw (CardPileCmd.DrawInternal, before anything is drawn or shuffled, decision #702): whether the hook's player draws, every listener
    /// asked in the game's order until one says no (No Draw's, Fiddle's); 1 they do. The hook's player the one drawing (HookFact.EventIsOwners); no simulated
    /// draw is the turn's hand draw (fromHandDraw false). Its steps are the Flash() its code makes as it says no (No Draw's), run where it stops a draw.
    /// </summary>
    ShouldDraw,
    /// <summary>Hook.AfterPreventingDraw: told to the listener whose ShouldDraw stopped a draw, and to it alone (Fiddle's flash).</summary>
    AfterPreventingDraw,
    /// <summary>
    /// Hook.AfterPreventingBlockClear (Creature.ClearBlock as its side's turn starts, decision #706): told to the listener whose ShouldClearBlock kept the
    /// creature's block (the first in the game's order to say no), and to it alone, the creature the hook's target: Blur's flash, Sturdy Clamp's block
    /// down to 10.
    /// </summary>
    AfterPreventingBlockClear,
    /// <summary>
    /// Hook.ShouldFlush (CombatManager.FlushPlayerHand as the players' turn ends, before AfterSideTurnEnd: decision #707): whether the hook's player's hand
    /// is flushed, every listener asked until one says no (Runic Pyramid's, Well-Laid Plans', Retain Hand's: no for their owner's); 1 it is. The hook's player
    /// the one whose hand it is (HookFact.EventIsOwners).
    /// </summary>
    ShouldFlush,
    /// <summary>
    /// Hook.ShouldDie's second pass (CreatureCmd.Kill of a player at 0 HP, unless forced, decision #715): whether the creature dies, every listener asked
    /// in the game's order until one says no, after every listener's ShouldDie (Fairy in a Bottle's, the engine's) said yes; the creature HookWho.Asked.
    /// Lizard Tail's: no for its owner while it's unused.
    /// </summary>
    ShouldDieLate,
    /// <summary>
    /// Hook.AfterPreventingDeath (CreatureCmd.Kill, after Hook.AfterDeath with wasRemovalPrevented true, decision #715): told to the listener whose
    /// ShouldDieLate held the death back, and to it alone, the creature the hook's target: Lizard Tail's flash, its use and its heal from 0.
    /// </summary>
    AfterPreventingDeath,
}

/// <summary>When an orb's passive goes off: the OrbModel trigger hook its class overrides with a call of TriggerPassive (OrbQueue calls them).</summary>
public enum OrbTrigger
{
    /// <summary>BeforeTurnEndOrbTrigger: as its owner's turn ends (OrbQueue.BeforeTurnEnd, in CombatManager.DoTurnEnd), front orb first.</summary>
    TurnEnd,
    /// <summary>AfterTurnStartOrbTrigger: as its owner's next turn starts (OrbQueue.AfterTurnStart, after Hook.AfterSideTurnStart): run in a projection.</summary>
    TurnStart,
}

/// <summary>What a loop of a model's code goes over (foreach): each item is HookWho.Each inside it.</summary>
public enum HookItems
{
    /// <summary>Every player in the fight (CombatState.Players), in their order.</summary>
    Players,
    /// <summary>Every enemy that can be hit (CombatState.HittableEnemies), as the loop starts.</summary>
    HittableEnemies,
    /// <summary>
    /// The owner's side's creatures (CombatState.GetTeammatesOf(base.Owner), itself included): for a player's model every player in their order and
    /// your Osty while he lives (the pets the simulator keeps), for an enemy's the living enemies.
    /// </summary>
    Teammates,
    /// <summary>
    /// The creatures of the side whose turn is ending (CombatState.GetCreaturesOnSide(side), its side a turn's-end hook's: SimState.SideEnding), alive:
    /// every player and their pets for the players', every living enemy for the enemies'.
    /// </summary>
    SideEnding,
    /// <summary>The creatures the hook is told (AfterDiedToDoom's creatures: the list a Doom kill killed), in its order.</summary>
    Told,
    /// <summary>
    /// The hits of the attack in progress (AttackCommand.Results, one list per hit: decision #422), in order, each its index; asked inside one, the hit's
    /// results are HitResults.
    /// </summary>
    AttackHits,
    /// <summary>The creatures the hit being asked landed on (one of AttackHits: that list's results, each its receiver), in the order they took it.</summary>
    HitResults,
}

/// <summary>A command of a model's own (a public method of its class that returns a Task and takes nothing: PoisonPower.Trigger), read as a program.</summary>
public sealed record CommandProgram(string Method, IReadOnlyList<HookStep> Steps);

/// <summary>
/// How a power's applications are kept (the game's PowerInstanceType): one instance its amounts stack into, a copy of its own per application
/// (Instanced: each The Bomb played counts down on its own), or a copy per applier (InstancedPerApplier: each player's Strangle).
/// </summary>
public enum PowerCopies { One, EachApplication, PerApplier }

/// <summary>
/// What a hook's code asks of its parameters and its model, each one game query (or a small family of them) translated once for every
/// model that asks it (SimAdapter.HookFacts): a closed set, as the card conditions' SimTest is.
/// </summary>
public enum HookFact
{
    /// <summary>The power's own amount (base.Amount).</summary>
    Amount,
    /// <summary>The card played is its owner's (cardPlay.Card.Owner == base.Owner, or .Creature == base.Owner).</summary>
    PlayIsOwners,
    /// <summary>The hook's card's type (the card played, drawn, exhausted or made), as SimCardType's number.</summary>
    CardType,
    /// <summary>The card played is Ethereal (its Keywords contain Ethereal).</summary>
    CardEthereal,
    /// <summary>The card played is a copy a replay made (CardModel.IsDupe: decision #455, Feral's test), as SimCard.Dupe has it.</summary>
    CardDupe,
    /// <summary>The card played can still be upgraded (cardPlay.Card.IsUpgradable: Razor Tooth's test), as the plays before left it.</summary>
    CardUpgradable,
    /// <summary>The card played's affliction is the class named in Of (cardPlay.Card.Affliction is Galvanized: SimCard.Affliction, by name).</summary>
    CardAffliction,
    /// <summary>
    /// The card played has the tag named in Of (its Tags contain Shiv); in a draw hook, the card drawn (its profile's tags: SimDrawCard.Tags, kept where a
    /// listener of the board asks them).
    /// </summary>
    CardTag,
    /// <summary>The card played's cost as it's played (EnergyCost.GetResolved()).</summary>
    CardEnergy,
    /// <summary>A card event's card is its owner's (card.Owner == base.Owner; a made card's creator is base.Owner).</summary>
    EventIsOwners,
    /// <summary>The event's card is of the class named in Of (card is Sadness).</summary>
    CardIs,
    /// <summary>It's its owner's side's turn (CurrentSide == Side): the players', until the enemy turn starts.</summary>
    OwnersTurn,
    /// <summary>The power landing was applied by its owner (applier == base.Owner).</summary>
    ApplierIsOwner,
    /// <summary>The power landing is the one named in Of (power is VulnerablePower).</summary>
    PowerIs,
    /// <summary>The power told is this model itself (power == this: its class, on its owner; Void Form's BeforePowerAmountChanged).</summary>
    PowerIsThis,
    /// <summary>
    /// A card's own hook (ModelKind.Card, decision #500): the event's card is this card (card == this: Void's AfterCardDrawn), a card of its class in its
    /// owner's piles, as one listener per class answers for each copy (the drawn profile's class: SimDrawCard.Listens).
    /// </summary>
    EventIsThisCard,
    /// <summary>
    /// A card's own hook (ModelKind.Card): this copy is in its owner's hand (base.Pile.Type == PileType.Hand: Regret's BeforeSideTurnEnd), a copy the engine
    /// runs the hook for out of the cards that act in that hand as the turn ends (SimPlayer.TurnEndCards: HookArgs.Copy), or out of every copy of its class in
    /// its owner's piles (decision #549: Make It So's base.Pile.Type != PileType.Hand; ReadModel.RunPileCopies, HookArgs.PileCopy).
    /// </summary>
    CopyInHand,
    /// <summary>
    /// A card's own hook (ModelKind.Card): the cards in this copy's pile (base.Pile.Cards.Count: Regret's count), its owner's hand for a copy in it
    /// (CopyInHand); unknown for a copy in any other pile, which the simulator doesn't follow by card.
    /// </summary>
    OwnPileCount,
    /// <summary>The power landing is one of the classes listed in Of, comma-separated (power is ITemporaryPower: the classes that are).</summary>
    PowerIn,
    /// <summary>How much of the power landed (amount).</summary>
    PowerAmount,
    /// <summary>The power landing is a debuff for its amount (power.GetTypeForAmount(amount) == Debuff).</summary>
    PowerIsDebuff,
    /// <summary>
    /// The power landing is a debuff at the amount it lands with so far (TryModifyPowerAmountReceived's canonicalPower.GetTypeForAmount(amount),
    /// Artifact's: SimModels.IsDebuffAt, from its class's Type, StackType and AllowNegative).
    /// </summary>
    PowerDebuffAtAmount,
    /// <summary>
    /// The power landing is shown (PowerModel.IsVisible, Artifact's: its class's IsVisibleInternal, read into its PowerRule, unless its Target is a
    /// player other than you; unknown where its Target isn't known).
    /// </summary>
    PowerVisible,
    /// <summary>The cost a card's cost hook is asked about so far (TryModifyEnergyCostInCombat's, its Late pass's and TryModifyStarCost's originalCost).</summary>
    CostSoFar,
    /// <summary>The pile of the card a cost hook is asked about (card.Pile.Type), as SimCardPile's number: your hand, or the play pile as it's played.</summary>
    CardPile,
    /// <summary>The stars a spend took (AfterStarsSpent's amount): the stars of the play spending them, as the simulator spends stars (one event a play).</summary>
    StarsSpent,
    /// <summary>The power landed on an enemy (power.Owner.IsEnemy).</summary>
    PowerOnEnemy,
    /// <summary>The damage's dealer is the owner (dealer == base.Owner).</summary>
    DealerIsOwner,
    /// <summary>The damage's dealer is one of the owner's pets (base.Owner.Pets.Contains(dealer): their Osty).</summary>
    DealerIsOwnersPet,
    /// <summary>The damage's or block's target is the owner (target == base.Owner).</summary>
    TargetIsOwner,
    /// <summary>The damage is a powered attack (props.IsPoweredAttack()).</summary>
    PoweredAttack,
    /// <summary>The block is a powered card's or move's (props.IsPoweredCardOrMonsterMoveBlock()).</summary>
    PoweredBlock,
    /// <summary>The damage or block is a card's or a monster move's (props.IsCardOrMonsterMove(): its Move flag), powered or not.</summary>
    CardOrMonsterMove,
    /// <summary>The damage or block comes from a card (cardSource != null).</summary>
    FromCard,
    /// <summary>The damage's or block's card is the owner's (cardSource.Owner.Creature == base.Owner).</summary>
    CardIsOwners,
    /// <summary>
    /// The owner takes part in the side's turn ending or starting (participants.Contains(base.Owner)): a living player as the players' turn ends, a
    /// living enemy as the enemies' starts and as it ends (CombatManager.EndEnemyTurnInternal: CreaturesOnCurrentSide).
    /// </summary>
    TakesPart,
    /// <summary>
    /// The amount the model bound to the play in progress is taken (its own data's Remove(cardPlay.Card, out amount), asked once a hook run):
    /// 1 when one was bound, which is then gone; the amount is <see cref="BoundTaken"/>.
    /// </summary>
    TakeBound,
    /// <summary>The amount this hook run took from what the model bound to the play (Remove's out value; 0 when none was).</summary>
    BoundTaken,
    /// <summary>
    /// How many card plays in progress the model has bound (its own list of the cards being played: Encore's cardsBeingPlayed.Count, each added at
    /// BeforeCardPlayed and taken at AfterCardPlayed: decision #713): a play an auto-play starts inside counts.
    /// </summary>
    BoundCount,
    /// <summary>The card play's count as the listeners before it left it (ModifyCardPlayCount's playCount).</summary>
    PlayCountSoFar,
    /// <summary>
    /// Where the played card goes as the listeners before it left it (ModifyCardPlayResultLocation's and AfterModifyingCardPlayResultLocation's location),
    /// as the simulator's SimResultLocation.
    /// </summary>
    ResultLocationSoFar,
    /// <summary>The HP a hit took past block (AfterDamageGiven's and AfterDamageReceived's result.UnblockedDamage).</summary>
    HitUnblocked,
    /// <summary>What a hit's block took (AfterDamageGiven's and AfterDamageReceived's result.BlockedDamage: Reflect's damage back).</summary>
    HitBlocked,
    /// <summary>
    /// The damage's card is the play the model bound (its own data's ContainsKey(cardSource): Rupture's, the card in play its BeforeCardPlayed bound),
    /// what it bound still there.
    /// </summary>
    SourceBound,
    /// <summary>The hook's card is there (AfterArrowShot's source: a shot a card makes).</summary>
    HookCardThere,
    /// <summary>The creature named in Creature is alive (creature.IsAlive).</summary>
    CreatureAlive,
    /// <summary>The owner's block (base.Owner.Creature.Block).</summary>
    OwnerBlock,
    /// <summary>The cards in the owner's hand (PileType.Hand.GetPile(base.Owner).Cards.Count; IsEmpty is this at 0).</summary>
    OwnerHandCount,
    /// <summary>The owner's energy as it stands (base.Owner.PlayerCombatState.Energy: SimPlayer.Energy; Pael's Tears' as its owner's turn ends).</summary>
    OwnerEnergy,
    /// <summary>The owner is dead (base.Owner.IsDead): a player who died, an enemy with no HP left.</summary>
    OwnerDead,
    /// <summary>The owner's turn number this turn (base.Owner.PlayerCombatState.TurnNumber: SimState.TurnNumberOf).</summary>
    TurnNumber,
    /// <summary>The fight's round (combatState.RoundNumber, base.Owner.CombatState.RoundNumber: SimState.RoundNumber).</summary>
    RoundNumber,
    /// <summary>The owner's orbs of the kind named in Of (OrbQueue.Orbs.Count(o => o is FrostOrb): an OrbKind's name), or all of them with none (OrbQueue.Orbs.Count).</summary>
    OwnerOrbCount,
    /// <summary>
    /// The creature that died is the one who applied this power (AfterDeath's creature == base.Applier): the power keeps its applier as its Data
    /// (DataCreature), from the adapter's read and from where it lands (ModelSpec.UsesApplier).
    /// </summary>
    DeadIsApplier,
    /// <summary>The creature that died is the owner (AfterDeath's creature == base.Owner).</summary>
    DeadIsOwner,
    /// <summary>The death AfterDeath is told was held back (its wasRemovalPrevented: Fairy in a Bottle, Lizard Tail).</summary>
    RemovalPrevented,
    /// <summary>The power has an applier (base.Applier isn't null): its Data names one (ModelSpec.UsesApplier).</summary>
    HasApplier,
    /// <summary>The power's applier is a player (base.Applier?.Player isn't null).</summary>
    ApplierIsPlayer,
    /// <summary>The card played is its applier's (cardPlay.Card.Owner == base.Applier.Player).</summary>
    PlayIsAppliers,
    /// <summary>The creature named in Creature is there (dealer != null, target != null).</summary>
    CreatureThere,
    /// <summary>The creature named in Creature is a player (creature.IsPlayer, creature.Player != null): a pet (Osty) isn't.</summary>
    CreatureIsPlayer,
    /// <summary>The creature named in Creature is a monster (creature.IsMonster): an enemy, or a pet (Osty).</summary>
    CreatureIsMonster,
    /// <summary>The creature named in Creature has the power named in Of (creature.HasPower&lt;T&gt;(), creature.GetPower&lt;T&gt;() != null).</summary>
    CreatureHasPower,
    /// <summary>The creature named in Creature is a player with the relic named in Of (creature.Player?.GetRelic&lt;T&gt;() != null).</summary>
    CreatureHasRelic,
    /// <summary>The amount of the power named in Of on the creature named in Creature (a called power's base.Amount: Cruelty's).</summary>
    CreaturePowerAmount,
    /// <summary>The creatures named in Creature and Other are the same one (target == base.Owner of a model called on another creature).</summary>
    SameCreature,
    /// <summary>The creatures named in Creature and Other are on the same side (creature.Side == base.Owner.Side).</summary>
    SameSide,
    /// <summary>The creature named in Creature is on the players' side (its Side is CombatSide.Player, a side named).</summary>
    CreatureOnPlayersSide,
    /// <summary>
    /// The creature named in Creature is on the side whose turn is ending or starting (a SideTurnEnd or SideTurnStart hook's side: CombatState.CurrentSide,
    /// the players' as your turn ends or starts, the enemies' as theirs does: decision #306).
    /// </summary>
    CreatureOnEndingSide,
    /// <summary>
    /// It's the enemies' turn (CombatState.CurrentSide == CombatSide.Enemy): from the enemy turn's start, through its end (a SideTurnEnd hook's
    /// side == CombatSide.Enemy: the enemies' side's turn is the one ending).
    /// </summary>
    EnemiesTurn,
    /// <summary>
    /// The power named in Of summed over the owner's living opponents (Sum(Where(CombatState.GetOpponentsOf(base.Owner), c =&gt; c.IsAlive),
    /// a =&gt; a.GetPowerAmount&lt;T&gt;()): PoisonPower.TriggerCount's Accelerant): the living players for an enemy, the living enemies for a player.
    /// </summary>
    OpponentsPowerAmount,
    /// <summary>The round's counter of the counter loop whose sum is being worked out (HookSum, decision #562: PoisonPower's tick i).</summary>
    LoopRound,
    /// <summary>The card a damage or block comes from is the class named in Of (`cardSource is SovereignBlade`: Conqueror's).</summary>
    SourceCardIs,
    /// <summary>The card a damage or block comes from has the tag named in Of (`cardSource.Tags.Contains(CardTag.Shiv)`: Phantom Blades', decision #491).</summary>
    SourceCardTag,
    /// <summary>What the hit dealt, its block included (result.TotalDamage: Mighty Wings' threshold, Reaper Form's Doom).</summary>
    HitTotal,
    /// <summary>
    /// The card exhausted is an Ethereal card its owner's turn end exhausts (AfterCardExhausted's causedByEthereal: Dark Embrace and Joss Paper count
    /// it, to act as the turn ends), not one a play exhausts: SimState.EtherealNow.
    /// </summary>
    CausedByEthereal,
    /// <summary>The HP the hit would take as the HP-loss pipeline reaches this pass (Hook.ModifyHpLost*'s amount: the passes before it applied).</summary>
    HpLostSoFar,
    /// <summary>The orb a hook is given is its owner's (orb.Owner == base.Owner, base.Owner.Player).</summary>
    OrbIsOwners,
    /// <summary>The orb a hook is given is of the kind named in Of (orb is LightningOrb: an OrbKind's name).</summary>
    OrbIs,
    /// <summary>The orb's value as the listeners before this one left it (ModifyOrbValue's value).</summary>
    OrbValueSoFar,
    /// <summary>An orb passive's trigger count as the listeners before this one left it (ModifyOrbPassiveTriggerCounts' triggerCount).</summary>
    TriggerCountSoFar,
    /// <summary>The orb is its owner's front orb (orb == base.Owner.PlayerCombatState.OrbQueue.Orbs[0]).</summary>
    OrbIsFront,
    /// <summary>The enemies that can be hit (CombatState.HittableEnemies.Count; a player's model's hittable opponents).</summary>
    HittableEnemyCount,
    /// <summary>The card played is the model's own card (cardPlay.Card == base.Card: an enchantment's card).</summary>
    PlayIsModelCard,
    /// <summary>Whom the model's own card is aimed at (base.Card.TargetType), as SimPlay.Target's number (an enchantment's card: Inky's every enemy).</summary>
    ModelCardTargets,
    /// <summary>Whom the card played is aimed at (a play-shape hook's card.TargetType: Tag Team's AnyEnemy or AllEnemies), as SimPlay.Target's number.</summary>
    PlayCardTargets,
    /// <summary>
    /// The damage's or block's props have the flag named in Of (props.HasFlag(ValueProp.Unpowered): a SimProps name, the game's flag by its name),
    /// or an attack's (command.DamageProps.HasFlag(ValueProp.FromArrow)).
    /// </summary>
    PropsHave,
    /// <summary>The attack's id in this simulation (BeforeAttack's and AfterAttack's command: AttackInfo.Id), as a model keeps it (decision #228).</summary>
    AttackId,
    /// <summary>The id of the attack under way (SimState.CurrentAttack; 0 outside an attack): a Modify hook's damage is that attack's hit.</summary>
    CurrentAttack,
    /// <summary>The attack's card's identity (its HandId; 0 for none, or a card not read from a hand), as a model keeps it.</summary>
    AttackCardId,
    /// <summary>The identity of the card a damage comes from (cardSource: its HandId; 0 for none).</summary>
    SourceCardId,
    /// <summary>The attack is a card's (command.ModelSource is CardModel): the simulator's attacks are card plays', so whether it has a card.</summary>
    AttackFromCard,
    /// <summary>
    /// The attack has a result on the creature named in Creature (FirstOrDefault(SelectMany(command.Results, r =&gt; r), r =&gt; r.Receiver == creature) != null:
    /// Skittish's): one of its hits landed on it (SimState.AttackResults, decision #421).
    /// </summary>
    AttackResultOn,
    /// <summary>The HP the attack's first result on the creature named in Creature took past block (that result's UnblockedDamage), 0 for none.</summary>
    AttackUnblockedOn,
    /// <summary>
    /// The HP the hit being asked (an AttackHits item) took past block on the creature named in Creature (its result there: a HitResults item's
    /// UnblockedDamage, decision #422), 0 for none.
    /// </summary>
    HitUnblockedOn,
    /// <summary>The id of a creature the code names (Creature), as a model keeps it (the attacker of the attack it keeps); Who.None for none.</summary>
    CreatureId,
    /// <summary>
    /// A creature the code names (Creature) is a player's pet, the one the simulator keeps (Who.YourOsty): its monster is the class Player.Osty gets
    /// (creature.Monster is Osty).
    /// </summary>
    CreatureIsPet,
    /// <summary>
    /// A creature the code names shows infinite HP (c.HpDisplay.IsInfinite(): Hellraiser's test of every hittable enemy, decision #718), as
    /// SimEnemy.HpShownInfinite has it; no player or pet does.
    /// </summary>
    CreatureHpShownInfinite,
    /// <summary>The card a damage or block comes from is being played (cardSource.Pile.Type == PileType.Play): the damage's card play is there.</summary>
    SourceInPlay,
    /// <summary>Which play of its card play the damage's card is in (cardSource.CurrentPlayIndex: 0 the first).</summary>
    SourcePlayIndex,
    /// <summary>The Modify hook is given a card play (cardPlay != null): the damage's or block's.</summary>
    FromPlay,
    /// <summary>One of the damage's card's own values, by its key in Of (heavyShot.DynamicVars["AimMultiplier"]: SimCard.Vars); 0 when it has none.</summary>
    SourceCardVar,
    /// <summary>The amount a power is applied with as PowerCmd.Apply scales it for the players (GetScaledAmountForMultiplayer's amount: PowerRule).</summary>
    ScaledAmount,
    /// <summary>
    /// The players in the fight (combatState.Players.Count, base.Owner.CombatState.RunState.Players.Count): you and your teammates, one who died among
    /// them (the run's players stay its players).
    /// </summary>
    PlayerCount,
    /// <summary>
    /// The fight's multiplayer scaling (MultiplayerScalingModel.GetMultiplayerScaling(encounter, act): SimState.EncounterScaling, read by the adapter
    /// from the game's own math).
    /// </summary>
    EncounterScaling,
    /// <summary>
    /// The stars the card played spent (cardPlay.Resources.StarsSpent): its card's stars (SimCard.Stars), the same on each play of its card play,
    /// as the game hands every play the one resources the card was paid with (CardModel.OnPlayWrapper); none for an auto-play, which pays nothing.
    /// </summary>
    PlayStars,
    /// <summary>The play is its card play's last (cardPlay.IsLastInSeries: PlayIndex == PlayCount - 1).</summary>
    PlayIsLast,
    /// <summary>The play is an auto-play (cardPlay.IsAutoPlay: a card a card or a power played, SimCardPlay.AutoPlay).</summary>
    PlayIsAutoPlay,
    /// <summary>
    /// The HP of the creature named in Creature (creature.CurrentHp: Shriek's target.CurrentHp &lt;= base.Amount), 0 for one dead or gone; a player
    /// whose HP the simulation doesn't know makes it unknown.
    /// </summary>
    CreatureHp,
    /// <summary>
    /// The card played gains its player the melody named in Of ("Wah", "Cho", "Ki"): MelodyCmd.IsFirstPlayOfMelody (v0.115.0, decision #759), as it
    /// started (SimCardPlay.FirstThisTurn: SimKeys.FirstOfMelody).
    /// </summary>
    PlayGainsMelody,
    /// <summary>
    /// The player Of names holds the melody named in Of's tag ("Wah", "Cho", "Ki"): MelodyCmd.HasMelody (v0.115.0, decision #759) of the owner's player
    /// (their turn counts: SimKeys.HoldsMelody).
    /// </summary>
    HoldsMelody,
    /// <summary>The melodies the owner's player holds (MelodyCmd.MelodyCount, v0.115.0, decision #759: SimKeys.MelodyCount).</summary>
    MelodyCount,
    /// <summary>
    /// Which completion of the three melodies the owner's player is in (MelodyCmd.AllMelodiesCompletion, v0.115.0, decision #763): with Of "Play", as the
    /// card played started, its own tags counted (SimCardPlay.MelodyCompletion); with none, now (SimKeys.MelodyCompletion). -1 where they don't hold all
    /// three (the game's null: its HasValue is this at 0 or more).
    /// </summary>
    MelodyCompletion,
    /// <summary>The damage an HP-loss pass is asked of is a poison tick's preview (its timing DamagePreviewTiming.Poison: DamageCtx.PoisonPreview, decision #761), 1 or 0.</summary>
    PoisonPreview,
    /// <summary>
    /// The identity of the card play the hook names (its cardPlay: a play hook's, a Modify or AfterModifying hook's block's or damage's), as a model keeps
    /// it (a CardPlay kept in its own data or a field: Stretch's, Pael's Legion's): SimCardPlay.Serial, 0 for none (decision #269).
    /// </summary>
    PlaySerial,
    /// <summary>
    /// The identity of the card play a hit's card comes from, in a hook given its card and no card play (AfterDamageReceived's and AfterDamageGiven's
    /// cardSource, as Curl Up keeps it): the card play under way when its card is the one played (SimCardPlay.Serial), 0 for none: no card, or a card
    /// outside its play (decision #274).
    /// </summary>
    HitCardPlaySerial,
    /// <summary>The run is on the Dread ascension (AscensionHelper.IsDread: SimState.Dread, beta only; a player knows it), as a monster's code asks it (Ceremonial Beast's RitualAmount).</summary>
    Dread,
    /// <summary>
    /// The card played gains block (CardModel.GainsBlock: SimCard.GainsBlock); with Of "Source", the card a damage or block comes from (cardSource).
    /// </summary>
    CardGainsBlock,
    /// <summary>The card played has an enchantment (card.Enchantment != null: SimCard.Enchanted); with Of "Source", the damage's or block's card.</summary>
    CardEnchanted,
    /// <summary>
    /// The card played's enchantment gains block on play (EnchantmentModel.GainsBlock, beta: Adroit's: SimCard.EnchantmentGainsBlock); with Of "Source",
    /// the damage's or block's card's.
    /// </summary>
    EnchantmentGainsBlock,
    /// <summary>The block a gain came to as the listeners left it (AfterModifyingBlockAmount's modifiedAmount).</summary>
    BlockModified,
    /// <summary>The hit was fully blocked (AfterDamageGiven's and AfterDamageReceived's result.WasFullyBlocked: DamageEvent.FullyBlocked).</summary>
    HitFullyBlocked,
    /// <summary>
    /// The monster of the creature named in Creature is the class named in Of (base.Owner.Monster is BowlbugRock): an enemy's SimEnemy.Monster; no
    /// player is a monster, and the pet the simulator keeps is CreatureIsPet's.
    /// </summary>
    CreatureMonsterIs,
    /// <summary>
    /// Its own monster's next move is the move a property of its own holds (Queen's base.NextMove == BurnBrightForMeState: decision #427), the property
    /// named in Of: the enemy's NextMoveId against that move's id as the adapter read it (SimEnemy.SetMoves); unknown where either isn't known.
    /// </summary>
    NextMoveIs,
    /// <summary>
    /// The fight is over or ending (CombatManager.IsOverOrEnding: no primary enemy alive and nothing holding the end back, SimEngine.FightEnding), as a
    /// model's code asks it (Doom's turn-end kill doesn't run then).
    /// </summary>
    FightEnding,
    /// <summary>
    /// The death of the creature named in Creature sets off Fatal (every power on it answers ShouldOwnerDeathTriggerFatal true: Book Repair Knife's
    /// count): SimEnemy.DeathSetsOffFatal, as the adapter read it from its powers' code; unknown where it couldn't be read.
    /// </summary>
    CreatureDeathSetsOffFatal,
    /// <summary>
    /// The power on the creature named in Creature answers its own question, Of naming both ("DoomPower.IsOwnerDoomed": its owner's HP at most its
    /// amount), read from that power's code (ModelSpec.Tests) for that creature: 0 when it doesn't have the power.
    /// </summary>
    CreaturePowerTest,
    /// <summary>The potions in the owner's belt (base.Owner.Potions.Count(); Any() is this above 0): SimPlayer.Potions (decision #313).</summary>
    OwnerPotionCount,
    /// <summary>The change AfterCurrentHpChanged is told (its delta: the HP gained, less than 0 for HP lost; decision #425).</summary>
    HpChange,
    /// <summary>
    /// The max HP of the creature named in Creature (creature.MaxHp: Red Skull's threshold), as it stands in the simulation (a max HP lost or gained
    /// moves it); a player's, an enemy's or a pet's the simulation doesn't know makes it unknown.
    /// </summary>
    CreatureMaxHp,
    /// <summary>
    /// The phase of the hook's player's turn (player.PlayerCombatState.Phase, the game's PlayerTurnPhase by its number: decision #436), as the
    /// simulation stands: the enemies' turn None, a projected turn's start Start, the turn's end's auto-plays AutoPostPlay, else Play; Start through the
    /// whole of an extra turn others take (decision #927).
    /// </summary>
    TurnPhase,
    /// <summary>
    /// A list of another power's own data on the creature named in Creature holds the creature named in Other (decision #451: InterceptPower's
    /// coveredCreatures.Contains(c), its own method's test where Covered calls it): Of is the power's class and the list
    /// ("InterceptPower.Data.coveredCreatures"), as PowerListStep keeps it (each creature's count there: SimKeys.PerCreature).
    /// </summary>
    ListHolds,
    /// <summary>
    /// The count of a list of another power's own data on the creature named in Creature (decision #454: InterceptPower.IsCovering, its getter's
    /// coveredCreatures.Count &gt; 0, where Covered asks it): Of is the power's class and the list, as <see cref="ListHolds"/>'s, kept as PowerListStep keeps it.
    /// </summary>
    ListCount,
    /// <summary>
    /// A copy of this power on its owner has the applier this run's copy has (decision #454: Covered's AfterRemoved,
    /// oldOwner.GetPowerInstances&lt;CoveredPower&gt;().Any(c =&gt; c.Applier == base.Applier)): the copies its owner holds as it's asked, each with its
    /// applier (its Data); in AfterRemoved, the applier the copy that came off had.
    /// </summary>
    CopyWithApplier,
    /// <summary>
    /// The card played costs X energy (cardPlay.Card.EnergyCost.CostsX: Chemical X's BeforeCardPlayed); with Of "Source", the card a damage or block
    /// comes from (One for All's cardSource.EnergyCost.CostsX, decision #653).
    /// </summary>
    CardCostsX,
    /// <summary>The card played's star cost is X (cardPlay.Card.HasStarCostX: Chemical X's BeforeCardPlayed).</summary>
    CardStarCostX,
    /// <summary>
    /// The X a card's X pass is asked about so far (ModifyXValue's originalValue, decision #489: the energy or stars the play spent, CardModel.
    /// ResolveEnergyXValue's EnergyCost.CapturedXValue or ResolveStarXValue's LastStarsSpent, after the listeners before it).
    /// </summary>
    XSoFar,
    /// <summary>
    /// The identity of the card play whose card a power application names as its cardSource (decision #494: BeforePowerAmountChanged's and
    /// ModifyPowerAmountGiven's passes' cardSource, SimState.PowerCardSource): the card played for a card's own application (its OnPlay's, its
    /// enchantment's), 0 for a model's hook's (the game's hooks pass null).
    /// </summary>
    PowerCardSource,
    /// <summary>
    /// A card's own value (its DynamicVars, by its key in Of) in a step of its own hook that acts only where the event's card is this one
    /// (EventIsThisCard, decision #529: Epic Retrieval's Energy where its own hit knocked the arrow loose): that copy's, as the event's card has it
    /// (SimCard.Vars: the play in progress's card for an arrow knocked loose), so an upgraded copy gives its own.
    /// </summary>
    EventCardVar,
    /// <summary>
    /// The attack's attacker is its owner's Osty (command.Attacker == base.Owner.Osty: Flatten's AfterAttack, decision #530): the attack's dealer
    /// (AttackInfo.Dealer) is the owner's Osty's id (Who.OstyOf).
    /// </summary>
    AttackerIsOwnersOsty,
    /// <summary>
    /// A card's own hook (ModelKind.Card, decision #537): the card a damage comes from is this card (cardSource == this: Wah Hammer's
    /// ModifyDamageMultiplicative), a card of its class played by its owner (the damage's card play: DamageCtx.Play), as one listener per class answers
    /// for each copy. A card made at random, or known only by what a pick took, has a class the simulation doesn't follow: unknown.
    /// </summary>
    SourceIsThisCard,
    /// <summary>
    /// A card's own hook (ModelKind.Card, decision #549): this copy is in the pile named in Of (base.Pile.Type == PileType.Discard: Right Hand Hand's and
    /// Whistling Arrows'), a copy the engine runs the hook for out of every copy of its class in its owner's piles (ReadModel.RunPileCopies: HookArgs.PileCopy).
    /// A copy whose pile the simulation lost track of is unknown.
    /// </summary>
    CopyPile,
    /// <summary>A shot had an arrow to shoot (AfterArrowShot's arrow != null: ArrowCmd.TryShootArrow tells the hook either way, decision #549).</summary>
    ShotHadArrow,
    /// <summary>
    /// The power's amount as its owner's side's turn started (PowerModel.AmountOnTurnStart, decision #585: Creature.BeforeTurnStart sets it on each power
    /// of the side's creatures before Hook.BeforeSideTurnStart; a power put on later has 0): Summon Next Turn's and God Byrd's AfterPlayerTurnStart test it.
    /// Read where the simulator starts that turn (the players' next turn in a projection: SimState.PowersAsTurnStarted); anywhere else unknown.
    /// </summary>
    AmountOnTurnStart,
    /// <summary>
    /// The card played is upgraded (card.IsUpgraded: SimCard.Upgraded, as the plays before left it: an upgrade in the simulation gives its upgraded copy);
    /// with Of "Source", the card a damage or block comes from (Miniature Cannon's cardSource.IsUpgraded, decision #653).
    /// </summary>
    CardUpgraded,
    /// <summary>
    /// The energy the card played spent (cardPlay.Resources.EnergySpent, decision #653: One for All's): what PlayCardAction's SpendResources took, the
    /// card's cost as it's played (SimCard.Energy, an X cost's X), the same on each play of its card play; none for an auto-play, which pays nothing
    /// (CardCmd.AutoPlay's EnergySpent = 0).
    /// </summary>
    PlayEnergySpent,
    /// <summary>The block of the creature named in Creature (creature.Block: Sturdy Clamp's of the creature whose block it kept, decision #706), 0 for one dead or gone.</summary>
    CreatureBlock,
    /// <summary>
    /// The card drawn is one of the hand's draw as its owner's turn starts (a draw hook's fromHandDraw: Speedster's !fromHandDraw, decision #871). No simulation
    /// makes that draw (a projection leaves it out: decision #306), so a simulated draw never is; what reads it says which listeners the hand's draw a
    /// projection goes past can't set off (SkipListener.NotOnTheHandDraw).
    /// </summary>
    HandDraw,
    /// <summary>
    /// The card a pile change moved is now in its owner's run deck (AfterCardChangedPiles' card.Pile.Type == PileType.Deck: Book of Five Rings', Lucky Fysh's,
    /// Bing Bong's, Darkstone Periapt's, decision #878). Those hooks run in no simulation (they act outside fights: Diagnostics/OutOfCombatHooks.txt); what
    /// reads it says which listeners a draw a projection leaves out can't set off (SkipListener.OnlyIntoTheDeck): a draw moves cards between the fight's piles.
    /// </summary>
    MovedIntoTheDeck,
}

/// <summary>A creature a hook's code names: its model's owner, or one of what the hook was given (the dealer, the target, the dead...).</summary>
public enum HookWho
{
    /// <summary>The model's owner (base.Owner, base.Owner.Creature).</summary>
    Owner,
    /// <summary>The damage's dealer (dealer: a Modify hook's, a hit's).</summary>
    Dealer,
    /// <summary>The damage's or block's target (target: a Modify hook's, a hit's).</summary>
    Target,
    /// <summary>The creature that died (AfterDeath's creature).</summary>
    Dead,
    /// <summary>The creature the power landing landed on (power.Owner in AfterPowerAmountChanged).</summary>
    PowerOwner,
    /// <summary>Who applied this power (base.Applier, kept as its Data).</summary>
    Applier,
    /// <summary>The player who made the card a created-card hook is told of (AfterCardGeneratedForCombat's creator: decision #903), none for a card no one made.</summary>
    Creator,
    /// <summary>No creature (a null the code passes: PowerCmd.Apply with no applier).</summary>
    NoOne,
    /// <summary>The item of the loop the step is in (a ForEachStep's: each player, each enemy).</summary>
    Each,
    /// <summary>
    /// The item of the loop or list around the one Each is of (decision #422: a lambda inside a lambda, its own parameter Each and the outer's this):
    /// Suck's result whose pets' results the inner lambda asks.
    /// </summary>
    Outer,
    /// <summary>The attack's attacker (BeforeAttack's and AfterAttack's command.Attacker).</summary>
    Attacker,
    /// <summary>The player whose card the attack is (command.ModelSource as a card, its Owner): the play's.</summary>
    AttackCardOwner,
    /// <summary>The creature a redirect is so far (ModifyPreBlockDamageTarget's target: the listeners before it left it; none at first).</summary>
    RedirectSoFar,
    /// <summary>The creature a Should hook asks about (ShouldAllowHitting's and ShouldCreatureBeRemovedFromCombatAfterDeath's creature).</summary>
    Asked,
    /// <summary>The player of the card play the hook names (cardPlay.Player: a play hook's, a Modify or AfterModifying hook's block's or damage's play).</summary>
    PlayOwner,
    /// <summary>The player whose card a damage or block comes from (cardSource.Owner: its card play's player).</summary>
    SourceCardOwner,
    /// <summary>Who broke a creature's block (AfterBlockBroken's breaker: the damage's dealer, a block loss's card's player), or no one.</summary>
    Breaker,
    /// <summary>The creature the card play is aimed at (a play hook's cardPlay.Target: SimCardPlay.Target), or none.</summary>
    PlayTarget,
    /// <summary>The creature a potion is used on (BeforePotionUsed's and AfterPotionUsed's target: SimPotionUse.Target), or none.</summary>
    PotionTarget,
    /// <summary>The first creature of a list the code works out (list[0], First(list): Surrounded's first hittable enemy), its list the creature's Listed; none when it's empty.</summary>
    FirstListed,
    /// <summary>
    /// The creature the attack is aimed at alone (BeforeAttack's and AfterAttack's command.SingleTarget: AttackInfo.SingleTarget), set where the game's
    /// command is built with Targeting; none for an attack at every opponent or at random ones (TargetingAllOpponents, TargetingRandomOpponents, a
    /// monster's, an attack context's).
    /// </summary>
    AttackSingleTarget,
}

/// <summary>A creature a hook's code names (HookWho), or the player who owns it when it's a pet (creature.PetOwner.Creature: Osty's player).</summary>
public sealed record HookCreature(HookWho Who)
{
    public bool PetOwner { get; init; }

    /// <summary>The list whose first creature a FirstListed is (its items, unfiltered); null for any other.</summary>
    public HookItems? Listed { get; init; }

    public override string ToString() => (Listed is { } listed ? $"{Who}({listed})" : Who.ToString()) + (PetOwner ? ".PetOwner" : "");
}

/// <summary>
/// An operation of the code on two values (decimal throughout; a true-or-false is 1 or 0). Min and Max are Math.Min and Math.Max
/// (PoisonPower.TriggerCount's Min(Amount, 1 + Accelerant)); Power is Math.Pow, in doubles (Shadowmeld's 2^Amount).
/// </summary>
public enum HookOperation { Add, Subtract, Multiply, Divide, Remainder, Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual, And, Or, Min, Max, Power }

/// <summary>A value a hook's code works out (an amount, a test), read from its instructions: decimal, a true-or-false is 1 or 0.</summary>
public abstract record HookValue;

/// <summary>A constant in the code.</summary>
public sealed record HookConstant(decimal Value) : HookValue;

/// <summary>What the hook's parameters or its model say (HookFact), with the class it names when it names one.</summary>
public sealed record HookFactValue(HookFact Fact) : HookValue
{
    public string? Of { get; init; }

    /// <summary>The creature a creature's fact is about (CreatureThere, CreatureHasPower, SameCreature...); null for the others.</summary>
    public HookCreature? Creature { get; init; }

    /// <summary>The other creature a comparison of two is about (SameCreature, SameSide).</summary>
    public HookCreature? Other { get; init; }
}

/// <summary>
/// One of the model's values (base.DynamicVars[Key]), as the adapter read it (SimEngine.Var); its canonical value (the class's CanonicalVars, read
/// from its code) when the state has none.
/// </summary>
public sealed record HookVar(string Key) : HookValue
{
    public decimal Canonical { get; init; }
}

/// <summary>
/// One of the model's own fields or properties (Kunai's AttacksPlayedThisTurn): simulator state (SimPlayer.Fields, SimEnemy.Fields), seeded from
/// the game and changed by its programs' stores.
/// </summary>
public sealed record HookField(string Field) : HookValue
{
    /// <summary>The prefix of one of a model's own values kept as its state ("Var.CardsLeft"): one its code stores, or each copy's own.</summary>
    public const string VarPrefix = "Var.";

    /// <summary>
    /// The prefix of a test its code makes of the run and its own state alone, fixed for the fight (decision #594: Fur Coat's marked room,
    /// "Board.this.GetMarkedCoords().Contains(...)"): decided where the adapter reads the board, 1 when it holds and 0 when it doesn't, kept as its own field.
    /// </summary>
    public const string BoardPrefix = "Board.";

    /// <summary>What a board test (<see cref="BoardPrefix"/>) holds where the board couldn't tell it: what reads it is unknown.</summary>
    public const int Undecided = int.MinValue;

    /// <summary>
    /// What it is before anything stores it (a new instance's: one of its own values its code stores, "Var.CardsLeft", starts at the canonical
    /// value its CanonicalVars give it; any other field at 0).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public decimal Canonical { get; init; }
}

/// <summary>
/// A question to the game's log of the fight (CombatManager.Instance.History: Count or Any of its entries, decision #191), as the history
/// ledger counts it for the owner's player (SimEngine.HistoryCount): its count, or 1 when there's any (Any). A count the ledger doesn't know
/// makes the simulation unknown, never 0.
/// </summary>
public sealed record HookHistory(HistoryQuery Query) : HookValue
{
    public bool Any { get; init; }
}

/// <summary>
/// An orb's value through the game's pipeline (OrbModel.ModifyOrbValue: Hook.ModifyOrbValue over the listeners, Focus and Infused Core), for the
/// orb whose value it is: its PassiveVal or EvokeVal getter's code (ModelSpec.OrbValues).
/// </summary>
public sealed record HookOrbValue(HookValue Base) : HookValue;

/// <summary>
/// One of the orb's values as the game shows them (its PassiveVal, its EvokeVal: SimOrb.Passive, SimOrb.Evoke), the pipeline's output, which the
/// engine works out again from the getter's code (ModelSpec.OrbValues) whenever what it reads changes.
/// </summary>
public sealed record HookOrbProperty(string Property) : HookValue;

/// <summary>A local the code keeps (a LetStep's), read after a store changed what it was worked out from (Glass's passiveVal, Joss Paper's count).</summary>
public sealed record HookLocal(string Name) : HookValue;

/// <summary>Two values the code combines or compares.</summary>
public sealed record HookMath(HookOperation Operation, HookValue Left, HookValue Right) : HookValue;

/// <summary>
/// One test the code makes at one place (<paramref name="At"/>: its method and offset), 1 when it holds: asked once a hook run, where a step first
/// needs it, as the game asks it once at its branch (MiniRegent's !UsedThisTurn, asked before the store that sets it, holds for the Strength after it).
/// </summary>
public sealed record HookTest(string At, HookValue Test) : HookValue;

/// <summary>
/// How many of a list of creatures pass a filter (Count(creatures, c => ...), the Count of a list the code filtered: a Doom kill's doomed), each item
/// HookWho.Each in <see cref="Where"/> (null: every item).
/// </summary>
public sealed record HookCount(HookItems Over, HookValue? Where) : HookValue;

/// <summary>
/// The first creature of a list that passes a filter (First(Where(creatures, c => ...)): the first doomed creature of a side), as a creature id
/// (HookFact.CreatureId's), Who.None when none does.
/// </summary>
public sealed record HookFirst(HookItems Over, HookValue? Where) : HookValue;

/// <summary>
/// A sum a counter loop works out (decision #562: PoisonPower.CalculateTotalDamageNextTurn's num += Hook.ModifyDamage(...) for each tick): <see cref="Before"/>
/// plus <see cref="Term"/> for each round, the round's counter (HookFact.LoopRound) going from <see cref="From"/> up by one while it's below <see cref="Below"/>.
/// </summary>
public sealed record HookSum(HookValue Before, HookValue From, HookValue Below, HookValue Term) : HookValue;

/// <summary>
/// An amount through the damage pipeline on a creature (Hook.ModifyDamage as a value, decision #562: PoisonPower's preview of a tick), from no dealer and no
/// card: every listener's additive, multiplicative, late and cap terms, then Max(0, the amount), as a decimal (SimEngine.ModifyDamage).
/// </summary>
public sealed record HookModifiedDamage(HookCreature Target, HookValue Amount, HookValue Props) : HookValue;

/// <summary>
/// The HP a poison tick's preview takes (v0.115.0: the Sum of TotalDamage + OverkillDamage over CreatureCmd.GetDamageResultsPreview's results at
/// DamagePreviewTiming.Poison, decision #761): an Unblockable amount through the HP-loss pipeline on the creature as a poison preview (DamageCtx.PoisonPreview),
/// with nothing told, from no dealer and no card (SimEngine.PreviewedHpLoss).
/// </summary>
public sealed record HookPreviewedHpLoss(HookCreature Target, HookValue Amount, HookValue Props) : HookValue;

/// <summary>
/// A number added to a set of small whole numbers one of its own fields keeps (decision #763: a HashSet&lt;int&gt; of its own data or its class,
/// Lullaby's paidCompletions, Conductor's Baton's _triggeredCompletions), the set kept in that field as a bit per number (SimPlayer.Fields: the adapter
/// reads the game's set so, SimReaders.Fields): 1 when the set didn't hold it (HashSet.Add's result), the set holding it after. A test with an effect,
/// asked once a hook run (ReadModel's asks-once tests). A number outside the bits the field keeps (0 to 30), or a set the adapter couldn't read, is unknown.
/// </summary>
public sealed record HookKeptAdd(string Field, HookValue Number) : HookValue
{
    /// <summary>The numbers a set kept in a field can hold: one bit each of a whole number's 31 below its sign.</summary>
    public const int Capacity = 31;
}

/// <summary>Not: 1 when the value is 0.</summary>
public sealed record HookNot(HookValue Inner) : HookValue;

/// <summary>One way through a method to a value it returns: the value, when the way's test holds.</summary>
public sealed record HookWay(HookValue When, HookValue Value);

/// <summary>What a method returns: the value of the first of its ways whose test holds (each return of the code, in order).</summary>
public sealed record HookWays(IReadOnlyList<HookWay> Ways) : HookValue
{
    /// <summary>
    /// The local whose stores these ways are (a LocalWaysValue's name, decision #776: Vulnerable's num), where the hook reader translated one; null for
    /// any other. What a read model's binding is made from (HookBindings.Bound, decision #777); never written.
    /// </summary>
    [JsonIgnore]
    public string? Local { get; init; }
}

/// <summary>
/// A value worked out once in its program's bindings (HookProgram.Bound, decision #777: a local's merged stores, read again wherever the code reads the
/// local), read here by name: what <see cref="Value"/> works out, each time it's read, as the value itself would be. Each read is its own object, equal
/// only to itself, as the tree it stands for was (HookWays compares its ways by reference).
/// </summary>
public sealed record HookBound(string Name) : HookValue
{
    /// <summary>The binding it reads (set by HookBindings: as a spec is bound, and from its program's table by name as the JSON loads).</summary>
    [JsonIgnore]
    public HookBinding? Binding { get; init; }

    /// <summary>The binding's value; a binding not resolved yet is a mistake of whoever made the program.</summary>
    [JsonIgnore]
    public HookValue Value => Binding?.Value ?? throw new InvalidOperationException($"the binding {Name} isn't resolved");

    public bool Equals(HookBound? other) => ReferenceEquals(this, other);

    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    public override string ToString() => $"HookBound {{ Name = {Name} }}";

    /// <summary>The value read through any bindings it is (a binding's value, then its value's if it's one too).</summary>
    public static HookValue Through(HookValue value) => value is HookBound bound ? Through(bound.Value) : value;
}

/// <summary>One of a program's bindings (decision #777): its name, and the value read wherever a HookBound names it.</summary>
public sealed record HookBinding(string Name, HookValue Value);

/// <summary>Who a hook's command acts on.</summary>
public enum HookTarget
{
    /// <summary>The model's owner (base.Owner, base.Owner.Creature, base.Owner.Player): damage to it, through the pipeline on it.</summary>
    Owner,
    /// <summary>Every enemy that can be hit (CombatState.HittableEnemies).</summary>
    AllEnemies,
    /// <summary>A random enemy that can be hit (a roll over HittableEnemies): a branch per enemy, never the roll.</summary>
    RandomEnemy,
    /// <summary>
    /// The creature an orb's Passive is given, else a random enemy that can be hit (Lightning's `target ?? NextItem(hittable)`: decision #365): OrbCmd.Passive at
    /// a creature (Tesla Coil's at its target) or with none (TriggerPassive passes none, as the turn ends).
    /// </summary>
    GivenElseRandom,
    /// <summary>The creature the power landing landed on (power.Owner in AfterPowerAmountChanged).</summary>
    PowerOwner,
    /// <summary>The creature a hit landed on (AfterDamageGiven's and AfterDamageReceived's target).</summary>
    HitTarget,
    /// <summary>The enemy that can be hit with the least HP (MinBy(HittableEnemies, c => c.CurrentHp): the first such, as MinBy keeps it).</summary>
    WeakestEnemy,
    /// <summary>The living creatures an evoke acted on (AfterOrbEvoked's targets.Where(c => c.IsAlive)).</summary>
    EvokeTargets,
    /// <summary>The item of the loop the step is in (HookWho.Each: each player, each enemy).</summary>
    Each,
    /// <summary>The card play's target (cardPlay.Target: the enemy an enchanted card is aimed at).</summary>
    PlayTarget,
    /// <summary>
    /// Every living player creature, in player order, as the command starts (CombatState.PlayerCreatures.Where(c =&gt; c.IsAlive): Explosive's
    /// targets); each skipped once dead, as CreatureCmd.Damage skips a dead target.
    /// </summary>
    LivingPlayers,
    /// <summary>The player who played the card (cardPlay.Card.Owner.Creature: Galvanic's damage to whoever plays a Galvanized card).</summary>
    PlayOwner,
    /// <summary>
    /// The damage's dealer (BeforeDamageReceived's and a hit's dealer: Thorns, Flame Barrier and Reflect hit it back), whoever it is: a player, a
    /// player's pet (Osty), an enemy.
    /// </summary>
    Dealer,
    /// <summary>
    /// Every living opponent of its owner, a player (Where(CombatState.GetOpponentsOf(base.Owner), c =&gt; c.IsAlive): Brimstone's Strength on the
    /// enemies), hittable or not, in their order, each skipped once dead as the lazy filter reaches it.
    /// </summary>
    LivingOpponents,
    /// <summary>The creature added to the fight (AfterCreatureAddedToCombat's creature: Philosopher's Stone's Strength on it).</summary>
    Added,
    /// <summary>Who applied this power (base.Applier, kept as its Data: decision #451, Covered's Intercept on its applier).</summary>
    Applier,
}

/// <summary>One command of a hook's code, on the condition its code runs it on (null: always).</summary>
public abstract record HookStep
{
    public HookValue? When { get; init; }
}

/// <summary>CreatureCmd.GainBlock to the owner: its amount and props through the block pipeline (SimEngine.ProcBlock).</summary>
public sealed record GainBlockStep(HookValue Amount, HookValue Props) : HookStep
{
    /// <summary>Who gains it, when it isn't the owner (a loop's item: Frost's block for each other player with Hibernate). Null: the owner.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HookTarget? To { get; init; }
}

/// <summary>CreatureCmd.Damage to <paramref name="Target"/> through the damage pipeline, from the owner unless NoDealer.</summary>
public sealed record DamageStep(HookTarget Target, HookValue Amount, HookValue Props) : HookStep
{
    /// <summary>No dealer (the dealer argument is null, and no card is its source: one that is makes its owner the dealer, decision #507).</summary>
    public bool NoDealer { get; init; }

    /// <summary>
    /// A card's own damage whose cardSource is the card itself (Regret's OnTurnEndInHand: CreatureCmd.Damage(ctx, base.Owner.Creature, amount, props, this,
    /// null)), or an enchantment's from its card (Corrupted's OnPlay: base.Card, decision #507): its dealer the card's owner (cardSource?.Owner.Creature),
    /// its card the copy (TurnEndCard.Source) or the card played, as the damage math and the HP-loss passes see it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FromThisCard { get; init; }

    /// <summary>
    /// Every hittable enemy hit in the order a fight shows them (decision #574: Rolling Boulder's, read from its code's test way, one hit per creature as
    /// its boulder passes it on screen), which the simulator doesn't have: where the enemies' HP is followed and more than one is hit, unknown.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool InScreenOrder { get; init; }
}

/// <summary>
/// CreatureCmd.LoseBlock of the owner: up to its amount of the owner's block, AfterBlockBroken told when it breaks (SimEngine.LoseBlock), its remover
/// the owner (ByOwner) or no one.
/// </summary>
public sealed record LoseBlockStep(HookValue Amount) : HookStep
{
    public bool ByOwner { get; init; }
    /// <summary>Of the hook's creature instead of the owner (AfterPreventingBlockClear's creature: Sturdy Clamp's, decision #706).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OfTarget { get; init; }
}

/// <summary>OrbCmd.EvokeLast for the owner: their last orb evoked and out of its slot (SimEngine.EvokeLast), nothing with none.</summary>
public sealed record EvokeLastStep : HookStep;

/// <summary>
/// OrbCmd.Passive of the owner's front orb with no target, the trigger-count hooks left out (Loop's: decision #587): that orb's Passive, read from
/// its code, as its turn-end trigger runs it (SimEngine.FrontOrbPassive); nothing with no orb. With <see cref="EveryOrb"/>, a loop over every orb of
/// the owner's, front first (Emotion Chip's: decision #590), each OrbCmd.Passive in turn (SimEngine.EveryOrbPassive).
/// </summary>
public sealed record OrbPassiveStep : HookStep
{
    /// <summary>Every orb of the owner's in turn (foreach over OrbQueue.Orbs), not the front one alone.</summary>
    public bool EveryOrb { get; init; }

    /// <summary>
    /// countAffectedByHooks: each passive's count is Hook.ModifyOrbPassiveTriggerCount's (OrbModel.TriggerPassive: Gold-Plated Cables), its listeners
    /// told (AfterModifyingOrbPassiveTriggerCount); else once.
    /// </summary>
    public bool CountedByHooks { get; init; }
}

/// <summary>
/// A hook body the reader doesn't read, run where its hook runs as an unknown (SimState.Unmodelled, with why: decision #92): a power's AfterRemoved,
/// which runs only as it goes.
/// </summary>
public sealed record UnknownStep(string Why) : HookStep
{
    /// <summary>
    /// A body only a projection runs (the players' next turn's start) whose code changes nothing a projection follows there (decision #308: read as
    /// TurnStartGap.ForecastIgnores reads it): the projection goes on past it, as past a class with no model.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ForecastIgnores { get; init; }

    /// <summary>
    /// Where a projection goes past it (ForecastIgnores): the listeners' hooks the commands its code calls set off (ReadModels.HooksTold: CardCmd.Exhaust's
    /// AfterCardExhausted), which a listener on the board may hear (SkipListening, decision #867). Null where it isn't gone past.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Tells { get; init; }

    /// <summary>
    /// The power class whose change the power hooks among its Tells are about (SkipListening.PowerToldOf, decision #882: Hibernate's decrement of itself);
    /// SkipListening.AnyPower where a command may tell one about another power; null where it tells none.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PowerTold { get; init; }

    /// <summary>
    /// None of the commands behind its Tells moves a card into a player's run deck (decision #905: the pile each is given, read from its code), so a
    /// listener that acts on a card moved there alone (SkipListener.OnlyIntoTheDeck) hears nothing of it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NotIntoTheDeck { get; init; }

    /// <summary>
    /// Whose events the commands behind its Tells set off (decision #911, read from its code: ReadModels.WhoseEvents), so a listener that acts only on its own
    /// owner's event (SkipListener.OwnersOnly) hears it only on a creature they can be about.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SkipAbout About { get; init; }

    /// <summary>What it leaves unknown from where it runs (decision #515): the whole simulation (All), or only what reads what its code changes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public UnknownScope Scope { get; init; }

    /// <summary>
    /// A body that reads but is held gone past for the owner's call (decision #870: HookReader.HeldForTheOwner): the model's own state its code reads
    /// there (HookField: Ennui's Var.Cards, its Sadnesses to make, a value its own code stores outside its hooks), kept as its state while it's held
    /// (decision #876), so a play that sets one (Ennui's card's IncrementSadnessAmount) is kept, as the body will read it once followed. Null for any other.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<HookValue>? Keeps { get; init; }
}

/// <summary>
/// What an unknown step leaves unknown from where it runs (decision #515: a card's own hook the engine doesn't run): everything after it (All); a read of
/// a card's cost (Costs: SimState.CostsUnknown, where its code changes only card costs, CardEnergyCost's methods); or an auto-play from the hand (AutoPlays:
/// SimState.AutoPlaysUnknown, where its code changes only its own card's values, which only a later play of it reads).
/// </summary>
public enum UnknownScope { All, Costs, AutoPlays }

/// <summary>
/// A true-or-false the reader doesn't read, asked where its hook asks it (decision #515: a card's ShouldPlay the engine doesn't run): the simulation is
/// unknown from there (SimState.Unmodelled, with why), the answer the game's default (true).
/// </summary>
public sealed record HookUnknown(string Why) : HookValue;

/// <summary>
/// A test that a list of a pool's cards its code works out holds a card (Crossbow's readOnlyList.Count == 0 before its roll, decision #690): 1 where the
/// pool keeps a card for a roll in combat in every run (<see cref="SimCardPool.Least"/> at least 1; the list, the pool's unlocked cards before the factory's
/// own filter, holds at least as many); elsewhere (no pool read, or one that can run short) unknown from where it's asked, the answer that it holds.
/// </summary>
public sealed record HookPoolHolds(string? Pool) : HookValue
{
    /// <summary>
    /// The pool's cards in the running game (SimAdapter.MadePoolOf, as a roll's: MakeRandomInHandStep.Cards), the owner's character's where it's known
    /// (decision #694); null where they aren't read.
    /// </summary>
    [JsonIgnore]
    public SimPoolSource? Cards { get; init; }
}

/// <summary>CreatureCmd.Heal of the owner: its amount, up to its max HP (no modifiers: the game's heal has none).</summary>
public sealed record HealStep(HookValue Amount) : HookStep
{
    /// <summary>Of the hook's creature instead of the owner (AfterPreventingDeath's creature: Lizard Tail's heal from 0, decision #715).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OfTarget { get; init; }
}

/// <summary>CreatureCmd.GainMaxHp for the owner (decision #362: Dragon Fruit's): its max HP raised by the amount, then healed by it (SimEngine.GainMaxHp).</summary>
public sealed record GainMaxHpStep(HookValue Amount) : HookStep;

/// <summary>CardPileCmd.Draw for the owner: its count of cards, each a card event.</summary>
public sealed record DrawStep(HookValue Count) : HookStep;

/// <summary>
/// CardPileCmd.AutoPlayFromDrawPile of the owner's draw pile from its top (CardPilePosition.Top: Lost Lute's): its count of cards, each played free as
/// the engine plays them (SimEngine.AutoPlayFromDraw), exhausted after when <paramref name="ForceExhaust"/>.
/// </summary>
public sealed record AutoPlayFromDrawStep(HookValue Count, bool ForceExhaust) : HookStep;

/// <summary>
/// The owner's pick of its count of cards from their draw pile, each put into their hand (decision #488: StratagemPower.AfterShuffle's
/// CardSelectCmd.FromCombatPile of their draw pile with CardSelectorPrefs(prompt, Amount), then CardPileCmd.Add of each to PileType.Hand): exactly its
/// count, or every card when the pile holds fewer; a full hand sends the rest to the discard pile. Which cards is the player's later decision, a branch
/// per way of picking (SimEngine.PickFromDrawToHand).
/// </summary>
public sealed record PickToHandStep(HookValue Count) : HookStep;

/// <summary>PlayerCmd.GainEnergy for the owner.</summary>
public sealed record GainEnergyStep(HookValue Amount) : HookStep
{
    /// <summary>Who gains it, when it isn't the owner (a loop's player: Compost's energy for each living player on its side). Null: the owner.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HookTarget? To { get; init; }
}

/// <summary>
/// PlayerCmd.LoseEnergy for the owner (decision #500: Void's as it's drawn, Bread's, Amnesia's): its amount off their energy, never below 0, nothing for
/// 0 or less, no hooks (PlayerCombatState.LoseEnergy).
/// </summary>
public sealed record LoseEnergyStep(HookValue Amount) : HookStep;

/// <summary>
/// PlayerCmd.GainStars for the owner: one stars-gained event (the game's one AfterStarsGained), as a card's GainStars is (SimAdapter.Steps); the
/// simulator keeps no count of stars.
/// </summary>
public sealed record GainStarsStep(HookValue Amount) : HookStep;

/// <summary>
/// Its own Flash() at its place in the code: logged in the flash log (SimState.Flashed), which the play check holds to the game's flashes;
/// the tabs read the acting log, so a model that acts without flashing keeps its tab (decision #199).
/// </summary>
public sealed record FlashStep : HookStep
{
    /// <summary>
    /// Why its condition isn't read (a test the reader can't translate), when it isn't: it may flash or not as the hook runs, which only the
    /// play check asks (an unknown flash, logged apart: SimKeys.UnknownFlash), so the rest of the body still reads. Null: read, on When.
    /// </summary>
    public string? Unknown { get; init; }
}

/// <summary>PowerCmd.Apply of <paramref name="Power"/> on <paramref name="Target"/>, applied by the owner.</summary>
public sealed record ApplyPowerStep(string Power, HookTarget Target, HookValue Amount) : HookStep
{
    /// <summary>
    /// Its own amount changed (PowerCmd.ModifyAmount of itself): once at 0 or less it goes, after its listeners heard the change (PowerModel.
    /// ShouldRemoveDueToAmount: a power that can't go below 0). PowerCmd.Apply's own landing leaves that to the engine.
    /// </summary>
    public bool GoesAtZero { get; init; }

    /// <summary>
    /// It lands as a debuff at the amount the reader read (PowerModel.GetTypeForAmount of a constant; its Type otherwise): what it's seen as when
    /// read. What a run is told is the type at the amount given then (SimModels.IsDebuffAt: Monologue's Strength taken back is one).
    /// </summary>
    public bool Debuff { get; init; }

    /// <summary>
    /// Who applies it (PowerCmd.Apply's applier): the power's applier it keeps (base.Applier: Oblivion's Doom, Tender's Strength), no one (a
    /// null), or (null here) its owner.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public HookCreature? By { get; init; }

    /// <summary>
    /// The temporary power class (TemporaryStrengthPower's, TemporaryDexterityPower's: Monarch's Gaze Strength Down, Helical Dart's) whose stat this
    /// lands as (Power): kept on the creature by the stat that landed, so its own turn's end gives it back (decision #496: SimEngine.KeepTemporary).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Temporary { get; init; }
}

/// <summary>
/// A creature added to or taken out of a list of another power's own data on a creature (decision #451: Covered's InterceptPower.AddCoveredCreature
/// on its applier's Intercept, that power's own method's List.Add): the list kept as its count (the power's "Data.list.Count" state, which its own code
/// reads) and how many times it holds each creature (SimKeys.PerCreature), so a test of the list's own (HookFact.ListHolds) and a Remove of one it
/// doesn't hold are what the code does. On the creature <paramref name="On"/>, the power of class <paramref name="Power"/>, its list
/// <paramref name="List"/> ("Data.coveredCreatures"), the creature <paramref name="Item"/>.
/// </summary>
public sealed record PowerListStep(string Power, HookCreature On, string List, HookCreature Item, bool Adds) : HookStep
{
    /// <summary>The list's count, its power's state ("InterceptPower.Data.coveredCreatures.Count", what its own code's Count reads).</summary>
    [JsonIgnore]
    public string CountKey => Power + "." + List + ".Count";
}

/// <summary>A store to one of the model's own fields or properties a program reads (this.AttacksPlayedThisTurn = ... + 1).</summary>
public sealed record StoreFieldStep(string Field, HookValue Value) : HookStep;

/// <summary>
/// A number added to a set of numbers one of its own fields keeps, its result unused (decision #763: Lullaby's AfterApplied marks the completion its owner
/// is in as paid, paidCompletions.Add(...)): <paramref name="Add"/>, a HookKeptAdd, run for its effect. Its Clear is a StoreFieldStep of 0.
/// </summary>
public sealed record KeepNumberStep(HookValue Add) : HookStep;

/// <summary>
/// The power told kept in a list of powers one of the model's own properties holds (decision #494: Unsettling Lamp's DoubledPowers.Add(power) in its
/// BeforePowerAmountChanged): one more of its class in the field <see cref="KeyOf"/>, for the classes a test of the list reads (<paramref name="Read"/>,
/// HookReader: a class nothing reads isn't kept, as a store nothing reads isn't).
/// </summary>
public sealed record KeepPowerStep(string List, IReadOnlyList<string> Read) : HookStep
{
    /// <summary>The field counting the list's powers of a class ("DoubledPowers#PiercingWailPower").</summary>
    public static string KeyOf(string list, string powerClass) => list + "#" + powerClass;
}

/// <summary>
/// A value bound to the play in progress, in the model's own data (amountsForPlayedCards.Add(cardPlay.Card, base.Amount) at BeforeCardPlayed):
/// what its AfterCardPlayed takes back (HookFact.TakeBound), so a power the play itself applies doesn't act on that play.
/// </summary>
public sealed record BindStep(HookValue Value) : HookStep;

/// <summary>What the model bound to the play in progress, taken (a Remove(cardPlay.Card, out amount) made for its out value: HookFact.BoundTaken).</summary>
public sealed record UnbindStep : HookStep;

/// <summary>
/// A counter loop (for i &lt; Times): its commands, in order, Times times; a firing logged on the first round only (the game's one Flash). Times worked out
/// as the loop starts, or before each round where <see cref="BoundEachRound"/>.
/// </summary>
public sealed record RepeatStep(HookValue Times, IReadOnlyList<HookStep> Steps) : HookStep
{
    /// <summary>
    /// Its bound is read again before each round, each branch's own (decision #756): the code compares its counter with a value it reads live (i &lt;
    /// base.Amount: a Simpleton card Simpleton's pick plays gives it one more round), not one it kept in a local before the loop (Poison's num2) or a
    /// count each round takes one off (Impaled's arrows).
    /// </summary>
    public bool BoundEachRound { get; init; }
}

/// <summary>
/// A local the code works out and keeps (int count = CardsExhausted) before a store changes what it read: worked out here, read after (HookLocal)
/// as it was then.
/// </summary>
public sealed record LetStep(string Name, HookValue Value) : HookStep;

/// <summary>
/// CreatureCmd.Kill of each creature of a list the code works out once, as the step starts (<see cref="Over"/> filtered by <see cref="Where"/>, each item
/// HookWho.Each: DoomPower.GetDoomedCreatures of the side whose turn ends, each one's own Doom at least its HP), one already dead left out
/// (DoomPower.DoomKill: !creature.IsDead), then the hook its code tells that list (<see cref="Tells"/>: Hook.AfterDiedToDoom), unless the list is
/// empty. An enemy dies (its death told once the step is over, as every death the engine follows); a player loses all their HP unless a death
/// prevention holds it back (SimEngine.KillPlayer). A projection follows no one's death (decision #308): nothing.
/// </summary>
public sealed record KillEachStep(HookItems Over) : HookStep
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HookValue? Where { get; init; }

    /// <summary>The hook its code tells the list it killed, or null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HookName? Tells { get; init; }
}

/// <summary>A loop over items (foreach): its steps once for each item, in order, the item HookWho.Each (HookTarget.Each) inside it.</summary>
public sealed record ForEachStep(HookItems Over, IReadOnlyList<HookStep> Steps) : HookStep
{
    /// <summary>
    /// The loop's filter (Where(items, c => ...): Covering Fire's living players other than its owner), asked of each item as the loop reaches it, the
    /// item HookWho.Each; null: every item.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HookValue? Where { get; init; }
}

/// <summary>
/// CreatureCmd.Stun of its owner (an enemy: Creature.StunInternal does nothing on a dead creature, and the game throws on a player): it's stunned
/// (SimEngine.Stun), so its move this turn is the stunned move (MoveState "STUNNED"): <see cref="Move"/>, its code's commands on its owner, run as it
/// acts (Slumbering Beetle's WakeUpMove taking its Plating), or nothing. Its follow-up is <see cref="NextMove"/>, the move it rolls next (decision #307:
/// what its next move is compared on). What its code then stores on its monster for later (its flag) waits for a turn past every simulation.
/// </summary>
public sealed record StunStep : HookStep
{
    /// <summary>The move it rolls after the stunned one (CreatureCmd.Stun's nextMoveId, a constant of its code: "SLASH_MOVE"); null: its last move's.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NextMove { get; init; }

    /// <summary>
    /// Where <see cref="NextMove"/> isn't a constant: the property of its owner's monster holding the move state it names (Shriek's TerrorState,
    /// decision #571), its id read with the creature (SimMoveRules.States).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? NextMoveOf { get; init; }

    /// <summary>Its code gives the move that follows its last one (StateLog.Last().GetNextState: Flutter's, decision #930): its rolls go on as if it weren't stunned.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NextFollowsLast { get; init; }

    /// <summary>The stunned move's commands on its owner, run as it acts in the enemy turn; null: none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<HookStep>? Move { get; init; }
}

/// <summary>
/// A property set on its owner's monster (((BowlbugRock)base.Owner.Monster).IsOffBalance = true: Imbalanced's), its monster's own state: kept in its
/// owner's fields under <paramref name="Field"/> ("Monster.BowlbugRock.IsOffBalance", the class that declares it), where its moves' code reads it (a
/// move's step on that state's condition: Bowlbug Rock's Headbutt stunning itself when off balance), seeded from the game's monster. On an enemy
/// that's alive; nothing on anyone else (a player or a pet has no monster of that class).
/// </summary>
public sealed record MonsterStateStep(string Field, HookValue Value) : HookStep;

/// <summary>
/// Its owner's HP bar set (Creature.HpDisplay = HpDisplay.InfiniteWithNumbers: Hardened Shell's once its budget is spent, Normal as a side's turn starts;
/// Waterfall Giant's about to blow), to infinite or not (SimEnemy.HpShownInfinite, decision #718): what Hellraiser's cap reads. Nothing on a player.
/// </summary>
public sealed record HpShownStep(bool Infinite) : HookStep;

/// <summary>
/// CreatureCmd.Kill of its owner: an enemy dies (its HP 0, its death told once the hit it's in is over, as every death the engine follows) and is
/// marked killed by its power (SimEnemy.KilledByItsPower: The Gambit's tab); a player loses all their HP (Creature.LoseHpInternal) and dies unless
/// Hook.ShouldDie holds it back (Fairy in a Bottle, Lizard Tail), which <paramref name="Forced"/> (the command's force) skips: SimEngine.KillPlayer.
/// </summary>
public sealed record KillStep(bool Forced = false) : HookStep;

/// <summary>
/// CreatureCmd.Escape of its owner (Battleworn Dummy's time limit running out: decision #623): an enemy alive leaves the fight with its powers, no death's
/// hooks (SimEngine.Escape, as a move's escape: decision #417), gone from a projection's later turns too. Nothing on anyone else.
/// </summary>
public sealed record EscapeStep : HookStep;

/// <summary>
/// CreatureCmd.Add of a creature as its owner (an enemy) dies (Infested's four Wrigglers, Stock's next Axebot, each set up before it joins): the next
/// of the creatures its class's death adds, as the adapter read them from this same code with every HP each can start with (SimEnemy.Spawns, by
/// its class), joining once the hit is over (SimEngine.Spawn: a branch per HP). Run on another creature's death, or with nothing read to add, the
/// simulation is unknown. <paramref name="At"/>: the add's code offset, which the adapter's spawns are keyed by (SimSpawn.At, decision #345).
/// </summary>
public sealed record SpawnStep(int At) : HookStep;

/// <summary>
/// CreatureCmd.SetMaxAndCurrentHp of its owner (in its monster's method its power calls as it dies: Steam Eruption's TriggerAboutToBlowState): its
/// HP set to <paramref name="Amount"/>; on its dead owner, a revive (CreatureCmd.SetCurrentHp: alive again, still in the fight when a listener keeps it).
/// </summary>
public sealed record SetHpStep(HookValue Amount) : HookStep
{
    /// <summary>
    /// Whose HP: its owner, or the creature added to the fight (decision #594: Fur Coat's CreatureCmd.SetCurrentHp(creature, 1) in AfterCreatureAddedToCombat).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public HookTarget On { get; init; }

    /// <summary>
    /// CreatureCmd.SetCurrentHp alone (decision #594): its HP set to no more than its max HP (Creature.SetCurrentHpInternal), its max HP as it was.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CurrentOnly { get; init; }
}

/// <summary>
/// CreatureCmd.LoseMaxHp of a player its code names (Paper Cuts' the hit's target): HP above the new max is lost first as damage (Unblockable,
/// Unpowered, no dealer), then the max set (at least 1), HP above it coming down to it (SimEngine.LoseMaxHp).
/// </summary>
public sealed record LoseMaxHpStep(HookTarget Target, HookValue Amount) : HookStep;

/// <summary>
/// MonsterModel.SetMoveImmediate(move, forceTransition: true) on its owner's monster: its next move is <paramref name="Move"/> (the monster's own
/// property holding that MoveState: Waterfall Giant's AboutToBlowState), as the adapter read it from that monster (SimEnemy.SetMoves), in place of
/// the one its intent showed. With no move read under that name, the simulation is unknown.
/// </summary>
public sealed record SetMoveStep(string Move) : HookStep
{
    /// <summary>
    /// The move is set whatever the current one is (forceTransition: true). False (a monster's own code, Queen's Enrage: decision #427): only when its
    /// current move can transition away (MoveState.CanTransitionAway, read on the board: SimEnemy.CanTransitionAway), unknown where that isn't known.
    /// </summary>
    public bool Forced { get; init; } = true;

    /// <summary>
    /// A move the model's code makes itself rather than one its monster holds (Illusion's AfterDeath: new MoveState("REVIVE_MOVE", ReviveMove, new
    /// HealIntent()) { MustPerformOnceBeforeTransitioning = true }), <see cref="Move"/> its id: made by the adapter on the board's model as the code makes it
    /// (SimAdapter.SetMovesOf), its code the model's own method. Null: the monster's property named <see cref="Move"/>.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public MadeMove? Made { get; init; }
}

/// <summary>
/// A move a model's code makes (new MoveState(id, onPerform, intents)): its code, the model's own method <paramref name="Performer"/> it's given; its intents,
/// each a class of the game's made with nothing given (HealIntent); and whether it must be made once before its monster moves on
/// (MoveState.MustPerformOnceBeforeTransitioning).
/// </summary>
public sealed record MadeMove(string Performer, IReadOnlyList<string> Intents)
{
    public bool MustPerformOnce { get; init; }

    public bool Equals(MadeMove? other) =>
        other is not null && Performer == other.Performer && MustPerformOnce == other.MustPerformOnce && Intents.SequenceEqual(other.Intents);

    public override int GetHashCode() => HashCode.Combine<string, bool, int>(Performer, MustPerformOnce, Intents.Count);
}

/// <summary>
/// More on what the model bound to the play in progress (its own data's playedCards[cardSource] += Value, under the damage's card, the bound one:
/// Rupture's Strength from a card's own HP cost, given as the card is played): taken back with it (HookFact.TakeBound, BoundTaken).
/// </summary>
public sealed record BindAddStep(HookValue Value) : HookStep;

/// <summary>OrbCmd.Channel&lt;T&gt; for the owner: one orb of the kind named (SimEngine.ChannelKind).</summary>
public sealed record ChannelStep(OrbKind Orb) : HookStep;

/// <summary>
/// CardCmd.Upgrade of the card played (cardPlay.Card): a card that can still be upgraded is, so its later plays in this card play are its
/// upgraded copy's (SimEngine.UpgradeCardInPlay, decision #218).
/// </summary>
public sealed record UpgradeCardStep : HookStep;

/// <summary>
/// CardCmd.Afflict of each of its owner's cards (a loop over PlayerCombatState.AllCards, every pile's, or a Where of them) of a type with no affliction
/// (Smoggy's Smog on its owner's Skills, decision #475; Tangled's Entangled on their Attacks), or of every one with none where <see cref="Type"/> is null
/// (Hex's Hexed, Ringing's Ringing: decision #478): every card of theirs it covers with none then has it (SimEngine.AfflictCards), what a card's
/// affliction reads. Nothing for an owner with no player.
/// </summary>
public sealed record AfflictCardsStep(SimAffliction Affliction, SimCardType? Type) : HookStep;

/// <summary>
/// CardModel.BaseReplayCount of each of its owner's cards of a class changed by <paramref name="Amount"/> (decision #903: Sword Sage's loop over
/// PlayerCombatState.AllCards, every Sovereign Blade's; negative as it's removed): each plays that many times more whenever it's next played
/// (SimEngine.AddReplaysToClass). Nothing for an owner with no player.
/// </summary>
public sealed record AddCardReplaysStep(string Card, HookValue Amount) : HookStep;

/// <summary>
/// CardCmd.AfflictAndPreview (or Afflict) of the card a draw hook is told of (decision #891: Chains of Binding's Bound on each card its owner draws, up to
/// its amount a turn by the fight's log): the drawn card then has it, unless it has an affliction already (AfflictionModel.CanAfflict), and the log has it
/// (SimEngine.AfflictDrawnCard).
/// </summary>
public sealed record AfflictDrawnCardStep(SimAffliction Affliction) : HookStep;

/// <summary>
/// CardCmd.ClearAffliction of each of its owner's cards with an affliction (a loop over PlayerCombatState.AllCards: Smoggy's Smog as its owner's turn
/// ends, decision #475): none of their cards has it after (SimEngine.ClearAfflictions).
/// </summary>
public sealed record ClearAfflictionsStep(SimAffliction Affliction) : HookStep;

/// <summary>
/// CardCmd.Exhaust of every card in its owner's hand (a loop over CardPile.GetCards(owner, PileType.Hand), its ToList or not: Pael's Eye's
/// BeforeSideTurnEndEarly, decision #486): each one exhausted in turn, each an exhaust its listeners hear (SimEngine.ExhaustWholeHand), and nothing
/// left in that hand to act or exhaust as Ethereal as the turn ends.
/// </summary>
public sealed record ExhaustHandStep : HookStep;

/// <summary>
/// CardPileCmd.Add(this, PileType.Hand) in a card's own hook (decision #549: Make It So's and Right Hand Hand's AfterCardPlayedLate, Whistling Arrows'
/// AfterArrowShot): the copy the hook runs for (HookArgs.PileCopy) leaves its pile for its owner's hand, or for their discard pile when the hand is full;
/// nothing once the fight is ending (SimEngine.CopyToHand).
/// </summary>
public sealed record ReturnToHandStep : HookStep;

/// <summary>
/// CardCmd.AutoPlay(choiceContext, this, null) in a card's own hook (decision #553: Howl from Beyond's AfterAutoPostPlayPhaseEntered): the copy the hook runs for
/// (HookArgs.PileCopy) plays itself, free, from the pile it's in, with the play its profile carries (SimDrawCard.FromPile), then goes where its play sends it;
/// nothing once the fight is ending or for an owner who died (SimEngine.CopyPlaysItself).
/// </summary>
public sealed record AutoPlayItselfStep : HookStep;

/// <summary>
/// CardCmd.AutoPlay(choiceContext, card, null) of the card a draw hook is told of (decision #718: Hellraiser's AfterCardDrawnEarly of a drawn Strike): it
/// plays at once from its owner's hand, free, at a random hittable enemy where it's aimed at one, with the play its draw profile carries (SimDrawCard.Auto),
/// and leaves the hand (SimEngine.AutoPlayDrawn).
/// </summary>
public sealed record AutoPlayDrawnStep : HookStep;

/// <summary>
/// CardCmd.AutoPlay(choiceContext, card, null) of the game's random pick (Rng.NextItem, each card as likely) among its owner's hand's cards a filter lets
/// through, as their turn's auto-play phase starts (decision #756: Stampede's and Simpleton's AfterAutoPostPlayPhaseEntered): played free, at a random
/// hittable enemy where it's aimed at one (SimEngine.AutoPlayFromHand); none to pick plays none. <paramref name="AttacksOnly"/>: the filter's type test
/// (c.Type == Attack), Stampede's; its test of the Unplayable keyword is the followed hand's own (SimPlayer.AutoHand holds only playable cards).
/// <paramref name="Cheapest"/>: only the cards at the lowest live cost, an X cost last (the first group of a GroupBy by that cost, ordered by it:
/// Simpleton's, SimEngine.Cheapest).
/// </summary>
public sealed record AutoPlayFromHandStep(bool AttacksOnly, bool Cheapest) : HookStep;

/// <summary>
/// CardCmd.AutoPlay(choiceContext, card.CreateDupe(owner), null) of the card of the last play a question to the fight's log finds (decision #910: History
/// Course's AfterAutoPrePlayPhaseEntered, CardPlaysFinished.LastOrDefault of its owner's last turn's Attacks): a copy of it plays free, at a random hittable
/// enemy where it's aimed at one, and leaves the fight (SimEngine.AutoPlayLastPlayed); none found plays none.
/// </summary>
public sealed record AutoPlayLastPlayedStep(HistoryQuery Query) : HookStep;

/// <summary>
/// card.EnergyCost.SetThisCombat(roll) of the card a draw hook is told of, the roll its own method's (decision #719: ConfusedPower.AfterCardDrawn's
/// NextEnergyCost, Rng.CombatEnergyCosts.NextInt(4)): each cost from 0 to <see cref="Choices"/> - 1 as likely, a branch each where the card's cost is
/// read this turn (SimEngine.RollDrawnCost); an X cost or one below 0 keeps its own. A card that left the hand in the draw's early pass isn't read.
/// </summary>
public sealed record RollDrawnCostStep(int Choices) : HookStep;

/// <summary>
/// A card's own cost changed by its draw hook as it's drawn (decision #753: Kingly Kick's base.EnergyCost.AddThisCombat(-1) where card == this): a local
/// modifier after its others (<see cref="Change"/> Add or Set, by <see cref="Amount"/>), on the card being drawn where its cost is read this turn
/// (SimEngine.ChangeDrawnCost): Simpleton's and Mummified Hand's picks from your hand, Scrape's test of what it drew. A card that left the hand in the
/// draw's early pass isn't read.
/// </summary>
public sealed record ChangeDrawnCostStep(CostChange Change, HookValue Amount) : HookStep;

/// <summary>
/// CardCmd.ApplyKeyword of the card played (cardPlay.Card), with the keyword named (the game's CardKeyword): it has it for its later plays in
/// this card play (SimEngine.KeywordCardInPlay, decision #218).
/// </summary>
public sealed record ApplyKeywordStep(string Keyword) : HookStep;

/// <summary>
/// A card in the owner's hand made free this turn (CardModel.SetToFreeThisTurn on the game's random pick from the hand: Mummified Hand's
/// NextItem over the cards that cost energy or stars, else the rest), as the card played's own play hook runs it (SimEngine.FreeInHand).
/// </summary>
public sealed record FreeInHandStep : HookStep;

/// <summary>
/// CardPileCmd.AddGeneratedCardToCombat of a copy of the card played into its owner's hand (cardPlay.Card.CreateClone(), Ethereal when its code
/// applies it to the copy first: Music Box's): a card made, joining the hand, its event's card the card played's facts with those keywords.
/// </summary>
/// <param name="OfEventCard">A copy of the card event's card instead (AfterCardExhausted's card.CreateClone(): Burning Sticks').</param>
public sealed record MakeCopyStep(bool Ethereal, bool OfEventCard = false) : HookStep;

/// <summary>
/// CardPileCmd.AddGeneratedCardToCombat of each card of CardFactory.GetForCombat(player, its character's card pool's cards of one type, Count, rng)
/// into its owner's hand (Calamity's random Attacks): Count cards made, one after another, each joining the hand and told to
/// Hook.AfterCardGeneratedForCombat as a card of that type whose class is the roll's (SimCard.RandomClass: never read). Also
/// CardPileCmd.AddGeneratedCardsToCombat of a factory's roll of a pool into its owner's hand (Spectrum Shift's colorless cards, Hello World's, Orange
/// Dough's: decision #686), its type None where the pool's cards differ.
/// </summary>
public sealed record MakeRandomInHandStep(HookValue Count, SimCardType Type) : HookStep
{
    /// <summary>The pool the roll is drawn from as its code reads (MadePools.Shape's text: "YourCharacter of Attack"); null where it isn't read.</summary>
    public string? Pool { get; init; }

    /// <summary>
    /// That pool's cards in the running game (decision #686: SimAdapter.MadePoolOf), which a hook asking the card made and the fight's log ask: a
    /// character's pool is the owner's character's where the simulation knows it (SimPlayer.Character, decision #694), every character's elsewhere, the
    /// read model being every owner's; null where they aren't read (not written to the simulator tests' JSON).
    /// </summary>
    [JsonIgnore]
    public SimPoolSource? Cards { get; init; }

    /// <summary>
    /// The roll may give fewer cards than its count, as many as its pool holds (decision #688): a first of a roll tested for null before it's made (Creative
    /// AI's FirstOrDefault(GetDistinctForCombat(..., 1, ...)), if (card != null)), and a roll of distinct cards, which takes no more than its pool holds
    /// (GetDistinctForCombat's TakeRandom(count): Spectrum Shift's, Hello World's, Orange Dough's, decision #689). Its count is made where the pool's
    /// <see cref="SimCardPool.Least"/> is at least that; elsewhere (no pool read, or one that can run short) the simulation is unknown there.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UpToPool { get; init; }

    /// <summary>
    /// Each card of the roll is made free this turn before it's made (Crossbow's foreach over its roll: SetToFreeThisTurn, decision #690). A made card of a
    /// class the simulation doesn't read isn't followed by its cost in your hand (an end-of-turn pick's hand after it is unknown: SimEngine.AddToHand), so
    /// nothing a simulation reads changes with it; kept so a reading that follows such a card has it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FreeThisTurn { get; init; }

    /// <summary>
    /// Each card is given Ethereal before it's made (Call of the Void's CardCmd.ApplyKeyword(card, Ethereal) on each roll's first card, decision #691): it joins
    /// the hand Ethereal (it exhausts as its owner's turn ends) and is heard as an Ethereal card.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Ethereal { get; init; }
}
/// <summary>
/// CardPileCmd.AddGeneratedCardToCombat(CombatState.CreateCard&lt;Card&gt;(player), PileType.Draw, creator, CardPilePosition.Random): a card of a class
/// its code names made into <paramref name="For"/>'s draw pile at a random spot (SimEngine.IntoDrawPile: a later draw can find it), then
/// Hook.AfterCardGeneratedForCombat told of it (its class, type and tags, the canonical card's), its creator the owner or none
/// (<paramref name="ByOwner"/>: a null creator, Personal Hive's, is no one's, so no created-card hook of anyone's hears it). Inside a hit it waits
/// for the hit (SimState.PendingIntoDraw). Biiig Hug's Soot, Personal Hive's Dazed.
/// </summary>
/// <param name="For">Whose card and pile it is: a creature id (the owner, the hit's dealer or its pet's player).</param>
public sealed record MakeIntoDrawStep(string Card, SimCardType Type, IReadOnlyList<SimCardTag> Tags, HookValue For, bool ByOwner) : HookStep
{
    /// <summary>How many of them, each made in turn (AddGeneratedCardsToCombat of Soul.Create's: decision #903); null: one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HookValue? Count { get; init; }

    /// <summary>A card against the player whose pile it goes into (a Status or a Curse: Dazed, Soot, Wound).</summary>
    public bool Harms => Type is SimCardType.Status or SimCardType.Curse;
}

/// <summary>
/// CardPileCmd.AddToCombatAndPreview&lt;Card&gt;(target, PileType.Hand, count, creator): <paramref name="Count"/> cards of a class its code names made into
/// the hand of <paramref name="For"/>'s player, each through CardPileCmd.AddGeneratedCardToCombat in turn (SimEngine.AddToHand, then
/// Hook.AfterCardGeneratedForCombat told of it: its class, type and tags, the canonical card's), its creator the owner or none
/// (<paramref name="ByOwner"/>: a null creator is no one's, so no created-card hook of anyone's hears it). Its profile in that hand is the one the
/// board read (SimPlayer.MadeCards: ReadModel.CardsMadeIntoHand). Withering Presence's Wither into the hand of the player who played the card.
/// </summary>
/// <param name="For">Whose hand it joins: a creature id (the player who played the card, the owner).</param>
public sealed record MakeIntoHandStep(string Card, SimCardType Type, IReadOnlyList<SimCardTag> Tags, HookValue For, HookValue Count, bool ByOwner) : HookStep
{
    /// <summary>A card against the player whose hand it joins (a Status or a Curse: Wither).</summary>
    public bool Harms => Type is SimCardType.Status or SimCardType.Curse;
}

/// <summary>
/// OstyCmd.Summon(choiceContext, summoner, amount, this): <paramref name="Amount"/> summoned for <paramref name="Summoner"/>, as SimEngine.Summon runs
/// the command: its owner (a relic's base.Owner), the player who played the card (cardPlay.Card.Owner: Devour Life), or the hit's dealer's pet owner
/// (<see cref="PetOwner"/>: dealer.PetOwner, Sic 'Em's Osty's player).
/// </summary>
public sealed record SummonStep(HookTarget Summoner, HookValue Amount) : HookStep
{
    /// <summary>The summoner is the pet owner of the creature <see cref="Summoner"/> names (the dealer's player when the dealer is their Osty).</summary>
    public bool PetOwner { get; init; }
}

/// <summary>
/// PowerCmd.Remove(this): the power itself goes from its owner. With <see cref="Powers"/>, those powers of its owner go instead (PowerCmd.Remove&lt;T&gt;(base.Owner),
/// or every power of a class a loop over base.Owner.GetPowerInstances&lt;T&gt;() removes: Plow's Strength and Temporary Strength, decision #275).
/// </summary>
public sealed record RemovePowerStep : HookStep
{
    /// <summary>The powers of its owner it removes, by class; null: the power itself.</summary>
    public IReadOnlyList<string>? Powers { get; init; }

    /// <summary>
    /// The creature whose <see cref="Powers"/> go, where it isn't the owner (decision #454: Covered's PowerCmd.Remove of its applier's Intercept, the
    /// GetPower&lt;InterceptPower&gt;() it holds); null: the owner. Each goes as PowerCmd.Remove takes it off, its AfterRemoved told.
    /// </summary>
    public HookCreature? On { get; init; }
}

/// <summary>
/// PowerCmd.Remove of each instance of a power class on the creatures of a list, the ones a creature the code names applied (decision #454:
/// InterceptPower.AfterRemoved's foreach over GetTeammatesOf(oldOwner).SelectMany(t =&gt; t.GetPowerInstances&lt;CoveredPower&gt;()) where c.Applier ==
/// oldOwner): the list worked out first, then each instance off its creature in the list's order, its AfterRemoved told.
/// </summary>
public sealed record RemoveAppliedStep(string Power, HookItems Over, HookCreature AppliedBy) : HookStep;

/// <summary>
/// ArrowCmd.DislodgeArrow(combatState, this, choiceContext, source) (decision #477): the first arrow of this power (Impaled, one copy per applier) comes out,
/// <paramref name="Arrows"/> its own count of them, one less (ImpaledPower.RemoveFirstArrow, read from the command's code); the arrow's owner (its applier)
/// told Hook.AfterArrowDislodged and given the arrow back to shoot (ArrowCmd.RetrieveArrow): SimEngine.DislodgeArrow.
/// </summary>
public sealed record DislodgeArrowStep(string Arrows) : HookStep;

/// <summary>
/// PowerModel.SetAmount(amount) on the power itself (decision #574: Rolling Boulder's growth as its owner's turn starts): its amount set outside a command,
/// no hook told (the game only raises its creature's PowerIncreased or PowerDecreased event, which the screen hears); a copy's own amount where it's kept in copies.
/// </summary>
public sealed record SetAmountStep(HookValue Amount) : HookStep;

/// <summary>PowerCmd.Decrement(this), PowerCmd.TickDownDuration(this): the power itself goes down by one, gone at 0.</summary>
public sealed record DecrementPowerStep : HookStep
{
    /// <summary>
    /// PowerCmd.TickDownDuration(this): a duration's tick, skipped once (and the skip spent) when the power's SkipNextDurationTick is set
    /// (SimState.TickSkips: a debuff new on a player's side as PowerCmd.Apply lands it, BranchRules.DebuffTickSkippedOnTheEnemiesTurnOnly).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TicksDuration { get; init; }
}

/// <summary>
/// One hook of a model, as its code runs it: its commands in order, or for a Modify hook the value it returns, with the stores its code makes as it
/// works it out (Stretch's gaveBonusBlock: StoreFieldSteps only, of fields its value doesn't read, run once it's worked out).
/// </summary>
public sealed record HookProgram(HookName Hook, IReadOnlyList<HookStep> Steps)
{
    /// <summary>A Modify hook's value (null for a hook that runs commands).</summary>
    public HookValue? Returns { get; init; }

    /// <summary>
    /// A Try hook's answer (TryModifyPowerAmountReceived's bool: 1 when it changed the amount, its out value then <see cref="Returns"/>); null for
    /// any other hook.
    /// </summary>
    public HookValue? Modifies { get; init; }

    /// <summary>
    /// The values its code works out once and reads in more than one place (decision #777: a local's merged stores, Vulnerable's num), each read by
    /// name (HookBound), in the order they're first read, each after those it reads; null: none.
    /// </summary>
    public IReadOnlyList<HookBinding>? Bound { get; init; }
}

/// <summary>
/// A tab judged on how the turn ends (SimModel.OutcomeTab), read from what a model's AfterDeath waits on (HookReader.OutcomeOf): its owner's death
/// (an enemy's: a warning on a play that can kill it), another death on its owner's side (an enemy's: a warning on a play that kills another
/// enemy), a death on the other side (a player's: a bonus on a play that kills an enemy in every outcome).
/// </summary>
public enum HookOutcome
{
    KillsIt, KillsAnother, KillsOne,
    /// <summary>
    /// Its AfterDamageReceived acts on its owner losing HP (every step waits on target == base.Owner and result.UnblockedDamage &gt; 0) and gives
    /// nothing a tab counts (decision #132): on you, a bonus on a play you lose HP during in every outcome (Self-Forming Clay's block next turn);
    /// on an enemy, a warning on a play that makes it act in some outcome where ending the turn now wouldn't (Slippery's 1 HP a hit): decision #239.
    /// </summary>
    ReactsToHpLoss,
    /// <summary>
    /// It stuns its owner (a StunStep in a hook other than AfterDeath, which tells the deaths above first): on an enemy, a bonus on a play that
    /// leaves it stunned and alive for its turn in every outcome where ending the turn now wouldn't (OutcomeRules.Stuns: Shriek, Flutter).
    /// </summary>
    Stuns,
    /// <summary>
    /// It kills its owner (a KillStep in a hook a play sets off): on an enemy, a bonus on a play that makes it die so in every outcome where ending
    /// the turn now wouldn't (The Gambit's, as a powered attack gets HP through).
    /// </summary>
    KillsItself,
    /// <summary>
    /// It stuns its owner, or sets its monster's own state (a MonsterStateStep: what its moves read), on a damage its owner deals (AfterDamageGiven,
    /// every step waiting on dealer == base.Owner): its own attack, in its turn, after the play. On an enemy, a bonus on a play after which it's
    /// stunned in every outcome where ending the turn now wouldn't leave it so (Imbalanced's: a hit of its fully blocked), judged on how the turn
    /// ends, never held to the play (OutcomeRule.InPlay false).
    /// </summary>
    StunsOnItsOwnHit,
    /// <summary>
    /// Its AfterBlockBroken acts on a block its owner (or its owner's pet) breaks (every step waiting on the breaker being its owner, or its pet's
    /// player its owner), on a creature other than its owner: on you, a bonus on a play that breaks some enemy's block in every outcome (Hand
    /// Drill's Vulnerable on it, which the rest of the play's hits meet). Only your play's breaks are yours: a teammate's is no tab.
    /// </summary>
    BreaksBlock,
    /// <summary>
    /// Its AfterCurrentHpChanged gives its owner a power on its owner's HP at or below a bound its code works out (a step to its owner waiting on
    /// !(base.Owner.Creature.CurrentHp &gt; bound): Red Skull's Strength at half your max HP; decision #425): on you, from above the bound as the play
    /// starts, a bonus on a play that takes your HP to it or below in every outcome (the least HP the play takes in any outcome). Its other step, the
    /// power taken back above the bound, is a crossed tab from at or below it (decision #432): a play or potion that leaves you above it in some outcome.
    /// </summary>
    GivesAtLowHp,
}

/// <summary>What a model's outcome tab is judged on, read from its steps.</summary>
public static class HookOutcomes
{
    /// <summary>
    /// The bound of HookOutcome.GivesAtLowHp: a step of its AfterCurrentHpChanged that gives its owner a power, waiting on every way on its owner's HP
    /// being at or below a value (!(CurrentHp &gt; bound), or CurrentHp &lt;= bound: Red Skull's MaxHp × HpThreshold / 100); that value, or null.
    /// </summary>
    public static HookValue? LowHpBound(IEnumerable<HookProgram> programs)
    {
        foreach (var program in programs)
        {
            if (program.Hook != HookName.AfterCurrentHpChanged) continue;
            foreach (var step in new ModelSpec("", ModelKind.Relic, new[] { program }).Steps())
                if (step is ApplyPowerStep { Target: HookTarget.Owner } && AtMostOnEveryWay(step.When) is { } bound) return bound;
        }
        return null;
    }

    /// <summary>The value the condition holds its owner's HP at or below on every way it holds (one of its ands; the same on each of its ors), or null.</summary>
    private static HookValue? AtMostOnEveryWay(HookValue? when) => when switch
    {
        HookTest test => AtMostOnEveryWay(test.Test),
        HookBound bound => AtMostOnEveryWay(bound.Value),
        HookNot { Inner: HookBound inner } => AtMostOnEveryWay(new HookNot(inner.Value)),
        HookNot { Inner: var negated } when HookBound.Through(negated) is HookTest inner => AtMostOnEveryWay(new HookNot(inner.Test)),
        HookNot { Inner: var negated } when HookBound.Through(negated) is HookMath { Operation: HookOperation.Greater, Left: var hp, Right: var bound } && IsOwnersHp(hp) => bound,
        HookMath { Operation: HookOperation.LessOrEqual, Left: var hp, Right: var bound } when IsOwnersHp(hp) => bound,
        HookMath { Operation: HookOperation.And, Left: var left, Right: var right } => AtMostOnEveryWay(left) ?? AtMostOnEveryWay(right),
        HookMath { Operation: HookOperation.Or, Left: var left, Right: var right } => AtMostOnEveryWay(left) is { } either && HookBindings.Alike(either, AtMostOnEveryWay(right)) ? either : null,
        _ => null,
    };

    private static bool IsOwnersHp(HookValue value) => value is HookFactValue { Fact: HookFact.CreatureHp, Creature: { Who: HookWho.Owner, PetOwner: false } };
}

/// <summary>
/// What a model pays out after the play, on a condition its code tests (decision #239): a command that gives (block, damage to the enemies, energy,
/// cards, an orb, a heal, a buff on its owner) in a hook of the players' turn's end or of their next turn's start, and the test it waits on.
/// <paramref name="Hook"/>: the game's hook it's in; <paramref name="Condition"/>: its test as the code reads it there.
/// </summary>
public sealed record Payout(string Hook, HookValue Condition)
{
    /// <summary>It's in a hook of the players' next turn's start (AfterEnergyReset, AfterPlayerTurnStart...), past every simulation: never run.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NextTurn { get; init; }

    /// <summary>
    /// A payout of the players' next turn's start (<see cref="NextTurn"/>) judged on the turn's outcome (decision #483: Pocketwatch's draws, Pael's Tears'
    /// energy): its condition as it stands as the players' turn is over, the next turn's start's stores before it put in place of the fields they store
    /// (Pocketwatch's BeforeSideTurnStart: its count this turn as last turn's), asked of each branch there (SimState.Payouts) and judged against ending
    /// the turn now. Null for any other.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HookValue? AtTheTurnsEnd { get; init; }

    /// <summary>What it pays (its giving command's amount, or the cards a hand draw's hook adds), for a payout judged on the turn's outcome; null: worked out from its hook.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HookValue? Amount { get; init; }

    /// <summary>
    /// The extra turn its ShouldTakeExtraTurn pass gives its owner (decision #483: Pael's Eye's), a bonus judged on the turn's outcome: paid in a branch
    /// where the engine's ask gives its owner that turn from it (SimPlayer.ExtraTurnFrom).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ExtraTurn { get; init; }
}

/// <summary>
/// Whether a model is a power (on a creature: its PowerSet entry), a relic (on a player: its RelicSet entry) or an orb (in a player's orb slots: a
/// SimOrb, its programs run where OrbCmd and OrbQueue run them, never a listener).
/// </summary>
public enum ModelKind
{
    Power, Relic, Orb,
    /// <summary>
    /// An enchantment on a card (SimCard.Enchantment): its OnPlay run by the engine after each play of its card, its AfterCardPlayed after the
    /// play's listeners, never a listener of its own (decision #217).
    /// </summary>
    Enchantment,
    /// <summary>
    /// An affliction on a card (SimCard.Affliction): a fact of its card the powers' code tests; read whole, it has nothing the engine runs (decision #225),
    /// and one that doesn't read whole makes its card's plays unknown.
    /// </summary>
    Affliction,
    /// <summary>
    /// A monster's own hooks (decision #427: Queen's AfterDeath), a listener of its enemy right after that creature's powers, as
    /// CombatState.IterateHookListeners lists a monster (SimEngine.Listeners); its own state (a true-or-false or a number with a setter) is its
    /// enemy's fields, where its moves and move rules ask it (MonsterStateStep).
    /// </summary>
    Monster,
    /// <summary>
    /// A card's own hooks (decision #500: Void's AfterCardDrawn), a listener from its owner's piles after their powers and relics, one per class
    /// (SimPlayer.Cards), as CombatState.IterateHookListeners lists every card: `this` is a card of its class there (HookFact.EventIsThisCard), its
    /// owner the player whose piles hold it. Its OnPlay isn't a hook: its play is its program (decision #182).
    /// </summary>
    Card,
}

/// <summary>
/// A power or a relic as its code says (decision #195): its hooks' programs, read from the game's code by the adapter
/// (SimAdapter.HookSpecs), and its tab, from what its commands give. Pure data: the same in the game and in the tests (written as JSON).
/// </summary>
public sealed record ModelSpec(string Name, ModelKind Kind, IReadOnlyList<HookProgram> Hooks)
{
    /// <summary>Its tab, from its commands (block, damage, draws, energy; a trigger otherwise): the hand-written models' rule.</summary>
    public TabKind? Tab { get; init; }

    /// <summary>
    /// A play anyone makes, not only its owner, sets off something that helps its owner (block, a buff on itself): read from its programs
    /// (HookReader.HelpsOwnerOf). Its tab is crossed where that owner is on the other side from the player whose card plays (an enemy's
    /// Enrage), plain on yours (a teammate's Sneaky): ReadModel.HarmfulFor (decision #198).
    /// </summary>
    public bool HelpsOwner { get; init; }

    /// <summary>
    /// A play sets off something that hurts its owner: a debuff on itself or damage to it (HookReader.HurtsOwnerOf). Its tab is crossed where that
    /// owner is a player (Tender), plain on an enemy: ReadModel.HarmfulFor.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HurtsOwner { get; init; }

    /// <summary>
    /// A play sets off something that hurts the player who made it: damage or a debuff on the card's owner (HookReader.HurtsPlayOwnerOf: Galvanic).
    /// Its tab is crossed whoever owns it: the play hurts you (ReadModel.HarmfulFor).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HurtsPlayOwner { get; init; }

    /// <summary>
    /// A hook of its code gives its owner's cards Retain where no step of its stands for it (decision #709: main's Phantom Blades, its AfterCardEnteredCombat
    /// on an entering Shiv and its AfterApplied on each of its owner's): read with its keyword pass's Retain as ReadModel.GivesRetain.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool GivesRetain { get; init; }

    /// <summary>Its tab is judged on how the turn ends, by what its AfterDeath waits on (HookReader.OutcomeOf); it has no play tab then. Null: none.</summary>
    public HookOutcome? Outcome { get; init; }

    /// <summary>
    /// What it pays out after the play and on what (decision #239): its tab says a play gives the bonus up or sets it up, judged on how the turn ends
    /// (decisions #483, #512). Null: none (or no settings row to show its tab: ReadModels.Specs).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Payout>? Payouts { get; init; }

    /// <summary>
    /// Its damage term changing a damage is it acting (decision #247: Conqueror's ×2 on a Sovereign Blade's hit on its owner): a class whose own
    /// commands give it no tab but whose Modify damage hook returns a term, which the game tells it changed a damage (Hook.AfterModifyingDamageAmount
    /// on the modifiers) where its code answers nothing there; or its block term changing a block (decision #269: Pael's Legion's doubled block), told
    /// by Hook.AfterModifyingBlockAmount whatever its code does there. Its trigger tab is logged then. False with no settings row (ReadModels.Specs).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TermActs { get; init; }

    /// <summary>
    /// An enchantment whose ModifyShuffleOrder moves its card to the front of the cards a shuffle puts into the draw pile (Perfect Fit's
    /// Remove(base.Card), Insert(0, base.Card), on a shuffle that isn't the fight's first): its card is on top after a shuffle (SimDrawCard.OnTopWhenShuffled).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OnTopWhenShuffled { get; init; }

    /// <summary>
    /// How its applications are kept (a power's InstanceType): each copy, with its own amount, its own state and its applier, runs its hooks on
    /// its own, in the order they landed (ReadModel). One: none of its own.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public PowerCopies Copies { get; init; }

    /// <summary>
    /// Its own commands another class calls, each read as a program (PoisonPower.Trigger: Outbreak's card calls it on each enemy's poison, a
    /// ModelCommandAction): run where they're called, never as hooks. Null: none read.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CommandProgram>? Commands { get; init; }

    /// <summary>
    /// Its own questions another class's code asks of it (a power's parameterless true-or-false method: DoomPower.IsOwnerDoomed, which its
    /// GetDoomedCreatures filter asks of each creature's Doom), each read from its code as a value for its owner (HookFact.CreaturePowerTest). Null: none.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, HookValue>? Tests { get; init; }

    /// <summary>
    /// Its own whole numbers another class's code asks of it (a power's parameterless method giving an int: PoisonPower.CalculateTotalDamageNextTurn, the
    /// game's preview of its next ticks that the health bar shows and the play check holds the state to), each read from its code as a value for its owner,
    /// made a whole number as the method returns it (C#'s (int) of a decimal: toward 0) where it's asked (ReadModel.Number, decision #562). Null: none.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, HookValue>? Numbers { get; init; }

    /// <summary>An orb's kind (the engine's name for its class, OrbKind); null for a power or a relic.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OrbKind? Orb { get; init; }

    /// <summary>When an orb's passive goes off (the trigger hook its class overrides with TriggerPassive); null: never.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OrbTrigger? PassiveAt { get; init; }

    /// <summary>
    /// An orb's values (PassiveVal, EvokeVal), each its getter's code: what SimOrb.Passive and Evoke are worked out from. A value whose getter is one
    /// of its own fields (Dark's EvokeVal is _evokeVal) is that field: <see cref="OrbAliases"/>, and isn't here.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, HookValue>? OrbValues { get; init; }

    /// <summary>An orb's own fields that are one of its values (Dark's _evokeVal is its EvokeVal): a store to the field stores the value.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string>? OrbAliases { get; init; }

    /// <summary>
    /// An orb's own fields as a new one starts (its field initializers: Glass's _passiveVal 4, Dark's _evokeVal 6), or a power's own data's that don't start
    /// at 0 (decision #917: Automation's Data.cardsLeft 10).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, decimal>? Starts { get; init; }

    /// <summary>
    /// Why its hooks weren't read, for a class whose hooks read whole at the reviewed builds and no longer do (a game update): no program, and
    /// every simulation it's in is unknown (SimState.Unmodelled, decision #92). Null: read.
    /// </summary>
    public string? Unread { get; init; }

    /// <summary>
    /// The fields its damage terms (ModifyDamageAdditive, Multiplicative, MultiplicativeLate, Cap) read on a way a damage from the card being played can
    /// take (decision #272): a way that holds only for a card outside the play pile (Pen Nib's `cardSource.Pile.Type != PileType.Play` and `AttacksPlayed == 9`,
    /// a card in your hand's preview) is left out, each way's test read as alternatives of conditions that all hold, and so is a way that leaves the
    /// damage as it is (its 1, or 0 added: what it tests only says the term changes nothing; the ways' order isn't followed). Aplay hook's store to one of
    /// these changes what its own damage gets (decision #229: Slow's count; Pen Nib's 10th Attack kept).
    /// </summary>
    public static HashSet<string> TermFieldsOfAPlay(IEnumerable<HookProgram> programs)
    {
        var fields = new HashSet<string>(StringComparer.Ordinal);
        static bool OutsideThePlay(HookValue atom) => HookBound.Through(atom) is HookNot { Inner: var negated }
            && HookBound.Through(negated) is HookFactValue { Fact: HookFact.SourceInPlay } or HookTest { Test: HookFactValue { Fact: HookFact.SourceInPlay } };
        // A test as its alternatives, each the conditions that all hold in it (a bounded disjunctive form; a test's own wrapper and a negated atom as they are).
        static List<List<HookValue>> Alternatives(HookValue value, int depth)
        {
            if (depth > 12) return new() { new() { value } };
            switch (value)
            {
                case HookTest test: return Alternatives(test.Test, depth + 1);
                case HookBound bound: return Alternatives(bound.Value, depth + 1);
                case HookNot { Inner: HookBound inner }: return Alternatives(new HookNot(inner.Value), depth + 1);
                case HookNot { Inner: var negated } when HookBound.Through(negated) is HookTest inner: return Alternatives(new HookNot(inner.Test), depth + 1);
                case HookMath { Operation: HookOperation.Or } either: return Alternatives(either.Left, depth + 1).Concat(Alternatives(either.Right, depth + 1)).ToList();
                case HookMath { Operation: HookOperation.And } both:
                    var left = Alternatives(both.Left, depth + 1);
                    var right = Alternatives(both.Right, depth + 1);
                    if (left.Count * right.Count > 64) return new() { left.SelectMany(part => part).Concat(right.SelectMany(part => part)).ToList() };
                    return left.SelectMany(one => right.Select(other => one.Concat(other).ToList())).ToList();
                default: return new() { new() { value } };
            }
        }
        void Read(HookValue value) => fields.UnionWith(new ModelSpec("", ModelKind.Power, new[] { new HookProgram(HookName.ModifyDamageAdditive, Array.Empty<HookStep>()) { Returns = value } })
            .Values().OfType<HookField>().Select(field => field.Field));
        foreach (var program in programs)
        {
            var read = program.Returns;
            if (read == null || program.Hook is not (HookName.ModifyDamageAdditive or HookName.ModifyDamageMultiplicative or HookName.ModifyDamageMultiplicativeLate or HookName.ModifyDamageCap)) continue;
            // A bound value (decision #777): its binding's ways.
            var returns = HookBound.Through(read);
            var ways = returns as HookWays;
            if (ways == null)
            {
                Read(returns);
                continue;
            }
            // A way that leaves the damage as it is (its term's 1, or 0 added) changes no play's damage: what it tests isn't what a play's damage gets.
            var neutral = program.Hook == HookName.ModifyDamageAdditive ? 0m : 1m;
            foreach (var way in ways.Ways)
            {
                if (program.Hook != HookName.ModifyDamageCap && way.Value is HookConstant { Value: var constant } && constant == neutral) continue;
                Read(way.Value);
                foreach (var alternative in Alternatives(way.When, depth: 0))
                    if (!alternative.Any(OutsideThePlay)) foreach (var atom in alternative) Read(atom);
            }
        }
        return fields;
    }

    /// <summary>A value and every value inside it.</summary>
    public static IEnumerable<HookValue> ValuesIn(HookValue? value) => value switch
    {
        null => Array.Empty<HookValue>(),
        HookMath math => new[] { value }.Concat(ValuesIn(math.Left)).Concat(ValuesIn(math.Right)),
        HookNot not => new[] { value }.Concat(ValuesIn(not.Inner)),
        HookTest test => new[] { value }.Concat(ValuesIn(test.Test)),
        HookWays ways => new[] { value }.Concat(ways.Ways.SelectMany(way => ValuesIn(way.When).Concat(ValuesIn(way.Value)))),
        HookOrbValue orbValue => new[] { value }.Concat(ValuesIn(orbValue.Base)),
        HookCount count => new[] { value }.Concat(ValuesIn(count.Where)),
        HookFirst first => new[] { value }.Concat(ValuesIn(first.Where)),
        HookSum sum => new[] { value }.Concat(ValuesIn(sum.Before)).Concat(ValuesIn(sum.From)).Concat(ValuesIn(sum.Below)).Concat(ValuesIn(sum.Term)),
        HookModifiedDamage damage => new[] { value }.Concat(ValuesIn(damage.Amount)).Concat(ValuesIn(damage.Props)),
        HookPreviewedHpLoss previewed => new[] { value }.Concat(ValuesIn(previewed.Amount)).Concat(ValuesIn(previewed.Props)),
        // The set it adds to is one of its own fields, read as such (seeded from the game: Fields).
        HookKeptAdd kept => new[] { value, new HookField(kept.Field) }.Concat(ValuesIn(kept.Number)),
        // A binding read (decision #777): its binding's value, wherever it's read.
        HookBound bound => new[] { value }.Concat(ValuesIn(bound.Value)),
        _ => new[] { value },
    };

    /// <summary>Every value its programs work out (each condition, amount and return, with the values inside them).</summary>
    public IEnumerable<HookValue> Values()
    {
        static IEnumerable<HookValue> Inside(HookValue? value) => ValuesIn(value);
        static IEnumerable<HookValue> OfStep(HookStep step) => Inside(step.When).Concat(step switch
        {
            KillEachStep kill => Inside(kill.Where),
            GainBlockStep gain => Inside(gain.Amount).Concat(Inside(gain.Props)),
            DamageStep damage => Inside(damage.Amount).Concat(Inside(damage.Props)),
            DrawStep draw => Inside(draw.Count),
            AutoPlayFromDrawStep autoPlay => Inside(autoPlay.Count),
            PickToHandStep pick => Inside(pick.Count),
            GainEnergyStep energy => Inside(energy.Amount),
            LoseEnergyStep loss => Inside(loss.Amount),
            GainStarsStep stars => Inside(stars.Amount),
            HealStep heal => Inside(heal.Amount),
            GainMaxHpStep maxHp => Inside(maxHp.Amount),
            LoseBlockStep loss => Inside(loss.Amount),
            SummonStep summon => Inside(summon.Amount),
            SetHpStep setHp => Inside(setHp.Amount),
            LoseMaxHpStep maxHpLoss => Inside(maxHpLoss.Amount),
            ApplyPowerStep apply => Inside(apply.Amount),
            StoreFieldStep store => Inside(store.Value),
            UnknownStep { Keeps: { } kept } => kept,
            KeepNumberStep keep => Inside(keep.Add),
            MonsterStateStep monsterState => Inside(monsterState.Value),
            BindStep bind => Inside(bind.Value),
            BindAddStep added => Inside(added.Value),
            RepeatStep repeat => Inside(repeat.Times).Concat(repeat.Steps.SelectMany(OfStep)),
            ForEachStep each => Inside(each.Where).Concat(each.Steps.SelectMany(OfStep)),
            LetStep let => Inside(let.Value),
            MakeIntoDrawStep make => Inside(make.For).Concat(Inside(make.Count)),
            AddCardReplaysStep replays => Inside(replays.Amount),
            MakeIntoHandStep intoHand => Inside(intoHand.For).Concat(Inside(intoHand.Count)),
            MakeRandomInHandStep random => Inside(random.Count),
            _ => Array.Empty<HookValue>(),
        });
        return Hooks.SelectMany(program => Inside(program.Returns).Concat(Inside(program.Modifies)).Concat(program.Steps.SelectMany(OfStep)))
            .Concat((Commands ?? Array.Empty<CommandProgram>()).SelectMany(command => command.Steps.SelectMany(OfStep)))
            .Concat((OrbValues ?? new Dictionary<string, HookValue>()).Values.SelectMany(Inside))
            .Concat((Tests ?? new Dictionary<string, HookValue>()).Values.SelectMany(Inside))
            .Concat((Numbers ?? new Dictionary<string, HookValue>()).Values.SelectMany(Inside))
            .Concat((Payouts ?? Array.Empty<Payout>()).SelectMany(payout => Inside(payout.Condition).Concat(Inside(payout.AtTheTurnsEnd))
                .Concat(Inside(payout.Amount))));
    }

    /// <summary>Every step of its programs, a counter loop's included.</summary>
    public IEnumerable<HookStep> Steps()
    {
        static IEnumerable<HookStep> All(HookStep step) => step switch
        {
            RepeatStep repeat => new[] { step }.Concat(repeat.Steps.SelectMany(All)),
            ForEachStep each => new[] { step }.Concat(each.Steps.SelectMany(All)),
            StunStep { Move: { } stunnedMove } => new[] { step }.Concat(stunnedMove.SelectMany(All)), // its stunned move's code (decision #307)
            _ => new[] { step },
        };
        return Hooks.SelectMany(program => program.Steps).Concat((Commands ?? Array.Empty<CommandProgram>()).SelectMany(command => command.Steps)).SelectMany(All);
    }

    /// <summary>Its code asks who applied it (base.Applier): it keeps its applier as its Data (DataCreature), read and landed so.</summary>
    public bool UsesApplier() => Values().Any(value => value is HookFactValue { Fact: HookFact.DeadIsApplier or HookFact.HasApplier or HookFact.ApplierIsPlayer or HookFact.PlayIsAppliers }
        || value is HookFactValue fact && (fact.Creature?.Who == HookWho.Applier || fact.Other?.Who == HookWho.Applier))
        || Steps().Any(step => step is ApplyPowerStep { By.Who: HookWho.Applier });

    /// <summary>Its own fields and properties its programs read or store (the adapter seeds them from the game: SimReaders.Fields).</summary>
    public IEnumerable<string> Fields() =>
        Values().OfType<HookField>().Select(field => field.Field).Concat(Steps().OfType<StoreFieldStep>().Select(store => store.Field))
            .Distinct(StringComparer.Ordinal);

    /// <summary>
    /// A card's hook reads its copy's own facts (decision #503): its pile, its pile's count, its own fields. The engine runs it once for each copy in its owner's
    /// hand of the cards acting there as the turn ends (ReadModel.RunHandCopies), never for one elsewhere (its reading holds every step to such a copy).
    /// </summary>
    public static bool ReadsTheCopy(HookProgram program)
    {
        var one = new ModelSpec("", ModelKind.Card, new[] { program });
        return one.Values().Any(value => value is HookFactValue { Fact: HookFact.CopyInHand or HookFact.CopyPile or HookFact.OwnPileCount } or HookField)
               || one.Steps().Any(step => step is StoreFieldStep or ReturnToHandStep or AutoPlayItselfStep);
    }

    /// <summary>
    /// A card's hook whose copy's own facts are only its pile and its move back to its owner's hand or its play of itself (decision #549: Make It So, Right Hand
    /// Hand, Whistling Arrows; decision #553: Howl from Beyond): the engine runs it once for every copy of its class in its owner's piles, wherever it is (ReadModel.RunPileCopies), as each copy is a listener
    /// in the game. One that reads its pile's count or its own fields is followed only in its owner's hand (ReadsTheCopy, ReadModel.RunHandCopies).
    /// </summary>
    public static bool FollowedByPile(HookProgram program)
    {
        var one = new ModelSpec("", ModelKind.Card, new[] { program });
        return (one.Values().Any(value => value is HookFactValue { Fact: HookFact.CopyPile }) || one.Steps().Any(step => step is ReturnToHandStep or AutoPlayItselfStep))
               && !one.Values().Any(value => value is HookFactValue { Fact: HookFact.OwnPileCount } or HookField) && !one.Steps().Any(step => step is StoreFieldStep);
    }

    /// <summary>
    /// The value of its own a card's OnTurnEndInHand deals (decision #505: CreatureCmd.Damage(ctx, base.Owner.Creature, base.DynamicVars.HpLoss.BaseValue, props,
    /// this, null): Bad Luck's HpLoss, Burn's Damage), the one each copy in its owner's hand carries (TurnEndCard.Amount, read from that copy); null where its
    /// damage from itself is no value of its own (Regret's field) or it deals none.
    /// </summary>
    public static string? InHandValueOf(ModelSpec spec) =>
        spec.Kind != ModelKind.Card ? null
        : spec.Commands?.FirstOrDefault(command => command.Method == "OnTurnEndInHand")?.Steps.OfType<DamageStep>().FirstOrDefault(damage => damage.FromThisCard)?.Amount is HookVar { Key: var key } ? key
        : null;

    /// <summary>A step's condition holds only for a copy in its owner's hand (HookFact.CopyInHand among the tests that all hold).</summary>
    public static bool WaitsOnCopyInHand(HookValue? when) => when switch
    {
        HookFactValue { Fact: HookFact.CopyInHand } => true,
        HookTest test => WaitsOnCopyInHand(test.Test),
        HookBound bound => WaitsOnCopyInHand(bound.Value),
        HookMath { Operation: HookOperation.And } both => WaitsOnCopyInHand(both.Left) || WaitsOnCopyInHand(both.Right),
        HookNot { Inner: var negated } when HookBound.Through(negated) is HookNot twice => WaitsOnCopyInHand(twice.Inner),
        _ => false,
    };

    /// <summary>An AfterAttack that takes the power's own stacks (Decrement, Remove: Gigantification's, Quietus'): the attack spent it, the power acting.</summary>
    public static bool SpentByAnAttack(HookProgram program) =>
        program.Hook == HookName.AfterAttack && new ModelSpec("", ModelKind.Power, new[] { program }).Steps().Any(step => step is DecrementPowerStep or RemovePowerStep);

    /// <summary>
    /// A power an attack spends: its AfterAttack takes its own stacks (Decrement, Remove: Gigantification's) or changes its own amount
    /// (PowerCmd.ModifyAmount(this, ...): Vigor's, by what it started the attack with). Asked of a read model's spec, bound or not (ProcAudit.SpentByAttack).
    /// </summary>
    public bool SpentByAnAttack() =>
        Kind == ModelKind.Power && Of(HookName.AfterAttack) is { } afterAttack
        && (SpentByAnAttack(afterAttack) || new ModelSpec(Name, Kind, new[] { afterAttack }).Steps().Any(step => step is ApplyPowerStep { Target: HookTarget.Owner } own && own.Power == Name));

    /// <summary>The program of a hook, or null when it doesn't override it.</summary>
    public HookProgram? Of(HookName hook)
    {
        for (var i = 0; i < Hooks.Count; i++) if (Hooks[i].Hook == hook) return Hooks[i]; // no enumerator: asked as hooks run (decision #543)
        return null;
    }
}

/// <summary>
/// What PowerCmd does with a power class's amounts, read from its code for every power class (decision #234), whatever models it: whether it can go
/// below 0 (PowerModel.AllowNegative: ShouldRemoveDueToAmount takes it at 0, else at 0 or less), and its amount as PowerCmd.Apply scales a new one
/// on an enemy for the players (GetScaledAmountForMultiplayer, when its ShouldScaleInMultiplayer is true). Pure data: the same in the game and in
/// the tests (ReadModels/power-rules.json). Its type and stack type say what its amount is (PowerModel.GetTypeForAmount: a debuff or not).
/// Only a class that differs from PowerModel's own is listed: one not listed can't go below 0, isn't scaled and isn't a debuff.
/// </summary>
public sealed record PowerRule(string Name)
{
    /// <summary>Its Type is PowerType.Debuff (Vulnerable, Poison, Weak).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Debuff { get; init; }

    /// <summary>Its StackType is PowerStackType.Counter: with AllowNegative, an amount below 0 is a debuff (GetTypeForAmount).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Counter { get; init; }

    /// <summary>It can go below 0 (Strength, Dexterity, Focus): gone at exactly 0.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AllowNegative { get; init; }

    /// <summary>
    /// Its class is an ITemporaryPower (TemporaryStrengthPower's, TemporaryDexterityPower's, TemporaryFocusPower's and TemporaryThornsPower's
    /// kinds), read from the class's interfaces: what Rend's count of the target's debuffs leaves out (decision #668).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Temporary { get; init; }

    /// <summary>The game's interface a temporary power's class implements (Temporary).</summary>
    public const string TemporaryInterface = "ITemporaryPower";

    /// <summary>
    /// A temporary power's stat (decision #672): the power class its InternallyAppliedPower names (ModelDb.Power&lt;StrengthPower&gt;()), where its
    /// BeforeApplied lands that class (TemporaryPowers), so the simulator lands it as that stat. What Misery's spread adds the temporary power's amount
    /// to before it spreads the temporary power itself. Null for any other class, or a temporary one whose stat isn't read (a game update).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AppliesInside { get; init; }

    /// <summary>
    /// Its amount as PowerCmd.Apply scales a new one on an enemy in a fight of more than one player (GetScaledAmountForMultiplayer's returned value:
    /// HookFact.ScaledAmount, PlayerCount, EncounterScaling). Null: PowerCmd.Apply never scales it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HookValue? ScaledForPlayers { get; init; }

    /// <summary>Why its scaling couldn't be read (a game update): a new one on an enemy in multiplayer makes the simulation unknown. Null: read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Unread { get; init; }

    /// <summary>Whether it's shown (its IsVisibleInternal, read from its code: decision #331): what PowerModel.IsVisible gives with no Target hiding it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public PowerVisibility Visibility { get; init; }
}

/// <summary>A power class's IsVisibleInternal (PowerModel.IsVisible's own part), read from its getter (its own or PowerModel's true).</summary>
public enum PowerVisibility
{
    /// <summary>Shown (PowerModel's own: true).</summary>
    Shown,
    /// <summary>Hidden (false).</summary>
    Hidden,
    /// <summary>Shown when you applied it (LocalContext.IsMe(base.Applier): Impaled's).</summary>
    ShownWhenYouApplied,
    /// <summary>Its getter isn't one the reader follows (a game update): whether it's shown isn't known.</summary>
    NotRead,
}

/// <summary>
/// A power or relic class with no model (no hand-written one, its hooks not read whole) whose code acts as a side's turn ends (decision #303): the
/// simulator doesn't follow it as the enemies' side's turn ends, so the state after that turn's end is unknown where it's on the board
/// (SimState.UnmodelledAtTheirTurnEnd), with why. Whether it acts there is read from its turn's-end hooks for each kind of owner: a hook that
/// doesn't read acts for both; a read one acts unless every step waits on what doesn't hold there (participants.Contains(base.Owner) for a
/// player's: HookFact.TakesPart; side != CombatSide.Enemy: HookFact.EnemiesTurn). Pure data: the same in the game and in the tests
/// (ReadModels/turn-end-gaps.json).
/// </summary>
public sealed record TurnEndGap(string Name, string Why)
{
    /// <summary>It may act as the enemies' side's turn ends when an enemy owns it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ActsForAnEnemy { get; init; }

    /// <summary>It may act as the enemies' side's turn ends when a player (or a player's pet) owns it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ActsForAPlayer { get; init; }

    /// <summary>
    /// What its code does there changes nothing a projection follows (decision #308: read from the commands its acting hooks call, ForecastCalls):
    /// only hands, cards, energy, HP, block or a death. A projection goes on past it; the outcome is unknown as before.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ForecastIgnores { get; init; }

    /// <summary>
    /// Where a projection goes past it (ForecastIgnores): the listeners' hooks the commands its code calls set off (ReadModels.HooksTold: CardCmd.Exhaust's
    /// AfterCardExhausted), which a listener on the board may hear (SkipListening, decision #867). Null where it isn't gone past.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Tells { get; init; }

    /// <summary>
    /// The power class whose change the power hooks among its Tells are about (SkipListening.PowerToldOf, decision #882: Hibernate's decrement of itself);
    /// SkipListening.AnyPower where a command may tell one about another power; null where it tells none.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PowerTold { get; init; }

    /// <summary>
    /// None of the commands behind its Tells moves a card into a player's run deck (decision #905: the pile each is given, read from its code), so a
    /// listener that acts on a card moved there alone (SkipListener.OnlyIntoTheDeck) hears nothing of it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NotIntoTheDeck { get; init; }

    /// <summary>
    /// Whose events the commands behind its Tells set off (decision #911, read from its code: ReadModels.WhoseEvents), so a listener that acts only on its own
    /// owner's event (SkipListener.OwnersOnly) hears it only on a creature they can be about.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SkipAbout About { get; init; }
}

/// <summary>
/// A power or relic class (or an orb) with no model for the players' next turn's start (decision #306): no hand-written model answering the hook,
/// its hooks not read whole, or a hook the simulator runs no read model's (the AutoPrePlay phase's Early and Late passes), whose code acts as their turn
/// starts: a projection doesn't follow it there, so the state after that turn's start is unknown where it's on the board (SimState.Unmodelled),
/// with why. Whether it acts there is read from its turn's-start hooks for each kind of owner, as TurnEndGap's are for a turn's end. Pure data:
/// the same in the game and in the tests (ReadModels/turn-start-gaps.json).
/// </summary>
public sealed record TurnStartGap(string Name, string Why)
{
    /// <summary>It may act as the players' next turn starts when an enemy owns it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ActsForAnEnemy { get; init; }

    /// <summary>It may act as the players' next turn starts when a player (or a player's pet) owns it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ActsForAPlayer { get; init; }

    /// <summary>
    /// What its code does there changes nothing a projection follows (decision #308: read from the commands its acting hooks call, ForecastCalls):
    /// only hands, cards, energy, HP, block or a death. A projection goes on past it; the outcome is unknown as before.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ForecastIgnores { get; init; }

    /// <summary>
    /// Where a projection goes past it (ForecastIgnores): the listeners' hooks the commands its code calls set off (ReadModels.HooksTold: CardCmd.Exhaust's
    /// AfterCardExhausted), which a listener on the board may hear (SkipListening, decision #867). Null where it isn't gone past.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Tells { get; init; }

    /// <summary>
    /// The power class whose change the power hooks among its Tells are about (SkipListening.PowerToldOf, decision #882: Hibernate's decrement of itself);
    /// SkipListening.AnyPower where a command may tell one about another power; null where it tells none.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PowerTold { get; init; }

    /// <summary>
    /// None of the commands behind its Tells moves a card into a player's run deck (decision #905: the pile each is given, read from its code), so a
    /// listener that acts on a card moved there alone (SkipListener.OnlyIntoTheDeck) hears nothing of it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NotIntoTheDeck { get; init; }

    /// <summary>
    /// Whose events the commands behind its Tells set off (decision #911, read from its code: ReadModels.WhoseEvents), so a listener that acts only on its own
    /// owner's event (SkipListener.OwnersOnly) hears it only on a creature they can be about.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SkipAbout About { get; init; }
}

/// <summary>Whose events a skipped body's commands set off (decision #911: the creatures, players and cards its code can give them).</summary>
public enum SkipAbout
{
    /// <summary>Anyone's: its code reaches another creature or player, or isn't read.</summary>
    Anyone,
    /// <summary>Its owner's alone (Blessed Antler's Dazed into its owner's draw pile).</summary>
    ItsOwner,
    /// <summary>Its owner's, or an enemy's: the only others its code reaches are its fight's enemies (Rampart's block on each Turret Operator).</summary>
    ItsOwnerOrEnemies,
}

/// <summary>
/// A listener of a hook that a command a projection goes past sets off (decision #867): a power's, relic's or monster's class whose code answers
/// <paramref name="Hook"/>, read from that code. A projection that goes past such a command (a skipped body: TurnStartGap, TurnEndGap or UnknownStep
/// ForecastIgnores; a draw it leaves out) and has this class on the board is unknown where its code there changes what a projection follows
/// (Follows), or sets off what it tells in turn (Tells). Pure data: the same in the game and in the tests (ReadModels/skip-listeners.json).
/// </summary>
public sealed record SkipListener(string Name, string Hook)
{
    /// <summary>What its code does there may change what a projection follows (ReadModels.ForecastCommands found a command it doesn't ignore, or code it can't read).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Follows { get; init; }

    /// <summary>
    /// Every way into its code there tests that the event is its owner's (its leading guard: HookFact.EventIsOwners, TargetIsOwner, CardIsOwners,
    /// PlayIsOwners, DealerIsOwner, DeadIsOwner, ApplierIsOwner, or the creature the hook names compared with its owner: Juggernaut's creature == base.Owner):
    /// it hears only what can be about its owner (its teller's About, decision #911).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OwnersOnly { get; init; }

    /// <summary>Every way into its code there tests that the power told is itself (HookFact.PowerIsThis): it hears only its own class's commands.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OnlyItsOwn { get; init; }

    /// <summary>
    /// Every way into its code there tests that the card drawn isn't the hand's draw (HookFact.HandDraw tested false: Speedster's !fromHandDraw, decision #871):
    /// it doesn't hear the hand's draw a projection leaves out, only another draw.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NotOnTheHandDraw { get; init; }

    /// <summary>
    /// Every way into its code there tests that the card moved is now in its owner's run deck (HookFact.MovedIntoTheDeck: Book of Five Rings', Lucky Fysh's,
    /// Bing Bong's, Darkstone Periapt's AfterCardChangedPiles, decision #878): a draw a projection leaves out, which moves cards between the fight's piles
    /// (CardPileCmd.Draw: the draw pile to the hand, the discard pile shuffled into the draw pile), never sets it off.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OnlyIntoTheDeck { get; init; }

    /// <summary>Where it doesn't follow: the hooks the commands its code there calls set off in turn (Feel No Pain's block: AfterBlockGained).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Tells { get; init; }

    /// <summary>
    /// The power class whose change the power hooks among its Tells are about (decision #882: Artifact's decrement of itself); SkipListening.AnyPower where a
    /// command may tell one about another power; null where it tells none.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PowerTold { get; init; }

    /// <summary>
    /// None of the commands behind its Tells moves a card into a player's run deck (decision #905: the pile each is given, read from its code), so a
    /// listener that acts on a card moved there alone (SkipListener.OnlyIntoTheDeck) hears nothing of it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NotIntoTheDeck { get; init; }

    /// <summary>
    /// Whose events the commands behind its Tells set off (decision #911, read from its code: ReadModels.WhoseEvents), so a listener that acts only on its own
    /// owner's event (SkipListener.OwnersOnly) hears it only on a creature they can be about.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SkipAbout About { get; init; }
}

/// <summary>
/// What a projection's skipped commands can set off (decision #867): the hooks of a draw it leaves out (the players' hand's draw as their turn starts,
/// CombatManager.SetupPlayerTurn's CardPileCmd.Draw, and any other draw there: SimState.HandLeftOut), and every listener of the hooks any command a
/// projection goes past sets off, closed over what those listeners set off in turn. Pure data (ReadModels/skip-listeners.json).
/// </summary>
public sealed record SkipListening(IReadOnlyList<string> DrawTells, IReadOnlyList<SkipListener> Listeners)
{
    public static readonly SkipListening None = new(Array.Empty<string>(), Array.Empty<SkipListener>());

    /// <summary>A hook in a Tells list where what a command sets off couldn't be read from its code: any listener may hear it.</summary>
    public const string NotRead = "(not read)";

    /// <summary>
    /// A PowerTold where a command may tell a power's hook about a power other than its teller's own (decision #882): every listener that hears only its own
    /// changes (SkipListener.OnlyItsOwn) may hear it.
    /// </summary>
    public const string AnyPower = "(any power)";
}

/// <summary>How hook programs are written as JSON (the simulator tests' read models: Cases/read-models.json).</summary>
public static class HookProgramJson
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver { Modifiers = { ByKind } },
    };

    private static void ByKind(System.Text.Json.Serialization.Metadata.JsonTypeInfo typeInfo)
    {
        var kinds = typeInfo.Type == typeof(HookValue) || typeInfo.Type == typeof(HookStep)
            ? typeof(HookValue).Assembly.GetTypes().Where(type => !type.IsAbstract && typeInfo.Type.IsAssignableFrom(type)).OrderBy(type => type.Name, StringComparer.Ordinal).ToList()
            : null;
        if (kinds == null) return;
        typeInfo.PolymorphismOptions = new System.Text.Json.Serialization.Metadata.JsonPolymorphismOptions
        {
            TypeDiscriminatorPropertyName = "$kind",
            UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization,
        };
        foreach (var kind in kinds) typeInfo.PolymorphismOptions.DerivedTypes.Add(new System.Text.Json.Serialization.Metadata.JsonDerivedType(kind, kind.Name));
    }

    public static string Write(IEnumerable<ModelSpec> specs) => System.Text.Json.JsonSerializer.Serialize(specs.OrderBy(spec => spec.Name, StringComparer.Ordinal).ToList(), Options);

    /// <summary>The specs a file holds, each program's reads of its bindings pointed at its table's (decision #777: HookBindings.Resolved).</summary>
    public static List<ModelSpec> Read(string json) =>
        (System.Text.Json.JsonSerializer.Deserialize<List<ModelSpec>>(json, Options) ?? new List<ModelSpec>()).Select(HookBindings.Resolved).ToList();

    public static string WriteRules(IEnumerable<PowerRule> rules) => System.Text.Json.JsonSerializer.Serialize(rules.OrderBy(rule => rule.Name, StringComparer.Ordinal).ToList(), Options);

    public static List<PowerRule> ReadRules(string json) => System.Text.Json.JsonSerializer.Deserialize<List<PowerRule>>(json, Options) ?? new List<PowerRule>();

    public static string WriteTurnEndGaps(IEnumerable<TurnEndGap> gaps) => System.Text.Json.JsonSerializer.Serialize(gaps.OrderBy(gap => gap.Name, StringComparer.Ordinal).ToList(), Options);

    public static List<TurnEndGap> ReadTurnEndGaps(string json) => System.Text.Json.JsonSerializer.Deserialize<List<TurnEndGap>>(json, Options) ?? new List<TurnEndGap>();

    public static string WriteTurnStartGaps(IEnumerable<TurnStartGap> gaps) => System.Text.Json.JsonSerializer.Serialize(gaps.OrderBy(gap => gap.Name, StringComparer.Ordinal).ToList(), Options);

    public static List<TurnStartGap> ReadTurnStartGaps(string json) => System.Text.Json.JsonSerializer.Deserialize<List<TurnStartGap>>(json, Options) ?? new List<TurnStartGap>();

    public static string WriteSkipListening(SkipListening listening) => System.Text.Json.JsonSerializer.Serialize(listening with
    {
        Listeners = listening.Listeners.OrderBy(listener => listener.Hook, StringComparer.Ordinal).ThenBy(listener => listener.Name, StringComparer.Ordinal).ToList(),
    }, Options);

    public static SkipListening ReadSkipListening(string json) => System.Text.Json.JsonSerializer.Deserialize<SkipListening>(json, Options) ?? SkipListening.None;
}
