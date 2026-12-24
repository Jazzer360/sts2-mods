using System.Reflection;
using SpireQoL.Procs.Programs;

namespace SpireQoL.Sim;

/// <summary>
/// The powers and relics the simulator models from their own code (decision #195): each one's hooks read from the running game (HookReader)
/// once, when the simulator first asks for a model (SimModels.Read), and run by ReadModel. A main player gets main's code.
/// </summary>
public static partial class ReadModels
{
    /// <summary>
    /// The read models of the running game's classes, for SimModels (on a worker: SimModels.StartReading). A class whose hooks read whole at
    /// the reviewed builds and don't now (a game update) is kept for Report: SimModels reads them once a launch.
    /// </summary>
    public static IEnumerable<ModelSpec> Specs() => Specs(Diagnostics.CoverageLedger.ModelTypes(), RuntimeCode.Read, unread: Unread);

    /// <summary>
    /// The read models of <paramref name="types"/> (a branch's), each read with <paramref name="read"/>, by one rule (decision #195): every
    /// power and relic class with no hand-written model (SimModels.IsHandWritten: it keeps its model until a parity proof converts it) whose
    /// hooks read whole and that answers a hook the simulator runs is modelled from its code. A class that read whole at the reviewed builds
    /// (<see cref="ReadWholeAtReview"/>) and doesn't now is an unread spec, with why (ModelSpec.Unread: every simulation it's in is unknown,
    /// decision #92), told to <paramref name="unread"/>, and so is a card acting in its owner's hand as the turn ends that isn't modelled nor reviewed
    /// (decision #510: CardCoverage.ActsInHandReviewed); any other with a hook that neither reads, is reviewed
    /// nor is stated as a turn's gap is unread too (decision #903).
    /// A read model's tab is its commands' only where a settings row for it exists (SettingsCatalog): what's shown doesn't grow without one.
    /// </summary>
    public static List<ModelSpec> Specs(IEnumerable<Type> types, Func<MethodBase, List<CodeOp>> read, Action<string, string>? unread = null)
    {
        var all = types.ToList();
        var specs = new List<ModelSpec>();
        foreach (var type in HookReader.Powers(all).Concat(HookReader.Relics(all)).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            if (SimModels.IsHandWritten(type.Name)) continue;
            ModelReading reading;
            try { reading = Bound(HookReader.Read(type, read)); }
            catch (Exception exception)
            {
                reading = new ModelReading(new ModelSpec(type.Name, ModelKind.Power, Array.Empty<HookProgram>()), new[] { new HookReading("(the class)", $"gap: not read ({exception.GetType().Name}: {exception.Message})") });
            }
            if (reading.Whole && reading.Spec.Hooks.Count == 0) continue;
            // Read whole, and the simulator can compile it (a command on a creature its engine functions name): modelled from its code.
            if (reading.Whole)
            {
                if (Compiles(reading.Spec) is not { } notCompiled)
                {
                    // Its payouts too (decision #239): a class whose code pays out on a condition but has no row (Orichalcum) gets no tab from them.
                    specs.Add(HasTabRow(type.Name) ? reading.Spec : reading.Spec with { Tab = null, Outcome = null, Payouts = null, TermActs = false });
                    continue;
                }
                reading = reading with { Hooks = reading.Hooks.Append(new HookReading("(compiled)", "gap: " + notCompiled)).ToList() };
            }
            // One hook that doesn't read keeps every hook of its class from running (decision #903), so the class is unknown, never left out without a word: a
            // class with nothing but a turn's start or end that doesn't read is stated there instead (TurnStartGaps, TurnEndGaps).
            if (!ReadWholeAtReview.Contains(type.Name) && HookReader.StatedAsATurnsGap(reading.OnlyGaps)) continue;
            var why = $"{type.Name}'s hooks couldn't be read from the game's code (a game update?): what it does isn't simulated ({string.Join("; ", reading.Gaps)})";
            specs.Add(new ModelSpec(type.Name, reading.Spec.Kind, Array.Empty<HookProgram>()) { Unread = why });
            unread?.Invoke(type.Name, why);
        }
        // The monsters' own hooks (decision #427: Queen's AfterDeath): a class read whole with a program to run is a listener of its enemies; one read whole
        // at the reviewed builds that isn't now is unread (its enemies' simulations unknown).
        foreach (var type in MonsterCode.Monsters(all).Where(type => !type.IsAbstract).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            ModelReading reading;
            try { reading = Bound(HookReader.Read(type, read)); }
            catch (Exception exception)
            {
                reading = new ModelReading(new ModelSpec(type.Name, ModelKind.Monster, Array.Empty<HookProgram>()), new[] { new HookReading("(the class)", $"gap: not read ({exception.GetType().Name}: {exception.Message})") });
            }
            if (reading.Whole && reading.Spec.Hooks.Count == 0) continue;
            if (reading.Whole && Compiles(reading.Spec) is null)
            {
                // What it does is the simulation's; it marks no card of its own (no tab, no crossed trigger: a new mark is the owner's call).
                specs.Add(reading.Spec with { Tab = null, Outcome = null, Payouts = null, TermActs = false, HelpsOwner = false, HurtsOwner = false, HurtsPlayOwner = false });
                continue;
            }
            var why = $"{type.Name}'s hooks couldn't be read from the game's code (a game update?): what it does isn't simulated ({string.Join("; ", reading.Gaps)})";
            specs.Add(new ModelSpec(type.Name, ModelKind.Monster, Array.Empty<HookProgram>()) { Unread = why });
            unread?.Invoke(type.Name, why);
        }
        // The cards' own hooks (decision #500): a card class with no hand-written model whose hooks read whole with a program to run is a listener from its
        // owner's piles; one read whole at the reviewed builds that isn't now is unread (a simulation with it in a player's piles unknown).
        foreach (var type in HookReader.Cards(all).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            if (SimModels.IsHandWritten(type.Name)) continue;
            ModelReading reading;
            try { reading = Bound(HookReader.ReadCard(type, read)); }
            catch (Exception exception)
            {
                reading = new ModelReading(new ModelSpec(type.Name, ModelKind.Card, Array.Empty<HookProgram>()), new[] { new HookReading("(the class)", $"gap: not read ({exception.GetType().Name}: {exception.Message})") });
            }
            var (status, why) = CardStatusOf(type.Name, reading);
            if (status == CardReadStatus.Read) specs.Add(reading.Spec);
            else if (status == CardReadStatus.Unread)
            {
                specs.Add(new ModelSpec(type.Name, ModelKind.Card, Array.Empty<HookProgram>()) { Unread = why });
                unread?.Invoke(type.Name, why!);
            }
        }
        // The orbs (decision #214): every orb class read whole is the engine's to run; one read whole at the reviewed builds that isn't now is unread.
        foreach (var type in HookReader.Orbs(all).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            ModelReading reading;
            try { reading = Bound(HookReader.ReadOrb(type, read)); }
            catch (Exception exception)
            {
                reading = new ModelReading(new ModelSpec(type.Name, ModelKind.Orb, Array.Empty<HookProgram>()), new[] { new HookReading("(the class)", $"gap: not read ({exception.GetType().Name}: {exception.Message})") });
            }
            if (reading.Whole && Compiles(reading.Spec) is null)
            {
                specs.Add(reading.Spec);
                continue;
            }
            if (!ReadWholeAtReview.Contains(type.Name)) continue;
            var why = $"{type.Name}'s code couldn't be read from the game (a game update?): what it does isn't simulated ({string.Join("; ", reading.Gaps)})";
            specs.Add(new ModelSpec(type.Name, ModelKind.Orb, Array.Empty<HookProgram>()) { Orb = HookReader.OrbKindOf(type.Name), Unread = why });
            unread?.Invoke(type.Name, why);
        }
        // The enchantments (decision #217): one read whole with a program to run is the engine's to run on its card's plays; one read whole at the
        // reviewed builds that isn't now is unread, and so is one read whole that the simulator can't compile (decision #731).
        foreach (var type in HookReader.Enchantments(all).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            ModelReading reading;
            try { reading = Bound(HookReader.ReadEnchantment(type, read)); }
            catch (Exception exception)
            {
                reading = new ModelReading(new ModelSpec(type.Name, ModelKind.Enchantment, Array.Empty<HookProgram>()), new[] { new HookReading("(the class)", $"gap: not read ({exception.GetType().Name}: {exception.Message})") });
            }
            // One with nothing to run but a fact of its card the engine reads (Perfect Fit's card on top when shuffled) is kept for that fact.
            if (reading.Whole && reading.Spec.Hooks.Count == 0 && !reading.Spec.OnTopWhenShuffled) continue;
            string? notCompiled = null;
            if (reading.Whole && (notCompiled = Compiles(reading.Spec)) is null)
            {
                specs.Add(reading.Spec);
                continue;
            }
            // Read whole with a program the simulator can't compile (decision #731): unread wherever it is, as a card's is (CardStatusOf), never silently
            // nothing. None is on either reviewed build (EnchantmentReadingTests); a game update's new one makes its card's simulations unknown. So is one with
            // a hook that doesn't read (decision #903).
            var why = notCompiled != null
                ? $"{type.Name}'s code reads, but the simulator can't run it (a game update?): what it does isn't simulated ({notCompiled})"
                : $"{type.Name}'s code couldn't be read from the game (a game update?): what it does isn't simulated ({string.Join("; ", reading.Gaps)})";
            specs.Add(new ModelSpec(type.Name, ModelKind.Enchantment, Array.Empty<HookProgram>()) { Unread = why });
            unread?.Invoke(type.Name, why);
        }
        // The afflictions (decision #225): one read whole is kept for the record (a fact of its card, nothing to run); one read whole at the reviewed
        // builds that isn't now is unread, and a card with it plays unknown.
        foreach (var type in HookReader.Afflictions(all).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            ModelReading reading;
            try { reading = Bound(HookReader.ReadAffliction(type, read)); }
            catch (Exception exception)
            {
                reading = new ModelReading(new ModelSpec(type.Name, ModelKind.Affliction, Array.Empty<HookProgram>()), new[] { new HookReading("(the class)", $"gap: not read ({exception.GetType().Name}: {exception.Message})") });
            }
            if (reading.Whole)
            {
                specs.Add(reading.Spec);
                continue;
            }
            var why = $"{type.Name}'s code couldn't be read from the game (a game update?): what it does isn't simulated ({string.Join("; ", reading.Gaps)})";
            specs.Add(new ModelSpec(type.Name, ModelKind.Affliction, Array.Empty<HookProgram>()) { Unread = why });
            unread?.Invoke(type.Name, why);
        }
        return specs;
    }

    /// <summary>
    /// A class's reading with its hook programs bound (decision #777: HookBindings.Bound): a local's merged stores held once in their program's table and
    /// read by name wherever the code reads them, what the simulator compiles and the read models' file holds.
    /// </summary>
    private static ModelReading Bound(ModelReading reading) => reading with { Spec = HookBindings.Bound(reading.Spec) };

    /// <summary>The running game's power classes' rules (PowerRule, decision #234), for SimModels (on a worker, with the models).</summary>
    public static IEnumerable<PowerRule> PowerRules() => PowerRules(Diagnostics.CoverageLedger.ModelTypes(), RuntimeCode.Read, unread: Unread);

    /// <summary>
    /// What PowerCmd does with each power class's amounts, read from its code (decision #234): whether it can go below 0, and its scaling for the
    /// players. Every power class, whatever models it (hand-written, read or none); only the ones that differ from PowerModel's own are listed. A
    /// class whose scaling can't be read is listed with why (PowerRule.Unread: a new one on an enemy in multiplayer makes the simulation unknown),
    /// told to <paramref name="unread"/>.
    /// </summary>
    public static List<PowerRule> PowerRules(IEnumerable<Type> types, Func<MethodBase, List<CodeOp>> read, Action<string, string>? unread = null)
    {
        var rules = new List<PowerRule>();
        foreach (var type in HookReader.Powers(types).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            var rule = HookReader.RuleOf(type, read);
            if (rule.Unread is { } why) unread?.Invoke(type.Name, why);
            if (rule.Debuff || rule.AllowNegative || rule.Temporary || rule.ScaledForPlayers != null || rule.Unread != null || rule.Visibility != PowerVisibility.Shown) rules.Add(rule);
        }
        return rules;
    }

    /// <summary>
    /// The game's commands that change only what a projection doesn't follow (decision #308): a player's energy, stars, gold and pets (PlayerCmd), cards
    /// and piles (CardPileCmd, CardSelectCmd, CardCmd, ForgeCmd), potions, relics, rewards and the map, and a creature's block, HP or death; never one
    /// that plays a card (its name says Play: CardPileCmd.AutoPlayFromDrawPile). Every other command (a power's, an orb's, a damage's hooks, a stun)
    /// may change what it follows, but a power's command on itself (PowerCmd.Decrement(this)) when its class changes none of the math the forecast
    /// shows (ForecastMath).
    /// </summary>
    private static readonly HashSet<string> CommandClassesForecastIgnores = new(StringComparer.Ordinal)
    {
        "PlayerCmd", "CardPileCmd", "CardSelectCmd", "CardCmd", "ForgeCmd", "PotionCmd", "RelicCmd", "RelicSelectCmd", "RewardsCmd", "MapCmd",
    };

    /// <summary>The game's hooks that change the numbers the forecast shows: an attack's damage and hits, a block, a power's amount given.</summary>
    private static readonly HashSet<string> ForecastMath = new(StringComparer.Ordinal)
    {
        "ModifyDamageAdditive", "ModifyDamageMultiplicative", "ModifyDamageMultiplicativeLate", "ModifyDamageCap", "ModifyAttackHitCount",
        "ModifyBlockAdditive", "ModifyBlockMultiplicative", "ModifyPowerAmountGivenAdditive", "ModifyPowerAmountGivenMultiplicative",
    };

    private static readonly HashSet<string> CreatureCommandsForecastIgnores = new(StringComparer.Ordinal)
    {
        "GainBlock", "LoseBlock", "Heal", "LoseHp", "SetCurrentHp", "SetMaxHp", "GainMaxHp", "LoseMaxHp", "SetMaxAndCurrentHp", "Kill",
    };

    /// <summary>
    /// A command whose effect a projection doesn't follow (decision #308): a card's, a pile's, a player's resources', a reward's (CommandClassesForecastIgnores)
    /// or a creature's block or HP (CreatureCommandsForecastIgnores); never a play.
    /// </summary>
    internal static bool ProjectionIgnores(CodeMember command) => !command.Name.Contains("Play", StringComparison.Ordinal)
        && (CommandClassesForecastIgnores.Contains(command.DeclaringType) || command.DeclaringType == "CreatureCmd" && CreatureCommandsForecastIgnores.Contains(command.Name));

    private const BindingFlags AllMembers = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>
    /// What <paramref name="type"/>'s code does in <paramref name="hooks"/> changes nothing a projection follows (decision #308: TurnStartGap and
    /// TurnEndGap.ForecastIgnores): every command its bodies call (their async state machines, lambdas and its own methods they call, read with
    /// <paramref name="read"/>) is one of the commands it ignores (CommandClassesForecastIgnores, CreatureCommandsForecastIgnores, CardCmd's but a
    /// play), and none is a power's or a monster's own action. A body that can't be read changes what it follows.
    /// </summary>
    internal static bool ForecastIgnores(Type type, IEnumerable<string> hooks, Func<MethodBase, List<CodeOp>> read) => ForecastCommands(type, hooks, read) != null;

    /// <summary>
    /// The commands <paramref name="type"/>'s code calls in <paramref name="hooks"/>, each once, where what it does there changes nothing a projection
    /// follows (ForecastIgnores); null where it may. <paramref name="others"/>: whatever else it does, those of its commands that change nothing it
    /// follows; null only where its code can't be read.
    /// </summary>
    internal static List<CodeMember>? ForecastCommands(Type type, IEnumerable<string> hooks, Func<MethodBase, List<CodeOp>> read, bool others = false)
    {
        var seen = new HashSet<MethodBase>();
        var commands = new List<CodeMember>();
        var showsNoMath = !OwnHooks(type).Any(ForecastMath.Contains);
        bool Ignores(MethodBase method, int depth)
        {
            if (!seen.Add(method)) return true;
            if (depth > 3) return false;
            List<CodeOp> code;
            try { code = read(ProgramReader.BodyOf(method)); }
            catch { return false; }
            var thisLocals = new HashSet<int>(); // an async body's locals holding its model (<>4__this)
            for (var index = 0; index < code.Count; index++)
            {
                var instruction = code[index];
                if (IsThis(instruction, thisLocals) && instruction.OpCode == System.Reflection.Emit.OpCodes.Ldfld && index + 1 < code.Count && code[index + 1].Slot is { } local
                    && code[index + 1].OpCode.Name!.StartsWith("stloc", StringComparison.Ordinal)) thisLocals.Add(local);
                if (instruction.Member is not { Kind: CodeMemberKind.Method } member) continue;
                if (!others && (ProgramReader.IsPowerAction(member) || ProgramReader.IsModelAction(member))) return false;
                if (ProgramReader.IsCommand(member))
                {
                    var onItself = member.DeclaringType == "PowerCmd" && member.ParameterCount == 1 && index > 0 && IsThis(code[index - 1], thisLocals);
                    var ignored = ProjectionIgnores(member) || onItself && showsNoMath && !member.Name.Contains("Play", StringComparison.Ordinal);
                    if (!ignored && others) continue;
                    if (!ignored) return false;
                    if (!commands.Contains(member)) commands.Add(member);
                    continue;
                }
                // Another model's helper it awaits (Shiv.CreateInHand, which adds the Shivs it makes: decision #867): its code, as its own.
                if (ModelHelper(type, member) is { } helper)
                {
                    if (!Ignores(helper, depth + 1)) return false;
                    continue;
                }
                // Its own code a hook runs: a lambda, a local function, a method of its own class.
                if (OwnMethods(type, member).ToList() is not { Count: > 0 } own) continue;
                foreach (var called in own) if (!Ignores(called, depth + 1)) return false;
            }
            return true;
        }
        foreach (var hook in hooks)
            foreach (var method in HookReader.RunHooks(type).Where(method => method.Name == hook))
                if (!Ignores(method, depth: 0)) return null;
        return commands;
    }

    /// <summary>
    /// A static method of another model class of the game's that returns a task (Shiv.CreateInHand: decision #867), the one <paramref name="member"/>
    /// names; null for any other call.
    /// </summary>
    private static MethodInfo? ModelHelper(Type type, CodeMember member)
    {
        if (member is not { Kind: CodeMemberKind.Method, HasThis: false } || member.DeclaringType == type.Name || member.DeclaringType.StartsWith('<')
            || !member.Namespace.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) || !member.ValueType.StartsWith("Task", StringComparison.Ordinal)) return null;
        Type? helper;
        try { helper = type.Assembly.GetType(member.Namespace + "." + member.DeclaringType); }
        catch { return null; }
        return helper == null ? null : ProgramReader.Called(helper.GetMethods(AllMembers).Where(method => method.IsStatic), member);
    }

    /// <summary>
    /// The listeners' hooks <paramref name="commands"/> set off (HooksTold, decision #867), each once, in order; Sim.SkipListening.NotRead among them where
    /// what one sets off can't be read. <paramref name="newCards"/>: the cards the code gives its commands may be new to the fight (Moves.NewCards, decision
    /// #905); where they all come from the fight's piles, no command given them tells a card entered it.
    /// </summary>
    internal static IReadOnlyList<string> ForecastTells(Assembly game, IEnumerable<CodeMember> commands, Func<MethodBase, List<CodeOp>> read, bool newCards = true)
    {
        var tells = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var command in commands)
            if (HooksTold(game, command, read, newCards) is { } hooks) tells.UnionWith(hooks);
            else tells.Add(Sim.SkipListening.NotRead);
        return tells.ToList();
    }

    /// <summary>
    /// The power class whose change the power hooks <paramref name="commands"/> tell are about (decision #882), for SkipListener.OnlyItsOwn: a listener
    /// whose guard tests the power told is itself hears only that class's. A one-parameter PowerCmd command in a body a projection goes past acts on its
    /// teller's own power (ForecastCommands keeps one only where it's given the model itself: PowerCmd.Decrement(this)), so what it tells is
    /// <paramref name="teller"/>'s; any other command that tells a power's hook (another command's power command in turn) may be about any power
    /// (SkipListening.AnyPower). Null where none tells a power's hook (PowerHooks).
    /// </summary>
    internal static string? ForecastPowerTold(Type teller, IEnumerable<CodeMember> commands, Func<MethodBase, List<CodeOp>> read)
    {
        var powerHooks = PowerHooks(teller.Assembly);
        string? told = null;
        foreach (var command in commands)
        {
            if (HooksTold(teller.Assembly, command, read) is not { } hooks || !hooks.Any(powerHooks.Contains)) continue;
            if (command is not { DeclaringType: "PowerCmd", ParameterCount: 1 }) return Sim.SkipListening.AnyPower;
            told = teller.Name;
        }
        return told;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Assembly, IReadOnlySet<string>> PowerHooksCache = new();

    /// <summary>
    /// The listeners' hooks about a power (decision #882): AbstractModel's virtual methods that take a PowerModel (AfterPowerAmountChanged,
    /// BeforePowerAmountChanged, AfterModifyingPowerAmountReceived...), read from the game's model class.
    /// </summary>
    internal static IReadOnlySet<string> PowerHooks(Assembly game) => PowerHooksCache.GetOrAdd(game, assembly =>
    {
        var model = assembly.GetType("MegaCrit.Sts2.Core.Models.AbstractModel");
        if (model == null) return new HashSet<string>(StringComparer.Ordinal);
        return model.GetMethods(AllMembers).Where(method => method.IsVirtual && method.GetParameters().Any(parameter => parameter.ParameterType.Name == "PowerModel"))
            .Select(method => method.Name).ToHashSet(StringComparer.Ordinal);
    });

    /// <summary>An instruction that loads the model itself: this (ldarg.0), an async body's &lt;&gt;4__this, or a local holding it.</summary>
    private static bool IsThis(CodeOp instruction, HashSet<int> thisLocals) =>
        instruction.OpCode == System.Reflection.Emit.OpCodes.Ldarg_0 && instruction.Member == null
        || instruction.Member is { Kind: CodeMemberKind.Field, Name: "<>4__this" }
        || instruction.OpCode.Name!.StartsWith("ldloc", StringComparison.Ordinal) && instruction.Slot is { } slot && thisLocals.Contains(slot);

    /// <summary>The game's hooks <paramref name="type"/> and the model classes it builds on override (up to PowerModel or RelicModel).</summary>
    private static IEnumerable<string> OwnHooks(Type type)
    {
        for (var current = type; current != null && current.Name is not ("PowerModel" or "RelicModel" or "AbstractModel" or "Object"); current = current.BaseType)
            foreach (var hook in HookReader.Hooks(current)) yield return hook.Name;
    }

    /// <summary>The methods of <paramref name="type"/> or a type nested in it that <paramref name="member"/> names (a lambda's, a local function's).</summary>
    private static IEnumerable<MethodBase> OwnMethods(Type type, CodeMember member)
    {
        if (member.DeclaringType == type.Name) return type.GetMethods(AllMembers).Where(method => method.Name == member.Name && !method.IsSpecialName);
        if (!member.DeclaringType.StartsWith('<')) return Enumerable.Empty<MethodBase>();
        return Nested(type).Where(nested => nested.Name == member.DeclaringType).SelectMany(nested => nested.GetMethods(AllMembers)).Where(method => method.Name == member.Name);
    }

    private static IEnumerable<Type> Nested(Type type) => type.GetNestedTypes(AllMembers).SelectMany(nested => Nested(nested).Prepend(nested));

    /// <summary>The turn's-end hooks in the order a side's turn end runs them (Hook.BeforeSideTurnEnd: VeryEarly, Early, its own; Hook.AfterSideTurnEnd, then Late).</summary>
    private static readonly string[] TurnEndRunOrder = { "BeforeSideTurnEndVeryEarly", "BeforeSideTurnEndEarly", "BeforeSideTurnEnd", "AfterSideTurnEnd", "AfterSideTurnEndLate" };

    /// <summary>The running game's turn's-end listeners the simulator doesn't follow (TurnEndGap, decision #303), for SimModels (on a worker, with the models).</summary>
    public static IEnumerable<TurnEndGap> TurnEndGaps() => TurnEndGaps(Diagnostics.CoverageLedger.ModelTypes(), RuntimeCode.Read);

    /// <summary>
    /// Every power and relic class of <paramref name="types"/> with no model (SimModels.IsHandWritten, or read whole and compiled: ReadModels.Specs)
    /// whose code acts as a side's turn ends (a turn's-end hook it overrides: HookReader.EndsATurn), with why, and for which owners it may act as the
    /// enemies' side's turn ends (decision #303). A class read whole at the reviewed builds that isn't now is unread already (every simulation it's
    /// in is unknown: Specs), so it isn't listed.
    /// </summary>
    public static List<TurnEndGap> TurnEndGaps(IEnumerable<Type> types, Func<MethodBase, List<CodeOp>> read)
    {
        var all = types.ToList();
        var gaps = new List<TurnEndGap>();
        foreach (var type in HookReader.Powers(all).Concat(HookReader.Relics(all)).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            if (SimModels.IsHandWritten(type.Name) || ReadWholeAtReview.Contains(type.Name)) continue;
            var turnEnds = HookReader.RunHooks(type).Where(hook => HookReader.EndsATurn(hook.Name)).Select(hook => hook.Name).ToHashSet(StringComparer.Ordinal);
            if (turnEnds.Count == 0) continue;
            ModelReading reading;
            try { reading = HookReader.Read(type, read); }
            catch (Exception exception)
            {
                gaps.Add(new TurnEndGap(type.Name, $"{type.Name}'s hooks couldn't be read ({exception.GetType().Name}): what it does as the enemies' turn ends isn't simulated") { ActsForAnEnemy = true, ActsForAPlayer = true });
                continue;
            }
            var compiled = reading.Whole && Compiles(reading.Spec) == null;
            if (compiled) continue; // modelled from its code: it runs there itself
            var (forEnemy, forPlayer) = (false, false);
            string? first = null;
            var acting = new List<string>();
            foreach (var hook in TurnEndRunOrder.Where(turnEnds.Contains)) // in the order a turn's end runs them
            {
                var hookReading = reading.Hooks.FirstOrDefault(each => each.Hook == hook);
                bool enemy, player;
                if (hookReading is not { Translated: true } || !EnumNames.TryParse<HookName>(hook, out var name))
                    (enemy, player) = NotReadActsFor(type, hook, hookReading, read, enemiesSide: true);
                else if (reading.Spec.Of(name) is not { } program) (enemy, player) = (false, false); // read: nothing it runs there
                else (enemy, player) = (ActsAtTheirTurnEnd(program, enemyOwner: true), ActsAtTheirTurnEnd(program, enemyOwner: false));
                if ((enemy || player) && first == null) first = hookReading is { Read: false } ? $"{hook} ({hookReading.Gap})" : $"{hook}, its other hooks not read ({string.Join("; ", reading.Gaps.Take(1))})";
                if (enemy || player) acting.Add(hook);
                forEnemy |= enemy;
                forPlayer |= player;
            }
            var why = first != null ? $"{type.Name} acts as the enemies' turn ends and isn't simulated there: {first}"
                : $"{type.Name} isn't modelled, and its turn's-end hooks never act as the enemies' turn ends";
            var skipped = acting.Count > 0 ? ForecastCommands(type, acting, read) : null;
            var moves = MovesIn(type, acting, read);
            gaps.Add(new TurnEndGap(type.Name, why)
            {
                ActsForAnEnemy = forEnemy, ActsForAPlayer = forPlayer, ForecastIgnores = skipped != null, Tells = skipped == null ? null : ForecastTells(type.Assembly, skipped, read, moves.NewCards),
                PowerTold = skipped == null ? null : ForecastPowerTold(type, skipped, read), NotIntoTheDeck = skipped != null && !moves.IntoTheDeck,
                About = skipped is { Count: > 0 } ? WhoseEvents(type, acting, read) : SkipAbout.Anyone,
            });
        }
        return gaps;
    }

    /// <summary>
    /// Some step of a read turn's-end <paramref name="program"/> may run as the enemies' side's turn ends for an owner of that side or the players':
    /// its condition isn't known to fail there, the side ending the enemies' (HookFact.EnemiesTurn) and its owner taking part only when an enemy
    /// (HookFact.TakesPart, OwnersTurn, CreatureOnEndingSide of the owner).
    /// </summary>
    private static bool ActsAtTheirTurnEnd(HookProgram program, bool enemyOwner) => program.Steps.Any(step => Holds(step.When, enemyOwner, enemiesSide: true) != 0m);

    /// <summary>The hooks of the players' next turn's start, in the order it runs them (CombatManager.StartTurn, SetupPlayerTurn, the AutoPrePlay phase).</summary>
    private static readonly string[] TurnStartRunOrder =
    {
        "BeforeSideTurnStart", "AfterBlockCleared", "AfterEnergyReset", "AfterEnergyResetLate", "BeforeHandDraw", "BeforeHandDrawLate",
        "AfterPlayerTurnStartEarly", "AfterPlayerTurnStart", "AfterPlayerTurnStartLate", "AfterSideTurnStart", "AfterSideTurnStartLate", "AfterAutoPrePlayPhaseEntered",
    };

    /// <summary>The running game's listeners the players' next turn's start doesn't follow (TurnStartGap, decision #306), for SimModels (on a worker, with the models).</summary>
    public static IEnumerable<TurnStartGap> TurnStartGaps() => TurnStartGaps(Diagnostics.CoverageLedger.ModelTypes(), RuntimeCode.Read);

    /// <summary>
    /// Every power and relic class of <paramref name="types"/> whose code acts as the players' next turn starts (a turn's-start hook it overrides:
    /// TurnStartRunOrder) and that a projection doesn't follow there, with why, and for which owners it may act (decision #306): one with no model
    /// (not hand-written, not read whole and compiled), or a hand-written one whose model doesn't answer that hook. A hook that doesn't read acts
    /// for both kinds of owner; a read one acts unless every step waits on what doesn't hold as the players' turn starts (an enemy owner taking
    /// part, the enemies' side: HookFact.TakesPart, EnemiesTurn; the hook's player its owner: EventIsOwners). A class read whole at the reviewed
    /// builds that isn't now is unread already (every simulation it's in is unknown: Specs), so it isn't listed.
    /// </summary>
    public static List<TurnStartGap> TurnStartGaps(IEnumerable<Type> types, Func<MethodBase, List<CodeOp>> read)
    {
        var all = types.ToList();
        var gaps = new List<TurnStartGap>();
        foreach (var type in HookReader.Powers(all).Concat(HookReader.Relics(all)).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            var handWritten = SimModels.HandWritten(type.Name);
            if (handWritten == null && ReadWholeAtReview.Contains(type.Name)) continue;
            var starts = HookReader.RunHooks(type).Select(hook => hook.Name).Where(TurnStartRunOrder.Contains).ToHashSet(StringComparer.Ordinal);
            if (starts.Count == 0) continue;
            ModelReading reading;
            try { reading = HookReader.Read(type, read); }
            catch (Exception exception)
            {
                gaps.Add(new TurnStartGap(type.Name, $"{type.Name}'s hooks couldn't be read ({exception.GetType().Name}): what it does as your turn starts isn't simulated") { ActsForAnEnemy = true, ActsForAPlayer = true });
                continue;
            }
            if (handWritten == null && reading.Whole && Compiles(reading.Spec) == null) continue; // modelled from its code: it runs there itself
            var (forEnemy, forPlayer) = (false, false);
            string? first = null;
            var acting = new List<string>();
            foreach (var hook in TurnStartRunOrder.Where(starts.Contains))
            {
                if (handWritten != null && handWritten.Overrides(hook)) continue; // its hand-written model answers it
                var hookReading = reading.Hooks.FirstOrDefault(each => each.Hook == hook);
                bool enemy, player;
                if (hookReading is not { Translated: true } || !EnumNames.TryParse<HookName>(hook, out var name))
                    (enemy, player) = NotReadActsFor(type, hook, hookReading, read, enemiesSide: false);
                else if (reading.Spec.Of(name) is not { } program) (enemy, player) = (false, false); // read: nothing it runs there
                else (enemy, player) = (ActsAsYourTurnStarts(program, enemyOwner: true), ActsAsYourTurnStarts(program, enemyOwner: false));
                if ((enemy || player) && first == null)
                    first = hookReading is { Read: false } ? $"{hook} ({hookReading.Gap})" : hookReading is { Unknown: { } unknown } ? $"{hook} ({unknown})"
                        : handWritten != null ? $"{hook}, which its hand-written model doesn't answer" : $"{hook}, its other hooks not read ({string.Join("; ", reading.Gaps.Take(1))})";
                if (enemy || player) acting.Add(hook);
                forEnemy |= enemy;
                forPlayer |= player;
            }
            if (handWritten != null && !forEnemy && !forPlayer) continue; // answered, or never acting there
            var why = first != null ? $"{type.Name} acts as your turn starts and isn't simulated there: {first}"
                : $"{type.Name} isn't modelled, and its turn's-start hooks never act as your turn starts";
            var skipped = acting.Count > 0 ? ForecastCommands(type, acting, read) : null;
            var moves = MovesIn(type, acting, read);
            gaps.Add(new TurnStartGap(type.Name, why)
            {
                ActsForAnEnemy = forEnemy, ActsForAPlayer = forPlayer, ForecastIgnores = skipped != null, Tells = skipped == null ? null : ForecastTells(type.Assembly, skipped, read, moves.NewCards),
                PowerTold = skipped == null ? null : ForecastPowerTold(type, skipped, read), NotIntoTheDeck = skipped != null && !moves.IntoTheDeck,
                About = skipped is { Count: > 0 } ? WhoseEvents(type, acting, read) : SkipAbout.Anyone,
            });
        }
        return gaps;
    }

    /// <summary>
    /// For which owners a hook body not translated may act as a side's turn ends or starts (the enemies' when <paramref name="enemiesSide"/>, else the
    /// players'): one never run acts for neither; any other for both, unless the tests its every step waits on (its leading guard, read even where the
    /// rest isn't: decision #630) fail there for an owner (Chains of Binding's participants.Contains(base.Owner), which no player passes as the enemies'
    /// side's turn ends).
    /// </summary>
    private static (bool Enemy, bool Player) NotReadActsFor(Type type, string hook, HookReading? hookReading, Func<MethodBase, List<CodeOp>> read, bool enemiesSide)
    {
        if (hookReading?.NotRun != null) return (false, false);
        if (HookReader.Guard(type, hook, read) is not { } guard) return (true, true);
        return (Holds(guard, enemyOwner: true, enemiesSide) != 0m, Holds(guard, enemyOwner: false, enemiesSide) != 0m);
    }

    /// <summary>Some step of a read turn's-start <paramref name="program"/> may run as the players' next turn starts for an owner of that side or the enemies'.</summary>
    private static bool ActsAsYourTurnStarts(HookProgram program, bool enemyOwner) => program.Steps.Any(step => Holds(step.When, enemyOwner, enemiesSide: false) != 0m);

    /// <summary>
    /// A condition's value as a side's turn ends or starts (the enemies' when <paramref name="enemiesSide"/>, else the players') for an owner of a
    /// side (null: not known there).
    /// </summary>
    private static decimal? Holds(HookValue? value, bool enemyOwner, bool enemiesSide)
    {
        static decimal? Truth(bool holds) => holds ? 1m : 0m;
        switch (value)
        {
            case null: return 1m;
            case HookConstant constant: return constant.Value;
            case HookTest test: return Holds(test.Test, enemyOwner, enemiesSide);
            case HookBound bound: return Holds(bound.Value, enemyOwner, enemiesSide);
            case HookNot not: return Holds(not.Inner, enemyOwner, enemiesSide) is { } inner ? Truth(inner == 0m) : null;
            case HookFactValue { Fact: HookFact.EnemiesTurn }: return Truth(enemiesSide);
            case HookFactValue { Fact: HookFact.TakesPart or HookFact.OwnersTurn }: return Truth(enemyOwner == enemiesSide);
            case HookFactValue { Fact: HookFact.CreatureOnEndingSide, Creature.Who: HookWho.Owner }: return Truth(enemyOwner == enemiesSide);
            // The player whose turn starts is its owner (a SetupPlayerTurn hook's player == base.Owner): never an enemy.
            case HookFactValue { Fact: HookFact.EventIsOwners } when !enemiesSide && enemyOwner: return 0m;
            case HookMath { Operation: HookOperation.And } both:
            {
                var (left, right) = (Holds(both.Left, enemyOwner, enemiesSide), Holds(both.Right, enemyOwner, enemiesSide));
                return left == 0m || right == 0m ? 0m : left != null && right != null ? 1m : null;
            }
            case HookMath { Operation: HookOperation.Or } either:
            {
                var (left, right) = (Holds(either.Left, enemyOwner, enemiesSide), Holds(either.Right, enemyOwner, enemiesSide));
                return left is { } leftValue && leftValue != 0m || right is { } rightValue && rightValue != 0m ? 1m : left == 0m && right == 0m ? 0m : null;
            }
            case HookMath { Operation: HookOperation.Equal or HookOperation.NotEqual } compare:
            {
                if (Holds(compare.Left, enemyOwner, enemiesSide) is not { } left || Holds(compare.Right, enemyOwner, enemiesSide) is not { } right) return null;
                return Truth((left == right) == (compare.Operation == HookOperation.Equal));
            }
            default: return null;
        }
    }

    /// <summary>What becomes of a card class's own hooks read (decision #535): every class is one of these, none in between (CardReadScanTests).</summary>
    internal enum CardReadStatus
    {
        /// <summary>Read whole, nothing to run (no hook of its own the engine runs, no command in hand).</summary>
        Nothing,
        /// <summary>Read whole and compiled: a listener from its owner's piles.</summary>
        Read,
        /// <summary>Its only gaps are its code in its owner's hand as the turn ends, reviewed as unfollowed (decision #510: Debt, Doubt, Shame).</summary>
        Reviewed,
        /// <summary>Unread: a simulation with it in a player's piles is unknown, with the reason.</summary>
        Unread,
    }

    /// <summary>
    /// A card class's reading's status (decision #535): read whole (nothing to run, or a listener), or reviewed (its only gaps its turn-end code in hand,
    /// unfollowed by review: decision #510), else unread with its gaps, whatever they are: a hook neither run nor reviewed with nowhere to be unknown
    /// (decision #515), its unknown where it acts that would run nowhere, its own value an upgrade of a copy can change, its copy's own facts, code in hand
    /// not read, a reading that doesn't compile. Before, a class with any other gap (one of its own values, its copy's facts) was neither, its hooks
    /// silently nothing.
    /// </summary>
    internal static (CardReadStatus Status, string? Why) CardStatusOf(string name, ModelReading reading)
    {
        // Its command as it acts in hand at the turn's end (decision #503: Regret's OnTurnEndInHand) is a program to run too.
        if (reading.Whole && reading.Spec.Hooks.Count == 0 && reading.Spec.Commands == null) return (CardReadStatus.Nothing, null);
        string? notCompiled = null;
        if (reading.Whole && (notCompiled = Compiles(reading.Spec)) is null) return (CardReadStatus.Read, null);
        var gaps = notCompiled != null ? new[] { "(compiled): gap: " + notCompiled } : reading.Gaps.ToArray();
        if (ReadWholeAtReview.Contains(name))
            return (CardReadStatus.Unread, $"{name}'s hooks couldn't be read from the game's code (a game update?): what it does isn't simulated ({string.Join("; ", gaps)})");
        // One that acts in its owner's hand as the turn ends, not modelled, is unread unless its review says why not (decision #510: Doubt's Weak, Shame's
        // Frail and Debt's gold, unfollowed): what it does there would otherwise silently be nothing.
        var reviewedInHand = Diagnostics.CardCoverage.ActsInHandReviewed.ContainsKey(name);
        if (reading.ActsInHand() && !reviewedInHand)
            return (CardReadStatus.Unread, $"{name} acts in your hand as your turn ends, and its code there isn't read: what it does isn't simulated ({string.Join("; ", gaps)})");
        if (notCompiled == null && reviewedInHand
            && reading.Hooks.Where(hook => !hook.Read).All(hook => hook.Hook is ReadModel.TurnEndInHandCommand or HookReader.ActsInHandReading))
            return (CardReadStatus.Reviewed, null);
        return (CardReadStatus.Unread, $"{name} has a hook the simulator doesn't follow: what it does isn't simulated ({string.Join("; ", gaps)})");
    }

    /// <summary>Why the simulator can't compile a spec read whole (ReadModel's constructor refuses it), or null when it can.</summary>
    private static string? Compiles(ModelSpec spec)
    {
        try { _ = new ReadModel(spec); return null; }
        catch (InvalidOperationException exception) { return exception.Message; }
    }

    /// <summary>A Proc Tags row exists for the class (SettingsCatalog.Sources): a read model gets its commands' tab only then.</summary>
    internal static bool HasTabRow(string name) => Menu.SettingsCatalog.Sources.Any(source => source.Type == name && source.Tag != null && source.TagPrefix == "proc:");

    /// <summary>
    /// A class that read whole at the reviewed builds and doesn't now, or a card acting in hand neither read nor reviewed (decision #510): kept for Report, on the game's thread (the models are read on a worker:
    /// SimModels.StartReading). Written once, by the read, before the models are published.
    /// </summary>
    private static void Unread(string name, string why) => _unread.Enqueue((name, why));

    private static readonly System.Collections.Concurrent.ConcurrentQueue<(string Name, string Why)> _unread = new();
    private static bool _logged;

    /// <summary>
    /// Reports each class read at the reviewed builds whose hooks the running game's code no longer reads (once a launch: the models are read
    /// once, and the reporter keeps one report per class), logged once. On the game's thread: at the mod's load, once the reporter starts, and
    /// once the read is over (SimWait.Models); nothing before the read is over.
    /// </summary>
    public static void Report()
    {
        if (!SimModels.Loaded) return;
        if (!_logged)
        {
            _logged = true;
            foreach (var (_, why) in _unread) ModEntry.Log.Warn($"[sim] {why}");
        }
        if (Sts2Mods.Core.Diagnostics.ErrorReporter.Instance is not { } reporter) return;
        foreach (var (name, why) in _unread)
            reporter.Mismatch("read-models", $"Model not read from the game's code: {name}", new[] { "read-models", name },
                $"{why}\nGame {Diagnostics.CoverageLedger.SafeGameVersion()}, reviewed {Diagnostics.SupportedVersions.Beta} (beta) and {Diagnostics.SupportedVersions.Main} (main). " +
                "Every simulation with it is shown as unknown until the reader reads it again (HookProgramTests on the new decompile).",
                tags: new Dictionary<string, string> { ["check"] = "read-models", ["source"] = name });
    }
}
