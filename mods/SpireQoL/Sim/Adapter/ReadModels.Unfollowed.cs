using System.Collections.Concurrent;
using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Cards;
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

    private static readonly ConcurrentDictionary<(MethodBase Command, bool NewCards), IReadOnlyList<string>?> HooksToldCache = new();

    /// <summary>
    /// The listeners' hooks a command of the game's sets off (CardCmd.Exhaust: AfterCardExhausted, and AfterCardChangedPiles through CardPileCmd.Add),
    /// read from its code: each static method of the game's Hook class it awaits, by the model method that hook calls on every listener (read from the
    /// Hook method's own code), and the same for every command it calls in turn (its own helpers, lambdas and async bodies, and the game's other
    /// commands). A hook told only for a card new to the fight (CardPileCmd.Add's AfterCardEnteredCombat, under `oldPile == null`) isn't told by a
    /// command whose cards all come from the fight's piles (decision #884: MayMoveNewCards). Null when some of that code can't be read: what it sets
    /// off isn't known. <paramref name="newCards"/>: the cards its caller gives it may be new to the fight.
    /// </summary>
    internal static IReadOnlyList<string>? HooksTold(Assembly game, CodeMember command, Func<MethodBase, List<CodeOp>> read, bool newCards = true) =>
        CommandTypes(game).TryGetValue(command.DeclaringType, out var declaring)
        && ProgramReader.Called(declaring.SelectMany(type => type.GetMethods(AllMembers)).ToList(), command) is { } method
            ? HooksTold(game, method, read, newCards)
            : null;

    /// <summary>The listeners' hooks the command <paramref name="method"/> sets off (as above).</summary>
    internal static IReadOnlyList<string>? HooksTold(Assembly game, MethodBase method, Func<MethodBase, List<CodeOp>> read, bool newCards = true) => HooksToldCache.GetOrAdd((method, newCards), asked =>
    {
        var start = asked.Command;
        var told = new SortedSet<string>(StringComparer.Ordinal);
        var readable = true;
        // Each body with whether the cards it moves may be new to the fight (decision #884): a body given cards moves its caller's.
        var seen = new HashSet<(MethodBase Body, bool NewCards)>();
        var commands = CommandTypes(game);
        void Walk(MethodBase body, int depth, bool ofNewCards)
        {
            if (!seen.Add((body, ofNewCards))) return;
            if (depth > 8) { readable = false; return; }
            List<CodeOp> code;
            try { code = read(ProgramReader.BodyOf(body)); }
            catch { readable = false; return; }
            var forANewCardOnly = ofNewCards ? null : ToldOnlyForANewCard(code);
            foreach (var instruction in code)
            {
                if (instruction.Member is not { Kind: CodeMemberKind.Method } member) continue;
                if (ProgramReader.IsHookTold(member))
                {
                    if (forANewCardOnly != null && forANewCardOnly.Contains(instruction.Offset)) continue;
                    if (ListenerHooks(game, member, read) is { } hooks) told.UnionWith(hooks);
                    else readable = false;
                    continue;
                }
                if (member.Namespace != CommandsNamespace || !commands.TryGetValue(member.DeclaringType, out var types)) continue;
                if (ProgramReader.Called(types.SelectMany(type => type.GetMethods(AllMembers)).ToList(), member) is { } called)
                    Walk(called, depth + 1, TakesCards(called) ? ofNewCards : MayMoveNewCards(game, called, read));
                else if (member.Name != ".ctor") readable = false;
            }
        }
        Walk(start, depth: 0, ofNewCards: TakesCards(start) ? asked.NewCards : MayMoveNewCards(game, start, read));
        return readable ? told.ToList() : null;
    });

    /// <summary>
    /// The listeners' hooks the commands of <paramref name="type"/>'s <paramref name="method"/> set off that change only what a projection doesn't follow
    /// (ProjectionIgnores), but a draw's (left out with its own: DrawTells) and a block's (the simulator's to run): what a card replayed there leaves out may
    /// tell (decision #928), and whether none of it moves a card into a run's deck. Sim.SkipListening.NotRead among them where its code, or one of theirs,
    /// can't be read.
    /// </summary>
    internal static (IReadOnlyList<string> Tells, bool NotIntoTheDeck) LeftOutTells(Type type, string method, Func<MethodBase, List<CodeOp>> read) => LeftOutTellsCache.GetOrAdd((type, method), _ =>
    {
        var commands = ForecastCommands(type, new[] { method }, read, others: true);
        if (commands == null) return (new[] { Sim.SkipListening.NotRead }, false);
        var moves = MovesIn(type, new[] { method }, read);
        return (ForecastTells(type.Assembly, commands.Where(command => command is not ({ DeclaringType: "CardPileCmd", Name: "Draw" } or { DeclaringType: "CreatureCmd", Name: "GainBlock" })), read, moves.NewCards),
            !moves.IntoTheDeck);
    });

    private static readonly ConcurrentDictionary<(Type Type, string Method), (IReadOnlyList<string> Tells, bool NotIntoTheDeck)> LeftOutTellsCache = new();

    /// <summary>
    /// The hook calls of <paramref name="code"/> told only for a card that had no pile (decision #884): those inside an `if` whose test is that the
    /// card's old pile (CardPileAddResult.oldPile, read straight or from a local or field only it is stored in) is null: CardPileCmd.Add's
    /// `if (oldPile == null &amp;&amp; cardPile.IsCombatPile ...) await Hook.AfterCardEnteredCombat(...)`, a card made for the fight entering it. By
    /// offset.
    /// </summary>
    internal static HashSet<int> ToldOnlyForANewCard(List<CodeOp> code)
    {
        static bool IsOldPile(CodeMember? member) => member is { Kind: CodeMemberKind.Field, DeclaringType: "CardPileAddResult", Name: "oldPile" };
        static bool IsLocalLoad(CodeOp instruction) => instruction.OpCode.Name!.StartsWith("ldloc", StringComparison.Ordinal) && !instruction.OpCode.Name.StartsWith("ldloca", StringComparison.Ordinal);
        static bool IsLocalStore(CodeOp instruction) => instruction.OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal);
        // Each local and field stored to, with whether every store is an old pile.
        var locals = new Dictionary<int, bool>();
        var fields = new Dictionary<string, bool>(StringComparer.Ordinal);
        for (var i = 0; i < code.Count; i++)
        {
            var fromOldPile = i > 0 && IsOldPile(code[i - 1].Member);
            if (IsLocalStore(code[i]) && code[i].Slot is { } slot) locals[slot] = locals.GetValueOrDefault(slot, true) && fromOldPile;
            else if (code[i].OpCode == System.Reflection.Emit.OpCodes.Stfld && code[i].Member is { } field) fields[field.Name] = fields.GetValueOrDefault(field.Name, true) && fromOldPile;
        }
        var guarded = new HashSet<int>();
        for (var i = 1; i < code.Count; i++)
        {
            if (code[i].OpCode != System.Reflection.Emit.OpCodes.Brtrue && code[i].OpCode != System.Reflection.Emit.OpCodes.Brtrue_S || code[i].Targets.Count != 1) continue;
            var load = code[i - 1];
            var testsOldPile = IsOldPile(load.Member) && load.OpCode == System.Reflection.Emit.OpCodes.Ldfld
                || IsLocalLoad(load) && load.Slot is { } slot && locals.GetValueOrDefault(slot)
                || load.OpCode == System.Reflection.Emit.OpCodes.Ldfld && load.Member is { } field && fields.GetValueOrDefault(field.Name);
            var end = code[i].Targets[0];
            if (!testsOldPile || end <= code[i].Offset) continue;
            for (var j = i + 1; j < code.Count && code[j].Offset < end; j++) guarded.Add(code[j].Offset);
        }
        return guarded;
    }

    /// <summary>
    /// Members of the game's that give a card a command moves only where the card is already in a pile it took the cards from, reviewed from the code
    /// (decision #884); a catalog test fails one the game no longer has.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> CardsFromAPileReviewed = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["CombatManager.get_DebugForcedTopCardOnNextShuffle"] = "CardPileCmd.Shuffle puts this debugging card on top only by taking it out of the cards it shuffles, all from your discard and draw piles (it throws where the card isn't among them)",
        ["CardPileAddResult.cardAdded"] = "the card CardPileCmd.Add moved, one of the cards the code gave it (CardPileCmd.Shuffle reads it to animate the cards it moved)",
    };

    /// <summary>A command given cards by its caller (a parameter holding a card: CardModel, a list of them...): the cards it moves are its caller's.</summary>
    private static bool TakesCards(MethodBase method) => method.GetParameters().Any(parameter => HoldsCards(parameter.ParameterType));

    /// <summary>A type that is a card or holds cards (a list, an array, a task of them).</summary>
    private static bool HoldsCards(Type type)
    {
        if (type.HasElementType) return HoldsCards(type.GetElementType()!);
        if (type.IsGenericType && type.GetGenericArguments().Any(HoldsCards)) return true;
        for (var each = type; each != null; each = each.BaseType)
            if (each is { Name: "CardModel", Namespace: "MegaCrit.Sts2.Core.Models" }) return true;
        return false;
    }

    /// <summary>
    /// Whether a command not given cards may move one new to the fight (decision #884): its code (and its lambdas') gets a card, or cards, from
    /// anything of the game's but a pile's cards (CardPile.Cards): a method, property or constructor of the game's that gives a card or cards, or a
    /// field of the game's holding them (not the compiler's own, its hoisted locals). A card taken from a pile has one. Code that can't be read, or a
    /// member of the game's that can't be found, may.
    /// </summary>
    private static bool MayMoveNewCards(Assembly game, MethodBase method, Func<MethodBase, List<CodeOp>> read, int depth = 0)
    {
        if (depth > 4) return true;
        List<CodeOp> code;
        try { code = read(ProgramReader.BodyOf(method)); }
        catch { return true; }
        foreach (var instruction in code)
        {
            if (instruction.Member is not { Kind: CodeMemberKind.Method or CodeMemberKind.Field } member || !member.Namespace.StartsWith("MegaCrit", StringComparison.Ordinal)) continue;
            if (member is { Kind: CodeMemberKind.Method, DeclaringType: "CardPile", Name: "get_Cards" } || CardsFromAPileReviewed.ContainsKey(member.FullName)) continue;
            if (member.Kind == CodeMemberKind.Field && member.DeclaringType.StartsWith('<')) continue;
            var declaring = TypesByName(game)[(member.Namespace, member.DeclaringType)].ToList();
            if (declaring.Count == 0) return true;
            if (member.Kind == CodeMemberKind.Field)
            {
                if (declaring.SelectMany(type => type.GetFields(AllMembers)).FirstOrDefault(field => field.Name == member.Name) is not { } field || HoldsCards(field.FieldType)) return true;
                continue;
            }
            if (member.Name == ".ctor")
            {
                if (declaring.Any(HoldsCards)) return true;
                continue;
            }
            if (ProgramReader.Called(declaring.SelectMany(type => type.GetMethods(AllMembers)).ToList(), member) is not { } called) return true;
            if (HoldsCards(called.ReturnType)) return true;
            // A lambda (ldftn): its code runs here.
            if (instruction.OpCode == System.Reflection.Emit.OpCodes.Ldftn && MayMoveNewCards(game, called, read, depth + 1)) return true;
        }
        return false;
    }

    /// <summary>What a class's code gives the commands it calls (decision #905): whether a card may be new to the fight, and whether one may go into a run's deck.</summary>
    internal readonly record struct Moves(bool NewCards, bool IntoTheDeck);

    /// <summary>
    /// What <paramref name="type"/>'s code in <paramref name="hooks"/> gives its commands (decision #905), over every body it runs there (its lambdas, its own
    /// methods, another model's helper it awaits: the ones ForecastCommands reads). A card is new unless every one comes from a pile's cards
    /// (MayMoveNewCards: Aggression's Attacks from its owner's discard pile), and a hook given a card may give a new one. A card may go into the deck
    /// unless no pile the code, or a command it calls that isn't given its pile, names is the deck (MayMoveIntoTheDeck: an exhaust's PileType.Exhaust).
    /// Code that can't be read may do both.
    /// </summary>
    internal static Moves MovesIn(Type type, IEnumerable<string> hooks, Func<MethodBase, List<CodeOp>> read)
    {
        var game = type.Assembly;
        var moves = new Moves(NewCards: false, IntoTheDeck: false);
        var seen = new HashSet<MethodBase>();
        void Walk(MethodBase method, int depth)
        {
            if (!seen.Add(method)) return;
            List<CodeOp> code;
            try { code = read(ProgramReader.BodyOf(method)); }
            catch { code = new List<CodeOp>(); depth = int.MaxValue; }
            if (depth > 4)
            {
                moves = new Moves(NewCards: true, IntoTheDeck: true);
                return;
            }
            moves = new Moves(moves.NewCards || MayMoveNewCards(game, method, read), moves.IntoTheDeck || MayMoveIntoTheDeck(game, method, read));
            foreach (var instruction in code)
            {
                if (instruction.Member is not { Kind: CodeMemberKind.Method } member || ProgramReader.IsCommand(member)) continue;
                if (ModelHelper(type, member) is { } helper) Walk(helper, depth + 1);
                else foreach (var own in OwnMethods(type, member).ToList()) Walk(own, depth + 1);
            }
        }
        foreach (var hook in hooks)
            foreach (var method in HookReader.RunHooks(type).Where(method => method.Name == hook))
            {
                if (TakesCards(method)) moves = moves with { NewCards = true };
                Walk(method, depth: 0);
            }
        return moves;
    }

    /// <summary>
    /// Whether <paramref name="method"/> may have a command move a card into a run's deck (decision #905): it names the deck (PileType.Deck's number), gets a
    /// pile, or its type, from anything of the game's but a pile named by its type (PileTypeExtensions.GetPile), a fight's own piles
    /// (PlayerCombatState's) or the pile a card is in (one put where a card already is moved from there), or calls a command that moves cards, isn't given
    /// the pile and may itself. A command given its pile moves its cards into that one, its caller's to name. Code that can't be read may.
    /// </summary>
    private static bool MayMoveIntoTheDeck(Assembly game, MethodBase method, Func<MethodBase, List<CodeOp>> read, int depth = 0)
    {
        if (depth > 4) return true;
        List<CodeOp> code;
        try { code = read(ProgramReader.BodyOf(method)); }
        catch { return true; }
        var pileType = TypesByName(game)[("MegaCrit.Sts2.Core.Entities.Cards", "PileType")].FirstOrDefault();
        if (pileType?.GetField(nameof(PileType.Deck))?.GetRawConstantValue() is not { } deck) return true;
        var deckNumber = Convert.ToInt64(deck, System.Globalization.CultureInfo.InvariantCulture);
        var commands = CommandTypes(game);
        foreach (var instruction in code)
        {
            if (instruction.Integer == deckNumber) return true;
            if (instruction.Member is not { Kind: CodeMemberKind.Method or CodeMemberKind.Field } member || !member.Namespace.StartsWith("MegaCrit", StringComparison.Ordinal)
                || member.DeclaringType.StartsWith('<') && member.Kind == CodeMemberKind.Field) continue;
            if (member.ValueType is "PileType" or "CardPile" && member.DeclaringType is not ("PileTypeExtensions" or "PlayerCombatState")
                && member is not { DeclaringType: "CardModel", Name: "get_Pile" } and not { DeclaringType: "CardPile", Name: "get_Type" }) return true;
            if (member.Kind != CodeMemberKind.Method || member.Namespace != CommandsNamespace || member.Name == ".ctor" || !commands.TryGetValue(member.DeclaringType, out var types)) continue;
            if (ProgramReader.Called(types.SelectMany(type => type.GetMethods(AllMembers)).ToList(), member) is not { } called) return true;
            if (called.GetParameters().Any(parameter => parameter.ParameterType.Name is "PileType" or "CardPile")) continue;
            if (HooksTold(game, called, read) is { } hooks && !hooks.Any(hook => hook.StartsWith("AfterCardChangedPiles", StringComparison.Ordinal))) continue;
            if (MayMoveIntoTheDeck(game, called, read, depth + 1)) return true;
        }
        return false;
    }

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

    private static readonly ConcurrentDictionary<Assembly, ILookup<(string Namespace, string Name), Type>> TypesByNameCache = new();

    /// <summary>The game's types by namespace and simple name (a nested type by its own name, in its outer type's namespace), as CodeMember names them.</summary>
    private static ILookup<(string Namespace, string Name), Type> TypesByName(Assembly game) =>
        TypesByNameCache.GetOrAdd(game, assembly => GameTypes(assembly).ToLookup(type => (type.Namespace ?? "", type.Name)));

    private static IReadOnlyList<Type> GameTypes(Assembly assembly) => Procs.Programs.GameClasses.On(assembly);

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
        var moves = MovesIn(type, new[] { hook }, read);
        var (facts, refused, itsOwners) = GuardFacts(type, hook, read);
        return new SkipListener(type.Name, hook)
        {
            Follows = commands == null,
            OwnersOnly = itsOwners,
            OnlyItsOwn = facts.Contains(HookFact.PowerIsThis),
            NotOnTheHandDraw = refused.Contains(HookFact.HandDraw),
            OnlyIntoTheDeck = facts.Contains(HookFact.MovedIntoTheDeck),
            Tells = commands == null ? null : ForecastTells(type.Assembly, commands, read, moves.NewCards),
            PowerTold = commands == null ? null : ForecastPowerTold(type, commands, read), NotIntoTheDeck = commands is { Count: > 0 } && !moves.IntoTheDeck,
            About = commands is { Count: > 0 } ? WhoseEvents(type, new[] { hook }, read) : SkipAbout.Anyone,
        };
    }

    /// <summary>
    /// What every way into <paramref name="type"/>'s code as it hears <paramref name="hook"/> tests, read from its leading guard: the facts it needs and the
    /// ones it needs not to hold, and whether one says the event is its owner's (OwnersFacts, or the creature the hook names compared with the owner:
    /// Juggernaut's creature == base.Owner, decision #911). None where the guard isn't read.
    /// </summary>
    private static (HashSet<HookFact> Facts, HashSet<HookFact> Refused, bool ItsOwners) GuardFacts(Type type, string hook, Func<MethodBase, List<CodeOp>> read)
    {
        HookValue? guard;
        try { guard = HookReader.Guard(type, hook, read); }
        catch { guard = null; }
        var facts = new HashSet<HookFact>();
        var refused = new HashSet<HookFact>();
        if (guard == null) return (facts, refused, ItsOwners: false);
        RequiredFacts(guard, facts, refused);
        return (facts, refused, facts.Overlaps(OwnersFacts) || Conjuncts(guard).Any(ComparesTheEventsCreatureWithItsOwner));
    }

    /// <summary>A test that the creature a hook's event happened to (its creature or target, the one that died, the one a power landed on) is the model's owner.</summary>
    private static bool ComparesTheEventsCreatureWithItsOwner(HookValue test) =>
        Unwrapped(test) is HookFactValue { Fact: HookFact.SameCreature, Creature: { } one, Other: { } two }
        && (one == ItsOwner && EventsCreatures.Contains(two) || two == ItsOwner && EventsCreatures.Contains(one));

    private static readonly HookCreature ItsOwner = new(HookWho.Owner);

    /// <summary>The creature itself, not its pet's owner (Necro Mastery's, about the pet).</summary>
    private static readonly HookCreature[] EventsCreatures = { new(HookWho.Asked), new(HookWho.Target), new(HookWho.Dead), new(HookWho.PowerOwner) };

    /// <summary>
    /// Whose events the commands of <paramref name="type"/>'s code in <paramref name="hooks"/> set off (decision #911): its owner's alone where, over every body it
    /// runs there (as MovesIn reads them), nothing yields another creature or player (a side's, a target, an applier, a pet), a card but a new one or one of a
    /// pile, or another power; its owner's or an enemy's where the only others are its fight's enemies (Rampart's). The hook's own player and card count as its
    /// owner's where its guard says the event is its owner's. A command on a creature other than its block or a heal may reach another (a pet taking a hit), so
    /// its events may be anyone's, as may those of code that can't be read.
    /// </summary>
    internal static SkipAbout WhoseEvents(Type type, IEnumerable<string> hooks, Func<MethodBase, List<CodeOp>> read)
    {
        var seen = new HashSet<MethodBase>();
        var given = new HashSet<string>(StringComparer.Ordinal); // the hook's own parameters
        var enemies = false; // it gets its fight's enemies
        bool Own(MethodBase method, bool eventIsOwners, int depth)
        {
            if (!seen.Add(method)) return true;
            if (depth > 4) return false;
            List<CodeOp> code;
            try { code = read(ProgramReader.BodyOf(method)); }
            catch { return false; }
            var getsEnemies = code.Any(instruction => IsTheEnemies(instruction.Member));
            enemies |= getsEnemies;
            // The hook's own parameters, where its body isn't async (an async one's are its state machine's fields, read below). A method it calls, or a lambda,
            // takes what the members read give.
            if (depth == 0 && ProgramReader.BodyOf(method) == method && method.GetParameters().Any(parameter => IsAnothers(parameter.ParameterType.Name, eventIsOwners))) return false;
            foreach (var instruction in code)
            {
                if (instruction.Member is not { Kind: CodeMemberKind.Method or CodeMemberKind.Field } member) continue;
                if (member.Kind == CodeMemberKind.Method && ProgramReader.IsCommand(member))
                {
                    if (member.DeclaringType == "CreatureCmd" && member.Name is not ("GainBlock" or "LoseBlock" or "Heal")) return false;
                    continue;
                }
                if (IsTheEnemies(member) || getsEnemies && LooksThroughCreatures(member)) continue;
                if (YieldsAnother(member, eventIsOwners, given)) return false;
                if (member.Kind != CodeMemberKind.Method) continue;
                if (ModelHelper(type, member) is { } helper)
                {
                    if (!Own(helper, eventIsOwners: true, depth + 1)) return false; // given its owner's, as every value here is
                }
                else foreach (var own in OwnMethods(type, member).ToList())
                    if (!Own(own, eventIsOwners, depth + 1)) return false;
            }
            return true;
        }
        var any = false;
        foreach (var hook in hooks)
            foreach (var method in HookReader.RunHooks(type).Where(method => method.Name == hook))
            {
                any = true;
                given = method.GetParameters().Select(parameter => parameter.Name ?? "").ToHashSet(StringComparer.Ordinal);
                if (!Own(method, GuardFacts(type, hook, read).ItsOwners, depth: 0)) return SkipAbout.Anyone;
            }
        return !any ? SkipAbout.Anyone : enemies ? SkipAbout.ItsOwnerOrEnemies : SkipAbout.ItsOwner;
    }

    /// <summary>The fight's enemies (CombatState.Enemies, HittableEnemies).</summary>
    private static bool IsTheEnemies(CodeMember? member) => member is { DeclaringType: "ICombatState" or "CombatState", Name: "get_Enemies" or "get_HittableEnemies" };

    /// <summary>
    /// A list of creatures looked through outside the game's own code (Linq's Where, an enumerator's Current): in a body that gets the enemies and no other list of
    /// creatures (YieldsAnother has no way to one), theirs.
    /// </summary>
    private static bool LooksThroughCreatures(CodeMember member) =>
        !member.Namespace.StartsWith("MegaCrit", StringComparison.Ordinal) && !member.DeclaringType.StartsWith('<') && !member.TypeArguments.Concat(member.GenericArguments).Contains("Player");

    /// <summary>
    /// Whether a hook's parameter of this type may be, or hold, a creature, player, card or power not its model's owner's: a creature or a power always may (the
    /// target of its owner's hit), a player, card or play where the event isn't its owner's.
    /// </summary>
    private static bool IsAnothers(string valueType, bool eventIsOwners) =>
        valueType is "Creature" or "PowerModel" or "DamageResult" or "PotionModel" or "OrbModel" || !eventIsOwners && valueType is "Player" or "CardModel" or "CardPlay";

    /// <summary>
    /// Whether <paramref name="member"/> may yield a creature, player, card or power that isn't its model's owner's: anything of those types but its owner, that
    /// owner's player or creature, a card made (CreateCard) and one of a pile's; a creature, a model or a list of a fight's or a run's, but a card made; a list of
    /// creatures or players looked through (but for whether it holds one, or how many). The hook's own player and card (<paramref name="given"/>: its parameters) unless
    /// <paramref name="eventIsOwners"/>.
    /// </summary>
    private static bool YieldsAnother(CodeMember member, bool eventIsOwners, IReadOnlySet<string> given)
    {
        if (member.Kind == CodeMemberKind.Method && member.Name is not ("Contains" or "get_Count") && member.TypeArguments.Concat(member.GenericArguments).Any(argument => argument is "Creature" or "Player")) return true;
        if (member.DeclaringType is "ICombatState" or "CombatState" or "IRunState" or "RunState" or "CombatManager" or "LocalContext" or "CombatHistory")
            return member.Name is not ("CreateCard" or "get_PlayersTakingExtraTurn") && (member.ValueType.Contains('`') || member.ValueType.EndsWith("[]", StringComparison.Ordinal)
                || member.ValueType is "Creature" or "Player" or "CardModel" or "PowerModel" or "AbstractModel" or "MonsterModel" or "EncounterModel" or "CombatHistory");
        // What the compiler keeps of the hook's parameters and the body's locals: the locals hold what the members read give, each looked at here.
        if (member.DeclaringType.StartsWith('<'))
            return member.Kind == CodeMemberKind.Field && given.Contains(member.Name) && IsAnothers(member.ValueType, eventIsOwners);
        // An item of a list (Linq's, an enumerator's, a pick of one: a generic method of cards): the list came from a member looked at.
        if (member.ValueType == "CardModel" && !member.Namespace.StartsWith("MegaCrit", StringComparison.Ordinal) || member.GenericArguments.Contains("CardModel")) return false;
        return member.ValueType switch
        {
            "Creature" => member is not { Name: "get_Owner", DeclaringType: "PowerModel" } and not { Name: "get_Creature", DeclaringType: "Player" },
            "Player" => member is not { Name: "get_Owner", DeclaringType: "RelicModel" } and not { Name: "get_Player", DeclaringType: "Creature" } && !(eventIsOwners && member is { Name: "get_Owner", DeclaringType: "CardModel" }),
            "CardModel" => member.Kind == CodeMemberKind.Field || member is not { Name: "CreateCard" or "CreateClone" or "ToMutable" } and not { DeclaringType: "CardFactory" or "CardPile" },
            "PowerModel" or "CardPlay" or "DamageResult" or "PotionModel" or "OrbModel" => true,
            _ => false,
        };
    }

    /// <summary>The tests of a guard that say the event is its owner's: the card's, the play's, the target's, the dealer's, the applier's or the one that died.</summary>
    private static readonly HookFact[] OwnersFacts = { HookFact.EventIsOwners, HookFact.TargetIsOwner, HookFact.CardIsOwners, HookFact.PlayIsOwners, HookFact.DealerIsOwner, HookFact.ApplierIsOwner, HookFact.DeadIsOwner };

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
