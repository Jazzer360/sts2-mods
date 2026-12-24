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
        (typeof(LocString), nameof(LocString.GetFormattedText), nameof(AName)), // a text shown (a thought bubble, a power's card title)
        (typeof(LocString), nameof(LocString.GetRawText), nameof(AName)),
        // The save manager's own start (in test mode it saves to memory, never to disk): the upgrades of old save files, which name controller buttons.
        (typeof(MegaCrit.Sts2.Core.Saves.Migrations.MigrationRegistry), "RegisterAllMigrations", nameof(NoMigrations)),
        (typeof(Godot.Time), nameof(Godot.Time.GetTicksMsec), nameof(Ticks)), // CardModel.OnPlayWrapper: how long the play's animation has left
    };

    private static bool NoArguments(ref string[] __result) { __result = Array.Empty<string>(); return false; }
    private static bool NoFeature(ref bool __result) { __result = false; return false; }
    private static bool NoMigrations() => false;
    private static bool NoName() => false;
    private static bool ItExists(ref bool __result) { if (_fighting) __result = true; return !_fighting; }
    private static bool AName(ref string __result) { if (_fighting) __result = "text"; return !_fighting; }
    private static void KeepPicks(IEnumerable<CardModel?> cards) => Picks.Add(cards.OfType<CardModel>().ToList());
    private static bool NoMods(ref PeerVersionInfo __result)
    {
        __result = new PeerVersionInfo { version = "headless", gameplayAffectingMods = new List<string>(), otherMods = new List<string>() };
        return false;
    }
    private static bool KeepErrors(LogLevel logLevel, string text) { if (logLevel >= LogLevel.Error) Errors.Add(text); return false; }
    private static bool Ticks(ref ulong __result) { __result = 0; return false; }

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
            harmony.Patch(type.GetMethods(AccessTools.all).First(candidate => candidate.Name == method && (method != nameof(LocString.Exists) || candidate.IsStatic)), prefix: new HarmonyMethod(typeof(HeadlessGame), answer));
        // Observed, as the play check does (ProcAudit.ChoicePostfix): the cards each choice took, as the game logs them.
        harmony.Patch(AccessTools.Method(typeof(CardSelectCmd), "LogChoice"), postfix: new HarmonyMethod(typeof(HeadlessGame), nameof(KeepPicks)));
        SaveManager.MockInstanceForTesting(new SaveManager(new MockGodotFileIo("user://test"), forceSynchronous: true));
        SaveManager.Instance.InitPrefsDataForTest();
        return true;
    });

    /// <summary>What the game logged as an error since the last fight began.</summary>
    public static readonly List<string> Errors = new();

    /// <summary>The cards each choice took since the last fight began, in order.</summary>
    public static readonly List<List<CardModel>> Picks = new();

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

    private readonly IDisposable _on;
    private readonly IDisposable _picks;

    private static readonly FieldInfo TurnState = typeof(CombatManager).GetField("_turnState", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("CombatManager._turnState not found");

    /// <param name="character">Your character (what its random cards are made from).</param>
    /// <param name="seed">The run's seed: the same fight plays the same way twice.</param>
    /// <param name="enemies">The enemies, each with its HP.</param>
    /// <param name="joined">Each enemy joins as in a fight (AfterAddedToRoom: the powers it comes with).</param>
    public HeadlessFight(CharacterModel character, string seed, IReadOnlyList<(MonsterModel Monster, int Hp)> enemies, bool joined = false)
    {
        _on = HeadlessGame.On();
        try { Me = SetUp(character, seed, enemies, joined, out var run, out var combat, out _picks); (Run, Combat) = (run, combat); }
        catch
        {
            // A board that can't be set up (a monster its encounter makes ready): put away, so the next fight starts clean.
            RunManager.Instance.CleanUp();
            _on.Dispose();
            throw;
        }
    }

    private static Player SetUp(CharacterModel character, string seed, IReadOnlyList<(MonsterModel Monster, int Hp)> enemies, bool joined, out RunState run, out CombatState combat,
        out IDisposable picks)
    {
        HeadlessGame.Errors.Clear();
        HeadlessGame.Picks.Clear();
        var me = Player.CreateForNewRun(character, MegaCrit.Sts2.Core.Unlocks.UnlockState.all, NetSingleplayerGameService.defaultNetId);
        foreach (var relic in me.Relics.ToList()) me.RemoveRelicInternal(relic, silent: true);
        me.Deck.Clear(silent: true);
        run = RunState.CreateForTest(new[] { me }, seed: seed);
        LocalContext.NetId = NetSingleplayerGameService.defaultNetId;
        RunManager.Instance.SetUpTest(run, new NetSingleplayerGameService());
        LocalContext.NetId = NetSingleplayerGameService.defaultNetId;
        var room = new CombatRoom(ModelDb.Encounter<MockMonsterEncounter>().ToMutable(), run);
        run.PushRoom(room);
        combat = room.CombatState;
        me.ResetCombatState();
        combat.AddPlayer(me);
        foreach (var (monster, hp) in enemies)
        {
            var enemy = combat.CreateCreature(monster.ToMutable(), CombatSide.Enemy, slot: null);
            combat.AddCreature(enemy);
            enemy.SetMaxHpInternal(hp);
            enemy.SetCurrentHpInternal(hp);
        }
        CombatManager.Instance.SetUpCombat(combat);
        var turnState = TurnState.GetValue(CombatManager.Instance)!;
        turnState.GetType().GetProperty("IsInProgress")!.SetValue(turnState, true);
        turnState.GetType().GetProperty("IsStarting")!.SetValue(turnState, false);
        foreach (var enemy in combat.Enemies.ToList())
        {
            if (joined) Finished(enemy.AfterAddedToRoom());
            enemy.Monster!.RollMove(new[] { me.Creature });
        }
        me.PlayerCombatState!.Phase = PlayerTurnPhase.Play;
        picks = CardSelectorStack.SetTestSelector(new PickFirst());
        return me;
    }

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

    /// <summary>A command of the game's, over: test mode waits for nothing, so one still running is stuck on something this host doesn't have.</summary>
    public static void Finished(Task task)
    {
        if (!task.IsCompleted && !task.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("the game's command never finished");
        task.GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        try
        {
            _picks.Dispose();
            RunManager.Instance.CleanUp();
        }
        finally { _on.Dispose(); }
    }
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
