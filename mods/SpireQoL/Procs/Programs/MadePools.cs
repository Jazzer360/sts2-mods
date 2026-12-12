using MegaCrit.Sts2.Core.Entities.Cards;

namespace SpireQoL.Procs.Programs;

/// <summary>
/// The pool a made card whose class its code doesn't name is drawn from (decision #682), read from the value the make adds (MadeCards.Make.Pool): a
/// card factory's roll (CardFactory.GetDistinctForCombat, GetForCombat) of a pool's cards (GetUnlockedCards of a character's CardPool or a
/// ModelDb.CardPool&lt;T&gt;, or every character's pools through a SelectMany), a pick among those (CardSelectCmd.FromChooseACardScreen), their first,
/// a list the code fills with them or an array it fills element by element (decision #696), or a copy of a card your pick from your hand took (CreateClone). A filter on the cards' type (Where(c =&gt; c.Type ==
/// Attack), a pick's filter) or their rarity (Where(c =&gt; c.Rarity == Common), decision #689) is kept; any other filter is left out, so the pool read holds every card the make can give, and maybe more: a question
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
        /// <summary>
        /// A static list of cards the game keeps, by its class and property (<see cref="Part.Pool"/>: "TarotCards.All", beta's Tarot cards that Mythic Form
        /// picks among, decision #692); rolled with Rng.NextItem, not a card factory, so no combat filter of the factory's.
        /// </summary>
        Listed,
    }

    /// <summary>One pool the made card can come from, and the card types its code's filter keeps (null: every type).</summary>
    public sealed record Part(From From, string? Pool, IReadOnlyList<CardType>? Types)
    {
        /// <summary>
        /// The card rarities its code's filter keeps (null: every rarity): a filter testing only the card's rarity (Hello World's c.Rarity == Common;
        /// Call of the Void's every rarity but Basic and Ancient), decision #689.
        /// </summary>
        public IReadOnlyList<CardRarity>? Rarities { get; init; }

        /// <summary>
        /// Every filter its code puts on the pool is read (a type's: <see cref="Types"/>; a rarity's: <see cref="Rarities"/>); false where one was left out
        /// (a keyword's, a tag's), so the pool read holds more cards than the make can give: how many it's sure to have to draw from can't be told
        /// (SimCardPool.Least, decision #688).
        /// </summary>
        public bool Whole { get; init; } = true;

        public override string ToString() => From + (Pool != null ? " " + Pool : "") + (Types != null ? " of " + string.Join("/", Types) : "")
            + (Rarities != null ? " rarity " + string.Join("/", Rarities) : "");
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
        // An array the code makes empty and fills element by element (Call of the Void's array[i] = First(GetDistinctForCombat(...)) each round, decision #696):
        // what its items set give, read as a list's fills are. None read, or one that can't be: not read.
        if (local is StoredValue { Value: ArrayValue { Items.Count: 0 } } array)
        {
            var key = ProgramReader.LocalKey(array);
            var sets = program.All().OfType<DataStep>().Where(fill => fill.Data == key && fill.Operation == ProgramReader.ArraySet).ToList();
            return Union(sets.Select(fill => fill.Values is [_, var item] ? PartsOf(item, program, depth + 1) : null).ToList());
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
            case QueryValue { Type: "Enumerable", Name: "Where", Arguments: [var inner, var filtering] } when LambdaOf(filtering) is { } filter:
                return PartsOf(inner, program, depth + 1)?.Select(part => Filtered(part, filter)).ToList();
            // A card of a model the code picks (combatState.CreateCard(model, player): Mythic Form's), and an item a random pick takes from a list
            // (Rng.NextItem(items)), decision #692.
            case QueryValue { Name: "CreateCard", Arguments: [var model, _] } when model is not ParameterValue:
                return PartsOf(model, program, depth + 1);
            case QueryValue { Name: "NextItem", Arguments: [var items] }:
                return PartsOf(items, program, depth + 1);
            // A static list of cards the game keeps (TarotCards.All, beta's), decision #692.
            case QueryValue { Type: "TarotCards", Name: "All" }:
                return new List<Part> { new(From.Listed, "TarotCards.All", Types: null) };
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

    /// <summary>
    /// A filter as the code passes it: a lambda, or the compiler's cached delegate (a way taking the cached static field &lt;&gt;9__N where it's set, the
    /// lambda where it isn't: Mythic Form's, decision #692), the lambda then. Null for anything else.
    /// </summary>
    private static LambdaValue? LambdaOf(ProgramValue? value) => Unstored(value) switch
    {
        LambdaValue lambda => lambda,
        WaysValue ways when ways.Ways.Select(way => Unstored(way.Value)).OfType<LambdaValue>().ToList() is [var only]
            && ways.Ways.All(way => Unstored(way.Value) is LambdaValue || Unstored(way.Value)?.ToString()?.StartsWith("<>9__", StringComparison.Ordinal) == true) => only,
        _ => null,
    };

    /// <summary>Every list's parts, or null when any can't be read.</summary>
    private static List<Part>? Union(IReadOnlyList<List<Part>?> lists) =>
        lists.Count == 0 || lists.Any(list => list == null) ? null : lists.SelectMany(list => list!).ToList();

    /// <summary>A part with a Where's filter on it: the types or the rarities it keeps where it tests only those, else the part not read whole.</summary>
    private static Part Filtered(Part part, LambdaValue filter)
    {
        // The run's own test of the card (c.IsAllowedInRun(runState): its multiplayer constraint and Blitz's, decision #692), which a pool's fewest cards
        // already take out (SimAdapter.LeastOf asks both constraints and Blitz's test): the part as it is.
        if (filter.Body.Terms is [[{ Holds: true, Test: QueryValue { Name: "IsAllowedInRun", Of: var tested } }]] && NameOf(Unstored(tested)) == filter.Parameter) return part;
        if (TypesKept(filter) is { } types) return part with { Types = part.Types == null ? types : part.Types.Intersect(types).ToList() };
        if (RaritiesKept(filter) is { } rarities) return part with { Rarities = part.Rarities == null ? rarities : part.Rarities.Intersect(rarities).ToList() };
        return part with { Whole = false };
    }

    /// <summary>
    /// The card types a filter keeps where it's only tests of its card's type (c.Type == Attack; c.Type == Attack || c.Type == Power); null for any
    /// other filter, which this leaves out (the pool read is then every card the unfiltered one holds).
    /// </summary>
    private static IReadOnlyList<CardType>? TypesKept(LambdaValue filter) =>
        Kept(filter.Body, filter.Parameter, "Type", typeof(CardType), depth: 0)?.Select(type => (CardType)type).ToList();

    /// <summary>
    /// The card rarities a filter keeps where it's only tests of its card's rarity (decision #689): Hello World's c.Rarity == Common, or Call of the Void's
    /// test that the rarity is neither Basic nor Ancient (every other rarity kept). Null for any other filter.
    /// </summary>
    private static IReadOnlyList<CardRarity>? RaritiesKept(LambdaValue filter) =>
        Kept(filter.Body, filter.Parameter, "Rarity", typeof(CardRarity), depth: 0)?.Select(rarity => (CardRarity)rarity).ToList();

    /// <summary>
    /// The values of the card's <paramref name="property"/> (an enum's) a filter keeps where it's only tests of that property: an or of equalities, or a
    /// test that it's none of an or's (its negation: the rarity neither Basic nor Ancient, every other value kept). Null for any other test.
    /// </summary>
    private static IReadOnlyList<int>? Kept(ProgramCondition condition, string parameter, string property, Type values, int depth)
    {
        if (depth > 4) return null;
        var kept = new List<int>();
        foreach (var term in condition.Terms)
        {
            // A delegate's returned test, held whole (Dual Wield's (c.Type == Attack || c.Type == Power) ? true : false).
            if (term is [{ Holds: true, Test: ConditionValue inner }])
            {
                if (Kept(inner.Condition, parameter, property, values, depth + 1) is not { } innerKept) return null;
                kept.AddRange(innerKept);
                continue;
            }
            // A test that the value is none of an or's (Call of the Void's (rarity == Basic || rarity == Ancient) == false): every other value kept.
            if (term is [{ Test: CompareValue { Operator: Comparison.Equal or Comparison.NotEqual, Left: ConditionValue negated, Right: ConstantValue { Value: var flag } } negation } held]
                && (flag == 0) == ((negation.Operator == Comparison.Equal) == held.Holds))
            {
                if (Kept(negated.Condition, parameter, property, values, depth + 1) is not { } excluded) return null;
                kept.AddRange(Enum.GetValues(values).Cast<object>().Select(value => Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture)).Where(value => !excluded.Contains(value)));
                continue;
            }
            // The card's property, read where it's tested or kept in a local first (Dual Wield's CardType type = c.Type, Call of the Void's rarity).
            // c.Type == T holding, or c.Type != T not holding (the compiler's jump past it).
            if (term is not [{ Test: CompareValue { Operator: Comparison.Equal or Comparison.NotEqual, Left: var left, Right: ConstantValue { Value: var value } } compare } literal]
                || (compare.Operator == Comparison.Equal) != literal.Holds
                || Unstored(left) is not QueryValue { Name: var name, Of: var tested } || name != property || NameOf(Unstored(tested)) != parameter
                || value is < int.MinValue or > int.MaxValue || !Enum.IsDefined(values, (int)value)) return null;
            kept.Add((int)value);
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
