using MegaCrit.Sts2.Core.Entities.Cards;

namespace SpireQoL.Procs.Programs;

/// <summary>
/// The pool a made card whose class its code doesn't name is drawn from (decision #682), read from the value the make adds (MadeCards.Make.Pool): a
/// card factory's roll (CardFactory.GetDistinctForCombat, GetForCombat) of a pool's cards (GetUnlockedCards of a character's CardPool or a
/// ModelDb.CardPool&lt;T&gt;, or every character's pools through a SelectMany), a pick among those (CardSelectCmd.FromChooseACardScreen), their first,
/// a list the code fills with them, or a copy of a card your pick from your hand took (CreateClone). A filter on the cards' type (Where(c =&gt; c.Type ==
/// Attack), a pick's filter) is kept; any other filter is left out, so the pool read holds every card the make can give, and maybe more: a question
/// every card of it answers the same way is settled, never one they don't. No card is named.
/// </summary>
public static class MadePools
{
    /// <summary>Where a part of a pool comes from.</summary>
    public enum From
    {
        /// <summary>The make's player's character's card pool (Owner.Character.CardPool).</summary>
        YourCharacter,
        /// <summary>A pool the code names (ModelDb.CardPool&lt;ColorlessCardPool&gt;()): <see cref="Part.Pool"/>.</summary>
        Named,
        /// <summary>Every character's card pool (UnlockState.CharacterCardPools; a character's pool of a player who isn't the card's owner).</summary>
        EveryCharacter,
        /// <summary>Any card of the game (a copy of a card your pick took: any card your hand can hold).</summary>
        AnyCard,
    }

    /// <summary>One pool the made card can come from, and the card types its code's filter keeps (null: every type).</summary>
    public sealed record Part(From From, string? Pool, IReadOnlyList<CardType>? Types)
    {
        /// <summary>
        /// Every filter its code puts on the pool is read (a type's: <see cref="Types"/>); false where one was left out (a rarity's, a keyword's), so the
        /// pool read holds more cards than the make can give: how many it's sure to have to draw from can't be told (SimCardPool.Least, decision #688).
        /// </summary>
        public bool Whole { get; init; } = true;

        public override string ToString() => From + (Pool != null ? " " + Pool : "") + (Types != null ? " of " + string.Join("/", Types) : "");
    }

    /// <summary>The pools a made card can come from (it's a card of one of them).</summary>
    public sealed record Shape(IReadOnlyList<Part> Parts)
    {
        public override string ToString() => string.Join(" + ", Parts);
    }

    /// <summary>The pool of the cards <paramref name="made"/> gives, as its code reads; null where it can't be read.</summary>
    public static Shape? Read(ProgramValue? made, ModelProgram program)
    {
        var parts = PartsOf(made, program, depth: 0);
        return parts is { Count: > 0 } ? new Shape(parts.Distinct().ToList()) : null;
    }

    private static List<Part>? PartsOf(ProgramValue? value, ModelProgram program, int depth)
    {
        if (depth > 12) return null;
        // A list the code makes and fills itself (Orobic Acid's AddRange of three rolls, Bottled Song's Add of each roll's first): what its fills add.
        var local = value;
        while (local is StoredValue { Value: StoredValue inner }) local = inner;
        if (local is StoredValue { Value: QueryValue { Name: ".ctor" } list } stored && list.Type.StartsWith("List", StringComparison.Ordinal))
        {
            var key = ProgramReader.LocalKey(stored);
            var fills = program.All().OfType<DataStep>().Where(fill => fill.Data == key && fill.Operation is "Add" or "AddRange").ToList();
            return Union(fills.Select(fill => fill.Values is [var added] ? PartsOf(added, program, depth + 1) : null).ToList());
        }
        switch (Unstored(value))
        {
            case WaysValue ways:
                // Each way the code takes, but one giving a card the model itself holds that only the game's tests set (Discovery's _mockSelectedCard).
                return Union(ways.Ways.Where(way => !IsStandIn(way)).Select(way => PartsOf(way.Value, program, depth + 1)).ToList());
            // A pick among the cards offered (a choose-a-card screen; a simple grid of them: Choices Paradox's, decision #686).
            case ResultValue { Command: "CardSelectCmd.FromChooseACardScreen" or "CardSelectCmd.FromSimpleGrid", Arguments: [_, var offered, ..] }:
                return PartsOf(offered, program, depth + 1);
            case QueryValue { Type: "Enumerable", Name: "FirstOrDefault" or "First" or "ToList" or "ToArray", Arguments: [var inner] }:
                return PartsOf(inner, program, depth + 1);
            case QueryValue { Type: "CardFactory", Name: "GetDistinctForCombat" or "GetForCombat", Arguments: [_, var cards, ..] }:
                return PartsOf(cards, program, depth + 1);
            case QueryValue { Type: "Enumerable", Name: "Where", Arguments: [var inner, LambdaValue filter] }:
                return PartsOf(inner, program, depth + 1)?.Select(part => Filtered(part, TypesKept(filter))).ToList();
            case QueryValue { Name: "GetUnlockedCards" or "AllCards", Of: { } pool }:
                return PoolOf(pool) is { } part ? new List<Part> { part } : null;
            case QueryValue { Type: "Enumerable", Name: "SelectMany", Arguments: [var pools, LambdaValue] } when IsEveryCharactersPools(pools):
                return new List<Part> { new(From.EveryCharacter, Pool: null, Types: null) };
            case QueryValue { Name: "CreateClone" or "CreateCloneForPlayer", Of: { } copied } when PickFromHandFilter(copied) is var (picked, filter) && picked:
                return new List<Part> { new(From.AnyCard, Pool: null, filter == null ? null : TypesKept(filter)) };
            default:
                return null;
        }
    }

    /// <summary>Every list's parts, or null when any can't be read.</summary>
    private static List<Part>? Union(IReadOnlyList<List<Part>?> lists) =>
        lists.Count == 0 || lists.Any(list => list == null) ? null : lists.SelectMany(list => list!).ToList();

    private static Part Filtered(Part part, IReadOnlyList<CardType>? kept) =>
        kept == null ? part with { Whole = false } : part with { Types = part.Types == null ? kept : part.Types.Intersect(kept).ToList() };

    /// <summary>
    /// The card types a filter keeps where it's only tests of its card's type (c.Type == Attack; c.Type == Attack || c.Type == Power); null for any
    /// other filter, which this leaves out (the pool read is then every card the unfiltered one holds).
    /// </summary>
    private static IReadOnlyList<CardType>? TypesKept(LambdaValue filter) => TypesKept(filter.Body, filter.Parameter, depth: 0);

    private static IReadOnlyList<CardType>? TypesKept(ProgramCondition condition, string parameter, int depth)
    {
        if (depth > 4) return null;
        var kept = new List<CardType>();
        foreach (var term in condition.Terms)
        {
            // A delegate's returned test, held whole (Dual Wield's (c.Type == Attack || c.Type == Power) ? true : false).
            if (term is [{ Holds: true, Test: ConditionValue inner }])
            {
                if (TypesKept(inner.Condition, parameter, depth + 1) is not { } innerKept) return null;
                kept.AddRange(innerKept);
                continue;
            }
            // The card's type, read where it's tested or kept in a local first (Dual Wield's CardType type = c.Type).
            // c.Type == T holding, or c.Type != T not holding (the compiler's jump past it).
            if (term is not [{ Test: CompareValue { Op: Comparison.Equal or Comparison.NotEqual, Left: var left, Right: ConstantValue { Value: var type } } compare } literal]
                || (compare.Op == Comparison.Equal) != literal.Holds
                || Unstored(left) is not QueryValue { Name: "Type", Of: var typeOf } || NameOf(Unstored(typeOf)) != parameter || !Enum.IsDefined(typeof(CardType), (int)type)) return null;
            kept.Add((CardType)(int)type);
        }
        return kept.Count > 0 ? kept.Distinct().ToList() : null;
    }

    /// <summary>A pool as the code names it: a character's (the card's owner's, else every character's), or one of ModelDb's by its class.</summary>
    private static Part? PoolOf(ProgramValue pool) => Unstored(pool) switch
    {
        QueryValue { Type: "ModelDb", Name: "CardPool", GenericArguments: [var named] } => new Part(From.Named, named, Types: null),
        QueryValue { Name: "CardPool", Of: QueryValue { Name: "Character", Of: var player } } =>
            new Part(IsOwnersPlayer(player) ? From.YourCharacter : From.EveryCharacter, Pool: null, Types: null),
        _ => null,
    };

    /// <summary>The player who owns the card, relic or power (a card's or relic's Owner; a power's Owner.Player: Calamity's, Creative AI's, decision #686).</summary>
    private static bool IsOwnersPlayer(ProgramValue? player) =>
        StepValues.IsOwner(player) || Unstored(player) is QueryValue { Name: "Player", Of: var creature } && StepValues.IsOwner(creature);

    /// <summary>A list of every character's pools (UnlockState.CharacterCardPools, listed: The Lovers', Splash's, yours taken out or not).</summary>
    private static bool IsEveryCharactersPools(ProgramValue pools) => Unstored(pools) switch
    {
        QueryValue { Type: "Enumerable", Name: "ToList", Arguments: [var listed] } => IsEveryCharactersPools(listed),
        QueryValue { Name: "CharacterCardPools" } => true,
        _ => false,
    };

    /// <summary>A card your pick from your hand took (CardSelectCmd.FromHand's, its first), and the filter its pick passes (null: none).</summary>
    private static (bool Picked, LambdaValue? Filter) PickFromHandFilter(ProgramValue copied) => Unstored(copied) switch
    {
        QueryValue { Type: "Enumerable", Name: "FirstOrDefault" or "First", Arguments: [var picked] } => PickFromHandFilter(picked),
        ResultValue { Command: "CardSelectCmd.FromHand" } pick => (true, pick.Arguments.OfType<LambdaValue>().SingleOrDefault()),
        _ => (false, null),
    };

    /// <summary>A way giving a card the model holds, tested there first (Discovery's this._mockSelectedCard() where it isn't null): a stand-in of the game's tests.</summary>
    private static bool IsStandIn((ProgramCondition When, ProgramValue Value) way) =>
        Unstored(way.Value) is QueryValue { Of: NamedValue { Name: "this" } } held && way.When.Literals.Any(literal => literal.Holds && Unstored(literal.Test)?.ToString() == held.ToString());

    /// <summary>A lambda's parameter or a name the code reads, by its name; null for any other value.</summary>
    private static string? NameOf(ProgramValue? value) => value switch
    {
        ParameterValue parameter => parameter.Name,
        NamedValue named => named.Name,
        _ => null,
    };

    private static ProgramValue? Unstored(ProgramValue? value) => value is StoredValue stored ? Unstored(stored.Value) : value;
}
