using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;

namespace SpireQoL.Procs.Programs;

/// <summary>
/// The cards a play makes, read from its program (decision #194): each step that adds made cards to a pile
/// (CardPileCmd.AddGeneratedCardToCombat, AddGeneratedCardsToCombat, AddToCombatAndPreview), a forge (ForgeCmd.Forge: the Sovereign Blade),
/// and a card the played card turns into after its play (CardModel.TransformIntoAfterPlay: Mourning Blow). Each make is read from its
/// own arguments: how many one call makes, the card it makes when the code names it, whose pile it goes to, who makes it (whose
/// created-card hooks hear it: Hook.AfterCardGeneratedForCombat's creator) and the pile. No card is named.
/// </summary>
public static class MadeCards
{
    /// <summary>How a make step makes its cards.</summary>
    public enum Way
    {
        /// <summary>A command adding the cards to a pile.</summary>
        Added,
        /// <summary>A forge: a Sovereign Blade into your hand when you have none (ForgeCmd.Forge).</summary>
        Forged,
        /// <summary>The played card turns into it once its last play is over (CardModel.TransformIntoAfterPlay, CardCmd.Transform).</summary>
        AfterPlay,
    }

    /// <summary>One make of the play.</summary>
    /// <param name="Found">The step, its condition and the loops it's in (for a card it turns into: none).</param>
    /// <param name="PerCall">How many one call makes (a value on the board); null: one, or the rounds of <paramref name="FilledBy"/>.</param>
    /// <param name="FilledBy">The loop that filled the list the call adds (Crash Landing's Debris, Shiv.CreateInHand's Shivs).</param>
    /// <param name="Card">The made card's class, when the code names it (CreateCard&lt;Dazed&gt;, a clone of the card, Soul.Create); null: a roll or a pick.</param>
    /// <param name="For">Whose pile it goes to (a player value of the code); null: the card's owner.</param>
    /// <param name="Creator">Who makes it (the command's creator argument); null: whose pile it goes to.</param>
    /// <param name="Pile">The pile it goes to; null when the code doesn't write it as a constant there.</param>
    public sealed record Make(CardEffects.Found? Found, Way By, ProgramValue? PerCall, LoopStep? FilledBy, string? Card, ProgramValue? For, ProgramValue? Creator, PileType? Pile)
    {
        /// <summary>
        /// The pool its card is drawn from where its code doesn't name its class (<see cref="Card"/> null: a roll, a pick among rolled cards, a copy of a card
        /// your pick took), as MadePools reads it (decision #682); null where it isn't read, or its class is named.
        /// </summary>
        public MadePools.Shape? Pool { get; init; }

        /// <summary>
        /// Where in its pile it goes (the command's position argument: CardPileCmd.Add's Bottom, Top or Random, Bottom where the code leaves it out);
        /// null where the code doesn't write it as a constant there (decision #814).
        /// </summary>
        public CardPilePosition? Position { get; init; } = CardPilePosition.Bottom;

        /// <summary>Its card is a copy of the card played (CreateClone or CreateCloneForPlayer of this: Anger's, Outrage's), its keywords, upgrade and enchantment kept.</summary>
        public bool Cloned { get; init; }

        /// <summary>The value its count reads (its own count, or the bound of the loop that filled its list): your hand's room, the cards a take took.</summary>
        public ProgramValue? CountValue => PerCall ?? (FilledBy?.While is { Terms: [[{ Test: CompareValue { Operator: Comparison.Less or Comparison.LessOrEqual } bound }]] } ? bound.Right : null);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<Make>> Cache = new();

    /// <summary>The makes of the card's play, in its code's order.</summary>
    public static IReadOnlyList<Make> Of(Type cardType) => Cache.GetOrAdd(cardType, type => Of(CardPrograms.Of(type), type));

    private static readonly HashSet<string> AddCommands = new() { "AddGeneratedCardToCombat", "AddGeneratedCardsToCombat", "AddToCombatAndPreview" };

    /// <summary>Is the command one that makes cards (a make's step)?</summary>
    public static bool Makes(CommandStep command) =>
        command.Command.DeclaringType == "CardPileCmd" && AddCommands.Contains(command.Command.Name) || command.Command is { DeclaringType: "ForgeCmd", Name: "Forge" };

    public static IReadOnlyList<Make> Of(ModelProgram program, Type cardType)
    {
        var makes = new List<Make>();
        var named = new HashSet<string>();
        foreach (var found in CardEffects.Find(program, Makes))
        {
            var make = Read(found, cardType, program);
            makes.Add(make);
            if (make.Card != null) named.Add(make.Card);
        }
        // A card the played card turns into after its play (it sets TransformIntoAfterPlay to a card it makes, which no command adds).
        if (CardCode.Calls(cardType, "CardModel", "set_TransformIntoAfterPlay"))
            foreach (var create in program.All().OfType<CreateStep>().Where(create => !named.Contains(create.Card)).DistinctBy(create => create.Card))
                makes.Add(new Make(Found: null, Way.AfterPlay, PerCall: null, FilledBy: null, create.Card, For: null, Creator: null, Pile: null));
        return makes;
    }

    private static Make Read(CardEffects.Found found, Type cardType, ModelProgram program)
    {
        var command = found.Command;
        ProgramValue? Value(int index) => index < command.Values.Count ? Unstored(command.Values[index]) : null;
        if (command.Command.DeclaringType == "ForgeCmd")
            return new Make(found, Way.Forged, PerCall: null, FilledBy: null, Card: nameof(MegaCrit.Sts2.Core.Models.Cards.SovereignBlade), For: null, Creator: null, PileType.Hand);
        if (command.Command.Name == "AddToCombatAndPreview")
        {
            // AddToCombatAndPreview<T>(target, pile, count, creator): count of T made for the target's player, each through AddGeneratedCardToCombat.
            var target = Value(0);
            var previewed = command.Command.GenericArguments.Count > 0 ? command.Command.GenericArguments[0] : null;
            return new Make(found, Way.Added, Value(2), FilledBy: null, previewed, target is QueryValue { Name: "Creature" } creature ? creature.Of : target, Value(3), PileOf(Value(1)))
                { Position = PositionOf(command, index: 4) };
        }
        var made = Value(0);
        var single = command.Command.Name == "AddGeneratedCardToCombat";
        // What the made card is, and whose: a card the code makes (CreateCard<T>(player), a clone, Soul.Create(player, count)), a card factory's
        // cards for a player, or a loop's item over one of those.
        var source = made is NamedValue { Name: "each" } && found.Loops.Count > 0 && found.Loops[^1].Items is { } items ? Unstored(items) : made;
        var maker = source?.Parts().OfType<QueryValue>().FirstOrDefault(value => value.Name is "CreateCard" or "CreateClone" or "CreateCloneForPlayer" or "Create" or "GetForCombat" or "GetDistinctForCombat");
        string? card = maker switch
        {
            { Name: "CreateCard", GenericArguments: [var type] } => type,
            { Name: "CreateClone" or "CreateCloneForPlayer", Of: NamedValue { Name: "this" } } => cardType.Name,
            { Name: "Create", Type: var owner } when owner != "CombatState" => owner,
            _ => null,
        };
        ProgramValue? whose = maker switch
        {
            { Name: "CreateCloneForPlayer", Arguments: [var player, ..] } => player,
            { Name: "CreateCard" or "Create" or "GetForCombat" or "GetDistinctForCombat", Arguments: [var player, ..] } => player,
            _ => null,
        };
        ProgramValue? perCall = null;
        LoopStep? filledBy = null;
        if (!single)
        {
            perCall = maker is { Name: "Create", Arguments.Count: >= 2 } create && source == made ? create.Arguments[1] : ProgramEvaluator.FactoryCount(made);
            // A list a loop filled with the cards it made (Crash Landing's Debris, Shiv.CreateInHand's Shivs): that loop's rounds, its card the one it made.
            if (perCall == null && found.LoopBefore is { } loop && new ModelProgram("", loop.Body).All().OfType<CreateStep>().ToList() is { Count: > 0 } creates
                && creates.Select(create => create.Card).Distinct().ToList() is [var filled])
            {
                filledBy = loop;
                card ??= filled;
                // Whose they are: the player each was made for (CreateCard<T>(owner): Self-Deprecate's Joy for each teammate, Shiv.CreateInHand's owner).
                if (maker == null && creates[0].Values is [var owner, ..]) whose = Unstored(owner);
            }
            // A list the code made and filled before the call (Orobic Acid's three AddRanges of a factory's one, Bottled Song's Add in a loop over its three
            // melody tags): what its fills add up to (decision #339).
            if (perCall == null && filledBy == null && command.Values.Count > 0 && command.Values[0] is StoredValue list)
            {
                perCall = FillsOf(list, program, command.Offset);
                whose ??= FilledFor(list, program, command.Offset);
            }
        }
        return new Make(found, Way.Added, perCall, filledBy, card, whose, Value(2), PileOf(Value(1)))
        {
            Pool = card == null ? MadePools.Read(ReferenceEquals(source, made) && command.Values.Count > 0 ? command.Values[0] : source, program) : null,
            Position = PositionOf(command, index: 3),
            Cloned = maker is { Name: "CreateClone" or "CreateCloneForPlayer", Of: NamedValue { Name: "this" } },
        };
    }

    /// <summary>
    /// How many cards the fills of a list the code made itself put in it before <paramref name="before"/> (its DataSteps: ProgramReader.LocalKey), as a value
    /// of the code: each Add one, each AddRange a card factory's count (ProgramEvaluator.FactoryCount), times the rounds of each loop it's in (a counter's
    /// bound: i &lt; n, an array's length). An Add on its card being there (Bottled Song's `if (cardModel != null)` of a factory's FirstOrDefault) counts
    /// one, as a factory's count is taken as what it makes. Null when there's none, or any fill's count, its condition or a loop's rounds can't be read.
    /// </summary>
    private static ProgramValue? FillsOf(StoredValue list, ModelProgram program, int before)
    {
        var key = ProgramReader.LocalKey(list);
        ProgramValue? total = null;
        var readable = true;
        void Walk(IEnumerable<ProgramStep> steps, ProgramValue? rounds)
        {
            foreach (var step in steps)
            {
                if (step.Offset >= before) return;
                switch (step)
                {
                    case DataStep fill when fill.Data == key:
                        var count = FillCount(fill);
                        if (count == null || rounds == null) readable = false;
                        else total = total == null ? Times(count, rounds) : new ArithmeticValue("add", total, Times(count, rounds));
                        break;
                    case LoopStep loop:
                        Walk(loop.Body, rounds == null || LoopRounds(loop) is not { } inner ? null : Times(rounds, inner));
                        break;
                }
            }
        }
        Walk(program.Steps, new ConstantValue(1));
        return readable ? total : null;
    }

    /// <summary>The player the factories a list is filled from make their cards for (GetDistinctForCombat(player, ...): the drinker's, Orobic Acid); null where they aren't one.</summary>
    private static ProgramValue? FilledFor(StoredValue list, ModelProgram program, int before)
    {
        var key = ProgramReader.LocalKey(list);
        var players = program.All().OfType<DataStep>().Where(fill => fill.Offset < before && fill.Data == key).SelectMany(fill => fill.Values).SelectMany(value => value.Parts())
            .OfType<QueryValue>().Where(value => value is { Name: "GetForCombat" or "GetDistinctForCombat", Arguments.Count: > 0 }).Select(value => Unstored(value.Arguments[0]))
            .OfType<ProgramValue>().GroupBy(player => player.ToString()).ToList();
        return players is [var only] ? only.First() : null;
    }

    private static ProgramValue Times(ProgramValue count, ProgramValue rounds) =>
        rounds is ConstantValue { Value: 1 } ? count : count is ConstantValue { Value: 1 } ? rounds : new ArithmeticValue("mul", count, rounds);

    /// <summary>One fill's cards: an Add's one (always, or on its card being there), an AddRange's factory count; null for any other.</summary>
    private static ProgramValue? FillCount(DataStep fill)
    {
        if (fill.Values is not [var added]) return null;
        if (fill.Operation == "AddRange") return fill.Condition is null || fill.Condition.IsAlways ? ProgramEvaluator.FactoryCount(added) : null;
        if (fill.Operation != "Add") return null;
        if (fill.Condition is null || fill.Condition.IsAlways) return new ConstantValue(1);
        var item = Unstored(added);
        // The same local (where it was stored), or the same value as the code reads it.
        bool IsItem(ProgramValue value) => value is StoredValue stored && added is StoredValue local
            ? stored.Offset == local.Offset && stored.Name == local.Name
            : Unstored(value)?.ToString() == item?.ToString();
        // Its card being there, a factory's card (FirstOrDefault of one): holds as the factory's count is taken.
        var factoryCard = item is QueryValue { Name: "FirstOrDefault", Arguments: [var factory] } && ProgramEvaluator.FactoryCount(factory) != null;
        return factoryCard && fill.Condition.Terms is [var only] && only.All(literal =>
            literal.Holds && IsItem(literal.Test)
            || literal.Test is CompareValue { Left: var left, Right: NullValue } compare && IsItem(left) && (compare.Operator == Comparison.NotEqual) == literal.Holds)
            ? new ConstantValue(1) : null;
    }

    /// <summary>A loop's rounds as a value of the code: a counter's bound (i &lt; n, i &lt;= n), else null.</summary>
    private static ProgramValue? LoopRounds(LoopStep loop) =>
        loop.While is { Terms: [[{ Holds: true, Test: CompareValue { Operator: Comparison.Less or Comparison.LessOrEqual } bound }]] }
            ? bound.Operator == Comparison.LessOrEqual ? new ArithmeticValue("add", bound.Right, new ConstantValue(1)) : bound.Right
            : null;


    /// <summary>What a card's makes give on the board before its play, its own (the ones it makes as their creator): for the card scan and your hand after.</summary>
    /// <param name="Made">Every card it makes.</param>
    /// <param name="IntoYourHand">Of those, the ones into your hand.</param>
    /// <param name="Unread">A make whose count can't be read on the board.</param>
    public sealed record OnBoard(int Made, int IntoYourHand, bool Forged, bool Unread);

    /// <summary>
    /// The card's makes on the board, as one play of it now would make them: each make's count (CountOn), times the players of your side it
    /// makes them for when you're their creator (Glimpse Beyond's Souls for each; Blade Symphony's Shivs are each player's own); a forge's
    /// blade when you have none outside your exhaust pile (ForgeCmd.Forge); a card it turns into, one.
    /// </summary>
    public static OnBoard Summary(CardModel card)
    {
        var type = card.GetType();
        var program = CardPrograms.Of(type);
        var board = new ProgramBoard(card);
        int made = 0, intoHand = 0;
        bool forged = false, unread = false;
        foreach (var make in Of(type))
        {
            int count;
            if (make.By == Way.Forged)
            {
                forged = !HasBlade(card);
                count = forged ? 1 : 0;
            }
            else if (make.By == Way.AfterPlay) count = 1;
            else
            {
                // A count only the board gives that this board can't (the game's template card: your hand, your X) makes one.
                count = (CountOn(make, board, program) ?? 1) * PlayersByYou(make, board, program);
                unread |= !CountReadable(make);
            }
            made += count;
            if (IntoHand(make) && (make.For == null || StepValues.IsOwner(make.For) || make.By == Way.Forged)) intoHand += count;
        }
        return new OnBoard(made, intoHand, forged, unread);
    }

    /// <summary>
    /// The make's count can be read from its code: its count argument has nothing the reader couldn't follow or only a command's result gives,
    /// and the loop that filled its list goes round a readable number of times (CardEffects.RoundsReadable, or over a card value).
    /// </summary>
    public static bool CountReadable(Make make)
    {
        if (make.PerCall is { } perCall) return !perCall.Parts().Any(part => part is UnknownValue or ResultValue);
        return make.FilledBy is not { } loop || CardEffects.RoundsReadable(loop) || loop.Over is not ("?" or "") && !loop.Over.StartsWith("each of", StringComparison.Ordinal);
    }

    /// <summary>The players of your side a make in a loop over them makes cards for, as their creator: all of them when you are, else only you.</summary>
    private static int PlayersByYou(Make make, ProgramBoard board, ModelProgram program)
    {
        if (make.Found?.Loops.LastOrDefault(CardEffects.OverYourSide) is not { Items: { } players } || !StepValues.IsOwner(make.Creator) || board.Model is not { IsCanonical: false }) return 1;
        return ProgramEvaluator.Items(players, board, program)?.Count ?? 1;
    }

    /// <summary>
    /// The card's owner has a Sovereign Blade in the fight outside the exhaust pile: a forge makes none then (ForgeCmd.Forge only adds
    /// damage). The game's template card (no owner) has none.
    /// </summary>
    public static bool HasBlade(AbstractModel model)
    {
        return !model.IsCanonical && BoardCounts.OwnerOf(model) is { } owner && HasBlade(owner);
    }

    /// <summary>The player has a Sovereign Blade in the fight outside the exhaust pile: a forge of theirs makes none then.</summary>
    public static bool HasBlade(MegaCrit.Sts2.Core.Entities.Players.Player owner)
    {
        try
        {
            return owner.PlayerCombatState?.AllCards.Any(other => other is MegaCrit.Sts2.Core.Models.Cards.SovereignBlade && !other.IsDupe && other.Pile?.Type != PileType.Exhaust) ?? true;
        }
        catch
        {
            return true;
        }
    }

    private static PileType? PileOf(ProgramValue? value) => value is ConstantValue { Value: var pile } ? (PileType)(int)pile : null;

    /// <summary>A make command's position argument at <paramref name="index"/>: Bottom where the code leaves it out (its default), null where it isn't a constant.</summary>
    private static CardPilePosition? PositionOf(CommandStep command, int index)
    {
        if (index >= command.Values.Count) return CardPilePosition.Bottom;
        return Unstored(command.Values[index]) is ConstantValue { Value: var position } ? (CardPilePosition)(int)Convert.ToInt64(position, System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    private static ProgramValue? Unstored(ProgramValue? value) => value is StoredValue stored ? Unstored(stored.Value) : value;

    /// <summary>How many cards one round of the make makes on the board (its loops' rounds aren't in it); null when its count can't be read.</summary>
    public static int? PerRound(Make make, ProgramBoard board, ModelProgram program)
    {
        if (make.FilledBy != null) return ProgramEvaluator.Rounds(make.FilledBy, board, program);
        if (make.PerCall == null) return 1;
        return ProgramEvaluator.Number(make.PerCall, board, program) is { } count ? Math.Max(0, (int)count) : null;
    }

    /// <summary>How many cards the make makes on the board: one round's times the rounds of its loops but the ones over your side; null when it can't be read.</summary>
    public static int? CountOn(Make make, ProgramBoard board, ModelProgram program)
    {
        if (PerRound(make, board, program) is not { } perRound) return null;
        var loops = make.Found?.Loops.Where(loop => !CardEffects.OverYourSide(loop)) ?? Enumerable.Empty<LoopStep>();
        return loops.Aggregate(perRound, (times, loop) => times * ProgramEvaluator.Rounds(loop, board, program));
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, CardModel?> Canonicals = new();

    /// <summary>
    /// The class a transform turns its cards into, when its code names it (CardCmd.TransformTo&lt;T&gt;; CardCmd.Transform to a card made by
    /// CreateCard&lt;T&gt;: Begone's Minion Strike, Punch of Joy's Joy; a list of transformations a loop filled with the one class it creates:
    /// Compact's Fuel); null for a roll (TransformToRandom) or a card it can't tell.
    /// </summary>
    public static string? TransformedInto(CommandStep command, ModelProgram program)
    {
        if (command.Command.DeclaringType != "CardCmd" || !command.Command.Name.StartsWith("Transform", StringComparison.Ordinal)) return null;
        // Read once per command of a class's program (the programs are cached), never per play.
        return Transformed.GetValue(command, _ => new StrongBox<string?>(ReadTransformedInto(command, program))).Value;
    }

    private static readonly ConditionalWeakTable<CommandStep, StrongBox<string?>> Transformed = new();

    private static string? ReadTransformedInto(CommandStep command, ModelProgram program)
    {
        if (command.Command.Name == "TransformTo" && command.Command.GenericArguments is [var into]) return into;
        if (command.Command.Name != "Transform") return null;
        // Transform(original, replacement): the replacement's class.
        if (command.Values.Count >= 2 && Unstored(command.Values[1])?.Parts().OfType<QueryValue>().FirstOrDefault(value => value is { Name: "CreateCard", GenericArguments.Count: 1 }) is { } replacement)
            return replacement.GenericArguments[0];
        // Transform(transformations, rng): the loop before it filled the list, each round's replacement the one class its body creates.
        return CardEffects.Find(program, step => ReferenceEquals(step, command)) is [{ LoopBefore: { } loop }, ..]
            && new ModelProgram("", loop.Body).All().OfType<CreateStep>().Select(create => create.Card).Distinct().ToList() is [var filled] ? filled : null;
    }

    /// <summary>The game's canonical card of a made card's class (its type and tags: what the created-card hooks test of it); null when there's none.</summary>
    public static CardModel? CanonicalOf(string cardName) => Canonicals.GetOrAdd(cardName, name => ModelDb.AllCards.FirstOrDefault(other => other.GetType().Name == name));

    /// <summary>The place of CardSelectCmd.FromChooseACardScreen's canSkip among its arguments, read from the game's method.</summary>
    private static readonly int CanSkipAt = typeof(MegaCrit.Sts2.Core.Commands.CardSelectCmd).GetMethod(nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromChooseACardScreen))!
        .GetParameters().Select(parameter => parameter.Name).ToList().IndexOf("canSkip");

    /// <summary>
    /// The card the make makes is one you pick from cards offered by a pick you may skip (decision #408): CardSelectCmd.FromChooseACardScreen with canSkip
    /// true (Colorless Potion, Discovery, Quasar, Splash). Skipped, it makes nothing: whether the card joins is your later decision.
    /// </summary>
    public static bool YouMaySkip(Make make) =>
        CanSkipAt >= 0 && make.Found?.Command.Values is [var card, ..]
        && card.Parts().OfType<ResultValue>().Any(result => result.Command == "CardSelectCmd." + nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromChooseACardScreen)
                                                             && result.Arguments.Count > CanSkipAt && result.Arguments[CanSkipAt] is ConstantValue { Value: not 0 });

    /// <summary>
    /// The make's cards go into a hand: its pile is the hand, as the code passes it (a game helper's too: Shiv.CreateInHand's, its parameters bound to
    /// what the call passes, decision #648), as a forge's blade does. `CardCodeTests.EveryMadeCardsPileIsRead` holds every make's pile read on both
    /// branches.
    /// </summary>
    public static bool IntoHand(Make make) => make.Pile == PileType.Hand;
}
