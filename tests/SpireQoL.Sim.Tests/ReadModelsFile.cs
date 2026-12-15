using System.Runtime.CompilerServices;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The simulator tests' models read from the game's code (decision #195): the game isn't here, so they come from ReadModels/read-models.json,
/// which the catalog tests write from the installed game's code and hold to it (HookProgramTests), as the game reads them in play.
/// </summary>
internal static class ReadModelsFile
{
    public static string PathOf => Path.Combine(AppContext.BaseDirectory, "ReadModels", "read-models.json");

    /// <summary>The read models in the file, as the simulator registers them.</summary>
    public static List<ModelSpec> Specs() => File.Exists(PathOf) ? HookProgramJson.Read(File.ReadAllText(PathOf)) : new List<ModelSpec>();

    /// <summary>
    /// A class whose hooks a game update made unreadable, as the reader gives it (ModelSpec.Unread): the simulator's failure path is tested on
    /// it (ReadModelFailureTests). No game class has its name.
    /// </summary>
    public static readonly ModelSpec Unreadable = new("UnreadableForTestsPower", ModelKind.Power, Array.Empty<HookProgram>())
    {
        Unread = "UnreadableForTestsPower's hooks couldn't be read from the game's code (a game update?): what it does isn't simulated",
    };

    /// <summary>A class read whole whose program the simulator can't compile (damage to a hit's target, which no read model deals): unread too.</summary>
    public static readonly ModelSpec Uncompilable = new("UncompilableForTestsPower", ModelKind.Power,
        new[] { new HookProgram(HookName.AfterCardPlayed, new HookStep[] { new DamageStep(HookTarget.HitTarget, new HookConstant(3m), new HookConstant(4m)) }) });

    /// <summary>
    /// A power that stops the HP its owner would lose to damage from a Burn (`cardSource is Burn`): what a hit's card is, as the HP-loss passes are
    /// told it (EndOfTurnModelTests). No game class has its name.
    /// </summary>
    public static readonly ModelSpec StopsBurns = new("StopsBurnsForTestsPower", ModelKind.Power,
        new[] { new HookProgram(HookName.ModifyHpLostAfterOstyLate, Array.Empty<HookStep>()) { Returns = new HookWays(new[] {
            new HookWay(new HookFactValue(HookFact.SourceCardIs) { Of = CardId.Burn.Name }, new HookConstant(0m)),
            new HookWay(new HookConstant(1m), new HookFactValue(HookFact.HpLostSoFar)) }) } });

    /// <summary>
    /// A relic that pays its owner 2 energy as their next turn starts when they ended the turn with cards in hand: its BeforeSideTurnEnd keeps whether
    /// they did, its AfterSideTurnStart pays on it, a bonus judged on the turn's outcome (decision #483: NextTurnBonusTests). No game class has its name.
    /// </summary>
    public static readonly ModelSpec PaysForAHand = new("PaysForAHandForTestsRelic", ModelKind.Relic,
        new[] { new HookProgram(HookName.BeforeSideTurnEnd, new HookStep[] {
            new StoreFieldStep("HadCards", new HookMath(HookOperation.Greater, new HookFactValue(HookFact.OwnerHandCount), new HookConstant(0m))) { When = new HookFactValue(HookFact.TakesPart) } }) })
    {
        Payouts = new[] { new Payout(nameof(HookName.AfterSideTurnStart), new HookMath(HookOperation.And, new HookFactValue(HookFact.TakesPart), new HookField("HadCards")))
        {
            NextTurn = true, AtTheTurnsEnd = new HookMath(HookOperation.And, new HookFactValue(HookFact.TakesPart), new HookField("HadCards")), Amount = new HookConstant(2m),
        } },
    };

    /// <summary>
    /// A relic that gives its owner an extra turn while no card of theirs was played this turn (the fight's log), a bonus judged on the turn's outcome
    /// (decision #483: NextTurnBonusTests). No game class has its name.
    /// </summary>
    public static readonly ModelSpec ExtraTurnUntilAPlay = new("ExtraTurnUntilAPlayForTestsRelic", ModelKind.Relic,
        new[] { new HookProgram(HookName.ShouldTakeExtraTurnEarly, Array.Empty<HookStep>())
        {
            Returns = new HookMath(HookOperation.And, new HookFactValue(HookFact.EventIsOwners),
                new HookMath(HookOperation.Equal, new HookHistory(new HistoryQuery(HistoryKind.CardPlayFinished, HistoryScope.ThisTurn, HistoryWhose.Owner)), new HookConstant(0m))),
        } })
    {
        Payouts = new[] { new Payout(nameof(HookName.ShouldTakeExtraTurnEarly), new HookConstant(1m)) { ExtraTurn = true } },
    };

    /// <summary>
    /// A power that draws its owner a card as their turn starts ending (BeforeSideTurnEndVeryEarly, before Pael's Tears looks at their energy): a Void
    /// drawn after you end your turn (decision #485: PaelsTearsTests). No game class has its name.
    /// </summary>
    public static readonly ModelSpec DrawsAsTheTurnEnds = new("DrawsAsTheTurnEndsForTestsPower", ModelKind.Power,
        new[] { new HookProgram(HookName.BeforeSideTurnEndVeryEarly, new HookStep[] { new DrawStep(new HookConstant(1m)) { When = new HookFactValue(HookFact.TakesPart) } }) });

    /// <summary>
    /// A power whose owner gains 3 block each time any power's amount changes (AfterPowerAmountChanged, untested): a listener hearing a decrement
    /// (decision #633: PowerDecrementTests). No game class has its name.
    /// </summary>
    public static readonly ModelSpec HearsPowerChanges = new("HearsPowerChangesForTestsPower", ModelKind.Power,
        new[] { new HookProgram(HookName.AfterPowerAmountChanged, new HookStep[] { new GainBlockStep(new HookConstant(3m), new HookConstant(0m)) }) });

    /// <summary>
    /// A power whose owner gains 100 Strength plus the change each time any creature's HP changes (AfterCurrentHpChanged: HookFact.HpChange), so the
    /// change's sign shows (HpChangeSignTests). No game class has its name.
    /// </summary>
    public static readonly ModelSpec HearsHpChanges = new("HearsHpChangesForTestsPower", ModelKind.Power,
        new[] { new HookProgram(HookName.AfterCurrentHpChanged, new HookStep[] { new ApplyPowerStep("StrengthPower", HookTarget.Owner, new HookMath(HookOperation.Add, new HookFactValue(HookFact.HpChange), new HookConstant(100m))) }) });

    /// <summary>
    /// A relic whose X pass raises its owner's X below 2 to 2 (card.Owner == base.Owner &amp;&amp; originalValue &lt; 2 ? 2 : originalValue): an X pass that changes the
    /// X only on some plays, so it acts on those alone (decision #489: SimXPassTests). No game class has its name.
    /// </summary>
    public static readonly ModelSpec XFloor = new("XFloorForTestsRelic", ModelKind.Relic,
        new[] { new HookProgram(HookName.ModifyXValue, Array.Empty<HookStep>()) { Returns = new HookWays(new[] {
            new HookWay(new HookMath(HookOperation.And, new HookFactValue(HookFact.PlayIsOwners), new HookMath(HookOperation.Less, new HookFactValue(HookFact.XSoFar), new HookConstant(2m))), new HookConstant(2m)),
            new HookWay(new HookConstant(1m), new HookFactValue(HookFact.XSoFar)) }) } });

    /// <summary>
    /// A card whose own AfterCardDrawn takes 2 energy from its owner when it's the card drawn (if (card == this) PlayerCmd.LoseEnergy(2, base.Owner)): a card read
    /// from its code, a listener from its owner's piles (decision #500: CardListenerTests). No game class has its name.
    /// </summary>
    public static readonly ModelSpec LosesOnDraw = new("LosesOnDrawForTestsCard", ModelKind.Card,
        new[] { new HookProgram(HookName.AfterCardDrawn, new HookStep[] { new LoseEnergyStep(new HookConstant(2m)) { When = new HookTest("AfterCardDrawn:0001", new HookFactValue(HookFact.EventIsThisCard)) } }) });

    /// <summary>
    /// A power whose counter loop spends it as it goes (for (int i = 0; i &lt; base.Amount; i++) { GainBlock(1); PowerCmd.Decrement(this); }), its bound read
    /// before each round as the code compares it (decision #756: LoopBoundTests). No game class has its name.
    /// </summary>
    public static readonly ModelSpec SpendsWhileLooping = new("SpendsWhileLoopingForTestsPower", ModelKind.Power,
        new[] { new HookProgram(HookName.AfterAutoPostPlayPhaseEntered, new HookStep[] { new RepeatStep(new HookFactValue(HookFact.Amount),
            new HookStep[] { new GainBlockStep(new HookConstant(1m), new HookConstant(0m)), new DecrementPowerStep() }) { BoundEachRound = true } }) });

    /// <summary>
    /// The same loop with its bound kept in a local before it (int count = base.Amount; for (int i = 0; i &lt; count; i++)): its rounds worked out as it
    /// starts (decision #756: LoopBoundTests). No game class has its name.
    /// </summary>
    public static readonly ModelSpec SpendsAsKept = new("SpendsAsKeptForTestsPower", ModelKind.Power,
        new[] { new HookProgram(HookName.AfterAutoPostPlayPhaseEntered, new HookStep[] { new RepeatStep(new HookFactValue(HookFact.Amount),
            new HookStep[] { new GainBlockStep(new HookConstant(1m), new HookConstant(0m)), new DecrementPowerStep() }) }) });

    /// <summary>
    /// A power whose counter loop raises its own bound each round (for (int i = 0; i &lt; base.Amount; i++) PowerCmd.Apply(this, 1)): never ends in the game,
    /// so past the rounds the simulator follows it's unknown (decision #756: LoopBoundTests). No game class has its name.
    /// </summary>
    public static readonly ModelSpec GrowsWhileLooping = new("GrowsWhileLoopingForTestsPower", ModelKind.Power,
        new[] { new HookProgram(HookName.AfterAutoPostPlayPhaseEntered, new HookStep[] { new RepeatStep(new HookFactValue(HookFact.Amount),
            new HookStep[] { new ApplyPowerStep("GrowsWhileLoopingForTestsPower", HookTarget.Owner, new HookConstant(1m)) }) { BoundEachRound = true } }) });

    /// <summary>
    /// A relic that adds a trigger to its owner's front orb's passive (Gold-Plated Cables' ModifyOrbPassiveTriggerCounts) and gives its owner 3 block when told
    /// it changed the count (AfterModifyingOrbPassiveTriggerCount, where Gold-Plated Cables only flashes), so the telling shows (OrbTriggerCountTests). No game
    /// class has its name.
    /// </summary>
    public static readonly ModelSpec BlocksForFrontOrb = new("BlocksForFrontOrbForTestsRelic", ModelKind.Relic, new[]
    {
        new HookProgram(HookName.AfterModifyingOrbPassiveTriggerCount, new HookStep[] { new GainBlockStep(new HookConstant(3m), new HookConstant(0m)) }),
        new HookProgram(HookName.ModifyOrbPassiveTriggerCounts, Array.Empty<HookStep>()) { Returns = new HookWays(new[] {
            new HookWay(new HookMath(HookOperation.And, new HookFactValue(HookFact.OrbIsOwners), new HookFactValue(HookFact.OrbIsFront)),
                new HookMath(HookOperation.Add, new HookFactValue(HookFact.TriggerCountSoFar), new HookConstant(1m))),
            new HookWay(new HookConstant(1m), new HookFactValue(HookFact.TriggerCountSoFar)) }) },
    });

    /// <summary>A card class whose hooks a game update made unreadable (decision #500): a simulation with it in a player's piles is unknown. No game class has its name.</summary>
    public static readonly ModelSpec UnreadableCard = new("UnreadableForTestsCard", ModelKind.Card, Array.Empty<HookProgram>())
    {
        Unread = "UnreadableForTestsCard's hooks couldn't be read from the game's code (a game update?): what it does isn't simulated",
    };

    /// <summary>A monster whose own hooks a game update left unread (SimModels.MonsterUnreadReason): what it does in the fight isn't simulated.</summary>
    public static readonly ModelSpec UnreadableMonster = new("UnreadableForTestsMonster", ModelKind.Monster, Array.Empty<HookProgram>())
    {
        Unread = "UnreadableForTestsMonster's hooks couldn't be read from the game's code (a game update?): what it does isn't simulated",
    };

    /// <summary>Every power class's PowerCmd rules (decision #234), from ReadModels/power-rules.json, which the catalog tests write from the installed game.</summary>
    public static List<PowerRule> Rules()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ReadModels", "power-rules.json");
        return File.Exists(path) ? HookProgramJson.ReadRules(File.ReadAllText(path)) : new List<PowerRule>();
    }

    /// <summary>
    /// The turn's-end listeners the simulator doesn't follow (decision #303), from ReadModels/turn-end-gaps.json, which the catalog tests write from
    /// the installed game.
    /// </summary>
    public static List<TurnEndGap> TurnEndGaps()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ReadModels", "turn-end-gaps.json");
        return File.Exists(path) ? HookProgramJson.ReadTurnEndGaps(File.ReadAllText(path)) : new List<TurnEndGap>();
    }

    /// <summary>
    /// The listeners the players' next turn's start doesn't follow (decision #306), from ReadModels/turn-start-gaps.json, which the catalog tests write
    /// from the installed game.
    /// </summary>
    public static List<TurnStartGap> TurnStartGaps()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ReadModels", "turn-start-gaps.json");
        return File.Exists(path) ? HookProgramJson.ReadTurnStartGaps(File.ReadAllText(path)) : new List<TurnStartGap>();
    }

    /// <summary>
    /// What a projection's skipped commands can set off (decision #867), from ReadModels/skip-listeners.json, which the catalog tests write from the
    /// installed game.
    /// </summary>
    public static SkipListening SkipListening()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ReadModels", "skip-listeners.json");
        return File.Exists(path) ? HookProgramJson.ReadSkipListening(File.ReadAllText(path)) : Sim.SkipListening.None;
    }

    [ModuleInitializer]
    internal static void Use()
    {
        SimModels.Read = () => Specs().Append(Unreadable).Append(Uncompilable).Append(StopsBurns).Append(PaysForAHand).Append(ExtraTurnUntilAPlay).Append(DrawsAsTheTurnEnds).Append(XFloor)
            .Append(LosesOnDraw).Append(UnreadableCard).Append(HearsPowerChanges).Append(HearsHpChanges).Append(SpendsWhileLooping).Append(SpendsAsKept).Append(GrowsWhileLooping)
            .Append(BlocksForFrontOrb).Append(UnreadableMonster);
        SimModels.ReadRules = Rules;
        SimModels.ReadTurnEndGaps = TurnEndGaps;
        SimModels.ReadTurnStartGaps = TurnStartGaps;
        SimModels.ReadSkipListening = SkipListening;
    }
}
