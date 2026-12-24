using System.Reflection;
using SpireQoL.Procs.Programs;

namespace SpireQoL.Sim;

/// <summary>What a test of an AfterCardEnteredCombat that afflicts the entering card asks of that card (decision #739).</summary>
public enum EnteringTestKind
{
    /// <summary>The card is the listener's owner's (card.Owner == base.Owner.Player).</summary>
    OwnersCard,

    /// <summary>The card has no affliction (card.Affliction == null).</summary>
    NoAffliction,

    /// <summary>The card is of a type (card.Type == CardType.Power).</summary>
    CardType,
}

/// <summary>One test of the entering card, and whether it must hold (false: the test's opposite, card.Type != CardType.Power).</summary>
public sealed record EnteringTest(EnteringTestKind Kind, bool Holds, string? CardType = null);

/// <summary>
/// A listener's AfterCardEnteredCombat whose one command afflicts the card entering the fight (decision #739: HexPower's Hexed, GalvanicPower's Galvanized,
/// VitalSparkPower's Tainted, RingingPower's Ringing, TangledPower's Entangled, SmoggyPower's Smog), read from its code: the affliction's class and the
/// command's tests of the card. A test the reading doesn't follow (Smoggy's question to the fight's log) is in <see cref="UnreadTests"/>, in words.
/// </summary>
public sealed record EnteringAffliction(string Affliction, IReadOnlyList<EnteringTest> Tests, IReadOnlyList<string> UnreadTests);

public static partial class HookReader
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, EnteringAffliction?> EnteringReads = new();

    /// <summary>The installed game's <see cref="EnteringAfflictionOf(Type, Func{MethodBase, List{CodeOp}})"/>, read once a class.</summary>
    public static EnteringAffliction? EnteringAfflictionOf(Type type) => EnteringReads.GetOrAdd(type, listener =>
    {
        try { return EnteringAfflictionOf(listener, RuntimeCode.Read); }
        catch { return new EnteringAffliction("", Array.Empty<EnteringTest>(), new[] { "its AfterCardEnteredCombat couldn't be read" }); }
    });

    /// <summary>
    /// The class's own AfterCardEnteredCombat read as the affliction it gives the entering card (decision #739): every step of its body is
    /// CardCmd.Afflict&lt;T&gt;(card, amount) of the card it's given, and nothing else (as the coverage ledger reads it: AfflictsTheEnteringCardOnly).
    /// Its one Afflict's condition, read literal by literal, is its tests; more than one Afflict, or a condition of more than one way, is unread
    /// whole. Null for a class that doesn't override it or whose body does anything else (the ledger's review covers those). The affliction's amount
    /// isn't read: nothing the simulation follows reads an affliction's amount (the powers' effects read their own).
    /// </summary>
    public static EnteringAffliction? EnteringAfflictionOf(Type type, Func<MethodBase, List<CodeOp>> read)
    {
        if (type.GetMethod(nameof(MegaCrit.Sts2.Core.Models.AbstractModel.AfterCardEnteredCombat), Declared) == null) return null;
        ModelProgram program;
        try { program = ProgramReader.Read(type, read, "AfterCardEnteredCombat"); }
        catch (InvalidOperationException) { return null; }
        if (program.Unknowns.Any()) return null;
        var steps = program.All().ToList();
        static bool AfflictsTheCard(ProgramStep step) => step is CommandStep { Command.FullName: "CardCmd.Afflict" } command
            && command.Values.Count > 0 && StepValues.Unstored(command.Values[0]) is ParameterValue { Name: "card" } or NamedValue { Name: "card" };
        if (steps.Count == 0 || !steps.All(AfflictsTheCard)) return null;
        if (steps is not [CommandStep { Command.GenericArguments: [var affliction] } only])
            return new EnteringAffliction("", Array.Empty<EnteringTest>(), new[] { "more than one CardCmd.Afflict of the entering card" });
        var game = GameAssemblyOf(type);
        var tests = new List<EnteringTest>();
        var unread = new List<string>();
        if (only.Condition is { IsAlways: false } condition)
        {
            if (condition.Terms is not [var literals])
                return new EnteringAffliction(affliction, tests, new[] { $"its test of the entering card has {condition.Terms.Count} ways" });
            foreach (var literal in literals)
                if (EnteringTestOf(literal, game) is { } test) tests.Add(test);
                else unread.Add(literal.Test.ToString());
        }
        return new EnteringAffliction(affliction, tests, unread);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool> EnteringChanges = new();

    /// <summary>The installed game's <see cref="ChangesTheEnteringCardOnly(Type, Func{MethodBase, List{CodeOp}})"/>, read once a class.</summary>
    public static bool ChangesTheEnteringCardOnly(Type type) => EnteringChanges.GetOrAdd(type, listener =>
    {
        try { return ChangesTheEnteringCardOnly(listener, RuntimeCode.Read); }
        catch { return false; }
    });

    /// <summary>
    /// The class's own AfterCardEnteredCombat changes the card it's given and nothing else (decision #903): every step is a keyword put on that card
    /// (CardCmd.ApplyKeyword(card, ...): Ghost Seed's Ethereal on a Basic Strike or Defend) or a store the reader follows on it (its replays: Sword Sage's
    /// on a Sovereign Blade). Such a hook can be run on a copy of a card, which leaves the fight as it is (SimAdapter.AsItEntersTheFight).
    /// </summary>
    public static bool ChangesTheEnteringCardOnly(Type type, Func<MethodBase, List<CodeOp>> read)
    {
        if (type.GetMethod(nameof(MegaCrit.Sts2.Core.Models.AbstractModel.AfterCardEnteredCombat), Declared) == null) return false;
        ModelProgram program;
        try { program = ProgramReader.Read(type, read, "AfterCardEnteredCombat"); }
        catch (InvalidOperationException) { return false; }
        static bool IsCard(ProgramValue? value) => StepValues.Unstored(value) switch
        {
            ParameterValue { Name: "card" } or NamedValue { Name: "card" } => true,
            QueryValue { Name: "is", Of: { } cast } => IsCard(cast),
            _ => false,
        };
        var steps = program.All().ToList();
        return steps.Count > 0 && !program.Unknowns.Any() && steps.All(step => step switch
        {
            CommandStep { Command.FullName: "CardCmd.ApplyKeyword", Values: [var card, ..] } => IsCard(card),
            OtherStoreStep store => IsCard(store.On),
            _ => false,
        });
    }

    /// <summary>One literal of the Afflict's condition as a test of the entering card, or null where it isn't one the reading follows.</summary>
    private static EnteringTest? EnteringTestOf(ConditionLiteral literal, Assembly game)
    {
        static bool IsCard(ProgramValue? value) => StepValues.Unstored(value) is ParameterValue { Name: "card" } or NamedValue { Name: "card" };
        static bool IsCardQuery(ProgramValue? value, string name) => StepValues.Unstored(value) is QueryValue { Name: var asked, Of: var queried } && asked == name && IsCard(queried);
        // The listener's owner's player: a power's base.Owner.Player, a relic's base.Owner.
        static bool IsListenersOwner(ProgramValue? value) => StepValues.Unstored(value) switch
        {
            QueryValue { Name: "Player", Of: QueryValue { Name: "Owner", Of: NamedValue { Name: "this" } } } => true,
            QueryValue { Name: "Owner", Of: NamedValue { Name: "this" }, Type: "RelicModel" } => true,
            _ => false,
        };
        switch (literal.Test)
        {
            // card.Affliction, tested as there or not (the code's `card.Affliction == null` read as a reference test).
            case var tested when IsCardQuery(tested, "Affliction"):
                return new EnteringTest(EnteringTestKind.NoAffliction, Holds: !literal.Holds);
            case CompareValue { Operator: Comparison.Equal or Comparison.NotEqual } compare:
            {
                var equal = (compare.Operator == Comparison.Equal) == literal.Holds;
                var (left, right) = (StepValues.Unstored(compare.Left), StepValues.Unstored(compare.Right));
                if (IsCardQuery(left, "Affliction") && right is NullValue || IsCardQuery(right, "Affliction") && left is NullValue)
                    return new EnteringTest(EnteringTestKind.NoAffliction, Holds: equal);
                if (IsCardQuery(left, "Owner") && IsListenersOwner(right) || IsCardQuery(right, "Owner") && IsListenersOwner(left))
                    return new EnteringTest(EnteringTestKind.OwnersCard, Holds: equal);
                if ((IsCardQuery(left, "Type") ? right : IsCardQuery(right, "Type") ? left : null) is ConstantValue typeValue
                    && EnumName(game, "CardType", typeValue.Value) is { } typeName)
                    return new EnteringTest(EnteringTestKind.CardType, Holds: equal, CardType: typeName);
                return null;
            }
            default:
                return null;
        }
    }
}
