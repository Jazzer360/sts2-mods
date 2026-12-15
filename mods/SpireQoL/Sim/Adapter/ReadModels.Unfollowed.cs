using System.Collections.Concurrent;
using System.Reflection;
using SpireQoL.Procs.Programs;

namespace SpireQoL.Sim;

/// <summary>
/// What a projection's skipped commands set off (decision #867): a projection goes past a body whose commands change only what it doesn't follow
/// (decision #308: CardCmd.Exhaust, CardPileCmd.Draw, CreatureCmd.GainBlock...), but each of those commands tells the board's listeners (Hook.AfterCardExhausted),
/// and a listener's answer may change what it follows (Charon's Ashes' damage to every enemy). Read from the game's code: the hooks each command tells, and
/// every listener of them with what its own code there does.
/// </summary>
public static partial class ReadModels
{
    private const string CommandsNamespace = "MegaCrit.Sts2.Core.Commands";

    private static readonly ConcurrentDictionary<MethodBase, IReadOnlyList<string>?> HooksToldCache = new();

    /// <summary>
    /// The listeners' hooks a command of the game's sets off (CardCmd.Exhaust: AfterCardExhausted, and AfterCardChangedPiles through CardPileCmd.Add),
    /// read from its code: each static method of the game's Hook class it awaits, by the model method that hook calls on every listener (read from the
    /// Hook method's own code), and the same for every command it calls in turn (its own helpers, lambdas and async bodies, and the game's other
    /// commands). Null when some of that code can't be read: what it sets off isn't known.
    /// </summary>
    internal static IReadOnlyList<string>? HooksTold(Assembly game, CodeMember command, Func<MethodBase, List<CodeOp>> read) =>
        CommandTypes(game).TryGetValue(command.DeclaringType, out var declaring)
        && ProgramReader.Called(declaring.SelectMany(type => type.GetMethods(AllMembers)).ToList(), command) is { } method
            ? HooksTold(game, method, read)
            : null;

    /// <summary>The listeners' hooks the command <paramref name="method"/> sets off (as above).</summary>
    internal static IReadOnlyList<string>? HooksTold(Assembly game, MethodBase method, Func<MethodBase, List<CodeOp>> read) => HooksToldCache.GetOrAdd(method, start =>
    {
        var told = new SortedSet<string>(StringComparer.Ordinal);
        var readable = true;
        var seen = new HashSet<MethodBase>();
        var commands = CommandTypes(game);
        void Walk(MethodBase body, int depth)
        {
            if (!seen.Add(body)) return;
            if (depth > 8) { readable = false; return; }
            List<CodeOp> code;
            try { code = read(ProgramReader.BodyOf(body)); }
            catch { readable = false; return; }
            foreach (var instruction in code)
            {
                if (instruction.Member is not { Kind: CodeMemberKind.Method } member) continue;
                if (ProgramReader.IsHookTold(member))
                {
                    if (ListenerHooks(game, member, read) is { } hooks) told.UnionWith(hooks);
                    else readable = false;
                    continue;
                }
                if (member.Namespace != CommandsNamespace || !commands.TryGetValue(member.DeclaringType, out var types)) continue;
                if (ProgramReader.Called(types.SelectMany(type => type.GetMethods(AllMembers)).ToList(), member) is { } called) Walk(called, depth + 1);
                else if (member.Name != ".ctor") readable = false;
            }
        }
        Walk(start, depth: 0);
        return readable ? told.ToList() : null;
    });

    private static readonly ConcurrentDictionary<Assembly, Dictionary<string, List<Type>>> CommandTypesCache = new();

    /// <summary>The game's command classes and the types nested in them (their lambdas' and async bodies'), by simple name.</summary>
    private static Dictionary<string, List<Type>> CommandTypes(Assembly game) => CommandTypesCache.GetOrAdd(game, assembly =>
    {
        var byName = new Dictionary<string, List<Type>>(StringComparer.Ordinal);
        foreach (var type in GameTypes(assembly).Where(type => type.Namespace == CommandsNamespace))
        {
            if (!byName.TryGetValue(type.Name, out var list)) byName[type.Name] = list = new List<Type>();
            list.Add(type);
        }
        return byName;
    });

    private static Type[] GameTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException exception) { return exception.Types.Where(type => type != null).ToArray()!; }
    }

    private static readonly ConcurrentDictionary<(Assembly Game, string Hook), IReadOnlyList<string>?> ListenerHooksCache = new();

    /// <summary>
    /// The model methods a Hook method of the game's calls on its listeners (Hook.AfterCardDrawn: AfterCardDrawnEarly, AfterCardDrawn): the virtual
    /// methods of AbstractModel its code calls on an instance. Null when its code can't be read.
    /// </summary>
    private static IReadOnlyList<string>? ListenerHooks(Assembly game, CodeMember hook, Func<MethodBase, List<CodeOp>> read) =>
        ListenerHooksCache.GetOrAdd((game, hook.Name + "/" + hook.ParameterCount + "/" + string.Join(",", hook.ParameterTypes)), _ =>
        {
            var hookType = game.GetType(hook.Namespace + "." + hook.DeclaringType);
            var model = game.GetType("MegaCrit.Sts2.Core.Models.AbstractModel");
            if (hookType == null || model == null || ProgramReader.Called(hookType.GetMethods(AllMembers), hook) is not { } method) return null;
            try
            {
                var virtuals = model.GetMethods(AllMembers).Where(each => each.IsVirtual).Select(each => each.Name).ToHashSet(StringComparer.Ordinal);
                return read(ProgramReader.BodyOf(method))
                    .Where(call => call.IsCall && call.Member is { DeclaringType: "AbstractModel", HasThis: true } && virtuals.Contains(call.Member.Name))
                    .Select(call => call.Member!.Name).Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToList();
            }
            catch { return null; }
        });

    /// <summary>The running game's skip listening (decision #867), for SimModels (on a worker, with the models).</summary>
    public static SkipListening Listening() => Listening(Diagnostics.CoverageLedger.ModelTypes(), RuntimeCode.Read);

    /// <summary>
    /// What a projection's skipped commands can set off on <paramref name="types"/>' board (decision #867): the hooks of the players' hand's draw
    /// (the commands CombatManager.SetupPlayerTurn calls that a projection doesn't follow: its CardPileCmd.Draw), and every power's, relic's and monster's
    /// class that answers a hook any command a projection goes past sets off (every public command of CommandClassesForecastIgnores, the creature
    /// commands it ignores, a power's command on itself: PowerCmd's with one parameter), closed over what each one's code there sets off in turn. A class
    /// is listed where its code there may change what a projection follows (SkipListener.Follows) or sets off more; one whose code there does neither
    /// isn't. Its leading guard (HookReader.Guard) says whose events it hears.
    /// </summary>
    public static SkipListening Listening(IEnumerable<Type> types, Func<MethodBase, List<CodeOp>> read) => Listen(types.ToList(), read).Listening;

    /// <summary>
    /// The listening (above) and every hook it closed over: the hooks a projection's skipped commands, and the listeners they tell, can set off
    /// (OtherListeners asks the board's other models about them).
    /// </summary>
    private static (SkipListening Listening, IReadOnlySet<string> Heard) Listen(List<Type> all, Func<MethodBase, List<CodeOp>> read)
    {
        if (all.Count == 0) return (Sim.SkipListening.None, new HashSet<string>());
        var game = all[0].Assembly;
        var gameTypes = GameTypes(game);
        var drawTells = new SortedSet<string>(StringComparer.Ordinal);
        var setup = gameTypes.FirstOrDefault(type => type is { Name: "CombatManager", Namespace: "MegaCrit.Sts2.Core.Combat" })?.GetMethods(AllMembers)
            .FirstOrDefault(method => method.Name == "SetupPlayerTurn");
        if (setup == null) drawTells.Add(Sim.SkipListening.NotRead);
        else
        {
            try
            {
                var commands = read(ProgramReader.BodyOf(setup)).Select(instruction => instruction.Member)
                    .Where(member => member is { Kind: CodeMemberKind.Method } && ProgramReader.IsCommand(member) && ProjectionIgnores(member)).Select(member => member!).Distinct().ToList();
                drawTells.UnionWith(ForecastTells(game, commands, read));
            }
            catch { drawTells.Add(Sim.SkipListening.NotRead); }
        }
        // Every hook a command a projection goes past can set off.
        var start = new SortedSet<string>(drawTells, StringComparer.Ordinal);
        var commandTypes = CommandTypes(game);
        foreach (var (name, commandClasses) in commandTypes)
            foreach (var method in commandClasses.Where(type => !type.IsNested).SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)))
            {
                var ignored = CommandClassesForecastIgnores.Contains(name) || name == "CreatureCmd" && CreatureCommandsForecastIgnores.Contains(method.Name)
                    || name == "PowerCmd" && method.GetParameters().Length == 1;
                if (!ignored || method.Name.Contains("Play", StringComparison.Ordinal) || !method.ReturnType.Name.StartsWith("Task", StringComparison.Ordinal)) continue;
                if (HooksTold(game, method, read) is { } hooks) start.UnionWith(hooks);
            }
        start.Remove(Sim.SkipListening.NotRead);
        var listeners = new List<SkipListener>();
        var classes = HookReader.Powers(all).Concat(HookReader.Relics(all)).Select(type => (Type: type, Hooks: HookReader.RunHooks(type).Select(hook => hook.Name).ToHashSet(StringComparer.Ordinal)))
            .Concat(MonsterCode.Monsters(all).Where(type => !type.IsAbstract).Select(type => (Type: type, Hooks: MonsterCode.Hooks(type).Select(hook => hook.Name).ToHashSet(StringComparer.Ordinal))))
            .OrderBy(entry => entry.Type.Name, StringComparer.Ordinal).ToList();
        var done = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>(start);
        while (queue.Count > 0)
        {
            var hook = queue.Dequeue();
            if (!done.Add(hook)) continue;
            foreach (var (type, hooks) in classes)
            {
                if (!hooks.Contains(hook)) continue;
                var listener = Listener(type, hook, read);
                if (listener.Follows || listener.Tells is { Count: > 0 }) listeners.Add(listener);
                foreach (var next in listener.Tells ?? Array.Empty<string>()) if (next != Sim.SkipListening.NotRead) queue.Enqueue(next);
            }
        }
        return (new SkipListening(drawTells.ToList(), listeners), done);
    }

    /// <summary>
    /// The listeners among the game's other models (decision #872): a card in a pile, a potion, an orb, an enchantment, an affliction, a modifier, whose
    /// code answers a hook a projection's skipped commands can set off (Listen's closure) and there may change what a projection follows or sets off
    /// more. SimEngine.SkipHeard asks only the board's powers, relics and monsters (the classes the simulator holds by name), so each of these is
    /// either reviewed (OtherListenersReviewed: why its answer changes nothing a projection follows) or a gap; the catalog tests hold the line.
    /// </summary>
    public static IReadOnlyList<SkipListener> OtherListeners(IEnumerable<Type> types, Func<MethodBase, List<CodeOp>> read)
    {
        var all = types.ToList();
        var heard = Listen(all, read).Heard;
        var held = HookReader.Powers(all).Concat(HookReader.Relics(all)).Concat(MonsterCode.Monsters(all)).ToHashSet();
        var cards = HookReader.Cards(all).ToHashSet();
        var found = new List<SkipListener>();
        foreach (var type in all.Where(type => !type.IsAbstract && !held.Contains(type)).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            var hooks = (cards.Contains(type) ? HookReader.CardHooks(type) : HookReader.RunHooks(type)).Select(hook => hook.Name).Where(heard.Contains).Distinct(StringComparer.Ordinal);
            foreach (var hook in hooks.OrderBy(name => name, StringComparer.Ordinal))
            {
                var listener = Listener(type, hook, read);
                if (listener.Follows || listener.Tells is { Count: > 0 }) found.Add(listener);
            }
        }
        return found;
    }

    /// <summary>
    /// The other models' listeners (OtherListeners) reviewed from their code, by "Class.Hook", with why what each does there as a projection goes past the
    /// command it hears changes nothing a projection follows (decision #872). A new one the game adds fails the catalog tests until it's reviewed or
    /// modelled.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> OtherListenersReviewed = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["DrumOfBattle.AfterCardExhausted"] = "acts only on its own exhaust (card == this), which a projection goes past only as a pick from the hand it leaves out "
            + "exhausts it (Toasty Mittens', Tyranny's); then it gains its owner energy (PlayerCmd.GainEnergy, which a projection goes past), whose "
            + "AfterModifyingEnergyGain no power, relic or monster answers with anything a projection follows",
        ["Hoarder.AfterCardChangedPiles"] = "acts only on a card added from no pile to the run's deck (oldPileType None, pile Deck); a projection's skipped commands "
            + "move cards between the fight's piles, never into the deck",
        ["Murderous.AfterCreatureAddedToCombat"] = "acts only on a creature added on the enemies' side; the only creatures a projection's skipped commands add are "
            + "players' pets (PlayerCmd.AddPet)",
        ["VantomDominion.AfterCreatureAddedToCombat"] = "acts only on a creature added on the enemies' side; the only creatures a projection's skipped commands add are "
            + "players' pets (PlayerCmd.AddPet)",
    };

    /// <summary>What <paramref name="type"/>'s code does as it hears <paramref name="hook"/> (SkipListener), read from that code.</summary>
    internal static SkipListener Listener(Type type, string hook, Func<MethodBase, List<CodeOp>> read)
    {
        var commands = ForecastCommands(type, new[] { hook }, read);
        HookValue? guard;
        try { guard = HookReader.Guard(type, hook, read); }
        catch { guard = null; }
        var facts = new HashSet<HookFact>();
        var refused = new HashSet<HookFact>();
        if (guard != null) RequiredFacts(guard, facts, refused);
        return new SkipListener(type.Name, hook)
        {
            Follows = commands == null,
            OwnersOnly = facts.Overlaps(OwnersFacts),
            OnlyItsOwn = facts.Contains(HookFact.PowerIsThis),
            NotOnTheHandDraw = refused.Contains(HookFact.HandDraw),
            OnlyIntoTheDeck = facts.Contains(HookFact.MovedIntoTheDeck),
            Tells = commands == null ? null : ForecastTells(type.Assembly, commands, read),
            PowerTold = commands == null ? null : ForecastPowerTold(type, commands, read),
        };
    }

    /// <summary>The tests of a guard that say the event is its owner's: the card's, the play's, the target's or the dealer's.</summary>
    private static readonly HookFact[] OwnersFacts = { HookFact.EventIsOwners, HookFact.TargetIsOwner, HookFact.CardIsOwners, HookFact.PlayIsOwners, HookFact.DealerIsOwner };

    /// <summary>
    /// The facts a guard needs to hold (<paramref name="facts"/>: each one tested as it stands in the conjunction of its tests) and the ones it needs not to
    /// (<paramref name="refused"/>: each one tested negated there, Speedster's !fromHandDraw). A negation is followed through (decision #878: Lucky Fysh's
    /// !(pile == null || pile.Type != Deck), its pile the deck): what a negated test needs is the other way, a negated or's each part, and a negated and of
    /// tests the guard needs already and one more (Book of Five Rings' early return read into its deck test: !(alive, its owner's and not into the deck)) that
    /// one negated.
    /// </summary>
    private static void RequiredFacts(HookValue guard, HashSet<HookFact> facts, HashSet<HookFact> refused)
    {
        var conjuncts = Conjuncts(guard).ToList();
        foreach (var conjunct in conjuncts)
        {
            var rest = HookBound.Through(Unwrapped(conjunct)) is HookNot { Inner: var inner } ? Conjuncts(inner).Where(part => !conjuncts.Contains(part)).ToList() : null;
            if (rest is [var only]) RequiredFacts(only, holds: false, facts, refused);
            else RequiredFacts(conjunct, holds: true, facts, refused);
        }
    }

    /// <summary>The tests a value's and is made of, its own HookTest wrappers taken off (the value itself where it isn't an and).</summary>
    private static IEnumerable<HookValue> Conjuncts(HookValue value) =>
        HookBound.Through(Unwrapped(value)) is HookMath { Operation: HookOperation.And } both ? Conjuncts(both.Left).Concat(Conjuncts(both.Right)) : new[] { value };

    /// <summary>A value with its binding and its HookTest wrappers taken off.</summary>
    private static HookValue Unwrapped(HookValue value) => HookBound.Through(value) is HookTest test ? Unwrapped(test.Test) : HookBound.Through(value);

    private static void RequiredFacts(HookValue guard, bool holds, HashSet<HookFact> facts, HashSet<HookFact> refused)
    {
        switch (HookBound.Through(guard))
        {
            case HookMath { Operation: HookOperation.And } both when holds:
                RequiredFacts(both.Left, holds, facts, refused);
                RequiredFacts(both.Right, holds, facts, refused);
                break;
            case HookMath { Operation: HookOperation.Or } either when !holds:
                RequiredFacts(either.Left, holds, facts, refused);
                RequiredFacts(either.Right, holds, facts, refused);
                break;
            case HookTest test:
                RequiredFacts(test.Test, holds, facts, refused);
                break;
            case HookNot { Inner: var inner }:
                RequiredFacts(inner, !holds, facts, refused);
                break;
            case HookMath { Operation: HookOperation.Equal, Left: var left, Right: HookConstant { Value: 0m } } when HookBound.Through(left) is HookFactValue:
                RequiredFacts(left, !holds, facts, refused);
                break;
            case HookFactValue fact:
                (holds ? facts : refused).Add(fact.Fact);
                break;
        }
    }
}
