using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters.Mocks;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Test;
using MegaCrit.Sts2.Core.TestSupport;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The game's own rules running outside the game: its code as it is, in the test mode its own tests run in (TestMode.IsOn: no scene, no waits, no sounds).
/// The one thing missing is Godot's engine, which a rule never asks: the game's log asks it for the command line as it starts, and a card's play asks it
/// the time, to know how long its animation has left; and its texts, player's name and save files aren't loaded. Those calls are answered here
/// (<see cref="Natives"/>), each with nothing in it a rule reads, and nothing else of the game is changed; a play that reaches any other engine call fails as
/// itself. Test mode is held while a fight runs (it's shared by the whole process: the game fights' collection), and what the game could answer itself (its
/// texts) is answered on the fight's own thread only, so no other test reads it.
/// </summary>
internal static class HeadlessGame
{
    /// <summary>The engine calls answered, each with what it's asked for.</summary>
    private static readonly (Type Type, string Method, string Answer)[] Natives =
    {
        (typeof(Godot.OS), nameof(Godot.OS.GetCmdlineArgs), nameof(NoArguments)), // Logger's static constructor: is this the editor?
        (typeof(Godot.OS), nameof(Godot.OS.HasFeature), nameof(NoFeature)), // the same
        (typeof(ConsoleLogPrinter), nameof(ConsoleLogPrinter.Print), nameof(KeepErrors)), // the game's log, written to the engine's console: its errors are kept
        (typeof(PeerVersionInfo), nameof(PeerVersionInfo.LocalDefault), nameof(NoMods)), // the run's connection: the version it would tell other players
        (typeof(MegaCrit.Sts2.Core.Platform.PlatformUtil), nameof(MegaCrit.Sts2.Core.Platform.PlatformUtil.GetPlayerName), nameof(AName)), // your name, in a power's text
        (typeof(LocString), nameof(LocString.Exists), nameof(ItExists)), // the text shown over a choice: the game's texts aren't loaded
        (typeof(LocString), nameof(LocString.GetFormattedText), nameof(ItsKey)), // a text shown (a thought bubble, a power's card title): its key, so a line names it
        (typeof(LocString), nameof(LocString.GetRawText), nameof(ItsKey)),
        // The save manager's own start (in test mode it saves to memory, never to disk): the upgrades of old save files, which name controller buttons.
        (typeof(MegaCrit.Sts2.Core.Saves.Migrations.MigrationRegistry), "RegisterAllMigrations", nameof(NoMigrations)),
        // The lines a creature says, asked of the game's texts, which aren't loaded: none, as for one with nothing to say.
        (typeof(LocManager), "get_Instance", nameof(NoTexts)),
        (typeof(LocManager), nameof(LocManager.GetTable), nameof(NoTable)),
        (typeof(LocTable), nameof(LocTable.GetLocStringsWithPrefix), nameof(NoLines)),
        (typeof(Godot.ResourceLoader), nameof(Godot.ResourceLoader.Load), nameof(NoResource)), // a texture put on a body, a scene shown
        // Any other call of the engine's: it has no address here, so it fails as a call on nothing (NullReferenceException), never as a crash of the process.
        (typeof(Godot.GodotObject), "ClassDB_get_method_with_compatibility", nameof(NoAddress)),
        (Interop("InteropUtils"), "EngineGetSingleton", nameof(NoSingleton)),
        (typeof(Godot.Time), nameof(Godot.Time.GetTicksMsec), nameof(Ticks)), // CardModel.OnPlayWrapper: how long the play's animation has left
    };

    private static Type Interop(string name) => typeof(Godot.GodotObject).Assembly.GetType("Godot.NativeInterop." + name, throwOnError: true)!;
    private static bool NoTexts(ref LocManager __result) { if (_fighting) __result = Texts; return !_fighting; }
    private static bool NoTable(ref LocTable __result) { if (_fighting) __result = Table; return !_fighting; }
    private static bool NoLines(ref IReadOnlyList<LocString> __result) { if (_fighting) __result = Array.Empty<LocString>(); return !_fighting; }
    private static readonly LocManager Texts = (LocManager)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(LocManager));
    private static readonly LocTable Table = (LocTable)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(LocTable));
    private static bool NoResource(ref Godot.Resource? __result) { __result = null; return false; }
    private static bool NoAddress(ref IntPtr __result) { __result = IntPtr.Zero; return false; }
    private static bool NoSingleton(ref Godot.GodotObject? __result) { __result = null; return false; }
    private static bool NoArguments(ref string[] __result) { __result = Array.Empty<string>(); return false; }
    private static bool NoFeature(ref bool __result) { __result = false; return false; }
    private static bool NoMigrations() => false;
    private static bool NoName() => false;
    private static bool ItExists(ref bool __result) { if (_fighting) __result = true; return !_fighting; }
    private static bool AName(ref string __result) { if (_fighting) __result = "text"; return !_fighting; }
    private static bool ItsKey(LocString __instance, ref string __result) { if (_fighting) __result = __instance.LocEntryKey; return !_fighting; }
    private static void KeepTurn(MegaCrit.Sts2.Core.Entities.Creatures.Creature __instance) => TurnsTaken.Add((__instance, __instance.IsAlive, __instance.Monster?.NextMove));
    private static void KeepPicks(IEnumerable<CardModel?> cards) => Picks.Add(cards.OfType<CardModel>().ToList());
    private static bool NoMods(ref PeerVersionInfo __result)
    {
        __result = new PeerVersionInfo { version = "headless", gameplayAffectingMods = new List<string>(), otherMods = new List<string>() };
        return false;
    }
    private static bool KeepErrors(LogLevel logLevel, string text) { if (logLevel >= LogLevel.Error) Errors.Add(text); return false; }
    private static bool Ticks(ref ulong __result) { __result = 0; return false; }

    /// <summary>
    /// The models' own methods that only show something and ask the scene for it without asking whether there is one (a death's sound, an animation cleared as it
    /// dies): one waits for nothing, takes a node of the scene (a Godot node class's Instance) and calls no command of the game's but a sound's, an effect's or a
    /// line's, and stores nothing. With no scene it fails there with nothing of the fight's left undone, so that failure is nothing.
    /// </summary>
    private static IEnumerable<MethodInfo> OnlyShown()
    {
        foreach (var type in typeof(AbstractModel).Assembly.GetTypes().Where(type => typeof(AbstractModel).IsAssignableFrom(type) && !type.ContainsGenericParameters))
            foreach (var method in type.GetMethods(AccessTools.all).Where(method => method.DeclaringType == type && !method.IsAbstract && method.GetMethodBody() != null && !method.ContainsGenericParameters
                && (method.ReturnType == typeof(void) || method.ReturnType == typeof(Task)) && method.GetCustomAttribute<System.Runtime.CompilerServices.AsyncStateMachineAttribute>() == null))
            {
                bool shows = false, acts = false;
                foreach (var instruction in PatchProcessor.GetOriginalInstructions(method))
                {
                    if (instruction.opcode == System.Reflection.Emit.OpCodes.Stfld || instruction.opcode == System.Reflection.Emit.OpCodes.Stsfld) acts = true;
                    if (instruction.operand is not MethodInfo { DeclaringType: { } declared } called) continue;
                    shows |= called is { Name: "get_Instance", IsStatic: true } && typeof(Godot.Node).IsAssignableFrom(declared);
                    acts |= declared.Name.EndsWith("Cmd", StringComparison.Ordinal) && declared.Name is not ("SfxCmd" or "VfxCmd" or "TalkCmd")
                            || called.Name.StartsWith("set_", StringComparison.Ordinal) && typeof(AbstractModel).IsAssignableFrom(declared);
                }
                if (shows && !acts) yield return method;
            }
    }

    private static Exception? NothingShown(Exception? __exception) => _fighting && __exception is NullReferenceException ? null : __exception;
    private static Exception? NothingShownTask(Exception? __exception, ref Task __result)
    {
        if (!_fighting || __exception is not NullReferenceException) return __exception;
        __result = Task.CompletedTask;
        return null;
    }

    /// <summary>
    /// The fight won: what comes after it (CombatManager.EndCombatInternal: relics that heal you as a fight ends, rewards, saves, unlocks, the fight's log cleared) is
    /// outside the fight, so a turn stops there with the board as the last enemy's death left it. Only while a turn runs (<see cref="_inATurn"/>).
    /// </summary>
    private static bool StopAtTheEnd(object turnState, ref Task __result)
    {
        if (!_fighting || !_inATurn) return true;
        turnState.GetType().GetProperty("IsInProgress")!.SetValue(turnState, false);
        __result = Task.CompletedTask;
        return false;
    }

    [ThreadStatic] private static bool _inATurn;

    /// <summary>A turn of the game's runs until disposed (<see cref="StopAtTheEnd"/>).</summary>
    public static IDisposable ATurn()
    {
        _inATurn = true;
        return new Undo(() => _inATurn = false);
    }

    /// <summary>A headless fight is this thread's (its commands run on it to their end: test mode waits for nothing).</summary>
    [ThreadStatic] private static bool _fighting;

    private static readonly Lazy<bool> Answered = new(() =>
    {
        GameModels.EnsureLoaded();
        var harmony = new Harmony("SpireQoL.Catalog.Tests.HeadlessGame");
        // The names of scene nodes, methods and signals (each node class makes its own as it's first met): empty, as there's no scene.
        harmony.Patch(AccessTools.Constructor(typeof(Godot.StringName), new[] { typeof(string) }), prefix: new HarmonyMethod(typeof(HeadlessGame), nameof(NoName)));
        harmony.Patch(AccessTools.Constructor(typeof(Godot.NodePath), new[] { typeof(string) }), prefix: new HarmonyMethod(typeof(HeadlessGame), nameof(NoName)));
        foreach (var (type, method, answer) in Natives)
            harmony.Patch(type.GetMethods(AccessTools.all).First(candidate => candidate.Name == method && !candidate.IsGenericMethodDefinition && (method != nameof(LocString.Exists) || candidate.IsStatic)), prefix: new HarmonyMethod(typeof(HeadlessGame), answer));
        foreach (var method in OnlyShown())
            harmony.Patch(method, finalizer: new HarmonyMethod(typeof(HeadlessGame), method.ReturnType == typeof(Task) ? nameof(NothingShownTask) : nameof(NothingShown)));
        // Observed, as the play check does (ProcAudit.ChoicePostfix): the cards each choice took, as the game logs them.
        harmony.Patch(AccessTools.Method(typeof(CardSelectCmd), "LogChoice"), postfix: new HarmonyMethod(typeof(HeadlessGame), nameof(KeepPicks)));
        harmony.Patch(AccessTools.Method(typeof(Creature), nameof(Creature.TakeTurn)), prefix: new HarmonyMethod(typeof(HeadlessGame), nameof(KeepTurn)));
        harmony.Patch(AccessTools.Method(typeof(CombatManager), "EndCombatInternal", new[] { TurnLoop.StateType }), prefix: new HarmonyMethod(typeof(HeadlessGame), nameof(StopAtTheEnd)));
        SaveManager.MockInstanceForTesting(new SaveManager(new MockGodotFileIo("user://test"), forceSynchronous: true));
        SaveManager.Instance.InitPrefsDataForTest();
        return true;
    });

    /// <summary>What the game logged as an error since the last fight began.</summary>
    public static readonly List<string> Errors = new();

    /// <summary>The cards each choice took since the last fight began, in order.</summary>
    public static readonly List<List<CardModel>> Picks = new();

    /// <summary>Each enemy's turn since the last list was cleared, as it began: whether it was alive, and the move it was about to make.</summary>
    public static readonly List<(Creature Creature, bool Alive, MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MoveState? Move)> TurnsTaken = new();

    /// <summary>The game in test mode until disposed.</summary>
    public static IDisposable On()
    {
        TestMode.IsOn = true;
        _ = Answered.Value;
        _fighting = true;
        return new Undo(() => TestMode.IsOn = _fighting = false);
    }

    internal sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}

/// <summary>
/// A fight the game's own code runs (<see cref="HeadlessGame"/>), set up as the game sets one up: a run (RunManager.SetUpTest), its combat with the run's own
/// models (CombatRoom's), CombatManager.SetUpCombat, each enemy's moves made and its next move rolled, in progress in your play phase. The deck starts
/// empty and the relics off: a test puts on the board what it's about. Disposed, the run and the fight are cleaned up (RunManager.CleanUp).
/// </summary>
internal sealed class HeadlessFight : IDisposable
{
    public RunState Run { get; }
    public CombatState Combat { get; }
    public Player Me { get; }

    /// <summary>The other players in the fight, after you (none by default).</summary>
    public IReadOnlyList<Player> Teammates { get; private set; } = Array.Empty<Player>();

    private readonly IDisposable _on;
    private readonly IDisposable _picks;
    private readonly FightThread _thread;

    /// <param name="character">Your character (what its random cards are made from).</param>
    /// <param name="seed">The run's seed: the same fight plays the same way twice.</param>
    /// <param name="enemies">The enemies, each with its HP.</param>
    /// <param name="joined">Each enemy joins as in a fight (AfterAddedToRoom: the powers it comes with).</param>
    /// <param name="teammates">How many other players are in it, each the same character as you.</param>
    public HeadlessFight(CharacterModel character, string seed, IReadOnlyList<(MonsterModel Monster, int? Hp)> enemies, bool joined = false, int teammates = 0)
        : this(character, seed, ModelDb.Encounter<MockMonsterEncounter>(), enemies, joined, teammates) { }

    /// <summary>An encounter's own enemies, as it makes them (EncounterModel.GenerateMonstersWithSlots: its rolls from the seed), each in its slot and joined.</summary>
    public HeadlessFight(CharacterModel character, string seed, EncounterModel encounter) : this(character, seed, encounter, enemies: null, joined: true, teammates: 0) { }

    private HeadlessFight(CharacterModel character, string seed, EncounterModel encounter, IReadOnlyList<(MonsterModel Monster, int? Hp)>? enemies, bool joined, int teammates)
    {
        _thread = FightThread.Enter();
        _on = HeadlessGame.On();
        try { (Run, Combat, _picks) = SetUp(character, seed, encounter, enemies, joined, 1 + teammates); (Me, Teammates) = (Combat.Players[0], Combat.Players.Skip(1).ToList()); }
        catch
        {
            // A board that can't be set up (a monster its encounter makes ready): put away, so the next fight starts clean.
            RunManager.Instance.CleanUp();
            _on.Dispose();
            _thread.Dispose();
            throw;
        }
    }

    private static (RunState Run, CombatState Combat, IDisposable Picks) SetUp(CharacterModel character, string seed, EncounterModel encounter,
        IReadOnlyList<(MonsterModel Monster, int? Hp)>? enemies, bool joined, int playerCount)
    {
        HeadlessGame.Errors.Clear();
        HeadlessGame.Picks.Clear();
        var players = Enumerable.Range(0, playerCount)
            .Select(index => Player.CreateForNewRun(character, MegaCrit.Sts2.Core.Unlocks.UnlockState.all, (ulong)(NetSingleplayerGameService.defaultNetId + index))).ToArray();
        foreach (var player in players)
        {
            foreach (var relic in player.Relics.ToList()) player.RemoveRelicInternal(relic, silent: true);
            player.Deck.Clear(silent: true);
        }
        var run = RunState.CreateForTest(players, seed: seed);
        LocalContext.NetId = NetSingleplayerGameService.defaultNetId;
        RunManager.Instance.SetUpTest(run, new NetSingleplayerGameService());
        LocalContext.NetId = NetSingleplayerGameService.defaultNetId;
        var room = new CombatRoom(encounter.ToMutable(), run);
        run.PushRoom(room);
        var combat = room.CombatState;
        foreach (var player in players)
        {
            player.ResetCombatState();
            combat.AddPlayer(player);
        }
        if (enemies == null)
        {
            room.Encounter.DebugSetRng(PlayCase.StableHash(seed));
            room.Encounter.GenerateMonstersWithSlots(run);
            foreach (var (monster, slot) in room.Encounter.MonstersWithSlots) combat.AddCreature(combat.CreateCreature(monster, CombatSide.Enemy, slot));
        }
        foreach (var (monster, hp) in enemies ?? Array.Empty<(MonsterModel, int?)>())
        {
            var enemy = combat.CreateCreature(monster.ToMutable(), CombatSide.Enemy, slot: null);
            combat.AddCreature(enemy);
            if (hp is not { } given) continue;
            enemy.SetMaxHpInternal(given);
            enemy.SetCurrentHpInternal(given);
        }
        CombatManager.Instance.SetUpCombat(combat);
        TurnLoop.Begin();
        ModsFight.SetValue(null, combat);
        foreach (var enemy in combat.Enemies.ToList())
        {
            if (joined) Finished(enemy.AfterAddedToRoom());
            enemy.Monster!.RollMove(players.Select(player => player.Creature));
        }
        foreach (var player in players) player.PlayerCombatState!.Phase = PlayerTurnPhase.Play;
        return (run, combat, CardSelectorStack.SetTestSelector(new PickFirst()));
    }

    /// <summary>The mod's own current fight (Sts2State.Combat, kept as the game sets one up), which its readers ask.</summary>
    private static readonly FieldInfo ModsFight = typeof(Sts2Mods.Core.Game.Sts2State).GetField("_combat", BindingFlags.Static | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("Sts2State._combat not found");

    public static CombatHistory History => CombatManager.Instance.History;

    /// <summary>A card put into one of your piles.</summary>
    public CardModel Add(CardModel canonical, PileType pile = PileType.Hand, bool upgraded = false)
    {
        var card = Combat.CreateCard(canonical, Me);
        if (upgraded) { card.UpgradeInternal(); card.FinalizeUpgradeInternal(); }
        pile.GetPile(Me).AddInternal(card);
        return card;
    }

    public CardModel Add<T>(PileType pile = PileType.Hand, bool upgraded = false) where T : CardModel => Add(ModelDb.Card<T>(), pile, upgraded);

    /// <summary>A card put into one of a player's piles.</summary>
    public void AddFor<T>(Player owner, PileType pile) where T : CardModel => pile.GetPile(owner).AddInternal(Combat.CreateCard<T>(owner));

    /// <summary>A power put on a creature by the game's own command, by you.</summary>
    public void Apply(PowerModel canonical, Creature to, int amount)
    {
        var power = canonical.ToMutable();
        if (to.IsEnemy) power.Target = Me.Creature; // a power about one player (a monster's), as its code names them before it applies it
        Finished(PowerCmd.Apply(new BlockingPlayerChoiceContext(), power, to, amount, Me.Creature, cardSource: null, silent: true));
    }

    /// <summary>
    /// The card played as the game plays it by hand (PlayCardAction.ExecuteAction: its cost spent, then CardModel.OnPlayWrapper), to its end.
    /// </summary>
    public static void Play(CardModel card, Creature? target) => Finished(PlayAsync(card, target));

    private static async Task PlayAsync(CardModel card, Creature? target)
    {
        var (energy, stars) = await card.SpendResources();
        await card.OnPlayWrapper(new BlockingPlayerChoiceContext(), target, isAutoPlay: false,
            new ResourceInfo { EnergySpent = energy, EnergyValue = energy, StarsSpent = stars, StarValue = stars });
    }

    /// <summary>A potion used as the game uses one (PotionModel.OnUseWrapper), to its end.</summary>
    public static void Use(PotionModel potion, Creature? target) => Finished(potion.OnUseWrapper(new BlockingPlayerChoiceContext(), target));

    /// <summary>A command of the game's, over: test mode waits for nothing, so one still running is stuck on something this host doesn't have.</summary>
    public static void Finished(Task task)
    {
        if (!FightThread.Ran(task, TimeSpan.FromSeconds(5))) throw new TimeoutException("the game's command never finished");
        task.GetAwaiter().GetResult();
    }

    /// <summary>The fight goes on: not won, and you're alive.</summary>
    public static bool GoesOn => TurnLoop.InProgress;

    /// <summary>Whose turn it is once a turn ended (an extra turn of yours leaves it the players').</summary>
    public CombatSide Side => Combat.CurrentSide;

    /// <summary>
    /// Your turn ended as the End Turn button does (CombatManager.SetReadyToEndTurn: every player's), and the game's own turn loop run (CombatManager.AwaitTurnEndAndSwitchSides):
    /// the end of your turn, whether you take an extra turn, and the side switched.
    /// </summary>
    public void EndYourTurn()
    {
        using var turn = HeadlessGame.ATurn();
        TurnLoop.ReadyToEnd();
        var ending = TurnLoop.AwaitTurnEndAndSwitchSides();
        foreach (var player in Combat.Players) CombatManager.Instance.SetReadyToEndTurn(player, canBackOut: false);
        Finished(ending);
    }

    /// <summary>Your side's turn ended and the one after it taken: the enemies' whole (the simulator's run, SimEngine.Run), or an extra one of yours started.</summary>
    public void EndTurn()
    {
        EndYourTurn();
        if (GoesOn) StartTurn();
    }

    /// <summary>
    /// The turn of the side now on, as the game's loop starts it (CombatManager.StartTurn): the enemies' whole (its start, each enemy's move, its end, the side
    /// switched back), or yours up to where you'd play.
    /// </summary>
    public static void StartTurn()
    {
        using var turn = HeadlessGame.ATurn();
        Finished(TurnLoop.StartTurn());
    }

    public void Dispose()
    {
        try
        {
            _picks.Dispose();
            ModsFight.SetValue(null, null);
            RunManager.Instance.CleanUp();
        }
        finally
        {
            _on.Dispose();
            _thread.Dispose();
        }
    }
}

/// <summary>The game's private turn loop (CombatManager's, on its CombatTurnState), called as StartCombatInternal calls it.</summary>
internal static class TurnLoop
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly FieldInfo Current = typeof(CombatManager).GetField("_turnState", Private) ?? throw new InvalidOperationException("CombatManager._turnState not found");

    public static Type StateType => Current.FieldType;

    private static object State => Current.GetValue(CombatManager.Instance) ?? throw new InvalidOperationException("no fight");

    private static PropertyInfo Property(string name) => StateType.GetProperty(name, Private) ?? throw new InvalidOperationException($"{StateType.Name}.{name} not found");

    public static bool InProgress => Current.GetValue(CombatManager.Instance) is { } state && (bool)Property("IsInProgress").GetValue(state)!;

    /// <summary>The fight in progress, as StartCombatInternal leaves it before the first turn.</summary>
    public static void Begin()
    {
        Property("IsInProgress").SetValue(State, true);
        Property("IsStarting").SetValue(State, false);
    }

    /// <summary>What StartTurn leaves for a turn of yours to end: the signals its end waits for, and the actions running (a fight here starts in your play phase).</summary>
    public static void ReadyToEnd()
    {
        foreach (var signal in new[] { "EndTurnSignalSource", "BeginEnemyTurnSignalSource" })
            if (Property(signal).GetValue(State) == null) Property(signal).SetValue(State, Activator.CreateInstance(Property(signal).PropertyType));
        RunManager.Instance.ActionExecutor.Unpause();
        var actions = RunManager.Instance.ActionQueueSynchronizer;
        if (actions.CombatState == ActionSynchronizerCombatState.PlayPhase) return;
        actions.SetCombatState(ActionSynchronizerCombatState.NotPlayPhase);
        actions.SetCombatState(ActionSynchronizerCombatState.PlayPhase);
    }

    public static Task AwaitTurnEndAndSwitchSides() => Call("AwaitTurnEndAndSwitchSides", State);

    public static Task StartTurn() => Call("StartTurn", State, null);

    private static Task Call(string method, params object?[] arguments)
    {
        var found = typeof(CombatManager).GetMethods(Private).Single(candidate => candidate.Name == method && candidate.GetParameters().Length == arguments.Length);
        return (Task)found.Invoke(CombatManager.Instance, arguments)!;
    }
}

/// <summary>
/// The thread a headless fight runs on, as the game's own (Godot's main thread): what the game's code puts off (a Task.Yield, a delay) comes back to it, and
/// runs while a command is waited for.
/// </summary>
internal sealed class FightThread : SynchronizationContext, IDisposable
{
    private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Callback, object? State)> _due = new();
    private SynchronizationContext? _before;

    public static FightThread Enter()
    {
        var thread = new FightThread { _before = Current };
        SetSynchronizationContext(thread);
        return thread;
    }

    public override void Post(SendOrPostCallback callback, object? state) => _due.Add((callback, state));

    public override void Send(SendOrPostCallback callback, object? state) => callback(state);

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>What's put off run until <paramref name="task"/> is over; false when it isn't within the time.</summary>
    public static bool Ran(Task task, TimeSpan within)
    {
        if (task.IsCompleted) return true;
        if (Current is not FightThread thread) return task.Wait(within);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            if (thread._due.TryTake(out var due, millisecondsTimeout: 20)) due.Callback(due.State);
            else if (watch.Elapsed > within) return false;
        }
        return true;
    }

    public void Dispose() => SetSynchronizationContext(_before);
}

/// <summary>
/// Your picks in a play: the fewest cards the choice takes (one where it takes none or more), from the options the game offers, in their order.
/// </summary>
internal sealed class PickFirst : ICardSelector
{
    public Task<IEnumerable<CardModel>> GetSelectedCards(IEnumerable<CardModel> options, int minSelect, int maxSelect)
    {
        var offered = options.ToList();
        var count = Math.Min(offered.Count, Math.Max(minSelect, Math.Min(1, maxSelect)));
        return Task.FromResult<IEnumerable<CardModel>>(offered.Take(count).ToList());
    }

    public CardRewardSelection GetSelectedCardReward(IReadOnlyList<CardCreationResult> options, IReadOnlyList<CardRewardAlternative> alternatives) =>
        throw new NotSupportedException("no reward is offered in a play");
}
