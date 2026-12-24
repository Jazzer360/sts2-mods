using System.Reflection;
using System.Reflection.Emit;
using SpireQoL.Procs;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// "Read whole" means nothing is dropped (decision #195): in every hook a read model answers, on both branches, every instruction of its code that
/// changes something (a store to a field, a property set, a collection changed, a command, a call that changes one of the game's objects), in the
/// hook's body and in the class's own methods and the game's helpers it calls, maps to a step of its program; and every command and store of the
/// program reaches the simulator's program (ModelSpec), but a store nothing reads. The instructions are found here from the code alone, apart from
/// the reader's own checks (HookReader's OwnData), so a kind of write the reader passes over silently fails here.
/// </summary>
public class HookWriteTests
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public static TheoryData<string> Branches => new() { "beta", "main" };

    /// <summary>
    /// What only shows something (the game's flash, its async machinery, its log): no write. CardModel.InvokeKeywordsChanged tells a card's own looks its keywords
    /// changed (only NHandCardHolder listens, to flash it: Phantom Blades' AfterApplied and AfterRemoved on beta, decision #492).
    /// </summary>
    private static readonly HashSet<string> ShowsOnly = new(StringComparer.Ordinal)
    {
        "Flash", "InvokeDisplayAmountChanged", "InvokeKeywordsChanged", "AssertMutable", "SetResult", "Start", "AwaitUnsafeOnCompleted", "AwaitOnCompleted", "SetStateMachine", "SetException",
    };

    /// <summary>
    /// The game's helpers that change nothing of the fight: TaskHelper.RunSafely awaits a task the code made (the class's own method that made
    /// it is followed: its writes count), GodotTreeExtensions adds a node to the scene (what's shown), Log writes the game's log and SentryService
    /// reports an error (Choices Paradox's softlock report where its roll offers no card, decision #697).
    /// </summary>
    private static readonly HashSet<string> Helpers = new(StringComparer.Ordinal) { "TaskHelper", "GodotTreeExtensions", "Log", "SentryService" };

    /// <summary>The commands' classes that only show or sound something (ProgramReader's: they change nothing).</summary>
    private static readonly HashSet<string> ShowCommands = new(StringComparer.Ordinal) { "Cmd", "SfxCmd", "VfxCmd", "TalkCmd", "ThinkCmd", "MelodyCmd" };

    /// <summary>A collection's methods that only ask.</summary>
    private static readonly HashSet<string> Queries = new(StringComparer.Ordinal)
    {
        "Contains", "ContainsKey", "ContainsValue", "TryGetValue", "get_Count", "get_Item", "get_Keys", "get_Values", "GetEnumerator", "IndexOf", "Peek", "ToArray",
        "MoveNext", "get_Current", "Dispose", "Deconstruct", "FindIndex",
    };

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryWriteInAReadHookIsAStep(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here
        var code = BranchCode.Of(path);
        var types = code.Assembly.GetTypes();
        var read = code.Specs().Where(spec => spec.Unread == null).ToDictionary(spec => spec.Name, StringComparer.Ordinal);
        var dropped = new List<string>();
        var checkedHooks = 0;
        foreach (var type in HookReader.Powers(types).Concat(HookReader.Relics(types)).Where(type => read.ContainsKey(type.Name)))
        {
            var spec = read[type.Name];
            foreach (var hook in HookReader.Hooks(type))
            {
                if (!Enum.TryParse<HookName>(hook.Name, out var name) || code.HookReading(type).Hooks.FirstOrDefault(reading => reading.Hook == hook.Name) is not { Translated: true })
                    continue;
                checkedHooks++;
                var program = ProgramReader.Read(type, code.Read, hook.Name);
                var steps = program.All().ToList();
                // Its own data's Remove(cardPlay.Card, out amount) tested or taken for its value: a fact of the program (HookFact.TakeBound).
                var takes = spec.Values().Any(value => value is HookFactValue { Fact: HookFact.TakeBound or HookFact.BoundTaken }) || spec.Steps().Any(step => step is UnbindStep);
                // A set of numbers' Add tested (decision #763: Lullaby's paidCompletions.Add, Conductor's Baton's _triggeredCompletions'): a value of the program (HookKeptAdd).
                var keeps = spec.Values().Any(value => value is HookKeptAdd);
                // A field of the struct a hook returns, set on the copy it's given (ModifyCardPlayResultLocation's location.pileType): its returned value's
                // (ProgramReader.ReadReturnedWays: the parameter with its fields set), read with its returns.
                bool OfItsReturn(Write write) => write.Kind == "store" && hook.ReturnType.IsValueType && hook.ReturnType.GetField(write.Name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) != null
                    && spec.Of(name) is { Returns: not null };
                // A keyword pass's Add to the keywords it's given (decision #481: Hex's `return keywords.Add(CardKeyword.Ethereal)`): the keyword its returns read.
                bool OfItsKeywords(Write write) => write is { Kind: "data", Name: "Add" } && name == HookName.TryModifyKeywordsInCombat && spec.Of(name) is { Returns: not null };
                // A removal from a list the code keeps in a local, folded into what's left of it where it's read (decision #422: Suck's RemoveAll): a value
                // of a step's, not a step.
                var removals = steps.Any(step => step.Condition?.Literals.Any(literal => ProgramReader.HoldsARemoval(literal.Test)) == true
                    || step is CommandStep command && command.Values.Any(ProgramReader.HoldsARemoval));
                // A list a helper of a card's class makes and fills (Soul.Create's, decision #903), given to a command: the call is the command's value, its step makes the cards.
                var helpers = steps.OfType<CommandStep>().SelectMany(step => step.Values).SelectMany(value => value.Parts()).OfType<QueryValue>()
                    .Where(query => query is { Name: "Create", Of: null } && spec.Steps().Any(step => step is MakeIntoDrawStep make && make.Card == query.Type)).Select(query => query.Name);
                foreach (var write in Writes(type, ProgramReader.BodyOf(hook), code.Read, asked: BoardQuestions(spec).Concat(helpers).ToHashSet(StringComparer.Ordinal)))
                    if (!Maps(write, steps) && !(takes && write is { Kind: "data", Name: "Remove" }) && !(keeps && write is { Kind: "data", Name: "Add" }) && !(removals && write is { Kind: "data", Name: "RemoveAll" }) && !OfItsReturn(write) && !OfItsKeywords(write))
                        dropped.Add($"{type.Name}.{hook.Name}: {write} has no step");
                // A Modify hook is its returns: nothing it runs is a step, so it may change nothing.
                if (spec.Of(name) is { Returns: not null }) continue;
                var translated = spec.Of(name)?.Steps ?? Array.Empty<HookStep>();
                var flat = new ModelSpec(spec.Name, spec.Kind, new[] { new HookProgram(name, translated) }).Steps().ToList();
                // A keyword applied to a copy the same hook then makes (Music Box's ApplyKeyword on cardPlay.Card.CreateClone()) is the made card's, one step with it.
                var made = steps.OfType<CommandStep>().Where(step => step.Command.FullName == "CardPileCmd.AddGeneratedCardToCombat" && step.Values.Count > 0).Select(step => step.Values[0].ToString()).ToHashSet(StringComparer.Ordinal);
                var folded = steps.OfType<CommandStep>().Count(step => step.Command.FullName == "CardCmd.ApplyKeyword" && step.Values.Count > 0 && made.Contains(step.Values[0].ToString())
                    && !(step.Values.Count == 2 && GivesRetainOnly(step.Values[1], code)));
                // A hook the code tells the list a kill went over is that kill's step's (KillEachStep.Tells: Doom's Hook.AfterDiedToDoom), and a command that
                // changes nothing a simulation follows (MonsterModel.OnDieToDoom's looks) has no step.
                var told = flat.OfType<KillEachStep>().Count(step => step.Tells != null);
                // A power applied to a creature the death makes and adds is that creature's set-up, its SpawnStep's (decision #458: Surprise's Heist on its
                // Fat Gremlin, read by the adapter as the creature's starting power).
                var added = steps.OfType<CommandStep>().Where(step => step.Command.FullName == "CreatureCmd.Add" && step.Values.Count > 0 && step.Values[0] is StoredValue)
                    .Select(step => ProgramReader.LocalKey((StoredValue)step.Values[0])).ToHashSet(StringComparer.Ordinal);
                var setUp = hook.Name == nameof(HookName.AfterDeath)
                    ? steps.OfType<CommandStep>().Count(step => step.Command.FullName == "PowerCmd.Apply" && SimAdapter.MadeTarget(step) is { } madeTarget && added.Contains(madeTarget)) : 0;
                // Retain given to its owner's cards (decision #492: main's Phantom Blades' loop over its Shivs): only the hand's flush as the turn ends reads it,
                // which the simulation follows from the class (decision #709: ModelSpec.GivesRetain, its owner's cards joining their hand may keep it): no step.
                // (Choices Paradox's Retain on each card of its roll before your pick among them, decision #697, too: counted here, not as a keyword folded into a make.)
                var retained = steps.OfType<CommandStep>().Count(step => step.Command.FullName == "CardCmd.ApplyKeyword" && step.Values.Count == 2 && GivesRetainOnly(step.Values[1], code));
                // Each card of a roll made free this turn before it's made (decision #690: Crossbow's loop of SetToFreeThisTurn; decision #697: Vexing Puzzlebox's
                // roll's first, the card its make makes) is that make's, its FreeThisTurn.
                var freed = flat.OfType<MakeRandomInHandStep>().Any(step => step.FreeThisTurn)
                    ? steps.OfType<CardActionStep>().Count(step => step.Action.Name == "SetToFreeThisTurn" && (StepValues.IsEach(step.Card is StoredValue stored ? stored.Value : step.Card)
                        || steps.OfType<CommandStep>().Any(add => add.Command.FullName == "CardPileCmd.AddGeneratedCardToCombat" && add.Values.Count > 0 && add.Values[0].ToString() == step.Card?.ToString()))) : 0;
                // An array filled with rolled cards each given Ethereal, then made into the hand (decision #691: Call of the Void's): each card is made by its
                // keyword step, the array's add none of its own.
                var filled = flat.OfType<MakeRandomInHandStep>().Any(step => step.Ethereal)
                    ? steps.OfType<CommandStep>().Count(step => step.Command.FullName == "CardPileCmd.AddGeneratedCardsToCombat" && step.Values.Count > 0 && step.Values[0] is StoredValue { Value: ArrayValue }) : 0;
                var commands = steps.OfType<CommandStep>().Count(step => step.Condition is not { IsNever: true } && !SimAdapter.CommandsOutsideTheFight.ContainsKey(step.Command.FullName))
                    + steps.OfType<CardActionStep>().Count(step => step.Condition is not { IsNever: true }) - folded - told - setUp - retained - freed - filled;
                // A power kept in a list of its own (decision #494: KeepPowerStep), or a number in a set of its own (decision #763: KeepNumberStep), is its
                // collection's change, as a binding is its data's: no command. Its owner's HP bar set (decision #718: HpShownStep, Hardened Shell's base.Owner.HpDisplay) is a store to its owner, as a monster's state is.
                // Its owner's cards' replays set (decision #903: AddCardReplaysStep) are a store on each card.
                var commandSteps = flat.Count(step => step is not (StoreFieldStep or MonsterStateStep or HpShownStep or AddCardReplaysStep or BindStep or BindAddStep or UnbindStep or KeepPowerStep or KeepNumberStep or RepeatStep or ForEachStep or LetStep or FlashStep));
                if (commands != commandSteps) dropped.Add($"{type.Name}.{hook.Name}: {commands} commands, {commandSteps} translated");
                foreach (var store in steps.OfType<StoreStep>())
                    if (!flat.OfType<StoreFieldStep>().Any(step => step.Field == store.Field) && spec.Fields().Contains(store.Field))
                        dropped.Add($"{type.Name}.{hook.Name}: the store to {store.Field}, which a program reads, isn't translated");
            }
        }
        Assert.True(checkedHooks > 0, "no read hook checked");
        Assert.True(dropped.Count == 0, $"{branch}: what read hooks change that their programs drop:\n" + string.Join("\n", dropped));
    }

    /// <summary>An ApplyKeyword's keywords are Retain alone (CardKeyword.Retain, in a params array or not), by the branch's own enum.</summary>
    private static bool GivesRetainOnly(ProgramValue keywords, BranchCode code)
    {
        // The branch's assembly is read as metadata (no runtime enum): the field's constant.
        var retain = Convert.ToInt32(code.Assembly.GetTypes().First(type => type.IsEnum && type.Name == "CardKeyword").GetField("Retain")!.GetRawConstantValue(), System.Globalization.CultureInfo.InvariantCulture);
        return keywords switch
        {
            ConstantValue single => (int)single.Value == retain,
            ArrayValue { Items: [ConstantValue only] } => (int)only.Value == retain,
            _ => false,
        };
    }

    /// <summary>
    /// What a hand-written model's hook changes that its program has no step for, and why it's no silent drop: each is what keeps that class
    /// hand-written (docs/TRACKER.md section 22), so a reading of it has to give it a step first. Keyed "Class.Hook: write".
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> HandWrittenDrops = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["PossessSpeedPower.AfterPowerAmountChanged: data set_Item"] = "its own data's dictionary of the Dexterity it took by creature (decision #326): the reader reads no dictionary of its own data keyed by creature (its Add, a change to its own property's collection, is a gap since decision #494)",
        ["PossessStrengthPower.AfterPowerAmountChanged: data set_Item"] = "its own data's dictionary of the Strength it took by creature (decision #326): the reader reads no dictionary of its own data keyed by creature (its Add, a change to its own property's collection, is a gap since decision #494)",
    };

    /// <summary>
    /// What a monster's code changes that its program has no step for, and why that's no silent drop (it changes nothing the fight reads, or what it
    /// sets up is a named gap). Keyed "Class.Method: write".
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> MonsterDrops = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["CalcifiedCultist.DarkStrikeMove: store AttackSfxStrength"] = "the attack's BeforeDamage callback (PlayAttackSfx) raising the strength of its own sound, a field only its sound reads",
        ["DampCultist.DarkStrikeMove: store AttackSfxStrength"] = "the attack's BeforeDamage callback (PlayAttackSfx) raising the strength of its own sound, a field only its sound reads",
        ["KnowledgeDemon.CurseOfKnowledgeMove: store BaseValue"] = "the Disintegration it makes for your pick, its damage set in the lambda that makes the choice's cards: the pick's effect is a named gap (IChoosable.OnChosen)",
    };

    /// <summary>
    /// No silent drops (round 61's c ? x : y): every write of every monster's moves and hooks, and of every hand-written power's and relic's hooks, on both
    /// branches, is a step of its program (the enemy turn's reading then translates it or names its gap: MonsterProgramTests, EnemyMoveTests), or for a
    /// hand-written model a reviewed reason (HandWrittenDrops) that's why it's hand-written. A call the program has as a step is that step (its body the
    /// game's, not followed).
    /// </summary>
    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryWriteInAMonstersCodeAndAHandWrittenModelsHooksIsAStep(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var (drops, checkedMethods) = ScanMonstersAndHandWritten(BranchCode.Of(path));
        var unreviewed = drops.Where(drop => !MonsterDrops.ContainsKey(drop) && !HandWrittenDrops.ContainsKey(drop)).ToList();
        Assert.True(checkedMethods > 400, $"only {checkedMethods} moves and hooks checked ({branch})");
        Assert.True(unreviewed.Count == 0, $"{branch}: what monsters' code and hand-written models' hooks change that their programs drop:\n" + string.Join("\n", unreviewed));
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void AModelWithATestDecidedOnTheBoardChangesNoStateOfItsOwnInAFight(string branch)
    {
        // A test of the run and its own state is decided where the board is read (decision #594): one its own hooks could change mid-fight would go stale
        // in a simulation. So a model with one stores nothing of its own in any hook the simulator runs, and no such hook calls its questions' setters.
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var types = code.Assembly.GetTypes();
        var decided = code.Specs().Where(spec => spec.Unread == null && BoardQuestions(spec).Count > 0).ToList();
        Assert.Contains(decided, spec => spec.Name == "FurCoat");
        var changing = new List<string>();
        foreach (var spec in decided)
        {
            if (spec.Steps().OfType<StoreFieldStep>().Any()) changing.Add($"{spec.Name}: stores its own field");
            var type = HookReader.Relics(types).Single(relic => relic.Name == spec.Name);
            foreach (var hook in HookReader.Hooks(type))
                if (code.HookReading(type).Hooks.FirstOrDefault(reading => reading.Hook == hook.Name) is { Translated: true })
                    foreach (var write in Writes(type, ProgramReader.BodyOf(hook), code.Read, asked: BoardQuestions(spec)).Where(write => write.Kind == "store"))
                        changing.Add($"{spec.Name}.{hook.Name}: {write}");
        }
        Assert.True(changing.Count == 0, $"{branch}: models with a test decided on the board that change their own state in a fight:\n" + string.Join("\n", changing));
    }

    [Fact]
    public void EveryReviewedDropIsOneOnABranch()
    {
        if (!File.Exists(BranchCode.BetaPath) || !File.Exists(BranchCode.MainPath)) return;
        var found = ScanMonstersAndHandWritten(BranchCode.Of(BranchCode.BetaPath)).Drops.Concat(ScanMonstersAndHandWritten(BranchCode.Of(BranchCode.MainPath)).Drops).ToHashSet(StringComparer.Ordinal);
        var stale = MonsterDrops.Keys.Concat(HandWrittenDrops.Keys).Where(drop => !found.Contains(drop)).ToList();
        Assert.True(stale.Count == 0, "reviewed drops neither branch's code makes any more:\n" + string.Join("\n", stale));
    }

    [Fact]
    public void TheTestSubjectsRunCountWhereAdaptableCallsItIsReviewedNotDropped()
    {
        // Adaptable's AfterDeath reads the Test Subject's TriggerDeadState where it calls it (decision #275): its store on the run's records
        // (RunState.ExtraFields.TestSubjectKills++) is a reviewed store outside the fight (decision #429), so it's no write and no unknown step; its move
        // switch is a step.
        if (!File.Exists(BranchCode.BetaPath)) return;
        var code = BranchCode.Of(BranchCode.BetaPath);
        var adaptable = code.Assembly.GetTypes().Single(type => type.Name == nameof(MegaCrit.Sts2.Core.Models.Powers.AdaptablePower));
        var hook = HookReader.Hooks(adaptable).Single(method => method.Name == nameof(HookName.AfterDeath));
        var steps = ProgramReader.Read(adaptable, code.Read, hook.Name).All().ToList();
        Assert.Contains(steps, step => step is CommandStep { Command.FullName: "MonsterModel.SetMoveImmediate" });
        Assert.DoesNotContain(steps, step => step is SpireQoL.Procs.Programs.UnknownStep { Reason: var reason } && reason.StartsWith(ProgramReader.OtherStoreReason, StringComparison.Ordinal));
        Assert.DoesNotContain(Writes(adaptable, ProgramReader.BodyOf(hook), code.Read), write => write == new Write("store", "TestSubjectKills"));
        Assert.True(ProgramReader.OtherStoresOutsideTheFight.ContainsKey("TestSubject: ExtraRunFields.TestSubjectKills"));
    }

    [Fact]
    public void EveryReviewedStoreOnAnotherObjectIsOneOnABranch()
    {
        // ProgramReader.OtherStoresOutsideTheFight (decision #429): each reviewed store is one the game's code makes, on beta or main.
        if (!File.Exists(BranchCode.BetaPath) || !File.Exists(BranchCode.MainPath)) return;
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var code in new[] { BranchCode.Of(BranchCode.BetaPath), BranchCode.Of(BranchCode.MainPath) })
            foreach (var type in code.Assembly.GetTypes().Where(type => type.Namespace?.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) == true))
                foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
                {
                    List<CodeOp> ops;
                    try { ops = code.Read(method); }
                    catch { continue; }
                    foreach (var instruction in ops)
                    {
                        if (instruction.IsCall && instruction.Member is { } setter && ProgramReader.IsOtherStore(setter)) found.Add(ProgramReader.OtherStoreKey(Writer(method), setter));
                        if (instruction.IsCall && instruction.Member is { Kind: CodeMemberKind.Method } called) found.Add(ProgramReader.OtherCallKey(Writer(method), called));
                    }
                }
        var stale = ProgramReader.OtherStoresOutsideTheFight.Keys.Concat(ProgramReader.OtherCallsOutsideTheFight.Keys).Where(key => !found.Contains(key)).ToList();
        Assert.True(stale.Count == 0, "reviewed stores on another object neither branch's code makes any more:\n" + string.Join("\n", stale));
    }

    /// <summary>The writes with no step in every monster's moves and hooks and every hand-written model's hooks ("Class.Method: write"), and how many were scanned.</summary>
    private static (HashSet<string> Drops, int Checked) ScanMonstersAndHandWritten(BranchCode code) => code.Reading("round sixty-two's write scan", branchCode =>
    {
        var types = branchCode.Assembly.GetTypes();
        var drops = new HashSet<string>(StringComparer.Ordinal);
        var checkedMethods = 0;
        void Scan(Type type, MethodInfo method)
        {
            checkedMethods++;
            var steps = ProgramReader.Read(type, branchCode.Read, method.Name).All().ToList();
            foreach (var write in Writes(type, ProgramReader.BodyOf(method), branchCode.Read, StepCalls(steps)))
                if (!Maps(write, steps)) drops.Add($"{type.Name}.{method.Name}: {write}");
        }
        foreach (var monster in MonsterCode.Monsters(types))
            foreach (var method in MonsterCode.Moves(monster).Concat(MonsterCode.Hooks(monster))) Scan(monster, method);
        var handWritten = SimModels.HandWrittenNames.ToHashSet(StringComparer.Ordinal);
        foreach (var type in HookReader.Powers(types).Concat(HookReader.Relics(types)).Where(type => handWritten.Contains(type.Name)))
            foreach (var hook in HookReader.Hooks(type)) Scan(type, hook);
        return new Tuple<HashSet<string>, int>(drops, checkedMethods);
    }).ToValueTuple();

    /// <summary>The calls a program has as steps (its commands, a card's action), by their full names: each is that step, its body not followed.</summary>
    private static HashSet<string> StepCalls(List<ProgramStep> steps) =>
        steps.OfType<CommandStep>().Select(step => step.Command.FullName).Concat(steps.OfType<CardActionStep>().Select(step => step.Action.FullName)).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// A store on another of the game's objects is a step (decision #429): Sword Sage's AfterPowerAmountChanged sets each Sovereign Blade's replay
    /// count (BaseReplayCount), which its program has as a step naming it (decision #903), so the scan maps it; Vital Spark's sets each Tainted card's
    /// affliction amount (item.Affliction.Amount = base.Amount), reviewed as shown only (ProgramReader.OtherStoresOutsideTheFight: a Tainted play is
    /// Vital Spark's own AfterCardPlayed, by its own Amount), so it's no write; Panache's count of its own (DynamicVars["CardsLeft"].BaseValue--) is a
    /// store step of its state.
    /// </summary>
    [Fact]
    public void AStoreOnAnotherObjectIsAStep()
    {
        if (!File.Exists(BranchCode.BetaPath)) return;
        var code = BranchCode.Of(BranchCode.BetaPath);
        var swordSage = code.Assembly.GetTypes().Single(type => type.Name == PowerId.SwordSage.Name);
        var changed = HookReader.Hooks(swordSage).Single(method => method.Name == nameof(HookName.AfterPowerAmountChanged));
        var swordSageSteps = ProgramReader.Read(swordSage, code.Read, changed.Name).All().ToList();
        Assert.Contains(swordSageSteps, step => step is OtherStoreStep { Property: ProgramReader.ReplayCountStore });
        Assert.Contains(Writes(swordSage, ProgramReader.BodyOf(changed), code.Read), write => write == new Write("store", "BaseReplayCount") && Maps(write, swordSageSteps));
        var vitalSpark = code.Assembly.GetTypes().Single(type => type.Name == PowerId.VitalSpark.Name);
        var hook = HookReader.Hooks(vitalSpark).Single(method => method.Name == nameof(HookName.AfterPowerAmountChanged));
        Assert.DoesNotContain(Writes(vitalSpark, ProgramReader.BodyOf(hook), code.Read), write => write == new Write("store", "Amount"));
        Assert.DoesNotContain(ProgramReader.Read(vitalSpark, code.Read, hook.Name).All(), step => step is SpireQoL.Procs.Programs.UnknownStep);
        var panache = code.Assembly.GetTypes().Single(type => type.Name == PowerId.Panache.Name);
        var counted = HookReader.Hooks(panache).Single(method => method.Name == nameof(HookName.AfterCardPlayed));
        var panacheSteps = ProgramReader.Read(panache, code.Read, counted.Name).All().ToList();
        Assert.All(Writes(panache, ProgramReader.BodyOf(counted), code.Read).Where(write => write.Kind == "store"), write => Assert.True(Maps(write, panacheSteps), write.ToString()));
    }

    /// <summary>A write the code makes: what kind and what it names.</summary>
    private sealed record Write(string Kind, string Name)
    {
        public override string ToString() => $"{Kind} {Name}";
    }

    private static bool Maps(Write write, List<ProgramStep> steps) => write.Kind switch
    {
        // A store to a field or property of its own, a plain field of its data, or the BaseValue of one of its own values (DynamicVars["CardsLeft"]).
        "store" => steps.OfType<StoreStep>().Any(step => step.Field == write.Name || step.Field == ProgramReader.OwnDataPrefix + write.Name
            || write.Name == "BaseValue" && step.Field.StartsWith(ProgramReader.OwnVarPrefix, StringComparison.Ordinal)
            // ... or of a power's own values, its method read where a monster's code calls it ("Power.ThieveryPower.DynamicVars.Gold": decision #420).
            || write.Name == "BaseValue" && step.Field.StartsWith(ProgramReader.OwnPowerPrefix, StringComparison.Ordinal) && step.Field.Contains("." + ProgramReader.OwnVarPrefix, StringComparison.Ordinal)
            // A property set on each item of a list a ForEach goes over (decision #416: "Item.TwoTailedRat.CallForBackupCount").
            || step.Field.StartsWith(ProgramReader.ItemPrefix, StringComparison.Ordinal) && step.Field.EndsWith("." + write.Name, StringComparison.Ordinal)
            // A property set on an object the hook is given (an arrow or a card it's given: "Given.arrow.Status").
            || step.Field.StartsWith(ProgramReader.GivenPrefix, StringComparison.Ordinal) && step.Field.EndsWith("." + write.Name, StringComparison.Ordinal)
            // A property set on its owner's monster (((CorpseSlug)base.Owner.Monster).IsRavenous: "Monster.CorpseSlug.IsRavenous"), read beside a stun.
            || step.Field.StartsWith(ProgramReader.OwnersMonsterPrefix, StringComparison.Ordinal) && step.Field.EndsWith("." + write.Name, StringComparison.Ordinal)
            // A property set on a monster the hook makes before it joins (Infested's wriggler.StartStunned: "Made.Wriggler.StartStunned").
            || step.Field.StartsWith(ProgramReader.MadeMonsterPrefix, StringComparison.Ordinal) && step.Field.EndsWith("." + write.Name, StringComparison.Ordinal)
            // A property its owner's monster's method sets on its own creature (Steam Eruption's base.Creature.HpDisplay: "Creature.HpDisplay").
            || step.Field == ProgramReader.OwnCreaturePrefix + write.Name
            // A power's own method a monster's code calls, read as its steps (decision #420): a store to that power's state ("Power.ReattachPower.Data.isReviving").
            || step.Field.StartsWith(ProgramReader.OwnPowerPrefix, StringComparison.Ordinal) && step.Field.EndsWith("." + write.Name, StringComparison.Ordinal))
            // The amount a power's own SetAmount stores (decision #574: Rolling Boulder's): its SetAmount step.
            || write.Name == "_amount" && steps.OfType<CommandStep>().Any(step => step.Command.FullName == "PowerModel.SetAmount")
            // A property of a move the code makes and sets (Illusion's new MoveState(...) { MustPerformOnceBeforeTransitioning = true }): that move's set-up, read
            // into its SetMoveImmediate step (decision #712).
            || write.Name is "MustPerformOnceBeforeTransitioning" or "FollowUpStateId" && steps.OfType<CommandStep>().Any(step => step.Command.FullName == "MonsterModel.SetMoveImmediate"
                && step.Values.Count > 0 && step.Values[0] is StoredValue { Value: var made } && made.ToString().StartsWith("new MoveState(", StringComparison.Ordinal))
            // A store on another of the game's objects: an unknown step naming it (decision #429: Test Subject's run count read where Adaptable calls it).
            // A property set on another of the game's objects that the translation reads (Sword Sage's replays: decision #903).
            || steps.OfType<OtherStoreStep>().Any(step => step.Property.EndsWith("." + write.Name, StringComparison.Ordinal))
            || steps.OfType<SpireQoL.Procs.Programs.UnknownStep>().Any(step => step.Reason.StartsWith(ProgramReader.OtherStoreReason, StringComparison.Ordinal) && step.Reason.EndsWith("." + write.Name, StringComparison.Ordinal)),
        // A list's ForEach with a lambda the code makes is a loop over it, its body the lambda's steps (decision #416: Call for Backup's).
        "data" when write.Name == "ForEach" => steps.OfType<LoopStep>().Any(),
        "data" => steps.OfType<DataStep>().Any(step => step.Operation == write.Name) || steps.OfType<ParameterListStep>().Any(step => step.Operation == write.Name),
        // The attack's builder (AttackCommand.Execute, WithHitCount...): its DamageCmd.Attack step.
        _ when write.Name.StartsWith("AttackCommand.", StringComparison.Ordinal) => steps.OfType<CommandStep>().Any(step => step.Command.FullName == "DamageCmd.Attack"),
        _ => steps.OfType<CommandStep>().Any(step => step.Command.FullName == write.Name) || steps.OfType<ChoiceStep>().Any(step => step.Command.FullName == write.Name)
            || steps.OfType<CardActionStep>().Any(step => step.Action.FullName == write.Name),
    };

    /// <summary>
    /// Every write in a hook's body and in what it calls of its own class (its methods, its local functions and lambdas, a base class's code
    /// of the hook) and of the game's static model helpers, three calls deep.
    /// </summary>
    /// <param name="stepCalls">The calls the program has as steps (StepCalls): each is a write of its own, its body not followed (a monster's SetMoveImmediate
    /// is its step; the store to NextMove inside it is the game's).</param>
    /// <param name="asked">Its own questions it asks only as a test decided on the board (decision #594: HookField.BoardPrefix, Fur Coat's GetMarkedCoords): each
    /// evaluated on the game's object there, its body not followed (what it writes is what it makes to answer: a list of its marks).</param>
    private static IEnumerable<Write> Writes(Type type, MethodBase body, Func<MethodBase, List<CodeOp>> read, IReadOnlySet<string>? stepCalls = null, IReadOnlySet<string>? asked = null)
    {
        var own = new[] { type }.Concat(CardCode.NestedTypes(type)).ToList();
        var seen = new HashSet<MethodBase> { body };
        var queue = new Queue<(MethodBase Method, int Depth)>();
        queue.Enqueue((body, 0));
        while (queue.Count > 0)
        {
            var (method, depth) = queue.Dequeue();
            List<CodeOp> ops;
            try { ops = read(method); }
            catch { continue; }
            for (var index = 0; index < ops.Count; index++)
            {
                var instruction = ops[index];
                if (stepCalls != null && instruction.IsCall && instruction.Member is { Kind: CodeMemberKind.Method } stepCall && stepCalls.Contains(stepCall.FullName))
                {
                    yield return new Write("changes", stepCall.FullName);
                    continue;
                }
                // A store on another of the game's objects reviewed as changing nothing a fight reads (decision #429): the reader makes no step of it.
                if (instruction.IsCall && instruction.Member is { } setter && ProgramReader.IsOtherStore(setter)
                    && ProgramReader.OtherStoresOutsideTheFight.ContainsKey(ProgramReader.OtherStoreKey(Writer(method), setter))) continue;
                // A call of another object's method reviewed the same way (decision #458: Surprise's GremlinMercNormal.MarkGoldStolen).
                if (instruction.IsCall && instruction.Member is { Kind: CodeMemberKind.Method } otherCall
                    && ProgramReader.OtherCallsOutsideTheFight.ContainsKey(ProgramReader.OtherCallKey(Writer(method), otherCall))) continue;
                if (Of(type, own, instruction) is { } write) yield return write;
                // A field set to its default through its address (ldflda, then initobj: Hardened Shell's damageReceivedThisTurn = default).
                if (instruction.OpCode == OpCodes.Ldflda && index + 1 < ops.Count && ops[index + 1].OpCode == OpCodes.Initobj && instruction.Member is { } cleared
                    && !cleared.DeclaringType.StartsWith('<') && !cleared.Name.StartsWith('<'))
                    yield return new Write("store", cleared.Name);
                // A delegate of the class's own code it makes (a lambda, an event's handler: base.Creature.Died += AfterDeath): its writes count too. A move
                // it's given (Bowlbug Rock's stunned DizzyMove) is read as a move of its own.
                if (stepCalls != null && depth < 3 && instruction.OpCode == OpCodes.Ldftn && instruction.Member is { Kind: CodeMemberKind.Method } pointed
                    && own.FirstOrDefault(candidate => candidate.Name == pointed.DeclaringType) is { } pointedOwner
                    && !pointedOwner.GetMethods(All).Any(candidate => candidate.Name == pointed.Name && MonsterCode.IsMove(candidate))
                    && Called(type, own, pointed) is { } handler && seen.Add(handler))
                    queue.Enqueue((handler, depth + 1));
                if (depth >= 3 || !instruction.IsCall || instruction.Member is not { Kind: CodeMemberKind.Method } member || member.Name.StartsWith("get_", StringComparison.Ordinal)
                    || member.Name.StartsWith("set_", StringComparison.Ordinal) || ProgramReader.IsCommand(member) || asked?.Contains(member.Name) == true) continue;
                if (Called(type, own, member) is { } called && seen.Add(called)) queue.Enqueue((called, depth + 1));
            }
        }
    }

    /// <summary>The own methods a model asks in its tests decided on the board (decision #594: "Board.this.GetMarkedCoords()..."), by name.</summary>
    private static IReadOnlySet<string> BoardQuestions(ModelSpec spec) =>
        spec.Fields().Where(field => field.StartsWith(HookField.BoardPrefix, StringComparison.Ordinal))
            .SelectMany(field => System.Text.RegularExpressions.Regex.Matches(field, @"this\.(\w+)\(").Select(match => match.Groups[1].Value)).ToHashSet(StringComparer.Ordinal);

    /// <summary>The class whose code a method is (an async method's state machine, a lambda's closure: the class around them).</summary>
    private static string Writer(MethodBase method)
    {
        var type = method.DeclaringType;
        while (type is { DeclaringType: { } outer } && type.Name.StartsWith('<')) type = outer;
        return type?.Name ?? "";
    }

    /// <summary>The code a call runs that's the class's own (or a base class's of the game's, or a static model helper of the game's).</summary>
    private static MethodBase? Called(Type type, List<Type> own, CodeMember member)
    {
        var owner = own.FirstOrDefault(candidate => candidate.Name == member.DeclaringType);
        // A base class's method that gives something back (AbstractModel.ToMutable: a copy it makes and sets up) isn't the class's code acting on itself.
        if (owner == null && (member.ValueType == typeof(void).Name || member.ValueType.StartsWith("Task", StringComparison.Ordinal)))
            for (var baseType = type.BaseType; baseType != null && owner == null; baseType = baseType.BaseType)
                if (baseType.Name == member.DeclaringType && baseType.Namespace?.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) == true) owner = baseType;
        // A power's own method a monster's code calls, read where it's called (decision #420): its writes are followed.
        if (owner == null && IsMonster(type) && (ProgramReader.IsPowerAction(member) || ProgramReader.IsPowerChange(member)))
            owner = type.Assembly.GetType(member.Namespace + "." + member.DeclaringType);
        if (owner == null && !member.HasThis && member.Namespace.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal))
            owner = type.Assembly.GetType(member.Namespace + "." + member.DeclaringType);
        // A method of a monster class a power calls (on its owner's monster: Plow's CeremonialBeast.SetStunned, decision #275), read where it's called.
        if (owner == null && OfAMonster(member)) owner = type.Assembly.GetType(member.Namespace + "." + member.DeclaringType);
        // A creature's own method (Creature.SetNodeVisible), followed: its writes count.
        if (owner == null && OfACreature(member)) owner = type.Assembly.GetType(member.Namespace + "." + member.DeclaringType);
        if (owner == null) return null;
        var found = owner.GetMethods(All).FirstOrDefault(method => method.Name == member.Name && method.GetParameters().Length == member.ParameterCount);
        return found == null || found.IsAbstract ? null : ProgramReader.BodyOf(found);
    }

    /// <summary>A class of the scene's nodes, by its simple name, in the branch's assembly <paramref name="type"/> is from.</summary>
    private static bool IsNodeType(Type type, string name) => NodeTypes.GetOrAdd((type.Assembly, name), key => key.Assembly.GetTypes().Any(candidate => candidate.Name == key.Name && candidate.Namespace?.Contains(".Nodes", StringComparison.Ordinal) == true));

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(Assembly Assembly, string Name), bool> NodeTypes = new();

    /// <summary>A monster class of the game's (by name: the branch's types are read apart from the ones the mod runs with).</summary>
    private static bool IsMonster(Type type)
    {
        for (var baseType = type.BaseType; baseType != null; baseType = baseType.BaseType)
            if (baseType.Name == nameof(MegaCrit.Sts2.Core.Models.MonsterModel)) return true;
        return false;
    }

    /// <summary>An instance method a monster class of the game's declares (its writes are followed, as the reader reads it where a power calls it on its owner's monster).</summary>
    private static bool OfAMonster(CodeMember member) => member is { HasThis: true, Namespace: "MegaCrit.Sts2.Core.Models.Monsters" };

    /// <summary>An instance method of a creature (its writes are followed: Creature.SetNodeVisible only sets its node's Visible, which shows).</summary>
    private static bool OfACreature(CodeMember member) => member is { HasThis: true, Namespace: "MegaCrit.Sts2.Core.Entities.Creatures", DeclaringType: nameof(MegaCrit.Sts2.Core.Entities.Creatures.Creature) };

    /// <summary>The write an instruction makes, or null (a read, a compiler's local, something that only shows).</summary>
    private static Write? Of(Type type, List<Type> own, CodeOp instruction)
    {
        if (instruction.Member is not { } member) return null;
        if (instruction.OpCode == OpCodes.Stfld || instruction.OpCode == OpCodes.Stsfld)
            return member.DeclaringType.StartsWith('<') || member.Name.StartsWith('<') ? null : new Write("store", member.Name);
        if (!instruction.IsCall || member.Kind != CodeMemberKind.Method || member.Name == ".ctor" || member.Name.StartsWith('<') || ShowsOnly.Contains(member.Name)) return null;
        // The scene's nodes, and the game's bindings to its animation engine (MegaSpine's MegaTrackEntry.SetTimeScale: Doom's kill animation), only show.
        if (member.Namespace.Contains(".Nodes", StringComparison.Ordinal) || member.Namespace.Contains(".Bindings", StringComparison.Ordinal) || member.DeclaringType.StartsWith('<') || Helpers.Contains(member.DeclaringType)) return null;
        // A text set (a StringVar's StringValue: words a tooltip shows) only shows.
        if (member.Name.StartsWith("set_", StringComparison.Ordinal) && member.HasThis && member.ParameterTypes is ["String"]) return null;
        // One of the engine's objects a class keeps for the show (Vantom.ScaleTween, the tween that shrinks its sprite: decision #566).
        if (member.Name.StartsWith("set_", StringComparison.Ordinal) && member.HasThis && type.Assembly.GetType(member.Namespace + "." + member.DeclaringType) is { } declaring
            && ProgramReader.KeepsAShowObject(declaring, member.Name[4..])) return null;
        if (member.Name.StartsWith("set_", StringComparison.Ordinal) && member.HasThis)
            return member.Namespace.StartsWith("System.Collections", StringComparison.Ordinal) ? new Write("data", member.Name)
                : member.Namespace.StartsWith("MegaCrit", StringComparison.Ordinal) ? new Write("store", member.Name[4..]) : null;
        if (member.HasThis && member.Namespace.StartsWith("System.Collections", StringComparison.Ordinal))
            // A list of the scene's nodes the code makes (Reattach's segments to fade): what's shown (decision #431).
            return Queries.Contains(member.Name) || member.Name.StartsWith("get_", StringComparison.Ordinal) || member.TypeArguments.Count > 0 && member.TypeArguments.All(argument => IsNodeType(type, argument))
                ? null : new Write("data", member.Name);
        if (member.Namespace == "MegaCrit.Sts2.Core.Commands")
            return ShowCommands.Contains(member.DeclaringType) || !ProgramReader.IsCommand(member) && member.DeclaringType != "CardSelectCmd" && !(member.DeclaringType == "DamageCmd" && member.Name == "Attack")
                ? null : new Write("command", member.FullName);
        if (!member.Namespace.StartsWith("MegaCrit.Sts2.Core", StringComparison.Ordinal) || member.Name.StartsWith("get_", StringComparison.Ordinal)) return null;
        // One of the game's methods that gives nothing back (or a task): it changes something. The class's own, a base class's and a static model
        // helper's are followed (their writes count); any other is a write of its own.
        if (member.ValueType != typeof(void).Name && !member.ValueType.StartsWith("Task", StringComparison.Ordinal)) return null;
        if (own.Any(candidate => candidate.Name == member.DeclaringType)) return null;
        if (!member.HasThis && member.Namespace.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal)) return null;
        if (OfAMonster(member) || OfACreature(member)) return null;
        if (IsMonster(type) && (ProgramReader.IsPowerAction(member) || ProgramReader.IsPowerChange(member))) return null;
        // base.AfterAddedToRoom(): the base class's own code of the hook (a non-virtual call), followed as the reader runs it there.
        for (var baseType = type.BaseType; baseType != null; baseType = baseType.BaseType)
            if (baseType.Name == member.DeclaringType && member.HasThis
                && (instruction.OpCode == OpCodes.Call || !ProgramReader.IsModelAction(member) && !ProgramReader.IsPowerAction(member))) return null;
        return new Write("changes", member.FullName);
    }
}
