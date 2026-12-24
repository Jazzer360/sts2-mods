using System.Collections;
using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;

namespace SpireQoL.Procs.Programs;

/// <summary>
/// Where a card's condition is evaluated: the card, the target its play is aimed at (null: none, or not known), and how many of its
/// replay's plays have finished before the one evaluated (Echo Form's second play: 1).
/// </summary>
public sealed record ProgramBoard(CardModel Card, Creature? Target = null, int PlaysBefore = 0)
{
    /// <summary>The model whose code is evaluated, when it isn't the card (a power or a relic asking the fight's log: decision #191); null: the card.</summary>
    public object? Self { get; init; }

    /// <summary>
    /// The side whose turn it is as the code runs (CombatState.CurrentSide), where it's known apart from the fight read (decision #592: a creature an
    /// enemy's move adds joins in the enemies' turn, Tough Egg's Hatch 2); null: as the fight has it.
    /// </summary>
    public MegaCrit.Sts2.Core.Combat.CombatSide? Side { get; init; }

    /// <summary>
    /// The board of a model that isn't a card (a monster's move: decision #195): "this" is <paramref name="model"/>, and there's no card, no
    /// card value and no play (what asks one of them is unknown).
    /// </summary>
    public static ProgramBoard Of(object model) => new(Card: null!) { Self = model };

    /// <summary>
    /// The board of a model you play or use (decision #335): a card's, or a potion's (its use: "this" is the potion, its values the potion's,
    /// with no card and no card play).
    /// </summary>
    public static ProgramBoard For(AbstractModel model) => model is CardModel card ? new ProgramBoard(card) : Of(model);

    /// <summary>The model whose code is evaluated: the card, or the model that isn't one (a potion, a power); null for neither.</summary>
    public AbstractModel? Model => (AbstractModel?)Card ?? Self as AbstractModel;

    /// <summary>The values of the card, or of the potion whose use is evaluated; null for any other model.</summary>
    public DynamicVarSet? Vars => Card?.DynamicVars ?? (Self as PotionModel)?.DynamicVars;
}

/// <summary>
/// Evaluates what a card's code tests (ProgramCondition, ProgramValue) against the board as it is before the play, the way the game
/// would: each query is translated once, for every card that asks it, never per card (decision #182, docs/CARD_PROGRAMS.md):
/// <list type="bullet">
/// <item>a property of the game's objects is read (the game's own answer: Ftl.CanDrawCard, a card's Type); a method is called only
/// when it only asks (Is..., Has..., Can..., Get..., Contains, HappenedThisTurn, HappenedLastPlayerTurn), never anything about the RNG;</item>
/// <item>Any, All, Count, Where, FirstOrDefault, LastOrDefault, Except, OfType, ToList over a collection, with the code's own lambda;</item>
/// <item>your hand as the play sees it: the played card has left it (it's in play while its OnPlay runs);</item>
/// <item>Osty.CheckMissingWithAnim(player) is the player's Osty missing (it only plays an animation besides);</item>
/// <item>on a replay's later plays, the earlier plays have finished (a query over CardPlaysFinished counts them: FTL's plays this
/// turn, Fetch's first play), a test a loop ran until it failed stays failed (Wrest's arrows), and an arrow test follows your
/// hits (Ki Hop: SimEngine.PlaysStartingImpaled).</item>
/// </list>
/// What it can't evaluate is unknown (null), never guessed.
/// </summary>
public static class ProgramEvaluator
{
    /// <summary>What a value is when it can't be told.</summary>
    private static readonly object Unknown = new();

    /// <summary>
    /// The name a fight's own board value calls the fight's combat state by (decision #701: a creature's CombatState where the creature isn't on the board,
    /// the one joining): bound as a parameter where it's evaluated.
    /// </summary>
    public const string TheFight = "<the fight>";

    /// <summary>The play itself (cardPlay): its Target, Card and Player.</summary>
    private static readonly object ThePlay = new();

    private sealed record Context(ProgramBoard Board, ModelProgram Program, IReadOnlyDictionary<string, object?> Parameters);

    private sealed record Closure(LambdaValue Lambda, Context Context);

    /// <summary>Whether <paramref name="condition"/> holds on the board: null when it can't be told.</summary>
    public static bool? Holds(ProgramCondition condition, ProgramBoard board, ModelProgram program) =>
        Holds(condition, new Context(board, program, new Dictionary<string, object?>()));

    /// <summary>Whether <paramref name="condition"/> holds with the method's parameters bound (a hook's: AfterDeath's target): null when it can't be told.</summary>
    public static bool? Holds(ProgramCondition condition, ProgramBoard board, ModelProgram program, IReadOnlyDictionary<string, object?> parameters) =>
        Holds(condition, new Context(board, program, parameters));

    /// <summary>The value on the board (a number as a decimal, an object, null): null when it can't be told.</summary>
    public static object? Value(ProgramValue value, ProgramBoard board, ModelProgram program)
    {
        var result = Evaluate(value, new Context(board, program, new Dictionary<string, object?>()));
        return result == Unknown ? null : result;
    }

    /// <summary>The value with its parameters bound (a calculated value's lambda's card): null when it can't be told.</summary>
    public static object? Value(ProgramValue value, ProgramBoard board, ModelProgram program, IReadOnlyDictionary<string, object?> parameters)
    {
        var result = Evaluate(value, new Context(board, program, parameters));
        return result == Unknown ? null : result;
    }

    /// <summary>Whether the value can be told on the board with its parameters bound, and what it is: a null it works out to is told apart from one it can't.</summary>
    public static bool Told(ProgramValue value, ProgramBoard board, ModelProgram program, IReadOnlyDictionary<string, object?> parameters, out object? told)
    {
        told = Evaluate(value, new Context(board, program, parameters));
        if (told != Unknown) return true;
        told = null;
        return false;
    }

    /// <summary>A number the value works out to on the board (a card value, a count, a constant); null when it can't be told.</summary>
    public static decimal? Number(ProgramValue value, ProgramBoard board, ModelProgram program) =>
        ToNumber(Evaluate(value, new Context(board, program, new Dictionary<string, object?>())));

    /// <summary>Whether <paramref name="condition"/> holds for <paramref name="item"/> (the card a loop or a pick takes: "each").</summary>
    public static bool? HoldsFor(ProgramCondition condition, object? item, ProgramBoard board, ModelProgram program) =>
        Holds(condition, new Context(board, program, new Dictionary<string, object?> { ["each"] = item }));

    /// <summary>Whether a lambda (a filter) holds for <paramref name="item"/>.</summary>
    public static bool? Passes(LambdaValue lambda, object? item, ProgramBoard board, ModelProgram program) =>
        Holds(lambda.Body, new Context(board, program, new Dictionary<string, object?> { [lambda.Parameter] = item }));

    /// <summary>The items a collection value holds on the board (your hand without the played card); null when it can't be told.</summary>
    public static IReadOnlyList<object?>? Items(ProgramValue value, ProgramBoard board, ModelProgram program) =>
        Evaluate(value, new Context(board, program, new Dictionary<string, object?>())) is IEnumerable items and not string ? items.Cast<object?>().ToList() : null;

    /// <summary>
    /// How many rounds a loop of the play goes on the board: its foreach's collection (Chill: the enemies you can hit; the cards the card
    /// factory makes for the fight, as many as its count argument asks: Jack of All Trades, Metamorphosis), its counter's bound (i &lt; Repeat,
    /// i &lt; 2, i &lt; your X), or the card value it's over; one when none can be told (the game's template card).
    /// </summary>
    public static int Rounds(LoopStep loop, ProgramBoard board, ModelProgram program)
    {
        // A foreach: its collection's count (a counter loop inside one keeps the collection as its items too: its own bound is its rounds).
        if (loop.Items != null && loop.Over.StartsWith("each of", StringComparison.Ordinal))
        {
            if (Items(loop.Items, board, program) is { } items) return items.Count;
            return FactoryCount(loop.Items) is { } asked && Number(asked, board, program) is { } count ? Math.Max(0, (int)count) : 1;
        }
        // A counter loop: its counter's rounds up to its bound (i < n, i <= n, or decimal's own comparison: (decimal)i < a card value, Self-Deprecate's Joy).
        if (CounterBound(loop) is { } counted && Number(counted.Bound, board, program) is { } most)
            return CounterRounds(loop.Counter, (int)most, counted.Inclusive) ?? Math.Max(0, (int)most + (counted.Inclusive ? 1 : 0));
        return board.Vars?.ContainsKey(loop.Over) == true ? Sts2Mods.Core.Game.Sts2State.Var(board.Model!, loop.Over) : 1;
    }

    /// <summary>
    /// What a counter loop compares its counter with each round (i &lt; n, i &lt;= n, decimal's op_LessThan or op_LessThanOrEqual), and whether it includes
    /// it; null for a foreach or a loop with any other test.
    /// </summary>
    public static (ProgramValue Bound, bool Inclusive)? CounterBound(LoopStep loop)
    {
        if (loop.Items != null && loop.Over.StartsWith("each of", StringComparison.Ordinal)) return null;
        return loop.While switch
        {
            { Terms: [[{ Holds: true, Test: CompareValue { Operator: Comparison.Less or Comparison.LessOrEqual } bound }]] } => (bound.Right, bound.Operator == Comparison.LessOrEqual),
            { Terms: [[{ Holds: true, Test: QueryValue { Name: "op_LessThan" or "op_LessThanOrEqual", Arguments: [_, var limit] } decimalBound }]] } =>
                (limit, decimalBound.Name == "op_LessThanOrEqual"),
            _ => null,
        };
    }

    /// <summary>
    /// How many rounds a counter loop goes up to <paramref name="bound"/> (decision #539: its counter's start and step as its code has them, constants going up:
    /// for (i = 1; i &lt; n; i += 2) goes round (n - 1) / 2 times, rounded up); from 0 by one with no counter read (decimal's comparison, a field the reader
    /// doesn't follow). Null where its start or step isn't a constant, or its step doesn't go up: <see cref="CounterNotFollowed"/>.
    /// </summary>
    public static int? CounterRounds(LoopCounter? counter, int bound, bool inclusive)
    {
        var end = bound + (inclusive ? 1 : 0);
        if (counter == null || counter.CountsFromZeroByOne) return Math.Max(0, end);
        if (counter is not { Start: ConstantValue { Value: var start }, Step: ConstantValue { Value: > 0 and var step } }) return null;
        return end <= start ? 0 : (int)((end - start + step - 1) / step);
    }

    /// <summary>
    /// A counter loop whose rounds can't be told from its bound (decision #539): its counter starts at a value or goes up by a step that isn't a constant,
    /// or goes down; what its body does that many times is unknown where it runs, never taken as from 0 by one.
    /// </summary>
    public static bool CounterNotFollowed(LoopStep loop) => CounterBound(loop) != null && CounterRounds(loop.Counter, bound: 0, inclusive: false) == null;

    /// <summary>
    /// The count a card factory's collection is asked for (CardFactory.GetForCombat, GetDistinctForCombat(player, pool, count, rng): its
    /// third argument), so its size is read without the roll that picks its cards; null for any other value.
    /// </summary>
    public static ProgramValue? FactoryCount(ProgramValue? value)
    {
        while (true)
            switch (value)
            {
                case StoredValue stored: value = stored.Value; break;
                case QueryValue { Name: "ToList" or "ToArray", Arguments: [var inner] }: value = inner; break;
                case QueryValue { Name: "GetForCombat" or "GetDistinctForCombat", Arguments.Count: >= 3 } factory: return factory.Arguments[2];
                default: return null;
            }
    }

    /// <summary>The condition asks about the play's target (cardPlay.Target): it can differ from one target to the next.</summary>
    public static bool AsksTarget(ProgramCondition condition) =>
        condition.Literals.Any(literal => literal.Test.Parts().Any(part => part is QueryValue { Name: "Target", Of: var played } && StepValues.IsPlay(played)));

    /// <summary>
    /// Every test in it is one the evaluator translates (nothing the reader couldn't follow, no command's result, which only the play
    /// itself gives): the card scan flags a draw on a condition that isn't.
    /// </summary>
    public static bool CanEvaluate(ProgramCondition condition) =>
        condition.Literals.All(literal => literal.Test.Parts().All(part => part is not UnknownValue && (part is not ResultValue result || IsShot(result))));

    /// <summary>A shot's result (ArrowCmd.ShootArrowAtTarget, TryShootArrow: true when it had an arrow to shoot at a living target): read on the board.</summary>
    private static bool IsShot(ResultValue result) => result.Command is "ArrowCmd.ShootArrowAtTarget" or "ArrowCmd.TryShootArrow";

    /// <summary>
    /// A shot's result on the board (Trick Shot's draw, v0.114.0: only when its shot had an arrow): an arrow of yours to shoot (your available
    /// arrows, on screen) and its target alive. Unknown for the game's template card, which has no owner.
    /// </summary>
    private static object? Shot(ProgramBoard board)
    {
        if (board.Card.Owner is not { } owner) return Unknown;
        return Fool.ArrowsAvailable(owner) > 0 && board.Target is not { IsDead: true };
    }

    private static bool? Holds(ProgramCondition condition, Context context)
    {
        if (condition.IsAlways) return true;
        bool? any = false;
        foreach (var term in condition.Terms)
        {
            bool? all = true;
            foreach (var literal in term)
            {
                var truth = Truth(Evaluate(literal.Test, context));
                if (truth == null) { all = null; continue; }
                if (truth != literal.Holds) { all = false; break; }
            }
            if (all == true) return true;
            if (all == null) any = null;
        }
        return any;
    }

    private static bool? Truth(object? value) => value switch
    {
        _ when value == Unknown => null,
        null => false,
        bool flag => flag,
        _ when ToNumber(value) is { } number => number != 0m,
        _ => true,
    };

    private static decimal? ToNumber(object? value) => value switch
    {
        decimal number => number,
        int number => number,
        long number => number,
        uint number => number,
        bool flag => flag ? 1m : 0m,
        Enum enumValue => Convert.ToDecimal(enumValue, System.Globalization.CultureInfo.InvariantCulture),
        _ => null,
    };

    private static object? Evaluate(ProgramValue value, Context context)
    {
        try
        {
            return value switch
            {
                ConstantValue constant => (decimal)constant.Value,
                NullValue => null,
                NamedValue { Name: "this" } => context.Board.Self ?? context.Board.Card,
                NamedValue { Name: "cardPlay" } => ThePlay,
                // A plain (not async) OnPlay's play, the parameter itself (decision #863), where nothing binds a parameter of that name.
                ParameterValue { Name: "cardPlay" } played when !context.Parameters.ContainsKey(played.Name) => ThePlay,
                // decimal's constants (Decimal.One, Zero, MinusOne: Resonance's -1 Strength).
                NamedValue { Name: "Decimal.One" } => 1m,
                NamedValue { Name: "Decimal.Zero" } => 0m,
                NamedValue { Name: "Decimal.MinusOne" } => -1m,
                NamedValue named when context.Parameters.TryGetValue(named.Name, out var bound) => bound,
                // A text in the code ("first": a monster's slot).
                NamedValue { Name: ['"', .., '"'] } text => text.Name[1..^1],
                // A static field of a game class set once for good (ldsfld of a static readonly: Knowledge Demon's _curseOfKnowledgeSets, whose Count its
                // Curse tests: decision #750).
                NamedValue named when FixedStaticField(named.Name) is { } field => field.GetValue(null),
                ParameterValue parameter => context.Parameters.TryGetValue(parameter.Name, out var bound) ? bound : Unknown,
                CardValue card => CardNumber(card.Key, context.Board),
                StoredValue stored => Evaluate(stored.Value, context),
                ConditionValue flag => Holds(flag.Condition, context) is { } holds ? holds : Unknown,
                WaysValue ways => FirstWay(ways, context),
                CompareValue compare => Compare(compare, context),
                ArithmeticValue arithmetic => Arithmetic(arithmetic, context),
                ArrayValue array => array.Items.Select(item => Evaluate(item, context)).ToList() is var items && items.Any(item => item == Unknown) ? Unknown : items,
                LambdaValue lambda => new Closure(lambda, context),
                // An array's length (ldlen), its items as read.
                QueryValue { Type: "Array", Name: "Length", Of: { } array } => Evaluate(array, context) is IList items ? (decimal)items.Count : Unknown,
                // An array's item at an index (ldelem: decision #701).
                QueryValue { Type: "Array", Name: "Item", Of: { } indexed, Arguments: [var index] } =>
                    Evaluate(indexed, context) is IList listed && ToNumber(Evaluate(index, context)) is { } at && at >= 0 && at < listed.Count ? listed[(int)at] : Unknown,
                // The side whose turn it is, where the board gives it (a creature a move adds joins in the enemies' turn: decision #592).
                QueryValue { Name: "CurrentSide", Of: QueryValue { Name: "CombatState" } } when context.Board.Side is { } side => side,
                QueryValue query => Query(query, context),
                ResultValue result when IsShot(result) => Shot(context.Board),
                _ => Unknown,
            };
        }
        catch
        {
            return Unknown; // a member that throws (the game's template card has no owner): not known
        }
    }

    /// <summary>The card's X for a play now: the energy (or stars) it would spend, through Hook.ModifyXValue.</summary>
    private static object XValue(CardModel card, bool stars)
    {
        int spent;
        if (stars)
        {
            if (!card.HasStarCostX && card.CurrentStarCost < 0) return 0m;
            spent = Math.Max(0, card.GetStarCostWithModifiers());
        }
        else spent = card.EnergyCost.GetAmountToSpend();
        if (card.CombatState is not { } combat) return Unknown;
        return (decimal)Math.Max(0, MegaCrit.Sts2.Core.Hooks.Hook.ModifyXValue(combat, card, spent));
    }

    /// <summary>The value of the first way whose condition holds; unknown when one before it can't be told.</summary>
    private static object? FirstWay(WaysValue ways, Context context)
    {
        foreach (var (when, value) in ways.Ways)
            switch (Holds(when, context))
            {
                case null: return Unknown;
                case true: return Evaluate(value, context);
            }
        return Unknown;
    }

    private static object CardNumber(string key, ProgramBoard board)
    {
        // A potion's own value where the model evaluated is a potion (its OnUse: decision #313), else the card's.
        var vars = board.Vars;
        if (vars == null || !vars.TryGetValue(key, out var dynamicVar)) return Unknown;
        return dynamicVar is CalculatedVar calculated ? calculated.Calculate(board.Target) : dynamicVar.BaseValue;
    }

    private static object? Compare(CompareValue compare, Context context)
    {
        var left = Evaluate(compare.Left, context);
        var right = Evaluate(compare.Right, context);
        if (left == Unknown || right == Unknown) return Unknown;
        if (ToNumber(left) is { } leftNumber && ToNumber(right) is { } rightNumber)
        {
            // Unsigned: a negative number is above every positive one ((uint)(x - 3) <= 3 holds for 3 to 6 only).
            if (compare.Unsigned)
            {
                if (leftNumber < 0) leftNumber = decimal.MaxValue;
                if (rightNumber < 0) rightNumber = decimal.MaxValue;
            }
            return compare.Operator switch
            {
                Comparison.Equal => leftNumber == rightNumber,
                Comparison.NotEqual => leftNumber != rightNumber,
                Comparison.Less => leftNumber < rightNumber,
                Comparison.LessOrEqual => leftNumber <= rightNumber,
                Comparison.Greater => leftNumber > rightNumber,
                _ => leftNumber >= rightNumber,
            };
        }
        var same = ReferenceEquals(left, right) || left != null && left.Equals(right);
        return compare.Operator switch
        {
            Comparison.Equal => same,
            Comparison.NotEqual => !same,
            // x > null (cgt.un): x isn't null.
            Comparison.Greater when right == null => left != null,
            _ => Unknown,
        };
    }

    private static object Arithmetic(ArithmeticValue arithmetic, Context context)
    {
        if (ToNumber(Evaluate(arithmetic.Left, context)) is not { } left || ToNumber(Evaluate(arithmetic.Right, context)) is not { } right) return Unknown;
        return arithmetic.Operator switch
        {
            "add" => left + right,
            "sub" => left - right,
            "mul" => left * right,
            "div" when right != 0 => decimal.Truncate(left / right),
            "rem" when right != 0 => left % right,
            _ => Unknown,
        };
    }

    // ---- queries

    private static object? Query(QueryValue query, Context context)
    {
        // The fight going on (CombatManager.IsOverOrEnding): a play is only predicted in a fight that isn't over, as ConditionReader decides it.
        if (query is { Name: "IsOverOrEnding", IsProperty: true }) return false;
        // The fight in progress (CombatManager.IsInProgress: Ambergris's Extra Turn only in one): a play or a use is only predicted in a fight.
        if (query is { Name: "IsInProgress", IsProperty: true, Type: "CombatManager" }) return true;
        // The room the run is in (decision #594: Fur Coat's base.Owner.RunState.CurrentMapPoint), where the map shows you: read through the player's run
        // without the run becoming a value (Forbidden), so nothing else of it is in reach.
        if (query is { Name: nameof(MegaCrit.Sts2.Core.Runs.IRunState.CurrentMapPoint), IsProperty: true, Of: QueryValue { Name: nameof(Player.RunState), IsProperty: true, Of: { } runOf } })
            return Evaluate(runOf, context) is Player { RunState.CurrentMapPoint: { } room } ? room : Unknown;
        // The room the fight is in (decision #701: Waterfall Giant's dominion's creature.CombatState?.RunState.CurrentRoom, a CombatRoom whose encounter's slots,
        // weakness and room type set Explosive's amount), on screen: read through the fight's run or a player's without the run becoming a value.
        if (query is { Name: nameof(MegaCrit.Sts2.Core.Runs.IRunState.CurrentRoom), IsProperty: true, Of: QueryValue { Name: nameof(Player.RunState), IsProperty: true, Of: { } roomRunOf } })
            return Evaluate(roomRunOf, context) switch
            {
                MegaCrit.Sts2.Core.Combat.ICombatState { RunState.CurrentRoom: { } fightRoom } => fightRoom,
                Player { RunState.CurrentRoom: { } playerRoom } => playerRoom,
                _ => Unknown,
            };
        var asked = query.Of == null ? null : Evaluate(query.Of, context);
        if (asked == Unknown || asked != null && Forbidden(asked.GetType())) return Unknown;
        var board = context.Board;
        if (asked == ThePlay)
            return query.Name switch
            {
                "Target" => board.Target ?? Unknown,
                "Card" => board.Card,
                "Player" => board.Card.Owner,
                _ => Unknown,
            };
        var arguments = new object?[query.Arguments.Count];
        for (var i = 0; i < arguments.Length; i++)
        {
            arguments[i] = Evaluate(query.Arguments[i], context);
            if (arguments[i] == Unknown) return Unknown;
        }
        // A decimal the code makes from a number (new decimal(2): a monster's 2m).
        if (query is { Of: null, Name: ".ctor", Type: nameof(Decimal) } && arguments is [var whole] && ToNumber(whole) is { } made) return made;
        // Osty.CheckMissingWithAnim: Osty missing or dead (it plays an animation besides; never called).
        if (query.Of == null && query.Name == "CheckMissingWithAnim" && arguments is [Player player]) return player.IsOstyMissing;
        // The card's X (ResolveEnergyXValue, ResolveStarXValue: what the play spends, through the X hooks): what playing it now would
        // spend, as the card play reads it (CardPlays.EnergyOf, StarsOf), the play itself not yet made.
        if (query is { Name: "ResolveEnergyXValue" or "ResolveStarXValue", Arguments.Count: 0 } && ReferenceEquals(asked, board.Card))
            return XValue(board.Card, stars: query.Name == "ResolveStarXValue");
        if (board.PlaysBefore > 0 && LaterPlay(query, asked, arguments, context) is var later && later != Unknown) return later;
        // x is T: x when it's a T, else null.
        if (query.Name == "is" && query.Of != null) return asked != null && IsOfType(asked.GetType(), query.Type) ? asked : null;
        if (query.Of == null && query.Type == "Enumerable") return Linq(query, arguments, context);
        // string's == and != (a monster's slot: SlotName == "first"), null against a text included.
        if (query is { Of: null, Name: "op_Equality" or "op_Inequality", Type: nameof(String) } && arguments is [var leftText, var rightText])
            return Equals(leftText, rightText) == (query.Name == "op_Equality");
        // decimal's operators on numbers (Shared Fate's -EnemyStrengthLoss; Sovereign Blade's Parry above 0; a Blood Potion's share of max HP).
        if (query.Of == null && query.Name is "op_UnaryNegation" or "op_Addition" or "op_Subtraction" or "op_Multiply"
                or "op_Division" or "op_GreaterThan" or "op_GreaterThanOrEqual" or "op_LessThan" or "op_LessThanOrEqual" or "op_Equality" or "op_Inequality")
            return (query.Name, arguments.Select(ToNumber).ToList()) switch
            {
                ("op_UnaryNegation", [{ } only]) => -only,
                ("op_Addition", [{ } left, { } right]) => left + right,
                ("op_Subtraction", [{ } left, { } right]) => left - right,
                ("op_Multiply", [{ } left, { } right]) => left * right,
                ("op_Division", [{ } left, { } right]) when right != 0m => left / right,
                ("op_GreaterThan", [{ } left, { } right]) => left > right,
                ("op_GreaterThanOrEqual", [{ } left, { } right]) => left >= right,
                ("op_LessThan", [{ } left, { } right]) => left < right,
                ("op_LessThanOrEqual", [{ } left, { } right]) => left <= right,
                ("op_Equality", [{ } left, { } right]) => left == right,
                ("op_Inequality", [{ } left, { } right]) => left != right,
                _ => Unknown,
            };
        // Math.Min, Max, Abs over numbers (Dredge's Min(Cards, your hand's room)).
        if (query.Of == null && query.Type == "Math")
            return (query.Name, arguments.Select(ToNumber).ToList()) switch
            {
                ("Min", [{ } left, { } right]) => Math.Min(left, right),
                ("Max", [{ } left, { } right]) => Math.Max(left, right),
                ("Abs", [{ } only]) => Math.Abs(only),
                _ => Unknown,
            };
        // CardPile.GetCards(player, piles): the same piles as the play sees them, the card played in none of them (The Moon's room).
        if (query.Of == null)
            return StaticMember(query, arguments) is var member && query.Name == "GetCards" && member is IEnumerable<CardModel> piles
                ? piles.Where(card => !ReferenceEquals(card, board.Card)).ToList() : member;
        if (asked == null) return Unknown;
        // A list's count where its class keeps it as an interface's (a collection expression's read-only array: an encounter's MonstersWithSlots, decision #701).
        if (query is { Name: "Count", IsProperty: true, Arguments.Count: 0 } && asked is ICollection counted) return (decimal)counted.Count;
        var result = Member(asked, query, arguments);
        // The hand the play sees: the card played has left it (it's in play while its OnPlay runs).
        if (query.Name == "Cards" && asked is CardPile { Type: PileType.Hand } && result is IEnumerable<CardModel> cards)
            return cards.Where(card => !ReferenceEquals(card, board.Card)).ToList();
        return result;
    }

    /// <summary>
    /// On a replay's later play, a query whose answer the earlier plays change: the card's own property over the finished plays
    /// (read from its code), a count or test over CardPlaysFinished, and the arrow tests. Unknown when it's none of those.
    /// </summary>
    private static object? LaterPlay(QueryValue query, object? asked, object?[] arguments, Context context)
    {
        var board = context.Board;
        // The card's own property that reads the finished plays (Ftl.CanDrawCard, Fetch.HasBeenPlayedThisTurn): its code, with them.
        if (query is { IsProperty: true, Of: NamedValue { Name: "this" } } && ReferenceEquals(asked, board.Card)
            && OwnProperty(board.Card.GetType(), query.Name) is { } getter && ReadsFinishedPlays(getter))
            return Holds(getter, context) is { } holds ? holds : Unknown;
        if (query.Of == null && query.Type == "Enumerable" && query.Arguments.Count > 0 && query.Arguments[0].Parts().Any(part => part is QueryValue { Name: "CardPlaysFinished" }))
        {
            // The earlier plays of this card are finished plays of it, by its owner, this turn: what such a query counts.
            var now = Linq(query, arguments, context);
            return query.Name switch
            {
                "Count" when ToNumber(now) is { } count => count + board.PlaysBefore,
                "Any" => true,
                _ => Unknown,
            };
        }
        if (query.Of == null && query.Type == "ArrowCmd" && arguments.Length >= 1 && arguments[0] is Creature target && board.Card.Owner is { } owner)
        {
            // A test a loop of the play ran until it failed (Wrest pulls every arrow of yours out): it fails on the later plays.
            if (query.Name == "CreatureIsImpaledByPlayersArrow" && context.Program.All().OfType<LoopStep>()
                    .Any(loop => loop.While is { Terms: [[{ Holds: true } literal]] } && literal.Test.ToString() == query.ToString()))
                return false;
            if (query.Name is "CreatureIsImpaledByArrow" or "CreatureIsImpaledByPlayersArrow")
            {
                // Each player's copy of Impaled on it, run through its read model (decisions #477, #479): yours counts down with your hits on the earlier
                // plays; a teammate's keeps it Impaled whatever you hit.
                if (SpireQoL.Sim.SimReaders.ImpaledBoard(target, owner.Creature) is not { } impaledBoard) return Unknown;
                var plays = SpireQoL.Sim.SimEngine.PlaysStartingImpaled(impaledBoard, target: 0, byAnyone: query.Name == "CreatureIsImpaledByArrow",
                    SpireQoL.Sim.SimReaders.CostedFacts(board.Card), HitsOnTarget(context), board.PlaysBefore + 1);
                return plays is { } started ? started > board.PlaysBefore : Unknown;
            }
        }
        return Unknown;
    }

    /// <summary>The play's hits on its target, from its attacks: one each with no hit count, else the count's value.</summary>
    private static int HitsOnTarget(Context context)
    {
        var hits = 0;
        foreach (var attack in context.Program.Commands.Where(command => command.Command is { DeclaringType: "DamageCmd", Name: "Attack" } && command.Builder.Contains("Targeting")))
            hits += attack.HitCount == null ? 1 : int.TryParse(attack.HitCount, out var constant) ? constant : Sts2Mods.Core.Game.Sts2State.Var(context.Board.Card, attack.HitCount, fallback: 1);
        return hits;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type, string), ProgramCondition?> Getters = new();

    /// <summary>A bool property of the card's own type (or a base type's), read from its code; null when there's none or it can't be read.</summary>
    private static ProgramCondition? OwnProperty(Type cardType, string name) => Getters.GetOrAdd((cardType, name), key =>
    {
        try { return ProgramReader.ReadProperty(key.Item1, key.Item2, RuntimeCode.Read); }
        catch { return null; }
    });

    private static bool ReadsFinishedPlays(ProgramCondition getter) =>
        getter.Literals.Any(literal => literal.Test.Parts().Any(part => part is QueryValue { Name: "CardPlaysFinished" }));

    /// <summary>The LINQ queries over a collection the evaluator follows (Linq); any other is unknown.</summary>
    private static readonly HashSet<string> LinqKnown = new(StringComparer.Ordinal)
        { "ToList", "ToArray", "AsEnumerable", "Distinct", "DistinctBy", "Any", "All", "Count", "Where", "FirstOrDefault", "LastOrDefault", "Except", "Contains", "OfType", "Take", "Sum" };

    /// <summary>
    /// The LINQ queries in <paramref name="value"/> the evaluator doesn't follow (none: it can count the collection on the board). The card scan
    /// holds a take of cards to them, so a collection the code builds a new way fails the release instead of being counted as your whole hand.
    /// </summary>
    public static IReadOnlyList<string> UnknownQueries(ProgramValue value) =>
        value.Parts().OfType<QueryValue>().Where(query => query is { Of: null, Type: "Enumerable" } && !LinqKnown.Contains(query.Name)).Select(query => query.Name).Distinct().ToList();

    private static object? Linq(QueryValue query, object?[] arguments, Context context)
    {
        if (arguments.Length == 0 || arguments[0] is not IEnumerable source) return Unknown;
        var items = source.Cast<object?>().ToList();
        var predicate = arguments.Length > 1 ? arguments[1] as Closure : null;
        bool? Test(object? item) => predicate == null ? true : Holds(predicate.Lambda.Body, predicate.Context with
        {
            Parameters = new Dictionary<string, object?>(predicate.Context.Parameters) { [predicate.Lambda.Parameter] = item },
        });
        List<object?>? Filtered()
        {
            var kept = new List<object?>();
            foreach (var item in items)
                switch (Test(item))
                {
                    case null: return null;
                    case true: kept.Add(item); break;
                }
            return kept;
        }
        switch (query.Name)
        {
            case "ToList" or "ToArray" or "AsEnumerable" or "Distinct":
                return items;
            case "Any":
                return Filtered() is { } any ? any.Count > 0 : Unknown;
            case "All":
                return Filtered() is { } all ? all.Count == items.Count : Unknown;
            case "Count":
                return Filtered() is { } counted ? (decimal)counted.Count : Unknown;
            case "Where":
                return Filtered() is { } where ? where : Unknown;
            // Each item's value its selector gives, summed (decision #673: Radiate's Sum(..., e => e.Amount)); unknown where one isn't a number.
            case "Sum" when predicate != null:
            {
                if (predicate.Lambda.Body.Literals.ToList() is not [{ Holds: true } summed]) return Unknown;
                var total = 0m;
                foreach (var item in items)
                {
                    if (ToNumber(Evaluate(summed.Test, predicate.Context with
                        {
                            Parameters = new Dictionary<string, object?>(predicate.Context.Parameters) { [predicate.Lambda.Parameter] = item },
                        })) is not { } part) return Unknown;
                    total += part;
                }
                return total;
            }
            // The first item of each key its selector gives (Unmovable's DistinctBy(..., e => e.CardPlay)), in order.
            case "DistinctBy" when predicate != null:
            {
                if (predicate.Lambda.Body.Literals.ToList() is not [{ Holds: true } selector]) return Unknown;
                var keys = new List<object?>();
                var firsts = new List<object?>();
                foreach (var item in items)
                {
                    var key = Evaluate(selector.Test, predicate.Context with
                    {
                        Parameters = new Dictionary<string, object?>(predicate.Context.Parameters) { [predicate.Lambda.Parameter] = item },
                    });
                    if (key == Unknown) return Unknown;
                    if (keys.Any(seen => Equals(seen, key))) continue;
                    keys.Add(key);
                    firsts.Add(item);
                }
                return firsts;
            }
            case "FirstOrDefault":
                // The first of your draw pile's cards is its hidden order (CLAUDE.md, "Only knowable information"): unknown when more
                // than one could be first. Which one is never read; its count and contents are.
                return Filtered() is { } first && !OrderHidden(first) ? first.FirstOrDefault() : Unknown;
            // The last that passes (decision #595: Ovicopter's free slot, LastOrDefault(Encounter.Slots, s => ...)), on the same terms.
            case "LastOrDefault":
                return Filtered() is { } last && !OrderHidden(last) ? last.LastOrDefault() : Unknown;
            case "Except" when arguments.Length > 1 && arguments[1] is IEnumerable others:
            {
                var left = others.Cast<object?>().ToList();
                return items.Where(item => !left.Any(other => ReferenceEquals(other, item))).ToList();
            }
            case "Contains" when arguments.Length > 1:
                return items.Any(item => ReferenceEquals(item, arguments[1]) || item != null && item.Equals(arguments[1])
                                         || ToNumber(item) is { } number && number == ToNumber(arguments[1]));
            case "OfType" when query.GenericArguments.Count == 1:
                return items.Where(item => item != null && IsOfType(item.GetType(), query.GenericArguments[0])).ToList();
            // The first n (Punch of Joy: Take(its shuffled Sadness, Cards)): all of them when there are no more than n; else n of them when
            // they're all alike (which n a shuffle put first is a roll, never read; which of identical cards doesn't matter), unknown otherwise,
            // and unknown when the order is a draw pile's hidden one.
            // Never your draw pile's (Ki Chant: Take(its top cards, Cards)): its order is hidden, and the play may shuffle it first.
            case "Take" when arguments.Length > 1 && ToNumber(arguments[1]) is { } count && !OfDrawPile(query):
                if (count >= items.Count) return items;
                if (count <= 0) return new List<object?>();
                return items.Select(item => item?.GetType()).Distinct().Count() == 1 && !OrderHidden(items) ? items.Take((int)count).ToList() : Unknown;
            default:
                return Unknown;
        }
    }

    /// <summary>The query goes over a draw pile (GetPile of PileType.Draw anywhere in its source).</summary>
    private static bool OfDrawPile(QueryValue query)
    {
        var drawPile = ((int)PileType.Draw).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return query.Arguments.Count > 0 && query.Arguments[0].Parts().Any(part => part is QueryValue { Name: "GetPile" } pile && pile.Parts().Any(inner => inner is ConstantValue constant && constant.ToString() == drawPile))
            || query.Arguments.Count > 0 && query.Arguments[0].Parts().Any(part => part is QueryValue { Name: "DrawPile" });
    }

    /// <summary>Two or more of these are in a draw pile: which comes first is the pile's hidden order.</summary>
    internal static bool OrderHidden(IReadOnlyList<object?> items)
    {
        var inDrawPile = 0;
        foreach (var item in items)
            if (item is CardModel { Pile.Type: PileType.Draw } && ++inDrawPile > 1) return true;
        return false;
    }

    private static bool IsOfType(Type type, string name)
    {
        for (var current = type; current != null; current = current.BaseType)
            if (current.Name == name) return true;
        return type.GetInterfaces().Any(face => face.Name == name);
    }

    /// <summary>A method that only asks (no change, no roll): what the evaluator may call.</summary>
    private static bool OnlyAsks(string name) =>
        name is "Contains" or "HappenedThisTurn" or "HappenedLastPlayerTurn" or "Equals"
        || (name.StartsWith("Is", StringComparison.Ordinal) || name.StartsWith("Has", StringComparison.Ordinal) || name.StartsWith("Can", StringComparison.Ordinal)
            || name.StartsWith("CreatureIs", StringComparison.Ordinal) || name.StartsWith("PlayerHas", StringComparison.Ordinal)
            || name.StartsWith("Get", StringComparison.Ordinal) && name is not ("GetEnumerator" or "GetAwaiter" or "GetResult"));

    /// <summary>
    /// The game's random numbers and the run (its seed): never read, not a property of them nor one that gives one (CLAUDE.md, "Only
    /// knowable information"). By type, so no name of theirs is written here (RngBanTests).
    /// </summary>
    private static bool Forbidden(Type type) =>
        type.Namespace == "MegaCrit.Sts2.Core.Random" || type.Name.Contains("RunState", StringComparison.Ordinal)
        || type.GetInterfaces().Any(face => face.Name.Contains("RunState", StringComparison.Ordinal));

    private const BindingFlags Everything = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;

    private static object? Member(object asked, QueryValue query, object?[] arguments)
    {
        var type = asked.GetType();
        if (query.IsProperty)
        {
            for (var current = type; current != null; current = current.BaseType)
                if (current.GetProperty(query.Name, Everything | BindingFlags.DeclaredOnly) is { GetMethod: not null } property && property.GetIndexParameters().Length == 0)
                    return Forbidden(property.PropertyType) ? Unknown : property.GetValue(asked);
            return Unknown;
        }
        // A field of the object (a monster's own counter: Knowledge Demon's _curseOfKnowledgeCounter), read as a property is.
        if (query.Arguments.Count == 0)
            for (var current = type; current != null; current = current.BaseType)
                if (current.GetField(query.Name, Everything | BindingFlags.DeclaredOnly) is { } field)
                    return Forbidden(field.FieldType) ? Unknown : field.GetValue(asked);
        if (!OnlyAsks(query.Name)) return Unknown;
        return Invoke(type, asked, query, arguments);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Type?> GameTypes = new();

    private static object? StaticMember(QueryValue query, object?[] arguments)
    {
        var type = GameTypes.GetOrAdd(query.Type, name =>
        {
            try { return typeof(CardModel).Assembly.GetTypes().FirstOrDefault(candidate => candidate.Name == name && candidate.Namespace?.StartsWith("MegaCrit", StringComparison.Ordinal) == true); }
            catch { return null; }
        });
        if (type == null || Forbidden(type)) return Unknown;
        if (query.IsProperty)
            return type.GetProperty(query.Name, Everything) is { GetMethod: not null } property && !Forbidden(property.PropertyType) ? property.GetValue(null) : Unknown;
        if (!OnlyAsks(query.Name)) return Unknown;
        return Invoke(type, null, query, arguments);
    }

    /// <summary>
    /// The static field a read of one names ("KnowledgeDemon._curseOfKnowledgeSets": its class's simple name and the field's), where it's a game class's
    /// field set once for good (static readonly) of a type that isn't forbidden; null for any other name.
    /// </summary>
    private static System.Reflection.FieldInfo? FixedStaticField(string name) => StaticFields.GetOrAdd(name, read =>
    {
        var dot = read.LastIndexOf('.');
        if (dot <= 0 || dot == read.Length - 1) return null;
        var owner = GameTypes.GetOrAdd(read[..dot], simple =>
        {
            try { return typeof(CardModel).Assembly.GetTypes().FirstOrDefault(candidate => candidate.Name == simple && candidate.Namespace?.StartsWith("MegaCrit", StringComparison.Ordinal) == true); }
            catch { return null; }
        });
        if (owner == null || Forbidden(owner)) return null;
        return owner.GetField(read[(dot + 1)..], BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { IsInitOnly: true } field
            && !Forbidden(field.FieldType) ? field : null;
    });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Reflection.FieldInfo?> StaticFields = new(StringComparer.Ordinal);

    private static object? Invoke(Type type, object? asked, QueryValue query, object?[] arguments)
    {
        foreach (var method in type.GetMethods(Everything).Where(method => method.Name == query.Name && method.GetParameters().Length == arguments.Length))
        {
            var target = method;
            if (method.IsGenericMethodDefinition)
            {
                if (method.GetGenericArguments().Length != query.GenericArguments.Count) continue;
                var generic = query.GenericArguments.Select(name => GameTypes.GetOrAdd(name, simple =>
                {
                    try { return typeof(CardModel).Assembly.GetTypes().FirstOrDefault(candidate => candidate.Name == simple); }
                    catch { return null; }
                })).ToArray();
                if (generic.Any(found => found == null)) return Unknown;
                target = method.MakeGenericMethod(generic!);
            }
            if (Forbidden(target.ReturnType) || target.GetParameters().Any(parameter => Forbidden(parameter.ParameterType))) return Unknown;
            var parameters = target.GetParameters();
            var converted = new object?[arguments.Length];
            var fits = true;
            for (var i = 0; i < arguments.Length && fits; i++)
                fits = ConvertTo(arguments[i], parameters[i].ParameterType, out converted[i]);
            if (fits) return target.Invoke(asked, converted);
        }
        return Unknown;
    }

    /// <summary>An evaluated argument as the parameter's type: numbers to enums and ints, lists to arrays.</summary>
    private static bool ConvertTo(object? value, Type to, out object? converted)
    {
        converted = value;
        if (value == null) return !to.IsValueType;
        if (to.IsInstanceOfType(value)) return true;
        if (ToNumber(value) is { } number)
        {
            if (to.IsEnum) { converted = Enum.ToObject(to, (long)number); return true; }
            if (to == typeof(int)) { converted = (int)number; return true; }
            if (to == typeof(decimal)) { converted = number; return true; }
            if (to == typeof(bool)) { converted = number != 0m; return true; }
        }
        if (to.IsArray && value is IEnumerable items && to.GetElementType() is { } element)
        {
            var list = items.Cast<object?>().ToList();
            var array = Array.CreateInstance(element, list.Count);
            for (var i = 0; i < list.Count; i++)
            {
                if (!ConvertTo(list[i], element, out var item)) return false;
                array.SetValue(item, i);
            }
            converted = array;
            return true;
        }
        return false;
    }
}