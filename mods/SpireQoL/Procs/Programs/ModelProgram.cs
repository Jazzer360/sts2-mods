using System.Reflection;
using System.Reflection.Emit;

namespace SpireQoL.Procs.Programs;

/// <summary>
/// One step of a game method (a card's play, a monster's move, a model's hook), in the order its code runs it (decisions #182, #195,
/// docs/CARD_PROGRAMS.md).
/// </summary>
public abstract record ProgramStep(int Offset)
{
    /// <summary>
    /// Runs only when this holds (the tests on the way to it: an if around it, an early return before it), relative to the loop it's
    /// in; null on every way.
    /// </summary>
    public ProgramCondition? Condition { get; init; }

    /// <summary>
    /// Read from the test way of a test-mode branch whose way in a fight does the same but for how it's shown (decision #574: TestModeBranches): the
    /// fight's order of what it does to several creatures is the screen's, which the code read doesn't give.
    /// </summary>
    public bool FromTestMode { get; init; }

    /// <summary>" if ..." when it has a condition.</summary>
    protected string When => Condition != null ? " if " + Condition : "";
}

/// <summary>
/// A game command the code calls (CreatureCmd.GainBlock, PowerCmd.Apply&lt;T&gt;, the attack DamageCmd.Attack starts and Execute
/// runs), with where each of its arguments comes from.
/// </summary>
public sealed record CommandStep(int Offset, CodeMember Command, IReadOnlyList<string> Arguments) : ProgramStep(Offset)
{
    /// <summary>Its arguments as values (what the code works out for each: a card value, a count, a constant), in order.</summary>
    public IReadOnlyList<ProgramValue> Values { get; init; } = Array.Empty<ProgramValue>();

    /// <summary>An attack's builder calls (WithHitCount, Targeting, TargetingAllOpponents, BeforeDamage...), in order.</summary>
    public IReadOnlyList<string> Builder { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Where an attack's WithHitCount gets its count ("HitCount", "Repeat", a constant, "ResolveEnergyXValue" for an X-cost card's X);
    /// null when its builder sets none (one hit).
    /// </summary>
    public string? HitCount { get; init; }

    /// <summary>WithHitCount's argument as a value (Dismantle's {target Vulnerable: HitCount; else 1}, a card's X); null with no hit count (one hit).</summary>
    public ProgramValue? HitCountValue { get; init; }

    /// <summary>An attack's Targeting argument as a value (the creature it's aimed at: the play's target, Memento Mori's least-HP enemy); null with none.</summary>
    public ProgramValue? TargetValue { get; init; }

    /// <summary>
    /// The steps of a delegate the command is given and runs (ArrowCmd.ShootArrowAtTarget runs Blossom Shot's attack after the
    /// shot): they follow the command.
    /// </summary>
    public IReadOnlyList<ProgramStep> Inner { get; init; } = Array.Empty<ProgramStep>();

    /// <summary>
    /// What another power's own method is called on (Covered's InterceptPower.AddCoveredCreature on its applier's Intercept: the power found or applied
    /// there), or the monster a monster's base-class action is called on (base.Owner.Monster.SetMoveImmediate); null for a command.
    /// </summary>
    public ProgramValue? On { get; init; }

    /// <summary>
    /// Another power's own method's steps, as that power's code runs them (decision #451: InterceptPower.AddCoveredCreature's add to its own list of the
    /// creatures it covers), its parameters what the call passes and its this the power <see cref="On"/>: not the caller's steps (All doesn't go into
    /// them), read by the hook reader as changes to that power's state. Empty for a command.
    /// </summary>
    public IReadOnlyList<ProgramStep> Called { get; init; } = Array.Empty<ProgramStep>();

    /// <summary>"CreatureCmd.GainBlock", "PowerCmd.Apply&lt;VulnerablePower&gt;".</summary>
    public string Name => Command.ToString();

    public override string ToString() => Name + (Inner.Count > 0 ? " [" + string.Join(", ", Inner) + "]" : "") + When;
}

/// <summary>A player's pick in the middle of the play (CardSelectCmd): which card is theirs to choose, not whether the play goes on.</summary>
public sealed record ChoiceStep(int Offset, CodeMember Command) : ProgramStep(Offset)
{
    /// <summary>Where each of its arguments comes from (whose pile, whose pick: "Owner" is you), as a command's.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = Array.Empty<string>();

    /// <summary>Its arguments as values (the selector's prefs: how many at most; whose pile).</summary>
    public IReadOnlyList<ProgramValue> Values { get; init; } = Array.Empty<ProgramValue>();

    public override string ToString() => "choice " + Command.Name + When;
}

/// <summary>
/// A card the code makes (CombatState.CreateCard&lt;T&gt;: Jest's Sadness, Mourning Blow's): not a change by itself (a command adds it to
/// a pile, or the card turns into it after the play), but what it makes, by type, for the rules that ask (CardEffects.MakesSadness).
/// </summary>
public sealed record CreateStep(int Offset, string Card) : ProgramStep(Offset)
{
    /// <summary>Its arguments as values (CreateCard&lt;T&gt;(owner): whose card it is).</summary>
    public IReadOnlyList<ProgramValue> Values { get; init; } = Array.Empty<ProgramValue>();

    public override string ToString() => "create " + Card + When;
}

/// <summary>A loop: its body runs once per round (a foreach over cards, a for up to a value, a do-while).</summary>
public sealed record LoopStep(int Offset, string Over, IReadOnlyList<ProgramStep> Body) : ProgramStep(Offset)
{
    /// <summary>
    /// What its code tests to go round again (i &lt; Cards, MoveNext, Pillage's drawn card being an Attack while your hand has room),
    /// besides the loop's own condition; null when it can't be read (a jump back with no test).
    /// </summary>
    public ProgramCondition? While { get; init; }

    /// <summary>What a foreach goes over, as a value (the hand's cards, a filter of them, a pick's result); null for other loops.</summary>
    public ProgramValue? Items { get; init; }

    /// <summary>
    /// The counter its jump back compares (for (i = 0; i &lt; n; i++): decision #539), its start and its step as the code has them; null for a loop that
    /// tests none (a foreach).
    /// </summary>
    public LoopCounter? Counter { get; init; }

    public override string ToString() => (Over == "?" && While != null ? $"loop while {While}" : $"loop over {Over}") + $" [{string.Join(", ", Body)}]" + When;
}

/// <summary>
/// A counter loop's counter (decision #539): the value it's set to as the loop is entered and the constant each round adds to it, each an
/// <see cref="UnknownValue"/> where the code does anything else with it.
/// </summary>
public sealed record LoopCounter(ProgramValue Start, ProgramValue Step)
{
    /// <summary>It starts at 0 and goes up by one each round: a loop that compares it with n goes round n times.</summary>
    public bool CountsFromZeroByOne => Start is ConstantValue { Value: 0 } && Step is ConstantValue { Value: 1 };

    public override string ToString() => $"from {Start} by {Step}";
}

/// <summary>
/// A store to the model's own state (decision #195): a field or a property of its class or a base class of the game's, set to a value
/// (Queen's HasAmalgamDied, a counter a power keeps). Not a command, but what a later read of that state reads (a monster's conditional
/// move branch, the model's next hook).
/// </summary>
public sealed record StoreStep(int Offset, string Field, ProgramValue Value) : ProgramStep(Offset)
{
    /// <summary>
    /// What a command of the play gave back that the store sets a property of (a ResultPrefix store: the power Imitation Learning's PowerCmd.Apply gave);
    /// null for any other store.
    /// </summary>
    public ResultValue? Of { get; init; }

    public override string ToString() => "store " + Field + " = " + Value + When;
}

/// <summary>
/// A change to the model's own data (its GetInternalData object, decision #195): a call on one of its collections whose result the code
/// doesn't use (amountsForPlayedCards.Add(cardPlay.Card, base.Amount), a Remove made only for its out value), with its arguments. A store
/// to one of its plain fields is a StoreStep ("Data.etherealCount").
/// </summary>
public sealed record DataStep(int Offset, string Data, string Operation, IReadOnlyList<ProgramValue> Values) : ProgramStep(Offset)
{
    public override string ToString() => $"data {Data}.{Operation}({string.Join(", ", Values)})" + When;
}

/// <summary>
/// A change to a list the hook is given, by the code that runs it (ModifyShuffleOrder's cards: PerfectFit's Remove(base.Card), Insert(0,
/// base.Card)), whose result isn't used: the parameter, the list's method and its arguments.
/// </summary>
public sealed record ParameterListStep(int Offset, string Parameter, string Operation, IReadOnlyList<ProgramValue> Values) : ProgramStep(Offset)
{
    public override string ToString() => $"{Parameter}.{Operation}({string.Join(", ", Values)})" + When;
}

/// <summary>
/// A power's or relic's code changing a card through the card's own method, not a command (MummifiedHand's cardModel?.SetToFreeThisTurn()): the
/// card it's called on and its arguments. Read for powers and relics only (a card's own play reads its changes apart).
/// </summary>
public sealed record CardActionStep(int Offset, CodeMember Action, ProgramValue Card) : ProgramStep(Offset)
{
    public IReadOnlyList<ProgramValue> Values { get; init; } = Array.Empty<ProgramValue>();
    public override string ToString() => $"card {Card}.{Action.Name}({string.Join(", ", Values)})" + When;
}

/// <summary>
/// A power's or relic's own Flash() (this.Flash()): what the game shows as it acts, at its place in the code. Not a change, but where the
/// play check holds a prediction to a flash (decision #199).
/// </summary>
public sealed record FlashCall(int Offset) : ProgramStep(Offset)
{
    public override string ToString() => "flash" + When;
}

/// <summary>
/// A property a card's play or a potion's use sets on another of the game's objects (decision #434, as decision #429 holds a hook's model to it): its
/// class and property ("CardModel.BaseReplayCount"), what it's set on (Hidden Gem's random card of your draw pile, Transfigure's pick, each Strike of
/// yours, the power a command gave: its DynamicVars) and the value. A step the translation reads, or makes unknown; never nothing.
/// </summary>
public sealed record OtherStoreStep(int Offset, string Property, ProgramValue On, ProgramValue Value) : ProgramStep(Offset)
{
    public override string ToString() => $"store {On}.{Property[(Property.LastIndexOf('.') + 1)..]} = {Value}" + When;
}

/// <summary>
/// A method a card's play or a potion's use calls on another of the game's objects that changes it (decision #435, as decision #434 holds their
/// stores): the method (Transfigure's CardEnergyCost.AddThisCombat, Abundance's CardModel.SetToFreeThisTurn), what it's called on and its arguments.
/// A step the translation reads, or makes unknown; never nothing.
/// </summary>
public sealed record OtherCallStep(int Offset, CodeMember Method, ProgramValue On) : ProgramStep(Offset)
{
    public IReadOnlyList<ProgramValue> Values { get; init; } = Array.Empty<ProgramValue>();
    /// <summary>
    /// A power's own method's steps, as its code runs them on the power the call is on (The Bomb's SetDamage on the power its PowerCmd.Apply gave:
    /// a store to its own Damage), its parameters what the call passes; empty for any other method (the game's, not followed).
    /// </summary>
    public IReadOnlyList<ProgramStep> Inner { get; init; } = Array.Empty<ProgramStep>();
    /// <summary>The method by its class and name ("CardEnergyCost.AddThisCombat").</summary>
    public string Name => Method.DeclaringType + "." + Method.Name;
    public override string ToString() => $"call {On}.{Method.Name}({string.Join(", ", Values)})" + When;
}

/// <summary>Something the reader couldn't follow: the steps it holds or stands for aren't known.</summary>
public sealed record UnknownStep(int Offset, string Reason) : ProgramStep(Offset)
{
    /// <summary>
    /// A delegate whose code calls commands, left over for something outside the game's commands to run ("commands in a callback": a scene node's signal):
    /// its steps, the condition it was made on, and the values the code on that way handed the scene's nodes (what the node was made for: Rolling
    /// Boulder's HittableEnemies). Read only to hold a test-mode branch to it (ProgramReader.TestModeVerdict, decision #574).
    /// </summary>
    public IReadOnlyList<ProgramStep>? Callback { get; init; }
    public ProgramCondition? CallbackCondition { get; init; }
    public IReadOnlyList<ProgramValue> Shown { get; init; } = Array.Empty<ProgramValue>();

    public override string ToString() => "unknown: " + Reason + When;
}

/// <summary>
/// A game method as its code runs it (a card's play, a monster's move, a model's hook: decision #195): its steps in order, and what the
/// reader couldn't follow. <paramref name="Owner"/>: the class it was read from (the card, the monster, the power...).
/// </summary>
public sealed record ModelProgram(string Owner, IReadOnlyList<ProgramStep> Steps)
{
    public static readonly ModelProgram Empty = new("", Array.Empty<ProgramStep>());

    /// <summary>Every step, loops' bodies included, in order.</summary>
    public IEnumerable<ProgramStep> All() => Flatten(Steps);

    private static IEnumerable<ProgramStep> Flatten(IEnumerable<ProgramStep> steps)
    {
        foreach (var step in steps)
        {
            yield return step;
            if (step is LoopStep loop)
                foreach (var inner in Flatten(loop.Body)) yield return inner;
            if (step is CommandStep { Inner.Count: > 0 } command)
                foreach (var inner in Flatten(command.Inner)) yield return inner;
        }
    }

    public IEnumerable<CommandStep> Commands => All().OfType<CommandStep>();
    public IEnumerable<string> Unknowns => All().OfType<UnknownStep>().Select(step => step.Reason);

    public override string ToString() => Owner + ": " + string.Join(", ", Steps);
}

/// <summary>
/// The loaded game's programs of what you play or use, read once per type (decision #335): a card's OnPlay, a potion's OnUse as a play (its
/// target the play's: PotionPrograms.AsPlay), so every reading of a card's program (CardEffects, MadeCards, the step translation) reads a
/// potion's use the same way. And what they say about order.
/// </summary>
public static class CardPrograms
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, ModelProgram> Cache = new();

    /// <summary>The card's program, or a potion's use as a play (empty when its code can't be read).</summary>
    public static ModelProgram Of(Type cardType) => Cache.GetOrAdd(cardType, type =>
    {
        try
        {
            return typeof(MegaCrit.Sts2.Core.Models.PotionModel).IsAssignableFrom(type)
                ? PotionPrograms.AsPlay(ProgramReader.Read(type, RuntimeCode.Read, "OnUse"))
                : ProgramReader.Read(type, RuntimeCode.Read);
        }
        catch { return ModelProgram.Empty; }
    });

    /// <summary>
    /// Reads every given card's program into the cache: the game does it on a worker as the mod loads, so a fight never reads one on the game's
    /// thread (a card not read yet when a fight asks is read then, as before). Returns how many it read.
    /// </summary>
    public static int ReadAll(IEnumerable<Type> cardTypes)
    {
        var count = 0;
        foreach (var cardType in cardTypes)
        {
            Of(cardType);
            count++;
        }
        return count;
    }

    /// <summary>The program's first command whose name starts with <paramref name="first"/> comes before its first <paramref name="second"/>.</summary>
    internal static bool Before(ModelProgram program, string first, string second)
    {
        var firstAt = -1;
        var secondAt = -1;
        var index = 0;
        foreach (var command in program.Commands)
        {
            var name = command.Command.Name;
            if (firstAt < 0 && name.StartsWith(first, StringComparison.Ordinal)) firstAt = index;
            if (secondAt < 0 && (name.StartsWith(second, StringComparison.Ordinal) || name.EndsWith("And" + second, StringComparison.Ordinal))) secondAt = index;
            index++;
        }
        return firstAt >= 0 && secondAt >= 0 && firstAt <= secondAt;
    }
}

/// <summary>
/// The loaded game's potion programs (decisions #313, #335): each potion's OnUse read once per potion type, as a card's OnPlay is, and read as
/// a play: the creature it's used on (OnUse's target) is the play's target (cardPlay.Target), so the card translation reads whom each step acts
/// on the same way (the play's target, its player, its owner).
/// </summary>
public static class PotionPrograms
{
    /// <summary>The potion's use (its OnUse) as a play, or an empty program when its code can't be read.</summary>
    public static ModelProgram Of(Type potionType) => CardPrograms.Of(potionType);

    /// <summary>The play's target as a card's code reads it: cardPlay.Target.</summary>
    private static readonly QueryValue PlayTarget = new("CardPlay", "Target", new NamedValue("cardPlay"), Array.Empty<ProgramValue>(), "Creature") { IsProperty = true };

    /// <summary>
    /// A potion's OnUse read as a play (decision #335): its target parameter (a field of its state machine, or the parameter itself) is the play's
    /// target, in every value and in each argument's source ("target.Player" is "cardPlay.Target.Player").
    /// </summary>
    public static ModelProgram AsPlay(ModelProgram use) => use with { Steps = use.Steps.Select(AsPlay).ToList() };

    private static ProgramValue? Target(ProgramValue value) => value is NamedValue { Name: "target" } or ParameterValue { Name: "target" } ? PlayTarget : null;

    private static string Argument(string argument) =>
        argument == "target" ? "cardPlay.Target" : argument.StartsWith("target.", StringComparison.Ordinal) ? "cardPlay.Target" + argument["target".Length..] : argument;

    private static ProgramStep AsPlay(ProgramStep step)
    {
        var mapped = step with { Condition = step.Condition?.Map(Target) };
        return mapped switch
        {
            LoopStep loop => loop with { While = loop.While?.Map(Target), Items = loop.Items?.Map(Target), Body = loop.Body.Select(AsPlay).ToList() },
            ChoiceStep choice => choice with { Values = choice.Values.Select(value => value.Map(Target)).ToList(), Arguments = choice.Arguments.Select(Argument).ToList() },
            CreateStep create => create with { Values = create.Values.Select(value => value.Map(Target)).ToList() },
            StoreStep store => store with { Value = store.Value.Map(Target) },
            OtherStoreStep other => other with { On = other.On.Map(Target), Value = other.Value.Map(Target) },
            OtherCallStep call => call with { On = call.On.Map(Target), Values = call.Values.Select(value => value.Map(Target)).ToList() },
            CommandStep command => command with
            {
                Arguments = command.Arguments.Select(Argument).ToList(), Values = command.Values.Select(value => value.Map(Target)).ToList(),
                Inner = command.Inner.Select(AsPlay).ToList(), HitCountValue = command.HitCountValue?.Map(Target), TargetValue = command.TargetValue?.Map(Target),
            },
            CardActionStep action => action with { Card = action.Card.Map(Target), Values = action.Values.Select(value => value.Map(Target)).ToList() },
            DataStep data => data with { Values = data.Values.Select(value => value.Map(Target)).ToList() },
            _ => mapped,
        };
    }
}

/// <summary>
/// Reads a card's OnPlay (its async state machine, the local functions it calls) into a <see cref="ModelProgram"/>. Works on any
/// branch's code: types are matched by name, and the instructions come from the reader it's given (the loaded game's module, or
/// an assembly file's metadata in the tests). Reads code only, never the game's state or its RNG.
/// </summary>
public static class ProgramReader
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private const int MaxDepth = 3;

    /// <summary>Commands that only show or sound something: they change nothing.</summary>
    private static readonly HashSet<string> ShowOnlyTypes = new() { "Cmd", "SfxCmd", "VfxCmd", "TalkCmd", "ThinkCmd" };

    /// <summary>
    /// The game's helpers the simulator keeps by hand (decision #759: MelodyCmd, whose answers walk the fight's log past each Lose All Melodies): never read
    /// through, each call kept as the code makes it, for the readers to name (MelodyAsked, MelodyCounted); their commands are steps of their own (LoseAll).
    /// </summary>
    internal static readonly IReadOnlySet<string> HandModelledHelpers = new HashSet<string> { "MelodyCmd" };

    /// <summary>
    /// The melody a call asks whether a player holds (MelodyCmd.HasWahMelody(player), HasChoMelody, HasKiMelody, HasMelody(player, tag), v0.115.0), its
    /// player one <paramref name="isPlayer"/> accepts; null for anything else.
    /// </summary>
    internal static SpireQoL.Sim.SimCardTag? MelodyAsked(ProgramValue test, Func<ProgramValue, bool> isPlayer)
    {
        if (StepValues.Unstored(test) is not QueryValue { Type: "MelodyCmd", Of: null } call || call.Arguments.Count == 0 || !isPlayer(call.Arguments[0])) return null;
        return call switch
        {
            { Name: "HasWahMelody", Arguments.Count: 1 } => SpireQoL.Sim.SimCardTag.Wah,
            { Name: "HasChoMelody", Arguments.Count: 1 } => SpireQoL.Sim.SimCardTag.Cho,
            { Name: "HasKiMelody", Arguments.Count: 1 } => SpireQoL.Sim.SimCardTag.Ki,
            { Name: "HasMelody", Arguments: [_, var tag] } => MelodyTag(tag),
            _ => null,
        };
    }

    /// <summary>A melody tag the code names (a CardTag constant: Wah, Cho or Ki), or null.</summary>
    internal static SpireQoL.Sim.SimCardTag? MelodyTag(ProgramValue tag) =>
        StepValues.Unstored(tag) is ConstantValue { Value: var number } && HistoryQueryReader.LoadedEnumName("CardTag", number) is { } name
        && SpireQoL.Sim.EnumNames.TryParse<SpireQoL.Sim.SimCardTag>(name, out var parsed) && SpireQoL.Sim.SimKeys.IsMelody(parsed) ? parsed : null;

    /// <summary>A call counting a player's melodies (MelodyCmd.MelodyCount(player), v0.115.0), its player one <paramref name="isPlayer"/> accepts.</summary>
    internal static bool MelodyCounted(ProgramValue value, Func<ProgramValue, bool> isPlayer) =>
        StepValues.Unstored(value) is QueryValue { Type: "MelodyCmd", Name: "MelodyCount", Of: null, Arguments: [var player] } && isPlayer(player);

    /// <summary>
    /// A property of <paramref name="type"/>'s own, <paramref name="property"/>, whose type is one of the engine's (Godot's: a node, a tween): kept for
    /// the show, never a number a fight reads (Vantom.ScaleTween, decision #566).
    /// </summary>
    internal static bool KeepsAShowObject(Type type, string property) =>
        type.GetProperty(property, All)?.PropertyType.Namespace?.StartsWith("Godot", StringComparison.Ordinal) == true;

    /// <summary>A type of the game's scene (its namespace a ".Nodes" one: NCreature), by its simple name.</summary>
    internal static bool IsNodeType(Assembly assembly, string name) =>
        NodeTypes.GetOrAdd((assembly, name), key => GameClasses.Named(key.Assembly, key.Name).Any(type => type.Namespace?.Contains(".Nodes", StringComparison.Ordinal) == true));

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Assembly Assembly, string Name), bool> NodeTypes = new();

    /// <summary>
    /// A method of the model's own base class, or of a creature (Creature.SetNodeVisible: Infested's Wrigglers hidden until its death's animation
    /// ends), whose code only shows something (OrbModel.ActivatePassive: an event the orb's node hears; PlayEvokeSfx: a sound; PowerModel.StartPulsing):
    /// it stores nothing, and every call in it asks (a getter), shows (a show-only command, a node, a sound) or invokes a delegate, or is such a method
    /// itself. Read on <paramref name="model"/>'s code (the hook reader's scan, and the program reader's calls on another object).
    /// </summary>
    internal static bool ShowsOnlyCall(Type model, CodeMember member, Func<MethodBase, List<CodeOp>> read, int depth = 0)
    {
        if (depth > 2) return false;
        const BindingFlags declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        MethodInfo? method = null;
        var derives = false;
        for (var type = model.BaseType; type != null && !derives; type = type.BaseType) derives = type.Name == member.DeclaringType;
        if (derives)
        {
            for (var type = model.BaseType; type != null && method == null; type = type.BaseType)
                if (type.Name == member.DeclaringType) method = type.GetMethods(declared).FirstOrDefault(candidate => candidate.Name == member.Name && !candidate.IsAbstract);
        }
        // A creature's, or a monster class's (Vantom.ScaleTo, its sprite shrunk on screen as Shrink lands or goes: decision #566).
        else if (member.Namespace == "MegaCrit.Sts2.Core.Entities.Creatures" && member.DeclaringType == nameof(MegaCrit.Sts2.Core.Entities.Creatures.Creature)
                 || member.Namespace == "MegaCrit.Sts2.Core.Models.Monsters")
            method = model.Assembly.GetType(member.Namespace + "." + member.DeclaringType)?.GetMethods(declared)
                .FirstOrDefault(candidate => candidate.Name == member.Name && candidate.GetParameters().Length == member.ParameterCount && !candidate.IsAbstract);
        if (method == null) return false;
        List<CodeOp> ops;
        try { ops = read(BodyOf(method)); }
        catch { return false; }
        foreach (var instruction in ops)
        {
            if (instruction.OpCode == OpCodes.Stfld || instruction.OpCode == OpCodes.Stsfld) return false;
            if (!instruction.IsCall || instruction.Member is not { } called) continue;
            if (called.Name.StartsWith("get_", StringComparison.Ordinal) || called.Name == nameof(Action.Invoke) || called.Namespace.StartsWith("System", StringComparison.Ordinal)
                || called.Namespace.Contains(".Nodes", StringComparison.Ordinal) || called.Namespace.Contains(".Audio", StringComparison.Ordinal)
                || called.Namespace.StartsWith("Godot", StringComparison.Ordinal) || called.DeclaringType is "SfxCmd" or "VfxCmd") continue;
            // A creature's node on screen asked for (Creature.GetCreatureNode), or one of the engine's objects its class keeps for the show
            // (Vantom.ScaleTween: the tween it shrinks its sprite with).
            if (called.ReturnsValue && called.ParameterCount == 0 && IsNodeType(model.Assembly, called.ValueType)) continue;
            if (called.Name.StartsWith("set_", StringComparison.Ordinal) && called.DeclaringType == member.DeclaringType && method.DeclaringType is { } declaring
                && KeepsAShowObject(declaring, called.Name[4..])) continue;
            if (called.DeclaringType != member.DeclaringType || !ShowsOnlyCall(model, called, read, depth + 1)) return false;
        }
        return true;
    }

    public static ModelProgram Read(Type cardType, Func<MethodBase, List<CodeOp>> read, string method = "OnPlay", ReadingContext? context = null)
    {
        var body = Body(cardType, method);
        if (body == null) return new ModelProgram(cardType.Name, Array.Empty<ProgramStep>());
        var steps = new Reader(cardType, read, context ?? new ReadingContext()) { OwnCostActions = DrawHooks.Contains(method) }.Steps(body, depth: 0);
        return new ModelProgram(cardType.Name, steps);
    }

    /// <summary>
    /// The hooks a card's change to its own cost is read as a step in (decision #753: Kingly Kick's base.EnergyCost.AddThisCombat(-1) as it's drawn): the
    /// draw's two passes, where the engine follows the drawn card's cost (SimEngine.ChangeDrawnCost). Its play's own cost changes stay its own state, read apart.
    /// </summary>
    private static readonly IReadOnlySet<string> DrawHooks = new HashSet<string>(StringComparer.Ordinal) { "AfterCardDrawn", "AfterCardDrawnEarly" };

    /// <summary>
    /// What reading a method's test-mode branch gives (decision #574): "same: ..." where its two ways do the same and the test way is read, "differ: ..." where
    /// they don't (read as the code has them), null where nothing it does tests test mode.
    /// </summary>
    public static string? TestModeVerdict(Type owner, MethodBase method, Func<MethodBase, List<CodeOp>> read, ReadingContext? context = null) =>
        TestModeBranches.Read(new Reader(owner, read, context ?? new ReadingContext()) { BothTestModeWays = true }.Steps(BodyOf(method), depth: 0)).Verdict;

    /// <summary>
    /// Where a state machine's resume dispatch jumps into a loop from outside it (decision #800's rule that a resume isn't a way into the loop): how many
    /// jumps land at an await's resume or a try block's own dispatch, and each that lands anywhere else (its offsets). Held by StateMachineResumeTests.
    /// </summary>
    internal static (int AtResumes, IReadOnlyList<(int Jump, int Landing)> Elsewhere) DispatchesIntoLoops(MethodBase method, Func<MethodBase, List<CodeOp>> read) =>
        Flow.Of(read(method), method, new ReadingContext()).DispatchesIntoLoops();

    /// <summary>
    /// One method as its code runs it, read with <paramref name="owner"/> as the model whose code it is (an event option's handler, a lambda or a
    /// local function nested in the event's class or a base class's: decision #350), so its calls into the owner's own methods are followed.
    /// </summary>
    public static ModelProgram ReadMethod(Type owner, MethodBase method, Func<MethodBase, List<CodeOp>> read, ReadingContext? context = null) =>
        new(owner.Name, new Reader(owner, read, context ?? new ReadingContext()).Steps(BodyOf(method), depth: 0));

    /// <summary>
    /// A card's hook read with its changes to itself as steps too (decision #524): a method called on itself or a part of it (Pinpoint's
    /// base.EnergyCost.AddThisTurn(-amount)) an OtherCallStep, a property set on one (Kingly Punch's base.DynamicVars.Damage.BaseValue) an OtherStoreStep,
    /// each at its place with its condition, its own methods followed the same way. Only for where a card's hook the engine doesn't run acts
    /// (HookReader.UnknownWhereItActs); a play's own changes stay its own state, read apart.
    /// </summary>
    public static ModelProgram ReadWithOwnChanges(Type owner, MethodBase method, Func<MethodBase, List<CodeOp>> read, ReadingContext? context = null) =>
        new(owner.Name, new Reader(owner, read, context ?? new ReadingContext()) { OwnChanges = true }.Steps(BodyOf(method), depth: 0));

    /// <summary>
    /// A model's constructor (the one taking nothing), as its code runs it: its field initializers' stores (GlassOrb's _passiveVal = 4m), the
    /// fields a new instance starts with.
    /// </summary>
    public static ModelProgram ReadConstructor(Type owner, Func<MethodBase, List<CodeOp>> read, ReadingContext? context = null)
    {
        var constructor = owner.GetConstructors(All).FirstOrDefault(candidate => !candidate.IsStatic && candidate.GetParameters().Length == 0);
        return constructor == null ? new ModelProgram(owner.Name, Array.Empty<ProgramStep>()) : new ModelProgram(owner.Name, new Reader(owner, read, context ?? new ReadingContext()).Steps(constructor, depth: 0));
    }

    /// <summary>
    /// What a property of a card's type (or a base type's) returns, as a condition, read from its getter's code (Ftl.CanDrawCard: the plays
    /// finished this turn, fewer than PlayMax); null when there's no such property.
    /// </summary>
    public static ProgramCondition? ReadProperty(Type cardType, string property, Func<MethodBase, List<CodeOp>> read, ReadingContext? context = null)
    {
        for (var type = cardType; type != null; type = type.BaseType)
            if (type.GetProperty(property, All) is { GetMethod: { } getter })
                return new Reader(cardType, read, context ?? new ReadingContext()).Returned(getter);
        return null;
    }

    /// <summary>
    /// What a method of a model returns, as a condition (a monster's conditional move branch's lambda: Frog Knight's
    /// HasBeetleCharged || CurrentHp &gt;= MaxHp / 2), read with <paramref name="owner"/> as the model whose code it is.
    /// </summary>
    public static ProgramCondition ReadReturned(Type owner, MethodBase method, Func<MethodBase, List<CodeOp>> read, ReadingContext? context = null) =>
        new Reader(owner, read, context ?? new ReadingContext()).Returned(BodyOf(method));

    /// <summary>What a method of a model returns, as a value (Living Shield's GetAllyCount: a count of its living side but itself); null when no one way returns it.</summary>
    public static ProgramValue? ReadReturnedValue(Type owner, MethodBase method, Func<MethodBase, List<CodeOp>> read, ReadingContext? context = null) =>
        new Reader(owner, read, context ?? new ReadingContext()).ReturnedValue(BodyOf(method));

    /// <summary>
    /// What a method of a model returns on each way to a return (a Modify hook's early returns: Strength's 0 for another dealer, 0 for an
    /// unpowered hit, else base.Amount), in the code's order: the value of the first way whose condition holds (decision #195).
    /// </summary>
    public static WaysValue ReadReturnedWays(Type owner, MethodBase method, Func<MethodBase, List<CodeOp>> read, ReadingContext? context = null) =>
        new Reader(owner, read, context ?? new ReadingContext()).ReturnedWays(BodyOf(method));

    /// <summary>
    /// The value a method's out parameter holds at each of its returns (a Try hook's modifiedAmount), each way on the condition it's reached on;
    /// null when it has no out parameter of that name.
    /// </summary>
    public static WaysValue? ReadOutWays(Type owner, MethodBase method, string parameter, Func<MethodBase, List<CodeOp>> read, ReadingContext? context = null) =>
        new Reader(owner, read, context ?? new ReadingContext()).OutWays(BodyOf(method), parameter);

    /// <summary>
    /// The questions to the game's log of the fight (CombatManager.Instance.History) a model type's code asks (decision #191), each the value
    /// its code works out: read from every method of the type and of the types nested in it (its state machines, its lambdas), each the
    /// outermost value a call there works out that reads the log. One that uses a parameter of a helper of the type's own (Spite's
    /// LostHpThisTurn(creature)) is read where the helper is called, with what its caller passes.
    /// </summary>
    public static IReadOnlyList<(string Method, ProgramValue Query)> HistoryQueries(Type owner, Func<MethodBase, List<CodeOp>> read, ReadingContext? context = null)
    {
        var found = new List<(string Method, ProgramValue Query)>();
        var reader = new Reader(owner, read, context ?? new ReadingContext());
        var methods = new List<(Type Type, MethodBase Method, List<CodeOp> Ops)>();
        foreach (var type in new[] { owner }.Concat(CardCode.NestedTypes(owner)))
            foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
            {
                try { methods.Add((type, method, read(method))); }
                catch { /* no code to read */ }
            }
        static bool AsksTheLog(List<CodeOp> ops) => ops.Any(instruction => instruction.IsCall && instruction.Member is { Name: "get_History", DeclaringType: "CombatManager" });
        // A helper of the type's own that asks the log: read where it's called too, with what its caller passes.
        var helpers = methods.Where(entry => entry.Type == owner && !entry.Method.Name.StartsWith('<') && AsksTheLog(entry.Ops)
                && methods.Any(caller => caller.Method != entry.Method && caller.Ops.Any(instruction => instruction.IsCall && instruction.Member is { } called && called.DeclaringType == owner.Name && called.Name == entry.Method.Name)))
            .Select(entry => entry.Method.Name).ToHashSet();
        foreach (var (type, method, ops) in methods)
        {
            if (!AsksTheLog(ops) && !ops.Any(instruction => instruction.IsCall && instruction.Member is { } member
                    && (member.DeclaringType == owner.Name && helpers.Contains(member.Name) || reader.IsGameHelperAskingTheLog(member)))) continue;
            var own = type == owner && helpers.Contains(method.Name) ? ParameterNames(method).ToHashSet() : new HashSet<string>();
            var queries = new Dictionary<string, QueryValue>();
            foreach (var value in reader.HistoryValues(method, ops))
                foreach (var part in value.Parts())
                    if (part is QueryValue { Type: "Enumerable" } query && ReadsHistory(query)) queries.TryAdd(query.ToString(), query);
            // The last query of a chain (Where then Sum: the Sum), not the ones it's asked of; one that uses the helper's own parameters is
            // read where it's called.
            var sources = queries.Values.Where(query => query.Arguments.Count > 0).Select(query => query.Arguments[0].ToString()).ToHashSet();
            foreach (var (text, query) in queries)
                if (!sources.Contains(text)
                    && !query.Parts().Any(inner => inner is ParameterValue { Name: var name } && own.Contains(name) || inner is NamedValue { Name: var captured } && own.Contains(captured)))
                    found.Add((type.Name + "." + method.Name, query));
        }
        return found;
    }

    /// <summary>
    /// What each calculated value of a card multiplies its extra value by (CalculatedVar.WithMultiplier's lambda in its CanonicalVars: Finisher's
    /// Attacks finished this turn, Murder's cards drawn), by the value's name ("CalculatedHits", "CalculatedDamage"), as the lambda returns it.
    /// </summary>
    public static IReadOnlyDictionary<string, ProgramValue> CalculatedMultipliers(Type cardType, Func<MethodBase, List<CodeOp>> read, ReadingContext? context = null)
    {
        var found = new Dictionary<string, ProgramValue>();
        for (var type = cardType; type != null && found.Count == 0; type = type.BaseType)
        {
            if (type.GetProperty(Sts2Mods.Core.Game.ReflectedMembers.CanonicalVars.Name, All) is not { GetMethod: { } getter }) continue;
            List<CodeOp> ops;
            try { ops = read(getter); }
            catch { break; }
            foreach (var (createdValue, returned) in new Reader(cardType, read, context ?? new ReadingContext()).MultiplierValues(getter, ops))
            {
                // The value the multiplier is set on, past the builder calls made on it first (Unleash's new CalculatedDamageVar(Move).FromOsty():
                // each returns the value it's called on).
                var builtOn = createdValue;
                while (builtOn is QueryValue { Name: not ".ctor", Of: QueryValue { } inner } builder && builder.Type == inner.Type && builder.ValueType == builder.Type) builtOn = inner;
                if (builtOn is not QueryValue { Name: ".ctor" } created) continue;
                var name = created.Arguments.Count > 0 && created.Arguments[0] is NamedValue { Name: var text } && text.StartsWith('"') ? text.Trim('"')
                    : created.Type == "CalculatedDamageVar" ? "CalculatedDamage" : created.Type == "CalculatedBlockVar" ? "CalculatedBlock" : null;
                if (name != null) found.TryAdd(name, returned);
            }
        }
        return found;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Assembly, string), string> DynamicVarKeys = new();

    /// <summary>
    /// The key a property of DynamicVarSet looks its value up by, read from its getter's code (DynamicVars.Doom is _vars["DoomPower"]); the
    /// name itself when there's no such getter (an indexed key, or a key the code wrote).
    /// </summary>
    public static string DynamicVarKey(Assembly game, string property, Func<MethodBase, List<CodeOp>> read) => DynamicVarKeys.GetOrAdd((game, property), key =>
    {
        var set = key.Item1.GetType("MegaCrit.Sts2.Core.Localization.DynamicVars.DynamicVarSet");
        if (set?.GetProperty(key.Item2, BindingFlags.Instance | BindingFlags.Public)?.GetMethod is not { } getter) return key.Item2;
        try { return read(getter).FirstOrDefault(instruction => instruction.Text != null)?.Text ?? key.Item2; }
        catch { return key.Item2; }
    });

    /// <summary>A value reads the game's log of the fight (CombatManager.Instance.History).</summary>
    public static bool ReadsHistory(ProgramValue value) => value.Parts().Any(part => part is QueryValue { Name: "History", Type: "CombatManager" });

    /// <summary>
    /// The method of <paramref name="methods"/> a call names: its name and number of parameters, and among overloads that share both (DoomPower's
    /// GetDoomedCreatures(CombatSide) beside its static GetDoomedCreatures(IReadOnlyList&lt;Creature&gt;)), the one that's static or not as the call
    /// is, with the parameter types the call names. Null: none.
    /// </summary>
    internal static MethodInfo? Called(IEnumerable<MethodInfo> methods, CodeMember member)
    {
        var named = methods.Where(method => method.Name == member.Name && method.GetParameters().Length == member.ParameterCount).ToList();
        if (named.Count <= 1) return named.FirstOrDefault();
        var sameKind = named.Where(method => method.IsStatic != member.HasThis).ToList();
        if (sameKind.Count == 0) sameKind = named;
        if (sameKind.Count > 1 && member.ParameterTypes.Count == member.ParameterCount)
            return sameKind.FirstOrDefault(method => method.GetParameters().Select(parameter => parameter.ParameterType.Name).SequenceEqual(member.ParameterTypes, StringComparer.Ordinal)) ?? sameKind[0];
        return sameKind[0];
    }

    /// <summary>The method whose code runs: an async method's state machine's MoveNext, else the method itself.</summary>
    internal static MethodBase? Body(Type owner, string method) =>
        owner.GetMethods(All).FirstOrDefault(candidate => candidate.Name == method) is { } found ? BodyOf(found) : null;

    /// <summary>
    /// The code that runs for <paramref name="method"/>: an async method's state machine's MoveNext (the machine its
    /// AsyncStateMachine attribute names: each overload has its own), else the method itself.
    /// </summary>
    internal static MethodBase BodyOf(MethodBase method)
    {
        var machine = method.CustomAttributes.FirstOrDefault(attribute => attribute.AttributeType.Name == "AsyncStateMachineAttribute")?
            .ConstructorArguments.FirstOrDefault().Value as Type;
        return machine?.GetMethod(nameof(System.Runtime.CompilerServices.IAsyncStateMachine.MoveNext), All) ?? method;
    }

    internal static bool IsCommand(CodeMember member) =>
        member.Kind == CodeMemberKind.Method && member.Namespace == "MegaCrit.Sts2.Core.Commands" && !ShowOnlyTypes.Contains(member.DeclaringType)
        && !ShowsOnly(member.Name) && !Asks(member.Name) && !AsksAHandModelledHelper(member);

    /// <summary>A method of a set of whole numbers (HashSet&lt;int&gt;: decision #763's sets of the melody completions a model paid).</summary>
    internal static bool IsNumberSetCall(CodeMember member) =>
        member is { Kind: CodeMemberKind.Method, HasThis: true, DeclaringType: "HashSet`1", TypeArguments: ["Int32"] } && member.Namespace.StartsWith("System.Collections", StringComparison.Ordinal);

    /// <summary>
    /// A question to one of the helpers the simulator keeps by hand (HandModelledHelpers): a method that returns a value other than a task
    /// (MelodyCmd.AllMelodiesCompletion, decision #763), whatever its name: a value the readers name where the code uses it, never a step.
    /// </summary>
    private static bool AsksAHandModelledHelper(CodeMember member) =>
        HandModelledHelpers.Contains(member.DeclaringType) && member.ReturnsValue && !member.ValueType.StartsWith("Task", StringComparison.Ordinal);

    /// <summary>
    /// A hook the code tells its listeners itself (Hook.AfterDiedToDoom, awaited by DoomPower.DoomKill): a static method of the game's Hook class
    /// that returns a task.
    /// </summary>
    internal static bool IsHookTold(CodeMember member) =>
        member is { Kind: CodeMemberKind.Method, HasThis: false, DeclaringType: "Hook", Namespace: "MegaCrit.Sts2.Core.Hooks" } && member.ValueType.StartsWith("Task", StringComparison.Ordinal);

    /// <summary>
    /// A power's own action the card runs, awaited (Outbreak's PoisonPower.Trigger on each enemy's poison): a method of a power that
    /// returns a task, not a question (Get..., Is...). It's a step like a command, named by its power and method.
    /// </summary>
    internal static bool IsPowerAction(CodeMember member) =>
        member is { Kind: CodeMemberKind.Method, HasThis: true, Namespace: "MegaCrit.Sts2.Core.Models.Powers" } && member.ValueType.StartsWith("Task", StringComparison.Ordinal)
        && !Asks(member.Name) && !member.Name.StartsWith("get_", StringComparison.Ordinal);

    /// <summary>
    /// A power's own method that returns nothing and isn't a question, a property or a show (InterceptPower.AddCoveredCreature, DampenPower.AddCaster,
    /// AdaptablePower.DoRevive): it changes that power's state, as a task-returning one (IsPowerAction) acts.
    /// </summary>
    internal static bool IsPowerChange(CodeMember member) =>
        member is { Kind: CodeMemberKind.Method, HasThis: true, Namespace: "MegaCrit.Sts2.Core.Models.Powers" } && member.ValueType == typeof(void).Name && !member.Name.StartsWith('<')
        && member.Name != ".ctor" && !member.DeclaringType.StartsWith('<')
        && !member.Name.StartsWith("get_", StringComparison.Ordinal) && !member.Name.StartsWith("set_", StringComparison.Ordinal) && !Asks(member.Name) && !ShowsOnly(member.Name);

    /// <summary>
    /// A change a monster's code makes to one of the game's objects that no other reading of the reader's names (its own move rules' state machine:
    /// Tough Egg's MoveStateMachine.ForceCurrentState; a card's own method: Aeonglass's Wither.FakeUpgrade; its creature's: Punch Construct's
    /// SetCurrentHpInternal): an instance method of the game's that returns nothing or a task and isn't a question, a property or a show, outside the
    /// scene's nodes. A step like a command, named by its class and method, so the scan of every monster's commands holds it to a translation or a
    /// named gap (MonsterProgramTests), never dropped.
    /// </summary>
    internal static bool IsGameChange(CodeMember member) =>
        member is { Kind: CodeMemberKind.Method, HasThis: true } && member.Namespace.StartsWith("MegaCrit.Sts2.Core", StringComparison.Ordinal)
        && !member.Namespace.Contains(".Nodes", StringComparison.Ordinal) && !member.Namespace.Contains(".Bindings", StringComparison.Ordinal)
        && (member.ValueType == typeof(void).Name || member.ValueType == nameof(Task)) && !member.Name.StartsWith('<') && member.Name != ".ctor" && !member.DeclaringType.StartsWith('<')
        && !member.Name.StartsWith("get_", StringComparison.Ordinal) && !member.Name.StartsWith("set_", StringComparison.Ordinal) && !Asks(member.Name) && !ShowsOnly(member.Name)
        // An event subscribed to (base.Creature.Died += AfterDeath): its handler is a delegate the code makes, read as one (an acting handler left over
        // is "commands in a callback"), not a change of its own.
        && !member.Name.StartsWith("add_", StringComparison.Ordinal) && !member.Name.StartsWith("remove_", StringComparison.Ordinal)
        // A model's check that it's a copy it may change (AbstractModel.AssertMutable) throws or does nothing.
        && member.Name != "AssertMutable";

    /// <summary>
    /// A property set on one of the game's objects (a setter of the game's, outside the scene's nodes and the animation engine's bindings, that isn't a
    /// text a tooltip shows): what the reader reads as a store of its own where it names it, else as an unknown step (decision #429).
    /// </summary>
    internal static bool IsOtherStore(CodeMember member) =>
        member is { Kind: CodeMemberKind.Method, HasThis: true, ParameterCount: 1 } && member.Name.StartsWith("set_", StringComparison.Ordinal)
        && member.Namespace.StartsWith("MegaCrit.Sts2.Core", StringComparison.Ordinal) && !member.Namespace.Contains(".Nodes", StringComparison.Ordinal)
        && !member.Namespace.Contains(".Bindings", StringComparison.Ordinal) && !member.DeclaringType.StartsWith('<') && member.ParameterTypes is not ["String"];

    /// <summary>The reason an unknown step gives for a delegate the code keeps and runs ("a call to a delegate it keeps: stunMove").</summary>
    public const string HeldDelegateReason = "a call to a delegate it keeps: ";

    /// <summary>
    /// A delegate's Invoke that acts: an Action's, or a Func's whose task the code awaits (Func&lt;IReadOnlyList&lt;Creature&gt;, Task&gt;: a move's code, its
    /// result's GetAwaiter next), not a question (a filter's Func&lt;CardModel, bool&gt;, its answer used).
    /// </summary>
    internal static bool IsDelegateRun(CodeMember member, List<CodeOp> ops, int at) =>
        member is { Kind: CodeMemberKind.Method, HasThis: true, Name: nameof(Action.Invoke), Namespace: "System" }
        && (member.DeclaringType.StartsWith("Action", StringComparison.Ordinal)
            || member.DeclaringType.StartsWith("Func", StringComparison.Ordinal) && at + 1 < ops.Count && ops[at + 1] is { IsCall: true, Member.Name: "GetAwaiter" });

    /// <summary>
    /// The model itself or a part of it its code reaches through its own properties (base.EnergyCost, base.DynamicVars.Damage): its own state, not
    /// another object's. Its owner, its fight and what they hold are other objects.
    /// </summary>
    private static bool IsOwnPart(ProgramValue? value) => value switch
    {
        NamedValue { Name: "this" } => true,
        StoredValue kept => IsOwnPart(kept.Value),
        QueryValue { IsProperty: true, Name: "EnergyCost" or "DynamicVars" or "Keywords", Of: { } part } => IsOwnPart(part),
        QueryValue { Name: "Item", Of: { } indexed } => IsOwnPart(indexed),
        _ => false,
    };

    /// <summary>The reason an unknown step gives for a store on another of the game's objects ("a store on another object: ExtraRunFields.TestSubjectKills").</summary>
    public const string OtherStoreReason = "a store on another object: ";

    /// <summary>A card's replays (CardModel.BaseReplayCount), as a store on another object names the property.</summary>
    public const string ReplayCountStore = "CardModel.BaseReplayCount";

    /// <summary>
    /// The stores on another object in a power's or a relic's hook that its translation reads (decision #903: Sword Sage's replays on its owner's Sovereign
    /// Blades), each a step (OtherStoreStep) as a card's play's is; any other is an unknown step.
    /// </summary>
    private static readonly HashSet<string> HookStoresRead = new(StringComparer.Ordinal) { ReplayCountStore };

    /// <summary>
    /// The reason an unknown step gives for a call that changes another of the game's objects in a power's or a relic's code, that no reading names
    /// ("a call on another object: MerchantCardEntry.OnTryPurchaseWrapper").
    /// </summary>
    public const string OtherCallReason = "a call on another object: ";

    /// <summary>A store on another object's key among the reviewed ones: the class whose code makes it, and the property's class and name.</summary>
    public static string OtherStoreKey(string writer, CodeMember setter) => writer + ": " + setter.DeclaringType + "." + setter.Name[4..];

    /// <summary>
    /// An object the code makes itself, or a part of one (new MoveState(...) { MustPerformOnceBeforeTransitioning = true }: Illusion's revive move;
    /// Knowledge Demon's CombatState.CreateCard(...).DynamicVars["DisintegrationPower"]; a creature CombatState.CreateCreature makes), kept in a local or
    /// not: its set-up, read with what the code does with it (a power made first, a card made for a pick: their own named steps and gaps). A call on one
    /// that changes only it, before it's handed over, is its set-up too (Reader.IsSetUpCall, decision #642).
    /// </summary>
    private static bool IsMadeHere(ProgramValue? value) => value switch
    {
        StoredValue kept => IsMadeHere(kept.Value),
        // A struct built in place with properties set on it after (decision #798: a CardSelectorPrefs given Cancelable): the struct it's made as.
        FieldsSetValue { Of: var built } => IsMadeHere(built),
        QueryValue { Name: ".ctor" or "CreateCard" or "CreateCreature" or "ToMutable" or "CreateClone" } => true,
        QueryValue { Name: "is", Of: { } tested } => IsMadeHere(tested),
        QueryValue { IsProperty: true, Of: { } owner } => IsMadeHere(owner),
        QueryValue { Name: "Item", Of: { } indexed } => IsMadeHere(indexed),
        // An object initializer's next property (new MoveState(...) { FollowUpStateId = ..., MustPerformOnceBeforeTransitioning = true }): the code's dup
        // of the object reads back as the setter before it, on the object made.
        QueryValue { Name: var setter, Of: { } initialized } when setter.StartsWith("set_", StringComparison.Ordinal) => IsMadeHere(initialized),
        _ => false,
    };

    /// <summary>
    /// The stores on another of the game's objects a model's code makes that change nothing a fight reads, each reviewed from the code that reads
    /// that property (decision #429): what's shown, or the run's records outside the fight. Such a store is no step. Keyed by OtherStoreKey ("Writer:
    /// Class.Property"). Any other store on another object is an unknown step, never nothing.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> OtherStoresOutsideTheFight = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["TestSubject: ExtraRunFields.TestSubjectKills"] = "the run's count of Test Subjects killed (its TriggerDeadState, as Adaptable's AfterDeath brings it back), saved to your profile's progress at the run's end; the fight reads nothing of it (its title reads the profile's)",
        ["VitalSparkPower: AfflictionModel.Amount"] = "the amount of the Tainted on each of your cards, shown on them: what a Tainted card's play does is Vital Spark's own AfterCardPlayed, by its own Amount (Tainted's code reads its amount only for its hover tip)",
        ["Goopy: EnchantmentModel.Amount"] = "the amount of Goopy on the card's deck version (base.Card.DeckVersion.Enchantment.Amount++): the run's deck, which the fight's card doesn't read (its own Amount++ is its state)",
        ["BattlewornDummyTimeLimitPower: BattlewornDummyEventEncounter.RanOutOfTime"] = "the event's record that its fight's time ran out, read by the event once the fight is over (the power's escape is its step)",
        ["Claws: CardSelectorPrefs.Cancelable"] = "the pick screen's settings as it's obtained, outside a fight",
        ["Claws: CardSelectorPrefs.RequireManualConfirmation"] = "the pick screen's settings as it's obtained, outside a fight",
        ["GnarledHammer: CardSelectorPrefs.Cancelable"] = "the pick screen's settings as it's obtained, outside a fight",
        ["GnarledHammer: CardSelectorPrefs.RequireManualConfirmation"] = "the pick screen's settings as it's obtained, outside a fight",
        ["Kifuda: CardSelectorPrefs.Cancelable"] = "the pick screen's settings as it's obtained, outside a fight",
        ["Kifuda: CardSelectorPrefs.RequireManualConfirmation"] = "the pick screen's settings as it's obtained, outside a fight",
        ["ToyBox: RelicModel.IsWax"] = "the relics it gives as it's obtained marked wax, outside a fight (their melting is their own code's)",
        ["FurCoat: PlayerMapPointHistoryEntry.IsAffectedByFurCoat"] = "the map's history of the room, the run's record",
        ["SneckoEye: ConfusedPower.TestEnergyCostOverride"] = "a cost the game's own tests set on Confused: Snecko Eye passes on its own test value, -1 (none) unless a test of the game's sets it",
        ["FakeSneckoEye: ConfusedPower.TestEnergyCostOverride"] = "a cost the game's own tests set on Confused, as Snecko Eye's",
        ["CorpseSlug: CorpseSlug.StarterMoveIdx"] = "the Corpse Slugs' first moves set apart as the encounter's monsters are set up, before the fight's first roll (the board shows the move)",
        ["WaterfallGiant: Creature.HpDisplay"] = "how its HP is shown (Steam Eruption's TriggerAboutToBlowState): read where its power calls it as its creature's store (OwnCreaturePrefix)",
    };

    /// <summary>
    /// The calls of another of the game's objects' own methods a model's code makes that change nothing a fight reads, each reviewed from that method's
    /// code (decision #458), as OtherStoresOutsideTheFight's stores: no step. Keyed by OtherCallKey ("Writer: Class.Method").
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> OtherCallsOutsideTheFight = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["SurprisePower: GremlinMercNormal.MarkGoldStolen"] = "the encounter's note that its gold was stolen (GoldWasStolen = true), read by its CalculateGoldProportion: the gold reward's share after the fight",
        ["Claws: EnchantmentModel.ModifyCard"] = "only on its preview's way (CreateMaulFromOriginal's forPreview): the enchantment's copy on the Maul the pick screen shows, made for it; the Maul you get is enchanted by CardCmd.Enchant",
        ["NeowsBones: RewardsSet.Offer"] = "the offer of the set its AfterObtained makes (new RewardsSet(Owner).WithCustomRewards(rewards).WithSkippingDisallowed()), RewardsCmd.OfferCustom's own body less the skip: the rewards it offers are the RelicRewards its Select made, each read where it's made (what taking it does: its OnSelect's RelicCmd.Obtain, the relic a roll's); at Neow, outside a fight",
        ["NeowsBones: Rng.Shuffle"] = "main's order of its own list of Neow's relics (GetValidRelics(Owner).ToList(), made here) by the Rewards roll, before it offers the first two: which two is a roll, never read (beta's UnstableShuffle the same); at Neow, outside a fight",
    };

    /// <summary>A call of another object's method's key among the reviewed ones: the class whose code makes it, and the method's class and name.</summary>
    public static string OtherCallKey(string writer, CodeMember method) => writer + ": " + method.DeclaringType + "." + method.Name;

    /// <summary>
    /// What a monster does to its own move rules or itself through its base class (MonsterModel.SetMoveImmediate: Queen's Enrage when her
    /// Amalgam dies): an instance method of MonsterModel that isn't a question, a property or a show. A step like a command, named by its
    /// class and method.
    /// </summary>
    internal static bool IsModelAction(CodeMember member) =>
        member is { Kind: CodeMemberKind.Method, HasThis: true, DeclaringType: nameof(MegaCrit.Sts2.Core.Models.MonsterModel), Namespace: "MegaCrit.Sts2.Core.Models" }
        && (member.ValueType == typeof(void).Name || member.ValueType == nameof(Task)) && !member.Name.StartsWith('<')
        && !member.Name.StartsWith("get_", StringComparison.Ordinal) && !member.Name.StartsWith("set_", StringComparison.Ordinal) && !Asks(member.Name) && !ShowsOnly(member.Name);

    /// <summary>
    /// A card's own action (CardModel.SetToFreeThisTurn), or its cost's (decision #719: CardEnergyCost.SetThisCombat, Confused's): an instance method of
    /// CardModel or CardEnergyCost that returns nothing or a task and isn't a question, a property or a show.
    /// </summary>
    internal static bool IsCardAction(CodeMember member) =>
        member is { Kind: CodeMemberKind.Method, HasThis: true }
        && (member is { DeclaringType: nameof(MegaCrit.Sts2.Core.Models.CardModel), Namespace: "MegaCrit.Sts2.Core.Models" }
            || member is { DeclaringType: nameof(MegaCrit.Sts2.Core.Entities.Cards.CardEnergyCost), Namespace: "MegaCrit.Sts2.Core.Entities.Cards" })
        && (member.ValueType == typeof(void).Name || member.ValueType == nameof(Task)) && !member.Name.StartsWith('<')
        && !member.Name.StartsWith("get_", StringComparison.Ordinal) && !member.Name.StartsWith("set_", StringComparison.Ordinal) && !Asks(member.Name) && !ShowsOnly(member.Name);

    /// <summary>The prefix of a model's own data's plain fields among its state ("Data.etherealCount").</summary>
    public const string OwnDataPrefix = "Data.";

    /// <summary>
    /// The prefix of a collection one of the model's own properties holds, in a change to it (DataStep.Data: "Own.DoubledPowers", decision #494); its own
    /// data's collections have none.
    /// </summary>
    public const string OwnPropertyPrefix = "Own.";

    /// <summary>The prefix of a store to one of the model's own values ("DynamicVars.Damage", "DynamicVars.\"CardsLeft\"").</summary>
    public const string OwnVarPrefix = "DynamicVars.";

    /// <summary>The prefix of a property set on an object a hook is given ("Given.arrow.Status": a property set on an object a hook is given), never the model's own state.</summary>
    public const string GivenPrefix = "Given.";

    /// <summary>
    /// The prefix of a property a card's play sets on what one of its commands gave back ("Result.PlayerTarget": the power Imitation Learning's
    /// PowerCmd.Apply gave, aimed at the play's target's player: decision #322), never the card's own state.
    /// </summary>
    public const string ResultPrefix = "Result.";

    /// <summary>
    /// The prefix of a property set on its owner's monster as its class ("Monster.CorpseSlug.IsRavenous": ((CorpseSlug)base.Owner.Monster).IsRavenous =
    /// true), the monster's own state, never the model's.
    /// </summary>
    public const string OwnersMonsterPrefix = "Monster.";

    /// <summary>
    /// What a command gave back that the value is where the code is (<paramref name="reached"/>: the tests on the way there), kept in a local or not
    /// (a power PowerCmd.Apply gave); of a local stored on several ways (Imitation Learning's power: the one it found, else the one it applied), the
    /// one way the code there can be on. Null for anything else.
    /// </summary>
    private static ResultValue? Received(ProgramValue value, ProgramCondition reached) => value switch
    {
        StoredValue kept => Received(kept.Value, reached),
        ResultValue result => result,
        WaysValue ways when ways.Ways.Where(way => !ConditionReader.Exclusive(way.When, reached)).ToList() is [var only] => Received(only.Value, reached),
        _ => null,
    };

    /// <summary>
    /// Its owner's monster (base.Owner.Monster), cast to its class ((CorpseSlug)base.Owner.Monster) or tested as it and kept (base.Owner.Monster is
    /// BowlbugRock bowlbugRock: Imbalanced's), in a local or kept across awaits.
    /// </summary>
    private static bool IsOwnersMonster(ProgramValue value) => value switch
    {
        StoredValue kept => IsOwnersMonster(kept.Value),
        QueryValue { Name: "is", Of: { } tested } => IsOwnersMonster(tested),
        QueryValue { Name: "Monster", Of: QueryValue { Name: "Owner", Of: NamedValue { Name: "this" } } } => true,
        _ => false,
    };

    /// <summary>
    /// The monster of a creature the hook is given, where every way the code reaches the call tests that creature is its owner (Steam Eruption's
    /// ((WaterfallGiant)creature.Monster).TriggerAboutToBlowState() under creature == base.Owner; Burrowed's target.Monster kept and tested as a
    /// Tunneler, then tunneler.GetStunned() under target == base.Owner): its owner's monster there.
    /// </summary>
    private static bool IsGivenOwnersMonster(ProgramValue value, ProgramCondition reached)
    {
        static ProgramValue Monster(ProgramValue candidate) => candidate switch
        {
            StoredValue kept => Monster(kept.Value),
            QueryValue { Name: "is", Of: { } tested } => Monster(tested),
            _ => candidate,
        };
        var given = Monster(value) switch
        {
            QueryValue { Name: "Monster", Of: ParameterValue parameter } => parameter.Name,
            QueryValue { Name: "Monster", Of: NamedValue { Name: var named } } when named != "this" => named,
            _ => null,
        };
        if (given == null || reached.IsNever || reached.IsAlways) return false;
        static bool IsGiven(ProgramValue side, string name) => side is ParameterValue { Name: var parameter } && parameter == name || side is NamedValue { Name: var named } && named == name;
        static bool IsTheOwner(ProgramValue side) => side is QueryValue { Name: "Owner", Of: NamedValue { Name: "this" } };
        bool SaysOwner(ConditionLiteral literal) => literal.Test is CompareValue { Operator: Comparison.Equal or Comparison.NotEqual } compare
            && (compare.Operator == Comparison.Equal) == literal.Holds
            && (IsGiven(compare.Left, given) && IsTheOwner(compare.Right) || IsTheOwner(compare.Left) && IsGiven(compare.Right, given));
        return reached.Terms.All(term => term.Any(SaysOwner));
    }

    /// <summary>The prefix of a property set on a monster the hook makes before it joins ("Made.Wriggler.StartStunned"), set up for its CreatureCmd.Add.</summary>
    public const string MadeMonsterPrefix = "Made.";

    /// <summary>
    /// The prefix of a store a power's own method makes to that power's state, read where a monster's code calls it ("Power.SwipePower.StolenCard":
    /// decision #420), never the monster's own state.
    /// </summary>
    public const string OwnPowerPrefix = "Power.";

    /// <summary>The prefix of a property its owner's monster's method sets on its own creature ("Creature.HpDisplay").</summary>
    public const string OwnCreaturePrefix = "Creature.";

    /// <summary>
    /// The end of the place of a list's removal folded into what's left of the list (decision #422: list.RemoveAll(r =&gt; ...), read as Where(list, r =&gt;
    /// !test)): its test's literal is at the removal's offset and this, so a scan of the writes finds it read.
    /// </summary>
    public const string RemovedSite = ":removed";

    /// <summary>Whether a value holds a list's removal folded in (a literal at a RemovedSite, in a lambda inside it at any depth).</summary>
    public static bool HoldsARemoval(ProgramValue value) => value.Parts().Any(part => part is LambdaValue lambda
        && lambda.Body.Literals.Any(literal => literal.At.EndsWith(RemovedSite, StringComparison.Ordinal) || HoldsARemoval(literal.Test)));

    /// <summary>The prefix of a collection the code makes itself, in a local ("Local.wrigglers"), changed by a DataStep.</summary>
    public const string LocalPrefix = "Local.";

    /// <summary>
    /// The prefix of a property set on each item of a list the code goes over with ForEach ("Item.TwoTailedRat.CallForBackupCount": Call for Backup's
    /// every rat), the property's declaring class and its name, inside that ForEach's LoopStep.
    /// </summary>
    public const string ItemPrefix = "Item.";

    /// <summary>
    /// The DataStep operation of an item set into an array the code made empty (array[index] = item: its Values the index and the item, decision #696).
    /// </summary>
    public const string ArraySet = "ArraySet";

    /// <summary>The DataStep key of a collection the code made in a local: its name, or where it was stored when the code keeps no name ("Local.@12").</summary>
    public static string LocalKey(StoredValue local) => LocalPrefix + (local.Name.Length > 0 ? local.Name : "@" + local.Offset.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// The class of a monster the code makes to add to the fight ((Wriggler)ModelDb.Monster&lt;Wriggler&gt;().ToMutable(), in a local or not), or null.
    /// </summary>
    public static string? MadeMonster(ProgramValue? value) => value switch
    {
        StoredValue kept => MadeMonster(kept.Value),
        QueryValue { Name: "ToMutable", Of: QueryValue { Name: "Monster", Type: "ModelDb", GenericArguments: [var monster] } } => monster,
        _ => null,
    };

    /// <summary>The class of a monster or a power the code makes ((SandpitPower)ModelDb.Power&lt;SandpitPower&gt;().ToMutable(), in a local or not), or null.</summary>
    public static string? MadeModel(ProgramValue? value) => value switch
    {
        StoredValue kept => MadeModel(kept.Value),
        QueryValue { Name: "ToMutable", Of: QueryValue { Name: "Monster" or "Power", Type: "ModelDb", GenericArguments: [var model] } } => model,
        _ => null,
    };

    /// <summary>
    /// One of the model's own values a value names (base.DynamicVars.Damage, base.DynamicVars["CardsLeft"], kept in a local or not): the
    /// property, or the key as the code writes it ("\"CardsLeft\""); null for anything else.
    /// </summary>
    public static string? OwnVarName(ProgramValue? value) => value switch
    {
        StoredValue stored => OwnVarName(stored.Value),
        QueryValue { Type: "DynamicVarSet", Name: "Item", Arguments: [NamedValue key], Of: QueryValue { Name: "DynamicVars", Of: NamedValue { Name: "this" } } } => key.Name,
        QueryValue { Type: "DynamicVarSet", Name: var property, Arguments.Count: 0, Of: QueryValue { Name: "DynamicVars", Of: NamedValue { Name: "this" } } } => property,
        _ => null,
    };

    /// <summary>The model's own data: what its GetInternalData gives (this.GetInternalData&lt;Data&gt;(), or a local it's kept in).</summary>
    public static bool IsOwnData(ProgramValue? value) => value switch
    {
        StoredValue stored => IsOwnData(stored.Value),
        QueryValue { Name: "GetInternalData", Of: NamedValue { Name: "this" } } => true,
        _ => false,
    };

    private static bool ShowsOnly(string name) =>
        name.StartsWith("Preview", StringComparison.Ordinal) || name.StartsWith("TriggerAnim", StringComparison.Ordinal) || name.Contains("Vfx")
        || name.Contains("Wait") || name.StartsWith("Shake", StringComparison.Ordinal) || name.StartsWith("Play", StringComparison.Ordinal) && name.EndsWith("Anim", StringComparison.Ordinal);

    /// <summary>A question to the game (ArrowCmd.PlayerHasAnyArrows), not a change.</summary>
    private static bool Asks(string name) =>
        name.StartsWith("Is", StringComparison.Ordinal) || name.StartsWith("Has", StringComparison.Ordinal) || name.StartsWith("PlayerHas", StringComparison.Ordinal)
        || name.StartsWith("CreatureIs", StringComparison.Ordinal) || name.StartsWith("Find", StringComparison.Ordinal) || name.StartsWith("Get", StringComparison.Ordinal);

    /// <summary>Whether a static game helper asks the fight's log or calls another helper of its type (ProgramReader.Reader.AsksTheLog).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type Owner, string Name, int Parameters), bool> HelperAsks = new();

    /// <summary>A step with the values in its conditions, its values and its inner steps mapped (a delegate's this by its target: decision #307).</summary>
    public static ProgramStep BoundStep(ProgramStep step, Func<ProgramValue, ProgramValue?> replace) => Reader.Bound(step, replace);

    /// <summary>
    /// The names a method's parameters are read by, in order (decision #863): an override's are those of the method it overrides at its root (the game's
    /// hook: AbstractModel.AfterDamageReceived's target and dealer, CardModel.OnPlay's cardPlay), whatever the override names them (another mod's `victim`,
    /// `attacker`, `play`), so every rule that asks for a hook's parameter by the game's name reads it; any other method's are its own. A call's arguments
    /// are bound to a method's body by these names too.
    /// </summary>
    public static IReadOnlyList<string> ParameterNames(MethodBase method) => ReadNames.GetOrAdd(method, NamesOf);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<MethodBase, string[]> ReadNames = new();

    private static string[] NamesOf(MethodBase method)
    {
        var own = method.GetParameters().Select(parameter => parameter.Name ?? "").ToArray();
        if (OverriddenRoot(method) is not { } root) return own;
        var rooted = root.GetParameters();
        return rooted.Length == own.Length ? rooted.Select((parameter, index) => parameter.Name is { Length: > 0 } name ? name : own[index]).ToArray() : own;
    }

    /// <summary>
    /// The method an override overrides at its root (the base class's virtual it goes back to), found by name and parameter types up the base classes, as
    /// RoomReadings finds a hook's base: a branch's code read outside the game can't be asked for its base definition. Null for a method that overrides none.
    /// </summary>
    public static MethodInfo? OverriddenRoot(MethodBase method)
    {
        if (method is not MethodInfo { IsVirtual: true } info || info.Attributes.HasFlag(MethodAttributes.NewSlot)) return null;
        try
        {
            var types = info.GetParameters().Select(parameter => parameter.ParameterType.FullName ?? parameter.ParameterType.Name).ToList();
            MethodInfo? found = null;
            for (var type = info.DeclaringType?.BaseType; type != null; type = type.BaseType)
            {
                var declared = type.GetMethods(All & ~BindingFlags.Static).FirstOrDefault(candidate => candidate.Name == info.Name && candidate.IsVirtual
                    && candidate.GetParameters().Select(parameter => parameter.ParameterType.FullName ?? parameter.ParameterType.Name).SequenceEqual(types, StringComparer.Ordinal));
                if (declared == null) continue;
                found = declared;
                if (declared.Attributes.HasFlag(MethodAttributes.NewSlot)) break;
            }
            return found;
        }
        catch { return null; }
    }

    /// <summary>
    /// The name a parameter is read by where a state machine or a closure keeps it (decision #863): its field <paramref name="field"/> of the compiler's
    /// type <paramref name="holder"/> (&lt;OnPlay&gt;d__5, &lt;&gt;c__DisplayClass5_0), the name the method it's a parameter of reads it by
    /// (<see cref="ParameterNames"/>); null when that method can't be told (no parameter of that name, or methods that read it by different names).
    /// <paramref name="reading"/> is the type of the method being read (the state machine, the closure, or the model itself).
    /// </summary>
    private static string? KeptParameterName(Type reading, string holder, string field) =>
        KeptNames.GetOrAdd((reading, holder, field), key => KeptName(key.Reading, key.Holder, key.Field));

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Type Reading, string Holder, string Field), string?> KeptNames = new();

    private static string? KeptName(Type reading, string holder, string field)
    {
        try
        {
            // The model the compiler's types are nested in.
            var model = reading;
            while (model.Name.StartsWith('<') && model.DeclaringType != null) model = model.DeclaringType;
            if (KeepingMethod(model, holder) is not { } method) return null;
            var names = model.GetMethods(All).Where(candidate => candidate.Name == method)
                .Select(candidate => Array.FindIndex(candidate.GetParameters(), parameter => parameter.Name == field) is var index and >= 0 ? ParameterNames(candidate)[index] : null)
                .Where(name => name != null).Distinct(StringComparer.Ordinal).ToList();
            return names.Count == 1 ? names[0] : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// The method a compiler's type of <paramref name="model"/> keeps parameters for: a state machine's by its name (&lt;OnPlay&gt;d__5: OnPlay); a closure's by its
    /// lambdas' and local functions' names (&lt;OnPlay&gt;b__0), or those of another closure of the same method (&lt;&gt;c__DisplayClass5_1 for &lt;&gt;c__DisplayClass5_0,
    /// one scope inside it); null for any other.
    /// </summary>
    private static string? KeepingMethod(Type model, string holder)
    {
        if (holder.StartsWith('<') && holder.IndexOf(">d__", StringComparison.Ordinal) is var close and > 1 && !holder.StartsWith("<<", StringComparison.Ordinal)) return holder[1..close];
        const string closure = "<>c__DisplayClass";
        if (!holder.StartsWith(closure, StringComparison.Ordinal) || holder.IndexOf('_', closure.Length) is not (var scope and > 0)) return null;
        var ofTheMethod = holder[..(scope + 1)];
        var made = model.GetNestedTypes(All).Where(type => type.Name.StartsWith(ofTheMethod, StringComparison.Ordinal))
            .SelectMany(type => type.GetMethods(All)).Select(method => method.Name)
            .Where(name => name.StartsWith('<') && name.IndexOf('>') is var end and > 1 && name.Length > end + 1 && name[end + 1] is 'b' or 'g')
            .Select(name => name[1..name.IndexOf('>')]).Distinct(StringComparer.Ordinal).ToList();
        return made.Count == 1 ? made[0] : null;
    }

    private sealed class Reader
    {
        private readonly Type _card;
        private readonly Func<MethodBase, List<CodeOp>> _read;

        /// <summary>How deep in game helpers this reader is (a static helper of the game's it follows for a question to the fight's log).</summary>
        private readonly int _helperDepth;

        /// <summary>What this reading cut short (decision #779): one for the reading, handed to every reader and flow it makes.</summary>
        private readonly ReadingContext _context;

        public Reader(Type card, Func<MethodBase, List<CodeOp>> read, ReadingContext context, int helperDepth = 0)
        {
            _card = card;
            _read = read;
            _context = context;
            _helperDepth = helperDepth;
        }

        /// <summary>The key a property of DynamicVarSet looks its value up by, read from its getter in this code's game (ProgramReader.DynamicVarKey).</summary>
        private string VarKeyOf(string property) => DynamicVarKey(_card.Assembly, property, _read);

        /// <summary>
        /// A method of a monster's class read where its owner's power calls it on that monster (decision #275): a property it sets on its own creature
        /// (base.Creature.HpDisplay) is a store, "Creature.HpDisplay", the power's owner's.
        /// </summary>
        public bool ForOwnersPower { get; init; }

        /// <summary>
        /// A power's own method read where a monster's code calls it (decision #420): a change it makes to one of the game's objects no other reading
        /// names (Swipe's PlayerMapPointHistoryEntry.MarkLootStolen) is a step, as in the monster's own code (IsGameChange).
        /// </summary>
        public bool ForMonster { get; init; }

        /// <summary>The parameter of a ForEach's lambda being read (its item): a property set on it is a store, "Item." and the property (ItemPrefix).</summary>
        public string? ItemParameter { get; init; }

        /// <summary>A card's changes to itself are steps too (ReadWithOwnChanges, decision #524): a call on itself or a part of it, a property set on one.</summary>
        public bool OwnChanges { get; init; }

        /// <summary>
        /// A card's own cost's method called on its own cost is a card action step (decision #753: Kingly Kick's base.EnergyCost.AddThisCombat(-1) in its
        /// AfterCardDrawn), as a power's call on a card's cost is: set by Read for a card's draw hooks.
        /// </summary>
        public bool OwnCostActions { get; init; }

        /// <summary>Both ways of a test-mode branch kept as the code has them (TestModeVerdict's reading).</summary>
        public bool BothTestModeWays { get; init; }

        public List<ProgramStep> Steps(MethodBase method, int depth)
        {
            List<CodeOp> ops;
            try { ops = _read(method); }
            catch (Exception ex) { return new List<ProgramStep> { new UnknownStep(0, $"{method.Name} can't be read ({ex.GetType().Name})") }; }
            var flow = Flow.Of(ops, method, _context, depth < MaxDepth ? LambdaOf : null, depth < MaxDepth ? HelperValue : null, VarKeyOf);
            var steps = new List<ProgramStep>();
            Parse(flow, 0, flow.Ops.Count, steps, outer: null, depth);
            // A test-mode branch whose two ways do the same: the test way read (decision #574).
            return depth == 0 && !BothTestModeWays ? TestModeBranches.Read(steps).Steps : steps;
        }

        /// <summary>What a method returns, as a condition (a getter's value).</summary>
        public ProgramCondition Returned(MethodBase method) => Flow.Of(_read(method), method, _context, LambdaOf, HelperValue, VarKeyOf).Returned();

        /// <summary>What a method returns, as a value (null when no one way returns it).</summary>
        public ProgramValue? ReturnedValue(MethodBase method) => Flow.Of(_read(method), method, _context, LambdaOf, HelperValue, VarKeyOf).ReturnedValue();

        /// <summary>What a method returns on each way to a return, in order.</summary>
        public WaysValue ReturnedWays(MethodBase method) => Flow.Of(_read(method), method, _context, LambdaOf, HelperValue, VarKeyOf).ReturnedWays();

        public WaysValue? OutWays(MethodBase method, string parameter) => Flow.Of(_read(method), method, _context, LambdaOf, HelperValue, VarKeyOf).OutWays(parameter);

        /// <summary>
        /// Each WithMultiplier call in a method's code (a card's CanonicalVars): the calculated value it's asked of, and what its lambda
        /// returns, read from the lambda's own code (its own lambdas followed): its one value, or where it returns on several ways, each way's
        /// (Helix Drill's: decision #674).
        /// </summary>
        public List<(ProgramValue Created, ProgramValue Returned)> MultiplierValues(MethodBase method, List<CodeOp> ops)
        {
            var flow = Flow.Of(ops, method, _context, LambdaOf, HelperValue, VarKeyOf);
            var values = new List<(ProgramValue, ProgramValue)>();
            for (var i = 0; i < flow.Ops.Count; i++)
            {
                if (!flow.Ops[i].IsCall || flow.Ops[i].Member is not { Name: "WithMultiplier" }) continue;
                try
                {
                    if (flow.ValueBefore(i + 1) is not QueryValue { Of: { } created }) continue;
                    CodeMember? pointer = null;
                    for (var back = i - 1; back >= 0 && back >= i - 8 && pointer == null; back--)
                        if (flow.Ops[back].OpCode == OpCodes.Ldftn) pointer = flow.Ops[back].Member;
                    if (pointer == null || Lambda(pointer) is not { } body) continue;
                    var bodyFlow = Flow.Of(_read(body), body, _context, LambdaOf, HelperValue, VarKeyOf);
                    if ((bodyFlow.ReturnedValue() ?? bodyFlow.ReturnedWays()) is { } returned) values.Add((created, returned));
                }
                catch
                {
                    // not read
                }
            }
            return values;
        }

        /// <summary>The values the calls in a method's code work out that read the game's log of the fight (decision #191).</summary>
        public List<ProgramValue> HistoryValues(MethodBase method, List<CodeOp> ops)
        {
            var flow = Flow.Of(ops, method, _context, LambdaOf, HelperValue, VarKeyOf);
            var values = new List<ProgramValue>();
            for (var i = 0; i < flow.Ops.Count; i++)
            {
                if (!flow.Ops[i].IsCall || flow.Ops[i].Member is not { ReturnsValue: true }) continue;
                ProgramValue value;
                try { value = flow.ValueBefore(i + 1); }
                catch { continue; }
                if (ReadsHistory(value)) values.Add(value);
            }
            return values;
        }

        /// <summary>
        /// What a helper of the card's own (not async: SecondWind.GetCards, FlakCannon.GetStatuses) returns, from its one way to a return,
        /// with its parameters as the call passes them; null when it isn't one or can't be read.
        /// </summary>
        private ProgramValue? HelperValue(CodeMember member, IReadOnlyList<ProgramValue> passed)
        {
            // A static helper of the game's that asks the fight's log (v0.114.0's MelodyCmd.PlayedChoThisTurn(Owner): PlayedThisTurn(player, Cho)): what it
            // returns, with its parameters bound to what the call passes (decision #191).
            if (member is { Kind: CodeMemberKind.Method, ReturnsValue: true, HasThis: false } && member.DeclaringType != _card.Name && _helperDepth < 2
                && member.Namespace.StartsWith("MegaCrit.Sts2.Core", StringComparison.Ordinal) && !member.ValueType.StartsWith("Task", StringComparison.Ordinal)
                && _card.Assembly.GetType(member.Namespace + "." + member.DeclaringType) is { } helperOwner && IsGameHelperAskingTheLog(member))
            {
                var helped = new Reader(helperOwner, _read, _context, _helperDepth + 1).HelperValue(member, passed);
                return helped != null && ReadsHistory(helped) ? helped : null;
            }
            if (member.Kind != CodeMemberKind.Method || !member.ReturnsValue || member.Name.StartsWith("get_", StringComparison.Ordinal) || member.DeclaringType != _card.Name) return null;
            if (Called(_card.GetMethods(All), member) is not MethodInfo found
                || BodyOf(found) != found) return null;
            try
            {
                // Read once per reading, its parameters as they're named (decision #799: CardKeywordExtensions.GetCardText, called for each of a card's
                // keywords), each call binding them to what it passes; read again where the read cut something short, so each cut is counted as before.
                var key = (_card, (MethodBase)found, _helperDepth);
                if (!_context.ReadsEveryHelperAgain && _context.HelperReturns.TryGetValue(key, out var returned)) _context.KeptHelperUsed();
                else
                {
                    var cuts = _context.CutCount;
                    returned = HelperReturned(found);
                    if (_context.CutCount == cuts && !_context.ReadsEveryHelperAgain) _context.HelperReturns[key] = returned;
                }
                if (returned == null) return null;
                var names = ParameterNames(found).ToList();
                // A parameter, or a lambda's capture of it (a closure's field named after it: Spite's creature in its Any).
                return returned.Map(value => value is ParameterValue or NamedValue && names.FindIndex(name => name == (value as ParameterValue)?.Name || name == (value as NamedValue)?.Name) is var index and >= 0 && index < passed.Count
                    ? passed[index] : null);
            }
            catch { return null; }
        }

        /// <summary>What a helper's code returns, its parameters by name (<see cref="HelperValue"/>); null when it isn't read.</summary>
        private ProgramValue? HelperReturned(MethodInfo found)
        {
            var flow = Flow.Of(_read(found), found, _context, LambdaOf, helperOf: _helperDepth is > 0 and < 3 ? new Reader(_card, _read, _context, _helperDepth + 1).HelperValue : null, varKeyOf: VarKeyOf);
            // Two ways to a return that are a ?. chain (Frantic Escape's CombatState?.Enemies.FirstOrDefault(...): null where its CombatState isn't
            // there): both, each on its condition (decision #322), where its value is read. Only that shape: any other helper's ways stay unread.
            var returned = flow.ReturnedValue() ?? (flow.ReturnedWays() is { Ways.Count: 2 } ways && ConditionReader.Chained(ways) is { } chained && !chained.Parts().Any(part => part is UnknownValue) ? ways : null);
            if (returned == null) return null;
            // A list it makes and fills (Soul.Create's Souls, a CreateCard each round of a loop): the call itself, which says what's in it
            // (MadeCards reads Soul.Create(owner, amount)'s count), where the list it returns would say only that it was made.
            if (returned is StoredValue { Value: QueryValue { Name: ".ctor" } list } && list.Type.StartsWith("List", StringComparison.Ordinal)) return null;
            // The same on one of its ways (decision #594: Fur Coat's GetMarkedCoords, null until its marks are set, else a list of them it fills).
            if (returned is WaysValue { Ways: var returnedWays } && returnedWays.Any(way => (way.Value is StoredValue { Value: var made } ? made : way.Value) is QueryValue { Name: ".ctor" } madeList
                && madeList.Type.StartsWith("List", StringComparison.Ordinal))) return null;
            return returned;
        }

        /// <summary>
        /// The game helper's code asks the fight's log, or calls another helper of its type (that may): only those are followed, once each.
        /// </summary>
        public bool IsGameHelperAskingTheLog(CodeMember member) =>
            member is { Kind: CodeMemberKind.Method, ReturnsValue: true, HasThis: false } && member.DeclaringType != _card.Name
            && member.Namespace.StartsWith("MegaCrit.Sts2.Core", StringComparison.Ordinal) && !member.ValueType.StartsWith("Task", StringComparison.Ordinal)
            && !HandModelledHelpers.Contains(member.DeclaringType)
            && _card.Assembly.GetType(member.Namespace + "." + member.DeclaringType) is { } owner && AsksTheLog(owner, member);

        private bool AsksTheLog(Type owner, CodeMember member) => HelperAsks.GetOrAdd((owner, member.Name, member.ParameterCount), key =>
        {
            if (key.Owner.GetMethods(All).FirstOrDefault(method => method.Name == key.Name && method.GetParameters().Length == key.Parameters) is not { } found) return false;
            try
            {
                return _read(found).Any(instruction => instruction.IsCall && instruction.Member is { } called
                    && (called is { Name: "get_History", DeclaringType: "CombatManager" } || called.DeclaringType == key.Owner.Name && !called.HasThis));
            }
            catch { return false; }
        });

        /// <summary>How deep in lambdas the one being read is (a lambda's own lambdas are read up to a few deep).</summary>
        private int _lambdaDepth;

        /// <summary>A lambda inside a lambda being read: read as one is, a level deeper.</summary>
        private LambdaValue? NestedLambdaOf(CodeMember member)
        {
            _lambdaDepth++;
            try { return LambdaOf(member); }
            finally { _lambdaDepth--; }
        }

        /// <summary>A lambda the code makes (a predicate for Any, Where...): its parameter and what it returns.</summary>
        private LambdaValue? LambdaOf(CodeMember member)
        {
            if (Lambda(member) is not { } body) return null;
            try
            {
                // A lambda inside it is read too (Book Repair Knife's c => c.Powers.All(p => p.ShouldOwnerDeathTriggerFatal())).
                var flow = Flow.Of(_read(body), body, _context, lambdaOf: _lambdaDepth < 3 ? NestedLambdaOf : null, helperOf: null, varKeyOf: VarKeyOf);
                var parameter = body.GetParameters() is { Length: > 0 } parameters ? parameters[0].Name ?? "x" : "x";
                return new LambdaValue(parameter, flow.Returned());
            }
            catch { return null; }
        }

        /// <summary>
        /// The steps of ops[start, end): commands in order, loops as bodies, each step with the condition it runs on (the tests on the way
        /// to it), inside <paramref name="outer"/> (the loop it's in: its own condition isn't repeated on each step).
        /// </summary>
        private void Parse(Flow flow, int start, int end, List<ProgramStep> into, ProgramCondition? outer, int depth)
        {
            var ops = flow.Ops;
            List<ProgramStep>? callback = null;
            MethodBase? callbackFrom = null;
            ProgramCondition? callbackCondition = null;
            // The values the code hands the scene's nodes, each with the condition it does on (a leftover callback's Shown).
            var shown = new List<(ProgramCondition? Condition, ProgramValue Value)>();
            for (var i = start; i < end; i++)
            {
                var instruction = ops[i];
                // A loop that starts here (a backward jump to this instruction later on): its body up to that jump.
                if (flow.LoopEndAt(i) is { } loopEnd && loopEnd < end)
                {
                    var entry = flow.LoopEntry(i);
                    if (entry is { IsNever: false })
                    {
                        var body = new List<ProgramStep>();
                        Parse(flow, i, loopEnd, body, entry, depth);
                        if (body.Count > 0)
                            into.Add(new LoopStep(instruction.Offset, flow.LoopOver(i, loopEnd), body)
                                { Condition = Relative(entry, outer), While = flow.While(i, loopEnd), Items = flow.LoopItems(i), Counter = flow.Counter(i, loopEnd) });
                    }
                    i = loopEnd;
                    continue;
                }
                if (flow.IsNoise(i) || instruction.IsBranch) continue;
                // Code no way reaches (a handler, a resume point): nothing of it runs in a play.
                if (flow.ReachedAt(i) is not { IsNever: false } reached) continue;
                var condition = Relative(reached, outer);
                // A store to the model's own state (this.HasAmalgamDied = true): a step of its own, for what reads that state later.
                if (instruction.OpCode == OpCodes.Stfld && instruction.Member is { Kind: CodeMemberKind.Field } field && OwnState(field) is { } stored
                    && flow.StoreReceiver(i) is NamedValue { Name: "this" })
                {
                    into.Add(new StoreStep(instruction.Offset, stored, flow.ValueBefore(i)) { Condition = condition });
                    continue;
                }
                // A store to a plain field of the model's own data (data.etherealCount++): its state, as "Data.etherealCount".
                if (instruction.OpCode == OpCodes.Stfld && instruction.Member is { Kind: CodeMemberKind.Field } dataField && IsOwnDataType(dataField.DeclaringType)
                    && IsOwnData(flow.StoreReceiver(i)))
                {
                    into.Add(new StoreStep(instruction.Offset, OwnDataPrefix + dataField.Name, flow.ValueBefore(i)) { Condition = condition });
                    continue;
                }
                // A plain field of the model's own data set to its default through its address (GetInternalData<Data>().damageReceivedThisTurn = default:
                // ldflda, then initobj: Hardened Shell's count as each side's turn starts): a store of 0, as "Data.damageReceivedThisTurn".
                if (instruction.OpCode == OpCodes.Ldflda && i + 1 < end && ops[i + 1].OpCode == OpCodes.Initobj && instruction.Member is { Kind: CodeMemberKind.Field } clearedField
                    && IsOwnDataType(clearedField.DeclaringType) && IsOwnData(flow.ReceiverValue(i, arguments: 0)))
                {
                    into.Add(new StoreStep(instruction.Offset, OwnDataPrefix + clearedField.Name, new ConstantValue(0)) { Condition = condition });
                    continue;
                }
                // An item set into an array the code made empty itself (new CardModel[n]), held in a local or the state machine's field (Call of the Void's
                // array[i] = First(GetDistinctForCombat(...)) each round, decision #696): a step on it, "Local.array" ArraySet, its index and item, which a make's
                // pool reads as it reads a list's fills (MadePools). An array initializer's items (newarr; dup; index; item; stelem) are its value's, no step.
                if (instruction.OpCode.Name!.StartsWith("stelem", StringComparison.Ordinal) && flow.ArrayItemSet(i) is { } set
                    && Unaliased(set.Array) is StoredValue { Value: ArrayValue { Items.Count: 0 } } madeArray)
                {
                    into.Add(new DataStep(instruction.Offset, LocalKey(madeArray), ArraySet, new[] { set.Index, set.Item }) { Condition = condition });
                    continue;
                }
                if (!instruction.IsCall || instruction.Member is not { } member) continue;
                if (member.Namespace.Contains(".Nodes", StringComparison.Ordinal) && member.ParameterCount > 0)
                    try { shown.AddRange(flow.ArgumentValues(i, member).Select(value => (condition, value))); }
                    catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or ArgumentException) { }
                // A power's own amount set outside a command (Rolling Boulder's SetAmount(base.Amount + base.DynamicVars.Damage.IntValue), decision #574):
                // a step, its value read, which the hook's translation reads or makes unknown.
                if (IsPowerOrRelic && member is { Kind: CodeMemberKind.Method, HasThis: true, Name: "SetAmount", DeclaringType: "PowerModel" }
                    && flow.ReceiverValue(i, member.ParameterCount) is NamedValue { Name: "this" })
                {
                    into.Add(new CommandStep(instruction.Offset, member, Arguments(flow, i, member)) { Condition = condition, Values = flow.ArgumentValues(i, member) });
                    continue;
                }
                // list.ForEach(each => ...) with a lambda the code makes (Call for Backup's ForEach setting every rat's CallForBackupCount): a loop over the list,
                // its body the lambda's steps, a value it captures (a closure's field) as the code stored it before.
                if (member is { Kind: CodeMemberKind.Method, HasThis: true, Name: "ForEach", ParameterCount: 1 } && member.Namespace.StartsWith("System.Collections", StringComparison.Ordinal)
                    && depth < MaxDepth && ForEachLambda(ops, i) is { } eachLambda)
                {
                    var itemParameter = eachLambda.GetParameters() is [var item] ? item.Name ?? "x" : "x";
                    var lambdaSteps = new Reader(_card, _read, _context) { ItemParameter = itemParameter }.Steps(eachLambda, depth + 1);
                    // As the code had it where the ForEach runs (decision #794): a store after it in straight code is made after the lambda ran.
                    var forEachAt = i;
                    ProgramValue? Captured(ProgramValue value) => value is NamedValue { Name: var name } && flow.Captured(name, forEachAt) is { } stored ? stored : null;
                    var body = lambdaSteps.Select(step => step is StoreStep store ? store with { Value = store.Value.Map(Captured) } : step).ToList();
                    into.Add(new LoopStep(instruction.Offset, itemParameter, body) { Condition = condition, Items = flow.ReceiverValue(i, member.ParameterCount) });
                    // The delegate made for it is this loop's body, not a callback left over.
                    if (Equals(callbackFrom, eachLambda)) (callback, callbackFrom) = (null, null);
                    continue;
                }
                // A move the code makes (new MoveState(id, onPerform, intents): Illusion's revive move): the delegate it's given is that move's code, run when its
                // monster makes the move (MoveState.PerformMove), and read where the move is (SimAdapter.MoveOf: its performer's own code), not a callback left over.
                if (instruction.OpCode == OpCodes.Newobj && member is { DeclaringType: "MoveState", Name: ".ctor" })
                {
                    (callback, callbackFrom, callbackCondition) = (null, null, null);
                    continue;
                }
                // A property set on a ForEach's item (r.CallForBackupCount = max): a store, "Item.TwoTailedRat.CallForBackupCount".
                if (ItemParameter != null && member is { Kind: CodeMemberKind.Method, HasThis: true, ParameterCount: 1 } && member.Name.StartsWith("set_", StringComparison.Ordinal)
                    && flow.ReceiverValue(i, arguments: 1) is ParameterValue { Name: var itemName } && itemName == ItemParameter)
                {
                    into.Add(new StoreStep(instruction.Offset, ItemPrefix + member.DeclaringType + "." + member.Name[4..], flow.ArgumentValues(i, member)[0]) { Condition = condition });
                    continue;
                }
                // A change to one of the model's own data's collections whose result isn't used (an Add, a Remove for its out value).
                if (member is { Kind: CodeMemberKind.Method, HasThis: true } && member.Namespace.StartsWith("System.Collections", StringComparison.Ordinal)
                    && (!member.ReturnsValue || i + 1 < ops.Count && ops[i + 1].OpCode == OpCodes.Pop)
                    && (flow.ReceiverValue(i, member.ParameterCount) is StoredValue { Value: var kept } ? kept : flow.ReceiverValue(i, member.ParameterCount)) is QueryValue { Of: { } dataOf, Name: var collection } && IsOwnData(dataOf))
                {
                    into.Add(new DataStep(instruction.Offset, collection, member.Name, flow.ArgumentValues(i, member)) { Condition = condition });
                    continue;
                }
                // A change to a collection one of its own properties holds (decision #494: Unsettling Lamp's this.DoubledPowers.Add(power)), whose result isn't
                // used: the same step, its collection the property's name with OwnPropertyPrefix (its own data's has none).
                if (member is { Kind: CodeMemberKind.Method, HasThis: true } && member.Namespace.StartsWith("System.Collections", StringComparison.Ordinal)
                    && (!member.ReturnsValue || i + 1 < ops.Count && ops[i + 1].OpCode == OpCodes.Pop)
                    && flow.ReceiverValue(i, member.ParameterCount) is QueryValue { Of: NamedValue { Name: "this" }, Name: var ownCollection, IsProperty: true })
                {
                    into.Add(new DataStep(instruction.Offset, OwnPropertyPrefix + ownCollection, member.Name, flow.ArgumentValues(i, member)) { Condition = condition });
                    continue;
                }
                // A change to a set of numbers one of its own fields holds (decision #763: Conductor's Baton's _triggeredCompletions.Clear()), whose result isn't
                // used: the same step, its collection the field's name with OwnPropertyPrefix.
                if (IsNumberSetCall(member) && (!member.ReturnsValue || i + 1 < ops.Count && ops[i + 1].OpCode == OpCodes.Pop)
                    && flow.ReceiverValue(i, member.ParameterCount) is QueryValue { Of: NamedValue { Name: "this" }, Name: var ownSet, IsProperty: false })
                {
                    into.Add(new DataStep(instruction.Offset, OwnPropertyPrefix + ownSet, member.Name, flow.ArgumentValues(i, member)) { Condition = condition });
                    continue;
                }
                // A change to a list the hook is given (ModifyShuffleOrder's cards: Perfect Fit's Remove and Insert), whose result isn't used.
                if (member is { Kind: CodeMemberKind.Method, HasThis: true } && member.Namespace.StartsWith("System.Collections", StringComparison.Ordinal)
                    && (!member.ReturnsValue || i + 1 < ops.Count && ops[i + 1].OpCode == OpCodes.Pop)
                    && flow.ReceiverValue(i, member.ParameterCount) is ParameterValue { Name: var parameter })
                {
                    into.Add(new ParameterListStep(instruction.Offset, parameter, member.Name, flow.ArgumentValues(i, member)) { Condition = condition });
                    continue;
                }
                if (member is { Kind: CodeMemberKind.Method, HasThis: true, ParameterCount: 1 } && member.Name.StartsWith("set_", StringComparison.Ordinal) && OwnState(member) is { } property
                    && flow.ReceiverValue(i, arguments: 1) is NamedValue { Name: "this" })
                {
                    // One of the engine's objects kept for the show (Vantom.ScaleTween, the tween ScaleTo makes to shrink it on screen: decision #566): no state.
                    if (KeepsAShowObject(member)) continue;
                    into.Add(new StoreStep(instruction.Offset, property, flow.ArgumentValues(i, member)[0]) { Condition = condition });
                    continue;
                }
                // A property a card's play sets on what one of its commands gave back (Imitation Learning's imitationLearningPower.PlayerTarget =
                // cardPlay.Target.Player, the power its PowerCmd.Apply gave): a store, "Result.PlayerTarget", with that result, which the translation of
                // that command reads (decision #322).
                if (!IsPowerOrRelic && member is { Kind: CodeMemberKind.Method, HasThis: true, ParameterCount: 1 } && member.Name.StartsWith("set_", StringComparison.Ordinal)
                    && Received(flow.ReceiverValue(i, arguments: 1), reached) is { } result)
                {
                    into.Add(new StoreStep(instruction.Offset, ResultPrefix + member.Name[4..], flow.ArgumentValues(i, member)[0]) { Condition = condition, Of = result });
                    continue;
                }
                // A property set on one of the scene's nodes (NCreature.DeathAnimationTask: Reattach's fade of its segments, decision #431), or a change to a list
                // of them the code makes: what's shown, no step.
                if (member is { Kind: CodeMemberKind.Method, HasThis: true } && (member.Name.StartsWith("set_", StringComparison.Ordinal) && member.Namespace.Contains(".Nodes", StringComparison.Ordinal)
                        || member.Namespace.StartsWith("System.Collections", StringComparison.Ordinal) && member.TypeArguments.Count > 0 && member.TypeArguments.All(IsNodeType)))
                    continue;
                // A property set on an object the hook is given (an arrow, a card: arrow.Status = ...): a store, "Given.arrow.Status",
                // which the hook reader translates or names as a gap.
                if (member is { Kind: CodeMemberKind.Method, HasThis: true, ParameterCount: 1 } && member.Name.StartsWith("set_", StringComparison.Ordinal) && IsPowerOrRelic
                    && flow.ReceiverValue(i, arguments: 1) switch { ParameterValue givenParameter => givenParameter.Name, NamedValue givenNamed => givenNamed.Name, _ => null } is { } given && given != "this")
                {
                    into.Add(new StoreStep(instruction.Offset, GivenPrefix + given + "." + member.Name[4..], flow.ArgumentValues(i, member)[0]) { Condition = condition });
                    continue;
                }
                // A property set on its owner's monster ((CorpseSlug)base.Owner.Monster).IsRavenous = true): a store, "Monster.CorpseSlug.IsRavenous", which the
                // hook reader translates or names as a gap.
                if (member is { Kind: CodeMemberKind.Method, HasThis: true, ParameterCount: 1 } && member.Name.StartsWith("set_", StringComparison.Ordinal) && IsPowerOrRelic
                    && IsOwnersMonster(flow.ReceiverValue(i, arguments: 1)))
                {
                    into.Add(new StoreStep(instruction.Offset, OwnersMonsterPrefix + member.DeclaringType + "." + member.Name[4..], flow.ArgumentValues(i, member)[0]) { Condition = condition });
                    continue;
                }
                // A property set on a monster the hook makes before it joins the fight ((Wriggler)ModelDb.Monster<Wriggler>().ToMutable(), then
                // wriggler.StartStunned = true: Infested's): a store, "Made.Wriggler.StartStunned", which the hook reader reads with the CreatureCmd.Add that
                // adds that monster or names as a gap.
                if (member is { Kind: CodeMemberKind.Method, HasThis: true, ParameterCount: 1 } && member.Name.StartsWith("set_", StringComparison.Ordinal) && IsPowerOrRelic
                    && MadeMonster(flow.ReceiverValue(i, arguments: 1)) is { } madeMonster)
                {
                    into.Add(new StoreStep(instruction.Offset, MadeMonsterPrefix + madeMonster + "." + member.Name[4..], flow.ArgumentValues(i, member)[0]) { Condition = condition });
                    continue;
                }
                // A property a monster's code sets on a power or a monster it makes before applying or adding it ((SandpitPower)ModelDb.Power<SandpitPower>()
                // .ToMutable(), then sandpitPower.Target = target: The Insatiable's Liquify): a store, "Made.SandpitPower.Target", of the made model's set-up,
                // whose PowerCmd.Apply of a power made first is a named gap (MoveStepGaps). A power's code too (Surprise's heistPower.Target, the Heist
                // its death gives the Fat Gremlin it adds: decision #458), which the hook reader reads with that Apply or names as a gap.
                if ((IsMonsterModel || IsPowerOrRelic) && member is { Kind: CodeMemberKind.Method, HasThis: true, ParameterCount: 1 } && member.Name.StartsWith("set_", StringComparison.Ordinal)
                    && MadeModel(flow.ReceiverValue(i, arguments: 1)) is { } madeModel)
                {
                    into.Add(new StoreStep(instruction.Offset, MadeMonsterPrefix + madeModel + "." + member.Name[4..], flow.ArgumentValues(i, member)[0]) { Condition = condition });
                    continue;
                }
                // A property a monster's method sets on its own creature, read where its owner's power calls it (Steam Eruption's TriggerAboutToBlowState:
                // base.Creature.HpDisplay = ...): a store, "Creature.HpDisplay", which the hook reader translates or names as a gap.
                if (ForOwnersPower && member is { Kind: CodeMemberKind.Method, HasThis: true, ParameterCount: 1 } && member.Name.StartsWith("set_", StringComparison.Ordinal)
                    && flow.ReceiverValue(i, arguments: 1) is QueryValue { Name: "Creature", Of: NamedValue { Name: "this" } })
                {
                    into.Add(new StoreStep(instruction.Offset, OwnCreaturePrefix + member.Name[4..], flow.ArgumentValues(i, member)[0]) { Condition = condition });
                    continue;
                }
                // A property a power sets on its owner (Hardened Shell's base.Owner.HpDisplay = HpDisplay.InfiniteWithNumbers): the same store, "Creature.HpDisplay",
                // which the hook reader translates or names as a gap.
                if (IsPowerOrRelic && member is { Kind: CodeMemberKind.Method, HasThis: true, ParameterCount: 1, DeclaringType: "Creature" } && member.Name.StartsWith("set_", StringComparison.Ordinal)
                    && flow.ReceiverValue(i, arguments: 1) is QueryValue { Name: "Owner", Of: NamedValue { Name: "this" } })
                {
                    into.Add(new StoreStep(instruction.Offset, OwnCreaturePrefix + member.Name[4..], flow.ArgumentValues(i, member)[0]) { Condition = condition });
                    continue;
                }
                // A change to a collection the code makes itself (List<Creature> wrigglers = new(): Infested's, its Wrigglers kept to show them once its death's
                // animation ends), whose result isn't used: a step on it, "Local.wrigglers", which the hook reader translates or names as a gap. In a
                // card's or a potion's code only its fills (Add, AddRange: Orobic Acid's three factories' cards, Bottled Song's melodies), which the
                // made cards' count reads (MadeCards.FillsOf, decision #339); a power's or relic's fills of a list it keeps in no named local too (Glass
                // Eye's card rewards, one a round of its loop over its constant array of rarities: decision #369).
                if ((IsPowerOrRelic || member.Name is "Add" or "AddRange") && member is { Kind: CodeMemberKind.Method, HasThis: true } && member.Namespace.StartsWith("System.Collections", StringComparison.Ordinal)
                    && (!member.ReturnsValue || i + 1 < ops.Count && ops[i + 1].OpCode == OpCodes.Pop)
                    && Unaliased(flow.ReceiverValue(i, member.ParameterCount)) is StoredValue { Value: QueryValue { Name: ".ctor" } made } madeList && made.Type.StartsWith("List", StringComparison.Ordinal)
                    && (madeList.Name.Length > 0 || !IsPowerOrRelic || member.Name is "Add" or "AddRange"))
                {
                    into.Add(new DataStep(instruction.Offset, LocalKey(madeList), member.Name, flow.ArgumentValues(i, member)) { Condition = condition });
                    continue;
                }
                // One of the model's own values set (base.DynamicVars["CardsLeft"].BaseValue = 5m, base.DynamicVars.Damage.BaseValue--): a store to
                // its state, "DynamicVars." and the value's property or its key as the code writes it.
                if (member is { Kind: CodeMemberKind.Method, HasThis: true, ParameterCount: 1, Name: "set_BaseValue" } && KeepsOwnVars && OwnVarName(flow.StoreReceiver(i)) is { } ownVar)
                {
                    into.Add(new StoreStep(instruction.Offset, OwnVarPrefix + ownVar, flow.ArgumentValues(i, member)[0]) { Condition = condition });
                    continue;
                }
                // base.AfterAddedToRoom(): the base class's own code of the hook (a non-virtual call to an instance method of a base model
                // class), its steps run here.
                if (instruction.OpCode == OpCodes.Call && member.HasThis && BaseImplementation(member) is { } implementation)
                {
                    if (depth < MaxDepth)
                    {
                        var inner = new Reader(_card, _read, _context).Steps(implementation, depth + 1);
                        into.AddRange(condition == null ? inner : inner.Select(step => step with { Condition = And(condition, step.Condition) }));
                    }
                    continue;
                }
                // Its own Flash() (a power's or a relic's, on itself): where the game shows it acting.
                if (member is { Kind: CodeMemberKind.Method, HasThis: true, Name: "Flash" } && IsPowerOrRelic && flow.ReceiverValue(i, member.ParameterCount) is NamedValue { Name: "this" })
                {
                    into.Add(new FlashCall(instruction.Offset) { Condition = condition });
                    continue;
                }
                // A card's own action a power's or relic's code calls (SetToFreeThisTurn on a card in the hand): a step, with the card it's on.
                // An enchantment's too (decision #725: Slither's base.Card.EnergyCost.SetThisCombat), its hooks read as a power's are.
                // A card's own cost changed in its draw hook (decision #753: Kingly Kick's base.EnergyCost.AddThisCombat(-1)): a step on its own cost.
                if ((IsPowerOrRelic || IsEnchantment
                        || OwnCostActions && !OwnChanges && IsPlayOrUse && member.DeclaringType == nameof(MegaCrit.Sts2.Core.Entities.Cards.CardEnergyCost)
                            && IsOwnPart(flow.ReceiverValue(i, member.ParameterCount)))
                    && IsCardAction(member))
                {
                    into.Add(new CardActionStep(instruction.Offset, member, flow.ReceiverValue(i, member.ParameterCount)) { Condition = condition, Values = flow.ArgumentValues(i, member) });
                    continue;
                }
                // A property set on one of the game's objects that no reading above names (Test Subject's base.CombatState.RunState.ExtraFields.TestSubjectKills++,
                // read where Adaptable's AfterDeath calls TriggerDeadState): an unknown step naming it, never nothing, unless it's reviewed as changing nothing a
                // fight reads (OtherStoresOutsideTheFight: what's shown, the run's records).
                // A card's play and a potion's use too (decision #434): a step naming the store, what it's on and the value, which the translation reads
                // (Hidden Gem's, Transfigure's and Soldier's Stew's BaseReplayCount, Monologue's Strength on the power it applied) or makes unknown.
                // A card's own change, read for where it acts (OwnChanges, decision #524): a property set on itself or a part of it.
                if (OwnChanges && IsPlayOrUse && IsOtherStore(member) && flow.ReceiverValue(i, arguments: 1) is var ownStoredOn
                    && (IsOwnPart(ownStoredOn) || OwnVarName(flow.StoreReceiver(i)) != null))
                {
                    into.Add(new OtherStoreStep(instruction.Offset, member.DeclaringType + "." + member.Name[4..], ownStoredOn, flow.ArgumentValues(i, member)[0]) { Condition = condition });
                    continue;
                }
                if ((IsHookModel || IsPlayOrUse) && IsOtherStore(member) && flow.ReceiverValue(i, arguments: 1) is var storedOn && storedOn is not NamedValue { Name: "this" }
                    && OwnVarName(flow.StoreReceiver(i)) == null && !IsOwnData(storedOn) && !IsMadeHere(storedOn))
                {
                    var storedValue = flow.ArgumentValues(i, member)[0];
                    // An add to the property it reads (x.BaseReplayCount += n, x.BaseReplayCount++ through a local: the code's dup of x leaves the receiver to
                    // the value): the object the value reads, the value with its read unstored. A card's own property so set is its own state, no store on another object.
                    var on = storedOn;
                    // A hook's store its translation reads (decision #903: Sword Sage's replays on each Sovereign Blade) is a step as a play's is.
                    var stepped = IsPlayOrUse || HookStoresRead.Contains(member.DeclaringType + "." + member.Name[4..]);
                    if (stepped && storedValue is ArithmeticValue arithmetic && StepValues.Unstored(arithmetic.Left) is QueryValue { IsProperty: true, Of: { } read } readProperty
                        && readProperty.Name == member.Name[4..])
                    {
                        on = read;
                        storedValue = arithmetic with { Left = readProperty };
                    }
                    if (IsPlayOrUse && on is NamedValue { Name: "this" }) continue;
                    if (!OtherStoresOutsideTheFight.ContainsKey(OtherStoreKey(_card.Name, member)))
                        into.Add(!stepped ? new UnknownStep(instruction.Offset, OtherStoreReason + member.DeclaringType + "." + member.Name[4..]) { Condition = condition }
                            : new OtherStoreStep(instruction.Offset, member.DeclaringType + "." + member.Name[4..], on, storedValue) { Condition = condition });
                    continue;
                }
                if (IsModelAction(member))
                {
                    // On the monster it's called on (base.Owner.Monster.SetMoveImmediate: Illusion's on its owner's), for what reads whose move it sets.
                    into.Add(new CommandStep(instruction.Offset, member, Arguments(flow, i, member))
                        { Condition = condition, Values = flow.ArgumentValues(i, member), On = flow.ReceiverValue(i, member.ParameterCount) });
                    continue;
                }
                if (member.Namespace == "MegaCrit.Sts2.Core.Commands" && member.DeclaringType == "CardSelectCmd")
                {
                    into.Add(new ChoiceStep(instruction.Offset, member) { Condition = condition, Arguments = Arguments(flow, i, member), Values = flow.ArgumentValues(i, member) });
                    continue;
                }
                if (member.Name == "CreateCard" && member.GenericArguments.Count == 1)
                {
                    into.Add(new CreateStep(instruction.Offset, member.GenericArguments[0]) { Condition = condition, Values = flow.ArgumentValues(i, member) });
                    continue;
                }
                if (member.DeclaringType == "DamageCmd" && member.Name == "Attack")
                {
                    into.Add(Attack(flow, i, member) with { Condition = condition });
                    continue;
                }
                // A hook the code tells the listeners itself (DoomPower.DoomKill's Hook.AfterDiedToDoom): what every listener does there runs at this
                // step, so it's a step like a command, never left out.
                if (IsHookTold(member))
                {
                    into.Add(new CommandStep(instruction.Offset, member, Arguments(flow, i, member)) { Condition = condition, Values = flow.ArgumentValues(i, member) });
                    continue;
                }
                // A power's own method a monster's code calls (Decimillipede's base.Creature.GetPower<ReattachPower>().DoReattach(), Gremlin Merc's Steal of each
                // Thievery it has, Thieving Hopper's swipe.Steal(card)): its steps run here, its this the power the call is on, so its base.Owner is that
                // power's owner and a store to its own state is that power's ("Power.ReattachPower.Data.isReviving": OwnPowerPrefix), never the monster's
                // (decision #420). Each step is at the call, as a monster's method a power calls is read (decision #275).
                // One that returns nothing (Magi Knight's dampenPower.AddCaster(base.Creature), Test Subject's GetPower<AdaptablePower>()?.DoRevive()) the same.
                if (IsMonsterModel && (IsPowerAction(member) || IsPowerChange(member)) && PowerMethod(member) is { } powerMethod)
                {
                    if (depth >= MaxDepth) into.Add(new UnknownStep(instruction.Offset, $"{member.Name}: calls nested too deep") { Condition = condition });
                    else
                    {
                        var receiver = flow.ReceiverValue(i, member.ParameterCount);
                        var passed = PassedTo(powerMethod.Called, flow.ArgumentValues(i, member));
                        var inner = new Reader(powerMethod.Owner, _read, _context) { ForMonster = true }.Steps(powerMethod.Body, depth + 1)
                            .Select(step => AsPowers(Bound(step, value => value is NamedValue { Name: "this" } ? receiver : passed(value)), powerMethod.Owner.Name) with { Offset = instruction.Offset });
                        into.AddRange(condition == null ? inner : inner.Select(step => step with { Condition = And(condition, step.Condition) }));
                    }
                    continue;
                }
                // A power's action on itself (PoisonPower.AfterSideTurnStart's Trigger(), Black Hole's DealDamageToAllEnemies) is its own method, read
                // where it's called below; another's (Outbreak's PoisonPower.Trigger on each enemy's poison) is a step named by its power and method.
                // Another power's method that returns nothing, a power's or a relic's code calls (Covered's InterceptPower.AddCoveredCreature on its applier's
                // Intercept) the same: a change to that power's state, never dropped.
                if (IsCommand(member) || IsPowerAction(member) && (member.DeclaringType != _card.Name || OwnMethod(member) == null)
                    || IsPowerOrRelic && IsPowerChange(member) && member.DeclaringType != _card.Name && !IsBaseOfModel(member.DeclaringType))
                {
                    // Another power's own method a power's or a relic's code calls (decision #451): what it's on, and its steps as that power's code runs
                    // them, its parameters what the call passes (CommandStep.Called), which the hook reader reads as changes to that power's state.
                    var otherPowerOf = (ProgramValue?)null;
                    IReadOnlyList<ProgramStep> called = Array.Empty<ProgramStep>();
                    if (IsPowerOrRelic && IsPowerChange(member) && member.DeclaringType != _card.Name && !IsBaseOfModel(member.DeclaringType))
                    {
                        otherPowerOf = flow.ReceiverValue(i, member.ParameterCount);
                        if (depth < MaxDepth && PowerMethod(member) is { } otherPower)
                        {
                            var passed = PassedTo(otherPower.Called, flow.ArgumentValues(i, member));
                            called = new Reader(otherPower.Owner, _read, _context).Steps(otherPower.Body, depth + 1).Select(step => Bound(step, passed)).ToList();
                        }
                    }
                    into.Add(new CommandStep(instruction.Offset, member, Arguments(flow, i, member))
                        { Condition = condition, Values = flow.ArgumentValues(i, member), Inner = callback ?? (IReadOnlyList<ProgramStep>)Array.Empty<ProgramStep>(), On = otherPowerOf, Called = called });
                    callback = null;
                    continue;
                }
                // A method of its owner's monster's own class, called on that monster (((CeremonialBeast)base.Owner.Monster).SetStunned(): Plow's): its
                // steps run here as that monster's, its this the owner's monster, so a store to its own state is that monster's state
                // ("Monster.CeremonialBeast.IsInSecondPhase") and its base.Creature the owner (decision #275). Each step is at the call, where the power's
                // code runs it.
                if (IsPowerOrRelic && OwnersMonsterMethod(member) is { } monsterMethod
                    && (IsOwnersMonster(flow.ReceiverValue(i, member.ParameterCount)) || IsGivenOwnersMonster(flow.ReceiverValue(i, member.ParameterCount), reached)))
                {
                    if (depth >= MaxDepth) into.Add(new UnknownStep(instruction.Offset, $"{member.Name}: calls nested too deep") { Condition = condition });
                    else
                    {
                        var passed = PassedTo(monsterMethod.Called, flow.ArgumentValues(i, member));
                        var inner = new Reader(monsterMethod.Owner, _read, _context) { ForOwnersPower = true }.Steps(monsterMethod.Body, depth + 1)
                            .Select(step => AsOwnersMonsters(Bound(step, value => value is NamedValue { Name: "this" } ? OwnersMonster : passed(value)), monsterMethod.Owner.Name) with { Offset = instruction.Offset });
                        into.AddRange(condition == null ? inner : inner.Select(step => step with { Condition = And(condition, step.Condition) }));
                    }
                    continue;
                }
                // The card's own methods and the local functions its OnPlay declares: their steps run here. A virtual method of a base class the model
                // overrides, called on itself (DominionModel.AfterCreatureAddedToCombat's own AfterEnemiesEnteredCombat, which Kaiser Crab's dominion
                // overrides: decision #695), dispatches to the override, whose steps run here; the base's code never ran there.
                if ((OwnMethod(member) ?? (instruction.OpCode == OpCodes.Callvirt && flow.ReceiverValue(i, member.ParameterCount) is NamedValue { Name: "this" } ? Dispatched(member) : null)) is { } own)
                {
                    // Past the depth the reader follows, a method whose code calls nothing but getters (a question: DoomPower.IsOwnerDoomed in the
                    // filter GetDoomedCreatures gives Where) has no steps to miss.
                    if (depth >= MaxDepth) { if (MayAct(own.Body)) into.Add(new UnknownStep(instruction.Offset, $"{member.Name}: calls nested too deep") { Condition = condition }); }
                    else
                    {
                        // Its parameters are what this call passes (MadScience.ExecuteRider(TinkerTimeRider, ...): its tests of rider are tests
                        // of the card's rider). A generic one's type parameters are what this call names (Self-Help Book's SelectAndEnchant<Sharp>).
                        var passed = PassedTo(own.Called, flow.ArgumentValues(i, member));
                        var inner = new Reader(_card, Instantiated(own.Called, member, _read), _context) { OwnChanges = OwnChanges, OwnCostActions = OwnCostActions }.Steps(own.Body, depth + 1).Select(step => Bound(step, passed));
                        into.AddRange(condition == null ? inner : inner.Select(step => step with { Condition = And(condition, step.Condition) }));
                    }
                    continue;
                }
                // A static helper of the game's models that runs commands (Shiv.CreateInHand: Blade Symphony's Shivs): its steps run here, its
                // parameters what this call passes (Blade Dance's one Shiv, Storm of Steel's as many as it discarded).
                if (depth < MaxDepth && GameHelper(member) is { } helper)
                {
                    var passed = PassedTo(helper.Called, flow.ArgumentValues(i, member));
                    var inner = new Reader(helper.Owner, _read, _context).Steps(helper.Body, depth + 1).Select(step => Bound(step, passed)).ToList();
                    if (Acts(inner)) into.AddRange(condition == null ? inner : inner.Select(step => step with { Condition = And(condition, step.Condition) }));
                    continue;
                }
                // A method a card's play or a potion's use calls on another of the game's objects that changes it (decision #435: Transfigure's
                // item.EnergyCost.AddThisCombat(1), Abundance's SetToFreeThisTurn on the card it made): a step naming it, what it's on and its arguments,
                // which the translation reads or makes unknown. On the card itself or a part of it (Frantic Escape's base.EnergyCost.AddThisCombat(1)), its
                // own state, as its stores are; on a card the code makes itself (Adaptive Strike's clone), a step too: a cost change on it is read. A
                // power's own method (The Bomb's SetDamage on the power its PowerCmd.Apply gave) holds its steps as that power's code runs them.
                if (IsPlayOrUse && instruction.OpCode != OpCodes.Newobj && IsGameChange(member) && flow.ReceiverValue(i, member.ParameterCount) is var calledOn
                    && (OwnChanges || !IsOwnPart(calledOn)))
                {
                    var values = flow.ArgumentValues(i, member);
                    IReadOnlyList<ProgramStep> powerSteps = Array.Empty<ProgramStep>();
                    if (IsPowerChange(member) && depth < MaxDepth && PowerMethod(member) is { } calledPower)
                    {
                        var passed = PassedTo(calledPower.Called, values);
                        powerSteps = new Reader(calledPower.Owner, _read, _context).Steps(calledPower.Body, depth + 1).Select(step => Bound(step, passed)).ToList();
                    }
                    into.Add(new OtherCallStep(instruction.Offset, member, calledOn) { Condition = condition, Values = values, Inner = powerSteps });
                    continue;
                }
                // A change a monster's code makes to one of the game's objects that no reading above names (IsGameChange: Tough Egg's
                // MoveStateMachine.ForceCurrentState, Aeonglass's Wither.FakeUpgrade): a step named by its class and method, never dropped.
                if ((IsMonsterModel || ForMonster) && instruction.OpCode != OpCodes.Newobj && IsGameChange(member))
                {
                    into.Add(new CommandStep(instruction.Offset, member, Arguments(flow, i, member)) { Condition = condition, Values = flow.ArgumentValues(i, member) });
                    continue;
                }
                // A change a power's or a relic's code makes to one of the game's objects that no reading above names (decision #636: main's Lord's
                // Parasol's entry.OnTryPurchaseWrapper, each of the shop's items bought, in the own method whose task it hands TaskHelper.RunSafely,
                // followed above as any own method is; an awaited task with an answer, Task<bool>, is a change as a Task is): an unknown step naming it,
                // never nothing, as a store on another object is (decision #429), unless it's reviewed as changing nothing a fight reads
                // (OtherCallsOutsideTheFight, decision #458) or its code only shows something (ShowsOnlyCall: its own InvokeDisplayAmountChanged,
                // PowerModel.StartPulsing, Creature.SetNodeVisible), as the hook reader's scan of its code passes those.
                if (IsPowerOrRelic && instruction.OpCode != OpCodes.Newobj && IsGameChange(member.ValueType.StartsWith("Task`", StringComparison.Ordinal) ? member with { ValueType = nameof(Task) } : member) && member.DeclaringType != _card.Name
                    && member.Name is not ("InvokeDisplayAmountChanged" or "SetResult" or "Start" or "AwaitUnsafeOnCompleted" or "AwaitOnCompleted" or "SetStateMachine" or "SetException")
                    && !OtherCallsOutsideTheFight.ContainsKey(OtherCallKey(_card.Name, member)) && !ShowsOnlyCall(_card, member, _read)
                    // A call that sets up an object the same code made, before it's handed to the game (decision #642: Wuppy's pet's HP set on the creature
                    // its SummonPet made, before PlayerCmd.AddPet adds it): a change to that object alone, read where the game gets it.
                    && !IsSetUpCall(flow, i, member))
                {
                    into.Add(new UnknownStep(instruction.Offset, OtherCallReason + member.DeclaringType + "." + member.Name) { Condition = condition });
                    continue;
                }
                // A delegate the code keeps and calls (CreatureCmd.Stun's wrapper: await stunMove(c), the move the stun holds; an Action or a Func that
                // gives a task, not a question): what it runs is whatever was put there, which the code read doesn't say. An unknown step naming it,
                // never nothing (decision #435); the simulation reads the stunned move it holds where it's the monster's own (SimAdapter.Performer).
                // The model's own event raised (an event model's StateChanged): its handlers are what subscribed to it, the screen's.
                if (IsDelegateRun(member, ops, i) && flow.ReceiverValue(i, member.ParameterCount) is var delegateHeld && delegateHeld is not LambdaValue
                    && !(delegateHeld is QueryValue { Of: NamedValue { Name: "this" }, Name: var raised } && RaisesOwnEvent(raised)))
                {
                    into.Add(new UnknownStep(instruction.Offset, HeldDelegateReason + delegateHeld) { Condition = condition });
                    continue;
                }
                // A delegate whose code calls commands: the next command it's given to runs it (its Inner steps). One left over, or
                // given to something else (an attack builder's BeforeDamage), runs when something else decides: not followed.
                if (instruction.OpCode == OpCodes.Newobj && i > 0 && ops[i - 1].OpCode == OpCodes.Ldftn && ops[i - 1].Member is { } lambda && Lambda(lambda) is { } lambdaBody
                    && depth < MaxDepth)
                {
                    var inner = new Reader(_card, _read, _context).Steps(lambdaBody, depth + 1);
                    if (Acts(inner))
                    {
                        if (callback != null) into.Add(new UnknownStep(instruction.Offset, "commands in a callback") { Condition = condition });
                        (callback, callbackFrom, callbackCondition) = (inner, lambdaBody, condition);
                    }
                }
            }
            if (callback != null)
                into.Add(new UnknownStep(ops.Count > 0 ? ops[^1].Offset : 0, "commands in a callback")
                {
                    Callback = callback, CallbackCondition = callbackCondition,
                    Shown = shown.Where(given => given.Condition?.ToString() == callbackCondition?.ToString()).Select(given => given.Value).ToList(),
                });
        }

        /// <summary>
        /// A method's parameters as a call passes them (each the value of its argument), for its steps' values and conditions: a parameter, or
        /// its state machine's field named after it.
        /// </summary>
        private static Func<ProgramValue, ProgramValue?> PassedTo(MethodBase called, IReadOnlyList<ProgramValue> values)
        {
            var passed = new Dictionary<string, ProgramValue>();
            var names = ParameterNames(called);
            for (var parameter = 0; parameter < names.Count && parameter < values.Count; parameter++)
                if (names[parameter] is { Length: > 0 } parameterName && values[parameter] is not UnknownValue) passed[parameterName] = values[parameter];
            return value => value switch
            {
                ParameterValue parameterValue when passed.TryGetValue(parameterValue.Name, out var given) => given,
                NamedValue namedValue when passed.TryGetValue(namedValue.Name, out var given) => given,
                _ => null,
            };
        }

        /// <summary>A step with the values in its conditions mapped (a helper's parameters by what its caller passed), its inner steps too.</summary>
        internal static ProgramStep Bound(ProgramStep step, Func<ProgramValue, ProgramValue?> replace)
        {
            var bound = step with { Condition = step.Condition?.Map(replace) };
            return bound switch
            {
                LoopStep loop => loop with { While = loop.While?.Map(replace), Items = loop.Items?.Map(replace), Body = loop.Body.Select(inner => Bound(inner, replace)).ToList() },
                ChoiceStep choice => choice with { Values = choice.Values.Select(value => value.Map(replace)).ToList() },
                CreateStep create => create with { Values = create.Values.Select(value => value.Map(replace)).ToList() },
                StoreStep store => store with { Value = store.Value.Map(replace) },
                OtherStoreStep other => other with { On = other.On.Map(replace), Value = other.Value.Map(replace) },
                CommandStep command => command with
                {
                    Values = command.Values.Select(value => value.Map(replace)).ToList(), Inner = command.Inner.Select(inner => Bound(inner, replace)).ToList(),
                    HitCountValue = command.HitCountValue?.Map(replace), TargetValue = command.TargetValue?.Map(replace),
                    On = command.On?.Map(replace), Called = command.Called.Select(inner => Bound(inner, replace)).ToList(),
                },
                // A change to a collection, its values what the call passes (decision #451: InterceptPower.AddCoveredCreature's Add(c), c the creature
                // Covered passes).
                DataStep data => data with { Values = data.Values.Select(value => value.Map(replace)).ToList() },
                _ => bound,
            };
        }

        /// <summary>
        /// A local that holds another local (the compiler's copy of a list before an await in its Add: Soul Fysh's list = statusCards; list.Add(await
        /// ...)): the local it copies, so a change through the copy is the list's.
        /// </summary>
        private static ProgramValue? Unaliased(ProgramValue? value)
        {
            while (value is StoredValue { Value: StoredValue copied }) value = copied;
            return value;
        }

        private static ProgramCondition? And(ProgramCondition? outer, ProgramCondition? inner) => outer == null ? inner : inner == null ? outer : outer.And(inner);

        /// <summary>A step's condition inside the loop it's in (null when it holds on every way).</summary>
        private static ProgramCondition? Relative(ProgramCondition reached, ProgramCondition? outer) => reached.Without(outer) is { IsAlways: false } relative ? relative : null;

        /// <summary>
        /// The code of a generic method of the model's own, read with the type arguments its call names (SelectAndEnchant&lt;Sharp&gt;) in place of
        /// its type parameters (its T, or the !!0 and !0 a branch's file names them by): its Enchant&lt;T&gt; reads as Enchant&lt;Sharp&gt;. Any other
        /// call's code is read as it is.
        /// </summary>
        private static Func<MethodBase, List<CodeOp>> Instantiated(MethodBase called, CodeMember call, Func<MethodBase, List<CodeOp>> read)
        {
            if (!called.IsGenericMethodDefinition || called.GetGenericArguments() is not { Length: > 0 } parameters || parameters.Length != call.GenericArguments.Count) return read;
            var named = new Dictionary<string, string>();
            for (var i = 0; i < parameters.Length; i++)
            {
                named[parameters[i].Name] = call.GenericArguments[i];
                named["!!" + i] = call.GenericArguments[i];
                // An async method's state machine holds them as its own type's parameters.
                if (called.DeclaringType is not { IsGenericType: true }) named["!" + i] = call.GenericArguments[i];
            }
            string Name(string name) => named.TryGetValue(name, out var argument) ? argument : name;
            return method => read(method).Select(instruction => instruction.Member is { } member && (member.GenericArguments.Any(named.ContainsKey) || member.TypeArguments.Any(named.ContainsKey))
                ? instruction with { Member = member with { GenericArguments = member.GenericArguments.Select(Name).ToArray(), TypeArguments = member.TypeArguments.Select(Name).ToArray() } }
                : instruction).ToList();
        }

        /// <summary>Steps that do something: a command or a choice (a helper or delegate with neither only asks or shows).</summary>
        private static bool Acts(List<ProgramStep> steps) => new ModelProgram("", steps).All().Any(step => step is CommandStep or ChoiceStep or UnknownStep);

        /// <summary>The attack DamageCmd.Attack starts: its builder calls up to Execute.</summary>
        private static CommandStep Attack(Flow flow, int at, CodeMember member)
        {
            var builder = new List<string>();
            string? hitCount = null;
            ProgramValue? hitCountValue = null, targetValue = null;
            for (var j = at + 1; j < flow.Ops.Count; j++)
            {
                if (flow.Ops[j].Member is not { DeclaringType: "AttackCommand" } call || !flow.Ops[j].IsCall) continue;
                if (call.Name == "Execute") break;
                builder.Add(call.Name);
                if (call.Name == "WithHitCount" && call.ParameterCount >= 1)
                {
                    hitCount = flow.Source(j, call, parameter: 0);
                    hitCountValue = flow.ArgumentValues(j, call)[0];
                }
                if (call.Name == "Targeting" && call.ParameterCount >= 1) targetValue = flow.ArgumentValues(j, call)[0];
            }
            return new CommandStep(flow.Ops[at].Offset, member, Arguments(flow, at, member))
                { Builder = builder, HitCount = hitCount, HitCountValue = hitCountValue, TargetValue = targetValue, Values = flow.ArgumentValues(at, member) };
        }

        /// <summary>
        /// The code may do something: it calls a method that isn't a property's getter (a command, a hook, another method that might call one), or
        /// it can't be read. False only for code that reads properties and works with what they give.
        /// </summary>
        private bool MayAct(MethodBase body)
        {
            try
            {
                return _read(body).Any(instruction => instruction.IsCall && instruction.Member is { Kind: CodeMemberKind.Method } called && !called.Name.StartsWith("get_", StringComparison.Ordinal)
                    && !(called.DeclaringType == "Decimal" && called.Name.StartsWith("op_", StringComparison.Ordinal)));
            }
            catch { return true; }
        }

        /// <summary>The card's own method (its type or a base type's private helper) or a local function OnPlay declares.</summary>
        private (MethodBase Called, MethodBase Body)? OwnMethod(CodeMember member)
        {
            if (member.Kind != CodeMemberKind.Method || member.HasThis == false && !member.Name.StartsWith('<')) return null;
            if (member.DeclaringType != _card.Name && !member.DeclaringType.StartsWith("<>c", StringComparison.Ordinal)) return null;
            if (!member.Name.StartsWith('<') && member.Name is "OnPlay" or "get_DynamicVars" or "get_Owner" or "get_CombatState") return null;
            if (member.Name.StartsWith("get_", StringComparison.Ordinal) || member.Name.StartsWith("set_", StringComparison.Ordinal)) return null;
            foreach (var type in OwnTypes())
            {
                if (type.Name != member.DeclaringType) continue;
                var found = Called(type.GetMethods(All), member);
                if (found == null) continue;
                // An async helper's code is its state machine's (nested in its type, or in the card for a local function).
                return (found, BodyOf(found));
            }
            return null;
        }

        /// <summary>
        /// A virtual method of a base class of the model's (a game model class) that the model or a class between overrides, called on the model
        /// itself: the override the call dispatches to, and its code (decision #695). Null where the model doesn't override it (the base's code runs,
        /// as before: not followed here) or for a property.
        /// </summary>
        private (MethodBase Called, MethodBase Body)? Dispatched(CodeMember member)
        {
            if (member.Kind != CodeMemberKind.Method || member.HasThis == false || member.DeclaringType == _card.Name || member.Name.StartsWith('<')
                || member.Name.StartsWith("get_", StringComparison.Ordinal) || member.Name.StartsWith("set_", StringComparison.Ordinal)) return null;
            for (var type = _card.BaseType; type != null && type.Namespace?.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) == true; type = type.BaseType)
            {
                if (type.Name != member.DeclaringType) continue;
                if (Called(type.GetMethods(All).Where(method => method.DeclaringType == type), member) is not { IsVirtual: true, IsFinal: false } declared) return null;
                // The most derived override between the model and that base (by name and parameters, not GetBaseDefinition: a branch's assembly read
                // from its file can't answer that).
                var parameters = declared.GetParameters().Select(parameter => parameter.ParameterType.Name).ToList();
                for (var current = _card; current != null && current != type; current = current.BaseType)
                    if (current.GetMethods(All | BindingFlags.DeclaredOnly).FirstOrDefault(method => method.Name == declared.Name && method.IsVirtual
                            && !method.Attributes.HasFlag(MethodAttributes.NewSlot) && method.GetParameters().Select(parameter => parameter.ParameterType.Name).SequenceEqual(parameters)) is { } dispatched)
                        return (dispatched, BodyOf(dispatched));
                return null;
            }
            return null;
        }

        /// <summary>A static method of another of the game's models (not a command, not a property): the type it's on and its code.</summary>
        private (Type Owner, MethodBase Called, MethodBase Body)? GameHelper(CodeMember member)
        {
            if (member.Kind != CodeMemberKind.Method || member.HasThis || IsCommand(member) || member.Name.StartsWith('<') || member.Name.StartsWith("op_", StringComparison.Ordinal)) return null;
            if (!member.Namespace.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) || member.Name.StartsWith("get_", StringComparison.Ordinal)) return null;
            if (_card.Assembly.GetType(member.Namespace + "." + member.DeclaringType) is not { } owner) return null;
            if (Called(owner.GetMethods(All), member) is not { } found) return null;
            return (owner, found, BodyOf(found));
        }

        /// <summary>The lambda a ForEach call at <paramref name="call"/> is given (the ldftn of its delegate just before the call): its code, or null.</summary>
        private MethodBase? ForEachLambda(IReadOnlyList<CodeOp> ops, int call)
        {
            for (var back = call - 1; back >= 0 && back >= call - 4; back--)
                if (ops[back].OpCode == OpCodes.Ldftn && ops[back].Member is { } lambda) return Lambda(lambda);
            return null;
        }

        private MethodBase? Lambda(CodeMember member)
        {
            foreach (var type in OwnTypes())
            {
                if (type.Name != member.DeclaringType) continue;
                if (type.GetMethods(All).FirstOrDefault(method => method.Name == member.Name) is not { } found) continue;
                return BodyOf(found);
            }
            // A method of its owner's monster's class made into a delegate (Plow's ceremonialBeast.StunnedMove, the stunned move it gives CreatureCmd.Stun):
            // its code, read as a lambda's is.
            return IsPowerOrRelic && OwnersMonsterMethod(member) is { } monsterMethod ? monsterMethod.Body : null;
        }

        /// <summary>
        /// An instance method a monster class of the game's declares, that returns nothing or a task (so no question, whatever its name: Tunneler's
        /// GetStunned) and isn't a property or a show (CeremonialBeast.SetStunned, its StunnedMove): its class and code, for a power whose code calls it
        /// on its owner's monster; else null.
        /// </summary>
        private (Type Owner, MethodBase Called, MethodBase Body)? OwnersMonsterMethod(CodeMember member)
        {
            if (member is not { Kind: CodeMemberKind.Method, HasThis: true, Namespace: "MegaCrit.Sts2.Core.Models.Monsters" } || member.Name.StartsWith('<')
                || member.Name.StartsWith("get_", StringComparison.Ordinal) || member.Name.StartsWith("set_", StringComparison.Ordinal) || ShowsOnly(member.Name)
                || member.ValueType != typeof(void).Name && member.ValueType != nameof(Task)) return null;
            if (_card.Assembly.GetType(member.Namespace + "." + member.DeclaringType) is not { } monster || !IsMonsterClass(monster)) return null;
            if (monster.GetMethods(All).FirstOrDefault(method => method.Name == member.Name && method.GetParameters().Length == member.ParameterCount) is not { } found) return null;
            return (monster, found, BodyOf(found));

            // By name: the game's types may be read apart from the ones the mod runs with.
            static bool IsMonsterClass(Type type)
            {
                for (var baseType = type.BaseType; baseType != null; baseType = baseType.BaseType)
                    if (baseType.Name == nameof(MegaCrit.Sts2.Core.Models.MonsterModel)) return true;
                return false;
            }
        }

        /// <summary>Its owner's monster (base.Owner.Monster): what a method of that monster's class names as this, read for its owner's power.</summary>
        private static readonly ProgramValue OwnersMonster = new QueryValue(nameof(MegaCrit.Sts2.Core.Entities.Creatures.Creature), "Monster",
            new QueryValue(nameof(MegaCrit.Sts2.Core.Models.PowerModel), "Owner", new NamedValue("this"), Array.Empty<ProgramValue>(), nameof(MegaCrit.Sts2.Core.Entities.Creatures.Creature)) { IsProperty = true },
            Array.Empty<ProgramValue>(), nameof(MegaCrit.Sts2.Core.Models.MonsterModel)) { IsProperty = true };

        /// <summary>
        /// A step of a method of the owner's monster's class, as its owner's power runs it: a store to the monster's own state is that monster's state
        /// ("Monster." + its class + "." + the member: OwnersMonsterPrefix), as a property the power sets on it is.
        /// </summary>
        private static ProgramStep AsOwnersMonsters(ProgramStep step, string monsterClass) => step switch
        {
            StoreStep store when !store.Field.StartsWith(OwnDataPrefix, StringComparison.Ordinal) && !store.Field.StartsWith(OwnVarPrefix, StringComparison.Ordinal)
                && !store.Field.StartsWith(GivenPrefix, StringComparison.Ordinal) && !store.Field.StartsWith(OwnersMonsterPrefix, StringComparison.Ordinal) && !store.Field.StartsWith(OwnCreaturePrefix, StringComparison.Ordinal)
                => store with { Field = OwnersMonsterPrefix + monsterClass + "." + store.Field },
            LoopStep loop => loop with { Body = loop.Body.Select(inner => AsOwnersMonsters(inner, monsterClass)).ToList() },
            _ => step,
        };

        /// <summary>
        /// A power's own method (a task, not a question: IsPowerAction) of a power class of the game's, with its code: what a monster's code calls on a power
        /// it has or makes, read as its steps (decision #420); else null.
        /// </summary>
        private (Type Owner, MethodBase Called, MethodBase Body)? PowerMethod(CodeMember member)
        {
            if (_card.Assembly.GetType(member.Namespace + "." + member.DeclaringType) is not { } power || Called(power.GetMethods(All), member) is not { } found) return null;
            return (power, found, BodyOf(found));
        }

        /// <summary>
        /// A step of a power's own method, as a monster's code runs it: a store to the power's own state is that power's ("Power." + its class + "." + the
        /// member: OwnPowerPrefix), never the monster's.
        /// </summary>
        private static ProgramStep AsPowers(ProgramStep step, string powerClass) => step switch
        {
            StoreStep store => store with { Field = OwnPowerPrefix + powerClass + "." + store.Field },
            DataStep data => data with { Data = OwnPowerPrefix + powerClass + "." + data.Data },
            LoopStep loop => loop with { Body = loop.Body.Select(inner => AsPowers(inner, powerClass)).ToList() },
            _ => step,
        };

        /// <summary>The model read, or a class it derives from, declares an event by this name (an event model's StateChanged).</summary>
        private bool RaisesOwnEvent(string name)
        {
            for (var type = _card; type != null; type = type.BaseType)
                if (type.GetEvent(name, All) != null) return true;
            return false;
        }

        /// <summary>A class the model read derives from (by name: the game's types may be read apart from the ones the mod runs with).</summary>
        private bool IsBaseOfModel(string name)
        {
            for (var type = _card.BaseType; type != null; type = type.BaseType)
                if (type.Name == name) return true;
            return false;
        }

        /// <summary>The model read is a monster (its moves and hooks).</summary>
        private bool IsMonsterModel
        {
            get
            {
                for (var type = _card.BaseType; type != null; type = type.BaseType)
                    if (type.Name == nameof(MegaCrit.Sts2.Core.Models.MonsterModel)) return true;
                return false;
            }
        }

        /// <summary>
        /// The code read is a hook's model's (a power, a relic, an enchantment, an orb, an affliction or a monster, or a method one of them calls): a store it
        /// makes on another of the game's objects is a step or an unknown one (decision #429), never nothing. A card's play and a potion's use aren't yet.
        /// </summary>
        private bool IsHookModel
        {
            get
            {
                if (ForMonster || ForOwnersPower) return true;
                for (var type = _card.BaseType; type != null; type = type.BaseType)
                    if (type.Name is "PowerModel" or "RelicModel" or "EnchantmentModel" or "OrbModel" or "AfflictionModel" or nameof(MegaCrit.Sts2.Core.Models.MonsterModel)) return true;
                return false;
            }
        }

        /// <summary>The code read is a card's play or a potion's use (a card's or a potion's class): a store it makes on another object is an OtherStoreStep (decision #434).</summary>
        private bool IsPlayOrUse
        {
            get
            {
                if (ForMonster || ForOwnersPower) return false;
                for (var type = _card.BaseType; type != null; type = type.BaseType)
                    if (type.Name is "CardModel" or "PotionModel") return true;
                return false;
            }
        }

        /// <summary>A class of the scene's nodes, by its simple name (NCreature), in the model's assembly: what's shown.</summary>
        private bool IsNodeType(string name) => ProgramReader.IsNodeType(_card.Assembly, name);

        /// <summary>
        /// A call at <paramref name="at"/> that sets up an object the same code made (decision #642): its receiver is made here (IsMadeHere: a local holding
        /// a new, a factory's, CreateCard's or CreateCreature's result; or a property of the model's own the code set to one earlier: Wuppy's CombatWuppy),
        /// nothing between its making and the call hands it to the game (MadeObjectHandedOver), and the method's code changes only that object
        /// (ChangesOnlyItsReceiver: Creature.SetMaxHpInternal sets its own MaxHp and CurrentHp). What it sets is part of the object as the game gets it,
        /// read where it's handed over (PlayerCmd.AddPet, a pile's add: steps of their own). An object that came from the game (a parameter, a field, a game
        /// query) isn't made here, so a call on it still counts.
        /// </summary>
        private bool IsSetUpCall(Flow flow, int at, CodeMember member)
        {
            var receiver = flow.ReceiverValue(at, member.ParameterCount);
            if (MadeObjectKey(flow, at, receiver) is not var (key, madeAt)) return false;
            return !MadeObjectHandedOver(flow, key, madeAt, at) && ChangesOnlyItsReceiver(member, depth: 0);
        }

        /// <summary>
        /// The object a value names, where the code made it: a local (its name and the offset it was stored at) holding a value made here, or a property of
        /// the model's own whose last store before <paramref name="at"/> was one (its name and that store's offset). Null for anything else.
        /// </summary>
        private static (string Key, int MadeAt)? MadeObjectKey(Flow flow, int at, ProgramValue? value)
        {
            if (value is StoredValue kept) return IsMadeHere(kept.Value) ? ("local " + kept.Name + "@" + kept.Offset, kept.Offset) : null;
            if (value is not QueryValue { IsProperty: true, Of: NamedValue { Name: "this" }, Name: var property }) return null;
            for (var j = at - 1; j >= 0; j--)
            {
                if (flow.Ops[j] is not { IsCall: true, Member: { Kind: CodeMemberKind.Method, HasThis: true, ParameterCount: 1 } setter } || setter.Name != "set_" + property
                    || flow.ReceiverValue(j, arguments: 1) is not NamedValue { Name: "this" }) continue;
                return IsMadeHere(flow.ArgumentValues(j, setter)[0]) ? ("own " + property, flow.Ops[j].Offset) : null;
            }
            return null;
        }

        /// <summary>
        /// The commands that act on the creature they're given without putting it anywhere, reviewed from their code: PowerCmd.Apply lands a power on
        /// it (Creature.ApplyPowerInternal; its listeners are the fight's, the creature isn't among them until it's added). Any other call given the
        /// object hands it over.
        /// </summary>
        private static readonly HashSet<string> ActOnWhatTheyreGiven = new(StringComparer.Ordinal) { "PowerCmd.Apply" };

        /// <summary>
        /// The object made at <paramref name="madeAt"/> is given to the game before the call at <paramref name="at"/>: passed to a call (other than a
        /// getter, a set-up call of the same kind, or one of ActOnWhatTheyreGiven), or stored on another object, between its making and the call; or the
        /// call is in a loop that goes back past it and such a handing comes anywhere after the making (a later round would set it up handed).
        /// </summary>
        private static bool MadeObjectHandedOver(Flow flow, string key, int madeAt, int at)
        {
            var callOffset = flow.Ops[at].Offset;
            var loopsBack = flow.Ops.Skip(at + 1).Any(instruction => instruction.IsBranch && instruction.Targets.Any(target => target <= callOffset && target > madeAt));
            for (var j = 0; j < flow.Ops.Count; j++)
            {
                var instruction = flow.Ops[j];
                if (instruction.Offset <= madeAt || j == at || (!loopsBack && j > at)) continue;
                if (!instruction.IsCall || instruction.Member is not { Kind: CodeMemberKind.Method } called || called.Name.StartsWith("get_", StringComparison.Ordinal)) continue;
                if (instruction.OpCode == System.Reflection.Emit.OpCodes.Newobj) continue;
                // Its own property set to it again (the store that made it its own's) hands nothing over.
                if (called.HasThis && called.Name.StartsWith("set_", StringComparison.Ordinal) && flow.ReceiverValue(j, arguments: 1) is NamedValue { Name: "this" }) continue;
                if (called.ParameterCount == 0) continue;
                if (ActOnWhatTheyreGiven.Contains(called.DeclaringType + "." + called.Name)) continue;
                if (flow.ArgumentValues(j, called).Any(argument => MadeObjectKey(flow, j, argument) is var (passed, _) && passed == key)) return true;
            }
            return false;
        }

        /// <summary>
        /// A method of the game's whose code changes only the object it's called on, read from its code: it stores only fields of its own class (or a base),
        /// no static, and calls only getters, its own class's methods that do the same (its private setters: Creature.set_CurrentHp), the runtime's
        /// (Math.Min, an exception, its own event's Invoke, whose handlers are what subscribed to an object nobody else has yet). Unread: false.
        /// </summary>
        private bool ChangesOnlyItsReceiver(CodeMember member, int depth)
        {
            if (depth > 3 || !member.HasThis) return false;
            // The game's class, in the model's assembly (or its base class's, for a model of another assembly's).
            Type? type = null;
            for (var model = _card; model != null && type == null; model = model.BaseType) type = model.Assembly.GetType(member.Namespace + "." + member.DeclaringType);
            if (type == null) return false;
            const BindingFlags declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var method = type.GetMethods(declared).FirstOrDefault(candidate => candidate.Name == member.Name && candidate.GetParameters().Length == member.ParameterCount && !candidate.IsAbstract);
            if (method == null || method.IsVirtual && !method.IsFinal && !type.IsSealed) return false;
            Flow flow;
            try { flow = Flow.Of(_read(BodyOf(method)), method, _context, lambdaOf: null, helperOf: null, varKeyOf: null); }
            catch { return false; }
            bool Own(string declaring)
            {
                for (var owner = type; owner != null; owner = owner.BaseType) if (owner.Name == declaring) return true;
                return false;
            }
            bool OnItself(int at, int arguments) => flow.ReceiverValue(at, arguments) is NamedValue { Name: "this" };
            for (var at = 0; at < flow.Ops.Count; at++)
            {
                var instruction = flow.Ops[at];
                if (instruction.OpCode == System.Reflection.Emit.OpCodes.Stsfld) return false;
                if (instruction.OpCode == System.Reflection.Emit.OpCodes.Stfld && (instruction.Member is not { } field || !Own(field.DeclaringType) || !OnItself(at, arguments: 1))) return false;
                if (!instruction.IsCall || instruction.Member is not { } called) continue;
                if (called.Name.StartsWith("get_", StringComparison.Ordinal)) continue;
                // The runtime's: a static one (Math.Min), a constructor (an exception), or one on a field of its own (its event's Invoke).
                if (called.Namespace.StartsWith("System", StringComparison.Ordinal)
                    && (!called.HasThis || instruction.OpCode == System.Reflection.Emit.OpCodes.Newobj || flow.ReceiverValue(at, called.ParameterCount) is QueryValue { Of: NamedValue { Name: "this" } })) continue;
                if (Own(called.DeclaringType) && called.HasThis && OnItself(at, called.ParameterCount) && ChangesOnlyItsReceiver(called, depth + 1)) continue;
                return false;
            }
            return true;
        }

        /// <summary>The model read is a power or a relic (its own values are state its hooks keep; a card's are its play's numbers, read apart).</summary>
        private bool IsPowerOrRelic
        {
            get
            {
                for (var type = _card.BaseType; type != null; type = type.BaseType)
                    if (type.Name is "PowerModel" or "RelicModel") return true;
                return false;
            }
        }

        /// <summary>The model read is an enchantment (its hooks read as a power's are: decision #217).</summary>
        private bool IsEnchantment
        {
            get
            {
                for (var type = _card.BaseType; type != null; type = type.BaseType)
                    if (type.Name == "EnchantmentModel") return true;
                return false;
            }
        }

        /// <summary>
        /// The model read keeps its own values as state its code sets (a power, a relic; an enchantment, whose RecalculateValues sets them from its
        /// Amount: Adroit's Block): a store to one is a step.
        /// </summary>
        private bool KeepsOwnVars
        {
            get
            {
                for (var type = _card.BaseType; type != null; type = type.BaseType)
                    if (type.Name is "PowerModel" or "RelicModel" or "EnchantmentModel") return true;
                return false;
            }
        }

        /// <summary>
        /// The name of the model's own state a store sets (a field, or a property by its setter, of its class or of a base class of the
        /// game's: an auto-property's backing field by the property's name); null for anything else (a state machine's locals, another
        /// object's).
        /// </summary>

        /// <summary>
        /// A property of the model's own whose type is one of the engine's (Godot's: a node, a tween), set by <paramref name="setter"/>: what's shown,
        /// never a number a fight reads (Vantom.ScaleTween, decision #566).
        /// </summary>
        private bool KeepsAShowObject(CodeMember setter)
        {
            for (var type = _card; type != null; type = type.BaseType)
                if (type.Name == setter.DeclaringType)
                    return ProgramReader.KeepsAShowObject(type, setter.Name[4..]);
            return false;
        }

        private string? OwnState(CodeMember member)
        {
            if (member.Name.StartsWith("<>", StringComparison.Ordinal)) return null;
            for (var type = _card; type != null && type.Namespace?.StartsWith("MegaCrit", StringComparison.Ordinal) == true; type = type.BaseType)
            {
                if (type.Name != member.DeclaringType) continue;
                var name = member.Name.StartsWith("set_", StringComparison.Ordinal) ? member.Name[4..] : member.Name;
                return name.StartsWith('<') && name.IndexOf('>') is var close and > 1 ? name[1..close] : name;
            }
            return null;
        }

        /// <summary>
        /// The code of a base model class's own virtual method the model calls past its override (base.AfterAddedToRoom(): MonsterModel's,
        /// which does nothing): a virtual method of a base class of the game's, other than the model's own class, called without dispatch.
        /// </summary>
        private MethodBase? BaseImplementation(CodeMember member)
        {
            if (member.Name.StartsWith('<') || member.Name.StartsWith("get_", StringComparison.Ordinal) || member.DeclaringType == _card.Name) return null;
            for (var type = _card.BaseType; type != null && type.Namespace?.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) == true; type = type.BaseType)
            {
                if (type.Name != member.DeclaringType) continue;
                return type.GetMethods(All).FirstOrDefault(method => method.Name == member.Name && method.GetParameters().Length == member.ParameterCount) is { IsAbstract: false, IsVirtual: true } found
                    ? BodyOf(found) : null;
            }
            return null;
        }

        /// <summary>A type nested in the model's class that isn't the compiler's (its Data class).</summary>
        private bool IsOwnDataType(string name) => !name.StartsWith('<') && CardCode.NestedTypes(_card).Any(nested => nested.Name == name);

        private IEnumerable<Type> OwnTypes()
        {
            yield return _card;
            foreach (var nested in CardCode.NestedTypes(_card)) yield return nested;
        }

        /// <summary>Where each argument of the call at <paramref name="at"/> comes from, described.</summary>
        private static IReadOnlyList<string> Arguments(Flow flow, int at, CodeMember member)
        {
            var arguments = new string[member.ParameterCount];
            for (var parameter = 0; parameter < member.ParameterCount; parameter++)
                arguments[parameter] = flow.Source(at, member, parameter);
            return arguments;
        }
    }

    /// <summary>
    /// A method's instructions with the async machinery taken out: the state dispatch, each await's suspend and resume, the leaves
    /// and the finally blocks' state checks. What's left is the card's own flow: its calls, its ifs and its loops.
    /// </summary>
    private sealed class Flow
    {
        public readonly List<CodeOp> Ops;
        private readonly Dictionary<int, int> _indexOf = new();
        private readonly bool[] _noise;
        private readonly Dictionary<int, int> _loopEnds = new();
        /// <summary>Each await's jump past its suspend (index of the jump, index it resumes at).</summary>
        private readonly Dictionary<int, int> _awaitJumps = new();
        /// <summary>The state dispatch's jumps (where to resume): not the card's flow.</summary>
        private readonly HashSet<int> _dispatch = new();
        /// <summary>The condition each instruction is reached on (null: never reached).</summary>
        private ProgramCondition?[] _reached = Array.Empty<ProgramCondition?>();
        private readonly Dictionary<int, ProgramCondition?> _loopEntries = new();
        /// <summary>
        /// The counter loop whose round's term is being read (LoopSum): its counter's slot, read before the round's own increment as the round's counter
        /// (LoopSumValue.Round); null outside such a read.
        /// </summary>
        private (int Start, int Increment, int Slot)? _round;
        /// <summary>The method read (names its literals' places and its parameters).</summary>
        private readonly System.Reflection.MethodBase? _method;
        private readonly string _site;
        private readonly Func<CodeMember, LambdaValue?>? _lambdaOf;
        private readonly Func<CodeMember, IReadOnlyList<ProgramValue>, ProgramValue?>? _helperOf;
        /// <summary>The key a property of DynamicVarSet looks its value up by (ProgramReader.DynamicVarKey); its own name when there is none.</summary>
        private readonly Func<string, string>? _varKeyOf;

        /// <summary>What the reading it's part of cut short (decision #779): the reader's, counted here as a read is cut.</summary>
        private readonly ReadingContext _context;

        /// <summary>The method read, as a cut names it: its class with the classes it's nested in (a lambda's closure in its model: "FiendFire.&lt;&gt;c__DisplayClass8_0.&lt;OnPlay&gt;b__0").</summary>
        private readonly string _cutSite;

        private static string NestedName(Type? type) => type == null ? "" : type.DeclaringType == null ? type.Name : NestedName(type.DeclaringType) + "." + type.Name;

        private Flow(List<CodeOp> ops, System.Reflection.MethodBase? method, ReadingContext context, Func<CodeMember, LambdaValue?>? lambdaOf,
            Func<CodeMember, IReadOnlyList<ProgramValue>, ProgramValue?>? helperOf, Func<string, string>? varKeyOf)
        {
            Ops = ops;
            _context = context;
            for (var i = 0; i < ops.Count; i++) _indexOf[ops[i].Offset] = i;
            _noise = new bool[ops.Count];
            _method = method;
            _site = method == null ? "" : method.DeclaringType?.Name + "." + method.Name;
            _cutSite = method == null ? "" : NestedName(method.DeclaringType) + "." + method.Name;
            _lambdaOf = lambdaOf;
            _helperOf = helperOf;
            _varKeyOf = varKeyOf;
        }

        public int IndexOf(int offset) => _indexOf.TryGetValue(offset, out var index) ? index : Ops.Count;
        public bool IsNoise(int index) => _noise[index];
        public int? LoopEndAt(int index) => _loopEnds.TryGetValue(index, out var end) ? end : null;
        public ProgramCondition? ReachedAt(int index) => index < _reached.Length ? _reached[index] : null;
        public ProgramCondition? LoopEntry(int start) => _loopEntries.TryGetValue(start, out var entry) ? entry : null;

        public static Flow Of(List<CodeOp> ops, System.Reflection.MethodBase? method, ReadingContext context, Func<CodeMember, LambdaValue?>? lambdaOf = null,
            Func<CodeMember, IReadOnlyList<ProgramValue>, ProgramValue?>? helperOf = null, Func<string, string>? varKeyOf = null)
        {
            var flow = new Flow(ops, method, context, lambdaOf, helperOf, varKeyOf);
            flow.MarkMachinery();
            flow.FindLoops();
            flow.FindStackDepths();
            flow.FindConditions();
            return flow;
        }

        /// <summary>How many values are on the stack before each instruction (null: not known, or not reached by straight flow).</summary>
        private int?[] _stackDepth = Array.Empty<int?>();

        /// <summary>The jumps landing on each instruction (their indexes).</summary>
        private readonly Dictionary<int, List<int>> _jumpsTo = new();

        /// <summary>
        /// The stack's depth before each instruction, followed from the start along every jump and fall-through: a place two ways meet with a
        /// value on the stack (bool flag = a &amp;&amp; b: the jump past b leaves false) is a merge (ReadBack reads each way's value).
        /// </summary>
        private void FindStackDepths()
        {
            _stackDepth = new int?[Ops.Count];
            for (var i = 0; i < Ops.Count; i++)
                foreach (var target in Ops[i].Targets)
                {
                    var to = IndexOf(target);
                    if (!_jumpsTo.TryGetValue(to, out var from)) _jumpsTo[to] = from = new List<int>();
                    from.Add(i);
                }
            if (Ops.Count == 0) return;
            _stackDepth[0] = 0;
            var work = new Stack<int>();
            work.Push(0);
            while (work.Count > 0)
            {
                var index = work.Pop();
                var instruction = Ops[index];
                if (_stackDepth[index] is not { } depth || CodeDecoder.StackEffect(instruction) is not var (pop, push)) continue;
                var after = depth - pop + push;
                if (after < 0) continue;
                void Flow(int to, int value)
                {
                    if (to >= Ops.Count || _stackDepth[to] != null) return;
                    _stackDepth[to] = value;
                    work.Push(to);
                }
                // A leave empties the stack; ret, throw and the like end the way.
                if (instruction.OpCode == OpCodes.Leave || instruction.OpCode == OpCodes.Leave_S)
                {
                    Flow(IndexOf(instruction.Targets[0]), 0);
                    continue;
                }
                if (instruction.OpCode.FlowControl is FlowControl.Return or FlowControl.Throw) continue;
                foreach (var target in instruction.Targets) Flow(IndexOf(target), after);
                if (instruction.OpCode.FlowControl != FlowControl.Branch) Flow(index + 1, after);
            }
        }

        /// <summary>
        /// The value on the stack where two or more ways meet with one (<paramref name="at"/>: the instruction they meet at), as a true-or-false:
        /// each way's condition and the value it leaves (bool flag = a &amp;&amp; b: a and b). Null when it isn't such a place; Unknown when a way
        /// leaves something that isn't a true-or-false, or comes from later in the code.
        /// </summary>
        private (ProgramValue Value, int Start)? Merged(int at, int depth)
        {
            if (at >= Ops.Count || !_jumpsTo.TryGetValue(at, out var jumps) || _stackDepth.ElementAtOrDefault(at) is not > 0) return null;
            var ways = new List<(int Source, bool Jump)>();
            // Reached only by tests of a copy (x?.y: dup; brtrue to here, the way on ends before it): the value copied.
            if (jumps.All(jump => Ops[jump].OpCode.FlowControl == FlowControl.Cond_Branch && jump > 0 && Ops[jump - 1].OpCode == OpCodes.Dup)
                && at > 0 && Ops[at - 1].OpCode.FlowControl is FlowControl.Branch or FlowControl.Return or FlowControl.Throw)
                return ReadBack(jumps[0] - 1, depth + 1);
            // A conditional jump carrying the value it tested a copy of (x ?? y: dup; brtrue) is a way with that value, on the test that made it
            // jump. A cached lambda (ldsfld <>9__x; dup; brtrue) or method group (ldsfld <>O.<0>__M) is the same delegate either way: read as before,
            // and so is any other.
            var carried = jumps.Where(jump => Ops[jump].OpCode.FlowControl != FlowControl.Branch).ToList();
            if (carried.Any(jump => jump < 2 || Ops[jump - 1].OpCode != OpCodes.Dup
                                    || Ops[jump - 2].OpCode == OpCodes.Ldsfld && Ops[jump - 2].Member is { } cached
                                    && (cached.Name.StartsWith("<>9__", StringComparison.Ordinal) || cached.DeclaringType == "<>O")))
                return null;
            foreach (var jump in jumps)
            {
                if (jump > at) return (new UnknownValue("merge"), -1);
                ways.Add((jump, Jump: true));
            }
            if (at > 0 && Ops[at - 1].OpCode.FlowControl is not (FlowControl.Branch or FlowControl.Cond_Branch or FlowControl.Return or FlowControl.Throw))
                ways.Add((at - 1, Jump: false));
            var merged = ProgramCondition.Never;
            var each = new List<(ProgramCondition When, ProgramValue Value)>();
            var start = at;
            var truths = true;
            foreach (var (source, jump) in ways)
            {
                if (source >= _reached.Length || _reached[source] is not { IsNever: false } reached) continue;
                // A conditional jump's value is the copy it tested, on the test that made it jump (x ?? y: x, when it isn't null).
                var conditional = jump && Ops[source].OpCode.FlowControl == FlowControl.Cond_Branch;
                if (conditional) reached = reached.And(Taken(source));
                // A jump's value is the one before it; a fall-through's is the instruction's own.
                var value = conditional ? ReadBack(source - 1, depth + 1) : jump ? ReadBack(source, depth + 1) : ReadBack(at, depth + 1, merge: false);
                if (value.Start < 0) return (new UnknownValue("merge"), -1);
                start = Math.Min(start, value.Start);
                each.Add((reached, value.Value));
                if (AsCondition(value.Value, $"{_site}:{Ops[source].Offset:X4}:value") is { } holds) merged = merged.Or(reached.And(holds));
                else truths = false;
            }
            // The expression starts where its first test's operand does (a && b: a's code, before the jump past b; c ? x : y: c's, the test just before
            // x that jumps to y).
            for (var changed = true; changed;)
            {
                changed = false;
                for (var i = Math.Max(0, start - 1); i < at; i++)
                {
                    if (Ops[i].OpCode.FlowControl != FlowControl.Cond_Branch || CodeDecoder.StackEffect(Ops[i]) is not var (pops, _)) continue;
                    if (i < start && !JumpsInto(i, start, at)) continue;
                    var cursor = i;
                    for (var operand = 0; operand < pops && cursor >= 0; operand++) cursor = ReadBack(cursor, depth + 1).Start;
                    if (cursor < 0 || cursor >= start) continue;
                    start = cursor;
                    changed = true;
                }
            }
            return (truths ? new ConditionValue(merged) : new WaysValue(each), start);
        }

        /// <summary>The jump at <paramref name="jump"/> lands after <paramref name="from"/> and no later than <paramref name="to"/>.</summary>
        private bool JumpsInto(int jump, int from, int to)
        {
            foreach (var (target, sources) in _jumpsTo)
                if (target > from && target <= to && sources.Contains(jump)) return true;
            return false;
        }

        /// <summary>A true-or-false value as a condition (a constant, a comparison, a test the code made, a bool property); null otherwise.</summary>
        private static ProgramCondition? AsCondition(ProgramValue value, string at) => value switch
        {
            ConstantValue { Value: 0 } => ProgramCondition.Never,
            ConstantValue { Value: 1 } => ProgramCondition.Always,
            ConditionValue flag => flag.Condition,
            StoredValue { Value: ConditionValue stored } => stored.Condition,
            CompareValue or QueryValue { ValueType: "Boolean" } or StoredValue { Value: CompareValue or QueryValue { ValueType: "Boolean" } }
                => ProgramCondition.Of(new ConditionLiteral(at, value, Holds: true)),
            _ => null,
        };

        /// <summary>
        /// The condition each instruction runs on: every way to it from the start, each the tests it passes (a branch taken or not),
        /// with the machinery's jumps followed as they always go (an await resumes past its suspend; the dispatch starts at the top).
        /// A loop's body runs on the loop's own condition (its round's test is the loop's While); a way out of a loop goes on with the
        /// condition the loop had; a return (a leave to the end) ends its way.
        /// </summary>
        private void FindConditions()
        {
            var count = Ops.Count;
            var incoming = new ProgramCondition?[count + 1];
            _reached = new ProgramCondition?[count];
            incoming[0] = ProgramCondition.Always;
            var loops = _loopEnds.OrderBy(loop => loop.Key).Select(loop => (Start: loop.Key, End: loop.Value)).ToList();
            for (var i = 0; i < count; i++)
            {
                if (_loopEnds.TryGetValue(i, out var loopEnd))
                {
                    // Entered at its top, or by the jump to its test (a for or while): from before it, so all known by now.
                    var entry = incoming[i];
                    for (var inside = i + 1; inside <= loopEnd; inside++)
                        if (incoming[inside] is { } from) entry = entry == null ? from : entry.Or(from);
                    _loopEntries[i] = entry;
                    incoming[i] = entry;
                }
                var here = incoming[i];
                _reached[i] = here;
                if (here == null || here.IsNever) continue;
                var instruction = Ops[i];
                var at = i;
                void Edge(int target, ProgramCondition condition)
                {
                    if (target <= at) return; // a loop's round: its condition is the loop's
                    foreach (var (start, end) in loops)
                        if (start <= at && at <= end && target > end && _loopEntries.GetValueOrDefault(start) is { } loopEntry)
                        {
                            condition = loopEntry;
                            break;
                        }
                    incoming[target] = incoming[target] is { } already ? already.Or(condition) : condition;
                }
                if (_awaitJumps.TryGetValue(i, out var resume)) { Edge(resume, here); continue; }
                if (_dispatch.Contains(i)) { Edge(i + 1, here); continue; }
                if (instruction.OpCode == OpCodes.Leave || instruction.OpCode == OpCodes.Leave_S)
                {
                    var target = IndexOf(instruction.Targets[0]);
                    if (!Returns(target)) Edge(target, here);
                    continue;
                }
                if (instruction.OpCode == OpCodes.Ret || instruction.OpCode == OpCodes.Throw || instruction.OpCode == OpCodes.Rethrow
                    || instruction.OpCode == OpCodes.Endfinally || instruction.OpCode == OpCodes.Endfilter) continue;
                if (instruction.OpCode == OpCodes.Switch)
                {
                    // A switch on a value: each case runs when the value is its number, the rest when it's none of them.
                    var tested = ValueBefore(i);
                    var none = here;
                    for (var number = 0; number < instruction.Targets.Count; number++)
                    {
                        var literal = new ConditionLiteral($"{_site}:{instruction.Offset:X4}:{number}", new CompareValue(Comparison.Equal, tested, new ConstantValue(number)), Holds: true);
                        Edge(IndexOf(instruction.Targets[number]), here.And(literal));
                        none = none.And(literal.Negate());
                    }
                    Edge(i + 1, none);
                    continue;
                }
                if (instruction.OpCode.FlowControl == FlowControl.Branch) { Edge(IndexOf(instruction.Targets[0]), here); continue; }
                if (instruction.OpCode.FlowControl == FlowControl.Cond_Branch)
                {
                    var taken = Taken(i);
                    Edge(IndexOf(instruction.Targets[0]), here.And(taken));
                    Edge(i + 1, here.And(taken.Negate()));
                    continue;
                }
                Edge(i + 1, here);
            }
        }

        /// <summary>A jump to <paramref name="index"/> ends the method: it reaches the return (or the builder's SetResult) with no call or jump on the way.</summary>
        private bool Returns(int index)
        {
            for (var i = index; i < Ops.Count && i < index + 12; i++)
            {
                var instruction = Ops[i];
                if (instruction.OpCode == OpCodes.Ret || instruction.Member is { Name: "SetResult" }) return true;
                if (instruction.IsCall || instruction.IsBranch) return false;
            }
            return index >= Ops.Count;
        }

        /// <summary>What the conditional jump at <paramref name="branch"/> tests, the way that makes it jump.</summary>
        private ConditionLiteral Taken(int branch)
        {
            var instruction = Ops[branch];
            var at = $"{_site}:{instruction.Offset:X4}";
            var unsigned = instruction.OpCode.Name!.Contains(".un", StringComparison.Ordinal);
            var name = instruction.OpCode.Name!.Replace(".s", "", StringComparison.Ordinal).Replace(".un", "", StringComparison.Ordinal);
            if (name is "brtrue" or "brfalse") return new ConditionLiteral(at, ValueBefore(branch), Holds: name == "brtrue");
            var right = ReadBack(branch, depth: 0);
            var left = right.Start >= 0 ? ReadBack(right.Start, depth: 0).Value : new UnknownValue("operand");
            var comparison = name switch
            {
                "beq" => Comparison.Equal,
                "bne" => Comparison.NotEqual,
                "blt" => Comparison.Less,
                "ble" => Comparison.LessOrEqual,
                "bgt" => Comparison.Greater,
                _ => Comparison.GreaterOrEqual,
            };
            return new ConditionLiteral(at, new CompareValue(comparison, left, right.Value) { Unsigned = unsigned && name != "bne" }, Holds: true);
        }

        /// <summary>When a loop goes round again (its jump back's test, and the tests on the way to it inside the loop); null when it can't be read.</summary>
        public ProgramCondition? While(int start, int end)
        {
            if (Ops[end].OpCode.FlowControl != FlowControl.Cond_Branch || ReachedAt(end) is not { } path) return null;
            var round = path.And(Taken(end)).Without(LoopEntry(start));
            return round.IsAlways ? null : round;
        }

        /// <summary>
        /// The counter of a loop whose jump back compares one (for (i = 0; i &lt; n; i++): decision #539): the local or field the test's left side loads,
        /// the value stored in it as the loop is entered, and what each round adds to it. Null where the jump back isn't a comparison (a foreach's MoveNext)
        /// or its left side loads no local or field. A part of any other shape is unknown: more than one store inside the loop, one not of a constant added
        /// to the counter itself, one in a loop inside it or not made on every round, or no store before the loop.
        /// </summary>
        public LoopCounter? Counter(int start, int end)
        {
            var test = Ops[end];
            var name = test.OpCode.Name!;
            if (test.OpCode.FlowControl != FlowControl.Cond_Branch || name.StartsWith("brtrue", StringComparison.Ordinal) || name.StartsWith("brfalse", StringComparison.Ordinal)
                || name.StartsWith("switch", StringComparison.Ordinal))
                return null;
            if (CodeDecoder.Producer(Ops, end, depth: 1, stop: at => _noise[at]) is not { } load) return null;
            var counter = Ops[load];
            var loadName = counter.OpCode.Name!;
            Func<int, bool> isStore;
            if (counter.OpCode == OpCodes.Ldfld && counter.Member is { Kind: CodeMemberKind.Field } field)
                isStore = index => Ops[index].OpCode == OpCodes.Stfld && Ops[index].Member?.Name == field.Name;
            else if (loadName.StartsWith("ldloc", StringComparison.Ordinal) && !loadName.StartsWith("ldloca", StringComparison.Ordinal))
                isStore = index => Ops[index].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal) && Ops[index].Slot == counter.Slot;
            else
                return null;
            var inside = new List<int>();
            for (var i = start; i <= end; i++)
                if (isStore(i)) inside.Add(i);
            ProgramValue step = inside is [var only] && Added(only, start, end) is { } added ? new ConstantValue(added) : new UnknownValue("what a loop's counter goes up by");
            ProgramValue first = LastStored(isStore, start - 1, depth: 0) switch
            {
                StoredValue stored => stored.Value,
                { } value => value,
                null => new UnknownValue("what a loop's counter starts at"),
            };
            return new LoopCounter(first, step);
        }

        /// <summary>
        /// The constant the store at <paramref name="store"/> adds to what it stores to (i = i + 1, through a temporary local as an async method keeps it:
        /// ldfld i; stloc t; ldarg.0; ldloc t; ldc 1; add; stfld i), made on every round of the loop [<paramref name="start"/>, <paramref name="end"/>] and
        /// in no loop inside it; null for any other store.
        /// </summary>
        private long? Added(int store, int start, int end)
        {
            if (store < 3 || Ops[store - 1].OpCode != OpCodes.Add || Ops[store - 2].Integer is not { } constant || !Ops[store - 2].OpCode.Name!.StartsWith("ldc", StringComparison.Ordinal))
                return null;
            if (_loopEnds.Any(inner => start < inner.Key && inner.Key <= store && store <= inner.Value)) return null;
            if (store >= _reached.Length || _reached[store] is not { } reached || LoopEntry(start) is not { } entry || !reached.Without(entry).IsAlways) return null;
            if (CodeDecoder.Producer(Ops, store - 1, depth: 1, stop: at => _noise[at]) is not { } read) return null;
            // A temporary the compiler keeps the counter in for the add (stloc t just before; ldloc t): what was stored in it.
            if (Ops[read].OpCode.Name!.StartsWith("ldloc", StringComparison.Ordinal) && !ReadsWhatIsStored(read, store))
            {
                var kept = Enumerable.Range(start, read - start).LastOrDefault(index => Ops[index].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal) && Ops[index].Slot == Ops[read].Slot, -1);
                if (kept < 0 || Enumerable.Range(kept, read - kept).Any(index => Ops[index].IsBranch || _jumpsTo.ContainsKey(index + 1))
                    || CodeDecoder.Producer(Ops, kept, depth: 0, stop: at => _noise[at]) is not { } held)
                    return null;
                read = held;
            }
            return ReadsWhatIsStored(read, store) ? constant : null;
        }

        /// <summary>
        /// What a lambda (a method returning a value) returns, as a condition: each way to a return, with the value it returns (a constant
        /// true or false, or a test of its own).
        /// </summary>
        public ProgramCondition Returned()
        {
            var returned = ProgramCondition.Never;
            foreach (var (at, reached, value) in ReturnWays())
            {
                returned = value switch
                {
                    ConstantValue { Value: 0 } => returned,
                    ConstantValue => returned.Or(reached),
                    _ => returned.Or(reached.And(new ConditionLiteral($"{_site}:{Ops[at].Offset:X4}", value, Holds: true))),
                };
            }
            return returned;
        }

        /// <summary>
        /// Each way the method returns, in the code's order: a ret, and a leave to one (a return from inside a foreach or a try: leave to ldc; ret, or to
        /// ldloc n; ret after stloc n), with the condition it's reached on and the value it returns. A way out of a foreach the loop's end falls through
        /// to (every item gone round) also holds only when no item took one of the loop's own returns (LoopFinished).
        /// </summary>
        private IEnumerable<(int At, ProgramCondition Reached, ProgramValue Value)> ReturnWays()
        {
            for (var i = 0; i < Ops.Count; i++)
            {
                var instruction = Ops[i];
                if (instruction.OpCode == OpCodes.Ret)
                {
                    if (ReachedAt(i) is { IsNever: false } reached) yield return (i, LoopFinished(i, reached), ValueBefore(i));
                    continue;
                }
                if (instruction.OpCode != OpCodes.Leave && instruction.OpCode != OpCodes.Leave_S || ReachedAt(i) is not { IsNever: false } left) continue;
                if (LeftWith(i, IndexOf(instruction.Targets[0])) is { } value) yield return (i, LoopFinished(i, left), value);
            }
        }

        /// <summary>
        /// What a leave at <paramref name="at"/> to <paramref name="target"/> returns: the constant there (ldc; ret), or what it stored for it (stloc n;
        /// leave to ldloc n; ret). Null for a leave that isn't a return (to code that goes on, or an async method's SetResult).
        /// </summary>
        private ProgramValue? LeftWith(int at, int target)
        {
            if (target + 1 >= Ops.Count || Ops[target + 1].OpCode != OpCodes.Ret) return null;
            var load = Ops[target];
            var name = load.OpCode.Name!;
            if (name.StartsWith("ldc", StringComparison.Ordinal) && (load.Integer != null || load.Real != null)) return ReadBack(target + 1, depth: 0, merge: false).Value;
            if (name.StartsWith("ldloc", StringComparison.Ordinal) && at > 0 && Ops[at - 1].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal) && Ops[at - 1].Slot == load.Slot)
                return ReadBack(at - 1, depth: 0).Value;
            return new UnknownValue("a return's value");
        }

        /// <summary>
        /// A way reached as a foreach ends with every item gone round (the leave or code straight after its MoveNext test) holds only when no item
        /// took one of the loop's returns: <paramref name="reached"/> and, for each return inside the loop on a test of its own, not Any(the items,
        /// item =&gt; that test) (Two-Tailed Rat's CanSummon: no teammate whose next move is Call for Backup). Any other way as it is.
        /// </summary>
        private ProgramCondition LoopFinished(int at, ProgramCondition reached)
        {
            foreach (var (start, end) in _loopEnds)
            {
                if (end >= at || at - end > 3 || !IsForeach(end)) continue;
                var straight = true;
                for (var between = end + 1; between < at; between++) if (Ops[between].IsBranch || Ops[between].OpCode == OpCodes.Ret) straight = false;
                if (!straight || LoopItems(start) is not { } items) continue;
                var entry = LoopEntry(start);
                for (var inside = start; inside <= end; inside++)
                {
                    var exit = Ops[inside];
                    var returns = exit.OpCode == OpCodes.Ret || (exit.OpCode == OpCodes.Leave || exit.OpCode == OpCodes.Leave_S) && LeftWith(inside, IndexOf(exit.Targets[0])) != null;
                    if (!returns || ReachedAt(inside) is not { IsNever: false } taken) continue;
                    var test = taken.Without(entry);
                    if (test.IsAlways) return ProgramCondition.Never; // the first item always returns: no way finishes the loop with one
                    // The loop's item reads as each (its Current, kept in a local).
                    var lambda = new LambdaValue("each", test);
                    var any = new QueryValue("Enumerable", "Any", Of: null, new[] { items, lambda }, "Boolean");
                    reached = reached.And(new ConditionLiteral($"{_site}:{exit.Offset:X4}:any", any, Holds: false));
                }
            }
            return reached;
        }

        /// <summary>
        /// What a field store at <paramref name="at"/> is made on, an increment's included (x.f++, x.f += n: x; dup; ldfld f; ...; stfld f,
        /// whose stored value reads the copy the dup made, so the object is the one under it).
        /// </summary>
        public ProgramValue StoreReceiver(int at)
        {
            // A field's increment reads it with ldfld f; a property's (x.P--: a setter) with its getter.
            if (Ops[at].Member is { } stored)
            {
                var (load, name) = Ops[at].OpCode == OpCodes.Stfld ? (OpCodes.Ldfld, stored.Name) : (OpCodes.Callvirt, stored.Name.StartsWith("set_", StringComparison.Ordinal) ? "get_" + stored.Name[4..] : "");
                for (var back = at - 1; back >= 1 && back >= at - 12 && Ops[back].OpCode != OpCodes.Stfld && !(Ops[back].IsCall && Ops[back].Member?.Name == stored.Name); back--)
                    if ((Ops[back].OpCode == load || load == OpCodes.Callvirt && Ops[back].OpCode == OpCodes.Call) && Ops[back].Member?.Name == name && Ops[back].Member?.DeclaringType == stored.DeclaringType && Ops[back - 1].OpCode == OpCodes.Dup)
                        return ReadBack(back - 1, depth: 0).Value;
            }
            return ReceiverValue(at, arguments: 1);
        }

        /// <summary>
        /// What an instance call or a field store at <paramref name="at"/> is made on (the object under its <paramref name="arguments"/>
        /// values on the stack: this, a local), or unknown.
        /// </summary>
        public ProgramValue ReceiverValue(int at, int arguments)
        {
            var cursor = at;
            for (var argument = 0; argument < arguments && cursor >= 0; argument++) cursor = ReadBack(cursor, depth: 0).Start;
            return cursor >= 0 ? ReadBack(cursor, depth: 0).Value : new UnknownValue("receiver");
        }

        /// <summary>
        /// What an item set into an array at <paramref name="at"/> (a stelem: array[index] = item) is set on, at which index, and the item; null where any
        /// can't be read. An item set as a value too (Call of the Void's ApplyKeyword(array[i] = card, ...): item; dup; stloc temporary; stelem, the
        /// temporary read after) is what the dup copies.
        /// </summary>
        public (ProgramValue Array, ProgramValue Index, ProgramValue Item)? ArrayItemSet(int at)
        {
            var itemEnd = at >= 2 && Ops[at - 1].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal) && Ops[at - 2].OpCode == OpCodes.Dup ? at - 1 : at;
            var item = ReadBack(itemEnd, depth: 0);
            if (item.Start < 0) return null;
            var index = ReadBack(item.Start, depth: 0);
            if (index.Start < 0) return null;
            var array = ReadBack(index.Start, depth: 0);
            return array.Start < 0 ? null : (array.Value, index.Value, item.Value);
        }

        /// <summary>The values the call at <paramref name="callAt"/> passes, in order (unknown ones as UnknownValue).</summary>
        public IReadOnlyList<ProgramValue> ArgumentValues(int callAt, CodeMember member)
        {
            var values = new ProgramValue[member.ParameterCount];
            var cursor = callAt;
            for (var parameter = member.ParameterCount - 1; parameter >= 0; parameter--)
            {
                var argument = cursor >= 0 ? ReadBack(cursor, depth: 0) : (Value: new UnknownValue("argument"), Start: -1);
                values[parameter] = argument.Value;
                cursor = argument.Start;
            }
            return values;
        }

        /// <summary>Each way to a return, with the condition it's reached on and the value it returns, in the code's order.</summary>
        public WaysValue ReturnedWays()
        {
            var ways = new List<(ProgramCondition When, ProgramValue Value)>();
            foreach (var (at, reached, value) in ReturnWays())
            {
                if (Ops[at].OpCode != OpCodes.Ret) { ways.Add((reached, value)); continue; }
                if (LocalWithFieldsSet(at, reached, value) is { } set) { ways.AddRange(set); continue; }
                ways.Add((reached, WithFieldsSet(at, value)));
            }
            return new WaysValue(ways);
        }

        /// <summary>
        /// Each way to a return, with the condition it's reached on and the value its out parameter <paramref name="parameter"/> holds there (a Try
        /// hook's modifiedAmount: the stores to it, stobj or stind through its address, on the way): null when the method has no such parameter.
        /// </summary>
        public WaysValue? OutWays(string parameter)
        {
            if (OutSlot(parameter) is not { } slot) return null;
            var ways = new List<(ProgramCondition When, ProgramValue Value)>();
            for (var i = 0; i < Ops.Count; i++)
            {
                if (Ops[i].OpCode != OpCodes.Ret || ReachedAt(i) is not { IsNever: false } reached) continue;
                var value = OutValueAt(slot, i, depth: 0) ?? new UnknownValue($"{parameter} never set");
                // Set differently on the ways to this return: each of those ways on its own.
                if (value is WaysValue set)
                {
                    foreach (var (when, setValue) in set.Ways)
                        if (reached.And(when) is { IsNever: false } both) ways.Add((both, setValue));
                }
                else ways.Add((reached, value));
            }
            return new WaysValue(ways);
        }

        /// <summary>The argument slot of the out (by reference) parameter read as <paramref name="parameter"/> (decision #863: ParameterNames), or null.</summary>
        private int? OutSlot(string parameter)
        {
            if (_method == null) return null;
            var parameters = _method.GetParameters();
            var names = ParameterNames(_method);
            for (var i = 0; i < parameters.Length; i++)
                if (names[i] == parameter && parameters[i].ParameterType.IsByRef) return _method.IsStatic ? i : i + 1;
            return null;
        }

        /// <summary>
        /// A store through an out parameter's address (ldarg slot; a value; stobj or stind.*), or its default set in place (ldarg slot; initobj:
        /// Artifact's modifiedAmount = default(decimal), read as 0 by <see cref="ParameterSet"/>).
        /// </summary>
        private bool StoresThrough(int index, int slot, int depth)
        {
            var name = Ops[index].OpCode.Name!;
            if (DefaultsThrough(index, slot)) return true;
            if (Ops[index].OpCode != OpCodes.Stobj && !name.StartsWith("stind", StringComparison.Ordinal)) return false;
            var value = ReadBack(index, depth + 1);
            return value.Start > 0 && Ops[value.Start - 1].OpCode.Name!.StartsWith("ldarg", StringComparison.Ordinal) && Ops[value.Start - 1].Slot == slot;
        }

        /// <summary>The out parameter's default set in place through its address (ldarg slot, then initobj of a number: a decimal's or an int's 0).</summary>
        private bool DefaultsThrough(int index, int slot) =>
            Ops[index].OpCode == OpCodes.Initobj && index > 0 && Ops[index - 1].OpCode.Name!.StartsWith("ldarg", StringComparison.Ordinal) && Ops[index - 1].Slot == slot
            && Ops[index].Member is { Name: "Decimal" or "Int32" or "Int64", Namespace: "System" };

        /// <summary>What the out parameter in <paramref name="slot"/> holds just before <paramref name="at"/>: its last store on each way, or null.</summary>
        private ProgramValue? OutValueAt(int slot, int at, int depth) =>
            ParameterSet(index => StoresThrough(index, slot, depth), new UnknownValue("an out parameter never set"), at, depth);

        /// <summary>
        /// A parameter returned with fields the code set on it on the way to that return (ldarga location; a value; stfld pileType: Rebound's
        /// location.pileType = PileType.Draw): the parameter with those fields, each the last store in the straight run of code just before the
        /// return. A store to it anywhere else (before a branch, so it may or may not have run) makes the value unknown.
        /// </summary>
        private ProgramValue WithFieldsSet(int ret, ProgramValue returned)
        {
            if (returned is not ParameterValue parameter) return returned;
            var stores = new List<int>();
            for (var i = 0; i < Ops.Count; i++)
                if (Ops[i].OpCode == OpCodes.Stfld && ReceiverValue(i, arguments: 1) is ParameterValue { Name: var stored } && stored == parameter.Name) stores.Add(i);
            if (stores.Count == 0) return returned;
            var targets = Ops.SelectMany(instruction => instruction.Targets).ToHashSet();
            // The straight run before the return: back to the first branch, return or branch target.
            var start = ret;
            while (start > 0 && !Ops[start - 1].IsBranch && Ops[start - 1].OpCode != OpCodes.Ret && !targets.Contains(Ops[start].Offset)) start--;
            var fields = new List<(string Field, ProgramValue Value)>();
            foreach (var store in stores)
            {
                if (store < start || store > ret)
                {
                    // A store reached on the way to another return only (its own straight run) leaves this one's value as it was.
                    if (!StraightBeforeAnotherReturn(store, targets)) return new UnknownValue($"{parameter.Name}.{Ops[store].Member?.Name} set before a branch");
                    continue;
                }
                var field = Ops[store].Member?.Name ?? "?";
                fields.RemoveAll(set => set.Field == field);
                fields.Add((field, ValueBefore(store)));
            }
            return fields.Count == 0 ? returned : new FieldsSetValue(parameter, fields);
        }

        /// <summary>
        /// A local returned with fields the code set on it on some ways (ldloca n; a value; stfld pileType; ...; ldloc n; ret: Mourning Blow's
        /// GetResultLocationForCardPlay, the base's location with its pile set to your hand when it was the discard pile): a way for each of the
        /// conditions its stores are reached on holding or not (The Ball's player set with a teammate, its pile too when it was the discard pile),
        /// with the fields whose stores it reaches. Null when the return doesn't load a local, or no store sets one of its fields; unknown past three
        /// such conditions.
        /// </summary>
        private List<(ProgramCondition When, ProgramValue Value)>? LocalWithFieldsSet(int ret, ProgramCondition reached, ProgramValue returned)
        {
            if (ret == 0 || Ops[ret - 1] is not { Slot: { } slot } load || !load.OpCode.Name!.StartsWith("ldloc", StringComparison.Ordinal)
                || load.OpCode.Name.StartsWith("ldloca", StringComparison.Ordinal)) return null;
            var stores = new List<int>();
            for (var i = 0; i < ret; i++)
            {
                if (Ops[i].OpCode != OpCodes.Stfld) continue;
                var value = ReadBack(i, depth: 0);
                if (value.Start > 0 && Ops[value.Start - 1].OpCode.Name!.StartsWith("ldloca", StringComparison.Ordinal) && Ops[value.Start - 1].Slot == slot) stores.Add(i);
            }
            if (stores.Count == 0) return null;
            if (stores.Any(store => ReachedAt(store) is null or { IsNever: true }))
                return new List<(ProgramCondition, ProgramValue)> { (reached, new UnknownValue("a local's field set where the way to it isn't read")) };
            var conditions = stores.Select(store => ReachedAt(store)!).Where(condition => !condition.IsAlways)
                .GroupBy(condition => condition.ToString()).Select(group => group.First()).ToList();
            if (conditions.Count > 3) return new List<(ProgramCondition, ProgramValue)> { (reached, new UnknownValue("a local's fields set on too many ways")) };
            var ways = new List<(ProgramCondition When, ProgramValue Value)>();
            for (var mask = (1 << conditions.Count) - 1; mask >= 0; mask--)
            {
                var when = reached;
                for (var i = 0; i < conditions.Count; i++) when = when.And((mask & (1 << i)) != 0 ? conditions[i] : conditions[i].Not());
                if (when.IsNever) continue;
                var fields = new List<(string Field, ProgramValue Value)>();
                foreach (var store in stores)
                {
                    var on = ReachedAt(store)!;
                    var index = conditions.FindIndex(condition => condition.ToString() == on.ToString());
                    if (!on.IsAlways && (mask & (1 << index)) == 0) continue;
                    var field = Ops[store].Member?.Name ?? "?";
                    fields.RemoveAll(set => set.Field == field);
                    fields.Add((field, ValueBefore(store)));
                }
                ways.Add((when, fields.Count == 0 ? returned : new FieldsSetValue(returned, fields)));
            }
            return ways;
        }

        /// <summary>A store with nothing but straight code between it and a return (no branch, no branch target after it).</summary>
        private bool StraightBeforeAnotherReturn(int store, HashSet<int> targets)
        {
            for (var i = store + 1; i < Ops.Count; i++)
            {
                if (targets.Contains(Ops[i].Offset) || Ops[i].IsBranch) return false;
                if (Ops[i].OpCode == OpCodes.Ret) return true;
            }
            return false;
        }

        /// <summary>What a method returns when one way reaches its return (a helper's value); null otherwise.</summary>
        public ProgramValue? ReturnedValue()
        {
            ProgramValue? returned = null;
            for (var i = 0; i < Ops.Count; i++)
            {
                if (Ops[i].OpCode != OpCodes.Ret || ReachedAt(i) is not { IsNever: false }) continue;
                if (returned != null) return null;
                returned = ValueBefore(i);
            }
            return returned is UnknownValue ? null : returned;
        }

        /// <summary>What a foreach starting at <paramref name="start"/> goes over, as a value: the collection its GetEnumerator is asked of.</summary>
        public ProgramValue? LoopItems(int start)
        {
            // Only a foreach's: a for inside one (Darkness's passes of each orb) goes over nothing, though its outer loop's GetEnumerator is just before it.
            if (!_loopEnds.TryGetValue(start, out var end) || !IsForeach(end)) return null;
            for (var i = start - 1; i >= 0 && i >= start - 24; i--)
            {
                if (Ops[i].Member is not { Name: "GetEnumerator" } || !Ops[i].IsCall) continue;
                var items = ReadBack(i, depth: 0).Value;
                return items is UnknownValue ? null : items;
            }
            return null;
        }

        /// <summary>The value on top of the stack just before <paramref name="index"/>, read back as an expression.</summary>
        public ProgramValue ValueBefore(int index) => ReadBack(index, depth: 0).Value;

        /// <summary>
        /// What the code stored in a closure's field <paramref name="field"/> (a local a lambda captures) as the lambda is run at <paramref name="at"/> (the
        /// call given it: a ForEach), when one store sets it and that store can come before the call (<see cref="Reaches"/>, decision #794: one after it in
        /// straight code is made after the lambda ran), with no call its address is passed to that can come before it too (decision #793); null otherwise.
        /// </summary>
        public ProgramValue? Captured(string field, int at) =>
            FieldStoredOnce(field) is { } store && Reaches(store, at) && !FirstRoundMissesStore(store, at) && AddressPasses(FieldAddress(field), at).Count == 0
            && ReadBack(store, depth: 0) is { Start: >= 0 } stored ? stored.Value : null;

        /// <summary>How many reads deep a read may go (each read of a value it's made of one deeper; a local stored once, or its merge, reads from its own).</summary>
        private const int ReadDepthLimit = 16;

        /// <summary>
        /// The reads in progress (decision #779): where each ends, whether it may read a merge there, the counter loop whose round it's in, and how many
        /// stores and merges were being read as it started. A read that comes back to one of these with nothing else changed would read itself again
        /// whole at every depth to the limit: the cycle guard stops it at once, an unknown saying so. None reaches it in the game's code today (Fiend Fire's BeforeDamage lambda's scale += 0.1f did, read where its one store came after the read, until decision #790).
        /// </summary>
        private readonly HashSet<(int End, bool Merge, (int Start, int Increment, int Slot)? Round, int Reading)> _reading = new();

        /// <summary>
        /// The value the code just before <paramref name="end"/> leaves, and where its code starts (-1 when it can't be read): constants,
        /// the card's values, properties and methods of what they're asked of, comparisons, arithmetic, a lambda, a local or a field
        /// stored once (what was stored), and what an awaited command gave back. A read that comes back into itself, or goes past the depth limit, is cut
        /// there (decision #779), counted in the reading's context.
        /// </summary>
        private (ProgramValue Value, int Start) ReadBack(int end, int depth, bool merge = true)
        {
            if (end - 1 < 0) return (new UnknownValue("value"), -1);
            if (depth > ReadDepthLimit)
            {
                _context.PastTheLimit(_cutSite);
                return (new UnknownValue(ReadingContext.PastTheDepthLimit), -1);
            }
            var key = (end, merge, _round, _storesReading.Count + _mergesReading.Count);
            if (!_reading.Add(key))
            {
                _context.Cycle(_cutSite);
                return (new UnknownValue(ReadingContext.IntoItself), -1);
            }
            try { return ReadBackNow(end, depth, merge); }
            finally { _reading.Remove(key); }
        }

        private (ProgramValue Value, int Start) ReadBackNow(int end, int depth, bool merge)
        {
            var at = end - 1;
            // Two ways meeting here with a value each (bool flag = a && b): the value is each way's, on its condition.
            if (merge && Merged(end, depth) is { } merged) return merged;
            var instruction = Ops[at];
            var name = instruction.OpCode.Name!;
            if (instruction.Integer is { } constant && name.StartsWith("ldc", StringComparison.Ordinal)) return (new ConstantValue(constant), at);
            if (instruction.Real is { } real && name.StartsWith("ldc", StringComparison.Ordinal)) return (new RealValue(real), at);
            if (instruction.OpCode == OpCodes.Ldnull) return (NullValue.Instance, at);
            if (instruction.OpCode == OpCodes.Ldstr) return (new NamedValue("\"" + instruction.Text + "\""), at);
            if (name.StartsWith("ldarg", StringComparison.Ordinal))
            {
                var argument = Argument(instruction.Slot ?? 0);
                // A parameter the body sets (starg) before this read: its last store on each way, else what it was given.
                if (instruction.Slot is { } argumentSlot && argument is ParameterValue
                    && ParameterSet(index => Ops[index].Slot == argumentSlot && Ops[index].OpCode.Name!.StartsWith("starg", StringComparison.Ordinal), argument, at, depth) is { } set)
                    return (set, at);
                return (argument, at);
            }
            if (name.StartsWith("ldloc", StringComparison.Ordinal))
            {
                // A nullable with no value made in place and read at once (ldloca x; initobj Nullable<T>; ldloc x: a ?. chain's null way): null.
                if (!name.StartsWith("ldloca", StringComparison.Ordinal) && at >= 2 && Ops[at - 1].OpCode == OpCodes.Initobj && Ops[at - 1].Member is { Name: "Nullable`1" }
                    && Ops[at - 2].OpCode.Name!.StartsWith("ldloca", StringComparison.Ordinal) && Ops[at - 2].Slot == instruction.Slot && !_jumpsTo.ContainsKey(at - 1) && !_jumpsTo.ContainsKey(at))
                    return (NullValue.Instance, at - 2);
                // The counter of the loop whose round is being read, before the round adds to it: the round's own (decision #562).
                if (_round is { } round && instruction.Slot == round.Slot && round.Start <= at && at < round.Increment && !name.StartsWith("ldloca", StringComparison.Ordinal))
                    return (LoopSumValue.Round, at);
                // A sum a counter loop before the read adds up (decision #562): its value, not the add's last round.
                if (instruction.Slot is { } sumSlot && !name.StartsWith("ldloca", StringComparison.Ordinal) && LoopSum(sumSlot, at, depth) is { } sum) return (sum, at);
                // Its one store, where that store can come before the read (decision #787): one after it in straight code (a local set first through its address,
                // an out argument, then stored once) isn't what the read gets. Nor is it where a call its address is passed to can come between them (out x,
                // ref x after the store: decision #793): what that call gave, or unknown.
                if (instruction.Slot is { } passedSlot && StoredOnce(passedSlot) is { } passedStore && Reaches(passedStore, at)
                    && ThroughAddress(LocalAddress(passedSlot), new[] { passedStore }, at, depth, local: "local" + passedSlot) is { } through)
                    return (through, at);
                // Its one store later in the round that reads it, with nothing the reader counts set before the loop (decision #800): an earlier round's value.
                if (instruction.Slot is { } laterSlot && StoredOnce(laterSlot) is { } laterStore && FirstRoundMissesStore(laterStore, at))
                    return (new UnknownValue("a local stored later in the round that reads it"), at);
                if (instruction.Slot is { } slot && StoredOnce(slot) is { } store && Reaches(store, at) && StoredRead(store, depth) is { Start: >= 0 } stored)
                    // A name (the card itself, kept in a local by the state machine) is the same wherever it's read; anything else is as it
                    // was where it was stored. One stored just before it's read (stloc x; ldloca x: a nullable's GetValueOrDefault) is a temporary
                    // whose code starts where the stored value's does, so what's under it on the stack is read from there.
                    return (WithRemovals(slot, store, at, stored.Value is NamedValue or ConstantValue or ParameterValue ? stored.Value : new StoredValue("", stored.Value, Ops[store].Offset), depth),
                        store == at - 1 ? stored.Start : at);
                if (instruction.Slot is { } flagSlot && FlagOf(flagSlot, at) is { } flag) return (new ConditionValue(flag), at);
                if (instruction.Slot is { } lastSlot && LastStored(lastSlot, at, depth) is { } last) return (last, at);
                if (instruction.Slot is { } builtSlot && BuiltOnce(builtSlot, at, depth) is { } built) return (built, at);
                if (instruction.Slot is { } outSlot && !name.StartsWith("ldloca", StringComparison.Ordinal) && PassedOut(LocalAddress(outSlot), at, depth) is { } given)
                    return (given, at);
                return (new UnknownValue("local"), at);
            }
            // An out parameter read through its address (ldarg slot; ldobj or ldind.*: a Try hook's modifiedAmount *= 2): what the code stored there.
            if ((instruction.OpCode == OpCodes.Ldobj || name.StartsWith("ldind", StringComparison.Ordinal)) && at > 0
                && Ops[at - 1].OpCode.Name!.StartsWith("ldarg", StringComparison.Ordinal) && Ops[at - 1].Slot is { } addressSlot && !_jumpsTo.ContainsKey(at)
                && _method?.GetParameters() is { } addressParameters && (_method.IsStatic ? addressSlot : addressSlot - 1) is var addressIndex
                && addressIndex >= 0 && addressIndex < addressParameters.Length && addressParameters[addressIndex].ParameterType.IsByRef)
                return (OutValueAt(addressSlot, at - 1, depth) ?? new UnknownValue("an out parameter never set"), at - 1);
            if (name.StartsWith("conv", StringComparison.Ordinal) || instruction.OpCode == OpCodes.Box || instruction.OpCode == OpCodes.Unbox_Any
                || instruction.OpCode == OpCodes.Castclass)
                return ReadBack(at, depth + 1);
            // A negation (-powerAmount: Malaise's Strength loss) is decimal's own (op_UnaryNegation), which the evaluator works out.
            if (instruction.OpCode == OpCodes.Neg)
            {
                var negated = ReadBack(at, depth + 1);
                return negated.Start < 0 ? (new UnknownValue("neg"), -1)
                    : (new QueryValue("Decimal", "op_UnaryNegation", null, new[] { negated.Value }, "Int32"), negated.Start);
            }
            // A copy (dup) is the value it copies; so is what a test of a copy leaves below it (x?.y, pile == null || pile.Type...: dup, brfalse).
            if (instruction.OpCode == OpCodes.Dup) return ReadBack(at, depth + 1);
            if (instruction.OpCode.FlowControl == FlowControl.Cond_Branch && at > 0 && Ops[at - 1].OpCode == OpCodes.Dup
                && CodeDecoder.StackEffect(instruction) is (1, 0))
                return ReadBack(at - 1, depth + 1);
            // x is T (isinst): x when it's a T, else null.
            if (instruction.OpCode == OpCodes.Isinst && instruction.Member is { } tested)
            {
                var inner = ReadBack(at, depth + 1);
                return (new QueryValue(tested.Name, "is", inner.Value, Array.Empty<ProgramValue>(), tested.Name), inner.Start);
            }
            // An array's item at an index (ldelem: array[0], Waterfall Giant's dominion's first creature of its filtered list, decision #701): read as a
            // list's indexer is, of the array and the index as the code works them out.
            if (name.StartsWith("ldelem", StringComparison.Ordinal) && !name.StartsWith("ldelema", StringComparison.Ordinal))
            {
                var index = ReadBack(at, depth + 1);
                if (index.Start < 0) return (new UnknownValue(name), -1);
                var array = ReadBack(index.Start, depth + 1);
                if (array.Start < 0) return (new UnknownValue(name), -1);
                return (new QueryValue("Array", "Item", array.Value, new[] { index.Value }, instruction.Member?.Name ?? ""), array.Start);
            }
            if (instruction.OpCode == OpCodes.Ldsfld && instruction.Member is { } staticField) return (new NamedValue(staticField.DeclaringType + "." + staticField.Name), at);
            // A cached lambda (ldsfld <>9__x; dup; brtrue; pop; ldsfld <>9; ldftn; newobj; dup; stsfld <>9__x): the lambda.
            // A cached method group, the same way (ldsfld <>O.<0>__M; dup; brtrue; pop; ldnull; ldftn M; newobj; dup; stsfld <>O.<0>__M: Rend's
            // Powers.Count(ShouldCountPower), decision #668): the method, read as a lambda's is.
            var cachedGroup = instruction.OpCode == OpCodes.Stsfld && instruction.Member is { DeclaringType: "<>O" };
            if (instruction.OpCode == OpCodes.Stsfld && instruction.Member is { } cache && (cache.Name.StartsWith("<>9__", StringComparison.Ordinal) || cachedGroup))
            {
                for (var back = at - 1; back >= 0 && back >= at - 12; back--)
                    if (Ops[back].OpCode == OpCodes.Ldsfld && Ops[back].Member?.Name == cache.Name)
                        return cachedGroup && Ops.Skip(back).Take(at - back).LastOrDefault(pointer => pointer.OpCode == OpCodes.Ldftn)?.Member is { } grouped
                            ? (MethodGroup(LambdaBetween(back, at), grouped, new NamedValue("null")), back)
                            : (LambdaBetween(back, at), back);
                return (new UnknownValue("lambda"), -1);
            }
            if ((instruction.OpCode == OpCodes.Ldfld || instruction.OpCode == OpCodes.Ldflda) && instruction.Member is { } field)
            {
                var receiver = ReadBack(at, depth + 1);
                // The state machine's or a closure's fields: the card, a parameter (cardPlay), a local kept across awaits.
                if (field.DeclaringType.StartsWith('<') || field.Name.StartsWith('<'))
                {
                    if (field.Name == "<>4__this") return (NamedValue.This, receiver.Start);
                    // A local kept across awaits, stored once where that store can come before the read (decision #790, as a local's is: #787): one after it
                    // in straight code (a field set first through its address, an out argument, then stored once) isn't what the read gets.
                    // Where a call its address is passed to can come between the store and the read (decision #793), what that call gave, or unknown.
                    var keptOrCaptured = field.Name.Contains(">5__", StringComparison.Ordinal)
                        || field.DeclaringType.StartsWith("<>c__DisplayClass", StringComparison.Ordinal) && !field.Name.StartsWith('<');
                    if (keptOrCaptured && FieldStoredOnce(field.Name) is { } passedStore && Reaches(passedStore, at)
                        && ThroughAddress(FieldAddress(field.Name), new[] { passedStore }, at, depth, local: field.Name) is { } through)
                        return (through, receiver.Start);
                    if (keptOrCaptured && FieldStoredOnce(field.Name) is { } laterStore && FirstRoundMissesStore(laterStore, at))
                        return (new UnknownValue("a local stored later in the round that reads it"), receiver.Start);
                    if (field.Name.Contains(">5__", StringComparison.Ordinal) && FieldStoredOnce(field.Name) is { } fieldStore && Reaches(fieldStore, at) && ReadBack(fieldStore, depth + 1) is { Start: >= 0 } stored)
                        return (new StoredValue(FieldName(field.Name), stored.Value, Ops[fieldStore].Offset), receiver.Start);
                    // A local a lambda captures (a closure's field: Ki Chant's drawPile), stored once here before the read: what was stored. One stored after
                    // it (Fiend Fire's BeforeDamage lambda reads its scale, then scale += 0.1f) is the local as the lambda was given it (decision #790).
                    if (field.DeclaringType.StartsWith("<>c__DisplayClass", StringComparison.Ordinal) && !field.Name.StartsWith('<')
                        && FieldStoredOnce(field.Name) is { } capturedStore && Reaches(capturedStore, at) && ReadBack(capturedStore, depth + 1) is { Start: >= 0, Value: not (ParameterValue or NamedValue) } captured)
                        return (captured.Value is ConstantValue ? captured.Value : new StoredValue(field.Name, captured.Value, Ops[capturedStore].Offset), receiver.Start);
                    // The compiler's copy of a value it holds across an await (<>7__wrap4 = statusCards, then <>7__wrap4.Add(await ...): Soul Fysh's Beckon):
                    // the copy made just before the await, always the nearest store before the read, whatever jumps the await's resume makes.
                    if (field.Name.Contains(">7__wrap", StringComparison.Ordinal) && instruction.OpCode == OpCodes.Ldfld && depth < 3 && SpillStore(field.Name, at) is { } spill
                        && ReadBack(spill, depth + 1) is { Start: >= 0 } spilled)
                        return (spilled.Value, receiver.Start);
                    // A local kept across awaits and stored on several ways (Tempest's X, one more upgraded): its last store on each way.
                    if (field.Name.Contains(">5__", StringComparison.Ordinal) && FieldLastStored(field.Name, at, depth) is { } last)
                        return (last is StoredValue lastStore ? lastStore with { Name = FieldName(field.Name) } : last, receiver.Start);
                    // A local kept across awaits that a call fills as its out parameter (Remove(card, out lightning)): what the call gave back.
                    if (field.Name.Contains(">5__", StringComparison.Ordinal) && instruction.OpCode == OpCodes.Ldfld
                        && PassedOut(FieldAddress(field.Name), at, depth) is { } givenOut)
                        return (givenOut, receiver.Start);
                    var named = new NamedValue(ParameterFieldName(field));
                    // A parameter the state machine keeps, set by the body before this read (Personal Hive's `dealer = dealer.PetOwner.Creature` for
                    // Osty's hit): its last store on each way, else what it was given.
                    if (field.DeclaringType.Contains(">d__", StringComparison.Ordinal) && !field.Name.StartsWith('<')
                        && ParameterSet(index => Ops[index].OpCode == OpCodes.Stfld && Ops[index].Member?.Name == field.Name, named, at, depth) is { } set)
                        return (set, receiver.Start);
                    return (named, receiver.Start);
                }
                return (new QueryValue(field.DeclaringType, field.Name, receiver.Value, Array.Empty<ProgramValue>(), field.ValueType), receiver.Start);
            }
            if (name is "ceq" or "cgt" or "cgt.un" or "clt" or "clt.un")
            {
                var right = ReadBack(at, depth + 1);
                if (right.Start < 0) return (new UnknownValue(name), -1);
                var left = ReadBack(right.Start, depth + 1);
                var comparison = name switch
                {
                    "ceq" => Comparison.Equal,
                    // x != null: cgt.un against null.
                    "cgt.un" when right.Value is NullValue => Comparison.NotEqual,
                    "cgt" or "cgt.un" => Comparison.Greater,
                    _ => Comparison.Less,
                };
                // !(a == b): ceq against 0 of a comparison is the other comparison.
                if (name == "ceq" && right.Value is ConstantValue { Value: 0 } && left.Value is CompareValue negated)
                    return (negated with { Operator = CompareValue.Negated(negated.Operator) }, left.Start);
                return (new CompareValue(comparison, left.Value, right.Value) { Unsigned = name is "clt.un" || name == "cgt.un" && right.Value is not NullValue }, left.Start);
            }
            if (name is "add" or "sub" or "mul" or "div" or "rem")
            {
                var right = ReadBack(at, depth + 1);
                if (right.Start < 0) return (new UnknownValue(name), -1);
                var left = ReadBack(right.Start, depth + 1);
                return (new ArithmeticValue(name, left.Value, right.Value), left.Start);
            }
            // An array the code fills (newarr; dup; index; value; stelem, for each item).
            if (instruction.OpCode == OpCodes.Newarr)
            {
                var length = ReadBack(at, depth + 1);
                return (new ArrayValue(Array.Empty<ProgramValue>()), length.Start);
            }
            // An array's length (ldlen: a for loop over an array's items, Bottled Song's melody tags), its count where the array is read.
            if (name == "ldlen")
            {
                var array = ReadBack(at, depth + 1);
                return array.Start < 0 ? (new UnknownValue(name), -1) : (new QueryValue("Array", "Length", array.Value, Array.Empty<ProgramValue>(), "Int32"), array.Start);
            }
            // An array initializer (newarr; dup; index; item; stelem, for each item, decision #784): read item by item back to the array it fills, each at
            // the same depth, where the array before an item is the item before's set in straight code (nothing jumping to the copy); a read of that set
            // through ReadBack would go one deeper per item, and a pool of ninety cards past the depth limit.
            if (name.StartsWith("stelem", StringComparison.Ordinal))
            {
                var items = new List<ProgramValue>();
                var set = at;
                while (true)
                {
                    var item = ReadBack(set, depth + 1);
                    var index = item.Start >= 0 ? ReadBack(item.Start, depth + 1) : item;
                    if (index.Start < 1 || Ops[index.Start - 1].OpCode != OpCodes.Dup) return (new UnknownValue("array"), -1);
                    items.Add(item.Value);
                    var copy = index.Start - 1;
                    if (copy >= 1 && Ops[copy - 1].OpCode.Name!.StartsWith("stelem", StringComparison.Ordinal) && !_jumpsTo.ContainsKey(copy))
                    {
                        set = copy - 1;
                        continue;
                    }
                    var array = ReadBack(copy, depth + 1);
                    items.Reverse();
                    return array.Value is ArrayValue filled ? (new ArrayValue(filled.Items.Concat(items).ToList()), array.Start) : (new UnknownValue("array"), -1);
                }
            }
            if (instruction.OpCode == OpCodes.Newobj && at > 0 && Ops[at - 1].OpCode == OpCodes.Ldftn)
            {
                var target = ReadBack(at - 1, depth + 1);
                return (MethodGroup(LambdaBetween(at - 1, at), Ops[at - 1].Member, target.Value), target.Start);
            }
            // A method of an object as a delegate (topCards.Contains: x; dup; ldvirtftn; newobj).
            if (instruction.OpCode == OpCodes.Newobj && at > 1 && Ops[at - 1].OpCode == OpCodes.Ldvirtftn && Ops[at - 2].OpCode == OpCodes.Dup)
            {
                var target = ReadBack(at - 2, depth + 1);
                return (MethodGroup(new UnknownValue("delegate"), Ops[at - 1].Member, target.Value), target.Start);
            }
            if (!instruction.IsCall || instruction.Member is not { } member) return (new UnknownValue(name), -1);
            // A constant array (newarr; dup; ldtoken data; call RuntimeHelpers.InitializeArray, a void call on the copy): its items, from the data.
            if (member is { Name: "InitializeArray", DeclaringType: "RuntimeHelpers" }) return ConstantArray(at, depth);
            if (member.Name == "GetResult") return AwaitedResult(at, depth);
            if (member is { Name: "ToStringAndClear", DeclaringType: "DefaultInterpolatedStringHandler" }) return Interpolated(at, depth);
            if (member.Name is "op_Implicit" or "op_Explicit") return ReadBack(at, depth + 1);
            var cursor = at;
            var arguments = new ProgramValue[member.ParameterCount];
            for (var parameter = member.ParameterCount - 1; parameter >= 0; parameter--)
            {
                var argument = ReadBack(cursor, depth + 1);
                if (argument.Start < 0) return (new UnknownValue(member.Name), -1);
                arguments[parameter] = argument.Value;
                cursor = argument.Start;
            }
            ProgramValue? receiverValue = null;
            if (member.HasThis && instruction.OpCode != OpCodes.Newobj)
            {
                // A collection filled as it's made (new List<T> { a, b }: newobj; dup; a; callvirt Add; dup; b; callvirt Add, decision #784), or an object
                // given its properties as it's made (new CardPlay { Card = this, Player = Owner, ... }: newobj; dup; this; callvirt set_Card; dup; ...,
                // decision #788): the fills before this one, each a void call on the copy, read back to the object one by one, each at the same depth, then
                // each called on what's before it as ReadBack would read it, one deeper per fill (Neow's options, CardModel.OnPlayWrapper's card play, past
                // the depth limit).
                var fills = new List<(CodeMember Fill, ProgramValue[] Arguments)>();
                while (cursor >= 2 && Ops[cursor - 1].OpCode == OpCodes.Dup && !_jumpsTo.ContainsKey(cursor) && !_jumpsTo.ContainsKey(cursor - 1)
                       && Ops[cursor - 2] is { IsCall: true, Member: { HasThis: true, ReturnsValue: false } fill } fillCall && fillCall.OpCode != OpCodes.Newobj)
                {
                    var fillArguments = new ProgramValue[fill.ParameterCount];
                    var fillCursor = cursor - 2;
                    for (var parameter = fill.ParameterCount - 1; parameter >= 0; parameter--)
                    {
                        var argument = ReadBack(fillCursor, depth + 1);
                        if (argument.Start < 0) return (new UnknownValue(member.Name), -1);
                        fillArguments[parameter] = argument.Value;
                        fillCursor = argument.Start;
                    }
                    fills.Add((fill, fillArguments));
                    cursor = fillCursor;
                }
                var receiver = ReadBack(cursor, depth + 1);
                if (receiver.Start < 0) return (new UnknownValue(member.Name), -1);
                receiverValue = receiver.Value;
                for (var i = fills.Count - 1; i >= 0; i--) receiverValue = _helperOf?.Invoke(fills[i].Fill, fills[i].Arguments) ?? CallValue(fills[i].Fill, receiverValue, fills[i].Arguments);
                cursor = receiver.Start;
            }
            // DynamicVars.Cards.BaseValue, DynamicVars["PlayMax"].IntValue: the card's value.
            // A calculated value worked out (DynamicVars.CalculatedCards.Calculate(target)): the card's value, on the play's target.
            // Another model's value (Surprise's powerInstance.DynamicVars.Gold.IntValue, a foreach's Thievery) stays its query on that model
            // (decision #346): read as the model's own, it named a value of this one.
            if (member.Name is "get_BaseValue" or "get_IntValue" or "Calculate")
            {
                // A foreach's item's or a parameter's values are another model's; any other receiver (this, a local it kept) its own, as before.
                static bool OwnVars(ProgramValue? vars) => vars is QueryValue { Name: "DynamicVars" } dynamicVars
                    && (dynamicVars.Of is StoredValue stored ? stored.Value : dynamicVars.Of) is not (NamedValue { Name: "each" } or ParameterValue);
                if (receiverValue is QueryValue { Name: "Item", Arguments: [NamedValue key] } item && OwnVars(item.Of)) return (new CardValue(key.Name.Trim('"')), cursor);
                if (receiverValue is QueryValue { Of: QueryValue { Name: "DynamicVars" } dynamicVars } value && OwnVars(dynamicVars)) return (new CardValue(_varKeyOf?.Invoke(value.Name) ?? value.Name), cursor);
            }
            // A foreach's item (enumerator.Current): each item it goes over.
            if (member.IsEnumeratorCurrent) return (new NamedValue("each"), cursor);
            // A helper of the card's own that works out a value: what it returns.
            if (_helperOf?.Invoke(member, arguments) is { } helped) return (helped, cursor);
            return (CallValue(member, receiverValue, arguments), cursor);
        }

        /// <summary>A call's value: what it's asked of, the member and its arguments (a getter as its property).</summary>
        private static QueryValue CallValue(CodeMember member, ProgramValue? receiver, ProgramValue[] arguments)
        {
            var property = member.Name.StartsWith("get_", StringComparison.Ordinal);
            // A constructor of a generic type keeps the type's arguments (new PowerVar<AimPower>(12): AimPower).
            return new QueryValue(member.DeclaringType, property ? member.Name[4..] : member.Name, receiver, arguments, member.ValueType)
                { IsProperty = property && arguments.Length == 0, GenericArguments = member.Name == ".ctor" && member.GenericArguments.Count == 0 ? member.TypeArguments : member.GenericArguments };
        }

        /// <summary>
        /// A string built by interpolation (<c>$"{name} x{count}"</c>): a DefaultInterpolatedStringHandler built in place (ldloca h; its literals' length;
        /// its holes' count; call .ctor), given each part in order by its own AppendLiteral and AppendFormatted (ldloca h; the part; call), then made a
        /// string at <paramref name="at"/> (ldloca h; call ToStringAndClear): its parts joined, as string.Concat joins them (decision #801). A hole with an
        /// alignment or a format (<c>{width,4}</c>, <c>{amount:F2}</c>) is string.Format of its value with the same composite format (<c>"{0,4:F2}"</c>),
        /// which writes it the same way (the current culture's, as a handler given no provider does). Unknown where the handler is given a format provider
        /// (its constructor's third argument), its local is used any other way between its constructor and the call (passed on by its address, another
        /// method of its own, a store), a way into the code lands between them, a part is a span, or an alignment or a format isn't a constant.
        /// </summary>
        private (ProgramValue Value, int Start) Interpolated(int at, int depth)
        {
            var unknown = (Value: (ProgramValue)new UnknownValue("an interpolated string"), Start: -1);
            if (at < 1 || !Ops[at - 1].OpCode.Name!.StartsWith("ldloca", StringComparison.Ordinal) || Ops[at - 1].Slot is not { } slot || _jumpsTo.ContainsKey(at))
                return unknown;
            bool IsHandler(int index) => Ops[index].Slot == slot && Ops[index].OpCode.Name!.StartsWith("ldloca", StringComparison.Ordinal);
            // Its constructor: the last one on the handler's address before the call (the compiler shares the local between strings made one after another).
            var built = -1;
            for (var i = at - 2; i >= 0 && built < 0; i--)
                if (Ops[i].OpCode == OpCodes.Call && Ops[i].Member is { Name: ".ctor", HasThis: true, DeclaringType: "DefaultInterpolatedStringHandler" } constructor
                    && OnLocalAddress(i, constructor, slot))
                    built = i;
            if (built < 0 || Ops[built].Member!.ParameterCount != 2 || CodeDecoder.Producer(Ops, built, Ops[built].Member!.ParameterCount) is not { } start) return unknown;
            // The code from its constructor to the call runs as one: no way into it lands between them (a hole's own ways, a ternary's, meet inside it).
            for (var landing = start + 1; landing <= at; landing++)
                if (_jumpsTo.TryGetValue(landing, out var jumps) && jumps.Any(jump => jump < start || jump > at)) return unknown;
            var parts = new List<ProgramValue>();
            var appendedOn = new HashSet<int>();
            for (var i = built + 1; i < at - 1; i++)
            {
                // A store or a read of the handler itself (not its address) isn't followed.
                if (Ops[i].Slot == slot && (Ops[i].OpCode.Name!.StartsWith("ldloc", StringComparison.Ordinal) || Ops[i].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal))
                    && !IsHandler(i))
                    return unknown;
                if (!Ops[i].IsCall || Ops[i].Member is not { } called) continue;
                // Its address passed to a call (ref handler: another method can append to it) isn't followed.
                for (var parameter = 0; parameter < called.ParameterCount; parameter++)
                    if (CodeDecoder.Producer(Ops, i, CodeDecoder.ArgumentDepth(called, parameter)) is { } argument && IsHandler(argument)) return unknown;
                if (!called.HasThis || Ops[i].OpCode == OpCodes.Newobj || called.DeclaringType != "DefaultInterpolatedStringHandler") continue;
                var arguments = new ProgramValue[called.ParameterCount];
                var cursor = i;
                for (var parameter = called.ParameterCount - 1; parameter >= 0 && cursor >= 0; parameter--)
                {
                    var argument = ReadBack(cursor, depth + 1);
                    arguments[parameter] = argument.Value;
                    cursor = argument.Start;
                }
                // Its receiver is what's left below its arguments as the code works them out (a hole's ternary meets just before the call); one not read
                // could be this handler.
                if (cursor < 1) return unknown;
                if (!IsHandler(cursor - 1)) continue;
                if (called.Name is not ("AppendLiteral" or "AppendFormatted") || called.ParameterCount == 0) return unknown;
                appendedOn.Add(cursor - 1);
                if (called.Name == "AppendLiteral" || called.ParameterCount == 1 && !IsSpan(0))
                {
                    if (IsSpan(0)) return unknown;
                    parts.Add(arguments[0]);
                    continue;
                }
                if (IsSpan(0) || Composite(arguments) is not { } composite) return unknown;
                parts.Add(new QueryValue("String", "Format", null, new[] { new NamedValue("\"" + composite + "\""), arguments[0] }, "String"));

                bool IsSpan(int parameter) => parameter < called.ParameterTypes.Count && called.ParameterTypes[parameter].StartsWith("ReadOnlySpan", StringComparison.Ordinal);

                // The composite format of a hole's alignment (an Int32 after the value) and format (a String): null where either isn't a constant.
                string? Composite(ProgramValue[] given)
                {
                    var alignment = "";
                    var format = "";
                    for (var parameter = 1; parameter < given.Length; parameter++)
                    {
                        var type = parameter < called.ParameterTypes.Count ? called.ParameterTypes[parameter] : "";
                        if (type == "Int32" && StepValues.Unstored(given[parameter]) is ConstantValue { Value: var width }) alignment = width == 0 ? "" : "," + width.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        else if (type == "String" && StepValues.Unstored(given[parameter]) is NullValue) format = "";
                        else if (type == "String" && StepValues.Unstored(given[parameter]) is NamedValue { Name: var text } && text.Length >= 2 && text[0] == '"' && text[^1] == '"'
                                 && text.IndexOfAny(['{', '}'], 1, text.Length - 2) < 0)
                            format = text.Length == 2 ? "" : ":" + text[1..^1];
                        else return null;
                    }
                    return "{0" + alignment + format + "}";
                }
            }
            // Every use of its address between is an append's.
            for (var i = start + 1; i < at - 1; i++)
                if (IsHandler(i) && !appendedOn.Contains(i)) return unknown;
            return (new QueryValue("String", "Concat", null, parts, "String"), start);
        }

        /// <summary>
        /// The array a RuntimeHelpers.InitializeArray at <paramref name="initialize"/> fills (decision #369: newarr of a constant length; dup; ldtoken of the
        /// field the compiler keeps its data in; the call): its items as constants, each the data's little-endian number of the array's element size (the
        /// data's length over the array's), signed but for an unsigned element type. Unknown when the shape, the length, the data or its element size can't be
        /// read, or its items aren't whole numbers (Single, Double).
        /// </summary>
        private (ProgramValue Value, int Start) ConstantArray(int initialize, int depth)
        {
            if (initialize < 3 || Ops[initialize - 1].OpCode != OpCodes.Ldtoken || Ops[initialize - 2].OpCode != OpCodes.Dup || Ops[initialize - 3].OpCode != OpCodes.Newarr
                || Ops[initialize - 1].Member?.Data is not { } data || Ops[initialize - 3].Member?.Name is not { } element || element is "Single" or "Double")
                return (new UnknownValue("array"), -1);
            var length = ReadBack(initialize - 3, depth + 1);
            if (length is not { Start: >= 0, Value: ConstantValue { Value: > 0 and <= 1024 and var count } } || data.Count % count != 0)
                return (new UnknownValue("array"), -1);
            var size = (int)(data.Count / count);
            if (size is not (1 or 2 or 4 or 8)) return (new UnknownValue("array"), -1);
            var unsigned = element is "Byte" or "UInt16" or "UInt32" or "UInt64" or "Char" or "Boolean";
            var items = new ProgramValue[count];
            for (var i = 0; i < count; i++)
            {
                ulong number = 0;
                for (var byteIndex = size - 1; byteIndex >= 0; byteIndex--) number = number << 8 | data[i * size + byteIndex];
                // Signed: the top bit of its size carries the sign.
                var value = unsigned || size == 8 ? unchecked((long)number) : (long)number >= 1L << (size * 8 - 1) ? (long)number - (1L << (size * 8)) : (long)number;
                items[i] = new ConstantValue(value);
            }
            return (new ArrayValue(items), length.Start);
        }

        /// <summary>What an await gave back (the call GetAwaiter was asked of, before the suspend): the command's result.</summary>
        private (ProgramValue Value, int Start) AwaitedResult(int getResult, int depth)
        {
            // ... call X; callvirt GetAwaiter; stloc a; ldloca a; call get_IsCompleted; brtrue resume; (suspend) resume: ldloca a; call GetResult
            var resume = getResult - 1;
            var jump = _awaitJumps.FirstOrDefault(entry => entry.Value == resume).Key;
            if (jump < 4 || Ops[jump - 4].Member is not { Name: "GetAwaiter" }) return (new UnknownValue("await"), -1);
            var awaited = ReadBack(jump - 4, depth + 1);
            if (awaited.Start < 0) return awaited;
            return awaited.Value is QueryValue query
                ? (new ResultValue(query.Type + "." + query.Name, Ops[jump - 5].Offset, query.Arguments), awaited.Start)
                : awaited;
        }

        /// <summary>
        /// A delegate read: the lambda when its code was read, else a test a method of another object makes of its one argument
        /// (topCards.Contains as x => topCards.Contains(x)); the lambda as read otherwise.
        /// </summary>
        private static ProgramValue MethodGroup(ProgramValue read, CodeMember? method, ProgramValue receiver)
        {
            if (read is not UnknownValue || method is not { Kind: CodeMemberKind.Method, ParameterCount: 1, ValueType: "Boolean" }) return read;
            var test = new QueryValue(method.DeclaringType, method.Name, method.HasThis ? receiver : null, new ProgramValue[] { new ParameterValue("x") }, method.ValueType);
            return new LambdaValue("x", ProgramCondition.Of(new ConditionLiteral($"delegate:{method.FullName}", test, Holds: true)));
        }

        /// <summary>The lambda an ldftn in [from, to) points to.</summary>
        private ProgramValue LambdaBetween(int from, int to)
        {
            for (var i = from; i < to; i++)
                if (Ops[i].OpCode == OpCodes.Ldftn && Ops[i].Member is { } lambda)
                    return _lambdaOf?.Invoke(lambda) is { } read ? read is LambdaValue made ? made with { Method = lambda.Name } : read : new UnknownValue(lambda.Name);
            return new UnknownValue("lambda");
        }

        /// <summary>A load of argument <paramref name="slot"/>: the card in its own methods, a lambda's parameter, the state machine.</summary>
        private ProgramValue Argument(int slot)
        {
            if (_method == null) return new UnknownValue("argument");
            // Each by the name it's read by (decision #863: an override's by the name its root gives it).
            var parameters = ParameterNames(_method);
            if (_method.IsStatic) return slot < parameters.Count ? new ParameterValue(NameOr(parameters[slot])) : new UnknownValue("argument");
            if (slot == 0)
            {
                var owner = _method.DeclaringType?.Name ?? "";
                return owner.StartsWith('<') ? new NamedValue("closure") : NamedValue.This;
            }
            return slot - 1 < parameters.Count ? new ParameterValue(NameOr(parameters[slot - 1])) : new UnknownValue("argument");
            static string NameOr(string name) => name.Length > 0 ? name : "x";
        }

        private void MarkMachinery()
        {
            // The state local: ldfld <>1__state; stloc.
            int? stateSlot = null;
            for (var i = 0; i + 1 < Ops.Count; i++)
                if (Ops[i].Member is { Name: "<>1__state" } && Ops[i].OpCode == OpCodes.Ldfld && Ops[i + 1].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal))
                {
                    stateSlot = Ops[i + 1].Slot;
                    break;
                }
            for (var i = 0; i < Ops.Count; i++)
            {
                var instruction = Ops[i];
                // Leaving the try (the end, or an await's suspend), finally blocks' end, the return.
                if (instruction.OpCode == OpCodes.Leave || instruction.OpCode == OpCodes.Leave_S || instruction.OpCode == OpCodes.Endfinally || instruction.OpCode == OpCodes.Ret) _noise[i] = true;
                if (!instruction.IsBranch && instruction.OpCode != OpCodes.Switch) continue;
                // The dispatch on the state (where to resume), and a finally's "not suspended" check.
                if (stateSlot != null && LoadsState(i, stateSlot.Value))
                {
                    _noise[i] = true;
                    _dispatch.Add(i);
                }
                // An await: awaiter.IsCompleted, else suspend (and later resume) before GetResult. Everything up to the jump's target
                // is the machinery.
                if (i > 0 && Ops[i - 1].Member is { Name: "get_IsCompleted" } && instruction.OpCode.FlowControl == FlowControl.Cond_Branch)
                {
                    var target = IndexOf(instruction.Targets[0]);
                    _awaitJumps[i] = target;
                    for (var j = i; j < target && j < Ops.Count; j++) _noise[j] = true;
                }
            }
        }

        /// <summary>
        /// The branch at <paramref name="index"/> tests the state local: ldloc state, then constants and arithmetic on them
        /// (state == 1, state - 1 &lt;= 1).
        /// </summary>
        private bool LoadsState(int index, int stateSlot)
        {
            for (var back = 1; back <= 5 && index - back >= 0; back++)
            {
                var previous = Ops[index - back];
                var name = previous.OpCode.Name!;
                if (name.StartsWith("ldloc", StringComparison.Ordinal) && previous.Slot == stateSlot) return true;
                if (previous.Integer == null && name is not ("sub" or "add" or "conv.u4" or "conv.i4")) return false;
            }
            return false;
        }

        /// <summary>A conditional jump back (not machinery) closes a loop that starts at its target.</summary>
        private void FindLoops()
        {
            for (var i = 0; i < Ops.Count; i++)
            {
                var instruction = Ops[i];
                if (_noise[i] || instruction.OpCode.FlowControl != FlowControl.Cond_Branch) continue;
                var target = IndexOf(instruction.Targets[0]);
                if (target >= i) continue;
                // A for, while or foreach jumps over its body to its condition first: the loop starts after that jump.
                if (!_loopEnds.TryGetValue(target, out var existing) || existing < i) _loopEnds[target] = i;
            }
        }

        /// <summary>
        /// A foreach: a loop whose jump back at <paramref name="end"/> tests an enumerator's MoveNext (decision #634), told by the enumerator's type, so a
        /// method of another type named MoveNext is no loop over items, and a loop inside a foreach isn't one.
        /// </summary>
        public bool IsForeach(int end) => end >= 1 && end <= Ops.Count && Ops[end - 1].IsCall && Ops[end - 1].Member is { IsEnumeratorMove: true };

        /// <summary>What a loop goes over: the enumerator it moves (a foreach) or the value its counter is held under.</summary>
        public string LoopOver(int start, int end)
        {
            if (IsForeach(end)) return EnumeratedBefore(start) is { } items ? "each of " + items : "each item";
            for (var i = end; i > start; i--)
            {
                var member = Ops[i].Member;
                if (member is { Name: "get_IntValue" or "get_BaseValue" } && i > 0 && Ops[i - 1].Member is { } value) return value.Name.Replace("get_", "");
                if (member is { Name: "get_Item" } && Ops[i - 1].Text is { } key) return key;
            }
            return "?";
        }

        /// <summary>What a foreach starting at <paramref name="start"/> goes over: the collection whose GetEnumerator it calls first ("Hand.Cards.ToList").</summary>
        private string? EnumeratedBefore(int start)
        {
            for (var i = start - 1; i >= 0 && i >= start - 24; i--)
            {
                if (Ops[i].Member is not { Name: "GetEnumerator" } enumerator || !Ops[i].IsCall) continue;
                var items = Source(i, enumerator, parameter: enumerator.HasThis ? -1 : 0);
                return items == "?" || items.StartsWith("ld", StringComparison.Ordinal) ? null : items;
            }
            return null;
        }

        /// <summary>
        /// Where argument <paramref name="parameter"/> of the call at <paramref name="callAt"/> comes from (-1: the instance it's
        /// called on): the value it reads ("Block", "Damage", a DynamicVars key), whose property it is ("Owner.Creature",
        /// "cardPlay.Target", "target.Creature"), a constant, or "?" when the way back isn't straight.
        /// </summary>
        public string Source(int callAt, CodeMember called, int parameter, int depth = 0) =>
            CodeDecoder.Producer(Ops, callAt, CodeDecoder.ArgumentDepth(called, parameter), stop: index => _noise[index]) is { } producer ? Describe(producer, depth) : "?";

        private string Describe(int index, int depth)
        {
            var instruction = Ops[index];
            if (instruction.Integer is { } constant) return constant.ToString();
            if (instruction.OpCode == OpCodes.Ldnull) return "null";
            if (instruction.Member is { } member)
            {
                // DynamicVars.Block.BaseValue, DynamicVars["Name"].IntValue: the value's name.
                if (member.Name is "get_BaseValue" or "get_IntValue" && index > 0 && Ops[index - 1].Member is { } holder)
                    return holder.Name == "get_Item" && index > 1 && Ops[index - 2].Text is { } key ? key : holder.Name.Replace("get_", "");
                if (member.Name == "get_Item" && index > 0 && Ops[index - 1].Text is { } itemKey) return itemKey;
                // A state machine's field: the card itself, a parameter (cardPlay) or a local kept across awaits (<target>5__2).
                if (member.Kind == CodeMemberKind.Field)
                {
                    // A local kept across awaits and stored once (<cards>5__2 = hand.Cards.ToList()): what was stored, where that store can come before the read (decision #790).
                    if (member.Name.Contains(">5__", StringComparison.Ordinal) && depth < 3 && FieldStoredOnce(member.Name) is { } fieldStore && Reaches(fieldStore, index) && !FirstRoundMissesStore(fieldStore, index)
                        && AddressPasses(FieldAddress(member.Name), index).Count == 0
                        && CodeDecoder.Producer(Ops, fieldStore, depth: 0, stop: at => _noise[at]) is { } fieldValue)
                    {
                        var storedInField = Describe(fieldValue, depth + 1);
                        if (storedInField != "?" && !storedInField.StartsWith("ld", StringComparison.Ordinal)) return storedInField;
                    }
                    return FieldName(member.Name);
                }
                var name = member.Name.Replace("get_", "");
                // A property of something: whose (base.Owner.Creature, cardPlay.Target, a chosen teammate's Creature).
                if (member.Kind == CodeMemberKind.Method && member.HasThis && member.Name.StartsWith("get_", StringComparison.Ordinal) && depth < 3)
                {
                    var receiver = Source(index, member, parameter: -1, depth + 1);
                    if (receiver is not ("this" or "?") && !receiver.StartsWith("ld", StringComparison.Ordinal)) name = receiver + "." + name;
                }
                // A pile (PileType.Hand.GetPile(owner)): by its type, "Hand".
                if (member is { Kind: CodeMemberKind.Method, HasThis: false, Name: "GetPile", ParameterCount: >= 1 } && depth < 4
                    && int.TryParse(Source(index, member, parameter: 0, depth + 1), out var pileType)
                    && Enum.IsDefined(typeof(MegaCrit.Sts2.Core.Entities.Cards.PileType), pileType))
                    return ((MegaCrit.Sts2.Core.Entities.Cards.PileType)pileType).ToString();
                // A query over a collection (cards.ToList(), cards.Where(...)): of what.
                if (member is { Kind: CodeMemberKind.Method, HasThis: false, Namespace: "System.Linq", ParameterCount: >= 1 } && depth < 3)
                {
                    var source = Source(index, member, parameter: 0, depth + 1);
                    if (source != "?" && !source.StartsWith("ld", StringComparison.Ordinal)) name = source + "." + name;
                }
                return name;
            }
            if (instruction.Text is { } text) return "\"" + text + "\"";
            // A local stored once in the method (int x = ResolveEnergyXValue(); ... WithHitCount(x)): what was stored, where that store can come before the read.
            if (instruction.Slot is { } slot && instruction.OpCode.Name!.StartsWith("ldloc", StringComparison.Ordinal) && depth < 3 && StoredOnce(slot) is { } store && Reaches(store, index) && !FirstRoundMissesStore(store, index)
                && AddressPasses(LocalAddress(slot), index).Count == 0
                && CodeDecoder.Producer(Ops, store, depth: 0, stop: at => _noise[at]) is { } stored)
            {
                var described = Describe(stored, depth + 1);
                if (described != "?" && !described.StartsWith("ld", StringComparison.Ordinal)) return described;
            }
            return instruction.OpCode.Name ?? "?";
        }

        /// <summary>
        /// The one instruction that stores the state machine's field <paramref name="field"/>, when only one does (the machine clearing
        /// it to null when it finishes isn't a value of it). Where it is isn't asked here: a read takes it only where it can come before the read
        /// (<see cref="Reaches"/>, decision #790).
        /// </summary>
        private int? FieldStoredOnce(string field)
        {
            int? found = null;
            for (var i = 0; i < Ops.Count; i++)
            {
                // Its default set in place (ldflda; initobj) is a store too (decision #796).
                if (IsDefaultStore(i) && Ops[i - 1].OpCode == OpCodes.Ldflda && Ops[i - 1].Member?.Name == field) return null;
                if (Ops[i].OpCode != OpCodes.Stfld || Ops[i].Member?.Name != field || i > 0 && Ops[i - 1].OpCode == OpCodes.Ldnull) continue;
                if (found != null) return null;
                found = i;
            }
            return found;
        }

        /// <summary>
        /// A local set to true or false on several ways (bool flag = a || b ? true : false): when it's true, each way that stores true and makes no later
        /// store after it (decision #718: Hellraiser's `bool flag = true;` then `flag = false` once its cap is reached, read as true there before);
        /// null when one of its stores isn't a constant or isn't reached yet. Only the stores that can come before the read at <paramref name="loadAt"/> count
        /// (decision #787): one after it in straight code is made after the read, and a value kept from the flag before it (bool kept = flag; flag = false)
        /// isn't the flag as that later store leaves it.
        /// </summary>
        private ProgramCondition? FlagOf(int slot, int loadAt)
        {
            var stores = new List<(int At, bool True, ProgramCondition Reached)>();
            for (var i = 0; i < Ops.Count; i++)
            {
                if (Ops[i].Slot != slot || !Ops[i].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal) || !Reaches(i, loadAt)) continue;
                if (i == 0 || Ops[i - 1].Integer is not { } stored || !Ops[i - 1].OpCode.Name!.StartsWith("ldc", StringComparison.Ordinal)) return null;
                // Only a true-or-false: a number stored on several ways (Waterfall Giant's dominion's GetExplosiveAmount, 3, 4, 7 or 5 by its encounter)
                // is the value of each way (LastStored), never "true" on every way (decision #701).
                if (stored is not (0 or 1)) return null;
                if (i >= _reached.Length || _reached[i] is not { } reached) return null;
                stores.Add((i, stored == 1, reached));
            }
            if (stores.Count <= 1) return null;
            // One a call its address is passed to can change before the read (decision #793) isn't its stores' alone: LastStored reads it.
            if (AddressPasses(LocalAddress(slot), loadAt).Count > 0) return null;
            // A store later in the code made on the same way overrides it: each true store counts where no later one is reached. Inside a loop a later
            // store may run first (an earlier round): each true store counts wherever it's reached, as before.
            var inLoop = _loopEnds.Any(loop => stores.Any(store => loop.Key <= store.At && store.At <= loop.Value));
            var flag = ProgramCondition.Never;
            for (var index = 0; index < stores.Count; index++)
            {
                if (!stores[index].True) continue;
                var holds = stores[index].Reached;
                for (var later = index + 1; later < stores.Count && !inLoop; later++) holds = holds.And(stores[later].Reached.Not());
                flag = flag.Or(holds);
            }
            return flag;
        }

        /// <summary>
        /// A true-or-false local stored on several ways before it's read at <paramref name="loadAt"/> (bool flag2 = flag; if (flag2) flag2 =
        /// type test: AllForOne's Filter), as a condition: each store's value on the ways it's the last store made (no later one reached).
        /// Null when a store isn't a true-or-false, isn't reached yet, or a store after the read is in a loop with it.
        /// </summary>
        private ProgramValue? LastStored(int slot, int loadAt, int depth) =>
            LastStored(index => Ops[index].Slot == slot && Ops[index].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal), loadAt, depth, (LocalAddress(slot), "local" + slot));

        /// <summary>The store of a compiler's spill field (<c>&lt;&gt;7__wrapN</c>) nearest before <paramref name="loadAt"/> in the code, or null.</summary>
        private int? SpillStore(string field, int loadAt)
        {
            for (var index = loadAt - 1; index >= 0; index--)
                if (Ops[index].OpCode == OpCodes.Stfld && Ops[index].Member?.Name == field) return index;
            return null;
        }

        /// <summary>The same for a local the state machine keeps across awaits (a field: Tempest's numOfOrbs = X, then one more upgraded).</summary>
        private ProgramValue? FieldLastStored(string field, int loadAt, int depth) =>
            LastStored(index => Ops[index].OpCode == OpCodes.Stfld && Ops[index].Member?.Name == field && !(index > 0 && Ops[index - 1].OpCode == OpCodes.Ldnull),
                loadAt, depth, (FieldAddress(field), field));

        private ProgramValue? LastStored(Func<int, bool> isStore, int loadAt, int depth, (Func<int, bool> IsAddress, string Local)? address = null)
        {
            var all = new List<int>();
            for (var i = 0; i < Ops.Count; i++)
                if (isStore(i)) all.Add(i);
            // A call its address is passed to after the stores the read can take (decision #793): what that call gave, or unknown.
            // A default set in place is one of its stores (decision #796): a local set only so (decimal x = default; then out x on a way) is read there too.
            if (address is var (isAddress, local) && (all.Any(store => Reaches(store, loadAt)) || AddressPasses(isAddress, loadAt).Any(pass => pass.Parameter == DefaultStore))
                && ThroughAddress(isAddress, all.Where(store => Reaches(store, loadAt)).ToList(), loadAt, depth, local) is { } through)
                return through;
            // A local a loop the read comes after changes (decision #422): every round's store, not one of them. A counter (num++ on a test of the
            // round) is the count of the items the test holds for; any other change is a value not followed, never the loop's last round alone.
            foreach (var (start, end) in _loopEnds.OrderBy(loop => loop.Key))
            {
                if (loadAt <= end || !all.Any(store => start <= store && store <= end) || all.Any(store => end < store && store < loadAt)) continue;
                return Counted(isStore, all, start, end, depth, address) ?? new UnknownValue("a local a loop changes");
            }
            // A store in a loop the read is in can come from an earlier round (a loop's counter): read only when the round itself stores it before the read
            // on every way (decision #368: Catastrophe's card, picked again each round); the stores before that one are overwritten there.
            var from = 0;
            foreach (var (start, end) in _loopEnds)
            {
                if (start > loadAt || loadAt > end || !all.Any(store => start <= store && store <= end)) continue;
                if (RoundStore(all, start, end, loadAt) is not { } round) return null;
                from = Math.Max(from, round);
            }
            var stores = all.Where(store => store >= from && store < loadAt).ToList();
            if (stores.Count == 0) return null;
            // The last store, when the code runs straight from it to the read (no jump on the way or into it: a temporary the compiler
            // reuses, an awaited result kept a moment), is the value.
            var lastStore = stores[^1];
            var straight = true;
            for (var i = lastStore; i < loadAt && straight; i++)
                straight = !Ops[i].IsBranch && !_jumpsTo.ContainsKey(i + 1);
            // Read once, from its own depth, as a local stored once is (decision #784): the same wherever it's read, so a local counted up in straight code
            // (a collection expression's index, Darv's num2++ eleven times) reads its last store whole, not one deeper per store.
            if (stores.Count == 1 || straight)
                return StoredRead(lastStore, depth) is { Start: >= 0 } only ? new StoredValue("", only.Value, Ops[lastStore].Offset) : null;
            return MergedLocal(stores, depth);
        }

        /// <summary>A local's stores merged where they meet (decision #776), by the stores: read once per reading (<see cref="MergedLocal"/>).</summary>
        private readonly Dictionary<string, ProgramValue?> _merges = new(StringComparer.Ordinal);
        private readonly HashSet<string> _mergesReading = new(StringComparer.Ordinal);

        /// <summary>
        /// A local stored on several ways, read where <paramref name="stores"/> (its stores the read can come from, in the code's order) meet: each store's
        /// value on the ways it's the last store made (no later one reached), a condition where every store is a true-or-false, else a
        /// <see cref="LocalWaysValue"/> named for the local and its last store (decision #776). Read once per reading for the same stores and kept, so a
        /// second read of the local where they meet is the same object (each later store reading the earlier merge again, Vulnerable's num, holds it once);
        /// inside a counter loop's round (LoopSum) it's read again, as a round reads its counter as its own. Null where a store isn't reached yet or can't
        /// be read, or the merge is being read already (a store whose value reads the same merge).
        /// </summary>
        private ProgramValue? MergedLocal(List<int> stores, int depth)
        {
            if (_round != null) return MergedLocalNow(stores, depth);
            var key = string.Join(",", stores);
            if (_context.ReadsEveryStoreAgain)
            {
                if (!_mergesReading.Add(key)) return null;
                try { return MergedLocalNow(stores, depth: -1); }
                finally { _mergesReading.Remove(key); }
            }
            if (_merges.TryGetValue(key, out var known))
            {
                _context.KeptReadUsed();
                return known;
            }
            if (!_mergesReading.Add(key)) return null;
            try
            {
                // Its own depth, as a local stored once is read (decision #774): the same wherever it's read.
                var merged = MergedLocalNow(stores, depth: -1);
                _merges[key] = merged;
                return merged;
            }
            finally
            {
                _mergesReading.Remove(key);
            }
        }

        private ProgramValue? MergedLocalNow(List<int> stores, int depth)
        {
            var value = ProgramCondition.Never;
            var later = ProgramCondition.Never;
            var ways = new List<(ProgramCondition When, ProgramValue Value)>();
            var truths = true;
            for (var storeIndex = stores.Count - 1; storeIndex >= 0; storeIndex--)
            {
                var store = stores[storeIndex];
                if (store >= _reached.Length || _reached[store] is not { } reached) return null;
                var stored = ReadBack(store, depth + 1);
                if (stored.Start < 0) return null;
                var last = reached.And(later.Not());
                later = later.Or(reached);
                if (last.IsNever) continue;
                ways.Insert(0, (last, stored.Value));
                if (AsCondition(stored.Value, $"{_site}:{Ops[store].Offset:X4}:stored") is { } holds) value = value.Or(last.And(holds));
                else truths = false;
            }
            if (truths) return new ConditionValue(value);
            // The local: its slot or its field, and where its last store before the read is.
            var lastStore = Ops[stores[^1]];
            return new LocalWaysValue($"{_site}:{lastStore.Member?.Name ?? "local" + lastStore.Slot}@{lastStore.Offset:X4}", ways);
        }

        /// <summary>
        /// A counter the foreach [<paramref name="start"/>, <paramref name="end"/>] adds to (decision #422: int num = 0; foreach (item in list) if (test)
        /// num++;), read after it: its value before the loop plus the count of the items the round's test holds for (Count(items, each =&gt; test)),
        /// times what each round adds. Null where it isn't one: a store not a constant added to the local itself, one in a loop inside it, different
        /// amounts added, a loop over no list it reads, no store before the loop.
        /// </summary>
        private ProgramValue? Counted(Func<int, bool> isStore, List<int> stores, int start, int end, int depth, (Func<int, bool> IsAddress, string Local)? address)
        {
            if (LoopItems(start) is not { } items || LoopEntry(start) is not { } entry) return null;
            var counted = ProgramCondition.Never;
            long added = 0;
            foreach (var store in stores.Where(store => start <= store && store <= end))
            {
                if (_loopEnds.Any(inner => start < inner.Key && inner.Key <= store && store <= inner.Value)) return null;
                if (store < 3 || Ops[store - 1].OpCode != OpCodes.Add || Ops[store - 2].Integer is not { } step || !Ops[store - 2].OpCode.Name!.StartsWith("ldc", StringComparison.Ordinal)) return null;
                // The add's other side reads the local itself (ldloc of its slot, or ldfld of the field it's kept in).
                if (CodeDecoder.Producer(Ops, store - 1, depth: 1, stop: at => _noise[at]) is not { } read || !ReadsWhatIsStored(read, store)) return null;
                if (added != 0 && added != step) return null;
                added = step;
                if (store >= _reached.Length || _reached[store] is not { } reached) return null;
                counted = counted.Or(reached.Without(entry));
            }
            // Its value as the loop is entered: read just before the loop's first instruction (the loop's own start counts as inside it), a default set in
            // place there (a decimal's = default) among its stores (decision #796).
            if (added == 0 || LastStored(isStore, start - 1, depth + 1, address) is not { } before) return null;
            // The round's item (each) is the lambda's parameter.
            var test = counted.Map(value => value is NamedValue { Name: "each" } ? new ParameterValue("each") : null);
            ProgramValue count = new QueryValue("Enumerable", "Count", null, new ProgramValue[] { items, new LambdaValue("each", test) }, "Int32");
            if (added != 1) count = new ArithmeticValue("mul", count, new ConstantValue(added));
            return (before is StoredValue stored ? stored.Value : before) is ConstantValue { Value: 0 } ? count : new ArithmeticValue("add", before, count);
        }

        /// <summary>
        /// A local a counter loop before the read at <paramref name="loadAt"/> adds to (decision #562: decimal num = 0; for (int i = 0; i &lt; n; i++)
        /// num += X(i), PoisonPower.CalculateTotalDamageNextTurn): what it held before the loop plus X for each round, the round's counter read in X as
        /// LoopSumValue.Round. The loop is a for: its entry jumps over the body to its test at the bottom, which compares its counter (a local, from a start,
        /// up by one each round: Counter) below a bound (blt) or up to it (ble). The local's one store in the loop is made on every round, in no loop inside
        /// it, of an add whose other side reads the local itself; nothing stores it between the loop and the read; the loop is inside no other. Null for
        /// anything else: the reader's other readings go on (decision #422's count over a foreach's items among them).
        /// </summary>
        private ProgramValue? LoopSum(int slot, int loadAt, int depth)
        {
            bool IsStore(int index) => Ops[index].Slot == slot && Ops[index].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal);
            foreach (var (start, end) in _loopEnds)
            {
                if (loadAt <= end) continue;
                var inside = Enumerable.Range(start, end - start + 1).Where(IsStore).ToList();
                if (inside.Count == 0) continue;
                if (inside is not [var store] || Enumerable.Range(end + 1, loadAt - end - 1).Any(IsStore)) return null;
                if (_loopEnds.Any(other => other.Key != start && (other.Key <= start && end <= other.Value || start < other.Key && other.Key <= store && store <= other.Value))) return null;
                if (store >= _reached.Length || _reached[store] is not { } reached || LoopEntry(start) is not { } entry || !reached.Without(entry).IsAlways) return null;
                var adding = Ops[store - 1];
                if (!(adding.OpCode == OpCodes.Add || adding.IsCall && adding.Member is { Name: "op_Addition", ParameterCount: 2 })) return null;
                if (CodeDecoder.Producer(Ops, store - 1, depth: 1, stop: at => _noise[at]) is not { } accumulated || !ReadsWhatIsStored(accumulated, store)) return null;
                // A for: its entry jumps over the body to the test at the bottom (a loop that may go round no times).
                if (start == 0 || Ops[start - 1].OpCode.FlowControl != FlowControl.Branch || Ops[start - 1].Targets.Count != 1) return null;
                var test = IndexOf(Ops[start - 1].Targets[0]);
                if (test <= start || test > end) return null;
                var jump = Ops[end].OpCode.Name!;
                var upTo = jump.StartsWith("ble", StringComparison.Ordinal);
                if (!upTo && !jump.StartsWith("blt", StringComparison.Ordinal)) return null;
                if (Counter(start, end) is not { Step: ConstantValue { Value: 1 }, Start: var from } || from is UnknownValue) return null;
                if (CodeDecoder.Producer(Ops, end, depth: 1, stop: at => _noise[at]) is not { } counterLoad || !Ops[counterLoad].OpCode.Name!.StartsWith("ldloc", StringComparison.Ordinal)
                    || Ops[counterLoad].Slot is not { } counterSlot)
                    return null;
                var increment = Enumerable.Range(start, end - start + 1).First(index => Ops[index].Slot == counterSlot && Ops[index].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal));
                var bound = ReadBack(end, depth + 1);
                if (bound.Start < 0) return null;
                var before = LastStored(IsStore, start - 1, depth + 1) switch
                {
                    StoredValue stored => stored.Value,
                    { } value => value,
                    null => DefaultBefore(slot, start) ? new ConstantValue(0) : null,
                };
                if (before == null) return null;
                var outer = _round;
                _round = (start, increment, counterSlot);
                ProgramValue term;
                try
                {
                    term = ReadBack(store - 1, depth + 1).Value;
                }
                finally
                {
                    _round = outer;
                }
                return new LoopSumValue(before, from, upTo ? new ArithmeticValue("add", bound.Value, new ConstantValue(1)) : bound.Value, term);
            }
            return null;
        }

        /// <summary>The local in <paramref name="slot"/> is set to its type's default before <paramref name="before"/> (ldloca slot; initobj T: decimal num = default).</summary>
        private bool DefaultBefore(int slot, int before)
        {
            for (var i = 1; i < before; i++)
                if (Ops[i].OpCode == OpCodes.Initobj && Ops[i - 1].OpCode.Name!.StartsWith("ldloca", StringComparison.Ordinal) && Ops[i - 1].Slot == slot) return true;
            return false;
        }

        /// <summary>
        /// A list kept in local <paramref name="slot"/> (stored at <paramref name="store"/>), read at <paramref name="read"/> after the code took items out
        /// of it (decision #422: list.RemoveAll(r =&gt; ...)): what's left, Where(list, r =&gt; !test) for each removal on the way. A removal in a loop the read
        /// isn't in takes out, over its rounds, every item its test holds for with any of the loop's items (Suck's RemoveAll of each pet's owner's
        /// result, the pet the lambda's capture of the round's item): Where(list, r =&gt; !Any(items, petHit =&gt; test)). A removal it can't read leaves
        /// the list unknown, never as it was.
        /// </summary>
        private ProgramValue WithRemovals(int slot, int store, int read, ProgramValue list, int depth)
        {
            for (var i = store + 1; i < read; i++)
            {
                if (!Ops[i].IsCall || Ops[i].Member is not { Name: "RemoveAll", HasThis: true, ParameterCount: 1 } removeAll || !removeAll.Namespace.StartsWith("System.Collections", StringComparison.Ordinal)) continue;
                if (CodeDecoder.Producer(Ops, i, depth: 1, stop: at => _noise[at]) is not { } receiver || !Ops[receiver].OpCode.Name!.StartsWith("ldloc", StringComparison.Ordinal) || Ops[receiver].Slot != slot) continue;
                if (ReadBack(i, depth + 1).Value is not LambdaValue removed) return new UnknownValue("a list the code took items out of");
                ProgramValue taken = new ConditionValue(removed.Body);
                // In a loop the read isn't in: once a round, with the round's item (a closure's field set to it each round) as the test's capture.
                var loops = _loopEnds.Where(loop => loop.Key <= i && i <= loop.Value && !(loop.Key <= read && read <= loop.Value)).ToList();
                if (loops.Count > 1) return new UnknownValue("a list the code took items out of");
                if (loops is [var (loopStart, loopEnd)])
                {
                    if (LoopItems(loopStart) is not { } items || RoundCapture(loopStart, loopEnd) is not { } capture) return new UnknownValue("a list the code took items out of");
                    var each = new LambdaValue(capture, removed.Body.Map(value => value is NamedValue { Name: var name } && name == capture ? new ParameterValue(capture) : null));
                    taken = new QueryValue("Enumerable", "Any", null, new ProgramValue[] { items, each }, "Boolean");
                }
                // What's kept: the items the removal's test doesn't hold for, the test at the removal's place (RemovedSite: what the write scan finds).
                var kept = ProgramCondition.Of(new ConditionLiteral($"{_site}:{Ops[i].Offset:X4}{RemovedSite}", taken, Holds: false));
                list = new QueryValue("Enumerable", "Where", null, new ProgramValue[] { list, new LambdaValue(removed.Parameter, kept) }, "IEnumerable`1");
            }
            return list;
        }

        /// <summary>The closure field the foreach [<paramref name="start"/>, <paramref name="end"/>] sets to its round's item (petHit = enumerator.Current), or null.</summary>
        private string? RoundCapture(int start, int end)
        {
            string? capture = null;
            for (var i = start; i <= end; i++)
            {
                if (Ops[i].OpCode != OpCodes.Stfld || Ops[i].Member is not { Kind: CodeMemberKind.Field } field || !field.DeclaringType.StartsWith("<>c__DisplayClass", StringComparison.Ordinal)) continue;
                if (i < 1 || Ops[i - 1].Member is not { IsEnumeratorCurrent: true } || capture != null) return null;
                capture = field.Name;
            }
            return capture;
        }

        /// <summary>The instruction at <paramref name="read"/> loads what the store at <paramref name="store"/> sets: the same local, or the same field.</summary>
        private bool ReadsWhatIsStored(int read, int store) =>
            Ops[store].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal)
                ? Ops[read].OpCode.Name!.StartsWith("ldloc", StringComparison.Ordinal) && !Ops[read].OpCode.Name!.StartsWith("ldloca", StringComparison.Ordinal) && Ops[read].Slot == Ops[store].Slot
                : Ops[read].OpCode == OpCodes.Ldfld && Ops[read].Member?.Name == Ops[store].Member?.Name;

        /// <summary>
        /// The last of <paramref name="stores"/> in the loop [<paramref name="start"/>, <paramref name="end"/>] that every round makes before the read at
        /// <paramref name="loadAt"/> (decision #368): reached whenever the loop is (its condition is the loop's entry's), not inside a loop of its own the
        /// read isn't in, and with no way into the loop landing between it and the read (a for's jump to its test at the bottom reads the value from before
        /// the round). Null when there's none: the read can see an earlier round's value.
        /// </summary>
        private int? RoundStore(List<int> stores, int start, int end, int loadAt)
        {
            if (LoopEntry(start) is not { } entry) return null;
            for (var index = stores.Count - 1; index >= 0; index--)
            {
                var store = stores[index];
                if (store < start || store >= loadAt) continue;
                if (store >= _reached.Length || _reached[store] is not { } reached || !reached.Without(entry).IsAlways) continue;
                if (_loopEnds.Any(loop => loop.Key <= store && store <= loop.Value && !(loop.Key <= loadAt && loadAt <= loop.Value))) continue;
                var enteredBetween = false;
                for (var landing = store + 1; landing <= loadAt && !enteredBetween; landing++)
                    enteredBetween = _jumpsTo.TryGetValue(landing, out var jumps) && jumps.Any(jump => jump < start || jump > end);
                return enteredBetween ? null : store;
            }
            return null;
        }

        /// <summary>
        /// A parameter the body sets before the read at <paramref name="loadAt"/> (a store <paramref name="isStore"/> finds): what the read gives on
        /// each way, the last store reached there or, where none is, the parameter as it was given (<paramref name="given"/>). Null when the body
        /// never sets it before the read; an unknown value when a store can't be read or one in a loop with the read can come from an earlier
        /// round, so a parameter set is never read as the one given.
        /// </summary>
        private ProgramValue? ParameterSet(Func<int, bool> isStore, ProgramValue given, int loadAt, int depth)
        {
            var stores = new List<int>();
            for (var i = 0; i < Ops.Count; i++)
            {
                // A store after the read reaches it only round a loop they're both in: one after it in straight code isn't asked (decision #779: asking it
                // read Ruined Helmet's modifiedAmount *= 2 back into itself, its value reading the parameter this asks about).
                var looped = _loopEnds.Any(loop => loop.Key <= loadAt && loadAt <= loop.Value && loop.Key <= i && i <= loop.Value);
                if (i >= loadAt && !looped || !isStore(i)) continue;
                if (looped) return new UnknownValue($"{given} set in a loop");
                stores.Add(i);
            }
            if (stores.Count == 0) return null;
            var later = ProgramCondition.Never;
            var ways = new List<(ProgramCondition When, ProgramValue Value)>();
            for (var storeIndex = stores.Count - 1; storeIndex >= 0; storeIndex--)
            {
                var store = stores[storeIndex];
                if (store >= _reached.Length || _reached[store] is not { } reached) return new UnknownValue($"{given} set");
                // A number's default set in place (initobj through its address: DefaultsThrough) stores 0.
                var stored = Ops[store].OpCode == OpCodes.Initobj ? (Value: (ProgramValue)new ConstantValue(0), Start: store) : ReadBack(store, depth + 1);
                if (stored.Start < 0) return new UnknownValue($"{given} set");
                var last = reached.And(later.Not());
                later = later.Or(reached);
                if (!last.IsNever) ways.Insert(0, (last, stored.Value));
            }
            var unset = later.Not();
            if (!unset.IsNever) ways.Add((unset, given));
            return ways.Count == 1 && ways[0].When.IsAlways ? ways[0].Value : new WaysValue(ways);
        }

        /// <summary>
        /// A struct local built in place once (ldloca slot; ...; call T::.ctor: Purity's CardSelectorPrefs): the constructor with its
        /// arguments; null otherwise. The properties the struct's own setters set on it after (decision #798: an object initializer's, Decisions,
        /// Decisions' PretendCardsCanBePlayed = true: ldloca slot; a value; call set_PretendCardsCanBePlayed) that can come before the read at
        /// <paramref name="loadAt"/> are read with it, each its last value (a <see cref="FieldsSetValue"/>). Unknown where one is set on a way the
        /// constructor isn't on, in a loop, or after the read, or where another method of the struct is called on it: that change isn't followed.
        /// </summary>
        private ProgramValue? BuiltOnce(int slot, int loadAt, int depth)
        {
            ProgramValue? built = null;
            var builtAt = -1;
            for (var i = 0; i < Ops.Count; i++)
            {
                if (Ops[i] is not { Member: { Name: ".ctor", HasThis: true } constructor } || Ops[i].OpCode != OpCodes.Call) continue;
                if (!OnLocalAddress(i, constructor, slot)) continue;
                if (built != null) return null;
                var arguments = ArgumentValues(i, constructor);
                built = new QueryValue(constructor.DeclaringType, ".ctor", null, arguments, constructor.DeclaringType);
                builtAt = i;
            }
            if (depth > 8 || built is not QueryValue { Type: var type }) return null;
            var fields = new List<(string Field, ProgramValue Value)>();
            var builtWhen = ReachedAt(builtAt)?.ToString();
            for (var i = 0; i < Ops.Count; i++)
            {
                if (i == builtAt || !Ops[i].IsCall || Ops[i].OpCode == OpCodes.Newobj || Ops[i].Member is not { HasThis: true } called || called.DeclaringType != type
                    || called.Name.StartsWith("get_", StringComparison.Ordinal) || !Reaches(i, loadAt) || !OnLocalAddress(i, called, slot)) continue;
                if (!called.Name.StartsWith("set_", StringComparison.Ordinal) || called.ParameterCount != 1)
                    return new UnknownValue($"a {type} its own {called.Name} changes");
                var property = called.Name[4..];
                if (i < builtAt || i > loadAt || ReachedAt(i)?.ToString() != builtWhen
                    || _loopEnds.Any(loop => loop.Key <= i && i <= loop.Value && !(loop.Key <= builtAt && builtAt <= loop.Value)))
                    return new UnknownValue($"a {type}'s {property} set on some of its ways");
                var value = ReadBack(i, depth + 1);
                if (value.Start < 0) return new UnknownValue($"a {type}'s {property}");
                fields.RemoveAll(set => set.Field == property);
                fields.Add((property, value.Value));
            }
            return fields.Count == 0 ? built : new FieldsSetValue(built, fields);
        }

        /// <summary>The call at <paramref name="call"/> is on local <paramref name="slot"/>'s address (ldloca slot, its receiver).</summary>
        private bool OnLocalAddress(int call, CodeMember called, int slot) =>
            CodeDecoder.Producer(Ops, call, called.ParameterCount) is { } receiver && Ops[receiver].Slot == slot
            && Ops[receiver].OpCode.Name!.StartsWith("ldloca", StringComparison.Ordinal);

        /// <summary>
        /// A local only a call fills, by its address (out var x: ldloca, or a state machine's field by ldflda), at the one place the code
        /// passes it: what the call gave back through that parameter (OutValue), where that call can come before the read at <paramref name="loadAt"/>
        /// (<see cref="Reaches"/>, decision #794: one after it in straight code, past a loop the read is in, is made after the read); null when it's passed
        /// more than once, not to a call, or after the read.
        /// </summary>
        private ProgramValue? PassedOut(Func<int, bool> isAddress, int loadAt, int depth)
        {
            int? address = null;
            for (var i = 0; i < Ops.Count; i++)
            {
                if (!isAddress(i)) continue;
                if (address != null) return null;
                address = i;
            }
            if (address is not { } at || depth > 8 || AddressArgument(at) is not var (call, parameter) || !Reaches(call, loadAt)) return null;
            return ReadBack(call + 1, depth + 1, merge: false) is { Start: >= 0 } made ? new OutValue(made.Value, parameter) : null;
        }

        /// <summary>
        /// The call whose argument the address at <paramref name="address"/> (ldloca, ldflda) is (out var x, ref x), with which parameter: the call can
        /// store there. Null where it's no call's argument (a struct's own method called on it: x.GetValueOrDefault()).
        /// </summary>
        private (int Call, int Parameter)? AddressArgument(int address)
        {
            for (var call = address + 1; call < Ops.Count && call <= address + 12; call++)
            {
                if (!Ops[call].IsCall || Ops[call].Member is not { Kind: CodeMemberKind.Method } member) continue;
                for (var parameter = 0; parameter < member.ParameterCount; parameter++)
                    if (CodeDecoder.Producer(Ops, call, CodeDecoder.ArgumentDepth(member, parameter), stop: index => _noise[index]) == address) return (call, parameter);
            }
            return null;
        }

        /// <summary>The code runs straight from <paramref name="from"/> to <paramref name="to"/>: no jump on the way, and none landing inside it.</summary>
        private bool RunsStraight(int from, int to)
        {
            for (var i = from; i < to; i++)
                if (Ops[i].IsBranch || _jumpsTo.ContainsKey(i + 1)) return false;
            return true;
        }

        /// <summary>
        /// The calls a local's or field's address is passed to (<paramref name="isAddress"/>: out var x, ref x) that can come before a read at
        /// <paramref name="loadAt"/> (<see cref="Reaches"/>), with the parameter each passes it as: each can leave there what the read gets (decision #793).
        /// </summary>
        private List<(int Call, int Parameter)> AddressPasses(Func<int, bool> isAddress, int loadAt)
        {
            var passes = new List<(int Call, int Parameter)>();
            foreach (var (address, call, parameter) in Addresses())
                if (isAddress(address) && Reaches(call, loadAt)) passes.Add((call, parameter));
            return passes;
        }

        /// <summary>
        /// Every address (ldloca, ldflda) the method passes to a call, with the call and the parameter, and every one set to its type's default in place
        /// (ldloca x; initobj T: decimal x = default), with the initobj as its call and <see cref="DefaultStore"/> as its parameter (decision #796): a store
        /// of that default, which a read after it gets as it gets a store's. Found once, asked at every read.
        /// </summary>
        private List<(int Address, int Call, int Parameter)>? _addresses;

        /// <summary>The parameter an address set to its type's default in place (initobj) is listed with: no call's.</summary>
        private const int DefaultStore = -1;

        /// <summary>
        /// The parameter an address a struct is built on in place is listed with (ldloca x; its arguments; call T::.ctor: <c>var x = new decimal(start)</c>):
        /// the constructor's receiver, no parameter of it (decision #800).
        /// </summary>
        private const int BuiltStore = -2;

        private List<(int Address, int Call, int Parameter)> Addresses()
        {
            if (_addresses != null) return _addresses;
            var found = new List<(int Address, int Call, int Parameter)>();
            for (var i = 0; i < Ops.Count; i++)
            {
                if (Ops[i].OpCode != OpCodes.Ldflda && !Ops[i].OpCode.Name!.StartsWith("ldloca", StringComparison.Ordinal)) continue;
                if (i + 1 < Ops.Count && Ops[i + 1].OpCode == OpCodes.Initobj)
                {
                    if (IsDefaultStore(i + 1)) found.Add((i, i + 1, DefaultStore));
                }
                else if (BuiltOn(i) is { } constructor) found.Add((i, constructor, BuiltStore));
                else if (AddressArgument(i) is var (call, parameter)) found.Add((i, call, parameter));
            }
            return _addresses = found;
        }

        /// <summary>
        /// The constructor that builds a struct in place on the address at <paramref name="address"/> (ldloca x or ldflda f; its arguments; call T::.ctor, the
        /// address its receiver): a store of what it builds (decision #800), as a default set in place is (#796). Null where the address is no constructor's
        /// receiver.
        /// </summary>
        private int? BuiltOn(int address)
        {
            for (var call = address + 1; call < Ops.Count && call <= address + 12; call++)
                if (Ops[call].OpCode == OpCodes.Call && Ops[call].Member is { Name: ".ctor", HasThis: true } constructor
                    && CodeDecoder.Producer(Ops, call, constructor.ParameterCount, stop: index => _noise[index]) == address)
                    return call;
            return null;
        }

        /// <summary>
        /// What the constructor at <paramref name="call"/> builds in place on the address <paramref name="isAddress"/> finds (<see cref="BuiltStore"/>): the
        /// constructor with its arguments, as <see cref="BuiltOnce"/> reads a struct built once; unknown where the struct's own method or setter is called on
        /// that address anywhere in the method (decision #798's properties set after it's made aren't followed through a store's ways).
        /// </summary>
        private ProgramValue BuiltValue(int call, Func<int, bool> isAddress)
        {
            var constructor = Ops[call].Member!;
            for (var i = 0; i < Ops.Count; i++)
                if (Ops[i].IsCall && Ops[i].OpCode != OpCodes.Newobj && Ops[i].Member is { HasThis: true } called && called.DeclaringType == constructor.DeclaringType
                    && called.Name != ".ctor" && !called.Name.StartsWith("get_", StringComparison.Ordinal)
                    && CodeDecoder.Producer(Ops, i, called.ParameterCount) is { } receiver && isAddress(receiver))
                    return new UnknownValue($"a {constructor.DeclaringType} its own {called.Name} changes");
            return new QueryValue(constructor.DeclaringType, ".ctor", null, ArgumentValues(call, constructor), constructor.DeclaringType);
        }

        /// <summary>
        /// The instruction at <paramref name="index"/> sets a local or a field to its type's default in place (ldloca x or ldflda f; initobj T): a store of it
        /// (decision #796). Not a nullable made with no value and read at once (ldloca x; initobj Nullable&lt;T&gt;; ldloc x: a ?. chain's null way, a temporary
        /// read where it's made: ReadBackNow's own case), whose default no other read gets.
        /// </summary>
        private bool IsDefaultStore(int index)
        {
            if (index < 1 || Ops[index].OpCode != OpCodes.Initobj) return false;
            var address = Ops[index - 1];
            if (address.OpCode != OpCodes.Ldflda && !address.OpCode.Name!.StartsWith("ldloca", StringComparison.Ordinal)) return false;
            return !(Ops[index].Member is { Name: "Nullable`1" } && index + 1 < Ops.Count && address.Slot is { } slot && Ops[index + 1].Slot == slot
                && Ops[index + 1].OpCode.Name!.StartsWith("ldloc", StringComparison.Ordinal) && !Ops[index + 1].OpCode.Name!.StartsWith("ldloca", StringComparison.Ordinal)
                && !_jumpsTo.ContainsKey(index) && !_jumpsTo.ContainsKey(index + 1));
        }

        /// <summary>
        /// The default of the type an initobj at <paramref name="initobj"/> sets in place: 0 for a number or a true-or-false (decimal, int, bool...), null for
        /// a nullable; any other struct's is unknown (its fields aren't followed apart).
        /// </summary>
        private ProgramValue DefaultOf(int initobj) => Ops[initobj].Member?.Name switch
        {
            "Decimal" or "Int32" or "Int64" or "Int16" or "Byte" or "SByte" or "UInt32" or "UInt64" or "UInt16" or "Boolean" or "Char" or "Single" or "Double" => new ConstantValue(0),
            "Nullable`1" => NullValue.Instance,
            var type => new UnknownValue($"a {type} set to its default"),
        };

        /// <summary>
        /// What a read at <paramref name="loadAt"/> gets where a call its local's or field's address is passed to (<see cref="AddressPasses"/>) can come before
        /// it (decision #793: int x = 0; int.TryParse(text, out x); return x is what TryParse gave, never 0). Each such call is a store of the local, of what the
        /// call gave back through that parameter (an <see cref="OutValue"/>), beside its own <paramref name="stores"/>: null where no call can, or where the last
        /// of them before the read is a store the code runs straight from to the read (the stores' own reading is the value); that call's OutValue where it's a
        /// call; else each way's last one, merged where they meet as a local's stores are (<see cref="LocalWaysValue"/> named <paramref name="local"/>). Unknown
        /// where a call is in a loop the read is in or comes after with no store between, or a store is in a loop the read is in and after the read with no
        /// store of the round's own before it (decision #797): a round's value isn't followed apart. A default set in place
        /// (<see cref="DefaultStore"/>, decision #796) is a store of that default (<see cref="DefaultOf"/>), the same every round.
        /// </summary>
        private ProgramValue? ThroughAddress(Func<int, bool> isAddress, IReadOnlyCollection<int> stores, int loadAt, int depth, string local)
        {
            var passes = AddressPasses(isAddress, loadAt);
            if (passes.Count == 0) return null;
            var parameters = passes.ToDictionary(pass => pass.Call, pass => pass.Parameter);
            var before = stores.Where(store => store < loadAt).Concat(passes.Select(pass => pass.Call).Where(call => call < loadAt)).Distinct().Order().ToList();
            if (before.Count > 0 && RunsStraight(before[^1], loadAt))
                return parameters.TryGetValue(before[^1], out var straightParameter) ? Given(before[^1], straightParameter) : null;
            const string looped = "a local a call in a loop changes through its address";
            // A default set in place is the same every round (decision #796): only a call's value can differ from round to round.
            var calls = passes.Where(pass => pass.Parameter != DefaultStore).ToList();
            // With only defaults set in place, a store in a loop the read is in, or in one it comes after with nothing set between, is the loop's to read
            // (LastStored: a round's own store, a count over the loop's items, else unknown), never one way's last store.
            if (calls.Count == 0 && stores.Any(store => _loopEnds.Any(loop => loop.Key <= store && store <= loop.Value
                    && (loop.Key <= loadAt && loadAt <= loop.Value || loop.Value < loadAt && !before.Any(position => loop.Value < position)))))
                return null;
            foreach (var (start, end) in _loopEnds)
            {
                // A store in a loop the read is in, made after the read (decision #797: #787's rule, for a round): the first round reads what came before the
                // loop, a later one what an earlier round stored, so neither alone, unless the round itself stores it before the read on every way.
                if (start <= loadAt && loadAt <= end && stores.Any(store => loadAt < store && store <= end) && RoundStore(stores.ToList(), start, end, loadAt) == null)
                    return new UnknownValue("a local stored later in the round that reads it");
                if (start <= loadAt && loadAt <= end && calls.Any(pass => start <= pass.Call && pass.Call <= end)) return new UnknownValue(looped);
                if (end < loadAt && calls.Any(pass => start <= pass.Call && pass.Call <= end) && !before.Any(position => end < position)) return new UnknownValue(looped);
            }
            if (before.Count == 0) return calls.Count == 0 ? null : new UnknownValue(looped);
            var later = ProgramCondition.Never;
            var ways = new List<(ProgramCondition When, ProgramValue Value)>();
            for (var index = before.Count - 1; index >= 0; index--)
            {
                var position = before[index];
                if (position >= _reached.Length || _reached[position] is not { } reached) return new UnknownValue(looped);
                var last = reached.And(later.Not());
                later = later.Or(reached);
                if (last.IsNever) continue;
                var value = parameters.TryGetValue(position, out var parameter) ? Given(position, parameter) : ReadBack(position, depth + 1) is { Start: >= 0 } stored ? stored.Value : null;
                if (value == null) return new UnknownValue(looped);
                ways.Insert(0, (last, value));
            }
            if (ways is [var only] && only.When.IsAlways) return only.Value;
            return new LocalWaysValue($"{_site}:{local}@{Ops[before[^1]].Offset:X4}", ways);

            ProgramValue Given(int call, int parameter) =>
                parameter == DefaultStore ? DefaultOf(call)
                : parameter == BuiltStore ? BuiltValue(call, isAddress)
                : depth <= 8 && ReadBack(call + 1, depth + 1, merge: false) is { Start: >= 0 } made ? new OutValue(made.Value, parameter) : new UnknownValue("a value a call gave through its address");
        }

        private Func<int, bool> LocalAddress(int slot) => index => Ops[index].Slot == slot && Ops[index].OpCode.Name!.StartsWith("ldloca", StringComparison.Ordinal);

        private Func<int, bool> FieldAddress(string field) => index => Ops[index].OpCode == OpCodes.Ldflda && Ops[index].Member?.Name == field;

        /// <summary>What a local stored once was given at its store, read once per store (decision #774); null where it's being read already (a store whose value reads the local itself).</summary>
        private readonly Dictionary<int, (ProgramValue Value, int Start)> _storedReads = new();
        private readonly HashSet<int> _storesReading = new();

        /// <summary>
        /// The value stored at <paramref name="store"/>, the one store of a local (decision #774): what it was given there, the same wherever the local is
        /// read, so read once, its own depth from there (a chain of locals each stored once, Scroll Boxes' cardPool under its options under its lists, reads
        /// to its end). A store whose value reads the same local again is unknown there. Inside a counter loop's round (LoopSum) it's read as before, at the
        /// read's depth: a round reads its counter as its own.
        /// </summary>
        private (ProgramValue Value, int Start) StoredRead(int store, int depth)
        {
            if (_round != null) return ReadBack(store, depth + 1);
            if (_context.ReadsEveryStoreAgain) return ReadAgain(store);
            if (_storedReads.TryGetValue(store, out var known))
            {
                _context.KeptReadUsed();
                return known;
            }
            if (!_storesReading.Add(store)) return (new UnknownValue("value"), -1);
            try
            {
                var read = ReadBack(store, depth: 0);
                _storedReads[store] = read;
                return read;
            }
            finally
            {
                _storesReading.Remove(store);
            }
        }

        /// <summary>
        /// The store at <paramref name="store"/> can be what a read at <paramref name="loadAt"/> gets: it comes before the read, or the two are in one loop (a
        /// later store made in an earlier round). One after the read in straight code is made after it (decision #787).
        /// </summary>
        private bool Reaches(int store, int loadAt) =>
            store < loadAt || _loopEnds.Any(loop => loop.Key <= loadAt && loadAt <= loop.Value && loop.Key <= store && store <= loop.Value);

        /// <summary>
        /// A local's or field's one store at <paramref name="store"/> reaches the read at <paramref name="loadAt"/> only from an earlier round: it's after the read
        /// in a loop they're both in, and a way into that loop runs to the read without it (decision #800, #797's rule for a store the reader counts alone). The
        /// first round reads what was there before the loop, which no store the reader counts set (a struct's fields set one by one), so the store isn't what
        /// every round reads. Not where every way into the loop lands past the read and runs straight to the store (<c>while ((x = Next()) &gt; 0)</c>: the
        /// condition's store, made before the body's first read); a resume after an await or a yield (the state machine's dispatch) isn't a way in, as the
        /// compiler lands each where its round suspended (<see cref="DispatchesIntoLoops"/>, held by StateMachineResumeTests: decision #803).
        /// </summary>
        private bool FirstRoundMissesStore(int store, int loadAt)
        {
            if (store < loadAt) return false;
            foreach (var (start, end) in _loopEnds)
            {
                if (start > loadAt || loadAt > end || start > store || store > end) continue;
                if (start == 0 || Ops[start - 1].OpCode.FlowControl is not (FlowControl.Branch or FlowControl.Return or FlowControl.Throw)) return true;
                for (var landing = start; landing <= end; landing++)
                    if (_jumpsTo.TryGetValue(landing, out var jumps) && jumps.Any(jump => (jump < start || jump > end) && !_dispatch.Contains(jump))
                        && (landing <= loadAt || landing > store || !RunsStraight(landing, store)))
                        return true;
            }
            return false;
        }

        /// <summary>
        /// The state dispatch's jumps into a loop from outside it, which <see cref="FirstRoundMissesStore"/> takes as no way in: each lands at an await's
        /// resume (between the await's IsCompleted test and the GetResult it resumes at: the round that suspended there had come in by the loop's own way) or
        /// at a try block's own dispatch (the outer one lands at the try's start, the try's goes on to the resume). How many land so, and each that lands
        /// anywhere else (by offset): a compiler that builds its state machines another way, whose resume could be a round's first way in.
        /// </summary>
        public (int AtResumes, IReadOnlyList<(int Jump, int Landing)> Elsewhere) DispatchesIntoLoops()
        {
            var atResumes = 0;
            var elsewhere = new List<(int Jump, int Landing)>();
            foreach (var jump in _dispatch.Order())
                foreach (var target in Ops[jump].Targets)
                {
                    var landing = IndexOf(target);
                    if (!_loopEnds.Any(loop => loop.Key <= landing && landing <= loop.Value && (jump < loop.Key || jump > loop.Value))) continue;
                    var atResume = _awaitJumps.Any(awaited => awaited.Key < landing && landing <= awaited.Value) || AfterSuspend(landing);
                    var atDispatch = _dispatch.Any(inner => inner >= landing && inner - landing <= 5 && Enumerable.Range(landing, inner - landing).All(between => !Ops[between].IsBranch));
                    if (atResume || atDispatch) atResumes++;
                    else elsewhere.Add((Ops[jump].Offset, landing < Ops.Count ? Ops[landing].Offset : -1));
                }
            return (atResumes, elsewhere);
        }

        /// <summary>
        /// The instruction at <paramref name="landing"/> comes right after a suspend: MoveNext left (leave, ret) just after storing the state it resumes at
        /// (an await's: <c>stfld &lt;&gt;1__state; ... AwaitUnsafeOnCompleted; leave</c>; a yield's: <c>stfld &lt;&gt;2__current; stfld &lt;&gt;1__state; ldc.i4.1; ret</c>).
        /// </summary>
        private bool AfterSuspend(int landing)
        {
            if (landing < 1 || landing >= Ops.Count || Ops[landing - 1].OpCode.FlowControl is not (FlowControl.Branch or FlowControl.Return)
                || Ops[landing - 1].OpCode.Name!.StartsWith("br", StringComparison.Ordinal)) return false;
            for (var back = landing - 2; back >= 0 && back >= landing - 12; back--)
                if (Ops[back] is { Member.Name: "<>1__state" } store && store.OpCode == OpCodes.Stfld) return true;
            return false;
        }

        /// <summary>
        /// A store's value read again, not kept (ReadingContext.ReadsEveryStoreAgain: the check that a store reads the same wherever it's read, decision #787), from
        /// its own depth as a kept read is; a store whose value reads itself is unknown there, as a kept read's is.
        /// </summary>
        private (ProgramValue Value, int Start) ReadAgain(int store)
        {
            if (!_storesReading.Add(store)) return (new UnknownValue("value"), -1);
            try { return ReadBack(store, depth: 0); }
            finally { _storesReading.Remove(store); }
        }

        /// <summary>
        /// The one instruction that stores local <paramref name="slot"/>, when only one does (else null: which value is meant isn't straight). A default set in
        /// place (ldloca; initobj: <see cref="IsDefaultStore"/>) is a store too (decision #796): a local set so is never stored once.
        /// </summary>
        private int? StoredOnce(int slot)
        {
            int? found = null;
            for (var i = 0; i < Ops.Count; i++)
            {
                if (IsDefaultStore(i) && Ops[i - 1].Slot == slot && Ops[i - 1].OpCode.Name!.StartsWith("ldloca", StringComparison.Ordinal)) return null;
                if (Ops[i].Slot != slot || !Ops[i].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal)) continue;
                if (found != null) return null;
                found = i;
            }
            return found;
        }

        /// <summary>
        /// The name a state machine's or a closure's field is read by: a parameter it keeps, by the name the method it's a parameter of reads it by (decision
        /// #863, after #862's CardPlay by its type: an override's parameter by its root's name, another mod's OnPlay(..., CardPlay play) as cardPlay, a
        /// power's AfterDamageReceived(..., Creature? attacker, ...) as dealer); any other field by its own name.
        /// </summary>
        private string ParameterFieldName(CodeMember field) =>
            !field.Name.StartsWith('<') && _method?.DeclaringType is { } reading && KeptParameterName(reading, field.DeclaringType, field.Name) is { } kept
                ? kept
                : FieldName(field.Name);

        /// <summary>"&lt;&gt;4__this" is the card; "&lt;target&gt;5__2" is the local "target"; a parameter keeps its name.</summary>
        private static string FieldName(string field)
        {
            if (field == "<>4__this") return "this";
            if (field.StartsWith('<') && field.IndexOf('>') is var close and > 1) return field[1..close];
            return field;
        }
    }
}