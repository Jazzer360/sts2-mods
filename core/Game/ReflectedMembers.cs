using System.Collections;
using System.Reflection;
using HarmonyLib;

namespace Sts2Mods.Core.Game;

/// <summary>One of Steam's two branches of the game the mod supports (decision #78).</summary>
public enum GameBranch
{
    Beta,
    Main,
}

/// <summary>
/// A member of the game's the mods reach by its name (decision #809): one that isn't public (a private field or property, a protected method), read by
/// <see cref="Sts2State.Private{T}(object, ReflectedValue{T}, T)"/>, AccessTools, Traverse or a type's GetField/GetProperty/GetMethod. A name the game
/// renamed would find nothing there and the read's fallback would stand silently, so each is named once, here, with the class that has it, and the
/// catalog tests (ReflectedMemberTests) hold every one against both branches' code: it exists, and is of a type its read can use. A public member is
/// named with nameof instead, which the build checks.
/// </summary>
public abstract class ReflectedMember
{
    private protected ReflectedMember(string name, Type[] owners, string? nested)
    {
        Name = name;
        Owners = owners;
        Nested = nested;
    }

    /// <summary>The member's name in the game's code.</summary>
    public string Name { get; }

    /// <summary>
    /// The classes it's read on: declared there or inherited from a base class (RestSiteOption's Owner, read on a rest option). Several where the read is on
    /// any of them (each model family's CanonicalVars).
    /// </summary>
    public IReadOnlyList<Type> Owners { get; }

    /// <summary>A private type nested in the owner that holds it (ConditionalBranchState's ConditionalBranch), or null.</summary>
    public string? Nested { get; }

    /// <summary>
    /// The one game branch that has it, where the other names it otherwise (decisions #764, #809: beta's CardFactory.FilterForRun is main's
    /// FilterForPlayerCount): the read tries this one, then the other branch's. Null for a member both have. The tests fail one the other branch has
    /// gained, so the other's entry and its fallback go.
    /// </summary>
    public GameBranch? OnlyOn { get; init; }

    /// <summary>The class it's found on: the first owner's, or its nested type's.</summary>
    public string Where => Owners[0].Name + (Nested == null ? "" : "+" + Nested);

    public override string ToString() => $"{Where}.{Name}";
}

/// <summary>
/// A field or property (a property first, then a field, as <see cref="Sts2State.Private{T}(object, string, T)"/> and Traverse find it) read as
/// <typeparamref name="T"/>: its type must be one a <typeparamref name="T"/> can hold, or exactly <typeparamref name="T"/> when it's read through a
/// field reference (AccessTools.FieldRefAccess, which fails on any other).
/// </summary>
public sealed class ReflectedValue<T> : ReflectedMember
{
    public ReflectedValue(Type owner, string name, bool byReference = false, string? nested = null) : base(name, new[] { owner }, nested) => ByReference = byReference;

    public ReflectedValue(string name, params Type[] owners) : base(name, owners, nested: null) { }

    /// <summary>Read through a field reference (AccessTools.FieldRefAccess): its type is <typeparamref name="T"/> exactly.</summary>
    public bool ByReference { get; }

    /// <summary>The field on the (first) owner, or null when it's gone.</summary>
    public FieldInfo? Field() => AccessTools.Field(Owners[0], Name);

    /// <summary>The property on the (first) owner, or null when it's gone.</summary>
    public PropertyInfo? Property() => AccessTools.Property(Owners[0], Name);
}

/// <summary>
/// A method, by its name (any of its overloads), or by its parameters where the mod picks one (CardSelectCmd.LogChoice); <see cref="Returns"/> the type the
/// mod reads its result as (a delegate made of it), or null where it doesn't.
/// </summary>
public sealed class ReflectedMethod : ReflectedMember
{
    public ReflectedMethod(Type owner, string name, Type? returns = null, Type[]? parameters = null, string? nested = null) : base(name, new[] { owner }, nested)
    {
        Returns = returns;
        Parameters = parameters;
    }

    public ReflectedMethod(string name, params Type[] owners) : base(name, owners, nested: null) { }

    public Type? Returns { get; }

    public IReadOnlyList<Type>? Parameters { get; }

    /// <summary>The method on the (first) owner, or null when it's gone.</summary>
    public MethodInfo? Method() => AccessTools.Method(Owners[0], Name, Parameters?.ToArray());
}

/// <summary>Every game member the mods name to reach it by reflection (decision #809). A file of the mods or core names none by a literal.</summary>
public static class ReflectedMembers
{
    // The run, the hand, the fight's history.
    /// <summary>RunManager.State: the run in progress (a new object per run).</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.Runs.RunState?> RunState = new(typeof(MegaCrit.Sts2.Core.Runs.RunManager), "State");
    /// <summary>RunManager._startTime: when the run began (Unix seconds), kept by its saves, so the same on every load of one run and new for each run.</summary>
    public static readonly ReflectedValue<long> RunStartTime = new(typeof(MegaCrit.Sts2.Core.Runs.RunManager), "_startTime");
    /// <summary>NPlayerHand._currentCardPlay: the card play in progress (the mouse's or a controller's).</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.Nodes.Combat.NCardPlay?> CurrentCardPlay = new(typeof(MegaCrit.Sts2.Core.Nodes.Combat.NPlayerHand), "_currentCardPlay");
    /// <summary>CombatHistoryEntry.CurrentSide: whose turn an entry was logged in.</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.Combat.CombatSide> HistorySide = new(typeof(MegaCrit.Sts2.Core.Combat.History.CombatHistoryEntry), "CurrentSide");
    /// <summary>CombatHistoryEntry._playerTurnNumbers: each player's turn number when the entry was logged.</summary>
    public static readonly ReflectedValue<Dictionary<ulong, int>> PlayerTurnNumbers = new(typeof(MegaCrit.Sts2.Core.Combat.History.CombatHistoryEntry), "_playerTurnNumbers");

    // Enemies' moves and intents.
    /// <summary>MonsterMoveStateMachine._performedFirstMove: the monster has made its first move.</summary>
    public static readonly ReflectedValue<bool> PerformedFirstMove = new(typeof(MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MonsterMoveStateMachine), "_performedFirstMove");
    /// <summary>MonsterMoveStateMachine._initialState: the state its moves start from.</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MonsterState?> InitialState = new(typeof(MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MonsterMoveStateMachine), "_initialState");
    /// <summary>MoveState._onPerform: what a move does.</summary>
    public static readonly ReflectedValue<Delegate?> OnPerform = new(typeof(MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.MoveState), "_onPerform");
    /// <summary>ConditionalBranchState.States: its branches, in the order they're tried.</summary>
    public static readonly ReflectedValue<IEnumerable> ConditionalBranches = new(typeof(MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.ConditionalBranchState), "States");
    /// <summary>ConditionalBranch.id: the state a branch goes to.</summary>
    public static readonly ReflectedValue<string> BranchTo = new(typeof(MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.ConditionalBranchState), "id", nested: ConditionalBranch);
    /// <summary>ConditionalBranch._conditionalLambda: a branch's condition (null for one that always holds).</summary>
    public static readonly ReflectedValue<Delegate?> BranchCondition = new(typeof(MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.ConditionalBranchState), "_conditionalLambda", nested: ConditionalBranch);
    /// <summary>ConditionalBranch.Evaluate: 1 where a branch's condition holds now.</summary>
    public static readonly ReflectedMethod BranchEvaluate = new(typeof(MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine.ConditionalBranchState), "Evaluate", returns: typeof(float), nested: ConditionalBranch);
    /// <summary>MultiAttackIntent._repeatCalc: its hit count, worked out when asked.</summary>
    public static readonly ReflectedValue<Func<int>?> RepeatCalc = new(typeof(MegaCrit.Sts2.Core.MonsterMoves.Intents.MultiAttackIntent), "_repeatCalc");
    /// <summary>WaterfallGiant.IsAboutToBlow.</summary>
    public static readonly ReflectedValue<bool> IsAboutToBlow = new(typeof(MegaCrit.Sts2.Core.Models.Monsters.WaterfallGiant), "IsAboutToBlow");
    /// <summary>NIntent._intent: the intent an intent's node shows.</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.MonsterMoves.Intents.AbstractIntent?> ShownIntent = new(typeof(MegaCrit.Sts2.Core.Nodes.Combat.NIntent), "_intent");
    /// <summary>NIntent._timeOffset: its bob's timing.</summary>
    public static readonly ReflectedValue<float> IntentBob = new(typeof(MegaCrit.Sts2.Core.Nodes.Combat.NIntent), "_timeOffset");

    // Models.
    /// <summary>PowerModel._internalData: a power's own data.</summary>
    public static readonly ReflectedValue<object?> PowerData = new(typeof(MegaCrit.Sts2.Core.Models.PowerModel), "_internalData");
    /// <summary>Each model family's CanonicalVars: the values its class makes.</summary>
    public static readonly ReflectedValue<IEnumerable> CanonicalVars = new("CanonicalVars", typeof(MegaCrit.Sts2.Core.Models.CardModel), typeof(MegaCrit.Sts2.Core.Models.RelicModel),
        typeof(MegaCrit.Sts2.Core.Models.PowerModel), typeof(MegaCrit.Sts2.Core.Models.PotionModel), typeof(MegaCrit.Sts2.Core.Models.EnchantmentModel), typeof(MegaCrit.Sts2.Core.Models.EventModel));
    /// <summary>PotionModel.OnUse: what drinking it does (a potion class that doesn't override it does nothing).</summary>
    public static readonly ReflectedMethod OnUse = new(typeof(MegaCrit.Sts2.Core.Models.PotionModel), "OnUse");
    /// <summary>CardModel.GetResultLocationForCardPlay: where a card goes after its play.</summary>
    public static readonly ReflectedMethod ResultLocation = new(typeof(MegaCrit.Sts2.Core.Models.CardModel), "GetResultLocationForCardPlay");
    /// <summary>CardEnergyCost._localModifiers: a card's cost changes of its own.</summary>
    public static readonly ReflectedValue<List<MegaCrit.Sts2.Core.Entities.Cards.LocalCostModifier>?> LocalCostModifiers = new(typeof(MegaCrit.Sts2.Core.Entities.Cards.CardEnergyCost), "_localModifiers");
    /// <summary>CalculatedVar.GetExtraVar: what each one of a calculated value's multiplier adds.</summary>
    public static readonly ReflectedMethod ExtraVar = new(typeof(MegaCrit.Sts2.Core.Localization.DynamicVars.CalculatedVar), "GetExtraVar", returns: typeof(MegaCrit.Sts2.Core.Localization.DynamicVars.DynamicVar));
    /// <summary>CardModel._keywordsAddedFromOutside: the keywords others gave a card (beta's; main keeps them with its own).</summary>
    public static readonly ReflectedValue<HashSet<MegaCrit.Sts2.Core.Entities.Cards.CardKeyword>> KeywordsAddedFromOutside =
        new(typeof(MegaCrit.Sts2.Core.Models.CardModel), "_keywordsAddedFromOutside", byReference: true) { OnlyOn = GameBranch.Beta };
    /// <summary>CardModel._keywordsRemovedFromOutside: the keywords others took from a card (beta's; main keeps them with its own).</summary>
    public static readonly ReflectedValue<HashSet<MegaCrit.Sts2.Core.Entities.Cards.CardKeyword>> KeywordsRemovedFromOutside =
        new(typeof(MegaCrit.Sts2.Core.Models.CardModel), "_keywordsRemovedFromOutside", byReference: true) { OnlyOn = GameBranch.Beta };
    /// <summary>Permafrost.ActivatedThisCombat.</summary>
    public static readonly ReflectedValue<bool> PermafrostActivated = new(typeof(MegaCrit.Sts2.Core.Models.Relics.Permafrost), "ActivatedThisCombat");
    /// <summary>MusicBox.WasUsedThisTurn.</summary>
    public static readonly ReflectedValue<bool> MusicBoxUsed = new(typeof(MegaCrit.Sts2.Core.Models.Relics.MusicBox), "WasUsedThisTurn");
    /// <summary>Pael's Legion's Cooldown: the turns until it doubles block again.</summary>
    public static readonly ReflectedValue<int> PaelsLegionCooldown = new(typeof(MegaCrit.Sts2.Core.Models.Relics.PaelsLegion), "Cooldown");

    // Outside fights.
    /// <summary>RestSiteOption.Owner: the player a rest option is for.</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.Entities.Players.Player?> RestOptionOwner = new(typeof(MegaCrit.Sts2.Core.Entities.RestSite.RestSiteOption), "Owner");
    /// <summary>NMerchantSlot._costLabel: an item's price on screen.</summary>
    public static readonly ReflectedValue<Godot.Control?> CostLabel = new(typeof(MegaCrit.Sts2.Core.Nodes.Screens.Shops.NMerchantSlot), "_costLabel");
    /// <summary>EventOption.OnChosen: what choosing an event's option does.</summary>
    public static readonly ReflectedValue<Delegate?> OnChosen = new(typeof(MegaCrit.Sts2.Core.Events.EventOption), "OnChosen");
    /// <summary>CardFactory.FilterForRun: the cards a reward can offer in this run (each card's IsAllowedInRun).</summary>
    public static readonly ReflectedMethod FilterForRun = new(typeof(MegaCrit.Sts2.Core.Factories.CardFactory), "FilterForRun",
        returns: typeof(IEnumerable<MegaCrit.Sts2.Core.Models.CardModel>), parameters: RunFilterParameters) { OnlyOn = GameBranch.Beta };
    /// <summary>Main's FilterForRun: CardFactory.FilterForPlayerCount, the cards a reward can offer for the run's number of players.</summary>
    public static readonly ReflectedMethod FilterForPlayerCount = new(typeof(MegaCrit.Sts2.Core.Factories.CardFactory), "FilterForPlayerCount",
        returns: typeof(IEnumerable<MegaCrit.Sts2.Core.Models.CardModel>), parameters: RunFilterParameters) { OnlyOn = GameBranch.Main };
    /// <summary>CardRarityOdds.GetBaseOdds: a rarity's base odds.</summary>
    public static readonly ReflectedMethod BaseOdds = new(typeof(MegaCrit.Sts2.Core.Odds.CardRarityOdds), "GetBaseOdds", returns: typeof(float));
    /// <summary>NMapScreen._legendItems: the map legend's rows.</summary>
    public static readonly ReflectedValue<Godot.Control?> LegendItems = new(typeof(MegaCrit.Sts2.Core.Nodes.Screens.Map.NMapScreen), "_legendItems");
    /// <summary>NMapLegendItem._pointType: the kind of room a legend row stands for.</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.Map.MapPointType> LegendPointType = new(typeof(MegaCrit.Sts2.Core.Nodes.Screens.Map.NMapLegendItem), "_pointType");
    /// <summary>OneTimeInitialization._state: how far the game's start-up has got (a private enum: read by its name).</summary>
    public static readonly ReflectedValue<object?> StartUpState = new(typeof(MegaCrit.Sts2.Core.Helpers.OneTimeInitialization), "_state");

    // The screen during a fight.
    /// <summary>NCard._previewTarget: the creature a card's preview aims at.</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.Entities.Creatures.Creature?> PreviewTarget = new(typeof(MegaCrit.Sts2.Core.Nodes.Cards.NCard), "_previewTarget");
    /// <summary>NMouseCardPlay.IsCardInPlayZone: letting go of the mouse now plays the card.</summary>
    public static readonly ReflectedMethod IsCardInPlayZone = new(typeof(MegaCrit.Sts2.Core.Nodes.Combat.NMouseCardPlay), "IsCardInPlayZone", returns: typeof(bool), parameters: Type.EmptyTypes);
    /// <summary>NClickableControl.IsFocused: hovered by the mouse, or a controller's focus on it.</summary>
    public static readonly ReflectedValue<bool> IsFocused = new(typeof(MegaCrit.Sts2.Core.Nodes.GodotExtensions.NClickableControl), "IsFocused");
    /// <summary>NTargetManager.HoveredNode: the node the targeting arrow is on.</summary>
    public static readonly ReflectedValue<Godot.Node?> HoveredNode = new(typeof(MegaCrit.Sts2.Core.Nodes.Combat.NTargetManager), "HoveredNode");
    /// <summary>NPotionContainer._holders: the potion slots.</summary>
    public static readonly ReflectedValue<List<MegaCrit.Sts2.Core.Nodes.Potions.NPotionHolder>> PotionHolders = new(typeof(MegaCrit.Sts2.Core.Nodes.Potions.NPotionContainer), "_holders", byReference: true);
    /// <summary>NPotionHolder._popup: the Drink and Discard popup open on the slot.</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.Nodes.Potions.NPotionPopup?> PotionPopup = new(typeof(MegaCrit.Sts2.Core.Nodes.Potions.NPotionHolder), "_popup", byReference: true);
    /// <summary>NPotionPopup._useButton: its Drink (or Throw) button.</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.Nodes.Potions.NPotionPopupButton> PotionUseButton = new(typeof(MegaCrit.Sts2.Core.Nodes.Potions.NPotionPopup), "_useButton", byReference: true);
    /// <summary>HoveredModelTracker._localSelectedPotion: the potion of yours being aimed.</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.Models.PotionModel?> SelectedPotion = new(typeof(MegaCrit.Sts2.Core.Multiplayer.Game.PeerInput.HoveredModelTracker), "_localSelectedPotion", byReference: true);
    /// <summary>CardSelectCmd.LogChoice: the cards a player picked, logged.</summary>
    public static readonly ReflectedMethod LogChoice = new(typeof(MegaCrit.Sts2.Core.Commands.CardSelectCmd), "LogChoice",
        parameters: new[] { typeof(MegaCrit.Sts2.Core.Entities.Players.Player), typeof(IEnumerable<MegaCrit.Sts2.Core.Models.CardModel>) });

    /// <summary>NRewardsScreen._rewardsSet: the rewards it offers.</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.Rewards.RewardsSet?> ShownRewards = new(typeof(MegaCrit.Sts2.Core.Nodes.Screens.NRewardsScreen), "_rewardsSet");

    // The game's asset preload.
    /// <summary>NAssetLoader._instance: the loader node once the game has made it.</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.Nodes.NAssetLoader?> AssetLoader = new(typeof(MegaCrit.Sts2.Core.Nodes.NAssetLoader), "_instance", byReference: true);
    /// <summary>NAssetLoader._currentSession: the session it's working through.</summary>
    public static readonly ReflectedValue<MegaCrit.Sts2.Core.Assets.AssetLoadingSession?> CurrentSession = new(typeof(MegaCrit.Sts2.Core.Nodes.NAssetLoader), "_currentSession", byReference: true);
    /// <summary>NAssetLoader._sessions: the sessions waiting their turn.</summary>
    public static readonly ReflectedValue<System.Collections.Concurrent.ConcurrentQueue<MegaCrit.Sts2.Core.Assets.AssetLoadingSession?>> QueuedSessions =
        new(typeof(MegaCrit.Sts2.Core.Nodes.NAssetLoader), "_sessions", byReference: true);
    /// <summary>AssetLoadingSession._name.</summary>
    public static readonly ReflectedValue<string?> SessionName = new(typeof(MegaCrit.Sts2.Core.Assets.AssetLoadingSession), "_name");
    /// <summary>AssetLoadingSession._currentVfxPath: the effect it's loading.</summary>
    public static readonly ReflectedValue<string?> SessionVfxPath = new(typeof(MegaCrit.Sts2.Core.Assets.AssetLoadingSession), "_currentVfxPath");
    /// <summary>AssetLoadingSession._vfxLoading.</summary>
    public static readonly ReflectedValue<bool> SessionVfxLoading = new(typeof(MegaCrit.Sts2.Core.Assets.AssetLoadingSession), "_vfxLoading");
    /// <summary>AssetLoadingSession._toLoad: the paths it has yet to start.</summary>
    public static readonly ReflectedValue<ICollection?> SessionToLoad = new(typeof(MegaCrit.Sts2.Core.Assets.AssetLoadingSession), "_toLoad");
    /// <summary>AssetLoadingSession._loading: the paths it's loading.</summary>
    public static readonly ReflectedValue<ICollection?> SessionLoading = new(typeof(MegaCrit.Sts2.Core.Assets.AssetLoadingSession), "_loading");
    /// <summary>AssetLoadingSession._finalizing.</summary>
    public static readonly ReflectedValue<ICollection?> SessionFinalizing = new(typeof(MegaCrit.Sts2.Core.Assets.AssetLoadingSession), "_finalizing");
    /// <summary>AssetLoadingSession._vfxScenes: the effects it has yet to load.</summary>
    public static readonly ReflectedValue<ICollection?> SessionVfxScenes = new(typeof(MegaCrit.Sts2.Core.Assets.AssetLoadingSession), "_vfxScenes");

    private const string ConditionalBranch = "ConditionalBranch";

    private static Type[] RunFilterParameters => new[] { typeof(MegaCrit.Sts2.Core.Runs.IRunState), typeof(IEnumerable<MegaCrit.Sts2.Core.Models.CardModel>) };

    /// <summary>Every entry of the table.</summary>
    public static IEnumerable<ReflectedMember> All() => typeof(ReflectedMembers).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => typeof(ReflectedMember).IsAssignableFrom(field.FieldType)).Select(field => (ReflectedMember)field.GetValue(null)!);
}
