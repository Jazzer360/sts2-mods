namespace SpireQoL.Procs.Programs;

/// <summary>
/// What a card's play does, read from its program (decision #182): the game command and whom it acts on (an argument's owner:
/// "Owner.Creature" is you, "cardPlay.Target" the card's target). Each question is asked of the command, never of a card's name, so
/// a card added or changed in a game update is read the same way. Replaced per-card tables (KillsOstyCards, ExecuteCards, ...).
/// </summary>
public static class CardEffects
{
    private const string You = "Owner.Creature";
    private const string Target = "cardPlay.Target";

    public static bool KillsOsty(Type cardType) => KillsOsty(CardPrograms.Of(cardType));
    public static bool SetsTargetsHp(Type cardType) => SetsTargetsHp(CardPrograms.Of(cardType));
    public static bool TakesTargetsBlock(Type cardType) => TakesTargetsBlock(CardPrograms.Of(cardType));
    public static bool DamagesTargetWithoutAttacking(Type cardType) => DamagesTargetWithoutAttacking(CardPrograms.Of(cardType));
    public static bool BlocksAnother(Type cardType) => BlocksAnother(CardPrograms.Of(cardType));
    public static bool BlocksEachPlayer(Type cardType) => BlocksEachPlayer(CardPrograms.Of(cardType));
    public static bool ChannelsForTarget(Type cardType) => ChannelsForTarget(CardPrograms.Of(cardType));

    /// <summary>Kills your Osty (CreatureCmd.Kill on Owner.Osty: Sacrifice, Bone Shards).</summary>
    public static bool KillsOsty(ModelProgram program) => program.Commands.Any(command => Is(command, "CreatureCmd", "Kill") && Argument(command, 0) == "Owner.Osty");

    /// <summary>Sets its target's HP (CreatureCmd.SetCurrentHp: Judgement's execute).</summary>
    public static bool SetsTargetsHp(ModelProgram program) => program.Commands.Any(command => Is(command, "CreatureCmd", "SetCurrentHp") && Argument(command, 0) == Target);

    /// <summary>Takes its target's block (CreatureCmd.LoseBlock on the target: Expose).</summary>
    public static bool TakesTargetsBlock(ModelProgram program) => program.Commands.Any(command => Is(command, "CreatureCmd", "LoseBlock") && Argument(command, 1) == Target);

    /// <summary>Damages its target with CreatureCmd.Damage rather than an attack (Capture Spirit).</summary>
    public static bool DamagesTargetWithoutAttacking(ModelProgram program) =>
        program.Commands.Any(command => Is(command, "CreatureCmd", "Damage") && Argument(command, 1) == Target);

    /// <summary>Gains block for a creature that isn't you, outside a loop over players (Lift, Demonic Shield: its target; Constellation: the teammate it picked).</summary>
    public static bool BlocksAnother(ModelProgram program) =>
        Outside(program.Steps).Any(command => Is(command, "CreatureCmd", "GainBlock") && Argument(command, 0) is { } gainer && gainer != You
                                             && (gainer == Target || gainer.EndsWith(".Creature", StringComparison.Ordinal)));

    /// <summary>Gains block for each creature a loop goes over (Rally: every living player), not for you or the target each round.</summary>
    public static bool BlocksEachPlayer(ModelProgram program) =>
        program.All().OfType<LoopStep>().Any(loop => loop.Body.OfType<CommandStep>().Any(command => Is(command, "CreatureCmd", "GainBlock") && Argument(command, 0) is { } gainer
                                                                                                    && gainer != You && gainer != Target));

    /// <summary>Channels an orb for its target's player (Ignition: into a teammate's orbs).</summary>
    public static bool ChannelsForTarget(ModelProgram program) =>
        program.Commands.Any(command => Is(command, "OrbCmd", "Channel") && command.Arguments.Contains(Target + ".Player"));

    public static bool DrawsForTarget(Type cardType) => DrawsForTarget(CardPrograms.Of(cardType));
    public static bool DrawsForEachTeammate(Type cardType) => DrawsForEachTeammate(CardPrograms.Of(cardType));
    public static bool ShufflesDiscardPileIn(Type cardType) => ShufflesDiscardPileIn(CardPrograms.Of(cardType));
    public static bool ShufflesWhenShort(Type cardType) => ShufflesWhenShort(CardPrograms.Of(cardType));
    public static bool TakesIntoHand(Type cardType) => TakesIntoHand(CardPrograms.Of(cardType));
    public static bool PutsBackFromHand(Type cardType) => PutsBackFromHand(CardPrograms.Of(cardType));
    public static bool MovesCardsElsewhere(Type cardType) => MovesCardsElsewhere(CardPrograms.Of(cardType));

    // ---- draws and shuffles

    /// <summary>Draws for a player that isn't you, outside a loop over players (Constellation: CardPileCmd.Draw for its target's player).</summary>
    public static bool DrawsForTarget(ModelProgram program) =>
        Outside(program.Steps).Any(command => IsDraw(command) && Argument(command, 2) is { } player && player != "Owner");

    /// <summary>Draws for each player a loop goes over, not you (Huddle Up: every teammate draws).</summary>
    public static bool DrawsForEachTeammate(ModelProgram program) =>
        program.All().OfType<LoopStep>().Any(loop => loop.Body.OfType<CommandStep>().Any(command => IsDraw(command) && Argument(command, 2) is { } player && player != "Owner"));

    /// <summary>Shuffles your discard pile into your draw pile on every play (Reboot: CardPileCmd.Shuffle, no condition around it).</summary>
    public static bool ShufflesDiscardPileIn(ModelProgram program) =>
        program.Commands.Any(command => Is(command, "CardPileCmd", "Shuffle") && command.Condition == null);

    /// <summary>Shuffles your discard pile in only on a condition (Ki Chant: when your draw pile is short of what it looks at).</summary>
    public static bool ShufflesWhenShort(ModelProgram program) =>
        program.Commands.Any(command => Is(command, "CardPileCmd", "Shuffle")) && !ShufflesDiscardPileIn(program);

    private static bool IsDraw(CommandStep command) =>
        command.Command.DeclaringType == "CardPileCmd" && command.Command.Name.StartsWith("Draw", StringComparison.Ordinal);

    /// <summary>
    /// One draw of the play for you (CardPileCmd.Draw to its owner, or CardCmd.DiscardAndDraw), with everything it runs on (its own
    /// condition and every loop's around it) and the loops it's in.
    /// </summary>
    public sealed record DrawForYou(CommandStep Command, ProgramCondition Condition, IReadOnlyList<LoopStep> Loops)
    {
        /// <summary>How many one call draws: its count argument (Draw(choiceContext, player) draws one).</summary>
        public ProgramValue Count => Command.Command.Name == "DiscardAndDraw" ? Value(2) : Command.Command.ParameterCount == 2 ? new ConstantValue(1) : Value(1);

        private ProgramValue Value(int index) => index < Command.Values.Count ? Command.Values[index] : new UnknownValue("count");
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<DrawForYou>> Draws = new();

    /// <summary>The card type's draws for you, read once per type (its program doesn't change while the game runs).</summary>
    public static IReadOnlyList<DrawForYou> DrawsForYou(Type cardType) => Draws.GetOrAdd(cardType, type => DrawsForYou(CardPrograms.Of(type)));

    /// <summary>
    /// The play's draws for you, in order: to its owner, or to each player a loop over your side goes over (GetTeammatesOf: you are one of
    /// them, Huddle Up).
    /// </summary>
    public static IReadOnlyList<DrawForYou> DrawsForYou(ModelProgram program) =>
        Find(program, command => command.Command.DeclaringType == "CardCmd" && command.Command.Name == "DiscardAndDraw" || IsDraw(command))
            .Where(found => !IsDraw(found.Command) || found.Command.Arguments.Contains("Owner") || ForEachOfYourSide(found))
            .Select(found => new DrawForYou(found.Command, found.Condition, found.Loops.Where(loop => !OverYourSide(loop)).ToList())).ToList();

    /// <summary>
    /// The loop goes over each creature on your side (a foreach over CombatState.GetTeammatesOf: you and your teammates), or each player of the fight
    /// (CombatState.Players, every one on your side: One for All's, decision #653).
    /// </summary>
    public static bool OverYourSide(LoopStep loop) =>
        loop.Over.StartsWith("each of", StringComparison.Ordinal)
        && loop.Items?.Parts().Any(part => part is QueryValue { Name: "GetTeammatesOf" } or QueryValue { Name: "Players", Of: QueryValue { Name: "CombatState" } }) == true;

    /// <summary>The command acts on each player of a loop over your side (its argument is the loop's item: each.Player).</summary>
    private static bool ForEachOfYourSide(Found found) =>
        found.Loops.Any(OverYourSide) && found.Command.Values.Any(value => value.Parts().Any(part => part is NamedValue { Name: "each" }));

    // ---- cards a play takes: other cards exhausted, discarded, transformed or moved into your hand

    /// <summary>How a command of the play takes the cards it acts on.</summary>
    public enum TakeWay
    {
        /// <summary>Cards you pick (CardSelectCmd): Brand, Burning Pact, Purity, Cleanse from your draw pile, The Hermit's Curse, Acrobatics' discard.</summary>
        Picked,
        /// <summary>Cards a roll takes from a collection (NextItem: Cinder, Thrash; TakeRandom: Anointed, The World).</summary>
        Random,
        /// <summary>Each card of a collection (Fiend Fire your hand, Second Wind its non-Attacks, Storm of Steel your hand, Compact your statuses).</summary>
        Each,
        /// <summary>Cards the play drew, by what they are (Scrape: the ones that cost energy): at most what it drew.</summary>
        Drawn,
        /// <summary>
        /// The top cards of your draw pile it looks at, less the ones picked from them (Ki Chant: Except(Take(drawPile, count), picked)):
        /// how many it looks at, after the shuffle its play makes first when the pile is short.
        /// </summary>
        LookedAt,
    }

    /// <summary>
    /// The picks whose screen lets you cancel a selector given Cancelable (decision #802): the deck's pick screens (NDeckCardSelectScreen and the
    /// upgrade, transform and enchant ones), which only CardSelectCmd's deck picks open, FromDeckForRemoval through FromDeckGeneric. Every other pick
    /// (FromHand, FromSimpleGrid, FromCombatPile, a fight's picks) opens a screen that never reads it, and the automatic and remote selectors are given
    /// only the least and the most. CancelablePickTests holds this list against both branches' code: every reader of Cancelable, and every pick of
    /// CardSelectCmd's that opens one.
    /// </summary>
    public static readonly IReadOnlySet<string> PicksYouCanCancel = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromDeckForUpgrade),
        nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromDeckForTransformation),
        nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromDeckForEnchantment),
        nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromDeckForRemoval),
        nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd.FromDeckGeneric),
    };

    /// <summary>
    /// The pick <paramref name="command"/> ("CardSelectCmd.FromHand") never lets you cancel it, whatever its selector says: one of CardSelectCmd's
    /// picks other than <see cref="PicksYouCanCancel"/>. Any other command's screen isn't known.
    /// </summary>
    public static bool IgnoresCancelable(string command) =>
        command.StartsWith(nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd) + ".", StringComparison.Ordinal)
        && !PicksYouCanCancel.Contains(command[(nameof(MegaCrit.Sts2.Core.Commands.CardSelectCmd).Length + 1)..]);

    /// <summary>
    /// A pick's selector as it's made (new CardSelectorPrefs(prompt, how many)), with the properties the code set on it after (decision #798) where none
    /// changes what the pick <paramref name="command"/> ("CardSelectCmd.FromHand") takes (Decisions, Decisions' PretendCardsCanBePlayed, which only shows
    /// the hand's cards as playable). Cancelable changes nothing where the pick's screen never reads it (<see cref="IgnoresCancelable"/>: every pick a fight
    /// makes today, decision #802); elsewhere a pick you can cancel (Cancelable, unless set false) takes none at your later choice: null, as for anything
    /// else, so how many it takes isn't read.
    /// </summary>
    public static QueryValue? Selector(ProgramValue value, string command) => StepValues.Unstored(value) switch
    {
        QueryValue { Name: ".ctor", Type: "CardSelectorPrefs" } made => made,
        FieldsSetValue { Of: QueryValue { Name: ".ctor", Type: "CardSelectorPrefs" } made, Fields: var fields }
            when IgnoresCancelable(command) || fields.All(set => set.Field != "Cancelable" || set.Value is ConstantValue { Value: 0 }) => made,
        _ => null,
    };

    /// <summary>
    /// One command of the play that takes cards (CardCmd.Exhaust, Discard, Transform, CardPileCmd.Add into your hand), with everything it
    /// runs on: how it takes them, what it goes over (the collection a loop, a roll or the command itself is over), the pick it takes them
    /// from, and the tests on the card taken (The Hermit: a Curse).
    /// </summary>
    public sealed record CardsTaken(CommandStep Command, ProgramCondition Condition, TakeWay Way, ProgramValue? Items, ChoiceStep? Pick)
    {
        /// <summary>At most one card of its collection (FirstOrDefault, Item(0): Punch of Joy's Sadness), not a pick.</summary>
        public bool Single { get; init; }

        /// <summary>A roll's count (TakeRandom's: Anointed your hand's room); null for one (NextItem).</summary>
        public ProgramValue? RollCount { get; init; }

        /// <summary>The pile a pick is from (CardSelectCmd.FromCombatPile's pile; FromHand and the like: your hand).</summary>
        public MegaCrit.Sts2.Core.Entities.Cards.PileType? PickPile => Pick == null ? null
            : Pick.Values.Select(Unstored).OfType<QueryValue>().FirstOrDefault(value => value is { Name: "GetPile", Arguments: [ConstantValue, ..] }) is { Arguments: [ConstantValue { Value: var pile }, ..] }
                ? (MegaCrit.Sts2.Core.Entities.Cards.PileType)pile
            : Pick.Command.Name.StartsWith("FromHand", StringComparison.Ordinal) ? MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand
            : null;

        /// <summary>
        /// Where it takes from can be read from its code: a pick from a pile, or a roll or a loop over a collection read whole (the card
        /// scan holds a card moving cards into your hand to it: SimAdapter.HandTakeOf takes them out of that pile).
        /// </summary>
        public bool PileReadable => Way == TakeWay.Picked ? PickPile is MegaCrit.Sts2.Core.Entities.Cards.PileType.Draw or MegaCrit.Sts2.Core.Entities.Cards.PileType.Discard
            : Way is TakeWay.Random or TakeWay.Each && Items != null && !Items.Parts().Any(part => part is UnknownValue);

        /// <summary>The pick is from your draw pile (Cleanse: CardSelectCmd.FromCombatPile on PileType.Draw), not your hand.</summary>
        public bool FromDrawPile => PickPile == MegaCrit.Sts2.Core.Entities.Cards.PileType.Draw;

        /// <summary>The pick's filter (FromCombatPile's last argument: Secret Weapon's Attacks), null when it has none.</summary>
        public LambdaValue? PickFilter => Pick?.Values.Count > 0 ? Pick.Values[^1] as LambdaValue : null;

        /// <summary>The selector the pick is made with (CardSelectorPrefs: its prompt, then how many: exactly, or at least and at most).</summary>
        private QueryValue? Prefs => Pick?.Values.Select(value => Selector(value, Pick.Command.FullName)).FirstOrDefault(prefs => prefs != null);

        /// <summary>
        /// How many one pick takes at most: one for its first card (FirstOrDefault), else the selector's most (CardSelectorPrefs' last
        /// number: Purity's Cards).
        /// </summary>
        public ProgramValue PerPick => Command.Values.Count > 1 && Command.Values.Any(value => Unstored(value) is QueryValue { Name: "FirstOrDefault" }) || Pick == null
            ? new ConstantValue(1)
            : Prefs is { Arguments.Count: > 1 } prefs ? prefs.Arguments[^1] : new UnknownValue("pick size");

        /// <summary>
        /// You choose how many it takes (CardSelectorPrefs with a least and a most that differ: Guards' 0 to any, Neow's Fury's 0 to its
        /// Cards): what it takes is your later decision, not the play's.
        /// </summary>
        public bool ChoosesHowMany => Prefs is { Arguments.Count: >= 3 } prefs && !Equals(prefs.Arguments[1], prefs.Arguments[2]);

        /// <summary>The tests its condition makes on the card it takes (each: a loop's item), as a filter; the rest of its condition apart.</summary>
        public ProgramCondition ItemTest => Only(Condition, onItem: true);
        public ProgramCondition PlayTest => Only(Condition, onItem: false);

        /// <summary>What it takes from the collection it goes over (Items' Where lambda; null when it's all of it).</summary>
        public LambdaValue? Filter => Unwrapped(Items) is QueryValue { Name: "Where", Arguments: [_, LambdaValue lambda] } ? lambda : null;

        /// <summary>The top of your draw pile it looks at (Take(drawPile.Cards, count): its count), for LookedAt.</summary>
        public ProgramValue? Looks => Items?.Parts().OfType<QueryValue>().FirstOrDefault(value => value is { Name: "Take", Arguments.Count: 2 }) is { } take
            ? take.Arguments[1] : null;

        /// <summary>
        /// A pick from your draw pile among its top cards (its filter: Take(drawPile.Cards, count).Contains, Ki Chant's: decision #703): how many it looks
        /// at; null for any other pick.
        /// </summary>
        public ProgramValue? LooksAmong => FromDrawPile && PickFilter?.Parts().OfType<QueryValue>().FirstOrDefault(value => value is { Name: "Take", Arguments.Count: 2 }
            && value.Arguments[0].Parts().Any(part => part is QueryValue { Name: "GetPile", Arguments: [ConstantValue { Value: (int)MegaCrit.Sts2.Core.Entities.Cards.PileType.Draw }, ..] })) is { } take
            ? take.Arguments[1] : null;

        private static ProgramCondition Only(ProgramCondition condition, bool onItem)
        {
            if (condition.Terms.Count != 1) return onItem ? ProgramCondition.Always : condition;
            var kept = ProgramCondition.Always;
            foreach (var literal in condition.Terms[0])
                if (literal.Test.Parts().Any(part => part is NamedValue { Name: "each" }) == onItem) kept = kept.And(literal);
            return kept;
        }
    }

    /// <summary>A collection's value without what doesn't change its cards (ToList, a local holding it).</summary>
    private static ProgramValue? Unwrapped(ProgramValue? value) => value switch
    {
        QueryValue { Name: "ToList" or "ToArray" or "AsEnumerable", Arguments: [var inner] } => Unwrapped(inner),
        StoredValue stored => Unwrapped(stored.Value),
        _ => value,
    };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<CardsTaken>> Exhausts = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<CardsTaken>> DiscardTakes = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<CardsTaken>> TransformTakes = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<CardsTaken>> HandTakeSteps = new();

    public static IReadOnlyList<CardsTaken> ExhaustsOfOthers(Type cardType) => Exhausts.GetOrAdd(cardType, type => ExhaustsOfOthers(CardPrograms.Of(type)));
    public static IReadOnlyList<CardsTaken> Discards(Type cardType) => DiscardTakes.GetOrAdd(cardType, type => Discards(CardPrograms.Of(type)));
    public static IReadOnlyList<CardsTaken> Transforms(Type cardType) => TransformTakes.GetOrAdd(cardType, type => Transforms(CardPrograms.Of(type)));
    /// <summary>The card takes cards of every pile of yours (a collection over PlayerCombatState.AllCards: Flak Cannon's statuses, decision #889).</summary>
    public static bool TakesEveryPiles(Type cardType) => EveryPileTakes.GetOrAdd(cardType, type => ExhaustsOfOthers(type).Concat(Discards(type)).Concat(Transforms(type)).Any(OfEveryPile));
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool> EveryPileTakes = new();

    /// <summary>The take's collection is over every pile's cards (PlayerCombatState.AllCards).</summary>
    public static bool OfEveryPile(CardsTaken take) => take.Items != null && take.Items.Parts().Any(part => part is QueryValue { Name: "AllCards" });

    public static IReadOnlyList<CardsTaken> TakesIntoHandOf(Type cardType) => HandTakeSteps.GetOrAdd(cardType, type =>
        TakesIntoHandOf(CardPrograms.Of(type), potion: typeof(MegaCrit.Sts2.Core.Models.PotionModel).IsAssignableFrom(type)));

    /// <summary>
    /// The play's exhausts of other cards, in order: CardCmd.Exhaust of a pick's card (Picked), of a roll's (Random), or of each card a
    /// loop goes over (Each; a loop over a pick's result is Picked). An exhaust of the card itself, or of a card it can't tell, isn't one.
    /// </summary>
    public static IReadOnlyList<CardsTaken> ExhaustsOfOthers(ModelProgram program) =>
        Takes(program, command => Is(command, "CardCmd", "Exhaust") ? 1 : null, collections: false);

    /// <summary>The play's discards (CardCmd.Discard, DiscardAndDraw: the cards are their second argument), in order.</summary>
    public static IReadOnlyList<CardsTaken> Discards(ModelProgram program) =>
        Takes(program, command => command.Command.DeclaringType == "CardCmd" && command.Command.Name is "Discard" or "DiscardAndDraw" ? 1 : null, collections: true);

    /// <summary>The play's transforms (CardCmd.Transform, TransformTo, TransformToRandom: the card or the list is their first argument), in order.</summary>
    public static IReadOnlyList<CardsTaken> Transforms(ModelProgram program) =>
        Takes(program, command => command.Command.DeclaringType == "CardCmd" && command.Command.Name.StartsWith("Transform", StringComparison.Ordinal) ? 0 : null, collections: true);

    /// <summary>
    /// The play's moves into your hand (CardPileCmd.Add to the hand, after no pick from another player's cards), in order. A potion's pick from its
    /// target's piles (Droplet of Precognition, Liquid Memories: cardPlay.Target.Player as its use reads) is yours: one thrown at a teammate acting on
    /// their cards is turned away before (SimAdapter.Translate: not followed), and an enemy has no piles.
    /// </summary>
    public static IReadOnlyList<CardsTaken> TakesIntoHandOf(ModelProgram program, bool potion = false) =>
        Takes(program, command => Is(command, "CardPileCmd", "Add") && Argument(command, 1) == HandPile ? 0 : null, collections: true)
            .Where(take => take.Pick == null || PicksYourCards(take.Pick) || potion && take.Pick.Arguments.Contains("cardPlay.Target.Player")).ToList();

    /// <summary>
    /// Each command <paramref name="cardsArgument"/> names (with the argument holding the cards it acts on), by how it takes them: a pick's
    /// card or cards (Picked), a roll's (Random), each card of a collection a loop goes over (Each; a loop over a pick's result is
    /// Picked), and with <paramref name="collections"/> a collection given whole (your hand, a Where of it: Each), the cards a draw gave
    /// (Drawn) or the ones looked at on top of your draw pile (LookedAt). Anything else (the card itself, a card it can't tell) isn't one.
    /// </summary>
    private static IReadOnlyList<CardsTaken> Takes(ModelProgram program, Func<CommandStep, int?> cardsArgument, bool collections) =>
        Find(program, command => cardsArgument(command) is { } index && index < command.Values.Count)
            .Select(found => Taken(found.Command, Unstored(found.Command.Values[cardsArgument(found.Command)!.Value])!, found.Condition, found.Loops.Count > 0 ? found.Loops[^1] : null,
                found.Pick, found.LoopBefore, collections))
            .OfType<CardsTaken>().ToList();

    private static CardsTaken? Taken(CommandStep command, ProgramValue cards, ProgramCondition condition, LoopStep? loop, ChoiceStep? lastPick, LoopStep? lastLoop, bool collections)
    {
        static bool IsPick(ProgramValue? value) => value != null && value.Parts().Any(part => part is ResultValue { Command: var result } && result.StartsWith("CardSelectCmd.", StringComparison.Ordinal));
        if (cards is NamedValue { Name: "each" } && loop != null)
        {
            if (IsPick(Unwrapped(loop.Items)) && Unwrapped(loop.Items) is ResultValue) return new CardsTaken(command, condition, TakeWay.Picked, loop.Items, lastPick);
            return loop.Items != null ? new CardsTaken(command, condition, TakeWay.Each, loop.Items, Pick: null) : null;
        }
        if (IsPick(cards) && !(collections && cards.Parts().Any(part => part is QueryValue { Name: "Take" }))) return new CardsTaken(command, condition, TakeWay.Picked, Items: null, lastPick);
        if (cards is QueryValue { Name: "NextItem", Arguments: [var from] }) return new CardsTaken(command, condition, TakeWay.Random, from, Pick: null);
        if (!collections) return null;
        if (Unwrapped(cards) is QueryValue { Name: "TakeRandom", Arguments: [var rolledFrom, var count, ..] })
            return new CardsTaken(command, condition, TakeWay.Random, rolledFrom, Pick: null) { RollCount = count };
        if (cards.Parts().Any(part => part is ResultValue { Command: "CardPileCmd.Draw" })) return new CardsTaken(command, condition, TakeWay.Drawn, cards, Pick: null);
        if (cards.Parts().Any(part => part is QueryValue { Name: "Take", Arguments.Count: 2 })) return new CardsTaken(command, condition, TakeWay.LookedAt, cards, lastPick);
        // A list the play fills in a loop and then gives whole (Compact's transformations): that loop's cards.
        if (Unwrapped(cards) is QueryValue { Name: ".ctor", Type: var listType } && listType.StartsWith("List", StringComparison.Ordinal) && lastLoop?.Items != null)
            return new CardsTaken(command, condition, TakeWay.Each, lastLoop.Items, Pick: null);
        // The first card of a collection (Punch of Joy's Sadness): one at most.
        if (Unwrapped(cards) is QueryValue { Name: "FirstOrDefault" or "First" or "Item" or "get_Item" } single && (single.Of ?? (single.Arguments.Count > 0 ? single.Arguments[0] : null)) is { } collection)
            return new CardsTaken(command, condition, TakeWay.Each, collection, Pick: null) { Single = true };
        return IsCollection(cards) ? new CardsTaken(command, condition, TakeWay.Each, cards, Pick: null) : null;
    }

    /// <summary>A value that holds cards (a pile's Cards, a Where, a ToList of them), not one card.</summary>
    private static bool IsCollection(ProgramValue value) => Unwrapped(value) is QueryValue query
        && (query.Name is "Cards" or "Where" or "OfType" or "ToList" or "Except" || query.ValueType.Contains("List", StringComparison.Ordinal)
            || query.ValueType.Contains("Enumerable", StringComparison.Ordinal));

    /// <summary>A value as stored (a local holding it is it).</summary>
    private static ProgramValue? Unstored(ProgramValue? value) => value is StoredValue stored ? Unstored(stored.Value) : value;

    /// <summary>It exhausts other cards in its play, read from its program (True Grit, Fiend Fire, Second Wind, Cleanse...).</summary>
    public static bool ExhaustsOthers(ModelProgram program) => ExhaustsOfOthers(program).Count > 0;

    // ---- cards moved between piles (CardPileCmd.Add)

    /// <summary>What a CardPileCmd.Add in a card's play does with the cards it moves.</summary>
    private enum Move { IntoYourHand, PutBack, Elsewhere, Unpicked }

    /// <summary>The pile an Add names (its second argument: PileType as a number).</summary>
    private static readonly string HandPile = ((int)MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand).ToString();
    private static readonly string DrawPile = ((int)MegaCrit.Sts2.Core.Entities.Cards.PileType.Draw).ToString();

    /// <summary>
    /// Each CardPileCmd.Add of the play, by what it does: into your hand (its pile is the hand, and no pick before it is from another
    /// player's cards: Hologram, Wish, Summon Forth); back onto your draw pile after a pick from your hand (Glimmer); after a pick,
    /// anywhere else (Headbutt onto your draw pile, Tutor into a teammate's hand); or with no pick before it (Reboot's whole hand).
    /// </summary>
    private static IEnumerable<Move> Moves(ModelProgram program)
    {
        ChoiceStep? pick = null;
        foreach (var step in program.All())
        {
            if (step is ChoiceStep choice) pick = choice;
            if (step is not CommandStep command || !Is(command, "CardPileCmd", "Add")) continue;
            var pile = Argument(command, 1);
            if (pile == HandPile && (pick == null || PicksYourCards(pick))) yield return Move.IntoYourHand;
            else if (pick == null) yield return Move.Unpicked;
            else if (pile == DrawPile && pick.Command.Name == "FromHand") yield return Move.PutBack;
            else yield return Move.Elsewhere;
        }
    }

    /// <summary>
    /// The pick is from your cards: it names you (Owner) among its arguments, or its arguments can't be read (Arrow Stab's). One whose
    /// arguments are all read and never name you picks another player's (Tutor: its target's draw pile).
    /// </summary>
    private static bool PicksYourCards(ChoiceStep pick) => pick.Arguments.Contains("Owner") || pick.Arguments.Contains("?");

    /// <summary>Moves cards from your piles into your hand (CardPileCmd.Add to the hand: Hologram, Wish, Dredge, Summon Forth...).</summary>
    public static bool TakesIntoHand(ModelProgram program) => Moves(program).Contains(Move.IntoYourHand);

    /// <summary>Puts cards you pick from your hand back on your draw pile (Glimmer, Photon Cut, Thinking Ahead).</summary>
    public static bool PutsBackFromHand(ModelProgram program) => Moves(program).Contains(Move.PutBack);

    /// <summary>
    /// Moves a card it picks somewhere your hand doesn't see: from your discard pile onto your draw pile (Headbutt, Recall, Cosmic
    /// Indifference), or into a teammate's hand (Tutor).
    /// </summary>
    public static bool MovesCardsElsewhere(ModelProgram program) =>
        Moves(program).ToList() is var moves && moves.Contains(Move.Elsewhere) && !moves.Contains(Move.IntoYourHand) && !moves.Contains(Move.PutBack);

    public static bool HitsXTimes(Type cardType) => HitsXTimes(CardPrograms.Of(cardType));
    public static bool AttacksOnceRepeatingSomethingElse(Type cardType) => AttacksOnceRepeatingSomethingElse(CardPrograms.Of(cardType));

    // ---- attacks

    /// <summary>An attack whose hit count is the card's X (WithHitCount(ResolveEnergyXValue()): Whirlwind, Skewer, Volley).</summary>
    public static bool HitsXTimes(ModelProgram program) =>
        program.Commands.Any(command => Is(command, "DamageCmd", "Attack") && command.HitCount == "ResolveEnergyXValue");

    /// <summary>
    /// Attacks once (no hit count) and repeats something else its Repeat times (Ice Lance channels Repeat Frost, Heirloom Hammer makes
    /// Repeat copies): its Repeat value isn't its hits.
    /// </summary>
    public static bool AttacksOnceRepeatingSomethingElse(ModelProgram program) =>
        program.Commands.Any(command => Is(command, "DamageCmd", "Attack") && command.HitCount == null)
        && program.All().OfType<LoopStep>().Any(loop => loop.Over == "Repeat" && !new ModelProgram("", loop.Body).Commands.Any(command => Is(command, "DamageCmd", "Attack")));

    public static bool AutoPlaysFromDrawPile(Type cardType) => AutoPlaysFromDrawPile(CardPrograms.Of(cardType));
    public static bool SummonsEachPlayer(Type cardType) => SummonsEachPlayer(CardPrograms.Of(cardType));
    public static bool DislodgesArrows(Type cardType) => DislodgesArrows(CardPrograms.Of(cardType));
    public static bool KeepsStretchForReplays(Type cardType) => KeepsStretchForReplays(CardPrograms.Of(cardType));

    public static bool TakesWholeHand(Type cardType) => TakesWholeHand(CardPrograms.Of(cardType));

    /// <summary>
    /// Takes every card in your hand, whatever it is: a loop over your hand's cards that exhausts, discards or moves each (Fiend Fire,
    /// The Devil, Reboot), or a discard of the hand's cards (Storm of Steel, Calculated Gamble). Not a loop over some of them (Second
    /// Wind's non-Attacks, Growth's Sadness: a filter, Where).
    /// </summary>
    public static bool TakesWholeHand(ModelProgram program) =>
        program.All().OfType<LoopStep>().Any(loop => IsWholeHand(loop.Over.Replace("each of ", ""))
                                                     && loop.Body.OfType<CommandStep>().Any(command => TakesFromHand(command)))
        || program.Commands.Any(command => command.Command.DeclaringType == "CardCmd" && command.Command.Name is "Discard" or "DiscardAndDraw"
                                           && IsWholeHand(Argument(command, 1)));

    private static bool IsWholeHand(string? cards) => cards is "Hand.Cards" or "Hand.Cards.ToList";

    // ---- counts a play reads as it runs (decision #189)

    /// <summary>The collection is every card in your hand (PileType.Hand.GetPile(owner).Cards, a list of them).</summary>
    public static bool IsYourWholeHand(ProgramValue? items) =>
        // The pile kept in a local first (True Grit's and Cinder's `CardPile pile = PileType.Hand.GetPile(base.Owner)`: decision #445) is the same pile.
        Unwrapped(items) is QueryValue { Name: "Cards", Of: var cardsOf } && Unwrapped(cardsOf) is QueryValue { Name: "GetPile", Arguments: [ConstantValue { Value: var pile }, ..] }
        && Convert.ToInt32(pile) == (int)MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand;

    /// <summary>
    /// The value counts the cards of a take's collection (Fiend Fire's hits: its hand's cards before it exhausts them; Calculated Gamble's
    /// draws; The Devil's auto-plays): what that take takes, read as it runs (SimCount.CardsTaken).
    /// </summary>
    public static bool CountsTaken(ProgramValue? value, CardsTaken take)
    {
        if (value == null || take.Items == null) return false;
        var items = Unwrapped(take.Items)?.ToString();
        foreach (var part in value.Parts())
            if (part is QueryValue { Name: "Count" } count && Unwrapped(count.Of ?? (count.Arguments.Count > 0 ? count.Arguments[0] : null))?.ToString() is { } counted
                && counted == items)
                return true;
        return false;
    }

    /// <summary>The value reads the room in your hand (CardPile.MaxCardsInHand less your hand: Scrawl, The World, Anointed): SimCount.HandRoom.</summary>
    public static bool ReadsHandRoom(ProgramValue? value) =>
        value != null && value.Parts().Any(part => part is QueryValue { Name: "MaxCardsInHand" } or NamedValue { Name: "MaxCardsInHand" });

    /// <summary>
    /// A count capped by your hand's room, without the room (The World's Min(Cards, room) is Cards): what it would be with room to spare.
    /// Null when it's the room alone (Anointed, Scrawl).
    /// </summary>
    public static ProgramValue? WithoutRoom(ProgramValue value)
    {
        value = Unstored(value)!;
        if (!ReadsHandRoom(value)) return value;
        return value switch
        {
            QueryValue { Name: "Max", Arguments: [ConstantValue, var inner] } => WithoutRoom(inner),
            QueryValue { Name: "Min", Arguments: [var left, var right] } => ReadsHandRoom(left) ? WithoutRoom(right) : WithoutRoom(left),
            _ => null,
        };
    }

    private static bool TakesFromHand(CommandStep command) =>
        command.Command.DeclaringType == "CardCmd" && command.Command.Name is "Exhaust" or "Discard" || Is(command, "CardPileCmd", "Add");

    // ---- the rest

    /// <summary>Plays cards from the top of your draw pile (CardPileCmd.AutoPlayFromDrawPile: Havoc, Cascade, The Devil).</summary>
    public static bool AutoPlaysFromDrawPile(ModelProgram program) => program.Commands.Any(command => Is(command, "CardPileCmd", "AutoPlayFromDrawPile"));

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool> FromTop = new();

    /// <summary>
    /// The card plays itself from its owner's draw pile's top as their turn ends (decision #660), read from its AfterAutoPostPlayPhaseEntered: its one
    /// command plays one card from its owner's draw pile's top (CardPileCmd.AutoPlayFromDrawPile(owner, 1, Top), not forced to exhaust), only when the
    /// card is that pile's first card (GetPile(Draw, Owner).Cards.FirstOrDefault() == this), on its owner's turn at most. I Am Invincible's; the
    /// engine's rule plays it (SimEngine.InvincibleFromPile). A card whose hook does anything else isn't this, and the card scan flags it.
    /// </summary>
    public static bool ActsFromTopOfDrawPile(Type cardType) =>
        FromTop.GetOrAdd(cardType, type => ActsFromTopOfDrawPile(ModelPrograms.Of(type, "AfterAutoPostPlayPhaseEntered")));

    public static bool ActsFromTopOfDrawPile(ModelProgram hook)
    {
        if (hook.Commands.ToList() is not [var play] || !Is(play, "CardPileCmd", "AutoPlayFromDrawPile") || play.Values.Count != 5) return false;
        if (!StepValues.IsOwner(play.Values[1]) || Unstored(play.Values[2]) is not ConstantValue { Value: 1 }
            || Unstored(play.Values[3]) is not ConstantValue { Value: (long)MegaCrit.Sts2.Core.Entities.Cards.CardPilePosition.Top }
            || Unstored(play.Values[4]) is not ConstantValue { Value: 0 })
            return false;
        if (play.Condition?.Terms is not [var term]) return false;
        return term.Any(literal => literal.Holds && IsFirstOfOwnersDrawPile(literal.Test))
            && term.All(literal => literal.Holds && (IsFirstOfOwnersDrawPile(literal.Test) || IsOwnersTurn(literal.Test)));
    }

    /// <summary>GetPile(Draw, Owner).Cards.FirstOrDefault() == this, either way round.</summary>
    private static bool IsFirstOfOwnersDrawPile(ProgramValue test)
    {
        if (test is not CompareValue { Operator: Comparison.Equal, Left: var left, Right: var right }) return false;
        static bool First(ProgramValue? value) =>
            Unstored(value) is QueryValue { Name: "FirstOrDefault", Arguments: [var cards] }
            && Unwrapped(cards) is QueryValue { Name: "Cards", Of: var pile }
            && Unwrapped(pile) is QueryValue { Name: "GetPile", Arguments: [ConstantValue { Value: (long)MegaCrit.Sts2.Core.Entities.Cards.PileType.Draw }, var owner] }
            && StepValues.IsOwner(owner);
        static bool This(ProgramValue? value) => Unstored(value) is NamedValue { Name: "this" };
        return First(left) && This(right) || This(left) && First(right);
    }

    /// <summary>The hook's player is the card's owner (player == Owner): its owner's turn ending.</summary>
    private static bool IsOwnersTurn(ProgramValue test) =>
        test is CompareValue { Operator: Comparison.Equal, Left: var left, Right: var right }
        && (Unstored(left) is NamedValue { Name: "player" } or ParameterValue && StepValues.IsOwner(right)
            || Unstored(right) is NamedValue { Name: "player" } or ParameterValue && StepValues.IsOwner(left));

    /// <summary>Summons each player's Osty, a loop over the players (Legion of Bone: OstyCmd.Summon for each, not only you).</summary>
    public static bool SummonsEachPlayer(ModelProgram program) =>
        program.All().OfType<LoopStep>().Any(loop => loop.Body.OfType<CommandStep>().Any(command => Is(command, "OstyCmd", "Summon") && Argument(command, 1) is { } player && player != "Owner"));

    /// <summary>Knocks your arrows out of its target (ArrowCmd.DislodgeArrow on the target: Recall, Uproot, Wrest).</summary>
    public static bool DislodgesArrows(ModelProgram program) => program.Commands.Any(command => Is(command, "ArrowCmd", "DislodgeArrow") && Argument(command, 0) == Target);

    /// <summary>
    /// Gains block, then gives you Stretch (Cho Ki): the Stretch is for a replay's later plays, so this play's block doesn't spend it.
    /// </summary>
    public static bool KeepsStretchForReplays(ModelProgram program)
    {
        var blocked = false;
        foreach (var command in program.Commands)
        {
            if (Is(command, "CreatureCmd", "GainBlock") && Argument(command, 0) == You) blocked = true;
            else if (blocked && command.Command.DeclaringType == "PowerCmd" && command.Command.Name == "Apply"
                     && command.Command.GenericArguments.SequenceEqual(new[] { nameof(MegaCrit.Sts2.Core.Models.Powers.StretchPower) }) && Argument(command, 1) == You)
                return true;
        }
        return false;
    }

    public static bool Forges(Type cardType) => Forges(CardPrograms.Of(cardType));

    // ---- made cards

    /// <summary>
    /// The classes its play creates (CombatState.CreateCard&lt;T&gt;: Jest's Sadness, Mourning Blow turning into one) that none of its makes
    /// or transforms carries (MadeCards.Make.Card, MadeCards.TransformedInto): their created-card event wouldn't say what they are, so a hook
    /// testing the card (All Is Well's `card is Sadness`, Smokestack's Status) couldn't tell. Empty for every card they read.
    /// </summary>
    public static IReadOnlyList<string> CreatedNotMade(Type cardType)
    {
        var program = CardPrograms.Of(cardType);
        var made = MadeCards.Of(cardType).Select(make => make.Card)
            .Concat(program.All().OfType<CommandStep>().Select(command => MadeCards.TransformedInto(command, program))).ToHashSet();
        return program.All().OfType<CreateStep>().Select(create => create.Card).Where(card => !made.Contains(card)).Distinct().ToList();
    }

    /// <summary>Forges (ForgeCmd.Forge: a Sovereign Blade made the first time, more damage after).</summary>
    public static bool Forges(ModelProgram program) => program.Commands.Any(command => Is(command, "ForgeCmd", "Forge"));

    // ---- commands found with what they run on

    /// <summary>A command of the play, with everything it runs on (its own condition and every loop's around it) and the loops it's in.</summary>
    public sealed record Found(CommandStep Command, ProgramCondition Condition, IReadOnlyList<LoopStep> Loops)
    {
        /// <summary>The last pick before it in the play (CardSelectCmd), whose card or cards it may act on.</summary>
        public ChoiceStep? Pick { get; init; }

        /// <summary>The last loop the play finished before it (a list a loop filled, given whole after it: Compact).</summary>
        public LoopStep? LoopBefore { get; init; }
    }

    /// <summary>
    /// The play's commands <paramref name="which"/> picks, in order, each with its condition, its loops, the pick before it and the loop
    /// finished before it: the one walk every effect kind is a filter of (draws, takes, attacks, block, orbs...).
    /// </summary>
    public static IReadOnlyList<Found> Find(ModelProgram program, Func<CommandStep, bool> which)
    {
        var found = new List<Found>();
        ChoiceStep? lastPick = null;
        LoopStep? lastLoop = null;
        void Walk(IEnumerable<ProgramStep> steps, ProgramCondition outer, IReadOnlyList<LoopStep> loops)
        {
            foreach (var step in steps)
            {
                var condition = step.Condition is { } own ? outer.And(own) : outer;
                switch (step)
                {
                    case ChoiceStep choice:
                        lastPick = choice;
                        break;
                    case LoopStep loop:
                        Walk(loop.Body, condition, loops.Append(loop).ToList());
                        lastLoop = loop;
                        break;
                    case CommandStep command:
                        if (which(command)) found.Add(new Found(command, condition, loops) { Pick = lastPick, LoopBefore = lastLoop });
                        Walk(command.Inner, condition, loops);
                        break;
                }
            }
        }
        Walk(program.Steps, ProgramCondition.Always, Array.Empty<LoopStep>());
        return found;
    }

    public static bool TriggersPoison(Type cardType) => TriggersPoison(CardPrograms.Of(cardType));

    /// <summary>Sets off poison during the play (PoisonPower.Trigger, a power's action the card runs: Outbreak on every enemy's poison).</summary>
    public static bool TriggersPoison(ModelProgram program) =>
        program.Commands.Any(command => command.Command is { DeclaringType: nameof(MegaCrit.Sts2.Core.Models.Powers.PoisonPower), Name: "Trigger" });

    // ---- attacks

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<Found>> AttackSteps = new();

    /// <summary>The play's attacks (DamageCmd.Attack, built up to Execute), in order, each with its condition and loops.</summary>
    public static IReadOnlyList<Found> Attacks(Type cardType) => AttackSteps.GetOrAdd(cardType, type => Attacks(CardPrograms.Of(type)));
    public static IReadOnlyList<Found> Attacks(ModelProgram program) => Find(program, command => Is(command, "DamageCmd", "Attack"));

    // ---- block

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<Found>> BlockSteps = new();

    /// <summary>The play's block gains (CreatureCmd.GainBlock: for you, the teammate it's aimed at, or each player a loop goes over), in order.</summary>
    public static IReadOnlyList<Found> BlockGains(Type cardType) => BlockSteps.GetOrAdd(cardType, type => BlockGains(CardPrograms.Of(type)));
    public static IReadOnlyList<Found> BlockGains(ModelProgram program) => Find(program, command => Is(command, "CreatureCmd", "GainBlock"));

    /// <summary>The gain is for each item of the loop it's in (Rally: each living player), not the same creature each round.</summary>
    public static bool GainsForEachOfLoop(CommandStep gain) => gain.Values.Count > 0 && Unstored(gain.Values[0]) is NamedValue { Name: "each" };

    /// <summary>
    /// What a block gain's amount (CreatureCmd.GainBlock's second argument) reads as it runs: the results of the play's attack summed
    /// (Fisticuffs: TotalDamage + OverkillDamage of AttackCommand.Execute's results), the gainer's own block (Entrench), a calculated block whose
    /// multiplier is its target's block (Mimic: CalculatedBlockVar.WithMultiplier((card, target) =&gt; target?.Block)) or its owner's (Demonic Shield:
    /// card.Owner.Creature.Block); else an amount given whole.
    /// </summary>
    public static SpireQoL.Sim.SimBlockBase BlockBaseOf(CommandStep gain, Type cardType)
    {
        if (gain.Values.Count < 2 || Unstored(gain.Values[1]) is not { } amount) return SpireQoL.Sim.SimBlockBase.Given;
        if (ReadsAttackResults(amount)) return SpireQoL.Sim.SimBlockBase.AttackDealt;
        if (amount is QueryValue { Name: "Block", Of: { } whose } && Unstored(gain.Values[0])?.ToString() == Unstored(whose)?.ToString()) return SpireQoL.Sim.SimBlockBase.OwnBlock;
        if (amount is CardValue { Key: var key } && ProgramReader.CalculatedMultipliers(cardType, RuntimeCode.Read).TryGetValue(key, out var multiplier))
        {
            if (multiplier.Parts().Any(part => part is QueryValue { Name: "Block", Of: { } receiver } && receiver.Parts().Any(inner => inner is ParameterValue { Name: "target" } or NamedValue { Name: "target" })))
                return SpireQoL.Sim.SimBlockBase.TargetBlock;
            // Demonic Shield: its owner's block (card.Owner.Creature.Block), whoever gains it (decision #655).
            if (multiplier is QueryValue { Name: "Block", Of: QueryValue { Name: "Creature", Of: QueryValue { Name: "Owner", Of: ParameterValue or NamedValue } } })
                return SpireQoL.Sim.SimBlockBase.OwnerBlock;
            // Mirage: a power's amount summed over the living enemies (decision #661).
            if (EnemiesPowerSummed(multiplier) != null) return SpireQoL.Sim.SimBlockBase.EnemiesPower;
        }
        return SpireQoL.Sim.SimBlockBase.Given;
    }

    /// <summary>The power class a block gain's calculated multiplier sums over the living enemies (SimBlockBase.EnemiesPower: Mirage's Poison); null otherwise.</summary>
    public static string? EnemiesPowerSummedOf(CommandStep gain, Type cardType) =>
        gain.Values.Count > 1 && Unstored(gain.Values[1]) is CardValue { Key: var key } && ProgramReader.CalculatedMultipliers(cardType, RuntimeCode.Read).TryGetValue(key, out var multiplier)
            ? EnemiesPowerSummed(multiplier) : null;

    /// <summary>
    /// The power class whose amount the value sums over the fight's living enemies (Mirage: card.CombatState?.Enemies.Where(c =&gt; c.IsAlive)
    /// .Sum(c =&gt; c.GetPowerAmount&lt;PoisonPower&gt;()) ?? 0: 0 only out of a fight); null for any other value.
    /// </summary>
    public static string? EnemiesPowerSummed(ProgramValue multiplier)
    {
        var value = Unstored(multiplier);
        // Out of a fight (no CombatState) it's 0: in one, the sum.
        if (value is WaysValue { Ways: [var first, var second] })
        {
            var ways = new[] { first, second };
            if (ways.Count(way => Unstored(way.Value) is ConstantValue { Value: 0 }) != 1) return null;
            value = Unstored(ways.Single(way => Unstored(way.Value) is not ConstantValue { Value: 0 }).Value);
        }
        if (value is not QueryValue { Type: "Enumerable", Name: "Sum", Arguments: [var living, LambdaValue amount] }) return null;
        if (Unstored(living) is not QueryValue { Type: "Enumerable", Name: "Where", Arguments: [var enemies, LambdaValue alive] }
            || Unstored(enemies) is not QueryValue { Name: "Enemies", Of: QueryValue { Name: "CombatState" } }
            || alive.Returned(LambdaValue.Item) is not QueryValue { Name: "IsAlive", Of: NamedValue { Name: LambdaValue.ItemName } })
            return null;
        return amount.Returned(LambdaValue.Item) is QueryValue { Name: "GetPowerAmount", GenericArguments: [var power], Of: NamedValue { Name: LambdaValue.ItemName } } ? power : null;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type, string), SpireQoL.Sim.SimMultiplier?> KeptCounts = new();

    /// <summary>The count the card's calculated value <paramref name="key"/> multiplies, where the simulator keeps it (KeptCountOf); null otherwise.</summary>
    public static SpireQoL.Sim.SimMultiplier? KeptCountOf(Type cardType, string key) =>
        KeptCounts.GetOrAdd((cardType, key), read => ProgramReader.CalculatedMultipliers(read.Item1, RuntimeCode.Read).TryGetValue(read.Item2, out var multiplier) ? KeptCountOf(multiplier) : null);

    /// <summary>
    /// The count the card's calculated value <paramref name="key"/> multiplies by how many times one of the card's own values goes into it, rounded down, and
    /// that value's key (No Escape: Math.Floor(the target's Doom / DynamicVars["DoomThreshold"].BaseValue), decision #939); null otherwise.
    /// </summary>
    public static (SpireQoL.Sim.SimMultiplier Count, string Every)? KeptCountEvery(Type cardType, string key)
    {
        if (!ProgramReader.CalculatedMultipliers(cardType, RuntimeCode.Read).TryGetValue(key, out var multiplier)) return null;
        if (Unstored(multiplier) is not QueryValue { Name: "Floor", Arguments: [var floored] } || Unstored(floored) is not QueryValue { Name: "op_Division", Arguments: [var counted, var divisor] }
            || Unstored(divisor) is not QueryValue { Name: "BaseValue", Of: QueryValue { Name: "Item" or "get_Item", Of: QueryValue { Name: "DynamicVars" }, Arguments: [NamedValue { Name: var every }] } }
            || Unstored(counted) is not { } count || KeptCountOf(count) is not { } kept)
            return null;
        return (kept, every.Trim('"'));
    }

    /// <summary>
    /// A calculated value's multiplier that is a count the simulator keeps, asked as the action runs (decision #662), with the multiplier's own factor
    /// (its Per: the card's CalculationExtra multiplies it): the card's owner's block (card.Owner.Creature.Block: Body Slam), the target's amount of a
    /// power (target?.GetPowerAmount&lt;T&gt;() ?? 0: Bully, Time's Up), the cards in its owner's draw, discard or exhaust pile (GetPile(Draw, Discard
    /// or Exhaust, card.Owner).Cards.Count, or .Count(): Mind Blast, Stack's block (decision #733), Ashen Strike), its owner's Osty's max HP times a number while he lives (card.Owner.IsOstyAlive ?
    /// card.Owner.Osty.MaxHp * 3 : 0: Sacrifice, decision #663), his HP or max HP while he's there and alive (osty != null &amp;&amp; osty.IsAlive ?
    /// osty.CurrentHp : 0: Unleash, Protector, decision #664); null for any other value. Its count's comparison means nothing: only what it counts.
    /// </summary>
    public static SpireQoL.Sim.SimMultiplier? KeptCountOf(ProgramValue multiplier)
    {
        static SpireQoL.Sim.SimMultiplier Counting(SpireQoL.Sim.SimCounted counted, decimal factor = 1, string? power = null) =>
            new(new(counted, SpireQoL.Sim.SimCompare.Equal, Than: 0) { Power = power == null ? null : SpireQoL.Sim.PowerId.Of(power) }, factor);
        static bool IsCard(ProgramValue? value) => Unstored(value) is ParameterValue { Name: "card" } or NamedValue { Name: "card" };
        static bool IsTarget(ProgramValue? value) => Unstored(value) is ParameterValue { Name: "target" } or NamedValue { Name: "target" };
        static bool IsCardsOwner(ProgramValue? value) => Unstored(value) is QueryValue { Name: "Owner", Of: var card } && IsCard(card);
        static bool IsOsty(ProgramValue? value) => Unstored(value) is QueryValue { Name: "Osty", Of: var ostyOf } && IsCardsOwner(ostyOf);
        var value = Unstored(multiplier);
        if (value is QueryValue { Name: "Block", Of: QueryValue { Name: "Creature", Of: var owner } } && IsCardsOwner(owner))
            return Counting(SpireQoL.Sim.SimCounted.OwnerBlock);
        // Its owner's melodies (MelodyCmd.MelodyCount(card.Owner): Steady Cadence's draws, Rhythm Strike's, decision #759).
        if (value != null && ProgramReader.MelodyCounted(value, IsCardsOwner))
            return Counting(SpireQoL.Sim.SimCounted.OwnerMelodies);
        // Its owner's orbs (card.Owner.PlayerCombatState.OrbQueue.Orbs.Count: Barrage's hits, decision #669).
        if (value is QueryValue { Name: "Count", Of: QueryValue { Name: "Orbs", Of: QueryValue { Name: "OrbQueue", Of: QueryValue { Name: "PlayerCombatState", Of: var orbsOwner } } } }
            && IsCardsOwner(orbsOwner))
            return Counting(SpireQoL.Sim.SimCounted.Orbs);
        // A value on one way and 0 on the other, the 0 way where any of the value's tests fails: the target's amount of a power, 0 with no target
        // (target?.GetPowerAmount<T>() ?? 0); Osty's max HP times a number, 0 while he isn't alive (card.Owner.IsOstyAlive ? card.Owner.Osty.MaxHp
        // * 3 : 0); Osty's HP or max HP while he's there and alive (osty != null && osty.IsAlive ? osty.CurrentHp : 0: Unleash, Protector).
        // The value negated (Precise Cut's -(your hand's cards)): its count, each one taking its amount away.
        if (value is QueryValue { Name: "op_UnaryNegation", Of: null, Arguments: [var negated] } && KeptCountOf(negated) is { } taken)
            return taken with { Per = -taken.Per };
        if (value is WaysValue { Ways: [var first, var second] })
        {
            var ways = new[] { first, second };
            // A value on whether the card itself is in your hand (Precise Cut: card.Pile?.Type == Hand ? hand's cards - 1 : hand's cards): as it plays
            // it's in the play pile, never your hand, so the way where it isn't.
            // The test itself, or a flag the code worked out from it (a local: ConditionValue).
            static bool InHand(ConditionLiteral test) => test.Holds && (Unstored(test.Test) is CompareValue { Operator: Comparison.Equal, Left: var left, Right: var right }
                && Unstored(left) is QueryValue { Name: "Type", Of: var pileOf } && Unstored(pileOf) is QueryValue { Name: "Pile", Of: var cardOf } && IsCard(cardOf)
                && Unstored(right) is ConstantValue { Value: var pileType } && HistoryQueryReader.LoadedEnumName("PileType", pileType) == "Hand"
                || Unstored(test.Test) is ConditionValue { Condition.Terms: [var flagTerm] } && flagTerm.Any(InHand));
            if (ways.Where(way => way.When.Terms is [var term] && term.Any(InHand)).ToList() is [var held]
                && ways.Single(way => !ReferenceEquals(way.When, held.When)) is var notHeld && IsNegationOf(notHeld.When, held.When.Terms[0]))
                return KeptCountOf(notHeld.Value);
            if (ways.Where(way => Unstored(way.Value) is ConstantValue { Value: 0 }).ToList() is not [{ When: { } absent }]
                || ways.Where(way => Unstored(way.Value) is not ConstantValue { Value: 0 }).ToList() is not [{ When: { } present, Value: var read }]
                || present.Terms is not [{ Count: > 0 } presentTests] || presentTests.Any(test => !test.Holds) || !IsNegationOf(absent, presentTests))
                return null;
            if (presentTests is [{ Test: var presentTest }] && IsTarget(presentTest)
                && Unstored(read) is QueryValue { Name: "GetPowerAmount", GenericArguments: [var power], Of: var holder } && IsTarget(holder))
                return Counting(SpireQoL.Sim.SimCounted.TargetPower, power: power);
            // The target's powers that are debuffs at their amount and aren't temporary (Rend: target?.Powers.Count(ShouldCountPower) ?? 0, decision #668).
            if (presentTests is [{ Test: var countedOn }] && IsTarget(countedOn)
                && Unstored(read) is QueryValue { Type: "Enumerable", Name: "Count", Arguments: [var powers, LambdaValue counts] }
                && Unstored(powers) is QueryValue { Name: "Powers", Of: var powersOf } && IsTarget(powersOf) && CountsLastingDebuffs(counts))
                return Counting(SpireQoL.Sim.SimCounted.TargetDebuffs);
            if (presentTests is [{ Test: var aliveTest }] && Unstored(aliveTest) is QueryValue { Name: "IsOstyAlive", Of: var alive } && IsCardsOwner(alive)
                && Unstored(read) is ArithmeticValue { Operator: "mul", Left: var maxHp, Right: var times }
                && Unstored(maxHp) is QueryValue { Name: "MaxHp", Of: var ostyOf } && IsOsty(ostyOf)
                && Unstored(times) is ConstantValue { Value: var factor })
                return Counting(SpireQoL.Sim.SimCounted.OstyMaxHp, factor);
            // Osty there (not null) and alive, by his own tests.
            if (presentTests.Count == 2 && presentTests.Any(test => IsOsty(test.Test))
                && presentTests.Any(test => Unstored(test.Test) is QueryValue { Name: "IsAlive", Of: var living } && IsOsty(living))
                && Unstored(read) is QueryValue { Name: "CurrentHp" or "MaxHp", Of: var hpOf } hp && IsOsty(hpOf))
                return Counting(hp.Name == "CurrentHp" ? SpireQoL.Sim.SimCounted.OstyHp : SpireQoL.Sim.SimCounted.OstyMaxHp);
            return null;
        }
        // The cards in one of its owner's piles: their hand's as the card plays (it's in the play pile then, so the hand without it: Precise Cut). Counted
        // by the list's Count or by Enumerable.Count() with no filter (Stack's discard pile, decision #733).
        var counted = value switch
        {
            QueryValue { Name: "Count", IsProperty: true, Of: var list } => list,
            QueryValue { Type: "Enumerable", Name: "Count", Arguments: [var list] } => list,
            _ => null,
        };
        if (Unstored(counted) is QueryValue { Name: "Cards", Of: var cards } && Unstored(cards) is QueryValue { Name: "GetPile", Arguments: [ConstantValue { Value: var pile }, var player] }
            && IsCardsOwner(player))
            return HistoryQueryReader.LoadedEnumName("PileType", pile) switch
            {
                "Draw" => Counting(SpireQoL.Sim.SimCounted.DrawPile),
                "Discard" => Counting(SpireQoL.Sim.SimCounted.DiscardPile),
                "Exhaust" => Counting(SpireQoL.Sim.SimCounted.ExhaustPile),
                "Hand" => Counting(SpireQoL.Sim.SimCounted.HandCards),
                _ => null,
            };
        return null;
    }

    /// <summary>
    /// A power filter that lets through exactly a power that's a debuff at its amount and isn't temporary (Rend's ShouldCountPower:
    /// power.TypeForCurrentAmount == PowerType.Debuff &amp;&amp; !(power is ITemporaryPower)): SimCounted.TargetDebuffs's count (decision #668).
    /// </summary>
    private static bool CountsLastingDebuffs(LambdaValue filter)
    {
        bool IsItem(ProgramValue? value) => Unstored(value) is ParameterValue { Name: var parameter } && parameter == filter.Parameter
                                            || Unstored(value) is NamedValue { Name: var named } && named == filter.Parameter;
        // A comparison as it holds: == where it holds, != where it fails, and the other way round.
        static bool Equal(ConditionLiteral test, out ProgramValue left, out ProgramValue right)
        {
            (left, right) = (NullValue.Instance, NullValue.Instance);
            if (Unstored(test.Test) is not CompareValue { Operator: Comparison.Equal or Comparison.NotEqual } compare) return false;
            (left, right) = (Unstored(compare.Left)!, Unstored(compare.Right)!);
            return compare.Operator == Comparison.Equal == test.Holds;
        }
        if (filter.Body.Terms is not [{ Count: 2 } tests]) return false;
        var debuff = tests.Any(test => Equal(test, out var left, out var right)
                                       && left is QueryValue { Name: "TypeForCurrentAmount", Of: var typed } && IsItem(typed)
                                       && right is ConstantValue { Value: var type } && HistoryQueryReader.LoadedEnumName("PowerType", type) == "Debuff");
        var lasting = tests.Any(test => Equal(test, out var left, out var right)
                                        && left is QueryValue { Name: "is", Type: SpireQoL.Sim.PowerRule.TemporaryInterface, Of: var tested } && IsItem(tested)
                                        && right is NullValue);
        return debuff && lasting;
    }

    /// <summary>A condition holds exactly where one of <paramref name="tests"/> fails: each of its ways one of those tests failing (not (a and b)).</summary>
    private static bool IsNegationOf(ProgramCondition condition, IReadOnlyList<ConditionLiteral> tests) =>
        condition.Terms.Count == tests.Count
        && condition.Terms.All(term => term is [var failed] && tests.Any(test => test.Holds != failed.Holds && test.Test.ToString() == failed.Test.ToString()));

    /// <summary>The value sums what an attack of the play dealt (its results' TotalDamage and OverkillDamage: Fisticuffs' block, Blossom Shot's Stretch).</summary>
    public static bool ReadsAttackResults(ProgramValue value) =>
        value.Parts().Any(part => part is ResultValue { Command: var command } && command.StartsWith("AttackCommand.", StringComparison.Ordinal)
                                  || part is QueryValue { Name: "Results" })
        && value.Parts().Any(part => part is QueryValue { Name: "TotalDamage" or "OverkillDamage" });

    /// <summary>
    /// The play deals a hit's damage again to the target's other side (Rain Shot, Omnislice: CreatureCmd.Damage of the first damage's
    /// TotalDamage + OverkillDamage to every other hittable creature on the receiver's side, its caps only): the attack's splash.
    /// </summary>
    public static bool SplashesDamage(Type cardType) => SplashesDamage(CardPrograms.Of(cardType));

    public static bool SplashesDamage(ModelProgram program) => program.Commands.Any(SplashOf);

    /// <summary>A CreatureCmd.Damage of what an earlier CreatureCmd.Damage dealt, to the others of its receiver's side (a splash).</summary>
    public static bool SplashOf(CommandStep command) =>
        Is(command, "CreatureCmd", "Damage") && command.Values.Count > 2
        && command.Values[2].Parts().Any(part => part is ResultValue { Command: "CreatureCmd.Damage" }) && command.Values[2].Parts().Any(part => part is QueryValue { Name: "TotalDamage" })
        && command.Values[1].Parts().Any(part => part is QueryValue { Name: "Except" });

    /// <summary>
    /// The play's damage to every enemy goes round again for each kill (Echoing Slash: a loop while a count stays above 0 around a
    /// CreatureCmd.Damage of every enemy, its code counting its results' kills, DamageResult.WasTargetKilled): AttackAction.RepeatPerKill.
    /// </summary>
    public static bool RepeatsPerKill(Type cardType) =>
        CardCode.Calls(cardType, "DamageResult", "get_WasTargetKilled")
        && CardPrograms.Of(cardType).All().OfType<LoopStep>().Any(loop =>
            loop.While is { Terms: [[{ Holds: true, Test: CompareValue { Operator: Comparison.Greater, Right: ConstantValue { Value: 0 } } }]] }
            && new ModelProgram("", loop.Body).Commands.Any(command => Is(command, "CreatureCmd", "Damage") && command.Values.Count > 1
                                                                      && command.Values[1].Parts().Any(part => part is QueryValue { Name: "HittableEnemies" })));

    /// <summary>
    /// Every command of the play reading a hit's overkill (DamageResult.OverkillDamage) is one the simulator follows: a splash (SplashOf), a
    /// block gain of what the attack dealt (BlockBaseOf: Fisticuffs) or Stretch from it (Blossom Shot); the card scan flags any other.
    /// </summary>
    public static bool OverkillReadsFollowed(Type cardType)
    {
        var readers = CardPrograms.Of(cardType).Commands.Where(command => command.Values.Any(value => value.Parts().Any(part => part is QueryValue { Name: "OverkillDamage" }))).ToList();
        return readers.Count > 0 && readers.All(command => SplashOf(command)
                                                           || Is(command, "CreatureCmd", "GainBlock") && BlockBaseOf(command, cardType) == SpireQoL.Sim.SimBlockBase.AttackDealt
                                                           || command.Command is { DeclaringType: "PowerCmd", Name: "Apply", GenericArguments: [nameof(MegaCrit.Sts2.Core.Models.Powers.StretchPower)] }
                                                              && command.Values.Count > 2 && ReadsAttackResults(command.Values[2]));
    }

    /// <summary>
    /// How many rounds a loop goes can be read from its code: a foreach over a collection read whole, or a counter below a bound read
    /// whole (i &lt; Repeat, i &lt; blockGains). The card scan holds a loop doing something the predictions count to it.
    /// </summary>
    public static bool RoundsReadable(LoopStep loop) =>
        loop.Items != null && !loop.Items.Parts().Any(part => part is UnknownValue)
        || loop.While is { Terms: [[{ Holds: true, Test: CompareValue { Operator: Comparison.Less or Comparison.LessOrEqual } bound }]] } && !bound.Right.Parts().Any(part => part is UnknownValue);

    // ---- orbs

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<Found>> ChannelSteps = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<Found>> EvokeSteps = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, IReadOnlyList<Found>> SlotSteps = new();

    /// <summary>The play's channels (OrbCmd.Channel&lt;T&gt;, or Channel of a random orb: Chaos, The Magician), in order.</summary>
    public static IReadOnlyList<Found> OrbChannels(Type cardType) => ChannelSteps.GetOrAdd(cardType, type => OrbChannels(CardPrograms.Of(type)));
    public static IReadOnlyList<Found> OrbChannels(ModelProgram program) => Find(program, command => Is(command, "OrbCmd", "Channel"));

    /// <summary>The play's evokes of your front orb (OrbCmd.EvokeNext: Dualcast, Quadcast, Multicast, Shatter), in order.</summary>
    public static IReadOnlyList<Found> OrbEvokes(Type cardType) => EvokeSteps.GetOrAdd(cardType, type => OrbEvokes(CardPrograms.Of(type)));
    public static IReadOnlyList<Found> OrbEvokes(ModelProgram program) => Find(program, command => Is(command, "OrbCmd", "EvokeNext"));

    /// <summary>The play's orb slots added or removed (OrbCmd.AddSlots, RemoveSlots: their count is the second argument).</summary>
    public static IReadOnlyList<Found> OrbSlotChanges(Type cardType) => SlotSteps.GetOrAdd(cardType, type => OrbSlotChanges(CardPrograms.Of(type)));
    public static IReadOnlyList<Found> OrbSlotChanges(ModelProgram program) =>
        Find(program, command => command.Command.DeclaringType == "OrbCmd" && command.Command.Name is "AddSlots" or "RemoveSlots");

    /// <summary>
    /// The orb a channel makes: its class's kind (Channel&lt;FrostOrb&gt;: Frost), Random for a random orb (a Channel given
    /// OrbModel.GetRandomOrb's orb), or null for an orb the simulator doesn't know.
    /// </summary>
    public static SpireQoL.Sim.OrbKind? OrbOf(CommandStep channel)
    {
        if (channel.Command.GenericArguments is [var orb])
            return orb.EndsWith("Orb", StringComparison.Ordinal) && SpireQoL.Sim.EnumNames.TryParse<SpireQoL.Sim.OrbKind>(orb[..^3], out var kind) && kind is not (SpireQoL.Sim.OrbKind.Unknown or SpireQoL.Sim.OrbKind.Random)
                ? kind : null;
        return channel.Values.Any(value => value.Parts().Any(part => part is QueryValue { Name: "GetRandomOrb" })) ? SpireQoL.Sim.OrbKind.Random : null;
    }

    /// <summary>The play channels or evokes orbs (OrbCmd.Channel, EvokeNext): its orbs' evokes are its simulation's.</summary>
    public static bool TouchesOrbs(Type cardType) => OrbChannels(cardType).Count > 0 || OrbEvokes(cardType).Count > 0;

    /// <summary>The simulator channels every orb the card does (each channel's orb is a kind it knows, or a random one).</summary>
    public static bool ChannelsKnownOrbs(Type cardType) => OrbChannels(cardType) is { Count: > 0 } channels && channels.All(channel => OrbOf(channel.Command) != null);

    /// <summary>
    /// The evokes go over every orb you have (a loop whose rounds are your orbs' count: Shatter), each orb evoked that many times; 0 when
    /// they evoke the front orb (Dualcast, Quadcast, Multicast).
    /// </summary>
    public static int EvokesPerOrbOfAll(Type cardType)
    {
        var evokes = OrbEvokes(cardType);
        var overAll = evokes.Where(evoke => evoke.Loops.Any(loop => loop.While?.Literals.Any(literal => literal.Test.Parts().Any(part => part is QueryValue { Name: "Orbs" })) == true)).ToList();
        return overAll.Count;
    }

    public static bool DiscardsOnlyPicks(Type cardType) => DiscardsOnlyPicks(CardPrograms.Of(cardType));

    /// <summary>
    /// Every card it discards is one you pick: each CardCmd.Discard (or DiscardAndDraw) follows a choice (CardSelectCmd) in its code
    /// (Acrobatics, Prepared, The Hermit), not the whole hand (Storm of Steel, Calculated Gamble). A pick is a card, never a particular
    /// one (decision #92): what only a particular card would do then (a Sly card playing itself) isn't followed.
    /// </summary>
    public static bool DiscardsOnlyPicks(ModelProgram program)
    {
        var picked = false;
        var discards = false;
        foreach (var step in program.All())
        {
            if (step is ChoiceStep) picked = true;
            if (step is CommandStep command && command.Command.DeclaringType == "CardCmd" && command.Command.Name is "Discard" or "DiscardAndDraw")
            {
                if (!picked) return false;
                discards = true;
            }
        }
        return discards;
    }

    private static bool Is(CommandStep command, string type, string name) => command.Command.DeclaringType == type && command.Command.Name == name;

    private static string? Argument(CommandStep command, int index) => index < command.Arguments.Count ? command.Arguments[index] : null;

    /// <summary>The commands not inside a loop.</summary>
    private static IEnumerable<CommandStep> Outside(IEnumerable<ProgramStep> steps)
    {
        foreach (var step in steps)
        {
            if (step is not CommandStep command) continue;
            yield return command;
            foreach (var inner in Outside(command.Inner)) yield return inner;
        }
    }
}
