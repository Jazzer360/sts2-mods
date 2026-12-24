using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Each model read from the game's code (decision #195) against the hand-written model it replaced (HandWrittenModels.cs, kept as it was): every
/// hook either answers, called the same way on the same boards (the owner you, a teammate or an enemy; plays of every type, cost and owner, their cards
/// carrying every tag and flag the readers test: decision #493;
/// every card event for you and for another; powers landing of each kind from each applier; damage and block of every dealer, target, kind and
/// source), must leave the same branches (each one's state key, weight and play log) or return the same number. A difference the read model
/// makes on purpose (it follows a line of the game's code the hand-written one left out) is reviewed below with that line, and nothing else is.
/// </summary>
public class ReadModelParityTests
{
    /// <summary>
    /// The simulator's own models with no game class by their name, folded into the read model of the class whose state they kept apart (decision #477:
    /// ImpaledPowerOther, a teammate's arrows in an enemy, now each applier's copy of Impaled): no read model of their name to compare them with; that
    /// class's own parity recording holds what they did (ImpaledParityTests).
    /// </summary>
    private static readonly Dictionary<string, string> FoldedInto = new(StringComparer.Ordinal) { ["ImpaledPowerOther"] = PowerId.Impaled.Name };

    private static readonly Dictionary<string, SimModel> HandWritten = typeof(ReadModelParityTests).Assembly.GetTypes()
        .Where(type => type.Namespace == typeof(HandWritten.StrengthPower).Namespace && !type.IsAbstract && typeof(SimModel).IsAssignableFrom(type))
        .Select(type => (SimModel)Activator.CreateInstance(type)!).Where(model => !FoldedInto.ContainsKey(model.Name)).ToDictionary(model => model.Name, StringComparer.Ordinal);

    /// <summary>
    /// Crossings reviewed (a read model's tab is crossed by whose side it helps: decision #198): the model, and why its crossing differs from the
    /// hand-written one's on the owners the game gives it. Held to differing (EveryReviewedDifferenceIsOne).
    /// </summary>
    private static readonly Dictionary<string, string> ReviewedCrossing = new(StringComparer.Ordinal)
    {
        ["SneakyPower"] = "its block on another player's Attack helps its owner, a player (the owner board): your side, a plain tab, where the hand-written model's was crossed on the enemy it wrongly acted on (a fix)",
    };

    /// <summary>Classes whose settings row was taken out since their conversion (the owner's call): no tab; what they do is compared as before.</summary>
    private static readonly Dictionary<string, string> RemovedTabs = new(StringComparer.Ordinal)
    {
        ["BiiigHug"] = "its settings row taken out (decision #263, the owner's call: the Soot it makes on a shuffle never makes a shuffle worth avoiding): no tab, its Soot simulated as before",
    };

    /// <summary>
    /// Classes whose tab the game's code changed since their hand-written model was frozen: the read model's tab, its own log's kind, where the
    /// hand-written one was judged on the turn's outcome (its other differences reviewed hook by hook, in Reviewed); what they do is compared as before.
    /// </summary>
    private static readonly Dictionary<string, TabKind> ChangedByTheGame = new(StringComparer.Ordinal)
    {
        ["CompostPower"] = TabKind.Energy, // v0.115.0: its energy on every death, not a kill reward (Reviewed: CompostPower.AfterDeath)
    };

    /// <summary>
    /// Classes given a settings row since their conversion whose tab is the read model's own log (its commands' kind): new where the hand-written model
    /// had none (IterationTabTests holds it to its code); what they do is compared as before.
    /// </summary>
    private static readonly Dictionary<string, TabKind> NewLogTabs = new(StringComparer.Ordinal)
    {
        ["IterationPower"] = TabKind.Draw, // its draws on the play that draws your first Status this turn (decision #297, the owner's call)
    };

    /// <summary>
    /// Classes given a settings row since their conversion (decision #244, the owner's call): their tab is new, judged on the turn's outcome where the
    /// hand-written model had none (BonusTabRowTests holds it to their code); what they do is compared as before.
    /// </summary>
    private static readonly Dictionary<string, string> NewTabs = new(StringComparer.Ordinal)
    {
        ["AsleepPower"] = "decision #307: crossed where the play makes its next move an attack and ending the turn now doesn't (WakeTabParityTests holds the change), where the hand-written model crossed any HP through its block",
        ["SlumberPower"] = "decision #307: as Asleep's, where the hand-written model crossed a play whose own hits took its last stack",
        ["Orichalcum"] = "its block as your turn ends with none: a crossed tab on a play that gives you block",
        ["FakeOrichalcum"] = "as Orichalcum's",
        ["CloakClasp"] = "its block per card in hand as your turn ends: a crossed tab on a play that leaves fewer (off by default)",
        ["ObsidianVice"] = "its damage per card in hand as your turn ends: a crossed tab on a play that leaves fewer (off by default)",
        ["ScreamingFlagon"] = "its damage as your turn ends with an empty hand: a plain tab on a play that empties it",
        ["HailstormPower"] = "its damage as your turn ends with a Frost orb: plain on a play that channels your first, crossed on one that evokes your last",
    };

    /// <summary>
    /// Classes whose crossed tab is judged on the turn's outcome since their conversion (decision #483, the owner's call of 2026-12-02): its bonus as the
    /// players' turn is over in each outcome against ending it now, where the hand-written model's tab fired on the play that turned the relic off. Its
    /// tab, how the play check sees it and its crossing aren't the hand-written model's; its own parity recording holds the tabs (each class's reviewed
    /// differences there are the boards where what follows the play changes it), and what it does is compared as before.
    /// </summary>
    private static readonly Dictionary<string, string> JudgedOnTheTurnsOutcome = new(StringComparer.Ordinal)
    {
        ["ArtOfWar"] = "decision #512: its next turn's energy as your turn is over (AfterEnergyReset's GainEnergy on !AnyAttacksPlayedLastTurn, which AfterSideTurnEnd sets from AnyAttacksPlayedThisTurn), crossed where the play leaves it unpaid in some outcome; ArtOfWarRippleBasinParityTests holds the tabs, flags and damage on 300 generated fights",
        ["RippleBasin"] = "decision #512: its block as your turn ends (BeforeSideTurnEnd's GainBlock on no Attack of its owner's in the fight's log this turn), crossed where the play leaves it unpaid in some outcome; ArtOfWarRippleBasinParityTests holds the tabs, flags and damage on 300 generated fights",
        ["PaelsEye"] = "decision #486: its extra turn as your turn is over (its ShouldTakeExtraTurnEarly while unused, part of the last players' turn and with no card of yours played this turn that isn't an auto-play, Whispering Earring's turn 1 counting as played), crossed where the play leaves you without it in some outcome; PaelsEyeParityTests holds the tabs, hands, extra turns, block and damage on 300 generated fights",
        ["PaelsTears"] = "decision #485: its next turn's energy as your turn is over (AfterSideTurnStart's GainEnergy on the HadLeftoverEnergy its BeforeSideTurnEnd keeps from your energy then), crossed where the play leaves it unpaid in some outcome; PaelsTearsParityTests holds the tabs, energy and damage on 300 generated fights",
        ["Pocketwatch"] = "decision #484: its next turn's draws as your turn is over (ModifyHandDraw's count + Cards while its count this turn, last turn's then, is within CardThreshold), crossed where the play leaves them unpaid in some outcome; PocketwatchParityTests holds the tabs, counts and damage on 300 generated fights",
    };

    /// <summary>
    /// Differences reviewed: "Model.Hook"â†’ the game's line the read model follows and the hand-written one didn't, and why it changes no
    /// prediction (or which, a fix).
    /// </summary>
    private static readonly Dictionary<string, string> Reviewed = new(StringComparer.Ordinal)
    {
        ["UnceasingTop.AfterHandEmptied"] = "Flash() and CardPileCmd.Draw(choiceContext, player) in its owner's auto-pre-play, play and auto-post-play phases: the same draw, its firing's data the cards it drew (its draw tab's tally, SimEngine.TallyFor), where the hand-written trigger kept none. Its row shows the tab with no number (TabShows.Unnumbered, decision #573), so nothing shown changes; HandEmptiedParityTests holds the two to the same tabs, hands, piles and draws on 300 generated fights",
        ["ChemicalX.BeforeCardPlayed"] = "Flash() on its owner's card that costs X energy or X stars, each play of it: its flash log, and no firing logged there (decision #489): it acts where its X pass changes the X of the card played (SimEngine.XPassesActed, its ModifyXValue's scenarios), where the hand-written model logged a firing in BeforeCardPlayed on the first play only; ChemicalXParityTests holds the two to the same tabs on 300 generated fights",
        ["ChemicalX.ModifyXValue"] = "originalValue + Increase on its owner's card (decision #489): the X a play's program uses is the game's, read live through Hook.ModifyXValue, so the pass only says whether it acts on the play (SimEngine.XPassesActed), where the hand-written model had no pass",
        ["PaelsEye.BeforeCardPlayed"] = "base.Status = RelicStatus.Normal on its owner's first card that isn't an auto-play: only what the game shows (no program reads its Status), and no firing logged: its crossed tab is its extra turn judged on the turn's outcome (decision #486), where the hand-written model logged one there (and missed a card after an auto-play: PaelsEyeParityTests)",
        ["PaelsEye.BeforeSideTurnEndEarly"] = "the loop exhausting its owner's whole hand (ExhaustHandStep) on its own fields and the fight's log (unused, part of the last players' turn, no card played this turn that isn't an auto-play), which the harness's board doesn't seed (WasOwnerPartOfLastPlayerTurn 0, the log's question not asked), where the hand-written model read its Data's armed bit: PaelsEyeParityTests holds the two to the same hands, block and damage on 300 generated fights seeded each way",
        ["PaelsEye.ShouldTakeExtraTurnEarly"] = "its code's answer on its own fields and the fight's log, as its BeforeSideTurnEndEarly's review: PaelsEyeParityTests holds the two to the same extra turns on 300 generated fights",
        ["Pocketwatch.AfterCardPlayed"] = "_cardsPlayedThisTurn++ on its owner's card: the same count (its own field, which the board's key holds as the hand-written model's amount did), and no firing logged: its crossed tab is judged on the turn's outcome (decision #484), where the hand-written model logged one on the play that took the count past its limit",
        ["SmoggyPower.ShouldPlay"] = "if (card.Owner != base.Owner.Player) return true; return !(card.Affliction is Smog): an auto-play of its owner's Smog card doesn't play (decision #475: SimEngine.ShouldPlay, the card's affliction as read or as a loop of its AfterCardPlayed gave its owner's Skills), where the hand-written model let it play. SimSmogTests holds what that changes; SmoggyParityTests holds the rest to the same tabs, block and damage on 300 generated fights",
        ["BurningSticks.AfterCardEvent"] = "card.Type == CardType.Skill on an exhaust whose card the event doesn't name: unknown (decision #445), where the hand-written model took it as no Skill. Every exhaust the simulation makes names its card where it's known (the card played, a pick's, a roll's, your whole hand's, an Ethereal card's as the turn ends); one left unnamed (a filtered take of no one type, Pael's Eye's hand) is a card the hand-written model guessed at",
        // A card made whose class the simulation doesn't read (decision #685): its pool's answer where every card of it gives the same one, unknown where they
        // differ or no pool is read, where the hand-written models took a card of no class as neither a Status nor a Sadness. The harness's made card names no
        // card and no pool: unknown. MadeCardEventTests holds what a pool settles.
        ["SmokestackPower.AfterCardEvent"] = "card.Type == CardType.Status && creator == base.Owner: of a card made whose class and pool aren't read, unknown (decision #685), where the hand-written model took it as no Status",
        ["TrashToTreasurePower.AfterCardEvent"] = "card.Type == CardType.Status && creator == base.Owner: of a card made whose class and pool aren't read, unknown (decision #685), where the hand-written model took it as no Status",
        ["AllIsWellPower.AfterCardEvent"] = "creator == base.Owner && card is Sadness: of a card made whose class and pool aren't read, unknown (decision #685), where the hand-written model took it as no Sadness",
        ["Fertilizer.AfterCardEvent"] = "creator == base.Owner && card is Sadness: of a card made whose class and pool aren't read, unknown (decision #685), where the hand-written model took it as no Sadness",
        ["RedSkull.AfterCurrentHpChanged"] = "its Strength given or taken back logs it acting (an ApplyPowerStep fires), where the hand-written model logged nothing; it shows nothing: its tab is judged on the outcome (HookOutcome.GivesAtLowHp), and the play check holds it to its code's Flash(). HpChangedParityTests holds the two to the same tabs and outcomes on 300 generated fights (decision #425)",
        // The players' next turn's start, which only a projection runs (decision #306): the hand-written models never ran it (it was past the turns a
        // simulation covered); the read ones run their code there.
        ["PlatingPower.BeforeSideTurnStart"] = "side == CombatSide.Player, its owner an enemy, the fight's first round: CreatureCmd.GainBlock(base.Owner, base.Amount) as the players' turn starts (a projection's, decision #306), which the hand-written model never ran. The enemies' turn starting differs by AfterSideTurnStart's reviewed difference, which this scenario runs too",
        ["ConductorsBatonPower.AfterSideTurnStart"] = "participants.Contains(base.Owner): PowerCmd.Remove(this) as its owner's next turn starts (a projection's, decision #306), which the hand-written model never ran",
        ["InfernoPower.AfterPlayerTurnStart"] = "player == base.Owner.Player: CreatureCmd.Damage(base.Owner, SelfDamage) as its owner's next turn starts (a projection's, decision #306), which the hand-written model never ran",
        ["DoubleDamagePower.AfterSideTurnEnd"] ="PowerCmd.Decrement(this) when its owner takes part: it goes down as your turn ends. After it no card of yours plays this turn (the auto-plays come before), so no damage it doubles is left: no prediction changes",
        ["BurrowedPower.AfterRemoved"] = "CreatureCmd.LoseBlock(new BlockingPlayerChoiceContext(), oldOwner, 999999999m, null): its old owner's block goes as it goes (decision #288), where the hand-written model ran nothing (AfterRemoved was classed as outside fights). Its one removal is its AfterBlockBroken's, on a block already broken: no prediction changes",
        ["ConsumingShadowPower.AfterSideTurnEnd"] = "OrbCmd.EvokeLast(choiceContext, base.Owner.Player) its amount of times while its owner has orbs: the same evokes, logged as it acting (an evoke is a command, as a channel is: decision #291), where the hand-written model logged nothing. It has no tab (no Proc Tags row) and its turn-end evokes are after the play, which the play check doesn't hold: nothing shown changes",
        ["ImpaledPower.AfterDeath"] = "every arrow pulled out while its applier lives, then PowerCmd.Remove(this) (decision #477): the same arrows back, kept as a copy per applier with its own count and hit counter where the hand-written model kept your arrows as the power's amount and the counter as its Data (a teammate's as ImpaledPowerOther), so the branch keys differ; ImpaledParityTests holds the two to the same arrows, block, enemies and tabs on 300 generated fights",
        ["CoveredPower.AfterApplied"] = "PowerCmd.Apply<InterceptPower>(base.Applier, 1, base.Owner) where its applier has none, then InterceptPower.AddCoveredCreature(base.Owner) on that Intercept (its own !Contains test: PowerListStep, decision #451): the same Intercept and count, kept as a copy of Covered per application with its applier and as the Intercept's list of the creatures it covers, where the hand-written model kept its coverers as bits in Covered's Data, so the branch keys differ; its Apply logs a firing (a read model's acting step). It has no tab: nothing shown changes. CoveredParityTests holds the two to the same HP, Intercept, count and Covered on 300 generated fights",
        ["CoveredPower.AfterDeath"] = "!wasRemovalPrevented && creature == base.Applier: PowerCmd.Remove(this), its AfterRemoved then read (decision #454), where the hand-written model kept it. A coverer's death in the enemies' turn now takes the cover off, as the game does (SimEngine.PlayerDeaths: CoveredDeathTests; CoveredParityTests' recording says which of its scenarios changed)",
        ["TagTeamPower.AfterApplied"] = "no AfterApplied in its code: an instanced power's application lands as a copy of its own with its applier (PowerCopies.EachApplication, decision #461), where the hand-written model kept each applier's amount in 4 bits of its Data, so the branch keys differ. TagTeamParityTests holds the two to the same plays, enemies and copies on 300 generated fights",
        ["VitalSparkPower.AfterRemoved"] = "a loop over its old owner's allies' cards, CardCmd.ClearAffliction of each Tainted one, which the reader doesn't read: unknown where it runs (decision #288), where the hand-written model ran nothing. Its code never removes it and nothing a simulation does takes it off (its death's removal isn't told: TRACKER): no prediction changes",
        ["PlatingPower.AfterSideTurnStart"] = "participants.Contains(base.Owner) && (base.Owner.Player == null || TurnNumber != 1) && (base.Owner.Side != CombatSide.Enemy || combatState.RoundNumber != 1): PowerCmd.ModifyAmount(this, -DynamicVars[\"Decrement\"].BaseValue) on an enemy as the enemies' turn starts past the fight's first round (decision #289), where the hand-written model kept it. Its Decrement is the players' count (its AfterApplied's, on an enemy). Nothing a turn shows reads an enemy's Plating after its turn starts: its block comes as its own turn ends",
        ["ReboundPower.AfterSideTurnEnd"] = "participants.Contains(base.Owner): PowerCmd.Remove(this): it goes as its owner's side's turn ends, where the hand-written model kept it. No card of yours plays after it this turn (the auto-plays come before), so no card's result location reads it: no prediction changes",
        ["SneckoSkull.ModifyPowerAmountGivenAdditive"] = "Flash() in AfterModifyingPowerAmountGiven, told when its term changed the amount: the read model logs its flash (the play check's flash log, which now holds Snecko Skull to the game's flash), where the hand-written model logged an acting fire as it added. It has no tab (no Proc Tags row): nothing shown changes; its amount is the same",
        ["SneckoSkull.ModifyPowerAmountGiven"] = "Flash() in AfterModifyingPowerAmountGiven, told when its term changed the amount: the read model logs its flash (the play check's flash log, which now holds Snecko Skull to the game's flash), where the hand-written model logged an acting fire as it added. It has no tab (no Proc Tags row): nothing shown changes; its amount is the same",
        ["SneckoSkull.AfterModifyingPowerAmountGiven"] = "Flash() in AfterModifyingPowerAmountGiven, told when its term changed the amount: the read model logs its flash (the play check's flash log, which now holds Snecko Skull to the game's flash), where the hand-written model logged an acting fire as it added. It has no tab (no Proc Tags row): nothing shown changes; its amount is the same",
        ["StormPower.BeforeCardPlayed"] = "OrbCmd.Channel returns at its start once CombatManager.IsOverOrEnding (decision #301): in the run of plays the harness makes, its Lightning evokes kill every enemy and its later channels do nothing, where the hand-written model channelled on. No card plays after a fight is over: no prediction changes",
        ["StormPower.AfterCardPlayed"] = "as its BeforeCardPlayed: the same run of plays through both hooks",
        ["RagePower.AfterSideTurnEnd"] = "PowerCmd.Remove(this) when its owner takes part: it goes as your turn ends. No card of yours plays after it (the auto-plays come before): no prediction changes",
        ["GravityPower.AfterSideTurnEnd"] = "PowerCmd.Remove(this) when its owner takes part: it goes as your turn ends. No card of yours plays after it (the auto-plays come before): no prediction changes",
        ["BurstPower.AfterSideTurnEnd"] = "PowerCmd.Remove(this) when its owner takes part: it goes as your turn ends. No card of yours plays after it (the auto-plays come before): no prediction changes",
        ["DuplicationPower.AfterSideTurnEnd"] = "PowerCmd.Remove(this) when its owner takes part: as Burst's",
        ["OneTwoPunchPower.AfterSideTurnEnd"] = "PowerCmd.Remove(this) when its owner takes part: as Burst's",
        ["CorrosiveWavePower.AfterSideTurnEnd"] = "PowerCmd.Remove(this) when its owner takes part: it goes as your turn ends. You draw nothing after it this turn: no prediction changes",
        ["SleightOfFleshPower.AfterPowerApplied"] = "!(power is ITemporaryPower): a temporary power landing (Dark Shackles) doesn't set it off, the Strength its BeforeApplied applies does. The simulator lands a temporary Strength power as that Strength (SimAdapter.PowersFrom), which both count: no prediction changes",
        ["ShroudPower.AfterPowerApplied"] = "applier == base.Owner && power is DoomPower, with no test of the target: Doom you put on a player sets it off too (the hand-written model wanted an enemy). Nothing of yours puts Doom on a player today",
        ["ConstrictPower.AfterDeath"] = "!wasRemovalPrevented && creature == base.Applier: PowerCmd.Remove(this), it goes as its applier dies, where the hand-written model kept it and dealt nothing as the turn ended with its applier dead. Nothing is dealt either way (the scenario's turn end shows it): no prediction changes",
        ["SneakyPower.AfterCardPlayed"] = "cardPlay.Card.Owner.Creature != base.Owner && cardPlay.Card.Type == Attack: its owner gains block on another player's Attack. Only players have it (the owner board: the multiplayer card Sneaky puts it on its player), where the hand-written model acted only on an enemy, so it never followed the game's Sneaky; the read model does (a fix since round three, multiplayer only: the single-player golden can't reach it)",
        ["CrabRagePower.AfterDeath"] = "CreatureCmd.GainBlock(base.Owner, Block): an enemy's block from a read model goes through the block math and is its reaction (SimEngine.EnemyBlock: logged), where the hand-written model added it raw; with its Unpowered props nothing changes the 99, and nothing shown reads that flag: no prediction changes. Its Strength and its block are each logged, as each is a command of its code",
        ["GremlinHorn.AfterDeath"] = "Flash(), then PlayerCmd.GainEnergy and CardPileCmd.Draw (queued until the hit is over, as the hand-written model did): the read model logs its firing (the game's Flash). Its tab is judged on the outcome (a kill in every branch), not on the log: what's shown doesn't change",
        ["IterationPower.AfterCardEvent"] = "Flash(), then CardPileCmd.Draw: the read model logs its firing (the game's Flash) where the hand-written model logged none. It has no tab (no Proc Tags row): what's shown doesn't change; the play check now holds its flash to the game's",
        ["OblivionPower.BeforeCardPlayed"] = "with AfterCardPlayed (the play's two hooks in turn): PowerCmd.Apply<DoomPower>(base.Owner, value, base.Applier): each card its applier plays puts the Doom it had as the card started (its own data's) on its owner, as its applier's, where the hand-written model only logged its tab. Doom acts as its owner's side's turn ends, which no simulation reaches; Shroud's block on Doom you apply (applier == its owner) now follows it (a fix)",
        ["OblivionPower.AfterCardPlayed"] = "PowerCmd.Apply<DoomPower>(base.Owner, value, base.Applier): as BeforeCardPlayed's review",
        ["OblivionPower.AfterSideTurnEnd"] = "side == CombatSide.Player: PowerCmd.Remove(this), it goes as your turn ends. No card of yours plays after it: no prediction changes",
        ["ReaperFormPower.AfterDamageGiven"] = "dealer == base.Owner (or its pet's PetOwner) && props.IsPoweredAttack() && result.TotalDamage > 0: PowerCmd.Apply<DoomPower>(target, TotalDamage Ã— Amount, base.Owner): the Doom lands on the hit's target (the hand-written model only logged its tab), whoever it is, and on a fully blocked hit too (TotalDamage counts block, where the hand-written model wanted HP through): its tab shows on such a hit, as the game acts on it (a fix). Doom acts as its owner's side's turn ends, which no simulation reaches; Shroud's block on the Doom you apply now follows it",
        ["PagestormPower.AfterCardEvent"] = "card.Keywords.Contains(Ethereal): Flash(), then CardPileCmd.Draw: the read model logs its firing (its acting step) where the hand-written model logged none. It has no tab (no Proc Tags row): what's shown doesn't change; the play check now holds its flash to the game's",
        ["LunarPastry.AfterSideTurnEnd"] = "PlayerCmd.GainStars as your turn ends: the read model logs its firing, as every read model's acting step does, where the hand-written model logged only the stars. It has no tab, and the checks read from its code that it never flashes (decision #181): nothing shown changes",
        ["PaleBlueDotPower.AfterCardPlayed"] = "PowerCmd.Apply<DrawCardsNextTurnPower>(base.Owner, base.Amount): the read model puts Draw Cards Next Turn on its owner where the hand-written model only fired. It acts as its owner's next turn starts, outside a simulation: no prediction changes",
        ["VulnerablePower.ModifyDamageMultiplicative"] = "dealer.Player?.GetRelic<PaperPhrog>(), and PaperPhrog's and CrueltyPower's own `target == base.Owner` returns: Osty's hits get no Paper Phrog (a pet's creature has no Player; the hand-written model gave him his player's), a fix where Osty hits a Vulnerable enemy with Paper Phrog; and a creature's own Phrog and Cruelty don't raise a powered attack on itself (none happens today)",
        ["MonologuePower.AfterSideTurnEnd"] = "PowerCmd.Remove(this), then Strength -StrengthApplied (what its copy gave this turn, taken back) when its owner takes part: it goes as your turn ends. No card of yours plays after it this turn (the auto-plays come before), so no damage reads that Strength: no prediction changes. Its Apply logs a firing there (the read models' acting steps do), outside any play's log, so no tab reads it",
        ["SlowPower.AfterSideTurnStart"] = "participants.Contains(base.Owner): DynamicVars[\"SlowAmount\"].BaseValue = 0 as its owner's side's turn starts (the enemies'), where the hand-written model left the count to the adapter's next reading. No card of yours plays in the enemies' turn, so no attack on it reads the count after: no prediction changes",
        ["BufferPower.AfterModifyingHpLost"] = "its code answers Hook.AfterModifyingHpLostAfterOsty only (PowerCmd.Decrement), its term being the after-Osty Late pass's: the engine tells it after that pass, never before Osty, so the board's call before Osty takes no stack, where the hand-written model took one on either call: no prediction changes",
        ["BoneFlute.AfterAttack"] = "command.Attacker?.Monster is Osty && command.Attacker.PetOwner?.Creature == base.Owner.Creature: CreatureCmd.GainBlock, with no test of Osty alive: every attack Osty made gives the block, one he died during included (a hit back: Thorns), where the hand-written model wanted him above 0 HP after it (a fix)",
        ["MonarchsGazePower.AfterDamageGiven"] = "dealer == base.Owner && props.IsPoweredAttack(): PowerCmd.Apply<MonarchsGazeStrengthDownPower>(target, ...), with no test of the target: a powered attack of its owner's on a player takes their Strength too, where the hand-written model wanted an enemy. No card of a player's makes a powered attack on a player: no prediction changes. And the MonarchsGazeStrengthDownPower itself is kept on the target by the Strength that landed (decision #496), which gives it back as its owner's side's turn ends, where the hand-written model landed the Strength alone, so the branch keys differ (SimMonarchsGazeTests)",
        ["HelicalDart.AfterCardPlayed"] = "PowerCmd.Apply<HelicalDartPower>(base.Owner.Creature, Dexterity) on its owner's Shiv: the same Dexterity lands, and the HelicalDartPower itself is kept on its owner by the Dexterity that landed (decision #496), which takes it back as its owner's turn ends (TemporaryDexterityPower.AfterSideTurnEnd), where the hand-written model landed the Dexterity alone, so the branch keys differ. Nothing after your turn's end reads your Dexterity this turn",
        ["SelfFormingClay.AfterDamageReceived"] = "target == base.Owner && result.UnblockedDamage > 0: PowerCmd.Apply<SelfFormingClayPower>(base.Owner, BlockNextTurn), where the hand-written model only had its tab. The power gives its block as its owner's next turn starts, past every simulation: no prediction changes. Its tab is the reaction's rule (decision #239), judged as the hand-written one's was",
        ["DemonTongue.AfterDamageReceived"] = "_triggeredThisTurn = true; Flash(); CreatureCmd.Heal(base.Owner, UnblockedDamage): the same heal, its once-a-turn flag its own field; the read model logs its Flash (the flash log, decision #199) where the hand-written one logged the heal as a firing. A heal is no tab's amount, and its tab is the reaction's rule (decision #239), which reads either log: what's shown doesn't change",
        ["SlipperyPower.AfterDamageReceived"] = "target == base.Owner && result.UnblockedDamage >= 1: Flash(); PowerCmd.Decrement(this): the same charge spent; the read model logs its Flash (the flash log, decision #199) where the hand-written one logged a firing and set its enemy's SlipperyTriggered. Its tab is the reaction's rule (decision #239), which reads either log, over the whole turn as the flag was: what's shown doesn't change",
        ["ArtOfWar.BeforeCardPlayed"] = "its code has no BeforeCardPlayed: the hand-written model logged its crossed tab's firing on the turn's first Attack there; the read model logs no firing: its tab is its next turn's energy (AfterEnergyReset's on !AnyAttacksPlayedLastTurn, which AfterSideTurnEnd sets from AnyAttacksPlayedThisTurn) judged on the turn's outcome (decision #512), ArtOfWarRippleBasinParityTests holding the two to the same simulations",
        ["ArtOfWar.AfterCardPlayed"] = "AnyAttacksPlayedThisTurn = true on its owner's Attack while !AnyAttacksPlayedLastTurn: its own field, which its payout reads as the players' turn is over (decision #512), where the hand-written model kept nothing and logged its tab's firing in BeforeCardPlayed",
        ["RippleBasin.BeforeCardPlayed"] = "its code has no BeforeCardPlayed: the hand-written model logged its crossed tab's firing on the turn's first Attack there; the read model logs no firing: its tab is its block as your turn ends (BeforeSideTurnEnd's on no Attack of its owner's in the fight's log this turn) judged on the turn's outcome (decision #512), ArtOfWarRippleBasinParityTests holding the two to the same simulations",
        ["ThornsPower.BeforeDamageReceived"] = "target == base.Owner && dealer != null && props.IsPoweredAttack(): CreatureCmd.Damage(dealer, base.Amount, Unpowered | SkipHurtAnim, base.Owner), whoever owns it. On a player (your Thorns, a teammate's) it hits back the enemy whose attack is landing: the engine's enemy turn did that by hand (TakesHit), and the hand-written model left players' Thorns to it, so the two differ there by design (the enemy turn's tests and the single-player golden hold the read model to it). On an enemy, the only difference is a powered attack of its own on itself (dealer == target == its owner), which it now hits back as its code says: no card or move makes one",
        ["RupturePower.AfterDamageReceived"] = "target == base.Owner && result.UnblockedDamage > 0 && CurrentSide == base.Owner.Side: PowerCmd.Apply<StrengthPower>(base.Owner, base.Amount) at once, or, for HP the card in play costs (its cardSource the card BeforeCardPlayed added), playedCards[cardSource] += base.Amount, given as that play ends (AfterCardPlayed); the hand-written model only had its tab. The Strength now lands (a fix): an attack's later hits after a Thorns hit back on you, and the plays after a card's own HP cost, count it. Its tab is the reaction's rule (decision #239), judged as the hand-written one's was",
        ["RavenousPower.AfterDeath"] = "target != base.Owner && target.Side == base.Owner.Side && !base.Owner.IsDead: CreatureCmd.Stun(base.Owner), then PowerCmd.Apply<StrengthPower>(base.Owner, base.Amount, base.Owner): its Strength lands on its stunned owner, where the hand-written model only stunned it. A stunned enemy makes no move this turn (its stunned move does nothing: read from its code), so nothing it deals changes: no prediction changes",
        ["HardToKillPower.ModifyHpLostBeforeOstyLate"] = "v0.114.0 moved Hard to Kill from ModifyDamageCap (the damage before block, capped at its amount) to ModifyHpLostBeforeOstyLate (the HP a hit takes past block: Math.Min(amount, Amount), 0 left alone) and its flash to AfterModifyingHpLostBeforeOsty: the read model is the new code; the hand-written one, frozen at v0.113.1, capped the damage",
        ["HardToKillPower.ModifyDamageCap"] = "v0.114.0: Hard to Kill no longer caps the damage (its cap is ModifyHpLostBeforeOstyLate now, reviewed there): the read model leaves it whole",
        ["HardToKillPower.AfterModifyingDamageAmount"] = "v0.114.0: its flash moved to AfterModifyingHpLostBeforeOsty with its cap (reviewed at ModifyHpLostBeforeOstyLate)",
        ["QuietusPower.BeforeAttack"] = "the second attack's hit asked of the model after the first attack spent the power (AfterAttack's PowerCmd.Remove): the hand-written model answered x0 for a power that's gone, the read model x1; the engine never asks it there (a power that's gone is no listener), so no damage changes",
        ["QuietusPower.AfterAttack"] = "the same two attacks as QuietusPower.BeforeAttack's review (the scenario runs both hooks): the second attack's hit asked of a power that's gone, which the engine never asks",
        ["QuietusPower.AfterSideTurnEnd"] = "participants.Contains(base.Owner): PowerCmd.Remove(this), it goes as your turn ends. No card of yours plays after it (the auto-plays come before): no prediction changes",
        ["TheGambitPower.AfterDamageReceived"] = "target == base.Owner && props.IsPoweredAttack() && result.UnblockedDamage > 0: PowerCmd.Remove(this); Flash(); CreatureCmd.Kill(base.Owner): its owner is a player (the owner board: The Gambit card applies it to its own player), who loses all their HP and dies unless a Fairy in a Bottle or Lizard Tail holds it back (Kill's force is false), where the hand-written model acted only on an enemy: an enemy's attack through your block with The Gambit on you now shows your death (a fix). Its enemy tab is held as recorded (GambitTabParityTests)",
        ["PersonalHivePower.AfterDamageReceived"] = "target == base.Owner && dealer != null && props.IsPoweredAttack(): `if (dealer.Monster is Osty) dealer = dealer.PetOwner.Creature`, then base.Amount of CardPileCmd.AddGeneratedCardToCombat(CreateCard<Dazed>(dealer.Player), PileType.Draw, null, Random): your Osty's powered hit makes them for you, where the hand-written model wanted a player dealer (a fix); each is told to Hook.AfterCardGeneratedForCombat with no creator, which no created-card hook hears. An enemy's own attack on itself (the board's dealer 0) has no player to make them for (dealer.Player is null): the read model marks that simulation unknown; no enemy's attack hits an enemy",
        ["SicEmPower.AfterDamageGiven"] = "dealer?.Monster is Osty osty && osty.Creature.PetOwner != null && base.Applier != null && osty.Creature.PetOwner.Creature == base.Applier && target == base.Owner: OstyCmd.Summon(choiceContext, dealer.PetOwner, base.Amount, this): the summon happens (Osty's max HP and HP up by its amount: SimEngine.Summon), where the hand-written model only logged its tab (a fix, its tab the same). Its code asks nothing of the damage, so a hit fully blocked summons too, as the hand-written model's Total > 0 allowed",
        ["StratagemPower.AfterCardEvent"] = "AfterShuffle: Flash(), then CardSelectCmd.FromCombatPile of its owner's draw pile with CardSelectorPrefs(prompt, Amount) and CardPileCmd.Add of each to their hand (decision #488): the pick is followed, a branch per way of picking from the draw pile read, and unknown where no draw pile was read (these boards have none), where the hand-written model only logged its tab (a fix; Cases/stratagem-parity.txt holds it on read piles)",
        ["HardenedShellPower.AfterDamageReceived"] = "base.Owner.HpDisplay = HpDisplay.InfiniteWithNumbers once the HP it lets its owner lose this turn is spent: the read model keeps it (SimEnemy.HpShownInfinite, decision #718), which Hellraiser's cap on endless auto-plays reads, where the hand-written model left it to what's shown. Every HP, power and log is the same; only the state's key (the shown bar) differs",
        ["BiiigHug.AfterCardEvent"] ="AfterShuffle: CardPileCmd.AddGeneratedCardToCombat(CreateCard<Soot>(base.Owner), PileType.Draw, base.Owner, Random): the Soot is a card you made, so Hook.AfterCardGeneratedForCombat tells your created-card hooks of it (a Status: Pillar of Creation's block, Smokestack's damage, Arsenal's Strength, Regalite, Supermassive's count), where the hand-written model only put it in the pile (a fix)",
        ["StretchPower.AfterModifyingBlockAmount"] = "GainsBlock(card): card.GainsBlock || card.Enchantment?.GainsBlock: the read model binds a play whose enchantment gains block (Adroit), as the hand-written model did while SimCard.GainsBlock held both; its frozen copy reads the card's own block only since the two were split (SimCard.EnchantmentGainsBlock). No prediction changes",
        ["PaelsLegion.AfterModifyingBlockAmount"] = "its term changing a block is what it does (ModelSpec.TermActs, decision #269): the read model logs its firing as the engine tells it the term changed a block, where the hand-written model logged it at AfterCardPlayed of the play it kept: the same play's log, so the same tab (OwnDataTabParityTests); the engine tells it only of a block its term changed (CreatureCmd.GainBlock), never of one at 0",
        ["Vambrace.AfterModifyingBlockAmount"] = "its term changing a block is what it does (ModelSpec.TermActs, decision #269, as Pael's Legion's): the read model logs its firing as the engine tells it the term changed a block, and its code's modifiedAmount <= 0 return keeps only its TriggeringCard unset there; the engine tells it only of a block its term changed (CreatureCmd.GainBlock), never of one at 0, so the board's call at 0 is one the engine never makes: no prediction changes",
        ["ShadowmeldPower.AfterSideTurnEnd"] = "participants.Contains(base.Owner): PowerCmd.Remove(this), it goes as its owner's side's turn ends, where the hand-written model kept it. The block gained as your turn ends (BeforeSideTurnEnd's Plating, Orichalcum) comes before it and is still multiplied; a block its owner gains in the enemies' turn after it is no longer (a fix, as its code has it); no simulated card plays after it, and its tabs and every creature's HP are as recorded (ShadowmeldTabParityTests)",
        ["InsatiableDominionPower.AfterApplied"] = "RefreshDamage(): base.DynamicVars.Damage.BaseValue = DisplayAmount, 2 + (base.Owner.Player?.PlayerCombatState?.TurnNumber).GetValueOrDefault(): a new Insatiable Dominion sets its Damage from the turn number as it lands (2 on the board's turn 0), where the hand-written model dealt the value the adapter read. Only Insatiable Dominion (the Dread dominion) applies it, as a fight's room is entered, before any simulation: no prediction changes; its tabs and every creature's HP are as recorded (InsatiableDominionTabParityTests)",
        ["MagicBombPower.AfterDeath"] = "!wasRemovalPrevented && creature == base.Applier: PowerCmd.Remove(this), it goes as its applier dies, where the hand-written model kept it and dealt nothing as the turn ended with its applier dead (its AfterSideTurnEnd waits on `base.Applier != null && !base.Applier.IsDead`, as the read model's does). Nothing is dealt either way (the scenario's turn end shows it; MagicBombTabParityTests holds every player's HP as recorded): no prediction changes",
        ["CompostPower.AfterDeath"] = "v0.115.0: if (wasRemovalPrevented) return; Flash(), then PlayerCmd.GainEnergy(base.Amount, item.Player) for each living player on its owner's side, on every death (its own side's too), where the hand-written model, frozen at v0.114.0, gave it only on an enemy's death: the read model is the new code, its tab the energy its code logs (ChangedByTheGame; KillRewardTabParityTests re-recorded)",
        ["TaintedPower.BeforeSideTurnStart"] = "v0.115.0 moved its removal from the enemies' turn end (AfterSideTurnEnd) to its owner's next turn start (participants.Contains(base.Owner): PowerCmd.Remove(this)): the read model is the new code, the hand-written one removed it a side's turn earlier",
        ["YahPower.AfterCardEvent"] = "v0.115.0 dropped its once a turn (Data.triggeredThisTurn): every arrow of its owner's knocked loose gives its energy, where the hand-written model gave it once a turn (ArrowTabParityTests re-recorded)",
        ["InfestedPower.ShouldStopCombatFromEnding"] = "return true: the fight goes on while its owner's death brings its Wrigglers in, where the hand-written model answered nothing. The engine asks it where the fight may end (SimEngine.FightEnding: an enemy's move stops once no primary enemy is alive and no listener holds the end back), of an enemy that died during its own move too: a fix (decision #276)",
        ["StockPower.ShouldStopCombatFromEnding"] = "return true, as Infested's: your Thorns killing the last Axebot during its attack leaves the rest of its move going on (its Weak and Frail land), as the next Axebot comes in (a fix, decision #276)",
        ["SteamEruptionPower.ShouldStopCombatFromEnding"] = "return true, as Infested's",
        ["SteamEruptionPower.AfterDeath"] = "!wasRemovalPrevented && creature == base.Owner: ((WaterfallGiant)creature.Monster).TriggerAboutToBlowState(), read where it's called: IsAboutToBlow = true (its own state, on a dead creature: nothing), CreatureCmd.SetMaxAndCurrentHp(base.Creature, 999999999m) (a revive: SimEngine.Revive takes off its powers but this one, as CreatureCmd.Kill's RemoveAllPowersAfterDeath does after AfterDeath), its HpDisplay (shown), SetMoveImmediate(AboutToBlowState, forceTransition: true) (its move the one the adapter read: the scenario's enemy has none read, so it keeps its own). The hand-written model only had its tab: the Giant now stays in the fight, a target for later hits, with no attack this turn (a fix, decision #276); its tabs are held to the recording (MonsterStateTabParityTests)",
        ["SteamEruptionPower.ShouldCreatureBeRemovedFromCombatAfterDeath"] = "creature != base.Owner ? true : false: it keeps its Giant in the fight as it dies (CreatureCmd.Kill asks it before AfterDeath), which its revive uses; the hand-written model left it out. A dead enemy kept and not brought back stays unknown (SimEngine.AllyDeaths)",
        ["SteamEruptionPower.StaysOnDeadOwner"] = "ShouldPowerBeRemovedAfterOwnerDeath false: it stays on its Giant through its death (Creature.RemoveAllPowersAfterDeath), so the revived Giant still has it (its About to Blow takes it off and keeps its amount for its explosion, a turn past every simulation)",
        // The generated cards' tags and flags (decision #493): differences the generic boards showed once they carried them.
        ["PhantomBladesPower.TryModifyKeywordsInCombat"] = "card.Tags.Contains(CardTag.Shiv) && card.Owner == base.Owner.Player: Retain added to its owner's Shivs on beta (decision #492), where the hand-written model had no keyword pass. Retain only keeps a card through its owner's hand's flush as the turn ends, which no simulation follows (the turn's end asks a keyword pass for Ethereal only: SimEngine.KeywordAdded): no prediction changes",
        ["KiVersePower.ModifyCardPlayCount"] = "!card.Tags.Contains(CardTag.Wah) && !card.Tags.Contains(CardTag.Cho): its owner's Wah and Cho cards play once more, a Ki card not, where the hand-written model replayed a Ki card too (a fix the read model has made since Ki Verse was read from its code; the generic boards had no Ki card to show it)",
        ["KiVersePower.AfterModifyingCardPlayCount"] = "PowerCmd.Decrement(this), told only where its pass changed the count: as its ModifyCardPlayCount's review, a Ki card's play no longer takes a stack",
        ["TagTeamPower.ModifyCardPlayCount"] = "card.TargetType AnyEnemy at its owner, or AllEnemies: playCount + base.Amount for each copy whose applier isn't the card's player (decision #461), its copies kept apart with their appliers (PowerCopies.EachApplication), where the hand-written model packed each applier's amount into its Data. The generic board gives the power its amount and the hand-written model's Data and no copy (its AfterApplied's review), so on a play aimed at its owner the two read different copies; TagTeamParityTests holds the two to the same plays on 300 generated fights of every target type",
        ["TagTeamPower.AfterModifyingCardPlayCount"] = "PowerCmd.Remove(this) for each copy whose pass changed the count: as its ModifyCardPlayCount's review, the generic board's copies aren't the hand-written model's packed Data",
        ["NostalgiaPower.ModifyCardPlayResultLocation"] = "location.pileType != PileType.Discard: it tests the location the listeners before it left, where the hand-written model also tested the card exhausting itself. Such a card starts at the exhaust pile (CardModel.GetResultLocationForCardPlay: SimEngine.DecideCardPlay) and no listener moves it to the discard pile, so the engine never asks it from Default (the generic board does): no prediction changes",
        ["NostalgiaPower.AfterModifyingCardPlayResultLocation"] = "as its ModifyCardPlayResultLocation's review: the same scenario, its pass changing a self-exhausting card's location from Default, which the engine never asks",
        ["ViciousPower.AfterPowerApplied"] = "amount > 0 && applier == base.Owner && power is VulnerablePower, with no test of the target: Vulnerable you put on a player sets it off too (the hand-written model wanted an enemy). Nothing of yours puts Vulnerable on a player today",
    };

    /// <summary>
    /// The relics whose hand-written model's amount the adapter read from one of their values (SimReaders.RelicAmountVars), by that value's key:
    /// the board gives the amount as the adapter did, so the two read the same number.
    /// </summary>
    private static readonly Dictionary<string, string> RelicAmountVars = new(StringComparer.Ordinal) {
        [RelicId.CharonsAshes.Name] = "Damage", [RelicId.ForgottenSoul.Name] = "Damage", [RelicId.Orichalcum.Name] = "Block", [RelicId.FakeOrichalcum.Name] = "Block",
        [RelicId.ScreamingFlagon.Name] = "Damage", [RelicId.CloakClasp.Name] = "Block", [RelicId.ObsidianVice.Name] = "Damage", [RelicId.LunarPastry.Name] = "Stars", [RelicId.StoneCalendar.Name] = "Damage",
        [RelicId.MightyWings.Name] = "StrengthPower", [RelicId.TungstenRod.Name] = "HpLossReduction", [RelicId.BeatingRemnant.Name] = "MaxHpLoss", [RelicId.TheBoot.Name] = "DamageMinimum", [RelicId.RippleBasin.Name] = "Block", [RelicId.ParryingShield.Name] = "Damage", [RelicId.SneckoSkull.Name] = "PoisonPower",
    };

    /// <summary>
    /// The relics whose hand-written model's Data the adapter read from one of their values (SimReaders.Relics), by that value's key: the board
    /// gives the Data as the adapter did (Mighty Wings' DamageThreshold).
    /// </summary>
    private static readonly Dictionary<string, string> RelicDataVars = new(StringComparer.Ordinal) { [RelicId.MightyWings.Name] = "DamageThreshold", [RelicId.ParryingShield.Name] = "Block" };

    /// <summary>
    /// The powers whose hand-written model's Data the adapter read from one of their values (SimReaders.Powers), by that value's key: the board
    /// gives the Data as the adapter did (Hailstorm's FrostOrbs, the Frost orbs it needs).
    /// </summary>
    private static readonly Dictionary<string, string> PowerDataVars = new(StringComparer.Ordinal) { [PowerId.Hailstorm.Name] = "FrostOrbs", [PowerId.Flutter.Name] = "DamageDecrease" };

    /// <summary>
    /// The powers whose hand-written model's amount the adapter read from one of their values, by that value's key: the board gives the amount
    /// as the adapter did (Crab Rage's Strength).
    /// </summary>
    private static readonly Dictionary<string, string> PowerAmountVars = new(StringComparer.Ordinal) { [PowerId.CrabRage.Name] = "StrengthPower" };

    /// <summary>
    /// The relics whose hand-written model the adapter told whether this was its turn (Stone Calendar's Data: turns until), by the value naming
    /// that turn: the board's turn is it, as the adapter's Data 0 was.
    /// </summary>
    private static readonly Dictionary<string, string> TurnVars = new(StringComparer.Ordinal) { [RelicId.StoneCalendar.Name] = "DamageTurn" };

    /// <summary>
    /// "Model.Var": values the hand-written model wrote as a constant (Colossus' 0.5) that the read model reads from its values: the board gives
    /// the game's value (its canonical one), so the two read the same number.
    /// </summary>
    private static readonly HashSet<string> HandWrittenConstants = new(StringComparer.Ordinal) { $"{PowerId.Colossus.Name}.DamageDecrease", $"{PowerId.ConductorsBaton.Name}.DamageDecrease", $"{PowerId.Vulnerable.Name}.DamageIncrease", $"{PowerId.Weak.Name}.DamageDecrease",
        // A card's own value is its class's (decision #500: the adapter reads no card's values), the 1 the frozen Void's profile stands for.
        $"{CardId.Void.Name}.Energy" };

    /// <summary>
    /// The counters a hand-written model kept as its power's Data (the adapter read each copy's count there: SimReaders.Powers, Counters) and the
    /// fields the read model keeps the same count in, as the adapter reads them from the game's object: 3 left either way.
    /// </summary>
    private static readonly Dictionary<string, (int Data, (string Field, int Value)[] Fields)> CounterFields = new(StringComparer.Ordinal)
    {
        // AutomationPower: Data is DisplayAmount, its data's cardsLeft.
        [PowerId.Automation.Name] = (3, new[] { ("Data.cardsLeft", 3) }),
        // CacophonyPower: DisplayAmount is its Cards value, which it counts down.
        [PowerId.Cacophony.Name] = (3, new[] { (HookField.VarPrefix + "Cards", 3) }),
        // PanachePower: its CardsLeft value; counting once alreadyApplied (a Data of 0 was "just applied").
        [PowerId.Panache.Name] = (3, new[] { (HookField.VarPrefix + "CardsLeft", 3), ("Data.alreadyApplied", 1) }),
        // SlowPower: the cards played this turn (its SlowAmount value, which it counts).
        [PowerId.Slow.Name] = (1, new[] { (HookField.VarPrefix + "SlowAmount", 1) }),
        // OrbitPower: DisplayAmount is 4 - energySpent % 4.
        [PowerId.Orbit.Name] = (3, new[] { ("Data.energySpent", 1), ("Data.triggerCount", 0) }),
        // JugglingPower: the Attacks its owner played this turn (its data's attacksPlayedThisTurn).
        [PowerId.Juggling.Name] = (0, new[] { ("Data.attacksPlayedThisTurn", 0) }),
        // InterceptPower: the creatures it covers (its data's coveredCreatures.Count), which the hand-written model kept as its amount (the board's 3).
        [PowerId.Intercept.Name] = (0, new[] { ("Data.coveredCreatures.Count", 3) }),
        // HardenedShellPower: the HP it can still lose this turn, which the hand-written model kept as its Data (the adapter's DisplayAmount: its
        // amount less its data's damageReceivedThisTurn): 2 of the board's 3 left, 1 taken.
        [PowerId.HardenedShell.Name] = (2, new[] { ("Data.damageReceivedThisTurn", 1) }),
        // FeralPower: the 0-energy Attacks it sent back this turn (its data's zeroCostAttacksPlayed), which the hand-written model kept as its Data:
        // 1 of the board's 3 used.
        [PowerId.Feral.Name] = (1, new[] { ("Data.zeroCostAttacksPlayed", 1) }),
        // WitheringPresencePower: its CardsLeft value, which the hand-written model kept as its Data for your copy (the adapter read only yours): the
        // copy aimed at you (its Target.Player your creature's id), 3 left either way.
        [PowerId.WitheringPresence.Name] = (3, new[] { (HookField.VarPrefix + "CardsLeft", 3), ("Target.Player", Who.You) }),
        // SurroundedPower: the way its owner faces (its Facing, Direction.Right 0), which the hand-written model kept as its Data: right either way.
        [PowerId.Surrounded.Name] = (0, new[] { ("Facing", 0) }),
    };

    /// <summary>
    /// The counts a hand-written relic model kept as its Data (the adapter read it there: SimReaders.Relics) and the field the read model keeps the
    /// same count in, as the adapter reads it from the game's object: Beating Remnant's HP lost this turn.
    /// </summary>
    private static readonly Dictionary<string, (int Data, string Field)> RelicCounterFields = new(StringComparer.Ordinal)
    {
        [RelicId.BeatingRemnant.Name] = (6, "DamageReceivedThisTurn"),
        // Joss Paper: the Ethereal exhausts its turn end counted (its EtherealCount; the hand-written model's Data).
        [RelicId.JossPaper.Name] = (1, "EtherealCount"),
        // Red Skull: its Strength given (the hand-written model's Data 1, RedSkull.StrengthGiven), the read model's StrengthApplied.
        [RelicId.RedSkull.Name] = (1, "StrengthApplied"),
        // Pael's Legion: off cooldown and no play kept (the hand-written model's Data 0; its amount the cooldown, 0), the read model's Cooldown 0.
        [RelicId.PaelsLegion.Name] = (0, "Cooldown"),
    };

    /// <summary>
    /// The counts a hand-written relic model kept as its amount (the adapter read it there: SimReaders.Relics) and the field the read model keeps the
    /// same count in: Joss Paper's exhausts toward its next draw (CardsExhausted), one short of the board's ExhaustAmount (6).
    /// </summary>
    private static readonly Dictionary<string, (int Amount, string Field)> RelicAmountFields = new(StringComparer.Ordinal)
    {
        [RelicId.JossPaper.Name] = (5, "CardsExhausted"),
    };

    /// <summary>
    /// The powers whose hand-written model kept the attack bound to it in its Data (the attack's id and the amount it started with) where the read
    /// model keeps them in its own data's fields (decision #228): two ways of keeping one thing, left out of the key; the hits compare what each does with it.
    /// </summary>
    private static readonly HashSet<string> KeptAttackData = new(StringComparer.Ordinal) { PowerId.Vigor.Name, PowerId.Gigantification.Name, PowerId.Aim.Name, PowerId.Quietus.Name };

    /// <summary>
    /// The powers whose hand-written model kept the card play bound to it in its Data (Stretch's: bound, and its amount as the play started) where the
    /// read model keeps them in its own data's fields (decision #269): two ways of keeping one thing, left out of the key; the block scenario compares
    /// what each does with it (decision #493: a play gaining block, generated since).
    /// </summary>
    private static readonly HashSet<string> KeptPlayData = new(StringComparer.Ordinal) { PowerId.Stretch.Name };

    /// <summary>
    /// The powers whose hand-written model kept a once-a-turn flag in its Data (PowerUse.UsedThisTurn) where the read model keeps its own data's
    /// field (Yah's triggeredThisTurn): two ways of keeping one thing, left out of the key; what each does with it is compared (a second arrow
    /// knocked loose gives nothing).
    /// </summary>
    private static readonly HashSet<string> FlagInData = new(StringComparer.Ordinal) { PowerId.Yah.Name };

    public static TheoryData<string> Models() => new(HandWritten.Keys.OrderBy(name => name, StringComparer.Ordinal));

    [Fact]
    public void EveryReadModelReplacedAHandWrittenOne()
    {
        var read = ReadModelsFile.Specs().Select(spec => spec.Name).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(HandWritten.Keys.OrderBy(name => name, StringComparer.Ordinal), read.Intersect(HandWritten.Keys).OrderBy(name => name, StringComparer.Ordinal));
        Assert.All(HandWritten.Keys, name => Assert.IsType<ReadModel>(SimModels.Get(name)));
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void TheReadModelDoesWhatTheHandWrittenOneDid(string name)
    {
        var hand = HandWritten[name];
        var read = Assert.IsType<ReadModel>(SimModels.Get(name));
        var judgedOnTheOutcome = JudgedOnTheTurnsOutcome.ContainsKey(name);
        if (RemovedTabs.ContainsKey(name) || judgedOnTheOutcome) Assert.Null(read.Tab);
        else if (NewLogTabs.TryGetValue(name, out var newTab) || ChangedByTheGame.TryGetValue(name, out newTab)) Assert.Equal(newTab, read.Tab);
        // A row that shows its tab with no amount (TabShows.Unnumbered, decision #573: Unceasing Top's draw) shows a trigger's tab, as the hand-written model had.
        else if ((TabRowsFile.ShowsOf(name) & TabShows.Unnumbered) != TabShows.None && read.Tab is { } counted && counted != TabKind.Trigger) Assert.Equal(hand.Tab, TabKind.Trigger);
        else Assert.Equal(hand.Tab, read.Tab);
        Assert.Equal(hand.Instanced, read.Instanced);
        if (judgedOnTheOutcome) Assert.True(read.JudgedOnOutcome && read.PaysWhereItsDecided, $"{name}: not judged on the turn's outcome");
        else if (!NewTabs.ContainsKey(name) && !ChangedByTheGame.ContainsKey(name)) Assert.Equal(hand.JudgedOnOutcome, read.JudgedOnOutcome);
        // A tab judged on the outcome: the same rule for each owner (none, or a warning or a bonus, set off by the play or later).
        foreach (var owner in OwnersOf(read))
        {
            if (judgedOnTheOutcome || ChangedByTheGame.ContainsKey(name)) break;
            // Crossed for each owner as the hand-written model was (a read model's crossing is by whose side it helps: decision #198).
            if (!ReviewedCrossing.ContainsKey(name))
                Assert.True(hand.HarmfulFor(owner) == read.HarmfulFor(owner), $"{name}: crossed {read.HarmfulFor(owner)} for owner {owner}, the hand-written model {hand.HarmfulFor(owner)}");
            static string RuleOf(OutcomeRule? rule) => rule == null ? "none" : $"harmful {rule.Harmful}, in play {rule.InPlay}, by branch {rule.InBranch != null}, in some {rule.InSome != null}";
            if (!NewTabs.ContainsKey(name)) Assert.Equal(RuleOf(hand.OutcomeTab(Board(read, owner), new SimOutcome(), owner)), RuleOf(read.OutcomeTab(Board(read, owner), new SimOutcome(), owner)));
        }
        var differences = new List<string>();
        var compared = 0;
        foreach (var hook in Hooks.Where(hook => hand.Overrides(hook) || read.Overrides(hook)))
        {
            // Each scenario on its own boards, so they run side by side (models keep no state of their own: decision #107), in their order.
            var scenarios = OwnersOf(read).SelectMany(owner => Calls(hook, owner).Select(entry => (Owner: owner, entry.Scenario, entry.Call))).ToList();
            compared += scenarios.Count;
            var difference = scenarios.AsParallel().AsOrdered().Select(entry =>
            {
                var handResult = entry.Call(hand, Board(read, entry.Owner));
                var readResult = entry.Call(read, Board(read, entry.Owner));
                return handResult == readResult ? null : $"{name}.{hook} owner {entry.Owner}, {entry.Scenario}:\n  hand: {handResult}\n  read: {readResult}";
            }).OfType<string>().ToList();
            if (difference.Count == 0) continue;
            if (Reviewed.ContainsKey($"{name}.{hook}")) continue;
            differences.AddRange(difference.Take(4));
        }
        Assert.True(compared > 0, $"{name}: no scenario compared");
        Assert.True(differences.Count == 0, string.Join("\n", differences));
    }

    [Fact]
    public void EveryReviewedDifferenceIsOne()
    {
        var stale = new List<string>();
        foreach (var key in Reviewed.Keys)
        {
            var (name, hook) = (key[..key.IndexOf('.', StringComparison.Ordinal)], key[(key.IndexOf('.', StringComparison.Ordinal) + 1)..]);
            Assert.True(HandWritten.ContainsKey(name), $"{key}: no hand-written {name}");
            var read = Assert.IsType<ReadModel>(SimModels.Get(name));
            var differs = OwnersOf(read).SelectMany(owner => Calls(hook, owner).Select(entry => (owner, entry.Call)))
                .Any(entry => entry.Call(HandWritten[name], Board(read, entry.owner)) != entry.Call(read, Board(read, entry.owner)));
            if (!differs) stale.Add(key);
        }
        foreach (var name in ReviewedCrossing.Keys)
        {
            var read = Assert.IsType<ReadModel>(SimModels.Get(name));
            if (OwnersOf(read).All(owner => HandWritten[name].HarmfulFor(owner) == read.HarmfulFor(owner))) stale.Add(name + " (crossing)");
        }
        Assert.True(stale.Count == 0, $"reviewed, but the read model does what the hand-written one did there: {string.Join(", ", stale)}");
    }

    // ---- the boards

    /// <summary>The hooks a model can answer (SimModel's), the ones with scenarios here.</summary>
    private static readonly string[] Hooks =
    {
        nameof(SimModel.ModifyDamageAdditive), nameof(SimModel.ModifyDamageMultiplicative), nameof(SimModel.ModifyDamageMultiplicativeLate),
        nameof(SimModel.ModifyBlockAdditive), nameof(SimModel.ModifyBlockMultiplicative), nameof(SimModel.AfterModifyingBlockAmount),
        nameof(SimModel.BeforeCardPlayed), nameof(SimModel.AfterCardPlayed), nameof(SimModel.AfterCardPlayedLate), nameof(SimModel.AfterCardEvent), nameof(SimModel.AfterCardDrawnEarly), nameof(SimModel.AfterPowerApplied),
        nameof(SimModel.BeforeSideTurnEndVeryEarly), nameof(SimModel.BeforeSideTurnEndEarly), nameof(SimModel.BeforeSideTurnEnd), nameof(SimModel.AfterSideTurnEnd),
        nameof(SimModel.AfterSideTurnEndLate), nameof(SimModel.ModifyCardPlayCount), nameof(SimModel.AfterModifyingCardPlayCount), nameof(SimModel.ModifyXValue),
        nameof(SimModel.AfterDamageGiven), nameof(SimModel.AfterDamageReceived), nameof(SimModel.AfterDeath), nameof(SimModel.AfterApplied),
        nameof(SimModel.BeforeSideTurnStart), nameof(SimModel.AfterSideTurnStart), nameof(SimModel.AfterSideTurnStartLate), nameof(SimModel.AfterOrbChanneled),
        nameof(SimModel.ModifyHpLostBeforeOsty), nameof(SimModel.ModifyHpLostBeforeOstyLate), nameof(SimModel.ModifyHpLostAfterOsty), nameof(SimModel.ModifyHpLostAfterOstyLate),
        nameof(SimModel.AfterModifyingHpLost),
        nameof(SimModel.ModifyOrbValue), nameof(SimModel.ModifyOrbPassiveTriggerCounts), nameof(SimModel.AfterModifyingOrbPassiveTriggerCount), nameof(SimModel.AfterOrbEvoked),
        nameof(SimModel.BeforeAttack), nameof(SimModel.AfterAttack), nameof(SimModel.ModifyDamageCap), nameof(SimModel.AfterModifyingDamageAmount),
        nameof(SimModel.BeforeDamageReceived), nameof(SimModel.AfterArrowShot), nameof(SimModel.AfterArrowImpaled),
        nameof(SimModel.ModifyPreBlockDamageTarget), nameof(SimModel.ModifyUnblockedDamageTarget), nameof(SimModel.ShouldAllowHitting), nameof(SimModel.ShouldPlay),
        nameof(SimModel.ShouldCreatureBeRemovedFromCombatAfterDeath), nameof(SimModel.StaysOnDeadOwner), nameof(SimModel.ShouldPowerBeRemovedOnDeath), nameof(SimModel.ShouldStopCombatFromEnding),
        nameof(SimModel.AfterBlockGained), nameof(SimModel.AfterBlockCleared), nameof(SimModel.AfterBlockBroken), nameof(SimModel.ShouldClearBlock), nameof(SimModel.ShouldTakeExtraTurnEarly), nameof(SimModel.ShouldTakeExtraTurn),
        nameof(SimModel.AfterTakingExtraTurn),
        nameof(SimModel.ShouldDraw), nameof(SimModel.AfterPreventingDraw), nameof(SimModel.AfterPreventingBlockClear), nameof(SimModel.ShouldFlush),
        nameof(SimModel.ShouldDieLate), nameof(SimModel.AfterPreventingDeath),
        nameof(SimModel.ModifyCardPlayResultLocation), nameof(SimModel.AfterModifyingCardPlayResultLocation),
        nameof(SimModel.ModifyPowerAmountGivenAdditive), nameof(SimModel.ModifyPowerAmountGivenMultiplicative), nameof(SimModel.ModifyPowerAmountGiven), nameof(SimModel.AfterModifyingPowerAmountGiven),
        nameof(SimModel.TryModifyPowerAmountReceived), nameof(SimModel.AfterModifyingPowerAmountReceived),
        nameof(SimModel.TryModifyEnergyCostInCombat), nameof(SimModel.TryModifyEnergyCostInCombatLate), nameof(SimModel.TryModifyStarCost),
        nameof(SimModel.TryModifyKeywordsInCombat), nameof(SimModel.AfterCreatureAddedToCombat),
        nameof(SimModel.AfterRemoved), nameof(SimModel.BeforeApplied), nameof(SimModel.BeforePowerAmountChanged),
        nameof(SimModel.AfterEnergyReset), nameof(SimModel.AfterEnergyResetLate), nameof(SimModel.BeforeHandDraw), nameof(SimModel.BeforeHandDrawLate),
        nameof(SimModel.AfterPlayerTurnStartEarly), nameof(SimModel.AfterPlayerTurnStart), nameof(SimModel.AfterPlayerTurnStartLate), nameof(SimModel.AfterAutoPrePlayPhaseEntered),
        nameof(SimModel.AfterAutoPostPlayPhaseEntered),
        nameof(SimModel.AfterDiedToDoom), nameof(SimModel.BeforePotionUsed), nameof(SimModel.AfterPotionUsed), nameof(SimModel.AfterPotionProcured), nameof(SimModel.AfterGoldGained),
        nameof(SimModel.AfterCurrentHpChanged), nameof(SimModel.AfterHandEmptied),
    };

    [Fact]
    public void EveryHookAReadModelAnswersHasScenarios()
    {
        // An orb's and an enchantment's own programs aren't a listener's hooks (the engine runs them where OrbCmd and OrbQueue do, and where its card plays): OrbParityTests and EnchantmentParityTests hold them.
        var answered = ReadModelsFile.Specs().Where(spec => spec.Kind is ModelKind.Power or ModelKind.Relic or ModelKind.Card).SelectMany(spec => spec.Hooks).Select(program => ReadModel.SimHookOf(program.Hook)).Distinct();
        Assert.All(answered, hook => Assert.Contains(hook, Hooks));
    }

    /// <summary>
    /// The owners a model is compared on: the ones the game's code can give it (the owner board: ReadModels/power-owners.json, read from where
    /// both branches apply each power; a relic is a player's), you and a teammate for a player, enemy 0 for an enemy. A pet's powers aren't
    /// simulated (Osty's hits are captured).
    /// </summary>
    private static IEnumerable<int> OwnersOf(ReadModel model)
    {
        // A relic's and a card's (decision #500: in a player's piles) are a player's.
        if (model.Spec.Kind is ModelKind.Relic or ModelKind.Card) return new[] { Who.You, Who.Teammate(0) };
        var kinds = OwnerBoardFile.KindsOf(model.Name);
        return (kinds.Contains(OwnerBoardFile.Player) ? new[] { Who.You, Who.Teammate(0) } : Array.Empty<int>()).Concat(kinds.Contains(OwnerBoardFile.Enemy) ? new[] { 0 } : Array.Empty<int>());
    }

    /// <summary>
    /// A board with the model on <paramref name="owner"/> (a power at 3, a relic armed), its values as the adapter reads them (each one its
    /// code reads, one more than its canonical value, so the state's is what's read), you and a teammate with block and cards (the teammate with two
    /// Frost orbs), two enemies.
    /// </summary>
    private static SimState Board(ReadModel model, int owner)
    {
        var state = new SimState();
        state.You = new SimPlayer { Hp = 50, MaxHp = 70, Block = 4, HandCount = 3, Energy = 3 };
        state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, Block = 0, HandCount = 2, Energy = 2, OrbCapacity = 3 });
        state.Teammates[0].Orbs.Add(new SimOrb { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 });
        state.Teammates[0].Orbs.Add(new SimOrb { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 });
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 30, Hits = new List<int> { 6 }, CanTransitionAway = true });
        state.Enemies.Add(new SimEnemy { Id = 1, Name = "E1", Hp = 25, Block = 5, Hits = new List<int> { 3, 3 }, CanTransitionAway = true });
        foreach (var variable in VarsOf(model.Spec))
        {
            var key = $"{owner}:{model.Name}:{variable.Key}";
            // A value the hand-written model had as a constant is the game's (its canonical value): the read model reads it, the same number.
            var value = variable.Key.EndsWith(".Props", StringComparison.Ordinal) || HandWrittenConstants.Contains($"{model.Name}.{variable.Key}") ? variable.Canonical : variable.Canonical + 1;
            state.Vars[key] = (int)value;
            if (value != (int)value) state.Fractions[key] = value;
        }
        // A value a read model keeps as its state ("Var.key": one its code stores, or each copy's own): the one the hand-written model read from
        // the adapter's values, on the power's one copy (or its own fields).
        foreach (var field in model.Spec.Values().OfType<HookField>().Where(field => field.Field.StartsWith(HookField.VarPrefix, StringComparison.Ordinal)).DistinctBy(field => field.Field))
        {
            var value = (int)field.Canonical + 1;
            state.Vars[$"{owner}:{model.Name}:{field.Field[HookField.VarPrefix.Length..]}"] = value;
            SimEngine.SetField(state, owner, model.HasCopies ? model.CopyFieldKey(1, field.Field) : model.FieldKey(field.Field), value);
        }
        // What a hand-written counter kept as its Data (its count: Automation's cards left), the read model keeps as a field of its own.
        if (CounterFields.TryGetValue(model.Name, out var counter))
            foreach (var (field, value) in counter.Fields) SimEngine.SetField(state, owner, model.HasCopies ? model.CopyFieldKey(1, field) : model.FieldKey(field), value);
        // The powers and relics its code asks other creatures about (creature.HasPower<T>(), Player.GetRelic<T>()), on enemy 1 and the teammate
        // (a dealer, a target; a relic on both players), so each question is asked of a creature with it and of one without; Impaled also as a teammate's copy (its
        // arrows: decision #477) on enemy 0.
        foreach (var fact in model.Spec.Values().OfType<HookFactValue>())
        {
            if (fact is { Fact: HookFact.CreatureHasPower or HookFact.CreaturePowerAmount, Of: { } power })
            {
                // Only on a creature the game can give it (the owner board): Impaled on an enemy, never on the teammate.
                var kinds = OwnerBoardFile.KindsOf(power);
                foreach (var holder in new[] { 1, Who.Teammate(0) }.Where(holder => kinds.Contains(Who.IsEnemy(holder) ? OwnerBoardFile.Enemy : OwnerBoardFile.Player)))
                    SimEngine.SetPowers(state, holder, SimEngine.PowersOf(state, holder).With(new PowerId(power), amount: 2, data: 0));
                if (power == PowerId.Impaled.Name) ScriptBuilder.Impale(state, enemyId: 0, applier: Who.Teammate(0), arrows: 1, hitCounter: 3);
            }
            if (fact is { Fact: HookFact.CreatureHasRelic, Of: { } relic })
                foreach (var holder in new[] { Who.You, Who.Teammate(0) }) SimEngine.SetRelics(state, holder, SimEngine.RelicsOf(state, holder).With(new RelicId(relic), amount: 0, data: 0));
        }
        // The questions its code asks of the fight's log, seeded as the adapter seeds the board's (HistoryLedger.Seed): none happened yet.
        var questions = model.Spec.Values().OfType<HookHistory>().Select(history => history.Query).Distinct().ToList();
        if (questions.Count > 0) state.History = questions;
        // The turn the hand-written model was told was its own (Stone Calendar's Data 0: its turn): the turn its value names.
        if (TurnVars.TryGetValue(model.Name, out var turnVar)) state.TurnNumber = state.Vars[$"{owner}:{model.Name}:{turnVar}"];
        // A power whose code asks who applied it keeps its applier as its Data (DataCreature), as the adapter reads it: you, for one that asks
        // whether its applier is a player or played the card, or compares it with a pet's owner (Sic 'Em's: its applier's Osty); else enemy 0 (one
        // that asks whether its applier died).
        static bool PetOwnersApplier(HookFactValue fact) => fact.Fact == HookFact.SameCreature
            && (fact.Creature is { Who: HookWho.Applier } && fact.Other is { PetOwner: true } || fact.Other is { Who: HookWho.Applier } && fact.Creature is { PetOwner: true });
        var playersApplier = model.Spec.Values().Any(value => value is HookFactValue { Fact: HookFact.ApplierIsPlayer or HookFact.PlayIsAppliers } || value is HookFactValue fact && PetOwnersApplier(fact));
        var powerData = PowerDataVars.TryGetValue(model.Name, out var dataVar) ? state.Vars[$"{owner}:{model.Name}:{dataVar}"] : CounterFields.TryGetValue(model.Name, out var counted) ? counted.Data
            : model.UsesApplier ? DataCreature.Of(playersApplier ? Who.You : 0) : 0;
        if (model.Spec.Kind == ModelKind.Power) SimEngine.SetPowers(state, owner, SimEngine.PowersOf(state, owner).With(new PowerId(model.Name), amount: PowerAmountVars.TryGetValue(model.Name, out var amountKey) ? state.Vars[$"{owner}:{model.Name}:{amountKey}"] : 3, data: powerData));
        var amount = RelicAmountVars.TryGetValue(model.Name, out var amountVar) ? state.Vars[$"{owner}:{model.Name}:{amountVar}"]
            : RelicAmountFields.TryGetValue(model.Name, out var amountField) ? amountField.Amount : 0;
        if (RelicAmountFields.TryGetValue(model.Name, out var countField)) SimEngine.SetField(state, owner, model.FieldKey(countField.Field), countField.Amount);
        // A relic whose amount is its value keeps no flag (SimReaders.Relics); any other starts armed.
        var data = RelicDataVars.TryGetValue(model.Name, out var relicDataVar) ? state.Vars[$"{owner}:{model.Name}:{relicDataVar}"]
            : RelicCounterFields.TryGetValue(model.Name, out var relicCounter) ? relicCounter.Data : RelicAmountVars.ContainsKey(model.Name) ? 0 : (int)RelicUse.Armed;
        if (RelicCounterFields.TryGetValue(model.Name, out var counterField)) SimEngine.SetField(state, owner, model.FieldKey(counterField.Field), counterField.Data);
        if (model.Spec.Kind == ModelKind.Relic) SimEngine.SetRelics(state, owner, SimEngine.RelicsOf(state, owner).With(new RelicId(model.Name), amount, data));
        // A power whose every step waits on its owner's monster being a class (Burrowed's Tunneler: the one monster the game gives it, whose class its code
        // casts to): its owner is that monster, as in the game. Its AfterRemoved runs as it goes, which those steps make it (Burrowed's block loss).
        if (Who.IsEnemy(owner) && state.Enemy(owner) is { } ownerEnemy
            && (model.Spec with { Hooks = model.Spec.Hooks.Where(program => program.Hook != HookName.AfterRemoved).ToList() }).Steps().ToList() is { Count: > 0 } steps
            && steps.Select(step => MonsterClassNeeded(step.When)).Distinct().ToList() is [{ } monsterClass])
            ownerEnemy.Monster = monsterClass;
        return state;
    }

    /// <summary>The monster class a step's condition needs a creature's monster to be (CreatureMonsterIs, one of its ands), or null.</summary>
    private static string? MonsterClassNeeded(HookValue? when) => when switch
    {
        HookFactValue { Fact: HookFact.CreatureMonsterIs, Of: { } monsterClass } => monsterClass,
        HookTest test => MonsterClassNeeded(test.Test),
        HookBound bound => MonsterClassNeeded(bound.Value),
        HookMath { Operation: HookOperation.And } both => MonsterClassNeeded(both.Left) ?? MonsterClassNeeded(both.Right),
        _ => null,
    };

    private static IEnumerable<HookVar> VarsOf(ModelSpec spec) => spec.Values().OfType<HookVar>().DistinctBy(variable => variable.Key);

    // ---- the calls, each a hook on a board, its result as text

    private static readonly SimCardType[] Types = { SimCardType.Attack, SimCardType.Skill, SimCardType.Power, SimCardType.Status, SimCardType.Curse };

    /// <summary>
    /// The cards drawn in a card event's scenarios: none read, a Status, an Ethereal card, and a card of each hand-written card listener's class and of
    /// another (decision #500: a card's own `card == this`, its profile's SimDrawCard.Listens).
    /// </summary>
    private static readonly SimDrawCard?[] DrawnCards = new SimDrawCard?[] { null, new SimDrawCard("status") { Status = true }, new SimDrawCard("ethereal") { Ethereal = true } }
        .Concat(CardListenerClasses.Select(name => new SimDrawCard("listens " + name) { Listens = name, Status = true, Ethereal = true }))
        .ToArray();

    /// <summary>Each hand-written card listener's class (Regret, Void) and another one's, for the scenarios that give a player cards of those classes.</summary>
    private static string[] CardListenerClasses => HandWritten.Values.Where(model => model.ListensAsACard).Select(model => model.Name).Append("OtherForTestsCard").Order(StringComparer.Ordinal).ToArray();

    private static IEnumerable<(string Scenario, Func<SimModel, SimState, string> Call)> Calls(string hook, int owner)
    {
        var others = new[] { owner, owner == Who.You ? Who.Teammate(0) : Who.You, 0 }.Distinct().ToArray();
        switch (hook)
        {
            case nameof(SimModel.ModifyDamageAdditive) or nameof(SimModel.ModifyDamageMultiplicative) or nameof(SimModel.ModifyDamageMultiplicativeLate):
                foreach (var damage in Damages(owner))
                    yield return ($"{damage}", (model, state) => Number(hook switch
                    {
                        nameof(SimModel.ModifyDamageAdditive) => model.ModifyDamageAdditive(state, owner, damage),
                        nameof(SimModel.ModifyDamageMultiplicative) => model.ModifyDamageMultiplicative(state, owner, damage),
                        _ => model.ModifyDamageMultiplicativeLate(state, owner, damage),
                    }));
                break;
            case nameof(SimModel.AfterArrowShot):
                // A shot each player tries, with an arrow or with none, from a card's play or not: what it does (block for the others).
                foreach (var shooter in others.Where(Who.IsPlayer))
                    foreach (var withArrow in new[] { true, false })
                        foreach (var fromCard in new[] { true, false })
                            yield return ($"a shot by {shooter}, {(withArrow ? "with an arrow" : "with none")}{(fromCard ? ", from a card" : "")}", (model, state) =>
                            {
                                state.ArrowAwayAt = withArrow ? 0 : Who.None;
                                state.CurrentPlay = fromCard ? new SimCardPlay(new SimCard("Shot", SimCardType.Attack), shooter, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false) : null;
                                return Branches(model.AfterArrowShot(state, owner, shooter));
                            });
                break;
            case nameof(SimModel.AfterArrowImpaled):
                // Each player's arrow impaling each enemy.
                foreach (var shooter in others.Where(Who.IsPlayer))
                    foreach (var target in new[] { 0, 1 })
                        yield return ($"{shooter}'s arrow impales {target}", (model, state) => Branches(model.AfterArrowImpaled(state, owner, target, shooter)));
                break;
            case nameof(SimModel.BeforeDamageReceived):
                // A damage of every dealer, target, kind and card about to land (none, some), inside the damage: the state it's given changes
                // (Thorns hitting the dealer back: your Osty alive, as a dealer is).
                foreach (var damage in Damages(owner))
                    foreach (var amount in new[] { 0, 4 })
                        yield return ($"{damage}, {amount} about to land", (model, state) =>
                        {
                            state.You.WithOsty(hp: 10);
                            model.BeforeDamageReceived(state, owner, damage, amount);
                            return Branches(new[] { state }) + $" // Osty {state.You.OstyHp}";
                        });
                break;
            case nameof(SimModel.ModifyDamageCap):
                // The most a damage of every dealer, target, kind and card can be (Hook.ModifyDamage's cap).
                foreach (var damage in Damages(owner))
                    yield return ($"{damage}", (model, state) => Number(model.ModifyDamageCap(state, owner, damage)));
                break;
            case nameof(SimModel.AfterModifyingDamageAmount):
                // Its term changed a damage (the engine tells the ones that did): what it does then (a flash), inside the damage.
                foreach (var card in new[] { null, new SimCard("Strike", SimCardType.Attack) })
                    yield return ($"after it changed a damage, card {card?.Name ?? "none"}", (model, state) =>
                    {
                        model.AfterModifyingDamageAmount(state, owner, card);
                        return Branches(new[] { state });
                    });
                break;
            case nameof(SimModel.ModifyHpLostBeforeOsty) or nameof(SimModel.ModifyHpLostBeforeOstyLate) or nameof(SimModel.ModifyHpLostAfterOsty) or nameof(SimModel.ModifyHpLostAfterOstyLate):
                // The HP a hit would take as the pass starts (none, one, some, more than a cap), for every dealer, target, kind and card.
                foreach (var damage in Damages(owner))
                    foreach (var amount in new[] { 0m, 1m, 3m, 12m, 30m })
                        yield return ($"{damage}, {amount} HP", (model, state) => Number(hook switch
                        {
                            nameof(SimModel.ModifyHpLostBeforeOsty) => model.ModifyHpLostBeforeOsty(state, owner, damage, amount),
                            nameof(SimModel.ModifyHpLostBeforeOstyLate) => model.ModifyHpLostBeforeOstyLate(state, owner, damage, amount),
                            nameof(SimModel.ModifyHpLostAfterOsty) => model.ModifyHpLostAfterOsty(state, owner, damage, amount),
                            _ => model.ModifyHpLostAfterOstyLate(state, owner, damage, amount),
                        }));
                break;
            case nameof(SimModel.AfterModifyingHpLost):
                // Its pass changed the HP lost, before Osty's passes or after: what it does then (a flash, a stack spent), inside the damage.
                foreach (var afterOsty in new[] { false, true })
                    yield return ($"after its pass {(afterOsty ? "after Osty" : "before Osty")}", (model, state) =>
                    {
                        model.AfterModifyingHpLost(state, owner, afterOsty);
                        return Branches(new[] { state });
                    });
                break;
            case nameof(SimModel.ModifyBlockAdditive) or nameof(SimModel.ModifyBlockMultiplicative):
                foreach (var block in Blocks(owner))
                    yield return ($"{block}", (model, state) => Number(hook == nameof(SimModel.ModifyBlockAdditive) ? model.ModifyBlockAdditive(state, owner, block) : model.ModifyBlockMultiplicative(state, owner, block)));
                break;
            case nameof(SimModel.AfterModifyingBlockAmount):
                // Its term changed a block (the engine tells the ones that did: CreatureCmd.GainBlock), with the amount it came to and the gain's play.
                foreach (var amount in new[] { 0, 5 })
                    foreach (var play in new SimCardPlay?[] { null }.Concat(Plays(others).Where(play => play.PlayIndex == 0 && play.Card.Energy == 1)))
                        yield return ($"after it changed a block to {amount}, {(play == null ? "no play" : Describe(play))}", (model, state) =>
                        {
                            state.CurrentPlay = play;
                            model.AfterModifyingBlockAmount(state, owner, amount, play);
                            return Branches(new[] { state });
                        });
                // A play that gains block, as the engine runs it (decision #269: Stretch, Pael's Legion): BeforeCardPlayed, the block's terms (each compared),
                // AfterModifyingBlockAmount where a term changed it, a second gain the same way, AfterCardPlayed. Its card gains block, its enchantment does, or neither.
                foreach (var play in Plays(others).Where(play => play.PlayIndex == 0 && play.Card.Type is SimCardType.Skill or SimCardType.Attack))
                    foreach (var gains in new[] { "card", "enchantment", "neither" })
                        foreach (var props in new[] { SimProps.Move, SimProps.Unpowered })
                        {
                            var gaining = play with { Card = play.Card with { GainsBlock = gains == "card", Enchanted = gains == "enchantment", EnchantmentGainsBlock = gains == "enchantment" } };
                            yield return ($"a {props} block gain in {Describe(gaining)}, {gains} gaining block", (model, state) =>
                            {
                                state.CurrentPlay = gaining;
                                var terms = new StringBuilder();
                                var after = model.BeforeCardPlayed(state, owner, gaining).Select(branch =>
                                {
                                    foreach (var gain in new[] { 5, 3 })
                                    {
                                        var block = new BlockCtx(gaining.Owner, props, gaining.Card, gaining);
                                        var add = model.ModifyBlockAdditive(branch, owner, block);
                                        var multiply = model.ModifyBlockMultiplicative(branch, owner, block);
                                        terms.Append($"+{Number(add)} x{Number(multiply)} ");
                                        if (add != 0m || multiply != 1m) model.AfterModifyingBlockAmount(branch, owner, (int)((gain + add) * multiply), gaining);
                                    }
                                    return branch;
                                }).SelectMany(branch => model.AfterCardPlayed(branch, owner, gaining)).ToList();
                                return terms + Branches(after);
                            });
                        }
                break;
            case nameof(SimModel.BeforeCardPlayed) or nameof(SimModel.AfterCardPlayed):
                // A run of plays in turn, each through both hooks (a counter's count, a once-a-turn flag), each step's outcome compared.
                var run = Plays(others).Where(play => play.Owner == owner && play.PlayIndex == 0 && play.Card.Energy == 1).ToList();
                if (run.Count > 0)
                    yield return ("a run of plays in turn", (model, state) => Sequence(state, Enumerable.Range(0, 24).Select(index => run[index * 7 % run.Count] with { Serial = 200 + index }), (branch, play) =>
                    {
                        // As the engine runs a play: BeforeCardPlayed, the play started counted, the play finished counted, AfterCardPlayed.
                        branch.CurrentPlay = play;
                        // What it's the first of this turn, as it starts (SimEngine's Count: SimCardPlay.FirstThisTurn).
                        var started = play with { FirstThisTurn = SimKeys.FirstThisTurn(SimEngine.TurnOf(branch, play.Owner), play.Card) };
                        return model.BeforeCardPlayed(branch, owner, play).Select(before =>
                        {
                            var player = before.MutablePlayer(play.Owner);
                            player.Turn = SimKeys.CountPlay(SimKeys.CountPlay(player.Turn, PlayStage.Started, play.Card.Type, play.Card.Tags), PlayStage.Finished, play.Card.Type, play.Card.Tags);
                            before.CurrentPlay = started;
                            return before;
                        }).SelectMany(after => model.AfterCardPlayed(after, owner, started)).ToList();
                    }));
                foreach (var play in Plays(others))
                {
                    yield return ($"{hook} of {Describe(play)}", (model, state) =>
                    {
                        state.CurrentPlay = play;
                        return Branches(hook == nameof(SimModel.BeforeCardPlayed) ? model.BeforeCardPlayed(state, owner, play) : model.AfterCardPlayed(state, owner, play));
                    });
                    // The play's two hooks in turn, as the engine runs them (what BeforeCardPlayed binds, AfterCardPlayed acts on).
                    yield return ($"both hooks of {Describe(play)}", (model, state) =>
                    {
                        state.CurrentPlay = play;
                        return Branches(model.BeforeCardPlayed(state, owner, play).SelectMany(branch => model.AfterCardPlayed(branch, owner, play)).ToList());
                    });
                }
                break;
            case nameof(SimModel.AfterCardPlayedLate):
                // The play's Late pass (decision #549: a card's own return to its owner's hand), for each play.
                foreach (var play in Plays(others))
                    yield return ($"{hook} of {Describe(play)}", (model, state) =>
                    {
                        state.CurrentPlay = play;
                        return Branches(model.AfterCardPlayedLate(state, owner, play));
                    });
                break;
            case nameof(SimModel.AfterCardEvent):
                // Twelve of each event in turn (a counter's count, a once-a-turn flag), each step's outcome compared.
                foreach (var cardEvent in Enum.GetValues<CardEvent>().Where(_ => Who.IsPlayer(owner)))
                    yield return ($"twelve {cardEvent} for {owner} in turn", (model, state) => Sequence(state, Enumerable.Repeat(0, 12), (branch, _) => model.AfterCardEvent(branch, owner, cardEvent, owner)));
                foreach (var cardEvent in Enum.GetValues<CardEvent>())
                    foreach (var player in others.Where(Who.IsPlayer))
                        foreach (var card in new[] { null, new SimCard("Skilled", SimCardType.Skill), new SimCard("Attacker", SimCardType.Attack), new SimCard(CardId.Sadness.Name, SimCardType.Status), new SimCard(CardId.Dazed.Name, SimCardType.Status), new SimCard("Cursed", SimCardType.Curse) })
                            foreach (var drawn in DrawnCards)
                                yield return ($"{cardEvent} for {player}, card {card?.Type}, drawn {drawn?.Key}", (model, state) =>
                                {
                                    state.EventCard = card;
                                    state.DrawnCard = drawn;
                                    return Branches(model.AfterCardEvent(state, owner, cardEvent, player));
                                });
                break;
            case nameof(SimModel.AfterCardDrawnEarly):
                // Hook.AfterCardDrawn's early pass (decision #718): each player's draw of each drawn card.
                foreach (var player in others.Where(Who.IsPlayer))
                    foreach (var drawn in DrawnCards)
                        yield return ($"early draw for {player}, drawn {drawn?.Key}", (model, state) =>
                        {
                            state.DrawnCard = drawn;
                            return Branches(model.AfterCardDrawnEarly(state, owner, player));
                        });
                break;
            case nameof(SimModel.AfterPowerApplied):
                foreach (var power in new[] { PowerId.Vulnerable, PowerId.Weak, PowerId.Doom, PowerId.Strength, PowerId.Poison, PowerId.DarkShackles, PowerId.Dexterity })
                    foreach (var amount in new[] { 2, -1 })
                        foreach (var applier in others)
                            foreach (var target in new[] { 0, 1, Who.You, Who.Teammate(0) })
                                foreach (var debuff in new[] { true, false })
                                    yield return ($"{power.Name} {amount} by {applier} on {target}, debuff {debuff}", (model, state) =>
                                        Branches(model.AfterPowerApplied(state, owner, power, amount, applier, target, debuff)));
                break;
            case nameof(SimModel.AfterDamageGiven) or nameof(SimModel.AfterDamageReceived):
                // A hit of every dealer, target, kind and outcome (blocked, through, a kill), inside the damage: the state it's given changes.
                foreach (var hit in Hits(owner))
                    yield return ($"{hit}", (model, state) =>
                    {
                        if (hook == nameof(SimModel.AfterDamageGiven)) model.AfterDamageGiven(state, owner, hit); else model.AfterDamageReceived(state, owner, hit);
                        return Branches(new[] { state });
                    });
                break;
            case nameof(SimModel.ModifyPreBlockDamageTarget) or nameof(SimModel.ModifyUnblockedDamageTarget):
                // Who a damage of every dealer, target, kind and card goes to (from none so far, or from your Osty), with the owner alive and dead.
                foreach (var damage in Damages(owner))
                    foreach (var ownerHp in new[] { 0, 5 })
                        yield return ($"{damage}, its owner's HP {ownerHp}", (model, state) =>
                        {
                            if (Who.IsPet(owner)) state.You.WithOsty(hp: ownerHp).WithWuppy(hp: ownerHp);
                            return Number(hook == nameof(SimModel.ModifyPreBlockDamageTarget)
                                ? model.ModifyPreBlockDamageTarget(state, owner, damage, Who.None, amount: 4)
                                : model.ModifyUnblockedDamageTarget(state, owner, damage, amount: 4));
                        });
                break;
            case nameof(SimModel.ShouldAllowHitting) or nameof(SimModel.ShouldCreatureBeRemovedFromCombatAfterDeath):
                // Asked of every creature, alive and dead (a dead enemy 1, a dead Osty).
                foreach (var creature in new[] { owner, Who.You, Who.Teammate(0), Who.YourOsty, 0, 1 }.Distinct())
                    yield return ($"asked of {creature}", (model, state) =>
                    {
                        state.Enemy(1)!.Hp = 0;
                        state.You.WithOsty(hp: 0);
                        return hook == nameof(SimModel.ShouldAllowHitting) ? model.ShouldAllowHitting(state, owner, creature).ToString() : model.ShouldCreatureBeRemovedFromCombatAfterDeath(state, owner, creature).ToString();
                    });
                break;
            case nameof(SimModel.StaysOnDeadOwner):
                yield return ("as its owner dies", (model, state) => model.StaysOnDeadOwner(state, owner).ToString());
                break;
            case nameof(SimModel.ShouldPowerBeRemovedOnDeath):
                // Asked of every listener for each power of a dying creature (SimEngine.ComesOffAtDeath, decision #712): a buff, a debuff, a temporary one,
                // on its owner and on another creature.
                foreach (var dying in new[] { owner, Who.You, Who.Teammate(0), 1 }.Distinct())
                    foreach (var power in new[] { PowerId.Strength, PowerId.Thorns, PowerId.Weak, PowerId.Vulnerable, PowerId.PiercingWail })
                        yield return ($"{power} as {dying} dies", (model, state) => model.ShouldPowerBeRemovedOnDeath(state, owner, power, dying).ToString());
                break;
            case nameof(SimModel.ShouldPlay):
                // Every play auto-played, its card afflicted as read (a Smog card) or not, and again once its owner's Skills were afflicted with Smog.
                foreach (var play in Plays(others))
                    foreach (var affliction in new[] { SimAffliction.None, SimAffliction.Smog })
                        foreach (var afflictedSkills in new[] { false, true })
                            yield return ($"auto-playing {Describe(play)} with {affliction}{(afflictedSkills ? ", its owner's Skills afflicted with Smog" : "")}", (model, state) =>
                            {
                                if (afflictedSkills) SimEngine.SetField(state, play.Owner, SimKeys.CardsAfflicted(SimCardType.Skill), (int)SimAffliction.Smog);
                                return model.ShouldPlay(state, owner, play with { Card = play.Card with { Affliction = affliction }, AutoPlay = true }).ToString();
                            });
                break;
            case nameof(SimModel.ShouldStopCombatFromEnding):
                yield return ("as the fight would end", (model, state) => model.ShouldStopCombatFromEnding(state, owner).ToString());
                break;
            case nameof(SimModel.ModifyCardPlayResultLocation) or nameof(SimModel.AfterModifyingCardPlayResultLocation):
                // Each play's result location decided three times in turn from each location it can start at, as the engine decides it
                // (DecideCardPlay): the location, and AfterModifyingCardPlayResultLocation when it changed it (a stack used each time).
                foreach (var play in Plays(others))
                    foreach (var from in Enum.GetValues<SimResultLocation>())
                        yield return ($"the result location of {Describe(play)} from {from}, three times", (model, state) =>
                        {
                            var text = new StringBuilder();
                            for (var time = 0; time < 3; time++)
                            {
                                // A listener only while it's there: a power used up answers no more.
                                if (!SimEngine.PowersOf(state, owner).Has(new PowerId(model.Name)) && !SimEngine.RelicsOf(state, owner).Has(new RelicId(model.Name))) { text.Append("gone // "); continue; }
                                var location = model.ModifyCardPlayResultLocation(state, owner, play, from);
                                if (location != from) model.AfterModifyingCardPlayResultLocation(state, owner, play, location);
                                text.Append($"{from} -> {location}: ").Append(Branches(new[] { state })).Append(" // ");
                            }
                            return text.ToString();
                        });
                break;
            case nameof(SimModel.ModifyPowerAmountGivenAdditive) or nameof(SimModel.ModifyPowerAmountGivenMultiplicative) or nameof(SimModel.ModifyPowerAmountGiven)
                or nameof(SimModel.AfterModifyingPowerAmountGiven):
                // A power given of each kind by each giver to each creature, its amount through the model's passes as the engine runs them
                // (SimEngine.AmountGiven: the additive term, the multiplicative factor, a hand-written model's own answer), then
                // AfterModifyingPowerAmountGiven when it changed it.
                foreach (var power in new[] { PowerId.Poison, PowerId.Weak, PowerId.Vulnerable, PowerId.Strength })
                    foreach (var amount in new[] { 3, -1 })
                        foreach (var applier in others)
                            foreach (var target in new[] { 0, 1, Who.You, Who.Teammate(0) })
                                foreach (var debuff in new[] { true, false })
                                    yield return ($"{power.Name} {amount} given by {applier} to {target}, debuff {debuff}", (model, state) =>
                                    {
                                        var given = amount + model.ModifyPowerAmountGivenAdditive(state, owner, power, amount, applier, target, debuff);
                                        given = (int)(given * model.ModifyPowerAmountGivenMultiplicative(state, owner, power, given, applier, target, debuff));
                                        given = model.ModifyPowerAmountGiven(state, owner, power, given, applier, target, debuff);
                                        if (given != amount) model.AfterModifyingPowerAmountGiven(state, owner, power);
                                        return $"{amount} -> {given}: " + Branches(new[] { state });
                                    });
                break;
            case nameof(SimModel.TryModifyPowerAmountReceived) or nameof(SimModel.AfterModifyingPowerAmountReceived):
                // A power received of each kind from each applier by each creature, twice (what the first changes, the second sees), then
                // AfterModifyingPowerAmountReceived when the model's Try answered true (SimEngine.AmountReceived).
                foreach (var power in new[] { PowerId.Strength, PowerId.Weak, PowerId.Dexterity })
                    foreach (var amount in new[] { 3, -1 })
                        foreach (var applier in others)
                            foreach (var target in new[] { 0, Who.You, Who.Teammate(0) })
                                yield return ($"{power.Name} {amount} received by {target} from {applier}", (model, state) =>
                                {
                                    var text = new System.Text.StringBuilder();
                                    for (var time = 0; time < 2; time++)
                                    {
                                        var modifies = model.TryModifyPowerAmountReceived(state, owner, power, amount, applier, target, debuff: amount < 0, powerTarget: Who.None, out var received);
                                        if (modifies) model.AfterModifyingPowerAmountReceived(state, owner, power);
                                        text.Append($"{amount} -> {received} ({modifies}): ").Append(Branches(new[] { state })).Append(" // ");
                                    }
                                    return text.ToString();
                                });
                break;
            case nameof(SimModel.TryModifyEnergyCostInCombat) or nameof(SimModel.TryModifyEnergyCostInCombatLate):
                // A card of each type, Ethereal or not, Entangled or not, in your hand or being played, yours or a teammate's, at each cost so far
                // (SimEngine.HandCost): both passes' answers and the costs they leave.
                foreach (var (tags, type) in CostedTags.SelectMany(tags => new[] { SimCardType.Attack, SimCardType.Skill, SimCardType.Power }.Select(type => (tags, type))))
                    foreach (var ethereal in new[] { false, true })
                        foreach (var affliction in new[] { SimAffliction.None, SimAffliction.Entangled })
                            foreach (var pile in new[] { SimCardPile.Hand, SimCardPile.Play })
                                foreach (var player in new[] { Who.You, Who.Teammate(0) })
                                    foreach (var cost in new[] { 0, 1, 3 })
                                    {
                                        var costed = new SimCostedCard(new SimCard("Costed", type) { Ethereal = ethereal, Affliction = affliction, Tags = tags }, player, pile);
                                        yield return ($"{type}{Facts(costed.Card)} ethereal {ethereal} {affliction} in {pile} of {player} at {cost}", (model, state) =>
                                        {
                                            var first = model.TryModifyEnergyCostInCombat(state, owner, costed, cost, out var afterFirst);
                                            var late = model.TryModifyEnergyCostInCombatLate(state, owner, costed, cost, out var afterLate);
                                            return $"{first} {afterFirst} / {late} {afterLate}";
                                        });
                                    }
                break;
            case nameof(SimModel.TryModifyStarCost):
                // The same cards at each star cost so far (SimEngine.HandStarCost): the answer and the cost it leaves.
                foreach (var (tags, type) in CostedTags.SelectMany(tags => new[] { SimCardType.Attack, SimCardType.Skill, SimCardType.Power }.Select(type => (tags, type))))
                    foreach (var pile in new[] { SimCardPile.Hand, SimCardPile.Play })
                        foreach (var player in new[] { Who.You, Who.Teammate(0) })
                            foreach (var cost in new[] { 0, 1, 3 })
                            {
                                var costed = new SimCostedCard(new SimCard("Costed", type) { Tags = tags }, player, pile);
                                yield return ($"{type}{Facts(costed.Card)} in {pile} of {player} at {cost} stars", (model, state) =>
                                    $"{model.TryModifyStarCost(state, owner, costed, cost, out var after)} {after}");
                            }
                break;
            case nameof(SimModel.TryModifyKeywordsInCombat):
                // A card of each type, Hexed or not, Ethereal or not, yours or a teammate's (SimEngine.KeywordAdded): the keyword the pass adds.
                foreach (var (tags, type) in CostedTags.SelectMany(tags => new[] { SimCardType.Attack, SimCardType.Skill, SimCardType.Curse }.Select(type => (tags, type))))
                    foreach (var affliction in new[] { SimAffliction.None, SimAffliction.Hexed })
                        foreach (var ethereal in new[] { false, true })
                            foreach (var player in new[] { Who.You, Who.Teammate(0) })
                            {
                                var asked = new SimCostedCard(new SimCard("Asked", type) { Affliction = affliction, Ethereal = ethereal, Tags = tags }, player, SimCardPile.Hand);
                                yield return ($"{type}{Facts(asked.Card)} {affliction} ethereal {ethereal} of {player}", (model, state) => model.TryModifyKeywordsInCombat(state, owner, asked).ToString());
                            }
                break;
            case nameof(SimModel.AfterCreatureAddedToCombat):
                // A creature joining the fight on either side: an enemy (one of the board's), and you (a player's side).
                foreach (var creature in new[] { 1, Who.You })
                    yield return ($"{creature} added", (model, state) => Branches(model.AfterCreatureAddedToCombat(state, owner, creature)));
                break;
            case nameof(SimModel.ShouldTakeExtraTurnEarly) or nameof(SimModel.ShouldTakeExtraTurn):
                // Asked of every player as the players' turn is over (SimEngine.ExtraTurns).
                foreach (var player in new[] { Who.You, Who.Teammate(0) })
                    yield return ($"asked of {player}", (model, state) =>
                        $"{model.ShouldTakeExtraTurnEarly(state, owner, player)} {model.ShouldTakeExtraTurn(state, owner, player)}");
                break;
            case nameof(SimModel.AfterTakingExtraTurn):
                // The extra turn it gave each player begins (SimEngine.TakeExtraTurns, decision #906).
                foreach (var player in new[] { Who.You, Who.Teammate(0) })
                    yield return ($"the extra turn of {player} begins", (model, state) => Branches(model.AfterTakingExtraTurn(state, owner, player)));
                break;
            case nameof(SimModel.ShouldDraw) or nameof(SimModel.AfterPreventingDraw):
                // Asked of every player's draw (SimEngine.DrawStopper, decision #702), on the players' side and the enemies'; one it stops told AfterPreventingDraw.
                foreach (var player in new[] { Who.You, Who.Teammate(0) })
                    foreach (var enemiesSide in new[] { false, true })
                        yield return ($"{player} draws{(enemiesSide ? ", on the enemies' turn" : "")}", (model, state) =>
                        {
                            state.EnemyTurnNow = enemiesSide;
                            var draws = model.ShouldDraw(state, owner, player);
                            if (!draws) model.AfterPreventingDraw(state, owner, player);
                            return $"{draws} {Branches(new[] { state })}";
                        });
                break;
            case nameof(SimModel.ShouldDieLate) or nameof(SimModel.AfterPreventingDeath):
                // Asked of each player at 0 HP (SimEngine.AtZero, decision #715); one whose death it holds back told AfterPreventingDeath (SimEngine.HeldBackDeaths).
                foreach (var player in new[] { Who.You, Who.Teammate(0) })
                    yield return ($"{player} at 0", (model, state) =>
                    {
                        var dying = state.MutablePlayer(player);
                        (dying.Hp, dying.MaxHp) = (0, 60);
                        var dies = model.ShouldDieLate(state, owner, player);
                        if (!dies) model.AfterPreventingDeath(state, owner, player);
                        return $"{dies} {Branches(new[] { state })}";
                    });
                break;
            case nameof(SimModel.ShouldFlush):
                // Asked of every player's hand as the players' turn ends (SimEngine.FlushHands, decision #707).
                foreach (var player in new[] { Who.You, Who.Teammate(0) })
                    yield return ($"{player}'s hand", (model, state) => $"{model.ShouldFlush(state, owner, player)}");
                break;
            case nameof(SimModel.ShouldClearBlock) or nameof(SimModel.AfterPreventingBlockClear):
                // Asked of every creature as its side's turn starts; one whose block it keeps told AfterPreventingBlockClear (SimEngine.KeepsBlock, decision #706).
                foreach (var creature in new[] { owner, Who.You, Who.Teammate(0), 0, 1 }.Distinct())
                    yield return ($"asked of {creature}", (model, state) =>
                    {
                        var clears = model.ShouldClearBlock(state, owner, creature);
                        if (!clears) model.AfterPreventingBlockClear(state, owner, creature);
                        return $"{clears} {Branches(new[] { state })}";
                    });
                break;
            case nameof(SimModel.AfterBlockGained):
                // A block gain of every player (the owner, another), of none and some (odd, so a half rounds), with a card's play and without, on the
                // players' side and the enemies' (decision #559: Juggernaut's hit, Beacon of Hope's share).
                foreach (var gainer in new[] { owner, Who.You, Who.Teammate(0) }.Distinct().Where(Who.IsPlayer))
                    foreach (var amount in new[] { 0, 1, 7 })
                        foreach (var play in new SimCardPlay?[] { null }.Concat(Plays(others).Where(play => play.PlayIndex == 0 && play.Card.Energy == 1).Take(1)))
                            foreach (var enemiesSide in new[] { false, true })
                                yield return ($"{gainer} gains {amount} block, {(play == null ? "no play" : Describe(play))}{(enemiesSide ? ", on the enemies' turn" : "")}", (model, state) =>
                                {
                                    state.CurrentPlay = play;
                                    state.EnemyTurnNow = enemiesSide;
                                    return Branches(model.AfterBlockGained(state, owner, gainer, amount, play?.Card));
                                });
                break;
            case nameof(SimModel.AfterBlockCleared):
                // Told for each creature of the side whose turn starts, once their blocks are cleared (decision #567): the owner, another player, your Osty,
                // an enemy; on turns 2, 3 and 4 (Horn Cleat's turn, Captain's Wheel's and Sparkling Rouge's, and one after).
                foreach (var creature in new[] { owner, Who.You, Who.Teammate(0), Who.YourOsty, 0 }.Distinct())
                    foreach (var turn in new[] { 2, 3, 4 })
                        yield return ($"{creature}'s block cleared on turn {turn}", (model, state) =>
                        {
                            state.TurnNumber = turn;
                            return Branches(model.AfterBlockCleared(state, owner, creature));
                        });
                break;
            case nameof(SimModel.AfterBlockBroken):
                // A block broken on every creature, by every breaker (a damage's dealer, a block loss's player; your Osty; no one), inside the hit.
                foreach (var target in new[] { owner, 0, 1, Who.You, Who.Teammate(0) }.Distinct())
                    foreach (var breaker in new int?[] { owner, Who.You, Who.YourOsty, Who.Teammate(0), 0, null }.Distinct())
                        yield return ($"{target}'s block broken by {breaker?.ToString() ?? "no one"}", (model, state) =>
                        {
                            model.AfterBlockBroken(state, owner, target, breaker);
                            return Branches(new[] { state });
                        });
                break;
            case nameof(SimModel.AfterDeath):
                // A creature dies (the applier, another enemy, the owner), then the players' turn ends: what the death changed shows there.
                foreach (var dead in new[] { 0, 1, owner }.Distinct().Where(Who.IsEnemy))
                    yield return ($"enemy {dead} dies, then the players' turn ends", (model, state) =>
                    {
                        state.Enemy(dead)!.Hp = 0;
                        model.AfterDeath(state, owner, dead, removalPrevented: false);
                        return Branches(new[] { state }) + " // " + Sequence(state, TurnEndHooks, (branch, turnEndHook) => turnEndHook(model, branch, owner));
                    });
                break;
            case nameof(SimModel.AfterCurrentHpChanged):
                // Every creature's HP changed (SimEngine.TellHpChanged, decision #424): a player's, a pet's, an enemy's, by a big loss, a small one and
                // a gain, a player's HP moved by it first (as the engine tells it after the change).
                foreach (var creature in new[] { owner, Who.You, Who.YourOsty, Who.Teammate(0), Who.OstyOf(Who.Teammate(0)), 0, 1 }.Distinct())
                    foreach (var delta in new[] { -30, -5, 5 })
                        yield return ($"{creature}'s HP changes by {delta}", (model, state) =>
                        {
                            if (Who.IsPlayer(creature) && state.Player(creature) is { } player)
                                state.MutablePlayer(creature).Hp = Math.Clamp(player.Hp + delta, 1, player.MaxHp);
                            model.AfterCurrentHpChanged(state, owner, creature, delta);
                            return Branches(new[] { state });
                        });
                break;
            case nameof(SimModel.AfterDiedToDoom):
                // A Doom kill took one enemy, or both (DoomPower.DoomKill tells the list it killed).
                foreach (var killed in new[] { new[] { 0 }, new[] { 0, 1 } })
                    yield return ($"enemies {string.Join(" and ", killed)} die to Doom", (model, state) =>
                    {
                        foreach (var dead in killed) state.Enemy(dead)!.Hp = 0;
                        model.AfterDiedToDoom(state, owner, killed);
                        return Branches(new[] { state });
                    });
                break;
            case nameof(SimModel.AfterApplied):
                // The power lands on its owner (new, or on top of the one there), by each applier, as SimEngine.ApplyPower lands it; then the
                // players' turn ends, where what it set up shows.
                foreach (var applier in others)
                    foreach (var fresh in new[] { true, false })
                        yield return ($"applied by {applier}, {(fresh ? "new" : "on top")}, then the players' turn ends", (model, state) =>
                        {
                            var power = new PowerId(model.Name);
                            if (fresh) SimEngine.SetPowers(state, owner, SimEngine.PowersOf(state, owner).Without(power));
                            Land(model, state, owner, applier, power, amount: 2, had: !fresh);
                            return Branches(new[] { state }) + " // " + Sequence(state, TurnEndHooks, (branch, turnEndHook) => turnEndHook(model, branch, owner));
                        });
                break;
            case nameof(SimModel.BeforeApplied):
                // A new instance about to land on its owner (PowerCmd.Apply: after its amount's passes), by each applier; then the players' turn ends.
                foreach (var applier in others)
                    yield return ($"about to land, applied by {applier}, then the players' turn ends", (model, state) =>
                    {
                        model.BeforeApplied(state, owner, applier, amount: 2);
                        return Branches(new[] { state }) + " // " + Sequence(state, TurnEndHooks, (branch, turnEndHook) => turnEndHook(model, branch, owner));
                    });
                break;
            case nameof(SimModel.BeforePowerAmountChanged):
                // A power about to land or change (Hook.BeforePowerAmountChanged): the model's own on its owner, or Strength, on its owner or another.
                foreach (var target in others)
                    foreach (var self in new[] { true, false })
                        yield return ($"{(self ? "its own power" : "Strength")} on {target}, then the players' turn ends", (model, state) =>
                        {
                            model.BeforePowerAmountChanged(state, owner, self ? new PowerId(model.Name) : PowerId.Strength, amount: 2, target, applier: Who.You);
                            return Branches(new[] { state }) + " // " + Sequence(state, TurnEndHooks, (branch, turnEndHook) => turnEndHook(model, branch, owner));
                        });
                break;
            case nameof(SimModel.AfterRemoved):
                // It comes off its owner (PowerCmd.Remove: off first, then told with the amount it had), with its owner's block up and down.
                foreach (var amount in new[] { 0, 2 })
                    foreach (var block in new[] { 0, 5 })
                        yield return ($"it goes with {amount} left, its owner on {block} block", (model, state) =>
                        {
                            if (state.Enemy(owner) is { } enemy) enemy.Block = block;
                            else if (state.Player(owner) != null) state.MutablePlayer(owner).Block = block;
                            var data = SimEngine.PowersOf(state, owner).DataOf(new PowerId(model.Name));
                            SimEngine.SetPowers(state, owner, SimEngine.PowersOf(state, owner).Without(new PowerId(model.Name)));
                            model.AfterRemoved(state, owner, amount, data);
                            return Branches(new[] { state });
                        });
                break;
            case nameof(SimModel.ModifyCardPlayCount) or nameof(SimModel.AfterModifyingCardPlayCount):
                // Each play's shape decided four times in turn, as the engine decides it (DecideCardPlay): the count from 1 and from 2, and
                // AfterModifyingCardPlayCount when it changed it (a stack used each time); each count and each step's outcome compared.
                foreach (var play in Plays(others))
                    yield return ($"the play count of {Describe(play)}, four times", (model, state) =>
                    {
                        var text = new StringBuilder();
                        foreach (var from in new[] { 1, 2, 1, 1 })
                        {
                            // A listener only while it's there (the engine lists the powers and relics on the board): a power used up answers no more.
                            if (!SimEngine.PowersOf(state, owner).Has(new PowerId(model.Name)) && !SimEngine.RelicsOf(state, owner).Has(new RelicId(model.Name))) { text.Append("gone // "); continue; }
                            var count = model.ModifyCardPlayCount(state, owner, play, from);
                            if (count != from) model.AfterModifyingCardPlayCount(state, owner, play, from);
                            text.Append($"{from} -> {count}: ").Append(Branches(new[] { state })).Append(" // ");
                        }
                        return text.ToString();
                    });
                break;
            case nameof(SimModel.ModifyXValue):
                // Each play's X worked out from none to three, as the engine asks it (SimEngine.XPassesActed): the X each pass leaves, and the state after.
                foreach (var play in Plays(others))
                    yield return ($"the X of {Describe(play)}", (model, state) =>
                    {
                        var text = new StringBuilder();
                        foreach (var xValue in new[] { 0, 1, 2, 3 }) text.Append($"{xValue} -> {model.ModifyXValue(state, owner, play, xValue)}; ");
                        return text.Append(Branches(new[] { state })).ToString();
                    });
                break;
            case nameof(SimModel.BeforeSideTurnEndVeryEarly) or nameof(SimModel.BeforeSideTurnEndEarly) or nameof(SimModel.BeforeSideTurnEnd) or nameof(SimModel.AfterSideTurnEnd)
                or nameof(SimModel.AfterSideTurnEndLate):
                // The players' turn ending, every hook in the game's order (what an earlier one sets, a later one reads), on the board and with no
                // block and an empty hand; each hook's outcome compared.
                foreach (var (scenario, emptied) in new[] { ("the board", false), ("no block, an empty hand", true) })
                    yield return ($"the players' turn ending, {scenario}", (model, state) =>
                    {
                        if (emptied) foreach (var id in state.PlayerIds) { var player = state.MutablePlayer(id); player.Block = 0; player.HandCount = 0; }
                        return Sequence(state, TurnEndHooks, (branch, turnEndHook) => turnEndHook(model, branch, owner));
                    });
                // With copies of each card listener's class in each player's hand among the cards acting there (decision #503: Regret's count kept on each
                // copy, SimPlayer.TurnEndCards), a Burn between them, and a hand of 5 and 7: what each copy keeps.
                yield return ("the players' turn ending, card listeners' copies in hand", (model, state) =>
                {
                    foreach (var id in state.PlayerIds)
                    {
                        var player = state.MutablePlayer(id);
                        player.HandCount = id == owner ? 7 : 5;
                        player.TurnEndCards = new List<TurnEndCard>();
                        foreach (var listener in CardListenerClasses)
                        {
                            player.TurnEndCards.Add(new TurnEndCard(listener, listener, Amount: 0) { Source = new SimCard(listener, SimCardType.Curse) });
                            player.TurnEndCards.Add(new TurnEndCard(CardId.Burn.Name, "Burn", Amount: 2));
                            if (id == owner) player.TurnEndCards.Add(new TurnEndCard(listener, listener, Amount: 0) { Source = new SimCard(listener, SimCardType.Curse) });
                        }
                    }
                    return Sequence(state, TurnEndHooks, (branch, turnEndHook) => turnEndHook(model, branch, owner));
                });
                break;
            case nameof(SimModel.BeforeSideTurnStart) or nameof(SimModel.AfterSideTurnStart) or nameof(SimModel.AfterSideTurnStartLate):
                // The enemies' turn starting, every hook in the game's order, then a powered attack on its owner from enemy 0 and from you (what
                // a power that goes as a turn starts changed); each hook's outcome compared.
                yield return ("the enemies' turn starting", (model, state) =>
                {
                    state.EnemyTurnNow = true;
                    var after = Sequence(state, TurnStartHooks, (branch, turnStartHook) => turnStartHook(model, branch, owner));
                    var attacks = string.Join(", ", new[] { 0, Who.You }.Select(dealer => model.ModifyDamageMultiplicative(state, owner, new DamageCtx(dealer, owner, SimProps.Move, Card: null, Play: null))));
                    return after + " // attacks on its owner Ã— " + attacks;
                });
                // Your next turn starting (a projection's, decision #306): every hook of it in the game's order, for each player.
                yield return ("your next turn starting", (model, state) => YourTurnStarting(model, state, owner));
                break;
            case nameof(SimModel.AfterAutoPostPlayPhaseEntered):
                // Each player's turn ending, past its auto-plays (decision #553: Howl from Beyond's), each player's in turn.
                foreach (var player in new[] { Who.You, Who.Teammate(0) })
                    yield return ($"{hook} for {player}", (model, state) => Branches(model.AfterAutoPostPlayPhaseEntered(state, owner, player)));
                yield return ($"{hook} for each player in turn", (model, state) =>
                    Sequence(state, new[] { Who.You, Who.Teammate(0) }, (branch, player) => model.AfterAutoPostPlayPhaseEntered(branch, owner, player)));
                break;
            case nameof(SimModel.AfterEnergyReset) or nameof(SimModel.AfterEnergyResetLate) or nameof(SimModel.BeforeHandDraw) or nameof(SimModel.BeforeHandDrawLate)
                or nameof(SimModel.AfterPlayerTurnStartEarly) or nameof(SimModel.AfterPlayerTurnStart) or nameof(SimModel.AfterPlayerTurnStartLate) or nameof(SimModel.AfterAutoPrePlayPhaseEntered):
                yield return ("your next turn starting", (model, state) => YourTurnStarting(model, state, owner));
                break;
            case nameof(SimModel.BeforePotionUsed) or nameof(SimModel.AfterPotionUsed):
                // A potion each player uses, at no one and at enemy 0, with potions still in their belt and with none left (Belt Buckle's test):
                // what it does (decision #313).
                foreach (var user in others.Where(Who.IsPlayer))
                    foreach (var left in new[] { 0, 2 })
                        foreach (var target in new[] { Who.None, 0 })
                            yield return ($"a potion of {user}'s used at {target}, {left} left", (model, state) =>
                            {
                                if (state.Player(user) is null) return "no such player";
                                state.MutablePlayer(user).Potions = left;
                                var use = new SimPotionUse("Potion", user, target);
                                return Branches(hook == nameof(SimModel.BeforePotionUsed) ? model.BeforePotionUsed(state, owner, use) : model.AfterPotionUsed(state, owner, use));
                            });
                break;
            case nameof(SimModel.AfterHandEmptied):
                // Each player's hand emptied (decision #436), in the phase of your turn a play, an auto-play as your turn ends and the enemies' turn are in
                // (Unceasing Top's IsValidPhase), with cards left in their draw pile and with none read.
                foreach (var player in others.Where(Who.IsPlayer))
                    foreach (var phase in new[] { SimTurnPhase.Play, SimTurnPhase.AutoPostPlay, SimTurnPhase.None })
                        foreach (var pile in new[] { true, false })
                            yield return ($"{player}'s hand emptied in the {phase} phase, {(pile ? "cards" : "no pile read")} to draw", (model, state) =>
                            {
                                if (state.Player(player) is null) return "no such player";
                                state.EndOfTurnNow = phase == SimTurnPhase.AutoPostPlay;
                                state.EnemyTurnNow = phase == SimTurnPhase.None;
                                var emptied = state.MutablePlayer(player);
                                emptied.HandCount = 0;
                                emptied.Draw = pile ? new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("plain"), Count: 3) } } : null;
                                return Branches(model.AfterHandEmptied(state, owner, player));
                            });
                break;
            case nameof(SimModel.AfterPotionProcured) or nameof(SimModel.AfterGoldGained):
                // A potion procured by (gold gained by) each player, with none in their belt before it and with some (decision #362).
                foreach (var player in others.Where(Who.IsPlayer))
                    foreach (var held in new[] { 1, 3 })
                        yield return ($"{(hook == nameof(SimModel.AfterGoldGained) ? "gold" : "a potion")} for {player}, {held} in the belt", (model, state) =>
                        {
                            if (state.Player(player) is null) return "no such player";
                            state.MutablePlayer(player).Potions = held;
                            return Branches(hook == nameof(SimModel.AfterGoldGained) ? model.AfterGoldGained(state, owner, player) : model.AfterPotionProcured(state, owner, player));
                        });
                break;
            case nameof(SimModel.AfterOrbChanneled):
                // Twelve orbs channeled for its owner in turn (a counter's count), and one for each other player.
                if (Who.IsPlayer(owner))
                    yield return ($"twelve orbs channeled for {owner} in turn", (model, state) => Sequence(state, Enumerable.Repeat(0, 12), (branch, _) => model.AfterOrbChanneled(branch, owner, owner)));
                foreach (var player in others.Where(Who.IsPlayer))
                    yield return ($"an orb channeled for {player}", (model, state) => Branches(model.AfterOrbChanneled(state, owner, player)));
                break;
            case nameof(SimModel.BeforeAttack) or nameof(SimModel.AfterAttack):
                // Two attacks in turn, as the engine runs one (SimEngine.RunAttack: BeforeAttack, its hits' damage worked out, AfterAttack), of every
                // attacker, props and card: each step's outcome and the damage a hit of each attack gets compared (what an attack kept, the next one
                // reads). Osty's attacks with him alive, and once at 0 HP (he died during it).
                foreach (var attacker in new[] { owner, Who.You, Who.YourOsty, Who.Teammate(0) }.Distinct().Where(attacker => !Who.IsEnemy(attacker)))
                    foreach (var props in new[] { SimProps.Move, SimProps.Move | SimProps.Unpowered, SimProps.Move | SimProps.FromArrow })
                        foreach (var type in new SimCardType?[] { SimCardType.Attack, SimCardType.Skill, null })
                            foreach (var ostyHp in attacker == Who.YourOsty ? new[] { 5, 0 } : new[] { 5 })
                                yield return ($"two attacks by {attacker}, {props}, card {type?.ToString() ?? "none"}{(ostyHp == 0 ? ", Osty at 0 HP" : "")}", (model, state) =>
                                {
                                    state.You.WithOsty(hp: ostyHp);
                                    var player = attacker == Who.YourOsty ? Who.You : attacker;
                                    var text = new StringBuilder();
                                    IEnumerable<SimState> states = new[] { state };
                                    foreach (var id in new[] { 1, 2 })
                                    {
                                        var card = type is { } cardType ? new SimCard(id == 1 ? "First" : "Second", cardType) : null;
                                        var play = new SimCardPlay(card ?? new SimCard("Played", SimCardType.Skill), player, Target: 0, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
                                        var attack = new AttackInfo(id, attacker, props, card);
                                        var hit = new DamageCtx(attacker, Target: 0, props, card, card == null ? null : play);
                                        states = states.SelectMany(branch =>
                                        {
                                            branch.CurrentPlay = play;
                                            branch.CurrentAttack = id;
                                            return model.BeforeAttack(branch, owner, attack);
                                        }).ToList();
                                        text.Append(Branches(states)).Append(" // hit: ")
                                            .Append(string.Join(",", states.Select(branch => $"{Number(model.ModifyDamageAdditive(branch, owner, hit))} x{Number(model.ModifyDamageMultiplicative(branch, owner, hit))}")))
                                            .Append(" // ");
                                        states = states.SelectMany(branch => model.AfterAttack(branch, owner, attack)).ToList();
                                        foreach (var branch in states) branch.CurrentAttack = 0;
                                        text.Append(Branches(states)).Append(" // ");
                                    }
                                    return text.ToString();
                                });
                break;
            // The orbs' hooks (decision #214): every orb kind, each player's, front or not, from every value and count.
            case nameof(SimModel.ModifyOrbValue):
                foreach (var orb in Orbs(others))
                    foreach (var value in new[] { -2m, 0m, 3m, 8m })
                        yield return ($"{orb}, value {value}", (model, state) => Number(model.ModifyOrbValue(state, owner, orb, value)));
                break;
            case nameof(SimModel.ModifyOrbPassiveTriggerCounts):
                foreach (var orb in Orbs(others))
                    foreach (var count in new[] { 1, 2 })
                        yield return ($"{orb}, count {count}", (model, state) => Number(model.ModifyOrbPassiveTriggerCounts(state, owner, orb, count)));
                break;
            case nameof(SimModel.AfterModifyingOrbPassiveTriggerCount):
                foreach (var orb in Orbs(others))
                    yield return ($"{orb}", (model, state) =>
                    {
                        model.AfterModifyingOrbPassiveTriggerCount(state, owner, orb);
                        return Branches(new[] { state });
                    });
                break;
            case nameof(SimModel.AfterOrbEvoked):
                // An evoke of each kind by each player, its target alive, dead, or none.
                foreach (var orb in Orbs(others))
                    foreach (var targets in new[] { new[] { 0 }, new[] { 0, 1 }, Array.Empty<int>() })
                        foreach (var killed in new[] { false, true })
                            yield return ($"{orb}, targets {string.Join(",", targets)}{(killed ? ", the first dead" : "")}", (model, state) =>
                            {
                                if (killed && state.Enemy(0) is { } first) first.Hp = 0;
                                state.OrbTargets = targets;
                                return Branches(model.AfterOrbEvoked(state, owner, orb));
                            });
                break;
        }
    }

    /// <summary>An orb of each kind of each player's, in front or not.</summary>
    private static IEnumerable<OrbCtx> Orbs(IEnumerable<int> creatures) =>
        from player in creatures.Where(Who.IsPlayer)
        from kind in new[] { OrbKind.Lightning, OrbKind.Frost, OrbKind.Dark, OrbKind.Glass, OrbKind.Plasma }
        from index in new[] { 0, 1 }
        select new OrbCtx(player, index, kind);

    /// <summary>The hooks of the enemies' side's turn starting, in the game's order (CombatManager.StartTurn).</summary>
    /// <summary>
    /// The players' next turn starting as a projection runs it (decision #306): their side's turn, BeforeSideTurnStart, each player's SetupPlayerTurn
    /// hooks (you, then a teammate), AfterSideTurnStart and Late; each step's outcome, then a powered attack on its owner from enemy 0 and from you.
    /// </summary>
    private static string YourTurnStarting(SimModel model, SimState state, int owner)
    {
        state.EnemyTurnNow = false;
        state.SideStarting = TurnSide.Players;
        state.TurnNumber++;
        state.RoundNumber++;
        var steps = new List<Func<SimState, IEnumerable<SimState>>> { branch => model.BeforeSideTurnStart(branch, owner) };
        foreach (var player in new[] { Who.You, Who.Teammate(0) })
            steps.AddRange(new Func<SimState, IEnumerable<SimState>>[]
            {
                branch => model.AfterEnergyReset(branch, owner, player), branch => model.AfterEnergyResetLate(branch, owner, player),
                branch => model.BeforeHandDraw(branch, owner, player), branch => model.BeforeHandDrawLate(branch, owner, player),
                branch => model.AfterPlayerTurnStartEarly(branch, owner, player), branch => model.AfterPlayerTurnStart(branch, owner, player),
                branch => model.AfterPlayerTurnStartLate(branch, owner, player),
            });
        steps.Add(branch => model.AfterSideTurnStart(branch, owner));
        steps.Add(branch => model.AfterSideTurnStartLate(branch, owner));
        foreach (var player in new[] { Who.You, Who.Teammate(0) }) steps.Add(branch => model.AfterAutoPrePlayPhaseEntered(branch, owner, player));
        var after = Sequence(state, steps, (branch, step) => step(branch));
        var attacks = string.Join(", ", new[] { 0, Who.You }.Select(dealer => model.ModifyDamageMultiplicative(state, owner, new DamageCtx(dealer, owner, SimProps.Move, Card: null, Play: null))));
        return after + " // attacks on its owner Ã— " + attacks;
    }

    private static readonly Func<SimModel, SimState, int, IEnumerable<SimState>>[] TurnStartHooks =
    {
        (model, state, owner) => model.BeforeSideTurnStart(state, owner), (model, state, owner) => model.AfterSideTurnStart(state, owner),
        (model, state, owner) => model.AfterSideTurnStartLate(state, owner),
    };

    /// <summary>
    /// A power landing on its owner as SimEngine.ApplyPower lands it, with the model given in place of the one registered: its amount added, then a
    /// read model's landing (its applier, a copy of its own) and AfterApplied for a new instance or copy; a hand-written one's AfterApplied for a
    /// new instance, or for every copy of an instanced one.
    /// </summary>
    private static void Land(SimModel model, SimState state, int owner, int applier, PowerId power, int amount, bool had)
    {
        SimEngine.SetPowers(state, owner, SimEngine.PowersOf(state, owner).Add(power, amount));
        if (model is ReadModel read)
        {
            if (!had && read.UsesApplier) SimEngine.SetPowers(state, owner, SimEngine.PowersOf(state, owner).With(power, SimEngine.PowersOf(state, owner)[power], DataCreature.Of(applier)));
            var copy = read.Land(state, owner, applier, amount, had);
            if (!had || copy > 0) read.AfterApplied(state, owner, applier, amount, copy);
        }
        else if (!had || model.Instanced) model.AfterApplied(state, owner, applier, amount);
    }

    /// <summary>The hooks of the players' side's turn ending, in the game's order (decision #51).</summary>
    private static readonly Func<SimModel, SimState, int, IEnumerable<SimState>>[] TurnEndHooks =
    {
        (model, state, owner) => model.BeforeSideTurnEndVeryEarly(state, owner), (model, state, owner) => model.BeforeSideTurnEndEarly(state, owner),
        (model, state, owner) => model.BeforeSideTurnEnd(state, owner), (model, state, owner) => model.AfterSideTurnEnd(state, owner),
        (model, state, owner) => model.AfterSideTurnEndLate(state, owner),
    };

    /// <summary>
    /// The facts a played card is generated with besides its type, cost and owner, so every tag and flag the readers test of a card played is asked
    /// both ways (decision #493): none but the energy-2 card's Wah (variant 0); a Strike, Shiv, Cho and Minion card aimed at one enemy, a replay's copy,
    /// enchanted, a Skill gaining block (variant 1); a Defend, Ki, Osty-attack and Shoot card aimed at every enemy, exhausting itself, with another card
    /// in hand that still costs (variant 2).
    /// </summary>
    private static SimCard WithFacts(SimCard card, int variant) => variant switch
    {
        1 => card with { Tags = new(card.Tags) { SimCardTag.Strike, SimCardTag.Shiv, SimCardTag.Cho, SimCardTag.Minion }, Targets = SimPlay.Target.Single, Dupe = true, Enchanted = true,
            GainsBlock = card.Type == SimCardType.Skill },
        2 => card with { Tags = new(card.Tags) { SimCardTag.Defend, SimCardTag.Ki, SimCardTag.OstyAttack, SimCardTag.Shoot }, Targets = SimPlay.Target.All, ExhaustsSelf = true, OthersInHandCost = true },
        _ => card,
    };

    private static readonly int[] FactVariants = { 0, 1, 2 };

    private static IEnumerable<SimCardPlay> Plays(int[] players)
    {
        foreach (var variant in FactVariants)
            foreach (var player in players.Where(Who.IsPlayer))
                foreach (var type in Types)
                    foreach (var energy in new[] { 0, 1, 2, 3 })
                        foreach (var (index, count) in new[] { (0, 1), (1, 2) })
                        {
                            var card = WithFacts(new SimCard("Played", type) { Energy = energy, Ethereal = energy == 1, Stars = energy == 2 ? 2 : 0, Upgradable = energy == 3, CostsX = energy == 0, StarCostX = energy == 2,
                                Tags = energy == 2 ? new() { SimCardTag.Wah } : new(), Affliction = energy switch { 1 => SimAffliction.Galvanized, 2 => SimAffliction.Tainted, _ => SimAffliction.None } }, variant);
                            // Each card play its own (SimCardPlay.Serial, numbered from 1 as the engine numbers them, a later play of a card play keeping its first's: a play a model keeps is told apart).
                            yield return new SimCardPlay(card, player, Target: 0, index, count, AutoPlay: energy == 3) { Serial = 1 + variant * 80 + Array.IndexOf(Types, type) * 16 + energy * 2 + (player == Who.You ? 0 : 1) };
                        }
    }

    /// <summary>
    /// The cards a damage comes from (decision #493): one with no tag, a Shiv, a Heavy Shot tagged Strike with its AimMultiplier, and a Sovereign Blade
    /// tagged Minion, so a damage hook's test of its card's tag, class or value is asked both ways.
    /// </summary>
    private static readonly SimCard[] DamageCards =
    {
        new("Strike", SimCardType.Attack), new(CardId.Shiv.Name, SimCardType.Attack) { Tags = new() { SimCardTag.Shiv } },
        new(CardId.HeavyShot.Name, SimCardType.Attack) { Tags = new() { SimCardTag.Strike }, Vars = new Dictionary<string, decimal> { ["AimMultiplier"] = 3m } },
        new(CardId.SovereignBlade.Name, SimCardType.Attack) { Tags = new() { SimCardTag.Minion } },
    };

    private static IEnumerable<DamageCtx> Damages(int owner)
    {
        foreach (var card in DamageCards)
            foreach (var dealer in new int?[] { owner, Who.You, Who.YourOsty, Who.Teammate(0), 0, null }.Distinct())
                foreach (var target in new[] { owner, 1, Who.You, Who.Teammate(0) }.Distinct())
                    foreach (var props in new[] { SimProps.Move, SimProps.Move | SimProps.Unpowered, SimProps.Unpowered, SimProps.None, SimProps.Move | SimProps.FromArrow })
                        foreach (var player in new[] { (int?)null, owner, Who.You, Who.Teammate(0) }.Distinct())
                        {
                            var play = player is { } playedBy && Who.IsPlayer(playedBy) ? new SimCardPlay(card, playedBy, target, PlayIndex: 0, PlayCount: 1, AutoPlay: false) : null;
                            yield return new DamageCtx(dealer, target, props, play?.Card, play);
                            if (play == null) yield return new DamageCtx(dealer, target, props, card, Play: null);
                        }
    }

    private static IEnumerable<DamageEvent> Hits(int owner)
    {
        foreach (var card in new[] { new SimCard("Strike", SimCardType.Attack), new SimCard(CardId.Shiv.Name, SimCardType.Attack) { Tags = new() { SimCardTag.Shiv, SimCardTag.Strike } } })
            foreach (var dealer in new int?[] { owner, Who.You, Who.YourOsty, Who.Teammate(0), 0, null }.Distinct())
                foreach (var target in new[] { owner, 1, Who.You, Who.Teammate(0) }.Distinct())
                    foreach (var props in new[] { SimProps.Move, SimProps.Move | SimProps.Unpowered, SimProps.Unpowered })
                        foreach (var (blocked, unblocked, killed) in new[] { (5, 0, false), (2, 4, false), (0, 9, true) })
                            yield return new DamageEvent(dealer, target, props, props.HasFlag(SimProps.Move) ? card : null, blocked + unblocked, blocked, unblocked, killed);
    }

    /// <summary>
    /// The cards a block comes from (decision #493): one with no tag, a Defend, one gaining block, one whose enchantment does, so a block hook's test of
    /// its card's tag or block is asked both ways.
    /// </summary>
    private static readonly SimCard[] BlockCards =
    {
        new("Defend", SimCardType.Skill), new("Defend", SimCardType.Skill) { Tags = new() { SimCardTag.Defend }, GainsBlock = true },
        new("Enchanted", SimCardType.Attack) { Enchanted = true, EnchantmentGainsBlock = true, Tags = new() { SimCardTag.Minion } },
    };

    private static IEnumerable<BlockCtx> Blocks(int owner)
    {
        foreach (var card in BlockCards)
            foreach (var target in new[] { owner, Who.You, Who.Teammate(0), 0 }.Distinct())
                foreach (var props in new[] { SimProps.Move, SimProps.Move | SimProps.Unpowered, SimProps.Unpowered, SimProps.None })
                    foreach (var player in new[] { (int?)null, owner, Who.You, Who.Teammate(0) }.Distinct())
                    {
                        var play = player is { } playedBy && Who.IsPlayer(playedBy) ? new SimCardPlay(card, playedBy, target, PlayIndex: 0, PlayCount: 1, AutoPlay: false) { Serial = 1 } : null;
                        yield return new BlockCtx(target, props, play?.Card, play);
                    }
    }

    /// <summary>The tags a costed card or a keyword pass's card is generated with (decision #493): none, a Shiv and a Strike, a Defend and a Minion.</summary>
    private static readonly HashSet<SimCardTag>[] CostedTags = { new(), new() { SimCardTag.Shiv, SimCardTag.Strike }, new() { SimCardTag.Defend, SimCardTag.Minion } };

    private static string Describe(SimCardPlay play) =>
        $"{play.Card.Type} by {play.Owner} costing {play.Card.Energy}{(play.Card.Ethereal ? " Ethereal" : "")}{(play.Card.Stars > 0 ? $" {play.Card.Stars} stars" : "")}{Facts(play.Card)} (play {play.PlayIndex + 1} of {play.PlayCount}{(play.AutoPlay ? ", auto" : "")})";

    /// <summary>A generated card's tags and flags, for a scenario's name.</summary>
    private static string Facts(SimCard card) =>
        (card.Tags.Count > 0 ? " [" + string.Join(",", card.Tags.Order()) + "]" : "") + (card.Targets != SimPlay.Target.None ? $" at {card.Targets}" : "") + (card.Dupe ? " dupe" : "")
        + (card.Enchanted ? " enchanted" : "") + (card.GainsBlock ? " gains block" : "") + (card.ExhaustsSelf ? " exhausts" : "") + (card.OthersInHandCost ? " others cost" : "");

    private static string Number(decimal value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// A copy without what models keep of their own: every relic entry's counter and flag, every read model's fields (its copies' amounts
    /// included, and the frozen counter models' lists of copies kept there). The power's entry holds the copies' total either way.
    /// </summary>
    private static SimState Stripped(SimState state)
    {
        var copy = state.Clone();
        // What a payout decided where it's paid kept for its tab (SimState.Payouts, decision #239): the tab's bookkeeping, not an effect; a class
        // given a row since its conversion keeps it where its hand-written model kept nothing (NewTabs).
        copy.Payouts = NamedCounts.Empty;
        foreach (var id in copy.PlayerIds)
        {
            var player = copy.MutablePlayer(id);
            foreach (var relic in player.Relics.Items) player.Relics = player.Relics.With(relic.Name, amount: 0, data: 0);
            player.Fields = NamedCounts.Empty;
            // A hand-written counter's count in its power's Data (the read model keeps it in its fields).
            foreach (var power in player.Powers.Items.Where(power => CounterFields.ContainsKey(power.Name.Name) || KeptAttackData.Contains(power.Name.Name) || KeptPlayData.Contains(power.Name.Name) || FlagInData.Contains(power.Name.Name)))
                player.Powers = player.Powers.With(power.Name, power.Amount, data: 0);
        }
        foreach (var enemy in copy.Enemies)
        {
            enemy.Fields = NamedCounts.Empty;
            foreach (var power in enemy.Powers.Items.Where(power => CounterFields.ContainsKey(power.Name.Name) || KeptAttackData.Contains(power.Name.Name) || KeptPlayData.Contains(power.Name.Name) || FlagInData.Contains(power.Name.Name)))
                enemy.Powers = enemy.Powers.With(power.Name, power.Amount, data: 0);
        }
        return copy;
    }

    /// <summary>Calls in turn, each on every branch the one before left; each step's branches as text.</summary>
    private static string Sequence<TStep>(SimState state, IEnumerable<TStep> steps, Func<SimState, TStep, IEnumerable<SimState>> call)
    {
        IEnumerable<SimState> states = new[] { state };
        var text = new StringBuilder();
        foreach (var step in steps)
        {
            // Identical branches merged after each step, as the engine merges them between its steps (decision #107): a random target's branches
            // (Serpent Form's damage on a run of plays) stay as many as the outcomes they reach.
            states = SimEngine.Then(states, branch => call(branch, step));
            text.Append(Branches(states)).Append(" // ");
        }
        return text.ToString();
    }

    /// <summary>
    /// A hook's branches as text: each one's state key, weight, what it logged and whether it's unknown, in key order, identical ones merged. What each kind of model
    /// keeps of its own is left out of the key (a relic's counter and flag on its entry, a read model's fields), as two ways of keeping the same
    /// thing: the sequences compare what they do with it.
    /// </summary>
    private static string Branches(IEnumerable<SimState> states)
    {
        // Identical branches as one, their weights summed (decision #107: a read model's steps merge them; a hand-written model's may not have).
        var lines = states.ToList().Select(branch =>
        {
            var text = new StringBuilder();
            text.Append($"key {Stripped(branch).Key():X16}");
            text.Append(" fired [" + string.Join(",", branch.Fired.Items.Select(entry => $"{entry.Name}:{entry.Amount}/{entry.Data}")) + "]");
            text.Append(" any [" + string.Join(",", branch.FiredAny.Items.Select(entry => $"{entry.Name}:{entry.Amount}/{entry.Data}")) + "]");
            if (branch.Unmodelled != null) text.Append(" unknown: " + branch.Unmodelled);
            return (Text: text.ToString(), branch.Weight);
        }).GroupBy(line => line.Text, StringComparer.Ordinal).Select(group => $"{group.Key} weight {group.Sum(line => line.Weight):0.####}").Order(StringComparer.Ordinal);
        return string.Join(" | ", lines);
    }
}
