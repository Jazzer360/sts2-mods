using System.Collections.Immutable;
using System.Reflection;
using SpireQoL.Procs.Programs;
using static SpireQoL.Procs.Programs.GameTypes;

namespace SpireQoL.Sim;

/// <summary>One hook body of a power or a relic as read (decision #195): translated into the simulator's program, or a named gap with why.</summary>
public sealed record HookReading(string Hook, string? Gap)
{
    /// <summary>What the reader would need to read the body, where it stopped (set with every gap: decision #195, round eight).</summary>
    public ReaderCapability? Capability { get; init; }

    /// <summary>A reason the simulator never runs this hook body (outside fights, past the simulated turns): nothing of it to translate.</summary>
    public string? NotRun { get; init; }

    /// <summary>Where the reader stopped in a body reviewed as one no simulation needs (HookReader.ReviewedHooks, decision #903); null for any other.</summary>
    public string? ReviewedGap { get; init; }

    /// <summary>
    /// The gap of a body read as unknown where it runs (a power's AfterRemoved that doesn't read: UnknownStep), so the class's other hooks stay
    /// read; null for any other.
    /// </summary>
    public string? Unknown { get; init; }

    /// <summary>
    /// A returned value's hook with a gap after its first way (decision #650: Translation.ReadToTheGap): each way before the gap, the first that holds,
    /// then unknown. The hook stays a gap for its class (nothing runs this); a question that follows only ways ending before the gap can ask it.
    /// </summary>
    public HookValue? ReadToTheGap { get; init; }

    /// <summary>Read: translated, never run in a simulation for a reason given, or unknown where it runs.</summary>
    public bool Read => Gap == null;

    /// <summary>Translated into the simulator's program (not only never run, nor unknown).</summary>
    public bool Translated => Gap == null && NotRun == null && Unknown == null;

    public override string ToString() => Hook + (Gap != null ? ": " + Gap + InPart : NotRun != null ? ": not run: " + NotRun : Unknown != null ? ": unknown where it runs: " + Unknown : ": read");

    /// <summary>How many of its ways are read before its gap, where any are.</summary>
    private string InPart => ReadToTheGap is { } gap && HookBound.Through(gap) is HookWays { Ways: var ways } && ways.Count(way => way.Value is not HookUnknown) is var read
        ? $" (read to the gap: {read} {(read == 1 ? "way" : "ways")} before it)" : "";
}

/// <summary>A power's or a relic's hooks as read from its code: its program (ModelSpec), and each hook body read or a named gap.</summary>
public sealed record ModelReading(ModelSpec Spec, IReadOnlyList<HookReading> Hooks)
{
    /// <summary>Every hook body is read: the class can be modelled from its code alone.</summary>
    public bool Whole => Hooks.All(hook => hook.Read);

    /// <summary>The hooks that don't read, by name, where none of its others is read either (each not run for a reason); null where one is (decision #903).</summary>
    public IReadOnlyList<string>? OnlyGaps => Hooks.All(hook => hook.NotRun != null || !hook.Read) ? Hooks.Where(hook => !hook.Read).Select(hook => hook.Hook).ToList() : null;

    public IEnumerable<string> Gaps => Hooks.Where(hook => !hook.Read).Select(hook => hook.ToString());

    /// <summary>
    /// The card acts, or may act, in its owner's hand as the turn ends (decision #510): its reading holds its OnTurnEndInHand, or a gap on whether it acts
    /// there at all (HookReader.ActsInHandReading).
    /// </summary>
    public bool ActsInHand() => Hooks.Any(hook => hook.Hook is ReadModel.TurnEndInHandCommand or HookReader.ActsInHandReading);

    /// <summary>A monster's own state its hooks store that only its looks read, its stores left out (decision #430: Lagavulin Matriarch's IsShellAwake).</summary>
    public IReadOnlyList<string> LooksOnlyState { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Reads a power's or a relic's hooks (the game's virtual methods it overrides) into the simulator's hook programs (decision #195): each body
/// read by ProgramReader, each command translated once for every model that calls it (the commands' translators: GainBlock, Damage, Draw,
/// GainEnergy, Apply, a power's own removal), each test of the hook's parameters translated once into a HookFact (HookFacts), the values
/// (base.Amount, DynamicVars, constants, arithmetic) as expressions, and a Modify hook's returns as the value of the first way that holds.
/// Works on any branch's types (the loaded game's, or an assembly file's in the tests): types and members are matched by name.
/// </summary>
public static partial class HookReader
{
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>The commands a hook's code calls that are translated, and into what (HookReaderTests holds every command every power and relic calls to this or a gap).</summary>
    internal static readonly IReadOnlyDictionary<string, string> CommandsTranslated = new Dictionary<string, string>
    {
        ["CreatureCmd.GainBlock"] = "GainBlockStep: block for the owner through the block pipeline (its amount and props, or its BlockVar's)",
        ["CreatureCmd.Damage"] = "DamageStep: damage to every hittable enemy, a random one (a branch each), the creature a power landed on or the owner, from the owner or no one",
        ["CreatureCmd.Heal"] = "HealStep: the owner heals, up to its max HP",
        ["CreatureCmd.GainMaxHp"] = "GainMaxHpStep: the owner's max HP raised by its amount, then healed by it",
        ["CreatureCmd.LoseMaxHp"] = "LoseMaxHpStep: a player the hook's code names (a hit's target, the owner) loses max HP, HP above the new max lost first as damage",
        ["CreatureCmd.LoseBlock"] = "LoseBlockStep: the owner loses up to that much block, AfterBlockBroken told when it breaks, its remover the owner or no one",
        ["OstyCmd.Summon"] = "SummonStep: a summon for its owner, the player who played the card or the hit's dealer's player, as OstyCmd.Summon runs (SimEngine.Summon)",
        ["CreatureCmd.Stun"] = "StunStep: the owner (an enemy) stunned, when the stunned move it's given calls no command",
        ["CreatureCmd.Kill"] = "KillStep: the owner killed: an enemy marked killed by its power, a player losing all their HP unless a death prevention holds it back; KillEachStep: each of a list the code works out (a foreach killing its item: DoomPower.DoomKill)",
        ["Hook.AfterDiedToDoom"] = "KillEachStep.Tells: the listeners told the list a kill went over (DoomPower.DoomKill, after its foreach)",
        ["CreatureCmd.Escape"] = "EscapeStep: the owner (an enemy alive) leaves the fight with its powers, no death's hooks (SimEngine.Escape: Battleworn Dummy's time limit, decision #623)",
        ["CardPileCmd.Draw"] = "DrawStep: cards drawn by the owner, each a card event",
        ["CardPileCmd.AutoPlayFromDrawPile"] = "AutoPlayFromDrawStep: cards played from the top of the owner's draw pile, free, as the engine auto-plays them",
        ["CardPileCmd.Add"] = "PickToHandStep: each card the owner picked from their draw pile put into their hand (a loop over the pick), the rest to the discard pile once it's full; ReturnToHandStep: a card's own copy moving itself into its owner's hand (decision #549)",
        ["PlayerCmd.GainEnergy"] = "GainEnergyStep: energy for the owner, each a card event",
        ["PlayerCmd.LoseEnergy"] = "LoseEnergyStep: energy off the owner, never below 0, no hooks",
        ["PlayerCmd.GainStars"] = "GainStarsStep: stars for the owner, one stars-gained event (as a card's)",
        ["PowerCmd.Apply"] = "ApplyPowerStep: the power on the owner, every hittable enemy, a random hittable enemy (a branch per target) or the creature a power landed on, applied by the owner",
        ["PowerCmd.Remove"] = "RemovePowerStep: the power itself goes (PowerCmd.Remove(this))",
        ["ArrowCmd.DislodgeArrow"] = "DislodgeArrowStep: an arrow of the power itself pulled out, back to its applier's player, each an arrow-dislodged event (ArrowCmd.DislodgeArrow(combatState, this, ...))",
        ["PowerModel.SetAmount"] = "SetAmountStep: the power itself set to an amount outside a command (this.SetAmount(...)), no hook told",
        ["PowerCmd.Decrement"] = "DecrementPowerStep: the power itself goes down by one (PowerCmd.Decrement(this))",
        ["PowerCmd.TickDownDuration"] = "DecrementPowerStep: the power itself goes down by one, unless its SkipNextDurationTick spends the tick (PowerCmd.TickDownDuration(this))",
        ["OrbCmd.Channel"] = "ChannelStep: an orb of the kind named channeled for the owner",
        ["OrbCmd.EvokeLast"] = "EvokeLastStep: the owner's last orb evoked and dequeued",
        ["OrbCmd.Passive"] = "OrbPassiveStep: the owner's front orb's passive with no target, the trigger-count hooks left out (Loop's, decision #587); in a loop over the owner's orbs, each one's in turn, its count the hooks' where it asks them (Emotion Chip's, decision #590)",
        ["CardCmd.Upgrade"] = "UpgradeCardStep: the card played upgraded, its later plays its upgraded copy's",
        ["CardCmd.AutoPlay"] = "AutoPlayItselfStep: a card's own copy playing itself, free, with no target given (decision #553: Howl from Beyond's from its owner's exhaust pile); AutoPlayDrawnStep: a draw hook's card drawn playing from its owner's hand (decision #718: Hellraiser's); AutoPlayFromHandStep: a random card of its owner's hand a filter lets through (their Attacks, their cheapest) playing as their turn's auto-play phase starts (decision #756: Stampede's, Simpleton's); AutoPlayLastPlayedStep: a copy of the last card a question to the fight's log finds playing as its owner's next turn starts (decision #910: History Course's)",
        ["CardCmd.ApplyKeyword"] = "ApplyKeywordStep: a keyword added to the card played, for its later plays",
        ["CardCmd.AfflictAndPreview"] = "AfflictDrawnCardStep: the card a draw hook is told of afflicted, unless it has an affliction already (decision #891: Chains of Binding's Bound)",
    };

    /// <summary>
    /// The hooks the simulator answers with a read program (HookName), and the hooks it never runs for any model, with why: outside the turns a
    /// simulation covers, or not combat at all. Any other hook a class overrides is a named gap.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> NotRun = new Dictionary<string, string>
    {
        ["InitInternalData"] = "makes the model's own data when it's added: its fields start as the adapter reads them",
        ["AfterCombatEnd"] = "after the fight: no prediction reaches it",
        ["AfterCombatVictory"] = "after the fight: no prediction reaches it",
        ["AfterCombatVictoryEarly"] = "after the fight: no prediction reaches it",
        ["BeforeCombatStart"] = "before the fight: the state is read after it",
        ["BeforeCombatStartLate"] = "before the fight: the state is read after it",
        ["AfterRoomEntered"] = "entering a room: outside the fight's turns",
        ["BeforeRoomEntered"] = "entering a room: outside the fight's turns",
        // A Dread act's dominion's templates (DominionModel, beta only: decision #698), no hooks of the game's own: each read inside the hook that calls it.
        ["AfterEnemiesEnteredCombat"] = "a dominion's template, read where DominionModel's own hooks call it: AfterCreatureAddedToCombat as an enemy joins (decision #695), AfterRoomEntered as the room is entered",
        ["AfterPlayersEnteredCombat"] = "a dominion's template, called once from DominionModel's BeforeCombatStart: before the fight, the state read after it",
        ["AfterObtained"] = "when the relic is obtained: outside the fight's turns",
        // Decision #313: a potion discarded is no decision the simulator follows (a procure is: decision #362, AfterPotionProcured read).
        ["AfterPotionDiscarded"] = "a potion discarded: no simulated decision discards one",
        // PlayerCombatState.MaxEnergy is read only as a player's turn starts (ResetEnergy, AddMaxEnergyToCurrent in CombatManager.SetupPlayerTurn), and a
        // projection of a later turn doesn't follow energy (decision #308).
        ["ModifyMaxEnergy"] = "a player's max energy, read only to set their energy as a turn starts: no simulation follows a later turn's energy",
        // Hook.ModifyHandDraw and AfterModifyingHandDraw are asked only as a player's turn starts (CombatManager.SetupPlayerTurn's hand draw), which a
        // projection leaves out (decision #306: a roll). What a ModifyHandDraw adds is read for the bonus it pays then (decision #483: HandDrawSteps).
        ["ModifyHandDraw"] = "the players' next turn's hand draw, which no simulation makes: what it adds is read as a bonus that turn pays (decision #483)",
        ["AfterModifyingHandDraw"] = "the players' next turn's hand draw, which no simulation makes",
    };

    /// <summary>
    /// The game's values a model's code sets that only show (on a card, in a tooltip): no code a fight runs reads them (AfflictionModel.Amount:
    /// Vital Spark sets its cards' Tainted amount; only the affliction's tooltip and the multiplayer checksum read it). A catalog scan holds every
    /// one to that on both branches (ShownOnlyValueTests): a game update whose code reads one fails it.
    /// </summary>
    internal static readonly IReadOnlySet<string> ShownOnly = new HashSet<string>(StringComparer.Ordinal)
    {
        "AfflictionModel.set_Amount",
        // Whether Lagavulin Matriarch is awake, and its sleeping effect: its animator's states and its effect's Stop read them (decision #307); its
        // WakeUpMove reads IsAwake only to set it (if (!_isAwake) IsAwake = true). What it does in a fight is its Asleep power's and its move rules'.
        "LagavulinMatriarch.set_IsAwake",
        "LagavulinMatriarch.set_SleepingVfx",
        // Whether the Battleworn Dummy ran out of time (its time limit's last turn's end, before it escapes: decision #623): only the event reads it, as it
        // resumes once the fight is over (BattlewornDummy.Resume: its defeat page, no reward), and the save keeps it.
        "BattlewornDummyEventEncounter.set_RanOutOfTime",
    };

    /// <summary>
    /// The hooks that run only as the players' turn starts (CombatManager.SetupPlayerTurn and RunAutoPrePlayPhase, for the players starting a turn): after a
    /// simulation's horizon, which ends with the enemy turn, whatever their bodies do.
    /// </summary>
    private static readonly HashSet<string> PlayersTurnStartHooks = new(StringComparer.Ordinal) { "AfterPlayerTurnStartEarly", "AfterPlayerTurnStart", "AfterPlayerTurnStartLate", "AfterEnergyReset", "AfterEnergyResetLate", "BeforeHandDraw", "BeforeHandDrawLate", "AfterAutoPrePlayPhaseEntered" };

    /// <summary>
    /// The hooks that run as either side's turn starts (CombatManager.StartTurn): a simulation reaches the enemies' (HookName.BeforeSideTurnStart,
    /// AfterBlockCleared, AfterSideTurnStart, AfterSideTurnStartLate: its participants the enemies). A relic's body whose every command and store waits
    /// on its owner, a player, taking part acts only as the players' next turn starts: past the horizon.
    /// </summary>
    private static readonly HashSet<string> SideTurnStartHooks = new(StringComparer.Ordinal) { "BeforeSideTurnStart", "AfterBlockCleared", "AfterSideTurnStart", "AfterSideTurnStartLate" };

    /// <summary>The hook runs as a side's turn starts: the enemies', or the players' next turn in a projection (decision #306).</summary>
    internal static bool StartsATurn(string? hook) => hook != null && SideTurnStartHooks.Contains(hook);

    /// <summary>The hook runs only as a player's next turn starts (CombatManager.SetupPlayerTurn's hooks), which only a projection runs (decision #306).</summary>
    internal static bool StartsAPlayersTurn(string? hook) => hook != null && PlayersTurnStartHooks.Contains(hook);

    /// <summary>
    /// A class's programs as the turn a play is in runs them (decision #306): the players' next turn's start left out (its SetupPlayerTurn hooks, and
    /// each side turn's-start step that can't run as the enemies' turn starts), which only a projection runs. What its tab, its payouts and its
    /// flags are read from: what a play and a turn's end make it do.
    /// </summary>
    private static List<HookProgram> InTheTurn(IEnumerable<HookProgram> programs, ModelKind kind) =>
        programs.Where(program => !StartsAPlayersTurn(program.Hook.ToString()))
            .Select(program => StartsATurn(program.Hook.ToString()) ? program with { Steps = program.Steps.Where(step => AsTheEnemiesTurnStarts(step.When, kind) != 0m).ToList() } : program)
            .Where(program => program.Returns != null || program.Steps.Count > 0).ToList();

    /// <summary>
    /// A condition's value as the enemies' side's turn starts, as far as it's known before the fight (null: not known): their side's turn
    /// (HookFact.EnemiesTurn); a relic's owner, a player, isn't among their participants (HookFact.TakesPart, OwnersTurn), nor the creature a hook
    /// is told of there (AfterBlockCleared's: one of the side whose turn starts, decision #567).
    /// </summary>
    private static decimal? AsTheEnemiesTurnStarts(HookValue? value, ModelKind kind)
    {
        static decimal Truth(bool holds) => holds ? 1m : 0m;
        switch (value)
        {
            case null: return 1m;
            case HookConstant constant: return constant.Value;
            case HookTest test: return AsTheEnemiesTurnStarts(test.Test, kind);
            case HookNot not: return AsTheEnemiesTurnStarts(not.Inner, kind) is { } inner ? Truth(inner == 0m) : null;
            case HookFactValue { Fact: HookFact.EnemiesTurn }: return 1m;
            case HookFactValue { Fact: HookFact.TakesPart or HookFact.OwnersTurn } when kind == ModelKind.Relic: return 0m;
            case HookFactValue { Fact: HookFact.SameCreature, Creature: { Who: HookWho.Asked, PetOwner: false }, Other: { Who: HookWho.Owner, PetOwner: false } }
                or HookFactValue { Fact: HookFact.SameCreature, Creature: { Who: HookWho.Owner, PetOwner: false }, Other: { Who: HookWho.Asked, PetOwner: false } }
                when kind == ModelKind.Relic:
                return 0m;
            case HookMath { Operation: HookOperation.And } both:
            {
                var (left, right) = (AsTheEnemiesTurnStarts(both.Left, kind), AsTheEnemiesTurnStarts(both.Right, kind));
                return left == 0m || right == 0m ? 0m : left != null && right != null ? 1m : null;
            }
            case HookMath { Operation: HookOperation.Or } either:
            {
                var (left, right) = (AsTheEnemiesTurnStarts(either.Left, kind), AsTheEnemiesTurnStarts(either.Right, kind));
                return left is { } leftValue && leftValue != 0m || right is { } rightValue && rightValue != 0m ? 1m : left == 0m && right == 0m ? 0m : null;
            }
            default: return null;
        }
    }

    /// <summary>
    /// The hooks that run as either side's turn ends (Hook.BeforeSideTurnEnd: VeryEarly, Early, then its own; Hook.AfterSideTurnEnd, then Late): a
    /// simulation reaches both, the players' as your turn ends and the enemies' after their turn (CombatManager.EndEnemyTurnInternal).
    /// </summary>
    private static readonly HashSet<string> SideTurnEndHooks = new(StringComparer.Ordinal)
    {
        "BeforeSideTurnEndVeryEarly", "BeforeSideTurnEndEarly", "BeforeSideTurnEnd", "AfterSideTurnEnd", "AfterSideTurnEndLate",
    };

    /// <summary>The hook runs as a side's turn ends (the players' or the enemies': the side ending is a fact of the turn's end it runs at).</summary>
    internal static bool EndsATurn(string? hook) => hook != null && SideTurnEndHooks.Contains(hook);

    /// <summary>
    /// A collection's methods that only ask (they change nothing of the model's own data); a dictionary's entry's parts as a foreach goes over it
    /// (KeyValuePair's Key, Value and Deconstruct: Dampen's AfterRemoved, decision #632).
    /// </summary>
    private static readonly HashSet<string> CollectionQueries = new(StringComparer.Ordinal)
    {
        "Contains", "ContainsKey", "ContainsValue", "TryGetValue", "get_Count", "get_Item", "get_Keys", "get_Values", "GetEnumerator", "IndexOf", "Peek", "ToArray",
        "get_Key", "get_Value", "Deconstruct",
    };

    /// <summary>The virtual methods a class overrides that aren't hooks: how it looks, its text, its numbers' display.</summary>
    private static readonly HashSet<string> NotHooks = new(StringComparer.Ordinal) { "ToString", "Equals", "GetHashCode", "DeepCloneFields", "AfterCloned" };

    /// <summary>The game's power classes among <paramref name="types"/>.</summary>
    public static IEnumerable<Type> Powers(IEnumerable<Type> types) => types.Where(type => type.Namespace == "MegaCrit.Sts2.Core.Models.Powers" && !type.IsNested && !type.IsAbstract && Derives(type, "PowerModel"));

    /// <summary>The game's relic classes among <paramref name="types"/>.</summary>
    public static IEnumerable<Type> Relics(IEnumerable<Type> types) => types.Where(type => type.Namespace == "MegaCrit.Sts2.Core.Models.Relics" && !type.IsNested && !type.IsAbstract && Derives(type, "RelicModel"));

    /// <summary>The game's virtual methods a class overrides (its hooks), not its properties.</summary>
    public static IEnumerable<MethodInfo> Hooks(Type type) => type.GetMethods(Declared)
        .Where(method => method.IsVirtual && !method.Attributes.HasFlag(MethodAttributes.NewSlot) && !method.IsSpecialName && !NotHooks.Contains(method.Name));

    /// <summary>
    /// The hooks a class runs: its own, and those of the abstract game classes it's built on that it doesn't override (decision #400:
    /// PiercingWailPower declares none, its TemporaryStrengthPower base gives the Strength back as its owner's turn ends).
    /// </summary>
    public static IEnumerable<MethodInfo> RunHooks(Type type)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var current = type; current != null && (current == type || current.IsAbstract) && current.Namespace?.StartsWith("MegaCrit", StringComparison.Ordinal) == true
             && current.Name is not ("PowerModel" or "RelicModel"); current = current.BaseType)
            foreach (var hook in Hooks(current))
                if (seen.Add(hook.Name)) yield return hook;
    }

    /// <summary>
    /// A class's own commands others can call: its public methods that aren't hooks, return a Task and take nothing (PoisonPower.Trigger, which
    /// Outbreak calls on each enemy's poison).
    /// </summary>
    public static IEnumerable<MethodInfo> OwnCommands(Type type) => type.GetMethods(Declared)
        .Where(method => method.IsPublic && !method.IsStatic && !method.IsVirtual && !method.IsSpecialName && method.GetParameters().Length == 0 && method.ReturnType.Name == nameof(Task))
        .OrderBy(method => method.Name, StringComparer.Ordinal);

    /// <summary>Reads a power's or a relic's hooks with <paramref name="read"/> (the loaded game's code, or an assembly file's).</summary>
    public static ModelReading Read(Type type, Func<MethodBase, List<CodeOp>> read)
    {
        if (Derives(type, "CardModel")) return ReadCard(type, read);
        var kind =Derives(type, "RelicModel") ? ModelKind.Relic : Derives(type, "MonsterModel") ? ModelKind.Monster : ModelKind.Power;
        // Reviewed whole as changing nothing a simulation follows (decision #903): none of its hooks runs.
        if (ReviewedClasses.TryGetValue(type.Name, out var whole))
            return new ModelReading(new ModelSpec(type.Name, kind, Array.Empty<HookProgram>()),
                RunHooks(type).OrderBy(method => method.Name, StringComparer.Ordinal).Select(hook => new HookReading(hook.Name, null) { NotRun = "reviewed: " + whole }).ToList());
        var reader = new Translation(type, kind, read);
        var programs = new List<HookProgram>();
        var readings = new List<HookReading>();
        // A monster's hooks are the game's virtual methods it overrides, not its looks or its move rules' construction (MonsterCode.Hooks).
        foreach (var hook in RunHooks(type).Where(hook => kind != ModelKind.Monster || MonsterCode.IsHook(hook)).OrderBy(method => method.Name, StringComparer.Ordinal))
        {
            var (program, gap, notRun) = kind == ModelKind.Monster ? reader.MonsterHook(hook) : reader.Hook(hook);
            // A hook that doesn't read and was reviewed as changing nothing a simulation follows (decision #903): the class's other hooks run.
            if (gap != null && ReviewedHooks.TryGetValue($"{type.Name}.{hook.Name}", out var reviewed))
            {
                readings.Add(new HookReading(hook.Name, null) { NotRun = "reviewed: " + reviewed, ReviewedGap = gap.Value.Text });
                continue;
            }
            // A power's AfterRemoved runs only as it goes (PowerCmd.Remove): one that doesn't read is unknown there (UnknownStep: the simulation
            // carries why, decision #288), and its class's other hooks stay read, since what a simulation does may never remove it.
            if (gap != null && kind == ModelKind.Power && hook.Name == nameof(HookName.AfterRemoved))
            {
                readings.Add(new HookReading(hook.Name, null) { Unknown = gap.Value.Text });
                programs.Add(new HookProgram(HookName.AfterRemoved, new HookStep[] { new UnknownStep($"{type.Name}'s AfterRemoved isn't read ({gap.Value.Text})") }));
                continue;
            }
            // A hook that runs only as the players' next turn starts (decision #306: a projection's), whose body doesn't read: unknown there, the
            // class's other hooks read as they were.
            if (reader.UnknownWhereItRuns is { } unknown && program != null)
            {
                readings.Add(new HookReading(hook.Name, null) { Unknown = unknown });
                programs.Add(program);
                continue;
            }
            readings.Add(new HookReading(hook.Name, gap?.Text) { NotRun = notRun, Capability = gap?.Capability, ReadToTheGap = gap != null ? reader.ReadToTheGap : null });
            if (program != null) programs.Add(program);
        }
        // A monster's own state its hooks read (Lagavulin Matriarch's !IsShellAwake before it sets it): the key its stores keep it under in its enemy's
        // fields (MoveConditions.StateKey, decision #427), seeded from the game's monster (SimAdapter).
        IReadOnlyList<string> looksOnly = Array.Empty<string>();
        if (kind == ModelKind.Monster)
        {
            programs = programs.Select(program => Mapped(program, value => value is HookField own && MoveConditions.StateKey(type, own.Field) is { } key ? own with { Field = key } : null)).ToList();
            (programs, looksOnly) = WithoutStateOnlyItsLooksRead(type, programs, read);
        }
        // One of its own values its code stores (DynamicVars["CardsLeft"].BaseValue--: Panache's count) is its state: every read of it reads
        // the state, from the canonical value for a new instance.
        // Its own code may set it outside its hooks too (The Bomb's SetDamage, called as it lands: each copy its own Damage): state as well. A
        // power kept in copies has each of its whole values per copy (each instance's own DynamicVars: Monologue's Strength, which its card sets
        // as it lands); a value that isn't whole (Guarded's 0.5) is the class's (the simulator's fields keep whole numbers).
        var copied = kind == ModelKind.Power && reader.Copies() != PowerCopies.One;
        var storedVars = new ModelSpec(type.Name, kind, programs).Steps().OfType<StoreFieldStep>().Select(store => store.Field)
            .Where(field => field.StartsWith(VarFieldPrefix, StringComparison.Ordinal)).Concat(reader.VarsStoredOutsideHooks())
            .Concat(copied ? new ModelSpec(type.Name, kind, programs).Values().OfType<HookVar>().Where(variable => !variable.Key.EndsWith(".Props", StringComparison.Ordinal) && variable.Canonical == decimal.Truncate(variable.Canonical))
                .Select(variable => VarFieldPrefix + variable.Key) : Array.Empty<string>())
            .ToHashSet(StringComparer.Ordinal);
        if (storedVars.Count > 0) programs = programs.Select(program => VarsAsState(program, storedVars)).ToList();
        // What it pays out after the play, on what (decision #239): read from its turn-end hooks and its next turn's start, which never run, in the order
        // the next turn's start runs them (decision #483: a store there before a payout is put in place of its field).
        var nextTurn = NextTurnHooks(type, reader, programs, kind);
        // Its tab, payouts and flags are what it does through the turn a play is in: the players' next turn's start, which only a projection runs
        // (decision #306), left out of them.
        var inTheTurn = InTheTurn(programs, kind);
        // A model whose commands act during the play too (Joss Paper's draw as a card exhausts) keeps its play tab: its payouts give none.
        var actsDuringThePlay = TabOf(inTheTurn.Where(program => !TurnEndHooks.Contains(program.Hook) && !StartsATurn(program.Hook.ToString())).ToList()) != null;
        var payouts = actsDuringThePlay ? new List<Payout>() : PayoutsOf(inTheTurn, nextTurn);
        // A store to a field no program reads changes only what the game shows (Kunai's IsActivating): left out.
        var fieldsRead = new ModelSpec(type.Name, kind, programs) { Payouts = payouts }.Values().OfType<HookField>().Select(field => field.Field).ToHashSet(StringComparer.Ordinal);
        programs = programs.Select(program => program with { Steps = program.Steps.Where(step => step is not StoreFieldStep store || fieldsRead.Contains(store.Field)).ToList() })
            .Where(program => program.Returns != null || program.Steps.Count > 0).ToList();
        // A power kept in a list of its own counts only for the classes a test of that list reads (decision #494), and isn't kept where none is.
        static IReadOnlyList<string> ClassesRead(string list, IEnumerable<string> fields) =>
            fields.Where(field => field.StartsWith(list + "#", StringComparison.Ordinal)).Select(field => field[(list.Length + 1)..]).Order(StringComparer.Ordinal).ToList();
        programs = programs.Select(program => program with
            {
                Steps = program.Steps.Select(step => step is KeepPowerStep keep ? keep with { Read = ClassesRead(keep.List, fieldsRead) } : step)
                    .Where(step => step is not KeepPowerStep { Read.Count: 0 }).ToList(),
            })
            .Where(program => program.Returns != null || program.Steps.Count > 0).ToList();
        inTheTurn = InTheTurn(programs, kind);
        var helpsOwner = HelpsOwnerOf(inTheTurn);
        var hurtsOwner = HurtsOwnerOf(inTheTurn);
        var hurtsPlayOwner = HurtsPlayOwnerOf(inTheTurn);
        var outcome = OutcomeOf(inTheTurn);
        // Its own commands another class calls (PoisonPower.Trigger, which Outbreak calls on each enemy's poison): each read as a program; one that
        // doesn't read whole is left out, and a call to it stays what the caller's translation makes of it.
        var commands = OwnCommands(type).Select(method => (method.Name, Steps: reader.OwnCommand(method))).Where(command => command.Steps != null)
            .Select(command => new CommandProgram(command.Name, command.Steps!)).ToList();
        // A crossed tab carries no amount (only the four core resources' plain tabs do: decision #132): a trigger, as it is for every owner of a
        // class one owner's is crossed for (a teammate's Sneaky keeps the trigger an enemy's would have). A tab judged on the outcome is its only one.
        // A payout is a tab judged on the turn's outcome, its only one (decisions #239, #483, #512).
        var spec = new ModelSpec(type.Name, kind, programs)
        {
            Tab = outcome != null || payouts.Count > 0 ? null
                : (helpsOwner || hurtsOwner) && TabOf(inTheTurn) != null ? TabKind.Trigger : TabOf(inTheTurn),
            Payouts = payouts.Count > 0 ? payouts : null,
            HelpsOwner = helpsOwner, HurtsOwner = hurtsOwner, HurtsPlayOwner = hurtsPlayOwner, Outcome = outcome,
            Copies = kind == ModelKind.Power ? reader.Copies() : PowerCopies.One,
            Commands = commands.Count > 0 ? commands : null,
            Tests = kind == ModelKind.Power ? reader.OwnQuestions() : null,
            Numbers = kind == ModelKind.Power ? reader.OwnNumbers() : null,
            GivesRetain = reader.GivesRetainUnstepped,
            Starts = kind == ModelKind.Power ? reader.DataStarts() : null,
        };
        // Nothing else gives it a tab, and its damage term changing a damage is it acting (decision #247: Conqueror on a Sovereign Blade's hit).
        if (spec.Tab == null && outcome == null && payouts.Count == 0 && TermActsOf(inTheTurn)) spec = spec with { Tab = TabKind.Trigger, TermActs = true };
        return new ModelReading(spec, readings) { LooksOnlyState = looksOnly };
    }

    /// <summary>
    /// A Modify damage hook of its code returns a term (ModifyDamageAdditive, Multiplicative, MultiplicativeLate, Cap) and it answers nothing where
    /// the game tells it the term changed a damage (no AfterModifyingDamageAmount of its own): the term changing a damage is what it does there.
    /// </summary>
    private static bool TermActsOf(IReadOnlyList<HookProgram> programs) =>
        programs.Any(program => program.Returns != null && program.Hook is HookName.ModifyDamageAdditive or HookName.ModifyDamageMultiplicative or HookName.ModifyDamageMultiplicativeLate or HookName.ModifyDamageCap)
        && programs.All(program => program.Hook != HookName.AfterModifyingDamageAmount)
        // A Modify block hook's term (Pael's Legion's doubled block): the game tells it changed a block (Hook.AfterModifyingBlockAmount), whatever its code
        // does there (decision #269).
        || programs.Any(program => program.Returns != null && program.Hook is HookName.ModifyBlockAdditive or HookName.ModifyBlockMultiplicative)
        // Where a played card goes (Nostalgia's, on top of the draw pile): the game tells it changed the location (Hook.AfterModifyingCardPlayResultLocation),
        // whatever its code does there (decision #290).
        || programs.Any(program => program.Returns != null && program.Hook is HookName.ModifyCardPlayResultLocation)
        // A power application's amount (Unsettling Lamp's doubled debuffs): the game tells it changed the amount (Hook.AfterModifyingPowerAmountGiven), whatever its
        // code does there (decision #494).
        || programs.Any(program => program.Returns != null && program.Hook is HookName.ModifyPowerAmountGivenAdditive or HookName.ModifyPowerAmountGivenMultiplicative);

    /// <summary>
    /// The tests every step of <paramref name="type"/>'s <paramref name="hook"/> waits on, read even where the rest of its body isn't (decision #630:
    /// Translation.Guard); null where there are none, or the class doesn't run that hook.
    /// </summary>
    public static HookValue? Guard(Type type, string hook, Func<MethodBase, List<CodeOp>> read)
    {
        if (RunHooks(type).FirstOrDefault(method => method.Name == hook) is not { } method) return null;
        var kind = Derives(type, "RelicModel") ? ModelKind.Relic : ModelKind.Power;
        return new Translation(type, kind, read).Guard(method);
    }

    /// <summary>
    /// A model of a kind the engine runs no read program for (an enchantment, an affliction, a potion, an orb: decision #195's last kinds): each of
    /// its hook bodies read as far as the reader goes, to its first gap, or, read whole, the engine running no read effect of its kind
    /// (ReaderCapability.EffectNotRun). For the measurement (HookGapTests): nothing runs these readings.
    /// </summary>
    public static IReadOnlyList<HookReading> ReadEffects(Type type, Func<MethodBase, List<CodeOp>> read)
    {
        var reader = new Translation(type, ModelKind.Power, read);
        return Hooks(type).OrderBy(method => method.Name, StringComparer.Ordinal).Select(reader.Effect).ToList();
    }

    /// <summary>The game's card classes among <paramref name="types"/>.</summary>
    public static IEnumerable<Type> Cards(IEnumerable<Type> types) =>
        types.Where(type => type.Namespace == "MegaCrit.Sts2.Core.Models.Cards" && !type.IsNested && !type.IsAbstract && Derives(type, "CardModel"));

    /// <summary>
    /// A card's hooks (decision #500): the game's hook methods (AbstractModel's virtual ones) it, or an abstract card class it's built on, overrides. Not
    /// CardModel's own virtual methods (its OnPlay, OnUpgrade, OnTurnEndInHand...): what it does as it's played or as the turn ends in hand isn't a
    /// listener's hook.
    /// </summary>
    public static IEnumerable<MethodInfo> CardHooks(Type type)
    {
        Type? model = null;
        for (var current = type.BaseType; current != null && model == null; current = current.BaseType)
            if (current.Name == "AbstractModel") model = current;
        if (model == null) yield break;
        var hooks = model.GetMethods(Declared).Where(method => method.IsVirtual).Select(method => method.Name).ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var current = type; current != null && (current == type || current.IsAbstract) && current.Name != "CardModel"; current = current.BaseType)
            foreach (var hook in Hooks(current))
                if (hooks.Contains(hook.Name) && seen.Add(hook.Name)) yield return hook;
    }

    /// <summary>
    /// The hooks the engine runs a read card's program on, as a listener from its owner's piles (decision #500): a card event's (AfterCardDrawn: Void's; AfterArrowDislodged:
    /// Epic Retrieval's, decision #529), the side's turn end's (BeforeSideTurnEnd: Regret's) and the damage pipeline's multiplier (ModifyDamageMultiplicative: Wah
    /// Hammer's, decision #537), the cost passes (TryModifyEnergyCostInCombat, its Late pass and TryModifyStarCost: Cho Limbs' and Coda's, decision #540) and the
    /// play's Late pass and a shot's (AfterCardPlayedLate, AfterArrowShot: Make It So's, Right Hand Hand's and Whistling Arrows' return to your hand, decision #549),
    /// and the auto-post-play phase's (AfterAutoPostPlayPhaseEntered: Howl from Beyond playing itself from its owner's exhaust pile, decision #553), the hooks of
    /// the simulator's own card listeners. Any other a card overrides is reviewed (some card hooks are followed by an engine rule of their own: Drum of Battle's
    /// energy as it's exhausted, CardEnergy.Rules; I Am Invincible's play of itself off its owner's draw pile's top, which asks the pile's hidden order) or
    /// unknown where it acts (decision #515). A ShouldPlay, which the engine asks of every listener, is run where its answer reads without its copy's own facts (decision #524:
    /// Translation.CardAnswer).
    /// </summary>
    internal static readonly IReadOnlySet<string> CardListens = new HashSet<string>(StringComparer.Ordinal)
    {
        "AfterCardDrawn", "AfterArrowDislodged", "BeforeSideTurnEnd",
        // Its term in the damage pipeline (decision #537: Wah Hammer's doubling of its own damage on an Impaled target), asked of every listener per hit.
        "ModifyDamageMultiplicative",
        // The cost passes (decision #540: Cho Limbs' and Coda's own cost, card == this), asked of every listener for each card's live cost (SimEngine.LiveCost).
        "TryModifyEnergyCostInCombat", "TryModifyEnergyCostInCombatLate", "TryModifyStarCost",
        // A card moving itself back into its owner's hand on a play or a shot (decision #549: Make It So's and Right Hand Hand's AfterCardPlayedLate, Whistling
        // Arrows' AfterArrowShot), each copy run with its own pile (HookFact.CopyPile).
        "AfterCardPlayedLate", "AfterArrowShot",
        // A card playing itself as its owner's turn ends (decision #553: Howl from Beyond's from their exhaust pile), each copy run with its own pile.
        "AfterAutoPostPlayPhaseEntered",
    };

    /// <summary>
    /// A card's own hooks read (decision #500): each of its hooks (CardHooks) read as a power's are, `this` a card of its class in its owner's piles; a hook the
    /// engine runs for a card (CardListens) is its program, any other one reviewed (CardCoverage.CardHooksReviewed) or unknown where it acts (decision #515:
    /// UnknownWhereItActs), never silently nothing. A value of its own (its DynamicVars)
    /// is its class's when the class can't be upgraded (MaxUpgradeLevel 0): each copy's the same; else a gap, its class unread (decision #535:
    /// ReadModels.CardStatusOf). Its tab and its flags are none: what it does is the
    /// simulation's, and no settings row marks a card's own hook.
    /// </summary>
    public static ModelReading ReadCard(Type type, Func<MethodBase, List<CodeOp>> read)
    {
        var reader = new Translation(type, ModelKind.Card, read);
        var programs = new List<HookProgram>();
        var readings = new List<HookReading>();
        foreach (var hook in CardHooks(type).OrderBy(method => method.Name, StringComparer.Ordinal))
        {
            var (program, gap, notRun) = reader.Hook(hook);
            var toTheGap = gap != null ? reader.ReadToTheGap : null;
            if (notRun != null || gap == null && CardListens.Contains(hook.Name))
            {
                readings.Add(new HookReading(hook.Name, null) { NotRun = notRun });
                if (program != null) programs.Add(program);
                continue;
            }
            // A card playing itself from its owner's draw pile's top as their turn ends, read from this hook's code (decision #660): the engine's own rule.
            if (hook.Name == nameof(HookName.AfterAutoPostPlayPhaseEntered) && ReadsAsActingFromTop(type, read, hook.Name))
            {
                readings.Add(new HookReading(hook.Name, null) { NotRun = Reviewed + ActsFromTopOfDrawPile });
                continue;
            }
            // Neither run nor never run (decision #515): reviewed with why the engine needn't run it (its own rule follows it, or nothing a prediction
            // reads changes), or unknown where it acts, never silently nothing.
            if (Diagnostics.CardCoverage.CardHooksReviewed.TryGetValue(CardHookKey(type.Name, hook.Name), out var review))
            {
                // A card's energy as it's exhausted, followed by the engine's rule: with the shape its rule reads from this code (decision #536), so a
                // patch that changes it changes the reading.
                if (hook.Name == nameof(HookName.AfterCardExhausted) && CardEnergy.Rules.ContainsKey(type.Name))
                    review += "; read: " + CardEnergy.ExhaustTimesOf(type, read).Text;
                readings.Add(new HookReading(hook.Name, null) { NotRun = Reviewed + review });
                continue;
            }
            // Its answer to whether an auto-played card plays (ShouldPlay: the engine asks every listener, a card's too), run where it reads without the
            // copy's own facts, or answers alike on every way (decision #524: Enthralled's true for every auto-play); else unknown from where it stops.
            var asked = hook.Name == nameof(HookName.ShouldPlay) && hook.ReturnType.Name == "Boolean";
            var why = $"{type.Name}'s {hook.Name} isn't followed ({(gap is { } stopped ? stopped.Text : asked ? "it asks its copy's own pile, which the simulator follows by card only in its owner's hand as the turn ends" : $"the engine runs no read card's {hook.Name}")})";
            if (asked && reader.CardAnswer(hook, why) is { Whole: true } answer)
            {
                readings.Add(new HookReading(hook.Name, null));
                programs.Add(new HookProgram(HookName.ShouldPlay, Array.Empty<HookStep>()) { Returns = answer.Answer });
                continue;
            }
            if (UnknownWhereItActs(reader, hook, program, gap, why) is not { } unknown)
            {
                readings.Add(new HookReading(hook.Name, $"gap: {why}: {NoHookToBeUnknownIn}") { Capability = ReaderCapability.EffectNotRun, ReadToTheGap = toTheGap });
                continue;
            }
            readings.Add(new HookReading(hook.Name, null) { Unknown = why });
            programs.Add(unknown);
        }
        // What it does in its owner's hand as their turn ends (decision #503: Regret's damage; Burn's and the others', decisions #505, #506), where its class
        // acts there: CardModel's own method, run by the engine for each copy in that hand (SimEngine.CardsActInHand), the only rule for it.
        var commands = new List<CommandProgram>();
        var acts = reader.ActsInHandAsTheTurnEnds();
        var actsInHand = acts == true;
        if (actsInHand && TurnEndInHandOf(type) is { } inHand)
        {
            var (steps, gap) = reader.TurnEndInHand(inHand);
            readings.Add(new HookReading(ReadModel.TurnEndInHandCommand, gap?.Text) { Capability = gap?.Capability });
            if (steps is { Count: > 0 }) commands.Add(new CommandProgram(ReadModel.TurnEndInHandCommand, steps));
        }
        // Whether it acts there at all isn't read (its HasTurnEndInHandEffect isn't a constant: decision #510), where it has something to do there.
        else if (acts == null && TurnEndInHandOf(type) != null)
            readings.Add(new HookReading(ActsInHandReading, "gap: whether it acts in its owner's hand as the turn ends (its HasTurnEndInHandEffect) isn't a constant") { Capability = ReaderCapability.NotRead });
        var spec = new ModelSpec(type.Name, ModelKind.Card, programs.Select(EventCardValues).ToList()) { Commands = commands.Count > 0 ? commands : null };
        // A value of its own a copy can have differently (an upgrade, its own code changing it: decision #549, OwnValuesItsCodeChanges) is a gap; one none of its
        // code changes is every copy's alike (Make It So's Cards, Right Hand Hand's Energy).
        if (!reader.CannotBeUpgraded() && reader.OwnValuesItsCodeChanges() is var changed
            && spec.Values().OfType<HookVar>().FirstOrDefault(value => changed == null || changed.Contains(value.Key)) is { } own)
            readings.Add(new HookReading("(its values)", $"gap: its own {own.Key}, which an upgrade of a copy can change") { Capability = ReaderCapability.OwnData });
        // A copy's own facts (its pile, its own fields: decision #503) are followed only for a copy in its owner's hand of a class that acts there as the turn
        // ends (SimPlayer.TurnEndCards), each copy run on its own: a hook reading them must act only for a copy in that hand. A hook whose copy's facts are only
        // its pile and its move to its owner's hand runs for every copy wherever it is (decision #549: ModelSpec.FollowedByPile, ReadModel.RunPileCopies).
        foreach (var program in programs.Where(ModelSpec.ReadsTheCopy))
        {
            if (ModelSpec.FollowedByPile(program)) continue;
            if (!actsInHand)
                readings.Add(new HookReading(program.Hook + " (its copy)", "gap: its copy's own facts, which the simulator follows only for a card acting in its owner's hand as the turn ends") { Capability = ReaderCapability.OwnData });
            else if (program.Returns != null || program.Steps.Any(step => !ModelSpec.WaitsOnCopyInHand(step.When)))
                readings.Add(new HookReading(program.Hook + " (its copy)", "gap: it acts for a copy outside its owner's hand, which the simulator doesn't follow by card") { Capability = ReaderCapability.OwnData });
        }
        return new ModelReading(spec, readings);
    }



    /// <summary>
    /// A card's own values in a step that acts only where the event's card is this one (decision #529): that copy's (HookFact.EventCardVar), not its class's,
    /// so an upgraded copy gives its own. Only in a hook whose event's card the engine carries with its values: AfterArrowDislodged's source, the play in
    /// progress (Epic Retrieval's Energy). Elsewhere a value stays its class's, a gap where a copy can be upgraded (its class unread: decision #535).
    /// </summary>
    private static HookProgram EventCardValues(HookProgram program)
    {
        if (program.Hook != HookName.AfterArrowDislodged) return program;
        static bool Requires(HookValue? when) => when switch
        {
            HookFactValue { Fact: HookFact.EventIsThisCard } => true,
            HookTest test => Requires(test.Test),
            HookMath { Operation: HookOperation.And } both => Requires(both.Left) || Requires(both.Right),
            _ => false,
        };
        HookStep Own(HookStep step) => Requires(step.When)
            ? Mapped(new HookProgram(program.Hook, new[] { step with { When = null } }), value => value is HookVar own ? new HookFactValue(HookFact.EventCardVar) { Of = own.Key } : null)
                .Steps[0] with { When = step.When }
            : step;
        return program with { Steps = program.Steps.Select(Own).ToList() };
    }

    /// <summary>A card hook's review (CardCoverage.CardHooksReviewed), by its class and hook.</summary>
    public static string CardHookKey(string card, string hook) => card + "." + hook;

    /// <summary>What a reviewed card hook's reading says before its review (decision #515): never run, for that reason.</summary>
    public const string Reviewed = "reviewed: ";

    /// <summary>
    /// A card's AfterAutoPostPlayPhaseEntered read as playing itself from its owner's draw pile's top (CardEffects.ActsFromTopOfDrawPile: decision #660).
    /// </summary>
    private const string ActsFromTopOfDrawPile = "plays itself from the top of its owner's draw pile as their turn ends, read from its code (decision #660): the engine's own rule " +
        "(SimEngine.InvincibleFromPile), which follows the known top and else each card's chance of being there; its code asks whether it's the pile's first card, " +
        "the draw pile's hidden order, which no read copy can answer (decision #553)";

    private static bool ReadsAsActingFromTop(Type type, Func<MethodBase, List<CodeOp>> read, string hook)
    {
        try { return CardEffects.ActsFromTopOfDrawPile(ProgramReader.Read(type, read, hook)); }
        catch { return false; }
    }

    /// <summary>
    /// The end of a card hook's gap that is neither run nor reviewed and has no hook the simulator runs to be unknown in (decision #515): its class is
    /// unread (ReadModels.Specs), a simulation with it in a player's piles unknown.
    /// </summary>
    public const string NoHookToBeUnknownIn = "no hook the simulator runs to be unknown where it acts";

    /// <summary>
    /// A card's hook that is neither run nor reviewed, read as unknown where it acts (decision #515): an UnknownStep in that hook, which the engine runs for a
    /// card listener as for any read model, leaving unknown what its code changes (UnknownScope: card costs, its own card's values for a later auto-play, or
    /// all), where each command of a body read whole would act (its condition), else wherever the hook runs; a ShouldPlay's answer unknown where it's asked.
    /// Null for a hook the simulator runs for no read model, or a pass whose answer isn't a true-or-false.
    /// </summary>
    private static HookProgram? UnknownWhereItActs(Translation reader, MethodInfo hook, HookProgram? read, GapOf? gap, string why)
    {
        if (!EnumNames.TryParse<HookName>(hook.Name, out var name)) return null;
        if (hook.ReturnType.Name == "Boolean")
            return name == HookName.ShouldPlay ? new HookProgram(name, Array.Empty<HookStep>()) { Returns = reader.CardAnswer(hook, why).Answer } : null;
        if (!hook.ReturnType.Name.StartsWith("Task", StringComparison.Ordinal)) return null;
        var scope = reader.ChangesOnly(hook);
        // Where its commands, or its changes to itself (decision #524: a cost of its own, Pinpoint's on its owner's Skill played), would act; else
        // wherever the hook runs.
        IReadOnlyList<HookValue?> whens = gap == null && read is { Steps.Count: > 0 } && read.Steps.All(step => step.When != null)
            ? read.Steps.Select(step => step.When).Distinct().ToList()
            : reader.WhereItActs(hook) is { Count: > 0 } acts ? acts.Cast<HookValue?>().ToList()
            : new HookValue?[] { null };
        return new HookProgram(name, whens.Select(when => (HookStep)new UnknownStep(why) { When = when, Scope = scope }).ToList());
    }

    /// <summary>A card's reading of whether it acts in its owner's hand as the turn ends, where its HasTurnEndInHandEffect isn't a constant (decision #510).</summary>
    public const string ActsInHandReading = "(acts in hand)";

    /// <summary>A card class's own OnTurnEndInHand (its override, or an abstract card class's it's built on); null where it has none but CardModel's.</summary>
    private static MethodInfo? TurnEndInHandOf(Type type)
    {
        for (var current = type; current != null && current.Name != "CardModel"; current = current.BaseType)
            if (current.GetMethods(Declared).FirstOrDefault(method => method.Name == ReadModel.TurnEndInHandCommand) is { } found) return found;
        return null;
    }

    /// <summary>The game's affliction classes among <paramref name="types"/>, but the game's own test mocks (IsMock: never on a card in a run).</summary>
    public static IEnumerable<Type> Afflictions(IEnumerable<Type> types) =>
        types.Where(type => type.Namespace == "MegaCrit.Sts2.Core.Models.Afflictions" && !type.IsNested && !type.IsAbstract && Derives(type, "AfflictionModel"));

    /// <summary>
    /// An affliction's hooks that act as it's put on or taken off its card, or decide which cards it can afflict (AfflictionModel's): the card the
    /// adapter reads shows it afflicted or not (SimCard.Affliction), and a card afflicted in a fight is its command's (CardCmd.Afflict).
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> AfflictionNotRun = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["CanAfflict"] = "it decides which cards it can afflict, as a card is afflicted",
        ["CanAfflictCardType"] = "it decides which cards it can afflict, as a card is afflicted",
        ["AfterApplied"] = "it acts as it's put on its card: the card the adapter reads shows it",
        ["BeforeRemoved"] = "it acts as it's taken off its card: the card the adapter reads shows it",
    };

    /// <summary>
    /// An affliction's code read (decision #225): what it does to its card is a fact of the card (SimCard.Affliction, which the powers' code tests:
    /// Galvanic's cardPlay.Card.Affliction is Galvanized); its hooks that act as it's put on or taken off (AfflictionNotRun) and its
    /// AfterCardEnteredCombat on its own card entering (Hexed's: no simulated play plays a card that entered during the simulation) aren't run. Any
    /// other hook (an OnPlay: CardModel.OnPlayWrapper runs it after the enchantment's) is a gap: the engine runs no affliction's program yet, so an
    /// affliction a game update gives one doesn't read whole, and a card with it plays unknown.
    /// </summary>
    public static ModelReading ReadAffliction(Type type, Func<MethodBase, List<CodeOp>> read)
    {
        var reader = new Translation(type, ModelKind.Affliction, read);
        var readings = new List<HookReading>();
        foreach (var hook in Hooks(type).OrderBy(method => method.Name, StringComparer.Ordinal))
        {
            if (AfflictionNotRun.TryGetValue(hook.Name, out var notRun)) readings.Add(new HookReading(hook.Name, null) { NotRun = notRun });
            else if (hook.Name == "AfterCardEnteredCombat" && reader.ActsOnItsOwnCardOnly(hook))
                readings.Add(new HookReading(hook.Name, null) { NotRun = "it acts on its own card as it enters the fight, which no simulated play plays" });
            else readings.Add(new HookReading(hook.Name, $"gap: the engine runs no read AfflictionModel's {hook.Name}") { Capability = ReaderCapability.EffectNotRun });
        }
        return new ModelReading(new ModelSpec(type.Name, ModelKind.Affliction, Array.Empty<HookProgram>()), readings);
    }

    /// <summary>The game's orb classes among <paramref name="types"/>.</summary>
    public static IEnumerable<Type> Orbs(IEnumerable<Type> types) => types.Where(type => type.Namespace == "MegaCrit.Sts2.Core.Models.Orbs" && !type.IsNested && !type.IsAbstract && Derives(type, "OrbModel"));

    /// <summary>The engine's kind for an orb class (its name less "Orb", as ChannelStep names it), or null for a class the engine has no kind for.</summary>
    public static OrbKind? OrbKindOf(string orbClass) =>
        EnumNames.TryParse<OrbKind>(orbClass.EndsWith("Orb", StringComparison.Ordinal) ? orbClass[..^3] : orbClass, out var kind) && kind is not (OrbKind.Unknown or OrbKind.Random) ? kind : null;

    /// <summary>The power class is a temporary power: it implements the game's ITemporaryPower (PowerRule.Temporary, decision #668).</summary>
    private static bool IsTemporaryPower(Type type) => type.GetInterfaces().Any(implemented => implemented.Name == PowerRule.TemporaryInterface);

    /// <summary>
    /// A temporary power's stat (PowerRule.AppliesInside, decision #672): the class its InternallyAppliedPower getter names (ModelDb.Power&lt;T&gt;()),
    /// where its BeforeApplied lands that same class (TemporaryPowers.StatOf: the simulator lands it so); null for any other class, or where the two
    /// don't agree or either can't be read.
    /// </summary>
    private static string? AppliesInsideOf(Type type, Func<MethodBase, List<CodeOp>> read)
    {
        if (!IsTemporaryPower(type) || type.IsAbstract) return null;
        try
        {
            var getter = type.GetProperty(nameof(MegaCrit.Sts2.Core.Models.ITemporaryPower.InternallyAppliedPower), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetMethod;
            if (getter == null || ProgramReader.ReadReturnedValue(type, getter, read) is not QueryValue { Type: "ModelDb", Name: "Power", GenericArguments: [var inside] }) return null;
            return TemporaryPowers.StatOf(type, read)?.Name == inside ? inside : null;
        }
        catch (Exception exception) when (exception is Gap or InvalidOperationException or NotSupportedException) { return null; }
    }

    /// <summary>
    /// What PowerCmd does with a power class's amounts, read from its code (PowerRule, decision #234): its AllowNegative, and, when its
    /// ShouldScaleInMultiplayer is true, the value its GetScaledAmountForMultiplayer returns (its own or PowerModel's), or why it can't be read.
    /// </summary>
    public static PowerRule RuleOf(Type type, Func<MethodBase, List<CodeOp>> read)
    {
        var reader = new Translation(type, ModelKind.Power, read);
        try
        {
            var (debuff, counter) = reader.Kind();
            var (allowNegative, scaled) = reader.Rule();
            return new PowerRule(type.Name)
            {
                Debuff = debuff, Counter = counter, AllowNegative = allowNegative, ScaledForPlayers = scaled, Visibility = reader.Visibility(), Temporary = IsTemporaryPower(type),
                AppliesInside = AppliesInsideOf(type, read),
            };
        }
        catch (Exception exception) when (exception is Gap or InvalidOperationException or NotSupportedException)
        {
            var (unreadDebuff, unreadCounter) = reader.Kind();
            return new PowerRule(type.Name)
            {
                Debuff = unreadDebuff, Counter = unreadCounter, Visibility = reader.Visibility(), Temporary = IsTemporaryPower(type),
                AppliesInside = AppliesInsideOf(type, read),
                Unread = $"{type.Name}'s scaling for the players couldn't be read from the game's code (a game update?): {exception.Message}",
            };
        }
    }

    /// <summary>
    /// An orb's code read whole (decision #214): its Passive and its Evoke as programs, when its passive goes off (the trigger hook that calls
    /// OrbModel.TriggerPassive), its values' getters (PassiveVal, EvokeVal: OrbModel's abstract values) and its own fields as its constructor starts
    /// them. Anything else it overrides, or a body the reader stops in, is a gap.
    /// </summary>
    public static ModelReading ReadOrb(Type type, Func<MethodBase, List<CodeOp>> read)
    {
        var reader = new Translation(type, ModelKind.Orb, read);
        var programs = new List<HookProgram>();
        var readings = new List<HookReading>();
        OrbTrigger? passiveAt = null;
        var kind = OrbKindOf(type.Name);
        if (kind == null) readings.Add(new HookReading("(the class)", $"gap: the engine has no orb kind for {type.Name}") { Capability = ReaderCapability.Orbs });
        foreach (var hook in Hooks(type).OrderBy(method => method.Name, StringComparer.Ordinal))
        {
            // A trigger hook (OrbQueue calls it): the passive goes off then, when its body is OrbModel.TriggerPassive with no target.
            if (OrbTriggers.TryGetValue(hook.Name, out var trigger))
            {
                if (reader.CallsTriggerPassive(hook)) { passiveAt = trigger; readings.Add(new HookReading(hook.Name, null)); }
                else readings.Add(new HookReading(hook.Name, $"gap: {hook.Name} does more than OrbModel.TriggerPassive") { Capability = ReaderCapability.OwnMethod });
                continue;
            }
            var (program, gap, notRun) = reader.Hook(hook);
            readings.Add(new HookReading(hook.Name, gap?.Text) { NotRun = notRun, Capability = gap?.Capability });
            if (program != null) programs.Add(program);
        }
        var (values, aliases, starts, valueGap) = reader.OrbValuesOf();
        if (valueGap != null) readings.Add(new HookReading("(its values)", valueGap.Value.Text) { Capability = valueGap.Value.Capability });
        // An own field no program reads, but a value's getter (Glass's _passiveVal in its PassiveVal) is still its state: every store to it is kept.
        var spec = new ModelSpec(type.Name, ModelKind.Orb, programs) { Orb = kind, PassiveAt = passiveAt, OrbValues = values, OrbAliases = aliases, Starts = starts };
        return new ModelReading(spec, readings);
    }

    /// <summary>The hooks OrbQueue calls an orb's passive from (OrbModel's virtual trigger methods), and when each runs.</summary>
    private static readonly IReadOnlyDictionary<string, OrbTrigger> OrbTriggers = new Dictionary<string, OrbTrigger>(StringComparer.Ordinal)
    {
        ["BeforeTurnEndOrbTrigger"] = OrbTrigger.TurnEnd,
        ["AfterTurnStartOrbTrigger"] = OrbTrigger.TurnStart,
    };

    /// <summary>The game's enchantment classes among <paramref name="types"/>.</summary>
    public static IEnumerable<Type> Enchantments(IEnumerable<Type> types) => types.Where(type => type.Namespace == "MegaCrit.Sts2.Core.Models.Enchantments" && !type.IsNested && !type.IsAbstract && Derives(type, "EnchantmentModel"));

    /// <summary>
    /// The hooks of an enchantment the engine runs from its code (decision #217): its OnPlay after each play's own effects (CardModel.OnPlayWrapper),
    /// its AfterCardPlayed after the play's listeners, for its own card's play.
    /// </summary>
    private static readonly HashSet<string> EnchantmentRuns = new(StringComparer.Ordinal) { "OnPlay", "AfterCardPlayed" };

    /// <summary>
    /// The hooks the engine runs a read enchantment's program on as a listener (decision #725): at its card's place among its owner's piles' listeners
    /// (CombatState.IterateHookListeners lists each card's enchantment right after the card), its `card == base.Card` the event's card enchanted by its class
    /// (HookFact.EventIsThisCard: the drawn profile's SimDrawCard.Enchantment). A draw's (AfterCardDrawn: Slither's roll of its card's cost).
    /// </summary>
    internal static readonly IReadOnlySet<string> EnchantmentListens = new HashSet<string>(StringComparer.Ordinal) { "AfterCardDrawn" };

    /// <summary>An enchantment's hooks that act where the simulator never runs a read program, each with where it acts instead.</summary>
    private static readonly IReadOnlyDictionary<string, string> EnchantmentNotRun = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["EnchantDamageAdditive"] = "its card's damage math: the adapter runs the game's own code (CapturedTerms.EnchantAdd)",
        ["EnchantDamageMultiplicative"] = "its card's damage math: the adapter runs the game's own code (CapturedTerms.EnchantMul)",
        ["EnchantBlockAdditive"] = "its card's block math: the adapter runs the game's own code (CapturedTerms.EnchantAdd)",
        ["EnchantBlockMultiplicative"] = "its card's block math: the adapter runs the game's own code (CapturedTerms.EnchantMul)",
        ["CanEnchant"] = "it decides which cards it can enchant, as a card is enchanted",
        ["CanEnchantCardType"] = "it decides which cards it can enchant, as a card is enchanted",
        ["OnEnchant"] = "it changes its card as it's enchanted (EnchantmentModel.ModifyCard): the card the adapter reads already shows it; a card enchanted in a fight is its command's (CardCmd.Enchant)",
    };

    /// <summary>
    /// An enchantment's code read (decision #217): its OnPlay and AfterCardPlayed as programs, its values its RecalculateValues sets from its amount
    /// (Adroit's Block is its Amount) read as what they're set to; the hooks that act where no read program runs (its card's damage and block math,
    /// which the adapter runs live; what it can enchant; its OnEnchant, which the card already shows) not run. Any other hook, or a body the reader
    /// stops in, is a gap.
    /// </summary>
    public static ModelReading ReadEnchantment(Type type, Func<MethodBase, List<CodeOp>> read)
    {
        var reader = new Translation(type, ModelKind.Enchantment, read);
        var programs = new List<HookProgram>();
        var readings = new List<HookReading>();
        var setVars = new Dictionary<string, HookValue>(StringComparer.Ordinal);
        var onTop = false;
        foreach (var hook in Hooks(type).OrderBy(method => method.Name, StringComparer.Ordinal))
        {
            if (EnchantmentNotRun.TryGetValue(hook.Name, out var notRun)) { readings.Add(new HookReading(hook.Name, null) { NotRun = notRun }); continue; }
            if (hook.Name == "RecalculateValues")
            {
                // Each of its own values set from what it reads (base.DynamicVars.Block.BaseValue = base.Amount): every read of it is that value.
                var steps = reader.OwnCommand(hook);
                if (steps != null && steps.All(step => step is StoreFieldStep { When: null, Field: var field } && field.StartsWith(VarFieldPrefix, StringComparison.Ordinal)))
                {
                    foreach (var store in steps.Cast<StoreFieldStep>()) setVars[store.Field[VarFieldPrefix.Length..]] = store.Value;
                    readings.Add(new HookReading(hook.Name, null));
                }
                else readings.Add(new HookReading(hook.Name, "gap: RecalculateValues does more than set its own values") { Capability = ReaderCapability.OtherModelValueSet });
                continue;
            }
            if (reader.ChangesCostsAtFlushOnly(hook)) { readings.Add(new HookReading(hook.Name, null) { NotRun = CostsAtFlush }); continue; }
            if (reader.ActsOnTheFirstTurnOnly(hook)) { readings.Add(new HookReading(hook.Name, null) { NotRun = FirstTurnOnly }); continue; }
            // One out of fights (Clone's rest-site option), as a power's or relic's is (Diagnostics/OutOfCombatHooks.txt, decision #726).
            if (reader.OutsideFights(hook.Name)) { readings.Add(new HookReading(hook.Name, null) { NotRun = "it acts outside fights (Diagnostics/OutOfCombatHooks.txt)" }); continue; }
            // Its card moved to the front of what a shuffle puts into the draw pile (Perfect Fit's): a fact of its card the engine's shuffle reads.
            if (hook.Name == "ModifyShuffleOrder" && reader.PutsItsCardOnTop(hook))
            {
                onTop = true;
                readings.Add(new HookReading(hook.Name, null));
                continue;
            }
            if (!EnchantmentRuns.Contains(hook.Name) && !EnchantmentListens.Contains(hook.Name))
            {
                if (ReviewedHooks.TryGetValue($"{type.Name}.{hook.Name}", out var reviewedHere)) { readings.Add(new HookReading(hook.Name, null) { NotRun = "reviewed: " + reviewedHere }); continue; }
                readings.Add(new HookReading(hook.Name, $"gap: the engine runs no read EnchantmentModel's {hook.Name}") { Capability = ReaderCapability.EffectNotRun });
                continue;
            }
            var (program, gap, notRunHere) = reader.Hook(hook);
            if (gap != null && ReviewedHooks.TryGetValue($"{type.Name}.{hook.Name}", out var reviewed)) (gap, notRunHere) = (null, "reviewed: " + reviewed);
            readings.Add(new HookReading(hook.Name, gap?.Text) { NotRun = notRunHere, Capability = gap?.Capability });
            if (program != null) programs.Add(program);
        }
        if (setVars.Count > 0)
            programs = programs.Select(program => Mapped(program, value => value switch
            {
                HookVar variable when setVars.TryGetValue(variable.Key, out var set) => set,
                HookField { Field: var field } when field.StartsWith(VarFieldPrefix, StringComparison.Ordinal) && setVars.TryGetValue(field[VarFieldPrefix.Length..], out var set) => set,
                _ => null,
            })).ToList();
        // A store to its own state none of its read programs reads is left out: what the game shows, or what its own card math reads, which the
        // adapter runs live (Momentum's ExtraDamage, Vigorous' Status).
        // A store that only feeds itself (Momentum's ExtraDamage += Amount), or whose own test alone asks it (main's Glam marking itself used once), is
        // read by nothing here.
        static HookValue? WithoutItself(StoreFieldStep store, HookValue? asked) => asked == null ? null : Mapped(new HookProgram(HookName.AfterCardPlayed, Array.Empty<HookStep>()) { Returns = asked },
            value => value is HookField { Field: var read } && read == store.Field ? new HookConstant(0m) : null).Returns;
        // One left out can leave another's field unread (its test asked it): until none more is.
        for (var stores = -1; stores != programs.Sum(program => program.Steps.Count);)
        {
            stores = programs.Sum(program => program.Steps.Count);
            var fieldsRead = new ModelSpec(type.Name, ModelKind.Enchantment, programs.Select(program => program with
            {
                Steps = program.Steps.Select(step => step is StoreFieldStep store ? store with { Value = WithoutItself(store, store.Value)!, When = WithoutItself(store, store.When) } : step).ToList(),
            }).ToList())
                .Values().OfType<HookField>().Select(field => field.Field).ToHashSet(StringComparer.Ordinal);
            programs = programs.Select(program => program with { Steps = program.Steps.Where(step => step is not StoreFieldStep store || fieldsRead.Contains(store.Field)).ToList() })
                .Where(program => program.Steps.Count > 0).ToList();
        }
        return new ModelReading(new ModelSpec(type.Name, ModelKind.Enchantment, programs) { OnTopWhenShuffled = onTop }, readings);
    }

    /// <summary>Why a hook that only changes card costs as the hand is flushed isn't run (Translation.ChangesCostsAtFlushOnly).</summary>
    private const string CostsAtFlush = "it only changes card costs as the hand is flushed (Hook.BeforeFlush: after the turn's auto-plays and its end steps), which nothing a simulation reads after it";

    /// <summary>Why a turn-start hook that acts on the fight's first turn alone isn't run (Translation.ActsOnTheFirstTurnOnly, decision #726).</summary>
    private const string FirstTurnOnly = "it acts only as the fight's first turn starts (its every step waits on a turn number of 1 at most): before any board a simulation starts from, and a projection's next turn is the second at the earliest";

    /// <summary>The prefix of one of a model's own values kept as its state ("Var.CardsLeft"), where its code stores it.</summary>
    public const string VarFieldPrefix = HookField.VarPrefix;

    /// <summary>
    /// The tests of the run and a model's own state its hooks make, decided on the board (decision #594: HookField.BoardPrefix), by its class's name and
    /// the field each is kept as: what the adapter evaluates on the game's object (SimReaders.Fields).
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Model, string Field), ProgramValue> BoardTests = new();

    /// <summary>The test a board field of <paramref name="model"/> stands for (decision #594); null for one not read.</summary>
    internal static ProgramValue? BoardTest(string model, string field) => BoardTests.TryGetValue((model, field), out var test) ? test : null;

    /// <summary>The board fields that stand for a number, not a test (decision #701: a fight's own listener's amount of the room the fight is in).</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Model, string Field), bool> BoardNumbers = new();

    /// <summary>A board field of <paramref name="model"/> stands for a number the board works out (decision #701), not a test that holds or not.</summary>
    internal static bool IsBoardNumber(string model, string field) => BoardNumbers.ContainsKey((model, field));

    /// <summary>A program with each read of a value its model stores (HookVar) read as that state (HookField "Var.key", from its canonical value).</summary>
    private static HookProgram VarsAsState(HookProgram program, IReadOnlySet<string> stored) =>
        Mapped(program, value => value is HookVar variable && stored.Contains(VarFieldPrefix + variable.Key) ? new HookField(VarFieldPrefix + variable.Key) { Canonical = variable.Canonical } : null);

    /// <summary>
    /// A monster's hooks without the stores of its own state that only its looks read (decision #430: Lagavulin Matriarch's IsShellAwake, set as its HP
    /// falls to half, which only guards its eyes' animation and itself): a state its programs read nowhere but in the tests of its own stores, that no
    /// other method of its class reads (its moves, its move rules, its other hooks: its getter or its backing field, in <paramref name="read"/>'s code),
    /// changes nothing a simulation follows, and kept it splits branches that are alike. A hook left with no steps is dropped. Any other class reading it
    /// is the catalog test's to find (MonsterHookTests).
    /// </summary>
    private static (List<HookProgram> Programs, IReadOnlyList<string> Dropped) WithoutStateOnlyItsLooksRead(Type type, List<HookProgram> programs, Func<MethodBase, List<CodeOp>> read)
    {
        var spec = new ModelSpec(type.Name, ModelKind.Monster, programs);
        var dropped = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in spec.Steps().OfType<MonsterStateStep>().Select(store => store.Field).Distinct(StringComparer.Ordinal))
        {
            // Every store of it a step of a hook's own (not inside a loop or another step), so taking them out takes out all of them.
            if (programs.Sum(program => program.Steps.Count(step => step is MonsterStateStep store && store.Field == field)) != spec.Steps().OfType<MonsterStateStep>().Count(store => store.Field == field))
                continue;
            var without = new ModelSpec(type.Name, ModelKind.Monster, programs.Select(program => program with
                { Steps = program.Steps.Where(step => step is not MonsterStateStep store || store.Field != field).ToList() }).ToList());
            if (without.Values().OfType<HookField>().Any(value => value.Field == field)) continue;
            var storing = programs.Where(program => program.Steps.Any(step => step is MonsterStateStep store && store.Field == field)).Select(program => program.Hook.ToString()).ToHashSet(StringComparer.Ordinal);
            if (ReadElsewhere(type, field[(field.LastIndexOf('.') + 1)..], storing, read)) continue;
            dropped.Add(field);
        }
        if (dropped.Count == 0) return (programs, Array.Empty<string>());
        return (programs.Select(program => program with { Steps = program.Steps.Where(step => step is not MonsterStateStep store || !dropped.Contains(store.Field)).ToList() })
            .Where(program => program.Steps.Count > 0 || program.Returns != null || program.Modifies != null).ToList(), dropped.Order(StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// A method of the monster's class or its nested types (its moves, its move rules' lambdas, its hooks but <paramref name="storing"/>, their async state
    /// machines) reads its property <paramref name="name"/>: calls its getter, or reads the field its getter reads.
    /// </summary>
    private static bool ReadElsewhere(Type type, string name, IReadOnlySet<string> storing, Func<MethodBase, List<CodeOp>> read)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        if (type.GetProperty(name, all) is not { GetMethod: { } getter }) return true;
        List<CodeOp> getterCode;
        try { getterCode = read(getter); }
        catch { return true; }
        var backing = getterCode.Where(instruction => instruction.OpCode == System.Reflection.Emit.OpCodes.Ldfld && instruction.Member is { Kind: CodeMemberKind.Field })
            .Select(instruction => instruction.Member!.Name).ToHashSet(StringComparer.Ordinal);
        var storingBodies = storing.SelectMany(hook => type.GetMethods(all).Where(method => method.Name == hook)).Select(method => ProgramReader.BodyOf(method)).ToHashSet();
        foreach (var holder in new[] { type }.Concat(Procs.CardCode.NestedTypes(type)))
            foreach (var method in holder.GetMethods(all).Cast<MethodBase>().Concat(holder.GetConstructors(all)))
            {
                if (method.Name == getter.Name || method.Name == "set_" + name || storing.Contains(method.Name) || storingBodies.Contains(method)) continue;
                List<CodeOp> code;
                try { code = read(method); }
                catch { continue; }
                if (code.Any(instruction => instruction.IsCall && instruction.Member is { Name: var called } && called == getter.Name
                        || instruction.OpCode == System.Reflection.Emit.OpCodes.Ldfld && instruction.Member is { Kind: CodeMemberKind.Field } field && backing.Contains(field.Name)))
                    return true;
            }
        return false;
    }

    /// <summary>A program with each value <paramref name="replace"/> gives another for (null: kept, looked inside) replaced, wherever it's worked out.</summary>
    private static HookProgram Mapped(HookProgram program, Func<HookValue, HookValue?> replace)
    {
        HookValue? Map(HookValue? value) => value == null ? null : replace(value) ?? value switch
        {
            HookMath math => math with { Left = Map(math.Left)!, Right = Map(math.Right)! },
            HookNot not => not with { Inner = Map(not.Inner)! },
            HookTest test => test with { Test = Map(test.Test)! },
            HookWays ways => ways with { Ways = ways.Ways.Select(way => new HookWay(Map(way.When)!, Map(way.Value)!)).ToList() },
            _ => value,
        };
        HookStep Step(HookStep step) => (step switch
        {
            GainBlockStep gain => gain with { Amount = Map(gain.Amount)!, Props = Map(gain.Props)! },
            DamageStep damage => damage with { Amount = Map(damage.Amount)!, Props = Map(damage.Props)! },
            DrawStep draw => draw with { Count = Map(draw.Count)! },
            AutoPlayFromDrawStep autoPlay => autoPlay with { Count = Map(autoPlay.Count)! },
            PickToHandStep pick => pick with { Count = Map(pick.Count)! },
            GainEnergyStep energy => energy with { Amount = Map(energy.Amount)! },
            LoseEnergyStep loss => loss with { Amount = Map(loss.Amount)! },
            GainStarsStep stars => stars with { Amount = Map(stars.Amount)! },
            HealStep heal => heal with { Amount = Map(heal.Amount)! },
            GainMaxHpStep maxHp => maxHp with { Amount = Map(maxHp.Amount)! },
            LoseBlockStep loss => loss with { Amount = Map(loss.Amount)! },
            SummonStep summon => summon with { Amount = Map(summon.Amount)! },
            SetHpStep setHp => setHp with { Amount = Map(setHp.Amount)! },
            LoseMaxHpStep maxHpLoss => maxHpLoss with { Amount = Map(maxHpLoss.Amount)! },
            ApplyPowerStep apply => apply with { Amount = Map(apply.Amount)! },
            StoreFieldStep store => store with { Value = Map(store.Value)! },
            BindStep bind => bind with { Value = Map(bind.Value)! },
            RepeatStep repeat => repeat with { Times = Map(repeat.Times)!, Steps = repeat.Steps.Select(Step).ToList() },
            UnknownStep { Keeps: { } kept } unknown => unknown with { Keeps = kept.Select(value => Map(value)!).ToList() },
            _ => step,
        }) with { When = Map(step.When) };
        return program with { Steps = program.Steps.Select(Step).ToList(), Returns = Map(program.Returns) };
    }

    /// <summary>
    /// A tab judged on the outcome, from what its AfterDeath's steps wait on: its owner's death (KillsIt), another creature's on its owner's
    /// side (KillsAnother: Crab Rage), one on the other side (KillsOne: Gremlin Horn). Null when it has no AfterDeath step, or one on
    /// none of these.
    /// </summary>
    private static HookOutcome? OutcomeOf(IReadOnlyList<HookProgram> programs)
    {
        static bool DeadAndOwner(HookFactValue fact) => fact.Fact == HookFact.SameSide && fact.Creature is { } one && fact.Other is { } other
            && new[] { one.Who, other.Who }.OrderBy(who => who).SequenceEqual(new[] { HookWho.Owner, HookWho.Dead }) && !one.PetOwner && !other.PetOwner;
        foreach (var step in new ModelSpec("", ModelKind.Power, programs.Where(program => program.Hook == HookName.AfterDeath).ToList()).Steps())
        {
            if (Requires(step.When, fact => fact.Fact == HookFact.DeadIsOwner, holds: true)) return HookOutcome.KillsIt;
            if (Requires(step.When, DeadAndOwner, holds: true)) return HookOutcome.KillsAnother;
            if (Requires(step.When, DeadAndOwner, holds: false)) return HookOutcome.KillsOne;
        }
        // A stun of its owner, or its monster's state set, on a damage its owner deals (AfterDamageGiven, waiting on dealer == base.Owner): its own
        // attack's, after the play (Imbalanced's).
        static bool DealerIsOwner(HookFactValue fact) => fact.Fact == HookFact.DealerIsOwner
            || fact.Fact == HookFact.SameCreature && fact.Creature is { } one && fact.Other is { } other && !one.PetOwner && !other.PetOwner
               && new[] { one.Who, other.Who }.OrderBy(who => who).SequenceEqual(new[] { HookWho.Owner, HookWho.Dealer }.OrderBy(who => who));
        if (programs.Where(program => program.Hook == HookName.AfterDamageGiven).SelectMany(program => new ModelSpec("", ModelKind.Power, new[] { program }).Steps())
                .Where(step => step is StunStep or MonsterStateStep).ToList() is { Count: > 0 } ownHit && ownHit.All(step => Requires(step.When, DealerIsOwner, holds: true)))
            return HookOutcome.StunsOnItsOwnHit;
        // A stun of its owner (an enemy's) in a hook a play sets off: the play that stuns it.
        if (programs.Where(program => program.Hook != HookName.AfterDeath).Any(program => new ModelSpec("", ModelKind.Power, new[] { program }).Steps().Any(step => step is StunStep)))
            return HookOutcome.Stuns;
        // A kill of its owner (an enemy's) in a hook a play sets off: the play that kills it so.
        if (programs.Where(program => program.Hook != HookName.AfterDeath).Any(program => new ModelSpec("", ModelKind.Power, new[] { program }).Steps().Any(step => step is KillStep)))
            return HookOutcome.KillsItself;
        // A block its owner (or its pet) breaks, on another creature: every AfterBlockBroken step waits on the breaker (Hand Drill's Vulnerable).
        static bool NamesBreaker(HookFactValue fact) => fact.Creature?.Who == HookWho.Breaker || fact.Other?.Who == HookWho.Breaker;
        if (programs.Where(program => program.Hook == HookName.AfterBlockBroken).SelectMany(program => new ModelSpec("", ModelKind.Power, new[] { program }).Steps()).ToList() is { Count: > 0 } broken
            && broken.All(step => EveryWayNeeds(step.When, NamesBreaker)))
            return HookOutcome.BreaksBlock;
        // A power its owner gets as its HP falls to a bound its code works out (Red Skull's Strength at half your max HP: decision #425).
        if (HookOutcomes.LowHpBound(programs) != null) return HookOutcome.GivesAtLowHp;
        return ReactsToHpLoss(programs) ? HookOutcome.ReactsToHpLoss : null;
    }

    /// <summary>The condition holds only through a fact that <paramref name="matches"/> holding: one of its ands, on each of its ors' ways.</summary>
    private static bool EveryWayNeeds(HookValue? when, Func<HookFactValue, bool> matches) => when switch
    {
        HookFactValue fact => matches(fact),
        HookTest test => EveryWayNeeds(test.Test, matches),
        HookMath { Operation: HookOperation.And } both => EveryWayNeeds(both.Left, matches) || EveryWayNeeds(both.Right, matches),
        HookMath { Operation: HookOperation.Or } either => EveryWayNeeds(either.Left, matches) && EveryWayNeeds(either.Right, matches),
        // A value of several ways tested (breaker?.PetOwner == base.Owner: null where there's no breaker): each way that can hold needs it.
        HookWays ways => ways.Ways.All(way => way.Value is HookConstant { Value: 0m } || EveryWayNeeds(way.When, matches) || EveryWayNeeds(way.Value, matches)),
        _ => false,
    };

    /// <summary>The relic's Status (RelicModel.Status: Normal 0, Active 1), as a store of its code names it.</summary>
    private const string StatusField = "Status";

    /// <summary>The hooks of the players' turn's end, in the game's order (decision #51).</summary>
    private static readonly HookName[] TurnEndHooks =
        { HookName.BeforeSideTurnEndVeryEarly, HookName.BeforeSideTurnEndEarly, HookName.BeforeSideTurnEnd, HookName.AfterSideTurnEnd, HookName.AfterSideTurnEndLate };

    /// <summary>
    /// What a model pays out after the play (decision #239): each command that gives (block for its owner, damage to the enemies, energy, cards, an
    /// orb, a heal, stars, a buff on its owner or a debuff on the enemies) in a hook of the players' turn's end or of their next turn's start
    /// (<paramref name="nextTurn"/>: those hooks' commands, null where the reader stops), on a test of its code beyond its owner taking part:
    /// that test is the payout's condition. Every payout is judged on the turn's outcome (decision #512): one of the turn's end where it's paid, one of
    /// the next turn's start as the players' turn is over where all it reads is settled then (decision #483), else left out; one no play can change
    /// (Stone Calendar's turn number) is left out too.
    /// </summary>
    private static List<Payout> PayoutsOf(IReadOnlyList<HookProgram> programs, IReadOnlyList<(string Hook, IReadOnlyList<HookStep>? Steps)> nextTurn)
    {
        var payouts = new List<Payout>();
        void Add(string hook, IEnumerable<HookStep> steps, bool next, int turnEndHooksBefore, int nextTurnHooksBefore)
        {
            foreach (var step in steps)
            {
                if (!Gives(step) || step.When is not { } when || OnlyTakesPart(when) || payouts.Any(payout => payout.Hook == hook && Equals(payout.Condition, when))) continue;
                // A step its code runs only as the enemies' side's turn ends (side == CombatSide.Enemy) pays nothing as yours does.
                if (Requires(when, fact => fact.Fact == HookFact.EnemiesTurn, holds: true)) continue;
                // A next turn's payout as it stands as the players' turn is over: the next turn's start's stores before it in place of their fields
                // (Pocketwatch's BeforeSideTurnStart: its count this turn is last turn's then); null where one can't be put in place.
                var asTheTurnEnds = next ? BeforeTheNextTurnsStores(when, nextTurn, nextTurnHooksBefore) : when;
                var during = asTheTurnEnds == null ? null : DuringTheTurn(asTheTurnEnds, programs, turnEndHooksBefore, next);
                // Decided during the turn by nothing a play changes (Stone Calendar's turn number): no play gives it up or sets it up.
                if (during != null && !PlayChanges(during, programs)) continue;
                // A payout a play decides (Art of War's, Ripple Basin's) is judged on the turn's outcome too (decision #512, which ended decision #239's
                // crossed tab on the play that turns the relic dark): what follows the play through the turn's end can give it up anyway, or the play
                // can win the fight. A next turn's payout: from its condition as the players' turn is over, where all it reads is settled then
                // (decision #483); else it can't be judged from a simulation (what it reads then isn't what one ends with).
                HookValue? atTheTurnsEnd = null;
                if (next)
                {
                    if (asTheTurnEnds == null || !SettledAsTheTurnEnds(asTheTurnEnds)) continue;
                    atTheTurnsEnd = asTheTurnEnds;
                }
                payouts.Add(new Payout(hook, when) { NextTurn = next, AtTheTurnsEnd = atTheTurnsEnd, Amount = atTheTurnsEnd != null ? ReadModel.GivenBy(step) : null });
            }
        }
        for (var i = 0; i < TurnEndHooks.Length; i++)
            if (programs.FirstOrDefault(program => program.Hook == TurnEndHooks[i]) is { } program) Add(program.Hook.ToString(), program.Steps, next: false, i, nextTurnHooksBefore: 0);
        for (var i = 0; i < nextTurn.Count; i++)
            if (nextTurn[i].Steps is { } steps) Add(nextTurn[i].Hook, steps, next: true, TurnEndHooks.Length, nextTurnHooksBefore: i);
        // An extra turn its ShouldTakeExtraTurn pass gives its owner (Pael's Eye's): a bonus judged on the turn's outcome, asked as the players' turn is over.
        if (programs.FirstOrDefault(program => program.Hook is HookName.ShouldTakeExtraTurnEarly or HookName.ShouldTakeExtraTurn && program.Returns != null) is { } extraTurn)
            payouts.Add(new Payout(extraTurn.Hook.ToString(), extraTurn.Returns!) { ExtraTurn = true });
        return payouts;
    }

    /// <summary>
    /// The hooks of the players' next turn's start, in the order it runs them (CombatManager.StartTurn: BeforeSideTurnStart, SetupPlayerTurn's
    /// AfterEnergyReset, BeforeHandDraw, the hand draw (ModifyHandDraw) and AfterPlayerTurnStart, then AfterSideTurnStart and the auto-pre-play phase).
    /// </summary>
    private static readonly string[] NextTurnOrder =
    {
        "BeforeSideTurnStart", "AfterEnergyReset", "AfterEnergyResetLate", "BeforeHandDraw", "BeforeHandDrawLate", "ModifyHandDraw", "AfterPlayerTurnStartEarly",
        "AfterPlayerTurnStart", "AfterPlayerTurnStartLate", "AfterSideTurnStart", "AfterSideTurnStartLate", "AfterAutoPrePlayPhaseEntered",
    };

    /// <summary>
    /// A class's hooks of the players' next turn's start, in the order it runs them (decision #483), each with its commands read for what it pays out
    /// (null where the reader stops): a player's SetupPlayerTurn hooks and the auto-pre-play phase (never run but in a projection), the hand draw's
    /// ModifyHandDraw (the cards it adds: Translation.HandDrawSteps), and a side turn's start's steps that run only as the players' turn starts
    /// (a relic's on its owner taking part: Pael's Tears' energy, Pocketwatch's count kept as last turn's).
    /// </summary>
    private static List<(string Hook, IReadOnlyList<HookStep>? Steps)> NextTurnHooks(Type type, Translation reader, IReadOnlyList<HookProgram> programs, ModelKind kind)
    {
        var hooks = RunHooks(type).ToDictionary(hook => hook.Name, StringComparer.Ordinal);
        var result = new List<(string Hook, IReadOnlyList<HookStep>? Steps)>();
        foreach (var name in NextTurnOrder)
        {
            if (!hooks.TryGetValue(name, out var hook)) continue;
            if (PlayersTurnStartHooks.Contains(name)) result.Add((name, reader.NextTurnSteps(hook)));
            else if (name == "ModifyHandDraw") result.Add((name, reader.HandDrawSteps(hook)));
            else if (programs.FirstOrDefault(program => program.Hook.ToString() == name) is { } program)
                result.Add((name, program.Steps.Where(step => AsTheEnemiesTurnStarts(step.When, kind) == 0m).ToList()));
        }
        return result;
    }

    /// <summary>
    /// A next turn's payout's condition with the stores of the next turn's start's hooks before it (its first <paramref name="hooksBefore"/>) put in place
    /// of the fields they store (backwards, as the code runs them forwards), each on its owner taking part; null where a store it waits on can't be.
    /// </summary>
    private static HookValue? BeforeTheNextTurnsStores(HookValue condition, IReadOnlyList<(string Hook, IReadOnlyList<HookStep>? Steps)> nextTurn, int hooksBefore)
    {
        for (var i = hooksBefore - 1; i >= 0; i--)
        {
            if (nextTurn[i].Steps is not { } steps) continue;
            foreach (var store in steps.OfType<StoreFieldStep>().Reverse())
            {
                if (!Reads(condition, store.Field)) continue;
                if (store.When != null && !OnlyTakesPart(store.When)) return null;
                condition = Substituted(condition, store.Field, store.Value);
            }
        }
        return condition;
    }

    /// <summary>
    /// A next turn's payout's condition (as the players' turn is over) reads only what's settled then (decision #483): its own fields (what the turn's
    /// play and turn's-end hooks stored, which a simulation runs), its values, constants, its owner taking part, the hook's player, the turn number (the
    /// next one) and the side whose turn it is. Not the fight's log of this turn (the next turn's is a new one), nor anything a player has then (block,
    /// hand, energy: the next turn's start changes them).
    /// </summary>
    private static bool SettledAsTheTurnEnds(HookValue condition) => condition switch
    {
        HookConstant or HookVar or HookField => true,
        HookFactValue fact => fact.Fact is HookFact.TakesPart or HookFact.EventIsOwners or HookFact.TurnNumber or HookFact.EnemiesTurn,
        HookTest test => SettledAsTheTurnEnds(test.Test),
        HookNot not => SettledAsTheTurnEnds(not.Inner),
        HookMath math => SettledAsTheTurnEnds(math.Left) && SettledAsTheTurnEnds(math.Right),
        _ => false,
    };

    /// <summary>A command that gives its owner's side something (a payout's command).</summary>
    private static bool Gives(HookStep step) => step switch
    {
        GainBlockStep { To: null } or GainEnergyStep or DrawStep or ChannelStep or HealStep or GainMaxHpStep or GainStarsStep or SummonStep => true,
        DamageStep damage => damage.Target is not (HookTarget.Owner or HookTarget.PlayOwner or HookTarget.LivingPlayers),
        ApplyPowerStep apply => apply.Target == HookTarget.Owner ? !apply.Debuff : apply.Target is HookTarget.AllEnemies or HookTarget.LivingOpponents or HookTarget.RandomEnemy && apply.Debuff,
        _ => false,
    };

    /// <summary>
    /// A condition that only asks its owner takes part (or that the hook's player is its owner, or that the side ending is the players':
    /// side == CombatSide.Player, the players' turn's end the payouts are about): no condition of the payout's own.
    /// </summary>
    private static bool OnlyTakesPart(HookValue when) => when switch
    {
        HookTest test => OnlyTakesPart(test.Test),
        HookFactValue { Fact: HookFact.TakesPart or HookFact.EventIsOwners } => true,
        HookNot { Inner: HookFactValue { Fact: HookFact.EnemiesTurn } } => true,
        HookMath { Operation: HookOperation.And } both => OnlyTakesPart(both.Left) && OnlyTakesPart(both.Right),
        _ => false,
    };

    /// <summary>
    /// A payout's condition as it stands during the turn: the turn's end's stores before the payout (its first <paramref name="turnEndHooksBefore"/>
    /// hooks), each on its owner taking part, put in place of the fields they store (backwards, as the code runs them forwards), when what it then
    /// reads only a play changes: its own fields that only its play hooks (and the turn's end) store, the fight's log of this turn's card plays
    /// (not for a next turn's payout), its owner taking part, the hook's player, the turn number, constants and its values. Null when it reads
    /// anything else (block, the hand, energy, a hit) or a store it waits on can't be put in place.
    /// </summary>
    private static HookValue? DuringTheTurn(HookValue condition, IReadOnlyList<HookProgram> programs, int turnEndHooksBefore, bool nextTurn)
    {
        for (var i = turnEndHooksBefore - 1; i >= 0; i--)
        {
            if (programs.FirstOrDefault(program => program.Hook == TurnEndHooks[i]) is not { } program) continue;
            foreach (var store in program.Steps.OfType<StoreFieldStep>().Reverse())
            {
                if (!Reads(condition, store.Field)) continue;
                if (store.When != null && !OnlyTakesPart(store.When)) return null;
                condition = Substituted(condition, store.Field, store.Value);
            }
        }
        var storedBy = programs.SelectMany(program => new ModelSpec("", ModelKind.Power, new[] { program }).Steps().OfType<StoreFieldStep>().Select(store => (program.Hook, store.Field))).ToList();
        bool Allowed(HookValue value) => value switch
        {
            HookConstant or HookVar => true,
            HookFactValue fact => fact.Fact is HookFact.TakesPart or HookFact.EventIsOwners or HookFact.TurnNumber or HookFact.EnemiesTurn,
            HookField field => storedBy.Where(stored => stored.Field == field.Field)
                .All(stored => stored.Hook is HookName.BeforeCardPlayed or HookName.AfterCardPlayed || TurnEndHooks.Contains(stored.Hook)),
            HookHistory history => !nextTurn && history.Query.Kind is HistoryKind.CardPlayStarted or HistoryKind.CardPlayFinished,
            HookTest test => Allowed(test.Test),
            HookNot not => Allowed(not.Inner),
            HookMath math => Allowed(math.Left) && Allowed(math.Right),
            _ => false,
        };
        return Allowed(condition) ? condition : null;
    }

    /// <summary>A condition during the turn reads what a play changes: a field a play hook of its own stores, or the fight's log of card plays.</summary>
    private static bool PlayChanges(HookValue during, IReadOnlyList<HookProgram> programs)
    {
        var values = new ModelSpec("", ModelKind.Power, Array.Empty<HookProgram>()) { Payouts = new[] { new Payout("", during) } }.Values().ToList();
        var storedOnAPlay = programs.Where(program => program.Hook is HookName.BeforeCardPlayed or HookName.AfterCardPlayed)
            .SelectMany(program => new ModelSpec("", ModelKind.Power, new[] { program }).Steps().OfType<StoreFieldStep>()).Select(store => store.Field).ToHashSet(StringComparer.Ordinal);
        return values.Any(value => value is HookHistory || value is HookField field && storedOnAPlay.Contains(field.Field));
    }

    /// <summary>The value reads the field.</summary>
    private static bool Reads(HookValue value, string field) => new ModelSpec("", ModelKind.Power, Array.Empty<HookProgram>()) { Payouts = new[] { new Payout("", value) } }
        .Values().OfType<HookField>().Any(read => read.Field == field);

    /// <summary>The value with what a store put in a field in place of the field.</summary>
    private static HookValue Substituted(HookValue value, string field, HookValue stored) => value switch
    {
        HookField read when read.Field == field => stored,
        HookTest test => test with { Test = Substituted(test.Test, field, stored) },
        HookNot not => new HookNot(Substituted(not.Inner, field, stored)),
        HookMath math => math with { Left = Substituted(math.Left, field, stored), Right = Substituted(math.Right, field, stored) },
        HookWays ways => ways with { Ways = ways.Ways.Select(way => new HookWay(Substituted(way.When, field, stored), Substituted(way.Value, field, stored))).ToList() },
        _ => value,
    };

    /// <summary>
    /// Its AfterDamageReceived acts (a step that isn't a store) on its owner losing HP, every step waiting on target == base.Owner and
    /// result.UnblockedDamage &gt; 0 (or &gt;= 1), and nothing it does is a tab's amount (block, damage, cards drawn, energy: those are the play
    /// log's tabs, Centennial Puzzle's draw): its tab is judged on how the turn ends (HookOutcome.ReactsToHpLoss).
    /// </summary>
    private static bool ReactsToHpLoss(IReadOnlyList<HookProgram> programs)
    {
        if (programs.FirstOrDefault(program => program.Hook == HookName.AfterDamageReceived) is not { } received) return false;
        var steps = new ModelSpec("", ModelKind.Power, new[] { received }).Steps().ToList();
        static bool LostHp(HookValue value) => value is HookMath { Left: HookFactValue { Fact: HookFact.HitUnblocked } } math
            && (math.Operation == HookOperation.Greater && math.Right is HookConstant { Value: 0m } || math.Operation == HookOperation.GreaterOrEqual && math.Right is HookConstant { Value: 1m });
        static bool Needs(HookValue? when, Func<HookValue, bool> matches) => when switch
        {
            HookTest test => matches(test.Test) || Needs(test.Test, matches),
            HookMath { Operation: HookOperation.And } both => Needs(both.Left, matches) || Needs(both.Right, matches),
            // Each way of an or needs it (Rupture's apply on its two ways, a card's or none).
            HookMath { Operation: HookOperation.Or } either => Needs(either.Left, matches) && Needs(either.Right, matches),
            _ => when != null && matches(when),
        };
        return steps.Any(step => step is not StoreFieldStep)
            && steps.All(step => Needs(step.When, value => value is HookFactValue { Fact: HookFact.TargetIsOwner }) && Needs(step.When, LostHp))
            && TabOf(programs) is null or TabKind.Trigger;
    }

    /// <summary>The condition holds only when a fact <paramref name="matches"/> holds (or fails: <paramref name="holds"/> false): one of its ands.</summary>
    private static bool Requires(HookValue? when, Func<HookFactValue, bool> matches, bool holds) => when switch
    {
        HookFactValue fact => holds && matches(fact),
        HookNot not => Requires(not.Inner, matches, !holds),
        HookTest test => Requires(test.Test, matches, holds),
        HookMath { Operation: HookOperation.And } both when holds => Requires(both.Left, matches, holds) || Requires(both.Right, matches, holds),
        HookMath { Operation: HookOperation.Or } either when !holds => Requires(either.Left, matches, holds) || Requires(either.Right, matches, holds),
        _ => false,
    };

    /// <summary>
    /// A read model's tab, from what its commands give (decision #132's kinds): block, damage, cards drawn or energy, by its first command that
    /// gives one; a trigger for one that acts otherwise; none for a model that only changes the damage or block math.
    /// </summary>
    private static TabKind? TabOf(IReadOnlyList<HookProgram> programs)
    {
        var steps = new ModelSpec("", ModelKind.Power, programs).Steps().ToList();
        foreach (var step in steps)
            switch (step)
            {
                case GainBlockStep: return TabKind.Block;
                case DamageStep: return TabKind.Damage;
                case DrawStep: return TabKind.Draw;
                case GainEnergyStep: return TabKind.Energy;
                case SummonStep: return TabKind.Summon;
                // Cards made into a player's draw pile: how many (decision #161), unless its crossing makes it a trigger.
                case MakeIntoDrawStep: return TabKind.CardsMade;
            }
        // A pass of the HP-loss pipeline changes the HP a hit takes: it acts (the hand-written models' trigger: Tungsten Rod, The Boot). A power an
        // attack spends (its AfterAttack takes its own stacks: Gigantification's Decrement) acts on that play (decision #228).
        return steps.Any(step => step is ApplyPowerStep or ChannelStep or GainStarsStep or UpgradeCardStep or AfflictCardsStep or ApplyKeywordStep or FreeInHandStep or MakeCopyStep or MakeRandomInHandStep or MakeIntoHandStep or AutoPlayFromDrawStep or PickToHandStep)
            || programs.Any(program => program.Returns != null && program.Hook is HookName.ModifyHpLostBeforeOsty or HookName.ModifyHpLostBeforeOstyLate or HookName.ModifyHpLostAfterOsty or HookName.ModifyHpLostAfterOstyLate)
            // An X pass that changes the X of the card being played acts on that play (decision #489: Chemical X).
            || programs.Any(program => program.Returns != null && program.Hook == HookName.ModifyXValue)
            || programs.Any(ModelSpec.SpentByAnAttack)
            // A term that changed a damage, told so (Hook.AfterModifyingDamageAmount: Slow's, Hard to Kill's flash): it acts there (decision #229).
            || programs.Any(program => program.Hook == HookName.AfterModifyingDamageAmount)
            // A play that changes the state its damage term reads (Slow's count of the cards played) acts on that play.
            || ChangesItsTermOnAPlay(programs)
            // A draw it stops, flashing as it says no (decision #710: No Draw's ShouldDraw), acts on the play whose draw it is.
            || StopsADrawFlashing(programs)
            ? TabKind.Trigger : null;
    }

    /// <summary>
    /// Its ShouldDraw can say no (a way returning 0) and flashes in it (NoDrawPower.ShouldDraw's Flash before its false): the engine logs it as it stops a
    /// draw (SimEngine.DrawPrevented). One that flashes only as the game tells it it stopped one (Fiddle's AfterPreventingDraw) has no tab (decision #710:
    /// the owner's call to make).
    /// </summary>
    private static bool StopsADrawFlashing(IReadOnlyList<HookProgram> programs) =>
        programs.FirstOrDefault(program => program.Hook == HookName.ShouldDraw) is { Returns: HookWays { Ways: var ways } } shouldDraw
        && ways.Any(way => way.Value is HookConstant { Value: 0m })
        && new ModelSpec("", ModelKind.Power, new[] { shouldDraw }).Steps().Any(step => step is FlashStep);

    /// <summary>A play hook stores to state a damage term of its own reads (Slow's SlowAmount, which its ModifyDamageMultiplicative reads).</summary>
    private static bool ChangesItsTermOnAPlay(IReadOnlyList<HookProgram> programs)
    {
        var termFields = ModelSpec.TermFieldsOfAPlay(programs);
        return programs.Where(program => program.Hook is HookName.BeforeCardPlayed or HookName.AfterCardPlayed)
            .SelectMany(program => new ModelSpec("", ModelKind.Power, new[] { program }).Steps()).Any(step => step is StoreFieldStep store && termFields.Contains(store.Field));
    }

    /// <summary>
    /// A play anyone makes sets off something that helps the model's owner: a play hook's block for its owner, or a buff on it, on a condition
    /// that doesn't need the play to be its owner's (Enrage's Strength on every Skill, Sneaky's block on another's Attack). On an enemy, that's
    /// your play helping it: a crossed tab (CLAUDE.md "Plain vs crossed"); on a teammate, your play helping your side: plain (ReadModel.HarmfulFor).
    /// </summary>
    private static bool HelpsOwnerOf(IReadOnlyList<HookProgram> programs) =>
        programs.Where(program => program.Hook is HookName.BeforeCardPlayed or HookName.AfterCardPlayed)
            .SelectMany(program => new ModelSpec("", ModelKind.Power, new[] { program }).Steps())
            .Any(step => step is GainBlockStep or ApplyPowerStep { Target: HookTarget.Owner, Debuff: false } && !Needs(step.When, HookFact.PlayIsOwners))
        // An AfterAttack that helps its owner on an attack that hit it (decision #421: Skittish's block once a card's attack's first result on it took HP
        // past block): the attack's results on its owner asked, so it's another's attack setting it off (Vigor's and Bone Flute's are their owner's own).
        || programs.Where(program => program.Hook == HookName.AfterAttack)
            .Any(program => new ModelSpec("", ModelKind.Power, new[] { program }) is var spec
                && spec.Values().Any(value => value is HookFactValue { Fact: HookFact.AttackResultOn or HookFact.AttackUnblockedOn, Creature.Who: HookWho.Owner })
                && spec.Steps().Any(step => step is GainBlockStep or ApplyPowerStep { Target: HookTarget.Owner, Debuff: false }));

    /// <summary>
    /// A play sets off something that hurts the model's owner: a play hook's debuff on its owner (Tender's Strength and Dexterity
    /// down on each card you play). On a player, that's the play hurting you or your side: a crossed tab (CLAUDE.md "Plain vs crossed");
    /// on an enemy, it helps you: plain (ReadModel.HarmfulFor).
    /// </summary>
    private static bool HurtsOwnerOf(IReadOnlyList<HookProgram> programs) =>
        programs.Where(program => program.Hook is HookName.BeforeCardPlayed or HookName.AfterCardPlayed)
            .SelectMany(program => new ModelSpec("", ModelKind.Power, new[] { program }).Steps())
            .Any(step => step is ApplyPowerStep { Target: HookTarget.Owner, Debuff: true }
                // An affliction on its owner's cards (Smoggy's Smog on their Skills, decision #475): each of the game's is against the card's holder.
                or AfflictCardsStep)
        // A Status or a Curse made into its owner's own draw pile (Biiig Hug's Soot on a shuffle a play sets off).
        || new ModelSpec("", ModelKind.Power, programs).Steps().Any(step => step is MakeIntoDrawStep { Harms: true } make && MadeFor(make.For).All(creature => creature is { Who: HookWho.Owner, PetOwner: false })
            // Or into its owner's own hand.
            || step is MakeIntoHandStep { Harms: true } intoHand && MadeFor(intoHand.For).All(creature => creature is { Who: HookWho.Owner, PetOwner: false }));

    /// <summary>
    /// A play sets off something that hurts the player who made it: a play hook's damage or debuff on the card's owner (Galvanic's damage to
    /// whoever plays a Galvanized card). That's the play hurting you, whoever owns the model: a crossed tab (CLAUDE.md "Plain vs crossed",
    /// ReadModel.HarmfulFor), its own kind of tab kept (a damage tab's amount).
    /// </summary>
    private static bool HurtsPlayOwnerOf(IReadOnlyList<HookProgram> programs) =>
        programs.Where(program => program.Hook is HookName.BeforeCardPlayed or HookName.AfterCardPlayed)
            .SelectMany(program => new ModelSpec("", ModelKind.Power, new[] { program }).Steps())
            .Any(step => step is DamageStep { Target: HookTarget.PlayOwner } or ApplyPowerStep { Target: HookTarget.PlayOwner, Debuff: true })
        // A hit that sets off damage back to its dealer (Thorns' BeforeDamageReceived, Flame Barrier's and Reflect's AfterDamageReceived): the play's
        // attack hurts the player who made it (or their pet).
        || programs.Where(program => program.Hook is HookName.BeforeDamageReceived or HookName.AfterDamageReceived)
            .SelectMany(program => new ModelSpec("", ModelKind.Power, new[] { program }).Steps())
            .Any(step => step is DamageStep { Target: HookTarget.Dealer }
                // A Status or a Curse made into the draw pile of the hit's dealer (or its pet's player: Personal Hive's Dazed).
                || step is MakeIntoDrawStep { Harms: true } make && MadeFor(make.For).All(creature => creature is { Who: HookWho.Dealer }))
        // A Status or a Curse made into the hand of the player who played the card (Withering Presence's Wither on its Target's play).
        || programs.Where(program => program.Hook is HookName.BeforeCardPlayed or HookName.AfterCardPlayed)
            .SelectMany(program => new ModelSpec("", ModelKind.Power, new[] { program }).Steps())
            .Any(step => step is MakeIntoHandStep { Harms: true } intoHand && MadeFor(intoHand.For).All(creature => creature is { Who: HookWho.PlayOwner }));

    /// <summary>The creatures a made card's player is, on each way its code sets it (MakeIntoDrawStep.For, MakeIntoHandStep.For).</summary>
    private static IEnumerable<HookCreature?> MadeFor(HookValue made) => made switch
    {
        HookWays ways => ways.Ways.Select(way => (way.Value as HookFactValue)?.Creature),
        HookFactValue fact => new[] { fact.Creature },
        _ => new HookCreature?[] { null },
    };

    /// <summary>The condition holds only when the fact does (it's one of the condition's ands, not under a not).</summary>
    private static bool Needs(HookValue? when, HookFact fact) => when switch
    {
        HookFactValue value => value.Fact == fact,
        HookTest test => Needs(test.Test, fact),
        HookMath { Operation: HookOperation.And } both => Needs(both.Left, fact) || Needs(both.Right, fact),
        HookMath { Operation: HookOperation.Or } either => Needs(either.Left, fact) && Needs(either.Right, fact),
        _ => false,
    };

    /// <summary>The assembly of the game's AbstractModel a class builds on (decision #701); its own where none is found.</summary>
    private static Assembly GameAssemblyOf(Type type)
    {
        for (var current = type.BaseType; current != null; current = current.BaseType)
            if (current.Name == "AbstractModel") return current.Assembly;
        return type.Assembly;
    }

    /// <summary>A gap in a body: what the reader or the translator can't follow, named.</summary>
    private sealed class Gap : Exception
    {
        public Gap(ReaderCapability capability, string reason) : base(reason) => Capability = capability;

        public ReaderCapability Capability { get; }
    }

    /// <summary>A gap as a hook's reading names it: its words and the capability it waits on.</summary>
    internal readonly record struct GapOf(ReaderCapability Capability, string Text);

    /// <summary>One class's translation: its hooks, each body's steps and values, with what's known about the class (its kind, its assembly).</summary>
    private sealed class Translation
    {
        private readonly Type _type;

        /// <summary>
        /// The game's assembly the model's class builds on (its AbstractModel's: the class's own for every game class, on either branch's file), where the
        /// game's powers, cards, monsters and enums are looked up by name, so a class written for the tests reads them too (decision #701).
        /// </summary>
        private readonly Assembly _game;
        private readonly ModelKind _kind;
        private readonly Func<MethodBase, List<CodeOp>> _read;
        private string _hook = "";

        /// <summary>The stores of the body being read (a local kept before one of them, used after it, is the value as it was then).</summary>
        private List<StoreStep> _stores = new();

        /// <summary>The place of the step being read (its offset in its method).</summary>
        private int _at;

        /// <summary>The locals a hook body keeps before a store (each a LetStep at its place); null where none can be kept (a value's getter).</summary>
        private List<(string Name, int Offset, HookValue Value)>? _lets;

        /// <summary>An orb's body is being read: its values (this.PassiveVal) are the values as shown (HookOrbProperty), not their getters' code.</summary>
        private bool _shownValues;

        /// <summary>The tests being read are one way to a step that holds only where the hook's player is its owner (TestsHookPlayerIsOwner).</summary>
        private bool _wayTestsHookPlayerIsOwner;

        /// <summary>The condition of the counter loop whose body is being read (its steps run only where it holds); null outside one.</summary>
        private ProgramCondition? _loopCondition;

        /// <summary>Whether the steps being read are in a counter loop's body (for i &lt; n), its rounds a RepeatStep's (Call of the Void's array filled round by round).</summary>
        private bool _inCounterLoop;

        /// <summary>OrbModel's own values (its abstract decimal properties: PassiveVal, EvokeVal), read from the base class.</summary>
        private IReadOnlySet<string> OrbValueProperties()
        {
            for (var type = _type.BaseType; type != null; type = type.BaseType)
                if (type.Name == "OrbModel")
                    return type.GetProperties(Declared).Where(property => property.GetMethod is { IsAbstract: true } && property.PropertyType.Name == "Decimal")
                        .Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
            return new HashSet<string>();
        }

        /// <summary>A method of the model's base class whose code returns Hook.<paramref name="hook"/>'s value (OrbModel.ModifyOrbValue: Hook.ModifyOrbValue).</summary>
        private bool CallsHook(string method, string hook)
        {
            for (var type = _type.BaseType; type != null; type = type.BaseType)
                if (type.GetMethods(Declared).FirstOrDefault(candidate => candidate.Name == method && !candidate.IsAbstract) is { } found)
                {
                    try { return ProgramReader.ReadReturnedValue(type, found, _read) is QueryValue { Type: "Hook", Name: var called } && called == hook; }
                    catch (InvalidOperationException) { return false; }
                }
            return false;
        }

        /// <summary>
        /// An orb's trigger hook whose code only calls OrbModel.TriggerPassive with no target (TriggerPassive(choiceContext, null)): its passive goes
        /// off then, Hook.ModifyOrbPassiveTriggerCount's count of times (the engine's rule for OrbModel.TriggerPassive).
        /// </summary>
        public bool CallsTriggerPassive(MethodInfo hook)
        {
            List<CodeOp> ops;
            try { ops = _read(ProgramReader.BodyOf(hook)); }
            catch { return false; }
            var call = ops.FindIndex(instruction => instruction.IsCall && instruction.Member is { Name: "TriggerPassive" });
            if (call < 1 || ops[call - 1].OpCode != System.Reflection.Emit.OpCodes.Ldnull) return false;
            var program = ProgramReader.Read(_type, _read, hook.Name);
            return !program.All().Any() && !program.Unknowns.Any()
                && !ops.Any(instruction => instruction.IsCall && instruction.Member is { } member && member.Name != "TriggerPassive" && ChangesAGameObject(member));
        }

        /// <summary>
        /// An orb's values (OrbModel's PassiveVal and EvokeVal), each its getter's code; one that's just one of its own fields (Dark's EvokeVal is
        /// _evokeVal) is that field (an alias); and its own fields as its constructor starts them. A getter the reader can't follow is a gap.
        /// </summary>
        public (IReadOnlyDictionary<string, HookValue>? Values, IReadOnlyDictionary<string, string>? Aliases, IReadOnlyDictionary<string, decimal>? Starts, GapOf? Gap) OrbValuesOf()
        {
            var values = new Dictionary<string, HookValue>(StringComparer.Ordinal);
            var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                foreach (var property in OrbValueProperties().Order(StringComparer.Ordinal))
                {
                    _hook = "get_" + property;
                    var getter = FindGetter(property) ?? throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: no {property} getter");
                    var value = Value(ProgramReader.ReadReturnedValue(_type, getter, _read) ?? throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: the value {property}"));
                    if (value is HookField { Field: var field } && _type.GetField(field, Declared) != null) aliases[field] = property;
                    else values[property] = value;
                }
                var starts = new Dictionary<string, decimal>(StringComparer.Ordinal);
                foreach (var store in ProgramReader.ReadConstructor(_type, _read).All().OfType<StoreStep>())
                    if (_type.GetField(store.Field, Declared) != null && Value(store.Value) is HookConstant { Value: var start }) starts[store.Field] = start;
                    else throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: its constructor stores {store.Field} = {store.Value}");
                // Every own field its code reads starts where its constructor puts it (or at 0, a field's default).
                return (values.Count > 0 ? values : null, aliases.Count > 0 ? aliases : null, starts.Count > 0 ? starts : null, null);
            }
            catch (Gap gap)
            {
                return (null, null, null, new GapOf(gap.Capability, gap.Message));
            }
        }

        /// <summary>
        /// The numbers its own data starts with other than 0 (decision #917: AutomationPower's Data.cardsLeft = 10), read from its data class's constructor,
        /// as the fields its hooks read ("Data.cardsLeft"): a power landing in a simulation starts there, as the game's InitInternalData makes it.
        /// </summary>
        public IReadOnlyDictionary<string, decimal>? DataStarts()
        {
            if (_type.GetNestedType(ProgramReader.OwnDataPrefix.TrimEnd('.'), BindingFlags.Public | BindingFlags.NonPublic) is not { } data) return null;
            var starts = new Dictionary<string, decimal>(StringComparer.Ordinal);
            foreach (var store in ProgramReader.ReadConstructor(data, _read).All().OfType<StoreStep>())
                if (store.Value is ConstantValue { Value: not 0 } start) starts[ProgramReader.OwnDataPrefix + store.Field] = start.Value;
            return starts.Count > 0 ? starts : null;
        }

        private MethodInfo? FindGetter(string property)
        {
            for (var type = _type; type != null; type = type.BaseType)
                if (type.GetProperty(property, Declared)?.GetMethod is { IsAbstract: false } getter) return getter;
            return null;
        }

        /// <summary>
        /// Its own values a method of its own that isn't a hook stores (The Bomb's SetDamage: DynamicVars.Damage.BaseValue = damage, which its card
        /// calls as it lands), as state fields ("Var.Damage"): each instance has its own.
        /// </summary>
        public IEnumerable<string> VarsStoredOutsideHooks()
        {
            var hooks = Hooks(_type).Select(hook => hook.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var method in _type.GetMethods(Declared).Where(method => !method.IsSpecialName && !method.Name.StartsWith('<') && !hooks.Contains(method.Name) && !method.IsVirtual))
            {
                ModelProgram program;
                try { program = ProgramReader.Read(_type, _read, method.Name); }
                catch { continue; }
                foreach (var store in program.All().OfType<StoreStep>().Where(store => store.Field.StartsWith(ProgramReader.OwnVarPrefix, StringComparison.Ordinal)))
                    yield return VarFieldPrefix + OwnVarKey(store.Field[ProgramReader.OwnVarPrefix.Length..]);
            }
        }

        /// <summary>How the power's applications are kept: its InstanceType, read from its code.</summary>
        public PowerCopies Copies() =>
            Returned(_type, "get_InstanceType") is ConstantValue instance ? EnumName(_game, "PowerInstanceType", instance.Value) switch
            {
                "Instanced" => PowerCopies.EachApplication,
                "InstancedPerApplier" => PowerCopies.PerApplier,
                _ => PowerCopies.One,
            } : PowerCopies.One;

        public Translation(Type type, ModelKind kind, Func<MethodBase, List<CodeOp>> read)
        {
            _type = type;
            _game = GameAssemblyOf(type);
            _kind = kind;
            _read = read;
        }

        /// <summary>
        /// Its own questions (Questions: DoomPower.IsOwnerDoomed), each read from its code as a value for its owner; one the reader stops in is left out
        /// (a caller asking it is then unknown where it asks).
        /// </summary>
        public IReadOnlyDictionary<string, HookValue>? OwnQuestions()
        {
            var read = new SortedDictionary<string, HookValue>(StringComparer.Ordinal);
            foreach (var method in Questions(_type))
            {
                _hook = method.Name;
                try { read[method.Name] = Pruned(TestWays(ProgramReader.ReadReturnedWays(_type, method, _read))); }
                catch (Exception exception) when (exception is Gap or InvalidOperationException or NotSupportedException) { }
            }
            // Whether its owner's death sets off Fatal, where its class answers it (decision #622: Reattach's AreAllOtherSegmentsDead, Minion's false): asked
            // of each power on a dying enemy as the asker runs (SimEngine.DeathSetsOffFatal) where the adapter found an answer that isn't a constant; one
            // that doesn't read is unknown where it's asked, never the default.
            if (_type.GetMethod(FatalQuestion, BindingFlags.Instance | BindingFlags.Public, Type.EmptyTypes) is { } fatal && fatal.DeclaringType == _type)
            {
                _hook = fatal.Name;
                try { read[fatal.Name] = Pruned(TestWays(ProgramReader.ReadReturnedWays(_type, fatal, _read))); }
                catch (Exception exception) when (exception is Gap or InvalidOperationException or NotSupportedException) { read[fatal.Name] = new HookUnknown($"{_type.Name}.{fatal.Name} isn't read from its code"); }
            }
            return read.Count > 0 ? read : null;
        }

        /// <summary>PowerModel.ShouldOwnerDeathTriggerFatal: a power class's own answer, read into its questions where it declares one.</summary>
        private const string FatalQuestion = SimEngine.FatalQuestion;

        /// <summary>
        /// Its own whole numbers another class's code asks of it (ModelSpec.Numbers, decision #562: PoisonPower.CalculateTotalDamageNextTurn), each the value
        /// its code returns; one that doesn't read is left out (nothing asks it then: the caller's own reading says what it can't follow).
        /// </summary>
        public IReadOnlyDictionary<string, HookValue>? OwnNumbers()
        {
            var read = new SortedDictionary<string, HookValue>(StringComparer.Ordinal);
            foreach (var method in Numbers(_type))
            {
                _hook = method.Name;
                try { read[method.Name] = Pruned(Ways(ProgramReader.ReadReturnedWays(_type, method, _read))); }
                catch (Exception exception) when (exception is Gap or InvalidOperationException or NotSupportedException) { }
            }
            return read.Count > 0 ? read : null;
        }

        /// <summary>One of its own commands another class calls, read whole into steps; null where the reader stops (it's then not read).</summary>
        public IReadOnlyList<HookStep>? OwnCommand(MethodInfo method)
        {
            _hook = method.Name;
            try
            {
                var program = ProgramReader.Read(_type, _read, method.Name);
                _stores = program.All().OfType<StoreStep>().ToList();
                _body = program;
                if (program.Unknowns.Any() || OwnData(method, program) != null) return null;
                var steps = program.Steps.SelectMany(Step).ToList();
                return steps.Count == 0 ? null : steps;
            }
            catch (Gap)
            {
                return null;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        /// <summary>
        /// The stores a Modify hook's code makes as it works out its value (Stretch's gaveBonusBlock = true on the way that gives its bonus), each on its
        /// way's condition: StoreFieldSteps run once the value is worked out, so a store to a field the value reads is a gap; any other step is one too.
        /// </summary>
        private List<HookStep> StoresWorkingOut(MethodInfo hook, HookValue returns)
        {
            ModelProgram program;
            try { program = ProgramReader.Read(_type, _read, hook.Name); }
            catch (InvalidOperationException) { return new List<HookStep>(); }
            var stores = program.All().Where(step => step is StoreStep or DataStep).ToList();
            if (stores.Count == 0) return new List<HookStep>();
            _body = program;
            var steps = stores.SelectMany(Step).ToList();
            if (steps.FirstOrDefault(step => step is not StoreFieldStep) is { } other) throw new Gap(ReaderCapability.OwnData, $"gap: {hook.Name} changes its own state ({other.GetType().Name}) as it works out its value");
            var read = new ModelSpec("", ModelKind.Power, new[] { new HookProgram(HookName.ModifyBlockAdditive, Array.Empty<HookStep>()) { Returns = returns } }).Values().OfType<HookField>().Select(field => field.Field).ToHashSet(StringComparer.Ordinal);
            if (steps.OfType<StoreFieldStep>().FirstOrDefault(store => read.Contains(store.Field)) is { } readBack) throw new Gap(ReaderCapability.OwnData, $"gap: {hook.Name} stores {readBack.Field}, which its value reads");
            return steps;
        }

        /// <summary>
        /// A hook that acts only outside fights (Diagnostics/OutOfCombatHooks.txt), for this model's kind: a power's AfterRemoved isn't one, since
        /// PowerCmd.Remove runs it in the fight (RemoveInternal, then AfterRemoved(power.Owner)), as CreatureCmd.Kill does for the powers a death takes
        /// off; a relic's (RelicCmd.Remove: events, the console) is.
        /// </summary>
        internal bool OutsideFights(string hook) =>
            Diagnostics.CoverageLedger.OutOfCombatHooks.Contains(OutOfCombatTemplates.GetValueOrDefault(hook, hook)) && !(hook == nameof(HookName.AfterRemoved) && _kind == ModelKind.Power);

        /// <summary>
        /// The protected templates a kind's own out-of-combat hook calls, by that hook (decision #714): beta's RelicModel.IsAllowed (whether the relic can be
        /// offered) returns IsAllowedInternal, which Lasting Candy, Massive Scroll, Potion Belt, Silver Crucible and Winged Boots override. Not in the
        /// hook lists, which hold the kinds' public hooks (CoverageHookListTests).
        /// </summary>
        private static readonly Dictionary<string, string> OutOfCombatTemplates = new(StringComparer.Ordinal) { ["IsAllowedInternal"] = "IsAllowed" };

        /// <summary>One hook body of a kind the engine runs no read program for, read to its first gap (ReadEffects).</summary>
        public HookReading Effect(MethodInfo hook)
        {
            _hook = hook.Name;
            if (NotRun.TryGetValue(hook.Name, out var why)) return new HookReading(hook.Name, null) { NotRun = why };
            if (OutsideFights(hook.Name)) return new HookReading(hook.Name, null) { NotRun = "it acts outside fights (Diagnostics/OutOfCombatHooks.txt)" };
            static HookReading Gapped(string hook, GapOf gap) => new(hook, gap.Text) { Capability = gap.Capability };
            try
            {
                if (hook.ReturnType.FullName != typeof(void).FullName && !hook.ReturnType.Name.StartsWith(nameof(Task), StringComparison.Ordinal)) _ = Pruned(Ways(ProgramReader.ReadReturnedWays(_type, hook, _read)));
                else
                {
                    var program = ProgramReader.Read(_type, _read, hook.Name);
                    _stores = program.All().OfType<StoreStep>().ToList();
                    if (program.Unknowns.FirstOrDefault() is { } unknown) return Gapped(hook.Name, new GapOf(UnknownsCapability(unknown), "gap: the reader can't follow it: " + unknown));
                    if (OwnData(hook, program) is { } data) return Gapped(hook.Name, data);
                    foreach (var step in program.Steps) _ = Step(step).ToList();
                }
                return Gapped(hook.Name, new GapOf(ReaderCapability.EffectNotRun, $"gap: the engine runs no read {_type.BaseType?.Name}'s {hook.Name}"));
            }
            catch (Gap gap)
            {
                return Gapped(hook.Name, new GapOf(gap.Capability, gap.Message));
            }
            catch (Exception exception)
            {
                return Gapped(hook.Name, new GapOf(ReaderCapability.NotRead, $"gap: not read ({exception.GetType().Name}: {exception.Message})"));
            }
        }

        /// <summary>
        /// Why the last hook read (Hook) is unknown where it runs: a body that acts only as the players' next turn starts (decision #306) and doesn't
        /// read, its program an UnknownStep there; null for any other.
        /// </summary>
        public string? UnknownWhereItRuns { get; private set; }

        /// <summary>
        /// A hook read gives its owner's cards Retain with no step standing for it (decision #709: an AfterCardEnteredCombat on the entering card, a loop over
        /// its owner's cards: main's Phantom Blades): ModelSpec.GivesRetain.
        /// </summary>
        public bool GivesRetainUnstepped { get; private set; }

        public (HookProgram? Program, GapOf? Gap, string? NotRun) Hook(MethodInfo hook)
        {
            _hook = hook.Name;
            UnknownWhereItRuns = null;
            ReadToTheGap = null;
            // The stores and the place of the body read before are another method's, at offsets of their own: a hook's returns read with none (decision #696:
            // Surrounded's ModifyDamageMultiplicative read its switch on Facing against the store to Facing in the BeforePotionUsed read before it).
            _stores = new List<StoreStep>();
            _at = 0;
            if (NotRun.TryGetValue(hook.Name, out var why)) return (null, null, why);
            // A temporary stat power (decision #620: TemporaryPowers, read from its BeforeApplied) lands in a simulation as the power its BeforeApplied gives
            // (decision #400: SimAdapter.PowerTo, the ApplyPowerStep a hook makes), never as itself: its own landing and its amount changing never run
            // there. Only its turn's end does.
            if (hook.Name is "BeforeApplied" or "AfterPowerAmountChanged" && TemporaryOf(_type.Name) != null)
                return (null, null, "a temporary power lands as the power it gives (SimAdapter.PowerTo), never as itself: its landing and amount changes never run");
            if (OutsideFights(hook.Name)) return (null, null, "it acts outside fights (Diagnostics/OutOfCombatHooks.txt)");
            try
            {
                // A player's next turn's start (CombatManager.SetupPlayerTurn's hooks, decision #306): run in a projection, the hook's player that player.
                if (PlayersTurnStartHooks.Contains(hook.Name)) return OnlyAsThePlayersTurnStarts(hook, EnumNames.Parse<HookName>(hook.Name), when: null);
                // PowerCmd.Apply calls it only for a power whose ShouldScaleInMultiplayer is true (read from its code: PowerModel's is false); then
                // it's PowerCmd.Apply's own rule, read for every power class into its PowerRule (decision #234) and run by the engine as it lands one.
                if (hook.Name == "GetScaledAmountForMultiplayer")
                    return Returned(_type, "get_ShouldScaleInMultiplayer") is not ConstantValue { Value: not 0 }
                        ? (null, null, "PowerCmd.Apply never calls it: the power's ShouldScaleInMultiplayer is false")
                        : (null, null, "PowerCmd.Apply's scaling for the players: read into the class's PowerRule and run by the engine as it lands one (decision #234)");
                // A card entering the fight afflicted (Galvanic's Galvanized, Vital Spark's Tainted on a Power or Skill made or added): every command an
                // affliction on the entering card. An affliction is a fact of its card the adapter reads, and a card made during the simulation has its
                // profile built as it enters the fight (decision #739: EnteringAfflictionOf, SimAdapter.AsItEntersTheFight). Any other change to the
                // entering card (a keyword: Ghost Seed) stays a gap.
                if (hook.Name == "AfterCardEnteredCombat" && AfflictsTheEnteringCardOnly(hook))
                    return (null, null, "it afflicts a card as it enters the fight: the cards the adapter reads show their afflictions, and a card made in a simulation is profiled as it enters the fight, its tests read from this hook (decision #739: SimAdapter.AsItEntersTheFight)");
                // One that gives the entering card Retain and nothing else (main's Phantom Blades, decision #492): only the hand's flush reads it, as the range of
                // the cards that may keep Retain (decision #709: a card joining its owner's hand may while it's on, ModelSpec.GivesRetain).
                if (hook.Name == "AfterCardEnteredCombat" && RetainsTheEnteringCardOnly(hook))
                {
                    GivesRetainUnstepped = true;
                    return (null, null, "it gives a card Retain as it enters the fight: only the hand's flush as the turn ends reads it, where a card joining its owner's hand may keep Retain while it's on (decision #709)");
                }
                // One that changes nothing but the entering card (decision #903: Ghost Seed's Ethereal, Sword Sage's replays): the board's cards show it, and a card
                // made in a simulation is profiled as the listener's own code leaves a copy of it.
                if (hook.Name == "AfterCardEnteredCombat" && ChangesTheEnteringCardOnly(_type, _read))
                    return (null, null, "it changes only the card entering the fight: the cards the adapter reads show it, and a card made in a simulation is profiled as this hook leaves a copy of it (decision #903: SimAdapter.AsItEntersTheFight)");
                if (ChangesCostsAtFlushOnly(hook)) return (null, null, CostsAtFlush);
                if (SetsShownOnly(hook)) return (null, null, "it only sets what its cards show (an affliction's amount): no code a fight runs reads it");
                if (StartsATurn(hook.Name) && PastTheHorizon(hook) is { } horizon)
                {
                    if (horizon.Length > 0) return (null, new GapOf(ReaderCapability.ValueNotFollowed, horizon), null);
                    // A relic's body whose every command waits on its owner, a player, taking part: it acts only as the players' next turn starts,
                    // which a projection runs (decision #306).
                    return OnlyAsThePlayersTurnStarts(hook, EnumNames.Parse<HookName>(hook.Name), when: new HookFactValue(HookFact.TakesPart));
                }
                // Whether its owner's death sets off Fatal (decisions #431, #622): asked of every power on a dying creature by the adapter (SimAdapter.DeathSetsOffFatal, a
                // constant answer), else of the power's own question as the asker runs (OwnQuestions, SimEngine.DeathSetsOffFatal).
                if (hook.Name == "ShouldOwnerDeathTriggerFatal")
                    return (null, null, "read by the adapter for the creature it's on (SimAdapter.DeathSetsOffFatal: a constant answer), else read as its own question and asked as Fatal's test runs (SimEngine.DeathSetsOffFatal)");
                if (!EnumNames.TryParse<HookName>(hook.Name, out var name)) return (null, new GapOf(ReaderCapabilities.OfHook(hook.Name), $"gap: the simulator runs no read model's {hook.Name}"), null);
                // A creature-valued Modify hook (a damage's redirect: Wuppy's Loyalty, Die For You): the creature of the first way that holds.
                if (name is HookName.ModifyPreBlockDamageTarget or HookName.ModifyUnblockedDamageTarget)
                    return (new HookProgram(name, Array.Empty<HookStep>()) { Returns = Pruned(CreatureWays(ProgramReader.ReadReturnedWays(_type, hook, _read))) }, null, null);
                // Where a played card goes (a location-valued return: the location given, or it with its pile and position set).
                if (name is HookName.ModifyCardPlayResultLocation)
                    return (new HookProgram(name, Array.Empty<HookStep>()) { Returns = Pruned(LocationWays(ProgramReader.ReadReturnedWays(_type, hook, _read))) }, null, null);
                // A Should hook the engine asks (a true-or-false: 1 or 0).
                if (name is HookName.ShouldAllowHitting or HookName.ShouldCreatureBeRemovedFromCombatAfterDeath or HookName.ShouldPowerBeRemovedAfterOwnerDeath or HookName.ShouldPowerBeRemovedOnDeath
                        or HookName.ShouldStopCombatFromEnding
                        or HookName.ShouldClearBlock or HookName.ShouldTakeExtraTurnEarly or HookName.ShouldTakeExtraTurn or HookName.ShouldPlay or HookName.ShouldFlush
                        or HookName.ShouldDieLate
                    && hook.ReturnType.Name == "Boolean")
                    return (new HookProgram(name, Array.Empty<HookStep>()) { Returns = Pruned(WaysToTheGap(ProgramReader.ReadReturnedWays(_type, hook, _read), TestWay)) }, null, null);
                // Whether a player draws (decision #702): its answer, and its code's Flash() as its steps (No Draw flashes as it says no), run where it stops a
                // draw (ReadModel.AfterPreventingDraw); any other command in it is a gap.
                if (name is HookName.ShouldDraw && hook.ReturnType.Name == "Boolean")
                {
                    var answer = Pruned(WaysToTheGap(ProgramReader.ReadReturnedWays(_type, hook, _read), TestWay));
                    var flashes = BodySteps(hook);
                    if (flashes.Gap is { } flashGap) return (null, flashGap, null);
                    if (flashes.Steps!.Any(step => step is not FlashStep)) return (null, new GapOf(ReaderCapability.OtherHooks, "gap: a ShouldDraw that does more than flash"), null);
                    return (new HookProgram(name, flashes.Steps!) { Returns = answer }, null, null);
                }
                // A Try hook (TryModifyPowerAmountReceived): its answer each way (true: it changed the amount), and the amount its out parameter holds there.
                if (name is HookName.TryModifyPowerAmountReceived && hook.ReturnType.Name == "Boolean"
                    && OutName(hook) is { } outName)
                {
                    var answers = Pruned(TestWays(ProgramReader.ReadReturnedWays(_type, hook, _read)));
                    var amounts = ProgramReader.ReadOutWays(_type, hook, outName, _read) ?? throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: no out parameter {outName}");
                    return (new HookProgram(name, Array.Empty<HookStep>()) { Returns = Pruned(Ways(amounts)), Modifies = answers }, null, null);
                }
                // A card's cost as a Try hook (decisions #332, #334): read the same way, its answer and its out cost each way, the card the one costed
                // (HookFact.CardPile its pile) and originalCost the cost so far (HookFact.CostSoFar); the engine runs the energy passes and the star cost
                // pass wherever a simulation reads a hand card's cost (SimEngine.HandCost, HandStarCost).
                if (name is HookName.TryModifyEnergyCostInCombat or HookName.TryModifyEnergyCostInCombatLate or HookName.TryModifyStarCost && hook.ReturnType.Name == "Boolean"
                    && OutName(hook) is { } costName)
                {
                    var answers = Pruned(TestWays(ProgramReader.ReadReturnedWays(_type, hook, _read)));
                    var costs = Pruned(Ways(ProgramReader.ReadOutWays(_type, hook, costName, _read) ?? throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: no out parameter {costName}")));
                    return (new HookProgram(name, Array.Empty<HookStep>()) { Returns = costs, Modifies = answers }, null, null);
                }
                // A card's keyword pass (decision #481: Hook.ModifyKeywordsInCombat, CardModel.Keywords' Global source): each way's test and the keyword it adds
                // (`return keywords.Add(CardKeyword.Ethereal)`: its SimKeyword; `return false`: None), the card the one asked as a cost hook's.
                if (name is HookName.TryModifyKeywordsInCombat && hook.ReturnType.Name == "Boolean")
                    return (new HookProgram(name, Array.Empty<HookStep>()) { Returns = Pruned(KeywordWays(ProgramReader.ReadReturnedWays(_type, hook, _read))) }, null, null);
                // A number each way (a damage or block term, a play's count, an orb's passive count, a card's X: decision #489).
                if (hook.ReturnType.Name is "Decimal" || hook.ReturnType.Name is "Int32" && name is HookName.ModifyCardPlayCount or HookName.ModifyOrbPassiveTriggerCounts or HookName.ModifyXValue)
                {
                    var returns = Pruned(WaysToTheGap(ProgramReader.ReadReturnedWays(_type, hook, _read), NumberWay));
                    return (new HookProgram(name, StoresWorkingOut(hook, returns)) { Returns = returns }, null, null);
                }
                var body = BodySteps(hook);
                if (body.Gap is { } bodyGap) return (null, bodyGap, null);
                var steps = body.Steps!;
                // A step whose condition never holds in a fight never runs: left out.
                var never = steps.RemoveAll(step => step.When is HookConstant { Value: 0m });
                if (steps.Count == 0) return (null, null, never == 0 ? null : "its commands' conditions never hold in a fight");
                return (new HookProgram(name, steps), null, null);
            }
            catch (Gap gap)
            {
                return (null, new GapOf(gap.Capability, gap.Message), null);
            }
            catch (Exception exception)
            {
                return (null, new GapOf(ReaderCapability.NotRead, $"gap: not read ({exception.GetType().Name}: {exception.Message})"), null);
            }
        }

        /// <summary>
        /// A monster's hook (decision #427), read as a power's is (Hook), but two the simulator never runs for it: AfterAddedToRoom, which runs as it joins
        /// the fight (before the board the first decision reads, or with a creature a move or a death adds, whose starting powers the adapter reads with
        /// it: SimAdapter.SpawnsOf), and a hook the engine has no call for whose code changes nothing (no step, nothing unread: Queen's BeforeRemovedFromRoom
        /// clearing an animation), which the write scan holds to its code (HookWriteTests).
        /// </summary>
        public (HookProgram? Program, GapOf? Gap, string? NotRun) MonsterHook(MethodInfo hook)
        {
            if (hook.Name == "AfterAddedToRoom")
                return (null, null, "it runs as the monster joins the fight: before the board the first decision reads, or for a creature a move or a death adds, read with it as it joins (its starting powers)");
            if (!EnumNames.TryParse<HookName>(hook.Name, out _))
            {
                ModelProgram program;
                try { program = ProgramReader.Read(_type, _read, hook.Name); }
                catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException) { return Hook(hook); }
                if (!program.All().Any()) return (null, null, "its code changes nothing a fight follows: it only shows");
            }
            return Hook(hook);
        }

        /// <summary>Reading a body only a projection runs (OnlyAsThePlayersTurnStarts): a pick a projection goes past reads there (decision #866).</summary>
        private bool _onlyAsThePlayersTurnStarts;

        /// <summary>
        /// Bodies only a projection runs that read, still gone past as before (decision #870: the owner's call), by "Class.Hook": what each makes or gives
        /// sets off a listener that deals damage to every enemy (Black Hole on stars; Smokestack and Trash to Treasure on a Status card made), and a
        /// projection keeps that as HP it doesn't follow (decision #848), which can make a later turn's numbers `?`. The forecast audit's projection
        /// stays unknown where such a listener is on the board (decision #867).
        /// </summary>
        private static readonly Dictionary<string, (ReaderCapability Capability, string Why)> HeldForTheOwner = new(StringComparer.Ordinal)
        {
            ["StarNextTurnPower.AfterEnergyReset"] = (ReaderCapability.Stars, "its stars set off Black Hole's damage, which can add a ? to the Intent Forecast (the owner's call)"),
            ["EnnuiPower.BeforeHandDraw"] = (ReaderCapability.CardMade, "its Sadness sets off Smokestack's and Trash to Treasure's, which can add a ? to the Intent Forecast (the owner's call)"),
        };

        /// <summary>
        /// A hook body that acts only as the players' next turn starts (a player's SetupPlayerTurn hooks; a relic's turn's-start body whose every
        /// command waits on its owner taking part), which only a projection runs (decision #306): its program, or, where it doesn't read, an
        /// UnknownStep there (on <paramref name="when"/>), the class's other hooks read as they were (UnknownWhereItRuns).
        /// </summary>
        private (HookProgram? Program, GapOf? Gap, string? NotRun) OnlyAsThePlayersTurnStarts(MethodInfo hook, HookName name, HookValue? when)
        {
            (List<HookStep>? Steps, GapOf? Gap) body;
            _onlyAsThePlayersTurnStarts = true;
            try { body = BodySteps(hook); }
            catch (Gap gap) { body = (null, new GapOf(gap.Capability, gap.Message)); }
            catch (Exception exception) { body = (null, new GapOf(ReaderCapability.NotRead, $"gap: not read ({exception.GetType().Name}: {exception.Message})")); }
            finally { _onlyAsThePlayersTurnStarts = false; }
            // A body that reads, held for the owner's call (decision #870): followed, what it sets off can take enemies' HP the projection doesn't follow,
            // and so add a `?` to the Intent Forecast's later turns where it showed a number. The own fields it reads are kept as its state (decision #876).
            IReadOnlyList<HookValue>? keeps = null;
            if (body.Gap == null && HeldForTheOwner.TryGetValue($"{_type.Name}.{hook.Name}", out var held))
            {
                // Its own fields, and its own values its code stores outside its hooks (made state with the rest: VarsAsState).
                var storedOutside = VarsStoredOutsideHooks().ToHashSet(StringComparer.Ordinal);
                keeps = new ModelSpec(_type.Name, _kind, new[] { new HookProgram(name, body.Steps!) }).Values()
                    .Where(value => value is HookField || value is HookVar variable && storedOutside.Contains(VarFieldPrefix + variable.Key))
                    .DistinctBy(value => value is HookField field ? field.Field : VarFieldPrefix + ((HookVar)value).Key, StringComparer.Ordinal).ToList();
                body = (null, new GapOf(held.Capability, "held: " + held.Why));
            }
            if (body.Gap is { } bodyGap)
            {
                UnknownWhereItRuns = bodyGap.Text;
                // One that acts as the fight's first turn starts alone (Runic Capacitor's orb slots, decision #938) is unknown there and nowhere later.
                if (ActsOnTheFirstTurnOnly(hook))
                {
                    var firstTurn = new HookMath(HookOperation.LessOrEqual, new HookFactValue(HookFact.TurnNumber), new HookConstant(1m));
                    when = when == null ? firstTurn : new HookMath(HookOperation.And, when, firstTurn);
                }
                // Only a projection runs it; where what its code does there changes nothing a projection follows (decision #308: a player's energy,
                // cards, HP, read as TurnStartGap.ForecastIgnores reads it), the projection goes on past it, as it does past a class with no model.
                // What its commands set off is kept with it (decision #867): a listener on the board may hear it.
                var skipped = ReadModels.ForecastCommands(_type, new[] { hook.Name }, _read);
                var moves = ReadModels.MovesIn(_type, new[] { hook.Name }, _read);
                var unknown = new UnknownStep($"{_type.Name}'s {hook.Name} isn't read ({bodyGap.Text})")
                {
                    When = when, ForecastIgnores = skipped != null, Tells = skipped == null ? null : ReadModels.ForecastTells(_type.Assembly, skipped, _read, moves.NewCards),
                    PowerTold = skipped == null ? null : ReadModels.ForecastPowerTold(_type, skipped, _read),
                    NotIntoTheDeck = skipped != null && !moves.IntoTheDeck, About = skipped is { Count: > 0 } ? ReadModels.WhoseEvents(_type, new[] { hook.Name }, _read) : SkipAbout.Anyone,
                    Keeps = keeps is { Count: > 0 } ? keeps : null,
                };
                return (new HookProgram(name, new HookStep[] { unknown }), null, null);
            }
            var steps = body.Steps!;
            var never = steps.RemoveAll(step => step.When is HookConstant { Value: 0m });
            if (steps.Count == 0) return (null, null, never == 0 ? "nothing in its body acts" : "its commands' conditions never hold in a fight");
            return (new HookProgram(name, steps), null, null);
        }

        /// <summary>A hook body's commands, each translated at its place (a let where the code keeps a local), or the gap where the reader stops.</summary>
        private (List<HookStep>? Steps, GapOf? Gap) BodySteps(MethodInfo hook)
        {
            // A hook its class inherits from an abstract game class (RunHooks: TemporaryStrengthPower's) is that method, read with the class as its model.
            var program = hook.DeclaringType == _type ? ProgramReader.Read(_type, _read, hook.Name) : ProgramReader.ReadMethod(_type, hook, _read);
            _stores = program.All().OfType<StoreStep>().ToList();
            _body = program;
            if (program.Unknowns.FirstOrDefault() is { } unknown) return (null, new GapOf(UnknownsCapability(unknown), "gap: the reader can't follow it: " + unknown));
            if (OwnData(hook, program) is { } data) return (null, data);
            var steps = new List<HookStep>();
            var placed = new List<(int Offset, int Index)>();
            _lets = new List<(string Name, int Offset, HookValue Value)>();
            _shownValues = true;
            try
            {
                foreach (var step in program.Steps)
                {
                    placed.Add((step.Offset, steps.Count));
                    steps.AddRange(Step(step));
                }
                // Each local kept (a let) worked out where the code keeps it: before the first step after its place.
                foreach (var (local, offset, value) in _lets.OrderByDescending(let => let.Offset))
                {
                    var at = placed.Where(place => place.Offset > offset).Select(place => place.Index).DefaultIfEmpty(steps.Count).Min();
                    steps.Insert(at, new LetStep(local, value));
                }
            }
            finally
            {
                _lets = null;
                _shownValues = false;
            }
            return (steps, null);
        }

        /// <summary>
        /// The tests every step of a hook body waits on (decision #630), read even where the rest of the body isn't: a leading guard that returns early
        /// (Chains of Binding's `if (!participants.Contains(base.Owner)) return`), or an if around the whole body (Coolant's). Where it fails, the body
        /// does nothing. Every step the program reads carries it, unread ones (UnknownStep) included, so nothing of the body runs on its other way; a
        /// body whose code changes something no step shows (OwnData) has no place for that change, and so no guard. Null where no test is shared by
        /// every step, or where none of the shared ones translates.
        /// </summary>
        public HookValue? Guard(MethodInfo hook)
        {
            _hook = hook.Name;
            try
            {
                var program = hook.DeclaringType == _type ? ProgramReader.Read(_type, _read, hook.Name) : ProgramReader.ReadMethod(_type, hook, _read);
                if (program.Steps.Count == 0) return null;
                _stores = program.All().OfType<StoreStep>().ToList();
                _body = program;
                if (OwnData(hook, program) != null) return null;
                // The tests on every way to every step (the steps of a loop are relative to it: its own step carries the body's way in).
                List<ConditionLiteral>? shared = null;
                foreach (var step in program.Steps)
                {
                    if (step.Condition is not { IsAlways: false, IsNever: false } condition) return null;
                    foreach (var term in condition.Terms)
                    {
                        shared = shared == null ? term.ToList() : shared.Where(term.Contains).ToList();
                        if (shared.Count == 0) return null;
                    }
                }
                HookValue? guard = null;
                foreach (var literal in shared!)
                {
                    HookValue test;
                    try { test = Test(literal.Test); }
                    catch (Gap) { continue; } // a test it can't read: the guard is the others, which every step waits on too
                    if (test is not HookConstant) test = new HookTest(literal.At, test);
                    var holds = literal.Holds ? test : Not(test);
                    guard = guard == null ? holds : new HookMath(HookOperation.And, guard, holds);
                }
                return guard == null ? null : Simplified(guard);
            }
            catch (Exception exception) when (exception is Gap or InvalidOperationException or NotSupportedException)
            {
                return null;
            }
        }

        /// <summary>
        /// The commands of a hook that runs as the players' next turn starts (AfterEnergyReset, AfterPlayerTurnStart...): never run (past a simulation's
        /// horizon), read for what it pays out and on what (ModelSpec.Payouts, decision #239). Null where the reader stops.
        /// </summary>
        public IReadOnlyList<HookStep>? NextTurnSteps(MethodInfo hook)
        {
            _hook = hook.Name;
            try { return BodySteps(hook).Steps; }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// What a ModifyHandDraw adds to the players' next turn's hand draw (decision #483), as the draws it pays: a DrawStep of what each way adds to
        /// the count it's given (read as none: `count + Cards` is Cards), on that way's test with the ways before it failing. A way that leaves the
        /// count as it is adds nothing; any other (a count it multiplies or takes from) is where the reader stops (null), as is a body it can't read.
        /// </summary>
        public IReadOnlyList<HookStep>? HandDrawSteps(MethodInfo hook)
        {
            _hook = hook.Name;
            try
            {
                var returns = Pruned(Ways(ProgramReader.ReadReturnedWays(_type, hook, _read)));
                var ways = returns is HookWays several ? several.Ways : new[] { new HookWay(new HookConstant(1m), returns) };
                var steps = new List<HookStep>();
                HookValue before = new HookConstant(1m);
                foreach (var way in ways)
                {
                    var added = way.Value switch
                    {
                        HookConstant { Value: 0m } => null,
                        HookMath { Operation: HookOperation.Add, Left: HookConstant { Value: 0m }, Right: var right } => right,
                        HookMath { Operation: HookOperation.Add, Left: var left, Right: HookConstant { Value: 0m } } => left,
                        _ => throw new Gap(ReaderCapability.ValueNotFollowed, "gap: a hand draw it changes otherwise than by adding to it"),
                    };
                    var when = new HookMath(HookOperation.And, before, way.When);
                    if (added != null) steps.Add(new DrawStep(added) { When = Pruned(when) });
                    before = new HookMath(HookOperation.And, before, new HookNot(way.When));
                }
                return steps;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// The model's own data a hook's code works with beyond what the reader reads (its GetInternalData's object, a field of its class): a
        /// change to it the program shows no step for (a store to one of its fields, a call on one of its collections) changes the model's
        /// state unseen. Read: a store as a StoreStep at its place, a collection's change whose result isn't used as a DataStep at its place, a
        /// Remove whose result is tested (taken as a fact: HookFact.TakeBound); a query (Contains, Count...) changes nothing. Null: nothing unread.
        /// </summary>
        private GapOf? OwnData(MethodInfo hook, ModelProgram program)
        {
            List<CodeOp> ops;
            try { ops = _read(ProgramReader.BodyOf(hook)); }
            catch { return null; }
            // A monster's own model action in its own hook is a step of its own, translated or a gap there (its SetMoveImmediate: decision #427). A power's call
            // to its owner's monster's method stays the change it is here: what that method does is read at the call, every write of it not yet a step.
            var stepsAt = program.All().Where(step => step is DataStep or StoreStep or CardActionStep or OtherStoreStep
                    || _kind == ModelKind.Monster && step is CommandStep { Command: var action } && ProgramReader.IsModelAction(action)
                    // Another power's own method, its steps read as changes to that power's state (decision #451: OtherPowerSteps), or a gap there.
                    || step is CommandStep { Called.Count: > 0 }
                    // A power's own amount set outside a command (decision #574): a step, translated or a gap.
                    || step is CommandStep { Command.FullName: "PowerModel.SetAmount" })
                .Select(step => step.Offset).ToHashSet();
            // A model action its code makes itself, at its own place (a power's base.Owner.Monster.SetMoveImmediate: Reattach's, decision #431): the step
            // there, translated or a gap.
            var actionsAt = program.All().OfType<CommandStep>().Where(step => ProgramReader.IsModelAction(step.Command)).Select(step => (step.Offset, step.Command.FullName)).ToHashSet();
            // A set of numbers a field of its class keeps (decision #763: Conductor's Baton's) is its data too: every call that changes it is a step or a test read.
            var usesData = ops.Any(instruction => instruction.IsCall && instruction.Member is { Name: "GetInternalData" })
                || ops.Any(instruction => instruction.Member is { Kind: CodeMemberKind.Field } ownField && ownField.DeclaringType == _type.Name && IsNumberSetField(ownField));
            var nested = Procs.CardCode.NestedTypes(_type).Where(type => !type.Name.StartsWith('<')).Select(type => type.Name).ToHashSet(StringComparer.Ordinal);
            for (var index = 0; index < ops.Count; index++)
            {
                var instruction = ops[index];
                if (instruction.OpCode == System.Reflection.Emit.OpCodes.Stfld && instruction.Member is { } stored && nested.Contains(stored.DeclaringType) && !stepsAt.Contains(instruction.Offset))
                    return new GapOf(ReaderCapability.OwnData, $"gap: changes its own data ({stored.Name}) where the reader reads no store");
                // A field set to its default through its address (ldflda, then initobj: a decimal's = default).
                if (instruction.OpCode == System.Reflection.Emit.OpCodes.Ldflda && index + 1 < ops.Count && ops[index + 1].OpCode == System.Reflection.Emit.OpCodes.Initobj
                    && instruction.Member is { } cleared && !cleared.DeclaringType.StartsWith('<') && !cleared.Name.StartsWith('<') && !stepsAt.Contains(instruction.Offset))
                    return new GapOf(nested.Contains(cleared.DeclaringType) ? ReaderCapability.OwnData : SetOn(cleared.DeclaringType, call: false), $"gap: clears {cleared.DeclaringType}.{cleared.Name} where the reader reads no store");
                if (instruction.IsCall && instruction.Member is { Kind: CodeMemberKind.Method, HasThis: true } call && usesData && call.Namespace.StartsWith("System.Collections", StringComparison.Ordinal)
                    && !CollectionQueries.Contains(call.Name) && !stepsAt.Contains(instruction.Offset)
                    // Going over a collection changes nothing: an enumerator's own members, told by what its type is (decision #632: a foreach's
                    // enumerator, Calamity's made cards' List one, Dampen's Dictionary one; a sequence's through its interfaces, Chains of Binding's
                    // cards' IEnumerator<T>.Current and IEnumerator.MoveNext; any other collection's, a LINQ iterator, a custom one).
                    && !call.OfEnumerator
                    && !(call.Name == "Remove" && (call.ParameterCount == 2 || call.ParameterCount == 1 && call.DeclaringType.StartsWith("List", StringComparison.Ordinal))
                         && index + 1 < ops.Count && ops[index + 1].OpCode != System.Reflection.Emit.OpCodes.Pop)
                    // A set of numbers' Add whose result is tested: read where it's tested (HookKeptAdd, decision #763), or a gap there.
                    && !(call.Name == "Add" && ProgramReader.IsNumberSetCall(call) && index + 1 < ops.Count && ops[index + 1].OpCode != System.Reflection.Emit.OpCodes.Pop))
                    return new GapOf(ReaderCapability.OwnData, $"gap: changes a collection ({call.FullName}) where the reader reads no step");
                if (instruction.IsCall && !stepsAt.Contains(instruction.Offset) && !(instruction.Member is { } acted && actionsAt.Contains((instruction.Offset, acted.FullName)))
                    && ChangesAGameObject(instruction.Member) && !FollowedOwnersMonsterCall(instruction, program)) return new GapOf(SetOn(instruction.Member!.DeclaringType, call: true), $"gap: changes a game object outside a command ({instruction.Member!.FullName})");
                // A property set on one of the game's objects the reader reads no store for (Panache's DynamicVars["CardsLeft"].BaseValue--).
                // A text set (a StringVar's StringValue: words its tooltip shows) is what's shown, never a number anything reads.
                if (instruction.IsCall && instruction.Member is { Kind: CodeMemberKind.Method, HasThis: true } setter && setter.Name.StartsWith("set_", StringComparison.Ordinal)
                    && setter.Namespace.StartsWith("MegaCrit", StringComparison.Ordinal) && !setter.Namespace.Contains(".Nodes", StringComparison.Ordinal) && !stepsAt.Contains(instruction.Offset)
                    && setter.ParameterTypes is not ["String"] && !ShownOnly.Contains(setter.DeclaringType + "." + setter.Name)
                    // The set-up of a move the code makes and sets (its initializer's MustPerformOnceBeforeTransitioning and FollowUpStateId: Illusion's
                    // revive move), read into that SetMoveImmediate's step (MadeMoveOf).
                    && !(setter.DeclaringType == "MoveState" && SetsAMadeMove(program)))
                    return new GapOf(SetOn(setter.DeclaringType, call: false), $"gap: sets {setter.DeclaringType}.{setter.Name[4..]} where the reader reads no store");
                // A field stored on one of the game's objects (not the hook's own locals) the reader reads no store for.
                if (instruction.OpCode == System.Reflection.Emit.OpCodes.Stfld && instruction.Member is { } storedField && !storedField.DeclaringType.StartsWith('<') && !storedField.Name.StartsWith('<')
                    && !stepsAt.Contains(instruction.Offset))
                    return new GapOf(SetOn(storedField.DeclaringType, call: false), $"gap: stores {storedField.DeclaringType}.{storedField.Name} where the reader reads no store");
                // One of its own fields: a plain one (a flag, a count) is its state, read and stored as its properties are; any other (a list, a
                // card kept) is changed by calls on it the reader doesn't read.
                // A set of numbers is read as its calls are (a step, or a tested Add: decision #763).
                if (instruction.Member is { Kind: CodeMemberKind.Field } field && field.DeclaringType == _type.Name && !field.Name.StartsWith('<') && !IsPlainField(field) && !IsNumberSetField(field))
                    return new GapOf(ReaderCapability.OwnData, $"gap: uses its own field ({field.Name}) directly: what a call on it changes isn't read");
            }
            return null;
        }

        /// <summary>
        /// A call to a method of its owner's monster's class that the program reads where it's called (decision #275: Adaptable's
        /// TestSubject.TriggerDeadState): every change that method makes to a game object outside a command is a step of the program there (a model
        /// action: its SetMoveImmediate), as a power's own one is (actionsAt); its stores are read there as the reader reads a called method's
        /// (its monster's state, or another object's: decision #429). One with any other change stays the gap it is.
        /// </summary>
        private bool FollowedOwnersMonsterCall(CodeOp call, ModelProgram program)
        {
            if (call.Member is not { Kind: CodeMemberKind.Method } member || member.Namespace != "MegaCrit.Sts2.Core.Models.Monsters") return false;
            var here = program.All().Where(step => step.Offset == call.Offset).ToList();
            if (here.Count == 0) return false;
            var method = _type.Assembly.GetType(member.Namespace + "." + member.DeclaringType)?.GetMethods(Declared)
                .FirstOrDefault(candidate => candidate.Name == member.Name && candidate.GetParameters().Length == member.ParameterCount && !candidate.IsAbstract);
            if (method == null) return false;
            List<CodeOp> ops;
            try { ops = _read(ProgramReader.BodyOf(method)); }
            catch { return false; }
            var commands = here.OfType<CommandStep>().Select(step => step.Command.FullName).ToHashSet(StringComparer.Ordinal);
            return ops.All(instruction => !instruction.IsCall || instruction.Member is not { } inner || inner.DeclaringType == member.DeclaringType && inner.Name.StartsWith('<')
                || !ChangesAGameObject(inner) || commands.Contains(inner.FullName));
        }

        /// <summary>
        /// A BeforeFlush whose code only changes card costs (CardEnergyCost's methods: Slumbering Essence's AddUntilPlayed(-1) on its card in hand):
        /// CombatManager.EndPlayerTurnPhaseOneInternal runs Hook.BeforeFlush last, after the auto-plays (the only simulated pick that reads a cost,
        /// Simpleton's) and the turn's end steps; the cards then leave the hand. No command, store or other change; read whole to tell.
        /// </summary>
        internal bool ChangesCostsAtFlushOnly(MethodInfo hook)
        {
            if (hook.Name != "BeforeFlush") return false;
            ModelProgram program;
            List<CodeOp> ops;
            try { program = ProgramReader.Read(_type, _read, hook.Name); ops = _read(ProgramReader.BodyOf(hook)); }
            catch (InvalidOperationException) { return false; }
            // A card cost's own method is a card action step since enchantments read card actions (decision #725: Slither's SetThisCombat): SlumberingEssence's
            // AddUntilPlayed(-1), held to the cost's methods below.
            if (program.Unknowns.Any() || program.All().Any(step => step is not (LoopStep or FlashCall or CardActionStep { Action.DeclaringType: "CardEnergyCost" }))) return false;
            var costs = 0;
            foreach (var instruction in ops)
            {
                if (instruction.OpCode == System.Reflection.Emit.OpCodes.Stfld && instruction.Member is { } stored && !stored.DeclaringType.StartsWith('<') && !stored.Name.StartsWith('<')) return false;
                if (!instruction.IsCall || instruction.Member is not { Kind: CodeMemberKind.Method } call) continue;
                if (call.HasThis && call.Name.StartsWith("set_", StringComparison.Ordinal) && call.Namespace.StartsWith("MegaCrit", StringComparison.Ordinal)) return false;
                if (!ChangesAGameObject(call)) continue;
                if (call.DeclaringType != "CardEnergyCost") return false;
                costs++;
            }
            return costs > 0;
        }

        /// <summary>
        /// A player's turn-start hook whose every step waits on a player's turn number being one at most (Imbued's AfterAutoPrePlayPhaseEntered:
        /// <c>player.PlayerCombatState.TurnNumber &lt;= 1</c>): it acts only as the fight's first turn starts, before any board a simulation starts from,
        /// and a projection's next turn is the second at the earliest (decision #726). Read whole to tell; what its steps do isn't read. A relic's
        /// side turn-start hook too, where OnlyAsThePlayersTurnStarts asks: its every step waits on its owner taking part (Runic Capacitor's, decision #938).
        /// </summary>
        internal bool ActsOnTheFirstTurnOnly(MethodInfo hook)
        {
            if (!PlayersTurnStartHooks.Contains(hook.Name) && !SideTurnStartHooks.Contains(hook.Name)) return false;
            ModelProgram program;
            try { program = ProgramReader.Read(_type, _read, hook.Name); }
            catch (InvalidOperationException) { return false; }
            if (program.Unknowns.Any() || program.Steps.Count == 0) return false;
            return program.Steps.All(step => step.Condition is { IsNever: false } condition
                && condition.Terms.All(term => term.Any(literal => Unstored(literal.Test) is CompareValue { Left: var left, Right: ConstantValue bound } compare
                    && Unstored(left) is QueryValue { Name: "TurnNumber", Of: { } turnOf } && Unstored(turnOf) is QueryValue { Name: "PlayerCombatState" }
                    && !LaterTurns(bound.Value).Any(turn => Compared(compare.Operator, turn, bound.Value) == literal.Holds))));
        }

        /// <summary>Turn numbers past the first, up to past <paramref name="bound"/>: enough to tell whether a test against it holds on a later turn.</summary>
        private static IEnumerable<long> LaterTurns(long bound)
        {
            for (var turn = 2L; turn <= Math.Clamp(bound + 1, 3, 100); turn++) yield return turn;
        }

        private static bool Compared(Comparison comparison, long left, long right) => comparison switch
        {
            Comparison.Equal => left == right,
            Comparison.NotEqual => left != right,
            Comparison.Less => left < right,
            Comparison.LessOrEqual => left <= right,
            Comparison.Greater => left > right,
            _ => left >= right,
        };

        /// <summary>
        /// What a card's hook the engine doesn't run changes, from its instructions alone (decision #515), its own class's methods it calls followed: only card
        /// costs (UnknownScope.Costs: every call that changes a game object is CardEnergyCost's, and it stores nothing: Midnight's AddThisCombat(-1) as a card is
        /// exhausted); only its own card's values (UnknownScope.AutoPlays: a DynamicVar's value set, a store to its own fields, and no other change: Kingly Punch's
        /// Damage as it's drawn); else anything (All, and for a body that commands anything).
        /// </summary>
        internal UnknownScope ChangesOnly(MethodInfo hook)
        {
            var costs = 0;
            var values = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            bool Walk(MethodBase method, int depth)
            {
                if (depth > 3 || !seen.Add(method.Name)) return true;
                List<CodeOp> ops;
                try { ops = _read(ProgramReader.BodyOf(method)); }
                catch (InvalidOperationException) { return false; }
                foreach (var instruction in ops)
                {
                    if (instruction.OpCode == System.Reflection.Emit.OpCodes.Stfld && instruction.Member is { } stored && !stored.DeclaringType.StartsWith('<') && !stored.Name.StartsWith('<'))
                    {
                        if (stored.DeclaringType != _type.Name) return false;
                        values++;
                        continue;
                    }
                    if (!instruction.IsCall || instruction.Member is not { Kind: CodeMemberKind.Method } call) continue;
                    if (call.Namespace.StartsWith("MegaCrit.Sts2.Core.Commands", StringComparison.Ordinal) && ProgramReader.IsCommand(call)) return false;
                    if (call.HasThis && call.Name.StartsWith("set_", StringComparison.Ordinal) && call.Namespace.StartsWith("MegaCrit", StringComparison.Ordinal))
                    {
                        if (call.DeclaringType == _type.Name || call.DeclaringType.EndsWith("Var", StringComparison.Ordinal)) { values++; continue; }
                        return false;
                    }
                    // Its own class's method (Midnight's ReduceCostBy): what it changes is the hook's.
                    if (call.HasThis && call.DeclaringType == _type.Name && !call.Name.StartsWith("get_", StringComparison.Ordinal)
                        && _type.GetMethods(Declared).FirstOrDefault(candidate => candidate.Name == call.Name) is { } own)
                    {
                        if (!Walk(own, depth + 1)) return false;
                        continue;
                    }
                    if (!ChangesAGameObject(call)) continue;
                    if (call.DeclaringType != "CardEnergyCost") return false;
                    costs++;
                }
                return true;
            }
            if (!Walk(hook, depth: 0)) return UnknownScope.All;
            return costs > 0 && values == 0 ? UnknownScope.Costs : values > 0 && costs == 0 ? UnknownScope.AutoPlays : UnknownScope.All;
        }

        /// <summary>
        /// Where a card's hook the engine doesn't run acts (decision #524): its body read with its changes to itself as steps too
        /// (ProgramReader.ReadWithOwnChanges: Pinpoint's base.EnergyCost.AddThisTurn(-1) through its ReduceCostBy, on its owner's Skill played), each step's
        /// condition translated as a hook's are. Null where it acts wherever the hook runs, or where that can't be told: a step with no condition, a step
        /// the reader can't follow, no step at all (what it changes is then out of its code's sight), a test the translation doesn't read.
        /// </summary>
        internal IReadOnlyList<HookValue>? WhereItActs(MethodInfo hook)
        {
            _hook = hook.Name;
            try
            {
                var program = ProgramReader.ReadWithOwnChanges(_type, hook, _read);
                if (program.Steps.Count == 0 || program.Unknowns.Any()) return null;
                _stores = program.All().OfType<StoreStep>().ToList();
                _body = program;
                var whens = new List<HookValue>();
                foreach (var step in program.Steps)
                {
                    if (Condition(step.Condition) is not { } when) return null;
                    if (when is HookConstant { Value: 0m }) continue;
                    if (!whens.Contains(when)) whens.Add(when);
                }
                return whens;
            }
            catch (Exception exception) when (exception is Gap or InvalidOperationException or NotSupportedException)
            {
                return null;
            }
        }

        /// <summary>
        /// A ModifyShuffleOrder whose code only moves its own card to the front of the shuffled cards: Remove(base.Card), then Insert(0, base.Card),
        /// on the list it's given, when the shuffle isn't the fight's first (!isInitialShuffle: a simulation's never is) and the card is among them
        /// (cards.Contains(base.Card): the engine moves it only when it's shuffled). Read whole to tell.
        /// </summary>
        internal bool PutsItsCardOnTop(MethodInfo hook)
        {
            ModelProgram program;
            try { program = ProgramReader.Read(_type, _read, hook.Name); }
            catch (InvalidOperationException) { return false; }
            if (program.Unknowns.Any() || OwnData(hook, program) != null) return false;
            var steps = program.All().ToList();
            if (steps is not [ParameterListStep { Operation: "Remove", Values: [var removed] } remove, ParameterListStep { Operation: "Insert", Values: [ConstantValue { Value: 0 }, var inserted] } insert]
                || remove.Parameter != insert.Parameter || !IsModelCard(removed) || !IsModelCard(inserted)) return false;
            // Each way to them: the shuffle not the first, the card among the shuffled.
            bool Expected(ConditionLiteral literal) => literal.Test switch
            {
                ParameterValue { Name: "isInitialShuffle" } or NamedValue { Name: "isInitialShuffle" } => !literal.Holds,
                QueryValue { Name: "Contains", Of: ParameterValue { Name: var list }, Arguments: [var card] } => literal.Holds && list == remove.Parameter && IsModelCard(card),
                _ => false,
            };
            return new[] { remove, insert }.All(step => step.Condition is not { } condition || condition.Terms.All(term => term.All(Expected)));
        }

        /// <summary>
        /// Every step of the hook's code runs only for its own card (AfterCardEnteredCombat's card == base.Card: Hexed's
        /// if (card != base.Card) return), and it changes nothing but by commands (no store, no change to its data). Read whole to tell.
        /// </summary>
        internal bool ActsOnItsOwnCardOnly(MethodInfo hook)
        {
            ModelProgram program;
            try { program = ProgramReader.Read(_type, _read, hook.Name); }
            catch (InvalidOperationException) { return false; }
            if (program.Unknowns.Any() || OwnData(hook, program) != null) return false;
            static bool OwnCard(ConditionLiteral literal) => literal.Test is CompareValue { Operator: Comparison.Equal or Comparison.NotEqual } compare
                && (compare.Operator == Comparison.Equal) == literal.Holds
                && (compare.Left is ParameterValue { Name: "card" } && IsModelCard(compare.Right) || compare.Right is ParameterValue { Name: "card" } && IsModelCard(compare.Left));
            var steps = program.All().ToList();
            return steps.Count > 0 && steps.All(step => step is not (StoreStep or DataStep) && step.Condition is { } condition && condition.Terms.All(term => term.Any(OwnCard)));
        }

        /// <summary>The keywords its code put on each copy of the card played (by the copy's value), for the card made of it (MakeCopyStep).</summary>
        private readonly Dictionary<string, List<string>> _copyKeywords = new(StringComparer.Ordinal);

        /// <summary>A copy of the card played (cardPlay.Card.CreateClone(), kept in a local or not).</summary>
        private bool IsCopyOfPlayCard(ProgramValue value) => Unstored(value) is QueryValue { Name: "CreateClone", Of: { } cloned } && IsPlayCard(cloned);

        /// <summary>
        /// A card its code keeps in a field of its own (MusicBox's CardBeingPlayed, Pen Nib's AttackToDouble, Vambrace's TriggeringCard) or of its data
        /// (Juggling's GetInternalData&lt;Data&gt;().cardToClone): the field's name, whose state is the identity of the card play the card was kept from
        /// (decision #272: SimCardPlay.Serial, 0 for none), as a card play kept is (decision #269); else null.
        /// </summary>
        private string? KeptCard(ProgramValue value) => Unstored(value) switch
        {
            QueryValue { Of: NamedValue { Name: "this" }, Name: var member } when KeepsACard(member) => member,
            NamedValue { Name: var named } when KeepsACard(named) => named,
            QueryValue { Name: var dataField, Of: { } dataOf, Arguments.Count: 0 } when ProgramReader.IsOwnData(dataOf) && KeepsACard(ProgramReader.OwnDataPrefix + dataField) => ProgramReader.OwnDataPrefix + dataField,
            _ => null,
        };

        /// <summary>
        /// The card a card kept is held against or kept from, in a hook given its card play: the card played (a play hook's cardPlay.Card) or the card a
        /// damage or block comes from (a Modify hook's or AfterModifyingBlockAmount's cardSource, its cardPlay's card): that card play's identity
        /// (HookFact.PlaySerial). A damage's or block's card outside a card play has none (0).
        /// </summary>
        private bool IsCardOfThePlay(ProgramValue value) => PlayOfTheCard(value) != null;

        /// <summary>
        /// The fact that is the identity of the card play the card comes from (IsCardOfThePlay): the hook's card play (HookFact.PlaySerial) where it's given
        /// one, or, in a damage hook given the hit's card and no card play (AfterDamageReceived's cardSource: Curl Up's), the card play under way when
        /// that card is the one played (HookFact.HitCardPlaySerial, decision #274); null for any other card.
        /// </summary>
        private HookFact? PlayOfTheCard(ProgramValue value) =>
            IsPlayCard(Unstored(value)) && GivenAPlay.Contains(_hook!) || IsSourceCard(Unstored(value)) && GivenACardSource.Contains(_hook!) ? HookFact.PlaySerial
            : IsSourceCard(Unstored(value)) && GivenAHitsCard.Contains(_hook!) ? HookFact.HitCardPlaySerial
            : IsPowersCard(value) ? HookFact.PowerCardSource : null;

        /// <summary>
        /// The hooks given a power application's card (decision #494: PowerCmd's cardSource, which Hook.BeforePowerAmountChanged and Hook.ModifyPowerAmountGiven's
        /// passes are told): the card play its card is (HookFact.PowerCardSource), none for a hook's application.
        /// </summary>
        private static readonly HashSet<string> GivenAPowersCard = new(StringComparer.Ordinal)
        {
            nameof(HookName.BeforePowerAmountChanged), nameof(HookName.ModifyPowerAmountGivenAdditive), nameof(HookName.ModifyPowerAmountGivenMultiplicative),
        };

        /// <summary>The card a power application names as its cardSource, in a hook given it (GivenAPowersCard).</summary>
        private bool IsPowersCard(ProgramValue value) => IsSourceCard(Unstored(value)) && GivenAPowersCard.Contains(_hook!);

        /// <summary>The hooks given a damage's or block's card and its card play (cardSource, cardPlay).</summary>
        private static readonly HashSet<string> GivenACardSource = new(StringComparer.Ordinal)
        {
            "ModifyBlockAdditive", "ModifyBlockMultiplicative", "AfterModifyingBlockAmount", "ModifyDamageAdditive", "ModifyDamageMultiplicative", "ModifyDamageMultiplicativeLate",
        };

        /// <summary>The hooks given a hit's card and no card play (CreatureCmd.Damage's AfterDamageGiven and AfterDamageReceived: cardSource).</summary>
        private static readonly HashSet<string> GivenAHitsCard = new(StringComparer.Ordinal) { "AfterDamageGiven", "AfterDamageReceived" };

        /// <summary>
        /// A card play its code keeps (Stretch's data's cardPlay, Pael's Legion's AffectedCardPlay): the field's name ("Data.cardPlay", "AffectedCardPlay"),
        /// whose state is the play's identity (HookFact.PlaySerial, 0 for none) and, beside it, its player ("….Player"); else null.
        /// </summary>
        private string? KeptPlay(ProgramValue value) => Unstored(value) switch
        {
            QueryValue { Of: NamedValue { Name: "this" }, Name: var member, Arguments.Count: 0 } when KeepsAPlay(member) => member,
            QueryValue { Name: var dataField, Of: { } dataOf, Arguments.Count: 0 } when ProgramReader.IsOwnData(dataOf) && KeepsAPlay(ProgramReader.OwnDataPrefix + dataField) => ProgramReader.OwnDataPrefix + dataField,
            _ => null,
        };

        /// <summary>Which card a card fact names: "" the card played, "Source" the card a damage or block comes from (cardSource); null for any other.</summary>
        private string? CardNamed(ProgramValue value) => IsPlayCard(Unstored(value)) ? "" : IsSourceCard(Unstored(value)) ? "Source" : null;

        /// <summary>A card fact's Of for the card <see cref="CardNamed"/> names: null for the card played.</summary>
        private static string? CardOf(string named) => named.Length == 0 ? null : named;

        /// <summary>
        /// The true-or-false a static method of its own class returns (Stretch's GainsBlock(card): card.GainsBlock || card.Enchantment?.GainsBlock ?? false),
        /// read from its body, its parameters the call's arguments; null for a method that isn't one (or calls itself).
        /// </summary>
        private ProgramValue? OwnStaticTest(string method, IReadOnlyList<ProgramValue> arguments, bool isStatic = true, string returns = "Boolean")
        {
            // Or one of its own (this.ShouldDoomTrigger(participants): Doom's), read the same way, its this its own.
            var found = _type.GetMethods(Declared | BindingFlags.Static).FirstOrDefault(candidate => candidate.IsStatic == isStatic && candidate.Name == method && candidate.ReturnType.Name == returns
                && candidate.GetParameters().Length == arguments.Count && !candidate.IsVirtual);
            if (found == null || !_inlining.Add("static:" + method)) return null;
            try
            {
                var parameters = ProgramReader.ParameterNames(found).Select((name, index) => (name, arguments[index])).ToDictionary(pair => pair.Item1, pair => pair.Item2, StringComparer.Ordinal);
                return ProgramReader.ReadReturnedWays(_type, found, _read).Map(part => part switch
                {
                    ParameterValue { Name: var name } when parameters.TryGetValue(name, out var argument) => argument,
                    NamedValue { Name: var name } when parameters.TryGetValue(name, out var argument) => argument,
                    _ => null,
                });
            }
            finally { _inlining.Remove("static:" + method); }
        }

        /// <summary>The player of a card play its code keeps (internalData.cardPlay.Player): that field's player ("Data.cardPlay.Player"), else null.</summary>
        private string? KeptPlayPlayer(ProgramValue value) =>
            Unstored(value) is QueryValue { Name: "Player", Of: { } playOf } && KeptPlay(playOf) is { } field ? field + ".Player" : null;

        /// <summary>A field or property of its own class, or a field of its own data ("Data.cardPlay"), that holds a card play.</summary>
        private bool KeepsAPlay(string member) => member.StartsWith(ProgramReader.OwnDataPrefix, StringComparison.Ordinal)
            ? Procs.CardCode.NestedTypes(_type).Any(nested => nested.GetField(member[ProgramReader.OwnDataPrefix.Length..], Declared)?.FieldType.Name == "CardPlay")
            : (_type.GetProperty(member, Declared)?.PropertyType ?? _type.GetField(member, Declared)?.FieldType) is { Name: "CardPlay" };

        /// <summary>
        /// The property of its owner's monster a move state's id is read from (((TerrorEel)base.Owner.Monster).TerrorState.StateId: "TerrorState"), the
        /// monster cast or tested (base.Owner.Monster is CeremonialBeast ceremonialBeast: Plow's BeastCryState, decision #930); null for anything else.
        /// </summary>
        private static string? MonsterStateId(ProgramValue value) =>
            Unstored(value) is QueryValue { Name: "StateId" or "Id", Of: { } state } && Unstored(state) is QueryValue { IsProperty: true, Name: var property, Of: { } monster }
            && IsOwnersMonster(monster) ? property : null;

        private static bool IsOwnersMonster(ProgramValue value) => Unstored(value) switch
        {
            QueryValue { Name: "Monster", Of: { } owner } => IsOwner(owner),
            QueryValue { Name: "is", Of: { } tested } => IsOwnersMonster(tested),
            _ => false,
        };

        /// <summary>What follows the last move its owner's monster rolled (base.Owner.Monster.MoveStateMachine.StateLog.Last().GetNextState(...): Flutter's).</summary>
        private static bool FollowsItsLastMove(ProgramValue value) =>
            Unstored(value) is QueryValue { Name: "GetNextState", Of: { } last } && Unstored(last) is QueryValue { Name: "Last", Arguments: [var log] }
            && Unstored(log) is QueryValue { Name: "StateLog", Of: QueryValue { Name: "MoveStateMachine", Of: { } monster } } && IsOwnersMonster(monster);

        /// <summary>The card play the hook is given (its cardPlay: a play hook's, a Modify or AfterModifying hook's block's or damage's).</summary>

        private static bool IsHookPlay(ProgramValue value) => Unstored(value) is ParameterValue { Name: "cardPlay" } or NamedValue { Name: "cardPlay" };

        /// <summary>A Try hook's one out parameter, by the name its body reads it by (decision #863: the game's hook's, whatever an override names it); null for none.</summary>
        private static string? OutName(MethodInfo hook)
        {
            var outs = hook.GetParameters().Select((parameter, index) => (parameter, index)).Where(pair => pair.parameter.IsOut).ToList();
            return outs.Count == 1 ? ProgramReader.ParameterNames(hook)[outs[0].index] : null;
        }

        /// <summary>The hooks given a card play of their own beside the play hooks (a block's or damage's: cardPlay).</summary>
        private static readonly HashSet<string> GivenAPlay = new(StringComparer.Ordinal) { "ModifyBlockAdditive", "ModifyBlockMultiplicative", "AfterModifyingBlockAmount", "BeforeCardPlayed", "AfterCardPlayed", "AfterCardPlayedLate" };

        /// <summary>
        /// A field or property of its own class (not a base class's: an enchantment's base.Card is its card), or a field of its own data ("Data.cardToClone"),
        /// that holds a card.
        /// </summary>
        private bool KeepsACard(string member) => member.StartsWith(ProgramReader.OwnDataPrefix, StringComparison.Ordinal)
            ? Procs.CardCode.NestedTypes(_type).Any(nested => nested.GetField(member[ProgramReader.OwnDataPrefix.Length..], Declared)?.FieldType.Name == "CardModel")
            : (_type.GetProperty(member, Declared)?.PropertyType ?? _type.GetField(member, Declared)?.FieldType) is { Name: "CardModel" };

        /// <summary>
        /// A list of powers one of its own properties holds (decision #494: Unsettling Lamp's DoubledPowers, a List&lt;PowerModel&gt;), named in a change to it
        /// with ProgramReader.OwnPropertyPrefix: the property's name; null for any other collection.
        /// </summary>
        private string? KeptPowerList(string collection) =>
            collection.StartsWith(ProgramReader.OwnPropertyPrefix, StringComparison.Ordinal) && collection[ProgramReader.OwnPropertyPrefix.Length..] is var property
            && _type.GetProperty(property, Declared)?.PropertyType is { IsGenericType: true } listType && listType.GetGenericArguments() is [{ Name: "PowerModel" }]
            // By name: the game's types may be read from another branch's assembly (a load context of their own).
            && listType.GetInterfaces().Any(face => face.Name == "IList`1")
                ? property : null;

        /// <summary>
        /// A lambda over a power that tests the class it applies inside against the power told's (p =&gt; p.InternallyAppliedPower.GetType() == power.GetType(),
        /// either way round: ITemporaryPower's).
        /// </summary>
        private static bool TestsTheClassAppliedInside(LambdaValue lambda)
        {
            static bool IsInnerClass(ProgramValue value) =>
                value is QueryValue { Name: "GetType", Of: QueryValue { Name: "InternallyAppliedPower", Of: NamedValue { Name: LambdaValue.ItemName } } };
            static bool IsToldClass(ProgramValue value) => value is QueryValue { Name: "GetType", Of: { } receiver } && IsPowerTold(receiver);
            return lambda.Returned(LambdaValue.Item) switch
            {
                QueryValue { Name: "op_Equality", Arguments: [var left, var right] } => IsInnerClass(left) && IsToldClass(right) || IsInnerClass(right) && IsToldClass(left),
                CompareValue { Operator: Comparison.Equal, Left: var left, Right: var right } => IsInnerClass(left) && IsToldClass(right) || IsInnerClass(right) && IsToldClass(left),
                _ => false,
            };
        }

        /// <summary>
        /// A list of powers kept (KeepPowerStep) holds one of the game's classes of the interface named that applies the power told's class inside (decision #494:
        /// Unsettling Lamp's HasDoubledTemporaryPowerSource over ITemporaryPower): for each such class, its InternallyAppliedPower read from its code
        /// (ModelDb.Power&lt;StrengthPower&gt;()), the list holding it and the power told being that class; any other way of naming it is a gap.
        /// </summary>
        private HookValue KeptClassAppliesInside(string list, string face)
        {
            var interfaceType = GameClasses.Named(_type.Assembly, face).FirstOrDefault(type => type.IsInterface)
                ?? throw new Gap(ReaderCapability.OwnData, $"gap: a list of its own's powers of {face}");
            HookValue? any = null;
            foreach (var powerType in GameClasses.On(_type.Assembly).Where(type => !type.IsAbstract && !type.IsInterface && interfaceType.IsAssignableFrom(type)).OrderBy(type => type.Name, StringComparer.Ordinal))
            {
                var getter = powerType.GetProperty(nameof(MegaCrit.Sts2.Core.Models.ITemporaryPower.InternallyAppliedPower), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetMethod
                    ?? throw new Gap(ReaderCapability.OwnData, $"gap: {powerType.Name} names no power it applies inside");
                var inner = ProgramReader.ReadReturnedValue(powerType, getter, _read) is QueryValue { Type: "ModelDb", Name: "Power", GenericArguments: [var innerClass] } ? innerClass
                    : throw new Gap(ReaderCapability.OwnData, $"gap: the power {powerType.Name} applies inside");
                HookValue holds = new HookMath(HookOperation.And, new HookMath(HookOperation.NotEqual, new HookField(KeepPowerStep.KeyOf(list, powerType.Name)), new HookConstant(0m)), PowerIs(inner));
                any = any == null ? holds : new HookMath(HookOperation.Or, any, holds);
            }
            return any ?? new HookConstant(0m);
        }

        /// <summary>The hooks given an attack (Hook.BeforeAttack, AfterAttack: its AttackCommand): its attacker, props and card are the hook's.</summary>
        private static readonly HashSet<string> AttackHooks = new(StringComparer.Ordinal) { "BeforeAttack", "AfterAttack" };

        /// <summary>The attack a BeforeAttack or AfterAttack is given (its command).</summary>
        private bool IsAttack(ProgramValue value) => AttackHooks.Contains(_hook) && Unstored(value) is ParameterValue { Name: "command" } or NamedValue { Name: "command" };

        /// <summary>The attack's attacker (command.Attacker in an attack hook).</summary>
        private bool IsAttacker(ProgramValue value) => Unstored(value) is QueryValue { Name: "Attacker", Of: { } attackOf } && IsAttack(attackOf);

        /// <summary>
        /// An attack its own data keeps (a field of its data holding an AttackCommand: Vigor's commandToModify): its field's name ("Data.commandToModify"),
        /// else null. The simulator keeps the attack's id there, and beside it what the code asks of it later: its card ("…ModelSource", the card's
        /// HandId) and its attacker ("…Attacker", the creature's id).
        /// </summary>
        private static string? KeptAttack(ProgramValue value) =>
            Unstored(value) is QueryValue { Name: var field, Of: { } dataOf, Arguments.Count: 0, ValueType: "AttackCommand" } && ProgramReader.IsOwnData(dataOf) ? ProgramReader.OwnDataPrefix + field : null;

        /// <summary>
        /// The class of the pet the simulator keeps for a player (Who.YourOsty): what Player.Osty gets (PlayerCombatState.GetPet&lt;T&gt;()), read from
        /// its code; null when it can't be read.
        /// </summary>
        private string? OstyClass()
        {
            var getter = _game.GetType(typeof(MegaCrit.Sts2.Core.Entities.Players.Player).FullName!)?.GetProperty(nameof(MegaCrit.Sts2.Core.Entities.Players.Player.Osty), BindingFlags.Instance | BindingFlags.Public)?.GetMethod;
            if (getter == null) return null;
            try { return _read(getter).FirstOrDefault(instruction => instruction.IsCall && instruction.Member is { Name: "GetPet", GenericArguments.Count: 1 })?.Member!.GenericArguments[0]; }
            catch (InvalidOperationException) { return null; }
        }

        /// <summary>
        /// What a property of its own keeps when its code sets it to <paramref name="given"/> (decision #272): its setter's store to its backing field, read
        /// from the setter's code, `value` the value given (Pen Nib's AttacksPlayed: `_attacksPlayed = value % 10`); the value given for a plain setter
        /// or a member that isn't such a property. A setter that keeps it on a condition, or stores more than one of its own fields from it, is a gap.
        /// </summary>
        private ProgramValue SetterStores(string property, ProgramValue given)
        {
            if (_type.GetProperty(property, Declared) is not { SetMethod: { } setter }) return given;
            ModelProgram program;
            try { program = ProgramReader.Read(_type, _read, setter.Name); }
            catch (InvalidOperationException) { return given; }
            static bool IsGiven(ProgramValue part) => part is ParameterValue { Name: "value" } or NamedValue { Name: "value" };
            // Its relic's Status set from it too (Venerable Tea Set's glow: base.Status = (_gainEnergyInNextCombat ? Active : Normal)) is only what the game shows.
            var kept = program.All().OfType<StoreStep>().Where(store => store.Field != StatusField && store.Value.Parts().Any(IsGiven)).ToList();
            // One of its own values set to the value given beside its backing field set to it too (decision #751: Wuppy's CurrentHp, _currentHp = value and
            // DynamicVars["CurrentHp"].BaseValue = value): the same number in two places, the value's store made as its own step (SetterMirrors).
            if (SetterMirrors(kept, out var mirrored)) kept = mirrored;
            if (kept.Count == 0) return given;
            // Kept only when it changes (if (_skillsPlayed != value) _skillsPlayed = value: Tuning Fork's, Centennial Puzzle's): the value given either way.
            static bool OnlyWhenItChanges(ProgramCondition? condition) => condition?.Terms.All(term => term.All(literal =>
                literal.Test is CompareValue { Operator: Comparison.Equal or Comparison.NotEqual } compare && (IsGiven(compare.Left) || IsGiven(compare.Right)))) == true;
            if (kept.Count == 1 && IsGiven(kept[0].Value) && OnlyWhenItChanges(kept[0].Condition)) return given;
            if (kept.Count > 1 || kept[0].Condition != null) throw new Gap(ReaderCapability.OwnData, $"gap: {property}'s setter keeps what it's given on a condition or in several fields");
            return IsGiven(kept[0].Value) ? given : kept[0].Value.Map(part => IsGiven(part) ? given : null);
        }

        /// <summary>
        /// A setter's stores of the value given (<paramref name="kept"/>) where each to one of its own values (DynamicVars) is of the value given as it is,
        /// unconditioned, beside exactly one other store, of the value given as it is and unconditioned (its backing field): that other store alone
        /// (<paramref name="field"/>), the values kept the same as it (decision #751: Wuppy's CurrentHp). False for any other shape.
        /// </summary>
        private static bool SetterMirrors(List<StoreStep> kept, out List<StoreStep> field)
        {
            static bool IsGiven(ProgramValue part) => part is ParameterValue { Name: "value" } or NamedValue { Name: "value" };
            static bool Plain(StoreStep store) => store.Condition == null && IsGiven(store.Value);
            static bool IsOwnVar(StoreStep store) => store.Field.StartsWith(ProgramReader.OwnVarPrefix, StringComparison.Ordinal);
            field = kept.Where(store => !IsOwnVar(store)).ToList();
            return field is [var backing] && Plain(backing) && kept.Count > 1 && kept.Where(IsOwnVar).All(Plain);
        }

        /// <summary>
        /// The keys of its own values a property's setter sets to the value given beside its backing field (SetterMirrors, decision #751: Wuppy's
        /// CurrentHp, its DynamicVars["CurrentHp"]): each a store of its own made with the property's, so code reading the value reads what the property
        /// holds. Empty for any other property.
        /// </summary>
        private IReadOnlyList<string> MirroredVars(string property)
        {
            if (_type.GetProperty(property, Declared) is not { SetMethod: { } setter }) return Array.Empty<string>();
            try
            {
                var kept = ProgramReader.Read(_type, _read, setter.Name).All().OfType<StoreStep>()
                    .Where(store => store.Field != StatusField && store.Value.Parts().Any(part => part is ParameterValue { Name: "value" } or NamedValue { Name: "value" })).ToList();
                return SetterMirrors(kept, out _)
                    ? kept.Where(store => store.Field.StartsWith(ProgramReader.OwnVarPrefix, StringComparison.Ordinal)).Select(store => VarFieldPrefix + OwnVarKey(store.Field[ProgramReader.OwnVarPrefix.Length..])).ToList()
                    : Array.Empty<string>();
            }
            catch (InvalidOperationException) { return Array.Empty<string>(); }
        }

        /// <summary>A monster class of this branch, by name (MegaCrit.Sts2.Core.Models.Monsters: BowlbugRock), not abstract.</summary>
        private bool IsMonsterClass(string name) => _game.GetType("MegaCrit.Sts2.Core.Models.Monsters." + name) is { IsAbstract: false };

        /// <summary>The game's monster classes built on an abstract one of its (DecimillipedeSegment's Front, Middle and Back), by name, in name order; empty for any other.</summary>
        private IReadOnlyList<string> MonsterClassesBuiltOn(string name) =>
            _game.GetType("MegaCrit.Sts2.Core.Models.Monsters." + name) is { IsAbstract: true } based
                ? MonsterCode.Monsters(GameClasses.On(_type.Assembly)).Where(type => !type.IsAbstract && Derives(type, based.Name)).Select(type => type.Name).Order(StringComparer.Ordinal).ToList()
                : Array.Empty<string>();

        /// <summary>
        /// A monster's state its owner's power sets ("Monster.LagavulinMatriarch.IsAwake") whose setter is one of the values only shown (ShownOnly,
        /// decision #307: its sleeping effect, its awake animation): nothing a simulation follows.
        /// </summary>
        private static bool MonsterStateShownOnly(string field) =>
            field[ProgramReader.OwnersMonsterPrefix.Length..].Split('.') is [var monsterClass, var property] && ShownOnly.Contains(monsterClass + ".set_" + property);

        /// <summary>A field of its own data that holds an attack ("Data.commandToModify", its Data class's AttackCommand field).</summary>
        private bool HoldsAnAttack(string field) => field.StartsWith(ProgramReader.OwnDataPrefix, StringComparison.Ordinal)
            && Procs.CardCode.NestedTypes(_type).Any(nested => nested.GetField(field[ProgramReader.OwnDataPrefix.Length..], Declared)?.FieldType.Name == "AttackCommand");

        /// <summary>
        /// The creature whose first result of the attack a value is (decision #421): FirstOrDefault(SelectMany(command.Results, r =&gt; r), r =&gt; r.Receiver ==
        /// creature), kept in a local or not, the creature one the code names (CreatureOf); null for anything else.
        /// </summary>
        private HookCreature? AttackResultOn(ProgramValue value)
        {
            if (Unstored(value) is not QueryValue { Type: "Enumerable", Name: "FirstOrDefault", Arguments: [var results, LambdaValue match] }
                || Unstored(results) is not QueryValue { Type: "Enumerable", Name: "SelectMany", Arguments: [QueryValue { Name: "Results", Of: { } attackOf }, LambdaValue flatten] }
                || !IsAttack(attackOf)) return null;
            // Each hit's list of results, flattened as it is (r => r).
            if (flatten.Body.Terms is not [[{ Holds: true, Test: ParameterValue { Name: var flattened } }]] || flattened != flatten.Parameter) return null;
            // The result whose receiver is the creature (r => r.Receiver == creature, either way round).
            if (match.Body.Terms is not [[{ Holds: true, Test: CompareValue { Operator: Comparison.Equal } compare }]]) return null;
            bool IsReceiver(ProgramValue side) => side is QueryValue { Name: "Receiver", Of: ParameterValue { Name: var result } } && result == match.Parameter;
            var other = IsReceiver(compare.Left) ? compare.Right : IsReceiver(compare.Right) ? compare.Left : null;
            return other == null ? null : CreatureOf(other);
        }

        /// <summary>
        /// The name an item of the lambda or list around the innermost one is read under (decision #422: AsItem), HookWho.Outer; not a name the
        /// game's code can have.
        /// </summary>
        private const string OuterItem = "<outer>";

        /// <summary>The hit a lambda over the attack's hits is asked of, read under this name (decision #422): the list of its results.</summary>
        private const string AttackHit = "<the attack's hit>";

        /// <summary>What each item a lambda being read is asked of is, innermost last (decision #422: a creature, or a result of a hit).</summary>
        private readonly List<bool> _itemIsResult = new();

        /// <summary>The item a name stands for when it's a result of a hit (each the innermost, OuterItem the one around it), or null.</summary>
        private HookWho? ResultItem(string name) => name switch
        {
            "each" when _itemIsResult is [.., true] => HookWho.Each,
            OuterItem when _itemIsResult is [.., true, _] => HookWho.Outer,
            _ => null,
        };

        /// <summary>
        /// A lambda's body read where it's called, as a test of the item it's asked of (decision #422): its parameter the item (HookWho.Each), and an
        /// item of a lambda or loop around it the one outside (HookWho.Outer); a lambda inside it with a parameter of its own name keeps its own. An item
        /// two levels out is a gap. <paramref name="isResult"/>: the items are a hit's results (decision #422), else creatures.
        /// </summary>
        private HookValue ItemTest(LambdaValue lambda, bool isResult)
        {
            if (lambda.Body.Literals.Any(literal => literal.Test.Parts().Any(part => part is NamedValue { Name: OuterItem })))
                throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: a lambda inside two others reads the outermost one's item ({lambda})");
            // The item it was asked inside is now the one around it; its own parameter the item (decision #423: LambdaValue.Applied). A loop's lambda reads
            // its own item as each: one around it can't be told apart there.
            var outerRenamed = lambda.Parameter == LambdaValue.LoopItem ? lambda : lambda with { Body = lambda.Body.Map(part => part is NamedValue { Name: "each" } ? new NamedValue(OuterItem) : null) };
            var body = outerRenamed.Applied(new NamedValue("each"));
            _itemIsResult.Add(isResult);
            try { return Condition(body) ?? new HookConstant(1m); }
            finally { _itemIsResult.RemoveAt(_itemIsResult.Count - 1); }
        }

        /// <summary>
        /// The attack's hits (decision #422: command.Results, ToList'd or not, kept in a local or not): AttackCommand.Results, one list of results per hit.
        /// </summary>
        private bool IsAttackHits(ProgramValue value) => Unstored(value) switch
        {
            QueryValue { Type: "Enumerable", Name: "ToList", Arguments: [var listed] } => IsAttackHits(listed),
            QueryValue { Name: "Results", Of: { } attackOf } => IsAttack(attackOf),
            _ => false,
        };

        /// <summary>
        /// How many of the attack's hits pass a test (decision #422: Count(command.Results, hit =&gt; ...), Suck's count of the hits that got HP through):
        /// HookCount over HookItems.AttackHits, the hit its results' list in the test (AttackHit); null for any other value.
        /// </summary>
        private HookCount? CountOfHits(ProgramValue value)
        {
            if (Unstored(value) is not QueryValue { Type: "Enumerable", Name: "Count", Arguments: [var hits, LambdaValue perHit] } || !IsAttackHits(hits)) return null;
            if (perHit.Body.Literals.Any(literal => literal.Test.Parts().Any(part => part is NamedValue { Name: AttackHit })))
                throw new Gap(ReaderCapability.ValueNotFollowed, "gap: a lambda over the attack's hits inside another");
            return new HookCount(HookItems.AttackHits, Condition(perHit.Applied(new NamedValue(AttackHit))) ?? new HookConstant(1m));
        }

        /// <summary>
        /// A hit's results, filtered or not (decision #422: the hit a lambda over the attack's hits is asked of, a Where of it, ToList'd or not, kept in a
        /// local or not): each filter's test of a result (ItemTest); null for any other value.
        /// </summary>
        private static List<LambdaValue>? HitResults(ProgramValue value)
        {
            switch (Unstored(value))
            {
                case NamedValue { Name: AttackHit }:
                    return new List<LambdaValue>();
                case QueryValue { Type: "Enumerable", Name: "ToList", Arguments: [var listed] }:
                    return HitResults(listed);
                case QueryValue { Type: "Enumerable", Name: "Where", Arguments: [var filtered, LambdaValue filter] }:
                    if (HitResults(filtered) is not { } filters) return null;
                    filters.Add(filter);
                    return filters;
                default:
                    return null;
            }
        }

        /// <summary>
        /// Whether any of a hit's results, filtered or not, passes a test (decision #422: Any(hit's results, r =&gt; r.UnblockedDamage &gt; 0)): a HookCount
        /// over HookItems.HitResults of the filters and the test, not 0. Null for any other value.
        /// </summary>
        private HookValue? AnyOfHitResults(ProgramValue value)
        {
            if (Unstored(value) is not QueryValue { Type: "Enumerable", Name: "Any", Arguments: [var results, ..] } any || HitResults(results) is not { } filters) return null;
            if (any.Arguments is [_, LambdaValue test]) filters.Add(test);
            else if (any.Arguments.Count != 1) return null;
            HookValue? where = null;
            foreach (var filter in filters)
            {
                var holds = ItemTest(filter, isResult: true);
                where = where == null ? holds : Simplified(new HookMath(HookOperation.And, where, holds));
            }
            return new HookMath(HookOperation.NotEqual, new HookCount(HookItems.HitResults, where), new HookConstant(0m));
        }

        /// <summary>The attack's card (command.ModelSource, or it as a card: command.ModelSource is CardModel cardModel).</summary>
        private bool IsAttackCard(ProgramValue value) => Unstored(value) switch
        {
            QueryValue { Name: "ModelSource", Of: { } receiver } => IsAttack(receiver),
            QueryValue { Name: "is", Type: "CardModel", Of: { } receiver } => IsAttackCard(receiver),
            _ => false,
        };

        /// <summary>
        /// The attack given or the one its data keeps, compared (decision #228): the same attack (command == commandToModify: their ids), the kept one
        /// there (!= null), the damage's card the kept attack's (cardSource == commandToModify.ModelSource: the damage is that attack's, or its card is
        /// the same card), the kept attack's attacker a creature the code names (commandToModify.Attacker == dealer). Null for anything else.
        /// </summary>
        private HookValue? AttackCompare(CompareValue compare)
        {
            if (compare.Operator is not (Comparison.Equal or Comparison.NotEqual)) return null;
            HookValue? holds = null;
            static HookValue Equal(HookValue left, HookValue right) => new HookMath(HookOperation.Equal, left, right);
            static HookValue There(string field) => new HookMath(HookOperation.NotEqual, new HookField(field), new HookConstant(0m));
            foreach (var (one, other) in new[] { (compare.Left, compare.Right), (compare.Right, compare.Left) })
            {
                if (KeptAttack(one) is { } kept)
                {
                    if (IsAttack(other)) holds = Equal(new HookField(kept), new HookFactValue(HookFact.AttackId));
                    else if (other is NullValue) holds = Equal(new HookField(kept), new HookConstant(0m));
                }
                else if (Unstored(one) is QueryValue { Name: "ModelSource", Of: { } sourceOf } && KeptAttack(sourceOf) is { } keptSource && IsSourceCard(other))
                {
                    var card = keptSource + ".ModelSource";
                    holds = new HookMath(HookOperation.Or,
                        new HookMath(HookOperation.And, There(keptSource), Equal(new HookField(keptSource), new HookFactValue(HookFact.CurrentAttack))),
                        new HookMath(HookOperation.And, There(card), Equal(new HookField(card), new HookFactValue(HookFact.SourceCardId))));
                }
                else if (Unstored(one) is QueryValue { Name: "Attacker", Of: { } attackerOf } && KeptAttack(attackerOf) is { } keptAttacker && CreatureOf(other) is { } creature)
                    holds = Equal(new HookField(keptAttacker + ".Attacker"), CreatureFact(HookFact.CreatureId, creature));
                if (holds != null) break;
            }
            return holds == null ? null : compare.Operator == Comparison.Equal ? holds : Not(holds);
        }

        /// <summary>The pile of the card a damage comes from (cardSource.Pile, kept in a local or not).</summary>
        private bool IsSourcePile(ProgramValue value) => Unstored(value) switch
        {
            QueryValue { Name: "Pile", Of: { } pileOf } => IsSourceCard(Unstored(pileOf)),
            // A local set on each branch to the same pile (Lethality's pile), merged: that pile.
            WaysValue ways => ways.Ways.Count > 0 && ways.Ways.All(way => IsSourcePile(way.Value)),
            _ => false,
        };

        /// <summary>
        /// The card a damage comes from, where it is (decision #231): in a pile (cardSource.Pile != null: every card a simulation's damage comes from
        /// is), in the play pile (Pile.Type == PileType.Play: being played, the damage's card play there; any other pile a gap), and the Modify hook's
        /// card play there (cardPlay != null). Null for anything else.
        /// </summary>
        private HookValue? SourceCompare(CompareValue compare)
        {
            if (compare.Operator is not (Comparison.Equal or Comparison.NotEqual)) return null;
            HookValue? holds = null;
            foreach (var (one, other) in new[] { (compare.Left, compare.Right), (compare.Right, compare.Left) })
            {
                if (IsSourcePile(one) && other is NullValue) holds = Not(new HookFactValue(HookFact.FromCard));
                else if (Unstored(one) is QueryValue { Name: "Type", Of: { } typeOf } && IsSourcePile(typeOf) && other is ConstantValue pileType)
                    holds = EnumName(_game, "PileType", pileType.Value) == "Play" ? new HookFactValue(HookFact.SourceInPlay)
                        : throw new Gap(ReaderCapability.CardFacts, $"gap: tests the card's pile is {pileType.Value}");
                else if (Unstored(one) is ParameterValue { Name: "cardPlay" } or NamedValue { Name: "cardPlay" } && DamageHooks.Contains(_hook) && other is NullValue)
                    holds = Not(new HookFactValue(HookFact.FromPlay));
                if (holds != null) break;
            }
            return holds == null ? null : compare.Operator == Comparison.Equal ? holds : Not(holds);
        }

        /// <summary>
        /// A shot's card against null (AfterArrowShot's source: a card made the shot, HookFact.HookCardThere), or its arrow (the shot had one: HookFact.ShotHadArrow,
        /// decision #549's Whistling Arrows). Null for anything else.
        /// </summary>
        private HookValue? ArrowCompare(CompareValue compare)
        {
            if (compare.Operator is not (Comparison.Equal or Comparison.NotEqual) || _hook != "AfterArrowShot") return null;
            HookValue? there = null;
            foreach (var (one, other) in new[] { (compare.Left, compare.Right), (compare.Right, compare.Left) })
            {
                if (other is not NullValue) continue;
                if (Unstored(one) is ParameterValue { Name: "source" } or NamedValue { Name: "source" }) there = new HookFactValue(HookFact.HookCardThere);
                // Its arrow (decision #549: Whistling Arrows' arrow != null): the shot had one to shoot.
                if (Unstored(one) is ParameterValue { Name: "arrow" } or NamedValue { Name: "arrow" }) there = new HookFactValue(HookFact.ShotHadArrow);
                if (there != null) break;
            }
            return there == null ? null : compare.Operator == Comparison.NotEqual ? there : Not(there);
        }

        /// <summary>
        /// The first arrow of the Impaled AfterArrowImpaled is given (power.Arrows.FirstOrDefault()): ArrowCmd.ImpaleTarget adds the shot's arrow to it
        /// before the hook, and every arrow of an instance is its applier's, the shooter (ImpaleTarget finds or applies the instance whose Applier
        /// is the arrow's owner: ImpaledPower is InstancedPerApplier, ArrowFactsTests holds it to the code).
        /// </summary>
        private bool IsImpaledsFirstArrow(ProgramValue value) =>
            _hook == "AfterArrowImpaled" && Unstored(value) is QueryValue { Name: "FirstOrDefault", Arguments: [QueryValue { Name: "Arrows", Of: ParameterValue { Name: "power" } or NamedValue { Name: "power" } }] };

        /// <summary>While a hand pick's step is read: its condition's tests of the pick hold (Test).</summary>
        private bool _handPickHolds;

        /// <summary>While a drawn card's cost roll is read (RollDrawnCostStep): its condition's test of the card's canonical cost is the step's own (Test).</summary>
        private bool _drawnCostTestHolds;

        /// <summary>While an affliction of the drawn card is read (AfflictDrawnCardStep), its class: its code's CanAfflict of that card is the step's own (Test).</summary>
        private string? _afflictsDrawn;

        /// <summary>The one item of a list of one (new ReadOnlySingleElementList(x), kept in a local or not); any other value itself.</summary>
        private static ProgramValue OnlyOf(ProgramValue value) => Unstored(value) is QueryValue { Name: ".ctor", Arguments: [var single] } listOfOne
            && listOfOne.Type.Contains("z__ReadOnlySingleElementList", StringComparison.Ordinal) ? single : value;

        /// <summary>
        /// How many costs a method of its own rolls (decision #719: Confused's NextEnergyCost), read from its code as SimAdapter.CostsRolledBy reads Snecko
        /// Oil's: its one roll of the fight's cost stream with a constant bound (Rng.CombatEnergyCosts.NextInt(n): n, each from 0 to n - 1 as likely); its
        /// test override is set only by the game's own tests (its setter asserts TestMode.AssertOn). Null where it doesn't read that way.
        /// </summary>
        private int? CostsRolledBy(string method)
        {
            const BindingFlags own = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            if (_type.GetMethods(own).Where(candidate => candidate.Name == method && candidate.GetParameters().Length == 0).ToList() is not [var found]) return null;
            List<CodeOp> ops;
            try { ops = _read(found); }
            catch (Exception) { return null; }
            int? rolled = null;
            for (var i = 0; i < ops.Count; i++)
            {
                if (ops[i].Member is not { Name: "get_CombatEnergyCosts" }) continue;
                var roll = ops.FindIndex(i, instruction => instruction.Member is { Name: "NextInt", ParameterCount: 1 });
                if (rolled != null || roll < 1 || ops[roll - 1].Integer is not { } bound || !ops[roll - 1].OpCode.Name!.StartsWith("ldc", StringComparison.Ordinal) || bound < 1) return null;
                rolled = (int)bound;
            }
            return rolled;
        }
        /// <summary>A cost change's reduceOnly argument (CardEnergyCost.SetThisCombat(cost, reduceOnly)) is false, or not given.</summary>
        private static bool NotReduceOnly(IReadOnlyList<ProgramValue> values) => values.Count < 2 || Unstored(values[1]) is ConstantValue { Value: 0 };

        /// <summary>The hook is the card played's own (BeforeCardPlayed, AfterCardPlayed): its card's facts are the play's.</summary>
        private static bool IsPlayHook(string? hook) => hook is "BeforeCardPlayed" or "AfterCardPlayed" or "AfterCardPlayedLate";

        /// <summary>
        /// The card is the game's random pick from the owner's hand (every way a NextItem over GetPile(PileType.Hand, base.Owner).Cards, filtered
        /// or not: a fallback chain), whose first pick is among the cards that cost (a filter asking CostsEnergyOrStars): a card that costs, when
        /// one does (Mummified Hand's).
        /// </summary>
        private bool PicksAHandCardThatCosts(ProgramValue card)
        {
            var leaves = new List<ProgramValue>();
            void Collect(ProgramValue value)
            {
                if (value is StoredValue stored) value = stored.Value;
                if (value is WaysValue ways) foreach (var (_, way) in ways.Ways) Collect(way);
                else leaves.Add(value);
            }
            Collect(card);
            return leaves.Count > 0 && leaves.All(leaf => leaf is QueryValue { Name: "NextItem", Arguments: [var items] } && FromOwnersHand(items))
                && leaves[0] is QueryValue { Arguments: [var first] } && Filters(first).Any(filter => filter.Body.Terms.Any(term => term.Any(literal =>
                    literal.Holds && literal.Test is QueryValue { Name: "CostsEnergyOrStars" })));
        }

        /// <summary>
        /// CardCmd.AutoPlay's other arguments as its defaults: no target given (null), AutoPlayType.Default, skipXCapture and skipCardPileVisuals false.
        /// Any other is a gap.
        /// </summary>
        private void AutoPlayedAsDefault(IReadOnlyList<ProgramValue> values, IReadOnlyList<string> types, int cardAt, int targetAt)
        {
            if (targetAt < 0 || values[targetAt] is not NullValue) throw new Gap(ReaderCapability.CardChanged, $"gap: auto-plays a card at {(targetAt < 0 ? "a target" : values[targetAt])}");
            for (var i = 0; i < values.Count; i++)
            {
                if (i == cardAt || i == targetAt || types[i] == "PlayerChoiceContext") continue;
                var asDefault = values[i] is ConstantValue constant && (types[i] == "AutoPlayType"
                    ? EnumName(_game, "AutoPlayType", constant.Value) == "Default"
                    : types[i] == "Boolean" && Convert.ToInt64(constant.Value, System.Globalization.CultureInfo.InvariantCulture) == 0);
                if (!asDefault) throw new Gap(ReaderCapability.CardChanged, $"gap: auto-plays a card with {values[i]} for its {types[i]}");
            }
        }

        /// <summary>
        /// The card is the game's random pick (Rng.NextItem: each as likely) among its owner's hand's cards that a filter lets through (decision #756), read
        /// as a closed set: the filter's tests (Where's lambdas, one way each) are of the card's type being Attack (AttacksOnly) or of its keywords not holding
        /// Unplayable (the followed hand's own: SimPlayer.AutoHand holds only playable cards); the pick is among the first group of a GroupBy of the cards
        /// ordered by its key (OrderBy(g =&gt; g.Key), FirstOrDefault) where that key is the card's live cost, an X cost last (Cheapest: its key lambda's own
        /// method read, CostXLast). Null where the card isn't such a pick; a gap where it is, but with another test, key or order.
        /// </summary>
        private (bool AttacksOnly, bool Cheapest)? OwnersHandPick(ProgramValue card)
        {
            if (Unstored(card) is not QueryValue { Name: "NextItem", Arguments: [var items] }) return null;
            var cheapest = false;
            if (Unstored(items) is QueryValue { Type: "Enumerable", Name: "FirstOrDefault", Arguments: [var ordered] })
            {
                if (Unstored(ordered) is not QueryValue { Type: "Enumerable", Name: "OrderBy", Arguments: [var groups, LambdaValue byKey] }
                    || byKey.Returned(LambdaValue.Item) is not QueryValue { Name: "Key", Of: NamedValue { Name: LambdaValue.ItemName } }
                    || Unstored(groups) is not QueryValue { Type: "Enumerable", Name: "GroupBy", Arguments: [var grouped, LambdaValue key] })
                    throw new Gap(ReaderCapability.CardChanged, $"gap: auto-plays the first of {ordered}");
                if (!CostXLast(key)) throw new Gap(ReaderCapability.CardChanged, $"gap: auto-plays a card of the first group by {key}");
                cheapest = true;
                items = grouped;
            }
            if (!FromOwnersHand(items)) return null;
            var attacksOnly = false;
            foreach (var filter in Filters(items))
            {
                if (filter.Applied(LambdaValue.Item).Terms is not [var tests]) throw new Gap(ReaderCapability.CardChanged, $"gap: auto-plays a card of the hand where {filter}");
                foreach (var test in tests)
                {
                    // The card's type is Attack (c.Type == CardType.Attack, or its != read as not holding).
                    if (test.Test is CompareValue { Operator: Comparison.Equal or Comparison.NotEqual, Left: QueryValue { Name: "Type", Of: NamedValue { Name: LambdaValue.ItemName } }, Right: ConstantValue type } typeTest
                        && (typeTest.Operator == Comparison.Equal) == test.Holds && EnumName(_game, "CardType", type.Value) == "Attack")
                    {
                        attacksOnly = true;
                        continue;
                    }
                    // Its keywords don't hold Unplayable (!c.Keywords.Contains(CardKeyword.Unplayable)): every card the followed hand holds.
                    if (NotKeyword(test) == "Unplayable") continue;
                    throw new Gap(ReaderCapability.CardChanged, $"gap: auto-plays a card of the hand where {test.Test}{(test.Holds ? "" : " doesn't hold")}");
                }
            }
            return (attacksOnly, cheapest);
        }

        /// <summary>The keyword a filter's test says the card doesn't have (c.Keywords.Contains(k) == 0, or its Contains not holding); null for any other test.</summary>
        private string? NotKeyword(ConditionLiteral test)
        {
            static bool HasKeyword(ProgramValue value, out long keyword)
            {
                keyword = 0;
                if (value is not QueryValue { Name: "Contains", Of: QueryValue { Name: "Keywords", Of: NamedValue { Name: LambdaValue.ItemName } }, Arguments: [ConstantValue named] }) return false;
                keyword = named.Value;
                return true;
            }
            var lacks = test.Test switch
            {
                CompareValue { Operator: Comparison.Equal or Comparison.NotEqual, Left: var contains, Right: ConstantValue { Value: 0 } } compare when HasKeyword(contains, out var keyword) =>
                    (compare.Operator == Comparison.Equal) == test.Holds ? keyword : (long?)null,
                var contains when !test.Holds && HasKeyword(contains, out var keyword) => (long?)keyword,
                _ => null,
            };
            return lacks is { } lacking ? EnumName(_game, "CardKeyword", lacking) : null;
        }

        /// <summary>
        /// A GroupBy's key lambda gives the card's live cost, an X cost after every other (decision #756: Simpleton's c =&gt; !c.EnergyCost.CostsX ?
        /// c.EnergyCost.GetResolved() : 999999999), read from the lambda's own method: on the way its CostsX doesn't hold, GetResolved of its cost; on the
        /// other, the constant the simulator's hand gives an X cost (SimHandCard.XCost), which no real cost reaches.
        /// </summary>
        private bool CostXLast(LambdaValue key)
        {
            if (key.Method == null) return false;
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var method = _type.GetMethods(any).Concat(_type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).SelectMany(nested => nested.GetMethods(any)))
                .FirstOrDefault(candidate => candidate.Name == key.Method);
            if (method == null) return false;
            WaysValue ways;
            try { ways = ProgramReader.ReadReturnedWays(_type, method, _read); }
            catch (Exception) { return false; }
            bool Item(ProgramValue value) => value is NamedValue named && named.Name == key.Parameter || value is ParameterValue parameter && parameter.Name == key.Parameter;
            bool CostsX(ConditionLiteral literal) => literal.Test is QueryValue { Name: "CostsX", Of: QueryValue { Name: "EnergyCost", Of: { } costOf } } && Item(costOf);
            var resolved = false;
            var xLast = false;
            foreach (var (when, value) in ways.Ways)
            {
                if (when.Terms is not [[var costsX]] || !CostsX(costsX)) return false;
                if (!costsX.Holds && value is QueryValue { Name: "GetResolved", Arguments.Count: 0, Of: QueryValue { Name: "EnergyCost", Of: { } resolvedOf } } && Item(resolvedOf)) resolved = true;
                else if (costsX.Holds && value is ConstantValue { Value: SimHandCard.XCost }) xLast = true;
                else return false;
            }
            return ways.Ways.Count == 2 && resolved && xLast;
        }

        /// <summary>
        /// A hand pick's auto-play's condition without its tests of what it picked against null (decision #756: the card NextItem gave, and the group a
        /// FirstOrDefault gave it): the step plays none where the filter lets no card through (SimEngine.AutoPlayFromHand).
        /// </summary>
        private static ProgramCondition? WithoutHandPickNullTests(ProgramCondition? condition, ProgramValue card)
        {
            condition = WithoutNullTestOf(condition, card);
            if (Unstored(card) is QueryValue { Name: "NextItem", Arguments: [var group] } && Unstored(group) is QueryValue { Name: "FirstOrDefault" })
                condition = WithoutNullTestOf(condition, group);
            return condition;
        }

        /// <summary>
        /// A copy for the owner (CreateDupe) of the card of the last play a question to the fight's log finds, where it finds one (decision #910: History Course's
        /// LastOrDefault(...)?.CardPlay.Card): that question; null for any other card.
        /// </summary>
        private HistoryQuery? CopyOfLastPlayed(ProgramValue card, ProgramCondition? condition)
        {
            if (Unstored(card) is not QueryValue { Name: "CreateDupe", Of: { } copied, Arguments: [var madeFor] }
                || !IsOwner(Unstored(madeFor)) && !(IsHookPlayer(madeFor) && TestsHookPlayerIsOwnerOnEveryWay(condition))) return null;
            HistoryQuery? found = null;
            foreach (var way in Unstored(copied) is WaysValue ways ? ways.Ways.Select(each => Unstored(each.Value)) : new[] { Unstored(copied) })
            {
                if (way is NullValue) continue; // no play found: no card (the ?. of it)
                // The adapter reads the plays of its owner's turn going on, their last one as their next turn starts: no other scope or player.
                if (CardOfLastPlay(way) is not { Scope: HistoryScope.LastPlayerTurn, Whose: HistoryWhose.Owner } query || found != null && found != query) return null;
                found = query;
            }
            return found;
        }

        /// <summary>The question whose last play's card <paramref name="card"/> is (LastOrDefault(...).CardPlay.Card), or null.</summary>
        private HistoryQuery? CardOfLastPlay(ProgramValue card) =>
            card is QueryValue { Name: "Card", Of: { } playOf } && Unstored(playOf) is QueryValue { Name: "CardPlay", Of: { } entryOf } ? LastPlayAsked(Unstored(entryOf)) : null;

        /// <summary>The question to the fight's log <paramref name="entry"/> is the last play of (CardPlaysFinished.LastOrDefault(...)), where all of it is read; or null.</summary>
        private HistoryQuery? LastPlayAsked(ProgramValue entry) => entry is QueryValue { Name: "LastOrDefault" } last && ProgramReader.ReadsHistory(last)
            ? HistoryQueryReader.Read(last, (enumType, number) => EnumName(_game, enumType, number)).LastOf : null;

        /// <summary>The cards of the owner's hand, filtered (Where) or listed (ToList) or not: GetPile(PileType.Hand, base.Owner).Cards.</summary>
        private bool FromOwnersHand(ProgramValue items)
        {
            while (true)
            {
                if (items is StoredValue stored) items = stored.Value;
                if (items is QueryValue { Name: "Where" or "ToList", Arguments: [var source, ..] }) { items = source; continue; }
                // The pile kept in a local first or not (decision #756: Stampede's CardPile hand = PileType.Hand.GetPile(base.Owner.Player)).
                return items is QueryValue { Name: "Cards", Of: { } pileOf } && Unstored(pileOf) is QueryValue { Name: "GetPile", Arguments: [ConstantValue pile, var owner] }
                    && EnumName(_game, "PileType", pile.Value) == "Hand" && IsOwner(owner);
            }
        }

        /// <summary>The filters (Where's lambdas) on a list of items, outermost first.</summary>
        private static IEnumerable<LambdaValue> Filters(ProgramValue items)
        {
            while (true)
            {
                if (items is StoredValue stored) items = stored.Value;
                if (items is QueryValue { Name: "Where", Arguments: [var source, LambdaValue filter] }) { yield return filter; items = source; continue; }
                if (items is QueryValue { Name: "ToList", Arguments: [var listed] }) { items = listed; continue; }
                yield break;
            }
        }

        /// <summary>
        /// The hook's code only sets values that show (ShownOnly), over loops of its own: nothing it does reaches what a fight runs. Read whole to
        /// tell: no command, store, flash or change to its data, no unknown, and at least one such value set.
        /// </summary>
        private bool SetsShownOnly(MethodInfo hook)
        {
            ModelProgram program;
            List<CodeOp> ops;
            try { program = ProgramReader.Read(_type, _read, hook.Name); ops = _read(ProgramReader.BodyOf(hook)); }
            catch (InvalidOperationException) { return false; }
            if (program.Unknowns.Any() || OwnData(hook, program) != null) return false;
            return program.All().All(step => step is LoopStep)
                && ops.Any(instruction => instruction.IsCall && instruction.Member is { } setter && ShownOnly.Contains(setter.DeclaringType + "." + setter.Name));
        }

        /// <summary>
        /// What an unknown step of the program needs: for a store on another of the game's objects (decision #429: "a store on another object:
        /// CardModel.BaseReplayCount"), what a set on that class needs (SetOn); else a value the reader can't follow.
        /// </summary>
        private ReaderCapability UnknownsCapability(string unknown) =>
            unknown.StartsWith(ProgramReader.OtherStoreReason, StringComparison.Ordinal) && unknown[ProgramReader.OtherStoreReason.Length..] is var stored && stored.LastIndexOf('.') is > 0 and var dot
                ? SetOn(stored[..dot], call: false)
                // A call that changes another object (ProgramReader.OtherCallReason): what a call on that class needs, as the code scan names it.
                : unknown.StartsWith(ProgramReader.OtherCallReason, StringComparison.Ordinal) && unknown[ProgramReader.OtherCallReason.Length..] is var called && called.LastIndexOf('.') is > 0 and var callDot
                    ? SetOn(called[..callDot], call: true) : ReaderCapability.ValueNotFollowed;

        /// <summary>
        /// What setting a value on a game object of this class would need: a monster's own state (its flag, its next move), a card changed, or
        /// another model's value (a power's Target, a DynamicVar's BaseValue, an affliction's Amount).
        /// </summary>
        private ReaderCapability SetOn(string declaring, bool call) =>
            _game.GetType("MegaCrit.Sts2.Core.Models.Monsters." + declaring) != null ? ReaderCapability.MonsterStateSet
            : declaring is "CardModel" or "CardEnergyCost" ? ReaderCapability.CardChanged
            : call && Derives(_type, declaring) ? ReaderCapability.OwnMethod
            : ReaderCapability.OtherModelValueSet;

        /// <summary>What a command on a creature the reader can't act on would need: a potion's chosen target (OnUse's target), or the target's own kind.</summary>
        private ReaderCapability Other(ProgramValue creature) =>
            _hook == "OnUse" && Unstored(creature) is ParameterValue { Name: "target" } or NamedValue { Name: "target" } ? ReaderCapability.UseTarget : ReaderCapabilities.OfTarget(creature);

        /// <summary>
        /// A call that changes one of the game's objects outside a command (a card made free this turn, a keyword added): an instance method of
        /// the game's that gives nothing back and isn't a property, a command, a show or the model's own.
        /// </summary>
        private bool ChangesAGameObject(CodeMember? member) =>
            member is { Kind: CodeMemberKind.Method, HasThis: true } && member.Namespace.StartsWith("MegaCrit.Sts2.Core", StringComparison.Ordinal)
            && (member.ValueType == typeof(void).Name || member.ValueType.StartsWith("Task", StringComparison.Ordinal))
            && !member.Name.StartsWith("get_", StringComparison.Ordinal) && !member.Name.StartsWith("set_", StringComparison.Ordinal) && !member.Name.StartsWith('<') && member.Name != ".ctor"
            && member.DeclaringType != _type.Name && !member.Namespace.StartsWith("MegaCrit.Sts2.Core.Commands", StringComparison.Ordinal)
            && !member.Namespace.Contains(".Nodes", StringComparison.Ordinal)
            // A call reviewed as changing nothing a fight reads (the encounter's reward note: GremlinMercNormal.MarkGoldStolen, decision #458).
            && !ProgramReader.OtherCallsOutsideTheFight.ContainsKey(ProgramReader.OtherCallKey(_type.Name, member))
            // The game's bindings to its animation engine (SpineAnimationAccess.SetAnimation: Queen's death animation) only show, as the scene's nodes do.
            && !member.Namespace.Contains(".Bindings", StringComparison.Ordinal) && member.Name is not ("Flash" or "InvokeDisplayAmountChanged" or "AssertMutable" or "SetResult" or "Start" or "AwaitUnsafeOnCompleted" or "SetStateMachine" or "SetException")
            && !ShowsOnly(member, depth: 0);

        /// <summary>A method whose code only shows something (ProgramReader.ShowsOnlyCall), read on this model's code.</summary>
        private bool ShowsOnly(CodeMember member, int depth) => ProgramReader.ShowsOnlyCall(_type, member, _read, depth);

        /// <summary>
        /// A side's turn-start body of a relic whose every step waits on its owner, a player, taking part: it acts only as the players' next turn
        /// starts, past a simulation's horizon (""). Null: read it as the enemies' turn start runs it; a gap when the reader can't follow it.
        /// </summary>
        private string? PastTheHorizon(MethodInfo hook)
        {
            var program = ProgramReader.Read(_type, _read, hook.Name);
            if (program.Unknowns.Any()) return "gap: the reader can't follow it: " + program.Unknowns.First();
            if (!program.All().Any()) return "";
            // Its every step at the top waits on it (a loop's body under the loop's condition: Infused Core's channels on its first turn).
            if (_kind == ModelKind.Relic && program.Steps.All(step => step.Condition?.Terms is { Count: > 0 } terms && terms.All(term => term.Any(literal => literal.Holds && IsTakingPart(literal.Test)))))
                return "";
            return null;
        }

        private IEnumerable<HookStep> Step(ProgramStep step)
        {
            _at = step.Offset;
            switch (step)
            {
                // A command whose creatures are a local of several ways naming different ones (Inky's targets: the play's target, or every enemy for a
                // card aimed at them all): a step for each way, on its test and none of the earlier ways' (the first way that holds is the value).
                case CommandStep command when _kind == ModelKind.Enchantment && CreatureWays(command) is { } split:
                {
                    var steps = new List<HookStep>();
                    HookValue? earlier = null;
                    foreach (var (when, at, creatures) in split)
                    {
                        var values = command.Values.ToList();
                        values[at] = creatures;
                        var way = Condition(when) ?? new HookConstant(1m);
                        var guard = earlier == null ? way : new HookMath(HookOperation.And, way, Not(earlier));
                        earlier = earlier == null ? way : new HookMath(HookOperation.Or, earlier, way);
                        if (Command(command with { Values = values }) is { } wayStep)
                            steps.Add(wayStep with { When = Condition(step.Condition) is { } outer ? new HookMath(HookOperation.And, outer, guard) : guard });
                    }
                    return steps;
                }
                // A command on a filtered list of one creature (decision #701: Waterfall Giant's dominion's Explosive on [creature].Where(c => no Minion)):
                // on that creature, the filter applied to it joining the step's condition.
                case CommandStep onFilteredOne when WithFilteredOneRead(onFilteredOne) is { } unfiltered:
                    return Step(unfiltered);
                // Another power's own method on that power on a creature its code names (decision #451: Covered's InterceptPower.AddCoveredCreature on its
                // applier's Intercept, found there or applied): each of the method's steps a change to that power's state there.
                case CommandStep { Called.Count: > 0 } call:
                    return OtherPowerSteps(call, Condition(step.Condition));
                // The card a draw hook is told of afflicted (decision #891: Chains of Binding's CardCmd.AfflictAndPreview<Bound>(a list of that card, ...)). Its
                // code's test that the affliction can be put on it (ModelDb.Affliction<Bound>().CanAfflict(card)) is the step's own, as the command's is.
                case CommandStep { Command: { FullName: "CardCmd.AfflictAndPreview" or "CardCmd.Afflict", GenericArguments: [var drawnAffliction] } } afflicts
                    when IsDrawHook(_hook) && afflicts.Values.Count > 0 && IsEventCard(Unstored(OnlyOf(afflicts.Values[0]))):
                {
                    if (!EnumNames.TryParse<SimAffliction>(drawnAffliction, out var simAffliction) || simAffliction is SimAffliction.None or SimAffliction.Other)
                        throw new Gap(ReaderCapability.CardFacts, $"gap: afflicts the drawn card with {drawnAffliction}");
                    AfflictedAsTheyAre(drawnAffliction, noneTested: false);
                    _afflictsDrawn = drawnAffliction;
                    try { return new[] { new AfflictDrawnCardStep(simAffliction) { When = Condition(step.Condition) } }; }
                    finally { _afflictsDrawn = null; }
                }
                case CommandStep command:
                    var translated = Command(command);
                    // A make of a roll's first card that may be none tests it itself (decision #688): its null test isn't the step's condition.
                    // A pick from the hand auto-played tests what it picked the same (decision #756: Stampede's if (cardModel != null), Simpleton's if (grouping !=
                    // null) too): no card to pick plays none.
                    var madeWhen = translated switch
                    {
                        MakeRandomInHandStep { UpToPool: true } => WithoutNullTestOf(step.Condition, command.Values[0]),
                        AutoPlayFromHandStep => WithoutHandPickNullTests(step.Condition, command.Values[IndexOf(command.Command.ParameterTypes, "CardModel")]),
                        AutoPlayLastPlayedStep => WithoutNullTestOf(step.Condition, ((QueryValue)Unstored(command.Values[IndexOf(command.Command.ParameterTypes, "CardModel")])).Of!),
                        _ => step.Condition,
                    };
                    return translated == null ? Array.Empty<HookStep>() : new[] { translated with { When = Condition(madeWhen) } };
                // A card its code keeps in a field of its own (MusicBox's CardBeingPlayed): the card played kept binds the play in progress (BindStep),
                // null lets it go (UnbindStep), as a power's own data's Add(cardPlay.Card, ...) and Remove do; any other card is a gap.
                // A card play its code keeps (Stretch's data's cardPlay = cardPlay, Pael's Legion's AffectedCardPlay): the play's identity and its player,
                // each its state (KeptPlay); null lets it go. Any other play kept is a gap.
                case StoreStep playStore when KeepsAPlay(playStore.Field):
                {
                    var keptWhen = Condition(step.Condition);
                    if (IsHookPlay(playStore.Value) && GivenAPlay.Contains(_hook!))
                        return new HookStep[]
                        {
                            new StoreFieldStep(playStore.Field, new HookFactValue(HookFact.PlaySerial)) { When = keptWhen },
                            new StoreFieldStep(playStore.Field + ".Player", CreatureFact(HookFact.CreatureId, new HookCreature(HookWho.PlayOwner))) { When = keptWhen },
                        };
                    if (playStore.Value is NullValue)
                        return new HookStep[] { new StoreFieldStep(playStore.Field, new HookConstant(0m)) { When = keptWhen }, new StoreFieldStep(playStore.Field + ".Player", new HookConstant(Who.None)) { When = keptWhen } };
                    throw new Gap(ReaderCapability.OwnData, $"gap: keeps {playStore.Value} in {playStore.Field}");
                }
                // A card its code keeps (Music Box's CardBeingPlayed = cardPlay.Card, Vambrace's TriggeringCard = cardSource): the identity of the card play it
                // comes from (decision #272); null lets it go. Any other card kept is a gap.
                case StoreStep cardStore when KeepsACard(cardStore.Field):
                    if (PlayOfTheCard(cardStore.Value) is { } keptFrom) return new HookStep[] { new StoreFieldStep(cardStore.Field, new HookFactValue(keptFrom)) { When = Condition(step.Condition) } };
                    if (cardStore.Value is NullValue) return new HookStep[] { new StoreFieldStep(cardStore.Field, new HookConstant(0m)) { When = Condition(step.Condition) } };
                    throw new Gap(ReaderCapability.OwnData, $"gap: keeps {cardStore.Value} in {cardStore.Field}");
                // An attack its data keeps (Vigor's commandToModify = command): the attack's id, its card and its attacker, each its state (KeptAttack);
                // null lets it go. Any other attack kept is a gap.
                case StoreStep attackStore when HoldsAnAttack(attackStore.Field):
                {
                    var keptWhen = Condition(step.Condition);
                    HookStep[] Kept(HookValue id, HookValue card, HookValue attacker) => new HookStep[]
                    {
                        new StoreFieldStep(attackStore.Field, id) { When = keptWhen }, new StoreFieldStep(attackStore.Field + ".ModelSource", card) { When = keptWhen },
                        new StoreFieldStep(attackStore.Field + ".Attacker", attacker) { When = keptWhen },
                    };
                    if (IsAttack(attackStore.Value))
                        return Kept(new HookFactValue(HookFact.AttackId), new HookFactValue(HookFact.AttackCardId), CreatureFact(HookFact.CreatureId, new HookCreature(HookWho.Attacker)));
                    if (attackStore.Value is NullValue) return Kept(new HookConstant(0m), new HookConstant(0m), new HookConstant(0m));
                    throw new Gap(ReaderCapability.AttackHooks, $"gap: keeps {attackStore.Value} in {attackStore.Field}");
                }
                // A property set on an object the hook is given (an arrow, a card): nothing the simulator keeps, a gap.
                case StoreStep given when given.Field.StartsWith(ProgramReader.GivenPrefix, StringComparison.Ordinal):
                    throw new Gap(ReaderCapability.OtherModelValueSet, $"gap: sets {given.Field[ProgramReader.GivenPrefix.Length..]}");
                // A property set on its owner's monster (((CorpseSlug)base.Owner.Monster).IsRavenous = true): its monster's own state, which its moves and
                // its next move's choice read. Read where the hook stuns its owner on the same test (StoresWithAStun): the monster's move this turn is then
                // the stunned move, so what reads it is a later turn, past every simulation (the simulator runs no monster hook: MonsterHookTests).
                // Any other is its monster's state set (MonsterStateStep: Imbalanced's IsOffBalance), kept on its owner where its moves' code reads it.
                case StoreStep monsterStore when monsterStore.Field.StartsWith(ProgramReader.OwnersMonsterPrefix, StringComparison.Ordinal):
                    if (StoredWithAStun(monsterStore)) return Array.Empty<HookStep>();
                    // One no fight's code reads but to set it again (Lagavulin Matriarch's IsAwake, its sleeping effect): what the game shows.
                    if (MonsterStateShownOnly(monsterStore.Field)) return Array.Empty<HookStep>();
                    return new HookStep[] { new MonsterStateStep(monsterStore.Field, Value(monsterStore.Value)) { When = Condition(step.Condition) } };
                // A property set on a monster its death adds, before it joins (Infested's wriggler.StartStunned, Stock's axebot.StockAmount): how that
                // monster starts, which the adapter reads with the creature (SimAdapter.SpawnsOf: its HP, its starting powers), so no step here. One set
                // on a monster no CreatureCmd.Add of this hook adds is a gap.
                case StoreStep madeStore when madeStore.Field.StartsWith(ProgramReader.MadeMonsterPrefix, StringComparison.Ordinal):
                    if (_hook != "AfterDeath" || !AddsMadeMonster(madeStore.Field) && !SetsUpPowerForAddedCreature(madeStore.Field)) throw new Gap(ReaderCapability.MonsterStateSet, $"gap: sets {madeStore.Field[ProgramReader.MadeMonsterPrefix.Length..]} on a monster it doesn't add as it dies");
                    return Array.Empty<HookStep>();
                // A property its owner's monster's method sets on its own creature (Steam Eruption's base.Creature.HpDisplay), or a power on its owner
                // (Hardened Shell's base.Owner.HpDisplay): its HP bar to a value the code names, infinite or not (decision #718: HpShownStep, which Hellraiser's
                // cap reads); one that only shows (ShownOnly) is no step; any other is a gap.
                case StoreStep { Field: ProgramReader.OwnCreaturePrefix + "HpDisplay", Value: ConstantValue shownAs } hpStore
                    when EnumName(_game, "HpDisplay", shownAs.Value) is { } shownName:
                    return new HookStep[] { new HpShownStep(Infinite: shownName.StartsWith("Infinite", StringComparison.Ordinal)) { When = Condition(hpStore.Condition) } };
                case StoreStep creatureStore when creatureStore.Field.StartsWith(ProgramReader.OwnCreaturePrefix, StringComparison.Ordinal):
                    if (!ShownOnly.Contains(nameof(MegaCrit.Sts2.Core.Entities.Creatures.Creature) + ".set_" + creatureStore.Field[ProgramReader.OwnCreaturePrefix.Length..]))
                        throw new Gap(ReaderCapability.OtherModelValueSet, $"gap: sets its owner's {creatureStore.Field[ProgramReader.OwnCreaturePrefix.Length..]}");
                    return Array.Empty<HookStep>();
                // A change to a collection the code makes itself (Infested's wrigglers.Add(creature)): nothing of the fight's, and anything that reads it
                // (a loop over it) is a gap of its own. An item set into an array it made empty too (decision #696: ProgramReader.ArraySet): Call of the Void's
                // rolls, whose array's make is read where its keyword steps make each card (FillsReadAsMade, decision #691) and a gap elsewhere; Personal Hive's
                // results of its makes and Surrounded's creatures, which only what's shown reads.
                case DataStep local when local.Data.StartsWith(ProgramReader.LocalPrefix, StringComparison.Ordinal):
                    return Array.Empty<HookStep>();
                // A monster's own true-or-false or number with a setter (Queen's HasAmalgamDied = true: decision #427): its own state, kept in its enemy's
                // fields under the key its moves and move rules ask (MoveConditions.StateKey), as a power's store to its owner's monster is (MonsterStateStep).
                case StoreStep ownState when _kind == ModelKind.Monster && MoveConditions.StateKey(_type, ownState.Field) is { } stateKey:
                    return new HookStep[] { new MonsterStateStep(stateKey, Value(ownState.Value)) { When = Condition(step.Condition) } };
                case StoreStep store:
                    // A store to its own state (a field or property of its class, a plain field of its data): simulator state its programs read (HookField).
                    // One of its own values set (DynamicVars["CardsLeft"].BaseValue = ...): its state too, under the value's key.
                    // A property of its own that sets one of its own values (decision #477: ImpaledPower.HitCounter) stores that value.
                    var field = store.Field.StartsWith(ProgramReader.OwnVarPrefix, StringComparison.Ordinal) ? VarFieldPrefix + OwnVarKey(store.Field[ProgramReader.OwnVarPrefix.Length..])
                        : OwnVarOfProperty(store.Field) is { } propertyVar ? VarFieldPrefix + propertyVar : store.Field;
                    // One of its own fields or properties that holds a node (Echo Form's Vfx: how it looks) is what's shown, never read by a hook.
                    if (OwnMemberType(store.Field) is { } memberType && (memberType.Namespace ?? "").Contains(".Nodes", StringComparison.Ordinal)) return Array.Empty<HookStep>();
                    var stored = Value(SetterStores(store.Field, store.Value));
                    var storedWhen = Condition(step.Condition);
                    // The values its setter keeps the same as it (decision #751: Wuppy's DynamicVars["CurrentHp"]), each stored with it.
                    return MirroredVars(store.Field).Select(mirror => new StoreFieldStep(mirror, stored) { When = storedWhen })
                        .Prepend(new StoreFieldStep(field, stored) { When = storedWhen }).ToArray();
                // The card a draw hook is told of kept in, or taken out of, a collection of its own data (decision #718: Hellraiser's autoPlayingCards around
                // its auto-play of it), the result unused: no fact reads such a collection's cards (a test of them is a gap of the hook that makes it, so a
                // class whose other hooks read whole reads them only for what's shown: Hellraiser's BeforeAttack, its look for the card it plays). No step.
                case DataStep { Operation: "Add" or "Remove", Values: [var keptCard] } when IsDrawHook(_hook) && IsEventCard(Unstored(keptCard)):
                    return Array.Empty<HookStep>();
                case DataStep data:
                    return new[] { Data(data) with { When = Condition(step.Condition) } };
                case LoopStep loop:
                {
                    // A loop that only sets items of an array the code made empty (decision #696: Surrounded's array of its owner and its pets, which only
                    // what's shown reads): nothing of the fight's, as such an item set outside a loop.
                    if (loop.Body.Count > 0 && loop.Body.All(inner => inner is DataStep { Operation: ProgramReader.ArraySet } set && set.Data.StartsWith(ProgramReader.LocalPrefix, StringComparison.Ordinal)))
                        return Array.Empty<HookStep>();
                    // A loop over items setting up the powers a creature its death adds starts with (Surprise's Heist on its Fat Gremlin for each Thievery
                    // instance of its owner's, decision #458): what the adapter reads with that creature (SimAdapter.SpawnsOf's starting powers), no step.
                    if (loop.Items != null && SetsUpAddedCreature(loop)) return Array.Empty<HookStep>();
                    // The loop putting each card its owner picked from their draw pile into their hand: the pick's PickToHandStep (decision #488).
                    if (loop.Items is { } pickedItems && IsPickFromOwnersDraw(pickedItems) && PutsEachIntoHand(loop.Body)) return Array.Empty<HookStep>();
                    // The loop giving each card picked from the hand to commands a projection doesn't follow: the pick's UnknownStep (decision #866).
                    if (_onlyAsThePlayersTurnStarts && loop.Items is { } handPicked && IsPickFromHand(handPicked) && OnlyWhatAProjectionLeavesOut(loop.Body)) return Array.Empty<HookStep>();
                    // A kill of each creature of a list the code works out (DoomPower.DoomKill's foreach over GetDoomedCreatures: CreatureCmd.Kill of each
                    // one not dead yet, beside what only shows), then the hook its code tells that list (Hook.AfterDiedToDoom): KillEachStep.
                    if (loop.Items is { } killedItems && KillsEach(loop) && CreatureList(killedItems) is { } killed)
                        return new HookStep[] { new KillEachStep(killed.Over) { Where = killed.Where, Tells = TellsOf(killedItems), When = Condition(step.Condition) } };
                    // A loop removing every power its owner has of a class (foreach over base.Owner.GetPowerInstances<TemporaryStrengthPower>().ToList():
                    // PowerCmd.Remove(item): Plow's): each power class of the game's that is one off its owner (decision #275).
                    if (loop.Items is { } instances && OwnersPowersOf(instances) is { } powerClass && loop.Body is [CommandStep { Command.FullName: "PowerCmd.Remove" } removeEach]
                        && removeEach.Values is [var removed] && StepValues.IsEach(Unstored(removed)))
                        return new HookStep[] { new RemovePowerStep { Powers = Removable(new[] { powerClass }), When = Condition(step.Condition) } };
                    // A loop removing each instance of a power class on its owner's side that a creature it names applied (decision #454: Intercept's
                    // AfterRemoved, foreach over (from c in GetTeammatesOf(oldOwner).SelectMany(t => t.GetPowerInstances<CoveredPower>()) where c.Applier ==
                    // oldOwner select c).ToList(): PowerCmd.Remove(item)).
                    if (loop.Items is { } appliedItems && AppliedOnTeammates(appliedItems) is { } applied && loop.Body is [CommandStep { Command.FullName: "PowerCmd.Remove" } removeApplied]
                        && removeApplied.Values is [var removedApplied] && StepValues.IsEach(Unstored(removedApplied)) && removeApplied.Condition is null or { IsAlways: true })
                        return new HookStep[] { new RemoveAppliedStep(applied.Power, HookItems.Teammates, applied.By) { When = Condition(step.Condition) } };
                    // A loop over its owner's cards (base.Owner.Player.PlayerCombatState.AllCards, through a null-conditional chain or not: every pile's),
                    // or a Where of them, afflicting each of a type or every one that has none, or taking an affliction off each that has it (Smoggy's,
                    // decision #475; Hex's, Ringing's and Tangled's, decision #478).
                    if (loop.Items is { } ownersCards && OwnersCardsFilter(ownersCards) is var (isOwnersCards, cardsFilter) && isOwnersCards
                        && OwnersCardsStep(loop.Body, cardsFilter) is { } cardsStep)
                        return new[] { cardsStep with { When = Condition(step.Condition) } };
                    // A loop over its owner's cards adding to the replays of each of a class (decision #903: Sword Sage's on every Sovereign Blade).
                    if (loop.Items is { } replayedItems && OwnersCardsFilter(replayedItems) is (true, null) && ReplaysOfEach(loop.Body) is { } replays)
                        return new HookStep[] { replays with { When = Condition(step.Condition) } };
                    // A loop over its owner's cards (or a Where of them) giving each Retain and nothing else (main's PhantomBladesPower.AfterApplied on its owner's
                    // Shivs, decision #492): Retain only keeps a card from the hand's flush as its owner's turn ends, which moves cards to the discard pile with
                    // no hook: no step, and every card in its owner's hand may keep Retain as it lands (decision #709: ModelSpec.GivesRetain, SimEngine.RetainWholeHand).
                    if (loop.Items is { } retainedItems && OwnersCardsFilter(retainedItems).IsOwnersCards && GivesEachRetainOnly(loop.Body))
                    {
                        GivesRetainUnstepped = true;
                        return Array.Empty<HookStep>();
                    }
                    // The same over a card factory's roll (Choices Paradox's Retain on each card it offers before your pick, decision #697): no step; the card picked
                    // is made into the hand with no profile, one that may keep Retain (decision #709: SimEngine.RetainJoins).
                    if (loop.Items is { } rolledRetained && IsFactoryRoll(rolledRetained) && GivesEachRetainOnly(loop.Body))
                        return Array.Empty<HookStep>();
                    // Each card of your pick among a roll made into your hand (Choices Paradox's FromSimpleGrid of its roll, decision #697): that many cards of the
                    // roll's pool, whichever you take.
                    if (loop.Items is { } gridPicked && PicksOfARollMadeInHand(gridPicked, loop.Body, step.Condition) is { } pickedMade)
                        return new HookStep[] { pickedMade with { When = Condition(step.Condition) } };
                    // A loop over its owner's hand exhausting each card (foreach over CardPile.GetCards(base.Owner, PileType.Hand).ToList(): CardCmd.Exhaust(each),
                    // on nothing else: Pael's Eye's, decision #486): its whole hand exhausted.
                    if (loop.Items is { } handItems && IsOwnersHandItems(handItems) && loop.Body is [CommandStep { Command.FullName: "CardCmd.Exhaust", Values: [_, var exhausted, ..] } exhaustEach]
                        && exhaustEach.Condition is null or { IsAlways: true } && Unstored(exhausted) is NamedValue { Name: "each" }
                        // Its other arguments (causedByEthereal, skipVisuals) false: an exhaust of its own, not an Ethereal card's.
                        && exhaustEach.Values.Skip(2).All(argument => argument is ConstantValue { Value: 0 }))
                        return new HookStep[] { new ExhaustHandStep { When = Condition(step.Condition) } };
                    // A loop over its owner's orbs setting off each one's passive and nothing else (foreach over base.Owner.PlayerCombatState.OrbQueue.Orbs:
                    // OrbCmd.Passive(choiceContext, item, null, countAffectedByHooks), beside a wait: Emotion Chip's, decision #590): every orb's in turn.
                    if (loop.Items is { } orbItems && IsOwnersOrbs(orbItems) && EachOrbsPassive(loop.Body) is { } countedByHooks)
                        return new HookStep[] { new OrbPassiveStep { EveryOrb = true, CountedByHooks = countedByHooks, When = Condition(step.Condition) } };
                    // A loop over the fight's players or its hittable enemies (foreach): its body once for each, the item Each inside it.
                    if (loop.Items is { } items && ItemsOf(items) is { } over)
                    {
                        var each = loop.Body.SelectMany(Step).ToList();
                        return each.Count == 0 ? Array.Empty<HookStep>() : new[] { new ForEachStep(over, each) { When = Condition(step.Condition) } };
                    }
                    // A loop over the owner's side filtered by a lambda (Where(GetTeammatesOf(base.Owner), c => ...): Covering Fire's other living
                    // players): the filter asked of each item, its parameter the item.
                    if (loop.Items is { } filteredItems && TeammatesWhere(filteredItems) is { } filter)
                    {
                        var each = loop.Body.SelectMany(Step).ToList();
                        var where = filter.Body.IsAlways ? null : ItemTest(filter, isResult: false);
                        return each.Count == 0 ? Array.Empty<HookStep>() : new[] { new ForEachStep(HookItems.Teammates, each) { When = Condition(step.Condition), Where = where } };
                    }
                    // A loop making each of a few random cards of a type into its owner's hand (foreach over CardFactory.GetForCombat(owner, the
                    // character's pool of that type, n, rng): Calamity's): MakeRandomInHandStep, n its count. Which cards is a roll, never read.
                    if (loop.Items is { } made && RandomCardsMadeInHand(made, loop.Body) is { } madeRandom)
                        return new HookStep[] { RandomMake(Value(madeRandom.Count), madeRandom.Type, _body == null ? null : Procs.Programs.MadePools.Read(made, _body)) with { When = Condition(step.Condition) } };
                    // A loop making each card of a roll free this turn before the roll is made into its owner's hand (Crossbow's foreach over its roll:
                    // item.SetToFreeThisTurn(), decision #690): that make's FreeThisTurn (RollMadeInHand), no step of its own.
                    if (loop.Items is { } freedItems && FreesEachOfTheRoll(freedItems, loop.Body) && MadeLater(freedItems)) return Array.Empty<HookStep>();
                    // A loop pulling every arrow out of this power (decision #477: ImpaledPower.DislodgeAllArrows' while (Arrows.Count > 0) ArrowCmd.DislodgeArrow of
                    // itself): each round takes one off the count it tests, so its body runs that count's times, the count worked out as the loop starts.
                    if (loop.Items == null && loop.While is { Terms: [[{ Holds: true, Test: CompareValue { Operator: Comparison.Greater, Left: var drained, Right: ConstantValue { Value: 0 } } }]] }
                        && loop.Body is [CommandStep { Command.FullName: "ArrowCmd.DislodgeArrow" } drainStep] && Step(drainStep).ToList() is [DislodgeArrowStep dislodge]
                        && Value(drained) is HookField { Field: var drainedField } && drainedField == dislodge.Arrows)
                        return new HookStep[] { new RepeatStep(new HookField(drainedField), new HookStep[] { dislodge }) { When = Condition(step.Condition) } };
                    // A counter loop (for i < n): its body n times, n worked out as the loop starts (the card programs read it the same way:
                    // ProgramEvaluator.Rounds). Any other loop is a gap.
                    // Its bound compared as an int (i < n) or as a decimal ((decimal)i < DynamicVars.Cards.BaseValue: Centennial Puzzle's).
                    var (bounded, inclusive) = loop.Items == null && loop.While is { Terms: [[{ Holds: true, Test: var whileTest }]] } ? CounterBound(whileTest) : (null, false);
                    if (bounded == null) throw new Gap(ReaderCapability.LoopOverItems, "gap: a loop");
                    // n rounds for a counter from 0 by one (decision #539); one that starts elsewhere or steps by another is a gap.
                    if (loop.Counter is { CountsFromZeroByOne: false } counter) throw new Gap(ReaderCapability.LoopOverItems, $"gap: a counter loop {counter}");
                    var times = Value(bounded);
                    if (inclusive) times = new HookMath(HookOperation.Add, times, new HookConstant(1m));
                    // A counter loop only filling a list the code made with cards of a class it names, which the hook then makes into its owner's hand (Ennui's
                    // Sadness, Shiv.CreateInHand's Shivs for Infinite Blades and Ninja Scroll: decision #870): that many of the card made into the hand, each added
                    // and heard in turn as CardPileCmd.AddGeneratedCardsToCombat adds and tells them. The make itself is no step (ListMadeIntoTheHand).
                    if (ListFilled(loop) is { } filled && ListMadeIntoTheHand() != null)
                    {
                        var (filledType, filledTags) = MadeCardFacts(filled.Card);
                        return new HookStep[] { new MakeIntoHandStep(filled.Card, filledType, filledTags, PlayerIdOf(filled.Values[0]), times, ByOwner: true) { When = Condition(step.Condition) } };
                    }
                    // Its body's steps run only where the loop's own condition holds (Loop's player == base.Owner.Player around its passives: decision #587).
                    var outer = _loopCondition;
                    var outerCounted = _inCounterLoop;
                    _loopCondition = step.Condition;
                    _inCounterLoop = true;
                    List<HookStep> body;
                    try { body = loop.Body.SelectMany(Step).ToList(); }
                    finally { _loopCondition = outer; _inCounterLoop = outerCounted; }
                    // Its bound compared as the code reads it each time round (decision #756): a value read live (i < base.Amount) is read again before each round,
                    // one kept in a local before the loop (Poison's num2) is that local's.
                    return body.Count == 0 ? Array.Empty<HookStep>() : new[] { new RepeatStep(times, body) { When = Condition(step.Condition), BoundEachRound = !KeptInALocal(bounded) } };
                }
                // A card in the owner's hand made free this turn (Mummified Hand's SetToFreeThisTurn on its pick from the hand): on the card played's
                // own hook, the pick the game's random one among the hand's cards that cost. Whether the pick found a card is the step's own (it acts
                // only on a card that costs): the pick's tests in its condition hold.
                case CardActionStep { Action.Name: "SetToFreeThisTurn", Values.Count: 0 } free when IsPlayHook(_hook) && PicksAHandCardThatCosts(free.Card):
                {
                    _handPickHolds = true;
                    try { return new[] { new FreeInHandStep { When = Condition(step.Condition) } }; }
                    finally { _handPickHolds = false; }
                }
                // The first card of a roll made free this turn before a make of the hook's makes it into its owner's hand (Vexing Puzzlebox's, decision #697): that
                // make's FreeThisTurn (FirstOfRollMadeInHand), no step of its own.
                case CardActionStep { Action.Name: "SetToFreeThisTurn", Values.Count: 0 } freedMade when FreedThenMadeInHand(freedMade):
                    return Array.Empty<HookStep>();
                // The cost of the card a draw hook is told of set for the fight to a roll its own method makes (decision #719: Confused's
                // card.EnergyCost.SetThisCombat(NextEnergyCost()), Rng.CombatEnergyCosts.NextInt(4), its test-only override never set in a fight: SimAdapter.CostsRolledBy,
                // as Snecko Oil's, decision #533). Its test of the card's canonical cost (below 0: no roll) is the step's own (Test: SimEngine.RollDrawnCost
                // keeps an X cost or one below 0), as a cost change's own test of the card's cost is.
                // An enchantment's roll of its own card's cost (Slither's base.Card.EnergyCost.SetThisCombat(NextEnergyCost()), decision #725) is the drawn card's
                // where its code first returns for any card but its own (card != base.Card: HookFact.EventIsThisCard).
                case CardActionStep { Action.Name: "SetThisCombat", Values: [var rolled, ..] } roll when IsDrawHook(_hook) && NotReduceOnly(roll.Values)
                    && Unstored(roll.Card) is QueryValue { Name: "EnergyCost", Of: { } rolledOn }
                    && (IsEventCard(Unstored(rolledOn)) || _kind == ModelKind.Enchantment && IsModelCard(rolledOn) && HoldsForItsOwnCard(step.Condition))
                    && Unstored(rolled) is QueryValue { Of: NamedValue { Name: "this" }, Arguments.Count: 0 } own && CostsRolledBy(own.Name) is { } choices:
                {
                    _drawnCostTestHolds = true;
                    try { return new[] { new RollDrawnCostStep(choices) { When = Condition(step.Condition) } }; }
                    finally { _drawnCostTestHolds = false; }
                }
                // A card's own cost changed by its draw hook where it runs for its own draw (decision #753: Kingly Kick's base.EnergyCost.AddThisCombat(-1)
                // after its early return on card != this, HookFact.EventIsThisCard): the drawn card's cost, a local modifier after its others. Its four Add
                // methods are one change in a simulated turn, its four Set methods another (each lasts the turn until the card is played: ChangeCostsAction).
                case CardActionStep { Action.DeclaringType: "CardEnergyCost", Values: [var changedBy, ..] } own when _kind == ModelKind.Card && IsDrawHook(_hook)
                    && NotReduceOnly(own.Values) && OwnCostChange(own.Action.Name) is { } change
                    && Unstored(own.Card) is QueryValue { Name: "EnergyCost", Of: NamedValue { Name: "this" } } && HoldsForThisCard(step.Condition):
                    return new[] { new ChangeDrawnCostStep(change, Value(changedBy)) { When = Condition(step.Condition) } };
                case CardActionStep action:
                    throw new Gap(ReaderCapability.CardChanged, $"gap: changes {action.Card} ({action.Action.FullName})");
                case FlashCall:
                {
                    // Its own Flash(): where the game shows it acting, for the play check (decision #199). On a test the reader can't translate,
                    // an unknown flash: it may flash or not, which only the play check asks (skipped there, with why), so the rest still reads.
                    HookValue? when;
                    try { when = Condition(step.Condition); }
                    catch (Gap gap) { return new HookStep[] { new FlashStep { Unknown = gap.Message } }; }
                    return new HookStep[] { new FlashStep { When = when } };
                }
                // Its owner's pick from their draw pile, each card picked put into their hand (StratagemPower.AfterShuffle, decision #488): PickToHandStep,
                // its count the selector's. The loop over what it picked is read with it (no step of its own). Any other pick is a gap.
                case ChoiceStep choice when PickedIntoHand(choice) is { } picked:
                    return new HookStep[] { new PickToHandStep(Value(picked)) { When = Condition(step.Condition) } };
                // Your pick among a roll whose cards a make of the hook's reads (Toolbox's, Choices Paradox's: decision #697): that make's step, none of its own.
                case ChoiceStep pickOfARoll when PickReadWithItsMake(pickOfARoll):
                    return Array.Empty<HookStep>();
                // Its owner's pick of cards in their hand, each one picked only given to commands a projection doesn't follow (Toasty Mittens' exhaust, decision
                // #866), in a body only a projection runs: what it picks and what that sets off are the hand's and the cards', which a projection leaves out
                // (decisions #306, #308), so it goes on past it, and the rest of the body reads. Its loop over what it picked is read with it (no step of its own).
                case ChoiceStep handPick when _onlyAsThePlayersTurnStarts && PickOnlyAProjectionLeavesOut(handPick):
                {
                    var moves = ReadModels.MovesIn(_type, new[] { _hook }, _read);
                    return new HookStep[]
                    {
                        new UnknownStep($"{_type.Name}'s pick of a card in its owner's hand, which only a projection reaches")
                        {
                            When = Condition(step.Condition), ForecastIgnores = true, Tells = ReadModels.ForecastTells(_type.Assembly, PickCommands(handPick), _read, moves.NewCards),
                            PowerTold = ReadModels.ForecastPowerTold(_type, PickCommands(handPick), _read), NotIntoTheDeck = !moves.IntoTheDeck,
                            About = ReadModels.WhoseEvents(_type, new[] { _hook }, _read),
                        },
                    };
                }
                case ChoiceStep:
                    throw new Gap(ReaderCapability.Pick, "gap: a pick");
                // A card its code makes (CombatState.CreateCard<T>) that a command of the body adds to a pile: that command's step makes it (MakeIntoDrawStep).
                case CreateStep create when MadeByACommand(create):
                    return Array.Empty<HookStep>();
                case CreateStep create:
                    throw new Gap(ReaderCapability.CardMade, $"gap: makes a {create.Card}");
                default:
                    throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: {step}");
            }
        }

        /// <summary>
        /// A loop whose body kills its item and does nothing else (CreatureCmd.Kill(each), on the item not being dead and being in the fight, beside
        /// commands that change nothing a simulation follows: MonsterModel.OnDieToDoom's looks).
        /// </summary>
        private static bool KillsEach(LoopStep loop)
        {
            var acting = loop.Body.Where(step => step is not CommandStep { Command.FullName: var name } || !SimAdapter.CommandsOutsideTheFight.ContainsKey(name)).ToList();
            if (acting is not [CommandStep { Command.FullName: "CreatureCmd.Kill", Values: [var killedValue, ..] } kill] || !StepValues.IsEach(Unstored(killedValue))) return false;
            return kill.Condition == null || kill.Condition.Terms is [var only] && only.All(literal => Unstored(literal.Test) is QueryValue { Of: { } receiver } tested && StepValues.IsEach(Unstored(receiver))
                && (tested.Name == "IsDead" && !literal.Holds || tested.Name is "IsAlive" or "CombatState" && literal.Holds));
        }

        /// <summary>
        /// Its owner's cards, every pile's (base.Owner.Player.PlayerCombatState.AllCards), or a null-conditional chain to them whose other ways give
        /// none (base.Owner.Player?.PlayerCombatState?.AllCards ?? Array.Empty&lt;CardModel&gt;(): none for an owner with no player).
        /// </summary>
        private static bool IsOwnersCards(ProgramValue value)
        {
            var unstored = Unstored(value);
            if (unstored is WaysValue ways)
                return ways.Ways.Any(way => IsOwnersCards(way.Value)) && ways.Ways.All(way => Unstored(way.Value) is NullValue or QueryValue { Name: "Empty", Arguments.Count: 0 } || IsOwnersCards(way.Value));
            return unstored is QueryValue { Name: "AllCards", Of: QueryValue { Name: "PlayerCombatState", Of: { } stateOf } } && IsOwner(Unstored(stateOf));
        }

        /// <summary>
        /// A random orb made to channel (OrbModel.GetRandomOrb(rng), its ToMutable() or not, kept in a local or not: decision #480), as the card programs
        /// read one (CardEffects.OrbOf).
        /// </summary>
        private static bool IsRandomOrb(ProgramValue value)
        {
            var unstored = Unstored(value);
            if (unstored is QueryValue { Name: "ToMutable", Of: { } mutableOf }) unstored = Unstored(mutableOf);
            return unstored is QueryValue { Name: "GetRandomOrb", Type: "OrbModel" };
        }

        /// <summary>
        /// Its owner's cards (IsOwnersCards), with no filter, or a Where of them (Where(base.Owner.Player.PlayerCombatState.AllCards, c =&gt; c.Type ==
        /// CardType.Attack): Tangled's, a ToList of it or not), with the filter's lambda; (false, null) for any other items.
        /// </summary>
        private static (bool IsOwnersCards, LambdaValue? Filter) OwnersCardsFilter(ProgramValue items)
        {
            if (IsOwnersCards(items)) return (true, null);
            var unstored = Unstored(items);
            if (unstored is QueryValue { Type: "Enumerable", Name: "ToList", Arguments: [var listed] }) unstored = Unstored(listed);
            return unstored is QueryValue { Type: "Enumerable", Name: "Where", Arguments: [var cards, LambdaValue filter] } && IsOwnersCards(cards) ? (true, filter) : (false, null);
        }

        /// <summary>
        /// A loop's body over its owner's cards that the simulator follows as one step (decisions #475, #478): CardCmd.Afflict&lt;T&gt;(each, amount) on
        /// the item being of a type or of any, having no affliction (AfflictCardsStep), or CardCmd.ClearAffliction(each) on the item's affliction being a
        /// class (ClearAfflictionsStep), the affliction one the simulator names (SimAffliction). The tests are the command's and the Where's it goes over
        /// (<paramref name="filter"/>, asked of the item), together. An Afflict with no test of the item having none reads the same where the affliction
        /// can't stack (CardCmd.Afflict's AfflictionModel.CanAfflict refuses a card with one: AfflictedAsTheyAre). Null for any other body.
        /// </summary>
        private HookStep? OwnersCardsStep(IReadOnlyList<ProgramStep> body, LambdaValue? filter)
        {
            if (body is not [CommandStep { Values: [var card, ..] } command] || Unstored(card) is not NamedValue { Name: "each" }) return null;
            var tests = new List<ConditionLiteral>();
            foreach (var condition in new[] { command.Condition, filter?.Applied(new NamedValue(LambdaValue.LoopItem)) })
            {
                if (condition == null || condition.IsAlways) continue;
                if (condition is not { Terms: [var only] }) return null;
                // x != null holding reads as x (a type test's isinst: c.Affliction is Entangled).
                tests.AddRange(only.Select(literal => literal.Test is CompareValue { Operator: Comparison.NotEqual, Left: var tested, Right: NullValue } ? literal with { Test = tested } : literal));
            }
            static bool IsEachCard(ProgramValue value) => Unstored(value) is NamedValue { Name: "each" };
            SimAffliction Affliction(string name) => EnumNames.TryParse<SimAffliction>(name, out var affliction) && affliction is not (SimAffliction.None or SimAffliction.Other)
                ? affliction : throw new Gap(ReaderCapability.CardFacts, $"gap: an affliction {name} the simulator doesn't name");
            switch (command.Command.FullName)
            {
                case "CardCmd.Afflict" when command.Command.GenericArguments is [var afflicted]:
                {
                    SimCardType? type = null;
                    var noneYet = false;
                    foreach (var literal in tests)
                        switch (literal)
                        {
                            // each.Type == T, or each.Type != T not holding.
                            case { Test: CompareValue { Operator: Comparison.Equal or Comparison.NotEqual, Left: QueryValue { Name: "Type", Of: { } typeOf }, Right: ConstantValue typeValue } typeTest }
                                when type == null && literal.Holds == (typeTest.Operator == Comparison.Equal) && IsEachCard(typeOf)
                                && EnumName(_game, "CardType", typeValue.Value) is { } typeName && EnumNames.TryParse<SimCardType>(typeName, out var parsed) && parsed != SimCardType.None:
                                type = parsed;
                                break;
                            case { Holds: false, Test: QueryValue { Name: "Affliction", Of: { } afflictionOf } } when IsEachCard(afflictionOf):
                                noneYet = true;
                                break;
                            default:
                                return null;
                        }
                    AfflictedAsTheyAre(afflicted, noneYet);
                    return new AfflictCardsStep(Affliction(afflicted), type);
                }
                case "CardCmd.ClearAffliction" when command.Values.Count == 1
                    && tests is [{ Holds: true, Test: QueryValue { Name: "is", Of: QueryValue { Name: "Affliction", Of: { } clearedOf }, Type: var cleared } }] && IsEachCard(clearedOf):
                    return new ClearAfflictionsStep(Affliction(cleared));
                default:
                    return null;
            }
        }

        /// <summary>
        /// A loop's body over its owner's cards that adds to the replays of each card of a class and does nothing else (decision #903: Sword Sage's
        /// `if (item is SovereignBlade blade) blade.BaseReplayCount += amount`, a test that the item is its owner's holding for each of them): the class and
        /// the amount, negative where the code takes them back. Null for any other body.
        /// </summary>
        private AddCardReplaysStep? ReplaysOfEach(IReadOnlyList<ProgramStep> body)
        {
            static bool IsEachCard(ProgramValue value) => Unstored(value) is NamedValue { Name: "each" } || Unstored(value) is QueryValue { Name: "is", Of: { } cast } && IsEachCard(cast);
            if (body is not [OtherStoreStep { Property: ProgramReader.ReplayCountStore, Value: ArithmeticValue { Operator: "add" or "sub", Left: QueryValue { Name: "BaseReplayCount" } } changed } store]
                || !IsEachCard(store.On) || store.Condition is not { Terms: [var tests] }) return null;
            string? ofClass = null;
            foreach (var literal in tests)
                switch (Unstored(literal.Test))
                {
                    case QueryValue { Name: "is", Type: var tested, Of: { } typeOf } when literal.Holds && IsEachCard(typeOf) && (ofClass ?? tested) == tested:
                        ofClass = tested;
                        break;
                    case CompareValue { Operator: Comparison.NotEqual, Left: QueryValue { Name: "is", Type: var tested, Of: { } typeOf }, Right: NullValue } when literal.Holds && IsEachCard(typeOf) && (ofClass ?? tested) == tested:
                        ofClass = tested;
                        break;
                    // Each of its owner's cards is its owner's.
                    case CompareValue { Operator: Comparison.Equal or Comparison.NotEqual } owned when (owned.Operator == Comparison.Equal) == literal.Holds
                        && (owned.Left is QueryValue { Name: "Owner", Of: { } leftOf } && IsEachCard(leftOf) && IsOwner(owned.Right) || owned.Right is QueryValue { Name: "Owner", Of: { } rightOf } && IsEachCard(rightOf) && IsOwner(owned.Left)):
                        break;
                    default:
                        return null;
                }
            if (ofClass == null) return null;
            var amount = Value(changed.Right);
            return new AddCardReplaysStep(ofClass, changed.Operator == "add" ? amount : new HookMath(HookOperation.Subtract, new HookConstant(0m), amount));
        }

        /// <summary>
        /// CardCmd.Afflict's own tests of a card (AfflictionModel.CanAfflict, both branches), read from the affliction's class: a class that limits the cards
        /// it afflicts (its own CanAfflict, CanAfflictCardType or CanAfflictUnplayableCards: Tainted's Skills alone) is a gap, as the marks a loop sets cover
        /// every card of a type; and where the loop doesn't test the card having none (<paramref name="noneTested"/>), one that stacks (its IsStackable:
        /// a card already afflicted with it gains its amount) is a gap. Any other refuses every card with an affliction, as a test of having none does.
        /// </summary>
        private void AfflictedAsTheyAre(string affliction, bool noneTested)
        {
            var afflictionType = Afflictions(GameClasses.On(_type.Assembly)).FirstOrDefault(candidate => candidate.Name == affliction)
                ?? throw new Gap(ReaderCapability.CardFacts, $"gap: an affliction {affliction} whose class isn't found");
            var own = afflictionType.GetMethods(Declared).Select(method => method.Name).ToHashSet(StringComparer.Ordinal);
            if (own.Overlaps(new[] { "CanAfflict", "CanAfflictCardType", "get_CanAfflictUnplayableCards" }))
                throw new Gap(ReaderCapability.CardFacts, $"gap: {affliction} limits the cards it afflicts");
            if (!noneTested && own.Contains("get_IsStackable")) throw new Gap(ReaderCapability.CardFacts, $"gap: {affliction} stacks on a card that has it");
        }

        /// <summary>The steps of this hook's body that tell a hook a list a kill went over, taken by that kill's step (TellsOf).</summary>
        private readonly HashSet<ProgramStep> _told = new(ReferenceEqualityComparer.Instance);

        /// <summary>
        /// The hook the body tells the list a kill went over (Hook.AfterDiedToDoom(combatState, creatures), its list the loop's items), taken by that
        /// kill's step; null where it tells none.
        /// </summary>
        private HookName? TellsOf(ProgramValue items)
        {
            if (_body == null) return null;
            foreach (var told in _body.Steps.OfType<CommandStep>())
            {
                if (!ProgramReader.IsHookTold(told.Command) || !told.Values.Any(value => Equals(Unstored(value), Unstored(items)))) continue;
                if (!EnumNames.TryParse<HookName>(told.Command.Name, out var hook)) throw new Gap(ReaderCapability.CommandNotTranslated, $"gap: tells {told.Command.FullName}, which the simulator doesn't run");
                _told.Add(told);
                return hook;
            }
            return null;
        }

        /// <summary>
        /// The value read where it's its own amount (base.Amount) or one of its own values (base.DynamicVars[...]); null for any other. Read as a value once:
        /// a value the value reader doesn't know it reads as a test in turn, which asks here again (_readingOwnNumber).
        /// </summary>
        private HookValue? OwnNumber(ProgramValue value)
        {
            if (_readingOwnNumber) return null;
            _readingOwnNumber = true;
            try { return Value(value) is var read && (read is HookVar || read is HookFactValue { Fact: HookFact.Amount }) ? read : null; }
            catch (Gap) { return null; }
            finally { _readingOwnNumber = false; }
        }

        private bool _readingOwnNumber;

        /// <summary>
        /// The card a counter loop's body makes and adds to a list the code made, and does nothing else with (Ennui's list.Add(CreateCard&lt;Sadness&gt;(owner)),
        /// Shiv.CreateInHand's shivs.Add(CreateCard&lt;Shiv&gt;(owner)): decision #870), made for its owner. Null for any other loop.
        /// </summary>
        private static CreateStep? ListFilled(LoopStep loop) =>
            loop is { Items: null } && loop.Body is [CreateStep { Values: [var forWhom] } create, DataStep { Operation: "Add", Values: [var added] } add]
            && add.Data.StartsWith(ProgramReader.LocalPrefix, StringComparison.Ordinal) && MadeOfAClass(added) is { } made && made.GenericArguments[0] == create.Card
            && IsOwner(forWhom) ? create : null;

        /// <summary>
        /// The hook's one CardPileCmd.AddGeneratedCardsToCombat of a list it made (new List&lt;CardModel&gt;()) into its owner's hand, made by its owner (or the hook's
        /// player where every way to it tested they're its owner), where one counter loop of its body fills that list (ListFilled) and nothing else adds to a
        /// list of its own: the list's cards are the loop's (decision #870). Null for any other.
        /// </summary>
        private CommandStep? ListMadeIntoTheHand()
        {
            if (_body == null) return null;
            var adds = _body.All().OfType<CommandStep>().Where(command => command.Command.FullName == "CardPileCmd.AddGeneratedCardsToCombat").ToList();
            if (adds is not [var add]) return null;
            var types = add.Command.ParameterTypes;
            var pileAt = IndexOf(types, "PileType");
            var creatorAt = IndexOf(types, "Player");
            if (add.Values.Count < 3 || pileAt < 0 || creatorAt < 0 || add.Values[pileAt] is not ConstantValue pile || EnumName(_game, "PileType", pile.Value) != "Hand") return null;
            if (!IsOwner(add.Values[creatorAt]) && !IsHookPlayerAsOwner(add.Values[creatorAt], add.Condition)) return null;
            if (Unstored(add.Values[0]) is not QueryValue { Name: ".ctor", Arguments.Count: 0 } list || !list.Type.StartsWith("List", StringComparison.Ordinal)) return null;
            var localAdds = _body.All().OfType<DataStep>().Count(data => data.Operation == "Add" && data.Data.StartsWith(ProgramReader.LocalPrefix, StringComparison.Ordinal));
            var filling = _body.All().OfType<LoopStep>().Count(loop => ListFilled(loop) != null);
            return filling == 1 && localAdds == 1 ? add : null;
        }

        /// <summary>A CreateStep whose card a command of the body adds to a pile (CardPileCmd.AddGeneratedCardToCombat of CreateCard&lt;T&gt;: MadeOfAClass).</summary>
        private bool MadeByACommand(CreateStep create) => _body != null && _body.All().OfType<CommandStep>().Any(command => command.Command.FullName == "CardPileCmd.AddGeneratedCardToCombat"
            && command.Values.Count > 0 && MadeOfAClass(command.Values[0]) is { } made && made.GenericArguments[0] == create.Card);

        /// <summary>The card a command adds, when the code makes it there of a class it names (CombatState.CreateCard&lt;T&gt;(player)); null otherwise.</summary>
        private static QueryValue? MadeOfAClass(ProgramValue value) =>
            Unstored(value) is QueryValue { Name: "CreateCard", GenericArguments.Count: 1, Arguments.Count: 1 } create ? create : null;

        /// <summary>
        /// CardPileCmd.AddGeneratedCardToCombat(CreateCard&lt;T&gt;(player), PileType.Draw, creator, CardPilePosition.Random): MakeIntoDrawStep, its card
        /// the class's canonical one (its type and tags: what the created-card hooks test), for the player the code names (a creature of the hook's: the
        /// owner, the dealer or its pet's player, on each way the code sets it), its creator the owner or none. Any other pile, position or creator is a gap.
        /// </summary>
        private HookStep MakeIntoDraw(QueryValue created, IReadOnlyList<ProgramValue> values, IReadOnlyList<string> types)
        {
            var card = created.GenericArguments[0];
            var pileAt = IndexOf(types, "PileType");
            var creatorAt = IndexOf(types, "Player");
            var positionAt = IndexOf(types, "CardPilePosition");
            if (pileAt < 0 || values[pileAt] is not ConstantValue pile || EnumName(_game, "PileType", pile.Value) != "Draw")
                throw new Gap(ReaderCapability.CardMade, $"gap: a {card} made into another pile");
            if (positionAt < 0 || values[positionAt] is not ConstantValue position || EnumName(_game, "CardPilePosition", position.Value) != "Random")
                throw new Gap(ReaderCapability.CardMade, $"gap: a {card} made into a draw pile not at a random spot");
            var byOwner = creatorAt >= 0 && IsOwner(values[creatorAt]);
            if (!byOwner && (creatorAt < 0 || values[creatorAt] is not NullValue)) throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: a {card} made by {(creatorAt >= 0 ? values[creatorAt] : "none")}");
            var (madeType, madeTags) = MadeCardFacts(card);
            return new MakeIntoDrawStep(card, madeType, madeTags, PlayerIdOf(created.Arguments[0]), byOwner);
        }

        /// <summary>
        /// A made card's type and tags, read from its class's code as the created-card hooks test them: its type the constant its constructor passes
        /// CardModel's (base(cost, CardType.Status, ...)), its tags none unless the class overrides CanonicalTags (then a gap: not read yet).
        /// </summary>
        private (SimCardType Type, IReadOnlyList<SimCardTag> Tags) MadeCardFacts(string card)
        {
            var cardType = GameClasses.Named(_type.Assembly, card).FirstOrDefault(candidate => Derives(candidate, "CardModel"))
                ?? throw new Gap(ReaderCapability.CardMade, $"gap: a {card} whose class isn't found");
            var tags = CanonicalTagsOf(cardType, card);
            foreach (var constructor in cardType.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var ops = _read(constructor);
                for (var i = 0; i < ops.Count; i++)
                {
                    if (ops[i] is not { OpCode.Name: "call", Member: { Name: ".ctor", DeclaringType: "CardModel" } baseConstructor }) continue;
                    var at = baseConstructor.ParameterTypes.ToList().IndexOf("CardType");
                    var count = baseConstructor.ParameterTypes.Count;
                    // The arguments pushed as constants just before the call, in order.
                    if (at < 0 || i < count || ops.Skip(i - count).Take(count).Any(argument => argument.Integer == null)) break;
                    var name = EnumName(_game, "CardType", ops[i - count + at].Integer!.Value);
                    return (name switch
                    {
                        "Attack" => SimCardType.Attack, "Skill" => SimCardType.Skill, "Power" => SimCardType.Power, "Status" => SimCardType.Status, "Curse" => SimCardType.Curse,
                        _ => throw new Gap(ReaderCapability.CardMade, $"gap: a made {card} of type {name}"),
                    }, tags);
                }
            }
            throw new Gap(ReaderCapability.CardMade, $"gap: a made {card} whose type its constructor doesn't pass as a constant");
        }

        /// <summary>
        /// A made card's class's own tags (its CanonicalTags override: Shiv's new HashSet&lt;CardTag&gt; { CardTag.Shiv }, decision #870), read from that
        /// getter's code: a set it makes and adds constants to, nothing else. None where it doesn't override it; a gap for a getter that does anything else.
        /// </summary>
        private IReadOnlyList<SimCardTag> CanonicalTagsOf(Type cardType, string card)
        {
            if (cardType.GetMethods(Declared).FirstOrDefault(method => method.Name == "get_CanonicalTags") is not { } getter) return Array.Empty<SimCardTag>();
            var ops = _read(getter);
            var tags = new List<SimCardTag>();
            for (var i = 0; i < ops.Count; i++)
            {
                var instruction = ops[i];
                if (instruction.OpCode == System.Reflection.Emit.OpCodes.Newobj && instruction.Member is { Name: ".ctor", DeclaringType: var made } && made.StartsWith("HashSet", StringComparison.Ordinal)) continue;
                if (instruction.OpCode == System.Reflection.Emit.OpCodes.Dup || instruction.OpCode == System.Reflection.Emit.OpCodes.Pop || instruction.OpCode == System.Reflection.Emit.OpCodes.Ret || instruction.OpCode == System.Reflection.Emit.OpCodes.Nop) continue;
                // A constant, then its add to the set.
                if (instruction.Integer is { } constant && i + 1 < ops.Count && ops[i + 1] is { IsCall: true, Member: { Name: "Add", DeclaringType: var into } } && into.StartsWith("HashSet", StringComparison.Ordinal)
                    && EnumName(_game, "CardTag", constant) is { } name && EnumNames.TryParse<SimCardTag>(name, out var tag))
                {
                    tags.Add(tag);
                    i++;
                    continue;
                }
                throw new Gap(ReaderCapability.CardMade, $"gap: the tags of a made {card}");
            }
            return tags;
        }

        /// <summary>
        /// The player a creature value of the hook names, as a creature id (HookFact.CreatureId): one creature of the hook's, or each way of a value
        /// the code sets on several (PersonalHivePower's dealer, or its pet's player). Anything else is a gap.
        /// </summary>
        private HookValue PlayerIdOf(ProgramValue value)
        {
            var unstored = Unstored(value);
            if (unstored is QueryValue { Name: "Player", Of: { } receiver } && Unstored(receiver) is WaysValue ways)
                return new HookWays(ways.Ways.Select(way => new HookWay(Condition(way.When) ?? new HookConstant(1m), PlayerIdOf(new QueryValue("Creature", "Player", way.Value, Array.Empty<ProgramValue>(), "Player") { IsProperty = true }))).ToList());
            if (CreatureOf(unstored) is { } creature) return CreatureFact(HookFact.CreatureId, creature);
            throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: a card made for {value}");
        }
        /// <summary>The hook body's program being read (BodySteps), for what a step asks of the steps around it.</summary>
        private ModelProgram? _body;

        /// <summary>
        /// A store to its owner's monster's state made on the test a CreatureCmd.Stun of its owner in the same body is made on (Flutter's IsHovering =
        /// false and Ravenous' IsRavenous = true, each beside the stun): the monster's move this turn is the stunned move.
        /// </summary>
        private bool StoredWithAStun(StoreStep store) => _body != null && _body.All().OfType<CommandStep>().Any(command => command.Command.FullName == "CreatureCmd.Stun"
            && command.Values.Count > 0 && IsOwner(command.Values[0]) && string.Equals(command.Condition?.ToString(), store.Condition?.ToString(), StringComparison.Ordinal));

        /// <summary>
        /// A CreatureCmd.Add in the same body adds the monster a store sets up ("Made.Wriggler.StartStunned": a CreatureCmd.Add(monster, ...) of a
        /// (Wriggler)ModelDb.Monster&lt;Wriggler&gt;().ToMutable()).
        /// </summary>
        private bool AddsMadeMonster(string field)
        {
            var monster = field[ProgramReader.MadeMonsterPrefix.Length..field.LastIndexOf('.')];
            return _body != null && _body.All().OfType<CommandStep>().Any(command => command.Command.FullName == "CreatureCmd.Add" && command.Values.Count > 0
                && ProgramReader.MadeMonster(command.Values[0]) == monster);
        }

        /// <summary>
        /// A property set on a power the hook makes first (Surprise's heistPower.Target, "Made.HeistPower.Target") that a PowerCmd.Apply of this AfterDeath
        /// gives a creature the death adds (AppliesToAddedCreature): that creature's starting power, read by the adapter with it. Heist's Target says whose
        /// gold its death gives back, after the fight.
        /// </summary>
        private bool SetsUpPowerForAddedCreature(string field)
        {
            var power = field[ProgramReader.MadeMonsterPrefix.Length..field.LastIndexOf('.')];
            return _hook == "AfterDeath" && _body != null && _body.All().OfType<CommandStep>().Any(command => command.Command.FullName == "PowerCmd.Apply"
                && command.Command.GenericArguments.Count == 0 && command.Values.Count > 1 && ProgramReader.MadeModel(command.Values[1]) == power && AppliesToAddedCreature(command));
        }

        /// <summary>
        /// A loop whose body applies powers to a creature the death adds (AppliesToAddedCreature) and otherwise only sets up the power it applies or keeps
        /// locals (a sum of what it gave: Surprise's totalStolen); it adds no creature itself.
        /// </summary>
        private bool SetsUpAddedCreature(LoopStep loop)
        {
            var applies = false;
            foreach (var step in loop.Body)
                switch (step)
                {
                    case CommandStep { Command.FullName: "PowerCmd.Apply" } apply when AppliesToAddedCreature(apply):
                        applies = true;
                        break;
                    case StoreStep made when made.Field.StartsWith(ProgramReader.MadeMonsterPrefix, StringComparison.Ordinal) && SetsUpPowerForAddedCreature(made.Field):
                    case DataStep local when local.Data.StartsWith(ProgramReader.LocalPrefix, StringComparison.Ordinal):
                        break;
                    default:
                        return false;
                }
            return applies;
        }

        /// <summary>
        /// A PowerCmd.Apply, in an AfterDeath, to a creature its code made (CombatState.CreateCreature) and adds in the same body (CreatureCmd.Add of that
        /// local: Surprise's Fat Gremlin, decision #458): the adapter reads it as that creature's starting power (SimAdapter.SpawnsOf, decision #346).
        /// </summary>
        private bool AppliesToAddedCreature(CommandStep apply)
        {
            if (_hook != "AfterDeath" || _body == null || SimAdapter.MadeTarget(apply) is not { } made) return false;
            return _body.All().OfType<CommandStep>().Any(command => command.Command.FullName == "CreatureCmd.Add" && command.Values.Count > 0
                && command.Values[0] is StoredValue added && ProgramReader.LocalKey(added) == made);
        }

        /// <summary>
        /// A counter loop's bound: what its test compares the counter with (i &lt; n, (decimal)i &lt; n through Decimal's operator), and whether it
        /// includes it (&lt;=); null for any other test.
        /// </summary>
        private static (ProgramValue? Bound, bool Inclusive) CounterBound(ProgramValue test) => test switch
        {
            CompareValue { Operator: Comparison.Less or Comparison.LessOrEqual } compare => (compare.Right, compare.Operator == Comparison.LessOrEqual),
            QueryValue { Type: "Decimal", Name: "op_LessThan" or "op_LessThanOrEqual", Arguments: [_, var bound] } decimalCompare => (bound, decimalCompare.Name == "op_LessThanOrEqual"),
            _ => (null, false),
        };

        /// <summary>
        /// A counter loop's bound is a local the code kept before the loop (int num2 = Math.Min(...): Poison's), converted for the compare or not ((decimal)num):
        /// its value as kept, not read again each round (decision #756).
        /// </summary>
        private static bool KeptInALocal(ProgramValue bound) =>
            bound is StoredValue || bound is QueryValue { Type: "Decimal", Name: "op_Implicit" or "op_Explicit", Arguments: [StoredValue] };

        /// <summary>The key of one of its own values a store names (a DynamicVarSet property's own key, or an indexed key as written).</summary>
        private string OwnVarKey(string named) => named.StartsWith('"') ? named.Trim('"') : KeyOfProperty(named);

        /// <summary>
        /// A change to its own data: a value bound to the play in progress (Add(cardPlay.Card, value)), or taken back for its out value
        /// (Remove(cardPlay.Card, out value)); any other is a gap.
        /// </summary>
        private HookStep Data(DataStep data)
        {
            // More on what it bound to the play in progress, under the damage's card (Rupture's playedCards[cardSource] += base.Amount): its condition holds the
            // damage's card to the bound one (ContainsKey(cardSource): HookFact.SourceBound), the only key its data keeps.
            if (data.Operation == "set_Item" && data.Values is [var sourceKey, ArithmeticValue { Operator: "add", Left: QueryValue { Name: "Item" or "get_Item", Arguments: [var readKey] }, Right: var added }]
                && IsSourceCard(Unstored(sourceKey)) && IsSourceCard(Unstored(readKey)))
                return new BindAddStep(Value(added));
            // The power told kept in a list of powers one of its own properties holds (decision #494: Unsettling Lamp's DoubledPowers.Add(power)): its class
            // counted in that list, what a test of the list's classes reads (KeptTemporaryApplies).
            if (data is { Operation: "Add", Values: [var keptPower] } && IsPowerTold(Unstored(keptPower)) && KeptPowerList(data.Data) is { } powerList)
                return new KeepPowerStep(powerList, Array.Empty<string>());
            // A set of whole numbers of its own (decision #763: the melody completions Lullaby and Conductor's Baton paid): a number added (Lullaby's
            // AfterApplied), or every one taken out (their Clear as their owner's turn starts: a store of the empty set).
            if (NumberSetField(data.Data) is { } numberSet)
                return data switch
                {
                    { Operation: "Add", Values: [var addedNumber] } => new KeepNumberStep(new HookKeptAdd(numberSet, Value(addedNumber))),
                    { Operation: "Clear", Values.Count: 0 } => new StoreFieldStep(numberSet, new HookConstant(0m)),
                    _ => throw new Gap(ReaderCapability.OwnData, $"gap: changes its own set of numbers ({data.Data}.{data.Operation})"),
                };
            if (data.Values.Count == 0 || !IsPlayCard(data.Values[0])) throw new Gap(ReaderCapability.OwnData, $"gap: changes its own data ({data.Data}.{data.Operation}) by {(data.Values.Count > 0 ? data.Values[0] : "nothing")}");
            OneListBindsPlays();
            return data.Operation switch
            {
                "Add" when data.Values.Count == 2 => new BindStep(Value(data.Values[1])),
                // The card played kept in a list of the cards in play (Encore's cardsBeingPlayed.Add(cardPlay.Card)): the play bound, its amount 1
                // (decision #713).
                "Add" when data.Values.Count == 1 => new BindStep(new HookConstant(1m)),
                "Remove" => new UnbindStep(),
                _ => throw new Gap(ReaderCapability.OwnData, $"gap: changes its own data ({data.Data}.{data.Operation})"),
            };
        }

        /// <summary>
        /// Its own data's list <paramref name="list"/> holds the cards being played: its BeforeCardPlayed adds the card played to it (Encore's
        /// cardsBeingPlayed.Add(cardPlay.Card), a BindStep), so its count is the plays in progress it has bound.
        /// </summary>
        private bool BindsPlaysInto(string list)
        {
            OneListBindsPlays();
            if (_type.GetMethod(nameof(HookName.BeforeCardPlayed), Declared) == null) return false;
            ModelProgram before;
            try { before = ProgramReader.Read(_type, _read, nameof(HookName.BeforeCardPlayed)); }
            catch (Exception) { return false; }
            return before.All().OfType<DataStep>().Any(step => step is { Operation: "Add", Values: [var added] } && step.Data == list && IsPlayCard(added));
        }

        /// <summary>
        /// The simulator keeps what a model binds to a play in progress under the model and the play alone (ReadModel.BoundKey: decision #267), and counts
        /// its plays bound over all of them (HookFact.BoundCount: decision #713), so a class whose code binds plays into two of its own collections would have
        /// them mixed. None does on either branch (round 186); one that does is a gap, named, rather than a count of both (decision #716). Read once a class:
        /// every method it declares, each collection its code adds a card played to, sets under it or takes it from (a DataStep whose first value is the
        /// play's card).
        /// </summary>
        private void OneListBindsPlays()
        {
            _playBindingLists ??= PlayBindingLists();
            if (_playBindingLists.Count > 1)
                throw new Gap(ReaderCapability.OwnData, $"gap: binds the plays in progress into {_playBindingLists.Count} of its own collections ({string.Join(", ", _playBindingLists)}), which the simulator keeps as one");
        }

        private IReadOnlyList<string>? _playBindingLists;

        private List<string> PlayBindingLists()
        {
            var lists = new SortedSet<string>(StringComparer.Ordinal);
            // Each body read as its own hook: which value is the card played or the damage's card depends on the hook (IsPlayCard, IsSourceCard).
            var reading = _hook;
            try
            {
                foreach (var method in _type.GetMethods(Declared).Where(method => !method.IsSpecialName).Select(method => method.Name).Distinct(StringComparer.Ordinal))
                {
                    ModelProgram program;
                    try { program = ProgramReader.Read(_type, _read, method); }
                    catch (Exception) { continue; }
                    _hook = method;
                    foreach (var data in program.All().OfType<DataStep>())
                        if (data.Values.Count > 0 && (IsPlayCard(data.Values[0]) || IsSourceCard(data.Values[0]))) lists.Add(data.Data);
                }
            }
            finally { _hook = reading; }
            return lists.ToList();
        }

        /// <summary>
        /// Its own data's Remove(cardPlay.Card, out value), or a list's Remove(cardPlay.Card) tested (Encore's cardsBeingPlayed, decision #713): what it
        /// bound to the play in progress, taken.
        /// </summary>
        private bool IsTakeBound(ProgramValue value) =>
            value is QueryValue { Name: "Remove", Of: QueryValue { Of: { } dataOf }, Arguments: { Count: 1 or 2 } arguments } && ProgramReader.IsOwnData(dataOf) && IsPlayCard(arguments[0]);

        // ---- commands

        private HookStep? Command(CommandStep command)
        {
            var member = command.Command;
            var types = member.ParameterTypes;
            var values = command.Values;
            // A hook the code tells itself: the list a kill went over, its kill's step's (KillEachStep.Tells); any other is a gap.
            if (ProgramReader.IsHookTold(member))
                return _told.Contains(command) ? null : throw new Gap(ReaderCapability.CommandNotTranslated, $"gap: tells {member.FullName} itself");
            // A command that changes nothing a simulation follows (MonsterModel.OnDieToDoom: a monster's looks as Doom kills it).
            if (SimAdapter.CommandsOutsideTheFight.ContainsKey(member.FullName)) return null;
            // A power applied to a creature its owner's death makes before adding it (Surprise's Heist on its Fat Gremlin, decision #458): how that creature
            // joins, which the adapter reads with it (SimAdapter.SpawnsOf: its starting powers), so no step here.
            if (member.FullName == "PowerCmd.Apply" && AppliesToAddedCreature(command)) return null;
            switch (member.FullName)
            {
                case "CreatureCmd.GainBlock":
                {
                    // Block for a loop's player (each.Creature: Frost's for each other player with Hibernate).
                    if (CreatureOf(values[0]) is { Who: HookWho.Each, PetOwner: false } && types[1] != "BlockVar")
                        return new GainBlockStep(Value(values[1]), Value(values[2])) { To = HookTarget.Each };
                    if (!IsOwner(values[0])) throw new Gap(Other(values[0]), $"gap: block for {values[0]}");
                    if (types[1] == "BlockVar")
                    {
                        var key = VarKey(values[1]) ?? throw new Gap(ReaderCapabilities.OfValue(values[1]), $"gap: block of {values[1]}");
                        return new GainBlockStep(Var(key), Var(key + ".Props"));
                    }
                    return new GainBlockStep(Value(values[1]), Value(values[2]));
                }
                // CreatureCmd.LoseBlock(choiceContext, target, amount, remover) of its owner (Burrowed's as it goes), by its owner or no one.
                case "CreatureCmd.LoseBlock":
                {
                    var targetAt = IndexOf(types, "Creature");
                    var amountAt = IndexOf(types, "Decimal");
                    var removerAt = IndexOf(types, from: amountAt + 1, "Creature");
                    if (targetAt < 0 || amountAt < 0 || removerAt < 0) throw new Gap(ReaderCapability.CommandNotTranslated, $"gap: block loss overload {string.Join(",", types)}");
                    // The creature whose block was kept (AfterPreventingBlockClear's creature: Sturdy Clamp's down to 10, decision #706).
                    var ofTarget = _hook == nameof(HookName.AfterPreventingBlockClear) && Unstored(values[targetAt]) is NamedValue { Name: "creature" } or ParameterValue { Name: "creature" };
                    if (!ofTarget && !IsOwner(values[targetAt])) throw new Gap(Other(values[targetAt]), $"gap: a block loss for {values[targetAt]}");
                    var byOwner = IsOwner(values[removerAt]);
                    if (!byOwner && values[removerAt] is not NullValue) throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: a block loss by {values[removerAt]}");
                    return new LoseBlockStep(Value(values[amountAt])) { ByOwner = byOwner, OfTarget = ofTarget };
                }
                // A player's max HP lost (Paper Cuts' on the hit's target): CreatureCmd.LoseMaxHp(choiceContext, creature, amount, cardSource), no card.
                case "CreatureCmd.LoseMaxHp":
                {
                    var targetAt = IndexOf(types, "Creature");
                    var amountAt = IndexOf(types, "Decimal");
                    if (targetAt < 0 || amountAt < 0) throw new Gap(ReaderCapability.CommandNotTranslated, $"gap: max HP loss overload {string.Join(",", types)}");
                    if (IndexOf(types, "CardModel") is var cardAt and >= 0 && values[cardAt] is not NullValue) throw new Gap(ReaderCapability.CommandNotTranslated, "gap: a max HP loss from a card");
                    var lost = Targets(values[targetAt]);
                    if (lost is not (HookTarget.HitTarget or HookTarget.Owner)) throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: max HP lost by {values[targetAt]}");
                    return new LoseMaxHpStep(lost, Value(values[amountAt]));
                }
                case "CreatureCmd.Damage":
                {
                    var targetAt = IndexOf(types, "Creature", "IEnumerable`1");
                    var amountAt = IndexOf(types, "Decimal", "DamageVar");
                    if (targetAt < 0 || amountAt < 0) throw new Gap(ReaderCapability.CommandNotTranslated, $"gap: damage overload {string.Join(",", types)}");
                    var dealerAt = IndexOf(types, from: amountAt + 1, "Creature");
                    HookValue amount, props;
                    if (types[amountAt] == "DamageVar")
                    {
                        var key = VarKey(values[amountAt]) ?? throw new Gap(ReaderCapabilities.OfValue(values[amountAt]), $"gap: damage of {values[amountAt]}");
                        (amount, props) = (Var(key), Var(key + ".Props"));
                    }
                    else (amount, props) = (Value(values[amountAt]), Value(values[amountAt + 1]));
                    // A card's own damage from itself (Regret's OnTurnEndInHand: CreatureCmd.Damage(ctx, base.Owner.Creature, CardsInHand, props, this, null)):
                    // with no dealer given, its dealer is the card's owner (the overload's cardSource?.Owner.Creature), its card the copy. Only to its owner.
                    // An enchantment's damage from its own card (Corrupted's OnPlay: CreatureCmd.Damage(ctx, base.Card.Owner.Creature, 2m, props, base.Card,
                    // cardPlay)) is the same: its dealer the card's owner, its card the one played (decision #507).
                    var sourceAt = IndexOf(types, from: amountAt + 1, "CardModel");
                    if (sourceAt >= 0 && (_kind == ModelKind.Card && values[sourceAt] is NamedValue { Name: "this" } || _kind == ModelKind.Enchantment && IsModelCard(values[sourceAt])))
                    {
                        if (!IsOwner(values[targetAt])) throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: a card's damage to {values[targetAt]}");
                        if (dealerAt >= 0 && !IsOwner(values[dealerAt])) throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: a card's damage dealt by {values[dealerAt]}");
                        return new DamageStep(HookTarget.Owner, amount, props) { FromThisCard = true };
                    }
                    // Any other card as the damage's source (a power's or a relic's CreatureCmd.Damage(ctx, target, amount, props, cardSource, cardPlay): none
                    // in either branch today) deals it by that card's owner (the overload's cardSource?.Owner.Creature) and is that card's damage, which no
                    // step follows: a gap, never read as having no dealer (decision #507).
                    if (sourceAt >= 0 && values[sourceAt] is not NullValue)
                        throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: damage from the card {values[sourceAt]}, dealt by its owner");
                    var noDealer = dealerAt < 0 || values[dealerAt] is NullValue;
                    if (!noDealer && !IsOwner(values[dealerAt])) throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: damage dealt by {values[dealerAt]}");
                    // Damage the simulator's procs deal: to every hittable enemy, a roll over them, the creature a power landed on, or its owner.
                    var damaged = Targets(values[targetAt]);
                    if (damaged is not (HookTarget.AllEnemies or HookTarget.RandomEnemy or HookTarget.GivenElseRandom or HookTarget.PowerOwner or HookTarget.Owner or HookTarget.WeakestEnemy or HookTarget.EvokeTargets or HookTarget.Each or HookTarget.LivingPlayers or HookTarget.PlayOwner or HookTarget.Dealer))
                        throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: damage to {values[targetAt]}");
                    return new DamageStep(damaged, amount, props) { NoDealer = noDealer, InScreenOrder = command.FromTestMode && damaged == HookTarget.AllEnemies };
                }
                // A card's own copy moving itself into its owner's hand (decision #549: CardPileCmd.Add(this, PileType.Hand), Make It So's, Right Hand Hand's,
                // Whistling Arrows'): the copy the hook runs for (ReturnToHandStep). Another card, another pile or a position given is a gap.
                case "CardPileCmd.Add" when _kind == ModelKind.Card && values.Count >= 2 && values[0] is NamedValue { Name: "this" }:
                {
                    if (values[1] is not ConstantValue toPile || EnumName(_game, "PileType", toPile.Value) != "Hand")
                        throw new Gap(ReaderCapability.CardChanged, $"gap: moves itself to {values[1]}");
                    if (values.Count > 2 && !values.Skip(2).All(rest => rest is ConstantValue or NullValue))
                        throw new Gap(ReaderCapability.CardChanged, "gap: moves itself with more than its pile given");
                    return new ReturnToHandStep();
                }
                // A card's own copy playing itself (decision #553: Howl from Beyond's CardCmd.AutoPlay(choiceContext, this, null)): the copy the hook runs for,
                // with no target given and the command's defaults (AutoPlayType.Default, its X captured). Another card, a target or another way is a gap.
                // The card a draw hook is told of, the same way (decision #718: Hellraiser's AfterCardDrawnEarly CardCmd.AutoPlay(choiceContext, card, null)): it
                // plays from its owner's hand with the play its draw profile carries (AutoPlayDrawnStep).
                case "CardCmd.AutoPlay" when _kind == ModelKind.Card || IsDrawHook(_hook):
                {
                    var cardAt = IndexOf(types, "CardModel");
                    var targetAt = IndexOf(types, "Creature");
                    var drawnCard = _kind != ModelKind.Card && cardAt >= 0 && IsEventCard(Unstored(values[cardAt]));
                    if (cardAt < 0 || values[cardAt] is not NamedValue { Name: "this" } && !drawnCard) throw new Gap(ReaderCapability.CardChanged, $"gap: auto-plays {(cardAt < 0 ? "a card" : values[cardAt])}");
                    AutoPlayedAsDefault(values, types, cardAt, targetAt);
                    return drawnCard ? new AutoPlayDrawnStep() : new AutoPlayItselfStep();
                }
                // A random card of its owner's hand among those a filter lets through, played as their turn's auto-play phase starts (decision #756: Stampede's
                // CardCmd.AutoPlay(choiceContext, NextItem(the hand's Attacks that aren't Unplayable), null), Simpleton's of NextItem(the first group of the
                // hand's playable cards grouped by live cost, an X cost last, ordered by that cost)): AutoPlayFromHandStep, with no target given and the
                // command's defaults. Any other card, filter or order is a gap.
                case "CardCmd.AutoPlay" when _hook == nameof(HookName.AfterAutoPostPlayPhaseEntered):
                {
                    var cardAt = IndexOf(types, "CardModel");
                    if (cardAt < 0 || OwnersHandPick(values[cardAt]) is not { } pick) throw new Gap(ReaderCapability.CardChanged, $"gap: auto-plays {(cardAt < 0 ? "a card" : values[cardAt])}");
                    AutoPlayedAsDefault(values, types, cardAt, IndexOf(types, "Creature"));
                    return new AutoPlayFromHandStep(pick.AttacksOnly, pick.Cheapest);
                }
                // A copy of the card of the last play a question to the fight's log finds, played as their next turn's auto-play phase starts (decision #910: History
                // Course's CardCmd.AutoPlay(choiceContext, CardPlaysFinished.LastOrDefault(...)?.CardPlay.Card.CreateDupe(player), null)), with no target given and the
                // command's defaults. Any other card is a gap.
                case "CardCmd.AutoPlay" when _hook == nameof(HookName.AfterAutoPrePlayPhaseEntered):
                {
                    var cardAt = IndexOf(types, "CardModel");
                    if (cardAt < 0 || CopyOfLastPlayed(values[cardAt], command.Condition) is not { } query) throw new Gap(ReaderCapability.CardChanged, $"gap: auto-plays {(cardAt < 0 ? "a card" : values[cardAt])}");
                    AutoPlayedAsDefault(values, types, cardAt, IndexOf(types, "Creature"));
                    return new AutoPlayLastPlayedStep(query);
                }
                // A copy of the card played made into its owner's hand (MusicBox's cardPlay.Card.CreateClone(), its keywords applied to the copy first):
                // a card made, its facts the card played's with those keywords (MakeCopyStep). Any other card made is a gap.
                case "CardPileCmd.AddGeneratedCardToCombat":
                {
                    var pileAt = IndexOf(types, "PileType");
                    var creatorAt = IndexOf(types, "Player");
                    // A copy of a card event's card (AfterCardExhausted's card.CreateClone(): Burning Sticks'), the keywords it has kept.
                    var ofEventCard = values.Count > 0 && Unstored(values[0]) is QueryValue { Name: "CreateClone", Of: { } eventCloned } && IsEventCard(eventCloned) && _hook != "AfterCardPlayed";
                    // A card of a class its code names (CombatState.CreateCard<T>(player)) into a draw pile at a random spot: Biiig Hug's Soot, Personal Hive's Dazed.
                    if (values.Count > 0 && MadeOfAClass(values[0]) is { } created) return MakeIntoDraw(created, values, types);
                    // The first card of a factory's roll made into its owner's hand where it isn't null (Creative AI's FirstOrDefault(GetDistinctForCombat(player,
                    // its character's Powers, 1, rng)), if (cardModel != null)): one card of the pool, made where the pool is sure to hold one (decision #688).
                    if (FirstOfRollMadeInHand(command) is { } first) return first;
                    if (values.Count == 0 || !IsCopyOfPlayCard(values[0]) && !ofEventCard) throw new Gap(ReaderCapability.CardMade, $"gap: makes {(values.Count > 0 ? values[0] : "nothing")}");
                    if (pileAt < 0 || values[pileAt] is not ConstantValue pile || EnumName(_game, "PileType", pile.Value) != "Hand") throw new Gap(ReaderCapability.CardMade, "gap: a card made into another pile");
                    if (creatorAt < 0 || !IsOwner(values[creatorAt])) throw new Gap(ReaderCapability.CommandOnAnotherCreature, "gap: a card made for someone else");
                    var keywords = _copyKeywords.TryGetValue(values[0].ToString(), out var applied) ? applied : new List<string>();
                    if (keywords.Any(keyword => keyword != "Ethereal")) throw new Gap(ReaderCapability.CardChanged, $"gap: the keywords {string.Join(", ", keywords)} on a card made");
                    return new MakeCopyStep(Ethereal: keywords.Contains("Ethereal"), OfEventCard: ofEventCard);
                }
                // A factory's roll of a pool made into its owner's hand (CardPileCmd.AddGeneratedCardsToCombat(CardFactory.GetDistinctForCombat(owner, the pool,
                // n, rng), PileType.Hand, owner): Spectrum Shift's colorless cards, Hello World's commons, Orange Dough's): MakeRandomInHandStep with the
                // pool its code reads (decision #686). Any other list of cards made is a gap, as before.
                case "CardPileCmd.AddGeneratedCardsToCombat" when RollMadeInHand(command) is { } rolled:
                    return rolled;
                // An array the code filled element by element with the first cards of rolls, each given Ethereal (Call of the Void's, decision #691): each
                // card is made in its round, its keyword step's (KeywordOnARollFilledIntoTheHand), so no step here; only where every fill of it was read so.
                // A number of cards of a class a helper of that class makes (Soul.Create(player, count, state): decision #903, Soulbound's Souls), into a
                // draw pile at random spots, each through AddGeneratedCardToCombat's own steps in turn.
                case "CardPileCmd.AddGeneratedCardsToCombat" when values.Count > 0 && Unstored(values[0]) is QueryValue { Name: "Create", Type: var helped, Arguments: [var madeFor, var howMany, ..] } helper
                    && helper.Of == null && GameClasses.Named(_type.Assembly, helped).Any(candidate => Derives(candidate, "CardModel")):
                    return MakeIntoDraw(new QueryValue("CombatState", "CreateCard", null, new[] { madeFor }, helped) { GenericArguments = new[] { helped } }, values, types) is MakeIntoDrawStep several
                        ? several with { Count = Value(howMany) } : throw new Gap(ReaderCapability.CardMade, $"gap: makes {values[0]}");
                case "CardPileCmd.AddGeneratedCardsToCombat" when IsArrayMadeIntoTheHand(command) && FillsReadAsMade():
                    return null;
                // A list the code made and a counter loop filled with cards of a class it names, made into its owner's hand (Ennui's Sadness, Infinite Blades'
                // Shivs, decision #870): the loop's step makes them (ListFilled), so no step here.
                case "CardPileCmd.AddGeneratedCardsToCombat" when ListMadeIntoTheHand() == command:
                    return null;
                // Cards of a class its code names made into a creature's player's hand (CardPileCmd.AddToCombatAndPreview<T>(target, PileType.Hand,
                // count, creator): Withering Presence's Wither into the hand of the player who played the card), each through AddGeneratedCardToCombat.
                // The overload over a list of creatures, another pile, or a creator other than its owner or no one, is a gap.
                case "CardPileCmd.AddToCombatAndPreview":
                {
                    var targetAt = IndexOf(types, "Creature");
                    var pileAt = IndexOf(types, "PileType");
                    var countAt = IndexOf(types, "Int32");
                    var creatorAt = IndexOf(types, "Player");
                    if (member.GenericArguments.Count != 1 || targetAt < 0 || pileAt < 0 || countAt < 0 || creatorAt < 0)
                        throw new Gap(ReaderCapability.CardMade, $"gap: a card made into piles by the overload {string.Join(",", types)}");
                    var card = member.GenericArguments[0];
                    if (values[pileAt] is not ConstantValue pile || EnumName(_game, "PileType", pile.Value) != "Hand")
                        throw new Gap(ReaderCapability.CardMade, $"gap: a {card} made into another pile");
                    var byOwner = IsOwner(values[creatorAt]);
                    if (!byOwner && values[creatorAt] is not NullValue) throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: a {card} made by {values[creatorAt]}");
                    var (madeType, madeTags) = MadeCardFacts(card);
                    return new MakeIntoHandStep(card, madeType, madeTags, PlayerIdOf(values[targetAt]), Value(values[countAt]), byOwner);
                }
                case "CardPileCmd.Draw":
                {
                    var playerAt = IndexOf(types, "Player");
                    if (playerAt < 0 || !IsOwner(values[playerAt]) && !IsOwnersEventPlayer(values[playerAt], command.Condition))
                        throw new Gap(ReaderCapability.CommandOnAnotherCreature, "gap: a draw for someone else");
                    var countAt = IndexOf(types, "Decimal");
                    return new DrawStep(countAt < 0 ? new HookConstant(1m) : Value(values[countAt]));
                }
                // Cards played from the top of the owner's draw pile (CardPileCmd.AutoPlayFromDrawPile(choiceContext, player, count, CardPilePosition.Top,
                // forceExhaust): Lost Lute's). Another position (a random card) or a card changed first (the overload with a cardModification) is a gap.
                case "CardPileCmd.AutoPlayFromDrawPile":
                {
                    var playerAt = IndexOf(types, "Player");
                    var countAt = IndexOf(types, "Int32");
                    var positionAt = IndexOf(types, "CardPilePosition");
                    var exhaustAt = IndexOf(types, "Boolean");
                    if (playerAt < 0 || !IsOwner(values[playerAt])) throw new Gap(ReaderCapability.CommandOnAnotherCreature, "gap: cards auto-played from someone else's draw pile");
                    if (countAt < 0 || positionAt < 0 || exhaustAt < 0 || types.Any(type => type.StartsWith("Action", StringComparison.Ordinal)))
                        throw new Gap(ReaderCapabilities.OfCommand(command.Command.FullName), $"gap: auto-play overload {string.Join(",", types)}");
                    if (values[positionAt] is not ConstantValue position || EnumName(_game, "CardPilePosition", position.Value) != "Top")
                        throw new Gap(ReaderCapabilities.OfCommand(command.Command.FullName), $"gap: cards auto-played from {values[positionAt]} of the draw pile");
                    if (values[exhaustAt] is not ConstantValue exhaust) throw new Gap(ReaderCapabilities.OfCommand(command.Command.FullName), $"gap: auto-played cards exhausted on {values[exhaustAt]}");
                    return new AutoPlayFromDrawStep(Value(values[countAt]), ForceExhaust: Convert.ToInt64(exhaust.Value, System.Globalization.CultureInfo.InvariantCulture) != 0);
                }
                case "CreatureCmd.Heal":
                {
                    // The creature whose death it held back (AfterPreventingDeath's creature: Lizard Tail's heal from 0, decision #715).
                    var ofTarget = _hook == nameof(HookName.AfterPreventingDeath) && Unstored(values[0]) is NamedValue { Name: "creature" } or ParameterValue { Name: "creature" };
                    if (!ofTarget && !IsOwner(values[0])) throw new Gap(Other(values[0]), $"gap: a heal for {values[0]}");
                    return new HealStep(Value(values[1])) { OfTarget = ofTarget };
                }
                case "CreatureCmd.GainMaxHp":
                    if (!IsOwner(values[0])) throw new Gap(Other(values[0]), $"gap: max HP for {values[0]}");
                    return new GainMaxHpStep(Value(values[1]));
                // OstyCmd.Summon(choiceContext, summoner, amount, source) for its owner, the player who played the card, or the hit's dealer's player.
                case "OstyCmd.Summon":
                {
                    var summonerAt = IndexOf(types, "Player");
                    var amountAt = IndexOf(types, "Decimal");
                    if (summonerAt < 0 || amountAt < 0) throw new Gap(ReaderCapability.Osty, $"gap: summon overload {string.Join(",", types)}");
                    var summoner = Unstored(values[summonerAt]);
                    var amount = Value(values[amountAt]);
                    if (IsOwner(summoner)) return new SummonStep(HookTarget.Owner, amount);
                    if (summoner is QueryValue { Name: "Owner", Of: { } card } && IsPlayCard(card)) return new SummonStep(HookTarget.PlayOwner, amount);
                    if (summoner is QueryValue { Name: "PetOwner", Of: { } pet } && IsDealer(pet) && DamageHooks.Contains(_hook)) return new SummonStep(HookTarget.Dealer, amount) { PetOwner = true };
                    throw new Gap(ReaderCapability.Osty, $"gap: a summon for {summoner}");
                }
                // Its owner stunned (CreatureCmd.Stun(base.Owner, stunMove, nextMoveId)): the stunned move's code is the delegate it's given (the reader
                // reads a delegate's code: its commands are the command's Inner), run as its owner acts in the enemy turn: its own monster's method
                // (Slumbering Beetle's WakeUpMove: its base.Creature its owner) translated on its owner (StunStep.Move). The next move's id it's given (a
                // constant: Asleep's "SLASH_MOVE") is the move it rolls after the stunned one (decision #307); one its monster keeps (Shriek's, Plow's) is read
                // with the creature, one that follows its last move (Flutter's) goes on from there, and any other is a gap (decision #930). None given: its last move again.
                case "CreatureCmd.Stun":
                {
                    if (!IsOwner(values[0])) throw new Gap(Other(values[0]), $"gap: stuns {values[0]}");
                    // The stunned move it's given is code the reader read (a lambda or a method: one that calls a command is the command's Inner).
                    if (IndexOf(types, "Func`2") is var moveAt and >= 0 && (moveAt >= values.Count || values[moveAt] is not LambdaValue))
                        throw new Gap(ReaderCapability.MonsterStateSet, $"gap: a stunned move the reader doesn't read ({(moveAt < values.Count ? values[moveAt] : "none")})");
                    var nextAt = IndexOf(types, "String");
                    var next = nextAt >= 0 && nextAt < values.Count && Unstored(values[nextAt]) is NamedValue { Name: ['"', .., '"'] named } ? named.Trim('"') : null;
                    // A move state its owner's monster keeps (Shriek's ((TerrorEel)base.Owner.Monster).TerrorState.StateId, decision #571): its id is read
                    // with the creature (SimMoveRules.States).
                    var nextOf = next == null && nextAt >= 0 && nextAt < values.Count ? MonsterStateId(values[nextAt]) : null;
                    var followsLast = false;
                    if (next == null && nextOf == null && nextAt >= 0 && nextAt < values.Count && Unstored(values[nextAt]) is not NullValue && !(followsLast = FollowsItsLastMove(values[nextAt])))
                        throw new Gap(ReaderCapability.StunOrKill, $"gap: a stun whose next move is {values[nextAt]}");
                    List<HookStep>? move = null;
                    if (command.Inner.Count > 0)
                    {
                        // Its code's this, a method of its owner's monster: that monster (base.Creature is its owner).
                        var monster = new QueryValue("Creature", "Monster", Unstored(values[0]), Array.Empty<ProgramValue>(), "MonsterModel") { IsProperty = true };
                        move = command.Inner.Select(inner => ProgramReader.BoundStep(inner, part => part is NamedValue { Name: "this" } ? monster : null)).SelectMany(Step).ToList();
                        if (move.Any(step => step is not (RemovePowerStep or ApplyPowerStep or GainBlockStep or MonsterStateStep)))
                            throw new Gap(ReaderCapability.StunOrKill, "gap: a stunned move that does more than change its own powers, block or state");
                    }
                    return new StunStep { NextMove = next, NextMoveOf = nextOf, NextFollowsLast = followsLast, Move = move is { Count: > 0 } ? move : null };
                }
                // Its owner killed (CreatureCmd.Kill(base.Owner, force): The Gambit's). Force a constant (false: a death prevention may hold it back).
                case "CreatureCmd.Kill":
                {
                    if (values.Count == 0 || !IsOwner(values[0])) throw new Gap(Other(values.Count > 0 ? values[0] : NullValue.Instance), $"gap: kills {(values.Count > 0 ? values[0] : "nothing")}");
                    var forceAt = IndexOf(types, "Boolean");
                    if (forceAt >= 0 && (forceAt >= values.Count || values[forceAt] is not ConstantValue)) throw new Gap(ReaderCapability.StunOrKill, $"gap: a kill's force the reader can't follow ({(forceAt < values.Count ? values[forceAt] : "none")})");
                    if (IndexOf(types, "CardModel") >= 0) throw new Gap(ReaderCapability.StunOrKill, "gap: a kill by a card");
                    return new KillStep(Forced: forceAt >= 0 && values[forceAt] is ConstantValue { Value: not 0 });
                }
                // Its owner leaving the fight (CreatureCmd.Escape(base.Owner): Battleworn Dummy's time limit run out, decision #623).
                case "CreatureCmd.Escape":
                    if (values.Count == 0 || !IsOwner(values[0])) throw new Gap(Other(values.Count > 0 ? values[0] : NullValue.Instance), $"gap: escapes {(values.Count > 0 ? values[0] : "nothing")}");
                    return new EscapeStep();
                case "PlayerCmd.GainEnergy":
                    // Energy for a loop's player (item.Player over the owner's living players: Compost's), each in turn.
                    if (CreatureOf(values[1]) is { Who: HookWho.Each, PetOwner: false }) return new GainEnergyStep(Value(values[0])) { To = HookTarget.Each };
                    // The hook's player where every way to it tested they're its owner (Energy Next Turn's and Radiance's player == base.Owner.Player, decision #870): its owner.
                    if (!IsOwner(values[1]) && !IsHookPlayerAsOwner(values[1], command.Condition)) throw new Gap(ReaderCapability.CommandOnAnotherCreature, "gap: energy for someone else");
                    return new GainEnergyStep(Value(values[0]));
                case "PlayerCmd.LoseEnergy":
                    // Energy off its owner (decision #500): Void's as it's drawn, Bread's and Amnesia's as their owner's turn starts.
                    if (!IsOwner(values[1])) throw new Gap(ReaderCapability.CommandOnAnotherCreature, "gap: energy lost by someone else");
                    return new LoseEnergyStep(Value(values[0]));
                case "PlayerCmd.GainStars":
                    // The hook's player where every way to it tested they're its owner (Star Next Turn's player == base.Owner.Player, decision #870): its owner.
                    if (!IsOwner(values[1]) && !IsHookPlayerAsOwner(values[1], command.Condition)) throw new Gap(ReaderCapability.Stars, "gap: stars for someone else");
                    return new GainStarsStep(Value(values[0]));
                case "PowerCmd.Apply":
                {
                    var power = member.GenericArguments.Single();
                    var targetAt = IndexOf(types, "Creature", "IEnumerable`1");
                    var amountAt = IndexOf(types, "Decimal");
                    var applierAt = IndexOf(types, from: amountAt + 1, "Creature");
                    // Its applier: its owner, the applier the power keeps (base.Applier), or no one (null).
                    HookCreature? applier = applierAt < 0 ? throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: {power} applied by someone else")
                        : IsOwner(values[applierAt]) || IsHookPlayerAsOwner(values[applierAt], command.Condition) ? null
                        : IsApplier(values[applierAt]) ? new HookCreature(HookWho.Applier)
                        : values[applierAt] is NullValue ? new HookCreature(HookWho.NoOne)
                        : throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: {power} applied by someone else");
                    var amount = Value(values[amountAt]);
                    // A random hittable enemy (Rng.CombatTargets.NextItem(HittableEnemies): Countdown's Doom, decision #646) is a branch per target.
                    if (PowerTarget(values[targetAt], command.Condition) is not (HookTarget.Owner or HookTarget.PowerOwner or HookTarget.AllEnemies or HookTarget.RandomEnemy or HookTarget.HitTarget or HookTarget.PlayTarget or HookTarget.PlayOwner or HookTarget.LivingOpponents or HookTarget.Added or HookTarget.Each or HookTarget.Applier)) throw new Gap(Other(values[targetAt]), $"gap: {power} on {values[targetAt]}");
                    // A temporary stat power (Helical Dart's; read from its code, decision #620) lands as the stat its BeforeApplied applies, by its
                    // sign (its class's IsPositive), as the card programs land it (SimAdapter.PowersFrom).
                    if (TemporaryOf(power) is { } underlying)
                    {
                        // Its sign is its own class's IsPositive (TemporaryStrengthPower.Type asks it: MonarchsGazeStrengthDownPower's is false).
                        var negative = !IsPositive(power) || LandsAsDebuff(power, amount);
                        // The power itself kept by the stat that landed, so its own AfterSideTurnEnd gives it back (decision #496).
                        return new ApplyPowerStep(underlying, PowerTarget(values[targetAt], command.Condition), negative ? new HookMath(HookOperation.Multiply, amount, new HookConstant(-1m)) : amount)
                        {
                            Debuff = negative, By = applier, Temporary = power,
                        };
                    }
                    return new ApplyPowerStep(power, PowerTarget(values[targetAt], command.Condition), amount)
                    {
                        Debuff = LandsAsDebuff(power, amount), By = applier,
                    };
                }
                case "OrbCmd.Channel":
                {
                    var playerAt = IndexOf(types, "Player");
                    if (playerAt < 0 || !IsOwner(values[playerAt])) throw new Gap(ReaderCapability.CommandOnAnotherCreature, "gap: an orb channeled for someone else");
                    // An orb made first and given to it (OrbModel.GetRandomOrb(rng).ToMutable(), kept in a local or not: Trash to Treasure's, decision #480):
                    // a random orb, a branch per orb it can be (SimEngine.ChannelKind); the roll itself is never read. Any other made orb is a gap.
                    if (member.GenericArguments.Count == 0)
                    {
                        var orbAt = IndexOf(types, "OrbModel");
                        return orbAt >= 0 && IsRandomOrb(values[orbAt]) ? new ChannelStep(OrbKind.Random) : throw new Gap(ReaderCapability.Orbs, "gap: an orb made first");
                    }
                    var orb = member.GenericArguments[0];
                    return EnumNames.TryParse<OrbKind>(orb.EndsWith("Orb", StringComparison.Ordinal) ? orb[..^3] : orb, out var kind) && kind is not (OrbKind.Unknown or OrbKind.Random)
                        ? new ChannelStep(kind) : throw new Gap(ReaderCapability.Orbs, $"gap: channels a {orb}");
                }
                // OrbCmd.Passive(choiceContext, orb, target, countAffectedByHooks) of its owner's front orb with no target, the trigger-count hooks left out
                // (Loop's: player.PlayerCombatState.OrbQueue.Orbs[0], the hook's player tested as its owner on every way to it: decision #587): that orb's
                // Passive, as its code reads (OrbPassiveStep). Another orb, a target, or the hooks' count is a gap here (a loop over every orb: the LoopStep case).
                case "OrbCmd.Passive":
                {
                    var orbAt = IndexOf(types, "OrbModel");
                    var targetAt = IndexOf(types, "Creature");
                    var hooksAt = IndexOf(types, "Boolean");
                    if (orbAt < 0 || orbAt >= values.Count || !IsOwnersFrontOrb(values[orbAt]) && !IsEventPlayersFrontOrb(values[orbAt], command.Condition))
                        throw new Gap(ReaderCapability.Orbs, $"gap: the passive of {(orbAt >= 0 && orbAt < values.Count ? values[orbAt] : "no orb")}, not its owner's front orb");
                    if (targetAt >= 0 && targetAt < values.Count && values[targetAt] is not NullValue) throw new Gap(ReaderCapability.Orbs, $"gap: an orb's passive at {values[targetAt]}");
                    if (hooksAt >= 0 && hooksAt < values.Count && values[hooksAt] is not ConstantValue { Value: 0 }) throw new Gap(ReaderCapability.Orbs, "gap: an orb's passive counted by the trigger-count hooks");
                    return new OrbPassiveStep();
                }
                // OrbCmd.EvokeLast(choiceContext, player, dequeue): its owner's last orb evoked and dequeued (Consuming Shadow's); one kept in its slot is a gap.
                // this.SetAmount(amount) of a power (decision #574): its amount set, no hook told.
                case "PowerModel.SetAmount":
                    if (_kind != ModelKind.Power || values.Count == 0) throw new Gap(ReaderCapability.PowerAmountChanged, "gap: SetAmount of no power");
                    return new SetAmountStep(Value(values[0]));
                case "OrbCmd.EvokeLast":
                {
                    var playerAt = IndexOf(types, "Player");
                    if (playerAt < 0 || !IsOwner(values[playerAt])) throw new Gap(ReaderCapability.CommandOnAnotherCreature, "gap: an orb evoked for someone else");
                    var dequeueAt = IndexOf(types, "Boolean");
                    if (dequeueAt >= 0 && values[dequeueAt] is not ConstantValue { Value: not 0 }) throw new Gap(ReaderCapability.Orbs, "gap: an orb evoked and kept in its slot");
                    return new EvokeLastStep();
                }
                // PowerCmd.ModifyAmount(this, offset, applier, cardSource): its own amount changed (Vigor's spent), as PowerCmd.Apply of itself on its owner
                // changes an instance there (the same pipeline: the amount received, the log, AfterPowerAmountChanged; gone at 0 unless it can go below).
                // Another power's, or one copy of a power kept in copies, is a gap.
                // Its owner's instance of another power changed (PowerCmd.ModifyAmount(base.Owner.GetPower<ThornsPower>(), -base.Amount, base.Owner, null): a
                // temporary Thorns taking its Thorns back, decision #560): PowerCmd.Apply of that power on its owner, which finds that one instance and changes
                // it the same way (PowerCmd.Apply → ModifyAmount), where its code found one (its null test, the step's When).
                case "PowerCmd.ModifyAmount" when IndexOf(types, "PowerModel") is var heldAt && heldAt >= 0
                    && Unstored(values[heldAt]) is QueryValue { Name: "GetPower", GenericArguments: [var heldClass], Of: { } heldOf } && IsOwner(Unstored(heldOf)):
                {
                    var heldType = _game.GetType("MegaCrit.Sts2.Core.Models.Powers." + heldClass) ?? throw new Gap(ReaderCapability.PowerAmountChanged, $"gap: no power class {heldClass}");
                    if (heldType.IsAbstract || new Translation(heldType, ModelKind.Power, _read).Copies() != PowerCopies.One) throw new Gap(ReaderCapability.PowerAmountChanged, "gap: PowerCmd.ModifyAmount of one copy");
                    var offsetAt = IndexOf(types, "Decimal");
                    var applierAt = IndexOf(types, from: offsetAt + 1, "Creature");
                    if (offsetAt < 0 || applierAt < 0) throw new Gap(ReaderCapability.PowerAmountChanged, "gap: PowerCmd.ModifyAmount with no offset or applier");
                    HookCreature? applier = IsOwner(values[applierAt]) ? null : values[applierAt] is NullValue ? new HookCreature(HookWho.NoOne)
                        : IsApplier(values[applierAt]) ? new HookCreature(HookWho.Applier) : throw new Gap(ReaderCapability.CommandOnAnotherCreature, "gap: its amount changed by someone else");
                    var offset = Value(values[offsetAt]);
                    return new ApplyPowerStep(heldClass, HookTarget.Owner, offset)
                    {
                        Debuff = LandsAsDebuff(heldClass, offset), By = applier, GoesAtZero = !AllowsNegative(heldClass),
                    };
                }
                case "PowerCmd.ModifyAmount":
                {
                    var powerAt = IndexOf(types, "PowerModel");
                    if (powerAt < 0 || values[powerAt] is not NamedValue { Name: "this" }) throw new Gap(ReaderCapability.PowerAmountChanged, "gap: PowerCmd.ModifyAmount of another power");
                    if (_kind != ModelKind.Power || Copies() != PowerCopies.One) throw new Gap(ReaderCapability.PowerAmountChanged, "gap: PowerCmd.ModifyAmount of one copy");
                    var offsetAt = IndexOf(types, "Decimal");
                    var applierAt = IndexOf(types, from: offsetAt + 1, "Creature");
                    if (offsetAt < 0 || applierAt < 0) throw new Gap(ReaderCapability.PowerAmountChanged, "gap: PowerCmd.ModifyAmount with no offset or applier");
                    HookCreature? applier = IsOwner(values[applierAt]) ? null : values[applierAt] is NullValue ? new HookCreature(HookWho.NoOne)
                        : IsApplier(values[applierAt]) ? new HookCreature(HookWho.Applier) : throw new Gap(ReaderCapability.CommandOnAnotherCreature, "gap: its amount changed by someone else");
                    var offset = Value(values[offsetAt]);
                    return new ApplyPowerStep(_type.Name, HookTarget.Owner, offset)
                    {
                        Debuff = LandsAsDebuff(_type.Name, offset), By = applier, GoesAtZero = !AllowsNegative(_type.Name),
                    };
                }
                // Another power of its owner's removed by its class (PowerCmd.Remove<StrengthPower>(base.Owner): Plow's): that power off its owner, when
                // nothing of its own runs as it goes (no AfterRemoved of its class's).
                case "PowerCmd.Remove" when member.GenericArguments is [var removedClass] && values.Count == 1 && IsOwner(Unstored(values[0])):
                    return new RemovePowerStep { Powers = Removable(new[] { removedClass }) };
                // Its owner's instance of another power removed (PowerCmd.Remove(base.Owner.GetPower<PlatingPower>()): Asleep's, Slumbering Beetle's
                // WakeUpMove): that power off its owner (GetPower gives the one instance, or null, which PowerCmd.Remove does nothing with).
                case "PowerCmd.Remove" when values.Count >= 1 && Unstored(values[0]) is QueryValue { Name: "GetPower", GenericArguments: [var instanceClass], Of: { } instanceOf }
                    && IsOwner(Unstored(instanceOf)):
                    return new RemovePowerStep { Powers = Removable(new[] { instanceClass }) };
                // Another creature's instance of a power its code holds (decision #454: Covered's PowerCmd.Remove(interceptPower), its applier's
                // GetPower<InterceptPower>()): that power off that creature, its AfterRemoved told as it goes (read, or unknown where it runs). A power kept
                // in copies isn't one instance there: a gap.
                case "PowerCmd.Remove" when values.Count >= 1 && _kind == ModelKind.Power && PowerHolder(values[0]) is { Who: not HookWho.Owner } holder
                    && HeldPowerClass(values[0]) is { } heldClass:
                {
                    var heldType = _game.GetType("MegaCrit.Sts2.Core.Models.Powers." + heldClass) ?? throw new Gap(ReaderCapability.CommandOnAnotherPower, $"gap: no power class {heldClass}");
                    if (heldType.IsAbstract || new Translation(heldType, ModelKind.Power, _read).Copies() != PowerCopies.One)
                        throw new Gap(ReaderCapability.CommandOnAnotherPower, $"gap: removes a copy of {heldClass} on {holder.Who}");
                    return new RemovePowerStep { Powers = new[] { heldClass }, On = holder };
                }
                // An arrow of this power's own pulled out (decision #477: ArrowCmd.DislodgeArrow(combatState, this, choiceContext, source), Impaled's): the arrow
                // ArrowCmd's code takes off it (its own method, RemoveFirstArrow: a Remove from a list of its own data) comes back to its owner.
                case "ArrowCmd.DislodgeArrow" when _kind == ModelKind.Power && IndexOf(types, member.ParameterTypes.FirstOrDefault(type => type == _type.Name) ?? "") is var powerAt and >= 0
                    && Unstored(values[powerAt]) is NamedValue { Name: "this" }:
                    return new DislodgeArrowStep(ArrowsTakenBy(member) ?? throw new Gap(ReaderCapability.Arrows, "gap: the arrows ArrowCmd.DislodgeArrow takes off it aren't a list of its own data"));
                case "PowerCmd.Remove" or "PowerCmd.Decrement" or "PowerCmd.TickDownDuration":
                    if (values[0] is not NamedValue { Name: "this" }) throw new Gap(ReaderCapability.CommandOnAnotherPower, $"gap: {member.FullName} of another power");
                    return member.Name == "Remove" ? new RemovePowerStep() : new DecrementPowerStep { TicksDuration = member.Name == "TickDownDuration" };
                // A change to the card played (decision #218): an upgrade, or a keyword added. Another card (one in the hand, a pick) is a gap.
                case "CardCmd.Upgrade":
                    if (values.Count == 0 || !IsPlayCard(values[0])) throw new Gap(ReaderCapability.CardChanged, $"gap: upgrades {(values.Count > 0 ? values[0] : "nothing")}, not the card played");
                    return new UpgradeCardStep();
                case "CardCmd.ApplyKeyword":
                {
                    // A keyword on a copy of the card played that its code then makes (MusicBox's): the made card's (MakeCopyStep), no step of its own.
                    if (values.Count >= 2 && IsCopyOfPlayCard(values[0]) && KeywordsOf(values[1]) is { } copyKeywords)
                    {
                        var key = values[0].ToString();
                        _copyKeywords[key] = (_copyKeywords.TryGetValue(key, out var earlier) ? earlier : new List<string>()).Concat(copyKeywords).ToList();
                        return null;
                    }
                    // Ethereal on the first card of a roll the code fills into an array it makes into its owner's hand (Call of the Void's, decision #691): that
                    // card made, Ethereal, in its round.
                    if (KeywordOnARollFilledIntoTheHand(command) is { } filled) return filled;
                    if (values.Count < 2 || !IsPlayCard(values[0])) throw new Gap(ReaderCapability.CardChanged, $"gap: a keyword on {(values.Count > 0 ? values[0] : "nothing")}, not the card played");
                    var keywords = KeywordsOf(values[1]);
                    if (keywords is not [var keyword]) throw new Gap(ReaderCapability.CardChanged, $"gap: the keywords {values[1]}");
                    return new ApplyKeywordStep(keyword);
                }
                // A creature its owner's death adds to the fight (CreatureCmd.Add<T>, or of a monster its code makes and sets up first: Infested's Wrigglers,
                // Stock's next Axebot): the creature the adapter reads from this same code with every HP it can start with (SimAdapter.SpawnsOf), added
                // once the hit is over (SpawnStep). Added in any other hook, or as another creature dies, it's a gap.
                case "CreatureCmd.Add":
                    if (_hook != "AfterDeath") throw new Gap(ReaderCapability.CommandOnAnotherCreature, "gap: a creature added other than as a creature dies");
                    return new SpawnStep(command.Offset);
                // Its owner's max and current HP set (CreatureCmd.SetMaxAndCurrentHp(base.Creature, amount), in its monster's method: Steam Eruption's
                // TriggerAboutToBlowState): on a dead enemy, a revive.
                case "CreatureCmd.SetMaxAndCurrentHp":
                    if (values.Count < 2 || !IsOwner(Unstored(values[0]))) throw new Gap(Other(values.Count > 0 ? values[0] : NullValue.Instance), $"gap: sets the HP of {(values.Count > 0 ? values[0] : "nothing")}");
                    return new SetHpStep(Value(values[1]));
                // The current HP alone of the creature added to the fight (decision #594: Fur Coat's CreatureCmd.SetCurrentHp(creature, 1) in
                // AfterCreatureAddedToCombat): no more than its max HP, which stays. Any other creature's is a gap.
                case "CreatureCmd.SetCurrentHp":
                    if (values.Count < 2 || Targets(values[0]) is not HookTarget.Added)
                        throw new Gap(Other(values.Count > 0 ? values[0] : NullValue.Instance), $"gap: sets the current HP of {(values.Count > 0 ? values[0] : "nothing")}");
                    return new SetHpStep(Value(values[1])) { On = HookTarget.Added, CurrentOnly = true };
                // Its owner's monster's next move set to one of that monster's own (SetMoveImmediate(AboutToBlowState, forceTransition: true): Steam
                // Eruption's), forced: the move the adapter reads from that monster (SimEnemy.SetMoves). Not forced, the monster's current move decides
                // whether it changes (MoveState.CanTransitionAway): a gap.
                case "MonsterModel.SetMoveImmediate":
                {
                    // A monster's own code sets its own move (this.SetMoveImmediate(EnragedState): Queen's, decision #427), from a property of its own.
                    var ownMove = _kind == ModelKind.Monster && values.Count >= 2 && Unstored(values[0]) is QueryValue { IsProperty: true, Name: var ownProperty, Of: NamedValue { Name: "this" } } ? ownProperty : null;
                    // A move a power's code makes itself, set on its owner's monster (Illusion's AfterDeath: base.Owner.Monster.SetMoveImmediate(new
                    // MoveState("REVIVE_MOVE", ReviveMove, new HealIntent()) { ..., MustPerformOnceBeforeTransitioning = true })): by its id, made by the
                    // adapter on the board's power (SimAdapter.SetMovesOf), its code the power's own method.
                    if (ownMove == null && values.Count >= 2 && command.On is { } setOnMonster && MonsterOf(setOnMonster) is { } madeFor && IsOwner(Unstored(madeFor))
                        && MadeMoveOf(values[0]) is var (madeId, made))
                        return values[1] switch
                        {
                            ConstantValue { Value: not 0 } => new SetMoveStep(madeId) { Made = made },
                            ConstantValue { Value: 0 } or NamedValue { Name: "false" } => new SetMoveStep(madeId) { Forced = false, Made = made },
                            _ => throw new Gap(ReaderCapability.MonsterStateSet, $"gap: a move set forced on {values[1]}"),
                        };
                    // Its owner's monster's (Steam Eruption's), or the dying creature's where every way to the step says it's its owner (Reattach's
                    // decimillipedeSegment.DeadState, creature.Monster tested as its class under base.Owner == creature: decision #431).
                    if (ownMove == null && (values.Count < 2 || Unstored(values[0]) is not QueryValue { IsProperty: true, Of: { } setOn } || MonsterOf(setOn) is not { } monsterOf
                        || !IsOwner(Unstored(monsterOf)) && !(IsDead(Unstored(monsterOf)) && DeadIsOwnerOnEveryWay(command.Condition))))
                        throw new Gap(ReaderCapability.MonsterStateSet, $"gap: a move set from {(values.Count > 0 ? values[0] : "nothing")}");
                    var property = ownMove ?? ((QueryValue)Unstored(values[0])).Name;
                    // Not forced (forceTransition: false), its current move decides whether it changes (MoveState.CanTransitionAway, asked as it runs).
                    return values[1] switch
                    {
                        ConstantValue { Value: not 0 } => new SetMoveStep(property),
                        ConstantValue { Value: 0 } or NamedValue { Name: "false" } => new SetMoveStep(property) { Forced = false },
                        _ => throw new Gap(ReaderCapability.MonsterStateSet, $"gap: a move set forced on {values[1]}"),
                    };
                }
                default:
                    throw new Gap(ReaderCapabilities.OfCommand(member.FullName), $"gap: {member} isn't translated");
            }
        }

        /// <summary>
        /// Another power's own method its code calls on that power on a creature it names (decision #451: Covered's InterceptPower.AddCoveredCreature on its
        /// applier's Intercept, the one there or the one its PowerCmd.Apply gave): each of the method's steps a change to that power's state there. A
        /// List.Add or List.Remove of a creature on a list of the power's own data that holds creatures is a PowerListStep, on the method's own test of
        /// that list (Contains: HookFact.ListHolds) or none; anything else the method does is a gap.
        /// </summary>
        private IReadOnlyList<HookStep> OtherPowerSteps(CommandStep call, HookValue? outer)
        {
            var power = PowerClass(call.Command.DeclaringType);
            if (call.On is not { } on || PowerHolder(on) is not { } holder) throw new Gap(ReaderCapability.CommandOnAnotherPower, $"gap: {call.Command.FullName} on {call.On}");
            var steps = new List<HookStep>();
            foreach (var inner in call.Called)
            {
                if (inner is not DataStep { Operation: "Add" or "Remove", Values: [var item] } data || CreatureOf(item) is not { } member || !HoldsCreatures(power, data.Data))
                    throw new Gap(ReaderCapability.CommandOnAnotherPower, $"gap: {call.Command.FullName} {inner}");
                var list = ProgramReader.OwnDataPrefix + data.Data;
                var when = ListTest(inner.Condition, power, data.Data, holder);
                steps.Add(new PowerListStep(power, holder, list, member, Adds: data.Operation == "Add")
                    { When = outer == null ? when : when == null ? outer : new HookMath(HookOperation.And, outer, when) });
            }
            return steps;
        }

        /// <summary>
        /// The creature a power the code names is on (X.GetPower&lt;T&gt;(), what PowerCmd.Apply&lt;T&gt;(..., X, ...) gave, or a local of either, on every way
        /// the same creature: Covered's interceptPower), or null.
        /// </summary>
        private HookCreature? PowerHolder(ProgramValue value)
        {
            switch (Unstored(value))
            {
                case QueryValue { Name: "GetPower", GenericArguments: [_], Of: { } receiver }: return CreatureOf(receiver);
                case ResultValue { Command: "PowerCmd.Apply", Arguments: [_, var target, ..] }: return CreatureOf(target);
                case WaysValue ways:
                {
                    var holders = ways.Ways.Where(way => Unstored(way.Value) is not NullValue).Select(way => PowerHolder(way.Value)).Distinct().ToList();
                    return holders is [{ } only] ? only : null;
                }
                default: return null;
            }
        }

        /// <summary>The power class a value <see cref="PowerHolder"/> finds the creature of is (GetPower&lt;T&gt;()), the same on every way; or null.</summary>
        private static string? HeldPowerClass(ProgramValue value)
        {
            switch (Unstored(value))
            {
                case QueryValue { Name: "GetPower", GenericArguments: [var power] }: return power;
                case WaysValue ways:
                {
                    var classes = ways.Ways.Where(way => Unstored(way.Value) is not NullValue).Select(way => HeldPowerClass(way.Value)).Distinct().ToList();
                    return classes is [{ } only] ? only : null;
                }
                default: return null;
            }
        }

        /// <summary>
        /// The instances of a power class on its owner's side that a creature the code names applied (decision #454: (from c in
        /// GetTeammatesOf(oldOwner).SelectMany(t =&gt; t.GetPowerInstances&lt;CoveredPower&gt;()) where c.Applier == oldOwner select c), a ToList of it or not,
        /// kept in a local or not): the class and the applier; null for any other list.
        /// </summary>
        private (string Power, HookCreature By)? AppliedOnTeammates(ProgramValue items)
        {
            var unstored = Unstored(items);
            if (unstored is QueryValue { Type: "Enumerable", Name: "ToList", Arguments: [var listed] }) unstored = Unstored(listed);
            if (unstored is not QueryValue { Type: "Enumerable", Name: "Where", Arguments: [var instances, LambdaValue appliedBy] }
                || Unstored(instances) is not QueryValue { Type: "Enumerable", Name: "SelectMany", Arguments: [var side, LambdaValue each] }
                || ItemsOf(side) != HookItems.Teammates
                || each.Returned(LambdaValue.Item) is not QueryValue { Name: "GetPowerInstances", GenericArguments: [var power], Of: NamedValue { Name: LambdaValue.ItemName } })
                return null;
            static bool ItemsApplier(ProgramValue value) => Unstored(value) is QueryValue { Name: "Applier", Of: NamedValue { Name: LambdaValue.ItemName } };
            if (appliedBy.Returned(LambdaValue.Item) is not CompareValue { Operator: Comparison.Equal, Left: var left, Right: var right }) return null;
            var other = ItemsApplier(left) ? right : ItemsApplier(right) ? left : null;
            return other != null && CreatureOf(other) is { } applierCreature ? (power, applierCreature) : null;
        }

        /// <summary>A lambda that tests its item's applier is this power's (c =&gt; c.Applier == base.Applier, either way round).</summary>
        private static bool TestsSameApplier(LambdaValue lambda)
        {
            static bool ItemsApplier(ProgramValue value) => Unstored(value) is QueryValue { Name: "Applier", Of: NamedValue { Name: LambdaValue.ItemName } };
            return lambda.Returned(LambdaValue.Item) is CompareValue { Operator: Comparison.Equal, Left: var left, Right: var right }
                && (ItemsApplier(left) && IsApplier(right) || IsApplier(left) && ItemsApplier(right));
        }

        /// <summary>
        /// A true-or-false property of another power class whose getter compares the count of a list of its own data that holds creatures with a
        /// constant (decision #454: InterceptPower.IsCovering, coveredCreatures.Count &gt; 0), on the power on <paramref name="holder"/>: that comparison
        /// of the list's count (HookFact.ListCount); null for any other property.
        /// </summary>
        private HookValue? OtherPowersListTest(string powerClass, string property, HookCreature holder)
        {
            if (_game.GetType("MegaCrit.Sts2.Core.Models.Powers." + powerClass) is not { } powerType) return null;
            ProgramValue? returned;
            try { returned = Returned(powerType, "get_" + property); }
            catch (InvalidOperationException) { return null; }
            static (string List, ProgramValue Of)? CountedList(ProgramValue value) =>
                Unstored(value) is QueryValue { Name: "Count", Of: { } countOf } && Unstored(countOf) is QueryValue { Name: var list, Of: { } dataOf } ? (list, dataOf) : null;
            if (returned is not CompareValue { Left: var left, Right: ConstantValue constant } compare || CountedList(left) is not { } counted
                || !ProgramReader.IsOwnData(counted.Of) || !HoldsCreatures(powerClass, counted.List))
                return null;
            var count = new HookFactValue(HookFact.ListCount) { Of = powerClass + "." + ProgramReader.OwnDataPrefix + counted.List, Creature = holder };
            return new HookMath(OperationOf(compare.Operator), count, new HookConstant(constant.Value));
        }

        /// <summary>A list of the power class's own data holds creatures (its Data's field <paramref name="data"/> is a collection of Creature).</summary>
        private bool HoldsCreatures(string power, string data) =>
            _game.GetType("MegaCrit.Sts2.Core.Models.Powers." + power) is { } powerType
            && Procs.CardCode.NestedTypes(powerType).Select(nested => nested.GetField(data, Declared)?.FieldType).FirstOrDefault(field => field != null) is { IsGenericType: true } listType
            && listType.GetGenericArguments() is [{ Name: "Creature" }];

        /// <summary>
        /// The test another power's own method makes of its own list before changing it (AddCoveredCreature's !coveredCreatures.Contains(c)): the list on
        /// <paramref name="holder"/> holding the creature (HookFact.ListHolds), each way's tests in turn; null for none, a gap for any other test.
        /// </summary>
        private HookValue? ListTest(ProgramCondition? condition, string power, string data, HookCreature holder)
        {
            if (condition == null || condition.IsAlways) return null;
            if (condition.IsNever) return new HookConstant(0m);
            HookValue? any = null;
            foreach (var term in condition.Terms)
            {
                HookValue? all = null;
                foreach (var literal in term)
                {
                    if (Unstored(literal.Test) is not QueryValue { Name: "Contains", Of: { } listOf, Arguments: [var item] } || Unstored(listOf) is not QueryValue { Name: var listName, Of: { } dataOf }
                        || listName != data || !ProgramReader.IsOwnData(dataOf) || CreatureOf(item) is not { } member)
                        throw new Gap(ReaderCapability.CommandOnAnotherPower, $"gap: {power}'s own test {literal.Test}");
                    HookValue holds = new HookFactValue(HookFact.ListHolds) { Of = power + "." + ProgramReader.OwnDataPrefix + data, Creature = holder, Other = member };
                    holds = literal.Holds ? holds : Not(holds);
                    all = all == null ? holds : new HookMath(HookOperation.And, all, holds);
                }
                all ??= new HookConstant(1m);
                any = any == null ? all : new HookMath(HookOperation.Or, any, all);
            }
            return any;
        }

        /// <summary>
        /// A move the model's code makes itself (new MoveState("REVIVE_MOVE", ReviveMove, new HealIntent()), with its initializer's properties): its id, its
        /// code (a method of the model's own class, given as a method group), its intents (each a class of the game's made with nothing given) and whether
        /// it must be made once before its monster moves on. A FollowUpStateId set is the move after it, which only the forecast's later turns read (the
        /// board's own MoveState holds it there). Null for anything else.
        /// </summary>
        private (string Id, MadeMove Made)? MadeMoveOf(ProgramValue value)
        {
            var mustPerformOnce = false;
            var made = Unstored(value);
            while (made is QueryValue { Name: var setter, Of: { } initialized, Arguments: [var set] } && setter.StartsWith("set_", StringComparison.Ordinal))
            {
                switch (setter)
                {
                    case "set_MustPerformOnceBeforeTransitioning" when Unstored(set) is ConstantValue { Value: var must }:
                        mustPerformOnce = must != 0;
                        break;
                    case "set_FollowUpStateId":
                        break;
                    default:
                        return null;
                }
                made = Unstored(initialized);
            }
            if (made is not QueryValue { Name: ".ctor", Type: "MoveState", Arguments: [NamedValue { Name: var quoted }, LambdaValue { Method: { } performer }, ArrayValue { Items: var intents }] }
                || quoted.Length < 2 || quoted[0] != '"' || quoted[^1] != '"')
                return null;
            if (_type.GetMethod(performer, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is not { } method
                || method.ReturnType.Name != nameof(Task) || method.GetParameters().Length != 1)
                return null;
            var intentClasses = new List<string>();
            foreach (var intent in intents)
            {
                if (Unstored(intent) is not QueryValue { Name: ".ctor", Type: var intentClass, Arguments.Count: 0 }) return null;
                intentClasses.Add(intentClass);
            }
            return (quoted[1..^1], new MadeMove(performer, intentClasses) { MustPerformOnce = mustPerformOnce });
        }

        /// <summary>The program sets a monster's move to one its code makes (MadeMoveOf): its MoveState's setters are that move's set-up.</summary>
        private bool SetsAMadeMove(ModelProgram program) =>
            program.All().OfType<CommandStep>().Any(step => step.Command.FullName == "MonsterModel.SetMoveImmediate" && step.Values.Count > 0 && MadeMoveOf(step.Values[0]) != null);

        /// <summary>The creature whose monster a value is (X.Monster, tested as its class and kept or not: creature.Monster is DecimillipedeSegment d), or null.</summary>
        private static ProgramValue? MonsterOf(ProgramValue value) => Unstored(value) switch
        {
            QueryValue { Name: "is", Of: { } tested } => MonsterOf(tested),
            QueryValue { Name: "Monster", Of: { } monsterOf } => monsterOf,
            _ => null,
        };

        /// <summary>Every way to a step tests that AfterDeath's dying creature is its owner (base.Owner == creature, as it holds).</summary>
        private bool DeadIsOwnerOnEveryWay(ProgramCondition? condition) =>
            condition is { IsNever: false, IsAlways: false } && condition.Terms.All(term => term.Any(literal => literal.Test is CompareValue { Operator: Comparison.Equal or Comparison.NotEqual } compare
                && (compare.Operator == Comparison.Equal) == literal.Holds && (IsDead(Unstored(compare.Left)) && IsOwner(Unstored(compare.Right)) || IsOwner(Unstored(compare.Left)) && IsDead(Unstored(compare.Right)))));

        /// <summary>
        /// The hook's every command afflicts the card it's given (CardCmd.Afflict&lt;T&gt;(card, ...)) and nothing else changes: no store, no
        /// other command, no call that changes a game object; read whole to tell.
        /// </summary>
        private bool AfflictsTheEnteringCardOnly(MethodInfo hook)
        {
            ModelProgram program;
            try { program = ProgramReader.Read(_type, _read, hook.Name); }
            catch (InvalidOperationException) { return false; }
            if (program.Unknowns.Any() || OwnData(hook, program) != null) return false;
            var steps = program.All().ToList();
            return steps.Count > 0 && steps.All(step => step is CommandStep { Command: { FullName: "CardCmd.Afflict" } } command
                && command.Values.Count > 0 && command.Values[0] is ParameterValue { Name: "card" } or NamedValue { Name: "card" });
        }

        /// <summary>
        /// The hook's every command gives the card entering the fight Retain (main's PhantomBladesPower.AfterCardEnteredCombat on its owner's Shivs,
        /// decision #492): Retain only keeps a card from the hand's flush as its owner's turn ends, which the class is read as giving (decision #709:
        /// GivesRetainUnstepped, ModelSpec.GivesRetain): no step.
        /// </summary>
        private bool RetainsTheEnteringCardOnly(MethodInfo hook)
        {
            ModelProgram program;
            try { program = ProgramReader.Read(_type, _read, hook.Name); }
            catch (InvalidOperationException) { return false; }
            if (program.Unknowns.Any() || OwnData(hook, program) != null) return false;
            var steps = program.All().ToList();
            return steps.Count > 0 && steps.All(step => step is CommandStep { Command.FullName: "CardCmd.ApplyKeyword", Values: [var card, var keywords] }
                && Unstored(card) is ParameterValue { Name: "card" } or NamedValue { Name: "card" } && IsRetainOnly(keywords));
        }

        /// <summary>A loop's body over its owner's cards that gives the item Retain and does nothing else (decision #492).</summary>
        private bool GivesEachRetainOnly(IReadOnlyList<ProgramStep> body) =>
            body is [CommandStep { Command.FullName: "CardCmd.ApplyKeyword", Values: [var card, var keywords] } command] && command.Condition is null or { IsAlways: true }
            && Unstored(card) is NamedValue { Name: "each" } && IsRetainOnly(keywords);

        /// <summary>The keywords an ApplyKeyword gives are Retain alone (CardKeyword.Retain, in a params array or not).</summary>
        private bool IsRetainOnly(ProgramValue keywords) => Unstored(keywords) switch
        {
            ConstantValue single => EnumName(_game, "CardKeyword", single.Value) == nameof(SimKeyword.Retain),
            var many => KeywordsOf(many) is [nameof(SimKeyword.Retain)],
        };

        /// <summary>The keywords a params array of the game's CardKeyword names (ApplyKeyword(card, CardKeyword.Sly)), each by its name; null for any other value.</summary>
        private List<string>? KeywordsOf(ProgramValue value)
        {
            if (value is not ArrayValue { Items: var items }) return null;
            var names = new List<string>();
            foreach (var item in items)
                if (item is ConstantValue constant && EnumName(_game, "CardKeyword", constant.Value) is { } name) names.Add(name);
                else return null;
            return names;
        }

        private readonly HashSet<string> _inlining = new(StringComparer.Ordinal);

        /// <summary>The getter of a get-only property declared on an abstract game class the model is built on (RunHooks' classes), or null.</summary>
        private MethodInfo? InheritedGetter(string name)
        {
            for (var type = _type.BaseType; type != null && type.IsAbstract && type.Namespace?.StartsWith("MegaCrit", StringComparison.Ordinal) == true
                 && type.Name is not ("PowerModel" or "RelicModel"); type = type.BaseType)
                if (type.GetProperty(name, Declared) is { GetMethod: { } getter, SetMethod: null }) return getter;
            return null;
        }

        /// <summary>
        /// One of its own properties: state when it can be set (a counter it stores: HookField), else what its getter works out (TuningFork's
        /// SkillsThreshold, its Cards value), read from the getter's code.
        /// </summary>
        private HookValue OwnProperty(string name)
        {
            var property = _type.GetProperty(name, Declared);
            // One that reads and sets one of its own values (decision #477: ImpaledPower.HitCounter, its DynamicVars["HitCounter"]): that value, its state
            // where its code stores it, from its canonical value for a new instance.
            if (OwnVarOfProperty(name) is { } varKey) return Var(varKey);
            if (property == null || property.SetMethod != null) return new HookField(name);
            if (property.GetMethod is not { } getter || !_inlining.Add(name)) throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: the property {name}");
            try
            {
                if (ProgramReader.ReadReturnedValue(_type, getter, _read) is { } returned) return Value(returned);
                // A getter with more than one way to a return (decision #540: Cho Limbs' HasWahOrKiMelody, `if (!MelodyCmd.PlayedWahThisTurn(Owner)) return
                // MelodyCmd.PlayedKiThisTurn(Owner); return true;`): each way's value, the first whose test holds, a true-or-false one as a test.
                var ways = ProgramReader.ReadReturnedWays(_type, getter, _read);
                return getter.ReturnType == typeof(bool) ? TestWays(ways) : Ways(ways);
            }
            finally { _inlining.Remove(name); }
        }

        /// <summary>
        /// The one of its own values (DynamicVars) a property of its own reads and sets (decision #477: ImpaledPower.HitCounter, DynamicVars["HitCounter"]'s
        /// IntValue and BaseValue), by its key; null for any other property.
        /// </summary>
        private string? OwnVarOfProperty(string name)
        {
            if (_type.GetProperty(name, Declared) is not { GetMethod: { } getter, SetMethod: { } setter }) return null;
            try
            {
                if (ProgramReader.ReadReturnedValue(_type, getter, _read) is not { } returned || VarKey(returned) is not { } key) return null;
                var stores = ProgramReader.Read(_type, _read, setter.Name).All().OfType<StoreStep>().ToList();
                return stores is [{ Field: var field, Condition: null }] && field.StartsWith(ProgramReader.OwnVarPrefix, StringComparison.Ordinal)
                    && OwnVarKey(field[ProgramReader.OwnVarPrefix.Length..]) == key ? key : null;
            }
            catch (InvalidOperationException) { return null; }
        }

        /// <summary>
        /// The count of the list of its own data a command it's given to takes one off (decision #477: ArrowCmd.DislodgeArrow's impaledArrow.RemoveFirstArrow(),
        /// Impaled's arrowSources.Remove): read from the command's code (the one method of this class it calls) and that method's (a Remove from a List of
        /// its data), as its own field ("Data.arrowSources.Count"); null where it's another shape.
        /// </summary>
        private string? ArrowsTakenBy(CodeMember command)
        {
            var commandType = _type.Assembly.GetType(command.Namespace + "." + command.DeclaringType);
            var method = commandType?.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(candidate => candidate.Name == command.Name && candidate.GetParameters().Select(parameter => parameter.ParameterType.Name).SequenceEqual(command.ParameterTypes));
            if (method == null) return null;
            List<CodeOp> ops;
            try { ops = _read(ProgramReader.BodyOf(method)); }
            catch (InvalidOperationException) { return null; }
            var called = ops.Where(instruction => instruction.IsCall && instruction.Member is { HasThis: true } member && member.DeclaringType == _type.Name).Select(instruction => instruction.Member!.Name).Distinct().ToList();
            if (called is not [var taking]) return null;
            ModelProgram program;
            try { program = ProgramReader.Read(_type, _read, taking); }
            catch (InvalidOperationException) { return null; }
            var takes = program.All().OfType<DataStep>().Where(step => step.Operation == "Remove").Select(step => step.Data).Distinct().ToList();
            if (takes is not [var list] || program.All().Any(step => step is not DataStep)) return null;
            return Procs.CardCode.NestedTypes(_type).Any(nested => nested.GetField(list, Declared)?.FieldType is { IsGenericType: true } listType && listType.Name.StartsWith("List", StringComparison.Ordinal))
                ? ProgramReader.OwnDataPrefix + list + ".Count" : null;
        }

        /// <summary>
        /// The collection of its own data a get-only property of its own gives a copy of (ImpaledPower.Arrows: GetInternalData&lt;Data&gt;().arrowSources.ToList()),
        /// a List its data holds; null for any other property.
        /// </summary>
        private string? OwnListCopied(string property)
        {
            if (_type.GetProperty(property, Declared) is not { SetMethod: null, GetMethod: { } getter }) return null;
            ProgramValue? returned;
            try { returned = ProgramReader.ReadReturnedValue(_type, getter, _read); }
            catch (InvalidOperationException) { return null; }
            if (returned is not QueryValue { Type: "Enumerable", Name: "ToList" or "ToArray", Arguments: [QueryValue { Name: var list, Of: { } dataOf, Arguments.Count: 0 }] }
                || !ProgramReader.IsOwnData(dataOf)) return null;
            return Procs.CardCode.NestedTypes(_type).Any(nested => nested.GetField(list, Declared)?.FieldType is { IsGenericType: true } listType && listType.Name.StartsWith("List", StringComparison.Ordinal))
                ? list : null;
        }

        /// <summary>A value the code holds as a whole number (an int: a constant, an int field or property, arithmetic over them), not a decimal.</summary>
        private static bool IsWhole(ProgramValue value) => value switch
        {
            StoredValue stored => IsWhole(stored.Value),
            ConstantValue => true,
            QueryValue { ValueType: "Int32" } => true,
            ArithmeticValue arithmetic => IsWhole(arithmetic.Left) && IsWhole(arithmetic.Right),
            _ => false,
        };

        /// <summary>The type of one of its own fields or properties (null: not one of its own, or its data's).</summary>
        private Type? OwnMemberType(string name)
        {
            for (var type = _type; type != null && type.Namespace?.StartsWith("MegaCrit", StringComparison.Ordinal) == true; type = type.BaseType)
                if ((type.GetProperty(name, Declared)?.PropertyType ?? type.GetField(name, Declared)?.FieldType) is { } found) return found;
            return null;
        }

        /// <summary>A plain field of its own class (a flag, a count: bool, int, decimal), whose loads and stores are all there is to it.</summary>
        private static bool IsPlainField(CodeMember field) => field.ValueType is "Boolean" or "Int32" or "Decimal";

        /// <summary>A field of its own class that keeps a set of whole numbers (a HashSet&lt;int&gt;: Conductor's Baton's _triggeredCompletions, decision #763).</summary>
        private bool IsNumberSetField(CodeMember field) => field.Kind == CodeMemberKind.Field && IsNumberSet(OwnMemberType(_type, field.Name));

        /// <summary>One of its own plain fields read (this._triggeredThisTurn): the field's name, else null.</summary>
        private string? OwnPlainField(ProgramValue value) =>
            value is QueryValue { Of: NamedValue { Name: "this" }, IsProperty: false, Arguments.Count: 0, Name: var name, Type: var declaring, ValueType: "Boolean" or "Int32" or "Decimal" }
            && declaring == _type.Name && _type.GetField(name, Declared) != null ? name : null;

        /// <summary>A field or property its own class declares (not a base class's: their state is the game's, not the model's).</summary>
        private bool IsOwnMember(string name) =>
            _type.GetProperty(name, Declared) != null || _type.GetField(name, Declared) != null;

        private static int IndexOf(IReadOnlyList<string> types, params string[] names) => IndexOf(types, from: 0, names);

        private static int IndexOf(IReadOnlyList<string> types, int from, params string[] names)
        {
            for (var index = Math.Max(0, from); index < types.Count; index++)
                if (names.Contains(types[index])) return index;
            return -1;
        }

        /// <summary>Who a command acts on: the owner, every hittable enemy, a roll over them, or the creature a power landed on.</summary>
        private HookTarget Targets(ProgramValue value)
        {
            if (value is StoredValue stored) return Targets(stored.Value);
            // A list of one (new ReadOnlySingleElementList(x)): x.
            if (value is QueryValue { Name: ".ctor", Arguments: [var single] } listOfOne && listOfOne.Type.StartsWith("<>z__ReadOnlySingleElementList", StringComparison.Ordinal)) return Targets(single);
            // A list of one (new ReadOnlySingleElementList(x)), kept in a local or not: x.
            static ProgramValue? OneOf(ProgramValue value) =>
                Unstored(value) is QueryValue { Name: ".ctor", Arguments: [var single] } listOfOne && listOfOne.Type.StartsWith("<>z__ReadOnlySingleElementList", StringComparison.Ordinal)
                    ? Unstored(single) : Unstored(value);
            // A value of several ways (Lightning's target ?? a roll): the ways that can hold, all naming the same creatures. An orb's Passive's own target
            // or else a roll over the hittable enemies (decision #365): the creature its Passive is given (OrbCmd.Passive at one: Tesla Coil's), else a roll.
            if (value is WaysValue givenOrRolled && _kind == ModelKind.Orb && _hook == "Passive" && givenOrRolled.Ways.Count == 2
                && givenOrRolled.Ways.Any(way => OneOf(way.Value) is ParameterValue { Name: "target" } or NamedValue { Name: "target" })
                && givenOrRolled.Ways.Any(way => OneOf(way.Value) is QueryValue { Name: "NextItem", Arguments: [var rolled] } && IsHittableEnemies(rolled)))
                return HookTarget.GivenElseRandom;
            if (value is WaysValue ways)
            {
                var named = ways.Ways.Where(way => Simplified(Condition(way.When) ?? new HookConstant(1m)) is not HookConstant { Value: 0m }).Select(way => Targets(way.Value)).Distinct().ToList();
                return named.Count == 1 ? named[0] : throw new Gap(ReaderCapability.CommandOnAnotherCreature, $"gap: acts on {value}");
            }
            // The loop's item (each, each.Creature).
            if (CreatureOf(value) is { Who: HookWho.Each, PetOwner: false }) return HookTarget.Each;
            if (IsHittableEnemies(value)) return HookTarget.AllEnemies;
            if (value is QueryValue { Name: "NextItem", Arguments: [var rolled] } && IsHittableEnemies(rolled)) return HookTarget.RandomEnemy;
            // The hittable enemy with the least HP (MinBy(HittableEnemies, c => c.CurrentHp)).
            if (value is QueryValue { Type: "Enumerable" or "MoreEnumerable", Name: "MinBy", Arguments: [var among, LambdaValue byHp] } && IsHittableEnemies(among) && LambdaReads(byHp, "CurrentHp")) return HookTarget.WeakestEnemy;
            // The living creatures an evoke acted on (AfterOrbEvoked's targets.Where(c => c.IsAlive)).
            if (_hook == "AfterOrbEvoked" && Unstored(value) is QueryValue { Name: "ToList", Arguments: [QueryValue { Type: "Enumerable", Name: "Where", Arguments: [ParameterValue { Name: "targets" } or NamedValue { Name: "targets" }, LambdaValue alive] }] }
                && LambdaReads(alive, "IsAlive")) return HookTarget.EvokeTargets;
            // The creature a hit landed on (AfterDamageGiven's, AfterDamageReceived's target), or whose block broke (AfterBlockBroken's: Hand Drill's Vulnerable).
            if (value is ParameterValue { Name: "target" } or NamedValue { Name: "target" } && _hook is "AfterDamageGiven" or "AfterDamageReceived" or "BeforeDamageReceived" or "AfterBlockBroken") return HookTarget.HitTarget;
            // The damage's dealer (BeforeDamageReceived's, a hit's: Thorns, Flame Barrier and Reflect hit it back).
            if (IsDealer(value) && _hook is "AfterDamageGiven" or "AfterDamageReceived" or "BeforeDamageReceived") return HookTarget.Dealer;
            // The card play's target (an enchantment's OnPlay: Inky's Weak on cardPlay.Target).
            if (IsPlayTarget(value)) return HookTarget.PlayTarget;
            if (IsOwner(value)) return HookTarget.Owner;
            // Every living player creature (CombatState.PlayerCreatures.Where(c => c.IsAlive), listed or not: Explosive's).
            if (LivingPlayerCreatures(value)) return HookTarget.LivingPlayers;
            // A player's model's living opponents (Where(combatState.GetOpponentsOf(base.Owner.Creature), c => c.IsAlive): Brimstone's), hittable or not:
            // the living enemies.
            if (_kind is ModelKind.Relic or ModelKind.Orb && LivingOpponents(value)) return HookTarget.LivingOpponents;
            // The player who played the card (cardPlay.Card.Owner.Creature).
            if (Unstored(value) is QueryValue { Name: "Creature", Of: QueryValue { Name: "Owner", Of: { } ownedCard } } && IsPlayCard(ownedCard)) return HookTarget.PlayOwner;
            if (value is QueryValue { Name: "HittableEnemies" }) return HookTarget.AllEnemies;
            if (value is QueryValue { Name: "NextItem", Arguments: [QueryValue { Name: "HittableEnemies" }] }) return HookTarget.RandomEnemy;
            if (value is QueryValue { Name: "Owner", Of: NamedValue { Name: "power" } }) return HookTarget.PowerOwner;
            // The creature added to the fight (AfterCreatureAddedToCombat's creature).
            if (value is ParameterValue { Name: "creature" } or NamedValue { Name: "creature" } && _hook == nameof(HookName.AfterCreatureAddedToCombat)) return HookTarget.Added;
            // Who applied this power (base.Applier: Covered's Intercept on its applier, decision #451), kept as its Data.
            if (_kind == ModelKind.Power && IsApplier(Unstored(value))) return HookTarget.Applier;
            throw new Gap(Other(value), $"gap: acts on {value}");
        }

        /// <summary>
        /// The power a temporary stat power applies as it lands, read from its BeforeApplied (decision #620: TemporaryPowers; Strength, Dexterity, Focus,
        /// and Thorns since decision #560, Cho Barbs' on beta), or null for any other.
        /// </summary>
        private string? TemporaryOf(string power) =>
            _game.GetType("MegaCrit.Sts2.Core.Models.Powers." + power) is { } type ? TemporaryPowers.StatOf(type, _read)?.Name : null;

        /// <summary>
        /// A power lands as a debuff at the amount read (PowerModel.GetTypeForAmount, its Type, StackType and AllowNegative read from the power's own
        /// code): a counter that can go below 0 given a constant below 0 is one, a debuff that can't is a buff then, and any other amount its Type.
        /// What a step is told as it runs is the type at the amount given then (SimModels.IsDebuffAt).
        /// </summary>
        private bool LandsAsDebuff(string power, HookValue amount)
        {
            var powerType = _game.GetType("MegaCrit.Sts2.Core.Models.Powers." + power) ?? throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: no power class {power}");
            var negative = amount is HookConstant { Value: < 0m };
            var allowNegative = Returned(powerType, "get_AllowNegative") is ConstantValue { Value: 1 };
            var counter = Returned(powerType, "get_StackType") is ConstantValue stack && EnumName(powerType.Assembly, "PowerStackType", stack.Value) == "Counter";
            var debuff = IsDebuffType(powerType);
            if (negative && counter && allowNegative) return true;
            if (negative && !allowNegative && debuff) return false;
            return debuff;
        }

        /// <summary>
        /// The class's Type is PowerType.Debuff, and its StackType PowerStackType.Counter, read from their getters (its own or a base class's). A Type
        /// worked out from the class's own true-or-false properties (the temporary stat powers': IsPositive ? Buff : Debuff, decision #670) is the
        /// way those properties' getters take for this class (TypeWays).
        /// </summary>
        public (bool Debuff, bool Counter) Kind() =>
            (IsDebuffType(_type),
             Returned(_type, "get_StackType") is ConstantValue stack && EnumName(_game, "PowerStackType", stack.Value) == "Counter");

        /// <summary>The power class's Type is PowerType.Debuff (PowerTypeOf).</summary>
        private bool IsDebuffType(Type powerType) => PowerTypeOf(powerType) is { } type && EnumName(powerType.Assembly, "PowerType", type) == "Debuff";

        /// <summary>
        /// A power class's PowerType as a number: its Type getter's constant (its own or a base class's), or, where the getter tests the class's own
        /// properties (TemporaryStrengthPower's !IsPositive ? Debuff : Buff), the constant of the first of its ways whose tests hold, each property's
        /// value its getter's constant for this class (its own override or a base class's: Piercing Wail's IsPositive is false). Null where a way's
        /// value or a test isn't a constant.
        /// </summary>
        private long? PowerTypeOf(Type powerType)
        {
            for (var current = powerType; current != null; current = current.BaseType)
            {
                if (current.GetMethods(Declared).FirstOrDefault(candidate => candidate.Name == "get_Type") is not { } getter) continue;
                if (ProgramReader.ReadReturnedValue(current, getter, _read) is ConstantValue constant) return constant.Value;
                foreach (var (when, value) in ProgramReader.ReadReturnedWays(powerType, getter, _read).Ways)
                {
                    if (HoldsForClass(powerType, when) is not { } holds) return null;
                    if (holds) return value is ConstantValue wayConstant ? wayConstant.Value : null;
                }
                return null;
            }
            return null;
        }

        /// <summary>
        /// A condition on a class's own true-or-false properties only, worked out for that class: each test's property's getter returns a constant
        /// (its own or a base class's). Null where a test is anything else.
        /// </summary>
        private bool? HoldsForClass(Type powerType, ProgramCondition condition)
        {
            if (condition.IsAlways) return true;
            foreach (var term in condition.Terms)
            {
                var all = true;
                foreach (var literal in term)
                {
                    if (literal.Test is not QueryValue { Of: NamedValue { Name: "this" }, IsProperty: true, Name: var property }
                        || Returned(powerType, "get_" + property) is not ConstantValue propertyValue) return null;
                    if (propertyValue.Value != 0 != literal.Holds) all = false;
                }
                if (all) return true;
            }
            return false;
        }

        /// <summary>
        /// The class's own PowerCmd rules (PowerRule): its AllowNegative, and its GetScaledAmountForMultiplayer's returned value (its own or
        /// PowerModel's) when its ShouldScaleInMultiplayer is true, else null. A value the reader can't follow throws (a Gap).
        /// </summary>
        public (bool AllowNegative, HookValue? Scaled) Rule()
        {
            var allowNegative = Returned(_type, "get_AllowNegative") is ConstantValue { Value: 1 };
            if (Returned(_type, "get_ShouldScaleInMultiplayer") is not ConstantValue { Value: not 0 }) return (allowNegative, null);
            var method = _type.GetMethod(nameof(MegaCrit.Sts2.Core.Models.PowerModel.GetScaledAmountForMultiplayer), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                ?? throw new Gap(ReaderCapability.MultiplayerScaling, "gap: no GetScaledAmountForMultiplayer");
            _hook = method.Name;
            return (allowNegative, Pruned(Ways(ProgramReader.ReadReturnedWays(_type, method, _read))));
        }

        /// <summary>
        /// The class's IsVisibleInternal (PowerModel.IsVisible's own part, decision #331), read from its getter (its own or PowerModel's true):
        /// shown, hidden, or shown when you applied it (LocalContext.IsMe(base.Applier)); any other value isn't read.
        /// </summary>
        public PowerVisibility Visibility() => Returned(_type, "get_IsVisibleInternal") switch
        {
            ConstantValue { Value: 0 } => PowerVisibility.Hidden,
            ConstantValue => PowerVisibility.Shown,
            QueryValue { Name: "IsMe", Type: "LocalContext", Arguments: [QueryValue { Name: "Applier", Of: NamedValue { Name: "this" } }] } => PowerVisibility.ShownWhenYouApplied,
            _ => PowerVisibility.NotRead,
        };

        /// <summary>A temporary Strength or Dexterity power's IsPositive, read from its own class (an override, or its base class's true).</summary>
        private bool IsPositive(string power) =>
            _game.GetType("MegaCrit.Sts2.Core.Models.Powers." + power) is not { } powerType || Returned(powerType, "get_IsPositive") is not ConstantValue { Value: 0 };

        /// <summary>The power can go below 0 (its AllowNegative): given less than 0, it lands as a debuff.</summary>
        private bool AllowsNegative(string power) =>
            _game.GetType("MegaCrit.Sts2.Core.Models.Powers." + power) is { } powerType && Returned(powerType, "get_AllowNegative") is ConstantValue { Value: 1 };

        /// <summary>A card class that can't be upgraded (its MaxUpgradeLevel getter returns 0: Void's, Regret's): every copy's own values are its class's.</summary>
        public bool CannotBeUpgraded()
        {
            try { return Returned(_type, "get_MaxUpgradeLevel") is ConstantValue { Value: 0 }; }
            catch (InvalidOperationException) { return false; }
        }

        /// <summary>
        /// The keys of its own values its code may change on a copy (decision #549): every one a method of its class (its OnUpgrade, an async method's body)
        /// names, where that method changes a DynamicVar (UpgradeValueBy, a BaseValue set: any call on a var that isn't a getter). A value none of its code
        /// changes is every copy's alike, its class's (Make It So's Cards: its OnUpgrade raises its Damage only). Null where a method can't be read.
        /// </summary>
        public IReadOnlySet<string>? OwnValuesItsCodeChanges()
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var changed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var type in Procs.CardCode.NestedTypes(_type).Prepend(_type))
                foreach (var method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all)))
                {
                    if (method.IsAbstract || method.Name == "get_CanonicalVars") continue;
                    List<CodeOp> ops;
                    try { ops = _read(method); }
                    catch (Exception) { return null; }
                    var named = new List<string>();
                    var changes = false;
                    for (var i = 0; i < ops.Count; i++)
                    {
                        if (ops[i].Member is not { } member || !ops[i].IsCall) continue;
                        if (member.DeclaringType.EndsWith("DynamicVarSet", StringComparison.Ordinal))
                        {
                            if (member.Name == "get_Item") { if (i > 0 && ops[i - 1].Text is { } text) named.Add(text); }
                            else if (member.Name.StartsWith("get_", StringComparison.Ordinal)) named.Add(KeyOfProperty(member.Name["get_".Length..]));
                        }
                        else if ((member.DeclaringType.EndsWith("Var", StringComparison.Ordinal) || member.DeclaringType.Contains("Var`", StringComparison.Ordinal)) && !member.Name.StartsWith("get_", StringComparison.Ordinal)) changes = true;
                    }
                    if (changes) changed.UnionWith(named);
                }
            return changed;
        }

        /// <summary>
        /// A card class acts in its owner's hand as their turn ends (its HasTurnEndInHandEffect getter returns true: CombatManager.DoTurnEnd lists the copies in
        /// hand that do, and runs each one's OnTurnEndInHand): true or false where the getter returns a constant, null where it returns anything else or isn't
        /// read (decision #510: whether a copy acts there isn't known, so what it does there isn't followed).
        /// </summary>
        public bool? ActsInHandAsTheTurnEnds()
        {
            try { return Returned(_type, "get_HasTurnEndInHandEffect") is ConstantValue { Value: var value } ? value != 0 : null; }
            catch (InvalidOperationException) { return null; }
        }

        /// <summary>
        /// A card's OnTurnEndInHand (CardModel's own protected method, given a choice context: not a hook) read into steps, `this` the copy in hand that
        /// acts (decision #503); its gap where the reader stops.
        /// </summary>
        public (IReadOnlyList<HookStep>? Steps, GapOf? Gap) TurnEndInHand(MethodInfo method)
        {
            _hook = method.Name;
            try
            {
                var body = BodySteps(method);
                if (body.Gap is { } gap) return (null, gap);
                return (body.Steps!.Where(step => step.When is not HookConstant { Value: 0m }).ToList(), null);
            }
            catch (Gap gap)
            {
                return (null, new GapOf(gap.Capability, gap.Message));
            }
            catch (Exception exception)
            {
                return (null, new GapOf(ReaderCapability.NotRead, $"gap: not read ({exception.GetType().Name}: {exception.Message})"));
            }
        }

        private ProgramValue? Returned(Type type, string method)
        {
            for (var current = type; current != null; current = current.BaseType)
                if (current.GetMethods(Declared).FirstOrDefault(candidate => candidate.Name == method) is { } found)
                    return ProgramReader.ReadReturnedValue(current, found, _read);
            return null;
        }

        // ---- conditions

        /// <summary>A step's condition as a value: an or of ands of its tests (null: always).</summary>
        private HookValue? Condition(ProgramCondition? condition)
        {
            if (condition == null || condition.IsAlways) return null;
            if (condition.IsNever) return new HookConstant(0m);
            HookValue? any = null;
            foreach (var term in condition.Terms)
            {
                HookValue? all = null;
                // A way that holds only where the hook's player is its owner reads that player's orbs as its owner's (decision #587: Loop's).
                _wayTestsHookPlayerIsOwner = TestsHookPlayerIsOwner(term);
                try
                {
                    foreach (var literal in term)
                    {
                        var test = Test(literal.Test);
                        // Asked once a hook run, at its place (a constant needs no asking).
                        if (test is not HookConstant) test = new HookTest(literal.At, test);
                        var holds = literal.Holds ? test : Not(test);
                        all = all == null ? holds : new HookMath(HookOperation.And, all, holds);
                    }
                }
                finally { _wayTestsHookPlayerIsOwner = false; }
                all ??= new HookConstant(1m);
                any = any == null ? all : new HookMath(HookOperation.Or, any, all);
            }
            return Simplified(any!);
        }

        private static HookValue Not(HookValue value) => value switch
        {
            HookConstant constant => new HookConstant(constant.Value == 0m ? 1m : 0m),
            HookNot not => not.Inner,
            _ => new HookNot(value),
        };

        /// <summary>A test decided by constants is its answer (an and with a false part is false, a true part says nothing).</summary>
        private static HookValue Simplified(HookValue value)
        {
            if (value is not HookMath { Operation: HookOperation.And or HookOperation.Or } math) return value;
            var left = Simplified(math.Left);
            var right = Simplified(math.Right);
            if (math.Operation == HookOperation.And)
            {
                if (left is HookConstant { Value: 0m } || right is HookConstant { Value: 0m }) return new HookConstant(0m);
                if (left is HookConstant) return right;
                if (right is HookConstant) return left;
            }
            else
            {
                if (left is HookConstant { Value: not 0m } || right is HookConstant { Value: not 0m }) return new HookConstant(1m);
                if (left is HookConstant) return right;
                if (right is HookConstant) return left;
            }
            return math with { Left = left, Right = right };
        }

        /// <summary>
        /// The property of its own a monster's code compares its next move with (this.NextMove against this.BurnBrightForMeState, either way round), or
        /// null for any other comparison.
        /// </summary>
        private static string? NextMoveProperty(ProgramValue left, ProgramValue right)
        {
            static bool IsNextMove(ProgramValue value) => Unstored(value) is QueryValue { IsProperty: true, Name: "NextMove", Of: NamedValue { Name: "this" } };
            static string? OwnMove(ProgramValue value) => Unstored(value) is QueryValue { IsProperty: true, Name: var name, Of: NamedValue { Name: "this" }, ValueType: "MoveState" } ? name : null;
            return IsNextMove(left) ? OwnMove(right) : IsNextMove(right) ? OwnMove(left) : null;
        }

        /// <summary>
        /// A test of the run and the model's own state alone (decision #594), fixed for the fight: built of constants, its own questions (a method of its
        /// class that only asks, Get/Is/Has/Can, with such arguments: Fur Coat's GetMarkedCoords(), whose marks only its hooks outside fights set) and the
        /// room its owner's run is in (base.Owner.RunState.CurrentMapPoint, or its CurrentRoom: the one thing of the run the adapter's evaluator reads), and what they're asked
        /// (Contains, a property, a field). Never a hook's parameter, the fight, a creature, anything else of the run, or its own plain state (a field its
        /// fight hooks may store).
        /// </summary>
        private bool FixedForTheFight(ProgramValue test)
        {
            var reaches = false;
            bool Fixed(ProgramValue value)
            {
                switch (Unstored(value))
                {
                    case ConstantValue or NullValue:
                        return true;
                    case CompareValue compare:
                        return Fixed(compare.Left) && Fixed(compare.Right);
                    // The room the run is in, the one thing of the run the evaluator reads: where the map shows you, or the room itself (decision #877:
                    // Tormentous Collar's base.Owner.RunState.CurrentRoom, tested for an elite's), which a fight never leaves.
                    case QueryValue { Name: "CurrentMapPoint" or "CurrentRoom", IsProperty: true, Of: QueryValue { Name: "RunState", IsProperty: true, Of: QueryValue { Name: "Owner", IsProperty: true, Of: NamedValue { Name: "this" } } } }:
                        reaches = true;
                        return true;
                    // The fight's run's room (decision #877: Booming Conch's combatState.RunState.CurrentRoom): a relic's owner's run is the fight's, so it's
                    // that room, asked through its owner's run where the adapter decides it (TheOwnersRun).
                    case QueryValue { Name: "CurrentRoom", IsProperty: true, Of: QueryValue { Name: "RunState", IsProperty: true, Of: { } fight } } when IsTheFight(fight):
                        reaches = true;
                        return true;
                    case QueryValue { Of: NamedValue { Name: "this" }, IsProperty: false, Name: var asked } own when own.Type == _type.Name && AsksOnly(asked):
                        reaches = true;
                        return own.Arguments.All(Fixed);
                    case QueryValue { Of: { } receiver and not NamedValue, Name: not ".ctor" } query:
                        return Fixed(receiver) && query.Arguments.All(Fixed);
                    default:
                        return false;
                }
            }
            return Fixed(test) && reaches;
        }

        /// <summary>
        /// A relic's test of the fight's run (FixedForTheFight) asked through its owner's run, the same run (decision #877: Booming Conch's
        /// combatState.RunState.CurrentRoom as base.Owner.RunState.CurrentRoom), as the adapter's evaluator reads a run's room only through a player or the
        /// fight, and binds no hook parameter where it decides the board.
        /// </summary>
        private static ProgramValue TheOwnersRun(ProgramValue test) => test.Map(part =>
            part is QueryValue { Name: "RunState", IsProperty: true, Of: { } fight } run && IsTheFight(fight) ? run with { Of = OwnerOfThis } : null);

        /// <summary>The model's owner (base.Owner): a relic's player.</summary>
        private static readonly QueryValue OwnerOfThis = new("RelicModel", "Owner", NamedValue.This, Array.Empty<ProgramValue>(), "Player") { IsProperty = true };

        /// <summary>
        /// A model of the fight itself, on no creature and no card, read as a power is (decision #695: a Dread act's dominion, the run's modifiers): its
        /// tests and values of the room the fight is in are decided on the board (decision #701).
        /// </summary>
        private bool IsFightsOwn => _kind == ModelKind.Power && !Derives(_type, "PowerModel");

        /// <summary>
        /// A test or a number of the room the fight is in alone (decision #701), fixed for the fight: built of constants, ways of them on such tests, and
        /// what the room is asked (its class, its encounter's slots, weakness and room type: a property, a count), the room reached as a creature of the
        /// fight's combat state's run's room (creature.CombatState?.RunState.CurrentRoom, a ?. chain or not: every creature in the fight has the fight's
        /// combat state). Never a hook's parameter's own state, anything else of the run, or the model's own state.
        /// </summary>
        private bool OfTheFightsRoom(ProgramValue value)
        {
            var reaches = false;
            bool Fixed(ProgramValue part)
            {
                switch (Unstored(part))
                {
                    case ConstantValue or NullValue:
                        return true;
                    case CompareValue compare:
                        return Fixed(compare.Left) && Fixed(compare.Right);
                    case ConditionValue condition:
                        return condition.Condition.Literals.All(literal => Fixed(literal.Test));
                    case WaysValue ways:
                        return ways.Ways.All(way => way.When.Literals.All(literal => Fixed(literal.Test)) && Fixed(way.Value));
                    // The fight's combat state, as a creature of it has it (tested as there on the ?. chain's way).
                    case QueryValue { Name: "CombatState", IsProperty: true, Of: { } creatureOf } when CreatureOf(creatureOf) != null:
                        return true;
                    // The room the fight's run is in (RunState.CurrentRoom of the fight's combat state): the one thing of the run read here.
                    case QueryValue { Name: "CurrentRoom", IsProperty: true, Of: QueryValue { Name: "RunState", IsProperty: true, Of: { } runOf } }:
                        reaches = true;
                        return Fixed(runOf) && Unstored(runOf) is QueryValue { Name: "CombatState" } or WaysValue;
                    case QueryValue { Name: "is", Of: { } tested }:
                        return Fixed(tested);
                    case QueryValue { Of: { } receiver and not NamedValue, Name: not ".ctor", Arguments.Count: 0 }:
                        return Fixed(receiver);
                    default:
                        return false;
                }
            }
            return Fixed(value) && reaches;
        }

        /// <summary>
        /// A board test or value of the fight (decision #701) with each creature's combat state read as the fight's (<see cref="ProgramEvaluator.TheFight"/>,
        /// which the adapter binds to the fight read): the creature itself is never on the board where it's asked (the one joining).
        /// </summary>
        private ProgramValue AsTheFights(ProgramValue value) => value.Map(part =>
            part is QueryValue { Name: "CombatState", IsProperty: true, Of: { } creatureOf } && CreatureOf(creatureOf) != null ? new NamedValue(ProgramEvaluator.TheFight) : null);

        /// <summary>A hook the game calls as a card changes piles (Hook.AfterCardChangedPiles, then its Late pass).</summary>
        private static bool IsPileChange(string? hook) => hook is "AfterCardChangedPiles" or "AfterCardChangedPilesLate";

        /// <summary>The pile a pile change's card is in now (its card parameter's Pile, kept in a local or not).</summary>
        private static bool IsMovedCardsPile(ProgramValue value) =>
            Unstored(value) is QueryValue { Name: "Pile", Of: { } movedCard } && Unstored(movedCard) is ParameterValue { Name: "card" } or NamedValue { Name: "card" };

        /// <summary>A method that only asks by its name (Get, Is, Has, Can), as the adapter's evaluator calls one.</summary>
        private static bool AsksOnly(string name) =>
            name.StartsWith("Get", StringComparison.Ordinal) || name.StartsWith("Is", StringComparison.Ordinal) || name.StartsWith("Has", StringComparison.Ordinal)
            || name.StartsWith("Can", StringComparison.Ordinal);

        /// <summary>One test the code makes, as a value that's 1 when it holds.</summary>
        private HookValue Test(ProgramValue test)
        {
            switch (test)
            {
                // The drawn card's canonical cost tested before its roll (Confused's card.EnergyCost.Canonical < 0: no roll, decision #719): the roll's own.
                case CompareValue { Operator: Comparison.Less or Comparison.GreaterOrEqual, Left: QueryValue { Name: "Canonical", Of: { } canonicalOf }, Right: ConstantValue { Value: 0 } } canonical
                    when _drawnCostTestHolds && Unstored(canonicalOf) is QueryValue { Name: "EnergyCost", Of: { } costOf } && IsEventCard(Unstored(costOf)):
                    return new HookConstant(canonical.Operator == Comparison.Less ? 0m : 1m);
                // The drawn card's pile tested against the hand before its roll (Slither's base.Card.Pile.Type != PileType.Hand, decision #725): the roll's own
                // (SimEngine.RollDrawnCost rolls no card that left its owner's hand in the draw's early pass).
                case CompareValue { Operator: Comparison.Equal or Comparison.NotEqual, Right: ConstantValue pile } inHand
                    when _drawnCostTestHolds && Unstored(inHand.Left) is QueryValue { Name: "Type", Of: { } pileOf } && Unstored(pileOf) is QueryValue { Name: "Pile", Of: { } pileCard }
                         && (IsEventCard(Unstored(pileCard)) || _kind == ModelKind.Enchantment && IsModelCard(pileCard)) && EnumName(_game, "PileType", pile.Value) == "Hand":
                    return new HookConstant(inHand.Operator == Comparison.Equal ? 1m : 0m);
                // The card a pile change moved now in its owner's run deck, or not (AfterCardChangedPiles' card.Pile.Type == PileType.Deck: Book of Five Rings',
                // Lucky Fysh's, decision #878): HookFact.MovedIntoTheDeck.
                case CompareValue { Operator: Comparison.Equal or Comparison.NotEqual, Right: ConstantValue deck } intoTheDeck
                    when IsPileChange(_hook) && Unstored(intoTheDeck.Left) is QueryValue { Name: "Type", Of: { } deckOf } && IsMovedCardsPile(deckOf)
                         && EnumName(_game, "PileType", deck.Value) == "Deck":
                    return intoTheDeck.Operator == Comparison.Equal ? new HookFactValue(HookFact.MovedIntoTheDeck) : Not(new HookFactValue(HookFact.MovedIntoTheDeck));
                // The pile it moved to tested as there (pile != null before its type is tested): one into the deck is in one (decision #878), and a test of its
                // type follows it.
                case var movedPile when IsPileChange(_hook) && IsMovedCardsPile(movedPile):
                    return new HookConstant(1m);
                // A monster's next move compared with a move a property of its own holds (Queen's base.NextMove == BurnBrightForMeState: decision #427).
                case CompareValue { Operator: Comparison.Equal or Comparison.NotEqual } sameMove when _kind == ModelKind.Monster && NextMoveProperty(sameMove.Left, sameMove.Right) is { } moveProperty:
                {
                    var isIt = new HookFactValue(HookFact.NextMoveIs) { Of = moveProperty };
                    return sameMove.Operator == Comparison.Equal ? isIt : new HookMath(HookOperation.Equal, isIt, new HookConstant(0m));
                }
                // The run on the Dread ascension, tested (Ceremonial Beast's RitualAmount: IsDread() ? 2 : 0): decision #275.
                case QueryValue { Type: "AscensionHelper", Name: "IsDread", Arguments.Count: 0 }:
                    return new HookFactValue(HookFact.Dread);
                // A test of the run and its own state alone (decision #594: Fur Coat's GetMarkedCoords() and its Contains of the run's current room),
                // fixed for the fight: decided where the adapter reads the board, kept as its own field.
                case QueryValue or CompareValue when _kind == ModelKind.Relic && FixedForTheFight(test):
                {
                    var field = HookField.BoardPrefix + test;
                    BoardTests[(_type.Name, field)] = TheOwnersRun(test);
                    return new HookMath(HookOperation.NotEqual, new HookField(field), new HookConstant(0m));
                }
                // A test of the room the fight is in alone (decision #701: Waterfall Giant's dominion's array[0].CombatState?.RunState.CurrentRoom is CombatRoom), by a
                // fight's own listener: decided where the adapter reads the board, as a relic's test of the run is.
                case QueryValue or CompareValue when IsFightsOwn && OfTheFightsRoom(test):
                {
                    var field = HookField.BoardPrefix + test;
                    BoardTests[(_type.Name, field)] = AsTheFights(test);
                    return new HookMath(HookOperation.NotEqual, new HookField(field), new HookConstant(0m));
                }
                // A nullable tested for a value (switch (card.Pile?.Type) tests HasValue first): none where a way is null, one where it's made, way
                // by way.
                case QueryValue { Name: "HasValue", Of: { } nullable } when HasValueOf(Unstored(nullable)) is { } hasValue:
                    return Test(hasValue);
                // The costed card's pile tested as there (card.Pile?.Type: Free Attack's, Veilpiercer's): every card whose cost a simulation asks is in
                // one (your hand, or the play pile as it's played: SimEngine.HandCost).
                case QueryValue { Name: "Pile", Of: { } costedPileOf } when IsCostHook(_hook) && IsEventCard(Unstored(costedPileOf)):
                    return new HookConstant(1m);
                // The played card's pile tested as there as its play begins (cardPlay.Card.Pile?.Type in BeforeCardPlayed: Free Attack's, Veilpiercer's):
                // CardModel.OnPlayWrapper puts it into the play pile first (CardPileCmd.AddDuringManualCardPlay, or CardPileCmd.Add for an auto-play).
                case QueryValue { Name: "Pile", Of: { } playedPileOf } when IsPlayedAtItsStart(Unstored(playedPileOf)):
                    return new HookConstant(1m);
                // A pick from the owner's hand tested as there, in the condition of the step it guards (FreeInHandStep: the step acts on what the
                // hand holds).
                case QueryValue { Name: "NextItem", Arguments: [var picked] } when _handPickHolds && FromOwnersHand(picked):
                    return new HookConstant(1m);
                // Its kept card tested as there (MusicBox's CardBeingPlayed): one is kept, whichever card play's.
                case var kept when KeptCard(kept) is { } keptField:
                    return new HookMath(HookOperation.NotEqual, new HookField(keptField), new HookConstant(0m));
                // A card play its code keeps, tested as there (Stretch's data's cardPlay != null): one is kept, whichever.
                case var keptPlay when KeptPlay(keptPlay) is { } playField:
                    return new HookMath(HookOperation.NotEqual, new HookField(playField), new HookConstant(0m));
                // The card play the hook is given, tested as there (AfterModifyingBlockAmount's cardPlay: a block from a card play).
                case ParameterValue { Name: "cardPlay" } or NamedValue { Name: "cardPlay" } when _hook == nameof(HookName.AfterModifyingBlockAmount):
                    return new HookMath(HookOperation.NotEqual, new HookFactValue(HookFact.PlaySerial), new HookConstant(0m));
                // Whether the affliction the hook puts on the drawn card can go on it (ModelDb.Affliction<Bound>().CanAfflict(card)): the step's own test.
                case QueryValue { Name: "CanAfflict", Arguments: [var askedCard], Of: { } canonical } when _afflictsDrawn is { } putOn && IsEventCard(Unstored(askedCard))
                    && Unstored(canonical) is QueryValue { Name: "Affliction", GenericArguments: [var askedOf] } && askedOf == putOn:
                    return new HookConstant(1m);
                // A card's own block (card.GainsBlock), its enchantment there or its enchantment's block (card.Enchantment?.GainsBlock: Stretch's GainsBlock), for
                // the card played or the damage's or block's card.
                case QueryValue { Name: "GainsBlock", Of: { } gainsOf } when CardNamed(gainsOf) is { } gainer:
                    return new HookFactValue(HookFact.CardGainsBlock) { Of = CardOf(gainer) };
                case QueryValue { Name: "GainsBlock", Of: { } enchantmentGains } when Unstored(enchantmentGains) is QueryValue { Name: "Enchantment", Of: { } enchantedOf } && CardNamed(enchantedOf) is { } enchanted:
                    return new HookFactValue(HookFact.EnchantmentGainsBlock) { Of = CardOf(enchanted) };
                case QueryValue { Name: "Enchantment", Of: { } enchantmentOf } when CardNamed(enchantmentOf) is { } hasEnchantment:
                    return new HookFactValue(HookFact.CardEnchanted) { Of = CardOf(hasEnchantment) };
                // A static method of its own class giving a true-or-false (Stretch's GainsBlock(card)): its body's returned value, its parameters the arguments.
                case QueryValue { Of: null, Name: var ownStatic, Arguments: var ownArguments, Type: var ownClass } when ownClass == _type.Name && OwnStaticTest(ownStatic, ownArguments) is { } returned:
                    return Test(returned);
                // One of its own true-or-false methods (Doom's ShouldDoomTrigger(participants)): its body's returned value, its parameters the arguments.
                case QueryValue { Of: NamedValue { Name: "this" }, IsProperty: false, Name: var ownMethod, Arguments: var methodArguments, Type: var methodClass } when methodClass == _type.Name
                    && OwnStaticTest(ownMethod, methodArguments, isStatic: false) is { } ownReturned:
                    return Test(ownReturned);
                // ShouldPlay asked for an auto-play (autoPlayType != AutoPlayType.None: Enthralled's, decision #524): the simulator asks it only where
                // CardCmd.AutoPlay does (SimEngine.ShouldPlay), whose type is Default or SlyDiscard, never None (Hook.ShouldPlay's None is CardModel.CanPlay's,
                // a play from the hand, which no simulation asks).
                case ParameterValue { Name: "autoPlayType" } or NamedValue { Name: "autoPlayType" } when _hook == nameof(HookName.ShouldPlay):
                    return new HookConstant(1m);
                // A card's own pile tested as there, or as a fight's pile (Melancholy's base.Pile?.IsCombatPile, decision #524): a card is a listener only from
                // its owner's fight piles (CombatState.IterateHookListeners: PlayerCombatState.AllPiles, the hand, draw, discard, exhaust and play piles,
                // every one a fight's: PileType.IsCombatPile).
                case QueryValue { Name: "Pile", Of: NamedValue { Name: "this" } } when _kind == ModelKind.Card:
                    return new HookConstant(1m);
                case QueryValue { Name: "IsCombatPile", Of: { } combatPileOf } when _kind == ModelKind.Card && Unstored(combatPileOf) is QueryValue { Name: "Pile", Of: NamedValue { Name: "this" } }:
                    return new HookConstant(1m);
                // The fight is over or ending (CombatManager.Instance.IsOverOrEnding: Doom's turn-end kill waits on it not being).
                case QueryValue { Type: "CombatManager", Name: "IsOverOrEnding" }:
                    return new HookFactValue(HookFact.FightEnding);
                // A list of creatures the code works out has any, or any that pass a filter (GetDoomedCreatures(side).Count, Count(creatures, c => ...),
                // tested as true or false).
                case var countedList when CountOfList(countedList) is { } counted:
                    return new HookMath(HookOperation.NotEqual, counted, new HookConstant(0m));
                // Every creature of a list the code works out passes a test (decision #431: Reattach's All(GetOtherSegments(), s => s.IsDead); Surrounded's
                // All(HittableEnemies, e => e.HasPower<BackAttackLeftPower>())): none of them fails it.
                case QueryValue { Type: "Enumerable", Name: "All", Arguments: [var allOf, LambdaValue everyOne] } when CreatureList(allOf) is { } allListed:
                {
                    var fails = Not(ItemTest(everyOne, isResult: false));
                    return new HookMath(HookOperation.Equal, new HookCount(allListed.Over, allListed.Where == null ? fails : Simplified(new HookMath(HookOperation.And, allListed.Where, fails))), new HookConstant(0m));
                }
                // Any of a hit's results passes a test (decision #422: Suck's Any of a hit's results left once its pets' owners' are taken out).
                case var anyResult when AnyOfHitResults(anyResult) is { } anyOf:
                    return anyOf;
                // A result's receiver is a pet (r.Receiver.IsPet), or any creature the code names is.
                case QueryValue { Name: "IsPet", Of: { } petOf } when CreatureOf(petOf) is { PetOwner: false } pet:
                    return CreatureFact(HookFact.CreatureIsPet, pet);
                // A creature's HP bar shows infinite HP (Hellraiser's IsInfinite(c.HpDisplay) over the hittable enemies, decision #718): SimEnemy.HpShownInfinite.
                case QueryValue { Name: "IsInfinite", Arguments: [QueryValue { Name: "HpDisplay", Of: { } shownOf }] } when CreatureOf(shownOf) is { PetOwner: false } shown:
                    return CreatureFact(HookFact.CreatureHpShownInfinite, shown);
                // A power's own question asked of it on a creature (c.GetPower<DoomPower>().IsOwnerDoomed(): its owner's HP at most its amount), read from
                // that power's code for that creature (ModelSpec.Tests).
                case QueryValue { IsProperty: false, Name: var question, Arguments.Count: 0, Of: { } asked } when Getter(asked) is { Relic: false } got && IsPowerQuestion(got.Model, question):
                    return CreatureFact(HookFact.CreaturePowerTest, got.Holder) with { Of = got.Model + "." + question };
                // Every power on a creature answers that its death sets off Fatal (c.Powers.All(p => p.ShouldOwnerDeathTriggerFatal()): Book Repair Knife's).
                case QueryValue { Type: "Enumerable", Name: "All", Arguments: [QueryValue { Name: "Powers", Of: { } powersOf }, LambdaValue fatal] }
                    when CreatureOf(powersOf) is { } dying && LambdaReads(fatal, "ShouldOwnerDeathTriggerFatal"):
                    return CreatureFact(HookFact.CreatureDeathSetsOffFatal, dying);
                // A creature's monster is a class (command.Attacker?.Monster is Osty, way by way for a null-conditional chain): the pet the simulator
                // keeps for a player when it's the class Player.Osty gets (read from its code); any other class is a gap.
                case QueryValue { Name: "is", Of: { } monsterOf, Type: var monsterClass } when Unstored(monsterOf) is WaysValue or QueryValue { Name: "Monster" }:
                {
                    // Any other monster class of a creature the code names (base.Owner.Monster is BowlbugRock: Imbalanced's; AfterBlockBroken's target.Monster
                    // is Tunneler: Burrowed's): the enemy's monster (SimEnemy.Monster).
                    HookValue MonsterIs(ProgramValue monster) => monster is NullValue ? new HookConstant(0m)
                        : Unstored(monster) is QueryValue { Name: "Monster", Of: { } creatureOf } && CreatureOf(creatureOf) is { } creature && monsterClass == OstyClass()
                            ? CreatureFact(HookFact.CreatureIsPet, creature)
                            : Unstored(monster) is QueryValue { Name: "Monster", Of: { } namedOf } && CreatureOf(namedOf) is { PetOwner: false } named && IsMonsterClass(monsterClass)
                                ? CreatureFact(HookFact.CreatureMonsterIs, named) with { Of = monsterClass }
                            // A class the game's monsters are built on (creature.Monster is DecimillipedeSegment: Reattach's, decision #431): any of the monster
                            // classes built on it.
                            : Unstored(monster) is QueryValue { Name: "Monster", Of: { } baseOf } && CreatureOf(baseOf) is { PetOwner: false } based && MonsterClassesBuiltOn(monsterClass) is { Count: > 0 } builtOn
                                ? builtOn.Select(concrete => (HookValue)(CreatureFact(HookFact.CreatureMonsterIs, based) with { Of = concrete })).Aggregate((left, right) => new HookMath(HookOperation.Or, left, right))
                                : throw new Gap(ReaderCapability.Osty, $"gap: tests {monster} is {monsterClass}");
                    return Unstored(monsterOf) is WaysValue monsterWays
                        ? new HookWays(monsterWays.Ways.Select(way => new HookWay(Condition(way.When) ?? new HookConstant(1m), MonsterIs(way.Value))).ToList())
                        : MonsterIs(monsterOf);
                }
                // A creature's pet owner tested as there (osty.Creature.PetOwner != null: Sic 'Em's): the creature is a player's pet.
                case QueryValue { Name: "PetOwner" } petOwner when CreatureOf(petOwner) is { PetOwner: true } owner:
                    return CreatureFact(HookFact.CreatureThere, owner);
                // An attack its data keeps, tested as there (commandToModify as a truth): one is bound to it (decision #228).
                case var keptAttack when KeptAttack(keptAttack) is { } keptField:
                    return new HookMath(HookOperation.NotEqual, new HookField(keptField), new HookConstant(0m));
                // The attack is a card's (command.ModelSource is CardModel), or has a model as its source at all (command.ModelSource): the simulator's
                // attacks are its plays', each a card's.
                case var attackSource when IsAttackCard(attackSource):
                    return new HookFactValue(HookFact.AttackFromCard);
                // The attack's first result on a creature the code names, tested as there (Skittish's damageResult != null: decision #421).
                case var resultOn when AttackResultOn(resultOn) is { } receiver:
                    return CreatureFact(HookFact.AttackResultOn, receiver);
                // The HP that result took past block, tested as true or false (Skittish's damageResult.UnblockedDamage != 0).
                case QueryValue { Name: "UnblockedDamage", Of: { } firstResult } when AttackResultOn(firstResult) is { } unblockedOn:
                    return new HookMath(HookOperation.NotEqual, CreatureFact(HookFact.AttackUnblockedOn, unblockedOn), new HookConstant(0m));
                case CompareValue compare:
                    return Compare(compare);
                // The count of a list of a pool's cards tested as true or false (Crossbow's if (readOnlyList.Count == 0) return, compiled as a branch on the
                // count): whether it holds a card (decision #690).
                case QueryValue { Name: "Count" } poolCount when PoolCountCompare(new CompareValue(Comparison.NotEqual, poolCount, new ConstantValue(0))) is { } poolHolds:
                    return poolHolds;
                // A power of a list it keeps (KeepPowerStep) is one of an interface's classes that applies the power told's class inside (decision #494: Unsettling
                // Lamp's DoubledPowers.OfType<ITemporaryPower>().Any(p => p.InternallyAppliedPower.GetType() == power.GetType())).
                case QueryValue { Type: "Enumerable", Name: "Any", Arguments: [QueryValue { Name: "OfType", GenericArguments: [var face], Arguments: [var keptList] }, LambdaValue appliesInside] }
                    when Unstored(keptList) is QueryValue { Of: NamedValue { Name: "this" }, Name: var listProperty } && KeptPowerList(ProgramReader.OwnPropertyPrefix + listProperty) is { } powerList
                    && TestsTheClassAppliedInside(appliesInside):
                    return KeptClassAppliesInside(powerList, face);
                // A copy of its own class on its owner with its applier (decision #454: Covered's AfterRemoved,
                // oldOwner.GetPowerInstances<CoveredPower>().Any(c => c.Applier == base.Applier)): its copies as they stand, each with its applier.
                case QueryValue { Type: "Enumerable", Name: "Any", Arguments: [var instances, LambdaValue sameApplier] }
                    when _kind == ModelKind.Power && OwnersPowersOf(instances) == _type.Name && TestsSameApplier(sameApplier):
                    return new HookFactValue(HookFact.CopyWithApplier) { Creature = new HookCreature(HookWho.Owner) };
                // A true-or-false property of another power on a creature the code names (decision #454: Covered's interceptPower.IsCovering), whose getter
                // compares the count of a list of that power's own data that holds creatures with a number: that list's count (HookFact.ListCount).
                case QueryValue { IsProperty: true, Name: var otherProperty, Of: { } otherOf, Type: var otherClass }
                    when _kind == ModelKind.Power && otherClass != _type.Name && PowerHolder(otherOf) is { } otherHolder && OtherPowersListTest(otherClass, otherProperty, otherHolder) is { } listTest:
                    return listTest;
                // An enchantment's status tested as true or false (Normal is 0: Swift's and Sown's status == Normal): its state, not 0.
                case QueryValue { Name: "Status", Of: NamedValue { Name: "this" }, Type: "EnchantmentModel" } when _kind == ModelKind.Enchantment:
                    return new HookMath(HookOperation.NotEqual, new HookField("Status"), new HookConstant(0m));
                // A question to the fight's log tested: there's any (Any), or its count isn't 0.
                case QueryValue { Name: "Count" or "Any" } logged when ProgramReader.ReadsHistory(logged):
                    return logged.Name == "Any" ? History(logged) : new HookMath(HookOperation.NotEqual, History(logged), new HookConstant(0m));
                // Its last entry of some tested as there (decision #910: History Course's LastOrDefault(...)?.CardPlay.Card, != null): there's any of them.
                // Its play's card is there where the entry is (CardPlay.Card is never null).
                case QueryValue { Name: "LastOrDefault" } last when LastPlayAsked(last) is { } lastOf:
                    return new HookHistory(lastOf) { Any = true };
                case QueryValue { Name: "Card" } lastCard when CardOfLastPlay(lastCard) is { } cardOf:
                    return new HookHistory(cardOf) { Any = true };
                // The owner's hand is empty (GetPile(Hand, owner).IsEmpty), or has cards (its Count tested as true or false).
                case QueryValue { Name: "IsEmpty", Of: { } emptyPile } when IsOwnersHand(emptyPile):
                    return new HookMath(HookOperation.Equal, new HookFactValue(HookFact.OwnerHandCount), new HookConstant(0m));
                case QueryValue { Name: "Count", Of: { } countedCards } when IsOwnersHandCards(countedCards):
                    return new HookMath(HookOperation.NotEqual, new HookFactValue(HookFact.OwnerHandCount), new HookConstant(0m));
                // The owner holds potions (base.Owner.Potions.Any(): Belt Buckle's, decision #313).
                case QueryValue { Type: "Enumerable", Name: "Any", Arguments: [var potions] } when IsOwnersPotions(potions):
                    return new HookMath(HookOperation.NotEqual, new HookFactValue(HookFact.OwnerPotionCount), new HookConstant(0m));
                // Its own data's Remove(cardPlay.Card, out value): what it bound to the play is taken, 1 when there was one.
                case var take when IsTakeBound(take):
                    return new HookFactValue(HookFact.TakeBound);
                // A number added to a set of its own, its result tested (decision #763: Lullaby's paidCompletions.Add(completion), Conductor's Baton's
                // _triggeredCompletions'): 1 when the set didn't hold it, the set holding it after.
                case QueryValue { Name: "Add", Of: { } numberSetOf, Arguments: [var addedNumber] } when NumberSetOf(numberSetOf) is { } numberSet:
                    return new HookKeptAdd(numberSet, Value(addedNumber));
                // A true-or-false plain field of its own data (Yah's triggeredThisTurn): its state, 1 when set.
                case QueryValue { Name: var dataField, Of: { } dataOf, Arguments.Count: 0, ValueType: "Int32" or "Boolean" or "Decimal" } when ProgramReader.IsOwnData(dataOf):
                    return new HookMath(HookOperation.NotEqual, new HookField(ProgramReader.OwnDataPrefix + dataField), new HookConstant(0m));
                // A null check of the creator of a made card: the simulator's made cards always have one (a player).
                case NamedValue { Name: "creator" }:
                    return new HookConstant(1m);
                // A roll over the hittable enemies found one: there's one to hit (Rng.NextItem of an empty list is null). Read as always there, a play that won
                // the fight had Kusarigama flash in its simulation, which flashes under this test, where the game's roll found no one (issue #75).
                case StoredValue { Value: QueryValue { Name: "NextItem", Arguments: [var rolledAmong] } } when IsHittableEnemies(rolledAmong):
                    return new HookMath(HookOperation.NotEqual, new HookFactValue(HookFact.HittableEnemyCount), new HookConstant(0m));
                case QueryValue { Name: "NextItem", Arguments: [var rolledAmongThem] } when IsHittableEnemies(rolledAmongThem):
                    return new HookMath(HookOperation.NotEqual, new HookFactValue(HookFact.HittableEnemyCount), new HookConstant(0m));
                // A value the code kept in a local and tests (int count = ...; if (count != 0)): the value it kept.
                case StoredValue storedTest:
                    return Test(storedTest.Value);
                // The card played's tag, or the costed card's (a cost or keyword pass's: Phantom Blades' Shivs, decision #491).
                // A draw hook's card drawn (Hellraiser's `card.Tags.Contains(CardTag.Strike)`): its profile's tags (SimDrawCard.Tags, kept where a listener asks them).
                case QueryValue { Name: "Contains", Arguments: [QueryValue { Name: "Tags", Of: { } tagsOf }, ConstantValue tag] }
                    when IsPlayCard(tagsOf) || (IsCostHook(_hook) || IsDrawHook(_hook)) && IsEventCard(tagsOf):
                    return EnumName(_game, "CardTag", tag.Value) is { } tagName && EnumNames.TryParse<SimCardTag>(tagName, out _)
                        ? new HookFactValue(HookFact.CardTag) { Of = tagName } : throw new Gap(ReaderCapability.CardFacts, $"gap: tests the card's tag {tag.Value}");
                // The tag of the card a damage comes from (cardSource.Tags.Contains: Phantom Blades' Shivs, decision #491), the damage's card's (SimCard.Tags).
                case QueryValue { Name: "Contains", Arguments: [QueryValue { Name: "Tags", Of: { } sourceTagsOf }, ConstantValue sourceTag] } when IsSourceCard(Unstored(sourceTagsOf)):
                    return EnumName(_game, "CardTag", sourceTag.Value) is { } sourceTagName && EnumNames.TryParse<SimCardTag>(sourceTagName, out _)
                        ? new HookFactValue(HookFact.SourceCardTag) { Of = sourceTagName } : throw new Gap(ReaderCapability.CardFacts, $"gap: tests the damage's card's tag {sourceTag.Value}");
                // The card exhausted is an Ethereal one its owner's turn end exhausts (AfterCardExhausted's causedByEthereal).
                case ParameterValue { Name: "causedByEthereal" } or NamedValue { Name: "causedByEthereal" } when _hook == "AfterCardExhausted":
                    return new HookFactValue(HookFact.CausedByEthereal);
                // Whether the card drawn is the hand's draw as its owner's turn starts (decision #871): a simulated draw never is (HookFact.HandDraw).
                case NamedValue { Name: "fromHandDraw" } or ParameterValue { Name: "fromHandDraw" }:
                    return new HookFactValue(HookFact.HandDraw);
                // A power application's card tested as there (Unsettling Lamp's cardSource == null, decision #494): a card's own application.
                case var powersCard when IsPowersCard(powersCard):
                    return new HookMath(HookOperation.NotEqual, new HookFactValue(HookFact.PowerCardSource), new HookConstant(0m));
                case var sourceCard when IsSourceCard(sourceCard):
                    return new HookFactValue(HookFact.FromCard);
                // The card a damage comes from is in a pile (cardSource.Pile, tested as there): every card a simulation's damage comes from is (decision #231).
                case var sourcePile when IsSourcePile(sourcePile):
                    return new HookFactValue(HookFact.FromCard);
                // The card play a Modify hook is given (cardPlay, tested as there): the damage's or block's play.
                case ParameterValue { Name: "cardPlay" } or NamedValue { Name: "cardPlay" } when DamageHooks.Contains(_hook):
                    return new HookFactValue(HookFact.FromPlay);
                // A value of several ways (a null-conditional chain: base.Applier?.Player) tested as true: a way holds and its value is true.
                case WaysValue ways:
                {
                    HookValue? any = null;
                    foreach (var (when, wayValue) in ways.Ways)
                    {
                        var way = Simplified(new HookMath(HookOperation.And, Condition(when) ?? new HookConstant(1m), Test(wayValue)));
                        any = any == null ? way : new HookMath(HookOperation.Or, any, way);
                    }
                    return Simplified(any ?? new HookConstant(0m));
                }
                case NullValue:
                    return new HookConstant(0m);
                // A constant tested as true or false (a ?? false's false: Stretch's GainsBlock).
                case ConstantValue constantTest:
                    return new HookConstant(constantTest.Value != 0 ? 1m : 0m);
                // A true-or-false the code worked out on several ways and kept (bool flag = a && b && c): its condition.
                case ConditionValue kept:
                    return Condition(kept.Condition) ?? new HookConstant(1m);
                // Who applied this power: there is one (base.Applier), a player (base.Applier.Player).
                case var applier when IsApplier(applier):
                    return new HookFactValue(HookFact.HasApplier);
                case var applierPlayer when IsApplierPlayer(applierPlayer):
                    return new HookFactValue(HookFact.ApplierIsPlayer);
                // A death the game held back (AfterDeath's wasRemovalPrevented: Fairy in a Bottle, Lizard Tail, told as SimEngine.PlayerDeaths tells it).
                case ParameterValue { Name: "wasRemovalPrevented" } or NamedValue { Name: "wasRemovalPrevented" } when _hook == "AfterDeath":
                    return new HookFactValue(HookFact.RemovalPrevented);
                // Its owner is dead (base.Owner.IsDead).
                case QueryValue { Name: "IsDead", Of: { } deadOf } when IsOwner(deadOf):
                    return new HookFactValue(HookFact.OwnerDead);
                // Its owner is alive (base.Owner.IsAlive: Creature.IsDead is !IsAlive; PoisonPower.Trigger's Decrement after each tick).
                case QueryValue { Name: "IsAlive", Of: { } aliveOf } when IsOwner(aliveOf):
                    return Not(new HookFactValue(HookFact.OwnerDead));
                case QueryValue { Type: "CombatManager", Name: "IsInProgress" }:
                    return new HookConstant(1m);
                // Its owner's or its own fight is there (base.Owner.Creature.CombatState != null), or a creature's it names (DoomKill's creature.CombatState
                // != null): in a simulation, always.
                case QueryValue { Name: "CombatState", Of: var stateOf } when stateOf is NamedValue { Name: "this" } || stateOf != null && (IsOwner(stateOf) || CreatureOf(stateOf) != null):
                    return new HookConstant(1m);
                // It's on its owner (base.Owner.Powers.Contains(this): Intercept's, Covered's): a power runs its hooks only while it is.
                case QueryValue { Name: "Contains", Arguments: [QueryValue { Name: "Powers", Of: { } powersOf }, NamedValue { Name: "this" }] } when _kind == ModelKind.Power && IsOwner(powersOf):
                    return new HookConstant(1m);
                // The hittable enemies tested as there (a ?? on CombatState?.HittableEnemies: Serpent Form's): a list, in a fight always.
                case QueryValue { Name: "HittableEnemies" }:
                    return new HookConstant(1m);
                case QueryValue { Type: "Creature", Name: "IsEnemy", Of: QueryValue { Name: "Owner", Of: NamedValue { Name: "power" } } }:
                    return new HookFactValue(HookFact.PowerOnEnemy);
                case QueryValue query when IsTakingPart(query):
                    return new HookFactValue(HookFact.TakesPart);
                case QueryValue { Name: "Contains", Arguments: [QueryValue { Name: "Pets" } pets, var dealer] } when pets.Of is { } petsOf && IsOwner(petsOf) && IsDealer(dealer):
                    return new HookFactValue(HookFact.DealerIsOwnersPet);
                case QueryValue { Name: "IsPoweredAttack", Arguments: [var props] } when IsProps(props):
                    return new HookFactValue(HookFact.PoweredAttack);
                // A flag of the props (props.HasFlag(ValueProp.Unpowered)): the simulator's props keep the game's flags, read by the flag's name.
                case QueryValue { Name: "HasFlag", Of: { } flagsOf, Arguments: [ConstantValue flag] } when IsProps(flagsOf):
                    return EnumName(_game, "ValueProp", flag.Value) is { } flagName && EnumNames.TryParse<SimProps>(flagName, out var simFlag) && simFlag != SimProps.None
                        && (int)simFlag == (int)flag.Value
                        ? new HookFactValue(HookFact.PropsHave) { Of = flagName } : throw new Gap(ReaderCapability.DamageProps, $"gap: tests the props' flag {flag.Value}");
                case QueryValue { Name: "IsPoweredCardOrMonsterMoveBlock", Arguments: [var props] } when IsProps(props):
                    return new HookFactValue(HookFact.PoweredBlock);
                case QueryValue { Name: "IsCardOrMonsterMove", Arguments: [var props] } when IsProps(props):
                    return new HookFactValue(HookFact.CardOrMonsterMove);
                // The HP a hit took past block tested as true or false (result.UnblockedDamage != 0: Flutter's, Slumber's).
                case QueryValue { Name: "UnblockedDamage", Of: ParameterValue { Name: "result" } or NamedValue { Name: "result" } } when _hook is "AfterDamageGiven" or "AfterDamageReceived":
                    return new HookMath(HookOperation.NotEqual, new HookFactValue(HookFact.HitUnblocked), new HookConstant(0m));
                // The hit was fully blocked (result.WasFullyBlocked: Imbalanced's).
                case QueryValue { Name: "WasFullyBlocked", Of: ParameterValue { Name: "result" } or NamedValue { Name: "result" } } when _hook is "AfterDamageGiven" or "AfterDamageReceived":
                    return new HookFactValue(HookFact.HitFullyBlocked);
                // The play is its card play's last (cardPlay.IsLastInSeries: Black Hole's).
                case QueryValue { Name: "IsLastInSeries", Of: NamedValue { Name: "cardPlay" } or ParameterValue { Name: "cardPlay" } } when IsPlayHook(_hook):
                    return new HookFactValue(HookFact.PlayIsLast);
                // The play is an auto-play (cardPlay.IsAutoPlay: Brilliant Scarf's, Void Form's).
                // A damage's play too (One for All's cardPlay.IsAutoPlay, decision #653), on a way where it's there (DamageCtx.Play).
                case QueryValue { Name: "IsAutoPlay", Of: NamedValue { Name: "cardPlay" } or ParameterValue { Name: "cardPlay" } } when IsPlayHook(_hook) || DamageHooks.Contains(_hook):
                    return new HookFactValue(HookFact.PlayIsAutoPlay);
                // The play tested as there (cardPlay != null: Void Form's): a play hook is always given one.
                case NamedValue { Name: "cardPlay" } or ParameterValue { Name: "cardPlay" } when IsPlayHook(_hook):
                    return new HookConstant(1m);
                // The card played is a copy a replay made (Feral's card.IsDupe, decision #455; Chains of Binding's through a local holding cardPlay.Card,
                // decision #754).
                case QueryValue { Name: "IsDupe", Of: { } dupeOf } when IsPlayCard(dupeOf):
                    return new HookFactValue(HookFact.CardDupe);
                // The card played can still be upgraded (Razor Tooth's cardPlay.Card.IsUpgradable).
                case QueryValue { Name: "IsUpgradable", Of: { } upgradableOf } when IsPlayCard(upgradableOf):
                    return new HookFactValue(HookFact.CardUpgradable);
                // The card played costs X energy, or its star cost is X (Chemical X's cardPlay.Card.EnergyCost.CostsX, cardPlay.Card.HasStarCostX: decision #489).
                case QueryValue { Name: "CostsX", Of: QueryValue { Name: "EnergyCost", Of: { } costsXOf } } when CardNamed(costsXOf) is { } costsX:
                    return new HookFactValue(HookFact.CardCostsX) { Of = CardOf(costsX) };
                // The card played is upgraded, or the damage's or block's card (Miniature Cannon's cardSource.IsUpgraded, decision #653).
                case QueryValue { Name: "IsUpgraded", Of: { } upgradedOf } when CardNamed(upgradedOf) is { } upgraded:
                    return new HookFactValue(HookFact.CardUpgraded) { Of = CardOf(upgraded) };
                case QueryValue { Name: "HasStarCostX", Of: { } starXOf } when IsPlayCard(Unstored(starXOf)):
                    return new HookFactValue(HookFact.CardStarCostX);
                // The card played's affliction is a class (Galvanic's cardPlay.Card.Affliction is Galvanized), or the costed card's (Tangled's card.Affliction is
                // Entangled), by the simulator's name for it.
                case QueryValue { Name: "is", Of: QueryValue { Name: "Affliction", Of: { } afflictedOf }, Type: var afflictionClass } when IsPlayCard(afflictedOf) || IsCostHook(_hook) && IsEventCard(afflictedOf):
                    return EnumNames.TryParse<SimAffliction>(afflictionClass, out var affliction) && affliction is not (SimAffliction.None or SimAffliction.Other)
                        ? new HookFactValue(HookFact.CardAffliction) { Of = afflictionClass } : throw new Gap(ReaderCapability.CardFacts, $"gap: tests the card's affliction {afflictionClass}");
                case QueryValue { Name: "Contains", Of: QueryValue { Name: "Keywords", Of: { } keywordsOf }, Arguments: [ConstantValue keyword] } when IsPlayCard(keywordsOf) || IsEventCard(keywordsOf):
                    return EnumName(_game, "CardKeyword", keyword.Value) == "Ethereal" ? new HookFactValue(HookFact.CardEthereal) : throw new Gap(ReaderCapability.CardFacts, $"gap: tests the card's keyword {keyword.Value}");
                case QueryValue { Name: "is", Of: NamedValue { Name: "power" or "canonicalPower" } or ParameterValue { Name: "power" or "canonicalPower" }, Type: var powerClass }:
                    return PowerIs(powerClass);
                // The power landing is shown (PowerModel.IsVisible: Artifact's canonicalPower.IsVisible): its class's IsVisibleInternal, read into its
                // PowerRule (decision #331), unless its Target is a player other than you.
                case QueryValue { Name: "IsVisible", IsProperty: true, Of: { } visibleOf } when IsPowerTold(visibleOf) && (_hook == nameof(HookName.TryModifyPowerAmountReceived) || GivenAPowersCard.Contains(_hook!)):
                    return new HookFactValue(HookFact.PowerVisible);
                case QueryValue { Name: "is", Of: { } cardOf, Type: var cardClass } when IsEventCard(cardOf) || IsPlayCard(cardOf):
                    return new HookFactValue(HookFact.CardIs) { Of = cardClass };
                // The card a damage or block comes from is a class (cardSource is SovereignBlade).
                case QueryValue { Name: "is", Of: { } sourceOf, Type: var sourceClass } when IsSourceCard(sourceOf):
                    return new HookFactValue(HookFact.SourceCardIs) { Of = sourceClass };
                case QueryValue { Type: "Decimal", Name: var operatorName, Arguments: [var left, var right] } when OperatorOf(operatorName) is { } operation:
                    return new HookMath(operation, Value(left), Value(right));
                // Its amount as its owner's side's turn started tested as true or false (Summon Next Turn's and God Byrd's base.AmountOnTurnStart != 0:
                // decision #585).
                case QueryValue { Name: "AmountOnTurnStart", Of: NamedValue { Name: "this" } } when _kind == ModelKind.Power:
                    return new HookMath(HookOperation.NotEqual, new HookFactValue(HookFact.AmountOnTurnStart), new HookConstant(0m));
                // One of its own true-or-false properties (MiniRegent's UsedThisTurn): its state, 1 when set.
                case QueryValue { Of: NamedValue { Name: "this" }, IsProperty: true, Name: var property, Type: var declaring } when declaring == _type.Name && IsOwnMember(property):
                    return new HookMath(HookOperation.NotEqual, OwnProperty(property), new HookConstant(0m));
                // A true-or-false property of the abstract game class it's built on (decision #400: TemporaryStrengthPower's IsPositive), overridden by
                // this class or not: what its getter works out for this class, 1 when true.
                case QueryValue { Of: NamedValue { Name: "this" }, IsProperty: true, Name: var baseProperty } when InheritedGetter(baseProperty) is not null:
                    return new HookMath(HookOperation.NotEqual, Value(test), new HookConstant(0m));
                // One of its own plain fields (Conductor's Baton's _triggeredThisTurn): its state, 1 when set.
                case var ownField when OwnPlainField(ownField) is { } fieldName:
                    return new HookMath(HookOperation.NotEqual, new HookField(fieldName), new HookConstant(0m));
                case ArithmeticValue:
                    // An int tested as true or false (not (count rem Cards): its remainder is 0).
                    return new HookMath(HookOperation.NotEqual, Value(test), new HookConstant(0m));
                // The Impaled AfterArrowImpaled is given has an arrow: the shot's, added before the hook (ArrowCmd.ImpaleTarget).
                // A shot's card tested as there (AfterArrowShot's source: a card made the shot).
                case ParameterValue { Name: "source" } or NamedValue { Name: "source" } when _hook == "AfterArrowShot":
                    return new HookFactValue(HookFact.HookCardThere);
                // A shot's arrow tested as there (decision #549: Whistling Arrows' arrow != null): the shot had one to shoot.
                case ParameterValue { Name: "arrow" } or NamedValue { Name: "arrow" } when _hook == "AfterArrowShot":
                    return new HookFactValue(HookFact.ShotHadArrow);
                // The damage's card is the play its model bound (its own data's ContainsKey(cardSource): Rupture's, the card in play its BeforeCardPlayed added).
                case QueryValue { Name: "ContainsKey", Of: { } boundOf, Arguments: [var boundKey] } when Unstored(boundOf) is QueryValue { Of: { } dataOf } && ProgramReader.IsOwnData(dataOf)
                    && IsSourceCard(Unstored(boundKey)) && DamageHooks.Contains(_hook):
                    return new HookFactValue(HookFact.SourceBound);
                case var firstArrow when IsImpaledsFirstArrow(firstArrow):
                    return new HookConstant(1m);
                case var creatureTest when CreatureTest(creatureTest) is { } creatureFact:
                    return creatureFact;
                // An orb's Passive's target: TriggerPassive passes none (its trigger hook's code: CallsTriggerPassive).
                case ParameterValue { Name: "target" } or NamedValue { Name: "target" } when _kind == ModelKind.Orb && _hook == "Passive":
                    return new HookConstant(0m);
                // The enemies that can be hit are there (HittableEnemies.Count, a list of them kept: its Count).
                case QueryValue { Name: "Count", Of: { } hittable } when IsHittableEnemies(hittable):
                    return new HookMath(HookOperation.NotEqual, new HookFactValue(HookFact.HittableEnemyCount), new HookConstant(0m));
                // The owner's fight state tested as there (YouAreMinePower's player.PlayerCombatState != null, decision #938): a player in a fight has one.
                case QueryValue { Name: "PlayerCombatState", Of: { } stateOf } when IsOwnerOrHookPlayerAsOwner(stateOf):
                    return new HookConstant(1m);
                // The owner has orbs (OrbQueue.Orbs.Count tested as a true-or-false: Consuming Shadow's).
                // The hook's player's, on a way that holds only where that player is its owner (Loop's: decision #587).
                case QueryValue { Name: "Count", Of: { } ownersOrbs } when IsOwnersOrbs(ownersOrbs) || _wayTestsHookPlayerIsOwner && IsEventPlayersOrbs(ownersOrbs):
                    return new HookMath(HookOperation.NotEqual, new HookFactValue(HookFact.OwnerOrbCount), new HookConstant(0m));
                // The orb a hook is given is of a class (orb is LightningOrb).
                case QueryValue { Name: "is", Of: { } orbOf, Type: var orbClass } when IsHookOrb(orbOf):
                    return OrbKindOf(orbClass) is { } orbKind ? new HookFactValue(HookFact.OrbIs) { Of = orbKind.ToString() } : throw new Gap(ReaderCapability.Orbs, $"gap: tests the orb is {orbClass}");
                // The energy the card played spent, or its energy's value, tested as true or false (One for All's cardPlay.Resources.EnergySpent != 0 and
                // EnergyValue != 0, decision #653).
                case QueryValue { Name: "EnergySpent" or "EnergyValue" } spent when Value(spent) is HookFactValue { Fact: HookFact.PlayEnergySpent or HookFact.CardEnergy } spentValue:
                    return new HookMath(HookOperation.NotEqual, spentValue, new HookConstant(0m));
                // The cost of a damage's card as it stands (One for All's cardSource.EnergyCost.GetWithModifiers(CostModifiers.All), on its way where the
                // damage has no play: the game's card previews). A simulation's attacks are its plays' (HitDamage: the card in play's), so a damage's card
                // with no play is one it doesn't follow: unknown there (decision #653).
                case QueryValue { Name: "GetWithModifiers", Of: QueryValue { Name: "EnergyCost", Of: { } costedOf } } when IsSourceCard(Unstored(costedOf)) && DamageHooks.Contains(_hook):
                    return new HookUnknown($"{_type.Name} asks the cost of a damage's card outside a play, which isn't followed");
                // A creature's block tested as there (Sturdy Clamp's block != 0 of the creature whose block it kept, decision #706).
                case QueryValue { Name: "Block", Of: { } blockedOf } when CreatureOf(blockedOf) is { } blocked:
                    return new HookMath(HookOperation.NotEqual, CreatureFact(HookFact.CreatureBlock, blocked), new HookConstant(0m));
                // A melody held, or gained by the card played (decision #759): 1 or 0.
                case var melodyTest when Melody(melodyTest) is { } melody:
                    return melody;
                // Its own amount or one of its own values tested as a true-or-false (Shiv.CreateInHand's count == 0 return, given Infinite Blades' Amount or
                // Ninja Scroll's Shivs: decision #870): not 0.
                case var ownNumber when OwnNumber(ownNumber) is { } own:
                    return new HookMath(HookOperation.NotEqual, own, new HookConstant(0m));
                default:
                    throw new Gap(ReaderCapabilities.OfValue(test), $"gap: tests {test}");
            }
        }

        /// <summary>
        /// A test of a creature the hook's code names (CreatureOf): it's there (dealer != null), a player (creature.Player, IsPlayer), a monster
        /// (IsMonster), an enemy (IsEnemy), has a power (HasPower&lt;T&gt;(), GetPower&lt;T&gt;() != null) or a relic (Player.GetRelic&lt;T&gt;()); null for
        /// any other test.
        /// </summary>
        private HookValue? CreatureTest(ProgramValue test)
        {
            if (test is StoredValue stored) return CreatureTest(stored.Value);
            if (CreatureOf(test) is { } there)
                return test is QueryValue { Name: "Player" } ? CreatureFact(HookFact.CreatureIsPlayer, there) : CreatureFact(HookFact.CreatureThere, there);
            // A player's combat state is there (x.Player?.PlayerCombatState: Insatiable Dominion's turn number): every player has one in a fight
            // (Player.PlayerCombatState, made as the fight starts), so it's the creature being a player.
            if (test is QueryValue { Name: "PlayerCombatState", Of: QueryValue { Name: "Player" } player } && CreatureOf(player) is { } fighter)
                return CreatureFact(HookFact.CreatureIsPlayer, fighter);
            // A player holds a relic of a class (base.Owner.Relics.Any(r => r is WhisperingEarring): Pael's Eye's), as Player.GetRelic<T>() asks it.
            if (test is QueryValue { Type: "Enumerable", Name: "Any", Arguments: [QueryValue { Name: "Relics", Of: { } relicsOf }, LambdaValue isRelic] }
                && CreatureOf(relicsOf) is { } holder && RelicClassTested(isRelic) is { } relicClass)
                return CreatureFact(HookFact.CreatureHasRelic, holder) with { Of = RelicClass(relicClass) };
            if (test is not QueryValue { Of: { } receiver } query || CreatureOf(receiver) is not { } creature) return null;
            switch (query.Name)
            {
                case "IsPlayer": return CreatureFact(HookFact.CreatureIsPlayer, creature);
                // A player's own combat state is there (a relic's base.Owner.PlayerCombatState != null: Pael's Eye's AnyCardsPlayedThisTurn): every
                // player has one in a fight, so it's the creature being a player.
                case "PlayerCombatState": return CreatureFact(HookFact.CreatureIsPlayer, creature);
                case "IsMonster": return CreatureFact(HookFact.CreatureIsMonster, creature);
                case "IsAlive": return CreatureFact(HookFact.CreatureAlive, creature);
                case "IsDead": return Not(CreatureFact(HookFact.CreatureAlive, creature));
                case "IsEnemy": return Not(CreatureFact(HookFact.CreatureOnPlayersSide, creature));
                case "HasPower" or "GetPower" when query.GenericArguments is [var power]:
                    return CreatureFact(HookFact.CreatureHasPower, creature) with { Of = PowerClass(power) };
                case "GetRelic" when query.GenericArguments is [var relic]:
                    return CreatureFact(HookFact.CreatureHasRelic, creature) with { Of = RelicClass(relic) };
                default: return null;
            }
        }

        private static HookFactValue CreatureFact(HookFact fact, HookCreature creature) => new(fact) { Creature = creature };

        /// <summary>The class a lambda over relics tests its item to be (r =&gt; r is T, read as `r is T != null`), or null for any other lambda.</summary>
        private static string? RelicClassTested(LambdaValue lambda) => lambda.Returned(LambdaValue.Item) switch
        {
            QueryValue { Name: "is", Type: var relic, Of: NamedValue { Name: LambdaValue.ItemName } } => relic,
            CompareValue { Operator: Comparison.NotEqual, Left: QueryValue { Name: "is", Type: var relic, Of: NamedValue { Name: LambdaValue.ItemName } }, Right: NullValue } => relic,
            _ => null,
        };

        /// <summary>A power class of this branch, by name (a gap for anything else: an interface, a base class).</summary>
        private string PowerClass(string name) =>
            _game.GetType("MegaCrit.Sts2.Core.Models.Powers." + name) is { IsInterface: false, IsAbstract: false } ? name : throw new Gap(ReaderCapability.OwnerPowers, $"gap: tests a power {name}");

        private string RelicClass(string name) =>
            _game.GetType("MegaCrit.Sts2.Core.Models.Relics." + name) is { IsInterface: false, IsAbstract: false } ? name : throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: tests a relic {name}");

        /// <summary>
        /// The creature a value names (decision #422: Outer, a hit's result's receiver, a pet's owner or none): the owner, the damage's dealer or target (a Modify, block or hit hook's), the creature that died (AfterDeath's),
        /// the one a power landed on, the power's applier; a creature's player or a player's creature is the same creature here (a test of a
        /// creature's player is whether it's a player); a pet's player (PetOwner) its own. Null for anything else.
        /// </summary>
        private HookCreature? CreatureOf(ProgramValue value)
        {
            if (value is StoredValue stored) return CreatureOf(stored.Value);
            if (IsOwner(value)) return new HookCreature(HookWho.Owner);
            // A foreach's item (each: a player, an enemy), and the item of the loop or list around it (decision #422).
            if (value is NamedValue { Name: "each" }) return new HookCreature(HookWho.Each);
            if (value is NamedValue { Name: OuterItem }) return new HookCreature(HookWho.Outer);
            // A result of a hit of the attack (decision #422: a HitResults item): its receiver is the item, a creature.
            if (value is QueryValue { Name: "Receiver", Of: NamedValue { Name: var resultItem } } && ResultItem(resultItem) is { } receiver) return new HookCreature(receiver);
            // A pet's owner's creature, or null where it has none (petHit.Receiver.PetOwner?.Creature): its PetOwner, which is no one for a creature
            // that isn't a pet, as the null is.
            if (value is WaysValue { Ways: [var first, var second] } && (first.Value is NullValue ? second.Value : second.Value is NullValue ? first.Value : null) is { } notNull
                && CreatureOf(notNull) is { PetOwner: true } petsOwner)
                return petsOwner;
            if (IsDead(value)) return new HookCreature(HookWho.Dead);
            if (IsDealer(value) && DamageHooks.Contains(_hook)) return new HookCreature(HookWho.Dealer);
            // ModifyPreBlockDamageTarget(originalTarget, target, ...): the damage's target, and the redirect so far.
            if (_hook == nameof(HookName.ModifyPreBlockDamageTarget) && value is ParameterValue { Name: "originalTarget" } or NamedValue { Name: "originalTarget" }) return new HookCreature(HookWho.Target);
            if (_hook == nameof(HookName.ModifyPreBlockDamageTarget) && value is ParameterValue { Name: "target" } or NamedValue { Name: "target" }) return new HookCreature(HookWho.RedirectSoFar);
            if (value is ParameterValue { Name: "target" } or NamedValue { Name: "target" } && DamageHooks.Contains(_hook)) return new HookCreature(HookWho.Target);
            // The creature a power lands on, in a hook told of an application (BeforePowerAmountChanged's target, ModifyPowerAmountGiven's passes': decision #494).
            if (value is ParameterValue { Name: "target" } or NamedValue { Name: "target" } && GivenAPowersCard.Contains(_hook!)) return new HookCreature(HookWho.PowerOwner);
            // AfterBlockBroken(target, breaker): the creature whose block broke, and who broke it.
            if (_hook == nameof(HookName.AfterBlockBroken) && value is ParameterValue { Name: "target" } or NamedValue { Name: "target" }) return new HookCreature(HookWho.Target);
            if (_hook == nameof(HookName.AfterBlockBroken) && value is ParameterValue { Name: "breaker" } or NamedValue { Name: "breaker" }) return new HookCreature(HookWho.Breaker);
            // The creature whose HP changed (AfterCurrentHpChanged(creature, delta): decision #425).
            // (A local of that name in a method the hook calls is a stored value, read above: Red Skull's ModifyStrengthIfNecessary keeps its owner's.)
            if (value is ParameterValue { Name: "creature" } or NamedValue { Name: "creature" } && _hook == nameof(HookName.AfterCurrentHpChanged)) return new HookCreature(HookWho.Asked);
            // The creature that gained block (AfterBlockGained(creature, amount, ...): decision #559, Juggernaut's own test of it).
            if (value is ParameterValue { Name: "creature" } or NamedValue { Name: "creature" } && _hook == nameof(HookName.AfterBlockGained)) return new HookCreature(HookWho.Asked);
            // The creature whose block was cleared as its side's turn started (AfterBlockCleared(creature): decision #567, each listener's own test of it).
            if (value is ParameterValue { Name: "creature" } or NamedValue { Name: "creature" } && _hook == nameof(HookName.AfterBlockCleared)) return new HookCreature(HookWho.Asked);
            // The creature a Should hook asks about.
            if (value is ParameterValue { Name: "creature" } or NamedValue { Name: "creature" }
                && _hook is nameof(HookName.ShouldAllowHitting) or nameof(HookName.ShouldCreatureBeRemovedFromCombatAfterDeath) or nameof(HookName.ShouldClearBlock) or nameof(HookName.AfterCreatureAddedToCombat)
                    or nameof(HookName.AfterPreventingBlockClear) or nameof(HookName.ShouldDieLate) or nameof(HookName.AfterPreventingDeath))
                return new HookCreature(HookWho.Asked);
            if (IsApplier(value)) return new HookCreature(HookWho.Applier);
            // The player who made a card (AfterCardGeneratedForCombat's creator, or its Creature: Soulbound's test of its applier, decision #903).
            if (_hook == nameof(HookName.AfterCardGeneratedForCombat) && IsCreator(value)) return new HookCreature(HookWho.Creator);
            if (value is QueryValue { Name: "Owner", Of: NamedValue { Name: "power" } or ParameterValue { Name: "power" } } && _hook == "AfterPowerAmountChanged") return new HookCreature(HookWho.PowerOwner);
            // A creature's monster cast to its class, then that monster's creature (dealer?.Monster is Osty osty, then osty.Creature: Sic 'Em's): the
            // creature itself, where the cast's own test holds.
            if (value is QueryValue { Name: "Creature", Of: { } castValue } && Unstored(castValue) is QueryValue { Name: "is", Of: { } castOf } && CastCreature(castOf) is { } cast) return cast;
            if (value is QueryValue { Name: "Player" or "Creature", Of: { } holder }) return CreatureOf(holder);
            if (value is QueryValue { Name: "PetOwner", Of: { } pet } && CreatureOf(pet) is { PetOwner: false } owned) return owned with { PetOwner = true };
            // The attack's attacker (command.Attacker), and its card's owner (cardModel.Owner, the player whose card it is).
            if (value is QueryValue { Name: "Attacker", Of: { } attackOf } && IsAttack(attackOf)) return new HookCreature(HookWho.Attacker);
            if (value is QueryValue { Name: "Owner", Of: { } attackCardOf } && IsAttackCard(attackCardOf)) return new HookCreature(HookWho.AttackCardOwner);
            // The creature the attack is aimed at alone (command.SingleTarget: Dislike You's), none for one at every opponent or random ones.
            if (value is QueryValue { Name: "SingleTarget", Of: { } singleOf } && IsAttack(singleOf)) return new HookCreature(HookWho.AttackSingleTarget);
            // The player who played the card (cardPlay.Card.Owner, its Creature: Withering Presence's Wither into their hand).
            if (value is QueryValue { Name: "Owner", Of: { } playCardOf } && IsPlayCard(playCardOf)) return new HookCreature(HookWho.PlayOwner);
            // The creature the card play is aimed at (a play hook's cardPlay.Target: Surrounded's), none for a card aimed at no one.
            if (value is QueryValue { Name: "Target", Of: NamedValue { Name: "cardPlay" } or ParameterValue { Name: "cardPlay" } } && IsPlayHook(_hook)) return new HookCreature(HookWho.PlayTarget);
            // The creature a potion is used on (BeforePotionUsed's and AfterPotionUsed's target: Surrounded's), none for a potion used on no one.
            if (value is ParameterValue { Name: "target" } or NamedValue { Name: "target" } && _hook is nameof(HookName.BeforePotionUsed) or nameof(HookName.AfterPotionUsed))
                return new HookCreature(HookWho.PotionTarget);
            // The first creature of a list the code works out, unfiltered (HittableEnemies[0], First(list): Surrounded's AfterDeath), none when it's empty.
            if (value is QueryValue { Name: "Item" or "get_Item", Of: { } indexedOf, Arguments: [ConstantValue { Value: 0 }] } && CreatureList(indexedOf) is { Where: null } indexed)
                return new HookCreature(HookWho.FirstListed) { Listed = indexed.Over };
            if (value is QueryValue { Type: "Enumerable", Name: "First" or "FirstOrDefault", Arguments: [var firstOf] } && CreatureList(firstOf) is { Where: null } firstListed)
                return new HookCreature(HookWho.FirstListed) { Listed = firstListed.Over };
            // The player whose card a damage comes from (decision #477: ImpaledPower.AfterDamageReceived's source.Owner.Creature, its card play's player).
            if (value is QueryValue { Name: "Owner", Of: { } sourceCardOf } && IsSourceCard(Unstored(sourceCardOf))) return new HookCreature(HookWho.SourceCardOwner);
            // The owner of a model got from a creature (a called model's base.Owner): that creature.
            if (value is QueryValue { Name: "Owner", Of: { } ownerOf } && Getter(ownerOf) is { } got) return got.Holder;
            return null;
        }

        /// <summary>
        /// The creature whose monster a cast is of (creature.Monster, or a null-conditional's ways: null where the creature isn't there, its Monster
        /// where it is); null for anything else.
        /// </summary>
        private HookCreature? CastCreature(ProgramValue castOf)
        {
            var unstored = Unstored(castOf);
            if (unstored is WaysValue ways)
            {
                var named = ways.Ways.Where(way => way.Value is not NullValue).Select(way => Unstored(way.Value)).ToList();
                return named is [QueryValue { Name: "Monster", Of: { } wayOf }] ? CreatureOf(wayOf) : null;
            }
            return unstored is QueryValue { Name: "Monster", Of: { } creatureOf } ? CreatureOf(creatureOf) : null;
        }

        /// <summary>The hooks given a damage's or block's dealer and target (the Modify hooks, a hit's reactions).</summary>
        private static readonly HashSet<string> DamageHooks = new(StringComparer.Ordinal)
        {
            "ModifyDamageAdditive", "ModifyDamageMultiplicative", "ModifyDamageMultiplicativeLate", "ModifyBlockAdditive", "ModifyBlockMultiplicative", "AfterDamageGiven", "AfterDamageReceived",
            "BeforeDamageReceived", "ModifyPreBlockDamageTarget", "ModifyUnblockedDamageTarget",
        };

        /// <summary>
        /// Two creatures the code names compared (creature == base.Owner of a model called on another, creature.Side == base.Owner.Side, a creature's
        /// side against the side whose turn ends or a side named), or a creature against null; null for anything else.
        /// </summary>
        private HookValue? CreatureCompare(CompareValue compare)
        {
            if (compare.Operator is not (Comparison.Equal or Comparison.NotEqual)) return null;
            HookValue? holds = null;
            if (compare.Left is QueryValue { Name: "Side", Of: { } leftOf } && CreatureOf(leftOf) is { } leftSide)
            {
                if (compare.Right is QueryValue { Name: "Side", Of: { } rightOf } && CreatureOf(rightOf) is { } rightSide)
                    holds = CreatureFact(HookFact.SameSide, leftSide) with { Other = rightSide };
                // The side whose turn ends or starts (AfterSideTurnEnd's side, AfterSideTurnStart's): the players' as your turn ends or starts, the
                // enemies' as theirs does, a fact of the turn's end or start it runs at (decision #306: the side whose turn it is now).
                else if (compare.Right is ParameterValue { Name: "side" } or NamedValue { Name: "side" } && (EndsATurn(_hook) || StartsATurn(_hook)))
                    holds = CreatureFact(HookFact.CreatureOnEndingSide, leftSide);
                else if (compare.Right is ConstantValue side && EnumName(_game, "CombatSide", side.Value) is { } sideName)
                    holds = sideName == "Player" ? CreatureFact(HookFact.CreatureOnPlayersSide, leftSide) : Not(CreatureFact(HookFact.CreatureOnPlayersSide, leftSide));
                // The side an attack targets (command.TargetSide: decision #421): its single target's side, or its attacker's opponents' (AttackCommand's
                // Targeting and TargetingAllOpponents). Every attack the simulator makes is at its attacker's opponents, so it's the side the attacker isn't on.
                else if (compare.Right is QueryValue { Name: "TargetSide", Of: { } attackOf } && IsAttack(attackOf))
                    holds = Not(CreatureFact(HookFact.SameSide, leftSide) with { Other = new HookCreature(HookWho.Attacker) });
            }
            else if (compare.Right is QueryValue { Name: "Side" } && compare.Left is not QueryValue { Name: "Side" })
                return CreatureCompare(compare with { Left = compare.Right, Right = compare.Left });
            // The dealer is its owner's pet (dealer == base.Owner.Osty: Mighty Wings').
            else if (IsDealer(compare.Left) && IsOwnersOsty(compare.Right) || IsDealer(compare.Right) && IsOwnersOsty(compare.Left))
                holds = new HookFactValue(HookFact.DealerIsOwnersPet);
            // The attack's attacker is its owner's Osty (command.Attacker == base.Owner.Osty: Flatten's, decision #530).
            else if (IsAttacker(compare.Left) && IsOwnersOsty(compare.Right) || IsAttacker(compare.Right) && IsOwnersOsty(compare.Left))
                holds = new HookFactValue(HookFact.AttackerIsOwnersOsty);
            else if (CreatureOf(compare.Left) is { } left)
            {
                if (compare.Right is NullValue) holds = Not(CreatureFact(HookFact.CreatureThere, left));
                else if (CreatureOf(compare.Right) is { } right) holds = CreatureFact(HookFact.SameCreature, left) with { Other = right };
            }
            else if (compare.Left is NullValue && CreatureOf(compare.Right) is { } nulled) holds = Not(CreatureFact(HookFact.CreatureThere, nulled));
            return holds == null ? null : compare.Operator == Comparison.Equal ? holds : Not(holds);
        }

        /// <summary>
        /// The count of a list of a pool's cards its code works out (a ToList of a pool MadePools reads) against 0 (Crossbow's readOnlyList.Count == 0 before its
        /// roll, decision #690): whether it holds a card (HookPoolHolds), or that it doesn't. Null for any other comparison.
        /// </summary>
        private HookValue? PoolCountCompare(CompareValue compare)
        {
            if (_body == null || compare.Right is not ConstantValue { Value: 0 } || Unstored(compare.Left) is not QueryValue { Name: "Count", Of: { } list }
                || Unstored(list) is not QueryValue { Type: "Enumerable", Name: "ToList" or "ToArray" } || Procs.Programs.MadePools.Read(list, _body) is not { } shape) return null;
            HookValue holds = new HookPoolHolds(shape.ToString()) { Cards = SimAdapter.PoolSourceOf(shape) };
            return compare.Operator switch
            {
                Comparison.Greater or Comparison.NotEqual => holds,
                Comparison.Equal or Comparison.LessOrEqual => new HookNot(holds),
                _ => null,
            };
        }

        /// <summary>Whether a value reads as one (no gap): a comparison of it is read as before decision #701's true-or-false rule.</summary>
        private bool ReadsAsAValue(ProgramValue value)
        {
            try
            {
                _ = Value(value);
                return true;
            }
            catch (Gap)
            {
                return false;
            }
        }

        /// <summary>A comparison: of the owner with what the hook was given (a fact), of the card's type, of a power's type for its amount, or of values.</summary>
        private HookValue Compare(CompareValue compare)
        {
            // The first creature of a list the code works out against a creature it names (GetDoomedCreatures(base.Owner.Side).First() != base.Owner:
            // Doom's first doomed of its side), as creature ids.
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual)
            {
                if (FirstOfList(compare.Left) is { } firstLeft && CreatureOf(compare.Right) is { } rightCreature)
                    return new HookMath(OperationOf(compare.Operator), firstLeft, CreatureFact(HookFact.CreatureId, rightCreature));
                if (FirstOfList(compare.Right) is { } firstRight && CreatureOf(compare.Left) is { } leftCreature)
                    return new HookMath(OperationOf(compare.Operator), CreatureFact(HookFact.CreatureId, leftCreature), firstRight);
                // A true-or-false the code asks against 0 (a lambda's !c.HasPower<MinionPower>(), compiled as HasPower() == 0: Waterfall Giant's dominion's
                // filter, decision #701): the test itself, or not, where it isn't read as a value (a value read compares as before).
                if (Unstored(compare.Left) is QueryValue { ValueType: "Boolean" } asked && compare.Right is ConstantValue { Value: 0 } && !ReadsAsAValue(asked))
                    return compare.Operator == Comparison.NotEqual ? Test(asked) : Not(Test(asked));
                // The listener that prevented a block clear against this one (Blur's and Sturdy Clamp's this != preventer, decision #706): the engine tells
                // AfterPreventingBlockClear to the preventer alone (Hook.AfterPreventingBlockClear), so it's this one.
                if (_hook == nameof(HookName.AfterPreventingBlockClear) && IsThisAgainstPreventer(compare.Left, compare.Right))
                    return new HookMath(OperationOf(compare.Operator), new HookConstant(1m), new HookConstant(1m));
            }
            if (PoolCountCompare(compare) is { } poolHolds) return poolHolds;
            if (AttackCompare(compare) is { } attacks) return attacks;
            if (SourceCompare(compare) is { } sources) return sources;
            if (CostedPileCompare(compare) is { } costedPile) return costedPile;
            // The stars a gain gave against none (AfterStarsGained's amount > 0: Black Hole's): the simulator raises a stars-gained event for a
            // PlayerCmd.GainStars alone, and every one in the game gains a Stars value or a power's amount, at least 1 (StarsGainTests holds it to the
            // code). Any other comparison of it is a gap: the simulator keeps no count of stars.
            if (_hook == "AfterStarsGained" && (compare.Left, compare.Right) is (NamedValue { Name: "amount" } or ParameterValue { Name: "amount" }, ConstantValue { Value: 0 }))
                return new HookMath(OperationOf(compare.Operator), new HookConstant(1m), new HookConstant(0m));
            if (_hook == "AfterStarsGained" && (compare.Left is NamedValue { Name: "amount" } or ParameterValue { Name: "amount" } || compare.Right is NamedValue { Name: "amount" } or ParameterValue { Name: "amount" }))
                throw new Gap(ReaderCapability.HookAmount, $"gap: compares the stars gained {compare}");
            if (ArrowCompare(compare) is { } arrows) return arrows;
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual)
            {
                // A card play its code keeps against none, or against the card play the hook is given (Stretch's cardPlay != internalData.cardPlay): its
                // identity against 0, or against that play's (decision #269).
                var (keptPlay, otherPlay) = KeptPlay(compare.Left) is { } leftPlay ? (leftPlay, compare.Right) : KeptPlay(compare.Right) is { } rightPlay ? (rightPlay, compare.Left) : (null, compare.Left);
                if (keptPlay != null && (otherPlay is NullValue || IsHookPlay(otherPlay) && GivenAPlay.Contains(_hook!)))
                    return new HookMath(OperationOf(compare.Operator), new HookField(keptPlay), otherPlay is NullValue ? new HookConstant(0m) : new HookFactValue(HookFact.PlaySerial));
                // The player of a card play it keeps against the player whose card a damage or block comes from (Stretch's cardPlay.Player != cardSource.Owner).
                var (keptPlayer, otherPlayer) = KeptPlayPlayer(compare.Left) is { } leftPlayer ? (leftPlayer, compare.Right) : KeptPlayPlayer(compare.Right) is { } rightPlayer ? (rightPlayer, compare.Left) : (null, compare.Left);
                if (keptPlayer != null && CardOwnerOf(Unstored(otherPlayer)) is { } ownedCard && IsSourceCard(Unstored(ownedCard)))
                    return new HookMath(OperationOf(compare.Operator), new HookField(keptPlayer), CreatureFact(HookFact.CreatureId, new HookCreature(HookWho.SourceCardOwner)));
                // Its kept card against none (CardBeingPlayed != null: any card play's), or against the card played or a damage's or block's card
                // (cardPlay.Card == CardBeingPlayed, cardSource == AttackToDouble): one is kept and it's that card play's (decision #272; a card played
                // inside it is another card play: decision #267).
                var (keptCard, otherCard) = KeptCard(compare.Left) is { } keptOnTheLeft ? (keptOnTheLeft, compare.Right) : KeptCard(compare.Right) is { } keptOnTheRight ? (keptOnTheRight, compare.Left) : (null, compare.Left);
                if (keptCard != null && (otherCard is NullValue || IsCardOfThePlay(otherCard)))
                {
                    HookValue same = otherCard is NullValue ? Not(new HookMath(HookOperation.NotEqual, new HookField(keptCard), new HookConstant(0m)))
                        : new HookMath(HookOperation.And, new HookMath(HookOperation.NotEqual, new HookField(keptCard), new HookConstant(0m)),
                            new HookMath(HookOperation.Equal, new HookField(keptCard), new HookFactValue(PlayOfTheCard(otherCard)!.Value)));
                    return compare.Operator == Comparison.Equal ? same : Not(same);
                }
                // A power application's card against none (Unsettling Lamp's cardSource == null, decision #494): none is a hook's application.
                if (IsPowersCard(compare.Left) && compare.Right is NullValue || IsPowersCard(compare.Right) && compare.Left is NullValue)
                    return new HookMath(OperationOf(compare.Operator), new HookFactValue(HookFact.PowerCardSource), new HookConstant(0m));
                // The orb a hook is given is its owner's (orb.Owner == base.Owner, base.Owner.Player).
                var orbOwner = IsOrbOwner(compare.Left) && IsOwner(compare.Right) || IsOrbOwner(compare.Right) && IsOwner(compare.Left);
                // It's its owner's front orb (orb == base.Owner.PlayerCombatState.OrbQueue.Orbs[0]).
                var front = IsHookOrb(compare.Left) && IsOwnersFrontOrb(compare.Right) || IsHookOrb(compare.Right) && IsOwnersFrontOrb(compare.Left);
                if (orbOwner || front)
                {
                    var orbFact = new HookFactValue(orbOwner ? HookFact.OrbIsOwners : HookFact.OrbIsFront);
                    return compare.Operator == Comparison.Equal ? orbFact : Not(orbFact);
                }
            }
            // A value of several ways compared (a null-conditional chain: dealer.PetOwner?.Creature == base.Owner): the comparison of the first way
            // that holds, way by way.
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && (Unstored(compare.Left) is WaysValue || Unstored(compare.Right) is WaysValue))
            {
                var (ways, other) = Unstored(compare.Left) is WaysValue leftWays ? (leftWays, compare.Right) : ((WaysValue)Unstored(compare.Right), compare.Left);
                // A way giving null against its owner (never null in a fight): not equal.
                HookValue Equal(ProgramValue value) => value is NullValue && IsOwner(other) ? new HookConstant(0m) : Compare(new CompareValue(Comparison.Equal, value, other));
                var each = new HookWays(ways.Ways.Select(way => new HookWay(Condition(way.When) ?? new HookConstant(1m), Equal(way.Value))).ToList());
                return compare.Operator == Comparison.Equal ? each : Not(each);
            }
            // The card played is the enchantment's own card (cardPlay.Card == base.Card).
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && _kind == ModelKind.Enchantment
                && (IsPlayCard(compare.Left) && IsModelCard(compare.Right) || IsPlayCard(compare.Right) && IsModelCard(compare.Left)))
                return compare.Operator == Comparison.Equal ? new HookFactValue(HookFact.PlayIsModelCard) : Not(new HookFactValue(HookFact.PlayIsModelCard));
            // Whom the enchantment's card or the card played is aimed at against a target type named (base.Card.TargetType != TargetType.AllEnemies,
            // Tag Team's card.TargetType == TargetType.AnyEnemy): SimPlay.Target's number for the game's, a type the simulator doesn't tell apart a gap.
            if (TargetsFact(compare.Left) is { } targets && compare.Right is ConstantValue targetType)
                return new HookMath(OperationOf(compare.Operator), targets, new HookConstant((int)SimTargetOf(targetType.Value)));
            // The compiler's range test of a target type ((uint)(targetType - 2) > 1u: neither AnyEnemy nor AllEnemies), as a card type's below.
            if (compare is { Unsigned: true, Operator: Comparison.Greater or Comparison.LessOrEqual, Left: ArithmeticValue { Operator: "sub", Left: var rangedTargets, Right: ConstantValue { Value: var lowest } }, Right: ConstantValue { Value: var width } }
                && TargetsFact(rangedTargets) is { } rangedFact && width is >= 0 and < 8)
            {
                HookValue? anyOf = null;
                for (var value = lowest; value <= lowest + width; value++)
                {
                    var isIt = new HookMath(HookOperation.Equal, rangedFact, new HookConstant((int)SimTargetOf(value)));
                    anyOf = anyOf == null ? isIt : new HookMath(HookOperation.Or, anyOf, isIt);
                }
                return compare.Operator == Comparison.LessOrEqual ? anyOf! : Not(anyOf!);
            }
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && OwnerFact(compare.Left, compare.Right) is { } fact)
                return compare.Operator == Comparison.Equal ? fact : Not(fact);
            // The card played is its applier's (cardPlay.Card.Owner == base.Applier.Player; card.Owner.Creature == base.Applier: Tag Team's).
            static bool IsApplierOrTheirPlayer(ProgramValue value) => IsApplierPlayer(value) || IsApplier(Unstored(value));
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual
                && (CardOwnerOf(compare.Left) is { } leftCard && IsPlayCard(leftCard) && IsApplierOrTheirPlayer(compare.Right)
                    || CardOwnerOf(compare.Right) is { } rightCard && IsPlayCard(rightCard) && IsApplierOrTheirPlayer(compare.Left)))
                return compare.Operator == Comparison.Equal ? new HookFactValue(HookFact.PlayIsAppliers) : Not(new HookFactValue(HookFact.PlayIsAppliers));
            // The card played is the player's this power is aimed at (cardPlay.Card.Owner == base.Target.Player: Withering Presence's, one copy for each
            // player): the play's player against its own Target's player, kept as its state ("Target.Player", each copy's own: the adapter reads it).
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual
                && (CardOwnerOf(compare.Left) is { } leftPlayCard && IsPlayCard(leftPlayCard) && IsTargetPlayer(compare.Right)
                    || CardOwnerOf(compare.Right) is { } rightPlayCard && IsPlayCard(rightPlayCard) && IsTargetPlayer(compare.Left)))
                return new HookMath(compare.Operator == Comparison.Equal ? HookOperation.Equal : HookOperation.NotEqual,
                    CreatureFact(HookFact.CreatureId, new HookCreature(HookWho.PlayOwner)), new HookField(TargetPlayerField));
            // The creature that died is the one who applied this power (creature == base.Applier).
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && (IsDead(compare.Left) && IsApplier(compare.Right) || IsApplier(compare.Left) && IsDead(compare.Right)))
                return compare.Operator == Comparison.Equal ? new HookFactValue(HookFact.DeadIsApplier) : Not(new HookFactValue(HookFact.DeadIsApplier));
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && IsSideOfPlayers(compare.Left, compare.Right))
                return compare.Operator == Comparison.Equal ? new HookFactValue(HookFact.OwnersTurn) : Not(new HookFactValue(HookFact.OwnersTurn));
            // The hook's player's side against the side whose turn it is (Fiddle's player.Creature.Side != CurrentSide, decision #702): a player is on the
            // players' side, so it's the players' turn, not the enemies'.
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && IsHookPlayersSideAgainstCurrent(compare.Left, compare.Right))
                return compare.Operator == Comparison.Equal ? Not(new HookFactValue(HookFact.EnemiesTurn)) : new HookFactValue(HookFact.EnemiesTurn);
            // The compiler's range test of a card's type ((uint)(type - 1) > 1u: neither an Attack nor a Skill): the type is one of the game's values
            // from the one subtracted to it plus the bound (<=), or none of them (>).
            if (compare is { Unsigned: true, Operator: Comparison.Greater or Comparison.LessOrEqual, Left: ArithmeticValue { Operator: "sub", Left: var rangedType, Right: ConstantValue { Value: var low } }, Right: ConstantValue { Value: var span } }
                && Unstored(rangedType) is QueryValue { Type: "CardModel", Name: "Type", Of: { } rangedOf } && (IsPlayCard(rangedOf) || IsEventCard(rangedOf)) && span is >= 0 and < 8)
            {
                HookValue? any = null;
                for (var value = low; value <= low + span; value++)
                {
                    var simType = EnumName(_game, "CardType", value) is { } typeName && EnumNames.TryParse<SimCardType>(typeName, out var parsed) ? parsed
                        : throw new Gap(ReaderCapability.CardFacts, $"gap: a card type {value}");
                    var isIt = new HookMath(HookOperation.Equal, new HookFactValue(HookFact.CardType), new HookConstant((int)simType));
                    any = any == null ? isIt : new HookMath(HookOperation.Or, any, isIt);
                }
                return compare.Operator == Comparison.LessOrEqual ? any! : Not(any!);
            }
            if (compare.Left is QueryValue { Type: "CardModel", Name: "Type", Of: { } typeOf } && (IsPlayCard(typeOf) || IsEventCard(typeOf) || IsAttackCard(typeOf)) && compare.Right is ConstantValue cardType)
            {
                var simType = EnumName(_game, "CardType", cardType.Value) is { } typeName && EnumNames.TryParse<SimCardType>(typeName, out var parsed) ? parsed
                    : throw new Gap(ReaderCapability.CardFacts, $"gap: a card type {cardType.Value}");
                return new HookMath(OperationOf(compare.Operator), new HookFactValue(HookFact.CardType), new HookConstant((int)simType));
            }
            // The power told is this one (Void Form's BeforePowerAmountChanged: power != this): its class, on its owner (HookFact.PowerIsThis).
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && _kind == ModelKind.Power
                && (IsPowerTold(compare.Left) && compare.Right is NamedValue { Name: "this" } || IsPowerTold(compare.Right) && compare.Left is NamedValue { Name: "this" }))
            {
                HookValue isThis = new HookFactValue(HookFact.PowerIsThis);
                return compare.Operator == Comparison.Equal ? isThis : Not(isThis);
            }
            // A card's own hook (decision #500): the event's card is this card (Void's AfterCardDrawn: card == this), one of its class in its owner's piles.
            // So too the card whose hit or play knocked an arrow loose (AfterArrowDislodged's source == this: Epic Retrieval's, decision #529).
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && _kind == ModelKind.Card
                && ((IsEventCard(compare.Left) || IsDislodgeSource(compare.Left)) && compare.Right is NamedValue { Name: "this" }
                    || (IsEventCard(compare.Right) || IsDislodgeSource(compare.Right)) && compare.Left is NamedValue { Name: "this" }))
            {
                HookValue isThisCard = new HookFactValue(HookFact.EventIsThisCard);
                return compare.Operator == Comparison.Equal ? isThisCard : Not(isThisCard);
            }
            // An enchantment's card-event hook (decision #725): the event's card is the enchantment's own (Slither's AfterCardDrawn: card != base.Card), one
            // enchanted by its class in its owner's piles, as a card's own hook asks of its class.
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && _kind == ModelKind.Enchantment && IsDrawHook(_hook)
                && (IsEventCard(Unstored(compare.Left)) && IsModelCard(compare.Right) || IsEventCard(Unstored(compare.Right)) && IsModelCard(compare.Left)))
            {
                HookValue isItsCard = new HookFactValue(HookFact.EventIsThisCard);
                return compare.Operator == Comparison.Equal ? isItsCard : Not(isItsCard);
            }
            // A card's own damage or block pass (decision #537): the card the damage or block comes from is this card (Wah Hammer's cardSource == this), one of its
            // class played by its owner.
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && _kind == ModelKind.Card && GivenACardSource.Contains(_hook!)
                && (IsSourceCard(Unstored(compare.Left)) && compare.Right is NamedValue { Name: "this" } || IsSourceCard(Unstored(compare.Right)) && compare.Left is NamedValue { Name: "this" }))
            {
                HookValue isThisCard = new HookFactValue(HookFact.SourceIsThisCard);
                return compare.Operator == Comparison.Equal ? isThisCard : Not(isThisCard);
            }
            // A card's own pile against the hand (Regret's BeforeSideTurnEnd: base.Pile.Type != PileType.Hand): this copy is in its owner's hand; against the
            // draw, discard, exhaust or play pile (decision #549: Right Hand Hand's and Whistling Arrows' pile.Type == PileType.Discard), this copy is there. Its
            // copy is the one a run for each copy is for (ReadModel.RunPileCopies; in hand also RunHandCopies). Any other pile is a gap.
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && _kind == ModelKind.Card)
                foreach (var (one, other) in new[] { (compare.Left, compare.Right), (compare.Right, compare.Left) })
                {
                    if (!IsOwnPileType(one) || other is not ConstantValue pile) continue;
                    var pileName = EnumName(_game, "PileType", pile.Value);
                    HookValue inPile = pileName switch
                    {
                        "Hand" => new HookFactValue(HookFact.CopyInHand),
                        "Draw" or "Discard" or "Exhaust" or "Play" => new HookFactValue(HookFact.CopyPile) { Of = pileName },
                        _ => throw new Gap(ReaderCapability.CardFacts, $"gap: its copy's pile tested against {pileName ?? pile.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}, which the simulator doesn't follow a copy into"),
                    };
                    return compare.Operator == Comparison.Equal ? inPile : Not(inPile);
                }
            // A card's own pile against null (Right Hand Hand's CardPile? pile = base.Pile; pile != null): a copy the engine runs a hook for is in one of its owner's
            // piles (decision #549), so it's there.
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && _kind == ModelKind.Card
                && (IsOwnPile(compare.Left) && compare.Right is NullValue || IsOwnPile(compare.Right) && compare.Left is NullValue))
                return new HookConstant(compare.Operator == Comparison.NotEqual ? 1m : 0m);
            if (compare.Left is QueryValue { Name: "GetTypeForAmount", Of: { } typedPower, Arguments: var typeArguments } && IsPowerTold(typedPower) && compare.Right is ConstantValue powerType
                && compare.Operator is Comparison.Equal or Comparison.NotEqual)
            {
                // In the received pass, at the amount so far (Artifact's canonicalPower.GetTypeForAmount(amount)): the power's type at that amount,
                // from its class's Type, StackType and AllowNegative (SimModels.IsDebuffAt). Elsewhere, the power as it landed (power: Sleight of Flesh's).
                // So too where a hook is told of an application before it lands (decision #494: Unsettling Lamp's power.GetTypeForAmount(amount) in
                // BeforePowerAmountChanged and its multiplicative pass), at the amount it's told.
                HookValue isDebuff = _hook == nameof(HookName.TryModifyPowerAmountReceived) || GivenAPowersCard.Contains(_hook!)
                    ? typeArguments is [var amountArgument] && Value(amountArgument) is HookFactValue { Fact: HookFact.PowerAmount }
                        ? new HookFactValue(HookFact.PowerDebuffAtAmount)
                        : throw new Gap(ReaderCapability.ValueNotFollowed, "gap: the power's type at an amount other than the one landing")
                    : typedPower is NamedValue { Name: "power" } ? new HookFactValue(HookFact.PowerIsDebuff)
                    : throw new Gap(ReaderCapability.ValueNotFollowed, "gap: the type of a power other than the one landing");
                var debuff = EnumName(_game, "PowerType", powerType.Value) switch
                {
                    "Debuff" => isDebuff,
                    "Buff" => Not(isDebuff),
                    var other => throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: a power type {other}"),
                };
                return compare.Operator == Comparison.Equal ? debuff : Not(debuff);
            }
            // The class's Type of the power a death asks about, against a power type (Illusion's ShouldPowerBeRemovedOnDeath: power.Type == PowerType.Debuff):
            // its class's, which the engine tells as the power's debuff where it asks the hook (SimModels.IsDebuffClass: ReadModel.ShouldPowerBeRemovedOnDeath).
            if (_hook == nameof(HookName.ShouldPowerBeRemovedOnDeath) && compare.Left is QueryValue { IsProperty: true, Name: "Type", Of: { } classTyped } && IsPowerTold(classTyped)
                && compare.Right is ConstantValue classType && compare.Operator is Comparison.Equal or Comparison.NotEqual)
            {
                var isDebuffClass = new HookFactValue(HookFact.PowerIsDebuff);
                var debuffClass = EnumName(_game, "PowerType", classType.Value) switch
                {
                    "Debuff" => (HookValue)isDebuffClass,
                    "Buff" => Not(isDebuffClass),
                    var other => throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: a power type {other}"),
                };
                return compare.Operator == Comparison.Equal ? debuffClass : Not(debuffClass);
            }
            // The side whose turn is ending against a side named (Weak's side == CombatSide.Enemy): the side whose turn it is (CombatManager passes
            // CurrentSide), the enemies' as their turn ends, a fact of the turn's end it runs at; the side whose turn is starting, a fact of the turn's
            // start it runs at (the enemies', or the players' next turn in a projection: decision #306).
            if (compare.Left is NamedValue { Name: "side" } or ParameterValue { Name: "side" } && compare.Right is ConstantValue side)
            {
                var named = EnumName(_game, "CombatSide", side.Value);
                if ((EndsATurn(_hook) || StartsATurn(_hook)) && named is "Player" or "Enemy")
                {
                    var enemies = new HookFactValue(HookFact.EnemiesTurn);
                    var isSide = named == "Enemy" ? (HookValue)enemies : Not(enemies);
                    return compare.Operator == Comparison.Equal ? isSide : Not(isSide);
                }
                var players = named == "Player"; // a side named on another hook: the players' side whose turn it is during the play
                return new HookConstant((compare.Operator == Comparison.Equal) == players ? 1m : 0m);
            }
            if (CreatureCompare(compare) is { } creatures) return creatures;
            // The side whose turn it is against a side named (CombatState.CurrentSide == CombatSide.Enemy): the enemies' turn, or not.
            var sideConstant = compare.Left is QueryValue { Name: "CurrentSide" } ? compare.Right as ConstantValue : compare.Right is QueryValue { Name: "CurrentSide" } ? compare.Left as ConstantValue : null;
            if (compare.Operator is Comparison.Equal or Comparison.NotEqual && sideConstant != null && EnumName(_game, "CombatSide", sideConstant.Value) is { } sideNamed)
            {
                var enemies = new HookFactValue(HookFact.EnemiesTurn);
                var holds = sideNamed == "Enemy" ? (HookValue)enemies : Not(enemies);
                return compare.Operator == Comparison.Equal ? holds : Not(holds);
            }
            // The compiler's unsigned range test of a difference ((uint)(phase - 2) <= 2u: Unceasing Top's IsValidPhase, decision #436) against a bound of
            // 0 or more: a value below 0 is above every bound as unsigned, so <= and < hold from 0 to the bound, > and >= below 0 or past it.
            if (compare is { Unsigned: true, Left: ArithmeticValue { Operator: "sub" }, Right: ConstantValue { Value: >= 0 } } && compare.Operator is not (Comparison.Equal or Comparison.NotEqual))
            {
                var tested = Value(compare.Left);
                var bound = Value(compare.Right);
                var zero = new HookConstant(0m);
                return compare.Operator is Comparison.LessOrEqual or Comparison.Less
                    ? new HookMath(HookOperation.And, new HookMath(HookOperation.GreaterOrEqual, tested, zero), new HookMath(OperationOf(compare.Operator), tested, bound))
                    : new HookMath(HookOperation.Or, new HookMath(HookOperation.Less, tested, zero), new HookMath(OperationOf(compare.Operator), tested, bound));
            }
            return new HookMath(OperationOf(compare.Operator), Value(compare.Left), Value(compare.Right));
        }

        /// <summary>The owner compared with what the hook was given: the card's owner, a made card's creator, the dealer, the target, the applier.</summary>
        private HookValue? OwnerFact(ProgramValue left, ProgramValue right)
        {
            if (!IsOwner(left) && !IsOwner(right)) return null;
            var other = IsOwner(left) ? right : left;
            if (CardOwnerOf(other) is { } card && !IsAttackCard(card))
                return IsPlayCard(card) ? new HookFactValue(HookFact.PlayIsOwners)
                    : IsEventCard(card) ? new HookFactValue(HookFact.EventIsOwners)
                    : IsSourceCard(card) ? new HookFactValue(HookFact.CardIsOwners)
                    : throw new Gap(ReaderCapabilities.OfValue(other, otherwise: ReaderCapability.CreatureSide), $"gap: compares the owner with {other}");
            if (IsDead(other)) return new HookFactValue(HookFact.DeadIsOwner);
            if (IsCreator(other)) return new HookFactValue(HookFact.EventIsOwners);
            // The owner of the arrow knocked loose (AfterArrowDislodged's arrow.owner, a player, or its Creature): the event's player, the one the
            // engine raises it for (the arrow comes back to its owner: ArrowCmd.DislodgeArrow).
            if (_hook is "AfterArrowDislodged" or "AfterArrowImpaled" && IsArrowOwner(other)) return new HookFactValue(HookFact.EventIsOwners);
            // The player who tried a shot (AfterArrowShot's owner, or its Creature): the event's player, the shooter the engine raises it for.
            if (_hook == "AfterArrowShot" && Unstored(other) is ParameterValue { Name: "owner" } or NamedValue { Name: "owner" } or QueryValue { Name: "Creature", Of: ParameterValue { Name: "owner" } or NamedValue { Name: "owner" } })
                return new HookFactValue(HookFact.EventIsOwners);
            if (IsDealer(other)) return new HookFactValue(HookFact.DealerIsOwner);
            if (other is ParameterValue { Name: "target" } or NamedValue { Name: "target" }) return new HookFactValue(HookFact.TargetIsOwner);
            if (other is NamedValue { Name: "applier" } or ParameterValue { Name: "applier" }) return new HookFactValue(HookFact.ApplierIsOwner);
            // A power's giver (ModifyPowerAmountGiven's passes: the creature applying it).
            if (other is NamedValue { Name: "giver" } or ParameterValue { Name: "giver" } && _hook.StartsWith("ModifyPowerAmountGiven", StringComparison.Ordinal)) return new HookFactValue(HookFact.ApplierIsOwner);
            // The player an event happened to (AfterOrbChanneled's player, AfterShuffle's, AfterStarsGained's gainer): the event's player is its owner.
            if (other is NamedValue { Name: "player" or "shuffler" } or ParameterValue { Name: "player" or "shuffler" } && _hook is "AfterOrbChanneled" or "AfterShuffle" or "AfterGoldGained" or "AfterHandEmptied"
                || other is NamedValue { Name: "gainer" } or ParameterValue { Name: "gainer" } && _hook == "AfterStarsGained")
                return new HookFactValue(HookFact.EventIsOwners);
            // The potion's owner (BeforePotionUsed's and AfterPotionUsed's potion.Owner, a player, or its Creature): the hook's player (decision #313).
            if (_hook is "BeforePotionUsed" or "AfterPotionUsed" or "AfterPotionProcured" && IsPotionOwner(other)) return new HookFactValue(HookFact.EventIsOwners);
            // The player whose next turn starts (AfterEnergyReset's, AfterPlayerTurnStart's player: a payout's hook, decision #239), or whose auto-post-play phase it is as the
            // turn ends (AfterAutoPostPlayPhaseEntered's: Howl from Beyond's, decision #553): asked of its owner's.
            if (other is NamedValue { Name: "player" } or ParameterValue { Name: "player" } && (PlayersTurnStartHooks.Contains(_hook) || _hook is "ModifyHandDraw" or nameof(HookName.AfterAutoPostPlayPhaseEntered)))
                return new HookFactValue(HookFact.EventIsOwners);
            // The player asked whether they take an extra turn (ShouldTakeExtraTurn's player): the hook's player, the one the engine asks it for.
            // The player drawing (ShouldDraw's player: decision #702), the player whose hand is flushed (ShouldFlush's: decision #707): the hook's player too.
            if (other is NamedValue { Name: "player" } or ParameterValue { Name: "player" } && _hook is nameof(HookName.ShouldTakeExtraTurnEarly) or nameof(HookName.ShouldTakeExtraTurn) or nameof(HookName.AfterTakingExtraTurn) or nameof(HookName.ShouldDraw) or nameof(HookName.ShouldFlush))
                return new HookFactValue(HookFact.EventIsOwners);
            // Another creature the code names (a pet's player, a creature's player): the creatures' comparison (CreatureCompare).
            if (CreatureOf(other) != null) return null;
            throw new Gap(ReaderCapabilities.OfValue(other, otherwise: ReaderCapability.CreatureSide), $"gap: compares the owner with {other}");
        }

        /// <summary>
        /// A card's cost hook (decision #332): TryModifyEnergyCostInCombat, its Late pass, TryModifyStarCost; or its keyword pass (TryModifyKeywordsInCombat,
        /// decision #481), whose card is asked about the same way.
        /// </summary>
        private static bool IsCostHook(string? hook) =>
            hook is nameof(HookName.TryModifyEnergyCostInCombat) or nameof(HookName.TryModifyEnergyCostInCombatLate) or nameof(HookName.TryModifyStarCost)
                or nameof(HookName.TryModifyKeywordsInCombat);

        /// <summary>Hook.AfterCardDrawn's passes (AfterCardDrawnEarly, AfterCardDrawn): its card the one drawn, as its draw profile has it (SimState.DrawnCard).</summary>
        private static bool IsDrawHook(string? hook) => hook is nameof(HookName.AfterCardDrawn) or nameof(HookName.AfterCardDrawnEarly);

        /// <summary>
        /// A keyword pass's returns (TryModifyKeywordsInCombat, decision #481): each way's test and the keyword it adds, by the simulator's name for the game's
        /// CardKeyword (SimKeyword): a way returning the Add of a keyword to the set it's given adds it, one returning false adds none. Any other return is a gap.
        /// </summary>
        private HookValue KeywordWays(WaysValue ways)
        {
            if (ways.Ways.Count == 0) throw new Gap(ReaderCapability.ValueNotFollowed, "gap: no return read");
            HookValue KeywordValue(ProgramValue value) => Unstored(value) switch
            {
                ConstantValue { Value: 0 } => new HookConstant((int)SimKeyword.None),
                QueryValue { Name: "Add", Of: ParameterValue { Name: "keywords" } or NamedValue { Name: "keywords" }, Arguments: [ConstantValue keyword] }
                    when EnumName(_game, "CardKeyword", keyword.Value) is { } keywordName && EnumNames.TryParse<SimKeyword>(keywordName, out var added) => new HookConstant((int)added),
                var other => throw new Gap(ReaderCapability.CardCosts, $"gap: changes a card's keywords the reader can't follow ({other})"),
            };
            return new HookWays(ways.Ways.Select(way => new HookWay(Condition(way.When) ?? new HookConstant(1m), KeywordValue(way.Value))).ToList());
        }

        /// <summary>The power a hook is told of (its power or canonicalPower parameter).</summary>
        private static bool IsPowerTold(ProgramValue value) => value is NamedValue { Name: "power" or "canonicalPower" } or ParameterValue { Name: "power" or "canonicalPower" };

        private HookValue PowerIs(string powerClass)
        {
            var found = _game.GetType("MegaCrit.Sts2.Core.Models.Powers." + powerClass);
            if (found != null && !found.IsInterface) return new HookFactValue(HookFact.PowerIs) { Of = powerClass };
            // An interface (ITemporaryPower): the power classes that are one, read from the game's types.
            var classes = HookReader.Powers(GameClasses.On(_game)).Where(type => type.GetInterfaces().Any(implemented => implemented.Name == powerClass))
                .Select(type => type.Name).OrderBy(name => name, StringComparer.Ordinal).ToList();
            return classes.Count == 0 ? throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: tests the power is {powerClass}") : new HookFactValue(HookFact.PowerIn) { Of = string.Join(",", classes) };
        }

        // ---- values

        private HookValue Value(ProgramValue value)
        {
            switch (value)
            {
                // A number of the room the fight is in alone, by a fight's own listener (decision #701: Waterfall Giant's dominion's GetExplosiveAmount of its
                // encounter, 3, 4, 7 or 5 by its slots, weakness and room type): decided on the board, as its tests of the room are.
                case WaysValue or QueryValue { ValueType: "Int32" or "Decimal" } when IsFightsOwn && OfTheFightsRoom(value):
                {
                    var field = HookField.BoardPrefix + value;
                    BoardTests[(_type.Name, field)] = AsTheFights(value);
                    BoardNumbers[(_type.Name, field)] = true;
                    return new HookField(field);
                }
                // A test of a class (x is T) where a value is returned (Smoggy's ShouldPlay: !(card.Affliction is Smog)): 1 where it holds.
                case QueryValue { Name: "is" } classTest:
                    return Test(classTest);
                // One of its own methods giving a number (Velvet Choker's GetCardsPlayedThisTurn(), beta): its body's returned value, its parameters the
                // arguments, as its own true-or-false methods are read (decision #475).
                case QueryValue { Of: NamedValue { Name: "this" }, IsProperty: false, Name: var ownMethod, Arguments: var ownArguments, Type: var ownClass, ValueType: var returns }
                    when returns is "Int32" or "Decimal" && ownClass == _type.Name && OwnStaticTest(ownMethod, ownArguments, isStatic: false, returns) is { } ownReturned:
                    return Value(ownReturned);
                // The run on the Dread ascension (AscensionHelper.IsDread(): Ceremonial Beast's RitualAmount), which a player knows (decision #275).
                case QueryValue { Type: "AscensionHelper", Name: "IsDread", Arguments.Count: 0 }:
                    return new HookFactValue(HookFact.Dread);
                // A property of its owner's monster's class with no setter (Ceremonial Beast's RitualAmount, read in a method of that class its power
                // calls on it: decision #275): what its getter's code returns, its this that monster.
                case QueryValue { IsProperty: true, Type: var monsterClass, Name: var monsterProperty, Of: QueryValue { Name: "Monster", Of: { } monsterOf } monster } when IsOwner(Unstored(monsterOf))
                    && OwnersMonsterGetter(monsterClass, monsterProperty) is (Type monsterType, MethodBase getter):
                    return Ways((WaysValue)ProgramReader.ReadReturnedWays(monsterType, getter, _read).Map(part => part is NamedValue { Name: "this" } ? monster : null));
                // An orb's value read in its own programs (this.PassiveVal): the value as the game shows it, which its getter's code works out.
                case QueryValue { Of: NamedValue { Name: "this" }, IsProperty: true, Name: var shown } when _kind == ModelKind.Orb && _shownValues && OrbValueProperties().Contains(shown):
                    return new HookOrbProperty(shown);
                // OrbModel.ModifyOrbValue(x): the base class's own code, Hook.ModifyOrbValue on this orb's x (the pipeline: Focus, Infused Core).
                case QueryValue { Of: NamedValue { Name: "this" }, Arguments: [var orbBase] } ownCall when _kind == ModelKind.Orb && CallsHook(ownCall.Name, "ModifyOrbValue"):
                    return new HookOrbValue(Value(orbBase));
                // ModifyOrbValue's value and ModifyOrbPassiveTriggerCounts' count: what the listeners before this one left.
                case NamedValue { Name: "value" } or ParameterValue { Name: "value" } when _hook == "ModifyOrbValue":
                    return new HookFactValue(HookFact.OrbValueSoFar);
                case NamedValue { Name: "triggerCount" } or ParameterValue { Name: "triggerCount" } when _hook == "ModifyOrbPassiveTriggerCounts":
                    return new HookFactValue(HookFact.TriggerCountSoFar);
                // How many enemies can be hit (HittableEnemies.Count, kept in a local or not: Haunt's != 0).
                case QueryValue { Name: "Count", Of: { } hittableCounted } when IsHittableEnemies(hittableCounted):
                    return new HookFactValue(HookFact.HittableEnemyCount);
                // How many of a list of creatures the code works out there are, or pass a filter (Book Repair Knife's Count(creatures, c => ...)).
                case var listCount when CountOfList(listCount) is { } counted:
                    return counted;
                // How many of the attack's hits pass a test (decision #422: Suck's hits that got HP through).
                case var hitCount when CountOfHits(hitCount) is { } hitsCounted:
                    return hitsCounted;
                // The HP a hit's result took past block (r.UnblockedDamage of a HitResults item: decision #422).
                case QueryValue { Name: "UnblockedDamage", Of: NamedValue { Name: var resultName } } when ResultItem(resultName) is { } resultOf:
                    return CreatureFact(HookFact.HitUnblockedOn, new HookCreature(resultOf));
                // A question to the fight's log (Count or Any of its entries): the history ledger's count (decision #191).
                case QueryValue { Name: "Count" or "Any" } logged when ProgramReader.ReadsHistory(logged):
                    return History(logged);
                case ConstantValue constant: return new HookConstant(constant.Value);
                // A null compared (an object against null: 0) and the owner's fight (there: 1).
                case NullValue: return new HookConstant(0m);
                case QueryValue { Name: "CombatState", Of: var fightOf } when fightOf is NamedValue { Name: "this" } || fightOf != null && IsOwner(fightOf):
                    return new HookConstant(1m);
                case NamedValue { Name: "Decimal.Zero" }: return new HookConstant(0m);
                case NamedValue { Name: "Decimal.One" }: return new HookConstant(1m);
                case NamedValue { Name: "Decimal.MinusOne" }: return new HookConstant(-1m);
                // A card's own value in its own method's code, read for the damage's card (ModelCall: Heavy Shot's AimMultiplier).
                case CardValue sourceVar when _inSourceCardCall:
                    return new HookFactValue(HookFact.SourceCardVar) { Of = OwnVarKey(sourceVar.Key) };
                // One of the damage's card's own values (heavyShot.DynamicVars["AimMultiplier"].BaseValue, on cardSource is HeavyShot, or cardSource's
                // own): the card's (SimCard.Vars), never the model's.
                case QueryValue { Name: "BaseValue" or "IntValue", Of: QueryValue { Type: "DynamicVarSet", Name: "Item", Arguments: [NamedValue cardVar], Of: QueryValue { Name: "DynamicVars", Of: { } cardVarsOf } } }
                    when IsSourceCard(Unstored(cardVarsOf)) || Unstored(cardVarsOf) is QueryValue { Name: "is", Of: { } isOf } && IsSourceCard(Unstored(isOf)):
                    return new HookFactValue(HookFact.SourceCardVar) { Of = cardVar.Name.Trim('"') };
                // A true-or-false the code worked out and kept as a number (int num2 = (a && b) ? 1 : 0: Lethality's): its condition, 1 or 0.
                case ConditionValue condition:
                    return Condition(condition.Condition) ?? new HookConstant(1m);
                // Which play of its card play the damage's card is in (cardSource.CurrentPlayIndex: 0 the first; the damage's card play's).
                case QueryValue { Name: "CurrentPlayIndex", Of: { } indexOf } when IsSourceCard(Unstored(indexOf)):
                    return new HookFactValue(HookFact.SourcePlayIndex);
                // No cap (ModifyDamageCap's return for a damage it doesn't cap).
                case NamedValue { Name: "Decimal.MaxValue" }: return new HookConstant(decimal.MaxValue);
                case NamedValue { Name: "amount" } or ParameterValue { Name: "amount" } when _hook == "AfterPowerAmountChanged": return new HookFactValue(HookFact.PowerAmount);
                // The amount a power lands with so far (TryModifyPowerAmountReceived's amount: after the amount given and the listeners before it).
                case NamedValue { Name: "amount" } or ParameterValue { Name: "amount" } when _hook == nameof(HookName.TryModifyPowerAmountReceived):
                    return new HookFactValue(HookFact.PowerAmount);
                // The amount an application is told before it lands (BeforePowerAmountChanged's, ModifyPowerAmountGiven's passes' so far: decision #494).
                case NamedValue { Name: "amount" } or ParameterValue { Name: "amount" } when GivenAPowersCard.Contains(_hook!):
                    return new HookFactValue(HookFact.PowerAmount);
                // The cost so far a card's cost hook is asked about (originalCost: after the card's local modifiers and the listeners before it).
                case NamedValue { Name: "originalCost" } or ParameterValue { Name: "originalCost" } when IsCostHook(_hook):
                    return new HookFactValue(HookFact.CostSoFar);
                // The block a gain came to (AfterModifyingBlockAmount's modifiedAmount).
                case NamedValue { Name: "modifiedAmount" } or ParameterValue { Name: "modifiedAmount" } when _hook == nameof(HookName.AfterModifyingBlockAmount):
                    return new HookFactValue(HookFact.BlockModified);
                // The block a gain came to, told once it landed (AfterBlockGained's amount: CreatureCmd.GainBlock's modifiedAmount, decision #559).
                case NamedValue { Name: "amount" } or ParameterValue { Name: "amount" } when _hook == nameof(HookName.AfterBlockGained):
                    return new HookFactValue(HookFact.BlockModified);
                // The player of a card play its code keeps (Data.cardPlay.Player).
                case var keptPlayer when KeptPlayPlayer(keptPlayer) is { } playerField:
                    return new HookField(playerField);
                // How many cards its own list of the cards being played holds (Encore's cardsBeingPlayed.Count, the list its BeforeCardPlayed adds the card
                // played to: decision #713): the plays in progress it has bound (HookFact.BoundCount).
                case QueryValue { Name: "Count" or "get_Count", Arguments.Count: 0, Of: QueryValue { Name: var playsList, Of: { } playsListOf, Arguments.Count: 0 } }
                    when ProgramReader.IsOwnData(playsListOf) && BindsPlaysInto(playsList):
                    return new HookFactValue(HookFact.BoundCount);
                // How many a collection of its own data holds (Intercept's coveredCreatures.Count): its state ("Data.coveredCreatures.Count"), which only its
                // own methods another class calls change (InterceptPower.AddCoveredCreature, from Covered's AfterApplied: decision #270).
                case QueryValue { Name: "Count" or "get_Count", Arguments.Count: 0, Of: QueryValue { Name: var collection, Of: { } collectionOf, Arguments.Count: 0 } } when ProgramReader.IsOwnData(collectionOf)
                    && Procs.CardCode.NestedTypes(_type).Any(nested => nested.GetField(collection, Declared)?.FieldType is { IsGenericType: true } listType && listType.Name.StartsWith("List", StringComparison.Ordinal)):
                    return new HookField(ProgramReader.OwnDataPrefix + collection + ".Count");
                // How many one of its own properties gives that is a copy of such a collection (decision #477: ImpaledPower's Arrows, its data's arrowSources
                // ToList()): that collection's count.
                case QueryValue { Name: "Count" or "get_Count", Arguments.Count: 0, Of: QueryValue { Name: var listProperty, Of: NamedValue { Name: "this" }, IsProperty: true } }
                    when OwnListCopied(listProperty) is { } copiedList:
                    return new HookField(ProgramReader.OwnDataPrefix + copiedList + ".Count");
                // The energy a spend took (AfterEnergySpent's amount): the simulator raises one energy-spent event for each energy spent.
                case NamedValue { Name: "amount" } or ParameterValue { Name: "amount" } when _hook == "AfterEnergySpent": return new HookConstant(1m);
                // The stars a spend took (AfterStarsSpent's amount): the play's stars, as the simulator spends them (one event a play).
                case NamedValue { Name: "amount" } or ParameterValue { Name: "amount" } when _hook == "AfterStarsSpent": return new HookFactValue(HookFact.StarsSpent);
                // An HP-loss pass's amount: the HP the hit would take as the passes before it left it (Hook.ModifyHpLost*).
                case NamedValue { Name: "amount" } or ParameterValue { Name: "amount" } when _hook.StartsWith("ModifyHpLost", StringComparison.Ordinal): return new HookFactValue(HookFact.HpLostSoFar);
                // When a previewed damage would be dealt (v0.115.0's DamagePreviewTiming timing, decision #761: Hardened Shell's whole amount on a poison
                // tick's preview): Poison's number on a poison preview (DamageCtx.PoisonPreview), else None (0), as CreatureCmd.Damage passes it.
                case NamedValue { Name: "timing" } or ParameterValue { Name: "timing" } when _hook.StartsWith("ModifyHpLost", StringComparison.Ordinal):
                    return GameEnum(nameof(MegaCrit.Sts2.Core.Entities.Creatures.DamagePreviewTiming), nameof(MegaCrit.Sts2.Core.Entities.Creatures.DamagePreviewTiming.Poison)) is { } poisonTiming ? new HookMath(HookOperation.Multiply, new HookFactValue(HookFact.PoisonPreview), new HookConstant(poisonTiming))
                        : throw new Gap(ReaderCapability.HookAmount, "gap: a damage's timing, with no DamagePreviewTiming.Poison in the game");
                // The floor of a quotient (Mathf.FloorToInt((float)a / (float)b): Galactic Dust's blocks per Stars spent): (a - a rem b) / b, for counts.
                case QueryValue { Type: "Mathf", Name: "FloorToInt", Arguments: [ArithmeticValue { Operator: "div" } quotient] }:
                {
                    var (dividend, divisor) = (Value(quotient.Left), Value(quotient.Right));
                    return new HookMath(HookOperation.Divide, new HookMath(HookOperation.Subtract, dividend, new HookMath(HookOperation.Remainder, dividend, divisor)), divisor);
                }
                // The HP a hit took past block (result.UnblockedDamage).
                case QueryValue { Name: "UnblockedDamage", Of: ParameterValue { Name: "result" } or NamedValue { Name: "result" } } when _hook is "AfterDamageGiven" or "AfterDamageReceived":
                    return new HookFactValue(HookFact.HitUnblocked);
                // The attack's first result on a creature the code names: there or not (compared with null), and the HP it took past block (decision #421).
                case var resultThere when AttackResultOn(resultThere) is { } resultReceiver:
                    return CreatureFact(HookFact.AttackResultOn, resultReceiver);
                case QueryValue { Name: "UnblockedDamage", Of: { } resultOf } when AttackResultOn(resultOf) is { } unblockedReceiver:
                    return CreatureFact(HookFact.AttackUnblockedOn, unblockedReceiver);
                // A creature's HP (target.CurrentHp: Shriek's threshold), the creature one the hook's code names.
                case QueryValue { Name: "CurrentHp", Of: { } hpOf } when CreatureOf(hpOf) is { } withHp:
                    return CreatureFact(HookFact.CreatureHp, withHp);
                // A creature's block as it stands (AfterPreventingBlockClear's creature.Block: Sturdy Clamp's, decision #706), the creature one the hook's code names;
                // the owner's is HookFact.OwnerBlock, below.
                case QueryValue { Name: "Block", Of: { } blockOf } when !IsOwner(blockOf) && CreatureOf(blockOf) is { } withBlock:
                    return CreatureFact(HookFact.CreatureBlock, withBlock);
                // A creature's max HP as it stands (base.Owner.Creature.MaxHp: Red Skull's threshold), the creature one the hook's code names.
                case QueryValue { Name: "MaxHp", Of: { } maxHpOf } when CreatureOf(maxHpOf) is { } withMaxHp:
                    return CreatureFact(HookFact.CreatureMaxHp, withMaxHp);
                // The change AfterCurrentHpChanged is told (its delta).
                case ParameterValue { Name: "delta" } or NamedValue { Name: "delta" } when _hook == nameof(HookName.AfterCurrentHpChanged):
                    return new HookFactValue(HookFact.HpChange);
                // The phase of the hook's player's turn (AfterHandEmptied's player.PlayerCombatState.Phase: Unceasing Top's IsValidPhase, decision #436).
                case QueryValue { Name: "Phase", Of: QueryValue { Name: "PlayerCombatState", Of: { } phaseOf } } when _hook == nameof(HookName.AfterHandEmptied)
                                                                                                                      && Unstored(phaseOf) is ParameterValue { Name: "player" } or NamedValue { Name: "player" }:
                    return new HookFactValue(HookFact.TurnPhase);
                // What a hit's block took (result.BlockedDamage: Reflect's damage back).
                case QueryValue { Name: "BlockedDamage", Of: ParameterValue { Name: "result" } or NamedValue { Name: "result" } } when _hook is "AfterDamageGiven" or "AfterDamageReceived":
                    return new HookFactValue(HookFact.HitBlocked);
                // What a hit dealt, its block included (result.TotalDamage: DamageResult's blocked plus unblocked).
                case QueryValue { Name: "TotalDamage", Of: ParameterValue { Name: "result" } or NamedValue { Name: "result" } } when _hook is "AfterDamageGiven" or "AfterDamageReceived":
                    return new HookFactValue(HookFact.HitTotal);
                // PowerCmd.Apply's scaling for the players (GetScaledAmountForMultiplayer: decision #234): the amount it's given, the players, the
                // fight's scaling (MultiplayerScalingModel.GetMultiplayerScaling: a fight constant the adapter reads from the game's own math).
                case NamedValue { Name: "amount" } or ParameterValue { Name: "amount" } when _hook == "GetScaledAmountForMultiplayer": return new HookFactValue(HookFact.ScaledAmount);
                case QueryValue { Name: "Count", Of: QueryValue { Name: "Players", Of: NamedValue { Name: "combatState" } or ParameterValue { Name: "combatState" } } } when _hook == "GetScaledAmountForMultiplayer":
                    return new HookFactValue(HookFact.PlayerCount);
                case QueryValue { Type: "MultiplayerScalingModel", Name: "GetMultiplayerScaling" } when _hook == "GetScaledAmountForMultiplayer":
                    return new HookFactValue(HookFact.EncounterScaling);
                // The play count the listeners before it gave (ModifyCardPlayCount's playCount).
                case ParameterValue { Name: "playCount" } or NamedValue { Name: "playCount" } when _hook == "ModifyCardPlayCount": return new HookFactValue(HookFact.PlayCountSoFar);
                // The X the listeners before it left (ModifyXValue's originalValue: decision #489).
                case ParameterValue { Name: "originalValue" } or NamedValue { Name: "originalValue" } when _hook == nameof(HookName.ModifyXValue): return new HookFactValue(HookFact.XSoFar);
                // The cards the next turn's hand draw has so far (ModifyHandDraw's count), read as none: what's read of the hook is what it adds to them
                // (decision #483: HandDrawSteps), never the draw itself, which no simulation makes.
                case ParameterValue { Name: "count" } or NamedValue { Name: "count" } when _hook == "ModifyHandDraw": return new HookConstant(0m);
                // Where the played card goes so far (ModifyCardPlayResultLocation's and AfterModifyingCardPlayResultLocation's location), and its pile.
                case ParameterValue { Name: "cardLocation" } or NamedValue { Name: "cardLocation" } when _hook is "ModifyCardPlayResultLocation" or "AfterModifyingCardPlayResultLocation":
                    return new HookFactValue(HookFact.ResultLocationSoFar);
                case QueryValue { Name: "pileType", Of: ParameterValue { Name: "cardLocation" } or NamedValue { Name: "cardLocation" } } when _hook is "ModifyCardPlayResultLocation" or "AfterModifyingCardPlayResultLocation":
                    return PileSoFar();
                case QueryValue { Type: "Decimal", Name: ".ctor", Arguments: var parts } when parts.All(part => part is ConstantValue):
                {
                    var numbers = parts.Cast<ConstantValue>().Select(part => part.Value).ToList();
                    return numbers.Count switch
                    {
                        1 => new HookConstant(numbers[0]),
                        5 => new HookConstant(new decimal((int)numbers[0], (int)numbers[1], (int)numbers[2], numbers[3] != 0, (byte)numbers[4])),
                        _ => throw new Gap(ReaderCapability.Arithmetic, $"gap: a decimal {value}"),
                    };
                }
                case QueryValue { Name: "Amount", Of: NamedValue { Name: "this" }, Type: "PowerModel" }:
                    return new HookFactValue(HookFact.Amount);
                // Its amount as its owner's side's turn started (PowerModel.AmountOnTurnStart: decision #585).
                case QueryValue { Name: "AmountOnTurnStart", Of: NamedValue { Name: "this" } } when _kind == ModelKind.Power:
                    return new HookFactValue(HookFact.AmountOnTurnStart);
                // An enchantment's own amount (EnchantmentModel.Amount, its card's: the engine reads it from SimCard.Enchantment), its status (Normal 0,
                // Disabled 1: its own state, stored by its code), and whom its card is aimed at (base.Card.TargetType).
                case QueryValue { Name: "Amount", Of: NamedValue { Name: "this" }, Type: "EnchantmentModel" } when _kind == ModelKind.Enchantment:
                    return new HookFactValue(HookFact.Amount);
                case QueryValue { Name: "Status", Of: NamedValue { Name: "this" }, Type: "EnchantmentModel" } when _kind == ModelKind.Enchantment:
                    return new HookField("Status");
                case var targetType when TargetsFact(targetType) is { } targets:
                    return targets;
                // One of its own properties (Kunai's AttacksPlayedThisTurn): simulator state, seeded from the game.
                case QueryValue { Of: NamedValue { Name: "this" }, IsProperty: true, Name: var property, Type: var declaring } when declaring == _type.Name && IsOwnMember(property):
                    return OwnProperty(property);
                // A base class's property its class overrides with a getter of its own (Insatiable Dominion's DisplayAmount): what its getter works out.
                case QueryValue { Of: NamedValue { Name: "this" }, IsProperty: true, Name: var overridden } when _type.GetProperty(overridden, Declared) is { GetMethod: not null, SetMethod: null }:
                    return OwnProperty(overridden);
                // A get-only property of the abstract game class it's built on (decision #400: TemporaryStrengthPower's Sign), what its getter works out
                // for this class (its IsPositive, the class's own).
                case QueryValue { Of: NamedValue { Name: "this" }, IsProperty: true, Name: var inherited } when InheritedGetter(inherited) is { } inheritedGetter:
                    if (!_inlining.Add(inherited)) throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: the property {inherited}");
                    try { return Pruned(Ways(ProgramReader.ReadReturnedWays(_type, inheritedGetter, _read))); }
                    finally { _inlining.Remove(inherited); }
                // One of its own plain fields (a count it keeps): simulator state, seeded from the game.
                case var ownField when OwnPlainField(ownField) is { } fieldName:
                    return new HookField(fieldName);
                case QueryValue { Name: "EnergyValue", Of: { } resources } when (resources is StoredValue stored ? stored.Value : resources) is QueryValue { Name: "Resources", Of: NamedValue { Name: "cardPlay" } or ParameterValue { Name: "cardPlay" } }:
                    return new HookFactValue(HookFact.CardEnergy);
                // The energy the card played spent, as ModifyCardPlayResultLocation is given it (its ResourceInfo resources: Feral's resources.EnergyValue,
                // decision #455): the play's, as cardPlay.Resources is.
                case QueryValue { Name: "EnergyValue", Of: { } given } when Unstored(given) is ParameterValue { Name: "resources" } or NamedValue { Name: "resources" }
                    && _hook == nameof(HookName.ModifyCardPlayResultLocation):
                    return new HookFactValue(HookFact.CardEnergy);
                // The energy the card played spent (cardPlay.Resources.EnergySpent: One for All's, decision #653), each play of its card play the same;
                // none for an auto-play. A damage's play too, on a way where it's there.
                case QueryValue { Name: "EnergySpent", Of: { } spentOf } when Unstored(spentOf) is QueryValue { Name: "Resources", Of: NamedValue { Name: "cardPlay" } or ParameterValue { Name: "cardPlay" } }
                    && (IsPlayHook(_hook) || DamageHooks.Contains(_hook)):
                    return new HookFactValue(HookFact.PlayEnergySpent);
                // The stars the card played spent (cardPlay.Resources.StarsSpent: Black Hole's), each play of its card play the same.
                case QueryValue { Name: "StarsSpent", Of: { } starsOf } when Unstored(starsOf) is QueryValue { Name: "Resources", Of: NamedValue { Name: "cardPlay" } or ParameterValue { Name: "cardPlay" } } && IsPlayHook(_hook):
                    return new HookFactValue(HookFact.PlayStars);
                case QueryValue { Name: "GetResolved", Of: QueryValue { Name: "EnergyCost", Of: { } costOf } } when IsPlayCard(costOf):
                    return new HookFactValue(HookFact.CardEnergy);
                // Whole numbers divided (int energySpent / 4: Orbit's) leave the whole part, as the CPU's div does: (a - a rem b) / b.
                case ArithmeticValue { Operator: "div" } whole when IsWhole(whole.Left) && IsWhole(whole.Right):
                {
                    var (dividend, divisor) = (Value(whole.Left), Value(whole.Right));
                    return new HookMath(HookOperation.Divide, new HookMath(HookOperation.Subtract, dividend, new HookMath(HookOperation.Remainder, dividend, divisor)), divisor);
                }
                case ArithmeticValue arithmetic:
                    return new HookMath(arithmetic.Operator switch
                    {
                        "add" => HookOperation.Add, "sub" => HookOperation.Subtract, "mul" => HookOperation.Multiply, "div" => HookOperation.Divide, "rem" => HookOperation.Remainder,
                        _ => throw new Gap(ReaderCapability.Arithmetic, $"gap: {arithmetic.Operator}"),
                    }, Value(arithmetic.Left), Value(arithmetic.Right));
                case QueryValue { Type: "Decimal", Name: var operatorName, Arguments: [var left, var right] } when OperatorOf(operatorName) is { } operation:
                    return new HookMath(operation, Value(left), Value(right));
                case QueryValue { Type: "Decimal", Name: "op_Implicit", Arguments: [var inner] }:
                    return Value(inner);
                // Math.Min and Math.Max of two values (PoisonPower.TriggerCount: Min(Amount, 1 + its opponents' Accelerant)), and Godot's Mathf's, the same
                // (Encore's PlaysRemaining: Max(0, Amount - its plays since applied), decision #713).
                case QueryValue { Type: "Math" or "Mathf", Name: "Min" or "Max", Arguments: [var left, var right] } bounded:
                    return new HookMath(bounded.Name == "Min" ? HookOperation.Min : HookOperation.Max, Value(left), Value(right));
                // A power of a value (Shadowmeld's (decimal)Math.Pow(2.0, base.Amount)): worked out in doubles, as Math.Pow does, then made a decimal.
                case QueryValue { Type: "Math", Name: "Pow", Arguments: [var basis, var exponent] }:
                    return new HookMath(HookOperation.Power, Value(basis), Value(exponent));
                // A power summed over the owner's living opponents (Sum(Where(GetOpponentsOf(base.Owner), c => c.IsAlive), a => a.GetPowerAmount<T>())).
                case QueryValue { Type: "Enumerable", Name: "Sum", Arguments: [var opponents, LambdaValue each] } when LivingOpponents(opponents) && PowerAmountOf(each) is { } summed:
                    return new HookFactValue(HookFact.OpponentsPowerAmount) { Of = PowerClass(summed) };
                // A sum a counter loop works out (decision #562: PoisonPower.CalculateTotalDamageNextTurn): its term for each round, the round's counter
                // HookFact.LoopRound.
                case LoopSumValue loopSum:
                    return new HookSum(Value(loopSum.Before), Value(loopSum.From), Value(loopSum.Below), Value(loopSum.Term));
                case ParameterValue { Name: LoopSumValue.RoundName }:
                    return new HookFactValue(HookFact.LoopRound);
                // Hook.ModifyDamage(runState, combatState, target, null, amount, props, null, null, ModifyDamageHookType.All, CardPreviewMode.None, out _) as a
                // value (decision #562: a poison tick's preview): the amount through the damage pipeline on the target, from no dealer and no card.
                case QueryValue { Type: "Hook", Name: "ModifyDamage", Arguments: [_, _, var damaged, NullValue, var amount, var props, NullValue, NullValue, ConstantValue hookType, ConstantValue previewMode, _] }
                    when hookType.Value == GameEnum(nameof(MegaCrit.Sts2.Core.Hooks.ModifyDamageHookType), nameof(MegaCrit.Sts2.Core.Hooks.ModifyDamageHookType.All)) && previewMode.Value == GameEnum(nameof(MegaCrit.Sts2.Core.Entities.Cards.CardPreviewMode), nameof(MegaCrit.Sts2.Core.Entities.Cards.CardPreviewMode.None)) && CreatureOf(damaged) is { } damagedCreature:
                    return new HookModifiedDamage(damagedCreature, Value(amount), Value(props));
                // The HP a previewed damage takes (v0.115.0's poison tick preview, decision #761): Sum(CreatureCmd.GetDamageResultsPreview(runState, combatState,
                // target, amount, props, null, null, DamagePreviewTiming.Poison), d => d.TotalDamage + d.OverkillDamage), from no dealer and no card.
                case QueryValue { Type: "Enumerable", Name: "Sum", Arguments: [var results, LambdaValue each] }
                    when Unstored(results) is QueryValue { Type: "CreatureCmd", Name: "GetDamageResultsPreview", Arguments: [_, _, var previewed, var previewAmount, var previewProps, NullValue, NullValue, ConstantValue timing] }
                    && timing.Value == GameEnum(nameof(MegaCrit.Sts2.Core.Entities.Creatures.DamagePreviewTiming), nameof(MegaCrit.Sts2.Core.Entities.Creatures.DamagePreviewTiming.Poison)) && CreatureOf(previewed) is { } previewedCreature && SumsWholeResults(each):
                    return new HookPreviewedHpLoss(previewedCreature, Value(previewAmount), Value(previewProps));
                // x-- and x++ on a decimal (Panache's DynamicVars["CardsLeft"].BaseValue--).
                case QueryValue { Type: "Decimal", Name: "op_Decrement" or "op_Increment", Arguments: [var stepped] } step:
                    return new HookMath(step.Name == "op_Decrement" ? HookOperation.Subtract : HookOperation.Add, Value(stepped), new HookConstant(1m));
                // -x on a decimal (Monologue's -StrengthApplied).
                case QueryValue { Type: "Decimal", Name: "op_UnaryNegation", Arguments: [var negated] }:
                    return new HookMath(HookOperation.Multiply, Value(negated), new HookConstant(-1m));
                // A local kept before a store to its own state it read, used after that store (Joss Paper's int cardsExhausted = CardsExhausted, then
                // CardsExhausted %= ExhaustAmount, then Draw(cardsExhausted / ExhaustAmount)): the value as it was, which the reader doesn't keep.
                case StoredValue stored when _stores.Any(store => store.Offset > stored.Offset && store.Offset < _at && ReadsOwn(stored.Value, store.Field)):
                {
                    // A let: the local worked out where the code keeps it (a LetStep there, before the store), read here as it was then.
                    if (_lets == null) throw new Gap(ReaderCapability.LocalKeptBeforeAStore, $"gap: a local keeps {stored.Value} from before it's stored, and is used after");
                    var name = "local" + stored.Offset.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    if (!_lets.Any(let => let.Name == name))
                    {
                        var at = _at;
                        _at = stored.Offset;
                        try { _lets.Add((name, stored.Offset, Value(stored.Value))); }
                        finally { _at = at; }
                    }
                    return new HookLocal(name);
                }
                case StoredValue stored:
                    return Value(stored.Value);
                case CompareValue compare:
                    return Compare(compare);
                // The players' turn number (base.Owner.PlayerCombatState.TurnNumber).
                case QueryValue { Name: "TurnNumber", Of: { } turnState } when Unstored(turnState) is QueryValue { Name: "PlayerCombatState", Of: { } turnOf } && IsOwnerOrHookPlayerAsOwner(turnOf):
                    return new HookFactValue(HookFact.TurnNumber);
                // The owner's energy as it stands (base.Owner.PlayerCombatState.Energy: Pael's Tears' as its owner's turn ends).
                case QueryValue { Name: "Energy", Of: QueryValue { Name: "PlayerCombatState", Of: { } energyOf } } when IsOwner(energyOf):
                    return new HookFactValue(HookFact.OwnerEnergy);
                // The fight's round (combatState.RoundNumber, base.Owner.CombatState.RoundNumber).
                case QueryValue { Name: "RoundNumber", Of: { } roundOf } when IsTheFight(roundOf):
                    return new HookFactValue(HookFact.RoundNumber);
                // The players in the fight (base.Owner.CombatState.RunState.Players.Count, combatState.Players.Count).
                case QueryValue { Name: "Count", Of: QueryValue { Name: "Players", Of: { } playersOf } } when IsTheFight(playersOf) || playersOf is QueryValue { Name: "RunState", Of: { } runOf } && IsTheFight(runOf):
                    return new HookFactValue(HookFact.PlayerCount);
                // The owner's block (base.Owner.Creature.Block).
                case QueryValue { Name: "Block", Of: { } blockOf } when IsOwner(blockOf):
                    return new HookFactValue(HookFact.OwnerBlock);
                // The cards in the owner's hand (PileType.Hand.GetPile(base.Owner).Cards.Count, its Cards kept in a local or not).
                case QueryValue { Name: "Count", Of: { } cards } when IsOwnersHandCards(cards):
                    return new HookFactValue(HookFact.OwnerHandCount);
                // The cards in a card's own pile (Regret's base.Pile.Cards.Count): its owner's hand's for a copy in it (HookFact.OwnPileCount).
                case QueryValue { Name: "Count", Of: QueryValue { Name: "Cards", Of: { } ownPile } } when IsOwnPile(ownPile):
                    return new HookFactValue(HookFact.OwnPileCount);
                // The potions the owner holds (base.Owner.Potions.Count(), decision #313).
                case QueryValue { Type: "Enumerable", Name: "Count", Arguments: [var potions] } when IsOwnersPotions(potions):
                    return new HookFactValue(HookFact.OwnerPotionCount);
                // The owner's orbs of a kind (OrbQueue.Orbs.Count(o => o is FrostOrb)).
                case QueryValue { Type: "Enumerable", Name: "Count", Arguments: [var orbs, LambdaValue lambda] } when IsOwnersOrbs(orbs) && OrbKindTested(lambda) is { } orbKind:
                    return new HookFactValue(HookFact.OwnerOrbCount) { Of = orbKind.ToString() };
                // All the owner's orbs (OrbQueue.Orbs.Count: Consuming Shadow's).
                // The hook's player's, in a test on a way that holds only where that player is its owner (Loop's Orbs.Count != 0: decision #587).
                case QueryValue { Name: "Count", Of: { } allOrbs } when IsOwnersOrbs(allOrbs) || _wayTestsHookPlayerIsOwner && IsEventPlayersOrbs(allOrbs):
                    return new HookFactValue(HookFact.OwnerOrbCount);
                // What its own data's Remove(cardPlay.Card, out value) took: the amount bound to the play.
                case OutValue { Call: var take, Parameter: 1 } when IsTakeBound(take):
                    return new HookFactValue(HookFact.BoundTaken);
                // A plain field of its own data (Dark Embrace's etherealCount): simulator state, seeded from the game.
                case QueryValue { Name: var dataField, Of: { } dataOf, Arguments.Count: 0, ValueType: "Int32" or "Boolean" or "Decimal" } when ProgramReader.IsOwnData(dataOf):
                    return new HookField(ProgramReader.OwnDataPrefix + dataField);
            }
            if (VarKey(value) is { } key) return Var(key);
            if (value is QueryValue { Name: "Props", Of: { } propsOf } && VarKey(propsOf) is { } propsKey) return Var(propsKey + ".Props");
            // A power's amount on a creature the code names (X.GetPower<T>().Amount: a called power's base.Amount, Cruelty's).
            if (value is QueryValue { Name: "Amount", Of: { } amountOf } && Getter(amountOf) is { Relic: false } amountGetter)
                return CreatureFact(HookFact.CreaturePowerAmount, amountGetter.Holder) with { Of = amountGetter.Model };
            // The same asked of the creature (dealer.GetPowerAmount<DoomPower>(): Undying Sigil's, decision #653), 0 where it has none.
            if (value is QueryValue { Name: "GetPowerAmount", GenericArguments: [var amountPower], Arguments.Count: 0, Of: { } holderOf } && CreatureOf(holderOf) is { } amountHolder)
                return CreatureFact(HookFact.CreaturePowerAmount, amountHolder) with { Of = PowerClass(amountPower) };
            // A nullable's value or its default ((x?.y?.Z).GetValueOrDefault(): Insatiable Dominion's turn number): each way's value, 0 where it's null.
            if (value is QueryValue { Name: "GetValueOrDefault", Arguments.Count: 0, Of: { } nullable }) return Value(OrDefault(Unstored(nullable)));
            // A value of several ways (a local set on each branch: Vulnerable's num after Paper Phrog, then Cruelty): the first way that holds.
            // A local's merged stores keep its name (decision #777): what a read model binds once (HookBindings.Bound).
            if (value is WaysValue ways)
                return new HookWays(ways.Ways.Select(way => new HookWay(Condition(way.When) ?? new HookConstant(1m), Value(way.Value))).ToList()) { Local = (ways as LocalWaysValue)?.Name };
            if (value is QueryValue { Of: { } receiver } call && ModelCall(call, receiver) is { } called) return called;
            if (Melody(value) is { } melody) return melody;
            throw new Gap(ReaderCapabilities.OfValue(value), $"gap: the value {value}");
        }

        /// <summary>A damage result's whole amount (d =&gt; d.TotalDamage + d.OverkillDamage: the HP it took past block, its block's share and its overkill).</summary>
        private static bool SumsWholeResults(LambdaValue each) =>
            each.Returned(LambdaValue.Item) is { } returned && Unstored(returned) is ArithmeticValue { Operator: "add", Left: var left, Right: var right }
            && new[] { Unstored(left), Unstored(right) } is [QueryValue { Name: var first, Of: NamedValue { Name: LambdaValue.ItemName } }, QueryValue { Name: var second, Of: NamedValue { Name: LambdaValue.ItemName } }]
            && new[] { first, second }.Order(StringComparer.Ordinal).SequenceEqual(new[] { "OverkillDamage", "TotalDamage" });

        /// <summary>
        /// A melody question (MelodyCmd, v0.115.0, kept by hand: decision #759): its owner's player holds one (HasWahMelody(base.Owner), HasMelody), how
        /// many they hold (MelodyCount), the card played gains its player one (IsFirstPlayOfMelody(cardPlay, tag), in a play hook); null for anything else.
        /// </summary>
        private HookValue? Melody(ProgramValue value)
        {
            if (ProgramReader.MelodyAsked(value, IsOwner) is { } held) return new HookFactValue(HookFact.HoldsMelody) { Of = held.ToString() };
            if (ProgramReader.MelodyCounted(value, IsOwner)) return new HookFactValue(HookFact.MelodyCount);
            if (Unstored(value) is QueryValue { Type: "MelodyCmd", Name: "IsFirstPlayOfMelody", Of: null, Arguments: [var played, var tag] } && IsPlayHook(_hook)
                && Unstored(played) is ParameterValue { Name: "cardPlay" } or NamedValue { Name: "cardPlay" } && ProgramReader.MelodyTag(tag) is { } gained)
                return new HookFactValue(HookFact.PlayGainsMelody) { Of = gained.ToString() };
            // Which completion of the three melodies (MelodyCmd.AllMelodiesCompletion, decision #763), an int? the code asks HasValue and Value of: whether
            // there is one (the fact at 0 or more), and its number.
            if (Unstored(value) is QueryValue { Name: "HasValue" or "get_HasValue", Of: { } nullable, Arguments.Count: 0 } && MelodyCompletion(nullable) is { } completed)
                return new HookMath(HookOperation.GreaterOrEqual, completed, new HookConstant(0m));
            if (Unstored(value) is QueryValue { Name: "Value" or "get_Value", Of: { } valued, Arguments.Count: 0 } && MelodyCompletion(valued) is { } completion)
                return completion;
            return null;
        }

        /// <summary>
        /// MelodyCmd.AllMelodiesCompletion (v0.115.0, decision #763): of the card played (cardPlay, in a play hook: as it started, its own tags counted), or of
        /// its owner's player (now); null for anything else.
        /// </summary>
        private HookValue? MelodyCompletion(ProgramValue value) => Unstored(value) switch
        {
            QueryValue { Type: "MelodyCmd", Name: "AllMelodiesCompletion", Of: null, Arguments: [var played] } when IsPlayHook(_hook)
                && Unstored(played) is ParameterValue { Name: "cardPlay" } or NamedValue { Name: "cardPlay" } => new HookFactValue(HookFact.MelodyCompletion) { Of = "Play" },
            QueryValue { Type: "MelodyCmd", Name: "AllMelodiesCompletion", Of: null, Arguments: [var player] } when IsOwner(player) => new HookFactValue(HookFact.MelodyCompletion),
            _ => null,
        };

        /// <summary>
        /// The key of a set of whole numbers one of its own fields keeps (decision #763: a HashSet&lt;int&gt;): a field of its own data (Lullaby's
        /// paidCompletions: "Data.paidCompletions") or of its class (Conductor's Baton's _triggeredCompletions, OwnPropertyPrefix for a DataStep's); null for
        /// any other collection.
        /// </summary>
        private string? NumberSetField(string collection)
        {
            if (collection.StartsWith(ProgramReader.OwnPropertyPrefix, StringComparison.Ordinal))
            {
                var own = collection[ProgramReader.OwnPropertyPrefix.Length..];
                return IsNumberSet(OwnMemberType(_type, own)) ? own : null;
            }
            return Procs.CardCode.NestedTypes(_type).Any(nested => IsNumberSet(nested.GetField(collection, Declared)?.FieldType)) ? ProgramReader.OwnDataPrefix + collection : null;
        }

        /// <summary>The type of a field or property its class (or a base class of it) declares by that name; null for none.</summary>
        private static Type? OwnMemberType(Type type, string name)
        {
            const System.Reflection.BindingFlags members = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            return type.GetField(name, members)?.FieldType ?? type.GetProperty(name, members)?.PropertyType;
        }

        /// <summary>
        /// A set of whole numbers (HashSet&lt;int&gt;), told by its names: a type read from an assembly file isn't the running one (BranchCode's main
        /// assembly), so never by its identity.
        /// </summary>
        private static bool IsNumberSet(Type? type) =>
            type is { IsGenericType: true } && type.GetGenericTypeDefinition().FullName == "System.Collections.Generic.HashSet`1"
            && type.GetGenericArguments() is [{ FullName: "System.Int32" }];

        /// <summary>
        /// The set of whole numbers a value is, one of its own (its data's field, this.field: NumberSetField), by its key; null for any other.
        /// </summary>
        private string? NumberSetOf(ProgramValue value) => Unstored(value) switch
        {
            QueryValue { Name: var dataField, Of: { } dataOf, Arguments.Count: 0 } when ProgramReader.IsOwnData(dataOf) => NumberSetField(dataField),
            QueryValue { Name: var ownField, Of: NamedValue { Name: "this" }, Arguments.Count: 0 } => NumberSetField(ProgramReader.OwnPropertyPrefix + ownField),
            _ => null,
        };

        /// <summary>
        /// A question to the fight's log, as the history ledger counts it (HistoryQueryReader, the one translation every card, power and relic
        /// shares); a gap of the kind the reader names when the ledger doesn't count it.
        /// </summary>
        private HookValue History(QueryValue code)
        {
            var reading = HistoryQueryReader.Read(code, (enumType, number) => EnumName(_game, enumType, number));
            // A sum of a count per card type (an Attack or a Skill: Nostalgia's): the counts added, or any of them there.
            if (reading.Sum is { Count: > 0 } parts)
                return parts.Select(part => (HookValue)new HookHistory(part) { Any = reading.AsksAny })
                    .Aggregate((sum, part) => new HookMath(reading.AsksAny ? HookOperation.Or : HookOperation.Add, sum, part));
            if (reading.Query is not { } query) throw new Gap(ReaderCapability.FightLog, $"gap: the fight's log ({reading.Gap}: {reading.Why}): {code}");
            return new HookHistory(query) { Any = reading.AsksAny };
        }

        /// <summary>
        /// A model got from a creature the code names: X.GetPower&lt;T&gt;() (a power on it), X.Player.GetRelic&lt;T&gt;() (a relic of its player):
        /// the creature and the class.
        /// </summary>
        private (HookCreature Holder, string Model, bool Relic)? Getter(ProgramValue value)
        {
            if (value is StoredValue stored) return Getter(stored.Value);
            if (value is not QueryValue { Name: "GetPower" or "GetRelic", GenericArguments: [var model], Of: { } receiver } query || CreatureOf(receiver) is not { } holder) return null;
            return query.Name == "GetPower" ? (holder, PowerClass(model), false) : (holder, RelicClass(model), true);
        }

        /// <summary>While the damage's card's own method is read (ModelCall): its own values are that card's.</summary>
        private bool _inSourceCardCall;

        /// <summary>
        /// A call into another model's own method on a model got from a creature (paperPhrog.ModifyVulnerableMultiplier(target, num, ...), on
        /// dealer.Player?.GetRelic&lt;PaperPhrog&gt;(); debilitate.ModifyWeakMultiplier(dealer, num, ...)): the method's returned value read from its
        /// code, its parameters the caller's arguments and its base.Owner the creature it was got from (its base.Amount that power's amount there),
        /// on each way the receiver is got (a ?? is one way each). Null for a call that isn't one; a gap where its code can't be read.
        /// </summary>
        private HookValue? ModelCall(QueryValue call, ProgramValue receiver)
        {
            // The damage's card's own method, on it as its class (heavyShot.ModifyAimAmount(num) on cardSource is HeavyShot: decision #232): its
            // returned value read from its code, its parameters the caller's arguments, its own values the card's (HookFact.SourceCardVar).
            if (Unstored(receiver) is QueryValue { Name: "is", Of: { } cardOf, Type: var cardClass } && IsSourceCard(Unstored(cardOf)))
            {
                var cardType = _game.GetType("MegaCrit.Sts2.Core.Models.Cards." + cardClass) ?? throw new Gap(ReaderCapability.ModelCall, $"gap: no card class {cardClass}");
                var cardMethod = cardType.GetMethods(Declared).FirstOrDefault(candidate => candidate.Name == call.Name && candidate.GetParameters().Length == call.Arguments.Count)
                    ?? throw new Gap(ReaderCapability.ModelCall, $"gap: {cardClass}.{call.Name} not found");
                if (cardMethod.ReturnType.Name != "Decimal") throw new Gap(ReaderCapability.ModelCall, $"gap: {cardClass}.{call.Name} gives a {cardMethod.ReturnType.Name}");
                var cardParameters = ProgramReader.ParameterNames(cardMethod).Select((name, index) => (name, call.Arguments[index])).ToDictionary(pair => pair.Item1, pair => pair.Item2, StringComparer.Ordinal);
                var cardReturned = (WaysValue)ProgramReader.ReadReturnedWays(cardType, cardMethod, _read).Map(part => part switch
                {
                    NamedValue { Name: "this" } => receiver,
                    ParameterValue { Name: var name } when cardParameters.TryGetValue(name, out var argument) => argument,
                    NamedValue { Name: var name } when cardParameters.TryGetValue(name, out var argument) => argument,
                    _ => null,
                });
                // The card's own values in its code (CardValue: base.DynamicVars["AimMultiplier"]) are the damage's card's, read as they run.
                _inSourceCardCall = true;
                try { return Ways(cardReturned); }
                finally { _inSourceCardCall = false; }
            }
            var receivers = (receiver is StoredValue stored ? stored.Value : receiver) is WaysValue receiverWays
                ? receiverWays.Ways.Where(way => way.Value is not NullValue).Select(way => (When: (ProgramCondition?)way.When, Getter: way.Value)).ToList()
                : new List<(ProgramCondition? When, ProgramValue Getter)> { (null, receiver) };
            if (receivers.Count == 0 || receivers.Any(way => Getter(way.Getter) == null)) return null;
            var ways = new List<HookWay>();
            foreach (var (when, getter) in receivers)
            {
                var (_, model, relic) = Getter(getter)!.Value;
                var calleeType = _type.Assembly.GetType((relic ? "MegaCrit.Sts2.Core.Models.Relics." : "MegaCrit.Sts2.Core.Models.Powers.") + model) ?? throw new Gap(ReaderCapability.ModelCall, $"gap: no class {model}");
                var method = calleeType.GetMethods(Declared).FirstOrDefault(candidate => candidate.Name == call.Name && candidate.GetParameters().Length == call.Arguments.Count)
                    ?? throw new Gap(ReaderCapability.ModelCall, $"gap: {model}.{call.Name} not found");
                if (method.ReturnType.Name != "Decimal") throw new Gap(ReaderCapability.ModelCall, $"gap: {model}.{call.Name} gives a {method.ReturnType.Name}");
                var returned = ProgramReader.ReadReturnedWays(calleeType, method, _read);
                // Its parameters are the caller's arguments, its own model (this) the one got from the creature: one map, so neither is read as the other.
                var parameters = ProgramReader.ParameterNames(method).Select((name, index) => (name, call.Arguments[index])).ToDictionary(pair => pair.Item1, pair => pair.Item2, StringComparer.Ordinal);
                var mapped = (WaysValue)returned.Map(part => part switch
                {
                    NamedValue { Name: "this" } => getter,
                    ParameterValue { Name: var name } when parameters.TryGetValue(name, out var argument) => argument,
                    NamedValue { Name: var name } when parameters.TryGetValue(name, out var argument) => argument,
                    _ => null,
                });
                if (mapped.Parts().Any(part => part is QueryValue { Name: "DynamicVars", Of: var varsOf } && Equals(varsOf, getter))) throw new Gap(ReaderCapability.ModelCall, $"gap: {model}.{call.Name} reads its own values");
                ways.Add(new HookWay(when == null ? new HookConstant(1m) : Condition(when) ?? new HookConstant(1m), Ways(mapped)));
            }
            return ways.Count == 1 && ways[0].When is HookConstant { Value: 1m } ? ways[0].Value : new HookWays(ways);
        }

        private Dictionary<string, decimal>? _canonical;

        /// <summary>One of the model's values, with its canonical value (what the class's CanonicalVars make it) for a state that has none.</summary>
        private HookVar Var(string key)
        {
            _canonical ??= CanonicalVars();
            var canonical = _canonical.TryGetValue(key, out var value) ? value
                : key.EndsWith("Power", StringComparison.Ordinal) && _canonical.TryGetValue("~PowerVar", out var powerValue) ? powerValue : 0m;
            return new HookVar(key) { Canonical = canonical };
        }

        /// <summary>
        /// The class's values as its CanonicalVars getter makes them (new CardsVar(3), new BlockVar(4, Unpowered), new DynamicVar("DamageDecrease",
        /// 0.75)): each by its key (the var class's own key, read from its constructor; a PowerVar's is its power's, the one key the hooks read that
        /// no other value gives) and its props.
        /// </summary>
        private Dictionary<string, decimal> CanonicalVars()
        {
            var found = new Dictionary<string, decimal>(StringComparer.Ordinal);
            MethodInfo? getter = null;
            for (var type = _type; type != null && getter == null; type = type.BaseType)
                getter = type.GetProperty(Sts2Mods.Core.Game.ReflectedMembers.CanonicalVars.Name, Declared)?.GetMethod;
            if (getter == null) return found;
            ProgramValue? made;
            try { made = ProgramReader.ReadReturnedValue(getter.DeclaringType!, getter, _read); }
            catch { return found; }
            var values = made is QueryValue { Name: ".ctor", Arguments: [ArrayValue array] } ? array.Items
                : made is QueryValue { Name: ".ctor", Arguments: [QueryValue single] } ? new[] { (ProgramValue)single } : Array.Empty<ProgramValue>();
            var powerVars = new List<decimal>();
            foreach (var value in values)
            {
                if (value is not QueryValue { Name: ".ctor", Type: var varType, Arguments: var arguments } || arguments.Count == 0) continue;
                decimal? Number(ProgramValue argument) { try { return Value(argument) is HookConstant constant ? constant.Value : null; } catch (Gap) { return null; } }
                if (varType == "DynamicVar" && arguments is [NamedValue name, var named] && Number(named) is { } namedValue) { found[name.Name.Trim('"')] = namedValue; continue; }
                // A PowerVar<T> named in its constructor (new PowerVar<AimPower>("EndOfTurnAim", 3)): its key is that name.
                if (varType.StartsWith("PowerVar", StringComparison.Ordinal) && arguments is [NamedValue { Name: var powerVarName }, var powerVarValue] && powerVarName.StartsWith('"')
                    && Number(powerVarValue) is { } namedPower) { found[powerVarName.Trim('"')] = namedPower; continue; }
                // Any other var named in its constructor (new EnergyVar("LoseEnergy", 2): Bread's two energies, decision #500): its key is that name, its props after it.
                if (arguments is [NamedValue { Name: var varName }, var varValue, ..] && varName.StartsWith('"') && Number(varValue) is { } namedNumber)
                {
                    found[varName.Trim('"')] = namedNumber;
                    if (arguments.Count > 2 && Number(arguments[2]) is { } namedProps) found[varName.Trim('"') + ".Props"] = namedProps;
                    continue;
                }
                if (Number(arguments[0]) is not { } number) continue;
                // A PowerVar<T>'s key is its power's class (its generic argument, as the var's own constructor names it).
                if (varType.StartsWith("PowerVar", StringComparison.Ordinal) && value is QueryValue { GenericArguments: [var power] }) { found[power] = number; continue; }
                if (varType.StartsWith("PowerVar", StringComparison.Ordinal)) { powerVars.Add(number); continue; }
                var key = VarClassKey(varType);
                found[key] = number;
                if (arguments.Count > 1 && Number(arguments[1]) is { } props) found[key + ".Props"] = props;
            }
            if (powerVars.Count == 1) found["~PowerVar"] = powerVars[0];
            return found;
        }

        /// <summary>The key a var class gives its value (its constructor's text: CardsVar's "Cards"), or its name less "Var".</summary>
        private string VarClassKey(string varType)
        {
            var type = _game.GetType("MegaCrit.Sts2.Core.Localization.DynamicVars." + varType);
            foreach (var constructor in type?.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? Array.Empty<ConstructorInfo>())
            {
                try { if (_read(constructor).FirstOrDefault(instruction => instruction.Text != null)?.Text is { } text) return text; }
                catch { /* no code */ }
            }
            return varType.EndsWith("Var", StringComparison.Ordinal) ? varType[..^3] : varType;
        }

        /// <summary>
        /// A nullable value as its GetValueOrDefault gives it: a null is 0, a value made a nullable (new Nullable&lt;T&gt;(x)) is x, each way of
        /// several so; anything else is a gap.
        /// </summary>
        private static ProgramValue OrDefault(ProgramValue nullable) => nullable switch
        {
            NullValue => new ConstantValue(0),
            QueryValue { Type: "Nullable`1", Name: ".ctor", Arguments: [var made] } => made,
            WaysValue ways => new WaysValue(ways.Ways.Select(way => (way.When, OrDefault(Unstored(way.Value)))).ToList()),
            _ => throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: the nullable {nullable}"),
        };

        /// <summary>
        /// A nullable value's HasValue: false for a null, true for a value made a nullable (new Nullable&lt;T&gt;(x)), each way of several so; null
        /// for anything else.
        /// </summary>
        private static ProgramValue? HasValueOf(ProgramValue nullable) => nullable switch
        {
            NullValue => new ConstantValue(0),
            QueryValue { Type: "Nullable`1", Name: ".ctor", Arguments: [_] } => new ConstantValue(1),
            WaysValue ways when ways.Ways.Select(way => HasValueOf(Unstored(way.Value))).ToList() is var values && values.All(value => value != null) =>
                new WaysValue(ways.Ways.Select((way, at) => (way.When, values[at]!)).ToList()),
            _ => null,
        };

        /// <summary>A card's own pile's type (base.Pile.Type) in its own hook (ModelKind.Card).</summary>
        private bool IsOwnPileType(ProgramValue value) =>
            _kind == ModelKind.Card && Unstored(value) is QueryValue { Name: "Type", Of: { } typeOf } && IsOwnPile(typeOf);

        /// <summary>A card's own pile (base.Pile) in its own hook (ModelKind.Card).</summary>
        private bool IsOwnPile(ProgramValue value) => _kind == ModelKind.Card && Unstored(value) is QueryValue { Name: "Pile", Of: NamedValue { Name: "this" } };

        /// <summary>
        /// The costed card's pile (card.Pile.Type, or the nullable a switch on card.Pile?.Type makes of it) in a card's cost hook (decision #334).
        /// </summary>
        private bool IsCostedPileType(ProgramValue value) => Unstored(value) switch
        {
            QueryValue { Name: "Type", Of: QueryValue { Name: "Pile", Of: { } pileOf } } => IsCostHook(_hook) && IsEventCard(Unstored(pileOf)) || IsPlayedAtItsStart(Unstored(pileOf)),
            QueryValue { Name: "GetValueOrDefault", Arguments.Count: 0, Of: { } nullable } => IsCostedPileType(OrDefault(Unstored(nullable))),
            // The switch's nullable, its null way the pile not there (no card a simulation costs is in no pile): the way that's made.
            WaysValue ways => ways.Ways.Any(way => IsCostedPileType(way.Value)) && ways.Ways.All(way => way.Value is ConstantValue { Value: 0 } || IsCostedPileType(way.Value)),
            _ => false,
        };

        /// <summary>
        /// The costed card's pile against one of the game's piles (case PileType.Hand: case PileType.Play: Free Attack's): the simulator's
        /// SimCardPile, any pile other than the hand or the play pile its Other. Null for any other compare.
        /// </summary>
        private HookValue? CostedPileCompare(CompareValue compare)
        {
            if (compare.Operator is not (Comparison.Equal or Comparison.NotEqual)) return null;
            foreach (var (one, other) in new[] { (compare.Left, compare.Right), (compare.Right, compare.Left) })
            {
                if (!IsCostedPileType(one) || other is not ConstantValue pile) continue;
                var simPile = EnumName(_game, "PileType", pile.Value) switch
                {
                    "Hand" => SimCardPile.Hand,
                    "Play" => SimCardPile.Play,
                    null => throw new Gap(ReaderCapability.CardFacts, $"gap: tests the card's pile is {pile.Value}"),
                    _ => SimCardPile.Other,
                };
                // The played card as its play begins is in the play pile (IsPlayedAtItsStart): the compare is decided.
                if (!IsCostHook(_hook))
                    return new HookConstant((simPile == SimCardPile.Play) == (compare.Operator == Comparison.Equal) ? 1m : 0m);
                return new HookMath(OperationOf(compare.Operator), new HookFactValue(HookFact.CardPile), new HookConstant((int)simPile));
            }
            return null;
        }

        /// <summary>A Modify hook's returns: each way's test and value, the first that holds.</summary>
        private HookValue Ways(WaysValue ways)
        {
            if (ways.Ways.Count == 0) throw new Gap(ReaderCapability.ValueNotFollowed, "gap: no return read");
            return new HookWays(ways.Ways.Select(way => new HookWay(Condition(way.When) ?? new HookConstant(1m), Value(way.Value))).ToList());
        }

        /// <summary>A true-or-false hook's returns (a Should hook's): each way's test and what it returns as a test (1 or 0), the first that holds.</summary>
        private HookValue TestWays(WaysValue ways)
        {
            if (ways.Ways.Count == 0) throw new Gap(ReaderCapability.ValueNotFollowed, "gap: no return read");
            return new HookWays(ways.Ways.Select(TestWay).ToList());
        }

        private HookWay TestWay((ProgramCondition When, ProgramValue Value) way) =>
            new(Condition(way.When) ?? new HookConstant(1m), Unstored(way.Value) is ConstantValue ? Value(way.Value) : Test(way.Value));

        private HookWay NumberWay((ProgramCondition When, ProgramValue Value) way) => new(Condition(way.When) ?? new HookConstant(1m), Value(way.Value));

        /// <summary>
        /// The last hook's returns read up to its first gap (decision #650), where the reader stopped in a way after its first: each way before it, the
        /// first that holds, then unknown where none of them does. A way that returns before the gap is read whole; the gap belongs only to the ways
        /// that reach it. Null where the hook read whole, or stopped in its first way. Its stores aren't part of it: nothing runs it (the hook is a gap
        /// for its class); a question that follows only ways ending before the gap asks it (OrbDamageModifierTests).
        /// </summary>
        public HookValue? ReadToTheGap { get; private set; }

        /// <summary>A hook's returns way by way (Ways, TestWays), noting what's read up to a way that doesn't read (ReadToTheGap) before it stops there.</summary>
        private HookWays WaysToTheGap(WaysValue ways, Func<(ProgramCondition When, ProgramValue Value), HookWay> translate)
        {
            if (ways.Ways.Count == 0) throw new Gap(ReaderCapability.ValueNotFollowed, "gap: no return read");
            var read = new List<HookWay>();
            foreach (var way in ways.Ways)
            {
                try { read.Add(translate(way)); }
                catch (Exception exception) when (exception is Gap or InvalidOperationException or NotSupportedException)
                {
                    if (read.Count == 0) throw;
                    read.Add(new HookWay(new HookConstant(1m), new HookUnknown($"{_type.Name}'s {_hook} isn't read past its first gap ({exception.Message})")));
                    ReadToTheGap = Pruned(new HookWays(read)) is var partial and not HookUnknown ? partial : null;
                    throw;
                }
            }
            return new HookWays(read);
        }

        /// <summary>
        /// A card's true-or-false hook the engine asks of a card listener (ShouldPlay, decision #524), read way by way as TestWays reads them. Run (Whole)
        /// where every way reads and they all answer the same constant, whatever the copy's own facts (the code's ways are every way to a return, so one
        /// holds: Enthralled's ShouldPlay is true wherever an auto-play asks it), or none asks the copy's own facts. Else unknown only from its first way
        /// that doesn't read or asks the copy's own facts (its pile: Normality's in its owner's hand; one listener answers for every copy of its class,
        /// followed by copy only in its owner's hand as the turn ends, decision #503): each way before it, the first that holds, then unknown where none of
        /// them does (Normality's is true for another player's card); unknown wherever it's asked where its first way stops.
        /// </summary>
        internal (HookValue Answer, bool Whole) CardAnswer(MethodInfo hook, string why)
        {
            _hook = hook.Name;
            var read = new List<HookWay>();
            var whole = true;
            try
            {
                foreach (var (when, value) in ProgramReader.ReadReturnedWays(_type, hook, _read).Ways)
                {
                    try { read.Add(new HookWay(Condition(when) ?? new HookConstant(1m), Unstored(value) is ConstantValue ? Value(value) : Test(value))); }
                    catch (Exception exception) when (exception is Gap or InvalidOperationException or NotSupportedException) { whole = false; break; }
                }
            }
            catch (Exception exception) when (exception is Gap or InvalidOperationException or NotSupportedException) { read.Clear(); whole = false; }
            static bool AsksTheCopy(HookWay way) => ModelSpec.ReadsTheCopy(new HookProgram(HookName.ShouldPlay, Array.Empty<HookStep>()) { Returns = new HookWays(new[] { way }) });
            if (whole && read.Count > 0)
            {
                var answered = Pruned(new HookWays(read));
                if (answered is HookConstant || answered is HookWays { Ways: [{ Value: HookConstant first }, ..] } alike && alike.Ways.All(way => first.Equals(way.Value)))
                    return (answered as HookConstant ?? ((HookWays)answered).Ways[0].Value, true);
                if (!read.Any(AsksTheCopy)) return (answered, true);
            }
            var kept = read.TakeWhile(way => !AsksTheCopy(way)).ToList();
            if (kept.Count == 0) return (new HookUnknown(why), false);
            kept.Add(new HookWay(new HookConstant(1m), new HookUnknown(why)));
            return (Pruned(new HookWays(kept)), false);
        }

        /// <summary>
        /// A creature-valued hook's returns (a redirect's: ModifyPreBlockDamageTarget, ModifyUnblockedDamageTarget): each way's test and the creature it
        /// names (its id: HookFact.CreatureId; a null: no one, Who.None). A creature the reader can't name is a gap.
        /// </summary>
        private HookValue CreatureWays(WaysValue ways)
        {
            if (ways.Ways.Count == 0) throw new Gap(ReaderCapability.ValueNotFollowed, "gap: no return read");
            HookValue CreatureValue(ProgramValue value) => CreatureOf(Unstored(value)) is { } creature ? CreatureFact(HookFact.CreatureId, creature)
                : Unstored(value) is NullValue ? new HookConstant(Who.None)
                : throw new Gap(ReaderCapability.ValueNotFollowed, $"gap: returns a creature the reader can't name ({value})");
            return new HookWays(ways.Ways.Select(way => new HookWay(Condition(way.When) ?? new HookConstant(1m), CreatureValue(way.Value))).ToList());
        }

        /// <summary>
        /// A played card's result location's ways (ModifyCardPlayResultLocation's returns: the location it's given, or that location with its pile and
        /// position set), each as the simulator's SimResultLocation (HookFact.ResultLocationSoFar for the one given). A pile and position the
        /// simulator has no location for (the bottom of the draw pile, a random place) is a gap.
        /// </summary>
        private HookValue LocationWays(WaysValue ways)
        {
            if (ways.Ways.Count == 0) throw new Gap(ReaderCapability.ResultLocation, "gap: no return read");
            HookValue LocationValue(ProgramValue value) => Unstored(value) switch
            {
                ParameterValue { Name: "cardLocation" } or NamedValue { Name: "cardLocation" } => new HookFactValue(HookFact.ResultLocationSoFar),
                FieldsSetValue { Of: ParameterValue { Name: "cardLocation" } or NamedValue { Name: "cardLocation" }, Fields: var fields } => new HookConstant((int)LocationOf(fields)),
                var other => throw new Gap(ReaderCapability.ResultLocation, $"gap: returns a location the reader can't follow ({other})"),
            };
            return new HookWays(ways.Ways.Select(way => new HookWay(Condition(way.When) ?? new HookConstant(1m), LocationValue(way.Value))).ToList());
        }

        /// <summary>The location a CardLocation's pile and position set name (PileType, CardPilePosition: the game's enums, read by name).</summary>
        private SimResultLocation LocationOf(IReadOnlyList<(string Field, ProgramValue Value)> fields)
        {
            string? Named(string field, string enumType) =>
                fields.FirstOrDefault(set => set.Field == field).Value is ConstantValue { Value: var number } ? (EnumMembers(_game, enumType) ?? throw new Gap(ReaderCapability.ResultLocation, $"gap: no enum {enumType}")).FirstOrDefault(member => member.Value == number).Name : null;
            var pile = Named("pileType", "PileType") ?? throw new Gap(ReaderCapability.ResultLocation, "gap: a location whose pile the reader can't follow");
            var position = Named("position", "CardPilePosition");
            return (pile, position) switch
            {
                ("Draw", "Top") => SimResultLocation.DrawTop,
                ("Hand", _) => SimResultLocation.HandTop,
                ("Exhaust", _) => SimResultLocation.Exhaust,
                ("Discard", _) => SimResultLocation.Default,
                ("None", _) => SimResultLocation.Nowhere,
                _ => throw new Gap(ReaderCapability.ResultLocation, $"gap: a location the simulator has none for ({pile}, {position ?? "its position as given"})"),
            };
        }

        /// <summary>
        /// The pile a location so far is in (ModifyCardPlayResultLocation's location.pileType), as the game's PileType number: the simulator's
        /// location so far, each way its pile.
        /// </summary>
        private HookValue PileSoFar()
        {
            var piles = EnumMembers(_game, "PileType") ?? throw new Gap(ReaderCapability.ResultLocation, "gap: no enum PileType");
            decimal Number(string pile) => piles.FirstOrDefault(member => member.Name == pile) is { Name: not null } found ? found.Value : throw new Gap(ReaderCapability.ResultLocation, $"gap: no PileType.{pile}");
            HookWay Way(SimResultLocation location, string pile) =>
                new(new HookMath(HookOperation.Equal, new HookFactValue(HookFact.ResultLocationSoFar), new HookConstant((int)location)), new HookConstant(Number(pile)));
            return new HookWays(new List<HookWay>
            {
                Way(SimResultLocation.Default, "Discard"), Way(SimResultLocation.DrawTop, "Draw"), Way(SimResultLocation.HandTop, "Hand"),
                Way(SimResultLocation.Exhaust, "Exhaust"), Way(SimResultLocation.Nowhere, "None"),
            });
        }

        /// <summary>
        /// A returned value with what its ways already decide left out: inside a way, a test its way's test needs is known to hold; after a way,
        /// what its failing tells; the right side of an and knows its left side held, of an or that it failed; a way that can't hold goes, and
        /// one that always does ends the list. The code's own ways (Vulnerable's num after Paper Phrog, then Cruelty, then Debilitate: each a
        /// value of every way before it) nest every test again, so this is what keeps a read model's value near the size of its code. A test is
        /// known by what it tests, wherever the code made it: a Modify hook's value changes nothing, so one test has one answer in a run. It
        /// changes no answer.
        /// </summary>
        internal static HookValue Pruned(HookValue value) => Pruned(value, ImmutableHashSet<HookValue>.Empty, ImmutableHashSet<HookValue>.Empty);

        private static HookValue Pruned(HookValue value, ImmutableHashSet<HookValue> holds, ImmutableHashSet<HookValue> fails)
        {
            switch (value)
            {
                case HookTest test:
                {
                    var inner = Pruned(test.Test, holds, fails);
                    return inner is HookConstant ? inner : test with { Test = inner };
                }
                case HookFactValue when holds.Contains(value): return new HookConstant(1m);
                case HookFactValue when fails.Contains(value): return new HookConstant(0m);
                case HookNot not:
                    return Not(Pruned(not.Inner, holds, fails));
                case HookMath { Operation: HookOperation.And } both:
                {
                    var left = Pruned(both.Left, holds, fails);
                    var (leftHolds, leftFails) = Known(left, holds, fails, truth: true);
                    return Simplified(both with { Left = left, Right = Pruned(both.Right, leftHolds, leftFails) });
                }
                case HookMath { Operation: HookOperation.Or } either:
                {
                    var left = Pruned(either.Left, holds, fails);
                    var (leftHolds, leftFails) = Known(left, holds, fails, truth: false);
                    return Simplified(either with { Left = left, Right = Pruned(either.Right, leftHolds, leftFails) });
                }
                case HookMath math:
                    return math with { Left = Pruned(math.Left, holds, fails), Right = Pruned(math.Right, holds, fails) };
                case HookWays ways:
                {
                    var kept = new List<HookWay>();
                    foreach (var way in ways.Ways)
                    {
                        var when = Pruned(way.When, holds, fails);
                        if (when is HookConstant { Value: 0m }) continue;
                        var (wayHolds, wayFails) = Known(when, holds, fails, truth: true);
                        var wayValue = Pruned(way.Value, wayHolds, wayFails);
                        if (when is HookConstant)
                        {
                            kept.Add(new HookWay(new HookConstant(1m), wayValue));
                            break;
                        }
                        kept.Add(new HookWay(when, wayValue));
                        // A later way is taken only where this one wasn't.
                        (holds, fails) = Known(when, holds, fails, truth: false);
                    }
                    if (kept.Count == 0) return new HookConstant(0m);
                    return kept[0].When is HookConstant ? kept[0].Value : ways with { Ways = kept };
                }
                default:
                    return value;
            }
        }

        /// <summary>
        /// What a condition's answer tells of its facts: held, an and's every part held (a not's part failed); failed, a single fact (or an or's
        /// every part) failed. Added to those known.
        /// </summary>
        private static (ImmutableHashSet<HookValue> Holds, ImmutableHashSet<HookValue> Fails) Known(HookValue when, ImmutableHashSet<HookValue> holds, ImmutableHashSet<HookValue> fails, bool truth)
        {
            switch (when)
            {
                case HookTest test: return Known(test.Test, holds, fails, truth);
                case HookNot not: return Known(not.Inner, holds, fails, !truth);
                case HookFactValue: return truth ? (holds.Add(when), fails) : (holds, fails.Add(when));
                case HookMath { Operation: HookOperation.And } when truth:
                case HookMath { Operation: HookOperation.Or } when !truth:
                {
                    var math = (HookMath)when;
                    var (leftHolds, leftFails) = Known(math.Left, holds, fails, truth);
                    return Known(math.Right, leftHolds, leftFails, truth);
                }
                default: return (holds, fails);
            }
        }

        /// <summary>
        /// The DynamicVars key a value reads (V[Cards]; DynamicVars.Damage stored and read; its BaseValue or IntValue), the property's own key read
        /// from DynamicVarSet's getter (Dexterity is "DexterityPower"); null when it isn't one of the model's values.
        /// </summary>
        private string? VarKey(ProgramValue value)
        {
            switch (value)
            {
                case StoredValue stored: return VarKey(stored.Value);
                case CardValue card: return KeyOfProperty(card.Key);
                case QueryValue { Name: "BaseValue" or "IntValue", Of: { } receiver }: return VarKey(receiver);
                // An indexed key (base.DynamicVars["SelfDamage"], cast to its kind: Inferno's DamageVar) before a property's.
                case QueryValue { Type: "DynamicVarSet", Name: "Item", Arguments: [NamedValue named] }: return named.Name.Trim('"');
                case QueryValue { Type: "DynamicVarSet", Name: var property, Of: QueryValue { Name: "DynamicVars", Of: NamedValue { Name: "this" } } }: return KeyOfProperty(property);
                default: return null;
            }
        }

        /// <summary>The key DynamicVarSet's property reads (its getter's text: Dexterity's "DexterityPower"), or the name itself (an indexed key).</summary>
        private string KeyOfProperty(string property) => ProgramReader.DynamicVarKey(_type.Assembly, property, _read);

        // ---- what values are

        /// <summary>
        /// The power class a value lists its owner's powers of (base.Owner.GetPowerInstances&lt;T&gt;(), made a list or not), or null.
        /// </summary>
        private static string? OwnersPowersOf(ProgramValue value) => Unstored(value) switch
        {
            QueryValue { Name: "ToList", Arguments: [var listed] } => OwnersPowersOf(listed),
            QueryValue { Name: "GetPowerInstances", GenericArguments: [var power], Of: { } receiver } when IsOwner(Unstored(receiver)) => power,
            _ => null,
        };

        /// <summary>
        /// A property of a monster class of the game's with a getter and no setter (Ceremonial Beast's RitualAmount): its class and getter, whose code
        /// works out its value; null for any other (a property with a setter is that monster's own state, MonsterStateStep's).
        /// </summary>
        private (Type Monster, MethodBase Getter)? OwnersMonsterGetter(string monsterClass, string property)
        {
            if (_game.GetType("MegaCrit.Sts2.Core.Models.Monsters." + monsterClass) is not { } monster || !IsMonsterClass(monsterClass)) return null;
            var declared = monster.GetProperty(property, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            return declared is { SetMethod: null, GetMethod: { } getter } ? (monster, getter) : null;
        }

        /// <summary>
        /// The power classes of the game's a removal by class takes off (a class, or every class of an abstract one: TemporaryStrengthPower's Dark
        /// Shackles, Flex Potion...), by name; a gap where one runs code of its own as it goes (PowerCmd.Remove calls its AfterRemoved).
        /// </summary>
        private IReadOnlyList<string> Removable(IEnumerable<string> classes)
        {
            var powers = new List<string>();
            foreach (var name in classes)
            {
                var type = _game.GetType("MegaCrit.Sts2.Core.Models.Powers." + name) ?? throw new Gap(ReaderCapability.CommandOnAnotherPower, $"gap: no power class {name}");
                var each = type.IsAbstract ? GameClasses.On(_type.Assembly).Where(candidate => !candidate.IsAbstract && type.IsAssignableFrom(candidate)).ToList() : new List<Type> { type };
                foreach (var power in each)
                {
                    // Its class or a base class below PowerModel declares an AfterRemoved (an override of PowerModel's, which does nothing). Its own class
                    // (Burrowed's PowerCmd.Remove<BurrowedPower>(base.Owner)): its AfterRemoved is one of the hooks read with it, as PowerCmd.Remove(this)'s is.
                    for (var declaring = power; declaring != null && declaring != _type && declaring.Name != nameof(MegaCrit.Sts2.Core.Models.PowerModel); declaring = declaring.BaseType)
                        if (declaring.GetMethod(nameof(MegaCrit.Sts2.Core.Models.PowerModel.AfterRemoved), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) != null)
                            throw new Gap(ReaderCapability.CommandOnAnotherPower, $"gap: removes {power.Name}, whose AfterRemoved runs as it goes");
                    powers.Add(power.Name);
                }
            }
            return powers.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        }

        /// <summary>
        /// The player a hook is told of (AfterHandEmptied's player: decision #436), where every way to the step has tested it's the model's owner
        /// (player == base.Owner, HookFact.EventIsOwners): the owner there.
        /// </summary>
        private bool IsOwnersEventPlayer(ProgramValue value, ProgramCondition? condition) =>
            _hook == nameof(HookName.AfterHandEmptied) && IsHookPlayer(value) && TestsHookPlayerIsOwnerOnEveryWay(condition);

        /// <summary>The hook's player parameter (player), kept in a local or not.</summary>
        private static bool IsHookPlayer(ProgramValue? value) => StepValues.Unstored(value) is ParameterValue { Name: "player" } or NamedValue { Name: "player" };

        /// <summary>One way to a step (a term of its condition) holds only where the hook's player is its owner (player == base.Owner, or != on the way it fails).</summary>
        private static bool TestsHookPlayerIsOwner(IReadOnlyList<ConditionLiteral> term) => term.Any(literal => literal.Test is CompareValue { Operator: Comparison.Equal or Comparison.NotEqual } compare
            && (compare.Operator == Comparison.Equal) == literal.Holds
            && (IsHookPlayer(compare.Left) && IsOwner(compare.Right) || IsOwner(compare.Left) && IsHookPlayer(compare.Right)));

        /// <summary>
        /// A hook whose player parameter is the player its event happened to, so the owner compared with it is HookFact.EventIsOwners (OwnerFact): a
        /// player's turn starting (AfterPlayerTurnStart's player), an orb channeled, a shuffle, gold, an emptied hand, the hand draw, the auto-post-play phase, an extra turn.
        /// </summary>
        private bool PlayerIsTheEvents => _hook is "AfterOrbChanneled" or "AfterShuffle" or "AfterGoldGained" or "AfterHandEmptied" or "ModifyHandDraw"
            or nameof(HookName.AfterAutoPostPlayPhaseEntered) or nameof(HookName.ShouldTakeExtraTurnEarly) or nameof(HookName.ShouldTakeExtraTurn) or nameof(HookName.AfterTakingExtraTurn) || PlayersTurnStartHooks.Contains(_hook);

        /// <summary>
        /// The hook's player's front orb (player.PlayerCombatState.OrbQueue.Orbs[0]: Loop's, decision #587) where every way to the step has tested the
        /// hook's player is its owner (its own condition, or the counter loop's it's in): the owner's front orb there.
        /// </summary>
        private bool IsEventPlayersFrontOrb(ProgramValue value, ProgramCondition? condition) =>
            Unstored(value) is QueryValue { Name: "Item" or "get_Item", Of: { } orbs, Arguments: [ConstantValue { Value: 0 }] } && IsEventPlayersOrbs(orbs)
            && (TestsHookPlayerIsOwnerOnEveryWay(condition) || TestsHookPlayerIsOwnerOnEveryWay(_loopCondition));

        /// <summary>
        /// The hook's player, or their creature (player.Creature), where every way to the step has tested the hook's player is its owner: its owner there
        /// (Toasty Mittens' Strength after its return on player != base.Owner.Creature.Player, decision #866).
        /// </summary>
        private bool IsHookPlayerAsOwner(ProgramValue value, ProgramCondition? condition) =>
            (IsHookPlayer(value) || Unstored(value) is QueryValue { Name: "Creature", Of: { } player } && IsHookPlayer(player))
            && (TestsHookPlayerIsOwnerOnEveryWay(condition) || TestsHookPlayerIsOwnerOnEveryWay(_loopCondition));

        /// <summary>Its owner, or the hook's player on a way of a condition that has tested they're its owner (decision #587).</summary>
        private bool IsOwnerOrHookPlayerAsOwner(ProgramValue value) => IsOwner(value) || _wayTestsHookPlayerIsOwner && IsHookPlayer(value);

        /// <summary>The creatures a power is applied to: its owner where the hook's player is (IsHookPlayerAsOwner), else as Targets reads them.</summary>
        private HookTarget PowerTarget(ProgramValue value, ProgramCondition? condition) => IsHookPlayerAsOwner(value, condition) ? HookTarget.Owner : Targets(value);

        private static bool TestsHookPlayerIsOwnerOnEveryWay(ProgramCondition? condition) => condition is { Terms.Count: > 0 } ways && ways.Terms.All(TestsHookPlayerIsOwner);

        /// <summary>The hook's player's orbs (player.PlayerCombatState.OrbQueue.Orbs), in a hook whose player is its event's.</summary>
        private bool IsEventPlayersOrbs(ProgramValue value) => PlayerIsTheEvents
            && Unstored(value) is QueryValue { Name: "Orbs", Of: QueryValue { Name: "OrbQueue", Of: QueryValue { Name: "PlayerCombatState", Of: { } player } } } && IsHookPlayer(player);

        /// <summary>
        /// The model's owner: base.Owner (a power's creature, a relic's, a potion's or an orb's player), an enchantment's or affliction's card's
        /// owner (base.Card.Owner), its player or creature.
        /// </summary>
        private static bool IsOwner(ProgramValue value) => value switch
        {
            // A local the code keeps it in (Red Skull's creature = base.Owner.Creature): what was stored.
            StoredValue stored => IsOwner(stored.Value),
            // A card's own (decision #500): the player whose piles hold it.
            QueryValue { Name: "Owner", Of: NamedValue { Name: "this" }, Type: "PowerModel" or "RelicModel" or "AbstractModel" or "PotionModel" or "OrbModel" or "CardModel" } => true,
            QueryValue { Name: "Owner", Of: QueryValue { Name: "Card", Of: NamedValue { Name: "this" }, Type: "EnchantmentModel" or "AfflictionModel" } } => true,
            // AfterRemoved's oldOwner: the creature it came off (PowerCmd.Remove passes power.Owner; the one parameter of the game's by that name).
            ParameterValue { Name: "oldOwner" } or NamedValue { Name: "oldOwner" } => true,
            // Its owner's monster's creature (base.Creature in a method of that monster's class its power calls on it: decision #275).
            QueryValue { Name: "Creature", Of: QueryValue { Name: "Monster", Of: { } monsterOf } } => IsOwner(monsterOf),
            // A monster's own creature (base.Creature in its own hook: decision #427), the enemy it's a listener of.
            QueryValue { Name: "Creature", Of: NamedValue { Name: "this" }, Type: "MonsterModel" } => true,
            QueryValue { Name: "Player" or "Creature", Of: { } receiver } => IsOwner(receiver),
            _ => false,
        };

        /// <summary>The fight's combat state: a hook's combatState parameter, the model's own (base.CombatState) or its owner's (base.Owner.CombatState).</summary>
        private static bool IsTheFight(ProgramValue value) => (value is StoredValue stored ? stored.Value : value) switch
        {
            ParameterValue { Name: "combatState" } or NamedValue { Name: "combatState" } => true,
            QueryValue { Name: "CombatState", Of: NamedValue { Name: "this" } } => true,
            QueryValue { Name: "CombatState", Of: { } receiver } => IsOwner(receiver),
            _ => false,
        };

        /// <summary>The owner's hand: PileType.Hand.GetPile(base.Owner) (the pile type read by its name on this branch).</summary>
        private bool IsOwnersHand(ProgramValue value) => IsOwnersPile(value, "Hand");

        /// <summary>One of the owner's piles: GetPile(pile, base.Owner) (PileType.Draw.GetPile(base.Owner.Player)), kept in a local or not.</summary>
        private bool IsOwnersPile(ProgramValue value, string pile) =>
            (value is StoredValue stored ? stored.Value : value) is QueryValue { Name: "GetPile", Arguments: [ConstantValue pileType, var whose] }
            && EnumName(_game, "PileType", pileType.Value) == pile && IsOwner(whose);

        /// <summary>
        /// The count of its owner's pick from their draw pile whose every card the body puts into their hand (decision #488: StratagemPower.AfterShuffle's
        /// CardSelectCmd.FromCombatPile(choiceContext, PileType.Draw.GetPile(base.Owner.Player), base.Owner.Player, new CardSelectorPrefs(prompt, Amount)), then
        /// foreach over what it picked: CardPileCmd.Add(item, PileType.Hand)): the selector's one count (exactly that many: its least and most). Null for any
        /// other pick: another pile or player, a filter, a least and a most of their own, or what it picked going anywhere else.
        /// </summary>
        private ProgramValue? PickedIntoHand(ChoiceStep choice)
        {
            if (choice.Command is not { DeclaringType: "CardSelectCmd", Name: "FromCombatPile" } || choice.Values is not [_, var pile, var picker, var prefs]) return null;
            if (!IsOwnersPile(pile, "Draw") || !IsOwner(Unstored(picker))) return null;
            if (CardEffects.Selector(prefs, choice.Command.FullName) is not { Arguments: [_, var count] }) return null;
            var putIntoHand = _body?.All().OfType<LoopStep>().Any(loop => loop.Items is { } items && IsPickFromOwnersDraw(items) && PutsEachIntoHand(loop.Body)) == true;
            return putIntoHand ? count : null;
        }

        /// <summary>
        /// A pick from the hand (CardSelectCmd.FromHand) whose cards go only to loops over them doing only what a projection doesn't follow (decision #866). A
        /// use of what it picked anywhere else (a count, an amount) is read where it's used, and is a gap there.
        /// </summary>
        private bool PickOnlyAProjectionLeavesOut(ChoiceStep choice)
        {
            if (choice.Command is not { DeclaringType: "CardSelectCmd", Name: "FromHand" } || _body == null) return false;
            var loops = _body.All().OfType<LoopStep>().Where(loop => loop.Items is { } items && IsPickFromHand(items)).ToList();
            return loops.Count > 0 && loops.All(loop => OnlyWhatAProjectionLeavesOut(loop.Body));
        }

        /// <summary>The pick's command and every command of the loops over what it picked (decision #867: what they set off, a listener may hear).</summary>
        private IEnumerable<CodeMember> PickCommands(ChoiceStep choice)
        {
            yield return choice.Command;
            foreach (var loop in _body!.All().OfType<LoopStep>().Where(loop => loop.Items is { } items && IsPickFromHand(items)))
                foreach (var inner in loop.Body)
                    if (inner is CommandStep command) yield return command.Command;
                    else if (inner is CardActionStep change) yield return change.Action;
        }

        /// <summary>What a pick from the hand gave (the result of CardSelectCmd.FromHand), kept in a local or not.</summary>
        private static bool IsPickFromHand(ProgramValue items) => Unstored(items) is ResultValue { Command: "CardSelectCmd.FromHand" };

        /// <summary>Steps that are each a command a projection doesn't follow (ReadModels.ProjectionIgnores: a card's change, CardCmd's, among them).</summary>
        private static bool OnlyWhatAProjectionLeavesOut(IReadOnlyList<ProgramStep> body) => body.Count > 0 && body.All(inner => inner switch
        {
            CommandStep command => ReadModels.ProjectionIgnores(command.Command),
            CardActionStep change => ReadModels.ProjectionIgnores(change.Action),
            _ => false,
        });

        /// <summary>What a pick from a combat pile gave (the result of CardSelectCmd.FromCombatPile), kept in a local or not.</summary>
        private static bool IsPickFromOwnersDraw(ProgramValue items) => Unstored(items) is ResultValue { Command: "CardSelectCmd.FromCombatPile" };

        /// <summary>A loop's body that puts its item into its owner's hand and does nothing else (CardPileCmd.Add(item, PileType.Hand), on no condition).</summary>
        private bool PutsEachIntoHand(IReadOnlyList<ProgramStep> body) =>
            body is [CommandStep { Command.FullName: "CardPileCmd.Add", Values: [var card, ConstantValue pile, ..] } add] && add.Condition is null or { IsAlways: true }
            && Unstored(card) is NamedValue { Name: "each" } && EnumName(_game, "PileType", pile.Value) == "Hand";

        /// <summary>
        /// The cards in the owner's hand as a loop goes over them: CardPile.GetCards(base.Owner, PileType.Hand) or GetPile(Hand, base.Owner).Cards, its
        /// ToList or not, kept in a local or not (decision #486).
        /// </summary>
        private bool IsOwnersHandItems(ProgramValue value)
        {
            var unstored = Unstored(value);
            if (unstored is QueryValue { Type: "Enumerable", Name: "ToList", Arguments: [var listed] }) unstored = Unstored(listed);
            // GetCards(Player, params PileType[]): its piles an array of one, Hand.
            if (unstored is QueryValue { Type: "CardPile", Name: "GetCards", Arguments: [var whose, var piles] } && IsOwner(Unstored(whose)))
                return (piles is ArrayValue { Items: [var only] } ? only : piles) is ConstantValue pileType && EnumName(_game, "PileType", pileType.Value) == "Hand";
            return IsOwnersHandCards(unstored);
        }

        /// <summary>The cards in the owner's hand: GetPile(Hand, base.Owner).Cards, kept in a local or not.</summary>
        private bool IsOwnersHandCards(ProgramValue value) =>
            (value is StoredValue stored ? stored.Value : value) is QueryValue { Name: "Cards", Of: { } pile } && IsOwnersHand(pile);

        /// <summary>The owner's potions: base.Owner.Potions (decision #313).</summary>
        private static bool IsOwnersPotions(ProgramValue value) =>
            (value is StoredValue stored ? stored.Value : value) is QueryValue { Name: "Potions", Of: { } player } && IsOwner(player);

        /// <summary>The potion a potion hook is given's owner (potion.Owner, a player, or its Creature: decision #313).</summary>
        private static bool IsPotionOwner(ProgramValue value) =>
            (value is StoredValue stored ? stored.Value : value) is QueryValue { Name: "Owner", Of: ParameterValue { Name: "potion" } or NamedValue { Name: "potion" } }
            || value is QueryValue { Type: "Player", Name: "Creature", Of: { } player } && IsPotionOwner(player);

        /// <summary>
        /// A loop body that is one OrbCmd.Passive of the loop's item with no target, on no test of its own (decision #590): whether its count is the
        /// trigger-count hooks' (countAffectedByHooks); null for any other body.
        /// </summary>
        private static bool? EachOrbsPassive(IReadOnlyList<ProgramStep> body)
        {
            if (body is not [CommandStep { Command.FullName: "OrbCmd.Passive" } passive] || passive.Condition is not (null or { IsAlways: true })) return null;
            var types = passive.Command.ParameterTypes;
            var values = passive.Values;
            var orbAt = IndexOf(types, "OrbModel");
            var targetAt = IndexOf(types, "Creature");
            var hooksAt = IndexOf(types, "Boolean");
            if (orbAt < 0 || orbAt >= values.Count || !StepValues.IsEach(Unstored(values[orbAt]))) return null;
            if (targetAt >= 0 && targetAt < values.Count && values[targetAt] is not NullValue) return null;
            if (hooksAt < 0 || hooksAt >= values.Count) return false;
            return values[hooksAt] is ConstantValue { Value: var counted } ? counted != 0 : null;
        }

        /// <summary>The owner's orbs: base.Owner.Player.PlayerCombatState.OrbQueue.Orbs.</summary>
        private static bool IsOwnersOrbs(ProgramValue value) =>
            (value is StoredValue stored ? stored.Value : value) is QueryValue { Name: "Orbs", Of: QueryValue { Name: "OrbQueue", Of: QueryValue { Name: "PlayerCombatState", Of: { } player } } }
            && IsOwner(player);

        /// <summary>
        /// The value reads its model's own field or property by this name (this.CardsExhausted; its data's field, Data.name), or one of its own
        /// properties whose getter does (Glass's PassiveVal reads _passiveVal).
        /// </summary>
        private bool ReadsOwn(ProgramValue value, string field) => value.Parts().Any(part => part is QueryValue { Name: var name, Of: var receiver } query
            && (receiver is NamedValue { Name: "this" } && name == field || receiver != null && ProgramReader.IsOwnData(receiver) && ProgramReader.OwnDataPrefix + name == field
                || receiver is NamedValue { Name: "this" } && query.IsProperty && GetterReadsOwn(name, field)));

        private bool GetterReadsOwn(string property, string field)
        {
            if (_type.GetProperty(property, Declared)?.GetMethod is not { } getter || !_inlining.Add("reads:" + property)) return false;
            try { return ProgramReader.ReadReturnedValue(_type, getter, _read) is { } returned && ReadsOwn(returned, field); }
            catch (InvalidOperationException) { return false; }
            finally { _inlining.Remove("reads:" + property); }
        }

        /// <summary>
        /// The enemies that can be hit: CombatState.HittableEnemies, filtered on IsHittable or not, or (for a player's model: an orb's, a relic's) its
        /// owner's opponents that can be hit (ToList(Where(GetOpponentsOf(base.Owner), e => e.IsHittable))), kept in a local or not.
        /// </summary>
        private bool IsHittableEnemies(ProgramValue value)
        {
            value = Unstored(value);
            // A value of several ways (base.Owner.CombatState?.HittableEnemies ?? Array.Empty<Creature>(): Serpent Form's): the ways that can hold, each
            // the hittable enemies, but for a fallback of no creatures (Array.Empty), reached only where the fight isn't there, never in a simulation.
            if (value is WaysValue ways)
            {
                var holding = ways.Ways.Where(way => Simplified(Condition(way.When) ?? new HookConstant(1m)) is not HookConstant { Value: 0m })
                    .Where(way => Unstored(way.Value) is not QueryValue { Type: "Array" or "Enumerable", Name: "Empty", Arguments.Count: 0 }).ToList();
                return holding.Count > 0 && holding.All(way => IsHittableEnemies(way.Value));
            }
            if (value is QueryValue { Name: "ToList", Arguments: [var listed] }) value = Unstored(listed);
            if (value is QueryValue { Type: "Enumerable", Name: "Where", Arguments: [var filtered, LambdaValue hittable] } && LambdaReads(hittable, "IsHittable")) value = Unstored(filtered);
            return value is QueryValue { Name: "HittableEnemies" }
                || _kind is ModelKind.Orb or ModelKind.Relic && value is QueryValue { Name: "GetOpponentsOf", Arguments: [var whose] } && IsOwner(whose);
        }

        /// <summary>A lambda that gives its parameter's property by this name (e => e.IsHittable, c => c.CurrentHp).</summary>
        private static bool LambdaReads(LambdaValue lambda, string property) =>
            lambda.Returned(LambdaValue.Item) is QueryValue { Name: var name, Of: NamedValue { Name: LambdaValue.ItemName } } && name == property;

        /// <summary>The hooks given an orb (its parameter orb).</summary>
        private static readonly HashSet<string> OrbHooks = new(StringComparer.Ordinal) { "ModifyOrbValue", "ModifyOrbPassiveTriggerCounts", "AfterModifyingOrbPassiveTriggerCount", "AfterOrbEvoked", "AfterOrbChanneled" };

        /// <summary>The orb a hook is given (its orb parameter).</summary>
        private bool IsHookOrb(ProgramValue value) => Unstored(value) is ParameterValue { Name: "orb" } or NamedValue { Name: "orb" } && OrbHooks.Contains(_hook);

        /// <summary>The player whose the hook's orb is (orb.Owner).</summary>
        private bool IsOrbOwner(ProgramValue value) => value is QueryValue { Name: "Owner", Of: { } orb } && IsHookOrb(orb);

        /// <summary>The owner's front orb (base.Owner.PlayerCombatState.OrbQueue.Orbs[0]).</summary>
        private static bool IsOwnersFrontOrb(ProgramValue value) =>
            Unstored(value) is QueryValue { Name: "Item" or "get_Item", Of: { } orbs, Arguments: [ConstantValue { Value: 0 }] } && IsOwnersOrbs(orbs);

        /// <summary>
        /// The count and type of a loop that makes each of a few random cards into its owner's hand and does nothing else: its items a
        /// CardFactory.GetForCombat(base.Owner.Player, Where(the owner's character's card pool, c => c.Type == T), count, rng), listed or not; its body
        /// one CardPileCmd.AddGeneratedCardToCombat of the item into the owner's hand, for the owner. Null otherwise.
        /// </summary>
        private (ProgramValue Count, SimCardType Type)? RandomCardsMadeInHand(ProgramValue items, IReadOnlyList<ProgramStep> body)
        {
            var source = Unstored(items);
            if (source is QueryValue { Name: "ToList", Arguments: [var listed] }) source = Unstored(listed);
            if (source is not QueryValue { Type: "CardFactory", Name: "GetForCombat", Arguments: [var player, var options, var count, _] } || !IsOwner(Unstored(player))) return null;
            if (body is not [CommandStep { Command.FullName: "CardPileCmd.AddGeneratedCardToCombat" } add] || add.Values.Count < 3 || Unstored(add.Values[0]) is not NamedValue { Name: "each" }) return null;
            var types = add.Command.ParameterTypes;
            var pileAt = IndexOf(types, "PileType");
            var creatorAt = IndexOf(types, "Player");
            if (pileAt < 0 || add.Values[pileAt] is not ConstantValue pile || EnumName(_game, "PileType", pile.Value) != "Hand" || creatorAt < 0 || !IsOwner(add.Values[creatorAt])) return null;
            if (Unstored(options) is not QueryValue { Type: "Enumerable", Name: "Where", Arguments: [var pool, LambdaValue ofType] }) return null;
            if (!pool.Parts().Any(part => part is QueryValue { Name: "CardPool" }) || !pool.Parts().Any(IsOwner)) return null;
            if (ofType.Body.Terms is not [[{ Holds: true, Test: CompareValue { Operator: Comparison.Equal, Left: QueryValue { Name: "Type", Of: ParameterValue { Name: var tested } }, Right: ConstantValue type } }]]
                || tested != ofType.Parameter) return null;
            return EnumName(_game, "CardType", type.Value) is { } typeName && EnumNames.TryParse<SimCardType>(typeName, out var simType) ? (count, simType) : null;
        }

        /// <summary>
        /// CardPileCmd.AddGeneratedCardsToCombat of a card factory's roll for its owner (CardFactory.GetDistinctForCombat or GetForCombat, listed or not,
        /// kept in a local or not) into its owner's hand, made by its owner, whose pool MadePools reads (decision #686): a MakeRandomInHandStep of the roll's
        /// count, its type the one every part of its pool keeps (None where they keep several or any), its pool read. Null for any other.
        /// </summary>
        private MakeRandomInHandStep? RollMadeInHand(CommandStep add)
        {
            var types = add.Command.ParameterTypes;
            var values = add.Values;
            var pileAt = IndexOf(types, "PileType");
            var creatorAt = IndexOf(types, "Player");
            if (values.Count < 3 || pileAt < 0 || creatorAt < 0 || values[pileAt] is not ConstantValue pile || EnumName(_game, "PileType", pile.Value) != "Hand"
                || !IsOwner(values[creatorAt])) return null;
            var source = Unstored(values[0]);
            if (source is QueryValue { Type: "Enumerable", Name: "ToList" or "ToArray", Arguments: [var listed] }) source = Unstored(listed);
            if (source is not QueryValue { Type: "CardFactory", Name: "GetDistinctForCombat" or "GetForCombat", Arguments: [var player, _, var count, _] } roll
                || !IsOwner(Unstored(player)) && !(IsHookPlayer(player) && TestsHookPlayerIsOwnerOnEveryWay(add.Condition))) return null;
            if (_body == null || Procs.Programs.MadePools.Read(values[0], _body) is not { } shape) return null;
            var kept = shape.Parts.Select(part => part.Types is [var only] ? only : (MegaCrit.Sts2.Core.Entities.Cards.CardType?)null).Distinct().ToList();
            var type = kept is [{ } one] && EnumNames.TryParse<SimCardType>(one.ToString(), out var simType) ? simType : SimCardType.None;
            // A roll of distinct cards takes at most as many as its pool holds (CardFactory.GetDistinctForCombat's TakeRandom(count)): its count where the
            // pool is sure to hold that many (decision #689: Spectrum Shift's, Hello World's, Orange Dough's).
            var made = values[0];
            var freed = _body.All().OfType<LoopStep>().Any(loop => loop.Items is { } items && SameValue(items, made) && FreesEachOfTheRoll(items, loop.Body));
            return RandomMake(Value(count), type, shape) with { UpToPool = roll.Name == "GetDistinctForCombat", FreeThisTurn = freed };
        }

        /// <summary>
        /// A loop over a card factory's roll (listed or not, kept in a local or not) whose body only makes each card free this turn (item.SetToFreeThisTurn():
        /// Crossbow's, decision #690).
        /// </summary>
        private static bool FreesEachOfTheRoll(ProgramValue items, IReadOnlyList<ProgramStep> body)
        {
            var source = Unstored(items);
            if (source is QueryValue { Type: "Enumerable", Name: "ToList" or "ToArray", Arguments: [var listed] }) source = Unstored(listed);
            return source is QueryValue { Type: "CardFactory", Name: "GetDistinctForCombat" or "GetForCombat" } && body.Count > 0
                && body.All(step => step is CardActionStep { Action.Name: "SetToFreeThisTurn", Values.Count: 0 } free && StepValues.IsEach(Unstored(free.Card)) && step.Condition is null or { IsAlways: true });
        }

        /// <summary>Whether the hook's code makes the same list into a hand later (CardPileCmd.AddGeneratedCardsToCombat of it, which RollMadeInHand reads).</summary>
        private bool MadeLater(ProgramValue items) =>
            _body != null && _body.All().OfType<CommandStep>().Any(add => add.Command.FullName == "CardPileCmd.AddGeneratedCardsToCombat" && add.Values.Count > 0 && SameValue(add.Values[0], items));

        /// <summary>Two values the code reads the same (a local read twice: the same stored value).</summary>
        private static bool SameValue(ProgramValue left, ProgramValue right) => Unstored(left).ToString() == Unstored(right).ToString();

        /// <summary>
        /// CardPileCmd.AddGeneratedCardToCombat of the first card of a card factory's roll for its owner (FirstOrDefault of CardFactory.GetDistinctForCombat or
        /// GetForCombat of a count of at least one, kept in a local or not) into its owner's hand, made by its owner, whose pool MadePools reads (decision #688):
        /// a MakeRandomInHandStep of one card that may find none (UpToPool), its type the one every part of its pool keeps. The test of that card against null
        /// around the make is the step's own (<see cref="WithoutNullTestOf"/>). Null for any other.
        /// </summary>
        private MakeRandomInHandStep? FirstOfRollMadeInHand(CommandStep add)
        {
            var types = add.Command.ParameterTypes;
            var values = add.Values;
            var pileAt = IndexOf(types, "PileType");
            var creatorAt = IndexOf(types, "Player");
            if (values.Count < 3 || pileAt < 0 || creatorAt < 0 || values[pileAt] is not ConstantValue pile || EnumName(_game, "PileType", pile.Value) != "Hand"
                // Made by its owner, or by the hook's player tested to be its owner on every way to the make or around its loop (Mythic Form's, decision #692).
                || !IsOwner(values[creatorAt]) && !(IsHookPlayer(values[creatorAt]) && (TestsHookPlayerIsOwnerOnEveryWay(add.Condition) || TestsHookPlayerIsOwnerOnEveryWay(_loopCondition)))) return null;
            // The first card of a roll, FirstOrDefault (Creative AI's) or First (Vexing Puzzlebox's, made free this turn first: decision #697).
            if (Unstored(values[0]) is QueryValue { Name: "FirstOrDefault" or "First" })
                return FirstOfRoll(values[0], add.Condition) is { } first ? first with { FreeThisTurn = FreedBeforeMade(values[0], add.Offset) } : null;
            // Your pick of one card among a roll offered on a choose-a-card screen you can't skip (Toolbox's, decision #697).
            if (PickOfARoll(values[0], add.Condition) is { } pickMade) return pickMade;
            // A card of a model a random pick takes from a list of cards (combatState.CreateCard(Rng.NextItem(Where(TarotCards.All, ...)), player): Mythic Form's,
            // decision #692), for its owner: one card of that list made, where the pick found one (NextItem of an empty list is null).
            if (Unstored(values[0]) is QueryValue { Name: "CreateCard", Arguments: [var picked, var player] } && Unstored(picked) is QueryValue { Name: "NextItem", Arguments: [_] }
                && (IsOwner(Unstored(player)) || IsHookPlayer(player) && (TestsHookPlayerIsOwnerOnEveryWay(add.Condition) || TestsHookPlayerIsOwnerOnEveryWay(_loopCondition)))
                && _body != null && Procs.Programs.MadePools.Read(values[0], _body) is { } listed)
                return RandomMake(new HookConstant(1m), SimCardType.None, listed) with { UpToPool = true };
            return null;
        }

        /// <summary>
        /// The first card of a card factory's roll for its owner (First or FirstOrDefault of CardFactory.GetDistinctForCombat or GetForCombat of a count of at
        /// least one), whose pool MadePools reads, as one card made up to its pool (decision #688): its type the one every part of its pool keeps. Null for any other.
        /// </summary>
        private MakeRandomInHandStep? FirstOfRoll(ProgramValue card, ProgramCondition? condition)
        {
            if (Unstored(card) is not QueryValue { Type: "Enumerable", Name: "FirstOrDefault" or "First", Arguments: [var rolled] }) return null;
            if (Unstored(rolled) is not QueryValue { Type: "CardFactory", Name: "GetDistinctForCombat" or "GetForCombat", Arguments: [var player, _, ConstantValue count, _] }
                || Convert.ToInt64(count.Value, System.Globalization.CultureInfo.InvariantCulture) < 1
                // The hook's player, tested to be its owner on every way to the make, or around the loop it's in (Creative AI's early return before its loop).
                || !IsOwner(Unstored(player)) && !(IsHookPlayer(player) && (TestsHookPlayerIsOwnerOnEveryWay(condition) || TestsHookPlayerIsOwnerOnEveryWay(_loopCondition)))) return null;
            if (_body == null || Procs.Programs.MadePools.Read(card, _body) is not { } shape) return null;
            var kept = shape.Parts.Select(part => part.Types is [var only] ? only : (MegaCrit.Sts2.Core.Entities.Cards.CardType?)null).Distinct().ToList();
            var type = kept is [{ } one] && EnumNames.TryParse<SimCardType>(one.ToString(), out var simType) ? simType : SimCardType.None;
            return RandomMake(new HookConstant(1m), type, shape) with { UpToPool = true };
        }

        /// <summary>
        /// Whether the hook's code makes <paramref name="card"/> free this turn before the make at <paramref name="madeAt"/> (Vexing Puzzlebox's
        /// cardModel.SetToFreeThisTurn() on its roll's first card, decision #697): that make's FreeThisTurn, no step of its own.
        /// </summary>
        private bool FreedBeforeMade(ProgramValue card, int madeAt) =>
            _body != null && _body.All().OfType<CardActionStep>().Any(free => free is { Action.Name: "SetToFreeThisTurn", Values.Count: 0 } && free.Offset < madeAt && SameValue(free.Card, card));

        /// <summary>
        /// A card made free this turn (SetToFreeThisTurn) that a later make of the hook's code makes into its owner's hand as the first card of a roll (Vexing
        /// Puzzlebox's, decision #697): read with that make (its FreeThisTurn).
        /// </summary>
        private bool FreedThenMadeInHand(CardActionStep free) =>
            _body != null && _body.All().OfType<CommandStep>().Any(add => add.Command.FullName == "CardPileCmd.AddGeneratedCardToCombat" && add.Offset > free.Offset && add.Values.Count > 0
                && SameValue(add.Values[0], free.Card) && FirstOfRollMadeInHand(add) is { FreeThisTurn: true });

        /// <summary>
        /// A card factory's roll for the hook's owner (CardFactory.GetDistinctForCombat or GetForCombat, listed or not, kept in a local or not): its count; null for
        /// any other value.
        /// </summary>
        private ProgramValue? RollCountOf(ProgramValue value, ProgramCondition? condition)
        {
            var source = Unstored(value);
            if (source is QueryValue { Type: "Enumerable", Name: "ToList" or "ToArray", Arguments: [var listed] }) source = Unstored(listed);
            return source is QueryValue { Type: "CardFactory", Name: "GetDistinctForCombat" or "GetForCombat", Arguments: [var player, _, var count, _] }
                && (IsOwner(Unstored(player)) || IsHookPlayer(player) && (TestsHookPlayerIsOwnerOnEveryWay(condition) || TestsHookPlayerIsOwnerOnEveryWay(_loopCondition))) ? count : null;
        }

        /// <summary>
        /// Your pick of one card among a roll offered on a choose-a-card screen (CardSelectCmd.FromChooseACardScreen(context, a roll of the hook's owner, its owner)
        /// with no skip: Toolbox's colorless cards, decision #697), whose pool MadePools reads: one card of that pool, whichever you take, made where the roll
        /// offers one (its count at least one, and the pool sure to hold one: UpToPool). Its test against null around the make is the step's own: the screen gives
        /// none only for an empty roll. A pick you may skip is whether you take it, your pick: null, as for any other value.
        /// </summary>
        private MakeRandomInHandStep? PickOfARoll(ProgramValue picked, ProgramCondition? condition)
        {
            if (Unstored(picked) is not ResultValue { Command: "CardSelectCmd.FromChooseACardScreen", Arguments: [_, var offered, var picker, ..] } pick || pick.Arguments.Count > 4
                || pick.Arguments.Count == 4 && Unstored(pick.Arguments[3]) is not ConstantValue { Value: 0 } || !IsOwner(Unstored(picker))) return null;
            if (RollCountOf(offered, condition) is not { } rolled || _body == null || Procs.Programs.MadePools.Read(picked, _body) is not { } shape) return null;
            return RandomMake(new HookMath(HookOperation.Min, new HookConstant(1m), Value(rolled)), TypeKeptBy(shape), shape) with { UpToPool = true };
        }

        /// <summary>
        /// A loop over your pick among a roll offered on a simple grid (CardSelectCmd.FromSimpleGrid(context, a roll of the hook's owner, its owner, new
        /// CardSelectorPrefs(prompt, n)): exactly n), making each card picked into its owner's hand and doing nothing else (Choices Paradox's, decision #697),
        /// whose pool MadePools reads: n cards of that pool, whichever you take, no more than the roll offers (UpToPool). Null for any other loop.
        /// </summary>
        private MakeRandomInHandStep? PicksOfARollMadeInHand(ProgramValue items, IReadOnlyList<ProgramStep> body, ProgramCondition? condition)
        {
            if (Unstored(items) is not ResultValue { Command: "CardSelectCmd.FromSimpleGrid", Arguments: [_, var offered, var picker, var prefs] } || !IsOwner(Unstored(picker))) return null;
            if (CardEffects.Selector(prefs, "CardSelectCmd.FromSimpleGrid") is not { Arguments: [_, var count] }) return null;
            if (body is not [CommandStep { Command.FullName: "CardPileCmd.AddGeneratedCardToCombat" } add] || add.Condition is not (null or { IsAlways: true }) || add.Values.Count < 3
                || Unstored(add.Values[0]) is not NamedValue { Name: "each" }) return null;
            var types = add.Command.ParameterTypes;
            var pileAt = IndexOf(types, "PileType");
            var creatorAt = IndexOf(types, "Player");
            if (pileAt < 0 || add.Values[pileAt] is not ConstantValue pile || EnumName(_game, "PileType", pile.Value) != "Hand" || creatorAt < 0 || !IsOwner(add.Values[creatorAt])) return null;
            if (RollCountOf(offered, condition) is not { } rolled || _body == null || Procs.Programs.MadePools.Read(items, _body) is not { } shape) return null;
            return RandomMake(new HookMath(HookOperation.Min, Value(count), Value(rolled)), TypeKeptBy(shape), shape) with { UpToPool = true };
        }

        /// <summary>
        /// A pick among a roll (CardSelectCmd.FromChooseACardScreen or FromSimpleGrid) whose cards a make of the hook's code reads (PickOfARoll, PicksOfARollMadeInHand:
        /// Toolbox's, Choices Paradox's, decision #697): read with that make, no step of its own.
        /// </summary>
        private bool PickReadWithItsMake(ChoiceStep choice)
        {
            if (_body == null || choice.Command is not { DeclaringType: "CardSelectCmd", Name: "FromChooseACardScreen" or "FromSimpleGrid" } || choice.Values.Count < 2) return false;
            bool OfThisPick(ProgramValue value) => Unstored(value) is ResultValue { Arguments.Count: > 1 } result && result.Command == choice.Command.FullName && SameValue(result.Arguments[1], choice.Values[1]);
            return _body.All().Any(step => step switch
            {
                CommandStep { Command.FullName: "CardPileCmd.AddGeneratedCardToCombat" } add => add.Values.Count > 0 && OfThisPick(add.Values[0]) && PickOfARoll(add.Values[0], add.Condition) != null,
                LoopStep { Items: { } items } loop => OfThisPick(items) && PicksOfARollMadeInHand(items, loop.Body, loop.Condition) != null,
                _ => false,
            });
        }

        /// <summary>The card type every part of a pool keeps (its filter's one type), else None.</summary>
        private static SimCardType TypeKeptBy(Procs.Programs.MadePools.Shape shape)
        {
            var kept = shape.Parts.Select(part => part.Types is [var only] ? only : (MegaCrit.Sts2.Core.Entities.Cards.CardType?)null).Distinct().ToList();
            return kept is [{ } one] && EnumNames.TryParse<SimCardType>(one.ToString(), out var simType) ? simType : SimCardType.None;
        }

        /// <summary>A loop's items that are a card factory's roll (listed or not, kept in a local or not).</summary>
        private static bool IsFactoryRoll(ProgramValue items)
        {
            var source = Unstored(items);
            if (source is QueryValue { Type: "Enumerable", Name: "ToList" or "ToArray", Arguments: [var listed] }) source = Unstored(listed);
            return source is QueryValue { Type: "CardFactory", Name: "GetDistinctForCombat" or "GetForCombat" };
        }

        /// <summary>
        /// A keyword on the first card of a roll that its code puts into an array it then makes into its owner's hand (Call of the Void's
        /// CardCmd.ApplyKeyword(array[i] = First(GetDistinctForCombat(player, its pool, 1, rng)), Ethereal) for each of its Amount rounds, then
        /// AddGeneratedCardsToCombat(array, Hand, owner), decision #691): that card made, the keyword on it (Ethereal only), each in its round, as the
        /// array's cards are each added and heard in turn. Null for any other.
        /// </summary>
        private MakeRandomInHandStep? KeywordOnARollFilledIntoTheHand(CommandStep keyword)
        {
            if (keyword.Values.Count < 2 || KeywordsOf(keyword.Values[1]) is not ["Ethereal"] || _body == null || !_inCounterLoop) return null;
            if (!_body.All().OfType<CommandStep>().Any(IsArrayMadeIntoTheHand)) return null;
            return FirstOfRoll(keyword.Values[0], keyword.Condition) is { } made ? made with { Ethereal = true } : null;
        }

        /// <summary>
        /// Every keyword the hook's code puts on a card is Ethereal on the first card of a factory roll in a counter loop's body (Call of the Void's), so each
        /// card of the array it fills is made there (KeywordOnARollFilledIntoTheHand).
        /// </summary>
        private bool FillsReadAsMade()
        {
            if (_body == null) return false;
            var inLoops = _body.All().OfType<LoopStep>().Where(loop => loop.Items == null).SelectMany(loop => loop.Body).OfType<CommandStep>().Where(step => step.Command.FullName == "CardCmd.ApplyKeyword").ToList();
            var every = _body.All().OfType<CommandStep>().Where(step => step.Command.FullName == "CardCmd.ApplyKeyword").ToList();
            return inLoops.Count > 0 && inLoops.Count == every.Count
                && inLoops.All(step => step.Values.Count >= 2 && KeywordsOf(step.Values[1]) is ["Ethereal"] && Unstored(step.Values[0]) is QueryValue { Type: "Enumerable", Name: "First" or "FirstOrDefault", Arguments: [var rolled] }
                    && Unstored(rolled) is QueryValue { Type: "CardFactory", Name: "GetDistinctForCombat" or "GetForCombat" });
        }

        /// <summary>
        /// CardPileCmd.AddGeneratedCardsToCombat of an array the hook's code makes empty (new CardModel[n]) and fills element by element, into its owner's hand,
        /// made by its owner (Call of the Void's): its cards are the ones its keyword steps made (KeywordOnARollFilledIntoTheHand), each in its round.
        /// </summary>
        private bool IsArrayMadeIntoTheHand(CommandStep add)
        {
            if (add.Command.FullName != "CardPileCmd.AddGeneratedCardsToCombat") return false;
            var types = add.Command.ParameterTypes;
            var values = add.Values;
            var pileAt = IndexOf(types, "PileType");
            var creatorAt = IndexOf(types, "Player");
            return values.Count >= 3 && pileAt >= 0 && creatorAt >= 0 && values[pileAt] is ConstantValue pile && EnumName(_game, "PileType", pile.Value) == "Hand"
                && IsOwner(values[creatorAt]) && values[0] is StoredValue { Value: ArrayValue { Items.Count: 0 } };
        }

        /// <summary>
        /// A make's condition without its test of the card made against null (Creative AI's if (cardModel != null) around its make of the first card of a roll):
        /// the step makes that card only where it isn't null (MakeRandomInHandStep.UpToPool, decision #688). The condition as it was where it has no such test.
        /// </summary>
        private static ProgramCondition? WithoutNullTestOf(ProgramCondition? condition, ProgramValue made)
        {
            if (condition == null) return null;
            var card = Unstored(made).ToString();
            // Or the model a card is made of (Mythic Form's if (cardModel != null) around CreateCard(cardModel, player), decision #692).
            var model = Unstored(made) is QueryValue { Name: "CreateCard", Arguments: [var modelMade, _] } ? Unstored(modelMade).ToString() : card;
            foreach (var literal in condition.Literals)
            {
                // card != null, or the card itself as the test (the compiler's branch on a reference that isn't null).
                var notNull = literal.Test is CompareValue { Operator: Comparison.Equal or Comparison.NotEqual, Left: var tested, Right: NullValue } compare
                    ? (compare.Operator == Comparison.NotEqual) == literal.Holds && Unstored(tested).ToString() is var testedText && (testedText == card || testedText == model)
                    : literal.Holds && Unstored(literal.Test).ToString() is var heldText && (heldText == card || heldText == model);
                if (notNull) return condition.Without(ProgramCondition.Of(literal));
            }
            return condition;
        }

        /// <summary>
        /// A roll made into its owner's hand with the pool its code reads (decision #686), its cards the running game's (SimAdapter.MadePoolOf), worked out the
        /// first time a simulation asks: the game's models are loaded by then. A character's pool is the owner's character's where the simulation knows it
        /// (decision #694: SimPlayer.Character), every character's elsewhere (the read model is every owner's): it holds every card the roll can give.
        /// </summary>
        private static MakeRandomInHandStep RandomMake(HookValue count, SimCardType type, Procs.Programs.MadePools.Shape? shape) =>
            new(count, type) { Pool = shape?.ToString(), Cards = shape == null ? null : SimAdapter.PoolSourceOf(shape) };

        /// <summary>What a foreach of the code goes over: the fight's players (CombatState.Players), its hittable enemies; null for anything else.</summary>
        private HookItems? ItemsOf(ProgramValue items) =>
            Unstored(items) is QueryValue { Name: "Players", Of: QueryValue { Name: "CombatState" } } ? HookItems.Players
            // The owner's side, unfiltered (foreach over CombatState.GetTeammatesOf(base.Owner): Tank's teammates given Guarded).
            : Unstored(items) is QueryValue { Name: "GetTeammatesOf", Arguments: [var whose] } && IsOwner(whose) ? HookItems.Teammates
            : IsHittableEnemies(items) ? HookItems.HittableEnemies : null;

        /// <summary>
        /// The owner's side filtered by a lambda (Where(CombatState.GetTeammatesOf(base.Owner), c => ...), a ToList of it or not, kept in a local or
        /// not): the lambda, else null.
        /// </summary>
        private static LambdaValue? TeammatesWhere(ProgramValue items)
        {
            var unstored = Unstored(items);
            if (unstored is QueryValue { Type: "Enumerable", Name: "ToList", Arguments: [var listed] }) unstored = Unstored(listed);
            return unstored is QueryValue { Type: "Enumerable", Name: "Where", Arguments: [QueryValue { Name: "GetTeammatesOf", Arguments: [var whose] }, LambdaValue filter] } && IsOwner(whose)
                ? filter : null;
        }

        /// <summary>A value as kept in a local or not (a StoredValue's value).</summary>
        private static ProgramValue Unstored(ProgramValue value) => value is StoredValue stored ? Unstored(stored.Value) : value;

        /// <summary>Its owner's Osty (base.Owner.Osty: its player's pet).</summary>
        private static bool IsOwnersOsty(ProgramValue value) => (value is StoredValue stored ? stored.Value : value) is QueryValue { Name: "Osty", Of: { } ostyOf } && IsOwner(ostyOf);

        /// <summary>
        /// Every living player creature of the fight (Where(CombatState.PlayerCreatures, c => c.IsAlive), a ToList of it or not, kept in a local or not):
        /// the fight's players, whoever's code asks.
        /// </summary>
        private static bool LivingPlayerCreatures(ProgramValue value)
        {
            var unstored = Unstored(value);
            if (unstored is QueryValue { Type: "Enumerable", Name: "ToList", Arguments: [var listed] }) unstored = Unstored(listed);
            return unstored is QueryValue { Type: "Enumerable", Name: "Where", Arguments: [QueryValue { Name: "PlayerCreatures", Of: QueryValue { Name: "CombatState" } }, LambdaValue alive] }
                && alive.Returned(LambdaValue.Item) is QueryValue { Name: "IsAlive", Of: NamedValue { Name: LambdaValue.ItemName } };
        }

        /// <summary>
        /// A list of creatures the code works out, as what it goes over and its filter (each item HookWho.Each): a side's creatures (the side whose turn
        /// is ending, CombatState.GetCreaturesOnSide(side) in a turn's-end hook; its owner's, GetCreaturesOnSide(base.Owner.Side) or GetTeammatesOf),
        /// the hittable enemies, the creatures the hook is told (AfterDiedToDoom's creatures), a Where of one, ToList'd or not, kept in a local or not,
        /// or what a method of a model's class returns for the call's arguments (DoomPower.GetDoomedCreatures(creatures): a Where of them on each one's
        /// own Doom). Null for anything else.
        /// </summary>
        private (HookItems Over, HookValue? Where)? CreatureList(ProgramValue value)
        {
            var unstored = Unstored(value);
            // The hittable enemies, filtered on IsHittable or not (an orb's Where(GetOpponentsOf(base.Owner), e => e.IsHittable)).
            if (IsHittableEnemies(unstored)) return (HookItems.HittableEnemies, null);
            if (unstored is QueryValue { Type: "Enumerable", Name: "ToList", Arguments: [var listed] }) return CreatureList(listed);
            // A list but one creature (Except(list, [it]): Reattach's other segments, its side but its owner): the list, each item not that one.
            if (unstored is QueryValue { Type: "Enumerable", Name: "Except", Arguments: [var whole, QueryValue { Name: ".ctor", Arguments: [var excluded] }] })
            {
                if (CreatureList(whole) is not { } all) return null;
                var notIt = ItemTest(new LambdaValue(ExceptItem, ProgramCondition.Of(new ConditionLiteral("Except", new CompareValue(Comparison.NotEqual, new ParameterValue(ExceptItem), excluded), Holds: true))), isResult: false);
                return (all.Over, all.Where == null ? notIt : Simplified(new HookMath(HookOperation.And, all.Where, notIt)));
            }
            if (unstored is QueryValue { Type: "Enumerable", Name: "Where", Arguments: [var filtered, LambdaValue filter] })
            {
                if (CreatureList(filtered) is not { } inner) return null;
                var where = ItemTest(filter, isResult: false);
                return (inner.Over, inner.Where == null ? where : Simplified(new HookMath(HookOperation.And, inner.Where, where)));
            }
            if (unstored is QueryValue { Name: "GetTeammatesOf", Arguments: [var whose] } && IsOwner(whose)) return (HookItems.Teammates, null);
            if (unstored is QueryValue { Name: "GetCreaturesOnSide", Arguments: [var side] })
            {
                if (Unstored(side) is QueryValue { Name: "Side", Of: { } sideOf } && IsOwner(sideOf)) return (HookItems.Teammates, null);
                if (Unstored(side) is ParameterValue { Name: "side" } or NamedValue { Name: "side" } && TurnEndHooks.Contains(_hook ?? "")) return (HookItems.SideEnding, null);
                return null;
            }
            if (unstored is ParameterValue { Name: "creatures" } or NamedValue { Name: "creatures" } && _hook == nameof(HookName.AfterDiedToDoom)) return (HookItems.Told, null);
            // A method of a model's class that gives a list (DoomPower.GetDoomedCreatures, static or its own): what its code returns, its parameters the
            // call's arguments.
            if (unstored is QueryValue { Name: var method, Arguments: var arguments, Type: var declaring } call && !call.IsProperty
                && (call.Of == null || call.Of is NamedValue { Name: "this" } && declaring == _type.Name) && _inlining.Add("list:" + declaring + "." + method))
            {
                try { return ListMethodReturned(declaring, method, arguments, call.Of == null) is { } returned ? CreatureList(returned) : null; }
                finally { _inlining.Remove("list:" + declaring + "." + method); }
            }
            return null;
        }

        /// <summary>
        /// A list of one item filtered (decision #701: Where(new ReadOnlySingleElementList(x), c =&gt; ...), Where of that again, ToArray'd or ToList'd or not,
        /// kept in a local or not): the unfiltered list, its item, and the filters applied to the item (what holds where the list holds it). Null for any
        /// other value.
        /// </summary>
        private static (ProgramValue List, ProgramValue Item, ProgramCondition Filter)? FilteredOne(ProgramValue value)
        {
            var unstored = Unstored(value);
            if (unstored is QueryValue { Type: "Enumerable", Name: "ToArray" or "ToList", Arguments: [var listed] }) unstored = Unstored(listed);
            if (unstored is not QueryValue { Type: "Enumerable", Name: "Where", Arguments: [var filtered, LambdaValue filter] }) return null;
            if (Unstored(filtered) is QueryValue { Name: ".ctor", Arguments: [var single] } listOfOne && listOfOne.Type.StartsWith("<>z__ReadOnlySingleElementList", StringComparison.Ordinal))
                return (filtered, Unstored(single), filter.Applied(Unstored(single)));
            return FilteredOne(filtered) is { } inner ? (inner.List, inner.Item, inner.Filter.And(filter.Applied(inner.Item))) : null;
        }

        /// <summary>
        /// A command given a filtered list of one item (decision #701: Waterfall Giant's dominion's PowerCmd.Apply on [creature].Where(c =&gt;
        /// !c.HasPower&lt;MinionPower&gt;()).ToArray()) read as the same command on the list of that one, on its condition and the filter applied to the
        /// item: the list holds it exactly where the filter holds. In its condition and its values, the list's length or count is that filter (1 or 0),
        /// whether it has any too, and its first item the item; a test the step's own condition makes on its every way is known inside its values' ways
        /// (a ?. chain on the list's first item, reached past the early return on its length). Null where no value is such a list.
        /// </summary>
        private static CommandStep? WithFilteredOneRead(CommandStep command)
        {
            var filters = ProgramCondition.Always;
            var values = new List<ProgramValue>(command.Values.Count);
            foreach (var value in command.Values)
            {
                if (FilteredOne(value) is { } one)
                {
                    filters = filters.And(one.Filter);
                    values.Add(one.List);
                }
                else values.Add(value);
            }
            if (filters.IsAlways) return null;
            var outer = command.Condition is { Terms.Count: 1 } single ? single : null;
            ProgramValue? Read(ProgramValue part) => part switch
            {
                WaysValue ways when outer != null => new WaysValue(ways.Ways.Select(way => (way.When.Without(outer).Map(Read), way.Value.Map(Read))).ToList()),
                QueryValue { Name: "Item", Of: { } indexed, Arguments: [ConstantValue { Value: 0 }] } when FilteredOne(indexed) is { } first => first.Item,
                QueryValue { Name: "Length" or "Count", Of: { } counted, Arguments.Count: 0 } when FilteredOne(counted) is { } listed => new ConditionValue(listed.Filter),
                QueryValue { Type: "Enumerable", Name: "Any" or "Count", Of: null, Arguments: [var asked] } when FilteredOne(asked) is { } any => new ConditionValue(any.Filter),
                _ => null,
            };
            return command with
            {
                Values = values.Select(value => value.Map(Read)).ToList(),
                Condition = (command.Condition?.Map(Read) ?? ProgramCondition.Always).And(filters),
            };
        }

        /// <summary>The item of the filter an Except of one creature reads as (each item not that creature): no name the game's code can have.</summary>
        private const string ExceptItem = "<excepted>";

        /// <summary>The first creature of a list the code works out (First(list): HookFirst), or null for any other value.</summary>
        private HookFirst? FirstOfList(ProgramValue value) =>
            Unstored(value) is QueryValue { Type: "Enumerable", Name: "First", Arguments: [var list] } && CreatureList(list) is { } listed ? new HookFirst(listed.Over, listed.Where) : null;

        /// <summary>
        /// How many creatures of a list the code works out there are (list.Count), or pass a filter (Count(list, c => ...): Book Repair Knife's), as
        /// HookCount; null for any other value.
        /// </summary>
        private HookCount? CountOfList(ProgramValue value)
        {
            var unstored = Unstored(value);
            // The hittable enemies' count is HookFact.HittableEnemyCount's (the cases above it).
            if (unstored is QueryValue { Name: "Count", Of: { } countedList, Arguments.Count: 0 } && !IsHittableEnemies(countedList) && CreatureList(countedList) is { } counted)
                return new HookCount(counted.Over, counted.Where);
            if (unstored is QueryValue { Type: "Enumerable", Name: "Count", Arguments: [var list, LambdaValue filter] } && CreatureList(list) is { } listed)
            {
                var where = ItemTest(filter, isResult: false);
                return new HookCount(listed.Over, listed.Where == null ? where : Simplified(new HookMath(HookOperation.And, listed.Where, where)));
            }
            return null;
        }

        /// <summary>A question of a power class's own (one of its <see cref="Questions"/>: DoomPower.IsOwnerDoomed).</summary>
        private bool IsPowerQuestion(string power, string question) =>
            _game.GetType("MegaCrit.Sts2.Core.Models.Powers." + power) is { } powerType && Questions(powerType).Any(method => method.Name == question);

        /// <summary>The value of the game's enum <paramref name="enumName"/>'s member <paramref name="member"/>, read from the game's types; null where it has none.</summary>
        private long? GameEnum(string enumName, string member) =>
            GameClasses.Named(_type.Assembly, enumName).FirstOrDefault(type => type.IsEnum)?.GetField(member)?.GetRawConstantValue() is { } raw
                ? Convert.ToInt64(raw, System.Globalization.CultureInfo.InvariantCulture) : null;

        /// <summary>A power's own public whole-number methods with no parameters another class can ask (ModelSpec.Numbers: PoisonPower.CalculateTotalDamageNextTurn).</summary>
        internal static IEnumerable<MethodInfo> Numbers(Type type) => type.GetMethods(Declared)
            .Where(method => method.IsPublic && !method.IsStatic && !method.IsVirtual && !method.IsSpecialName && method.GetParameters().Length == 0 && method.ReturnType.Name == "Int32");

        /// <summary>
        /// A class's own questions another class's code may ask of it: its instance methods that take nothing and give a true-or-false, not a hook (not
        /// virtual) nor a property's getter (DoomPower.IsOwnerDoomed). Read into ModelSpec.Tests.
        /// </summary>
        internal static IEnumerable<MethodInfo> Questions(Type type) => type.GetMethods(Declared)
            .Where(method => !method.IsStatic && !method.IsVirtual && !method.IsSpecialName && !method.Name.StartsWith('<') && method.GetParameters().Length == 0 && method.ReturnType.Name == "Boolean");

        /// <summary>The turn's-end hooks, told the side whose turn is ending (their side parameter).</summary>
        private static readonly HashSet<string> TurnEndHooks = new(StringComparer.Ordinal) { "BeforeSideTurnEndVeryEarly", "BeforeSideTurnEndEarly", "BeforeSideTurnEnd", "AfterSideTurnEnd", "AfterSideTurnEndLate" };

        /// <summary>
        /// What a method of its own class or of a power class returns, read from its code, its parameters the call's arguments (its this its own), for a
        /// method that gives a list of creatures; null otherwise.
        /// </summary>
        private ProgramValue? ListMethodReturned(string declaring, string method, IReadOnlyList<ProgramValue> arguments, bool isStatic)
        {
            var owner = declaring == _type.Name ? _type : _game.GetType("MegaCrit.Sts2.Core.Models.Powers." + declaring);
            if (owner == null) return null;
            var found = owner.GetMethods(Declared | BindingFlags.Static).FirstOrDefault(candidate => candidate.Name == method && candidate.IsStatic == isStatic
                && candidate.GetParameters().Length == arguments.Count && candidate.ReturnType.Name is var returned && (returned.StartsWith("IReadOnlyList", StringComparison.Ordinal) || returned.StartsWith("IEnumerable", StringComparison.Ordinal)));
            if (found == null) return null;
            try
            {
                var parameters = ProgramReader.ParameterNames(found).Select((name, index) => (name, arguments[index])).ToDictionary(pair => pair.Item1, pair => pair.Item2, StringComparer.Ordinal);
                return ProgramReader.ReadReturnedValue(owner, found, _read)?.Map(part => part switch
                {
                    ParameterValue { Name: var name } when parameters.TryGetValue(name, out var argument) => argument,
                    NamedValue { Name: var name } when parameters.TryGetValue(name, out var argument) => argument,
                    _ => null,
                });
            }
            catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException) { return null; }
        }

        /// <summary>The owner's living opponents (Where(CombatState.GetOpponentsOf(base.Owner), c => c.IsAlive)), kept in a local or not.</summary>
        private static bool LivingOpponents(ProgramValue value) =>
            (value is StoredValue stored ? stored.Value : value) is QueryValue { Type: "Enumerable", Name: "Where", Arguments: [QueryValue { Name: "GetOpponentsOf", Arguments: [var whose] }, LambdaValue alive] }
            && IsOwner(whose) && alive.Returned(LambdaValue.Item) is QueryValue { Name: "IsAlive", Of: NamedValue { Name: LambdaValue.ItemName } };

        /// <summary>The power whose amount a lambda gives for its creature (a => a.GetPowerAmount&lt;T&gt;()), or null for any other lambda.</summary>
        private static string? PowerAmountOf(LambdaValue lambda) =>
            lambda.Returned(LambdaValue.Item) is QueryValue { Name: "GetPowerAmount", GenericArguments: [var power], Of: NamedValue { Name: LambdaValue.ItemName } } ? power : null;

        /// <summary>The kind of orb a lambda tests its orb for (o => o is FrostOrb), or null for any other lambda.</summary>
        private static OrbKind? OrbKindTested(LambdaValue lambda)
        {
            if (lambda.Body.Terms is not [[{ Holds: true, Test: var test }]]) return null;
            if (test is CompareValue { Operator: Comparison.NotEqual, Left: var isOrb, Right: NullValue }) test = isOrb;
            if (test is not QueryValue { Name: "is", Of: ParameterValue or NamedValue, Type: var orbClass } isQuery || isQuery.Of is ParameterValue { Name: var name } && name != lambda.Parameter) return null;
            return EnumNames.TryParse<OrbKind>(orbClass.EndsWith("Orb", StringComparison.Ordinal) ? orbClass[..^3] : orbClass, out var kind) && kind is not (OrbKind.Unknown or OrbKind.Random) ? kind : null;
        }

        /// <summary>The card whose owner a value is (card.Owner, card.Owner.Creature); null otherwise.</summary>
        private static ProgramValue? CardOwnerOf(ProgramValue value) => value switch
        {
            QueryValue { Type: "CardModel", Name: "Owner", Of: { } card } => card,
            QueryValue { Type: "Player", Name: "Creature", Of: QueryValue { Type: "CardModel", Name: "Owner", Of: { } card } } => card,
            // A card play's player (cardPlay.Player, its Creature: Stretch's): its card's owner, the player who played it.
            QueryValue { Type: "CardPlay", Name: "Player", Of: { } play } when IsHookPlay(play) => PlayedCard(play),
            QueryValue { Type: "Player", Name: "Creature", Of: QueryValue { Type: "CardPlay", Name: "Player", Of: { } play } } when IsHookPlay(play) => PlayedCard(play),
            _ => null,
        };

        /// <summary>The card of the card play the hook is given (cardPlay.Card).</summary>
        private static QueryValue PlayedCard(ProgramValue play) => new("CardPlay", "Card", Unstored(play), Array.Empty<ProgramValue>(), "CardModel") { IsProperty = true };

        /// <summary>
        /// The ways of a command's creatures when they're a local of several ways naming different creatures (each way's test, the argument's place,
        /// the creatures it names), or null: one creature, or ways the reader can't name.
        /// </summary>
        private List<(ProgramCondition When, int At, ProgramValue Creatures)>? CreatureWays(CommandStep command)
        {
            var types = command.Command.ParameterTypes;
            var at = IndexOf(types, "Creature", "IEnumerable`1");
            if (at < 0 || at >= command.Values.Count || Unstored(command.Values[at]) is not WaysValue ways || ways.Ways.Count < 2) return null;
            try
            {
                if (ways.Ways.Select(way => Targets(way.Value)).Distinct().Count() < 2) return null;
            }
            catch (Gap)
            {
                return null;
            }
            return ways.Ways.Select(way => (way.When, at, way.Value)).ToList();
        }

        /// <summary>An enchantment's own card (base.Card).</summary>
        private static bool IsModelCard(ProgramValue value) => Unstored(value) is QueryValue { Name: "Card", Of: NamedValue { Name: "this" }, Type: "EnchantmentModel" or "AfflictionModel" };

        /// <summary>
        /// A step of an enchantment's card-event hook runs only for its own card (decision #725): its condition holds that the event's card is base.Card (Slither's
        /// early return on card != base.Card), so base.Card there is the event's card.
        /// </summary>
        private bool HoldsForItsOwnCard(ProgramCondition? condition) =>
            condition is { IsNever: false } && condition.Terms.All(term => term.Any(literal => Unstored(literal.Test) is CompareValue { Operator: Comparison.Equal or Comparison.NotEqual } compare
                && (compare.Operator == Comparison.Equal) == literal.Holds
                && (IsEventCard(Unstored(compare.Left)) && IsModelCard(compare.Right) || IsEventCard(Unstored(compare.Right)) && IsModelCard(compare.Left))));

        /// <summary>
        /// A step of a card's own draw hook runs only for its own draw (decision #753): its condition holds that the event's card is this card (Kingly Kick's
        /// early return on card != this).
        /// </summary>
        private bool HoldsForThisCard(ProgramCondition? condition) =>
            condition is { IsNever: false } && condition.Terms.All(term => term.Any(literal => Unstored(literal.Test) is CompareValue { Operator: Comparison.Equal or Comparison.NotEqual } compare
                && (compare.Operator == Comparison.Equal) == literal.Holds
                && (IsEventCard(Unstored(compare.Left)) && Unstored(compare.Right) is NamedValue { Name: "this" } || IsEventCard(Unstored(compare.Right)) && Unstored(compare.Left) is NamedValue { Name: "this" })));

        /// <summary>A card cost's own method as the change it makes in a simulated turn (decision #753): its Add methods Add, its Set methods Set; else null.</summary>
        private static CostChange? OwnCostChange(string method) => method switch
        {
            "AddThisCombat" or "AddThisTurn" or "AddThisTurnOrUntilPlayed" or "AddUntilPlayed" => CostChange.Add,
            "SetThisCombat" or "SetThisTurn" or "SetThisTurnOrUntilPlayed" or "SetUntilPlayed" => CostChange.Set,
            _ => null,
        };

        /// <summary>Whom an enchantment's own card is aimed at (base.Card.TargetType).</summary>
        private static bool IsModelCardTargets(ProgramValue value) => Unstored(value) is QueryValue { Name: "TargetType", Of: { } card } && IsModelCard(card);

        /// <summary>
        /// Whom a card is aimed at, as SimPlay.Target's number: the enchantment's own card's (base.Card.TargetType: HookFact.ModelCardTargets) or the
        /// card played's (card.TargetType in a play-shape hook, cardPlay.Card.TargetType: HookFact.PlayCardTargets); null for any other value.
        /// </summary>
        private HookValue? TargetsFact(ProgramValue value)
        {
            if (_kind == ModelKind.Enchantment && IsModelCardTargets(value)) return new HookFactValue(HookFact.ModelCardTargets);
            return Unstored(value) is QueryValue { Name: "TargetType", Of: { } card } && IsPlayCard(card) ? new HookFactValue(HookFact.PlayCardTargets) : null;
        }

        /// <summary>SimPlay.Target for one of the game's TargetType values: one the simulator doesn't tell apart is a gap.</summary>
        private SimPlay.Target SimTargetOf(long targetType) => EnumName(_game, "TargetType", targetType) switch
        {
            "AnyEnemy" => SimPlay.Target.Single,
            "AllEnemies" => SimPlay.Target.All,
            "RandomEnemy" => SimPlay.Target.Random,
            var other => throw new Gap(ReaderCapability.CardFacts, $"gap: a target type {other}"),
        };

        /// <summary>The card play's target (cardPlay.Target), as an enchantment's OnPlay is given it.</summary>
        private bool IsPlayTarget(ProgramValue value) =>
            _kind == ModelKind.Enchantment && Unstored(value) is QueryValue { Name: "Target", Of: NamedValue { Name: "cardPlay" } or ParameterValue { Name: "cardPlay" } };

        /// <summary>
        /// The card played: cardPlay.Card, also through a local the code keeps it in (decision #754: Chains of Binding's CardModel card = cardPlay.Card in its
        /// BeforeCardPlayed), or a play-shape hook's card (ModifyCardPlayCount's card: the card whose play it decides).
        /// </summary>
        private bool IsPlayCard(ProgramValue value) =>
            Unstored(value) is QueryValue { Type: "CardPlay", Name: "Card", Of: NamedValue { Name: "cardPlay" } or ParameterValue { Name: "cardPlay" } }
            || value is NamedValue { Name: "card" } or ParameterValue { Name: "card" } && (PlayShapeHooks.Contains(_hook) || _hook is nameof(HookName.ShouldPlay) or nameof(HookName.ModifyXValue));

        /// <summary>The hooks that decide a card play's shape before its plays, their card the one played (decision #192).</summary>
        private static readonly HashSet<string> PlayShapeHooks = new(StringComparer.Ordinal) { "ModifyCardPlayCount", "AfterModifyingCardPlayCount", "ModifyCardPlayResultLocation", "AfterModifyingCardPlayResultLocation" };

        /// <summary>
        /// The card played, as its play begins (cardPlay.Card in BeforeCardPlayed): CardModel.OnPlayWrapper has put it into the play pile
        /// (CardPileCmd.AddDuringManualCardPlay, or CardPileCmd.Add(card, PileType.Play) for an auto-play) before Hook.BeforeCardPlayed, for each of its plays.
        /// </summary>
        private bool IsPlayedAtItsStart(ProgramValue value) => _hook == nameof(HookName.BeforeCardPlayed) && IsPlayCard(value);

        private bool IsEventCard(ProgramValue value) => value is NamedValue { Name: "card" } or ParameterValue { Name: "card" } && _hook != "AfterCardPlayed" && !PlayShapeHooks.Contains(_hook)
            && _hook is not (nameof(HookName.ShouldPlay) or nameof(HookName.ModifyXValue));

        /// <summary>
        /// The card a damage or block comes from, as the hook names it: its cardSource, or (decision #477) a damage hook's own card parameter by another name
        /// (ImpaledPower.AfterDamageReceived's source).
        /// </summary>
        private bool IsSourceCard(ProgramValue value) => value is ParameterValue { Name: "cardSource" } or NamedValue { Name: "cardSource" }
            || ((value as ParameterValue)?.Name ?? (value as NamedValue)?.Name) is { } named && DamageHooks.Contains(_hook) && HookCardParameter() == named;

        /// <summary>The name the hook's own code gives its card parameter (a CardModel), or null where it has none.</summary>
        private string? HookCardParameter() =>
            _type.GetMethods(Declared).FirstOrDefault(method => method.Name == _hook)?.GetParameters().FirstOrDefault(parameter => parameter.ParameterType.Name == "CardModel")?.Name;

        /// <summary>
        /// An arrow's owner (arrow.owner: its player), or that player's creature (arrow.owner.Creature); in AfterArrowDislodged, the applier of the copy of
        /// Impaled it was in (power.Applier: Epic Retrieval's), the creature of the player whose arrows that copy holds (ArrowCmd.ShootArrowAtTarget adds an
        /// arrow only to its owner's copy).
        /// </summary>
        private bool IsArrowOwner(ProgramValue value) =>
            value is QueryValue { Name: "owner", Of: { } first } && IsImpaledsFirstArrow(first) ||
            value is QueryValue { Name: "owner", Of: ParameterValue { Name: "arrow" } or NamedValue { Name: "arrow" } }
            || value is QueryValue { Type: "Player", Name: "Creature", Of: { } player } && IsArrowOwner(player)
            || _hook == "AfterArrowDislodged" && value is QueryValue { Name: "Applier", Of: ParameterValue { Name: "power" } or NamedValue { Name: "power" } };

        /// <summary>
        /// The card that knocked an arrow loose (AfterArrowDislodged's source: the hit's card, a shot's, Recall's own, or a killing blow's), which the engine
        /// raises the hook in, as the play in progress (decision #529).
        /// </summary>
        private bool IsDislodgeSource(ProgramValue value) => _hook == "AfterArrowDislodged" && value is ParameterValue { Name: "source" } or NamedValue { Name: "source" };

        /// <summary>The player a card event happened to, as its hook names it: a made card's creator, the player who shuffled or spent stars.</summary>
        private static bool IsCreator(ProgramValue value) =>
            value is NamedValue { Name: "creator" or "shuffler" or "spender" } or ParameterValue { Name: "creator" or "shuffler" or "spender" }
            || value is QueryValue { Type: "Player", Name: "Creature", Of: { } player } && IsCreator(player);

        /// <summary>AfterDeath's creature that died (its first Creature parameter, by the name the game's hook gives it: decision #863).</summary>
        private bool IsDead(ProgramValue value) => _hook == "AfterDeath" && (value is ParameterValue { Name: var name } ? name : value is NamedValue { Name: var named } ? named : null) is { } creature
            && _type.GetMethods(Declared).FirstOrDefault(method => method.Name == "AfterDeath") is { } hook
            && Array.FindIndex(hook.GetParameters(), parameter => parameter.ParameterType.Name == "Creature") is var dead and >= 0 && ProgramReader.ParameterNames(hook)[dead] == creature;

        /// <summary>The creature that applied this power (base.Applier).</summary>
        private static bool IsApplier(ProgramValue value) => (value is StoredValue stored ? stored.Value : value) is QueryValue { Name: "Applier", Of: NamedValue { Name: "this" }, Type: "PowerModel" };

        /// <summary>The player who applied this power (base.Applier.Player).</summary>
        private static bool IsApplierPlayer(ProgramValue value) => (value is StoredValue stored ? stored.Value : value) is QueryValue { Name: "Player", Of: { } applier } && IsApplier(applier);

        /// <summary>The player of the creature this power is aimed at (base.Target.Player), a power's own property set as it's made.</summary>
        private static bool IsTargetPlayer(ProgramValue value) =>
            (value is StoredValue stored ? stored.Value : value) is QueryValue { Name: "Player", Of: { } aimed }
            && (aimed is StoredValue storedAim ? storedAim.Value : aimed) is QueryValue { Name: "Target", Of: NamedValue { Name: "this" }, Type: "PowerModel" };

        /// <summary>The state a power keeps of its Target's player (base.Target.Player), by the player's id: the adapter reads it for each copy.</summary>
        internal const string TargetPlayerField = "Target.Player";

        private static bool IsDealer(ProgramValue value) => value is ParameterValue { Name: "dealer" } or NamedValue { Name: "dealer" };

        private static bool IsProps(ProgramValue value) => value is ParameterValue { Name: "props" } or NamedValue { Name: "props" }
            // An attack's props (BeforeAttack's and AfterAttack's command.DamageProps).
            || value is QueryValue { Name: "DamageProps", Of: ParameterValue { Name: "command" } or NamedValue { Name: "command" } };

        /// <summary>participants.Contains(base.Owner): the owner takes part in the side's turn ending or starting.</summary>
        private static bool IsTakingPart(ProgramValue value) =>
            value is QueryValue { Name: "Contains", Arguments: [NamedValue { Name: "participants" } or ParameterValue { Name: "participants" }, var who] } && IsOwner(who);

        /// <summary>CurrentSide == Side of the owner's (or the card owner's) creature: the side whose turn it is is a player's.</summary>
        private static bool IsSideOfPlayers(ProgramValue left, ProgramValue right)
        {
            static bool IsSide(ProgramValue value) => value is QueryValue { Name: "Side", Of: { } receiver } && (IsOwner(receiver) || CardOwnerOf(receiver) != null);
            static bool IsCurrent(ProgramValue value) => value is QueryValue { Name: "CurrentSide" };
            return IsSide(left) && IsCurrent(right) || IsCurrent(left) && IsSide(right);
        }

        /// <summary>The model itself against the hook's preventer parameter (this != preventer), either way round.</summary>
        private static bool IsThisAgainstPreventer(ProgramValue left, ProgramValue right)
        {
            static bool IsThis(ProgramValue value) => Unstored(value) is NamedValue { Name: "this" };
            static bool IsPreventer(ProgramValue value) => Unstored(value) is NamedValue { Name: "preventer" } or ParameterValue { Name: "preventer" };
            return IsThis(left) && IsPreventer(right) || IsPreventer(left) && IsThis(right);
        }

        /// <summary>CurrentSide against the Side of the hook's player's creature (player.Creature.Side, the hook's own parameter): a player's side.</summary>
        private static bool IsHookPlayersSideAgainstCurrent(ProgramValue left, ProgramValue right)
        {
            static bool IsSide(ProgramValue value) => value is QueryValue { Name: "Side", Of: QueryValue { Name: "Creature", Of: ParameterValue { Name: "player" } or NamedValue { Name: "player" } } };
            static bool IsCurrent(ProgramValue value) => value is QueryValue { Name: "CurrentSide" };
            return IsSide(left) && IsCurrent(right) || IsCurrent(left) && IsSide(right);
        }

        private static HookOperation? OperatorOf(string name) => name switch
        {
            "op_Equality" => HookOperation.Equal,
            "op_Inequality" => HookOperation.NotEqual,
            "op_LessThan" => HookOperation.Less,
            "op_LessThanOrEqual" => HookOperation.LessOrEqual,
            "op_GreaterThan" => HookOperation.Greater,
            "op_GreaterThanOrEqual" => HookOperation.GreaterOrEqual,
            "op_Addition" => HookOperation.Add,
            "op_Subtraction" => HookOperation.Subtract,
            "op_Multiply" => HookOperation.Multiply,
            "op_Division" => HookOperation.Divide,
            _ => null,
        };

        private static HookOperation OperationOf(Comparison comparison) => comparison switch
        {
            Comparison.Equal => HookOperation.Equal,
            Comparison.NotEqual => HookOperation.NotEqual,
            Comparison.Less => HookOperation.Less,
            Comparison.LessOrEqual => HookOperation.LessOrEqual,
            Comparison.Greater => HookOperation.Greater,
            _ => HookOperation.GreaterOrEqual,
        };
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Assembly, string), IReadOnlyList<(string Name, long Value)>?> Enums = new();

    /// <summary>
    /// An enum of the game's on this branch's types, by name: its members' names and numbers, read from its fields' constants (the assembly may be
    /// read apart from the runtime; main's numbers can differ), read once; null where it has none by that name.
    /// </summary>
    private static IReadOnlyList<(string Name, long Value)>? EnumMembers(Assembly assembly, string enumType) =>
        Enums.GetOrAdd((assembly, enumType), key => GameClasses.Named(key.Item1, key.Item2).FirstOrDefault(candidate => candidate.IsEnum && candidate.Namespace?.StartsWith("MegaCrit", StringComparison.Ordinal) == true)
            ?.GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.IsLiteral)
            .Select(field => (field.Name, Convert.ToInt64(field.GetRawConstantValue(), System.Globalization.CultureInfo.InvariantCulture))).ToList());

    /// <summary>An enum member's name by its number (EnumMembers'); null where the enum or the number isn't there.</summary>
    private static string? EnumName(Assembly assembly, string enumType, long value) =>
        EnumMembers(assembly, enumType)?.FirstOrDefault(member => member.Value == value).Name;
}
