using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using SpireQoL.Procs;
using SpireQoL.Procs.Programs;
using static SpireQoL.Procs.Programs.StepValues;
using Sts2Mods.Core.Game;

namespace SpireQoL.Sim;

/// <summary>
/// A play's actions built from its program's steps (decision #193, docs/CARD_PROGRAMS.md A2): each command step of the card's code is
/// translated into the simulator's action for that command, once for every card that calls it, its values read from the step's own
/// arguments (on the board where only the game's own math gives them: damage and block terms, B1), in the order the code runs them. A
/// step on a condition is its action under that condition (decision #190): asked by the simulator as it runs when it's translated, decided
/// on the board when nothing in the play can change it, and (a gap the card scan lists) unknown where it runs when it isn't translated yet and
/// the play can change it (decision #311; the board's for a first play that reads it before any command).
/// Nothing decides on the board whether a step's action exists: its condition does, where the code puts it. It's the one translator of what
/// you play or use (decision #335): a card's OnPlay, or a potion's OnUse read as a play (SimAdapter.Potions).
/// </summary>
public static partial class SimAdapter
{
    /// <summary>
    /// The game commands a card's step is translated from (Translate), each to the simulator action standing for it. The card scan holds
    /// every command step of every card on both branches to this set or <see cref="CommandsNotTranslated"/> (StepTranslationTests).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> CommandsTranslated = new Dictionary<string, string>
    {
        ["DamageCmd.Attack"] = "AttackAction: its damage value, hits (WithHitCount's argument), targeting and dealer from its builder",
        ["CreatureCmd.GainBlock"] = "GainBlockAction: its block value through the block pipeline, to the creature its first argument names",
        ["CreatureCmd.Damage"] = "LoseHpAction on its owner (an HP cost); DamageAction on the target (no attack); a shot's damage on the target",
        ["CreatureCmd.Kill"] = "KillOstyAction (your Osty); KillEachAction (each hittable enemy a power's own question picks: End of Days' DoomPower.DoomKill)",
        ["Hook.AfterDiedToDoom"] = "KillEachAction's tell: the listeners told the list its kill went over (DoomPower.DoomKill, after its foreach)",
        ["OstyCmd.Summon"] = "SummonAction: its amount for the player its second argument names (you, or each player its loop goes over), as OstyCmd.Summon runs (SimEngine.Summon)",
        ["CreatureCmd.Heal"] = "HealAction: its amount on you, your Osty or the player it's aimed at, up to max HP",
        ["CreatureCmd.GainMaxHp"] = "GainMaxHpAction: its amount on you or the player it's aimed at, their max HP raised, then healed by it",
        ["CreatureCmd.LoseMaxHp"] = "LoseMaxHpAction: its amount off its owner's max HP (the card's), HP above the new max lost first as the card's damage",
        ["CreatureCmd.SetCurrentHp"] = "ExecuteAction (the target, on its condition)",
        ["CreatureCmd.Stun"] = "StunTargetAction (the target: its next move the stunned move)",
        ["CreatureCmd.LoseBlock"] = "StripBlockAction (the target's block)",
        ["PowerCmd.Apply"] = "ApplyPowerAction to whom its second argument names, its amount its third; a new copy aimed at a player as the code sets its aim on what it gave (decision #322)",
        ["PowerCmd.ModifyAmount"] = "ModifyAimedPowerAction: the holder's copy of a power aimed at a player, found as its code finds it (decision #322), by its offset; any other instance unknown where it runs",
        ["PowerCmd.Remove"] = "a power of the card's target taken off it (RemoveTargetPowerAction: Expose's Artifact), or of the card's owner (RemoveOwnPowerAction)",
        ["CardPileCmd.Draw"] = "CardEventAction(Drawn), or a teammate's draws, its count its own argument",
        ["CardPileCmd.DrawWithoutBlockingOnOtherPlayers"] = "the same as Draw, for each player its loop goes over",
        ["CardPileCmd.Add"] = "TakeToHandAction into your hand, TakeFromHandAction back onto your draw pile or with your whole hand",
        ["CardPileCmd.Shuffle"] = "ShuffleDrawPileAction (with the hand the play put into your draw pile)",
        ["CardPileCmd.ShuffleIfNecessary"] = "ShuffleDrawPileAction when the draw pile is empty",
        ["CardPileCmd.AutoPlayFromDrawPile"] = "AutoPlayFromDrawAction: its count, exhaust and upgrading callback",
        ["PotionCmd.TryToProcure"] = "ProcurePotionAction: a potion into the card's owner's belt while it has room, then AfterPotionProcured, when Hook.ShouldProcurePotion lets every potion it could be through on the board and none is a Fairy in a Bottle (ProcureFrom)",
        ["PlayerCmd.GainGold"] = "GainGoldAction: AfterGoldGained for the card's owner, when Hook.ModifyGoldGained leaves some of its amount on the board (GoldFrom)",
        ["MelodyCmd.LoseAll"] = "LoseMelodiesAction: every melody of the card's owner lost (their turn counts: SimKeys.LoseMelodies, decision #759)",
        ["CardCmd.AutoPlay"] = "AutoPlayCardsAction: the cards of your pile its card argument names (each of a list, one at random, a shuffled list's first so many), filtered as its code filters them, at a random enemy or the play's target (CardAutoPlayOf); a card you pick, then played, is unknown (decision #188)",
        ["CardPileCmd.AddGeneratedCardToCombat"] = "CardEventAction(Generated), about the card it makes when its code names it (its class and type), for its creator, one, into the pile it names (MadeCards)",
        ["CardPileCmd.AddGeneratedCardsToCombat"] = "the same, as many as its list holds: a Create's count, a card factory's count, the rounds of the loop that filled it",
        ["CardPileCmd.AddToCombatAndPreview"] = "the same, its count argument of the card it names, for the target's player",
        ["ForgeCmd.Forge"] = "the Sovereign Blade it makes when you have none (the first play's)",
        ["CardCmd.Exhaust"] = "TakeFromHandAction(Exhausted), the play's ExhaustFromHandAction its ActingWhenExhausted",
        ["CardCmd.Discard"] = "TakeFromHandAction(Discarded), or the cards it looked at on your draw pile",
        ["CardCmd.Upgrade"] = "UpgradeCardsAction of your cards in the piles it goes over, or of a pick from your hand (decision #615: Picked); an upgrade of a card the play makes, of another pick, or in an auto-play's callback: no action (UpgradeTargetOf)",
        ["CardCmd.ApplyKeyword"] = "EtherealInHandAction for a picked card made Ethereal; RetainInHandAction for a picked card given Retain, or with Drawn for the cards the play drew (decision #709); Sly, Exhaust or Innate: no action (KeywordGivenOf)",
        ["CardCmd.ApplySingleTurnSly"] = "no action: Sly for the turn on a picked card (KeywordGivenOf)",
        ["CardCmd.ApplySingleTurnRetain"] = "RetainInHandAction: Retain for the turn on a picked card, or with Drawn on the cards the play drew (decision #709: KeywordGivenOf)",
        ["CardCmd.Enchant"] = "no action: an enchantment on a card the play makes, whose class acts only on its card's play (EnchantsMadeCard, EnchantmentActsOnlyOnItsPlay)",
        ["CardCmd.DiscardAndDraw"] = "TakeFromHandAction(Discarded), then the draws",
        ["CardCmd.Transform"] = "TakeFromHandAction(Generated) in your hand, or a made card in its pile",
        ["CardCmd.TransformTo"] = "the same as Transform",
        ["PlayerCmd.GainEnergy"] = "CardEventAction(EnergyGained) to the player its second argument names; GainEnergyAsHeldAction for your own energy",
        ["PlayerCmd.GainStars"] = "CardEventAction(StarsGained), for the card's owner or the player it's aimed at",
        ["OrbCmd.Channel"] = "OrbAction(Channel) of its orb, into the orbs of the player its argument names",
        ["OrbCmd.EvokeNext"] = "OrbAction(EvokeFront), keeping the orb when its dequeue argument says so; every orb twice (EvokeAllTwice)",
        ["OrbCmd.AddSlots"] = "OrbAction(Slots)",
        ["OrbCmd.Passive"] = "OrbPassiveAction: each of your orbs of the class its loop goes over, its passive with no target or at the play's target (Tesla Coil's), the other loops' rounds times (PassivesOrbOf)",
        ["OrbCmd.RemoveSlots"] = "OrbAction(Slots), negative",
        ["ArrowCmd.ShootArrowAtTarget"] = "ShootAction, the attack it's given (needing the arrow), ImpaleAction",
        ["ArrowCmd.TryShootArrow"] = "ShootAction",
        ["ArrowCmd.ImpaleTarget"] = "what its delegate runs, then ImpaleAction",
        ["ArrowCmd.GainArrowSlot"] = "GainArrowSlotsAction: an arrow slot for the card's owner, with its arrow there, each round of its loop",
        ["ArrowCmd.DislodgeArrow"] = "DislodgeAllAction (the loop around it pulls every arrow of yours out)",
        [nameof(PoisonPower) + ".Trigger"] = "ModelCommandAction: the power's own command on each enemy's instance of it, as its code runs it (ModelSpec.Commands)",
    };

    /// <summary>
    /// The game commands a card's step can call that the simulator can't follow yet, each with what isn't followed: where one runs, the play's
    /// outcome is unknown (a NotModelledAction with its reason, decision #292: `?` and a range, counted by the audits), never left out. Each is
    /// an open docs/TRACKER.md item naming it (StepTranslationTests).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> CommandsNotTranslated = new Dictionary<string, string>
    {
    };

    /// <summary>
    /// The game commands a card's step can call that change nothing the simulator predicts, each with why (reviewed from the code they run, decision
    /// #292): no action, and no unknown.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> CommandsOutsideTheFight = new Dictionary<string, string>
    {
        ["MonsterModel.OnDieToDoom"] = "a monster's own reaction to dying of Doom (End of Days' kills): every override is its looks only (Torch Head Amalgam's torches)",
        ["CardPileCmd.RemoveFromDeck"] = "a card taken out of your deck (its DeckVersion): the deck outside the fight, not its piles",
        ["PlayerCmd.EndTurn"] = "the turn ended by the card: what follows is the turn's end, which the forecast simulates from the state after the play",
    };

    /// <summary>
    /// One play being translated (decision #335): the model whose code it is (the card played, or the potion used: its OnUse read as a play), its
    /// board, its program and what the steps have decided so far. What only a card has (its type, its preview's numbers, its replays, its own
    /// place in your piles) is absent for a potion, answered as the game answers it with no card.
    /// </summary>
    private sealed class StepPlay
    {
        /// <summary>The card played or the potion used.</summary>
        public required AbstractModel Model { get; init; }
        public required ModelProgram Program { get; init; }
        public required ProgramBoard Board { get; init; }
        public required Player Me { get; init; }
        public required ICombatState Combat { get; init; }
        public required IReadOnlyDictionary<Creature, int> Ids { get; init; }
        public required SimPlay Play { get; init; }
        /// <summary>The enemy the card or potion is aimed at (null: none).</summary>
        public Creature? Aimed { get; init; }
        /// <summary>Whose card it is (Who.You, or a teammate's auto-play); a potion's is yours.</summary>
        public int Owner { get; init; }
        /// <summary>The player it's aimed at (null, Who.None: none): a card's teammate, or the player a potion is used on (you, or a teammate it's thrown at).</summary>
        public Creature? Ally { get; init; }
        public int AllyId { get; init; } = Who.None;
        /// <summary>The creature the board's play target is (cardPlay.Target): the enemy a card is aimed at, or whomever a potion is used on.</summary>
        public Creature? BoardTarget { get; init; }
        /// <summary>The card played; null for a potion's use.</summary>
        public CardModel? Card => Model as CardModel;
        /// <summary>Its values (DynamicVars): the card's, or the potion's.</summary>
        public DynamicVarSet Vars => Card?.DynamicVars ?? ((PotionModel)Model).DynamicVars;
        /// <summary>Whom it can be aimed at: the card's targeting, or the potion's.</summary>
        public TargetType TargetType => Card?.TargetType ?? ((PotionModel)Model).TargetType;
        /// <summary>Its target is a player (a card aimed at a teammate; a potion used on you or a teammate): what lands on its target goes to them.</summary>
        public bool AimsAtPlayer => TargetType == TargetType.AnyAlly || Card == null && Who.IsPlayer(AllyId);
        /// <summary>The plays the adapter describes (decision #189: one, repeated by the simulator).</summary>
        public int Plays { get; init; } = 1;
        /// <summary>Each command step with everything it runs on (CardEffects.Find).</summary>
        public required Dictionary<CommandStep, CardEffects.Found> Found { get; init; }
        /// <summary>Steps another step's action stands for (the attack a shot is given, the Discard sharing The Hermit's pick).</summary>
        public HashSet<CommandStep> Consumed { get; } = new(ReferenceEqualityComparer.Instance);
        /// <summary>A shot and the attack it's given (ShootArrowAtTarget's builder argument).</summary>
        public Dictionary<CommandStep, CommandStep> ShotAttacks { get; } = new(ReferenceEqualityComparer.Instance);
        /// <summary>The take actions of each take's command (TakesOf), in TakeFiltersOf's order.</summary>
        public Dictionary<CommandStep, List<SimAction>> Takes { get; set; } = new(ReferenceEqualityComparer.Instance);
        /// <summary>The tests the code stores before its first command: asked at the play's start (AskAction).</summary>
        public List<SimCondition> Asks { get; } = new();
        /// <summary>The calculated values the code stores before its first command and uses after another (KeptBeforeACommand): kept at the play's start.</summary>
        public List<KeepAmountAction> Keeps { get; } = new();
        /// <summary>A spread of the target's debuffs onto the other enemies its code makes (Misery), or null.</summary>
        public DebuffSpread? Spread { get; set; }
        public Type Type => Model.GetType();
        public string Name => Model.GetType().Name;
        /// <summary>The board as the play's target sees it (cardPlay.Target: BoardTarget).</summary>
        public ProgramBoard Aiming => Board with { Target = BoardTarget };
    }

    /// <summary>The play's body from its program's steps, in its code's order: the asks first, then each step's actions.</summary>
    private static List<SimAction> BodyFromSteps(StepPlay play)
    {
        var body = new List<SimAction>();
        Walk(play.Program.Steps, play, body, inner: false);
        body = InOneContext(body);
        var first = play.Asks.Where(condition => condition.At != null).DistinctBy(condition => condition.At).Select(condition => (SimAction)new AskAction(condition));
        // A calculated value the code stores before its first command, for a step after another (Sacrifice's block, before Osty's kill: decision #663).
        first = first.Concat(play.Keeps);
        // The target's debuffs a spread takes, where its code takes them: before its first command (Misery's, before its attack).
        if (play.Spread is { } spread)
            first = first.Append(play.Program.Commands.All(command => command.Offset > spread.TakenAt)
                ? new KeepTargetDebuffsAction()
                : new NotModelledAction($"{play.Name} takes its target's debuffs after its first command"));
        return first.Concat(body).ToList();
    }

    /// <summary>
    /// Each step in order: a loop's body once (its rounds are what its steps' actions count: hits, gains, channels, draws), a command through
    /// its translation under its condition. <paramref name="inner"/>: the steps of a command's delegate, guarded by their own condition only
    /// (the command's is around them).
    /// </summary>
    private static void Walk(IEnumerable<ProgramStep> steps, StepPlay play, List<SimAction> into, bool inner)
    {
        foreach (var step in steps)
            switch (step)
            {
                // A spread of the target's debuffs (Misery's loops): one action, with what it can't follow on this board.
                case LoopStep loop when play.Spread is { } spread && ReferenceEquals(loop, spread.Over):
                    into.AddRange(SpreadFrom(play));
                    break;
                // A kill of each creature of a list its code works out (End of Days' DoomPower.DoomKill: each doomed enemy), then the hook it tells.
                case LoopStep loop when KillsEachItem(loop):
                    into.Add(KillEachFrom(loop, play));
                    break;
                // A counter loop whose rounds can't be told from its bound (decision #539: its counter's start or step not a constant): unknown where it runs.
                case LoopStep loop when ProgramEvaluator.CounterNotFollowed(loop):
                    into.Add(new NotModelledAction($"{play.Name} loops by a counter that starts at or goes up by a value its translation can't tell ({loop.Counter})"));
                    break;
                case LoopStep loop:
                    Walk(loop.Body, play, into, inner);
                    break;
                case CommandStep command when !play.Consumed.Contains(command):
                    var (actions, guard) = Translate(command, play);
                    if (actions.Count == 0) break;
                    Guard(command, inner ? command.Condition ?? ProgramCondition.Always : guard ?? play.Found[command].Condition, actions, play, into);
                    break;
                // Code the reader couldn't follow: what it does is unknown where it runs, never left out.
                case Procs.Programs.UnknownStep unknown:
                    into.Add(new NotModelledAction($"{play.Name}: {unknown.Reason}"));
                    break;
                // A store on another of the game's objects (decision #434): its translation, or unknown where it runs; never left out.
                case OtherStoreStep store:
                    into.Add(OtherStoreFrom(store, play));
                    break;
                // A method called on another of the game's objects that changes it (decision #435): its translation, or unknown where it runs.
                case OtherCallStep call:
                    into.AddRange(OtherCallFrom(call, play));
                    break;
            }
    }

    /// <summary>
    /// A property a card's play or a potion's use sets on another of the game's objects (OtherStoreStep, decision #434), as its code works out what it's set
    /// on: CardModel.BaseReplayCount added to (AddReplaysAction: Hidden Gem's random card of your draw pile, Transfigure's pick from your hand, Soldier's
    /// Stew's every Strike of its target player's), or a value of the power a PowerCmd.Apply of the play just gave (SetAppliedPowerVarAction: Monologue's
    /// Strength). The tests on the way to it are what the action itself asks (a draw pile with no card, a power that didn't land). Any other: unknown where
    /// it runs.
    /// </summary>
    private static SimAction OtherStoreFrom(OtherStoreStep store, StepPlay play) => store.Property switch
    {
        ReplayCountStore => ReplaysFrom(store, play),
        ValueStore => AppliedVarFrom(store, play),
        _ => (SimAction?)null,
    } ?? new NotModelledAction($"{play.Name}: {ProgramReader.OtherStoreReason}{store.Property}");

    private const string ReplayCountStore = "CardModel.BaseReplayCount";
    private const string ValueStore = "DynamicVar.BaseValue";

    /// <summary>The stores on another object a card's play or a potion's use makes that the translation reads (OtherStoreFrom; PlayStoreTests holds every one the game's code makes to these).</summary>
    public static readonly IReadOnlySet<string> TranslatedStores = new HashSet<string>(StringComparer.Ordinal) { ReplayCountStore, ValueStore };

    /// <summary>
    /// Replays added to other cards (ReplaysTo): the store's value is the card's own count and what's added (x.BaseReplayCount + n), on a random card of
    /// your draw pile (Rng.CombatCardSelection.NextItem of GetPile(Draw)'s cards), or on each card of a loop over your pick from your hand
    /// (CardSelectCmd.FromHand's result) or over a player's cards with a tag (PlayerCombatState.AllCards where c.Tags contains it). Null for any other.
    /// </summary>
    private static AddReplaysAction? ReplaysFrom(OtherStoreStep store, StepPlay play)
    {
        if (store.Value is not ArithmeticValue { Operator: "add", Left: QueryValue { Name: "BaseReplayCount" }, Right: var added }
            || ProgramEvaluator.Number(added, play.Aiming, play.Program) is not { } count) return null;
        var on = Unstored(store.On);
        if (on is QueryValue { Name: "NextItem" } pick && pick.Parts().Any(part => part is QueryValue { Name: "GetPile", Arguments: [ConstantValue { Value: (long)PileType.Draw }, var whose, ..] } && IsOwnerPlayer(Unstored(whose))))
            return new AddReplaysAction(ReplaysTo.RandomInDrawPile, (int)count);
        if (on is not NamedValue { Name: "each" } || play.Program.All().OfType<LoopStep>().LastOrDefault(loop => loop.Items != null && loop.Body.Contains(store))?.Items is not { } items)
            return null;
        var over = Unstored(items);
        if (over is ResultValue { Command: "CardSelectCmd.FromHand" }) return new AddReplaysAction(ReplaysTo.PickedFromHand, (int)count);
        // ToList(Where(<player>.PlayerCombatState.AllCards, c => Contains(c.Tags, tag))).
        if (over is QueryValue { Name: "ToList", Arguments: [QueryValue { Name: "Where", Arguments: [QueryValue { Name: "AllCards", Of: QueryValue { Name: "PlayerCombatState", Of: { } player } }, LambdaValue filter] }] }
            && TagOf(filter) is { } tag)
        {
            var whose = Unstored(player);
            if (IsOwnerPlayer(whose)) return new AddReplaysAction(ReplaysTo.Tagged, (int)count) { Tag = tag };
            if (whose is QueryValue { Name: "Player", Of: { } targeted } && IsTarget(Unstored(targeted)) && play.AimsAtPlayer && Who.IsPlayer(play.AllyId))
                return new AddReplaysAction(ReplaysTo.Tagged, (int)count) { Tag = tag, Player = play.AllyId == Who.You ? null : play.AllyId };
        }
        return null;
    }

    /// <summary>The tag a card filter asks for and nothing else (c =&gt; c.Tags.Contains(tag)), as the simulator names it; null for any other filter.</summary>
    private static SimCardTag? TagOf(LambdaValue filter) =>
        filter.Body.Terms is [[{ Holds: true, Test: QueryValue { Name: "Contains", Arguments: [QueryValue { Name: "Tags", Of: ParameterValue card }, ConstantValue { Value: var tag }] } }]]
        && card.Name == filter.Parameter && Enum.GetName(typeof(CardTag), (int)tag) is { } name && EnumNames.TryParse<SimCardTag>(name, out var simTag) ? simTag : null;

    /// <summary>
    /// A value set on the power a PowerCmd.Apply&lt;T&gt; of the play gave back (result.DynamicVars.X.BaseValue = v: Monologue's Strength to its Power): T, the
    /// value's key (the canonical power's var that property gives), and v. Null for any other.
    /// </summary>
    private static SetAppliedPowerVarAction? AppliedVarFrom(OtherStoreStep store, StepPlay play)
    {
        if (Unstored(store.On) is not QueryValue { Of: QueryValue { Name: "DynamicVars", Of: { } powerValue } } variable
            || Unstored(powerValue) is not ResultValue { Command: "PowerCmd.Apply" } result
            || play.Program.Commands.FirstOrDefault(command => command.Offset == result.Offset) is not { Command.GenericArguments: [var powerName] }
            || PowerType(play.Type, powerName) is not { } powerType
            || typeof(ModelDb).GetMethod(nameof(ModelDb.Power))!.MakeGenericMethod(powerType).Invoke(null, null) is not PowerModel canonical
            || ProgramEvaluator.Number(store.Value, play.Aiming, play.Program) is not { } value) return null;
        // The property's var (DynamicVars.Strength: its PowerVar<StrengthPower>), or the key the code indexes with (DynamicVars["Power"]).
        var key = variable switch
        {
            { Name: "Item", Arguments: [CardValue indexed] } => indexed.Key,
            { IsProperty: true } => (canonical.DynamicVars.GetType().GetProperty(variable.Name)?.GetValue(canonical.DynamicVars) as DynamicVar)?.Name,
            _ => null,
        };
        return key == null ? null : new SetAppliedPowerVarAction(PowerId.Of(powerName), key, (int)value);
    }

    /// <summary>
    /// The step's actions under its condition (decision #190): a WhenAction when the simulator asks it; decided on the board when it reads
    /// only what the play can't change (the card's own values, a pick, the fight's room: decision #311), left out when that's false. One with
    /// no translation yet (a gap the card scan lists) that reads what the play can change (ConditionReader.ChangeableInput) holds as the board
    /// says on the first play when the play runs no command before it's read; anywhere else the step is unknown where it runs (a
    /// NotModelledAction with its reason, then the board's answer), never left out.
    /// </summary>
    private static void Guard(CommandStep command, ProgramCondition condition, List<SimAction> actions, StepPlay play, List<SimAction> into)
    {
        // A take from the hand asks as it runs whether there's a card to take.
        if (!actions.Exists(action => action is TakeFromHandAction) && PicksNoCard(condition, play)) return;
        var decision = Decide(play.Model, command, condition, play.Aiming, play.Found.GetValueOrDefault(command));
        switch (decision.Way)
        {
            case StepDecision.Always:
                into.AddRange(actions);
                return;
            case StepDecision.Asked:
                play.Asks.AddRange(decision.Reading.AskFirst);
                into.Add(new WhenAction(decision.Reading.Condition!, actions));
                return;
        }
        var onTheBoard = decision.Holds == false ? new List<SimAction>() : actions;
        if (decision.Way == StepDecision.Fixed)
        {
            into.AddRange(onTheBoard);
            return;
        }
        // A step that's unknown wherever it runs (a command not followed) stays unknown where the board can't tell, whatever it says.
        var unknown = actions.All(action => action is NotModelledAction) ? actions
            : onTheBoard.Prepend(new NotModelledAction($"{play.Name}: {command.Command.FullName} on a test the simulator doesn't ask, which the play can change ({decision.Input})")).ToList();
        if (decision.Way == StepDecision.FirstPlayOnTheBoard)
            into.Add(new FirstPlayOnly(onTheBoard) { LaterPlays = unknown });
        else
            into.AddRange(unknown);
    }

    /// <summary>
    /// The step runs only with a card you picked from your hand (selection != null: Dual Wield's copies, Heirloom Hammer's, Nightmare's power), and no other
    /// card in it is one the pick offers (its filter, asked of each): the pick gives none, so the step doesn't run. A play whose own code draws or moves
    /// cards before the pick may bring one: a card, as any pick is (decision #188). Asked of your own card played from your hand only: another's
    /// hand as it plays isn't known here (an auto-play's), and a teammate's never is in what's shown (decision #25).
    /// </summary>
    private static bool PicksNoCard(ProgramCondition condition, StepPlay play)
    {
        if (play.Card is not { Pile.Type: PileType.Hand } card || play.Owner != Who.You) return false;
        var pick = condition.Literals.Where(literal => literal.Holds != literal.Test is CompareValue { Operator: Comparison.Equal }).SelectMany(literal => literal.Test.Parts()).OfType<ResultValue>()
            .FirstOrDefault(result => result.Command == "CardSelectCmd.FromHand");
        if (pick == null || play.Program.Commands.Any(command => command.Offset < pick.Offset && command.Command.DeclaringType == "CardPileCmd")) return false;
        var filter = pick.Arguments.Select(Unstored).OfType<LambdaValue>().SingleOrDefault();
        return !card.Pile!.Cards.Any(other => !ReferenceEquals(other, card) && (filter == null || ProgramEvaluator.Passes(filter, other, play.Aiming, play.Program) != false));
    }

    /// <summary>How a step's condition is taken for the play (Decide, decision #311).</summary>
    internal enum StepDecision
    {
        /// <summary>No condition: the step runs.</summary>
        Always,
        /// <summary>The simulator asks it as the step runs (a WhenAction).</summary>
        Asked,
        /// <summary>Decided on the board: it reads only what the play can't change.</summary>
        Fixed,
        /// <summary>Decided on the board for the first play, read before the play runs any command; unknown on a replay's later plays.</summary>
        FirstPlayOnTheBoard,
        /// <summary>Unknown where it runs: the play can change what it reads before it's read.</summary>
        Unknown,
    }

    /// <summary>A step's condition as the play takes it (its own tests of a roll or a take it acts on left out): how, whether it holds on the board, and the input the play can change.</summary>
    internal sealed record StepDecisionReading(StepDecision Way, ProgramCondition Condition, ConditionReading Reading, bool? Holds = null, string? Input = null);

    /// <summary>Whom a card or a potion can be aimed at (its TargetType).</summary>
    private static TargetType TargetTypeOf(AbstractModel model) => model switch
    {
        CardModel card => card.TargetType,
        PotionModel potion => potion.TargetType,
        _ => TargetType.None,
    };

    /// <summary>
    /// How the step's condition is taken (decision #311): asked by the simulator when it's translated; otherwise decided on the board, which only
    /// a test of what the play can't change may be (ConditionReader.ChangeableInput: the card's own values and upgrade, a pick, the fight's
    /// room...). One the play can change is decided on the board for the first play when it's read before the play runs any command, and
    /// unknown anywhere else. Before that, where the board would decide it, a test that the roll the step acts on found something, or that the
    /// cards a take takes from are there, is the step's action's own: it rolls, or takes the cards there are, as it runs; so is (decision #316)
    /// a test that a count the action reads as it runs is above none (TestsOwnCount: your hand's room, the cards a take took), or that there's
    /// an enemy to hit for an attack that finds its targets among them as it runs (TestsOwnTargets).
    /// </summary>
    internal static StepDecisionReading Decide(AbstractModel model, CommandStep command, ProgramCondition condition, ProgramBoard board, CardEffects.Found? found)
    {
        var type = model.GetType();
        var reading = PlayConditions.Reading(model, condition);
        if (reading.Way is ConditionWay.Decided or ConditionWay.NotRead)
        {
            var take = CardEffects.ExhaustsOfOthers(type).Concat(CardEffects.Discards(type)).Concat(CardEffects.Transforms(type))
                .Concat(CardEffects.TakesIntoHandOf(type)).Any(taken => ReferenceEquals(taken.Command, command));
            var takenFrom = command.Values.Concat(found?.Loops.Select(loop => loop.Items).OfType<ProgramValue>() ?? Array.Empty<ProgramValue>()).ToList();
            var counts = CountsReadAsItRuns(model, command);
            var withoutOwn = Without(condition, literal => TestsOwnRoll(literal, command) || TestsOwnTake(literal, takenFrom, take)
                                                           || TestsOwnCount(literal, counts) || TestsOwnTargets(literal, command, TargetTypeOf(model)));
            if (!ReferenceEquals(withoutOwn, condition)) reading = PlayConditions.Reading(model, condition = withoutOwn);
        }
        var holds = reading.Way switch
        {
            ConditionWay.Simulated => (bool?)null,
            ConditionWay.Decided => reading.Holds,
            ConditionWay.NotRead => ProgramEvaluator.Holds(condition, board, CardPrograms.Of(type)),
            _ => true,
        };
        if (reading.Way == ConditionWay.Always) return new StepDecisionReading(StepDecision.Always, condition, reading);
        if (reading.Way == ConditionWay.Simulated) return new StepDecisionReading(StepDecision.Asked, condition, reading);
        if (PlayConditions.ChangeableInput(model, command, condition, board) is not { } changeable) return new StepDecisionReading(StepDecision.Fixed, condition, reading, holds);
        return new StepDecisionReading(changeable.BeforeAnyCommand ? StepDecision.FirstPlayOnTheBoard : StepDecision.Unknown, condition, reading, holds, changeable.Input);
    }

    /// <summary>
    /// The counts the step's own action reads as it runs (decision #316): a draw's, a make's (its own or the bound of the loop that fills
    /// it), a take into your hand's (a pick's most, a roll's count), each one that reads your hand's room or the cards a take of the play
    /// took (SimCount.HandRoom, SimCount.CardsTaken), which the action counts on the state as it runs.
    /// </summary>
    private static List<ProgramValue> CountsReadAsItRuns(AbstractModel model, CommandStep command)
    {
        var type = model.GetType();
        var counts = new List<ProgramValue>();
        foreach (var draw in CardEffects.DrawsForYou(type))
            if (ReferenceEquals(draw.Command, command)) counts.Add(draw.Count);
        foreach (var make in MadeCards.Of(type))
            if (ReferenceEquals(make.Found?.Command, command) && make.CountValue is { } made) counts.Add(made);
        foreach (var intoHand in CardEffects.TakesIntoHandOf(type))
            if (ReferenceEquals(intoHand.Command, command) && (intoHand.Way == CardEffects.TakeWay.Picked ? intoHand.PerPick : intoHand.RollCount) is { } taken) counts.Add(taken);
        if (counts.Count == 0) return counts;
        counts = counts.Select(count => Unscaled(model, count)).ToList();
        var takes = CardEffects.ExhaustsOfOthers(type).Concat(CardEffects.Discards(type)).ToList();
        return counts.Where(count => CardEffects.ReadsHandRoom(count) || takes.Any(take => CardEffects.CountsTaken(count, take))).ToList();
    }

    /// <summary>
    /// A count times a value of the card's own above none (Optimism's Sadness taken times its Cards, v0.115.0) is above none exactly when the count
    /// is: the count; any other count as it is.
    /// </summary>
    private static ProgramValue Unscaled(AbstractModel model, ProgramValue count) =>
        Unstored(count) is ArithmeticValue { Operator: "mul", Left: var left, Right: var right } && model is CardModel card
            ? Unstored(right) is CardValue rightValue && Positive(card, rightValue) ? left
            : Unstored(left) is CardValue leftValue && Positive(card, leftValue) ? right : count
            : count;

    /// <summary>The card's value above none, as it is now.</summary>
    private static bool Positive(CardModel card, CardValue value) => card.DynamicVars.TryGetValue(value.Key, out var held) && held.BaseValue > 0;

    /// <summary>
    /// The test is that a count the step's action reads as it runs is above none (The Moon's room, Storm of Steel's hand, Optimism's Sadness,
    /// Dredge's pick: <paramref name="counts"/>, CountsReadAsItRuns): the action counts it on the state as it runs, and with none it does
    /// nothing, as the command given none does (decision #316).
    /// </summary>
    private static bool TestsOwnCount(ConditionLiteral literal, IReadOnlyList<ProgramValue> counts)
    {
        if (counts.Count == 0) return false;
        var (tested, above) = literal.Test switch
        {
            CompareValue { Operator: Comparison.NotEqual or Comparison.Greater, Right: ConstantValue { Value: 0 } } some => (some.Left, literal.Holds),
            CompareValue { Operator: Comparison.Equal or Comparison.LessOrEqual, Right: ConstantValue { Value: 0 } } none => (none.Left, !literal.Holds),
            var truthy => (truthy, literal.Holds),
        };
        if (!above) return false;
        var text = Unstored(tested)!.ToString();
        return counts.Any(count => Unstored(count)!.ToString() == text);
    }

    /// <summary>
    /// The test is that there's an enemy to hit (HittableEnemies' Count, Any: Memento Mori's), on an attack whose targets its action finds
    /// among the hittable enemies as it runs (every one, or a random one: ModeOf), which with none hits no one (decision #316).
    /// </summary>
    private static bool TestsOwnTargets(ConditionLiteral literal, CommandStep command, TargetType targeting)
    {
        if (command.Command.FullName != "DamageCmd.Attack" || ModeOf(command, targeting) is not (SimPlay.Target.Random or SimPlay.Target.All or SimPlay.Target.LeastHp)) return false;
        var (counted, any) = literal.Test switch
        {
            CompareValue { Operator: Comparison.NotEqual or Comparison.Greater, Right: ConstantValue { Value: 0 } } some => (some.Left, literal.Holds),
            CompareValue { Operator: Comparison.Equal or Comparison.LessOrEqual, Right: ConstantValue { Value: 0 } } none => (none.Left, !literal.Holds),
            var truthy => (truthy, literal.Holds),
        };
        var collection = Unstored(counted) switch
        {
            QueryValue { Name: "Count", IsProperty: true, Of: { } receiver } => receiver,
            QueryValue { Type: "Enumerable", Name: "Count" or "Any", Arguments: [var source] } => source,
            _ => null,
        };
        return any && collection != null && Unstored(collection) is QueryValue { Name: "HittableEnemies", IsProperty: true };
    }

    /// <summary>
    /// A command step's actions (CommandsTranslated), and the condition they run on when it isn't the step's own (a take's: its tests on the
    /// card it takes are the take's filter; an evoke's test of your orbs is what the evoke does with none; a shuffle's test of your draw pile
    /// is its own).
    /// </summary>
    private static (List<SimAction> Actions, ProgramCondition? Guard) Translate(CommandStep command, StepPlay play)
    {
        var found = play.Found[command];
        var none = (new List<SimAction>(), (ProgramCondition?)null);
        // A shape of a translated command its translation doesn't follow (a creature other than the one its case reads): unknown where it runs.
        if (ShapeNotFollowed(command, play.Program) is { } shape) return (new List<SimAction> { new NotModelledAction($"{command.Command.FullName}: {shape}") }, null);
        // On the cards of the teammate it's aimed at (a potion thrown at them, Tutor): their hand and piles by count.
        if (ActsOnTheirCards(command, play)) return TheirCardsFrom(found, play);
        switch (command.Command.DeclaringType, command.Command.Name)
        {
            case ("DamageCmd", "Attack"):
                return play.ShotAttacks.ContainsValue(command) ? none : (AttacksFrom(found, play, inShot: false), null);
            case ("ArrowCmd", "ShootArrowAtTarget"):
                return (ShotFrom(command, play), null);
            case ("ArrowCmd", "TryShootArrow"):
                return (new List<SimAction> { new ShootAction() }, null);
            case ("ArrowCmd", "ImpaleTarget"):
            {
                var actions = new List<SimAction>();
                Walk(command.Inner, play, actions, inner: true);
                actions.Add(new ImpaleAction());
                return (actions, null);
            }
            case ("ArrowCmd", "GainArrowSlot"):
                return RoundsOf(found, play) is var slots and > 0 ? (new List<SimAction> { new GainArrowSlotsAction(slots) }, null) : none;
            case ("ArrowCmd", "DislodgeArrow"):
                return (new List<SimAction> { new DislodgeAllAction() }, null);
            // A block only for the card its draw gave (Escape Plan's Skill): the draw's action asks it (UseDrawnCard moves the block into it).
            case ("CreatureCmd", "GainBlock") when DrawnCardReaderOf(play.Type) is { BlockIf: true }:
                return (BlocksFrom(found, play, times: null), Without(found.Condition, literal => literal.Test.Parts().Any(part => part is ResultValue { Command: "CardPileCmd.Draw" })));
            case ("CreatureCmd", "GainBlock"):
                return (BlocksFrom(found, play, times: null), null);
            case ("CreatureCmd", "Damage"):
                return (DamageFrom(found, play), null);
            case ("CreatureCmd", "Kill"):
                return (new List<SimAction> { new KillOstyAction() }, null);
            case ("OstyCmd", "Summon"):
                return (SummonsFrom(found, play), null);
            case ("CreatureCmd", "GainMaxHp"):
                return (MaxHpFrom(found, play), null);
            case ("CreatureCmd", "LoseMaxHp"):
                return (MaxHpLossFrom(found, play), null);
            case ("CreatureCmd", "Heal"):
                return (HealsFrom(found, play), null);
            case ("CreatureCmd", "SetCurrentHp"):
                return (new List<SimAction> { new ExecuteAction(ThresholdOf(found, play)) }, null);
            case ("CreatureCmd", "Stun"):
                return (new List<SimAction> { new StunTargetAction() }, null);
            case ("CreatureCmd", "LoseBlock"):
                return (new List<SimAction> { new StripBlockAction() }, null);
            // A power of the card's target taken off (Expose's Artifact after its block: decision #557), its AfterRemoved told.
            case ("PowerCmd", "Remove") when RemovesTargetsPower(command):
                return (new List<SimAction> { new RemoveTargetPowerAction(PowerId.Of(command.Command.GenericArguments[0])) }, null);
            // A power of the card's owner taken off (Rain Shot's Aim and Quietus after its shot), its AfterRemoved told.
            case ("PowerCmd", "Remove"):
                return (new List<SimAction> { new RemoveOwnPowerAction(PowerId.Of(command.Command.GenericArguments[0])) }, null);
            case ("PowerCmd", "Apply"):
                return (PowersFrom(found, play), null);
            case ("PowerCmd", "ModifyAmount"):
                return (new List<SimAction> { AimedModifyFrom(found, play) }, null);
            // A power's own command the card calls on each enemy's instance of it (Outbreak: PoisonPower.Trigger), read from the power's code.
            // Its tests of the enemy its loop is at are the action's own: it goes over each enemy's instance of the power.
            case (var power, var method) when SimModels.Get(power) is ReadModel read && read.HasCommand(method):
                return (new List<SimAction> { new ModelCommandAction(power, method) }, Without(found.Condition, literal => literal.Test.Parts().Any(part => part is NamedValue { Name: "each" })));
            case ("CardPileCmd", "Draw" or "DrawWithoutBlockingOnOtherPlayers"):
                return (DrawsFrom(found, play), null);
            case ("PlayerCmd", "GainEnergy"):
                return (EnergyFrom(found, play), null);
            case ("PlayerCmd", "GainStars"):
            {
                // The stars it gives, for the game's log (decision #673: StarsModifiedEntry.Amount, what Radiate sums); null where its value isn't read.
                var stars = ValueAt(command, 0) is { } starsValue && ProgramEvaluator.Number(starsValue, play.Board with { Target = play.BoardTarget }, play.Program) is { } read ? (int)read : (int?)null;
                return (Argument(command, 1) != "cardPlay.Target.Player" ? new List<SimAction> { new CardEventAction(CardEvent.StarsGained, Count: 1) { Amount = stars } }
                    // The player it's aimed at (a potion used on you or thrown at a teammate: Star Potion's target.Player); none with no player to aim at.
                    : Who.IsPlayer(play.AllyId) ? new List<SimAction> { new CardEventAction(CardEvent.StarsGained, Count: 1) { Player = play.AllyId == Who.You ? null : play.AllyId, Amount = stars } } : new List<SimAction>(), null);
            }
            case ("OrbCmd", "Channel" or "EvokeNext" or "AddSlots" or "RemoveSlots"):
                return OrbsFrom(found, play);
            case ("CardCmd", "Exhaust" or "Discard" or "Transform" or "TransformTo"):
                return TakesFrom(found, play);
            case ("CardCmd", "DiscardAndDraw"):
            {
                var (taken, guard) = TakesFrom(found, play);
                // A discard of your whole hand that plays its Sly cards draws before they play (CardCmd.DiscardAndDraw, decision #579): its draws inside it.
                var draws = DrawsFrom(found, play);
                var sly = taken.FindIndex(action => action is TakeFromHandAction { SlyInHand: true });
                if (sly >= 0)
                {
                    taken[sly] = (TakeFromHandAction)taken[sly] with { ThenDraws = draws };
                    return (taken, guard);
                }
                return (taken.Concat(draws).ToList(), guard);
            }
            case ("CardPileCmd", "Add"):
                return AddsFrom(found, play);
            case ("CardPileCmd", "Shuffle" or "ShuffleIfNecessary"):
                return ShuffleFrom(found, play);
            case ("PotionCmd", "TryToProcure"):
                return ProcureFrom(found, play);
            case ("PlayerCmd", "GainGold"):
                return GoldFrom(found, play);
            // Every melody of the card's owner lost (MelodyCmd.LoseAll(base.Owner): Steady Cadence's, decision #759); another player's isn't followed.
            case ("MelodyCmd", "LoseAll"):
                return StepValues.IsOwner(ValueAt(found.Command, 0)) ? (new List<SimAction> { new LoseMelodiesAction() }, null)
                    : (Unknown(play, "MelodyCmd.LoseAll of a player other than the card's owner: not followed"), null);
            case ("CardCmd", "AutoPlay"):
                return AutoPlayCardsFrom(found, play);
            case ("CardPileCmd", "AutoPlayFromDrawPile"):
                return (AutoPlayFrom(found, play), null);
            // The cards of yours in some piles upgraded: what the simulator reads of them later (UpgradeCardsAction). Its tests of the card its loop
            // is at (Apotheosis': not the card played, one that can be upgraded) are the command's own: it goes over every card there, and upgrades
            // only one that can be (its !IsUpgradable skip). A card the play makes, a pick, a card an auto-play's callback upgrades: no action.
            // A keyword given to a pick or to a card the play drew: Ethereal on a pick exhausts it as the turn ends; Retain on a pick may keep it from the
            // hand's flush (decision #707), and on the cards the play drew each may (decision #709); the rest change nothing this turn (KeywordGivenOf). Its test
            // that the pick found a card is the action's own.
            case ("CardCmd", "ApplyKeyword" or "ApplySingleTurnSly" or "ApplySingleTurnRetain"):
                return KeywordGivenOf(command, play.Program) switch
                {
                    CardKeyword.Ethereal => (new List<SimAction> { new EtherealInHandAction() }, WithoutThePicksTest(found.Condition)),
                    CardKeyword.Retain when GivenToAPick(command, play.Program) => (new List<SimAction> { new RetainInHandAction() }, WithoutThePicksTest(found.Condition)),
                    // To the cards the play drew (main's Expertise, decision #709): each may keep it, where a drawn card counts by its profile.
                    CardKeyword.Retain => (new List<SimAction> { new RetainInHandAction { Drawn = true } }, null),
                    _ => none,
                };
            // An enchantment on a card the play makes (Blade of Ink's Inky on its Shivs): the made card is followed by its class, type and tags, and an
            // enchantment that acts only on its card's play acts when it's played, a later decision. One that listens elsewhere (a draw, the flush) isn't followed.
            // Each of your orbs of a class set off (Darkness' Dark orbs): their passive, as many times as the loops round it go (its loop over the orbs is the
            // action's own: it goes over them as they are then).
            case ("OrbCmd", "Passive"):
            {
                if (PassivesOrbOf(command, play.Program) is not { } orbKind) return none;
                var times = RoundsOf(found, play, skip: OverOwnersOrbs);
                return times > 0 ? (new List<SimAction> { new OrbPassiveAction(orbKind, times) { AtTarget = Argument(command, 2) == "cardPlay.Target" } }, null) : none;
            }
            case ("CardCmd", "Enchant"):
                return command.Command.GenericArguments is [var enchantment] && EnchantmentActsOnlyOnItsPlay(enchantment)
                    ? none : (Unknown(play, $"an enchantment given to a card it makes that acts outside its card's play ({string.Join(", ", command.Command.GenericArguments)}): not followed"), null);
            case ("CardCmd", "Upgrade"):
                // A card of your hand you pick (decision #615): the hand's lists one of whose cards it could be. Its test that the pick found a card is the action's own.
                if (UpgradeTargetOf(command, play.Program) is { Target: UpgradeTarget.Picked, Piles: UpgradedPiles.Hand })
                    return (new List<SimAction> { new UpgradeCardsAction(UpgradedPiles.Hand, play.Name) { Picked = true } },
                        Without(found.Condition, literal => literal.Test.Parts().Any(part => part is ResultValue { Command: var picked } && picked.StartsWith("CardSelectCmd.", StringComparison.Ordinal))));
                if (UpgradeTargetOf(command, play.Program) is not { Target: UpgradeTarget.Piles, Piles: var piles }) return none;
                // A card's upgrade of the piles of the teammate it's aimed at: their piles aren't simulated.
                if (play.Card != null && UpgradesTargetsPiles(command, play.Program)) return (Unknown(play, "CardCmd.Upgrade of a teammate's cards: not followed"), null);
                return (new List<SimAction> { new UpgradeCardsAction(piles, play.Name) { Random = UpgradesRandomCards(command, play.Program), RandomCount = RandomUpgradeCount(command, play) } }, Without(found.Condition, literal => literal.Test.Parts().Any(part => part is NamedValue { Name: "each" })));
            case ("CardPileCmd", "AddGeneratedCardToCombat" or "AddGeneratedCardsToCombat" or "AddToCombatAndPreview"):
            case ("ForgeCmd", "Forge"):
                return (MadeFrom(found, play), null);
        }
        // A command the simulator can't follow yet: the play's outcome is unknown where it runs (decision #292), never left out.
        return Untranslated(command.Command.FullName) is { } unknown ? (new List<SimAction> { unknown }, null) : none;
    }

    /// <summary>
    /// What a command step no case of Translate took stands for (decision #300): nothing only for a command reviewed as changing nothing the
    /// simulator predicts (CommandsOutsideTheFight); a named gap's reason for one not followed yet; for any other (a power's own command its
    /// model can't run, a command a game update added), an unknown with why. Never nothing for a command that can change the fight.
    /// </summary>
    internal static SimAction? Untranslated(string command) =>
        CommandsOutsideTheFight.ContainsKey(command) ? null
        : CommandsNotTranslated.TryGetValue(command, out var notFollowed) ? new NotModelledAction($"{command}: {notFollowed}")
        : new NotModelledAction($"{command}: {ShapesNotFollowed.GetValueOrDefault(command, "a use of it the simulator doesn't follow")}");

    /// <summary>
    /// The translated commands whose translation reads one shape of them (whom an argument names), each with what isn't followed in any other
    /// (decision #300): a step in another shape is unknown where it runs (ShapeNotFollowed), never left out. Each is an open docs/TRACKER.md item
    /// naming it (StepTranslationTests), and the card scan lists every card's step in a shape not followed on both branches.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> ShapesNotFollowed = new Dictionary<string, string>
    {
        ["ArrowCmd.DislodgeArrow"] = "an arrow pulled out of a creature other than the card's target: not followed",
        ["CardCmd.Upgrade"] = "a card upgraded that's neither one the play makes, a pick, nor one of yours in a pile: not followed",
        ["CardCmd.ApplyKeyword"] = "a keyword given to a card other than one you pick or the play drew, or one other than Ethereal, Retain, Sly, Exhaust or Innate: not followed",
        ["CardCmd.ApplySingleTurnSly"] = "Sly given for the turn to a card other than one you pick: not followed",
        ["CardCmd.ApplySingleTurnRetain"] = "Retain given for the turn to a card other than one you pick or the play drew: not followed",
        ["CardCmd.Enchant"] = "an enchantment given to a card other than one the play makes: not followed",
        ["ArrowCmd.GainArrowSlot"] = "an arrow slot gained by a player other than the card's owner: not followed",
        ["OrbCmd.Passive"] = "an orb's passive set off at a creature other than the play's target, or of orbs other than each of yours of a class its code names (`is` or OfType): not followed",
        ["CreatureCmd.Kill"] = "a creature other than your Osty killed: not followed",
        ["CreatureCmd.SetCurrentHp"] = "the HP of a creature other than the card's target set: not followed",
        ["CreatureCmd.Stun"] = "a creature other than the card's target stunned: not followed",
        ["CreatureCmd.LoseBlock"] = "block taken from a creature other than the card's target: not followed",
        ["PlayerCmd.GainStars"] = "stars gained by a player other than the card's owner or its target's player: not followed",
        ["PowerCmd.Remove"] = "a power taken off a creature other than the card's owner or its target: not followed",
        ["DamageCmd.Attack"] = "an attack aimed at a creature its code picks (a roll's, or by an order other than the enemy you can hit with the least HP): the game aims it at that creature alone, which the simulator doesn't follow",
    };

    /// <summary>
    /// Why a translated command's step is in a shape its translation doesn't read (<see cref="ShapesNotFollowed"/>), or null when it reads it.
    /// Pure on the step's code, so the card scan asks it of every card on both branches (StepTranslationTests).
    /// </summary>
    internal static string? ShapeNotFollowed(CommandStep command, ModelProgram program)
    {
        var followed = command.Command.FullName switch
        {
            "ArrowCmd.DislodgeArrow" or "CreatureCmd.SetCurrentHp" or "CreatureCmd.Stun" => Argument(command, 0) == "cardPlay.Target",
            "CreatureCmd.Kill" => Argument(command, 0) == "Owner.Osty" || program.All().OfType<LoopStep>().Any(loop => KillsEachItem(loop) && loop.Body.Contains(command)),
            "CreatureCmd.LoseBlock" => Argument(command, 1) == "cardPlay.Target",
            "CardCmd.Upgrade" => UpgradeTargetOf(command, program) != null,
            "CardCmd.Enchant" => EnchantsMadeCard(command, program),
            "OrbCmd.Passive" => PassivesOrbOf(command, program) != null,
            "ArrowCmd.GainArrowSlot" => IsOwnerPlayer(ValueAt(command, 0)),
            "CardCmd.ApplyKeyword" or "CardCmd.ApplySingleTurnSly" or "CardCmd.ApplySingleTurnRetain" => KeywordGivenOf(command, program) != null,
            "PlayerCmd.GainStars" => Argument(command, 1) is "Owner" or "cardPlay.Target.Player",
            "PowerCmd.Remove" => RemovesTargetsPower(command) || command.Command.GenericArguments.Count == 1 && IsYou(ValueAt(command, 0)),
            // Its Targeting's creature (decisions #765, #769): the card's target (SimPlay.Target.Single), or the least-HP enemy its code picks by an order
            // (SimPlay.Target.LeastHp). Any other creature its code picks (a roll's: NextItem of the enemies, then Targeting(it)) is the command's single
            // target, every hit at it, which ModeOf would read as the card's targeting (a random enemy rolled per hit, or the card's target).
            "DamageCmd.Attack" => command.TargetValue is not { } aimedAt || IsTarget(aimedAt) || IsLeastHpEnemy(aimedAt),
            _ => true,
        };
        return followed ? null : ShapesNotFollowed[command.Command.FullName];
    }

    /// <summary>
    /// The keyword a CardCmd.ApplyKeyword, ApplySingleTurnSly or ApplySingleTurnRetain step gives, when the simulator follows it (decision #348): to a card you
    /// pick (a CardSelectCmd's result) or one the play drew (CardPileCmd.Draw's result: Expertise's). Ethereal on a pick makes it exhaust as the turn ends
    /// (EtherealInHandAction). The others change nothing this turn: Retain keeps a card from the flush as the turn ends, which only moves cards to the discard
    /// pile (CardPileCmd.Add: no discard hooks; an Ethereal card exhausts whether retained or not); Sly acts as its card is discarded (CardCmd.Discard), which
    /// the flush isn't, and which card is Sly is a pick (decision #188); Exhaust and Innate act when the card is played or drawn next. Null for any other
    /// keyword or card. Pure on the step's code.
    /// </summary>
    internal static CardKeyword? KeywordGivenOf(CommandStep command, ModelProgram program)
    {
        var keyword = command.Command.Name switch
        {
            "ApplySingleTurnSly" => CardKeyword.Sly,
            "ApplySingleTurnRetain" => CardKeyword.Retain,
            _ => ValueAt(command, 1) switch
            {
                ConstantValue { Value: var given } => (CardKeyword?)given,
                ArrayValue { Items: [ConstantValue { Value: var given }] } => (CardKeyword)given,
                _ => null,
            },
        };
        if (keyword is not { } known || UpgradedValue(command, program) is not { } card) return null;
        var parts = card.Parts().ToList();
        var picked = parts.Any(part => part is ResultValue { Command: var pick } && pick.StartsWith("CardSelectCmd.", StringComparison.Ordinal));
        var drawn = parts.Any(part => part is ResultValue { Command: "CardPileCmd.Draw" });
        return known switch
        {
            CardKeyword.Ethereal or CardKeyword.Sly when picked => known,
            CardKeyword.Retain or CardKeyword.Exhaust or CardKeyword.Innate when picked || drawn => known,
            _ => null,
        };
    }

    /// <summary>A keyword step gives its keyword to a card you pick (a CardSelectCmd's result: Snap's Retain). Pure on the step's code.</summary>
    private static bool GivenToAPick(CommandStep command, ModelProgram program) =>
        UpgradedValue(command, program) is { } card && card.Parts().Any(part => part is ResultValue { Command: var pick } && pick.StartsWith("CardSelectCmd.", StringComparison.Ordinal));

    /// <summary>A step's condition without its test that the pick found a card (a CardSelectCmd's result): the action's own.</summary>
    private static ProgramCondition WithoutThePicksTest(ProgramCondition condition) =>
        Without(condition, literal => literal.Test.Parts().Any(part => part is ResultValue { Command: var picked } && picked.StartsWith("CardSelectCmd.", StringComparison.Ordinal)));

    /// <summary>
    /// The class of orb an OrbCmd.Passive step sets off, when the simulator follows it (decisions #214, #367): with no target (its third argument null: the
    /// orb's passive as its turn-end trigger runs it) or at the play's target, on each of the owner's orbs of a class (a foreach over OrbQueue.Orbs filtered by
    /// `orb is X`, Darkness', or by OfType&lt;X&gt;, Tesla Coil's). Null for any other. Pure on the step's code.
    /// </summary>
    internal static OrbKind? PassivesOrbOf(CommandStep command, ModelProgram program)
    {
        if (Argument(command, 2) is not ("null" or "cardPlay.Target") || ValueAt(command, 1) is not NamedValue { Name: "each" }) return null;
        if (program.All().OfType<LoopStep>().LastOrDefault(loop => OverOwnersOrbs(loop) && new ModelProgram("", loop.Body).All().Contains(command)) is not { Items: { } items }) return null;
        var queries = StepValues.Unstored(items)!.Parts().OfType<QueryValue>().ToList();
        var classes = queries.Where(part => part.Name == "is").Select(part => part.Type)
            .Concat(queries.Where(part => part is { Type: "Enumerable", Name: "OfType", GenericArguments: [_] }).Select(part => part.GenericArguments[0]))
            .Distinct().ToList();
        return classes is [var orbClass] ? HookReader.OrbKindOf(orbClass) : null;
    }

    /// <summary>A foreach over the card's owner's orbs (base.Owner.PlayerCombatState.OrbQueue.Orbs, filtered or not).</summary>
    private static bool OverOwnersOrbs(LoopStep loop) =>
        loop.Over.StartsWith("each of", StringComparison.Ordinal) && loop.Items is { } items
        && StepValues.Unstored(items)!.Parts().Any(part => part is QueryValue { Name: "Orbs", Of: QueryValue { Name: "OrbQueue", Of: QueryValue { Name: "PlayerCombatState", Of: var whose } } } && IsOwner(whose));

    /// <summary>A CardCmd.Enchant step enchants a card the play makes (decision #349: MakesCards on its card argument). Pure on the step's code.</summary>
    internal static bool EnchantsMadeCard(CommandStep command, ModelProgram program) => UpgradedValue(command, program) is { } card && MakesCards(card.Parts().ToList());

    /// <summary>
    /// The members of an enchantment that act only on its own card (EnchantmentModel): its play (OnPlay, its card's damage, block and play count), its
    /// setting up as it's given (OnEnchant, RecalculateValues), and which cards it can go on.
    /// </summary>
    private static readonly HashSet<string> OnItsCardOnly = new(StringComparer.Ordinal)
    {
        "OnPlay", "OnEnchant", "RecalculateValues", "CanEnchant", "CanEnchantCardType", "EnchantBlockAdditive", "EnchantBlockMultiplicative",
        "EnchantDamageAdditive", "EnchantDamageMultiplicative", "EnchantPlayCount",
    };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> OnlyOnItsPlay = new(StringComparer.Ordinal);

    /// <summary>
    /// The enchantment class acts only on its own card's play (decision #349): its code overrides no method of the game's models but the ones on its card
    /// (OnItsCardOnly) and its properties, so it does nothing while its card sits in a pile (Inky's Weak on its card's play). False for one that answers a
    /// hook elsewhere (a draw, the flush, the shuffle: Slither's AfterCardDrawn, Slumbering Essence's BeforeFlush), or a class it can't find.
    /// </summary>
    internal static bool EnchantmentActsOnlyOnItsPlay(string enchantment) => OnlyOnItsPlay.GetOrAdd(enchantment, name =>
    {
        var type = GameClasses.Named(typeof(EnchantmentModel).Assembly, name).FirstOrDefault(candidate => typeof(EnchantmentModel).IsAssignableFrom(candidate));
        if (type == null) return false;
        const System.Reflection.BindingFlags declared = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
        return type.GetMethods(declared).Where(method => method.IsVirtual && !method.IsSpecialName && method.GetBaseDefinition().DeclaringType is { } baseType && baseType != type && typeof(AbstractModel).IsAssignableFrom(baseType))
            .All(method => OnItsCardOnly.Contains(method.Name));
    });

    /// <summary>What a card's CardCmd.Upgrade upgrades (UpgradeTargetOf).</summary>
    internal enum UpgradeTarget
    {
        /// <summary>
        /// A card the play makes (a CreateCard, a card factory's, a Soul.Create's, Shiv.CreateInHand's, a transform's result): the simulator follows a
        /// made card by its class, type and tags (CardEventAction.Card), none of which an upgrade changes; its numbers are read when it's played.
        /// </summary>
        MadeCard,
        /// <summary>A card you pick (CardSelectCmd's result): a card, never a particular one (decision #188), so nothing that depends on which; one from your hand
        /// (UpgradedPiles.Hand) leaves an end-of-turn pick among the hand's lists unknown (decision #615: UpgradeCardsAction.Picked).</summary>
        Picked,
        /// <summary>The card an auto-play from your draw pile plays, upgraded first in its callback (The Devil+): AutoPlayFromDrawAction.Upgrade.</summary>
        AutoPlayed,
        /// <summary>Every card of yours in some piles (UpgradedPiles), or random ones there: UpgradeCardsAction.</summary>
        Piles,
    }

    /// <summary>
    /// The player the play is aimed at (cardPlay.Target.Player; a potion's OnUse target.Player, read as a play: Blessing of the Forge's hand): a card's
    /// is a teammate, whose cards are followed by how many they hold (TheirCardsAction); a potion's is you, or a teammate it's thrown at.
    /// </summary>
    private static bool IsTargetsPlayer(ProgramValue? whose) => StepValues.Unstored(whose)?.ToString() is "cardPlay.Target.Player" or "target.Player";

    /// <summary>The piles an upgrade goes over are the player its play is aimed at's (IsTargetsPlayer).</summary>
    private static bool UpgradesTargetsPiles(CommandStep command, ModelProgram program) =>
        UpgradedValue(command, program)?.Parts().Any(part => part switch
        {
            QueryValue { Name: "GetPile", Arguments: [_, var whose] } => IsTargetsPlayer(whose),
            QueryValue { Name: "AllCards", Of: QueryValue { Name: "PlayerCombatState", Of: var whose } } => IsTargetsPlayer(whose),
            _ => false,
        }) == true;

    /// <summary>The card argument of a command on a card (an upgrade, a keyword): a loop's item read as the collection its loop goes over.</summary>
    private static ProgramValue? UpgradedValue(CommandStep command, ModelProgram program)
    {
        var upgraded = ValueAt(command, 0);
        return upgraded is NamedValue { Name: "each" }
            ? program.All().OfType<LoopStep>().LastOrDefault(loop => loop.Items != null && new ModelProgram("", loop.Body).All().Contains(command))?.Items is { } items ? Unstored(items) : null
            : upgraded;
    }

    private static readonly HashSet<string> CardMakers = new(StringComparer.Ordinal) { "CreateCard", "CreateClone", "CreateCloneForPlayer", "GetForCombat", "GetDistinctForCombat" };

    private static readonly HashSet<string> MakingCommands = new(StringComparer.Ordinal) { "Shiv.CreateInHand", "CardCmd.Transform", "CardCmd.TransformTo" };

    /// <summary>
    /// What a CardCmd.Upgrade step upgrades, read from its card argument (a loop's item read as the collection the loop goes over): a pick, the card
    /// played off your draw pile in an auto-play's callback, your cards in your piles (GetPile of yours: your hand, draw, discard or exhaust pile; your
    /// PlayerCombatState.AllCards: every one), or a card the play makes. Null for anything else (ShapesNotFollowed). Pure on the step's code.
    /// </summary>
    internal static (UpgradeTarget Target, UpgradedPiles Piles)? UpgradeTargetOf(CommandStep command, ModelProgram program)
    {
        if (program.All().OfType<CommandStep>().Any(other => other.Command.FullName == "CardPileCmd.AutoPlayFromDrawPile" && other.Inner.Contains(command)))
            return (UpgradeTarget.AutoPlayed, UpgradedPiles.None);
        // The card its loop then auto-plays, upgraded first (Knife Trap+'s Shivs): AutoPlayCardsAction.Upgraded.
        if (UpgradedByAutoPlay(command, program) != null) return (UpgradeTarget.AutoPlayed, UpgradedPiles.None);
        if (UpgradedValue(command, program) is not { } upgraded) return null;
        var parts = upgraded.Parts().ToList();
        // A pick from your hand (CardSelectCmd.FromHand*: Armaments'): its pile, for what the hand's lists hold (decision #615).
        if (parts.Any(part => part is ResultValue { Command: var picked } && picked.StartsWith("CardSelectCmd.", StringComparison.Ordinal)))
            return (UpgradeTarget.Picked, parts.Any(part => part is ResultValue { Command: var fromHand } && fromHand.StartsWith("CardSelectCmd.FromHand", StringComparison.Ordinal)) ? UpgradedPiles.Hand : UpgradedPiles.None);
        // A card the play makes, before the piles: a count its maker is given can read one (Stoke's cards for the hand it exhausted).
        if (MakesCards(parts)) return (UpgradeTarget.MadeCard, UpgradedPiles.None);
        var piles = UpgradedPiles.None;
        foreach (var part in parts)
            piles |= part switch
            {
                QueryValue { Name: "AllCards", Of: QueryValue { Name: "PlayerCombatState", Of: var whose } } when IsOwner(whose) || IsTargetsPlayer(whose) => UpgradedPiles.Hand | UpgradedPiles.Draw | UpgradedPiles.Discard | UpgradedPiles.Exhaust,
                QueryValue { Name: "GetPile", Arguments: [ConstantValue { Value: var pile }, var whose] } when IsOwner(whose) || IsTargetsPlayer(whose) => (PileType)pile switch
                {
                    PileType.Hand => UpgradedPiles.Hand,
                    PileType.Draw => UpgradedPiles.Draw,
                    PileType.Discard => UpgradedPiles.Discard,
                    PileType.Exhaust => UpgradedPiles.Exhaust,
                    _ => UpgradedPiles.None,
                },
                _ => UpgradedPiles.None,
            };
        if (piles != UpgradedPiles.None) return (UpgradeTarget.Piles, piles);
        return null;
    }

    // ---- cards in your piles a card plays (CardCmd.AutoPlay, decision #360)

    /// <summary>
    /// What a card's CardCmd.AutoPlay plays, read from its card argument (decision #360): the pile its code takes from (GetPile of yours, your
    /// PlayerCombatState.ExhaustPile), the filter its Where keeps (null: every card), the way it takes them (every card of the list a loop goes over, a
    /// random one as the step runs, or the list shuffled and its first so many), the filter it falls back on when the first finds none (Uproar's), and
    /// whom each plays at (a random enemy: no target, or a roll over the hittable enemies; or the play's target).
    /// </summary>
    internal sealed record CardAutoPlayRead(SimPile Pile, AutoPlayWay Way, LambdaValue? Filter, LambdaValue? Fallback, ProgramValue? Count, bool AtTarget);

    /// <summary>Why a card's CardCmd.AutoPlay isn't read (CardAutoPlayOf null): a card you pick, then played (decision #188 keeps its `?`), or an argument not read.</summary>
    internal static string AutoPlayNotRead(CommandStep command) =>
        ValueAt(command, 1)?.Parts().Any(part => part is ResultValue { Command: var picked } && picked.StartsWith("CardSelectCmd.", StringComparison.Ordinal)) == true
            ? "a card you pick, then played: what it does is your pick's (decision #188 keeps its ?)"
            : $"a card it plays that its code names in a way the simulator doesn't read ({ValueAt(command, 1)})";

    /// <summary>
    /// The CardCmd.AutoPlay of a card's code (CardAutoPlayRead), or null when its card argument isn't a card of your piles its code takes as the
    /// simulator follows: Each (a loop over ToList(Where(pile, filter))), Random (FirstOrDefault(StableShuffle(ToList(Where(pile, filter))))), or
    /// Shuffled (a loop over Take(StableShuffle(...), count)). Pure on the step's code.
    /// </summary>
    internal static CardAutoPlayRead? CardAutoPlayOf(CommandStep command, ModelProgram program)
    {
        if (command.Command.FullName != "CardCmd.AutoPlay" || ValueAt(command, 1) is not { } card) return null;
        var atTarget = ValueAt(command, 2) switch
        {
            NullValue => (bool?)false,
            QueryValue { Name: "NextItem", Arguments: [var among] } when Unstored(among) is QueryValue { Name: "HittableEnemies" } => false,
            var given when given?.ToString() == "cardPlay.Target" => true,
            _ => null,
        };
        if (atTarget is not { } aimed) return null;
        if (card is NamedValue { Name: "each" })
        {
            if (program.All().OfType<LoopStep>().LastOrDefault(loop => loop.Items != null && new ModelProgram("", loop.Body).All().Contains(command))?.Items is not { } items) return null;
            if (Listed(items) is not { } list) return null;
            if (Unlisted(items) is QueryValue { Name: "Take", Arguments: [var shuffled, var count] } && Shuffled(shuffled) is { } inner && PileOf(inner) is { } shuffledPile)
                return new CardAutoPlayRead(shuffledPile.Pile, AutoPlayWay.Shuffled, shuffledPile.Filter, Fallback: null, count, aimed);
            return PileOf(list) is { } eachPile ? new CardAutoPlayRead(eachPile.Pile, AutoPlayWay.Each, eachPile.Filter, Fallback: null, Count: null, aimed) : null;
        }
        // One at random, or its fallback's when it finds none (Uproar: {found: it; not found: FirstOrDefault(StableShuffle(any Attack))}).
        if (card is WaysValue { Ways: [(_, var first), (_, var second)] } && RandomOne(first) is { } main && RandomOne(second) is { } fallback && main.Pile == fallback.Pile)
            return new CardAutoPlayRead(main.Pile, AutoPlayWay.Random, main.Filter, fallback.Filter ?? Always, Count: null, aimed);
        return RandomOne(card) is { } random ? new CardAutoPlayRead(random.Pile, AutoPlayWay.Random, random.Filter, Fallback: null, Count: null, aimed) : null;
    }

    /// <summary>A filter every card passes (a fallback with no Where of its own).</summary>
    private static readonly LambdaValue Always = new("c", ProgramCondition.Always);

    /// <summary>The list a loop goes over, as it was made (a ToList of it, a local holding it).</summary>
    private static ProgramValue? Listed(ProgramValue? value) => Unlisted(value) is { } list && (list is QueryValue { Name: "Where" or "Cards" or "Take" or "ExhaustPile" }) ? list : null;

    private static ProgramValue? Unlisted(ProgramValue? value) => StepValues.Unstored(value) switch
    {
        QueryValue { Name: "ToList" or "ToArray" or "AsEnumerable", Arguments: [var inner] } => Unlisted(inner),
        var other => other,
    };

    /// <summary>A shuffle of a list (StableShuffle(list, rng)): the list.</summary>
    private static ProgramValue? Shuffled(ProgramValue? value) => Unlisted(value) is QueryValue { Name: "StableShuffle", Arguments: [var list, ..] } ? Unlisted(list) : null;

    /// <summary>One card at random of a pile (FirstOrDefault(StableShuffle(ToList(Where(pile, filter))))): its pile and filter.</summary>
    private static (SimPile Pile, LambdaValue? Filter)? RandomOne(ProgramValue value) =>
        Unstored(value) is QueryValue { Name: "FirstOrDefault", Arguments: [var shuffled] } && Shuffled(shuffled) is { } list ? PileOf(list) : null;

    /// <summary>The pile of yours a list holds the cards of (GetPile(pile, you).Cards, your PlayerCombatState.ExhaustPile.Cards), and its Where filter.</summary>
    private static (SimPile Pile, LambdaValue? Filter)? PileOf(ProgramValue list)
    {
        LambdaValue? filter = null;
        if (Unlisted(list) is QueryValue { Name: "Where", Arguments: [var source, LambdaValue lambda] })
        {
            filter = lambda;
            list = source;
        }
        // A pile kept in a local first (Beat Down's, Cho Chorus' `CardPile pile = PileType.X.GetPile(Owner)`) is the pile.
        var cards = Unlisted(list) is QueryValue { Name: "Cards", Of: var held } query ? query with { Of = StepValues.Unstored(held) } : Unlisted(list);
        SimPile? pile = cards switch
        {
            QueryValue { Name: "Cards", Of: QueryValue { Name: "GetPile", Arguments: [ConstantValue { Value: var type }, var whose] } } when IsOwner(whose) => (PileType)type switch
            {
                PileType.Hand => SimPile.Hand,
                PileType.Draw => SimPile.Draw,
                PileType.Discard => SimPile.Discard,
                PileType.Exhaust => SimPile.Exhaust,
                _ => null,
            },
            QueryValue { Name: "Cards", Of: QueryValue { Name: "ExhaustPile", Of: QueryValue { Name: "PlayerCombatState", Of: var whose } } } when IsOwner(whose) => SimPile.Exhaust,
            _ => null,
        };
        return pile is { } found ? (found, filter) : null;
    }

    /// <summary>
    /// The CardCmd.AutoPlay a CardCmd.Upgrade's card is upgraded for: one in the same loop playing the loop's card after it (Knife Trap+'s Shivs, upgraded
    /// before each plays). Null for any other upgrade.
    /// </summary>
    internal static CommandStep? UpgradedByAutoPlay(CommandStep upgrade, ModelProgram program)
    {
        if (upgrade.Command.FullName != "CardCmd.Upgrade" || ValueAt(upgrade, 0) is not NamedValue { Name: "each" }) return null;
        var loop = program.All().OfType<LoopStep>().LastOrDefault(candidate => candidate.Items != null && candidate.Body.Contains(upgrade));
        return loop?.Body.SkipWhile(step => !ReferenceEquals(step, upgrade)).OfType<CommandStep>()
            .FirstOrDefault(step => step.Command.FullName == "CardCmd.AutoPlay" && ValueAt(step, 1) is NamedValue { Name: "each" });
    }

    /// <summary>
    /// The card's auto-plays of cards in your piles, each read with its key (AutoPlayCardsAction.Key: the card's class and the command's offset), the ones
    /// a step plays the same cards at the same way as another's left out (Beat Down's two AutoPlays, one for a card aimed at an enemy and one for the
    /// rest: both at a random enemy), and whether its play upgrades each first (an upgrade step for it, on its own condition).
    /// </summary>
    internal static IReadOnlyList<(string Key, CardAutoPlayRead Read, CommandStep Command, CommandStep? Upgrade)> CardAutoPlaysOf(Type cardType) =>
        AutoPlayReads.GetOrAdd(cardType, type =>
        {
            var program = CardPrograms.Of(type);
            var reads = new List<(string, CardAutoPlayRead, CommandStep, CommandStep?)>();
            foreach (var command in program.All().OfType<CommandStep>().Where(step => step.Command.FullName == "CardCmd.AutoPlay"))
            {
                if (CardAutoPlayOf(command, program) is not { } read || reads.Any(other => other.Item2 == read && Equals(ValueAt(other.Item3, 1), ValueAt(command, 1)))) continue;
                var upgrade = program.All().OfType<CommandStep>().FirstOrDefault(step => ReferenceEquals(UpgradedByAutoPlay(step, program), command));
                reads.Add(($"{type.Name}@{command.Offset:X4}", read, command, upgrade));
            }
            return reads;
        });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<(string, CardAutoPlayRead, CommandStep, CommandStep?)>> AutoPlayReads = new();

    /// <summary>
    /// CardCmd.AutoPlay of cards in your piles (decision #360): AutoPlayCardsAction by its read (CardAutoPlaysOf), its count the rounds of its loops for a
    /// random one, the most of a shuffled list on the board; its tests of the card its loop or its roll is at, of the fight's end and of whom the card
    /// aims at are the action's own. A step that plays the same cards as another already read (Beat Down's second) is that one. Unknown, with why, for a
    /// card you pick then played (decision #188), an argument not read, a potion's, or a teammate's.
    /// </summary>
    private static (List<SimAction> Actions, ProgramCondition? Guard) AutoPlayCardsFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        if (play.Card == null || play.Owner != Who.You) return (Unknown(play, "CardCmd.AutoPlay of a card in a pile that isn't yours: not followed"), null);
        if (CardAutoPlayOf(command, play.Program) is not { } read) return (Unknown(play, "CardCmd.AutoPlay: " + AutoPlayNotRead(command)), null);
        var reads = CardAutoPlaysOf(play.Type);
        if (reads.FirstOrDefault(entry => ReferenceEquals(entry.Command, command)) is not { Key: { } key } entry)
            return (new List<SimAction>(), null); // the same cards as another step's, read there
        var count = read.Way switch
        {
            AutoPlayWay.Random => RoundsOf(found, play),
            AutoPlayWay.Shuffled => read.Count is { } most && ProgramEvaluator.Number(most, play.Board, play.Program) is { } number ? (int)number : -1,
            _ => 0,
        };
        if (count < 0) return (Unknown(play, $"CardCmd.AutoPlay: how many it plays ({read.Count}) isn't read on this board"), null);
        var upgraded = entry.Upgrade is { } upgrade && ProgramEvaluator.Holds(upgrade.Condition ?? ProgramCondition.Always, play.Board, play.Program) == true;
        var action = new AutoPlayCardsAction(key, read.Pile, read.Way, count) { AtTarget = read.AtTarget, Upgraded = upgraded, Fallback = read.Fallback != null ? key + "/else" : null };
        return (new List<SimAction> { action }, Without(found.Condition, literal => literal.Test.Parts().Any(part =>
            part is NamedValue { Name: "each" } or QueryValue { Name: "StableShuffle" or "IsOverOrEnding" or "TargetType" })));
    }

    /// <summary>
    /// A CardCmd.Upgrade of your piles' cards upgrades random ones (decision #363): its card argument is a roll's (TakeRandom, NextItem, a shuffle's: Drain
    /// Power's discard pile), not every card a loop goes over. Pure on the step's code.
    /// </summary>
    internal static bool UpgradesRandomCards(CommandStep command, ModelProgram program) =>
        UpgradedValue(command, program)?.Parts().Any(part => part is QueryValue { Name: "TakeRandom" or "NextItem" or "StableShuffle" or "UnstableShuffle" }) == true;

    /// <summary>
    /// A CardCmd.Upgrade of a roll of your discard pile's cards that can be upgraded (decision #683): its card argument a TakeRandom of the discard pile's
    /// cards filtered on IsUpgradable alone (Drain Power's GetPile(Discard).Cards.Where(c =&gt; c.IsUpgradable).TakeRandom(Cards, rng)); the roll's count, as
    /// its code gives it. Null for any other shape (a roll of another pile, of other cards, a shuffle). Pure on the step's code.
    /// </summary>
    internal static ProgramValue? UpgradeRollOf(CommandStep command, ModelProgram program)
    {
        if (UpgradeTargetOf(command, program) is not { Target: UpgradeTarget.Piles, Piles: UpgradedPiles.Discard }) return null;
        if (UpgradedValue(command, program) is not { } upgraded) return null;
        var roll = upgraded.Parts().OfType<QueryValue>().FirstOrDefault(part => part.Name == "TakeRandom");
        if (roll is not { Arguments: [var cards, var count, ..] }) return null;
        return Unstored(cards) is QueryValue { Name: "Where", Arguments: [_, LambdaValue { Body.Terms: [[{ Holds: true, Test: QueryValue { Name: "IsUpgradable", Of: ParameterValue tested } }]] } filter] }
               && tested.Name == filter.Parameter ? count : null;
    }

    /// <summary>
    /// How many cards a roll of your discard pile's upgradable cards upgrades (UpgradeRollOf's count on the board), where its owner's piles split their plain
    /// cards by whether they can be upgraded (UpgradesRandomDiscardedCards: the roll's whole population is read); null otherwise (the roll stays unknown).
    /// </summary>
    private static int? RandomUpgradeCount(CommandStep command, StepPlay play)
    {
        if (UpgradeRollOf(command, play.Program) is not { } count || BoardCounts.OwnerOf(play.Model) is not { } owner || !UpgradesRandomDiscardedCards(owner)) return null;
        return ProgramEvaluator.Number(count, play.Aiming, play.Program) is { } number and >= 0 ? (int)number : null;
    }

    /// <summary>The value names a card the play makes: a maker's query (CreateCard, a card factory, Soul.Create) or a making command's result (Shiv.CreateInHand, a transform).</summary>
    private static bool MakesCards(List<ProgramValue> parts) => parts.Any(part => part is QueryValue { Name: var maker, Type: var makerType } && (CardMakers.Contains(maker) || maker == "Create" && makerType != "CombatState")
                                 || part is ResultValue { Command: var making } && MakingCommands.Contains(making));

    /// <summary>
    /// A loop over a list its code works out whose body kills its item and does nothing else a fight follows (DoomPower.DoomKill's foreach:
    /// CreatureCmd.Kill(creature) of each one not dead yet, beside MonsterModel.OnDieToDoom's looks).
    /// </summary>
    private static bool KillsEachItem(LoopStep loop) =>
        loop.Items != null && loop.Body.Where(step => step is not CommandStep { Command.FullName: var name } || !CommandsOutsideTheFight.ContainsKey(name)).ToList()
            is [CommandStep { Command.FullName: "CreatureCmd.Kill" } kill] && IsEach(ValueAt(kill, 0));

    /// <summary>
    /// A card's kill of each creature of a list (KillsEachItem): KillEachAction where the list is the hittable enemies filtered on each one's own power's
    /// question (End of Days: DoomPower.GetDoomedCreatures(HittableEnemies), its Where(c => c.GetPower&lt;DoomPower&gt;()?.IsOwnerDoomed()), read from
    /// that power's code), telling Hook.AfterDiedToDoom where the code then tells it that list (that step taken here); unknown, with why, for any
    /// other list.
    /// </summary>
    private static SimAction KillEachFrom(LoopStep loop, StepPlay play)
    {
        var told = play.Program.Commands.FirstOrDefault(command => ProgramReader.IsHookTold(command.Command) && command.Values.Any(value => Equals(StepValues.Unstored(value), StepValues.Unstored(loop.Items!))));
        if (told != null) play.Consumed.Add(told);
        if (DoomedFilter(loop.Items!, play.Type.Assembly) is not { } filter) return new NotModelledAction($"CreatureCmd.Kill: each of {loop.Items}, a list the simulator doesn't read");
        if (told != null && told.Command.Name != nameof(HookName.AfterDiedToDoom)) return new NotModelledAction($"{told.Command.FullName}: told by the card, which the simulator doesn't run");
        return new KillEachAction(filter.Power, filter.Question) { TellsDiedToDoom = told != null };
    }

    /// <summary>
    /// The power and its own question a list of the hittable enemies is filtered on (Where(HittableEnemies, c => c.GetPower&lt;P&gt;()?.Q() ?? false)), the
    /// list as a power's static method gives it (DoomPower.GetDoomedCreatures(creatures), its code read with its parameters the call's arguments) or
    /// as the code makes it; null for any other list.
    /// </summary>
    private static (PowerId Power, string Question)? DoomedFilter(ProgramValue items, System.Reflection.Assembly game)
    {
        var list = StepValues.Unstored(items);
        if (list is QueryValue { Of: null, IsProperty: false, Name: var method, Type: var declaring, Arguments: var arguments }
            && game.GetType("MegaCrit.Sts2.Core.Models.Powers." + declaring) is { } owner
            && owner.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly)
                .FirstOrDefault(candidate => candidate.Name == method && candidate.GetParameters().Length == arguments.Count) is { } found)
        {
            var parameters = found.GetParameters();
            ProgramValue? returned;
            try { returned = ProgramReader.ReadReturnedValue(owner, found, RuntimeCode.Read); }
            catch (InvalidOperationException) { return null; }
            list = returned?.Map(part => part is ParameterValue or NamedValue && Array.FindIndex(parameters, parameter => parameter.Name == (part as ParameterValue)?.Name || parameter.Name == (part as NamedValue)?.Name) is var index and >= 0
                ? arguments[index] : null);
            if (list == null) return null;
            list = StepValues.Unstored(list);
        }
        if (list is QueryValue { Name: "ToList", Arguments: [var listed] }) list = StepValues.Unstored(listed);
        if (list is not QueryValue { Type: "Enumerable", Name: "Where", Arguments: [var among, LambdaValue filter] } || !IsEveryEnemy(among)) return null;
        // The filter: the item has the power (the ?.'s test) and the power answers its question.
        string? power = null, question = null;
        if (filter.Body.Terms is not [var only]) return null;
        foreach (var literal in only)
        {
            if (!literal.Holds) return null;
            switch (literal.Test)
            {
                case QueryValue { Name: "GetPower", GenericArguments: [var has], Of: ParameterValue { Name: var tested } } when tested == filter.Parameter:
                    power ??= has;
                    if (power != has) return null;
                    break;
                case QueryValue { Name: var asked, Arguments.Count: 0, Of: QueryValue { Name: "GetPower", GenericArguments: [var askedOf], Of: ParameterValue { Name: var holder } } } when holder == filter.Parameter:
                    if (question != null || power != null && power != askedOf) return null;
                    (power, question) = (askedOf, asked);
                    break;
                default:
                    return null;
            }
        }
        return power != null && question != null ? (PowerId.Of(power), question) : null;
    }

    /// <summary>PowerCmd.Remove&lt;T&gt; of the card's target (Expose's Artifact): RemoveTargetPowerAction, whatever the power (decision #557).</summary>
    private static bool RemovesTargetsPower(CommandStep command) =>
        command.Command is { DeclaringType: "PowerCmd", Name: "Remove", GenericArguments.Count: 1 } && Argument(command, 0) == "cardPlay.Target";

    /// <summary>
    /// PotionCmd.TryToProcure (decision #362): ProcurePotionAction for a potion of the card's owner's (its player argument the owner) that can't be a Fairy in
    /// a Bottle (a random one CreateRandomPotionInCombat makes: none of those is; or one of a class that isn't), when the game's Hook.ShouldProcurePotion lets
    /// you procure it on the board (Sozu doesn't): asked of every potion it could be, nothing when none is let through. Unknown, with why, for any other
    /// shape (another player's, a potion that could be a Fairy in a Bottle, Sozu's answer depending on which potion).
    /// </summary>
    private static (List<SimAction> Actions, ProgramCondition? Guard) ProcureFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        var none = (new List<SimAction>(), (ProgramCondition?)null);
        // A shape not read (another player's belt, Entropic Brew's target; a potion its code names otherwise, its out-of-combat random ones): as before
        // (decision #313), nothing where no listener's class overrides AfterPotionProcured, unknown where one does.
        (List<SimAction>, ProgramCondition?) NotRead(string why) => AnyListenerOverrides(play, nameof(AbstractModel.AfterPotionProcured)) ? (Unknown(play, why), null) : none;
        if (!StepValues.IsOwner(ValueAt(command, 1))) return NotRead("PotionCmd.TryToProcure for a player other than the card's owner: not followed");
        List<PotionModel> could;
        if (ValueAt(command, 0)?.Parts().Any(part => part is QueryValue { Name: "CreateRandomPotionInCombat" }) == true)
            could = ModelDb.AllPotions.Where(potion => potion.CanBeGeneratedInCombat).ToList();
        else if (command.Command.GenericArguments is [var potionClass] && ModelDb.AllPotions.FirstOrDefault(potion => potion.GetType().Name == potionClass) is { } named)
            could = new List<PotionModel> { named };
        else return NotRead($"PotionCmd.TryToProcure of a potion its code names in a way the simulator doesn't read ({ValueAt(command, 0)})");
        if (could.Any(CountsAsFairy)) return (Unknown(play, "PotionCmd.TryToProcure of a potion that could be a Fairy in a Bottle: what it saves you from isn't followed"), null);
        bool? allowed;
        try
        {
            var answers = could.Select(potion => MegaCrit.Sts2.Core.Hooks.Hook.ShouldProcurePotion(play.Me.RunState, play.Combat, potion, play.Me)).Distinct().ToList();
            allowed = answers.Count == 1 ? answers[0] : null;
        }
        catch { allowed = null; }
        return allowed switch
        {
            true => (new List<SimAction> { new ProcurePotionAction() }, null),
            false => none,
            null => (Unknown(play, "PotionCmd.TryToProcure: whether you may procure it depends on which potion it is (Hook.ShouldProcurePotion)"), null),
        };
    }

    /// <summary>A hook listener of the run (RunState.IterateHookListeners, the hooks' own loop) whose class overrides <paramref name="hook"/>.</summary>
    private static bool AnyListenerOverrides(StepPlay play, string hook)
    {
        try
        {
            return BoardReads.Listeners(play.Me.RunState, play.Combat).Any(model => BoardReads.Answers(model.GetType(), hook));
        }
        catch
        {
            return true;
        }
    }

    /// <summary>
    /// PlayerCmd.GainGold (decision #362): GainGoldAction for the card's owner's gold, when the game's Hook.ModifyGoldGained leaves some of its amount on the
    /// board (Ectoplasm leaves none: nothing then). Unknown, with why, for another player's, or an amount not read.
    /// </summary>
    private static (List<SimAction> Actions, ProgramCondition? Guard) GoldFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        // A shape not read: as before (decision #313), nothing where no listener's class overrides AfterGoldGained, unknown where one does.
        (List<SimAction>, ProgramCondition?) NotRead(string why) =>
            AnyListenerOverrides(play, nameof(AbstractModel.AfterGoldGained)) ? (Unknown(play, why), null) : (new List<SimAction>(), null);
        if (!StepValues.IsOwner(ValueAt(command, 1))) return NotRead("PlayerCmd.GainGold for a player other than the card's owner: not followed");
        if (ValueAt(command, 0) is not { } amount || ProgramEvaluator.Number(amount, play.Board, play.Program) is not { } gold)
            return NotRead($"PlayerCmd.GainGold: its amount ({ValueAt(command, 0)}) isn't read on this board");
        decimal gained;
        try { gained = MegaCrit.Sts2.Core.Hooks.Hook.ModifyGoldGained(play.Me.RunState, play.Combat, gold, play.Me, out _); }
        catch { return NotRead("PlayerCmd.GainGold: Hook.ModifyGoldGained couldn't be asked on this board"); }
        return gained > 0 ? (new List<SimAction> { new GainGoldAction() }, null) : (new List<SimAction>(), null);
    }

    // ---------------------------------------------------------------- the play's context

    /// <summary>
    /// The play's steps found once, the shots' attacks, the takes and the steps another stands for: of a card played, or of a potion used (its
    /// OnUse read as a play, decision #335). <paramref name="boardTarget"/>: the creature its code's target is on the board (a card's enemy; whom a
    /// potion is used on).
    /// </summary>
    private static StepPlay StepPlayOf(AbstractModel model, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, SimPlay play,
        Creature? aimed, int owner, Creature? ally, int allyId, int plays, Creature? boardTarget)
    {
        var program = CardPrograms.Of(model.GetType());
        var stepPlay = new StepPlay
        {
            Model = model, Program = program, Board = ProgramBoard.For(model), Me = me, Combat = combat, Ids = ids, Play = play,
            Aimed = aimed, Owner = owner, Ally = ally, AllyId = allyId, Plays = plays, BoardTarget = boardTarget,
            Found = CardEffects.Find(program, _ => true).ToDictionary(found => found.Command, found => found, ReferenceEqualityComparer.Instance as IEqualityComparer<CommandStep>),
        };
        // A shot given an attack (ShootArrowAtTarget(target, owner, the attack's builder, ...)): the attack runs inside it.
        CommandStep? lastAttack = null;
        foreach (var command in program.Commands)
        {
            if (command.Command is { DeclaringType: "DamageCmd", Name: "Attack" }) lastAttack = command;
            if (command.Command is { DeclaringType: "ArrowCmd", Name: "ShootArrowAtTarget" } && lastAttack != null
                && command.Values.Any(value => value.Parts().Any(part => part is QueryValue { Name: "Attack" })))
                stepPlay.ShotAttacks[command] = lastAttack;
        }
        // A damage worked out from another's result (Rain Shot's to every other enemy): its first damage's splash (AttackAction.Splash).
        foreach (var command in program.Commands)
            if (command.Command is { DeclaringType: "CreatureCmd", Name: "Damage" } && command.Values.Any(value => value.Parts().Any(part => part is ResultValue { Command: "CreatureCmd.Damage" })))
                stepPlay.Consumed.Add(command);
        // Stretch from an attack's results (Blossom Shot): the attack's own (AttackAction.StretchFromDamage).
        foreach (var command in program.Commands)
            if (command.Command is { DeclaringType: "PowerCmd", Name: "Apply", GenericArguments: [nameof(StretchPower)] } && command.Values.Count > 2 && ReadsResults(command.Values[2]))
                stepPlay.Consumed.Add(command);
        stepPlay.Takes = TakesOf(model, stepPlay);
        stepPlay.Spread = DebuffSpreadOf(program);
        return stepPlay;
    }

    /// <summary>How many rounds the step's loops go on the board, each but the ones it acts on each item of (Rally's players, Piercing Wail's enemies).</summary>
    private static int RoundsOf(CardEffects.Found found, StepPlay play, Func<LoopStep, bool>? skip = null) =>
        found.Loops.Where(loop => skip == null || !skip(loop)).Aggregate(1, (times, loop) => times * ProgramEvaluator.Rounds(loop, play.Aiming, play.Program));

    /// <summary>The loop goes over the players on your side (GetTeammatesOf: you and your teammates).</summary>
    private static bool OverPlayers(LoopStep loop) => CardEffects.OverYourSide(loop);

    /// <summary>
    /// The players a collection of your side holds on the board (a loop over GetTeammatesOf, or one given whole: Yoga's), each as the
    /// simulator names them (Who.You, Who.Teammate(k)), its own filter applied (Self-Deprecate's leaves you out); you and each living teammate
    /// when it can't be read.
    /// </summary>
    private static List<int> PlayersIn(ProgramValue? items, StepPlay play)
    {
        var others = OthersOf(play);
        var players = new List<int>();
        if (items != null && ProgramEvaluator.Items(items, play.Board, play.Program) is { } creatures)
        {
            // Creatures (GetTeammatesOf), or players (CombatState.Players: each one's creature).
            foreach (var item in creatures)
            {
                if ((item as Creature ?? (item as Player)?.Creature) is not { } creature) continue;
                if (ReferenceEquals(creature, play.Me.Creature)) players.Add(Who.You);
                else if (others.Find(other => ReferenceEquals(other.Player.Creature, creature)) is { Player: not null } other) players.Add(other.Id);
            }
            return players;
        }
        players.Add(Who.You);
        players.AddRange(others.Where(other => other.Player.Creature is { IsAlive: true }).Select(other => other.Id));
        return players;
    }

    /// <summary>
    /// The players beside the one whose card it is, each with the simulator's id for them (decision #923). A play is translated from its owner's side, who is
    /// Who.You in it until it's given to them (ToOwner); so a teammate's card, which can reach you too (Plot, Rally, One for All played by their Simpleton),
    /// names you YouBeside, and the other teammates by their places among yours, not among theirs.
    /// </summary>
    private static List<(Player Player, int Id)> OthersOf(StepPlay play) => OthersOf(play.Me, play.Owner, play.Combat, play.Ids);

    private static List<(Player Player, int Id)> OthersOf(Player me, int owner, ICombatState combat, IReadOnlyDictionary<Creature, int> ids)
    {
        var you = owner != Who.You && ids is BoardIds { You: { } viewer } ? viewer : me;
        return Teammates(me, combat).ConvertAll(other => (other, ReferenceEquals(other, you) ? YouBeside : Who.Teammate(TeammateIndex(other.Creature, you, combat))));
    }

    /// <summary>You, in a teammate's card's play while it's translated from their side (OthersOf): Who.You once it's given to them (ToOwner). No creature's id.</summary>
    private const int YouBeside = int.MinValue + 2;

    /// <summary>The creature of one of the play's players, as its translation names them.</summary>
    private static Creature? CreatureOf(StepPlay play, int player) => player == Who.You ? play.Me.Creature : OthersOf(play).Find(other => other.Id == player).Player?.Creature;

    /// <summary>The players of your side the step's loop goes over (PlayersIn of its innermost loop over them).</summary>
    private static List<int> PlayersOf(CardEffects.Found found, StepPlay play) => PlayersIn(found.Loops.LastOrDefault(OverPlayers)?.Items, play);

    private static int Number(StepPlay play, ProgramValue? value, int fallback, Creature? target = null) =>
        value != null && ProgramEvaluator.Number(value, play.Board with { Target = target ?? play.BoardTarget }, play.Program) is { } read ? (int)read : fallback;

    // ---------------------------------------------------------------- attacks and damage

    /// <summary>
    /// The step's attack (DamageCmd.Attack...Execute): its targeting and dealer from its builder (TargetingAllOpponents, TargetingRandomOpponents,
    /// Targeting; FromOsty), its hits WithHitCount's argument on the board at the target it's aimed at (a count of what a take of the play
    /// took, or of the fight's log, read as it runs; a value two ways leave on tests the simulator asks, one attack per way), times its loops'
    /// rounds, through the game's hit-count hooks; its damage the card value its first argument names, through the pipeline on each enemy.
    /// </summary>
    private static List<SimAction> AttacksFrom(CardEffects.Found found, StepPlay play, bool inShot)
    {
        var command = found.Command;
        // A card's attack (DamageCmd.Attack builds from a card): a model that isn't one attacks with none of it to read.
        if (play.Card is not { } card) return new List<SimAction> { new NotModelledAction($"{play.Name} attacks with no card to attack from ({command.Builder})") };
        var mode = ModeOf(command, card.TargetType);
        if (mode == SimPlay.Target.None) return new List<SimAction> { new NotModelledAction($"{card.GetType().Name} attacks by a targeting its translation doesn't read ({command.Builder})") };
        var byOsty = command.Builder.Contains("FromOsty");
        var aimed = mode == SimPlay.Target.Single ? play.Aimed : null;
        var rounds = RoundsOf(found, play);
        var boardHits = BoardCounts.HitsOf(command, play.Board with { Target = aimed }, play.Program) * rounds;
        var hits = WithHitCountHooks(card, play.Combat, boardHits);
        var takes = CardEffects.ExhaustsOfOthers(play.Type).Concat(CardEffects.Discards(play.Type)).ToList();
        var hitsTaken = takes.Any(take => CardEffects.CountsTaken(command.HitCountValue, take) || BoardCounts.CountsTakenByItsValue(card, command.HitCountValue, take));
        // A calculated hit count on a count the simulator keeps (Barrage's orbs: decision #669), worked out as the play's code builds the attack: its
        // multiplier's part kept at the play's start (nothing of the play runs before its attack), its hits that plus its CalculationBase, through the
        // game's hit-count hooks taken on the board for each count.
        var keptHits = !hitsTaken && rounds == 1 && command.HitCountValue?.Parts().OfType<CardValue>().Select(value => value.Key).FirstOrDefault(key =>
            card.DynamicVars.TryGetValue(key, out var hitCount) && hitCount is CalculatedVar) is { } hitsKey
            && card.DynamicVars[hitsKey] is CalculatedVar hitsCalc && CardEffects.KeptCountOf(play.Type, hitsKey) is { } hitsCount && HistoryLedger.ExtraOf(hitsCalc) is { } hitsExtra
            ? (Key: hitsKey, Count: hitsCount with { Per = hitsCount.Per * hitsExtra }, Base: (int)Sts2State.Var(card, ValueKeys.CalculationBase))
            : ((string Key, SimMultiplier Count, int Base)?)null;
        var hitsLogged = keptHits == null && command.HitCountValue?.Parts().Any(part => part is CardValue { Key: ValueKeys.CalculatedHits }) == true
            ? HistoryLedger.LoggedOf(card, ValueKeys.CalculatedHits, play.Combat) : null;
        // A loop that never goes round makes no attack; an attack of no hits (an X card at 0 energy) is one all the same, and spends Vigor.
        if (rounds <= 0 && !hitsTaken && hitsLogged == null && keptHits == null) return new List<SimAction>();
        if (keptHits is { } keeping && !play.Keeps.Exists(keep => keep.Value == keeping.Key))
            play.Keeps.Add(new KeepAmountAction(keeping.Key, keeping.Count, boardHits - keeping.Base));
        // The game's hit-count hooks on each count it may come to as it runs; none needed for a take's count where they change nothing (no Thumbscrew).
        var hooked = keptHits != null || hitsTaken ? Enumerable.Range(0, MaxHitsWithHooks).Select(count => WithHitCountHooks(card, play.Combat, count)).ToList() : null;
        if (keptHits == null && hooked != null && hooked.Select((after, count) => after == count).All(same => same)) hooked = null;
        var attack = AttackAction(card, ValueKey(ValueAt(command, 0)), mode, hits, byOsty, play) with
        {
            HitsKept = keptHits?.Key,
            HitsBase = keptHits?.Base ?? 0,
            HitsWithHooks = hooked,
            HitsLogged = hitsLogged,
            HitsFrom = hitsTaken ? SimCount.CardsTaken : SimCount.Given,
            NeedsArrow = inShot,
            // Stretch from what its hits dealt (Blossom Shot: PowerCmd.Apply<StretchPower> of the sum of its results' damage).
            StretchFromDamage = play.Program.Commands.Any(other => other.Command is { DeclaringType: "PowerCmd", Name: "Apply", GenericArguments: [nameof(StretchPower)] }
                                                                   && other.Values.Count > 2 && ReadsResults(other.Values[2])),
        };
        // A hit count the code works out on a test the simulator asks (Spite: two hits when you lost HP this turn, else one): the attack with
        // each way's hits, on that way's condition, asked as it runs (decisions #190, #191).
        if (attack.HitsFrom == SimCount.Given && attack.HitsKept == null && HitWaysOf(card, command) is { } ways)
            return ways.Select(way => (SimAction)new WhenAction(way.Condition, new SimAction[] { attack with { Hits = WithHitCountHooks(card, play.Combat, way.Hits) } })).ToList();
        return new List<SimAction> { attack };
    }

    /// <summary>
    /// Whom an attack hits, from its builder: every enemy (TargetingAllOpponents), random ones (TargetingRandomOpponents), the one it targets
    /// (Targeting: the enemy you can hit with the least HP when its argument is that, read from its shape (StepValues.IsLeastHpEnemy: Memento
    /// Mori's MinBy); another creature its code picks by an order isn't read; else a roll's target on a card aimed at a random enemy, or the card's
    /// target); with none of those, or several on different ways (Shiv's every enemy with Fan of Knives), the card's own targeting.
    /// </summary>
    private static SimPlay.Target ModeOf(CommandStep command, TargetType targeting)
    {
        if (command.Builder.Contains("Targeting") && command.TargetValue is { } aimedAt)
        {
            if (IsLeastHpEnemy(aimedAt)) return SimPlay.Target.LeastHp;
            if (PicksByOrder(aimedAt)) return SimPlay.Target.None;
        }
        var byCard = targeting switch
        {
            TargetType.AnyEnemy => SimPlay.Target.Single,
            TargetType.AllEnemies => SimPlay.Target.All,
            TargetType.RandomEnemy => SimPlay.Target.Random,
            _ => SimPlay.Target.None,
        };
        var ways = new List<SimPlay.Target>();
        if (command.Builder.Contains("TargetingAllOpponents")) ways.Add(SimPlay.Target.All);
        if (command.Builder.Contains("TargetingRandomOpponents")) ways.Add(SimPlay.Target.Random);
        if (command.Builder.Contains("Targeting")) ways.Add(byCard == SimPlay.Target.Random ? SimPlay.Target.Random : SimPlay.Target.Single);
        return ways.Count == 1 ? ways[0] : byCard;
    }

    /// <summary>The hit counts a kept hit count's hooks are taken on (0 to 10), a count past them adding the last one's change (Thumbscrew's one more).</summary>
    private const int MaxHitsWithHooks = 11;

    /// <summary>The game's hit-count modifiers on an attack card's hits (Thumbscrew), the way its card preview applies them.</summary>
    private static int WithHitCountHooks(CardModel card, ICombatState combat, int hits)
    {
        if (hits <= 0 || card.Type != CardType.Attack) return hits;
        try
        {
            return BoardReads.Once("AttackHits", card, combat, hits, static (asked, fight, count) =>
                Math.Max(0, (int)MegaCrit.Sts2.Core.Hooks.Hook.ModifyAttackHitCount(fight, MegaCrit.Sts2.Core.Commands.DamageCmd.Attack(0m).FromCard(asked, null), count)));
        }
        catch
        {
            return hits;
        }
    }

    /// <summary>
    /// An attack of the card's value <paramref name="key"/> (its damage value: calculated on each target when it's a calculated value),
    /// with the captured terms on each enemy you can hit (Osty's with Osty dealing it); a value-less attack keeps the game's final numbers.
    /// </summary>
    private static AttackAction AttackAction(CardModel card, string? key, SimPlay.Target mode, int hits, bool byOsty, StepPlay play)
    {
        var baseOn = new Dictionary<int, decimal>();
        var captured = new Dictionary<int, CapturedTerms>();
        decimal baseDamage = 0m;
        var props = ValueProp.Move;
        CalculatedVar? calc = null;
        DynamicVar? value = null;
        if (key != null) card.DynamicVars.TryGetValue(key, out value);
        if (value == null && !card.DynamicVars.TryGetValue(ValueKeys.CalculatedDamage, out value) && !card.DynamicVars.TryGetValue(ValueKeys.Damage, out value)) card.DynamicVars.TryGetValue(ValueKeys.OstyDamage, out value);
        switch (value)
        {
            case CalculatedVar calculatedVar:
                calc = calculatedVar;
                if (value is CalculatedDamageVar calculatedDamage) props = calculatedDamage.Props;
                break;
            case DamageVar damageVar:
                baseDamage = damageVar.BaseValue;
                props = damageVar.Props;
                break;
            // Osty's own damage value isn't a DamageVar (OstyDamageVar : DynamicVar): Bone Shards, Snap, Right Hand Hand and the rest
            // attack with its BaseValue, which Osty's ModifyDamage hooks then scale.
            case OstyDamageVar ostyDamage:
                baseDamage = ostyDamage.BaseValue;
                props = ostyDamage.Props;
                break;
        }
        // Osty's attack (AttackCommand.FromOsty) goes through the pipeline like yours, Osty its dealer: each hit's terms asked as it lands (decision #654).
        var fixedNumbers = !byOsty && calc == null && baseDamage == 0m;
        var me = play.Me;
        var dealer = byOsty && me.Osty is { } osty ? osty : me.Creature;
        foreach (var (creature, id) in play.Ids)
        {
            if (!creature.IsAlive || !BoardReads.Hittable(creature)) continue;
            var baseValue = calc != null ? SafeDecimal(() => calc.Calculate(creature)) : baseDamage;
            if (fixedNumbers)
            {
                baseOn[id] = FinalHitDamage(card, me, play.Combat, creature, baseValue, props);
                continue;
            }
            baseOn[id] = baseValue;
            captured[id] = SimReaders.Damage(me.RunState, play.Combat, card, dealer, creature, baseValue, props);
        }
        // Each later play's growth (decision #160), whatever the play count read now: a replay the simulator decides as the play starts (Echo Form's) has it too.
        var growth = !fixedNumbers ? PlayGrowth.Of(card) : PlayGrowth.Growth.None;
        // A calculated value whose multiplier is a count the simulator keeps (decision #662: Body Slam's block, Bully's Vulnerable, Mind Blast's draw
        // pile; decision #664: Unleash's Osty's HP): its CalculationBase plus its extra value (a damage value's ExtraDamage) times the count as each
        // hit lands; the board's numbers stay for a count it can't tell then.
        var calculatedKey = calc != null ? key ?? ValueKeys.CalculatedDamage : null;
        var multiplied = calculatedKey != null && !fixedNumbers && CardEffects.KeptCountOf(card.GetType(), calculatedKey) is { } kept && HistoryLedger.ExtraOf(calc!) is { } extra
            ? kept with { Per = kept.Per * extra } : null;
        if (multiplied != null) baseDamage = Sts2State.Var(card, ValueKeys.CalculationBase);
        return new AttackAction(hits, mode, new DamageSpec(baseDamage, SimReaders.Props(props))
        {
            BaseOn = baseOn, Captured = captured, Fixed = fixedNumbers, GrowsEachPlay = growth.Damage, EnchantFirstPlayOnly = growth.EnchantFirstPlayOnly,
            Logged = calculatedKey != null && !fixedNumbers && multiplied == null ? HistoryLedger.LoggedOf(card, calculatedKey, play.Combat) : null,
            Multiplied = multiplied,
        })
        {
            ByOsty = byOsty,
            Splash = CardEffects.SplashesDamage(card.GetType()), // the target's damage to every other enemy (its code's next CreatureCmd.Damage)
            RepeatPerKill = CardEffects.RepeatsPerKill(card.GetType()),
        };
    }

    /// <summary>The game's damage for one hit on <paramref name="enemy"/> (Hook.ModifyDamage with the card as its source): a value-less attack's.</summary>
    private static int FinalHitDamage(CardModel card, Player me, ICombatState combat, Creature enemy, decimal raw, ValueProp props)
    {
        try
        {
            return Math.Max(0, (int)MegaCrit.Sts2.Core.Hooks.Hook.ModifyDamage(me.RunState, combat, enemy, me.Creature, raw, props, card, null,
                MegaCrit.Sts2.Core.Hooks.ModifyDamageHookType.All, CardPreviewMode.None, out _));
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// A shot (ArrowCmd.ShootArrowAtTarget): its arrow leaves (ShootAction), the attack it's given or its delegate's steps run only with an
    /// arrow (NeedsArrow), then the arrow impales the target (ImpaleAction).
    /// </summary>
    private static List<SimAction> ShotFrom(CommandStep shot, StepPlay play)
    {
        var actions = new List<SimAction> { new ShootAction() };
        if (play.ShotAttacks.TryGetValue(shot, out var given)) actions.AddRange(AttacksFrom(play.Found[given], play, inShot: true));
        foreach (var inner in shot.Inner.OfType<CommandStep>().Where(inner => inner.Command is { DeclaringType: "DamageCmd", Name: "Attack" }))
        {
            play.Consumed.Add(inner);
            actions.AddRange(AttacksFrom(play.Found[inner], play, inShot: true));
        }
        Walk(shot.Inner, play, actions, inner: true);
        actions.Add(new ImpaleAction());
        return actions;
    }

    /// <summary>
    /// The attack command an attack card's CreatureCmd.Damage is part of: an attack context its play makes where its results are given to
    /// AttackContext.AddHit (the context made by AttackCommand.CreateContextAsync: Echoing Slash, Omnislice, Rain Shot, Timber), the attack its hooks
    /// are told of the context's; none otherwise, as CreatureCmd.Damage runs no BeforeAttack or AfterAttack on either branch (decision #768).
    /// </summary>
    private static SimAttackCommand AttackCommandOf(CommandStep damage, ModelProgram program) =>
        program.All().OfType<OtherCallStep>().Any(call => call.Name == "AttackContext.AddHit"
            && call.Values.Any(value => value.Parts().Any(part => part is ResultValue { Command: "CreatureCmd.Damage" } result && result.Offset == damage.Offset)))
            ? SimAttackCommand.Context
            : SimAttackCommand.None;

    /// <summary>
    /// The body with the damages one attack context holds sharing it (decision #890): a play makes its context once (its scan:
    /// AttackContextScanTests) and it ends with the play's code, so where several of its damages are given to it (Timber's), the context is made before
    /// the first of them, whatever their conditions, and ends after the last. A play with one such damage keeps its own (SimAttackCommand.Context).
    /// </summary>
    private static List<SimAction> InOneContext(List<SimAction> body)
    {
        static bool InContext(SimAction action) => action is AttackAction { Command: SimAttackCommand.Context };
        if (SimEngine.Flattened(body).Count(InContext) < 2) return body;
        static bool Holds(SimAction action) => SimEngine.Flattened(new[] { action }).Any(InContext);
        static SimAction Shared(SimAction action) => action switch
        {
            AttackAction { Command: SimAttackCommand.Context } attack => attack with { Command = SimAttackCommand.SharedContext },
            WhenAction guarded => guarded with { Then = guarded.Then.Select(Shared).ToList() },
            _ => action,
        };
        var last = body.FindLastIndex(Holds);
        var shared = body.Select(Shared).ToList();
        shared.Insert(last + 1, new EndAttackContextAction());
        shared.Insert(body.FindIndex(Holds), new BeginAttackContextAction());
        return shared;
    }

    /// <summary>
    /// CreatureCmd.Damage: on its owner, the HP the card costs (LoseHpAction, its amount its third argument); on the target, inside a shot,
    /// the shot's hit (Rain Shot: with the splash its next damage gives every other enemy); on the target otherwise, damage that isn't an
    /// attack (DamageAction: Capture Spirit). With no card (a potion's), the damage as CreatureCmd.Damage deals it with none (DamageWithoutCard).
    /// </summary>
    private static List<SimAction> DamageFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        if (play.Card is not { } card) return DamageWithoutCard(command, play);
        var whom = ValueAt(command, 1);
        // Its HP cost: the engine lands it with the props every card's code passes (SimEngine.HpCostProps); one that passes others isn't that.
        if (IsYou(whom))
            return ValueAt(command, 3) is ConstantValue { Value: var flags } && SimReaders.Props((ValueProp)(int)flags) == SimEngine.HpCostProps
                ? new List<SimAction> { new LoseHpAction(Number(play, ValueAt(command, 2), Sts2State.Var(card, ValueKeys.HpLoss))) }
                : new List<SimAction> { new NotModelledAction($"{card.GetType().Name} damages its owner with props its code doesn't give an HP cost") };
        var key = ValueKey(ValueAt(command, 2));
        // An attack card's damage to every enemy (Echoing Slash), or to its target (Omnislice, a shot's: Rain Shot) is simulated as its attack's hits
        // (with the splash or the repeats its table names: docs/CARD_PROGRAMS.md A5): an attack context's, or hits with no attack hooks where no
        // context is around it (CreatureCmd.Damage runs no BeforeAttack or AfterAttack: AttackCommandOf).
        if (card.Type == CardType.Attack && IsEveryEnemy(whom))
            return new List<SimAction> { AttackAction(card, key, SimPlay.Target.All, hits: 1, byOsty: false, play) with { Command = AttackCommandOf(command, play.Program) } };
        // Damage to anyone else (every enemy from a card that isn't an attack, a creature its code picks): unknown where it runs, never left out.
        if (!IsTarget(whom)) return new List<SimAction> { new NotModelledAction($"{card.GetType().Name} damages a creature its translation doesn't name ({whom})") };
        if (play.Aimed is not { } target || !play.Ids.TryGetValue(target, out var targetId)) return new List<SimAction>();
        if (card.Type == CardType.Attack || InsideShot(command, play))
            return new List<SimAction>
            {
                AttackAction(card, key, SimPlay.Target.Single, hits: 1, byOsty: false, play) with { NeedsArrow = InsideShot(command, play), Command = AttackCommandOf(command, play.Program) },
            };
        // Its amount and props as a potion's are read (decision #343): a damage value given whole (its BaseValue and its own Props), or an amount and
        // the props its code passes after it.
        var (amount, props) = DamageOf(command, play);
        if (amount == null || props == null)
            return new List<SimAction> { new NotModelledAction($"{card.GetType().Name} damages its target by a value its translation doesn't read ({ValueAt(command, 2)})") };
        var valueProp = (ValueProp)(int)props.Value;
        return new List<SimAction>
        {
            new DamageAction(new DamageSpec(amount.Value, SimReaders.Props(valueProp))
                { Captured = new Dictionary<int, CapturedTerms> { [targetId] = SimReaders.Damage(play.Me.RunState, play.Combat, card, play.Me.Creature, target, amount.Value, valueProp) } }),
        };
    }

    /// <summary>
    /// CreatureCmd.Damage with no card (a potion's use: decision #313): to the enemy it names, or to every hittable enemy (a list given whole), its
    /// amount and props the damage value given whole or the amount and props its code passes, dealt by you, through the game's damage math with no
    /// card. Anything else (another dealer, a creature it doesn't name) is unknown where it runs.
    /// </summary>
    private static List<SimAction> DamageWithoutCard(CommandStep command, StepPlay play)
    {
        var whom = ValueAt(command, 1);
        var (amount, props) = DamageOf(command, play);
        if (amount == null || props == null) return Unknown(play, "damage by an amount the simulator doesn't read");
        // The dealer: the potion's owner (its creature), as every potion's code gives it.
        if (DealerOf(command, play) != Who.You) return Unknown(play, "damage dealt by someone other than you");
        var valueProp = (ValueProp)(int)props.Value;
        // Every creature but the pets (Foul Potion's): the players in the fight's order, then the enemies, each in turn (decision #340).
        if (StepValues.IsEveryCreatureButPets(whom))
        {
            // An enemy there that can't be hit is still in its list (CombatState.Creatures), which the simulator's hits don't reach.
            if (play.Combat.Enemies.Any(enemy => enemy.IsAlive && !BoardReads.Hittable(enemy))) return Unknown(play, "damage to every creature with an enemy that can't be hit");
            var everyone = new Dictionary<int, CapturedTerms>();
            foreach (var (enemy, id) in play.Ids)
                if (enemy.IsAlive) everyone[id] = SimReaders.Damage(play.Me.RunState, play.Combat, card: null, play.Me.Creature, enemy, amount.Value, valueProp);
            var players = new List<int>();
            foreach (var player in play.Combat.Players)
                if (AimOf(player.Creature, play.Me, play.Combat, play.Ids) is var aim && Who.IsPlayer(aim)) players.Add(aim);
            return new List<SimAction> { new DamageAction(new DamageSpec(amount.Value, SimReaders.Props(valueProp)) { Captured = everyone }) { EveryEnemy = true, Players = players, Source = play.Name } };
        }
        if (IsEveryEnemy(whom))
        {
            var captured = new Dictionary<int, CapturedTerms>();
            foreach (var (enemy, id) in play.Ids)
                if (enemy.IsAlive) captured[id] = SimReaders.Damage(play.Me.RunState, play.Combat, card: null, play.Me.Creature, enemy, amount.Value, valueProp);
            return new List<SimAction> { new DamageAction(new DamageSpec(amount.Value, SimReaders.Props(valueProp)) { Captured = captured }) { EveryEnemy = true } };
        }
        if (OnBoard(play, whom) is not Creature target || IdOf(target, play) is not { } targetId || !Who.IsEnemy(targetId))
            return Unknown(play, $"damage to a creature the simulator doesn't name ({whom})");
        return new List<SimAction>
        {
            new DamageAction(new DamageSpec(amount.Value, SimReaders.Props(valueProp))
                { Captured = new Dictionary<int, CapturedTerms> { [targetId] = SimReaders.Damage(play.Me.RunState, play.Combat, card: null, play.Me.Creature, target, amount.Value, valueProp) } }) { TargetId = targetId },
        };
    }

    /// <summary>A damage command's amount and props: a damage value given whole (its BaseValue and Props), or an amount and the props after it.</summary>
    private static (decimal? Amount, decimal? Props) DamageOf(CommandStep command, StepPlay play)
    {
        // A calculated value given whole is worked out on its target, which its base value isn't: not read here.
        if (OnBoard(play, ValueAt(command, 2)) is CalculatedVar) return (null, null);
        if (OnBoard(play, ValueAt(command, 2)) is DynamicVar dynamicVar) return (dynamicVar.BaseValue, (int)PropsOf(dynamicVar));
        var amount = NumberOnBoard(play, ValueAt(command, 2));
        var props = OnBoard(play, ValueAt(command, 3)) switch
        {
            ValueProp valueProp => (decimal?)(int)valueProp,
            decimal number => number,
            _ => null,
        };
        return (amount, props);
    }

    /// <summary>A damage or block value's props (DamageVar, BlockVar: their Props), Move for any other.</summary>
    private static ValueProp PropsOf(DynamicVar dynamicVar) => dynamicVar switch
    {
        DamageVar damage => damage.Props,
        OstyDamageVar ostyDamage => ostyDamage.Props,
        BlockVar block => block.Props,
        _ => ValueProp.Move,
    };

    /// <summary>The damage's dealer (the creature argument after its amount and props, or after a value given whole), as the simulator names it.</summary>
    private static int? DealerOf(CommandStep command, StepPlay play) =>
        IdOf(OnBoard(play, ValueAt(command, OnBoard(play, ValueAt(command, 2)) is DynamicVar ? 3 : 4)), play);

    /// <summary>A value on the board as the play's target sees it (a number as a decimal, a creature, a value object); null when it can't be told.</summary>
    private static object? OnBoard(StepPlay play, ProgramValue? value) => value == null ? null : ProgramEvaluator.Value(value, play.Aiming, play.Program);

    /// <summary>A number on the board as the play's target sees it (a value object's BaseValue); null when it can't be told.</summary>
    private static decimal? NumberOnBoard(StepPlay play, ProgramValue? value) => OnBoard(play, value) switch
    {
        decimal number => number,
        int number => number,
        DynamicVar dynamicVar => dynamicVar.BaseValue,
        _ => null,
    };

    /// <summary>The simulator's id for a creature or a player (an enemy's id, you, a teammate); null for any other.</summary>
    private static int? IdOf(object? who, StepPlay play)
    {
        var creature = who switch
        {
            Creature direct => direct,
            Player player => player.Creature,
            _ => null,
        };
        if (creature == null) return null;
        if (ReferenceEquals(creature, play.Me.Creature)) return Who.You;
        if (play.Ids.TryGetValue(creature, out var enemyId)) return enemyId;
        return OthersOf(play).Find(other => ReferenceEquals(other.Player.Creature, creature)) is { Player: not null } beside ? beside.Id : null;
    }

    private static List<SimAction> Unknown(StepPlay play, string why) => new() { new NotModelledAction($"{play.Name}: {why}") };

    /// <summary>The step runs inside a shot's delegate (ArrowCmd.ImpaleTarget's or ShootArrowAtTarget's), only with an arrow.</summary>
    private static bool InsideShot(CommandStep command, StepPlay play) =>
        play.Program.Commands.Any(other => other.Command.DeclaringType == "ArrowCmd" && other.Inner.Contains(command));

    /// <summary>The HP at or below which the target is set to 0 (its condition's CurrentHp comparison); any HP with none.</summary>
    private static int ThresholdOf(CardEffects.Found found, StepPlay play)
    {
        foreach (var literal in found.Condition.Literals)
            if (literal is { Holds: true, Test: CompareValue { Operator: Comparison.LessOrEqual, Left: QueryValue { Name: "CurrentHp" }, Right: var threshold } })
                return Number(play, threshold, Sts2State.Var(play.Model, ValueKeys.Threshold));
        return int.MaxValue;
    }

    // ---------------------------------------------------------------- block

    /// <summary>
    /// CreatureCmd.GainBlock: its block (the card value its second argument names, through the block pipeline on the gainer) to the creature
    /// its first argument names: you, the teammate it's aimed at, or each player its loop goes over (Rally: you, then each living teammate);
    /// its gains its loops' rounds. Fisticuffs' block is the damage it dealt; Entrench's your block; Mimic's the teammate's (A5).
    /// </summary>
    private static List<SimAction> BlocksFrom(CardEffects.Found found, StepPlay play, int? times)
    {
        var actions = GainsFrom(found, play, times);
        // A later step reads the block it came to (Toric Toughness's SetBlock of its GainBlock's result, decision #567): the gain keeps it for the play.
        if (!ResultRead(found.Command, play)) return actions;
        for (var i = 0; i < actions.Count; i++)
            if (actions[i] is GainBlockAction gain) actions[i] = gain with { KeepsAmount = true };
        return actions;
    }

    /// <summary>
    /// A later step of the play reads <paramref name="command"/>'s result: a call on another object passes it (Toric Toughness's
    /// ToricToughnessPower.SetBlock(blockAmount)), one of that call's own stores sets it, or a command takes it (Dodge and Roll's PowerCmd.Apply).
    /// </summary>
    private static bool ResultRead(CommandStep command, StepPlay play)
    {
        bool IsResult(ProgramValue value) => value.Parts().Any(part => part is ResultValue result && result.Offset == command.Offset);
        return play.Program.All().OfType<OtherCallStep>().Any(call => call.Values.Any(IsResult) || call.Inner.OfType<StoreStep>().Any(store => IsResult(store.Value)))
               || play.Program.Commands.Any(other => other.Values.Any(IsResult));
    }

    private static List<SimAction> GainsFrom(CardEffects.Found found, StepPlay play, int? times)
    {
        var command = found.Command;
        var gainer = ValueAt(command, 0);
        var gains = times ?? RoundsOf(found, play, loop => IsEach(gainer) && OverPlayers(loop));
        if (gains <= 0) return new List<SimAction>();
        if (IsEach(gainer) && found.Loops.Any(OverPlayers))
        {
            var actions = new List<SimAction>();
            foreach (var player in PlayersOf(found, play))
            {
                var creature = CreatureOf(play, player);
                if (creature != null && BlockFor(found, play, gains, player, creature) is { } block) actions.Add(block);
            }
            return actions;
        }
        if (IsYou(gainer)) return BlockFor(found, play, gains, Who.You, play.Me.Creature) is { } block ? new List<SimAction> { block } : new List<SimAction>();
        // The teammate it's aimed at (Lift, Demonic Shield; Constellation's target's player): none with no teammate to aim at.
        var toTarget = IsTarget(gainer) || gainer is QueryValue { Name: "Creature" } && IsTarget(((QueryValue)gainer).Of);
        if (toTarget && play.AllyId != Who.None && play.Ally != null)
            return BlockFor(found, play, gains, play.AllyId, play.Ally) is { } allyBlock ? new List<SimAction> { allyBlock } : new List<SimAction>();
        // Block to anyone else (an enemy, a creature its code picks): unknown where it runs, never left out.
        return toTarget ? new List<SimAction>() : new List<SimAction> { new NotModelledAction($"{play.Name} gives block to a creature its translation doesn't name ({gainer})") };
    }

    private static SimAction? BlockFor(CardEffects.Found found, StepPlay play, int gains, int to, Creature gainer)
    {
        if (play.Card is not { } card) return BlockWithoutCard(found.Command, play, gains, to, gainer);
        var combat = play.Combat;
        var me = play.Me;
        // What its amount reads as it runs, from its code (CardEffects.BlockBaseOf), through the block pipeline with the props its code gives.
        var props = BlockPropsOf(found.Command, card);
        switch (CardEffects.BlockBaseOf(found.Command, play.Type))
        {
            // Fisticuffs: the damage its attack dealt (its results' TotalDamage + OverkillDamage), so Dexterity and Frail apply.
            case SimBlockBase.AttackDealt:
                return new GainBlockAction(gains, Base: 0, SimReaders.Props(props))
                    { BaseFrom = SimBlockBase.AttackDealt, Captured = SimReaders.Block(combat, card, gainer, Sts2State.Var(card, ValueKeys.Damage), props), To = to };
            // Entrench: the gainer's block as the gain runs.
            case SimBlockBase.OwnBlock:
                return new GainBlockAction(gains, Base: 0, SimReaders.Props(props)) { BaseFrom = SimBlockBase.OwnBlock, Captured = SimReaders.Block(combat, card, gainer, gainer.Block, props), To = to };
            // Mimic: its calculated block on its target (CalculationBase + CalculationExtra × the target's block), as the gain runs.
            case SimBlockBase.TargetBlock when play.Ally != null || play.Aimed != null:
            {
                var target = play.Ally ?? play.Aimed!;
                var perBlock = (decimal)Sts2State.Var(card, ValueKeys.CalculationExtra, fallback: 1);
                var atStart = Sts2State.Var(card, ValueKeys.CalculationBase) + perBlock * target.Block;
                return new GainBlockAction(gains, Sts2State.Var(card, ValueKeys.CalculationBase), SimReaders.Props(props))
                    { BaseFrom = SimBlockBase.TargetBlock, PerBlock = perBlock, Captured = SimReaders.Block(combat, card, gainer, atStart, props), To = to };
            }
            case SimBlockBase.TargetBlock:
                return null;
            // Demonic Shield: CalculationBase + CalculationExtra × its owner's block, as the gain runs, through the gainer's block math (decision #655).
            case SimBlockBase.OwnerBlock:
            {
                var perBlock = (decimal)Sts2State.Var(card, ValueKeys.CalculationExtra, fallback: 1);
                var atStart = Sts2State.Var(card, ValueKeys.CalculationBase) + perBlock * card.Owner.Creature.Block;
                return new GainBlockAction(gains, Sts2State.Var(card, ValueKeys.CalculationBase), SimReaders.Props(props))
                    { BaseFrom = SimBlockBase.OwnerBlock, PerBlock = perBlock, Captured = SimReaders.Block(combat, card, gainer, atStart, props), To = to };
            }
            // Mirage: CalculationBase + CalculationExtra × a power's amount summed over the living enemies, as the gain runs (decision #661).
            case SimBlockBase.EnemiesPower when CardEffects.EnemiesPowerSummedOf(found.Command, play.Type) is { } summed:
            {
                var perBlock = (decimal)Sts2State.Var(card, ValueKeys.CalculationExtra, fallback: 1);
                var atStart = card.DynamicVars.TryGetValue(ValueKeys.CalculatedBlock, out var calculated) && calculated is CalculatedVar calc
                    ? SafeDecimal(() => calc.Calculate(null)) : Sts2State.Var(card, ValueKeys.CalculationBase);
                return new GainBlockAction(gains, Sts2State.Var(card, ValueKeys.CalculationBase), SimReaders.Props(props))
                    { BaseFrom = SimBlockBase.EnemiesPower, PerBlock = perBlock, SummedPower = PowerId.Of(summed), Captured = SimReaders.Block(combat, card, gainer, atStart, props), To = to };
            }
        }
        var growth = PlayGrowth.Of(card); // each later play's, Echo Form's replay included
        // A calculated block its code works out into a local before its first command and gains after another (Sacrifice: before Osty's kill): its
        // multiplier's count kept where the code stores it (decision #663), where it's a count the simulator keeps.
        if (KeptBeforeACommand(found.Command, play) is { } keptKey && card.DynamicVars.TryGetValue(keptKey, out var keptVar) && keptVar is CalculatedVar keptCalc
            && CardEffects.KeptCountOf(play.Type, keptKey) is { } keptCount && HistoryLedger.ExtraOf(keptCalc) is { } keptExtra)
        {
            var calculationBase = Sts2State.Var(card, ValueKeys.CalculationBase);
            var atBoard = SafeDecimal(() => keptCalc.Calculate(null));
            if (!play.Keeps.Exists(keep => keep.Value == keptKey))
                play.Keeps.Add(new KeepAmountAction(keptKey, keptCount with { Per = keptCount.Per * keptExtra }, atBoard - calculationBase));
            return new GainBlockAction(gains, calculationBase, SimReaders.Props(props))
            {
                BaseFrom = SimBlockBase.Kept, KeptValue = keptKey, Captured = SimReaders.Block(combat, card, gainer, atBoard, props), To = to,
                GrowsEachPlay = growth.Block, EnchantFirstPlayOnly = growth.EnchantFirstPlayOnly,
            };
        }
        var toAlly = to != Who.You && to != play.Owner;
        decimal baseValue;
        var key = ValueKey(ValueAt(found.Command, 1));
        // A calculated block whose multiplier is a count the simulator keeps (decision #733: Stack's discard pile, GetPile(Discard, card.Owner).Cards.Count()):
        // its CalculationBase plus its extra (CalculationExtra) times the count as the gain runs; the board's for a count it can't tell then.
        var countedKey = key ?? ValueKeys.CalculatedBlock;
        if (card.DynamicVars.TryGetValue(countedKey, out var countedVar) && countedVar is CalculatedVar countedCalc
            && CardEffects.KeptCountOf(play.Type, countedKey) is { } counted && HistoryLedger.ExtraOf(countedCalc) is { } countedExtra)
        {
            var calculationBase = Sts2State.Var(card, ValueKeys.CalculationBase);
            var atBoard = SafeDecimal(() => countedCalc.Calculate(toAlly ? gainer : null));
            return new GainBlockAction(gains, calculationBase, SimReaders.Props(props))
            {
                BaseFrom = SimBlockBase.Counted, Multiplied = counted with { Per = counted.Per * countedExtra }, CountedAtBoard = atBoard - calculationBase,
                Captured = SimReaders.Block(combat, card, gainer, atBoard, props), To = to, GrowsEachPlay = growth.Block, EnchantFirstPlayOnly = growth.EnchantFirstPlayOnly,
            };
        }
        // Its props as a potion's are read (decision #343): a block value given whole has its own (BlockVar.Props, CalculatedBlockVar.Props); an
        // amount, the props its code passes after it (BlockPropsOf).
        var valueProps = props;
        if (key != null && card.DynamicVars.TryGetValue(key, out var named) && named is not CalculatedVar) (baseValue, valueProps) = (named.BaseValue, OnBoard(play, ValueAt(found.Command, 1)) is DynamicVar ? PropsOf(named) : props);
        else if (card.DynamicVars.TryGetValue(ValueKeys.CalculatedBlock, out var dynamicVar) && dynamicVar is CalculatedVar calc)
            (baseValue, valueProps) = (SafeDecimal(() => calc.Calculate(toAlly ? gainer : null)), dynamicVar is CalculatedBlockVar calculatedBlock && OnBoard(play, ValueAt(found.Command, 1)) is DynamicVar ? calculatedBlock.Props : props);
        else if (card.DynamicVars.TryGetValue(ValueKeys.Block, out var otherDynamicVar)) (baseValue, valueProps) = (otherDynamicVar.BaseValue, OnBoard(play, ValueAt(found.Command, 1)) is DynamicVar ? PropsOf(otherDynamicVar) : props);
        else return new GainBlockAction(gains, CardBlock(card, combat, me), SimProps.Move) { Fixed = true, To = to };
        return new GainBlockAction(gains, baseValue, SimReaders.Props(valueProps))
        {
            Captured = SimReaders.Block(combat, card, gainer, baseValue, valueProps), To = to, GrowsEachPlay = growth.Block,
            EnchantFirstPlayOnly = growth.EnchantFirstPlayOnly,
        };
    }

    /// <summary>
    /// The calculated value a step's amount is (its second argument) where the code stores it in a local before the play's first command and the step
    /// comes after another command (Sacrifice's decimal blockGain = CalculatedBlock.Calculate(cardPlay.Target), before CreatureCmd.Kill of Osty): its
    /// name, so it's kept where it's stored (KeepAmountAction, at the play's start: nothing of the play runs before it); null otherwise.
    /// </summary>
    private static string? KeptBeforeACommand(CommandStep command, StepPlay play)
    {
        if (command.Values.Count < 2 || command.Values[1] is not StoredValue { Offset: var storedAt } stored) return null;
        // The reader gives Calculate(target) of a calculated value as the value itself (blockGain = CalculatedBlock).
        if ((Unstored(stored) is QueryValue { Name: "Calculate", Of: var calculated } ? ValueKey(calculated) : ValueKey(stored)) is not { } key) return null;
        var commands = play.Program.Commands.ToList();
        return commands.TrueForAll(other => other.Offset > storedAt) && commands.Exists(other => other.Offset < command.Offset) ? key : null;
    }

    /// <summary>
    /// A block gain with no card (a potion's use: decision #313): its amount a block value given whole (its BaseValue and Props) or a number on the
    /// board with the props after it, through the game's block math with no card; unknown where it runs when the amount can't be read.
    /// </summary>
    private static SimAction BlockWithoutCard(CommandStep command, StepPlay play, int gains, int to, Creature gainer)
    {
        decimal amount;
        ValueProp props;
        if (OnBoard(play, ValueAt(command, 1)) is DynamicVar dynamicVar) (amount, props) = (dynamicVar.BaseValue, PropsOf(dynamicVar));
        else if (NumberOnBoard(play, ValueAt(command, 1)) is { } number && OnBoard(play, ValueAt(command, 2)) is ValueProp or decimal)
            (amount, props) = (number, OnBoard(play, ValueAt(command, 2)) is ValueProp given ? given : (ValueProp)(int)(decimal)OnBoard(play, ValueAt(command, 2))!);
        else return new NotModelledAction($"{play.Name}: block by an amount the simulator doesn't read");
        return new GainBlockAction(gains, amount, SimReaders.Props(props)) { To = to, Captured = SimReaders.Block(play.Combat, card: null, gainer, amount, props) };
    }

    /// <summary>The props a block gain's code gives it (its third argument: a constant, or a card value's Props); Move when it can't be read.</summary>
    private static ValueProp BlockPropsOf(CommandStep gain, CardModel card) => ValueAt(gain, 2) switch
    {
        ConstantValue { Value: var flags } => (ValueProp)(int)flags,
        QueryValue { Name: "Props", Of: QueryValue { Name: var key } } when card.DynamicVars.TryGetValue(key, out var named) && named is CalculatedBlockVar calculated => calculated.Props,
        _ => ValueProp.Move,
    };

    // ---------------------------------------------------------------- powers

    /// <summary>
    /// PowerCmd.Apply&lt;T&gt;: the power to whom its second argument names (you; the card's target, or the teammate it's aimed at; every
    /// enemy you can hit, given whole or as each of a loop over them; a random enemy, a roll, each of its loop's rounds), its amount its third
    /// argument on the board (the target's own amount of it as it lands: Molten Fist; your own: Cho Ki's Stretch kept for replays; what the
    /// play's attack dealt: Blight Strike), an unknown when it can't be read (decision #282: never a guess). Only
    /// powers the simulator reads (modelled ones, the ones it keeps as numbers, poison, Artifact, a debuff on enemies); Strength and a
    /// temporary Strength on enemies as Strength (a debuff's sign); Focus and a temporary Focus as Focus.
    /// </summary>
    private static List<SimAction> PowersFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        if (command.Command.GenericArguments is not [var powerName] || PowerType(play.Type, powerName) is not { } type)
            return new List<SimAction> { new NotModelledAction($"{play.Name} applies a power its translation can't name ({(command.Command.GenericArguments.Count > 0 ? command.Command.GenericArguments[0] : ValueAt(command, 1)?.ToString())})") };
        var whom = ValueAt(command, 1);
        var amount = ValueAt(command, 2) is { } given && ProgramEvaluator.Number(given, play.Aiming, play.Program) is { } read ? (int?)read : null;
        // Who applies it (its fourth argument): you, or the player it lands on applying it to themselves (Duplicator, Focus Potion thrown at a
        // teammate: the target its own applier); anyone else isn't followed.
        int? appliedBy = null;
        if (ValueAt(command, 3) is var applier && !IsYou(applier))
        {
            if (!(IsTarget(applier) && IsTarget(whom) && play.AimsAtPlayer))
                return new List<SimAction> { new NotModelledAction($"{play.Name} applies {powerName} by a creature its translation doesn't name ({applier})") };
            if (play.AllyId != Who.You) appliedBy = play.AllyId;
        }
        // Whom it lands on: (where, which creature) for each.
        var targets = new List<(ApplyPowerAction.Where To, int Creature)>();
        var times = 1;
        if (IsYou(whom)) targets.Add((ApplyPowerAction.Where.You, 0));
        else if (IsTarget(whom))
        {
            // A potion's target (no card play to aim at): the enemy, you or the teammate it's used on, by name.
            if (play.Card == null && play.Aimed != null && play.Ids.TryGetValue(play.Aimed, out var enemyId)) targets.Add((ApplyPowerAction.Where.Creature, enemyId));
            else if (play.Card == null && play.AllyId == Who.You) targets.Add((ApplyPowerAction.Where.You, 0));
            else if (!play.AimsAtPlayer) targets.Add((ApplyPowerAction.Where.Target, 0));
            else if (play.AllyId != Who.None) targets.Add((ApplyPowerAction.Where.Creature, play.AllyId));
        }
        else if (IsEveryEnemy(whom) || IsEach(whom) && found.Loops.Any(OverEnemies)) targets.Add((ApplyPowerAction.Where.AllEnemies, 0));
        else if (whom is QueryValue { Name: "NextItem", Arguments: [var rolled] } && rolled.Parts().Any(part => part is QueryValue { Name: "HittableEnemies" }))
        {
            targets.Add((ApplyPowerAction.Where.RandomEnemy, 0));
            times = RoundsOf(found, play);
        }
        // Every living player on your side (GetTeammatesOf: you and your teammates, given whole or as each of a loop over them: Yoga).
        else if (whom != null && (whom.Parts().Any(part => part is QueryValue { Name: "GetTeammatesOf" }) || IsEach(whom) && found.Loops.Any(OverPlayers)))
            foreach (var player in IsEach(whom) ? PlayersOf(found, play) : PlayersIn(whom, play))
                targets.Add(player == Who.You ? (ApplyPowerAction.Where.You, 0) : (ApplyPowerAction.Where.Creature, player));
        // On anyone else (a creature its code picks other than these): unknown where it runs, never left out, when the power is one the
        // simulator reads (one it doesn't changes nothing it predicts on anyone: PowerTo's rule).
        else if (Simulated(type.Name) || SimReaders.IsDebuffType(type) || type == typeof(StrengthPower) || TemporaryStatOf(type) != null || type == typeof(FocusPower))
            return new List<SimAction> { new NotModelledAction($"{play.Name} applies {powerName} to a creature its translation doesn't name ({whom})") };
        var actions = new List<SimAction>();
        var aimedAt = AimSetOn(command, play, type);
        // Each round of a counter loop around it applies it again (Brace: for (i = 0; i < X; i++)), each its own application to the hooks; a random
        // enemy's are rolled again each time by the action itself (Times), and a loop over creatures is whom it lands on.
        var applications = targets is [(ApplyPowerAction.Where.RandomEnemy, _)] ? Math.Min(1, times)
            : RoundsOf(found, play, loop => ProgramEvaluator.CounterBound(loop) == null);
        for (var application = 0; application < applications; application++)
            foreach (var (to, creature) in targets)
            {
                if (PowerTo(found, play, type, powerName, amount, to, creature, times) is not { } action) continue;
                if (action is ApplyPowerAction applied)
                    action = applied with { AimedAt = aimedAt ?? applied.AimedAt, Applier = appliedBy ?? applied.Applier };
                actions.Add(action);
            }
        return actions;
    }

    /// <summary>
    /// The player the power a PowerCmd.Apply gave is aimed at, as the code sets its aim on it after (decision #322: Imitation Learning's
    /// imitationLearningPower.PlayerTarget = cardPlay.Target.Player): a store on that command's result (ProgramReader.ResultPrefix) to the power's
    /// Target or a Player its class keeps, of the play's owner or its target's player. Null when the code aims it at no one, or at someone else.
    /// </summary>
    private static AimedPlayer? AimSetOn(CommandStep command, StepPlay play, Type power)
    {
        foreach (var store in play.Program.All().OfType<StoreStep>())
        {
            if (store.Of is not { } result || result.Offset != command.Offset || !store.Field.StartsWith(ProgramReader.ResultPrefix, StringComparison.Ordinal)) continue;
            var property = store.Field[ProgramReader.ResultPrefix.Length..];
            if (property != "Target" && power.GetProperty(property)?.PropertyType != typeof(Player)) continue;
            var aimed = Unstored(store.Value);
            if (IsYou(aimed) || aimed is QueryValue { Name: "Owner", Of: NamedValue { Name: "this" } }) return AimedPlayer.PlayOwner;
            if (IsTarget(aimed) || aimed is QueryValue { Name: "Player", IsProperty: true, Of: { } targeted } && IsTarget(Unstored(targeted))) return AimedPlayer.PlayTarget;
        }
        return null;
    }

    /// <summary>
    /// PowerCmd.ModifyAmount of the holder's copy of a power aimed at a player (decision #322), found as the code finds it (the same reading as its test:
    /// ConditionReader.AimedCopyOf), by its offset (Imitation Learning's card value, Frantic Escape's 1), applied by the play's owner or by the holder.
    /// Any other instance (a power its code finds another way), an amount or an applier the translation can't read: unknown where it runs.
    /// </summary>
    private static SimAction AimedModifyFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        var notFollowed = new NotModelledAction($"{play.Name}: PowerCmd.ModifyAmount of a power its translation can't find ({ValueAt(command, 1)})");
        if (ValueAt(command, 1) is not { } instance || ConditionReader.AimedCopyOf(instance) is not { } copy) return notFollowed;
        if (ValueAt(command, 2) is not { } offset || ProgramEvaluator.Number(offset, play.Aiming, play.Program) is not { } amount)
            return new NotModelledAction($"{PowerAmountUnread} ({copy.Power.Name}: {ValueAt(command, 2)})");
        var applier = ValueAt(command, 3);
        var byHolder = copy.Holder == AimHolder.FirstEnemyWithPower && applier != null && ConditionReader.FirstEnemyWith(applier) == copy.HolderPower?.Name;
        if (!byHolder && !IsYou(applier)) return new NotModelledAction($"{play.Name}: PowerCmd.ModifyAmount by an applier its translation can't name ({applier})");
        return new ModifyAimedPowerAction(copy.Power, copy.Holder, copy.Aim, (int)amount) { HolderPower = copy.HolderPower, AppliedByHolder = byHolder };
    }

    /// <summary>
    /// The step's power to one creature (PowersFrom): a temporary stat power on anyone as its stat (decision #620), Strength on enemies as Strength (a
    /// debuff's sign: issue #371, one Artifact charge takes all of it), any other power the simulator reads (Focus among them: decision #631) (modelled ones,
    /// the ones it keeps as numbers, poison, Artifact, a debuff on enemies). Null for one it doesn't read.
    /// </summary>
    private static SimAction? PowerTo(CardEffects.Found found, StepPlay play, Type type, string powerName, int? read, ApplyPowerAction.Where to, int creature, int times)
    {
        var command = found.Command;
        var unread = new NotModelledAction($"{PowerAmountUnread} ({powerName}: {ValueAt(command, 2)})");
        var amount = read ?? 0;
        var simPowerName = type.Name;
        var toEnemies = to is ApplyPowerAction.Where.Target or ApplyPowerAction.Where.AllEnemies or ApplyPowerAction.Where.RandomEnemy || to == ApplyPowerAction.Where.Creature && Who.IsEnemy(creature);
        // A temporary stat power, on anyone (decisions #496, #560, #620: Strength, Dexterity, Focus, Thorns, read from its BeforeApplied): the stat its
        // BeforeApplied gives (PowerCmd.Apply of Sign × its amount, by its applier), the power itself kept by what landed, so its own AfterSideTurnEnd
        // (decision #400) takes the stat back.
        if (TemporaryStatOf(type) is { } temporaryStat)
        {
            if (read == null) return unread;
            var sign = SimReaders.IsDebuffType(type) ? -1 : 1;
            return new ApplyPowerAction(temporaryStat, sign * amount)
            {
                To = to, Creature = creature, Debuff = sign * amount < 0, Temporary = new PowerId(type.Name),
            };
        }
        if (toEnemies && type == typeof(StrengthPower))
        {
            if (read == null) return unread;
            return new ApplyPowerAction(PowerId.Strength, amount) { To = to, Creature = creature, Debuff = amount < 0 };
        }
        var simulated = Simulated(simPowerName);
        var debuff = SimReaders.IsDebuffType(type);
        if (debuff ? !toEnemies && !simulated : !simulated) return null;
        if (simPowerName == nameof(StretchPower) && to == ApplyPowerAction.Where.You && CardEffects.KeepsStretchForReplays(play.Type))
            return new ApplyPowerAction(new PowerId(simPowerName), Amount: 0) { To = to, CopiesOwn = true };
        var amountOf = command.Values.Count > 2 ? ConditionReader.TargetPowerAmountOf(command.Values[2]) : null;
        var fromAttack = AttackDealtTo(command, play, to);
        // The block a gain of the play came to (Dodge and Roll), your block as it lands (Prolong), or a block worked out through the block pipeline
        // (Glitterstream): decision #567.
        var fromBlockGained = IsBlockGainedResult(ValueAt(command, 2));
        var fromOwnBlock = IsOwnBlock(ValueAt(command, 2));
        var blockOf = OwnBlockModifiedOf(ValueAt(command, 2)) is { } blockKey && play.Card is { } card && card.DynamicVars.TryGetValue(blockKey, out var blockVar)
            ? new SimBlockAmount(blockVar.BaseValue, SimReaders.Props(PropsOf(blockVar)), SimReaders.Block(play.Combat, card, play.Me.Creature, blockVar.BaseValue, PropsOf(blockVar)))
            : null;
        if (read == null && amountOf == null && !fromAttack && !fromBlockGained && !fromOwnBlock && blockOf == null) return unread;
        // An amount counted off what its target holds of a power as it lands, so a replay counts the first play's (No Escape, decision #939).
        SimMultiplier? multiplied = null;
        if (to == ApplyPowerAction.Where.Target && ValueKey(ValueAt(command, 2)) is { } counted && play.Card is { } counting && counting.DynamicVars.TryGetValue(counted, out var countedVar)
            && countedVar is CalculatedVar calculated && CardEffects.KeptCountEvery(play.Type, counted) is ({ Count.Counted: SimCounted.TargetPower } count, var every)
            && (int)Sts2State.Var(counting, every) is > 0 and var each && HistoryLedger.ExtraOf(calculated) is { } extra)
            (amount, multiplied) = ((int)Sts2State.Var(counting, ValueKeys.CalculationBase), count with { Per = count.Per * extra, Every = each });
        return new ApplyPowerAction(new PowerId(simPowerName), amount)
        {
            Multiplied = multiplied,
            // Its class's type whoever it lands on (decision #495): a debuff on you is told to PowerCmd's listeners as one.
            To = to, Creature = creature, Times = times, Debuff = debuff, FromAttackDealt = fromAttack, FromBlockGained = fromBlockGained, FromOwnBlock = fromOwnBlock, BlockOf = blockOf,
            CopiesTarget = toEnemies && amountOf == powerName,
            TargetsAmountOf = amountOf != null && !(toEnemies && amountOf == powerName) ? PowerId.Of(amountOf) : null,
        };
    }
    /// <summary>
    /// A spread of the play's target's debuffs onto the other enemies, as the card's code makes it (Misery, decision #293): a loop over the
    /// enemies you can hit (<paramref name="Over"/>) around a loop over a collection taken from the target's powers whose amount is a debuff
    /// (TypeForCurrentAmount == Debuff) at <paramref name="TakenAt"/>, whose every command applies one of them (PowerCmd.Apply of a clone, not
    /// generic, or PowerCmd.ModifyAmount of the one already there).
    /// </summary>
    internal sealed record DebuffSpread(LoopStep Over, int TakenAt);

    /// <summary>The program's spread of its target's debuffs (<see cref="DebuffSpread"/>), or null.</summary>
    internal static DebuffSpread? DebuffSpreadOf(ModelProgram program)
    {
        foreach (var over in program.All().OfType<LoopStep>())
        {
            if (!IsEveryEnemy(over.Items)) continue;
            foreach (var each in over.Body.OfType<LoopStep>())
            {
                if (each.Items is not { } items || !TakesTargetDebuffs(items)) continue;
                var commands = new ModelProgram("", each.Body).Commands.ToList();
                if (commands.Count == 0 || !commands.All(command => IsCloneApplied(command) || command.Command is { DeclaringType: "PowerCmd", Name: "ModifyAmount" })
                    || !commands.Any(IsCloneApplied)) continue;
                return new DebuffSpread(over, items is StoredValue stored ? stored.Offset : int.MaxValue);
            }
        }
        return null;
    }

    /// <summary>The collection is taken from the target's powers, those whose amount is a debuff (Where(cardPlay.Target.Powers, p => p.TypeForCurrentAmount == Debuff)).</summary>
    private static bool TakesTargetDebuffs(ProgramValue items) =>
        items.Parts().Any(part => part is QueryValue { Name: "Powers" } powers && IsTarget(powers.Of))
        && items.Parts().Any(part => part is CompareValue { Operator: Comparison.Equal, Left: QueryValue { Name: "TypeForCurrentAmount" }, Right: ConstantValue { Value: var type } }
                                     && type == (long)MegaCrit.Sts2.Core.Entities.Powers.PowerType.Debuff);

    /// <summary>PowerCmd.Apply, not generic, of a clone of the loop's item (each.Key.ClonePreservingMutability()), its amount the item's.</summary>
    private static bool IsCloneApplied(CommandStep command) =>
        command.Command is { DeclaringType: "PowerCmd", Name: "Apply", GenericArguments.Count: 0 }
        && ValueAt(command, 1) is { } power && power.Parts().Any(part => part is QueryValue { Name: "ClonePreservingMutability" }) && IsEach(power);

    /// <summary>
    /// The spread's actions: the kept debuffs onto every other enemy you can hit (SpreadKeptDebuffsAction), and an unknown for a debuff on the
    /// target the simulator can't spread as the game does: one instanced (its stacking finds no one already there), or one another applied (the
    /// spread's applier is the debuff's own). A temporary one (ITemporaryPower) is kept and spread by the engine as the game's code does (SimEngine.
    /// KeepTargetDebuffs: its amount added to its stat's, decision #672), wherever the play runs, and held to the same two tests here.
    /// </summary>
    private static List<SimAction> SpreadFrom(StepPlay play)
    {
        var actions = new List<SimAction>();
        foreach (var power in play.Aimed?.Powers ?? Enumerable.Empty<PowerModel>())
        {
            if (power.TypeForCurrentAmount != MegaCrit.Sts2.Core.Entities.Powers.PowerType.Debuff) continue;
            var why = power.InstanceType != MegaCrit.Sts2.Core.Entities.Powers.PowerInstanceType.None ? "an instanced debuff"
                : play.Owner != Who.You || !ReferenceEquals(power.Applier, play.Me.Creature) ? "a debuff another applied, spread as theirs"
                : null;
            if (why == null) continue;
            actions.Add(new NotModelledAction($"{play.Name} spreads {why} ({power.GetType().Name})"));
            break;
        }
        actions.Add(new SpreadKeptDebuffsAction());
        return actions;
    }

    /// <summary>The power type a step names, among the ones the card's code applies, or the game's class of that name.</summary>
    private static Type? PowerType(Type cardType, string name) =>
        Diagnostics.CardCoverage.PowersApplied(cardType).FirstOrDefault(type => type.Name == name)
        ?? PowerType(name);

    /// <summary>
    /// The simulator runs the power a card applies (decisions #284, #312): a model of it (hand-written, or read from its code now), a class read from
    /// its code at the reviewed builds (ReadModels.ReadWholeAtReview: Poison) that a game update left unread, whose application makes the
    /// simulation unknown (SimEngine.ApplyPower) rather than being dropped, or a class another class's code checks for by type
    /// (ReadModels.CheckedByOtherCode, decision #312: Cruelty, which Vulnerable's damage reads), kept as a power with no behaviour of its own where
    /// nothing models it, so that code finds it. Stampede and Simpleton, kept by name until decision #756 read them, are read models.
    /// </summary>
    internal static bool Simulated(string simPowerName) =>
        SimModels.Has(simPowerName) || ReadModels.ReadWholeAtReview.Contains(simPowerName) || ReadModels.CheckedByOtherCode.Contains(simPowerName);

    /// <summary>What an unknown power amount says: the step's amount isn't one the adapter reads (the card scan and PowerAmountTests hold every card to none).</summary>
    internal const string PowerAmountUnread = "a power's amount its code gives that isn't read";

    /// <summary>
    /// The card's power applications whose amount the adapter wouldn't read (decision #282), for the card scan: a power the simulator acts on
    /// (PowerTo), its amount none of a target's amount of a power, what the play's attack dealt, your own Stretch kept for replays, or a value
    /// whose every part the board reads (no part the reader couldn't follow, no other command's result, a card value only by a key the card has:
    /// DynamicVars.Doom's "DoomPower"). What a board gives each part is held by PowerAmountTests on a fight. Each as "Power: amount".
    /// </summary>
    internal static IEnumerable<string> PowerAmountsUnread(CardModel card) =>
        PowerAmountsUnread(CardPrograms.Of(card.GetType()), card.DynamicVars.ContainsKey);

    /// <summary>
    /// The same for a card's program on either branch (main's read from its assembly in the tests), its values' keys tested by
    /// <paramref name="hasKey"/>; a power the running game has no class of counts as one the simulator acts on.
    /// </summary>
    internal static IEnumerable<string> PowerAmountsUnread(ModelProgram program, Func<string, bool> hasKey)
    {
        foreach (var command in program.Commands)
        {
            if (command.Command is not { DeclaringType: "PowerCmd", Name: "Apply", GenericArguments: [var powerName] }) continue;
            var type = GameClasses.Named(typeof(PowerModel).Assembly, powerName).FirstOrDefault(each => typeof(PowerModel).IsAssignableFrom(each));
            var simPowerName = type == null ? powerName : type.Name;
            var actedOn = type == null || type == typeof(StrengthPower) || TemporaryStatOf(type) != null || type == typeof(FocusPower) || SimReaders.IsDebuffType(type)
                          || Simulated(simPowerName);
            if (!actedOn || simPowerName == nameof(StretchPower) && CardEffects.KeepsStretchForReplays(program)) continue;
            var amount = ValueAt(command, 2);
            if (amount != null && (ConditionReader.TargetPowerAmountOf(amount) != null
                                   || CardEffects.ReadsAttackResults(amount) && (amount.Parts().Any(part => part is QueryValue { Name: "OverkillDamage" }) || IsTarget(ValueAt(command, 1)))
                                   || IsBlockGainedResult(amount) || OwnBlockModifiedOf(amount) is { } blockKey && hasKey(blockKey)
                                   || amount.Parts().All(part => part is not (UnknownValue or ResultValue) && (part is not CardValue { Key: var key } || hasKey(key))))) continue;
            yield return $"{powerName}: {amount?.ToString() ?? "none"}";
        }
    }

    /// <summary>
    /// An amount that is what a CreatureCmd.GainBlock of the play gave back (Dodge and Roll's BlockNextTurnPower): that gain keeps it as it runs
    /// (GainBlockAction.KeepsAmount, ResultRead), the application reads it (ApplyPowerAction.FromBlockGained).
    /// </summary>
    private static bool IsBlockGainedResult(ProgramValue? amount) => amount != null && Unstored(amount) is ResultValue { Command: "CreatureCmd.GainBlock" };

    /// <summary>Your creature's block, as the amount reads it when it runs (Prolong's BlockNextTurnPower: its creature's Block).</summary>
    private static bool IsOwnBlock(ProgramValue? amount) => amount != null && Unstored(amount) is QueryValue { Name: "Block", IsProperty: true, Of: { } receiver } && IsYou(Unstored(receiver));

    /// <summary>
    /// Hook.ModifyBlock of one of the card's own values, on you, with the card as its source (Glitterstream's next turn's block: its
    /// BlockNextTurn's BaseValue and Props): that value's key; null for any other.
    /// </summary>
    internal static string? OwnBlockModifiedOf(ProgramValue? amount) =>
        amount != null && Unstored(amount) is QueryValue { Type: "Hook", Name: "ModifyBlock", Arguments: [_, var gainer, QueryValue { Name: "BaseValue", Of: var baseOf }, QueryValue { Name: "Props", Of: var propsOf }, NamedValue { Name: "this" }, ..] }
        && IsYou(gainer) && ProgramReader.OwnVarName(baseOf) is { } key && ProgramReader.OwnVarName(propsOf) == key
            ? key.Trim('"') : null;

    /// <summary>
    /// The step's amount is what the play's attack dealt (Blight Strike: the sum of its results' TotalDamage; with their OverkillDamage too, any
    /// target): AttackAction's own count, block and overkill included, which is TotalDamage alone when the power goes to the target of a
    /// single-target attack, since a target the hit killed takes no power (PowerCmd.Apply: CanReceivePowers) and one alive has no overkill.
    /// </summary>
    private static bool AttackDealtTo(CommandStep command, StepPlay play, ApplyPowerAction.Where to)
    {
        if (ValueAt(command, 2) is not { } amount || !CardEffects.ReadsAttackResults(amount)) return false;
        if (amount.Parts().Any(part => part is QueryValue { Name: "OverkillDamage" })) return true;
        var attack = play.Program.Commands.TakeWhile(step => !ReferenceEquals(step, command)).LastOrDefault(step => step.Command is { DeclaringType: "DamageCmd", Name: "Attack" });
        return to == ApplyPowerAction.Where.Target && attack != null && ModeOf(attack, play.TargetType) == SimPlay.Target.Single;
    }

    // ---------------------------------------------------------------- draws, energy, stars

    /// <summary>
    /// A draw (CardPileCmd.Draw, CardCmd.DiscardAndDraw's draws): for you, its count its own argument (what a take of the play took, or your
    /// hand's room, read as it runs), times its loops' rounds; for the teammate it's aimed at or each player its loop goes over, their draws
    /// (from their piles' counts as the simulation stands: decision #730), yours as for you.
    /// </summary>
    private static List<SimAction> DrawsFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        var actions = new List<SimAction>();
        var forEach = command.Values.Any(IsEach) && found.Loops.Any(OverPlayers);
        var players = forEach ? PlayersOf(found, play) : null;
        var yours = CardEffects.DrawsForYou(play.Type).FirstOrDefault(draw => ReferenceEquals(draw.Command, command))
            // A draw for the play's target's player when that's you (a potion you drink: Swift Potion's target.Player): yours.
            ?? (play.AllyId == Who.You && IsTarget(ValueAt(command, 2)) ? new CardEffects.DrawForYou(command, found.Condition, found.Loops.Where(loop => !OverPlayers(loop)).ToList()) : null);
        if (yours != null && (players == null || players.Contains(Who.You))) actions.AddRange(YourDraws(yours, play));
        var cards = Number(play, ValueAt(command, 1), Sts2State.Var(play.Model, ValueKeys.Cards));
        foreach (var (other, who) in OthersOf(play))
        {
            if (other.Creature is not { IsAlive: true } mate) continue;
            if (players != null ? !players.Contains(who) : yours != null || mate != play.Ally) continue;
            // Their draws (decision #730): the simulator bounds them by their hand's room and their piles' counts as it runs (SimEngine.DrawCounted), so a
            // replay's second play finds what the first drew, and their draw pile running out shuffles their discard pile in between draws.
            if (cards > 0) actions.Add(new CardEventAction(CardEvent.Drawn, cards) { Player = who, Indirect = true });
        }
        return actions;
    }

    /// <summary>
    /// The draws of a CardCmd.DiscardAndDraw count the cards it discards (its count the Count of its own cards argument: Gambler's Brew's
    /// DiscardAndDraw(list, list.Count)): what its take took, read as it runs.
    /// </summary>
    private static bool CountsItsOwnCards(CardEffects.DrawForYou draw) =>
        draw.Command.Command.Name == "DiscardAndDraw" && ValueAt(draw.Command, 1) is { } discarded
        && Unstored(draw.Count) is QueryValue { Name: "Count" } count && (count.Of ?? (count.Arguments.Count > 0 ? count.Arguments[0] : null)) is { } counted && Unstored(counted).ToString() == discarded.ToString();

    /// <summary>One draw of yours: a count of the cards the play took (Calculated Gamble) or of your hand's room (Scrawl) read as it runs; else its own count.</summary>
    private static IEnumerable<SimAction> YourDraws(CardEffects.DrawForYou draw, StepPlay play)
    {
        var takes = CardEffects.ExhaustsOfOthers(play.Type).Concat(CardEffects.Discards(play.Type)).ToList();
        // Or the cards it discards itself (CardCmd.DiscardAndDraw(cards, cards.Count): Gambler's Brew's pick).
        if (takes.Any(take => CardEffects.CountsTaken(draw.Count, take)) || CountsItsOwnCards(draw))
        {
            yield return new CardEventAction(CardEvent.Drawn, Count: 0) { Indirect = true, JoinsHand = true, CountFrom = SimCount.CardsTaken };
            yield break;
        }
        if (CardEffects.ReadsHandRoom(draw.Count))
        {
            yield return new CardEventAction(CardEvent.Drawn, int.MaxValue) { Indirect = true, JoinsHand = true, CountFrom = SimCount.HandRoom };
            yield break;
        }
        var drawn = BoardCounts.DrawCount(play.Model, draw);
        if (drawn > 0) yield return new CardEventAction(CardEvent.Drawn, drawn) { Indirect = true, JoinsHand = true };
    }

    /// <summary>
    /// PlayerCmd.GainEnergy: its amount its first argument (your own energy: GainEnergyAsHeldAction, as much as you have once its cost is
    /// spent), to the player its second names: you, the teammate it's aimed at (none with none to aim at), or each player its loop goes over.
    /// </summary>
    private static List<SimAction> EnergyFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        var amountValue = ValueAt(command, 0);
        if (amountValue is QueryValue { Name: "Energy", Of: QueryValue { Name: "PlayerCombatState" } }) return new List<SimAction> { new GainEnergyAsHeldAction() };
        var amount = Number(play, amountValue, Sts2State.Var(play.Model, ValueKeys.Energy)) * RoundsOf(found, play, OverPlayers);
        if (amount <= 0) return new List<SimAction>();
        var whom = ValueAt(command, 1);
        CardEventAction Gain(int to) => new(CardEvent.EnergyGained, amount) { Player = to };
        if (IsOwnerPlayer(whom)) return new List<SimAction> { Gain(play.Owner) };
        if (IsTarget(whom)) return Who.IsPlayer(play.AllyId) ? new List<SimAction> { Gain(play.AllyId) } : new List<SimAction>();
        if (!IsEach(whom) || !found.Loops.Any(OverPlayers)) return new List<SimAction> { new NotModelledAction($"{play.Name} gives energy to a player its translation doesn't name ({whom})") };
        return PlayersOf(found, play).Select(player => (SimAction)Gain(player == Who.You ? play.Owner : player)).ToList();
    }

    // ---------------------------------------------------------------- Osty and heals

    /// <summary>
    /// OstyCmd.Summon(choiceContext, summoner, amount, source): its amount (the card value its third argument names) for the player its second
    /// argument names: you (base.Owner), or each player of your side its loop goes over (Legion of Bone: each). Its loops' other rounds repeat it.
    /// </summary>
    private static List<SimAction> SummonsFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        var amount = Number(play, ValueAt(command, 2), Sts2State.Var(play.Model, ValueKeys.Summon));
        var summoner = ValueAt(command, 1);
        var overPlayers = IsEach(summoner) ? found.Loops.LastOrDefault(loop => OverPlayers(loop) || OverPlayerCreatures(loop)) : null;
        var rounds = RoundsOf(found, play, loop => ReferenceEquals(loop, overPlayers));
        var actions = new List<SimAction>();
        if (IsOwnerPlayer(summoner))
            for (var round = 0; round < rounds; round++) actions.Add(new SummonAction(amount));
        // The player it's aimed at (a potion used on you or thrown at a teammate: Bone Brew's target.Player); none with no player to aim at.
        else if (IsTarget(summoner))
        {
            if (Who.IsPlayer(play.AllyId))
                for (var round = 0; round < rounds; round++) actions.Add(new SummonAction(amount) { Player = play.AllyId });
        }
        else if (overPlayers != null)
            foreach (var player in PlayersIn(overPlayers.Items, play))
                for (var round = 0; round < rounds; round++) actions.Add(new SummonAction(amount) { Player = player == Who.You ? play.Owner : player });
        else actions.Add(new NotModelledAction($"{play.Name} summons for a player its translation doesn't name ({summoner})"));
        return actions;
    }

    /// <summary>The loop goes over the fight's players (CombatState.PlayerCreatures, its own filter applied: Legion of Bone's living ones).</summary>
    private static bool OverPlayerCreatures(LoopStep loop) => loop.Items?.Parts().Any(part => part is QueryValue { Name: "PlayerCreatures" }) == true;

    /// <summary>
    /// CreatureCmd.Heal(creature, amount): its amount on you (base.Owner.Creature: Not Yet), your Osty (base.Owner.Osty: Spur), or the player it's
    /// aimed at (a potion used on you or thrown at a teammate: Blood Potion's share of their max HP).
    /// </summary>
    private static List<SimAction> HealsFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        var amount = Number(play, ValueAt(command, 1), Sts2State.Var(play.Model, ValueKeys.Heal));
        if (IsYou(ValueAt(command, 0))) return new List<SimAction> { new HealAction(amount) };
        if (Argument(command, 0) == "Owner.Osty") return new List<SimAction> { new HealAction(amount) { Osty = true } };
        if (IsTarget(ValueAt(command, 0)) && play.AimsAtPlayer)
            return Who.IsPlayer(play.AllyId) ? new List<SimAction> { new HealAction(amount) { Player = play.AllyId == Who.You ? null : play.AllyId } } : new List<SimAction>();
        return new List<SimAction> { new NotModelledAction($"{play.Name} heals a creature its translation doesn't name ({ValueAt(command, 0)})") };
    }

    /// <summary>
    /// CreatureCmd.GainMaxHp(creature, amount): its amount (its second argument on the board) on you (Feed), or the player it's aimed at (Fruit Juice
    /// used on you or thrown at a teammate); anyone else's max HP isn't kept (unknown where it runs).
    /// </summary>
    private static List<SimAction> MaxHpFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        var amount = Number(play, ValueAt(command, 1), Sts2State.Var(play.Model, ValueKeys.MaxHp));
        if (IsYou(ValueAt(command, 0))) return new List<SimAction> { new GainMaxHpAction(amount) };
        if (IsTarget(ValueAt(command, 0)) && play.AimsAtPlayer)
            return Who.IsPlayer(play.AllyId) ? new List<SimAction> { new GainMaxHpAction(amount) { Player = play.AllyId == Who.You ? null : play.AllyId } } : new List<SimAction>();
        return new List<SimAction> { new NotModelledAction($"{play.Name} raises the max HP of a creature its translation doesn't name ({ValueAt(command, 0)})") };
    }

    /// <summary>
    /// CreatureCmd.LoseMaxHp(choiceContext, creature, amount, cardSource) of you from a card's play (Brightest Flame, decision #341): its amount (its third
    /// argument on the board) off your max HP, as decision #327's engine runs it, the HP above the new max lost as the card's damage (its cardSource the card).
    /// Anyone else's, or one with no card as its source (a potion's), is unknown where it runs.
    /// </summary>
    private static List<SimAction> MaxHpLossFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        if (!IsYou(ValueAt(command, 1)) || play.Card == null || ValueAt(command, 3) is not NamedValue { Name: "this" })
            return new List<SimAction> { new NotModelledAction($"{play.Name} takes max HP from a creature, or with a source, its translation doesn't name ({ValueAt(command, 1)})") };
        return new List<SimAction> { new LoseMaxHpAction(Number(play, ValueAt(command, 2), Sts2State.Var(play.Model, ValueKeys.MaxHp))) };
    }

    // ---------------------------------------------------------------- orbs

    /// <summary>
    /// OrbCmd: a channel of its orb (its class, or a random one) into the orbs of the player it names (yours, or the teammate it's aimed at:
    /// Ignition), its loops' rounds; an evoke of your front orb, kept when its dequeue argument is false, its loops' rounds (Quadcast's and
    /// Multicast's last round dequeues); in a loop over your orbs, every orb that many times (Shatter: twice); slots added or removed. An
    /// evoke's test of your orbs is what it does with none (OrbCmd.EvokeNext evokes nothing), so it isn't asked.
    /// </summary>
    private static (List<SimAction> Actions, ProgramCondition? Guard) OrbsFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        var none = (new List<SimAction>(), (ProgramCondition?)null);
        switch (command.Command.Name)
        {
            case "Channel":
            {
                if (CardEffects.OrbOf(command) is not { } kind) return (new List<SimAction> { new NotModelledAction($"{play.Name} channels an orb its translation can't name") }, null);
                var to = command.Arguments.Contains("cardPlay.Target.Player") ? play.AllyId : play.Owner;
                if (to == Who.None) return none;
                var times = RoundsOf(found, play);
                // A loop whose bound is a calculated value on the fight's log (Voltaic's Lightning channeled this fight) follows the ledger.
                var logged = found.Loops.Select(LoopBoundKey).OfType<string>().Select(key => (play.Card is { } card ? HistoryLedger.LoggedOf(card, key, play.Combat) : null)).FirstOrDefault(amount => amount != null);
                return times > 0 || logged != null ? (new List<SimAction> { new OrbAction(OrbAction.Op.Channel) { Orb = kind, Times = times, To = to, TimesLogged = logged } }, null) : none;
            }
            case "EvokeNext":
            {
                var guard = WithoutOrbTests(found.Condition);
                if (found.Loops.FirstOrDefault(loop => loop.While?.Literals.Any(literal => literal.Test.Parts().Any(part => part is QueryValue { Name: "Orbs" })) == true) is { } overOrbs)
                {
                    var perOrb = new ModelProgram("", overOrbs.Body).Commands.Count(other => other.Command is { DeclaringType: "OrbCmd", Name: "EvokeNext" });
                    // The loop's evokes are one action: every orb, that many times.
                    foreach (var other in new ModelProgram("", overOrbs.Body).Commands.Where(other => !ReferenceEquals(other, command))) play.Consumed.Add(other);
                    return (new List<SimAction> { perOrb == 2 ? new OrbAction(OrbAction.Op.EvokeAllTwice) : new NotModelledAction($"every orb evoked {perOrb} times") }, guard);
                }
                var keeps = ValueAt(command, 2) is ConstantValue { Value: 0 };
                var rounds = RoundsOf(found, play);
                return rounds > 0 ? (new List<SimAction> { new OrbAction(OrbAction.Op.EvokeFront) { Times = rounds, Keeps = keeps } }, guard) : none;
            }
            case "AddSlots" or "RemoveSlots":
            {
                // Slots for the player it's aimed at (Potion of Capacity's target.Player), or the play's owner.
                var slotsOf = IsTarget(ValueAt(command, 0)) ? play.AllyId : play.Owner;
                if (!Who.IsPlayer(slotsOf)) return none;
                var slots = (command.Command.Name == "RemoveSlots" ? -1 : 1) * Number(play, ValueAt(command, 1), fallback: 1) * RoundsOf(found, play);
                return slots != 0 ? (new List<SimAction> { new OrbAction(OrbAction.Op.Slots) { Slots = slots, To = slotsOf } }, null) : none;
            }
        }
        return none;
    }

    // ---------------------------------------------------------------- cards taken, moved, shuffled, auto-played

    /// <summary>The take actions of the step (TakesOf), under the take's own tests of the play (its tests of the card it takes are its filter).</summary>
    private static (List<SimAction> Actions, ProgramCondition? Guard) TakesFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        var actions = play.Takes.TryGetValue(command, out var taken) ? new List<SimAction>(taken) : new List<SimAction>();
        var take = CardEffects.ExhaustsOfOthers(play.Type).Concat(CardEffects.Discards(play.Type)).Concat(CardEffects.Transforms(play.Type))
            .FirstOrDefault(candidate => ReferenceEquals(candidate.Command, command));
        // The cards it discards that aren't in your hand: the ones it looked at on top of your draw pile, on the board, where no pick among them is the look's
        // (a pick among them, Ki Chant's, discards them as its LookAtTopAction: decision #703).
        if (take is { Way: CardEffects.TakeWay.LookedAt } && command.Command.Name == "Discard" && !CardEffects.TakesIntoHandOf(play.Type).Any(intoHand => intoHand.LooksAmong != null)
            && BoardCounts.DiscardedOutsideHand(play.Model) is > 0 and var looked)
            actions.Add(new CardEventAction(CardEvent.Discarded, looked) { Indirect = true });
        // Transformed outside your hand (Charge, Seance: your draw pile): a created card each, in place; none certain when you choose how many.
        if (take is { PickPile: not (null or PileType.Hand) } && command.Command.Name.StartsWith("Transform", StringComparison.Ordinal) && !take.ChoosesHowMany
            && BoardCounts.TransformsOutsideHand(play.Model) is > 0 and var transformed)
            actions.Add(new CardEventAction(CardEvent.Generated, transformed) { Indirect = true, Card = MadeSimCard(MadeCards.TransformedInto(command, play.Program)) });
        // A Sly card it discards without a choice (the whole hand: CardCmd.Discard's AutoPlay) plays itself, as your hand's cards by profile have it
        // (decision #579: TakeFromHandAction.SlyInHand); unknown where they aren't read. One you pick plays itself in its way of picking (decision #441:
        // SimEngine.SlyPlays).
        if (take is { Way: CardEffects.TakeWay.Each } && command.Command.Name is "Discard" or "DiscardAndDraw" && BoardCounts.DiscardsSlyWithoutPick(play.Model))
        {
            var at = actions.FindIndex(WholeHandDiscard);
            if (at >= 0) actions[at] = (TakeFromHandAction)actions[at] with { SlyInHand = true };
            else actions.Add(new NotModelledAction(SimEngine.SlyUnfollowed));
        }
        return (actions, take?.PlayTest ?? found.Condition);
    }

    /// <summary>A discard of your whole hand whose cards are read (TakeFromHandAction.PickedFrom), which plays the Sly cards it takes (decision #579).</summary>
    private static bool WholeHandDiscard(SimAction action) =>
        action is TakeFromHandAction { Way: HandTakeWay.Each, Event: CardEvent.Discarded, Filter: null, Leaves: true, PickedFrom: not null };

    /// <summary>
    /// The take actions of every take of the play (decision #189: each a TakeFromHandAction the simulator decides as it runs), by command,
    /// in TakeFiltersOf's order (their filters' names): the exhausts of other cards (a pick, a roll, each card of a collection; a pick from
    /// your draw pile: Cleanse), the discards from your hand (a pick shared with an exhaust by a test on the card: The Hermit), the transforms
    /// in your hand. A take whose own test of the play fails on the board (True Grit's pick when it isn't upgraded) isn't one. A filtered take
    /// carries how many of its cards your hand holds now, and your hand's cards by profile where the board's piles are read (decision #448: each
    /// profile's test of the filter its TakenBy); one over every pile (Flak Cannon's statuses) takes its hand's share out first, with no event,
    /// then counts every pile's. A loop's other commands run after each card (Second Wind's block). The exhausts' first is after the pick of what acts
    /// when exhausted (ExhaustFromHandAction: Drum of Battle).
    /// </summary>
    private static Dictionary<CommandStep, List<SimAction>> TakesOf(AbstractModel model, StepPlay play)
    {
        var type = model.GetType();
        var program = play.Program;
        var board = play.Board;
        var result = new Dictionary<CommandStep, List<SimAction>>(ReferenceEqualityComparer.Instance);
        int Count(ProgramValue? value) => value != null && ProgramEvaluator.Number(value, board, program) is { } read ? Math.Max(0, (int)read) : 1;
        var exhausts = CardEffects.ExhaustsOfOthers(type);
        foreach (var (take, key, cardEvent, eventIfNot, leaves) in BoardCounts.TakesInOrder(model))
        {
            var actions = result.TryGetValue(take.Command, out var already) ? already : result[take.Command] = new List<SimAction>();
            // A transform's made card, when its code names it: the created-card event's card.
            var made = cardEvent == CardEvent.Generated ? MadeSimCard(MadeCards.TransformedInto(take.Command, program)) : null;
            if (eventIfNot != null && CardEffects.Discards(type).FirstOrDefault(discard => ReferenceEquals(discard.Pick, take.Pick)) is { } shared) play.Consumed.Add(shared.Command);
            switch (take.Way)
            {
                case CardEffects.TakeWay.Picked when take.PickPile is PileType.Draw:
                    if (cardEvent == CardEvent.Exhausted)
                        actions.Add(new TakeFromHandAction(HandTakeWay.Pick) { Event = cardEvent, FromDrawPile = true, Most = Count(take.PerPick), ChoosesHowMany = take.ChoosesHowMany, Matching = BoardCounts.ExhaustOthers(model, new List<CardModel>(), DrawPileOf(model)) });
                    break;
                case CardEffects.TakeWay.Picked when take.PickPile is null or PileType.Hand:
                {
                    var filtered = !take.ItemTest.IsAlways || eventIfNot != null;
                    // A pick to discard or exhaust of a card of your hand, the board's piles read: each way of picking is followed (decision #441), a pick with a
                    // test of the card among the cards it lets through, or each its own way (The Hermit: decision #448, each profile's test its TakenBy).
                    // How many you choose (Purity, Ashwater) is unknown whatever you pick (decision #406).
                    var pickedFrom = leaves && !take.ChoosesHowMany && cardEvent is CardEvent.Discarded or CardEvent.Exhausted && DrawProfilesOf(play.Ids) != null
                        ? HandProfiles(play) : null;
                    actions.Add(new TakeFromHandAction(HandTakeWay.Pick)
                    {
                        Event = cardEvent, Made = made, EventIfNot = eventIfNot, Leaves = leaves, Most = Count(take.PerPick), ChoosesHowMany = take.ChoosesHowMany,
                        Filter = filtered ? key : null, Matching = filtered ? BoardCounts.MatchingAtStart(model, take, everyPile: false) : 0, PickedFrom = pickedFrom,
                    });
                    break;
                }
                case CardEffects.TakeWay.Random or CardEffects.TakeWay.Each:
                {
                    var way = take.Way == CardEffects.TakeWay.Random ? HandTakeWay.Random : take.Single ? HandTakeWay.Pick : HandTakeWay.Each;
                    var most = take.Way == CardEffects.TakeWay.Random ? Count(take.RollCount) : 1;
                    if (CardEffects.IsYourWholeHand(take.Items) && take.ItemTest.IsAlways)
                        actions.Add(new TakeFromHandAction(way)
                        {
                            Event = cardEvent, Made = made, Leaves = leaves, Most = most, EachCard = EachCardOf(take, play),
                            // Your whole hand discarded: its cards go to your discard pile as they are (decision #442); your whole hand or a random card of it
                            // exhausted or discarded: each card's event tells its card, a roll a branch per card (decision #445).
                            PickedFrom = way is HandTakeWay.Each or HandTakeWay.Random && leaves && cardEvent is CardEvent.Discarded or CardEvent.Exhausted && DrawProfilesOf(play.Ids) != null
                                ? HandProfiles(play) : null,
                        });
                    else if (BoardCounts.TakesFromEveryPile(model, take))
                    {
                        // Every pile's (Flak Cannon): its hand's share leaves first, each card as it is where your hand's cards are read (decision #448: a Burn
                        // no longer burns you), then each card of every pile sets off its event, of the type its filter tests (its statuses).
                        actions.Add(new TakeFromHandAction(way)
                        {
                            Leaves = leaves, Most = most, Filter = key, Matching = BoardCounts.MatchingAtStart(model, take, everyPile: false),
                            PickedFrom = way == HandTakeWay.Each && leaves && DrawProfilesOf(play.Ids) != null ? HandProfiles(play) : null,
                        });
                        actions.Add(new TakeFromHandAction(way)
                        {
                            Event = cardEvent, Made = made, Leaves = false, Most = most, Filter = SimDrawCard.EveryPile + key, Matching = BoardCounts.MatchingAtStart(model, take, everyPile: true), EachCard = EachCardOf(take, play),
                            TakenType = OneTypeOf(take),
                        });
                    }
                    else
                        actions.Add(new TakeFromHandAction(way)
                        {
                            Event = cardEvent, Made = made, Leaves = leaves, Most = most, Filter = key, Matching = BoardCounts.MatchingAtStart(model, take, everyPile: false), EachCard = EachCardOf(take, play),
                            // A filter of one type (Thrash's Attacks): each card's event tells it (decision #445).
                            TakenType = OneTypeOf(take),
                            // Each card of your hand it lets through, or a random one of them, where your hand's cards are read: each as the card it is, by its
                            // profile's test (decision #448: Second Wind's non-Attacks, Optimism's Sadness; decision #450: Thrash's random Attack, a branch per card).
                            PickedFrom = way is HandTakeWay.Each or HandTakeWay.Random && leaves && cardEvent is CardEvent.Discarded or CardEvent.Exhausted && DrawProfilesOf(play.Ids) != null
                                ? HandProfiles(play) : null,
                            // A random one's cards not the ones your hand holds: what acts when exhausted among the cards it can take, as before (decision #450).
                            UnfollowedExhaust = way == HandTakeWay.Random && cardEvent == CardEvent.Exhausted ? ExhaustPickFor(take) : null,
                            // Each card it lets through: the ones that act in your hand as the turn ends go with them (decision #402: Compact's Wither).
                            TurnEndTaken = way == HandTakeWay.Each && model is CardModel
                                && BoardCounts.MatchingCardsAtStart(model, take).Select(TurnEndOf).OfType<TurnEndCard>().ToList() is { Count: > 0 } turnEnds ? turnEnds : null,
                        });
                    break;
                }
            }
        }
        // What acts when exhausted among the cards the play's exhausts take from your hand (Drum of Battle): decided by the first take from the hand it finds,
        // its energy given once that take's cards have gone (decision #732: TakeFromHandAction.ActingWhenExhausted). A pick whose ways are followed (decision
        // #441: TakeFromHandAction.PickedFrom) gives a Drum's energy in its own way of picking instead, and a roll whose cards are read in its own branch
        // (decision #445), each after its card's event.
        if (exhausts.Select(exhaust => result.GetValueOrDefault(exhaust.Command)).FirstOrDefault(actions => actions is { Count: > 0 }) is { } firstActions && ExhaustPickOf(model) is { } exhaustPick
            && !(exhaustPick.Pick is ExhaustPick.Chosen or ExhaustPick.Random && firstActions.Any(action => action is TakeFromHandAction { PickedFrom: not null })))
        {
            var at = firstActions.FindIndex(action => action is TakeFromHandAction);
            if (at >= 0) firstActions[at] = (TakeFromHandAction)firstActions[at] with { ActingWhenExhausted = exhaustPick };
            else firstActions.Insert(0, exhaustPick);
        }
        return result;
    }

    /// <summary>
    /// The one type a take's filter lets through (Thrash's Attacks: decision #445), read from its test of the card's type, one test among others that must all
    /// hold too (Flak Cannon's statuses outside the exhaust pile: decision #448); None for any other filter.
    /// </summary>
    private static SimCardType OneTypeOf(CardEffects.CardsTaken take)
    {
        var filter = take.Filter?.Body ?? take.ItemTest;
        return BoardCounts.TypeTest(filter) is (var only, true) ? only : BoardCounts.TypeEveryCardHas(filter);
    }

    /// <summary>
    /// What a take's loop does after each card besides taking it (Second Wind: block for each card exhausted): its other commands' actions,
    /// once each, taken out of the play's own steps.
    /// </summary>
    private static IReadOnlyList<SimAction> EachCardOf(CardEffects.CardsTaken take, StepPlay play)
    {
        var loop = play.Program.All().OfType<LoopStep>()
            .FirstOrDefault(candidate => new ModelProgram("", candidate.Body).Commands.Any(command => ReferenceEquals(command, take.Command)));
        if (loop == null) return Array.Empty<SimAction>();
        var actions = new List<SimAction>();
        foreach (var other in new ModelProgram("", loop.Body).Commands.Where(command => command.Command is { DeclaringType: "CreatureCmd", Name: "GainBlock" }))
        {
            play.Consumed.Add(other);
            actions.AddRange(BlocksFrom(play.Found[other], play, times: 1));
        }
        return actions;
    }

    /// <summary>
    /// CardPileCmd.Add: into your hand from your piles (HandTakeOf: TakeToHandAction per pile, a choice of how many is unknown); back onto your
    /// draw pile's top after a pick from your hand (Glimmer, Thinking Ahead, Photon Cut: the pick's most, joining the draw pile as the hand's cards are,
    /// TakeFromHandAction.OntoDrawTop, so a draw after it draws them); a pick from your discard pile onto your draw pile's top (Wah Ki,
    /// Cosmic Indifference: PickDiscardOntoDrawTopAction, so a draw after it draws that card); your whole hand moved (Reboot: it leaves, setting
    /// off nothing). Anything else (into a teammate's hand) changes nothing simulated, except a pick
    /// onto your draw pile's top from a pile holding a card that acts from there as your turn ends (I Am Invincible) on a board whose piles weren't read:
    /// which card goes there is your later decision, so what follows is unknown (PickOntoTopUnknown); a card from your discard pile, or cards from your
    /// hand (what the play drew before the pick among them: decision #439), with their cards read, the simulator follows each card it could be
    /// (decision #437).
    /// </summary>
    private static (List<SimAction> Actions, ProgramCondition? Guard) AddsFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        var actions = new List<SimAction>();
        var intoHand = CardEffects.TakesIntoHandOf(play.Type).FirstOrDefault(take => ReferenceEquals(take.Command, command));
        if (intoHand != null)
        {
            if (intoHand.ChoosesHowMany)
            {
                if (BoardCounts.HandTakeChosenOf(play.Model, Sts2State.Hand(play.Me).Count)) actions.Add(new NotModelledAction(SimEngine.ChosenCountIntoHand));
                return (actions, intoHand.PlayTest);
            }
            // A pick among the top cards of your draw pile (Ki Chant, decision #703): the look, your pick and the others' discard, as the simulation's pile has them.
            if (intoHand.LooksAmong is { } looks)
            {
                actions.Add(new LookAtTopAction(Number(play, looks, fallback: 0))
                {
                    IntoHand = Number(play, intoHand.PerPick, fallback: 1),
                    DiscardsRest = CardEffects.Discards(play.Type).Any(discard => discard.Way == CardEffects.TakeWay.LookedAt),
                    OnBoard = BoardCounts.LooksAt(play.Model),
                });
                return (actions, intoHand.PlayTest);
            }
            if (ReferenceEquals(CardEffects.TakesIntoHandOf(play.Type)[0].Command, command)) actions.AddRange(TakesToHand(play.Model, play.Me, play.Ids));
            return (actions, intoHand.PlayTest);
        }
        var pile = Argument(command, 1);
        var drawPile = ((int)PileType.Draw).ToString(System.Globalization.CultureInfo.InvariantCulture);
        // A pick from your discard pile onto its top, the board's piles read: the simulator follows each card it could be (decision #437), I Am Invincible too.
        var fromDiscard = pile == drawPile && found.Pick != null && OntoTop(command)
            && new CardEffects.CardsTaken(command, found.Condition, CardEffects.TakeWay.Picked, Items: null, found.Pick).PickPile == PileType.Discard;
        // Cards from your hand onto its top, the board's piles read: each card each pick could be too (OntoTopOptions), what the play drew before it among
        // them (decisions #439, #440: SimState.PlayHandChanges).
        var fromHand = pile == drawPile && found.Pick is { Command.Name: "FromHand" } && OntoTop(command) && DrawProfilesOf(play.Ids) != null;
        if (pile == drawPile && found.Pick != null && !(fromDiscard && DrawProfilesOf(play.Ids) != null) && !fromHand && PickMayTopWithACardActingThere(command, found, play))
            actions.Add(new NotModelledAction(PickOntoTopUnknown));
        if (fromDiscard)
        {
            // Its tests are the pick's (a card picked: the discard pile held one; Cosmic Indifference's, that it's in your draw or discard pile, which a
            // card just picked from your discard pile is), and the action asks the first itself (an empty discard pile moves nothing).
            actions.Add(new PickDiscardOntoDrawTopAction());
            return (actions, ProgramCondition.Always);
        }
        if (pile == drawPile && found.Pick is { Command.Name: "FromHand" } pick)
        {
            var take = new CardEffects.CardsTaken(command, found.Condition, CardEffects.TakeWay.Picked, Items: null, pick);
            // Onto its top (CardPilePosition.Top): the cards drawn later in the simulation, as the hand's cards are (the board read's profiles, the card
            // played left out; none read in a play built before its piles are: a card picked there is of unknown kind). Another position no card uses.
            if (!OntoTop(command) && Argument(command, 2) is { } position && int.TryParse(position, out _))
                actions.Add(new NotModelledAction("a card from your hand put into your draw pile somewhere other than its top"));
            actions.Add(new TakeFromHandAction(HandTakeWay.Pick) { Most = Number(play, take.PerPick, fallback: 1), OntoDrawTop = OntoTop(command) ? HandProfiles(play) : null });
            return (actions, ProgramCondition.Always);
        }
        if (MovesYourWholeHand(command, play))
        {
            actions.Add(new TakeFromHandAction(HandTakeWay.Each));
            return (actions, null);
        }
        return (actions, null);
    }

    /// <summary>
    /// The cards in your hand but the one played, by their draw-pile profiles (the board read's), for a card a pick from there puts into your draw pile;
    /// empty in a play built before the board's piles are read.
    /// </summary>
    private static List<SimDrawGroup> HandProfiles(StepPlay play)
    {
        if (DrawProfilesOf(play.Ids) is not { } profiles) return new List<SimDrawGroup>();
        return PileType.Hand.GetPile(play.Me).Cards.Where(other => other != play.Card).Select(other => profiles.GetValueOrDefault(other)).OfType<SimDrawCard>()
            .GroupBy(profile => profile.Key).Select(sameProfile => new SimDrawGroup(sameProfile.First(), sameProfile.Count())).ToList();
    }

    /// <summary>CardPileCmd.Add's position is the top (CardPilePosition.Top), read.</summary>
    private static bool OntoTop(CommandStep add) =>
        Argument(add, 2) == ((int)CardPilePosition.Top).ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal const string PickOntoTopUnknown = "you choose which card goes on top of your draw pile, and one you could pick plays itself from there as your turn ends";

    /// <summary>
    /// A pick put on your draw pile's top (CardPileCmd.Add's position Top, or one not read) could be a card that acts from there as your turn ends
    /// (ActsFromTopOfDrawPile): one in the pile it picks from (your hand: the cards in it but the one played; a pile not read: hand, draw and discard).
    /// A card the play draws before a pick from your hand could be one too (Photon Cut): your draw pile's cards count then.
    /// </summary>
    private static bool PickMayTopWithACardActingThere(CommandStep command, CardEffects.Found found, StepPlay play)
    {
        var top = ((int)CardPilePosition.Top).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (Argument(command, 2) is { } position && position != top && int.TryParse(position, out _)) return false;
        var from = new CardEffects.CardsTaken(command, found.Condition, CardEffects.TakeWay.Picked, Items: null, found.Pick).PickPile;
        var piles = from switch
        {
            PileType.Hand => play.Card != null && CardEffects.DrawsForYou(play.Card.GetType()).Count > 0 ? new[] { PileType.Hand, PileType.Draw } : new[] { PileType.Hand },
            { } pileType => new[] { pileType },
            null => new[] { PileType.Hand, PileType.Draw, PileType.Discard },
        };
        return piles.Any(pileType => pileType.GetPile(play.Me).Cards.Any(card => card != play.Card && ActsFromTopOfDrawPile(card)));
    }

    /// <summary>
    /// The CardPileCmd.Add moves your whole hand: each card of a loop over it (Reboot), or its cards given whole (Bottled Potential's
    /// Add(hand.Cards, Draw)).
    /// </summary>
    private static bool MovesYourWholeHand(CommandStep add, StepPlay play) =>
        IsEach(ValueAt(add, 0)) && play.Found[add].Loops is [.., var loop] && CardEffects.IsYourWholeHand(loop.Items) || CardEffects.IsYourWholeHand(ValueAt(add, 0));

    /// <summary>
    /// CardPileCmd.Shuffle: your discard pile into your draw pile, with the hand the play put into your draw pile first (Reboot); on its test
    /// of your draw pile being short of a number (Ki Chant's), only then, asked as it runs. ShuffleIfNecessary: only when your draw pile is
    /// empty.
    /// </summary>
    private static (List<SimAction> Actions, ProgramCondition? Guard) ShuffleFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        if (command.Command.Name == "ShuffleIfNecessary")
            return (new List<SimAction> { new ShuffleDrawPileAction(Array.Empty<SimDrawGroup>()) { WhenShorterThan = 1 } }, ProgramCondition.Always);
        // Its condition's test of your draw pile's count: what the action asks itself.
        foreach (var literal in found.Condition.Literals)
            if (literal.Test is CompareValue compare && (DrawPileCount(compare.Left) ? compare.Right : DrawPileCount(compare.Right) ? compare.Left : null) is { } bound)
                return (new List<SimAction> { new ShuffleDrawPileAction(Array.Empty<SimDrawGroup>()) { WhenShorterThan = Number(play, bound, fallback: 1), KeepsDrawOnTop = PutsDrawPileBackOnTop(command, play) } },
                    ProgramCondition.Always);
        // The hand the play moved into your draw pile before it (Reboot), by profile (the board read's own: unknown in a play built before its piles are).
        var movesHand = play.Program.Commands.TakeWhile(other => !ReferenceEquals(other, command))
            .Any(other => other.Command is { DeclaringType: "CardPileCmd", Name: "Add" } && MovesYourWholeHand(other, play));
        if (movesHand && DrawProfilesOf(play.Ids) == null)
            return (new List<SimAction> { new NotModelledAction("your hand shuffled in by a play built before the board's piles are read") }, null);
        return (new List<SimAction> { new ShuffleDrawPileAction(movesHand ? HandProfiles(play) : new List<SimDrawGroup>()) }, null);
    }

    /// <summary>
    /// The Add right after a shuffle when your draw pile is short puts the draw pile's own cards back on its top (Ki Chant's Add(alreadyInDraw.Where(c.Pile ==
    /// drawPile).Reverse(), drawPile, Top): a list of the draw pile's cards), and the play then looks among the top of the pile (CardsTaken.LooksAmong), taking
    /// every one of those cards (decision #703: ShuffleDrawPileAction.KeepsDrawOnTop).
    /// </summary>
    private static bool PutsDrawPileBackOnTop(CommandStep shuffle, StepPlay play)
    {
        var after = play.Program.Commands.SkipWhile(other => !ReferenceEquals(other, shuffle)).Skip(1).FirstOrDefault();
        static bool IsDrawPile(ProgramValue? value) =>
            value != null && value.Parts().Any(part => part is QueryValue { Name: "GetPile", Arguments: [ConstantValue { Value: (int)PileType.Draw }, ..] });
        // Its pile is the draw pile (the CardPile: GetPile(Draw)), its cards a list of that pile's cards.
        return after is { Command: { DeclaringType: "CardPileCmd", Name: "Add" } } && IsDrawPile(ValueAt(after, 1)) && OntoTop(after)
            && ValueAt(after, 0) is { } cards && cards.Parts().Any(part => part is QueryValue { Name: "Cards" } pileCards && IsDrawPile(pileCards))
            && CardEffects.TakesIntoHandOf(play.Type).Any(take => take.LooksAmong != null);
    }

    /// <summary>
    /// CardPileCmd.AutoPlayFromDrawPile: how many (its count argument on the board, or what a take of the play took: The Devil), whether they
    /// exhaust (its exhaust argument: Havoc's), whether they're upgraded first (the callback it's given upgrading them, on its condition).
    /// </summary>
    private static List<SimAction> AutoPlayFrom(CardEffects.Found found, StepPlay play)
    {
        var (count, exhausts, upgrades) = BoardCounts.AutoPlayOf(found.Command, play.Model);
        var countsTaken = found.Command.Values.Count > 2 && CardEffects.ExhaustsOfOthers(play.Type).Any(take => CardEffects.CountsTaken(found.Command.Values[2], take));
        return new List<SimAction> { new AutoPlayFromDrawAction(count) { ForceExhaust = exhausts, Upgrade = upgrades, CountFrom = countsTaken ? SimCount.CardsTaken : SimCount.Given } };
    }

    /// <summary>
    /// How a card that exhausts others takes them (ExhaustFromHandAction: what a card that acts when exhausted, Drum of Battle, does
    /// then), read from its program: a pick is Chosen, a roll Random, a loop over a collection All; a filter by type (Second Wind's
    /// non-Attacks, Thrash's Attacks, The Hermit's Curse) is its Only or Except. A filter that isn't a type (Optimism's Sadness, Flak
    /// Cannon's statuses outside the exhaust pile) takes no card in your hand that acts when exhausted unless one passes it, evaluated on
    /// the board: then none is followed. A pick from your draw pile (Cleanse) takes none from your hand: its take follows each way of
    /// picking itself (TakeFromHandAction.FromDrawPile). Null for a card that exhausts no other card of your hand.
    /// </summary>
    internal static ExhaustFromHandAction? ExhaustPickOf(AbstractModel model)
    {
        var program = CardPrograms.Of(model.GetType());
        var board = ProgramBoard.For(model);
        foreach (var exhaust in CardEffects.ExhaustsOfOthers(model.GetType()))
        {
            if (exhaust.FromDrawPile || ProgramEvaluator.Holds(exhaust.PlayTest, board, program) == false) continue;
            return ExhaustPickFor(exhaust);
        }
        return null;
    }

    /// <summary>How one exhaust of other cards takes them (ExhaustPickOf): its way, and its filter by type as Only or Except; null for a filter that isn't a type.</summary>
    private static ExhaustFromHandAction? ExhaustPickFor(CardEffects.CardsTaken exhaust)
    {
        var pick = exhaust.Way switch
        {
            CardEffects.TakeWay.Picked => ExhaustPick.Chosen,
            CardEffects.TakeWay.Random => ExhaustPick.Random,
            _ => ExhaustPick.All,
        };
        var filter = exhaust.Way == CardEffects.TakeWay.Picked ? exhaust.ItemTest : exhaust.Filter?.Body ?? ProgramCondition.Always;
        if (filter.IsAlways) return new ExhaustFromHandAction(pick);
        if (BoardCounts.TypeTest(filter) is var (type, holds))
            return holds ? new ExhaustFromHandAction(pick) { Only = type } : new ExhaustFromHandAction(pick) { Except = type };
        return null;
    }

    // ---------------------------------------------------------------- made cards

    /// <summary>
    /// A make (MadeCards: CardPileCmd.AddGeneratedCardToCombat, AddGeneratedCardsToCombat, AddToCombatAndPreview, ForgeCmd.Forge): its cards'
    /// created-card events for their creator (Hook.AfterCardGeneratedForCombat's: you, or the player a helper made them for: Blade Symphony's
    /// Shivs), as many as its count on the board (or read as it runs: your hand's room, the cards a take took), each player's of your side a
    /// loop over them goes round, into the pile it names (a hand: they join it as they come, into a full one the discard pile). A forge makes
    /// the Sovereign Blade when you have none, on the first play only (a later play finds it).
    /// </summary>
    private static List<SimAction> MadeFrom(CardEffects.Found found, StepPlay play)
    {
        if (MadeCards.Of(play.Type).FirstOrDefault(make => ReferenceEquals(make.Found?.Command, found.Command)) is not { } make)
            return new List<SimAction> { new NotModelledAction($"{play.Name} makes cards its translation can't read ({found.Command.Command.FullName})") };
        if (make.By == MadeCards.Way.Forged)
        {
            // For the player it names (King's Courage's target.Player, who makes it too), or the play's owner.
            var forger = IsTargetsPlayer(ValueAt(found.Command, 1)) && Who.IsPlayer(play.AllyId) ? play.AllyId : play.Owner;
            var maker = forger == play.Owner ? play.Me : play.Ally?.Player;
            // HammerTimePower.AfterForge (the one listener of it): its owner's forge is every other living player's too (decision #925).
            var forging = new List<(int? Id, Player? Player)> { (forger == play.Owner ? null : forger, maker) };
            if (maker?.Creature.HasPower<HammerTimePower>() == true)
                foreach (var player in new[] { play.Me }.Concat(Teammates(play.Me, play.Combat)))
                    if (!ReferenceEquals(player, maker) && player.Creature is { IsAlive: true })
                        forging.Add((ReferenceEquals(player, play.Me) ? null : IdOf(player.Creature, play), player));
            var blades = forging.Where(each => each.Id == null && each.Player == maker ? !MadeCards.HasBlade(play.Model) : each.Player == null || !MadeCards.HasBlade(each.Player))
                .Select(each => (SimAction)new CardEventAction(CardEvent.Generated, Count: 1) { Indirect = true, JoinsHand = true, Player = each.Id, Card = MadeSimCard(make.Card) }).ToArray();
            return blades.Length == 0 ? new List<SimAction>() : new List<SimAction> { new FirstPlayOnly(blades) };
        }
        // A list of cards whose count its code doesn't give (filled by calls that aren't steps: Orobic Acid's AddRange of three factories' cards):
        // unknown where it runs, never one.
        if (found.Command.Command.Name == "AddGeneratedCardsToCombat" && make.PerCall == null && make.FilledBy == null)
            return Unknown(play, $"{found.Command.Command.FullName} of a list whose count its code doesn't give");
        var (count, from) = MadeCount(make, play);
        // A count its code gives that the board can't work out (a value the evaluator can't read): unknown where it runs, never one.
        if (count < 0) return Unknown(play, $"{found.Command.Command.FullName} of a count this board can't work out ({make.CountValue})");
        if (count <= 0 && from == SimCount.Given) return new List<SimAction>();
        var intoHand = MadeCards.IntoHand(make);
        var takenBy = MadeTakenBy(play.Model);
        // The card this make makes, to follow into your discard pile when your hand is full (decision #727): the class its code names where the play's code
        // makes it (each make its own: Brighten Up's Sadness, then its Joy), else the play's one made card where it makes one kind, never for a roll.
        var madeCard = make.Card is { } named && MadeClassesOf(play.Model).Contains(named) ? named
            : make.Card == null && make.Pool == null ? MadeCardOf(play.Model)?.GetType().Name : null;
        // Into your discard or draw pile (decision #814): where there, and what it is (a copy of the card played as the board read its clone; else its class's
        // profile, PileClassesOf; else a card of unknown kind there).
        SimMadeInto? intoPile = null;
        if (!intoHand)
        {
            intoPile = (make.Pile, make.Position) switch
            {
                (PileType.Discard, CardPilePosition.Bottom) => SimMadeInto.Discard,
                (PileType.Discard, CardPilePosition.Top or CardPilePosition.Random) => SimMadeInto.DiscardAnywhere,
                (PileType.Draw, CardPilePosition.Random) => SimMadeInto.DrawAtRandom,
                (PileType.Draw, CardPilePosition.Top) => SimMadeInto.DrawTop,
                _ => null,
            };
            if (intoPile == null && make.Pile is PileType.Discard or PileType.Draw)
                return Unknown(play, $"{found.Command.Command.FullName} into the {make.Pile} pile at a place the simulation doesn't follow ({make.Position?.ToString() ?? "not read"})");
        }
        var pileCard = intoPile != null && make.Cloned ? ClonedPileCard(play) : null;
        // A potion's pool is the one of the player it's used on (Attack Potion's player.Character.CardPool: the teammate it's thrown at).
        var pool = make.Card != null ? null : play.Card == null && IsTarget(make.For) && play.Ally?.Player is { } drinker ? MadePoolFor(make.Pool, drinker.Character) : MadePoolOf(make.Pool, play.Model);
        var actions = new List<SimAction>();
        foreach (var player in MadeFor(make, found, play))
        {
            var creator = MadeBy(make, play, player);
            var yours = player == play.Owner;
            actions.Add(new CardEventAction(CardEvent.Generated, count)
            {
                Card = MadeSimCard(make.Card), Pool = pool, Indirect = true, CountFrom = from, Player = creator == play.Owner ? null : creator, JoinsHand = intoHand,
                YouMaySkip = intoHand && MadeCards.YouMaySkip(make),
                IntoHandOf = intoHand && player != creator ? player : null,
                TakenBy = yours ? takenBy : Array.Empty<string>(),
                MadeCard = intoHand && yours ? madeCard : intoPile != null && yours && !make.Cloned ? make.Card : null,
                IntoPile = intoPile, IntoPileOf = intoPile != null && player != creator ? player : null, PileCard = yours ? pileCard : null,
                LoggedAsTheFightEnds = true,
            });
        }
        return actions;
    }

    /// <summary>
    /// The copy of the card played a play makes into your discard or draw pile (decision #814: Anger's CreateClone, kept its keywords, upgrade and enchantment),
    /// as the board read its clone (BoardIds.ClonedProfiles); null where it isn't read (a card not in your hand, a board whose piles weren't read), or where
    /// the play changes the copy's cost (Adaptive Strike's free copy: EnergyCost.SetThisCombat) and its profile carries what it costs.
    /// </summary>
    private static SimDrawCard? ClonedPileCard(StepPlay play)
    {
        if (play.Card is not { } card || play.Ids is not BoardIds { ProfilesRead: true } board || board.ClonedProfiles.GetValueOrDefault(card) is not { } profile) return null;
        var costChanged = play.Program.All().OfType<OtherCallStep>().Any(call => MadeClass(call.On, play) == play.Name);
        return costChanged && ReadsCost(profile) ? null : profile;
    }

    /// <summary>What a card's profile carries of its cost: a play of it built (its cost kept), or its cost read once drawn (Scrape's test, the cost passes).</summary>
    private static bool ReadsCost(SimDrawCard profile) =>
        profile.Free != null || profile.LocalCost != null || profile.Costed != null || profile.Auto != null || profile.FromPile != null || profile.FromPileUpgraded != null || profile.PlaysItself != null;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SimCard?> MadeSimCards = new();

    /// <summary>
    /// The card a make makes, as the hooks that hear it see it (Hook.AfterCardGeneratedForCombat's card): its class and its canonical type and
    /// tags, when the code names it (MadeCards.Make.Card, MadeCards.TransformedInto); null for a roll or a pick (its class isn't known). One per
    /// class, shared.
    /// </summary>
    private static SimCard? MadeSimCard(string? cardClass) => cardClass is not { } name ? null : MadeSimCards.GetOrAdd(name, cardName =>
        MadeCards.CanonicalOf(cardName) is { } canonical ? new SimCard(cardName, SimReaders.TypeOf(canonical)) { Tags = SimReaders.TagsOf(canonical).ToHashSet() } : null);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SimCardPool?> MadePools = new();

    /// <summary>
    /// The cards a made card whose class its code doesn't name can be (decision #682): its pool as its code reads (MadePools.Shape), each part's cards
    /// from the running game's own pools (a character's CardPool.AllCards: the owner's, or every character's; ModelDb.CardPool&lt;T&gt;'s; any card,
    /// ModelDb.AllCards), kept by the types and rarities its filter keeps. Every card the make can give is among them (the unlocked cards and the factory's own
    /// filter only take some away). Null where the pool isn't read or has no card. One per pool and character, shared.
    /// </summary>
    internal static SimCardPool? MadePoolOf(Procs.Programs.MadePools.Shape? shape, AbstractModel? model) =>
        MadePoolFor(shape, model == null ? null : BoardCounts.OwnerOf(model)?.Character);

    /// <summary>
    /// A read model's pool (decision #694): resolved for each owner's character the simulation asks with (SimPlayer.Character, a character's class name),
    /// every character's for an owner not known (a read model serves every owner). See <see cref="MadePoolOf"/>.
    /// </summary>
    internal static SimPoolSource PoolSourceOf(Procs.Programs.MadePools.Shape shape) =>
        new(character => MadePoolFor(shape, character == null ? null : CharacterNamed(character)));

    /// <summary>The character whose class name is <paramref name="name"/>; null where none is (every character's pool then).</summary>
    private static CharacterModel? CharacterNamed(string name)
    {
        try { return ModelDb.AllCharacters.FirstOrDefault(character => character.GetType().Name == name); }
        catch { return null; }
    }

    /// <summary>A player's character's class name (Ironclad), for SimPlayer.Character (decision #694); null where it can't be read.</summary>
    internal static string? CharacterNameOf(Player player)
    {
        try { return player.Character?.GetType().Name; }
        catch { return null; }
    }

    private static SimCardPool? MadePoolFor(Procs.Programs.MadePools.Shape? shape, CharacterModel? character)
    {
        if (shape == null) return null;
        var yours = shape.Parts.Any(part => part.From == Procs.Programs.MadePools.From.YourCharacter) ? character?.GetType().Name ?? "" : "";
        var whole = string.Concat(shape.Parts.Select(part => part.Whole ? "w" : "p"));
        return MadePools.GetOrAdd(shape + "|" + yours + "|" + whole, _ =>
        {
            try
            {
                var cards = new Dictionary<string, SimPoolCard>();
                foreach (var part in shape.Parts)
                {
                    if (CardsOf(part, character) is not { } partCards) return null;
                    foreach (var card in partCards)
                        if (Keeps(part, card) && !cards.ContainsKey(card.GetType().Name))
                            cards[card.GetType().Name] = new SimPoolCard(card.GetType().Name, SimReaders.TypeOf(card), SimReaders.TagsOf(card).ToList());
                }
                return cards.Count > 0 ? new SimCardPool(cards.Values.OrderBy(card => card.Name, StringComparer.Ordinal).ToList()) { Least = LeastOf(shape, character) } : null;
            }
            catch
            {
                return null;
            }
        });
    }

    /// <summary>
    /// How many cards a roll of the pool is sure to draw from in any run (SimCardPool.Least, decision #688): for each part, the fewest cards any of the
    /// pools it can be (the owner's character's, or any character's where the owner isn't known; the named one) keeps for a roll in combat
    /// (CardFactory.FilterForCombat of GetUnlockedCards with no epoch revealed, the most an unlock state takes away, single-player and multiplayer, and
    /// beta's Blitz test: CardFactory.FilterForRun), of the types and rarities its filter keeps; the fewest over the parts. 0 where a part's filter was left out
    /// (MadePools.Part.Whole), for any card, or where it can't be read.
    /// </summary>
    private static int LeastOf(Procs.Programs.MadePools.Shape shape, CharacterModel? character)
    {
        try
        {
            var least = int.MaxValue;
            foreach (var part in shape.Parts)
            {
                if (!part.Whole) return 0;
                // A static list a random pick takes from (Rng.NextItem: Mythic Form's Tarot cards, decision #692), no factory's combat filter: the fewest of it
                // the run's own test keeps (CardModel.IsAllowedInRun: the multiplayer constraint either way, beta's Blitz test).
                if (part.From == Procs.Programs.MadePools.From.Listed)
                {
                    if (ListedCards(part.Pool) is not { } listed) return 0;
                    var kept = listed.Where(card => Keeps(part, card) && AllowedInBlitz?.Invoke(card) != false).ToList();
                    least = Math.Min(least, Math.Min(kept.Count(card => card.MultiplayerConstraint != CardMultiplayerConstraint.MultiplayerOnly),
                        kept.Count(card => card.MultiplayerConstraint != CardMultiplayerConstraint.SingleplayerOnly)));
                    continue;
                }
                IEnumerable<CardPoolModel> pools = part.From switch
                {
                    Procs.Programs.MadePools.From.YourCharacter when character != null => new[] { character.CardPool },
                    Procs.Programs.MadePools.From.YourCharacter or Procs.Programs.MadePools.From.EveryCharacter => ModelDb.AllCharacterCardPools,
                    Procs.Programs.MadePools.From.Named => ModelDb.AllCardPools.Where(pool => pool.GetType().Name == part.Pool),
                    _ => Array.Empty<CardPoolModel>(),
                };
                var fewest = int.MaxValue;
                foreach (var pool in pools)
                    foreach (var constraint in new[] { CardMultiplayerConstraint.SingleplayerOnly, CardMultiplayerConstraint.MultiplayerOnly })
                        fewest = Math.Min(fewest, MegaCrit.Sts2.Core.Factories.CardFactory.FilterForCombat(pool.GetUnlockedCards(MegaCrit.Sts2.Core.Unlocks.UnlockState.none, constraint))
                            .Count(card => Keeps(part, card) && AllowedInBlitz?.Invoke(card) != false));
                if (fewest == int.MaxValue) return 0;
                least = Math.Min(least, fewest);
            }
            return least == int.MaxValue ? 0 : least;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>A card a pool part's filter keeps: of a type and a rarity it keeps (decision #689: Hello World's commons).</summary>
    private static bool Keeps(Procs.Programs.MadePools.Part part, CardModel card) =>
        (part.Types == null || part.Types.Contains(card.Type)) && (part.Rarities == null || part.Rarities.Contains(card.Rarity));

    /// <summary>Whether a card is allowed in a Blitz run on beta (CardModel.IsAllowedInBlitz, which CardFactory.FilterForRun asks there; main has no Blitz).</summary>
    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool IsAllowedInBlitz(CardModel card) => card.IsAllowedInBlitz;

    private static readonly Func<CardModel, bool>? AllowedInBlitz = BetaOnly.Gate<Func<CardModel, bool>>(IsAllowedInBlitz);

    /// <summary>A pool part's cards in the running game; null where it can't be told.</summary>
    private static IEnumerable<CardModel>? CardsOf(Procs.Programs.MadePools.Part part, CharacterModel? character)
    {
        IEnumerable<CardModel> EveryCharacters() => ModelDb.AllCharacterCardPools.SelectMany(pool => pool.AllCards);
        return part.From switch
        {
            Procs.Programs.MadePools.From.YourCharacter => character?.CardPool.AllCards ?? EveryCharacters(),
            Procs.Programs.MadePools.From.EveryCharacter => EveryCharacters(),
            Procs.Programs.MadePools.From.AnyCard => ModelDb.AllCards,
            Procs.Programs.MadePools.From.Listed => ListedCards(part.Pool),
            _ => ModelDb.AllCardPools.FirstOrDefault(pool => pool.GetType().Name == part.Pool)?.AllCards,
        };
    }

    /// <summary>A static list of cards the game keeps, by its name (MadePools.From.Listed: beta's TarotCards.All, decision #692); null where it isn't one.</summary>
    private static IReadOnlyList<CardModel>? ListedCards(string? list) => list == "TarotCards.All" ? TarotCardsOf?.Invoke() : null;

    /// <summary>Beta's Tarot cards (TarotCards.All, which Mythic Form picks among; main has none).</summary>
    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static IReadOnlyList<CardModel> TarotCards() => MegaCrit.Sts2.Core.Entities.Cards.TarotCards.All;

    private static readonly Func<IReadOnlyList<CardModel>>? TarotCardsOf = BetaOnly.Gate<Func<IReadOnlyList<CardModel>>>(TarotCards);

    /// <summary>
    /// How many cards one round of a make makes for each player: read as it runs when its count is your hand's room (The Moon, The Lovers, Crash
    /// Landing) or what a take of the play took (Storm of Steel, Stoke); else its count on the board (MadeCards.CountOn), one when it can't be read.
    /// </summary>
    private static (int Count, SimCount From) MadeCount(MadeCards.Make make, StepPlay play)
    {
        if (make.CountValue is { } value)
        {
            if (CardEffects.ReadsHandRoom(value)) return (int.MaxValue, SimCount.HandRoom);
            var takes = CardEffects.ExhaustsOfOthers(play.Type).Concat(CardEffects.Discards(play.Type));
            if (play.Takes.Count > 0 && takes.Any(take => CardEffects.CountsTaken(value, take))) return (0, SimCount.CardsTaken);
        }
        return (MadeCards.CountOn(make, play.Board, play.Program) ?? -1, SimCount.Given);
    }

    /// <summary>
    /// The players a make's cards are for (their pile's): each player of your side a loop over them goes round (Glimpse Beyond, Blade
    /// Symphony), the teammate the card is aimed at (Largesse: none with none to aim at), or the card's owner.
    /// </summary>
    private static IEnumerable<int> MadeFor(MadeCards.Make make, CardEffects.Found found, StepPlay play)
    {
        if (IsEach(make.For) && found.Loops.Any(OverPlayers)) return PlayersOf(found, play).Select(player => player == Who.You ? play.Owner : player);
        if (IsTarget(make.For)) return Who.IsPlayer(play.AllyId) ? new[] { play.AllyId } : Array.Empty<int>();
        return new[] { play.Owner };
    }

    /// <summary>Who makes a make's cards for <paramref name="player"/> (its creator argument): the card's owner when it names them, else the player itself.</summary>
    private static int MadeBy(MadeCards.Make make, StepPlay play, int player) => IsOwner(make.Creator) ? play.Owner : player;

    /// <summary>
    /// The cards a card turns into after its last play (MadeCards.Way.AfterPlay: Mourning Blow's Sadness, CardModel.TransformIntoAfterPlay):
    /// made once the card play is over (CardCmd.Transform, where the card went: your hand for Mourning Blow, decision #412), never a card more.
    /// </summary>
    private static IEnumerable<SimAction> MadeAfterPlay(CardModel card) =>
        MadeCards.Of(card.GetType()).Where(make => make.By == MadeCards.Way.AfterPlay)
            .Select(make => (SimAction)new CardEventAction(CardEvent.Generated, Count: 1) { Card = MadeSimCard(make.Card), Indirect = true, TakenBy = MadeTakenBy(card) });
}
