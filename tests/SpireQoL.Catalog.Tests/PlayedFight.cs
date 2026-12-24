using System.Reflection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The game's own code run on a test fight (decision #919): a card played, a potion used, a turn ended and the enemies' turn after it, by the methods the
/// game runs them with (CardModel.OnPlayWrapper, PotionModel.OnUseWrapper, CombatManager's two phases of a turn's end and its StartTurn), so what the
/// simulator says is held to what the game does, not to a reading of it. The game has a test mode for this (TestMode: no visuals, no waits); the run's
/// managers its fight code asks for (RunManager's) are made for the test fight and put back as they were on dispose. A choice is made by the game's own test
/// selector (<see cref="Choose"/>); a fight won inside a run needs a room's rewards, so keep an enemy alive.
/// </summary>
internal sealed class PlayedFight : IDisposable
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private readonly GameFight _fight;
    private readonly object?[] _run;
    private readonly ulong? _netId = LocalContext.NetId;
    private readonly IDisposable _on;
    private readonly IDisposable _inProgress;
    private readonly IDisposable _selector;
    private static readonly FieldInfo[] RunFields = typeof(RunManager).GetFields(Any).Where(field => !field.IsInitOnly).ToArray();

    public PlayedFight(GameFight fight)
    {
        _on = HeadlessGame.On();
        _fight = fight;
        _run = RunFields.Select(field => field.GetValue(RunManager.Instance)).ToArray();
        GameFight.Log.Clear();
        _inProgress = fight.InProgress();
        LocalContext.NetId = fight.Me.NetId;
        foreach (var player in fight.Combat.Players) player.PlayerCombatState!.Phase = PlayerTurnPhase.Play; // what Unceasing Top and its like ask
        _selector = MegaCrit.Sts2.Core.CardSelection.CardSelectorStack.SetTestSelector(new Selector(this));
        if (fight.Run.CurrentRoom == null) fight.Run.PushRoom(new MegaCrit.Sts2.Core.Rooms.CombatRoom(fight.Combat));
        var service = (NetReplayGameService)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(NetReplayGameService));
        service.NetId = fight.Me.NetId;
        Set("State", fight.Run);
        Set("NetService", service);
        Set("AscensionManager", new MegaCrit.Sts2.Core.Entities.Ascension.AscensionManager(fight.Run.GameMode, fight.Run.AscensionLevel));
        Set("ChecksumTracker", new MegaCrit.Sts2.Core.Multiplayer.Game.ChecksumTracker(service, fight.Run) { IsEnabled = false });
        var queues = new ActionQueueSet(fight.Run.Players);
        Set("ActionQueueSet", queues);
        Set("ActionExecutor", new MegaCrit.Sts2.Core.GameActions.ActionExecutor(queues));
        Set("ActionQueueSynchronizer", new ActionQueueSynchronizer(fight.Run, queues, new MegaCrit.Sts2.Core.Multiplayer.Game.RunLocationTargetedMessageBuffer(service), service));
        Set("CardSelectorStack", new MegaCrit.Sts2.Core.CardSelection.CardSelectorStack(fight.Run));
        Set("PlayerChoiceSynchronizer", new MegaCrit.Sts2.Core.GameActions.Multiplayer.PlayerChoiceSynchronizer(service, fight.Run));
    }

    private static void Set(string property, object value) => typeof(RunManager).GetProperty(property, Any)!.SetValue(RunManager.Instance, value);

    /// <summary>The enemies set up for the fight as the game does as each joins (CombatManager.AddCreature, AfterCreatureAdded), each with its next move.</summary>
    public void EnemiesReady()
    {
        foreach (var enemy in _fight.Combat.Enemies.ToList()) EnemyReady(_fight, enemy);
    }

    /// <summary>One enemy set up as it joins the fight, with its next move.</summary>
    public static void EnemyReady(GameFight fight, Creature enemy)
    {
        enemy.Monster!.SetUpForCombat();
        Done(enemy.AfterAddedToRoom());
        enemy.Monster.RollMove(fight.Combat.Players.Select(player => player.Creature));
    }

    public static void Play(CardModel card, Creature? target = null)
    {
        var (energy, stars) = Done(card.SpendResources());
        var resources = new ResourceInfo { EnergySpent = energy, EnergyValue = energy, StarsSpent = stars, StarValue = stars };
        Done(card.OnPlayWrapper(new BlockingPlayerChoiceContext(), target, isAutoPlay: false, resources));
    }

    public static void Use(PotionModel potion, Creature? target) => Done(potion.OnUseWrapper(new BlockingPlayerChoiceContext(), target));

    /// <summary>Your side's turn ends and the enemies take theirs, up to the end of it: the simulator's run (SimEngine.Run).</summary>
    public static void EndTurn()
    {
        Done(Private("EndPlayerTurnPhaseOneInternal"));
        Done(Private("EndPlayerTurnPhaseTwoInternal"));
        Done(Private("SwitchFromPlayerToEnemySide", TurnState));
        Done(Private("StartTurn", TurnState, null));
    }

    private static object TurnState => typeof(CombatManager).GetField("_turnState", Any)!.GetValue(CombatManager.Instance)!;

    private static Task Private(string method, params object?[] arguments) =>
        (Task)typeof(CombatManager).GetMethods(Any).Single(each => each.Name == method && each.GetParameters().Length == arguments.Length).Invoke(CombatManager.Instance, arguments)!;

    /// <summary>With no visuals and every choice made at once, everything the game awaits is done when it returns; one still waiting is a fault of the test.</summary>
    private static void Done(Task task)
    {
        if (!task.Wait(TimeSpan.FromSeconds(2))) throw new TimeoutException("the game's code is still waiting (a choice nobody makes?)");
    }

    private static T Done<T>(Task<T> task)
    {
        Done((Task)task);
        return task.Result;
    }

    /// <summary>What a player picks when a card asks them: as many of the first cards offered as they may, unless a test says otherwise.</summary>
    public Func<IReadOnlyList<CardModel>, int, int, IEnumerable<CardModel>> Choose { get; set; } = (options, _, most) => options.Take(most);

    private sealed class Selector(PlayedFight played) : ICardSelector
    {
        public Task<IEnumerable<CardModel>> GetSelectedCards(IEnumerable<CardModel> options, int minSelect, int maxSelect) =>
            Task.FromResult<IEnumerable<CardModel>>(played.Choose(options.ToList(), minSelect, maxSelect).ToList());

        public CardRewardSelection GetSelectedCardReward(IReadOnlyList<CardCreationResult> options, IReadOnlyList<MegaCrit.Sts2.Core.Entities.CardRewardAlternatives.CardRewardAlternative> alternatives) => throw new NotSupportedException();
    }

    public void Dispose()
    {
        _selector.Dispose();
        for (var i = 0; i < RunFields.Length; i++) RunFields[i].SetValue(RunManager.Instance, _run[i]);
        _on.Dispose();
        LocalContext.NetId = _netId;
        _inProgress.Dispose();
        GameFight.Log.Clear();
    }
}
