using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Combat;
using Sts2Mods.Core;
using Sts2Mods.Core.Features;
using Sts2Mods.Core.Game;
using Sts2Mods.Core.Ui;
using SpireQoL.Menu;

namespace SpireQoL.Diagnostics;

/// <summary>
/// Coverage of the game's combat mechanics: every game class (relic, power, card, monster, orb,
/// potion, enchantment, affliction) that overrides a combat hook (CoverageHooks.txt) must have a rule
/// in the mod, a reviewed reason it doesn't matter to any prediction, or a known-gap note.
///
/// The ledger (CoverageLedger.Data.cs, generated from the decompile by scripts/coverage-ledger.mjs)
/// records each class's hooks for the game version it was made from. When the mod loads, the running
/// game's classes are compared with it (reflection): classes that are new, whose hooks changed, or
/// that nobody reviewed are "unexpected". The first time an unexpected class shows up in a fight
/// (a relic you have, a power on anyone, a card in your hand, an enemy, an orb, an enchantment or
/// affliction on a card) it's logged and reported once. Known gaps are logged, not reported.
/// Card code (draws, channels, block, poison, exhausts, discards, created cards) is checked too:
/// see CardCoverage.
/// </summary>
internal static partial class CoverageLedger
{
    public enum Status { Covered, Ignored, Gap, Unreviewed, New, Changed }

    public sealed record Entry(string Type, Status Status, string Note, string Hooks);

    /// <summary>
    /// Every class with combat hooks, reviewed from its hook bodies in the decompile: "covered: hook →
    /// what handles it in the mod", "ignore: hook → why it can't change a prediction", or "gap: hook →
    /// what isn't modelled yet" (logged when present; the tracker lists them). A class without an entry
    /// is unreviewed and reported when it shows up. Review again when its hooks change in a game update.
    /// </summary>
    internal static IReadOnlyDictionary<string, string> ReviewedEntries => Reviewed;

    /// <summary>The ledger's data for the tests: the hooks reviewed per class, beta's (the decompile's) and main's where they differ.</summary>
    internal static IReadOnlyList<(string Folder, string Type, string Hooks)> BetaHooks => Generated;

    internal static IReadOnlyList<(string Folder, string Type, string Hooks)> MainHooks => GeneratedMain;

    internal static IReadOnlyList<string> ReviewedHooks => Hooks;

    /// <summary>The hooks reviewed per class for enchantments and afflictions only (OnPlay: a card's own is its program).</summary>
    internal static IReadOnlyList<string> ReviewedOnCardHooks => OnCardHooks;

    private static readonly Dictionary<string, string> Reviewed = new()
    {
        // ======== relics
        ["ArtOfWar"] = "covered: read from its code (ReadModel, decision #239): AfterCardPlayed marks an Attack played this turn, AfterSideTurnEnd keeps it as last turn's; its AfterEnergyReset pays its energy on !AnyAttacksPlayedLastTurn, a bonus judged on the turn's outcome (decision #512): its crossed tab on a play after which the players' turn ends with it unpaid where ending now pays it, the forecast check holding its flash as your next turn starts",
        ["BeatingRemnant"] = "covered: read from its code (ReadModel, decision #195): ModifyHpLostAfterOsty caps HP its owner loses at MaxHpLoss less its DamageReceivedThisTurn, which AfterDamageReceived counts (its BeforeSideTurnStart reset comes as its owner's next turn starts)",
        ["BiiigHug"] = "covered: read from its code (ReadModel, decision #257): AfterShuffle makes a Soot into your draw pile at a random spot (AddGeneratedCardToCombat, you its creator: your created-card hooks hear it), so a later draw can find it; no tab (decision #263)",
        ["BingBong"] = "ignore: AfterCardChangedPiles copies cards added to your deck (deck, not combat piles)",
        ["BoneFlute"] = "covered: read from its code (ReadModel, decision #228): AfterAttack gains block when its owner's Osty made the attack (command.Attacker's monster of the type Player.Osty gets, its PetOwner the owner); block tab for Osty-attack cards",
        ["BookOfFiveRings"] = "ignore: AfterCardChangedPiles heals when cards are added to your deck (deck, not combat)",
        ["BookRepairKnife"] = "covered: read from its code (ReadModel, decision #310): AfterDiedToDoom heals you 3 for each enemy a Doom kill took whose death sets off Fatal (each of its powers answering ShouldOwnerDeathTriggerFatal true: read by the adapter where it's a constant, else asked of the power's own code after the kill, decision #622)",
        ["BrilliantScarf"] = "covered: read from its code (ReadModel, decision #386): AfterCardPlayed counts cards this turn (tracker row), BeforeSideTurnStart starts the count over; TryModifyEnergyCostInCombatLate and TryModifyStarCost make the card its count reaches free wherever a simulation reads a hand card's cost (SimEngine.HandCost, HandStarCost)",
        ["BurningSticks"] = "covered: read from its code (ReadModel, decision #252): AfterCardExhausted makes a copy of its owner's first exhausted Skill this combat (card.CreateClone() into the hand, its own WasUsedThisCombat) (proc tab, created card); the card a pick of yours exhausts is each way of picking's own, its type in its profile where Burning Sticks is in the fight (decision #444); a random card of your hand is a branch per card with its type, your whole hand each card, a take of one type that type, an Ethereal card exhausting as your turn ends its type (SimPlayer.FadingTypes), and one not known is unknown to its type test, never the card played's (decision #445); a filtered take of your hand (Second Wind, Optimism, Flak Cannon, The Hermit's pick) each card it lets through as it is, by its profile's test of the take's filter (decision #448)",
        ["CaptainsWheel"] = "covered: read from its code (ReadModel, decision #567): AfterBlockCleared gains its owner 18 block as their turn 3 starts, run in the Intent Forecast's next turn (tracker turn timer)",
        ["CentennialPuzzle"] = "covered: read from its code (ReadModel, decision #214): AfterDamageReceived draws its Cards, one at a time (a counter loop to a decimal bound), on its owner's first HP loss of the combat (UsedThisCombat its own field), queued until the hit is over; draw tab with the cards drawn",
        ["CharonsAshes"] = "covered: read from its code (ReadModel, decision #195): AfterCardExhausted damages all enemies (model CharonsAshes: every exhaust, Ethereal ones at end of turn included)",
        ["ChemicalX"] = "covered: read from its code (ReadModel, decision #489): ModifyXValue adds its Increase to the X of its owner's cards (the X a play's program uses is read live through Hook.ModifyXValue), and an X pass that changes the X of the card played acts on that play (SimEngine.XPassesActed: its tab a plain trigger on each play of its owner's X-cost card); BeforeCardPlayed flashes on its owner's card that costs X energy or X stars, each play of it",
        ["CloakClasp"] = "covered: read from its code (ReadModel, decision #195): BeforeSideTurnEnd gives its Block per card in its owner's hand (named with the count in Incoming Damage); its tab, crossed on a play that leaves fewer cards in hand as the turn ends (its payout's amount, decision #244; off by default)",
        ["DarkstonePeriapt"] = "ignore: AfterCardChangedPiles max HP when a curse joins your deck (deck, not combat)",
        ["DaughterOfTheWind"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed block on Attacks (proc block)",
        ["DemonTongue"] = "covered: read from its code (ReadModel, decision #239): AfterDamageReceived heals its owner's first HP loss on their turn (_triggeredThisTurn its own field); its tab is its reaction to your HP loss, judged on the play's outcomes (a bonus where every outcome sets it off)",
        ["EmotionChip"] = "covered: read from its code (ReadModel, decisions #239, #590): AfterDamageReceived flashes on its owner's HP loss; AfterPlayerTurnStart, on its owner's turn after a hit not fully blocked in their last player turn (the fight's log), sets off every orb's passive front first, its count the trigger-count hooks' (OrbPassiveStep { EveryOrb }), as their next turn starts in a projection; its tab is its reaction to your HP loss, judged on the play's outcomes",
        ["FakeOrichalcum"] = "covered: read from its code (ReadModel, decision #195): BeforeSideTurnEndVeryEarly sets ShouldTrigger with no block; BeforeSideTurnEnd gives its block (as Orichalcum); its tab, crossed on a play that gives you block when you'd end the turn with none (its payout given up, decisions #239, #244)",
        ["Fiddle"] = "covered: read from its code (ReadModel, decision #702): ShouldDraw stops its owner's draws but the hand draw while their side is the current one (SimEngine.DrawStopper: no draw, no shuffle), AfterPreventingDraw flashes when it was the one that stopped it; ModifyHandDraw's +2 a bonus the next turn pays (decision #483)",
        ["ForgottenSoul"] = "covered: read from its code (ReadModel, decision #195): AfterCardExhausted damages a random enemy (model ForgottenSoul: every exhaust, Ethereal ones at end of turn included)",
        ["FurCoat"] = "covered: read from its code (ReadModel, decision #594): AfterCreatureAddedToCombat sets an enemy joining mid-fight to 1 HP (CreatureCmd.SetCurrentHp of the creature added: no more than its max HP, the change told) as a death's spawn or a move's add joins (SimEngine.AddedToCombat), in a marked room: its test of its own marks against the room the run is in (GetMarkedCoords().Contains(Owner.RunState.CurrentMapPoint.coord)) decided on the board (HookField.BoardPrefix); the enemies there at the start are read live; BeforeCombatStart acts before the fight (read after it)",
        ["GalacticDust"] = "covered: read from its code (ReadModel, decision #195): AfterStarsSpent counts the stars spent (its own StarsSpent) and gives its Block per Stars of them (proc rule, tracker)",
        ["GamePiece"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed draws on a Power (simulator model; its draws in the play's log)",
        ["GhostSeed"] = "covered: AfterCardEnteredCombat gives a Basic Strike or Defend of its owner's Ethereal as it enters the fight: the cards on the board show it, and one made in a simulation is profiled as the hook leaves a copy of it (decision #903: SimAdapter.AsItEntersTheFight); its AfterRoomEntered is the fight's start (on the board)",
        ["GremlinHorn"] = "covered: read from its code (ReadModel, decision #195): AfterDeath of an enemy gives energy and a draw, queued until the hit is over (a bonus tab on a play that kills in every outcome, read from what its AfterDeath waits on)",
        ["HandDrill"] = "covered: read from its code (ReadModel, decision #285): AfterBlockBroken puts its Vulnerable on a creature other than a player whose block its owner (or its owner's pet) broke, inside the hit; its tab judged on how the turn ends (a play that breaks some enemy's block in every outcome: HookOutcome.BreaksBlock)",
        ["HelicalDart"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed Dexterity on Shivs (proc tab)",
        ["HistoryCourse"] = "covered: read from its code (ReadModel, decisions #466, #910): AfterAutoPrePlayPhaseEntered, on every turn of its owner's but the first, auto-plays a copy (CreateDupe) of the last Attack they played on their last turn, copies aside, at no given target (a random enemy); only the Intent Forecast's projection reaches your next turn (SimEngine.AutoPlayLastPlayed; decision #928: what the copy asks that isn't followed there, SimEngine.WaysItMayGo)",
        ["HornCleat"] = "covered: read from its code (ReadModel, decision #567): AfterBlockCleared gains its owner 14 block as their turn 2 starts, run in the Intent Forecast's next turn (tracker turn timer)",
        ["GoldPlatedCables"] = "covered: read from its code (ReadModel, decision #214): ModifyOrbPassiveTriggerCounts gives its owner's front orb one more passive trigger (whichever orb is in front as the passives go off), AfterModifyingOrbPassiveTriggerCount flashes",
        ["InfusedCore"] = "covered: read from its code (ReadModel, decision #214): ModifyOrbValue adds its ExtraDamage to its owner's Lightning (after Focus, in the listeners' order); its AfterSideTurnStart channels as its owner's first turn starts, past the turns a simulation covers",
        ["IntimidatingHelmet"] = "covered: read from its code (ReadModel, decision #195): BeforeCardPlayed block on costly cards (proc block)",
        ["IronClub"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed draws every N cards (simulator model, tracker; its draws in the play's log)",
        ["IvoryTile"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed energy on costly cards (proc tab)",
        ["JossPaper"] = "covered: read from its code (ReadModel, decision #214): AfterCardExhausted counts its owner's exhausts (CardsExhausted) and draws one per ExhaustAmount (a let keeps the count before the store takes the draws off); an Ethereal one its turn end exhausts counts in its EtherealCount, which AfterSideTurnEnd adds before drawing (after the cards in hand act)",
        ["Kunai"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed Dexterity every N attacks (proc tab, tracker)",
        ["Kusarigama"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed damages a random enemy every N attacks (proc damage, tracker)",
        ["LavaLamp"] = "ignore: AfterDamageReceived only notes you took damage (end-of-combat upgrades)",
        ["LetterOpener"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed damages all enemies every N skills (proc damage, tracker)",
        ["LizardTail"] = "covered: read from its code (ReadModel, decision #715): ShouldDieLate holds back its owner's death while not WasUsed (SimEngine.AtZero asks every listener after Fairy in a Bottle), then AfterPreventingDeath, told to it alone once the death is told, flashes, sets WasUsed and heals them from 0 by Max(1, MaxHp × 50%) (SimEngine.HeldBackDeaths); Incoming Damage's revive row shows its icon (SimPlayer.RevivedBy)",
        ["LostWisp"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed damages all enemies on a Power (proc damage)",
        ["LuckyFysh"] = "ignore: AfterCardChangedPiles gold when cards join your deck (deck, not combat)",
        ["LunarPastry"] = "covered: read from its code (ReadModel, decision #195): AfterSideTurnEnd gives you stars (one stars-gained event); Black Hole's model reacts, in relic order with Parrying Shield",
        ["MeatOnTheBone"] = "ignore: AfterCurrentHpChanged only sets its status (heals after combat); its Relic Counters row shows the HP left to lose to its threshold ((int)(MaxHp × HpThreshold / 100), at or below it) and its HealVar, while that trade pays (decision #433)",
        ["Metronome"] = "covered: read from its code (ReadModel, decision #195): AfterOrbChanneled counts your orbs channeled (its own OrbsChanneled) and damages all enemies at its count (proc damage, second pass, tracker)",
        ["MiniRegent"] = "covered: read from its code (ReadModel, decision #195): AfterStarsSpent Strength once per turn (proc tab)",
        ["MummifiedHand"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed makes a random card in hand that costs free on a Power (proc tab; a branch per card for the cheapest pick at the turn's end, decision #223)",
        ["MusicBox"] = "covered: read from its code (ReadModel, decision #195): BeforeCardPlayed keeps the first Attack its owner plays while unused this turn (the play bound), AfterCardPlayed makes an Ethereal copy of it into the hand (proc tab, a card made; decision #226)",
        ["Nunchaku"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed energy every N attacks (proc tab, tracker)",
        ["Orichalcum"] = "covered: read from its code (ReadModel, decision #195): BeforeSideTurnEndVeryEarly sets ShouldTrigger with no block; BeforeSideTurnEnd gives its block; its tab, crossed on a play that gives you block when you'd end the turn with none (its payout given up, decisions #239, #244)",
        ["OrnamentalFan"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed block every N attacks (proc block, tracker)",
        ["PaelsEye"] = "covered: read from its code (ReadModel, decision #486): ShouldTakeExtraTurnEarly gives its owner another turn while unused this combat, they took part in the last players' turn and played no card this turn that isn't an auto-play (the fight's log; Whispering Earring's turn 1 counting as played), asked as the players' turn is over (SimEngine.ExtraTurns, Incoming Damage showing only its icon and +1 turn: decision #319); that extra turn is a bonus judged on the turn's outcome (decision #483: a crossed tab on a play after which it doesn't come); BeforeSideTurnEndEarly exhausts its owner's whole hand then (ExhaustHandStep: Feel No Pain, Charon's Ashes, Forgotten Soul; nothing left in hand to act); AfterTakingExtraTurn uses it for the fight as that turn begins, run in a projection (SimEngine.TakeExtraTurns, decision #906)",
        ["PaelsLegion"] = "covered: read from its code (ReadModel, decision #269): ModifyBlockMultiplicative doubles its owner's card block off cooldown for no card play kept or the one kept; AfterModifyingBlockAmount keeps the first card play whose block it changed; AfterCardPlayed of that card play lets it go and starts the cooldown (its Turns); AfterSideTurnStart counts it down past the turns predicted (proc tab: its term changing a block, tracker)",
        ["PaelsTears"] = "covered: read from its code (ReadModel, decision #485): BeforeSideTurnEnd keeps whether its owner has energy left as their turn ends (HadLeftoverEnergy), and AfterSideTurnStart's energy on it is a bonus judged on the turn's outcome (decision #483): asked as your turn is over in each outcome against ending now, a crossed tab where the play leaves you none in some (energy the play or the turn's end gives back counted, and a Void drawn after it ends taking some); its flash then is what the forecast check holds it to",
        ["ParryingShield"] = "covered: read from its code (ReadModel, decision #239): AfterSideTurnEnd damages a random hittable enemy when its owner's block is at least its Block; whether that holds as your turn ends, with the play against without it, is its tab, plain where the play makes it pay (its row shows that direction only: decision #244)",
        ["PenNib"] = "covered: read from its code (ReadModel, decision #272): BeforeCardPlayed counts its owner's Attacks (AttacksPlayed, its setter's % 10) and keeps the 10th's card play (AttackToDouble, by its identity); ModifyDamageMultiplicative doubles that card play's powered hits by its owner or their Osty (or a card outside the play pile at 9: a preview); AfterCardPlayed of that card play lets it go (proc tab, tracker)",
        ["Permafrost"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed block on the first Power (proc block)",
        ["PhilosophersStone"] = "covered: read from its code (ReadModel, decision #325): AfterCreatureAddedToCombat gives a creature of the other side Strength as it joins mid-fight (SimEngine.AddedToCombat, after a death's spawn); the enemies there at the start are read live; ModifyMaxEnergy is never run (a player's max energy sets only a turn's start energy, which no simulation follows)",
        ["Pocketwatch"] = "covered: read from its code (ReadModel, decision #484): AfterCardPlayed counts its owner's cards this turn (_cardsPlayedThisTurn; the tracker shows it), BeforeSideTurnStart keeps it as last turn's, and ModifyHandDraw's Cards more next turn while that is within CardThreshold is a bonus judged on the turn's outcome (decision #483): asked as your turn is over in each outcome against ending now, a crossed tab where the play leaves it unpaid in some (the turn's end's auto-plays counting too); AfterModifyingHandDraw's flash is what the forecast check holds it to",
        ["RainbowRing"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed Strength and Dexterity on attack + skill + power in a turn (proc tab)",
        ["RazorTooth"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed upgrades the played card (CardCmd.Upgrade: a replay's later plays are its upgraded copy's, decision #218; proc tab)",
        ["RedSkull"] = "covered: read from its code (ReadModel, decision #425): AfterCurrentHpChanged, on any creature's HP change (decision #424), gives its Strength once its owner's HP is at or below MaxHp × HpThreshold / 100 (its StrengthApplied kept), and takes it back above it (decision #342); its tab, on the outcome, is the play that takes you there from above in every outcome (HookOutcome.GivesAtLowHp), and crossed, from at or below, the play or potion that leaves you above it in some outcome (its Strength taken back: decision #432); its Relic Counters row shows the HP left to lose to the bound (decision #433)",
        ["Regalite"] = "covered: read from its code (ReadModel, decision #195): AfterCardGeneratedForCombat block on the first created card per turn (proc block)",
        ["RippleBasin"] = "covered: read from its code (ReadModel, decision #239): BeforeSideTurnEnd gains its Block when the fight's log has no Attack of its owner's this turn, a bonus judged on the turn's outcome (decision #512): its crossed tab on a play after which your turn's end doesn't pay it where ending now does, the forecast check holding the block",
        ["ScreamingFlagon"] = "covered: read from its code (ReadModel, decision #195): BeforeSideTurnEnd damages all enemies with an empty hand; its tab, plain on a play that leaves your hand empty (its payout set up, decisions #239, #244)",
        ["SelfFormingClay"] = "covered: read from its code (ReadModel, decision #239): AfterDamageReceived applies SelfFormingClayPower (block as its owner's next turn starts) on their HP loss; its tab is its reaction to your HP loss, judged on the play's outcomes",
        ["Shuriken"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed Strength every N attacks (proc tab, tracker)",
        ["SneckoSkull"] = "covered: read from its code (ReadModel, decision #287): ModifyPowerAmountGivenAdditive adds its Poison value to Poison its owner gives (card poison, Envenom), in Hook.ModifyPowerAmountGiven's additive pass; AfterModifyingPowerAmountGiven flashes",
        ["SparklingRouge"] = "covered: read from its code (ReadModel, decision #567): AfterBlockCleared applies its owner 1 Strength and 1 Dexterity as their turn 3 starts, run in the Intent Forecast's next turn (tracker turn timer)",
        ["StoneCalendar"] = "covered: read from its code (ReadModel, decision #195): BeforeSideTurnEnd damages all enemies on the turn its DamageTurn names (the players' turn number, tracker)",
        ["SturdyClamp"] = "covered: read from its code (ReadModel, decision #706): ShouldClearBlock keeps its owner's block as their side's turn starts (SimEngine.KeepsBlock: a projection's next turn), then AfterPreventingBlockClear, told to it as the preventer, takes it down to 10 (CreatureCmd.LoseBlock of the creature kept) and flashes",
        ["TheAbacus"] = "covered: read from its code (ReadModel, decision #195): AfterShuffle block (proc block on cards that shuffle)",
        ["TheBoot"] = "covered: read from its code (ReadModel, decision #195): ModifyHpLostAfterOstyLate raises its owner's (or Osty's) powered attack hits that lose another creature 1+ HP to its DamageMinimum; AfterModifyingHpLostAfterOsty flashes (proc tab)",
        ["Tingsha"] = "covered: read from its code (ReadModel, decision #195): AfterCardDiscarded damages a random enemy on your turn (proc damage)",
        ["ToughBandages"] = "covered: read from its code (ReadModel, decision #195): AfterCardDiscarded block on your turn (proc block)",
        ["TungstenRod"] = "covered: read from its code (ReadModel, decision #195): ModifyHpLostAfterOsty takes its HpLossReduction off HP its owner loses; AfterModifyingHpLostAfterOsty flashes (proc tab on cards that cost you HP)",
        ["TuningFork"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed block every N skills (proc block, tracker)",
        ["UnceasingTop"] = "covered: read from its code (ReadModel, decision #573): AfterHandEmptied draws its owner a card when their hand holds nothing once their card's play or potion's use has resolved (SimEngine.HandEmptied, where CombatManager.CheckForEmptyHand runs: decision #436), in their turn's auto-pre-play, play and auto-post-play phases (its IsValidPhase, HookFact.TurnPhase); the same on 300 generated fights as the hand-written model it replaced (Cases/unceasing-top-parity.txt); its draw tab plain with no number by its settings row (TabShows.Unnumbered, the owner's call of 2026-12-02) (proc tab)",
        ["UnsettlingLamp"] = "covered: read from its code (ReadModel, decision #494): BeforePowerAmountChanged keeps the card a power application names as its cardSource (TriggeringCard, its card play by identity: HookFact.PowerCardSource) where a shown debuff for its amount lands from its owner on an enemy without Artifact while it's unused, and the power's class (DoubledPowers: KeepPowerStep); ModifyPowerAmountGivenMultiplicative doubles every debuff that card gives but one a temporary power it doubled applies inside (HasDoubledTemporaryPowerSource), its term changing the amount its proc tab (TermActs); AfterCardPlayed of that card flashes and uses it up",
        ["Vambrace"] = "covered: read from its code (ReadModel, decision #272): ModifyBlockMultiplicative doubles its owner's card block until BlockGainedThisCombat, for the card play it keeps or any while it keeps none; AfterModifyingBlockAmount keeps the block's card play (TriggeringCard, by its identity); AfterCardPlayed of that card play spends it (proc tab)",
        ["VelvetChoker"] = "covered: read from its code (ReadModel, decision #475): ShouldPlay limits cards per turn, its count its own field on main and the fight's log on beta (its own GetCardsPlayedThisTurn read where it's called): an auto-play past it doesn't play (SimEngine.ShouldPlay); the player's own plays read live (tracker)",
        ["WhisperingEarring"] = "ignore: AfterAutoPrePlayPhaseEnteredLate plays your turn-1 hand (before your plays); ModifyMaxEnergy raises its owner's max energy, read only by the energy reset as their turn starts",
        // v0.113.0
        ["Byrdpip"] = "covered: read from its code (ReadModel, decision #214): AfterCardPlayed counts its owner's Byrd Swoop plays (SwoopsPlayed, up to 6) toward its rest-site evolve option; nothing in a fight reads the count",
        ["ConductorsBaton"] = "covered: read from its code (ReadModel, decision #763): AfterCardPlayed applies Conductor's Baton (powered attacks on you deal 75% until your next turn) on a card of yours whose play holds Wah, Cho and Ki as it starts (MelodyCmd.AllMelodiesCompletion(cardPlay): HookFact.MelodyCompletion, the play's SimCardPlay.MelodyCompletion), once per completion (its own _triggeredCompletions.Add tested: HookKeptAdd, a bit per completion in its field); BeforeSideTurnStart clears the set as your turn starts (a store of 0) (proc tab); once applied, intents read the power through the game's damage hooks (ConductorsBatonPower)",
        ["Fertilizer"] = "covered: read from its code (ReadModel, decision #195): AfterCardGeneratedForCombat gives Strength when you create a Sadness: proc tab on cards that create one (MadeCards: the made card's class carried on its event, tested as its code tests it: `card is Sadness`)",
        ["MightyWings"] = "covered: read from its code (ReadModel, decision #195): AfterDamageGiven gives 2 Strength when your (or Osty's) powered attack hit deals 30 or more (blocked plus HP lost): proc tab when its read model gives the Strength in every branch; the simulator gives the attack's later hits the Strength",
        ["ObsidianVice"] = "covered: read from its code (ReadModel, decision #195): BeforeSideTurnEnd deals its Damage per card in its owner's hand to a random hittable enemy (a branch each); its tab, crossed on a play that leaves fewer cards in hand as the turn ends (its payout's amount, decision #244; off by default)",
        ["Storyteller"] = "ignore: read from its code (ReadModel, decision #195): BeforeSideTurnEnd gives Aim, which only adds to your arrow attacks, none of them after your turn ends; AfterRoomEntered gives it at the start of combat",
        ["Thumbscrew"] = "covered: ModifyAttackHitCount adds a hit to your multi-hit attacks (applied through Hook.ModifyAttackHitCount in BoardCounts.HitsPerPlay, as the card preview does)",
        ["Twine"] = "covered: read from its code (ReadModel, decision #236): AfterArrowDislodged gains its Block for its owner when the arrow knocked loose is its owner's (arrow.owner: the event's player; the simulator dislodges arrows: ImpaledPower model, Recall, Uproot)",
        ["WhittlingKnife"] = "covered: read from its code (ReadModel, decision #195): AfterShuffle gives Aim: proc tab on cards whose draws or own code shuffle (the simulation's shuffle event)",
        ["Wuppy"] = "covered: AfterCurrentHpChanged/BeforeCombatStart keep a pet Wuppy that takes the powered attacks aimed at its owner while it lives (WuppysLoyaltyPower: simulator, yours and teammates')",
        // Listed with the turn-start, hand-flush, potion, cost, energy and draw hooks (decision #323). "Turn 1 only": before the fight's first
        // decision, and a projection's turn (decision #306) is never turn 1. A projection leaves the hand and its draw out (decision #304) and
        // doesn't follow energy, stars, cards, block or HP (ForecastIgnores, decision #308); nothing in a simulation reads max energy.
        ["Akabeko"] = "ignore: read from its code (ReadModel): AfterSideTurnStart gives its owner Vigor on their turn 1 only (TurnNumber <= 1: a step not read, kept under that test, so later turns are known: decision #938)",
        ["BagOfMarbles"] = "ignore: read from its code (ReadModel): BeforeSideTurnStart puts Vulnerable on every hittable enemy on its owner's turn 1 only (TurnNumber <= 1)",
        ["BagOfPreparation"] = "ignore: ModifyHandDraw adds its Cards to its owner's hand draw on turn 1 only",
        ["BathTowel"] = "ignore: read from its code (ReadModel): AfterPlayerTurnStartLate heals its owner on their turn 1 only (TurnNumber <= 1)",
        ["Bellows"] = "ignore: read from its code (ReadModel): AfterPlayerTurnStart upgrades its owner's hand on their turn 1 only (TurnNumber > 1 returns)",
        ["BeltBuckle"] = "covered: read from its code (ReadModel, decision #313): AfterPotionUsed gives its owner Dexterity when the potion drunk in a fight was their last (potion tab); AfterPotionProcured takes it off once they hold one again (decision #362: a card's procure, Alchemize's); AfterPotionDiscarded does the same for a potion thrown away, a choice the mod predicts nothing for (its Dexterity is on the board at the next decision)",
        ["DragonFruit"] = "covered: read from its code (ReadModel, decision #362): AfterGoldGained gains its owner max HP when they gain gold (CreatureCmd.GainMaxHp), followed where a play gains gold (PlayerCmd.GainGold: Hand of Greed's kill)",
        ["BigHat"] = "ignore: read from its code (ReadModel): AfterSideTurnStart makes Ethereal cards into its owner's hand on their turn 1 only (TurnNumber <= 1)",
        ["BigMushroom"] = "ignore: ModifyHandDraw takes its Cards off its owner's hand draw on turn 1 only (TurnNumber != 1 returns)",
        ["BizarreLamp"] = "ignore: read from its code (ReadModel): BeforeHandDraw makes a Joy and a Sadness into its owner's hand on their turn 1 only (TurnNumber <= 1)",
        ["BlessedAntler"] = "covered: read from its code (ReadModel, decision #325): ModifyMaxEnergy never run (read only by the energy reset as its owner's turn starts, which no simulation follows); BeforeHandDraw's Dazed on turn 1 only, unknown where it runs, which changes nothing a projection follows",
        ["BloodSoakedRose"] = "ignore: ModifyMaxEnergy raises its owner's max energy, read only by the energy reset as their turn starts",
        ["BloodVial"] = "ignore: read from its code (ReadModel): AfterPlayerTurnStartLate heals its owner on their turn 1 only (TurnNumber <= 1)",
        ["BoneTea"] = "ignore: read from its code (ReadModel): AfterPlayerTurnStart upgrades its owner's hand on their turn 1 only (TurnNumber > 1 returns), while it has combats left",
        ["Bookmark"] = "ignore: AfterFlush, as its owner's hand is flushed at their turn's end, makes a random retained card that costs cost 1 less until played: a cost in the next turn's hand, which no simulation reads",
        ["BoomingConch"] = "covered: read from its code (ReadModel, decision #484): the players' next turn's hand draw (ModifyHandDraw, AfterModifyingHandDraw) runs in no simulation; AfterSideTurnStart's energy on its owner's turn 1 of an elite fight is followed, its test of the fight's room a board test fixed for the fight, asked through its owner's run (decision #877), and does nothing on a projection's next turn (the second at the earliest)",
        ["BoundPhylactery"] = "covered: read from its code (ReadModel): AfterEnergyResetLate summons Osty for its owner as each of their turns after the first starts (a projection's next turn runs it)",
        ["Bread"] = "covered: read from its code (ReadModel, decision #325): ModifyMaxEnergy never run (read only by the energy reset as its owner's turn starts, which no simulation follows); AfterSideTurnStart's energy loss for its owner on turn 1 only (decision #500: PlayerCmd.LoseEnergy read), which a projection runs and doesn't follow",
        ["Brimstone"] = "covered: read from its code (ReadModel): AfterSideTurnStart gives its owner and every living enemy Strength as its owner's side's turn starts (a projection's next turn runs it)",
        ["Candelabra"] = "covered: read from its code (ReadModel): AfterSideTurnStart energy as its owner's turn 2 starts (tracker turn timer)",
        ["Chandelier"] = "covered: read from its code (ReadModel): AfterSideTurnStart energy as its owner's turn 3 starts (tracker turn timer)",
        ["ChoicesParadox"] = "ignore: read from its code (ReadModel): AfterPlayerTurnStart offers its owner a card for their hand on their turn 1 only (TurnNumber != 1 returns)",
        ["CrackedCore"] = "ignore: read from its code (ReadModel): BeforeSideTurnStart channels Lightning for its owner on their turn 1 only (TurnNumber <= 1)",
        ["Crossbow"] = "covered: read from its code (ReadModel): AfterSideTurnStart makes a random Attack, free this turn, into its owner's hand as each of their turns starts: its test that its pool holds an Attack read as the pool's fewest Attacks in any run (HookPoolHolds), the roll of one made where the pool keeps one, free this turn (decision #690)",
        ["DiamondDiadem"] = "ignore: read from its code (ReadModel): AfterSideTurnStart gives its owner block and Blur on their turn 1 only (TurnNumber <= 1)",
        ["DivineDestiny"] = "ignore: read from its code (ReadModel): AfterSideTurnStart gives its owner stars on their turn 1 only (TurnNumber <= 1)",
        ["Ectoplasm"] = "ignore: ModifyMaxEnergy raises its owner's max energy, read only by the energy reset as their turn starts",
        ["ExerciseMat"] = "ignore: read from its code (ReadModel): AfterSideTurnStart gives its owner Stretch on their turn 1 only (TurnNumber <= 1)",
        ["FakeBloodVial"] = "ignore: read from its code (ReadModel): AfterPlayerTurnStartLate heals its owner on their turn 1 only (TurnNumber <= 1)",
        ["FakeHappyFlower"] = "covered: tracker turn timer; read from its code (ReadModel): AfterPlayerTurnStartEarly gives energy as its owner's turn starts once BeforeSideTurnStart's count (TurnsSeen) comes round; that count isn't read (it sets Status), so a projection that reaches it is unknown",
        ["FakeVenerableTeaSet"] = "ignore: read from its code (ReadModel): AfterEnergyReset gives energy at the first energy reset of the fight after a rest (GainEnergyInNextCombat), its owner's turn 1",
        ["FencingManual"] = "ignore: read from its code (ReadModel): AfterSideTurnStart forges for its owner on their turn 1 only (TurnNumber <= 1)",
        ["FestivePopper"] = "ignore: read from its code (ReadModel): AfterPlayerTurnStart damages every hittable enemy on its owner's turn 1 only (TurnNumber == 1)",
        ["FuneraryMask"] = "ignore: read from its code (ReadModel): BeforeHandDraw makes Souls into its owner's draw pile on their turn 1 only (TurnNumber == 1)",
        ["GamblingChip"] = "ignore: read from its code (ReadModel): AfterPlayerTurnStart lets its owner discard and redraw on their turn 1 only (TurnNumber <= 1)",
        ["HappyFlower"] = "covered: tracker turn timer; read from its code (ReadModel): AfterPlayerTurnStartEarly gives energy as its owner's turn starts once BeforeSideTurnStart's count (TurnsSeen) comes round; that count isn't read (it sets Status), so a projection that reaches it is unknown",
        ["IceCream"] = "ignore: ShouldPlayerResetEnergy keeps its owner's unspent energy past turn 1, as their next turn starts: energy, which a projection doesn't follow",
        ["JeweledMask"] = "ignore: read from its code (ReadModel): BeforeHandDraw puts a random Power from its owner's draw pile into their hand, free this combat, on their turn 1 only (TurnNumber > 1 returns)",
        ["Lantern"] = "ignore: read from its code (ReadModel): AfterSideTurnStart gives its owner energy on their turn 1 only (TurnNumber <= 1)",
        ["MercuryHourglass"] = "covered: read from its code (ReadModel): AfterPlayerTurnStart damages every hittable enemy as each of its owner's turns starts (a projection's next turn runs it)",
        ["MrStruggles"] = "covered: read from its code (ReadModel): AfterPlayerTurnStart damages every hittable enemy by its owner's turn number (unpowered) as each of their turns starts (a projection's next turn runs it)",
        ["NinjaScroll"] = "ignore: read from its code (ReadModel): BeforeHandDraw makes Shivs into its owner's hand on their turn 1 only (TurnNumber <= 1)",
        ["Ocarina"] = "ignore: read from its code (ReadModel): BeforeHandDraw makes a random melody card into its owner's hand on their turn 1 only (TurnNumber <= 1)",
        ["OrangeDough"] = "ignore: read from its code (ReadModel): AfterSideTurnStart makes random Colorless cards into its owner's hand on their turn 1 only (TurnNumber <= 1), a roll of the colorless pool read from its code (decision #686)",
        ["PaelsBlood"] = "ignore: ModifyHandDraw adds its Cards to its owner's hand draw, which a projection leaves out",
        ["PaelsFlesh"] = "covered: read from its code (ReadModel, decision #325): ModifyMaxEnergy never run (read only by the energy reset as its owner's turn starts, which no simulation follows); BeforeSideTurnStart and AfterSideTurnStart only refresh its display and Status (tracker turn timer), unknown where it runs, which changes nothing a projection follows",
        ["Pendulum"] = "covered: read from its code (ReadModel, decision #484): BeforeHandDraw counts its owner's turns (TurnsSeen), run as their next turn starts in a projection; the players' next turn's hand draw (ModifyHandDraw, AfterModifyingHandDraw) runs in no simulation (tracker turn timer)",
        ["PhylacteryUnbound"] = "covered: read from its code (ReadModel): AfterSideTurnStart summons Osty for its owner as each of their turns starts (a projection's next turn runs it)",
        ["PollinousCore"] = "covered: read from its code (ReadModel, decision #484): BeforeHandDraw counts its owner's turns, run as their next turn starts in a projection; the players' next turn's hand draw (ModifyHandDraw, AfterModifyingHandDraw) runs in no simulation (tracker turn timer)",
        ["PowerCell"] = "ignore: read from its code (ReadModel): BeforeSideTurnStart puts 0-cost cards from its owner's draw pile into their hand on their turn 1 only (TurnNumber <= 1)",
        ["PrismaticGem"] = "ignore: ModifyMaxEnergy raises its owner's max energy, read only by the energy reset as their turn starts",
        ["PumpkinCandle"] = "ignore: ModifyMaxEnergy raises its owner's max energy while it has charges (KindleCount), read only by the energy reset as their turn starts",
        ["RadiantPearl"] = "ignore: read from its code (ReadModel): BeforeHandDraw makes Luminesces into its owner's hand on their turn 1 only (TurnNumber == 1)",
        ["RedMask"] = "ignore: read from its code (ReadModel): BeforeSideTurnStart puts Weak on every hittable enemy on its owner's turn 1 only (TurnNumber <= 1)",
        ["ReptileTrinket"] = "covered: read from its code (ReadModel, decision #313): AfterPotionUsed gives its owner Strength this turn (Reptile Trinket's power) for each potion they drink in a fight (potion tab)",
        ["RingOfTheDrake"] = "ignore: ModifyHandDraw adds its Cards to its owner's hand draw up to its Turns: the hand's draw, which a projection leaves out",
        ["RingOfTheSnake"] = "ignore: ModifyHandDraw adds its Cards to its owner's hand draw on turn 1 only",
        ["RoyalPoison"] = "ignore: read from its code (ReadModel): AfterPlayerTurnStart damages its owner on their turn 1 only (TurnNumber <= 1)",
        ["RuinedHelmet"] = "covered: read from its code (ReadModel, decision #324): TryModifyPowerAmountReceived doubles the first Strength its owner gains in a fight (more than 0, UsedThisCombat unset), in Hook.ModifyPowerAmountReceived's pass as a power lands (SimEngine.AmountReceived); AfterModifyingPowerAmountReceived spends it",
        ["RunicCapacitor"] = "ignore: read from its code (ReadModel): AfterSideTurnStart adds orb slots for its owner on their turn 1 only (TurnNumber <= 1)",
        ["RunicPyramid"] = "covered: read from its code (ReadModel, decision #707): ShouldFlush says no for its owner's hand as their turn ends, so SimEngine.FlushHands keeps the whole of it (a draw at AfterSideTurnEnd finds it full, and no card of it joins the discard pile)",
        ["Sai"] = "covered: read from its code (ReadModel): AfterSideTurnStart block for its owner as each of their turns starts (a projection's next turn runs it)",
        ["SealOfGold"] = "covered: read from its code (ReadModel): AfterSideTurnStart trades its owner's gold for energy as each of their turns starts; its body isn't read (their gold), so a projection that reaches it is unknown",
        ["SneckoEye"] = "ignore: ModifyHandDraw adds its Cards to its owner's hand draw, which a projection leaves out",
        ["Sozu"] = "ignore: ModifyMaxEnergy raises its owner's max energy, read only by the energy reset as their turn starts",
        ["SpikedGauntlets"] = "covered: read from its code (ReadModel): TryModifyEnergyCostInCombat makes its owner's Powers cost 1 more wherever a simulation reads a hand card's cost (SimEngine.HandCost, decision #334); ModifyMaxEnergy raises their max energy, read only by the energy reset as their turn starts",
        ["SymbioticVirus"] = "ignore: read from its code (ReadModel): AfterSideTurnStart channels Dark for its owner on their turn 1 only (TurnNumber <= 1)",
        ["ThrowingAxe"] = "covered: read from its code (ReadModel): its ModifyCardPlayCount plays its owner's first card of a fight twice (Hook.ModifyCardPlayCount), AfterModifyingCardPlayCount marks it used (double-play tab)",
        ["ToastyMittens"] = "covered: read from its code (ReadModel, decision #866): AfterPlayerTurnStart, as each of its owner's turns starts, has them pick a card of their hand to exhaust, which a projection goes past (the hand, which it leaves out), then gives them its Strength",
        ["Toolbox"] = "ignore: read from its code (ReadModel): BeforeHandDraw offers its owner a Colorless card for their hand on their turn 1 only (TurnNumber == 1)",
        ["TormentousCollar"] = "ignore: read from its code (ReadModel): BeforeSideTurnStart puts Weak on every hittable enemy on its owner's turn 1 of an elite fight only (TurnNumber <= 1); its test of the run's room is a board test fixed for the fight (decision #877), so a projection's next turn (the second at the earliest) follows it and it does nothing there",
        ["TwistedFunnel"] = "ignore: read from its code (ReadModel): BeforeSideTurnStart poisons every hittable enemy on its owner's turn 1 only (TurnNumber > 1 returns)",
        ["VenerableTeaSet"] = "ignore: read from its code (ReadModel): AfterEnergyReset gives energy at the first energy reset of the fight after a rest (GainEnergyInNextCombat), its owner's turn 1",
        ["VeryHotCocoa"] = "ignore: read from its code (ReadModel): AfterSideTurnStart gives its owner energy on their turn 1 only (TurnNumber <= 1)",
        ["VexingPuzzlebox"] = "ignore: read from its code (ReadModel): AfterPlayerTurnStart makes a random card, free this turn, into its owner's hand on their turn 1 only (TurnNumber == 1)",

        // ======== powers
        ["AdaptablePower"] = "covered: read from its code (ReadModel, decision #563): AfterDeath sets its own isReviving and, read where it calls it, TestSubject.TriggerDeadState's SetMoveImmediate(DeadState, forced): the Test Subject's next move its Respawn (heal and buff, no attack: dead before acting; its code built on its count of respawns, decision #607: max HP set and healed, Painful Stabs or Nemesis, Adaptable taken off on the second, DoRevive's isReviving cleared); ShouldCreatureBeRemovedFromCombatAfterDeath keeps it in the fight dead (SimEnemy.KeptDead), ShouldPowerBeRemovedAfterOwnerDeath keeps this power on it, and its ShouldStopCombatFromEnding, asked of a kept dead enemy (SimEngine.FightEnding) and read of the dead on the board (SimState.HeldOpenByTheDead), keeps the fight going, so the rest of a play that kills it runs; ShouldAllowHitting keeps it out of hits while it revives; TriggerDeadState's run count (TestSubjectKills) is reviewed as outside the fight (decision #429)",
        ["AfterimagePower"] = "covered: read from its code (ReadModel, decision #195): BeforeCardPlayed binds its amount to the play, AfterCardPlayed blocks it (proc block)",
        ["ArsenalPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardGeneratedForCombat Strength per created card (proc tab)",
        ["AsleepPower"] = "covered: read from its code (ReadModel, decision #307): AfterDamageReceived, HP through block wakes it: its Plating goes, a stun with Lagavulin Matriarch's WakeUpMove and SLASH_MOVE after it, the power goes; BeforeSideTurnEndVeryEarly takes its Plating on its last stack, AfterSideTurnEnd a stack (its WakeUpMove there only sets what the game shows). Its tab compares the enemy's next move with and without the play; AfterRemoved only stops its sound",
        ["AutomationPower"] = "covered: read from its code (ReadModel, decision #195), each copy on its own (decision #196): AfterCardDrawn energy every N draws (proc tab, tracker; the simulation's draws)",
        ["BarricadePower"] = "covered: read from its code (ReadModel, decision #285): ShouldClearBlock keeps its owner's block as its side's turn starts (SimEngine.KeepsBlock); AfterApplied only sets the applier's name its tooltip shows",
        ["BattlewornDummyTimeLimitPower"] = "covered: read from its code (ReadModel, decision #623): AfterSideTurnEnd, its owner taking part, a Decrement while above 1, else CreatureCmd.Escape of its owner (EscapeStep: it leaves the fight with its powers); its encounter's RanOutOfTime only the event reads, after the fight (HookReader.ShownOnly)",
        ["BeaconOfHopePower"] = "covered: read from its code (ReadModel, decision #559): AfterBlockGained gives every other living player half of each block its owner gains on the players' side (a whole 1 or more), each through their own block gain (CreatureCmd.GainBlock: their AfterBlockGained hooks run, Juggernaut's among them), held by its HasAlreadyBeenGivenBlock while it gives so two Beacons pass block on once; every block gain runs it (cards', procs', orbs', end-of-turn Plating and Orichalcum)",
        ["BlackHolePower"] = "covered: read from its code (ReadModel, decision #250): AfterCardPlayed damages every hittable enemy its amount (unpowered) on the last play of its owner's card that spent stars (cardPlay.Resources.StarsSpent, IsLastInSeries), AfterStarsGained on each stars gain of its owner's (proc damage, second pass)",
        ["BlockNextTurnPower"] = "covered: read from its code (ReadModel, decision #567): AfterBlockCleared gains its owner its amount in block (unpowered) as their next turn starts and removes itself, run in the Intent Forecast's next turn; Dodge and Roll's amount is its gain's result, Glitterstream's its value through the block math",
        ["BlurPower"] = "covered: read from its code (ReadModel, decision #706): ShouldClearBlock keeps its owner's block as their side's turn starts (SimEngine.KeepsBlock: a projection's next turn), AfterPreventingBlockClear flashes, told to it as the preventer; AfterSideTurnStart decrements it then",
        ["BorrowedTimePower"] = "covered: read from its code (ReadModel): TryModifyEnergyCostInCombat adds its amount to its owner's card costs wherever a simulation reads a hand card's cost (SimEngine.HandCost, decision #334); AfterSideTurnEnd removes itself",
        ["BufferPower"] = "covered: read from its code (ReadModel, decision #230): ModifyHpLostAfterOstyLate stops HP its owner would lose (each branch's own Brightest Flame case), AfterModifyingHpLostAfterOsty takes a stack; its GetScaledAmountForMultiplayer never runs (ShouldScaleInMultiplayer is false)",
        ["BurrowedPower"] = "covered: read from its code (ReadModel, decision #285): AfterBlockBroken on its owner's block, its owner a Tunneler: Tunneler.GetStunned read where it's called (its IsStunned, which nothing a simulation reaches reads), CreatureCmd.Stun of its owner, PowerCmd.Remove of itself; ShouldClearBlock keeps its owner's block as its side's turn starts; AfterRemoved's block loss acts on a block already broken",
        ["BurstPower"] = "covered: read from its code (ReadModel, decision #195): ModifyCardPlayCount replays your Skills, AfterModifyingCardPlayCount a stack used (the double-play tab from the game's hook; decided as each card play starts: decision #192); AfterSideTurnEnd removes itself",
        ["CacophonyPower"] = "covered: read from its code (ReadModel, decision #195), each copy on its own (decision #196): AfterCardDrawn damages a random enemy every N draws (proc damage, tracker); a draw a projection leaves out is followed where it can't bring Cards to 0 (decision #874)",
        ["CalamityPower"] = "covered: read from its code (ReadModel, decision #268): BeforeCardPlayed binds its owner's Attack, AfterCardPlayed makes its amount of random Attacks of its owner's character into their hand (MakeRandomInHandStep: each a card made, its class the roll's, its pool read from its code, decision #686; proc tab)",
        ["ChainsOfBindingPower"] = "covered: read from its code (ReadModel, decision #891): AfterCardDrawn puts Bound on each card its owner draws on their turn while the fight's log has fewer cards of theirs given Bound this turn than its amount (AfflictDrawnCardStep, CardAfflictedEntry: HistoryKind.CardAfflicted), unless the card has an affliction; BeforeCardPlayed keeps that a Bound card of theirs was played (auto-plays too, not a dupe), and ShouldPlay then refuses their other Bound cards' auto-plays (a Sly card discarded goes to the discard pile unplayed); BeforeSideTurnEnd forgets it and clears their Bound as their turn ends (decision #630)",
        ["ChildOfTheStarsPower"] = "covered: read from its code (ReadModel, decision #195): AfterStarsSpent block per star spent (proc block)",
        ["ColossusPower"] = "covered: read from its code (ReadModel, decision #195): ModifyDamageMultiplicative halves powered attacks on it from a Vulnerable dealer; AfterSideTurnEnd ticks down as the enemies' turn ends (decision #302: the enemies' side's turn end, run after their turn)",
        ["ConcoctPower"] = "covered: read from its code (ReadModel, decision #195): AfterDamageGiven poison on attack hits through block (proc tab); AfterSideTurnEnd goes as the other side's turn ends",
        ["ConfusedPower"] = "covered: read from its code (ReadModel, decision #719): AfterCardDrawn sets each card its owner draws whose canonical cost isn't below 0 to its NextEnergyCost roll for the fight (Rng.CombatEnergyCosts.NextInt(4), 0 to 3: RollDrawnCostStep), a branch per cost where a drawn card's cost is read this turn (Simpleton's and Mummified Hand's picks, Scrape's test: SimEngine.RollDrawnCost, decision #525); a card an early draw hook played (Hellraiser's) isn't read; costs in hand at the board read live",
        ["ConquerorPower"] = "covered: read from its code (ReadModel, decision #247): ModifyDamageMultiplicative doubles a Sovereign Blade's powered attack on its owner, its tab where that term changes the play's damage (the aim marker where another target has none); AfterSideTurnEnd ticks down",
        ["ConstrictPower"] = "covered: read from its code (ReadModel, decision #195): AfterSideTurnEnd deals its amount to its owner, blockable, dealt by its owner; AfterDeath of its applier removes it",
        ["ConsumingShadowPower"] = "covered: read from its code (ReadModel, decision #291): AfterSideTurnEnd evokes its owner's last orb its amount of times while they have orbs (OrbCmd.EvokeLast)",
        ["CorrosiveWavePower"] = "covered: read from its code (ReadModel, decision #195): AfterCardDrawn poisons all enemies per draw (proc tab)",
        ["CorruptionPower"] = "covered: read from its code (ReadModel, decision #383): ModifyCardPlayResultLocation sends its owner's played Skills to the exhaust pile (decided once before a card play's plays: decision #192; its own exhaust then sets off what reacts to exhausts), AfterModifyingCardPlayResultLocation flashes (no tab: it has no row); TryModifyEnergyCostInCombatLate makes its owner's Skills cost 0 wherever a simulation reads a hand card's cost (SimEngine.HandCost's Late pass, decision #334); a card auto-played from a pile goes where its play's result location sends it (decision #385)",
        ["CoveredPower"] = "covered: read from its code (ReadModel, decision #451): a copy per application with its applier; ModifyDamageMultiplicative zeroes powered attacks on the covered player; AfterApplied applies Intercept to its applier where they have none and adds its owner to that Intercept's list of the creatures it covers (InterceptPower.AddCoveredCreature, its own Contains test: PowerListStep); AfterDeath of its applier (a player's death told: SimEngine.PlayerDeaths, decision #454) and AfterSideTurnEnd on the enemies' side remove it; AfterRemoved (decision #454: RemoveCoveredCreature on its applier's Intercept unless another copy on its old owner has the same applier, HookFact.CopyWithApplier told the removed copy's applier; that Intercept removed once its IsCovering is false, HookFact.ListCount, a RemovePowerStep on its applier)",
        ["CrabRagePower"] = "covered: read from its code (ReadModel, decision #195): AfterDeath of an ally gives Strength and block, then goes (a crossed tab on a play that kills another enemy, read from what its AfterDeath waits on)",
        ["CurlUpPower"] = "covered: read from its code (ReadModel, decision #274): AfterDamageReceived keeps the card of a powered hit on its owner (the card play it comes from), AfterCardPlayed of that card play gives its block and sets Louse Progenitor's Curled; crossed tab",
        ["DampenPower"] = "covered: hand-written (decision #328): AfterDeath of its last caster removes it (its casters read by creature from its own data), and its AfterRemoved upgrades again the cards its AfterApplied downgraded (CardCmd.Upgrade): followed as an upgrade of some cards of your piles, unknown only where something later reads one an upgrade could change, and where the card being played is one of them (decision #723); AfterApplied's downgrade, in the enemies' turn, changes only cards nothing after it in a simulation plays",
        ["DanseMacabrePower"] = "covered: read from its code (ReadModel, decision #195): BeforeCardPlayed block on costly cards (proc block)",
        ["DarkEmbracePower"] = "covered: read from its code (ReadModel, decision #195): AfterCardExhausted draws its amount for its owner's exhaust, an Ethereal one at the turn's end counted instead (etherealCount); AfterSideTurnEnd draws amount × that count",
        ["DebilitatePower"] = "covered: read from its code (ReadModel, decision #195): AfterSideTurnEnd ticks down as a player owner's turn ends; its Vulnerable and Weak multipliers are read by those models",
        ["DemisePower"] = "covered: read from its code (ReadModel, decision #195): AfterSideTurnEnd deals its amount to its owner, unblockable, no dealer",
        ["DevourLifePower"] = "covered: read from its code (ReadModel, round nineteen): AfterCardPlayed summons its amount for the Soul's player (OstyCmd.Summon: SummonStep, SimEngine.Summon) when its owner plays a Soul (summon tab)",
        ["DieForYouPower"] = "covered: read from its code (ReadModel, decision #265): ModifyUnblockedDamageTarget gives its Osty (a pet with his own powers) the powered attacks on his player that get past their block while he lives; ShouldAllowHitting lets no dead creature receive powers; ShouldCreatureBeRemovedFromCombatAfterDeath and ShouldPowerBeRemovedAfterOwnerDeath keep a dead Osty in the fight with it",
        ["DisintegrationPower"] = "covered: read from its code (ReadModel, decision #195): AfterSideTurnEndLate deals its amount to its owner, blockable, dealt by its owner",
        ["DoomPower"] = "covered: read from its code (ReadModel, decision #310): BeforeSideTurnEnd (the enemies' side) and AfterSideTurnEnd (the players') kill each creature of the side ending whose Doom is at least its HP (DoomKill of GetDoomedCreatures, KillEachStep), then tell AfterDiedToDoom (a pet it takes killed as CreatureCmd.Kill takes a pet: decision #621); its IsOwnerDoomed read for End of Days' kill",
        ["DoubleDamagePower"] = "covered: read from its code (ReadModel, decision #195): ModifyDamageMultiplicative, AfterSideTurnEnd's Decrement",
        ["DuplicationPower"] = "covered: read from its code (ReadModel, decision #195): ModifyCardPlayCount replays any card of yours, AfterModifyingCardPlayCount a stack used (the double-play tab from the game's hook; decision #192); AfterSideTurnEnd removes itself",
        ["EchoFormPower"] = "covered: read from its code (ReadModel, decision #195): double plays (Hook.ModifyCardPlayCount: the double-play tab from the game's hook; in the simulator its code decides each card play's count as it starts, on the fight's log: decision #192); its AfterApplied and AfterCardPlayed only show",
        ["EnragePower"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed Strength on any Skill (simulator intents; a crossed tab, read from its code: a play anyone makes helps its owner)",
        ["EnvenomPower"] = "covered: read from its code (ReadModel, decision #195): AfterDamageGiven poisons the target of its owner's powered hits that get HP through",
        ["EscapeArtistPower"] = "covered: read from its code (ReadModel, decision #214): AfterSideTurnEnd goes down by one while above 1 as its owner's side's turn ends (StartPulsing only shows)",
        ["FeelNoPainPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardExhausted block (proc block; simulator for Ethereal exhausts)",
        ["FeralPower"] = "covered: read from its code (ReadModel, decision #455): ModifyCardPlayResultLocation returns its owner's Attacks played for 0 energy (resources.EnergyValue, the play's) and not a replay's copy (card.IsDupe) to their hand while its data's zeroCostAttacksPlayed is under its amount, decided once before a card play's plays, counted and flashed by AfterModifyingCardPlayResultLocation; AfterApplied counts the 0-energy Attacks started this turn from the fight's log; AfterSideTurnStart starts the count again (proc tab; decision #192)",
        ["FlameBarrierPower"] = "covered: read from its code (ReadModel, decision #241): AfterDamageReceived damages the dealer of a powered attack on its owner (the enemy turn's hits on a player go through the damage on a player); AfterSideTurnEnd removes it as the other side's turn ends, after the enemy turn it hits back in (decision #302: the enemies' side's turn end, run after their turn)",
        ["FlankingPower"] = "covered: read from its code (ReadModel, decision #195): ModifyDamageMultiplicative multiplies powered attacks on its owner by its amount but its applier's, each copy its own (Instanced: its amount and applier); AfterSideTurnEnd removes itself on its owner's turn end",
        ["FlutterPower"] = "covered: read from its code (ReadModel, decision #251): ModifyDamageMultiplicative takes powered attacks on its owner to its DamageDecrease in percent; AfterDamageReceived goes down by one on each powered hit through its block, and at 0 stuns its owner, its next move the one after its last (StunStep.NextFollowsLast, decision #930; its IsHovering store beside the stun waits for a later turn); its tab is the stun outcome rule",
        ["FocusPower"] = "covered: read from its code (ReadModel, decision #214): ModifyOrbValue, max(value + Amount, 0) on its owner's orbs, in every orb value the engine works out (a new orb's, after a Focus change, a store)",
        ["FrailPower"] = "covered: read from its code (ReadModel, decision #195): ModifyBlockMultiplicative; AfterSideTurnEnd ticks down after the enemies' turn (decision #302: the enemies' side's turn end, run after their turn), a debuff new on a player then skipping that tick",
        ["FreeAttackPower"] = "covered: read from its code (ReadModel, decision #380): BeforeCardPlayed takes a charge (PowerCmd.Decrement) for each play of its owner's Attacks, their pile tested as there (the play pile as a play begins); TryModifyEnergyCostInCombatLate makes its owner's Attacks in hand or being played cost 0 wherever a simulation reads a hand card's cost (SimEngine.HandCost); free: tab with the energy saved, crossed when wasted (Procs/FreeCards)",
        ["FreePowerPower"] = "covered: read from its code (ReadModel, decision #380): BeforeCardPlayed takes a charge (PowerCmd.Decrement) for each play of its owner's Powers, their pile tested as there (the play pile as a play begins); TryModifyEnergyCostInCombatLate makes its owner's Powers in hand or being played cost 0 wherever a simulation reads a hand card's cost (SimEngine.HandCost); free: tab with the energy saved, crossed when wasted (Procs/FreeCards)",
        ["FreeSkillPower"] = "covered: read from its code (ReadModel, decision #380): BeforeCardPlayed takes a charge (PowerCmd.Decrement) for each play of its owner's Skills, their pile tested as there (the play pile as a play begins); TryModifyEnergyCostInCombatLate makes its owner's Skills in hand or being played cost 0 wherever a simulation reads a hand card's cost (SimEngine.HandCost); free: tab with the energy saved, crossed when wasted (Procs/FreeCards)",
        ["GalvanicPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed damages the player who played a Galvanized card (crossed proc damage, decision #221); AfterCardEnteredCombat afflicts a Power entering the fight: one made in a simulation is profiled Galvanized as it enters, its tests read from this hook (decision #739: SimAdapter.AsItEntersTheFight)",
        ["GigantificationPower"] = "covered: read from its code (ReadModel, decision #228): BeforeAttack keeps its owner's first powered attack from an Attack card, ModifyDamageMultiplicative triples that attack (or any while none is kept), AfterAttack lets it go and takes a stack (tab on attacks that spend it)",
        ["GravityPower"] = "covered: read from its code (ReadModel, decision #195): BeforeCardPlayed binds its amount to the play, AfterCardPlayed damages all enemies with it (proc damage); AfterSideTurnEnd removes it",
        ["GuardedPower"] = "covered: read from its code (ReadModel, decision #195): ModifyDamageMultiplicative its DamageDecrease on powered attacks on its owner, each copy its own; AfterDeath removes the copy whose applier died (a player's death told: SimEngine.PlayerDeaths, decision #454)",
        ["HailstormPower"] = "covered: read from its code (ReadModel, decision #195): BeforeSideTurnEnd deals its amount to every hittable enemy when its owner has its FrostOrbs Frost orbs; its tab, plain on a play that channels your first Frost, crossed on one that evokes your last, with the chance when a random orb decides it (decisions #239, #159, #244)",
        ["HardenedShellPower"] = "covered: read from its code (ReadModel, decision #278): ModifyHpLostBeforeOstyLate caps the HP its owner loses at its amount less its own data's damageReceivedThisTurn (0 left alone), and a poison tick's preview at its whole amount (timing DamagePreviewTiming.Poison, v0.115.0: decision #761), AfterModifyingHpLostBeforeOsty flashes, AfterDamageReceived adds the HP a hit not fully blocked took, BeforeSideTurnStart clears the count as every side's turn starts (before the enemies' poison ticks); its HpDisplay only shown",
        ["HardToKillPower"] = "covered: read from its code (ReadModel; v0.114.0): ModifyHpLostBeforeOstyLate caps the HP a hit takes past block at its amount on its owner (0 left alone), a poison tick's preview too (v0.115.0: decision #761); AfterModifyingHpLostBeforeOsty flashes. Before v0.114.0 a ModifyDamageCap, which the game's own damage math covered",
        ["HatchPower"] = "covered: read from its code (ReadModel, decision #195): AfterSideTurnEnd counts down as its owner's side's turn ends, an enemy's after its turn (decision #302: the enemies' side's turn end, run after their turn); hatching is a later turn",
        ["HauntPower"] = "covered: read from its code (ReadModel, decision #214): AfterCardPlayed damages a random hittable enemy by its amount (unblockable, unpowered, no dealer) on each Soul its owner plays (proc damage)",
        ["HeistPower"] = "ignore: BeforeDeath returns stolen gold",
        ["HellraiserPower"] = "covered: read from its code (ReadModel, decision #718): AfterCardDrawnEarly (Hook.AfterCardDrawn's early pass, before any AfterCardDrawn) auto-plays its owner's drawn Strike (the draw profile's Strike tag) from their hand at a random enemy (AutoPlayDrawnStep: SimEngine.AutoPlayDrawn, its play the profile's), counting the auto-plays while every hittable enemy shows infinite HP (SimEnemy.HpShownInfinite) and stopping at 9 a turn, AfterSideTurnEnd resets the count; BeforeAttack's look for the card it plays changes nothing",
        ["HexPower"] = "covered: read from its code (ReadModel, decision #481): AfterApplied afflicts every card of its owner's with none (AfflictCardsStep, decision #478); TryModifyKeywordsInCombat makes its owner's Hexed cards Ethereal, asked again as their turn ends of each hand card Ethereal only through it (SimPlayer.KeywordFading, SimEngine.KeywordAdded); AfterDeath removes it with its caster, so those cards stay in hand (decision #85); AfterRemoved takes Hexed off; AfterCardEnteredCombat afflicts a card entering the fight, which the cards the adapter reads show, and a card made in a simulation is profiled Hexed as it enters, so Ethereal through the pass (decision #739: SimAdapter.AsItEntersTheFight)",
        ["HighVoltagePower"] = "covered: read from its code (ReadModel, decision #195): AfterSideTurnEnd Strength as its owner's side's turn ends, an enemy's after its turn (decision #302: the enemies' side's turn end, run after their turn), for its later attacks",
        ["IllusionPower"] = "covered: read from its code (ReadModel, decision #712): AfterDeath of its owner, not prevented, stores its own isReviving and sets its owner's next move, unforced, to the revive move it makes itself (new MoveState(\"REVIVE_MOVE\", ReviveMove, new HealIntent()), made by the adapter on the board's power: SetMoveStep.Made), so its owner stays in the fight dead (ShouldCreatureBeRemovedFromCombatAfterDeath: SimEnemy.KeptDead) and makes that move as its turn comes: its ReviveMove read from the power's own code (isReviving false, a heal of what it lacks of its max HP: MoveHealAction.ToMax), so it's back at full HP after the enemy turn; ShouldAllowHitting keeps it out of hits while it revives; ShouldPowerBeRemovedOnDeath, asked by the engine of every listener the fight holds as any creature dies (SimEngine.ComesOffAtDeath), keeps every buff and every ITemporaryPower debuff on the dying creature (an Illusion its Strength, a teammate dying beside one their buffs, which go on listening); AfterApplied gives its owner Minion (read into a joining creature's starting powers: SimAdapter.StartingPowers); AfterCombatEnd plays an animation after the fight; the move after its revive (its FollowUpStateId) is read only on the board's own revive move: a projection doesn't follow a death in later turns (TRACKER)",
        ["ImbalancedPower"] = "covered: read from its code (ReadModel, decision #271): AfterDamageGiven on any hit its owner deals that a block takes whole (result.WasFullyBlocked): on Bowlbug Rock it sets its IsOffBalance, which its Headbutt reads to stun itself (its move's MoveStunAction), else CreatureCmd.Stun of its owner; its tab judged on how the turn ends (stunned in every outcome)",
        ["ImitationLearningPower"] = "covered: on a teammate aimed at you, BeforeCardPlayed clones your Power card (once per play series) and AfterCardPlayed auto-plays it for them (plain proc tab on your Power cards)",
        ["InfernoPower"] = "covered: read from its code (ReadModel, decision #195): AfterDamageReceived damages all enemies (unpowered) each time its owner loses HP on their side's turn (proc tab on cards that cost HP; simulator: end-of-turn and in-play HP loss, yours and teammates'). AfterPlayerTurnStart's self-damage runs as the players' next turn starts, past what a simulation covers",
        ["InfestedPower"] = "covered: read from its code (ReadModel, decision #276): AfterDeath adds four Wrigglers, each set up to start stunned before it joins (SpawnStep: the adapter reads each with every HP it can start with, none an earlier one took: 5, 4, 3, 2 values), joining once the hit is over; ShouldStopCombatFromEnding true; its tab judged on how the turn ends (crossed on a play that can kill it)",
        ["IntangiblePower"] = "covered: read from its code (ReadModel, decision #229): ModifyDamageCap caps a damage to its owner at 1 and ModifyHpLostAfterOsty the HP it takes, each flashing when it changes one (AfterModifyingDamageAmount, AfterModifyingHpLostAfterOsty); AfterSideTurnEnd ticks down as the enemies' turn ends. Hits back in the enemy turn (Thorns, Flame Barrier, Reflect) are damage like any other, capped by it there too",
        ["InterceptPower"] = "covered: read from its code (ReadModel, decision #270): ModifyDamageMultiplicative multiplies powered attacks on its owner by the creatures it covers + 1, its own data's coveredCreatures.Count (which CoveredPower.AfterApplied adds to); AfterSideTurnEnd removes it as the enemies' turn ends (decision #302: the enemies' side's turn end, run after their turn); AfterRemoved removes every Covered on its owner's side its owner applied (decision #454: RemoveAppliedStep)",
        ["IterationPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardDrawn draws its amount on the first Status drawn this turn: the fight's log, in its place among the listeners; the simulator draws them from your draw pile, in order (decision #90)",
        ["JuggernautPower"] = "covered: read from its code (ReadModel, decision #559): AfterBlockGained on its owner's gain of more than 0 damages a random hittable enemy by its Amount (CreatureCmd.Damage, Unpowered, its owner dealing: through the damage pipeline), a branch per enemy; its damage tab from its flash",
        ["JugglingPower"] = "covered: read from its code (ReadModel, decision #268): BeforeCardPlayed counts its owner's Attacks this turn and keeps the third (its data's cardToClone: the play bound), AfterCardPlayed copies it into their hand its amount of times (beta; main's BeforeCardPlayed copies it as it's played, read from main's code); AfterApplied counts the Attacks started this turn (the fight's log), AfterSideTurnEnd starts the count over (proc tab)",
        ["KnockdownPower"] = "covered: read from its code (ReadModel, decision #195): ModifyDamageMultiplicative multiplies powered attacks on its owner by its amount but its applier's, each copy its own; AfterSideTurnEnd removes itself on its owner's turn end",
        ["MagicBombPower"] = "covered: read from its code (ReadModel, decision #279): AfterSideTurnEnd, while its owner takes part and its applier lives: Flash(), its amount to its owner (unpowered, dealt by its owner), then PowerCmd.Remove; AfterDeath of its applier (not prevented) removes it; each application its own copy (Instanced)",
        ["MasterPlannerPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed makes Skills Sly (CardCmd.ApplyKeyword on the card played, decision #218; proc tab)",
        ["MayhemPower"] = "covered: read from its code (ReadModel, decision #466): AfterAutoPrePlayPhaseEntered, its owner's auto-pre-play phase as their next turn starts (run in a projection: SimEngine.YourTurnStart), auto-plays its amount of cards from the top of its owner's draw pile; a projection leaves that turn's hand draw out, so what's on top then is unknown there (SimEngine.AutoPlayTop), as it was",
        ["MonarchsGazePower"] = "covered: read from its code (ReadModel, decision #239): AfterDamageGiven puts MonarchsGazeStrengthDownPower (a temporary Strength loss: its IsPositive is false) on whatever its owner's powered attack hits; trigger tab",
        ["MonologuePower"] = "covered: read from its code (ReadModel, decision #195), each copy on its own (decision #196): AfterCardPlayed Strength per card (proc tab)",
        ["NecroMasteryPower"] = "covered: read from its code (ReadModel, decision #425): AfterCurrentHpChanged damages every hittable enemy by its amount times the HP its owner's Osty lost (a hit he takes for you, Thorns on his attack, his death: every HP change told, decision #424)",
        ["NemesisPower"] = "covered: read from its code (ReadModel, decision #307: PowerCmd.Remove of its owner's Intangible instance): AfterSideTurnEnd, every other turn of its own Intangible, else its Intangible removed",
        ["NoBlockPower"] = "covered: read from its code (ReadModel, decision #195): ModifyBlockMultiplicative makes its owner's block from a card that isn't Unpowered 0 (props.HasFlag, HookFact.PropsHave); its AfterSideTurnEnd ticks down as the enemies' turn ends (decision #302: the enemies' side's turn end, run after their turn)",
        ["NoDrawPower"] = "covered: read from its code (ReadModel, decision #702): ShouldDraw stops its owner's draws but the hand draw and flashes (SimEngine.DrawStopper; its tag from the play's log, a trigger tab read from its code: decision #710, HookReader.TabOf), AfterSideTurnEnd removes it once its owner takes part, in listener order (a Dark Embrace put on before it is stopped as the turn ends, one after it isn't)",
        ["NoEnergyGainPower"] = "covered: read from its code (ReadModel, decision #903): AfterSideTurnEnd removes it; ModifyEnergyGain, which stops its owner's energy gains (AfterModifyingEnergyGain flashes), is reviewed (HookReader.ReviewedHooks): nothing in the game applies it (only the model list names it, on both branches)",
        ["NostalgiaPower"] = "covered: read from its code (ReadModel, decision #290): ModifyCardPlayResultLocation puts its owner's Attack or Skill bound for the discard pile on top of their draw pile while fewer than its amount of their Attacks and Skills started this turn (the fight's log asked for each type, summed), decided once before a card play's plays; its return changing the location is its proc tab; AfterModifyingCardPlayResultLocation flashes",
        ["OblivionPower"] = "covered: read from its code (ReadModel, decision #195): each card its applier plays applies Doom to it, as its applier (proc tab)",
        ["OneTwoPunchPower"] = "covered: read from its code (ReadModel, decision #195): ModifyCardPlayCount replays your Attacks, AfterModifyingCardPlayCount a stack used (the double-play tab from the game's hook; decision #192); AfterSideTurnEnd removes itself",
        ["OrbitPower"] = "covered: read from its code (ReadModel, decision #195), each copy on its own (decision #196): AfterEnergySpent energy every N spent (proc tab, tracker)",
        ["PagestormPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardDrawn draws its amount on each Ethereal card drawn, in its place among the listeners; the simulator draws them from your draw pile, in order (decision #90)",
        ["PainfulStabsPower"] = "covered: read from its code (ReadModel, decision #903), on main: ShouldCreatureBeRemovedFromCombatAfterDeath keeps its owner in the fight as it dies, ShouldPowerBeRemovedAfterOwnerDeath keeps the power on it. AfterAttack (both branches) makes Wounds into the discard pile of each player its attack hit, by no one: your next turns' cards, as a move's are (HookReader.ReviewedHooks)",
        ["PaleBlueDotPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed applies Draw Cards Next Turn after 5 cards this turn (the fight's log; proc tab, tracker); AfterSideTurnEnd lets it act again",
        ["PanachePower"] = "covered: read from its code (ReadModel, decision #195), each copy on its own (decision #196): AfterCardPlayed damages all enemies every 5 cards (proc damage, tracker)",
        ["PaperCutsPower"] = "covered: read from its code (ReadModel, decision #327): AfterDamageGiven takes its amount of max HP from a player its owner's powered attack got through to (CreatureCmd.LoseMaxHp: LoseMaxHpStep, SimEngine.LoseMaxHp): HP above the new max lost first as a damage, then the max set",
        ["PersonalHivePower"] = "covered: read from its code (ReadModel, decision #257): AfterDamageReceived makes its amount of Dazed into the draw pile of a powered hit's dealer (Osty's player for his), no creator (no created-card hook hears them); crossed proc tab with the count (decision #161)",
        ["PillarOfCreationPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardGeneratedForCombat block per created card (proc block)",
        ["PlatingPower"] = "covered: read from its code (ReadModel, decision #289): BeforeSideTurnEndEarly block for its owner as their side's turn ends; AfterApplied sets an enemy's Decrement to the players' count; AfterSideTurnStart takes that many off an enemy's as the enemies' turn starts past the first round (a player's, as their next turn starts, past the turns a simulation covers); BeforeSideTurnStart's block waits on the players' side's turn starting",
        ["PlowPower"] = "covered: read from its code (ReadModel, decision #275): AfterDamageReceived, HP through that leaves its owner at or below its amount: every Temporary Strength and its Strength removed, Ceremonial Beast's SetStunned (its Ritual on Dread; its flags only show) and a stun with its own stunned move, its next move BeastCryState's (decision #930), else a stun; the power goes; its tab judged on how the turn ends",
        ["PossessSpeedPower"] = "covered: hand-written (decision #326): AfterPowerAmountChanged counts the Dexterity its owner takes from each player (its own data's stolenDexterity, read by creature into its holder's fields), AfterDeath of its owner gives each player it back (PowerCmd.Apply, no applier), mid-play included",
        ["PossessStrengthPower"] = "covered: hand-written (decision #326): AfterPowerAmountChanged counts the Strength its owner takes from each player (its own data's stolenStrength, read by creature into its holder's fields), AfterDeath of its owner gives each player it back (PowerCmd.Apply, no applier): a kill during a play gives the Strength back for its later hits",
        ["RagePower"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed block on attacks (proc block)",
        ["RavenousPower"] = "covered: read from its code (ReadModel, decision #251): AfterDeath of another creature on its side while it lives stuns it and gives it its amount of Strength (its IsRavenous store beside the stun waits for a later turn); crossed kill tab, a poison death at the start of the enemies' turn included",
        ["ReaperFormPower"] = "covered: read from its code (ReadModel, decision #195): AfterDamageGiven Doom on its target by what each powered hit of its owner (or its pet) dealt, block included (proc tab; Doom kills after the enemy turn)",
        ["ReattachPower"] = "covered: read from its code (ReadModel, decision #431): AfterDeath, killed while another segment lives, switches its segment to its dead move (SetMoveImmediate(DeadState), unforced: nothing) and keeps it in the fight dead (ShouldCreatureBeRemovedFromCombatAfterDeath, SimEnemy.KeptDead), where it takes its turn; its DoReattach, read where its Reattach move calls it, heals it by its amount while another segment lives, bringing it back; the last segment's death ends the fight (its fade of every segment is what's shown); ShouldAllowHitting keeps it out of hits while it revives; ShouldOwnerDeathTriggerFatal is true only once every other segment is dead (read into its questions and asked as the asker runs: SimEngine.DeathSetsOffFatal, decision #622)",
        ["ReboundPower"] = "covered: read from its code (ReadModel, decision #286): ModifyCardPlayResultLocation puts its owner's card bound for the discard pile on top of their draw pile (a location with its pile and position set), decided once before a card play's plays; AfterModifyingCardPlayResultLocation uses a stack (PowerCmd.Decrement); AfterSideTurnEnd removes it as its owner's side's turn ends",
        ["ReflectPower"] = "covered: read from its code (ReadModel, decision #241): AfterDamageReceived damages the dealer of a powered attack on its owner for what its block took; AfterSideTurnStart ticks it down as its owner's side's turn starts, past a simulation",
        ["RegenPower"] = "covered: read from its code (ReadModel, decision #195): BeforeSideTurnEndEarly heals its living owner its amount, up to max HP (CreatureCmd.Heal), and goes down by 1",
        ["RetainHandPower"] = "covered: read from its code (ReadModel, decision #707): ShouldFlush says no for its owner's hand as their turn ends (SimEngine.FlushHands keeps the whole of it); AfterSideTurnEnd ticks it down after the flush",
        ["RingingPower"] = "covered: read from its code (ReadModel, decision #478): AfterApplied afflicts every card of its owner's with none with Ringing (a loop over their cards: AfflictCardsStep with no type), ShouldPlay keeps a Ringing card from auto-playing once its owner started a play this turn, AfterSideTurnEnd removes it and AfterRemoved takes Ringing off (ClearAfflictionsStep); AfterCardEnteredCombat afflicts its owner's card entering the fight with none: one made in a simulation is profiled Ringing as it enters (decision #739: SimAdapter.AsItEntersTheFight); your own plays' playability read live",
        ["RitualPower"] = "covered: read from its code (ReadModel, decision #195): AfterApplied marks one an enemy got on its own turn; AfterSideTurnEnd Strength at the end of its owner's side's turn (a player's after your plays, an enemy's after its turn (decision #302: the enemies' side's turn end, run after their turn))",
        ["RupturePower"] = "covered: read from its code (ReadModel, decision #243): AfterDamageReceived gives its owner Strength as it loses HP on its side's turn, at once, or, for HP its card in play costs, added to what BeforeCardPlayed bound to that play and given by AfterCardPlayed; its tab is the HP-loss reaction rule (decision #239)",
        ["SandpitPower"] = "covered: hand-written (decision #321): one copy per player it's aimed at (its Target), each with its own amount; AfterSideTurnStartLate, as the enemies' side's turn starts, decrements each copy, and a copy at 0 goes, its AfterRemoved killing that player and their Osty with force unless its holder or that player is dead already (Incoming Damage's Death Skull, Play Preview, the forecast); a Frantic Escape adds to the copy aimed at its player (decision #322). AfterApplied, AfterPowerAmountChanged, AfterCreatureAddedToCombat, AfterOstyRevived and BeforeSideTurnEnd only move creatures on screen and change the music",
        ["SelfFormingClayPower"] = "covered: read from its code (ReadModel, decision #567): AfterBlockCleared gains its owner its amount in block (unpowered) as their next turn starts and removes itself, run in the Intent Forecast's next turn",
        ["SerpentFormPower"] = "covered: read from its code (ReadModel, decision #268): BeforeCardPlayed binds its amount to its owner's play, AfterCardPlayed deals it (unpowered) to a random hittable enemy (a branch per enemy; proc damage)",
        ["ShadowmeldPower"] = "covered: read from its code (ReadModel, decision #280): ModifyBlockMultiplicative multiplies its owner's block by (decimal)Math.Pow(2.0, Amount); AfterSideTurnEnd removes it as its owner's side's turn ends",
        ["ShriekPower"] = "covered: read from its code (ReadModel, decision #251): AfterDamageReceived stuns its owner when HP through its block leaves it at or below its amount, and goes; its stun names TerrorEel.TerrorState as the next move (StunStep.NextMoveOf, decision #571); its tab is the stun outcome rule, held to the play only where the play itself stuns (decision #570)",
        ["ShrinkPower"] = "covered: read from its code (ReadModel, decision #566): ModifyDamageMultiplicative takes 30% off its owner's powered attacks, live once a play or a potion applies it (Beetle Juice); AfterSideTurnEnd ticks it down, AfterDeath takes it off when its applier dies; AfterApplied and AfterRemoved only resize its owner on screen (Vantom.ScaleTo's tween, kept for the show) and name its applier",
        ["ShroudPower"] = "covered: read from its code (ReadModel, decision #195): AfterPowerAmountChanged block when you apply Doom (proc block)",
        ["SicEmPower"] = "covered: read from its code (ReadModel, round nineteen): AfterDamageGiven summons its amount for the dealer's player (OstyCmd.Summon: SummonStep) when its applier's Osty damages the enemy that has it (summon tab); AfterSideTurnEnd removes it; only your instance is read (SimReaders.Powers: InstancedPerApplier), a teammate's Osty's hits aren't simulated",
        ["SkittishPower"] = "covered: read from its code (ReadModel, decision #421): AfterAttack, once a turn (its HasGainedBlockThisTurn), gives its block when a card's attack's first result on its owner took HP past block (the attack's results: SimState.AttackResults); AfterSideTurnEnd clears its turn's use as the other side's turn ends; crossed tab",
        ["SleightOfFleshPower"] = "covered: read from its code (ReadModel, decision #195): AfterPowerAmountChanged damages enemies you debuff (proc damage)",
        ["SlipperyPower"] = "covered: read from its code (ReadModel, decision #239): ModifyHpLostAfterOsty lets 1 HP of each damage through, AfterDamageReceived spends a charge; its crossed tab is its reaction to its own HP loss, judged on the turn's outcomes (a warning where ending the turn now sets it off in none)",
        ["SlothPower"] = "covered: read from its code (ReadModel, decision #475): BeforeCardPlayed counts its owner's cards played this turn, ShouldPlay keeps an auto-play past its amount from playing (SimEngine.ShouldPlay), BeforeSideTurnStart starts the count over (the player's own plays read live)",
        ["SlowPower"] = "covered: read from its code (ReadModel, decision #229): AfterCardPlayed counts the cards played (its SlowAmount), ModifyDamageMultiplicative raises powered attacks on its owner by a tenth each, flashing as it does (AfterModifyingDamageAmount: proc tab); AfterSideTurnStart resets it as its owner's turn starts",
        ["SlumberPower"] = "covered: read from its code (ReadModel, decision #307): AfterDamageReceived takes a stack per hit through block and on the last stuns it with Slumbering Beetle's WakeUpMove (its Plating goes as it acts) and ROLL_OUT_MOVE after it; AfterSideTurnEnd a stack, the last one's WakeUpMove taking its Plating. Its tab compares the enemy's next move with and without the play",
        ["SmoggyPower"] = "covered: read from its code (ReadModel, decision #475): AfterCardPlayed afflicts its owner's Skills with none with Smog on each Skill they play (a loop over their cards: AfflictCardsStep; crossed proc tab), ShouldPlay keeps a Smog card from auto-playing, AfterSideTurnEnd takes Smog off (ClearAfflictionsStep); AfterCardEnteredCombat afflicts its owner's Skill entering the fight once they played a Skill this turn, a question to the fight's log the entering reading doesn't follow: a Skill of theirs made in a simulation is unread for a pick of it (decision #739: SimDrawCard.Unread)",
        ["SmokestackPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardGeneratedForCombat damages all enemies per status you create, by the made card's type (a Sadness is a Status) (proc damage)",
        ["SneakyPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed gives its owner block on another's Attack (its owner a player: a teammate's block on your Attack, a plain tab, decision #198)",
        ["SoulboundPower"] = "covered: read from its code (ReadModel, decision #903): AfterCardGeneratedForCombat makes its amount of Souls into its owner's draw pile at random spots, by its owner, when the player who applied it makes a Soul (not while it makes its own); each is a card its owner made (their Pillar of Creation)",
        ["SpeedsterPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardDrawn damages all enemies per draw (proc damage; the simulation's draws)",
        ["SpiritOfAshPower"] = "covered: read from its code (ReadModel, decision #195): BeforeCardPlayed block on Ethereal cards (proc block)",
        ["StampedePower"] = "covered: read from its code (ReadModel, decision #756): AfterAutoPostPlayPhaseEntered, in its owner's auto-play phase as their turn ends, plays a random Attack of their hand that isn't Unplayable (CardCmd.AutoPlay of Rng.NextItem: AutoPlayFromHandStep, SimEngine.AutoPlayFromHand: a branch per Attack and per target) while its counter is below its amount, read each round (RepeatStep.BoundEachRound); in the order the powers sit on their owner, before I Am Invincible and the cards in their piles; the forecast check skips a turn where a pick changed your hand before the last auto-play (decision #589). A teammate's: from their hand where the check follows it, each card their hand could hold in what's shown (decision #892: SimEngine.AutoPlayUnseen)",
        ["SteamEruptionPower"] = "covered: read from its code (ReadModel, decision #276): AfterDeath calls its Waterfall Giant's TriggerAboutToBlowState: its HP set to 999999999 (a revive: it stays in the fight with only this power) and its next move forced to About to Blow (read from the monster: no attack); ShouldStopCombatFromEnding, ShouldCreatureBeRemovedFromCombatAfterDeath and ShouldPowerBeRemovedAfterOwnerDeath read; its tab judged on how the turn ends (crossed on a play that can kill it)",
        ["StockPower"] = "covered: read from its code (ReadModel, decision #276): AfterDeath while stock is left adds the next Axebot, set up before it joins with one stock less (its HP and its Stock from that, read by the adapter: SpawnStep; the amount it was read with asked as the death runs, another one unknown: decision #315), whose first move (Boot Up) attacks no one; ShouldStopCombatFromEnding true (Thorns killing the last Axebot during its attack leaves its move going on); its tab judged on how the turn ends (crossed on a play that can kill it)",
        ["StormPower"] = "covered: read from its code (ReadModel, decision #195): BeforeCardPlayed binds its amount to a Power played, AfterCardPlayed channels that much Lightning",
        ["StranglePower"] = "covered: read from its code (ReadModel, decision #195): BeforeCardPlayed binds its amount to a card its applier (a player) plays; AfterCardPlayed deals it to its owner (unblockable, no dealer)",
        ["StratagemPower"] = "covered: read from its code (ReadModel, decision #488): AfterShuffle on its owner's shuffle flashes and puts its Amount of cards they pick from their draw pile into their hand (CardSelectCmd.FromCombatPile, then CardPileCmd.Add to the hand: a branch per way of picking, a full hand sending the rest to the discard pile); its tab a plain trigger on a play that shuffles",
        ["SubroutinePower"] = "covered: read from its code (ReadModel, decision #195): BeforeCardPlayed binds its amount to a Power played, AfterCardPlayed gives that much energy, one at a time (proc tab)",
        ["SuckPower"] = "covered: read from its code (ReadModel, decision #422): AfterAttack of its owner's own powered attack, Strength of its amount times the count of the attack's hits (SimState.AttackResults by hit) with a result not on a pet that took HP past block (v0.115.0: a pet's result no longer stands in for its owner's) (simulator: the intent projection's later attacks; the forecast audit leaves its Strength out of the move's own powers)",
        ["SurprisePower"] = "covered: read from its code (ReadModel, decision #458): AfterDeath, unless held back and on its owner, adds a Sneaky Gremlin and a Fat Gremlin (SpawnStep: the creatures the adapter reads from this code, SimAdapter.SpawnsOf: each CreatureCmd.Add, its monster's HP range and starting powers, and the Heist it gives its Fat Gremlin for each Thievery, decision #346; the loop setting those up and the encounter's reward note no step), its crossed kill tab (HookOutcome.KillsIt); ShouldStopCombatFromEnding true",
        ["SurroundedPower"] = "covered: read from its code (ReadModel, decision #474): BeforeCardPlayed turns you to face a back-attacking target (cardPlay.Target: HookWho.PlayTarget); AfterDeath turns you to face the first enemy left when all are on one side (All over the hittable enemies, HittableEnemies[0]: HookWho.FirstListed); BeforePotionUsed turns you to face a back-attacking potion target (its target: HookWho.PotionTarget); ModifyDamageMultiplicative: the one behind you hits 50% harder; the way you face its own Facing (intents after your targeted play or potion, or a kill)",
        ["SwipePower"] = "ignore: BeforeDeath returns a stolen card",
        ["SwordSagePower"] = "covered: read from its code (ReadModel, decision #903): AfterPowerAmountChanged adds the amount it changed by to the replays of each Sovereign Blade of its owner's and AfterRemoved takes its amount back (AddCardReplaysStep: an auto-play of one later in the turn plays it that many times more); AfterCardEnteredCombat adds them to one entering the fight that isn't a clone, run on the made card's copy (SimAdapter.AsItEntersTheFight). The card's own replay count is what the replay tab shows (decision #572: no tab of its own)",
        ["TaintedPower"] = "covered: read from its code (ReadModel, decision #195): ModifyDamageAdditive; BeforeSideTurnStart removes itself as its owner's side's turn starts (v0.115.0; AfterSideTurnEnd after the enemies' turn until then, decision #302)",
        ["TangledPower"] = "covered: read from its code (ReadModel, decision #478): AfterApplied afflicts its owner's Attacks with Entangled (a Where of their cards: AfflictCardsStep; Entangled can't stack, so CardCmd.Afflict refuses a card with an affliction), TryModifyEnergyCostInCombat raises an Entangled card's cost by its amount (the hand's live costs, SimEngine.HandCost), AfterSideTurnEnd removes it and AfterRemoved takes Entangled off (ClearAfflictionsStep); AfterCardEnteredCombat afflicts its owner's Attack entering the fight with none: one made in a simulation is profiled Entangled as it enters (decision #739: SimAdapter.AsItEntersTheFight)",
        ["TemporaryDexterityPower"] = "covered: BeforeApplied gives its owner Dexterity as it lands (read from its code as a temporary stat power: TemporaryPowers, decision #620) (AfterPowerAmountChanged more as it grows): the simulator lands it as Dexterity on whoever it's given to, the power itself kept by the Dexterity that landed (SimAdapter.PowerTo, SimEngine.KeepTemporary: decision #496), so the cards after it in the turn (a replay, the turn's end's auto-plays) gain with it; AfterSideTurnEnd read from its code (decision #400) takes it back as its owner's side's turn ends",
        ["TemporaryFocusPower"] = "covered: BeforeApplied gives its owner Focus as it lands, by the applier passed in (AfterPowerAmountChanged more as it grows; less for Hyperbeam's debuff one): read from its code as a temporary stat power (TemporaryPowers, decision #620), the simulator lands it as Focus on whoever it's given to, the power itself kept by the Focus that landed (SimAdapter.PowerTo, a hook's ApplyPowerStep, SimEngine.KeepTemporary), your orbs' values worked out again as Focus changes; AfterSideTurnEnd read from its code gives the Focus back as its owner's side's turn ends, after your orbs' passives",
        ["TemporaryStrengthPower"] = "covered: BeforeApplied gives its owner Strength as it lands (read from its code as a temporary stat power: TemporaryPowers, decision #620) (AfterPowerAmountChanged more as it grows; less for a debuff one): the simulator lands it as Strength on whoever it's given to, the power itself kept by the Strength that landed (SimAdapter.PowerTo, a hook's ApplyPowerStep, SimEngine.KeepTemporary: decision #496); AfterSideTurnEnd read from its code (decision #400) gives it back as its owner's side's turn ends (an enemy you Piercing Wailed, after its attack)",
        ["TenderPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed Strength and Dexterity down per card, applied by its applier (crossed proc tab: it hurts you; a replay's later plays hit and block 1 less each in the simulator)",
        ["TerritorialPower"] = "covered: read from its code (ReadModel, decision #195): AfterSideTurnEnd Strength as its owner's side's turn ends, an enemy's after its turn (decision #302: the enemies' side's turn end, run after their turn), for its later attacks",
        ["TheBombPower"] = "covered: read from its code (ReadModel, decision #195): BeforeSideTurnEnd ticks each copy down, then a copy on its last tick damages all enemies by its own Damage (each copy its own: decision #196) and goes; a Relic Counters row for each copy (the turns left from its count and its last tick, read from its code, and its Damage: decision #248), no tab (the owner's call)",
        ["TheGambitPower"] = "covered: read from its code (ReadModel, decision #256): AfterDamageReceived kills its owner (CreatureCmd.Kill) as a powered attack gets HP through its block, and goes: a player (The Gambit card's own) dies unless a Fairy in a Bottle or Lizard Tail holds it back; on an enemy, the kill-itself outcome tab",
        ["TheSealedThronePower"] = "covered: read from its code (ReadModel, decision #195): BeforeCardPlayed stars per card (proc tab, Black Hole second pass)",
        ["ThornsPower"] = "covered: read from its code (ReadModel, decision #241): BeforeDamageReceived damages the dealer of a powered attack on its owner (main's also of Omnislice's splash): an enemy's on your attacks (its crossed damage tab), yours on an enemy's attack in the enemy turn",
        ["ThunderPower"] = "covered: read from its code (ReadModel, decision #214): AfterOrbEvoked flashes and damages a Lightning evoke's living targets again, its amount, from its owner (proc tab on cards that evoke Lightning)",
        ["ToricToughnessPower"] = "covered: read from its code (ReadModel, decision #567): AfterBlockCleared gains its owner its Block value as each of their turns starts and takes 1 from itself, run in the Intent Forecast's next turn; its Block set by the card (SetBlock) to what the card's gain came to",
        ["TrashToTreasurePower"] = "covered: read from its code (ReadModel, decision #480): AfterCardGeneratedForCombat channels its amount of random orbs (OrbModel.GetRandomOrb: a branch per orb it can be) for each Status its owner creates, by the made card's type (a Sadness is a Status)",
        ["UnderworldPower"] = "covered: read from its code (ReadModel, decision #195): AfterDamageGiven Doom on the target of another player's attack, by what it dealt (Doom kills after the enemy turn)",
        ["VeilpiercerPower"] = "covered: read from its code (ReadModel, decision #380): BeforeCardPlayed takes a charge (PowerCmd.Decrement) for each play of its owner's Ethereal cards, their pile tested as there (the play pile as a play begins); TryModifyEnergyCostInCombatLate makes its owner's Ethereal cards in hand or being played cost 0 wherever a simulation reads a hand card's cost (SimEngine.HandCost)",
        ["ViciousPower"] = "covered: read from its code (ReadModel, decision #195): AfterPowerAmountChanged draws when you apply Vulnerable (simulator model; its draws in the play's log)",
        ["VigorPower"] = "covered: read from its code (ReadModel, decision #228): BeforeAttack keeps its owner's first powered attack and its amount then, ModifyDamageAdditive adds its amount to that attack's hits (or any while none is kept), AfterAttack takes back what it started with (PowerCmd.ModifyAmount; tab on attacks that spend it); an enemy's in the enemy turn too (decision #233)",
        ["VitalSparkPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed puts Tainted on the player who played a Tainted card (crossed proc tab, decision #223); AfterPowerAmountChanged only sets the amount its cards' Tainted shows; AfterCardEnteredCombat afflicts a Skill entering the fight: one made in a simulation is profiled Tainted as it enters, its tests read from this hook (decision #739: SimAdapter.AsItEntersTheFight); AfterRemoved, at its owner's death, clears the Tainted it put on your cards, which does nothing of its own, and its owner, an Infested Prism, is alone in its fight",
        ["VoidFormPower"] = "covered: read from its code (ReadModel, decision #390): TryModifyEnergyCostInCombatLate and TryModifyStarCost make its owner's first cards each turn free (cards in hand or in play, while its count of cards played this turn, AfterCardPlayed's, is under its amount); BeforeApplied and BeforePowerAmountChanged (power == this) set that count past its amount as it lands or grows, so the rest of that turn costs as before; BeforeSideTurnStart starts the count over as their turn starts (a projection leaves the hand out); AfterApplied and AfterRemoved only start and stop its visuals",
        ["VulnerablePower"] = "covered: read from its code (ReadModel, decision #195): ModifyDamageMultiplicative with the dealer's Paper Phrog and Cruelty and its owner's Debilitate, each read from the method it calls; AfterSideTurnEnd ticks down as the enemies' turn ends (decision #302: the enemies' side's turn end, run after their turn), a debuff new on a player then skipping that tick (PowerCmd.TickDownDuration's SkipNextDurationTick)",
        ["WeakPower"] = "covered: read from its code (ReadModel, decision #195): ModifyDamageMultiplicative with the target's Paper Krane and its owner's Debilitate, each read from the method it calls; AfterSideTurnEnd ticks down as the enemies' turn ends (decision #302: the enemies' side's turn end, run after their turn), a debuff new on a player then skipping that tick (PowerCmd.TickDownDuration's SkipNextDurationTick)",
        ["WitheringPresencePower"] = "covered: read from its code (ReadModel, decision #472): AfterCardPlayed counts its CardsLeft down on a card its Target's player plays (cardPlay.Card.Owner == base.Target.Player, each copy's own: the Aeonglass has one per player) and at 0 makes a Wither into that player's hand (CardPileCmd.AddToCombatAndPreview: MakeIntoHandStep, made by no one), its count back to 6 (crossed proc tab, tracker)",
        // v0.113.0
        ["AimPower"] = "covered: read from its code (ReadModel, decision #232): BeforeAttack keeps its owner's first powered arrow attack and its amount then, ModifyDamageAdditive adds its amount to that attack's hits (Heavy Shot's own ModifyAimAmount read from its code), AfterAttack takes back what it started with",
        ["AllIsWellPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardGeneratedForCombat gains block for each Sadness you create: proc tab with the block on cards that create one (MadeCards: a made Sadness; the simulator lands it)",
        ["AmnesiaPower"] = "covered: read from its code (ReadModel, decision #484): AfterSideTurnEnd removes it as the players' turn ends; AfterPlayerTurnStart's energy loss for its owner (decision #500: PlayerCmd.LoseEnergy read), which a projection runs and doesn't follow; the players' next turn's hand draw (ModifyHandDraw, AfterModifyingHandDraw) runs in no simulation",
        ["CompostPower"] = "covered: read from its code (ReadModel, decision #277): AfterDeath of any creature (v0.115.0: its own side's too) whose removal wasn't prevented: Flash(), then its amount of energy for each living player on its owner's side (a loop over GetTeammatesOf(base.Owner) where alive and a player, PlayerCmd.GainEnergy of each one's); energy tab from its own log",
        ["CoveringFirePower"] = "covered: read from its code (ReadModel, decision #242): AfterArrowShot gives every other living player its block on each shot of its owner's from a card (with no arrow too), a loop over its side with its filter; no tab by design (teammate-only, decision #25: no settings row)",
        ["DislikeYouPower"] = "covered: read from its code (ReadModel, decision #765; beta only, main has no Dislike You): ModifyDamageMultiplicative raises a powered arrow attack on its owner by its amount in percent (props.HasFlag, HookFact.PropsHave); BeforeAttack keeps the first powered arrow attack from a card (or no model) aimed at its owner alone (command.SingleTarget: HookWho.AttackSingleTarget, the attack its Targeting aimed at one creature; none for one at every enemy, random ones or an attack context), AfterAttack of that attack removes it",
        ["EncorePower"] = "covered: read from its code (ReadModel, decision #713): BeforeCardPlayed keeps its owner's card played in its list of the cards being played (a BindStep), AfterCardPlayed counts one it kept (its Remove tested: HookFact.TakeBound) in its numberOfCardsPlayedSinceApplied, ShouldPlay says no to its owner's card once that count and the plays in progress it kept (HookFact.BoundCount) reach its amount, so an auto-play past its limit in a simulation goes to the discard pile unplayed (your own plays from hand read live: the game greys them out); AfterApplied and AfterCardPlayed set its PlaysRemaining, shown only; AfterSideTurnEnd removes it",
        ["EnsemblePower"] = "covered: read from its code (ReadModel): TryModifyEnergyCostInCombatLate makes the cards of everyone but its owner in their hand or being played free wherever a simulation reads a hand card's cost (SimEngine.HandCost, decision #334); AfterCardPlayed counts down on their last plays",
        ["ExplosiveArrowsPower"] = "covered: read from its code (ReadModel, decision #242): AfterArrowImpaled deals its amount to every hittable enemy when its owner's arrow impales (the Impaled's first arrow is its applier's: the shooter)",
        ["ExplosivePower"] = "covered: read from its code (ReadModel, decision #195): AfterDeath damages every living player (unpowered, blockable), wherever it dies (your card, end of turn, its poison tick), through the damage math on each player (decision #220); crossed kill tab",
        ["ExtraTurnPower"] = "covered: read from its code (ReadModel, decision #195): ShouldTakeExtraTurn gives its owner another turn before the enemies act while its amount is above 0 (SimEngine.ExtraTurns); Incoming Damage then shows only its icon and +1 turn (decision #319); AfterTakingExtraTurn takes one off as that turn begins, run in a projection (SimEngine.TakeExtraTurns, decision #906)",
        ["ImpaledPower"] = "covered: read from its code (ReadModel, decision #477): one copy per applier (InstancedPerApplier), each with its own HitCounter (its DynamicVar through its own property) and arrows (its data's arrowSources, by count); AfterDamageReceived counts the powered hits from its applier's cards down (source.Owner.Creature == Applier: the card play's player, Osty's hits from their cards included) and at 0 pulls an arrow out (ArrowCmd.DislodgeArrow of itself: DislodgeArrowStep, back to its applier) and goes with its last (RemoveIfNoArrows, read where it's called); AfterDeath pulls every arrow out while its applier lives (DislodgeAllArrows' while loop, read as a count) and goes; AfterApplied only names its applier",
        ["InsatiableDominionPower"] = "covered: read from its code (ReadModel, decision #283): AfterSideTurnEndLate deals its Damage (unpowered) to its owner as their side's turn ends; AfterApplied sets its Damage to its DisplayAmount, 2 + its owner's turn number (0 for a creature with no player); AfterSideTurnStart, the players' next turn, past every simulation",
        ["KiVersePower"] = "covered: read from its code (ReadModel, decision #195): ModifyCardPlayCount replays your Wah and Cho cards, AfterModifyingCardPlayCount a stack used (the replay tab from the game's play count; decision #192); v0.115.0 dropped its removal as your turn ends (it lasts until its stacks are used) and its Ki cards (a Ki card alone isn't replayed); main has no Ki Verse",
        ["LagavulinMatriarchDominionPower"] = "covered: read from its code (ReadModel, decision #195): AfterSideTurnEnd lowers its owner's Strength and Dexterity after your end of turn (block already gained) and goes: nothing predicted after it reads them",
        ["LostLutePower"] = "covered: read from its code (ReadModel, decision #464): AfterCardPlayed, for each melody (Wah, Cho, Ki) its owner's card gains them (MelodyCmd.IsFirstPlayOfMelody, decision #759), auto-plays its amount of cards from the top of its owner's draw pile (CardPileCmd.AutoPlayFromDrawPile, Top: SimEngine.AutoPlayFromDraw, the known top card or a branch per kind of the rest, never its hidden order); proc tab",
        ["LullabyPower"] = "covered: read from its code (ReadModel, decision #763): AfterCardPlayed gains its amount of block on a card of its owner's whose play holds Wah, Cho and Ki as it starts (MelodyCmd.AllMelodiesCompletion(cardPlay): HookFact.MelodyCompletion), once per completion (its data's paidCompletions.Add tested: HookKeptAdd, a bit per completion in its field); AfterApplied counts the completion its owner is in as paid (KeepNumberStep); BeforeSideTurnStart clears the set as its owner's turn starts, not the enemies' (proc block)",
        ["MotifPower"] = "covered: read from its code (ReadModel, decision #195): AfterCardPlayed draws its amount per melody (Wah, Cho, Ki) the card gains its owner (MelodyCmd.IsFirstPlayOfMelody, decision #759), draw tab with the cards drawn (decision #132); the draws count for the Shuffle Tag and draw procs (the play's log)",
        ["QuietusPower"] = "covered: read from its code (ReadModel, decision #242; beta only, main has no Quietus): BeforeAttack keeps its owner's first powered arrow attack (FromArrow) from a card or no source; ModifyDamageMultiplicative multiplies its owner's powered arrow damage by its amount, once an attack is kept only that attack's card's (or a hit with no card); AfterAttack removes it once the kept attack is over; AfterSideTurnEnd removes it as its owner's side's turn ends",
        ["ShowOffPower"] = "ignore: v0.115.0: AfterArrowShot keeps the card that shot its owner's arrow and BeforeAttack that card's attack; AfterDeath of an enemy that attack kills raises the Show Off card's Aim (read from the card on its next play) and removes the power, as do AfterAttack of that attack and AfterCardPlayed of that card. Nothing the play it's in shows changes",
        ["SimpletonPower"] = "covered: read from its code (ReadModel, decision #756): AfterAutoPostPlayPhaseEntered, in its owner's auto-play phase as their turn ends, plays a random card of their hand among the playable ones at the lowest live cost, an X cost last (CardCmd.AutoPlay of Rng.NextItem of the first group of a GroupBy by cost, its key lambda read: AutoPlayFromHandStep.Cheapest, SimEngine.Cheapest) while its counter is below its amount, read each round (a Simpleton card its pick plays gives it one more: RepeatStep.BoundEachRound); in the order the powers sit on their owner, before I Am Invincible and the cards in their piles. A teammate's: from their hand where the check follows it, each card their hand could hold that could be its cheapest in what's shown (decision #892: SimEngine.AutoPlayUnseen)",
        ["SongPathPower"] = "covered: read from its code (ReadModel, decision #253): AfterCardPlayed gains its amount of block (unpowered) when the card its owner plays gains them the Cho melody (MelodyCmd.IsFirstPlayOfMelody: a Cho they didn't hold, HookFact.PlayGainsMelody, decision #759) (proc block)",
        ["StretchPower"] = "covered: read from its code (ReadModel, decision #269): BeforeCardPlayed keeps its owner's first card play that gains block (its own or its enchantment's: Adroit) with its amount then; ModifyBlockAdditive gives that play's powered block the amount, noting it gave it; AfterCardPlayed of that card play lets it go and spends the amount (PowerCmd.ModifyAmount) when it gave it (Stretch tab)",
        ["TemporaryThornsPower"] = "covered: BeforeApplied gives its owner Thorns as it lands (read from its code as a temporary stat power: TemporaryPowers, decision #620) (AfterPowerAmountChanged more as it grows): the simulator lands it as Thorns on whoever it's given to, the power itself kept by the Thorns that landed (SimAdapter.TemporaryStatOf, SimEngine.KeepTemporary: decision #560, as #496 does for Strength); AfterSideTurnEnd read from its code takes itself and that much Thorns off at the other side's turn end (PowerCmd.ModifyAmount of its owner's ThornsPower, where it has one)",
        ["TunePower"] = "covered: read from its code (ReadModel, decision #195; v0.115.0): AfterCardPlayed, when the card its owner plays gains them the Ki melody (MelodyCmd.IsFirstPlayOfMelody, HookFact.PlayGainsMelody, decision #759), applies its amount of Aim to its owner (proc tab)",
        ["ViolentChordPower"] = "covered: read from its code (ReadModel, decision #253): AfterCardPlayed damages a random hittable enemy its amount (unpowered; v0.115.0, every hittable enemy until then) when the card its owner plays gains them the Wah melody (MelodyCmd.IsFirstPlayOfMelody, HookFact.PlayGainsMelody, decision #759) (proc damage)",
        ["WuppysLoyaltyPower"] = "covered: read from its code (ReadModel, decision #265): ModifyPreBlockDamageTarget sends powered attacks on its pet owner to its Wuppy (a pet with its own powers, SimPlayer.WuppyHp) while it lives, whole, before block, its own result told and logged; ShouldAllowHitting, ShouldCreatureBeRemovedFromCombatAfterDeath and ShouldPowerBeRemovedAfterOwnerDeath as Die For You's",
        ["YahPower"] = "covered: read from its code (ReadModel, decision #236): AfterArrowDislodged gives its amount of energy for each arrow of its owner's knocked loose (v0.115.0 dropped its once a turn)",
        // Listed with the turn-start, hand-flush, potion, cost, energy, draw and a power's own hooks (decision #323); the same terms as the relics'.
        ["AeonglassDominionPower"] = "covered: read from its code (ReadModel): BeforeHandDraw makes a Wither on top of its owner's draw pile as each of their turns starts; its making isn't read, so a projection that reaches it is unknown",
        ["AggressionPower"] = "ignore: BeforeSideTurnStart moves random Attacks from its owner's discard pile to their hand, upgraded, as their turn starts: cards, which a projection doesn't follow (its turn-start gap: ForecastIgnores)",
        ["ArcheryPower"] = "covered: read from its code (ReadModel): AfterSideTurnStart gives its owner Aim as their side's turn starts (a projection's next turn runs it)",
        ["ArtifactPower"] = "covered: read from its code (ReadModel, decision #331): TryModifyPowerAmountReceived takes a debuff (GetTypeForAmount at the amount so far) that's shown (IsVisible) landing on its owner, in its place in the received pass; AfterModifyingPowerAmountReceived decrements it",
        ["BiasedCognitionPower"] = "covered: read from its code (ReadModel): AfterSideTurnStart takes Focus off its owner as their side's turn starts (a projection's next turn runs it)",
        ["CallOfTheVoidPower"] = "covered: read from its code (ReadModel): BeforeHandDraw makes random Ethereal cards into its owner's hand as each of their turns starts: where its pool (its owner's cards but Basic and Ancient, its rarity filter read) holds a card, its Amount rounds of the first card of a roll of one, given Ethereal, made where the pool keeps one in every run (decision #691)",
        ["ClarityPower"] = "covered: read from its code (ReadModel, decision #484): AfterSideTurnStart decrements it as its owner's turn starts (a projection's); the players' next turn's hand draw (ModifyHandDraw, AfterModifyingHandDraw) runs in no simulation",
        ["ConductorsBatonPower"] = "covered: read from its code (ReadModel): its ModifyDamageMultiplicative lowers powered attacks on its owner; AfterSideTurnStart removes it as their side's turn starts (a projection's next turn runs it)",
        ["CoolantPower"] = "ignore: AfterSideTurnStart gives its owner block for each kind of orb they hold as their turn starts: block, which a projection doesn't follow (its turn-start gap: ForecastIgnores)",
        ["CountdownPower"] = "covered: read from its code (ReadModel, decision #646): AfterSideTurnStart, for its owner taking part, puts its amount of Doom on a random hittable enemy (Rng.CombatTargets.NextItem(HittableEnemies)): a branch per target, each its share, none with no enemy to hit",
        ["CreativeAiPower"] = "covered: read from its code (ReadModel): BeforeHandDraw makes random Powers into its owner's hand as each of their turns starts: its Amount of rounds, each the first card of a roll of one Power of the owner's pool, made where it isn't null (decision #688: one card each round, the pool keeping a Power in every run; unknown where it can't be told)",
        ["CrimsonMantlePower"] = "covered: read from its code (ReadModel): AfterPlayerTurnStart damages its owner (its SelfDamage) and gives them block as each of their turns starts (a projection's next turn runs it)",
        ["CuriousPower"] = "covered: read from its code (ReadModel): TryModifyEnergyCostInCombat lowers its owner's Powers' costs that are above 0 by its amount, at least 0, wherever a simulation reads a hand card's cost (SimEngine.HandCost, decision #334)",
        ["DemesnePower"] = "ignore: ModifyHandDraw and ModifyMaxEnergy add its amount to its owner's hand draw and max energy, read only as their turn starts (a projection leaves the hand out and doesn't follow energy)",
        ["DemonFormPower"] = "covered: read from its code (ReadModel): AfterSideTurnStart gives its owner Strength as their side's turn starts (a projection's next turn runs it); AfterApplied and AfterRemoved only start and stop its visual",
        ["DrawCardsNextTurnPower"] = "ignore: read from its code (ReadModel, decision #585): ModifyHandDraw adds its amount to its owner's next hand draw where it was on them as that turn started (AmountOnTurnStart), and AfterModifyingHandDraw (beta) or AfterSideTurnStart (main, the same test) removes it: the hand's draw, which a projection leaves out, so it changes nothing shown",
        ["EcstasyPower"] = "covered: read from its code (ReadModel): AfterPlayerTurnStart turns Sadnesses in its owner's hand into Joys as each of their turns starts; its body isn't read (a loop), so a projection that reaches it is unknown",
        ["EnergyNextTurnPower"] = "covered: read from its code (ReadModel): AfterEnergyReset gives its owner its energy as their next turn starts, then removes it; its energy isn't read (energy for someone else), so a projection that reaches it is unknown",
        ["EnnuiPower"] = "covered: read from its code (ReadModel, decision #484): BeforeHandDraw's Sadnesses into its owner's hand are unknown where they run, a projection going past them (the hand, which it leaves out); the players' next turn's hand draw (ModifyHandDraw, AfterModifyingHandDraw) runs in no simulation; its card's Cards (IncrementSadnessAmount), which that held body reads, kept as its state (UnknownStep.Keeps, decision #876), so the body can be followed once the owner rules",
        ["EntropyPower"] = "covered: read from its code (ReadModel): AfterPlayerTurnStart has its owner transform cards from their hand as each of their turns starts; its body isn't read (a pick), so a projection that reaches it is unknown",
        ["FastenPower"] = "covered: read from its code (ReadModel, decision #491): ModifyBlockAdditive adds its amount to its owner's powered block from a Defend or from no card (the block's card's tag read: HookFact.SourceCardTag); AfterModifyingBlockAmount only flashes",
        ["ForegoneConclusionPower"] = "covered: read from its code (ReadModel): BeforeHandDraw has its owner pick cards from their draw pile into their hand as their next turn starts, then removes it; its body isn't read (a shuffle, a pick), so a projection that reaches it is unknown",
        ["FriendshipPower"] = "ignore: ModifyMaxEnergy raises its owner's max energy, read only by the energy reset as their turn starts",
        ["FurnacePower"] = "ignore: AfterSideTurnStart forges for its owner as their turn starts: a Sovereign Blade's damage, which a projection doesn't follow (its turn-start gap: ForecastIgnores)",
        ["GenesisPower"] = "covered: read from its code (ReadModel): AfterEnergyReset gives its owner stars as each of their turns starts (a projection's next turn runs it)",
        ["GodByrdPower"] = "covered: read from its code (ReadModel): AfterPlayerTurnStart damages every hittable enemy by its amount (unpowered) as its owner's next turn starts, then removes it, where it was on them as that turn started (its AmountOnTurnStart: the amounts a projection keeps as the players' turn starts, decision #585)",
        ["HelloWorldPower"] = "covered: read from its code (ReadModel): BeforeHandDraw makes random Common cards into its owner's hand as each of their turns starts: a roll of its pool read from its code (MakeRandomInHandStep, decision #686; its rarity filter read, decision #689), each a card made that the created-card hooks and the fight's log ask as every card of the pool answers, no more than the pool keeps in every run",
        ["HibernatePower"] = "covered: read from its code (ReadModel): AfterPlayerTurnStart decrements it as its owner's turn starts; its test (player.Creature) isn't read, so a projection that reaches it is unknown",
        ["HiddenRootsPower"] = "covered: read from its code (ReadModel): AfterSideTurnStart gives its owner Stretch as their side's turn starts (a projection's next turn runs it)",
        ["InfiniteBladesPower"] = "covered: read from its code (ReadModel): BeforeHandDraw makes Shivs into its owner's hand as each of their turns starts; its making isn't read, so a projection that reaches it is unknown",
        ["LightningRodPower"] = "covered: read from its code (ReadModel): AfterEnergyReset channels Lightning for its owner and decrements it as each of their turns starts (a projection's next turn runs it)",
        ["LoopPower"] = "covered: read from its code (ReadModel, decision #587): AfterPlayerTurnStart, on its owner's turn with an orb, sets off its owner's front orb's passive its amount of times (OrbCmd.Passive with no target and no trigger-count hooks: OrbPassiveStep, the orb's Passive read from its code)",
        ["MachineLearningPower"] = "ignore: ModifyHandDraw adds its amount to its owner's hand draw, which a projection leaves out",
        ["MindRotPower"] = "ignore: ModifyHandDraw takes its amount off its owner's hand draw (AfterModifyingHandDraw flashes), which a projection leaves out",
        ["MinionPower"] = "covered: read from its code (ReadModel, decision #431): ShouldPowerBeRemovedAfterOwnerDeath false only keeps it on its dead owner, which leaves the fight with it; ShouldOwnerDeathTriggerFatal false, read by the adapter (SimAdapter.DeathSetsOffFatal: its death sets off no Fatal)",
        ["MythicFormPower"] = "covered: read from its code (ReadModel): BeforeHandDraw makes random Tarot cards into its owner's hand as each of their turns starts: its Amount rounds of one card of a random pick of TarotCards.All (the ones the run allows) made, where the pick found one; the list keeps cards in every run (decision #692)",
        ["NeurosurgePower"] = "covered: read from its code (ReadModel): AfterSideTurnStart puts Doom on its owner as their side's turn starts (a projection's next turn runs it)",
        ["NightmarePower"] = "covered: read from its code (ReadModel): BeforeHandDraw makes copies of the card it keeps into its owner's hand as their next turn starts, then removes it; its making isn't read, so a projection that reaches it is unknown",
        ["NoxiousFumesPower"] = "covered: read from its code (ReadModel): AfterSideTurnStart poisons every hittable enemy as its owner's side's turn starts (a projection's next turn runs it)",
        ["PhantomBladesPower"] = "covered: read from its code (ReadModel, decision #492): ModifyDamageAdditive adds its amount to its owner's powered Shiv hits while no Shiv play of theirs finished this turn (the damage's card's tag and the fight's log read); its Retain on its owner's Shivs (beta's TryModifyKeywordsInCombat, main's AfterApplied loop and AfterCardEnteredCombat ApplyKeyword) keeps them through the hand's flush as the turn ends, read as giving Retain (decision #709: ReadModel.GivesRetain, every card in its owner's hand as it lands and each joining while it's on may keep it, which cards are Shivs not followed); beta's AfterApplied and AfterRemoved only refresh the Shivs' keywords on screen",
        ["PoisonPower"] = "covered: read from its code (ReadModel): AfterSideTurnStart ticks its owner's poison (Trigger: a damage per tick) as their side's turn starts: an enemy's as the enemies' turn starts (SimEngine.EnemyTurnStart), a player's in a projection's next turn; its preview of the next ticks the HP each tick's results take on v0.115.0 (CreatureCmd.GetDamageResultsPreview, decision #761), the damage math alone on main",
        ["PrepTimePower"] = "covered: read from its code (ReadModel): AfterSideTurnStart gives its owner Vigor as their side's turn starts (a projection's next turn runs it)",
        ["PyrePower"] = "ignore: ModifyMaxEnergy raises its owner's max energy, read only by the energy reset as their turn starts",
        ["RadiancePower"] = "covered: read from its code (ReadModel): AfterEnergyReset gives its owner energy and decrements it as each of their turns starts; its energy isn't read (energy for someone else), so a projection that reaches it is unknown",
        ["RampartPower"] = "ignore: AfterSideTurnStart gives every Turret Operator block as the players' turn starts (no extra turn): on the board before their decisions, and block, which a projection doesn't follow (its turn-start gap: ForecastIgnores)",
        ["RollingBoulderPower"] = "covered: read from its code (ReadModel, decision #574): AfterPlayerTurnStart, on its owner's turn, damages every hittable enemy for each copy's amount and sets that copy to its amount plus 5; read through its test-mode branch (TestModeBranches: a fight's way is the same damage per creature, a callback of its scene node), its hits in the screen's order unknown where enemy HP is followed and two or more are alive",
        ["SentryModePower"] = "covered: read from its code (ReadModel): BeforeHandDraw makes Sweeping Gazes into its owner's hand as each of their turns starts; its making isn't read, so a projection that reaches it is unknown",
        ["ShadowStepPower"] = "covered: read from its code (ReadModel): AfterSideTurnStart gives its owner Double Damage as their side's turn starts, then removes it (a projection's next turn runs it)",
        ["SignalBoostPower"] = "covered: read from its code (ReadModel): its ModifyCardPlayCount plays its owner's Powers twice (Hook.ModifyCardPlayCount), AfterModifyingCardPlayCount decrements it (double-play tab)",
        ["SpectrumShiftPower"] = "covered: read from its code (ReadModel): BeforeHandDraw makes random Colorless cards into its owner's hand as each of their turns starts: a roll of its pool read from its code (MakeRandomInHandStep, decision #686), each a card made that the created-card hooks and the fight's log ask as every card of the pool answers",
        ["SpinnerPower"] = "covered: read from its code (ReadModel): AfterEnergyReset channels Glass for its owner as each of their turns starts (a projection's next turn runs it)",
        ["StarNextTurnPower"] = "covered: read from its code (ReadModel): AfterEnergyReset gives its owner stars as their next turn starts, then removes it; its stars aren't read (stars for someone else), so a projection that reaches it is unknown",
        ["SummonNextTurnPower"] = "covered: read from its code (ReadModel): AfterPlayerTurnStart summons Osty for its owner as their next turn starts, then removes it, where it was on them as that turn started (its AmountOnTurnStart: the amounts a projection keeps as the players' turn starts, decision #585)",
        ["TagTeamPower"] = "covered: read from its code (ReadModel, decision #461): ModifyCardPlayCount plays an Attack aimed at its owner (TargetType AnyEnemy at it) or at every enemy its amount more times unless the card is its applier's (card.Owner.Creature == base.Applier), each copy its own; AfterModifyingCardPlayCount removes each copy that did (double-play tab)",
        ["TankPower"] = "covered: read from its code (ReadModel, decision #329): AfterApplied gives every other living player of its owner's side Guarded (a loop over CombatState.GetTeammatesOf(base.Owner), applied by its owner), and ModifyDamageMultiplicative makes powered attacks on its owner deal its DamageIncrease (1.5), so a card that gives it carries it; AfterRemoved takes back every Guarded on its owner's side its owner applied (decision #454: RemoveAppliedStep, each copy on its own)",
        ["ToolsOfTheTradePower"] = "covered: read from its code (ReadModel, decision #484): AfterPlayerTurnStart's discard pick is unknown where it runs, a projection going past it (the hand, which it leaves out); the players' next turn's hand draw (ModifyHandDraw, AfterModifyingHandDraw) runs in no simulation",
        ["TyrannyPower"] = "covered: read from its code (ReadModel, decision #484): AfterPlayerTurnStart's exhaust pick, read as one a projection goes past (the hand, which it leaves out: decision #866); the players' next turn's hand draw (ModifyHandDraw, AfterModifyingHandDraw) runs in no simulation",
        ["WasteAwayPower"] = "ignore: ModifyMaxEnergy lowers its owner's max energy, read only by the energy reset as their turn starts",
        ["WellLaidPlansPower"] = "covered: read from its code (ReadModel, decision #707): ShouldFlush says no for its owner's hand as their turn ends, so SimEngine.FlushHands keeps the whole of it",
        ["WraithFormPower"] = "covered: read from its code (ReadModel): AfterSideTurnStart takes Dexterity off its owner as their side's turn starts (a projection's next turn runs it)",
        ["YouAreMinePower"] = "covered: read from its code (ReadModel): AfterPlayerTurnStart, from its owner's turn 2, gives them Weak, Vulnerable and Frail and removes it (decision #938: its player read as its owner)",

        // ======== cards
        ["BansheesCry"] = "covered: read from its code (ReadModel, decisions #515, #524): AfterCardPlayed takes its Energy off its own cost on its owner's Ethereal card, which changes only card costs: unknown where it acts (its owner's Ethereal card played), a cost read after it (Simpleton's, Mummified Hand's picks) unknown (SimState.CostsUnknown); AfterCardEnteredCombat's own cost as a copy that isn't a clone joins the fight reviewed (CardCoverage.CardHooksReviewed)",
        ["Bombardment"] = "ignore: auto-plays at the start of your turn",
        ["DrumOfBattle"] = "covered: AfterCardExhausted energy when it's exhausted, as many times as its own GeneratePlayCount gives then, that shape read from its code (SimEngine.ExhaustedEnergy, decisions #534, #536: CardEnergy.ExhaustTimesOf; SimPlayer.ExhaustingInHand, ExhaustFromHandAction; its own exhaust under Corruption; Ethereal by Hex as your turn ends, decision #945), after the exhaust's other listeners, your powers and relics first (decision #732)",
        ["Enthralled"] = "covered: read from its code (ReadModel, decision #524): ShouldPlay (only itself while it's in its owner's hand) says no only to a play from the hand (autoPlayType None, CardModel.CanPlay's), never to an auto-play: run, true wherever a simulation asks it",
        ["Flatten"] = "covered: read from its code (ReadModel, decision #515): AfterAttack makes its own cost 0 this turn once its owner's Osty attacks, which changes only card costs: unknown where it acts, a cost read after it (Simpleton's, Mummified Hand's picks) unknown (SimState.CostsUnknown); AfterCardEnteredCombat's own cost as a copy that isn't a clone joins the fight reviewed (CardCoverage.CardHooksReviewed)",
        ["HowlFromBeyond"] = "covered: read from its code (ReadModel, decision #553): AfterAutoPostPlayPhaseEntered plays each copy in its owner's exhaust pile (CardCmd.AutoPlay of itself) in their auto-post-play phase as the turn ends, each copy followed through their piles (a copy exhausted during the turn plays too); yours and teammates' (their exhaust pile's copies; the rest of theirs in piles not followed, never their exhaust pile), in the game's order, to the discard pile unplayed where a listener's ShouldPlay says no (decision #476)",
        ["IAmInvincible"] = "covered: AfterAutoPostPlayPhaseEntered auto-plays it from the top of your draw pile (CardPileCmd.AutoPlayFromDrawPile, then CardCmd.AutoPlay of it; read from its code, decision #660): the simulator plays it as a pile's card plays (SimEngine.PlayFromPile, decision #657: a card play of it, its block through the block math as it lands, its card's hooks around it, a listener's ShouldPlay asked of its card, its class, type and affliction) where it's on top: known there, a chance by its copies in your draw pile followed by card, or certain where every card in a pile not followed is a copy of it (a teammate's), yours and teammates'; a play that draws the whole pile leaves it uncertain; a pick putting a card on your draw pile's top from a pile holding it is your decision, unknown (decision #410)",
        ["KinglyKick"] = "covered: read from its code (ReadModel, decisions #515, #524, #753): AfterCardDrawn takes 1 off its own cost for the fight as it's drawn (card == this: ChangeDrawnCostStep), the drawn card's cost followed where it's read this turn (SimEngine.ChangeDrawnCost: Simpleton's and Mummified Hand's picks, Scrape's test)",
        ["KinglyPunch"] = "covered: read from its code (ReadModel, decisions #515, #524): AfterCardDrawn adds its Increase to its own Damage as it's drawn, which changes only its own values: unknown where it acts (its own draw: card == this), an auto-play from the hand after it unknown (SimState.AutoPlaysUnknown)",
        ["MakeItSo"] = "covered: read from its code (ReadModel, decision #549): AfterCardPlayedLate moves each copy outside its owner's hand back there when their Skills finished this turn reach a multiple of its Cards (CardPlaysFinished, CopyPile, ReturnToHandStep), each copy a card listener in its pile, followed through the piles (SimEngine.PileCopies; a full hand sends it to the discard pile: SimEngine.CopyToHand); the return tab and the relic tracker's count from the simulation's log",
        ["Melancholy"] = "covered: read from its code (ReadModel, decisions #515, #524): AfterDeath takes its Energy off its own cost on a death, which changes only card costs: unknown where it acts (a death not held back; every card a listener is in a fight's pile), a cost read after it unknown (SimState.CostsUnknown)",
        ["Midnight"] = "covered: read from its code (ReadModel, decision #515): AfterCardExhausted takes 1 off its own cost on every exhaust, which changes only card costs: unknown where it acts, a cost read after it (Simpleton's, Mummified Hand's picks) unknown (SimState.CostsUnknown); AfterCardEnteredCombat's own cost as a copy that isn't a clone joins the fight reviewed (CardCoverage.CardHooksReviewed)",
        ["Normality"] = "covered: read from its code (ReadModel, decisions #515, #524): ShouldPlay (no more than its limit of cards a turn while it's in its owner's hand) is true for another player's card; for its owner's it asks its copy's pile, which the simulator follows by card only in the hand as the turn ends: unknown where an auto-play of its owner's card asks it",
        ["Pinpoint"] = "covered: read from its code (ReadModel, decisions #515, #524): AfterCardPlayed takes 1 off its own cost this turn on its owner's Skill, which changes only card costs: unknown where it acts (its owner's Skill played), a cost read after it (Simpleton's, Mummified Hand's picks) unknown (SimState.CostsUnknown); AfterCardEnteredCombat's own cost as a copy that isn't a clone joins the fight reviewed (CardCoverage.CardHooksReviewed)",
        ["Regret"] = "covered: read from its code (ReadModel, decision #503): BeforeSideTurnEnd stores its pile's count on each copy in its owner's hand (CopyInHand, OwnPileCount, its CardsInHand on the copy's TurnEndCard: a card listener after their powers and relics), and its OnTurnEndInHand deals that count to its owner from itself, then sets it back to 0 (SimEngine.CardsActInHand)",
        ["RightHandHand"] = "covered: read from its code (ReadModel, decision #549): AfterCardPlayedLate moves each copy in its owner's discard pile to their hand when they play a card whose energy value is its Energy or more (CardEnergy, CopyPile, ReturnToHandStep), each copy a card listener in its pile, followed through the piles (SimEngine.PileCopies, SimEngine.CopyToHand); the return tab from the simulation's log",
        ["RocketPunch"] = "covered: read from its code (ReadModel, decisions #515, #524): AfterCardGeneratedForCombat takes 1 off its own cost until played as its owner makes a Status, which changes only card costs: unknown where it acts (a Status its owner makes for itself), a cost read after it unknown (SimState.CostsUnknown)",
        ["SovereignBlade"] = "ignore: AfterCardChangedPiles forge visuals; main's AfterTransformedFrom only removes its blade's node (looks)",
        ["Stomp"] = "covered: read from its code (ReadModel, decisions #515, #524): BeforeCardPlayed takes 1 off its own cost this turn on its owner's Attack, which changes only card costs: unknown where it acts (its owner's Attack played), a cost read after it (Simpleton's, Mummified Hand's picks) unknown (SimState.CostsUnknown); AfterCardEnteredCombat's own cost as a copy that isn't a clone joins the fight reviewed (CardCoverage.CardHooksReviewed)",
        ["Void"] = "covered: read from its code (ReadModel, decision #500): AfterCardDrawn takes its Energy from its owner when it is the card drawn (card == this: the drawn profile listens as Void, SimDrawCard.Listens), a card listener after their powers' and relics' draw reactions",
        // v0.113.0
        ["EpicRetrieval"] = "covered: read from its code (ReadModel, decision #529): AfterArrowDislodged gives its owner its Energy (the copy played: EventCardVar) for each of their arrows knocked loose with it as the source (source == this: the play in progress), a card listener from its owner's piles",
        ["SpoilsMap"] = "ignore: AfterCardChangedPiles keeps its map quest and AfterCreated sets the act it marks on the map (out of combat)",
        ["WhistlingArrows"] = "covered: read from its code (ReadModel, decision #549): AfterArrowShot moves each copy in its owner's discard pile to their hand when they shoot an arrow (ShotHadArrow, CopyPile, ReturnToHandStep), each copy a card listener in its pile, followed through the piles (SimEngine.PileCopies, SimEngine.CopyToHand); the return tab from the simulation's log",
        // Listed with the turn-start and cost hooks (decision #323).
        ["Bolas"] = "ignore: BeforeHandDraw returns it to its owner's hand as their turn starts when they played it last turn: the hand, which a projection leaves out",
        ["Bounce"] = "ignore: BeforeHandDraw returns it to its owner's hand as their turn starts when they played it last turn: the hand, which a projection leaves out",
        ["ChoLimbs"] = "covered: read from its code (ReadModel, decision #540): TryModifyEnergyCostInCombat takes 2 off its own cost (card == this: the costed card of its class, its owner's; a drawn profile listens as it) above 0 while its owner holds the Wah or Ki melody (MelodyCmd.HasWahMelody, HasKiMelody: decision #759), never below 0, a card listener from its owner's piles",
        ["Coda"] = "covered: read from its code (ReadModel, decision #540): TryModifyEnergyCostInCombat takes 2 off its own cost (card == this) above 0 for each melody its owner holds (MelodyCmd.MelodyCount: decision #759), never below 0, a card listener from its owner's piles",
        ["ThrummingHatchet"] = "ignore: BeforeHandDraw returns it to its owner's hand as their turn starts when they played it last turn: the hand, which a projection leaves out",

        // ======== monsters (each hook read as a program, decision #195: MonsterHookTests holds these entries to what its code does)
        // AfterAddedToRoom, BeforeRemovedFromRoom and OnDieToDoom (decision #330): what a monster's AfterAddedToRoom does as a fight starts is on
        // the board the first decision reads; one a death adds mid-fight starts with the powers it gives itself (SimAdapter.StartingPowers, read
        // from its code); one a move summons isn't in the enemy turn's state yet (TRACKER: summons in a move).
        ["Aeonglass"] = "ignore: AfterAddedToRoom PowerCmd.Apply Withering Presence on each opponent and Artifact on itself at the fight's start (on the board the first decision reads; its opponents take your pets in, where its AfterCardPlayed never fires: cardPlay.Card.Owner == base.Target.Player, a pet's Player null); its other hooks set music and match created Withers to its upgrades (Wither.FakeUpgrade, a named gap: your next turn's cards)",
        ["Crusher"] = "ignore: AfterAddedToRoom PowerCmd.Apply Back Attack, Crab Rage and (beta) Plating to itself at the fight's start (on the board the first decision reads); its other hooks only change music",
        ["DecimillipedeSegment"] = "ignore: AfterAddedToRoom sets its max HP (CreatureCmd.SetMaxAndCurrentHp) and PowerCmd.Apply Reattach to itself at the fight's start (on the board the first decision reads); AfterDeath only changes a texture (its revive is ReattachPower's, and its Reattach move, made dead: decision #431)",
        ["KinPriest"] = "ignore: AfterDeath of its last follower only calls AllFollowerDeathResponse, which plays a talk line; its move doesn't change",
        ["LagavulinMatriarch"] = "covered: read from its code (its hooks read whole: decision #427): AfterAddedToRoom puts it to sleep at the fight's start (PowerCmd.Apply Plating and Asleep, IsAwake: on the board the first decision reads, not run); AfterDamageReceived marks its shell awake below half HP, which only its looks read, so it isn't kept and the class is no listener (decision #430)",
        ["Queen"] = "covered: read from its code (ReadModel, a listener after her powers: decision #427): AfterAddedToRoom keeps the Amalgam at the fight's start (on the board, not run); BeforeRemovedFromRoom only clears an animation (not run); AfterDeath of the Amalgam while she lives stores HasAmalgamDied (in her fields, which her conditional branches ask: MoveConditions) and, her next move being Burn Bright for Me, calls SetMoveImmediate unforced, swapping it for Enrage (2 Strength) as the enemy turn runs it",
        ["Rocket"] = "ignore: AfterAddedToRoom PowerCmd.Apply Surrounded on its opponents and Back Attack, Crab Rage and (beta) Plating on itself at the fight's start (on the board the first decision reads; its opponents take your pets in, where Surrounded turns only at a card or potion of its owner's player, a pet's Player null, and its 1.5x is on damage to the pet: nothing shown reads it); its other hooks only change music and sound",
        ["SoulFysh"] = "ignore: hooks only change music",
        ["TestSubject"] = "ignore: AfterAddedToRoom PowerCmd.Apply Adaptable and Enrage to itself at the fight's start (on the board the first decision reads) and listens for Intangible to change its color, which BeforeRemovedFromRoom stops; its other hooks only change color and music (its revive is AdaptablePower)",
        ["TheInsatiable"] = "ignore: hook only changes music",
        ["Vantom"] = "ignore: AfterAddedToRoom PowerCmd.Apply Slippery to itself at the fight's start (on the board the first decision reads); AfterDeath only changes music",
        ["WaterfallGiant"] = "ignore: AfterAddedToRoom sets its CurrentPressureGunDamage at the fight's start (on the board: its Pressure Gun intent reads it as it stands); its other hooks only change music and sound",
        ["Axebot"] = "covered: AfterAddedToRoom PowerCmd.Apply Stock of its StockAmount while above 0: on the board at the fight's start, and an Axebot a Stock's death adds mid-fight starts with it (SimAdapter.StartingPowers, read from its code)",
        ["BattleFriendV1"] = "ignore: AfterAddedToRoom PowerCmd.Apply 3 of Battleworn Dummy's time limit to itself at the fight's start (on the board the first decision reads)",
        ["BattleFriendV2"] = "ignore: AfterAddedToRoom PowerCmd.Apply 3 of Battleworn Dummy's time limit to itself at the fight's start (on the board the first decision reads)",
        ["BattleFriendV3"] = "ignore: AfterAddedToRoom PowerCmd.Apply 3 of Battleworn Dummy's time limit to itself at the fight's start (on the board the first decision reads)",
        ["BowlbugEgg"] = "ignore: AfterAddedToRoom only runs MonsterModel's own (nothing)",
        ["BowlbugRock"] = "ignore: AfterAddedToRoom PowerCmd.Apply Imbalanced to itself at the fight's start (on the board the first decision reads)",
        ["BygoneEffigy"] = "ignore: AfterAddedToRoom PowerCmd.Apply Slow to itself at the fight's start (on the board the first decision reads)",
        ["Byrdonis"] = "ignore: AfterAddedToRoom PowerCmd.Apply Territorial to itself at the fight's start (on the board the first decision reads)",
        ["Chomper"] = "ignore: AfterAddedToRoom PowerCmd.Apply 2 Artifact to itself at the fight's start (on the board the first decision reads)",
        ["CorpseSlug"] = "ignore: AfterAddedToRoom PowerCmd.Apply Ravenous to itself at the fight's start (on the board the first decision reads)",
        ["CubexConstruct"] = "ignore: AfterAddedToRoom gains 13 block (CreatureCmd.GainBlock) and PowerCmd.Apply Artifact at the fight's start (on the board the first decision reads), and marks itself burrowed and listens for its HP falling, both for its looks and sound only; BeforeRemovedFromRoom stops them",
        ["Entomancer"] = "ignore: AfterAddedToRoom PowerCmd.Apply Personal Hive to itself at the fight's start (on the board the first decision reads)",
        ["Exoskeleton"] = "ignore: AfterAddedToRoom PowerCmd.Apply 9 Hard to Kill to itself at the fight's start (on the board the first decision reads)",
        ["EyeWithTeeth"] = "covered: AfterAddedToRoom PowerCmd.Apply Illusion to itself, read as it joins (SimAdapter.StartingPowers, with the Minion Illusion's AfterApplied gives it) as Fogmog's move adds it in the enemy turn (MoveSpawnAction, decision #376)",
        ["FossilStalker"] = "ignore: AfterAddedToRoom PowerCmd.Apply 3 Suck to itself at the fight's start (on the board the first decision reads)",
        ["FrogKnight"] = "ignore: AfterAddedToRoom PowerCmd.Apply Plating to itself and clears HasBeetleCharged (its conditional branch reads it as it stands) at the fight's start (on the board the first decision reads)",
        ["GasBomb"] = "covered: AfterAddedToRoom PowerCmd.Apply Minion to itself, read as it joins (SimAdapter.StartingPowers) as Living Fog's Bloat adds it: each round of its counter loop (BloatAmount, a number of its own no code writes) on its own free-slot test as it runs (decision #592), one HP, so it joins in the enemy turn after a play and in the projection, where its Explode is its next move",
        ["GlobeHead"] = "ignore: AfterAddedToRoom PowerCmd.Apply Galvanic to itself at the fight's start (on the board the first decision reads)",
        ["GremlinMerc"] = "ignore: AfterAddedToRoom PowerCmd.Apply Surprise to itself and Thievery for each player at the fight's start (on the board the first decision reads)",
        ["Guardbot"] = "ignore: AfterAddedToRoom only places it where Fabricator's summon drops it (looks)",
        ["InfestedPrism"] = "ignore: AfterAddedToRoom PowerCmd.Apply Vital Spark to itself at the fight's start (on the board the first decision reads)",
        ["Inklet"] = "ignore: AfterAddedToRoom PowerCmd.Apply Slippery to itself at the fight's start (on the board the first decision reads)",
        ["KinFollower"] = "ignore: AfterAddedToRoom PowerCmd.Apply Minion to itself at the fight's start (on the board the first decision reads)",
        ["KnowledgeDemon"] = "ignore: BeforeRemovedFromRoom only changes music",
        ["LivingShield"] = "ignore: AfterAddedToRoom PowerCmd.Apply 25 Rampart to itself at the fight's start (on the board the first decision reads)",
        ["LouseProgenitor"] = "ignore: AfterAddedToRoom PowerCmd.Apply Curl Up to itself at the fight's start (on the board the first decision reads)",
        ["MechaKnight"] = "ignore: AfterAddedToRoom PowerCmd.Apply 3 Artifact to itself at the fight's start (on the board the first decision reads)",
        ["MysteriousKnight"] = "ignore: AfterAddedToRoom PowerCmd.Apply 6 Strength and 6 Plating to itself at the fight's start (on the board the first decision reads)",
        ["Noisebot"] = "ignore: AfterAddedToRoom only places it where Fabricator's summon drops it (looks)",
        ["Ovicopter"] = "ignore: AfterAddedToRoom and BeforeRemovedFromRoom only start and stop a sound",
        ["OwlMagistrate"] = "ignore: BeforeRemovedFromRoom only stops a sound",
        ["Parafright"] = "covered: AfterAddedToRoom PowerCmd.Apply Illusion to itself, read as it joins (SimAdapter.StartingPowers, with the Minion Illusion's AfterApplied gives it) as The Obscura's move adds it in the enemy turn (MoveSpawnAction, decision #376)",
        ["PhantasmalGardener"] = "ignore: AfterAddedToRoom PowerCmd.Apply Skittish to itself at the fight's start (on the board the first decision reads)",
        ["PhrogParasite"] = "ignore: AfterAddedToRoom PowerCmd.Apply 4 Infested to itself at the fight's start (on the board the first decision reads)",
        ["PunchConstruct"] = "ignore: AfterAddedToRoom PowerCmd.Apply Artifact to itself and takes its StartingHpReduction off its HP (Creature.SetCurrentHpInternal) at the fight's start (on the board the first decision reads)",
        ["ScrollOfBiting"] = "ignore: AfterAddedToRoom PowerCmd.Apply 2 Paper Cuts to itself at the fight's start (on the board the first decision reads)",
        ["Seapunk"] = "ignore: AfterAddedToRoom only runs MonsterModel's own (nothing)",
        ["SewerClam"] = "ignore: AfterAddedToRoom PowerCmd.Apply Plating to itself at the fight's start (on the board the first decision reads)",
        ["SkulkingColony"] = "ignore: AfterAddedToRoom PowerCmd.Apply 20 Hardened Shell to itself at the fight's start (on the board the first decision reads)",
        ["SlumberingBeetle"] = "ignore: AfterAddedToRoom PowerCmd.Apply Plating and 3 Slumber to itself at the fight's start (on the board the first decision reads); the rest is its sleep's look and sound",
        ["SnappingJaxfruit"] = "ignore: AfterAddedToRoom and BeforeRemovedFromRoom only start and stop a sound",
        ["SoulNexus"] = "ignore: AfterAddedToRoom listens for its death and BeforeRemovedFromRoom clears an animation: looks only",
        ["Stabbot"] = "ignore: AfterAddedToRoom only places it where Fabricator's summon drops it (looks)",
        ["TerrorEel"] = "ignore: AfterAddedToRoom PowerCmd.Apply Shriek to itself at the fight's start (on the board the first decision reads)",
        ["TheAdversaryMkOne"] = "ignore: AfterAddedToRoom PowerCmd.Apply Artifact (0) to itself at the fight's start (on the board the first decision reads)",
        ["TheAdversaryMkTwo"] = "ignore: AfterAddedToRoom PowerCmd.Apply 1 Artifact to itself at the fight's start (on the board the first decision reads)",
        ["TheAdversaryMkThree"] = "ignore: AfterAddedToRoom PowerCmd.Apply 2 Artifact to itself at the fight's start (on the board the first decision reads)",
        ["TheForgotten"] = "ignore: AfterAddedToRoom PowerCmd.Apply Possess Speed to itself at the fight's start (on the board the first decision reads)",
        ["TheLost"] = "ignore: AfterAddedToRoom PowerCmd.Apply Possess Strength to itself at the fight's start (on the board the first decision reads)",
        ["ThievingHopper"] = "ignore: AfterAddedToRoom PowerCmd.Apply 5 Escape Artist to itself at the fight's start (on the board the first decision reads); BeforeRemovedFromRoom only stops a sound",
        ["TorchHeadAmalgam"] = "ignore: AfterAddedToRoom PowerCmd.Apply Minion to itself at the fight's start (on the board the first decision reads); OnDieToDoom only hides its torches (looks)",
        ["ToughEgg"] = "covered: AfterAddedToRoom PowerCmd.Apply Hatch to itself, read as it joins as the enemies' side's turn has it (2: decision #592, CombatState.CurrentSide given the board) as Ovicopter's Lay Eggs adds it, each of three rounds on its own free-slot test, the Minion the move then applies with it, after a play and in the projection, its HP among several a roll it joins with (SimEnemy.HpRolled, decision #593: what reads or changes it later is unknown); its HatchMove read from its code (decision #423: every power but Minion and Impaled off it, its steps on the egg itself read before it joins as Who.Itself: decision #599; its hatchling's HP a roll between bounds read from its code, never branched on: decision #593). Its hatched branch (CreatureCmd.SetMaxAndCurrentHp of a roll, MonsterMoveStateMachine.ForceCurrentState to its Nibble when it joins already hatched) is one no game code reaches with a new egg",
        ["TwoTailedRat"] = "ignore: AfterAddedToRoom only runs MonsterModel's own (nothing); its move rules' weights are read from their code (decision #411), Call for Backup's rat and count followed in the projection (decision #416), the rat after a play too, its HP a roll it joins with (decision #593)",
        ["Zapbot"] = "covered: AfterAddedToRoom PowerCmd.Apply 2 High Voltage to itself, read as it joins (SimAdapter.StartingPowers) as Fabricator's move adds it, a random bot of a set: a branch per bot before the enemy turn, in the projection (decision #379) and after a play (decision #593: its HP among several a roll it joins with, what reads or changes it later unknown); after Fabricate the projection goes on with what the branches share (decision #598: one creature whose class is a roll, its High Voltage only where every branch has one, a test of its class unknown; on later turns each candidate bot's move from its own rules, a branch each with its chance, not forecast on a row of its own: decision #599); Fabricator's next random pick after it, two bots or one, leaves the second there by a chance, each later phase worked out with it and without it (decision #601)",

        // ======== potions, enchantments, afflictions
        ["FairyInABottle"] = "covered: ShouldDie (before Lizard Tail's ShouldDieLate)/AfterPreventingDeath heals you from 0 to 30% of max HP, used up (simulator: SimPlayer.Fairies; Incoming Damage's revive row)",
        // OnPlay: acts on every play of the card, after the card's own (CardModel: EnchantmentModel.OnPlay).
        // Its EnchantDamage*, EnchantBlock* and EnchantPlayCount (decision #330): the game's damage and block math, and its play count
        // (CardModel.GetEnchantedReplayCount, which CardPlays.Count takes), called live by the adapter for each play.
        ["Adroit"] = "covered: read from its code (ReadModel, an enchantment: decision #217): OnPlay block of its Amount on every play, after the card's own; RecalculateValues sets that block to its Amount (read with it)",
        ["Corrupted"] = "covered: read from its code (ReadModel, an enchantment: decision #217): OnPlay 2 unblockable damage to its card's owner on every play (the HP a card costs); its EnchantDamageMultiplicative 1.5× on a powered attack is the game's damage math, called live",
        ["Inky"] = "covered: read from its code (ReadModel, an enchantment: decision #217): OnPlay Weak on the play's target, or every enemy for a card aimed at them all, on every play",
        ["Momentum"] = "covered: OnPlay raises the card's damage by its Amount for its later plays; its EnchantDamageAdditive is the game's math, called live, which reads it on later turns, and a replay in the same play gets it (PlayGrowth, decision #160)",
        ["Glam"] = "covered: EnchantPlayCount plays its card Times more while it isn't Disabled: the game's play count, called live (CardModel.GetEnchantedReplayCount: replay tab); AfterCardPlayed only marks it used",
        ["Goopy"] = "covered: AfterCardPlayed grows its amount, so its EnchantBlockAdditive (Amount - 1, the game's math, called live) is read through the game on later turns and a replay in the same play gets 1 more (PlayGrowth, decision #160)",
        ["Imbued"] = "ignore: AfterAutoPrePlayPhaseEntered auto-plays its card as its owner's turn starts, only while their turn number is 1 at most: the fight's first turn, before any board a simulation starts from, and a projection's next turn is the second at the earliest (HookReader: not run, decision #726)",
        ["Instinct"] = "covered: EnchantDamageMultiplicative doubles its card's powered attack damage: the game's damage math, called live",
        ["Nimble"] = "covered: EnchantBlockAdditive adds its Amount to its card's block: the game's block math, called live",
        ["Sharp"] = "covered: EnchantDamageAdditive adds its Amount to its card's powered attack damage: the game's damage math, called live",
        ["Slither"] = "covered: read from its code (ReadModel, an enchantment listening from its card's place: decision #725): AfterCardDrawn sets its own card, drawn into its owner's hand, to its NextEnergyCost roll for the fight (Rng.CombatEnergyCosts.NextInt(4), 0 to 3: RollDrawnCostStep), a branch per cost where its cost is read this turn (Simpleton's and Mummified Hand's picks, Scrape's test: SimEngine.RollDrawnCost, decision #525); costs in hand at the board read live",
        ["Spiral"] = "covered: EnchantPlayCount plays its card Times more: the game's play count, called live (CardModel.GetEnchantedReplayCount: replay tab)",
        ["TezcatarasEmber"] = "covered: EnchantDamageAdditive adds its Damage to its card's powered attack damage: the game's damage math, called live",
        ["Vigorous"] = "covered: AfterCardPlayed disables it after the first play (its EnchantDamageAdditive bonus is the game's math, called live, on later turns), so a replay in the same play loses the bonus (PlayGrowth: EnchantFirstPlayOnly, decision #160)",
        // v0.113.0: OnPlay acts on every play of the card (replays too) until AfterCardPlayed disables it
        ["Sown"] = "covered: read from its code (ReadModel, an enchantment: decision #217): OnPlay energy while Normal, after the card's own; AfterCardPlayed (beta) or OnPlay (main) disables it",
        ["Swift"] = "covered: read from its code (ReadModel, an enchantment: decision #217): OnPlay draws its amount while Normal; AfterCardPlayed (beta) or OnPlay (main) disables it; the Return tags count it from its OnPlay (ReadModel.DrawsOnPlay)",
        // Listed with the shuffle and hand-flush hooks (decision #323).
        ["PerfectFit"] = "covered: read from its code (ReadModel): ModifyShuffleOrder puts its card on top of the draw pile when the discard pile is shuffled in (not the fight's first shuffle): the simulator's shuffle (SimDrawPile.Shuffled) reads it from its code",
        ["SlumberingEssence"] = "ignore: BeforeFlush makes its card in hand cost 1 less until played as its owner's hand is flushed: a cost for the next turn, after everything a simulation reads (HookReader: it only changes card costs at the flush)",
        ["Hexed"] = "covered: read from its code (ReadModel, an affliction: decision #225): AfterCardEnteredCombat clears it from its own card entering without Hex: a card made in a simulation is profiled Hexed only while Hex is on (decision #739); its Ethereal is HexPower's keyword pass (read from its code, decision #481)",

        // ======== orbs (OrbModel's own hooks, decision #330; each read from its code: decision #214)
        ["DarkOrb"] = "covered: read from its code (ReadModel, OrbKind.Dark): Passive adds its passive value to its evoke value, BeforeTurnEndOrbTrigger runs it as its owner's turn ends; Evoke damages the hittable enemy with the least HP",
        ["FrostOrb"] = "covered: read from its code (ReadModel, OrbKind.Frost): Passive block for its owner (every player under Hibernate), BeforeTurnEndOrbTrigger runs it as its owner's turn ends; Evoke the same with its evoke value",
        ["GlassOrb"] = "covered: read from its code (ReadModel, OrbKind.Glass): Passive damages every hittable enemy and loses 1 of its value, BeforeTurnEndOrbTrigger runs it as its owner's turn ends; Evoke damages every hittable enemy",
        ["LightningOrb"] = "covered: read from its code (ReadModel, OrbKind.Lightning): Passive damages a random enemy (a branch each), BeforeTurnEndOrbTrigger runs it as its owner's turn ends; Evoke the same with its evoke value",
        ["PlasmaOrb"] = "covered: read from its code (ReadModel, OrbKind.Plasma): Passive energy, AfterTurnStartOrbTrigger runs it as its owner's turn starts; Evoke energy",

        // ======== the fight's own listeners (CombatState.IterateHookListeners, after every creature's and card's: decision #698)
        // The run's modifiers (custom runs). The rest act outside fights (map, rewards, shops, rest sites, Neow) or as a room is entered, before the
        // fight's first decision: Terminal's Plating on each player, on the board the first decision reads.
        ["Hoarder"] = "ignore: AfterCardChangedPiles clones a card added to its owner's deck (from no pile, now in the Deck pile, not itself a clone) twice into the deck (CardPileCmd.Add to PileType.Deck): the deck, not the fight's piles (as Bing Bong); main's also skips the clones it made by a set of its own",
        ["Murderous"] = "covered: read from its code (decision #695: SimAdapter.FightListenerRules): AfterCreatureAddedToCombat gives an enemy joining mid-fight 3 Strength by no one (a creature on the players' side returns), landed after the creatures' listeners as a death's spawn or a move's add joins (SimEngine.AddedToCombat), in a play's enemy turn and the Intent Forecast's later turns; its AfterRoomEntered Strength on every creature is the fight's start (on the board)",
        // A Dread act's dominion (beta only), in every fight of its act but its boss's. DominionModel's own hooks: AfterRoomEntered calls the dominion's
        // AfterEnemiesEnteredCombat with the room's enemies, AfterCreatureAddedToCombat with an enemy joining mid-fight (a player returns), and BeforeCombatStart
        // its AfterPlayersEnteredCombat once; a dominion overrides these templates or AfterRoomEntered itself. Aeonglass's, The Insatiable's, the Kin's, Lagavulin
        // Matriarch's and the Queen's override only AfterRoomEntered (each a power on every player as the fight starts, on the board, reviewed as a power), so
        // the ledger lists none of them, and their AfterCreatureAddedToCombat (DominionModel's, of a template they don't override) gives a joining enemy nothing.
        ["CeremonialBeastDominion"] = "covered: read from its code (decision #695: SimAdapter.FightListenerRules, the template call dispatched to its override): AfterEnemiesEnteredCombat gives an enemy joining mid-fight 1 Ritual by no one (DominionModel's AfterCreatureAddedToCombat calling it), landed as a death's spawn or a move's add joins (SimEngine.AddedToCombat); the room's enemies get it as the fight starts (on the board)",
        ["KaiserCrabDominion"] = "covered: read from its code (decision #695: SimAdapter.FightListenerRules, the template call dispatched to its override): AfterEnemiesEnteredCombat gives an enemy joining mid-fight 7 Plating by no one (DominionModel's AfterCreatureAddedToCombat calling it; PowerCmd.Apply's scaling for the players applied as it lands), as a death's spawn or a move's add joins (SimEngine.AddedToCombat); the room's enemies get it as the fight starts (on the board)",
        ["KnowledgeDemonDominion"] = "ignore: BeforeHandDraw, on its player's turn 1 only (PlayerCombatState.TurnNumber <= 1, alive), offers them Sloth or Amnesia to choose (CardSelectCmd.FromChooseACardScreen; the chosen card's OnChosen): before the fight's first decision, whose board reads what the pick left; a projection's next turn is never turn 1 (decision #306)",
        ["SoulFyshDominion"] = "ignore: AfterPlayersEnteredCombat, once from DominionModel's BeforeCombatStart, adds a Beckon to each player's draw pile at a random spot (CardPileCmd.AddToCombatAndPreview): before the fight's first decision, the piles the board reads holding it",
        ["TestSubjectDominion"] = "covered: read from its code (decision #695: SimAdapter.FightListenerRules, the template call dispatched to its override): AfterEnemiesEnteredCombat gives an enemy joining mid-fight 3 Strength by no one (DominionModel's AfterCreatureAddedToCombat calling it), landed as a death's spawn or a move's add joins (SimEngine.AddedToCombat); the room's enemies get it as the fight starts (on the board)",
        ["VantomDominion"] = "covered: read from its code (decision #695: SimAdapter.FightListenerRules): AfterCreatureAddedToCombat runs DominionModel's (its AfterEnemiesEnteredCombat, not overridden: nothing), then gives an enemy joining mid-fight 1 Slippery by no one, in an elite fight too (the 2 is its AfterRoomEntered's, on the room's enemies as the fight starts: on the board), landed as a death's spawn or a move's add joins (SimEngine.AddedToCombat)",
        ["WaterfallGiantDominion"] = "covered: read from its code (decision #701: SimAdapter.FightListenerRules, the template call dispatched to its override): AfterEnemiesEnteredCombat, which DominionModel's AfterCreatureAddedToCombat calls with an enemy joining mid-fight, gives it Explosive by no one unless it has Minion as it joins (the Where over the one-creature list, tested in SimEngine.AddedToCombat: its own Minion from AfterAddedToRoom keeps it off, a summoning move's lands after), of GetExplosiveAmount's number of the room's encounter (3 with several slots, else 4 weak, 7 elite, 5), worked out on the board, on the room being a CombatRoom (decided there); its own AfterRoomEntered gives the room's enemies that Explosive as the fight starts (on the board)",
    };

    /// <summary>
    /// The namespaces under MegaCrit.Sts2.Core.Models the ledger reviews: the models on creatures and cards, and the fight's own listeners
    /// (CombatState.IterateHookListeners, decision #698): the run's modifiers and a Dread act's dominion. The dominions are beta only: on main the
    /// namespace holds no class, so nothing of it is listed (decision #163).
    /// </summary>
    private static readonly string[] Folders = { "Relics", "Powers", "Cards", "Monsters", "Orbs", "Potions", "Enchantments", "Afflictions", "Modifiers", "Dread.Dominions" };

    private const string ModelsNamespace = "MegaCrit.Sts2.Core.Models.";

    /// <summary>A model class's folder as the ledger names it: its namespace past MegaCrit.Sts2.Core.Models. ("Powers", "Dread.Dominions").</summary>
    private static string FolderOf(Type type) =>
        type.Namespace is { } name && name.StartsWith(ModelsNamespace, StringComparison.Ordinal) ? name[ModelsNamespace.Length..] : type.Namespace ?? "";

    /// <summary>
    /// What an enchantment or affliction does on every play of its card, after the card (CardModel: EnchantmentModel.OnPlay,
    /// AfflictionModel.OnPlay): reviewed like a hook (a card's own OnPlay is what its program reads). Kept in step with
    /// scripts/coverage-ledger.mjs.
    /// </summary>
    private static readonly string[] OnCardHooks = { "OnPlay" };

    private static bool OnCard(Type type) => typeof(EnchantmentModel).IsAssignableFrom(type) || typeof(AfflictionModel).IsAssignableFrom(type);

    private static Dictionary<Type, Entry>? _byType;

    /// <summary>The running game's classes against the ledger (built once).</summary>
    /// <remarks>Keyed by type: two classes can share a name in different folders (Pael's Legion the relic and the monster).</remarks>
    public static IReadOnlyDictionary<Type, Entry> ByType => _byType ??= Build();

    private static Dictionary<Type, Entry> Build()
    {
        var hookSet = Hooks.ToHashSet();
        var onCardSet = hookSet.Concat(OnCardHooks).ToHashSet();
        var ledger = Generated.ToDictionary(folderType => (folderType.Folder, folderType.Type), folderType => folderType);
        // Main's hooks where they differ from beta's (one DLL serves both branches, decision #163): either set is the reviewed one.
        var onMain = GeneratedMain.ToDictionary(folderType => (folderType.Folder, folderType.Type), folderType => folderType.Hooks);
        var result = new Dictionary<Type, Entry>();
        foreach (var type in ModelTypes())
        {
            string hooks;
            try
            {
                hooks = string.Join(",", type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(method => (OnCard(type) ? onCardSet : hookSet).Contains(method.Name) && method.IsVirtual && method.GetBaseDefinition().DeclaringType != type)
                    .Select(method => method.Name).Distinct().OrderBy(name => name, StringComparer.Ordinal));
            }
            catch
            {
                continue;
            }
            var key = (FolderOf(type), type.Name);
            var known = ledger.TryGetValue(key, out var folderType);
            if (!known && hooks.Length == 0) continue;
            Entry entry;
            if (!known) entry = new Entry(type.Name, Status.New, "not in the ledger (new in this game version?)", hooks);
            else if (folderType.Hooks != hooks && !(onMain.TryGetValue(key, out var mainHooks) && mainHooks == hooks))
                entry = new Entry(type.Name, Status.Changed, $"hooks were {folderType.Hooks}, now {hooks}", hooks);
            else if (Reviewed.TryGetValue(type.Name, out var why))
                entry = new Entry(type.Name, why.StartsWith("gap:", StringComparison.Ordinal) ? Status.Gap : why.StartsWith("covered:", StringComparison.Ordinal) ? Status.Covered : Status.Ignored, why, hooks);
            else entry = new Entry(type.Name, Status.Unreviewed, "not reviewed", hooks);
            result[type] = entry;
        }
        return result;
    }

    /// <summary>The game's model classes the coverage check and the audits read (relics, powers, cards...).</summary>
    public static IEnumerable<Type> ModelTypes()
    {
        var all = Procs.Programs.GameClasses.On(typeof(AbstractModel).Assembly);
        return all.Where(type => type is { IsAbstract: false, IsClass: true } && typeof(AbstractModel).IsAssignableFrom(type)
                              && Folders.Any(folder => type.Namespace == ModelsNamespace + folder));
    }

    /// <summary>
    /// Earlier game versions players still run whose coverage was reviewed before the ledger moved on (decision #125): not
    /// reported as a version the coverage wasn't checked against. v0.113.0, the first beta build (patched to v0.113.1), was reviewed in 0.31.29, and
    /// v0.113.1 until beta moved to v0.114.0, and v0.114.0 until it moved to v0.115.0 (the rules that changed there are told from the running game's
    /// code: BranchRules, read models). Main's (SupportedVersions.Main) and the one before it, v0.111.0 (code-identical to v0.111.1), too.
    /// </summary>
    internal static readonly string[] ReviewedGameVersions = { "v0.114.0", "v0.113.1", "v0.113.0", "v0.111.0", SupportedVersions.Main };

    /// <summary>Whether the coverage was checked against this game version: the ledger's, or one reviewed before it.</summary>
    internal static bool ReviewedVersion(string game) =>
        ReviewedGameVersions.Append(LedgerGameVersion).Any(version => System.Text.RegularExpressions.Regex.IsMatch(game, @"(^|[^0-9.])v?" + System.Text.RegularExpressions.Regex.Escape(version.TrimStart('v')) + @"($|[^0-9])"));

    /// <summary>One summary line at load: the game's version against the ledger's, and the counts.</summary>
    public static void LogSummary(ModLog log, Sts2Mods.Core.Diagnostics.ErrorReporter? reporter)
    {
        try
        {
            var game = SafeGameVersion();
            var byStatus = ByType.Values.GroupBy(entry => entry.Status).ToDictionary(status => status.Key, status => status.ToList());
            int CountOf(Status status) => byStatus.TryGetValue(status, out var entries) ? entries.Count : 0;
            log.Detail($"[coverage] game {game}, ledger {LedgerGameVersion}: {ByType.Count} classes with combat hooks; covered {CountOf(Status.Covered)}, ignored {CountOf(Status.Ignored)}, " +
                     $"known gaps {CountOf(Status.Gap)}, unreviewed {CountOf(Status.Unreviewed)}, new {CountOf(Status.New)}, changed {CountOf(Status.Changed)}.");
            foreach (var status in new[] { Status.New, Status.Changed, Status.Unreviewed })
                if (byStatus.TryGetValue(status, out var otherEntries))
                    log.Detail($"[coverage] {status.ToString().ToLowerInvariant()}: {string.Join(", ", otherEntries.Select(entry => entry.Type))}");
            foreach (var entry in CardCoverage.Issues)
                log.Detail($"[coverage] card code: {entry.Key}: {string.Join("; ", entry.Value)}");
            if (!string.IsNullOrEmpty(game) && !ReviewedVersion(game))
            {
                log.Warn($"[coverage] the game ({game}) isn't the version the mod's coverage was checked against ({LedgerGameVersion}): " +
                         "new or changed mechanics are reported as they show up.");
                reporter?.Mismatch("coverage", $"Game version {game} differs from the coverage ledger ({LedgerGameVersion})",
                    new[] { "coverage", "game-version", game },
                    $"The mod's coverage ledger was generated from {LedgerGameVersion}; the game is {game}. Rerun scripts/decompile.ps1 and scripts/coverage-ledger.mjs, then review new and changed classes.");
            }
        }
        catch (Exception ex)
        {
            log.Warn($"[coverage] couldn't check coverage: {ex.Message}");
            Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, "coverage-summary");
        }
    }

    public static string SafeGameVersion()
    {
        try { return MegaCrit.Sts2.Core.Nodes.NGame.GetGameVersion() ?? ""; }
        catch { return ""; }
    }
}

/// <summary>
/// The game versions the mod is reviewed for, one per Steam branch (decision #170): beta's is the coverage ledger's (generated from the beta
/// decompile, which the mod is written for: decision #163), main's is set once docs/DEVELOPMENT.md "When main updates" is done. The branch
/// checks (GameBranchTests) fail when either decompile, or the installed game, is a build these don't name, so a new build on either branch
/// can't go unreviewed. Players still on an older build of a branch aren't supported apart from it.
/// </summary>
internal static class SupportedVersions
{
    public const string Beta = CoverageLedger.LedgerGameVersion;
    public const string Main = "v0.111.1";
}

/// <summary>
/// Watches fights for game classes the ledger flags (new, changed, unreviewed, or a known gap) and
/// for cards whose code does something the mod doesn't count. Each is logged once per session;
/// unexpected ones are also reported (grouped by class).
/// </summary>
public sealed class CoverageWatch : IFeature, IFrameFeature
{
    private readonly QolContext _ctx;

    public CoverageWatch(QolContext ctx) => _ctx = ctx;

    public string Id => "coverage-watch";
    public string DisplayName => "Coverage Audit (log only)";
    public bool EnabledByDefault => true;

    private readonly HashSet<Type> _checked = new();
    private bool _summarized;
    // The ledger and the card-code scan read the whole game assembly once: on a worker thread, so
    // loading the game doesn't hitch. Nothing is checked until they're done.
    private Task? _building;
    private List<string>? _catalogProblems;
    private readonly HashSet<string> _unknownTabs = new();

    public void Apply(Harmony harmony)
    {
    }

    public void Attach(OverlayHost host)
    {
    }

    public void OnFrame(OverlayHost host)
    {
        _building ??= Task.Run(() =>
        {
            _ = CoverageLedger.ByType;
            _ = CardCoverage.Issues;
            _catalogProblems = CatalogCheck.Problems(ModEntry.Features.States.Keys);
            CodeIndex.Prewarm(CoverageLedger.ModelTypes());
        });
        if (!_building.IsCompleted) return;
        if (!_summarized)
        {
            _summarized = true;
            if (_building.IsFaulted && _building.Exception?.GetBaseException() is { } buildError)
            {
                ModEntry.Log.Warn($"[coverage] couldn't build the ledger: {buildError.Message}");
                Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(buildError, "coverage-build");
            }
            CoverageLedger.LogSummary(ModEntry.Log, Sts2Mods.Core.Diagnostics.ErrorReporter.Instance);
            foreach (var problem in _catalogProblems ?? new List<string>())
            {
                // Logged only: tests/SpireQoL.Catalog.Tests runs the same check before every release (decision #46).
                ModEntry.Log.Warn($"[coverage] settings: {problem}");
            }
        }
        // Tab kinds shown in play that the catalog doesn't describe (the menu lists them under "Other"); looked at when one is added.
        if (_ctx.Settings.Tabs.Count != _tabsLookedAt)
        {
            _tabsLookedAt = _ctx.Settings.Tabs.Count;
            foreach (var key in _ctx.Settings.Tabs.Keys)
            {
                if (key.EndsWith(":*", StringComparison.Ordinal) || SettingsCatalog.IsKnownTabKey(key) || !_unknownTabs.Add(key)) continue;
                Unexpected(key, "tab-not-in-catalog", "a tab kind was shown that the settings catalog doesn't describe.");
            }
        }
        var me = Sts2State.Me;
        var combat = Sts2State.Combat;
        if (me == null || combat == null) return;
        // What's in the fight changes only with the board (the probe, decision #130): looked at again then, by index (a dev review: this
        // rebuilt the game's creature list every frame).
        var probe = BoardProbe.Hash(me, combat);
        if (probe == _lookedAt) return;
        _lookedAt = probe;
        var relics = me.Relics;
        for (var i = 0; i < relics.Count; i++) Check(relics[i]);
        CheckAll(combat.Allies);
        CheckAll(combat.Enemies);
        var hand = Sts2State.Hand(me);
        for (var i = 0; i < hand.Count; i++)
        {
            Check(hand[i]);
            if (hand[i].Enchantment != null) Check(hand[i].Enchantment!);
            if (hand[i].Affliction != null) Check(hand[i].Affliction!);
        }
        var orbs = me.PlayerCombatState?.OrbQueue?.Orbs;
        if (orbs != null) for (var i = 0; i < orbs.Count; i++) Check(orbs[i]);
        // The fight's own listeners (the run's modifiers, a Dread act's dominion: decision #698), set as the fight starts: looked at once a fight.
        if (!_listenersLookedAt.TryGetTarget(out var lookedAt) || !ReferenceEquals(combat, lookedAt))
        {
            _listenersLookedAt.SetTarget(combat);
            var modifiers = combat.Modifiers;
            for (var i = 0; i < modifiers.Count; i++) Check(modifiers[i]);
            if (DominionOf?.Invoke(combat) is { } dominion) Check(dominion);
        }
    }

    /// <summary>A Dread act's dominion in the fight (CombatState.Dominion, beta only: decision #163); main has none.</summary>
    private static readonly Func<MegaCrit.Sts2.Core.Combat.CombatState, AbstractModel?>? DominionOf = BetaOnly.Gate<Func<MegaCrit.Sts2.Core.Combat.CombatState, AbstractModel?>>(Dominion);

    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static AbstractModel? Dominion(MegaCrit.Sts2.Core.Combat.CombatState combat) => combat.Dominion;

    private int _tabsLookedAt = -1, _lookedAt;
    // Weak: the last fight isn't kept alive for this.
    private readonly WeakReference<object> _listenersLookedAt = new(new object());

    private void CheckAll(IReadOnlyList<MegaCrit.Sts2.Core.Entities.Creatures.Creature> creatures)
    {
        for (var i = 0; i < creatures.Count; i++)
        {
            var powers = creatures[i].Powers;
            for (var j = 0; j < powers.Count; j++) Check(powers[j]);
            if (creatures[i].Monster is { } monster) Check(monster);
        }
    }

    private void Check(AbstractModel model)
    {
        var type = model.GetType();
        if (!_checked.Add(type)) return;
        try
        {
            var log = ModEntry.Log;
            if (CoverageLedger.ByType.TryGetValue(type, out var entry))
            {
                switch (entry.Status)
                {
                    case CoverageLedger.Status.Gap:
                        log.Detail($"[coverage] known gap in this fight: {type.Name} ({entry.Note})");
                        break;
                    case CoverageLedger.Status.Unreviewed or CoverageLedger.Status.New or CoverageLedger.Status.Changed:
                        Unexpected(type.Name, entry.Status.ToString().ToLowerInvariant(), $"{entry.Note}. Combat hooks: {entry.Hooks}.");
                        break;
                }
            }
            if (model is RelicModel) CheckRelicTracking(type);
            if (CardCoverage.Issues.TryGetValue(type.Name, out var all))
            {
                // Issues about teammates only count in a fight with other players.
                var withTeammates = Sts2State.Combat?.Players.Count > 1;
                var issues = all.Where(issue => withTeammates || !issue.StartsWith(CardCoverage.TeammatesOnly, StringComparison.Ordinal)).ToList();
                if (issues.Count > 0)
                    Unexpected(type.Name, "card-code", $"its code does what the mod doesn't count: {string.Join("; ", issues)}.");
            }
        }
        catch (Exception ex)
        {
            ModEntry.Log.Warn($"[coverage] check failed for {type.Name}: {ex.Message}");
            Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(ex, "coverage-check");
        }
    }

    /// <summary>
    /// Goal 2: a relic that can affect a fight has a tab, a tracker row or a reviewed reason
    /// (RelicTracking). A relic the ledger doesn't list is checked by its hooks (new in a game update).
    /// </summary>
    private static void CheckRelicTracking(Type type)
    {
        CheckRelicChoices(type);
        CheckRelicCards(type);
        CheckRelicRooms(type);
        var name = type.Name;
        var listed = CoverageLedger.RelicFightHooks.Any(relicFightHook => relicFightHook.Type == name);
        if (!listed)
        {
            var outOfCombat = CoverageLedger.OutOfCombatHooks.ToHashSet();
            // Hooks are AbstractModel's public virtuals, as scripts/coverage-ledger.mjs reads them; its protected ones
            // (DeepCloneFields, AfterCloned) are model copying, not hooks (Yummy Cookie only changes its icon there).
            var fight = type.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly)
                .Where(method => method.IsVirtual && !method.IsSpecialName && method.GetBaseDefinition() is { IsPublic: true } otherMethod && otherMethod.DeclaringType != type && otherMethod.DeclaringType?.Name == "AbstractModel"
                            && !outOfCombat.Contains(method.Name))
                .Select(method => method.Name).Distinct().ToList();
            if (fight.Count == 0) return;
            Unexpected(name, "relic-new", $"a relic the tracking review doesn't list (new in this game version?) with fight hooks: {string.Join(", ", fight)}.");
            return;
        }
        if (SettingsCatalog.Sources.Any(sourceEntry => sourceEntry.Type == name && (sourceEntry.Tag != null || sourceEntry.Tracker != null))) return;
        if (SpireQoL.Data.RelicSpecs.For(name) != null) return;
        if (RelicTracking.Reasons.TryGetValue(name, out var why))
        {
            if (why.StartsWith("gap:", StringComparison.Ordinal)) ModEntry.Log.Detail($"[coverage] known tracking gap in this fight: {name} ({why})");
            return;
        }
        Unexpected(name, "relic-untracked", "a relic that can affect fights with no tab, no tracker row and no reviewed reason (RelicTracking).");
    }

    /// <summary>
    /// Goal 3: a relic that changes a choice outside combat (a hook in Diagnostics/ChoiceHooks.txt) has a
    /// Run Reminders rule (Data/ChoiceReminders) or a reviewed reason (RelicChoiceTracking). Read from the
    /// relic's own overrides, so relics new in a game update are caught too.
    /// </summary>
    private static void CheckRelicChoices(Type type)
    {
        var name = type.Name;
        if (SpireQoL.Data.ChoiceReminders.For(name) != null || RelicChoiceTracking.Reasons.ContainsKey(name)) return;
        var choice = CoverageLedger.ChoiceHooks.ToHashSet();
        var hooks = type.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(method => method.IsVirtual && method.GetBaseDefinition().DeclaringType != type && choice.Contains(method.Name))
            .Select(method => method.Name).Distinct().ToList();
        if (hooks.Count == 0) return;
        Unexpected(name, "relic-choice-unreviewed", $"a relic that changes choices outside combat with no reminder rule and no reviewed reason (RelicChoiceTracking): {string.Join(", ", hooks)}.");
    }

    /// <summary>Hooks where a relic changes or boosts certain cards (docs/CARD_ODDS.md): read for a test of the card.</summary>
    internal static readonly string[] CardHooks =
    {
        "TryModifyCardBeingAddedToDeck", "TryModifyCardBeingAddedToDeckLate", "TryModifyCardRewardOptions", "TryModifyCardRewardOptionsLate",
        "ModifyMerchantCardCreationResults", "ModifyDamageAdditive", "ModifyDamageMultiplicative", "ModifyBlockAdditive", "ModifyBlockMultiplicative",
    };

    /// <summary>What a hook reads when it tests a card: its tags, type, upgrade, enchantment, rarity, keywords or cost, or an enchantment's own check.</summary>
    private static readonly HashSet<string> CardTests = new()
    {
        "CardModel.get_Tags", "CardModel.get_Type", "CardModel.get_IsUpgraded", "CardModel.get_IsUpgradable", "CardModel.get_CurrentUpgradeLevel",
        "CardModel.get_Enchantment", "CardModel.get_Rarity", "CardModel.get_Keywords", "CardModel.get_EnergyCost", "EnchantmentModel.CanEnchant",
        "EggRelicHelper.UpgradeValidCards",
    };

    /// <summary>
    /// A relic whose card hooks (<see cref="CardHooks"/>) test a card has a card rule (Data/CardAffinity) or a reviewed reason
    /// (CardAffinity.Reviewed): Run Reminders shows it beside event options only when a card it applies to can come up.
    /// Read from the relic's own overrides' code, so relics new in a game update are caught too.
    /// </summary>
    internal static List<string> CardTestingHooks(Type type)
    {
        var hooks = new List<string>();
        foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (!method.IsVirtual || method.GetBaseDefinition().DeclaringType == type || !CardHooks.Contains(method.Name)) continue;
            List<CodeInstruction> code;
            try { code = SpireQoL.Diagnostics.GameCode.Instructions(method); } catch { continue; }
            if (code.Any(codeInstruction => codeInstruction.operand is MethodBase otherMethod && otherMethod.DeclaringType != null
                    && (CardTests.Contains(otherMethod.DeclaringType.Name + "." + otherMethod.Name)
                        || (otherMethod.Name == "CanEnchant" && typeof(EnchantmentModel).IsAssignableFrom(otherMethod.DeclaringType)))))
                hooks.Add(method.Name);
        }
        return hooks;
    }

    /// <summary>
    /// Hooks that change the map or a kind of room by themselves (docs/PATHING.md): overriding one is a room test. The room reading's table
    /// (Data/RoomReadings: the rest site's, the shop's, what a ? can be, a chest, the map's own).
    /// </summary>
    internal static IReadOnlySet<string> MapHooks => SpireQoL.Data.RoomReadings.MapHookNames;

    /// <summary>
    /// Pathing (docs/PATHING.md, decision #65): the hooks of a relic or card that act on a kind of room. A map hook it overrides, or an
    /// override whose code (async bodies and lambdas included) reads a room's type (AbstractRoom.RoomType, an encounter's RoomType,
    /// MapPoint.PointType) or tests a room's class (`room is MerchantRoom`). Each is "Hook: what it reads", for the review in
    /// the room reading (Data/RoomReadings, decision #374), which reads each one. Read from the compiled code apart from the reading, so new ones are caught.
    /// </summary>
    internal static List<string> RoomTestingHooks(Type type)
    {
        var found = new List<string>();
        foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (!method.IsVirtual || method.GetBaseDefinition().DeclaringType == type || method.IsSpecialName) continue;
            if (MapHooks.Contains(method.Name)) { found.Add(method.Name + ": map hook"); continue; }
            var reads = new SortedSet<string>();
            foreach (var code in BodiesOf(method, type))
            {
                foreach (var codeInstruction in code)
                {
                    if (codeInstruction.operand is MethodBase otherMethod && otherMethod.DeclaringType != null
                        && ((otherMethod.Name == "get_RoomType" && (typeof(MegaCrit.Sts2.Core.Rooms.AbstractRoom).IsAssignableFrom(otherMethod.DeclaringType) || typeof(EncounterModel).IsAssignableFrom(otherMethod.DeclaringType)))
                            || (otherMethod.Name == "get_PointType" && otherMethod.DeclaringType.Name == "MapPoint")))
                        reads.Add(otherMethod.DeclaringType.Name + "." + otherMethod.Name[4..]);
                    if ((codeInstruction.opcode == System.Reflection.Emit.OpCodes.Isinst || codeInstruction.opcode == System.Reflection.Emit.OpCodes.Castclass) && codeInstruction.operand is Type otherType
                        && typeof(MegaCrit.Sts2.Core.Rooms.AbstractRoom).IsAssignableFrom(otherType) && otherType != typeof(MegaCrit.Sts2.Core.Rooms.AbstractRoom))
                        reads.Add("is " + otherType.Name);
                }
            }
            if (reads.Count > 0) found.Add(method.Name + ": " + string.Join(", ", reads));
        }
        return found;
    }

    /// <summary>A method's code, its async state machine's and the lambdas it points at (one level), as Harmony reads them.</summary>
    private static IEnumerable<List<CodeInstruction>> BodiesOf(MethodInfo method, Type owner)
    {
        var bodies = new List<List<CodeInstruction>>();
        void Add(MethodBase otherMethod) { try { bodies.Add(SpireQoL.Diagnostics.GameCode.Instructions(otherMethod)); } catch { } }
        Add(method);
        if (method.GetCustomAttribute<System.Runtime.CompilerServices.AsyncStateMachineAttribute>()?.StateMachineType is { } type
            && type.GetMethod(nameof(System.Runtime.CompilerServices.IAsyncStateMachine.MoveNext), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is { } moveNext)
            Add(moveNext);
        foreach (var lambda in bodies.ToList().SelectMany(codeInstructions => codeInstructions).Where(codeInstruction => codeInstruction.opcode == System.Reflection.Emit.OpCodes.Ldftn).Select(codeInstruction => codeInstruction.operand)
                     .OfType<MethodInfo>().Where(otherMethod => otherMethod.DeclaringType == owner || otherMethod.DeclaringType?.DeclaringType == owner).Distinct())
            Add(lambda);
        return bodies;
    }

    /// <summary>
    /// Pathing (decisions #65, #374): every hook of a relic's that acts on a kind of room is read by its room reading (Data/RoomReadings), with nothing
    /// in it unread.
    /// </summary>
    private static void CheckRelicRooms(Type type)
    {
        var name = type.Name;
        var reading = SpireQoL.Data.RoomReadings.For(name);
        var unread = RoomTestingHooks(type).Where(hook => reading == null || !reading.Hooks.Contains(hook[..hook.IndexOf(':')])).ToList();
        var gaps = reading?.Notes.Where(note => note.Contains("? ", StringComparison.Ordinal)).ToList() ?? new List<string>();
        if (unread.Count == 0 && gaps.Count == 0) return;
        Unexpected(name, "relic-room-unreviewed", $"a relic whose hooks act on a kind of room, not read by its room reading (Data/RoomReadings): {string.Join("; ", unread.Concat(gaps))}.");
    }

    private static void CheckRelicCards(Type type)
    {
        var name = type.Name;
        if (SpireQoL.Data.CardAffinity.For(name) != null || SpireQoL.Data.CardAffinity.Reviewed.ContainsKey(name)) return;
        var hooks = CardTestingHooks(type);
        if (hooks.Count == 0) return;
        Unexpected(name, "relic-card-unreviewed", $"a relic whose hooks test a card, with no card rule and no reviewed reason (CardAffinity): {string.Join(", ", hooks)}.");
    }

    private static void Unexpected(string type, string kind, string details)
    {
        ModEntry.Log.Warn($"[coverage] unexpected in this fight: {type} ({kind}): {details}");
        Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("coverage", $"Coverage: {type} ({kind})", new[] { "coverage", kind, type },
            $"{type} showed up in a fight. {details}\nGame {CoverageLedger.SafeGameVersion()}, ledger {CoverageLedger.LedgerGameVersion}. " +
            "Review it against the decompile: add a rule, or a reason in CoverageLedger.Reviewed.",
            tags: new Dictionary<string, string> { ["check"] = kind, ["source"] = type });
    }
}
