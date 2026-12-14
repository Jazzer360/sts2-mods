using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Procs.Programs;
using static SpireQoL.Procs.Programs.StepValues;

namespace SpireQoL.Sim;

/// <summary>
/// The methods a card's play or a potion's use calls on another of the game's objects that change it (OtherCallStep, decision #435), translated: a card's
/// cost changed (ChangeCostsAction), a value of the power a PowerCmd.Apply of the play gave set by that power's own method (SetAppliedPowerVarAction),
/// the hits an attack context the play makes records. Any other is unknown where it runs, never nothing; PlayStoreTests fails on a card or potion of
/// either branch that calls one these don't name.
/// </summary>
public static partial class SimAdapter
{
    /// <summary>The methods on another object a play's call is translated from (OtherCallFrom), each with what it becomes.</summary>
    internal static readonly IReadOnlyDictionary<string, string> CallsTranslated = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["CardModel.SetToFreeThisTurn"] = "ChangeCostsAction(Free): EnergyCost.SetThisTurnOrUntilPlayed(0) and SetStarCostThisTurn(0) on the cards it's called on",
        ["CardModel.SetToFreeThisCombat"] = "ChangeCostsAction(Free): EnergyCost.SetThisCombat(0) and SetStarCostThisCombat(0), the same this turn",
        ["CardEnergyCost.SetThisCombat"] = "ChangeCostsAction(Set): an absolute local modifier, its first argument, reduce-only by its second",
        ["CardEnergyCost.SetThisTurnOrUntilPlayed"] = "ChangeCostsAction(Set), as SetThisCombat: the same this turn until the card is played",
        ["CardEnergyCost.SetThisTurn"] = "ChangeCostsAction(Set), as SetThisCombat",
        ["CardEnergyCost.SetUntilPlayed"] = "ChangeCostsAction(Set), as SetThisCombat",
        ["CardEnergyCost.AddThisCombat"] = "ChangeCostsAction(Add): a relative local modifier, its first argument, reduce-only by its second",
        ["CardEnergyCost.AddUntilPlayed"] = "ChangeCostsAction(Add), as AddThisCombat: the same this turn until the card is played",
        ["CardEnergyCost.AddThisTurn"] = "ChangeCostsAction(Add), as AddThisCombat",
        ["CardEnergyCost.AddThisTurnOrUntilPlayed"] = "ChangeCostsAction(Add), as AddThisCombat",
        ["AttackContext.AddHit"] = "no action: the hits a CreatureCmd.Damage dealt, recorded in the attack context the play makes (AttackCommand.CreateContextAsync: Hook.BeforeAttack, then Hook.AfterAttack with them as it's disposed), which the translation's AttackAction of that damage stands for (DamageFrom)",
    };

    /// <summary>The methods on another object a play's call can make that change nothing a fight reads, each with why (reviewed from the code they run).</summary>
    internal static readonly IReadOnlyDictionary<string, string> CallsOutsideTheFight = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["FakeMerchant.FoulPotionThrown"] = "the fake merchant event's note that a Foul Potion was thrown at its merchant (outside a fight: the event's own room)",
        ["CombatRoom.AddExtraReward"] = "a card reward added to the fight's room, given once the fight is over (The Hunt's)",
    };

    /// <summary>
    /// A method a power's own code runs on itself, called by a play on the power its PowerCmd.Apply gave (OtherCallStep.Inner: Crimson Mantle's
    /// IncrementSelfDamage, The Bomb's SetDamage), translated from its steps (AppliedPowerCallFrom); the scan holds every such call's steps to what it reads.
    /// </summary>
    public static bool IsAppliedPowerCall(OtherCallStep call) => call.Inner.Count > 0 && StepValues.Unstored(call.On) is ResultValue { Command: "PowerCmd.Apply" };

    /// <summary>
    /// What a power's own method does that the translation can't follow (a step other than a store to its own values or data, a flash, or a command on a
    /// card it makes for itself: Nightmare's CardCmd.ClearAffliction on its clone), for the scan: each a step it would make unknown.
    /// </summary>
    public static IEnumerable<ProgramStep> AppliedPowerStepsNotRead(OtherCallStep call) =>
        call.Inner.Where(step => step switch
        {
            StoreStep => false,
            FlashCall => false,
            CommandStep command => !OnACardItMakes(command),
            CardActionStep action => !OnACardItMakes(action.Card),
            _ => true,
        });

    private const string OtherCallReason = ProgramReader.OtherCallReason;

    /// <summary>The actions of a method a play calls on another object (OtherCallStep), or unknown where it runs.</summary>
    private static List<SimAction> OtherCallFrom(OtherCallStep call, StepPlay play)
    {
        if (CallsOutsideTheFight.ContainsKey(call.Name) || call.Name == "AttackContext.AddHit") return new List<SimAction>();
        if (call.Method.DeclaringType is nameof(CardModel) or nameof(CardEnergyCost) && CallsTranslated.ContainsKey(call.Name))
            return CostChangeFrom(call, play);
        if (IsAppliedPowerCall(call)) return AppliedPowerCallFrom(call, play);
        return Unknown(play, OtherCallReason + call.Name);
    }

    /// <summary>
    /// A cost change on cards (ChangeCostsAction): the cards it's called on (each of a loop over your hand's cards, filtered by type or not; your pick from
    /// your hand or a pile; a card the play makes) and the change its method and arguments make. Its condition's tests of the card itself (an X cost, a
    /// cost below 0 before any modifier) are the action's own; any other test is decided on the board, or unknown where it can't be.
    /// </summary>
    private static List<SimAction> CostChangeFrom(OtherCallStep call, StepPlay play)
    {
        var free = call.Method.DeclaringType == nameof(CardModel);
        var card = free ? call.On : StepValues.Unstored(call.On) is QueryValue { Name: "EnergyCost", Of: { } costOf } ? costOf : null;
        if (card == null) return Unknown(play, OtherCallReason + call.Name + " on what it doesn't name");
        if (call.Condition is { } condition)
        {
            // Each way it runs with its tests of the card itself left to the action (exact: those tests change nothing the change does).
            var rest = ProgramCondition.Never;
            foreach (var term in condition.Terms)
            {
                var way = ProgramCondition.Always;
                foreach (var literal in term)
                    if (!IsTestOfTheCardsCost(literal, card)) way = way.And(ProgramCondition.Of(literal));
                rest = rest.Or(way);
            }
            if (!rest.IsAlways)
                switch (ProgramEvaluator.Holds(rest, play.Aiming, play.Program))
                {
                    case false: return new List<SimAction>();
                    case null: return Unknown(play, OtherCallReason + call.Name + " on a test the board can't tell");
                }
        }
        var change = free ? CostChange.Free : call.Method.Name.StartsWith("Set", StringComparison.Ordinal) ? CostChange.Set : CostChange.Add;
        var amount = 0;
        if (!free)
        {
            if (call.Values.Count > 0 && ProgramEvaluator.Number(call.Values[0], play.Aiming, play.Program) is { } number) amount = (int)number;
            else if (change == CostChange.Set && call.Values.Count > 0 && call.Values[0] is QueryValue { Of: NamedValue { Name: "this" }, Arguments.Count: 0 } own
                     && CostsRolledBy(play.Model.GetType(), own.Name) is { } choices)
            {
                // Its own method's roll (Snecko Oil's NextEnergyCost: Rng.CombatEnergyCosts.NextInt(4), decision #533), called in the change's own
                // argument, so each card's apart (one stored in a local could be one roll for every card: not read).
                change = CostChange.Roll;
                amount = choices;
            }
            else change = CostChange.NotRead;
        }
        var reduceOnly = call.Values.Count > 1 && StepValues.Unstored(call.Values[1]) is ConstantValue { Value: 1 };
        var on = StepValues.Unstored(card);
        // Each card of the loop the call is in: what the loop goes over.
        if (on is NamedValue { Name: "each" })
        {
            if (play.Program.All().OfType<LoopStep>().LastOrDefault(loop => loop.Items != null && loop.Body.Contains(call))?.Items is not { } items)
                return Unknown(play, OtherCallReason + call.Name + " on each card of a loop the translation doesn't read");
            on = StepValues.Unstored(items);
            if (HandOf(on, play) is (var player, var type, true))
                return new List<SimAction> { new ChangeCostsAction(CostsOf.EveryInHand, change, amount) { ReduceOnly = reduceOnly, Type = type, Player = player } };
        }
        if (MadeClass(on, play) is { } made)
            return made.Length == 0 ? new List<SimAction>() : new List<SimAction> { new ChangeCostsAction(CostsOf.MadeOfAClass, change, amount) { ReduceOnly = reduceOnly, Made = made } };
        if (IsPick(on)) return new List<SimAction> { new ChangeCostsAction(CostsOf.Picked, change, amount) { ReduceOnly = reduceOnly, FromPile = IsPick(on, fromPile: true), Player = PickerOf(on, play) } };
        return Unknown(play, OtherCallReason + call.Name + " on cards the translation doesn't name");
    }

    /// <summary>
    /// How many costs a model's own method rolls for each card (decision #533): its code's one roll of the fight's cost stream with a constant bound
    /// (Rng.CombatEnergyCosts.NextInt(n): n, each from 0 to n - 1 as likely), or null where it doesn't read it that way. Snecko Oil's NextEnergyCost
    /// returns a test override first only in the game's test mode (TestEnergyCostOverride's setter asserts TestMode.AssertOn): never in a fight played.
    /// </summary>
    internal static int? CostsRolledBy(Type model, string method)
    {
        const System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
        if (model.GetMethods(own).Where(candidate => candidate.Name == method && candidate.GetParameters().Length == 0).ToList() is not [var found]) return null;
        List<HarmonyLib.CodeInstruction> code;
        try { code = Diagnostics.GameCode.Instructions(found); }
        catch { return null; }
        int? rolled = null;
        for (var i = 0; i < code.Count; i++)
        {
            if (code[i].operand is not System.Reflection.MethodInfo { Name: "get_CombatEnergyCosts" }) continue;
            var roll = code.FindIndex(i, instruction => instruction.operand is System.Reflection.MethodInfo { Name: "NextInt" } next && next.GetParameters().Length == 1);
            if (rolled != null || roll < 1) return null;
            var bound = code[roll - 1];
            rolled = bound.opcode == System.Reflection.Emit.OpCodes.Ldc_I4_4 ? 4
                : bound.opcode == System.Reflection.Emit.OpCodes.Ldc_I4_S || bound.opcode == System.Reflection.Emit.OpCodes.Ldc_I4 ? Convert.ToInt32(bound.operand) : null;
            if (rolled is null or < 1) return null;
        }
        return rolled;
    }

    /// <summary>
    /// A test of a card's own cost its code makes before changing it (not x.EnergyCost.CostsX; x.EnergyCost.GetWithModifiers(None) &gt;= 0): what its cost
    /// already does with the change (CardEnergyCost.GetWithModifiers gives an X cost or one below 0 before any modifier its own), the action's own.
    /// </summary>
    private static bool IsTestOfTheCardsCost(ConditionLiteral literal, ProgramValue card)
    {
        bool IsCostOf(ProgramValue? value) => StepValues.Unstored(value) is QueryValue { Name: "EnergyCost", Of: { } receiver } && SameValue(receiver, card);
        // The card is there (Bottled Song's FirstOrDefault of what it made, not null): with none, there's nothing to change.
        if (literal.Holds && SameValue(literal.Test, card)) return true;
        if (literal.Test is CompareValue { Operator: var nullOp, Left: var tested, Right: NullValue } && (nullOp == Comparison.NotEqual) == literal.Holds
            && SameValue(tested, card)) return true;
        return literal.Test switch
        {
            QueryValue { Name: "CostsX", Of: var cost } => !literal.Holds && IsCostOf(cost),
            CompareValue { Operator: var comparison, Left: QueryValue { Name: "CostsX", Of: var cost }, Right: ConstantValue { Value: 0 } } =>
                (comparison == Comparison.Equal) == literal.Holds && IsCostOf(cost),
            // Its cost before any modifier at least 0 (GetWithModifiers(CostModifiers.None) >= 0, or the jump past it: not < 0).
            CompareValue { Operator: var compared, Left: QueryValue { Name: "GetWithModifiers", Of: var cost, Arguments: [ConstantValue { Value: 0 }] }, Right: ConstantValue { Value: var bound } } =>
                (literal.Holds ? compared : CompareValue.Negated(compared)) is var holds && (holds == Comparison.GreaterOrEqual && bound == 0 || holds == Comparison.Greater && bound == -1) && IsCostOf(cost),
            _ => false,
        };
    }

    /// <summary>Two values the code reads the same way (as their text: a value's lists are compared by what they hold, a local's by what it keeps).</summary>
    private static bool SameValue(ProgramValue? left, ProgramValue? right) =>
        StepValues.Unstored(left) is { } first && StepValues.Unstored(right) is { } second && first.ToString() == second.ToString();

    /// <summary>
    /// The player whose card a pick takes (CardSelectCmd.FromHand's player, FromCombatPile's): a teammate the play aims at (a potion thrown at them:
    /// Touch of Insanity's target.Player), else null (the play's player, the pick's own read).
    /// </summary>
    private static int? PickerOf(ProgramValue? value, StepPlay play)
    {
        int? Whose(ProgramValue whose) => IsTargetsPlayer(whose) && play.AimsAtPlayer && Who.IsPlayer(play.AllyId) && play.AllyId != Who.You ? play.AllyId : null;
        return StepValues.Unstored(value) switch
        {
            ResultValue { Command: "CardSelectCmd.FromHand", Arguments: [_, var whose, ..] } => Whose(whose),
            ResultValue { Command: "CardSelectCmd.FromCombatPile", Arguments: [_, _, var whose, ..] } => Whose(whose),
            QueryValue { Name: "FirstOrDefault" or "First", Arguments: [var picked] } => PickerOf(picked, play),
            _ => null,
        };
    }

    /// <summary>A card the player picks: CardSelectCmd.FromHand's or FromCombatPile's result, or its first; <paramref name="fromPile"/>: FromCombatPile's only.</summary>
    private static bool IsPick(ProgramValue? value, bool fromPile = false) => StepValues.Unstored(value) switch
    {
        ResultValue { Command: "CardSelectCmd.FromCombatPile" } => true,
        ResultValue { Command: "CardSelectCmd.FromHand" } => !fromPile,
        QueryValue { Name: "FirstOrDefault" or "First", Arguments: [var picked] } => IsPick(picked, fromPile),
        _ => false,
    };

    /// <summary>
    /// A card the play makes, or each of a list of them: "" for one of a class it doesn't name (a card offered to choose from, a card factory's, a list
    /// the play fills with those, a test's stand-in for one), its class for one it names (CreateClone of the card played, CreateCard&lt;T&gt;); null for
    /// anything else.
    /// </summary>
    private static string? MadeClass(ProgramValue? value, StepPlay play)
    {
        switch (StepValues.Unstored(value))
        {
            case ResultValue { Command: "CardSelectCmd.FromChooseACardScreen" }:
            case QueryValue { Name: "GetDistinctForCombat" or "GetForCombat" }:
                return "";
            case QueryValue { Name: "FirstOrDefault" or "First", Arguments: [var made] }:
                return MadeClass(made, play) == "" ? "" : null;
            case QueryValue { Name: "CreateClone", Of: NamedValue { Name: "this" } }:
                return play.Name;
            case QueryValue { Name: "CreateCard", GenericArguments: [var named] }:
                return named;
            case QueryValue { Name: "EnergyCost", Of: var costOf }:
                return MadeClass(costOf, play);
            case WaysValue ways when ways.Ways.Any(way => MadeClass(way.Value, play) == "") && ways.Ways.All(way => MadeClass(way.Value, play) == "" || IsStandIn(way)):
                return "";
            // A list the play's code makes and fills itself (Orobic Acid's).
            case QueryValue { Name: ".ctor" } list when list.Type.StartsWith("List", StringComparison.Ordinal):
                return FilledWithMadeCards(play) ? "" : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// A way of a value that gives a card the model itself holds, where its code finds one there (Discovery's this._mockSelectedCard() where it isn't null,
    /// Mad Science's MockedChaosCard: a stand-in for a made card the game's tests set), beside ways that make one.
    /// </summary>
    private static bool IsStandIn((ProgramCondition When, ProgramValue Value) way) =>
        StepValues.Unstored(way.Value) is QueryValue { Of: NamedValue { Name: "this" } } held && way.When.Literals.Any(literal => literal.Holds && SameValue(literal.Test, held));

    /// <summary>Every list the play's code fills (Orobic Acid's: AddRange of three card factories' cards) is filled with cards it makes of classes it doesn't name.</summary>
    private static bool FilledWithMadeCards(StepPlay play)
    {
        var fills = play.Program.All().OfType<DataStep>().Where(fill => fill.Operation is "Add" or "AddRange").ToList();
        return fills.Count > 0 && fills.All(fill => fill.Values.Count == 1 && MadeClass(fill.Values[0], play) == "");
    }

    /// <summary>
    /// The hand a loop goes over (PileType.Hand's cards of the card's owner, or of the player a potion is used on), and the type its filter keeps
    /// (Where(c =&gt; c.Type == T)) or none; one filtered on its X cost (Where(c =&gt; !c.EnergyCost.CostsX): Snecko Oil's) is the whole hand, as the
    /// change keeps an X cost's own. Known: false for another filter.
    /// </summary>
    private static (int? Player, SimCardType? Type, bool Known)? HandOf(ProgramValue? value, StepPlay play)
    {
        switch (StepValues.Unstored(value))
        {
            case QueryValue { Name: "ToList", Arguments: [var listed] }:
                return HandOf(listed, play);
            case QueryValue { Type: "Enumerable", Name: "Where", Arguments: [var filtered, LambdaValue filter] }:
            {
                if (HandOf(filtered, play) is not (var player, var type, var known)) return null;
                if (filter.Body.Terms is [[var only]] && only.Test is CompareValue { Operator: Comparison.Equal, Left: QueryValue { Name: "Type", Of: ParameterValue { Name: var typed } }, Right: ConstantValue { Value: var typeValue } }
                    && only.Holds && typed == filter.Parameter && Enum.GetName(typeof(CardType), (int)typeValue) is { } typeName && EnumNames.TryParse<SimCardType>(typeName, out var simType))
                    return (player, simType, known && type == null);
                if (filter.Body.Terms is [[var xTest]] && xTest.Test is CompareValue { Left: QueryValue { Name: "CostsX", Of: QueryValue { Name: "EnergyCost", Of: ParameterValue { Name: var costed } } }, Right: ConstantValue { Value: 0 } } xCompare
                    && (xCompare.Operator == Comparison.Equal) == xTest.Holds && costed == filter.Parameter)
                    return (player, type, known);
                return (player, type, false);
            }
            case QueryValue { Name: "Cards", Of: QueryValue { Name: "GetPile", Arguments: [ConstantValue { Value: (long)PileType.Hand }, var whose, ..] } }:
            {
                var owner = StepValues.Unstored(whose);
                if (IsOwnerPlayer(owner)) return (null, null, true);
                if (owner is QueryValue { Name: "Player", Of: { } targeted } && IsTarget(StepValues.Unstored(targeted)) && play.AimsAtPlayer && Who.IsPlayer(play.AllyId))
                    return (play.AllyId == Who.You ? null : play.AllyId, null, true);
                return null;
            }
            default:
                return null;
        }
    }

    /// <summary>
    /// A power's own method run on the power a PowerCmd.Apply of the play gave (IsAppliedPowerCall: Crimson Mantle's IncrementSelfDamage, Inferno's,
    /// The Bomb's SetDamage, Toric Toughness's SetBlock, Nightmare's SetSelectedCard), from its steps: a store to one of its own values is that value set
    /// (or added to: x.BaseValue++) on the newest copy (SetAppliedPowerVarAction); a store to its own data no model of it reads, a flash, a command on a
    /// card it makes for itself, nothing. A power the simulator has no model of runs none of its code, so what it sets is read nowhere: nothing. Anything
    /// else is unknown where it runs.
    /// </summary>
    private static List<SimAction> AppliedPowerCallFrom(OtherCallStep call, StepPlay play)
    {
        var result = (ResultValue)StepValues.Unstored(call.On)!;
        if (play.Program.Commands.FirstOrDefault(command => command.Offset == result.Offset) is not { Command.GenericArguments: [var powerName] }
            || PowerType(play.Type, powerName) is not { } powerType)
            return Unknown(play, OtherCallReason + call.Name + " on a power it doesn't name");
        var simName = powerType.Name;
        if (!SimModels.Has(simName)) return new List<SimAction>();
        var model = SimModels.Get(simName);
        var canonical = typeof(ModelDb).GetMethod(nameof(ModelDb.Power))!.MakeGenericMethod(powerType).Invoke(null, null) as PowerModel;
        var actions = new List<SimAction>();
        foreach (var step in call.Inner)
            switch (step)
            {
                case FlashCall:
                    break;
                case CommandStep command when OnACardItMakes(command):
                    break;
                case StoreStep store when store.Field.StartsWith(ProgramReader.OwnVarPrefix, StringComparison.Ordinal):
                {
                    var named = store.Field[ProgramReader.OwnVarPrefix.Length..];
                    var key = named.StartsWith('"') ? named.Trim('"') : (canonical?.DynamicVars.GetType().GetProperty(named)?.GetValue(canonical.DynamicVars) as DynamicVar)?.Name;
                    if (key == null) return Unknown(play, $"{OtherCallReason}{call.Name}: its {named} set, a value it doesn't name");
                    // Its own value read and added to (BaseValue++: op_Increment of it; x + n): the amount added; else the value set.
                    bool IsOwn(ProgramValue read) => StepValues.Unstored(read) is CardValue { Key: var readKey } && readKey == key
                                                     || StepValues.Unstored(read) is QueryValue { Name: "BaseValue" };
                    var (adds, value) = StepValues.Unstored(store.Value) switch
                    {
                        QueryValue { Name: "op_Increment", Arguments: [var read] } when IsOwn(read) => (true, (decimal?)1),
                        QueryValue { Name: "op_Decrement", Arguments: [var read] } when IsOwn(read) => (true, (decimal?)-1),
                        ArithmeticValue { Operator: "add", Left: var read, Right: var added } when IsOwn(read) => (true, ProgramEvaluator.Number(added, play.Aiming, play.Program)),
                        var set => (false, ProgramEvaluator.Number(set!, play.Aiming, play.Program)),
                    };
                    // The block a gain of the play came to (CreatureCmd.GainBlock's result: Toric Toughness's SetBlock(blockAmount), decision #567), which
                    // that gain keeps for it (GainBlockAction.KeepsAmount).
                    if (!adds && StepValues.Unstored(store.Value) is ResultValue { Command: "CreatureCmd.GainBlock" })
                    {
                        actions.Add(new SetAppliedPowerVarAction(PowerId.Of(simName), key, Value: 0) { FromBlockGained = true });
                        break;
                    }
                    if (value == null) return Unknown(play, $"{OtherCallReason}{call.Name}: its {named} set to a value the translation doesn't read");
                    actions.Add(new SetAppliedPowerVarAction(PowerId.Of(simName), key, (int)value) { Adds = adds });
                    break;
                }
                // A card it makes for itself, its set-up (Nightmare's EndOfTurnCleanup on its clone): nothing.
                case CardActionStep action when OnACardItMakes(action.Card):
                    break;
                // Its own data, read by no program of its model (Nightmare's selectedCard, read only where its BeforeHandDraw is unknown): nothing.
                case StoreStep store when model is ReadModel read && !read.Spec.Fields().Contains(store.Field):
                    break;
                default:
                    return Unknown(play, $"{OtherCallReason}{call.Name}: {step}");
            }
        return actions;
    }

    /// <summary>A command on a card the code makes for itself (Nightmare's CardCmd.ClearAffliction on card.CreateClone()): that card's set-up.</summary>
    private static bool OnACardItMakes(CommandStep command) => command.Values.Count > 0 && OnACardItMakes(command.Values[0]);

    private static bool OnACardItMakes(ProgramValue card) => card.Parts().Any(part => part is QueryValue { Name: "CreateClone" or "CreateCard" });
}
