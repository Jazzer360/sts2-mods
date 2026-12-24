namespace SpireQoL.Telemetry;

/// <summary>
/// Every skip reason the audits give (decision #578), each with its group (decision #577). A new reason is declared here, as a gap with the words its
/// open TRACKER item starts with unless it truly has nothing to check or another check holds it (the owner decides a borderline one);
/// CheckSkipReasonTests holds every gap to an open TRACKER item.
/// </summary>
public sealed partial class SkipReason
{
    // ---------------------------------------------------------------- the TRACKER items the gaps name (docs/TRACKER.md)

    private const string ShownTabsItem = "The shown-tabs check (tabs in hand against the play's start)";
    private const string IntentItem = "The intent check's skips";
    private const string AutoPlaysItem = "Auto-plays inside a play (";
    private const string DrawReactiveItem = "Draw-reactive sources (";
    private const string NoSimulationAtTargetItem = "\"fired after a random hit or kill; no simulation to tell\"";
    private const string DuringChoiceItem = "\"another action ran during your choice\"";
    private const string AimedAtTeammateItem = "\"aimed at a teammate; the simulator applies it to you\"";
    private const string StaleTabsItem = "\"its tabs were computed before another play finished\"";
    private const string ExtraTurnItem = "\"an extra turn (no enemy turn to compare)\"";
    private const string MultiplayerItem = "Multiplayer skips (";
    private const string YourPicksItem = "The player's own picks inside a play (";
    private const string DecisionsDecisionsItem = "Decisions, Decisions: one simulation of the whole play";
    private const string UnfinishedItem = "Skip reasons the play and forecast audits still count";
    private const string ForecastTimingItem = "The forecast audit skips";
    private const string CaptureItem = "Capture failures (";
    private const string NoItemOfItsOwn = "Skip reasons without an item of their own";
    private const string NotModelledItem = "Not modelled, or stopped at a cap";
    private const string WentBackItem = "A fight whose state went back (";
    private const string RunWentBackItem = "A run that went back (";

    // ---------------------------------------------------------------- why an expected skip has nothing to check

    private const string FightOver = "the fight ended before the check could look";
    private const string YourPick = "a pick inside the play is a decision of its own (decision #167)";

    // ---------------------------------------------------------------- nothing to check: what the game didn't let happen

    /// <summary>The play ended the fight: the game stopped logging (its history skips the killing hit on) or cleaned up before the check could look.</summary>
    public static readonly SkipReason FightEnded = NothingToCheck("the fight ended", FightOver);
    public static readonly SkipReason FightEndedKillsUnread = NothingToCheck("the fight ended: who it killed wasn't read", FightOver);
    public static readonly SkipReason FightEndedWithYou = NothingToCheck("the fight ended: it ended with you", FightOver);
    public static readonly SkipReason FightEndedAlive = NothingToCheck("the fight ended: alive as it ended (fled, or the fight ended with you)", FightOver);
    public static readonly SkipReason FightEndedKillingHitUnlogged = NothingToCheck("the fight ended: the game logs nothing from the killing hit on", FightOver);
    public static readonly SkipReason FightEndedPayout = NothingToCheck("the fight ended: a payout decided as your turn ends, shown for the outcomes that didn't end it", FightOver);
    public static readonly SkipReason FightEndedMadeBeforeAddFails = NothingToCheck("the fight ended: the game logs a card made before its add fails", FightOver);

    /// <summary>The play ended your turn (Void Form): the end of the turn ran before the check could look.</summary>
    public static readonly SkipReason TurnEnded = NothingToCheck("the play ended your turn", "your turn's end ran before the check could look");

    public static readonly SkipReason ProjectionNeverRolled = NothingToCheck("projection: the game never rolled the moves for the turn it was checked on", FightOver);
    /// <summary>The moves were rolled, but your turn's play, where their intents are held to the projection (decision #869), never began.</summary>
    public static readonly SkipReason ProjectionPlayNeverBegan = NothingToCheck("projection: your turn's play never began", FightOver);
    public static readonly SkipReason EventRunEnded = NothingToCheck("event option: the run ended", "the run ended before the option's outcome");
    public static readonly SkipReason BossStartAnotherFight = NothingToCheck("boss start: another fight came first", "no boss fight came next");
    public static readonly SkipReason MendLeftEarly = NothingToCheck("mend: left the rest site before the heal landed", "the heal never landed");
    public static readonly SkipReason AboutToBlow = NothingToCheck("an enemy about to blow before the play", "a Waterfall Giant about to blow explodes on its turn whatever the play does");
    public static readonly SkipReason PotionActsOnItsOwn = NothingToCheck("a potion that acts on its own", "no decision of yours: the potion used itself");
    /// <summary>
    /// Proc Tags is off (decision #861): no proc tab was drawn on any card in your hand, so the shown-tabs check has none to hold to the play's start; the
    /// play's outcome is still checked against its own prediction.
    /// </summary>
    public static readonly SkipReason ShownProcTagsOff = NothingToCheck("tabs shown: Proc Tags is off", "no proc tab is drawn in your hand while Proc Tags is off");
    /// <summary>A bonus paid in some outcomes only is a chance shown as a chance, never a mismatch.</summary>
    public static readonly SkipReason PaidInSomeOutcomes = NothingToCheck("paid in some outcomes only", "a roll decides it: shown as a chance");

    // Your pick (decision #167): which card you pick inside a play is a decision of its own, never predicted.
    public static readonly SkipReason PickTookFollowedCard = NothingToCheck("your pick inside the play took a card the simulation follows (decision #167: the pick is yours)", YourPick);
    public static readonly SkipReason PickTookCardPreviewKeeps = NothingToCheck("your pick inside the play took a card the preview leaves in your hand (decision #167: the pick is yours)", YourPick);
    public static readonly SkipReason PickExhaustedActingCard = NothingToCheck("your pick inside the play exhausted a card that acts when exhausted", YourPick);
    public static readonly SkipReason PickPlayedItself = NothingToCheck("the card you picked played itself (Sly)", YourPick);
    // A count you choose inside the play (decision #406: SimEngine.ChosenCountFromHand, ChosenCountIntoHand): your pick too (decision #578, the owner's call:
    // "Yes, a pick"); the simulation stops there, so nothing past it is checked.
    public static readonly SkipReason PickHowManyFromHand = NothingToCheck("your pick inside the play: you choose how many cards it takes from your hand", YourPick);
    public static readonly SkipReason PickHowManyIntoHand = NothingToCheck("your pick inside the play: you choose how many cards it takes into your hand", YourPick);
    // Whether you take the one card a pick you may skip offers (decision #408: SimEngine.SkippedPickUnknown, SkippedPickActedOn; Discovery, Colorless
    // Potion, Quasar, Splash): a choice of none or one, your pick as a count is (decision #581, the owner's call: "Yes, a pick").
    public static readonly SkipReason PickWhetherToTakeHandSize = NothingToCheck("your pick inside the play: you choose whether to take the card it offers, and what follows reads your hand's size", YourPick);
    public static readonly SkipReason PickWhetherToTakeActedOn = NothingToCheck("your pick inside the play: you choose whether to take the card it offers, and something acts on a card made", YourPick);

    // ---------------------------------------------------------------- held by the enemy turn's check

    public static readonly SkipReason PayoutAtTurnEnd = HeldBy("a payout decided as your turn ends: the forecast check holds what it pays", Audits.Forecast);
    public static readonly SkipReason SetOffAfterThePlay = HeldBy("set off after the play in some outcome (the turn's end or the enemies' turn start): the forecast check holds that turn", Audits.Forecast);

    // ---------------------------------------------------------------- gaps, by their TRACKER item

    // The shown-tabs check (decision #103): what the card showed in hand against the prediction as its play began.
    public static readonly SkipReason ShownNoneRecorded = Gap("tabs shown: none recorded in hand", ShownTabsItem);
    public static readonly SkipReason ShownHeld = Gap("tabs shown: held from an earlier board, or not drawn on its last frame in hand", ShownTabsItem);
    // A simulation still running as the play began is finished in the background and compared then (decision #583): still running past the play
    // check's wait (600 frames, or the fight's end), or its search stopped before the play began, it's this; one stopped at a cap is the cap's gap.
    public static readonly SkipReason ShownNotFinished = Gap("tabs shown: a simulation not finished in time", ShownTabsItem);
    public static readonly SkipReason ShownCapped = Gap("tabs shown: a simulation stopped at a cap", NotModelledItem);
    public static readonly SkipReason ShownNoHistoryPosition = Gap("tabs shown: no history position for them", ShownTabsItem);
    public static readonly SkipReason ShownBoardChanged = Gap("tabs shown: the board changed since they were drawn", ShownTabsItem);
    public static readonly SkipReason ShownNoPrediction = Gap("tabs shown: no prediction as the play began", ShownTabsItem);
    public static readonly SkipReason ShownStartUnseen = Gap("tabs shown: the play's start wasn't seen", ShownTabsItem);

    // The intent check (outside the turns: never a turn's colour).
    public static readonly SkipReason ProjectionStillOnItsWay = Gap("projection: its search was still on its way as your next turn started", IntentItem);
    public static readonly SkipReason ProjectionFailed = Gap("projection: its search failed", IntentItem);
    // Your auto-plays as the turn ended are the projection's own, held to the ones that happened (decision #588), and a teammate's too (decision #748);
    // what's left is a card played once the enemy turn began, and a teammate's card as the turn ended played other than by an auto-play.
    public static readonly SkipReason ProjectionCardPlayedAfter = Gap("projection: a card was played once the enemy turn began", IntentItem);
    public static readonly SkipReason ProjectionTeammatePlayed = Gap("projection: a teammate's card was played as the turn ended", MultiplayerItem);
    public static readonly SkipReason ProjectionEnemyDied = Gap("projection: an enemy died that it didn't have dying", IntentItem);
    public static readonly SkipReason ProjectionItsEnemyDied = NothingToCheck("projection: the enemy died before your turn's play began", "a dead enemy shows no intent");
    public static readonly SkipReason ProjectionMoveNotGiven = Gap("projection: the move rolled isn't one the forecast gave (a stun, a move set)", IntentItem);
    // Between the roll and your turn's play, where the rolled moves' intents are held to the projection (decision #869).
    public static readonly SkipReason ProjectionCardPlayedAtTurnStart = Gap("projection: a card was played as your turn started", IntentItem);
    public static readonly SkipReason ProjectionMoveChangedAtTurnStart = Gap("projection: the move rolled changed as your turn started", IntentItem);
    public static readonly SkipReason ProjectionRollUnfollowed = Gap("projection: the roll asks what the projection doesn't follow", IntentItem);
    public static readonly SkipReason ProjectionNotProjected = Gap("projection: not projected", IntentItem);
    /// <summary>What the projection didn't follow, after it (<see cref="With"/>): "projection: SummonNextTurnPower's AfterPlayerTurnStart isn't read (...)".</summary>
    public static readonly SkipReason ProjectionUnknown = Gap("projection", IntentItem);
    // The projection held to what its move dealt, a turn after it was made (decision #610).
    /// <summary>What the projection didn't follow up to the hit, after it (<see cref="With"/>).</summary>
    public static readonly SkipReason ProjectionLandedUnknown = Gap("projection as it lands", IntentItem);
    public static readonly SkipReason ProjectionLandedIntentChanged = NothingToCheck("projection as it lands: its intent changed during your turn",
        "the board changed it on your turn (your plays), which a projection leaves out: the forecast shows what lands then");
    public static readonly SkipReason ProjectionLandedItsEnemyDied = NothingToCheck("projection as it lands: its enemy died first", "a dead enemy makes no hit");
    public static readonly SkipReason ProjectionLandedAnotherDied = NothingToCheck("projection as it lands: another enemy died on your turn, and what the enemies do before its hits was part of them",
        "the board changed on your turn (your plays), which a projection leaves out: the forecast shows what lands then");
    public static readonly SkipReason ProjectionLandedYouDied = NothingToCheck("projection as it lands: you died first", "the enemy turn stopped at your death");
    public static readonly SkipReason ProjectionExtraTurn = Gap("projection: an extra turn (no enemy turn, so no move rolled)", ExtraTurnItem);
    public static readonly SkipReason ProjectionLandedExtraTurn = Gap("projection as it lands: an extra turn (no enemy turn to compare)", ExtraTurnItem);
    public static readonly SkipReason ProjectionLandedCardPlayed = NothingToCheck("projection as it lands: a card was played as your turn ended",
        "the card came from the hand that turn drew, which no one knows a turn ahead: one of your plays, which a projection leaves out");
    public static readonly SkipReason ProjectionLandedRedirected = Gap("projection as it lands: another creature took a share of its hit that can't be read (a hit on a pet itself; Osty or Wuppy on main, or one whose redirect hook isn't told)", IntentItem);
    public static readonly SkipReason ProjectionLandedHpLossUnread = Gap("projection as it lands: main records no hit's damage before its HP-loss changes, and one in the fight can act on a hit on you", IntentItem);
    public static readonly SkipReason MoveRulesUnread = Gap("the enemy's move rules couldn't be read", IntentItem);
    public static readonly SkipReason ForecastBeforeRollFailed = Gap("the forecast before the roll failed", IntentItem);
    public static readonly SkipReason RandomBranchWeight = Gap("a random branch's weight the simulator can't tell on the board", IntentItem);

    // Auto-plays inside a play.
    public static readonly SkipReason AutoPlayedCards = Gap("auto-played cards", AutoPlaysItem);
    public static readonly SkipReason RandomAutoPlays = Gap("random auto-plays", AutoPlaysItem);
    public static readonly SkipReason FiredDuringRandomAutoPlays = Gap("fired during random auto-plays", AutoPlaysItem);
    public static readonly SkipReason PickAutoPlaysHitOtherEnemies = Gap("the pick's auto-plays hit different random enemies", AutoPlaysItem);
    public static readonly SkipReason AfterAutoPlaysOrDrawReactive = Gap("after random auto-plays or a draw-reactive source", AutoPlaysItem);
    // The play's prediction held to the cards the game auto-played (decision #738).
    public static readonly SkipReason AutoPlaysNotMadeAgain = Gap("auto-played cards, and its prediction couldn't be made again as they played", AutoPlaysItem);
    public static readonly SkipReason AutoPlayNotFollowed = Gap("a card auto-played inside the play that no branch of its simulation plays there", AutoPlaysItem);

    public static readonly SkipReason FiredOnDrawnCard = Gap("fired on a drawn card; no simulation to tell", DrawReactiveItem);

    // A play whose simulation at its target is missing.
    public static readonly SkipReason FiredAfterRandomHit = Gap("fired after a random hit or kill; no simulation to tell", NoSimulationAtTargetItem);
    public static readonly SkipReason AimedTabIncomplete = Gap("an aimed tab, with no complete simulation of the target played at", NoSimulationAtTargetItem);
    public static readonly SkipReason OrbsNoOutcome = Gap("its orbs' evokes are its simulation's, and it has no finished outcome at the target it was played at", NoSimulationAtTargetItem);
    public static readonly SkipReason CountsNoOutcome = Gap("the card's counts are its simulation's, and it has no finished outcome at the target it was played at", NoSimulationAtTargetItem);
    public static readonly SkipReason SimulationNoOutcome = Gap("its simulation has no finished outcome at the target it was played at", NoSimulationAtTargetItem);
    public static readonly SkipReason PowersNoOutcome = Gap("the play has no finished outcome at its target to explain it", NoSimulationAtTargetItem);
    public static readonly SkipReason NoOutcomeForTarget = Gap("no outcome for the target it was played at", NoSimulationAtTargetItem);
    public static readonly SkipReason NoSimulatedPlayForTarget = Gap("no simulated play for its target", NoSimulationAtTargetItem);
    public static readonly SkipReason NoDeathChancesForTarget = Gap("no death chances for the target it was played at", NoSimulationAtTargetItem);

    public static readonly SkipReason AnotherActionDuringChoice = Gap("another action ran during your choice", DuringChoiceItem);
    public static readonly SkipReason AimedAtTeammate = Gap("aimed at a teammate; the simulator applies it to you", AimedAtTeammateItem);
    public static readonly SkipReason StaleTabs = Gap("its tabs were computed before another play finished", StaleTabsItem);
    public static readonly SkipReason ExtraTurn = Gap("an extra turn (where your turn's end stopped can't be read from the fight's log)", ExtraTurnItem);
    // Held at the end of that extra turn instead: the bonus is paid as your own next turn starts, after it (decision #927).
    public static readonly SkipReason ExtraTurnOfOthersFirst = NothingToCheck("an extra turn others took came first", "the forecast as that turn ended is held to it instead");
    public static readonly SkipReason ExtraTurnEnemiesActed = Gap("an extra turn forecast, and the enemies acted (not modelled)", ExtraTurnItem);

    // Multiplayer.
    public static readonly SkipReason TeammateHandChangesIt = Gap("a teammate's hand changes it; Count teammates' hands is off", MultiplayerItem);
    public static readonly SkipReason TeammatePickUnread = Gap("a teammate's end-of-turn pick from a hand not read", MultiplayerItem);
    public static readonly SkipReason TeammateCardUnknown = Gap("a teammate's hand may hold a card only they know of", MultiplayerItem);
    // Held to their picks since decision #748: left where no branch made them, or the card was of no teammate the forecast knows.
    public static readonly SkipReason TeammateAutoPlayed = Gap("a teammate auto-played a card at end of turn", MultiplayerItem);

    // Your picks read back (decision #438).
    public static readonly SkipReason PicksNoCardShown = Gap("a pick of yours among its branches, and the game showed no card picked", YourPicksItem);
    public static readonly SkipReason PicksNotMadeAgain = Gap("a pick of yours among its branches, and its prediction couldn't be made again as you picked", YourPicksItem);

    /// <summary>
    /// Why a play with a pick from your hand auto-played (Decisions, Decisions) isn't held to its state or powers after it: the pick's plays are simulated
    /// from the board as you chose, apart from what the card itself does around them (its draws before the choice; as it finishes, what spending its
    /// stars sets off, Black Hole, and its count toward Pale Blue Dot). One simulation of the whole play would close it.
    /// </summary>
    public static readonly SkipReason PickApart = Gap("your pick's auto-plays are simulated apart from the card's own effects around them", DecisionsDecisionsItem);

    // A simulation not finished.
    public static readonly SkipReason SimulationPending = Gap("simulation pending", UnfinishedItem);
    public static readonly SkipReason NoDeathChances = Gap("no death chances for this play (its simulations didn't finish)", UnfinishedItem);
    public static readonly SkipReason NoDrawnChances = Gap("no chances worked out for what it draws (its simulation didn't finish, or a pick of yours decides it)", UnfinishedItem);

    // The forecast's own timing: its search, frozen pending as your turn ended (decision #747), with no result once the enemy turn was over.
    public static readonly SkipReason ForecastNoResult = Gap("the forecast had no result by the enemy turn", ForecastTimingItem);

    // Capture failures (each an exception reported on its own).
    public static readonly SkipReason BoardAfterNotCaptured = Gap("the board after the play wasn't captured", CaptureItem);
    public static readonly SkipReason NotCaptured = Gap("not captured", CaptureItem);
    public static readonly SkipReason PowersNotCaptured = Gap("the powers before or after the play weren't captured", CaptureItem);
    public static readonly SkipReason StateUnread = Gap("couldn't read the state", CaptureItem);
    public static readonly SkipReason NoSimulation = Gap("no simulation for this card", CaptureItem);
    public static readonly SkipReason PotionUseUnread = Gap("couldn't read the potion's use", CaptureItem);
    public static readonly SkipReason ModelsNotRead = Gap("the models weren't read yet", CaptureItem);
    public static readonly SkipReason CardRuleUnread = Gap("card rule: couldn't read the card or the rule", CaptureItem);

    // The fight's state went back (decision #852: a restore of an earlier point, FightTimeline): what an audit held from before it isn't the restored
    // fight's, so its checks stop for the rest of the fight.
    public static readonly SkipReason FightWentBack = Gap("the fight's state went back (a restore of an earlier point)", WentBackItem);
    // The run went back (decision #854: a restore through the menu, RunTimeline): the checks outside fights, and the fights' checks, stop until it passes
    // the furthest floor it had seen.
    public static readonly SkipReason RunWentBack = Gap("the run went back (a restore of an earlier point through the menu)", RunWentBackItem);

    // Without an item of their own until decision #577.
    public static readonly SkipReason TurnEndAutoPlayNoBranch = Gap("an end-of-turn auto-play no branch made (another source)", NoItemOfItsOwn);
    public static readonly SkipReason TurnEndAutoPlayChangedHand = Gap("an end-of-turn auto-play that changed your hand", NoItemOfItsOwn);
    /// <summary>The session's own (SessionStats): a turn whose enemy turn came with no forecast check of it.</summary>
    public static readonly SkipReason NoCheckCame = Gap("no check came for this turn's enemy turn", NoItemOfItsOwn);
    public static readonly SkipReason FlashConditionUnread = Gap("its code flashes on a condition the reader doesn't read", NoItemOfItsOwn);
    public static readonly SkipReason CardRuleCardChanged = Gap("card rule: a card changed that the rule says it doesn't, its add not seen", NoItemOfItsOwn);
    public static readonly SkipReason EventOptionTooEarly = Gap("event option: chosen before its reading was ready", NoItemOfItsOwn);
    /// <summary>The card reward check (decision #897): what joined your deck, or your gold, is another reward's too.</summary>
    public static readonly SkipReason RewardTakenAfterThePick = Gap("card reward: another reward was taken right after the pick", NoItemOfItsOwn);

    // What the simulator doesn't follow (each SimState.Unmodelled reason is its own item by the contract), and searches stopped at a cap (violet turns).
    /// <summary>What isn't modelled, after it (<see cref="With"/>): "not modelled: you choose how many cards it takes from your hand".</summary>
    public static readonly SkipReason NotModelled = Gap("not modelled", NotModelledItem);
    public static readonly SkipReason BranchNotModelled = Gap("a branch of its simulation not modelled", NotModelledItem);
    public static readonly SkipReason StoppedAtMemoryCap = Gap("its simulation stopped at the memory cap", NotModelledItem);
    public static readonly SkipReason OutcomeCapOrUnmodelled = Gap("its outcome stopped at a cap or met something not modelled (shown with a ?)", NotModelledItem);
    public static readonly SkipReason BoardAfterCapOrUnmodelled = Gap("the board after the play: its search stopped at a cap or met something not modelled", NotModelledItem);
    public static readonly SkipReason SearchStoppedAtCap = Gap("its search stopped at a cap", NotModelledItem);
    public static readonly SkipReason SimulationCapOrUnmodelled = Gap("its simulation stopped at a cap or met something not modelled", NotModelledItem);
    public static readonly SkipReason ForecastBranchNotModelled = Gap("a branch the forecast didn't model", NotModelledItem);
    public static readonly SkipReason ForecastMemoryCap = Gap("the forecast's search stopped at its memory cap", NotModelledItem);
    public static readonly SkipReason ForecastStoppedAtCap = Gap("the forecast's search stopped at a cap", NotModelledItem);
    public static readonly SkipReason ForecastMetUnmodelled = Gap("the forecast met something not modelled", NotModelledItem);
}
