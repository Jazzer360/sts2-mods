using SpireQoL.Combat;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Cards;
using SpireQoL.Sim;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using Sts2Mods.Core.Features;
using Sts2Mods.Core.Ui;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;
using SkipReason = SpireQoL.Telemetry.SkipReason;
using Sts2Mods.Core.Game;

namespace SpireQoL.Diagnostics;

/// <summary>
/// Checks every card play against what the mod predicted, and logs mismatches to the game log
/// (lines start with [SpireQoL] [audit]), so missing or wrong tag rules surface from real play.
///
/// Each card you play is one PlayCardAction in the game's action queue: spending its cost, before-play
/// procs, the card, after-play procs, exhausting or discarding it, and every draw or effect its hooks
/// set off. Everything that happens while that action is running is attributed to the play: history
/// entries (CombatHistory.Changed), relic and power flashes, and shuffles (an observe-only prefix on
/// CardPileCmd.Shuffle). Potions and ending the turn are other actions, so they never mix in. When the
/// action finishes (GameAction.AfterFinished) the play has fully resolved and is checked. Compared:
///  - Fired with no tab: a relic or power that flashed (RelicModel/PowerModel.Flashed).
///  - Relic tab that didn't fire: a predicted, uncrossed relic tab whose relic never flashed; any tabbed source (powers, crossed
///    tabs) every outcome of the play's aim sets off, whose code flashes, that didn't (decision #95).
///  - Lethal: each enemy's death chance over the card's outcomes against the end of turn from the board the play left.
///  - Proc block: block you gained from anything but the card itself vs the block tabs (exact).
///  - Proc damage: damage with no card source vs the damage tabs' audit range (each target's own
///    modifiers applied), separately for damage to enemies and to you.
///  - Budget: draws, exhausts, discards, created cards, orbs, summons and powers applied, actual vs
///    what the card itself does (CardPrediction) plus what predicted tabs can add. More than that with no
///    tab that explains it = "unexplained" (a missing tag). Less than the card's own = a "[model]"
///    line (our model of the card is off; often fine, e.g. an empty draw pile).
///  - Shuffle: whether the play shuffled your discard pile into your draw pile (seen from the piles'
///    events: the game keeps no history entry for it) against its simulation's.
///  - State after the play: once the play has fully resolved (the game's action queue is idle), the
///    simulator's state is rebuilt from the game and compared with the simulator's own prediction
///    of the play (the same start state and play behind the card's lethal, Imbalanced and wake
///    tabs): enemy HP, block, poison and intents; your block, Plating, Juggernaut, Thorns, Flame
///    Barrier, Feel No Pain, orbs and Osty. Random targets are branches: reported only when no
///    branch matches. A mismatch means those tabs were computed from the wrong state.
/// A one-line summary per combat gives the match rate. Read-only: events and history only.
/// </summary>
public sealed partial class ProcAudit : IFeature, IFrameFeature
{
    private readonly QolContext _ctx;

    public ProcAudit(QolContext ctx) => _ctx = ctx;

    public string Id => "proc-audit";
    public string DisplayName => "Play Audit (log only)";
    public bool EnabledByDefault => true;

    public void Apply(Harmony harmony)
    {
        // Observe-only: counts shuffles (the game keeps no history entry for them). Doesn't change the game.
        harmony.Patch(AccessTools.Method(typeof(CardPileCmd), nameof(CardPileCmd.Shuffle), new[] { typeof(PlayerChoiceContext), typeof(Player) }),
            prefix: new HarmonyMethod(typeof(ProcAudit), nameof(ShufflePrefix)));
        // Observe-only: the cards each choice took (decision #438), which the game logs as it returns them (CardSelectCmd.LogChoice, private: by name).
        // Doesn't change the game.
        // Missing (a game update renamed it): a play with a pick of yours among its branches isn't held to its simulation's tabs, and says why (PicksUnread).
        if (ReflectedMembers.LogChoice.Method() is { } logChoice)
            harmony.Patch(logChoice, postfix: new HarmonyMethod(typeof(ProcAudit), nameof(ChoicePostfix)));
        else ModEntry.Log.Warn("[audit] CardSelectCmd.LogChoice not found: picks inside a play aren't read");
        // Observe-only: the hits the game doesn't log as the fight ends (decision #742), told to Hook.AfterDamageGiven whatever the fight's state.
        // Doesn't change the game. Missing (a game update renamed it): a winning play's damage shortfalls stay skipped, as before.
        if (AccessTools.Method(typeof(MegaCrit.Sts2.Core.Hooks.Hook), nameof(MegaCrit.Sts2.Core.Hooks.Hook.AfterDamageGiven)) is { } damageGiven)
        {
            harmony.Patch(damageGiven, prefix: new HarmonyMethod(typeof(ProcAudit), nameof(DamageGivenPrefix)));
            _unloggedHitsRead = true;
        }
        else ModEntry.Log.Warn("[audit] Hook.AfterDamageGiven not found: a winning play's unlogged hits aren't read");
    }

    public void Attach(OverlayHost host)
    {
    }

    private sealed class Window
    {
        /// <summary>The card a hand choice auto-played (Decisions, Decisions' pick): its plays are predicted, not random.</summary>
        public CardModel? Chosen;
        /// <summary>The history index of the chosen card's first auto-play (null with no <see cref="Chosen"/>): the play's parts split there.</summary>
        public int? ChosenFrom;
        /// <summary>The played card's upgrade level as the play began; -1 when not captured.</summary>
        public int UpgradeBefore = -1;
        public required CardModel Card;
        public required string CardName;
        public required IReadOnlyList<TabSpec> Predicted;
        public required CardPrediction? Prediction;
        /// <summary>History entries the play's action added (see PlayRecord), and their span for reports.</summary>
        public required List<int> Indices;
        public required int From;
        public required int To;
        /// <summary>History index of this play's own CardPlayStartedEntry.</summary>
        public required int Start;
        public required List<(int At, AbstractModel Model)> Flashes;
        public int Shuffles;
        /// <summary>Another play finished after this card's tabs were last computed (played quickly): not checked.</summary>
        public string? StaleBecause;
        /// <summary>The proc tabs the card showed in hand that the prediction as the play began disagrees with (decision #103).</summary>
        public List<string>? ShownDiff;
        /// <summary>Why the tabs shown weren't held to that prediction; null when they were.</summary>
        public SkipReason? ShownSkip;
        /// <summary>Game state when the play started (before its effects), for reports.</summary>
        public IReadOnlyDictionary<string, string>? Before;
        /// <summary>Frames between the card's last frame in hand and its play starting.</summary>
        public long Lag;
        /// <summary>The play's target (single-target cards).</summary>
        public Creature? Target;
        /// <summary>The simulator's state rebuilt from the game when the play's action finished.</summary>
        public SimState? After;
        /// <summary>The end of turn from <see cref="After"/>, searched once on a worker for the lethal and preview checks (ProcAudit.PostPlay, decision #881: CheckSearches); null where it wasn't searched.</summary>
        public SimJob? PostPlayRun;
        /// <summary>The play alone as it went, searched on a worker for the after-play check (decision #881: CheckSearches); null where it wasn't searched.</summary>
        public SimJob? AfterPlayRun;
        /// <summary>The end of the turn without the play, searched on a worker where BaselineHasIt asks it (decision #901: NeedsBaseline); null where it wasn't.</summary>
        public SimJob? BaselineRun;
        public Dictionary<Creature, int>? AfterIds;
        /// <summary>Why the after-play state wasn't captured.</summary>
        public SkipReason? AfterSkipped;
        /// <summary>
        /// The play ended the fight. The game stops logging history once it's ending (CreatureCmd.Damage
        /// skips History.DamageReceived when CombatManager.IsEnding), so the killing hit and anything after
        /// it are missing: shortfalls against the prediction aren't checked.
        /// </summary>
        public bool FightEnded;
        /// <summary>The play's hits the game didn't log as the fight was ending (decision #742): the damage checks count them with the history's.</summary>
        public IReadOnlyList<UnloggedHit> Unlogged = Array.Empty<UnloggedHit>();
        /// <summary>See PlayRecord.RanDuringPause.</summary>
        public string? RanDuringPause;
        public Dictionary<(Creature, string), int>? PowersBefore, PowersAfter;
        public PlaySnapshot? FullBefore, FullAfter;
        /// <summary>Waterfall Giants already about to blow when the play began; null when the play's start wasn't seen.</summary>
        public HashSet<Creature>? BlowingBefore;
        /// <summary>The play ended the fight: the enemies it was simulated against that were dead as it ended (it killed them).</summary>
        public HashSet<Creature>? DeadAtFightEnd;
        /// <summary>The cards each choice inside the play took, as the game logged them (decision #438): the simulation's picks are held to these.</summary>
        public IReadOnlyList<IReadOnlyList<SimPickedCard>> MadePicks = Array.Empty<IReadOnlyList<SimPickedCard>>();
        /// <summary>
        /// Why the play's prediction, with a pick of yours among its branches, couldn't be made again as you picked (decision #438); null when it was, or
        /// had none. Its simulation's checks aren't reported then (counted).
        /// </summary>
        public SkipReason? PicksUnread;
        /// <summary>
        /// The cards of yours the game auto-played inside the play that its prediction was held to (decision #738), in order; empty where it wasn't.
        /// </summary>
        public IReadOnlyList<SimMadeAutoPlay> MadeAutoPlays = Array.Empty<SimMadeAutoPlay>();
        /// <summary>
        /// Its prediction was made again as the cards it auto-played went (decision #738: MadeAutoPlays), so which cards played is no roll: the checks an
        /// auto-play the simulation doesn't follow stops (UnpredictedAutoPlay, AutoPlayedUnheld) are held to it.
        /// </summary>
        public bool AutoPlaysHeld;
        /// <summary>Why a play that auto-played cards the simulation doesn't follow couldn't be held to them (decision #738); null when it was, or needn't be.</summary>
        public SkipReason? AutoPlaysUnread;
    }

    internal enum Effect { Draw, Exhaust, Discard, Generate, Orb, Summon, Power }

    /// <summary>
    /// Powers that flash when they change damage (caps), not because a play set them off: their code caps a damage or the HP it takes
    /// (ModifyDamageCap, an HP-loss pass) and flashes as it does (AfterModifyingDamageAmount, AfterModifyingHpLost*): Hard to Kill, Intangible,
    /// Hardened Shell. The card's damage already reflects them, so they never get a tab.
    /// </summary>
    internal static bool Modifier(Type type) => typeof(PowerModel).IsAssignableFrom(type) && CodeIndex.Does(type, Array.Empty<string>(), CapHooks)
        && CodeIndex.Does(type, Array.Empty<string>(), new[] { "AfterModifyingDamageAmount", "AfterModifyingHpLostBeforeOsty", "AfterModifyingHpLostAfterOsty" });

    /// <summary>The hooks that cap a damage or the HP it takes (Hook.ModifyDamage's cap, the HP-loss passes).</summary>
    private static readonly string[] CapHooks = { "ModifyDamageCap", "ModifyHpLostBeforeOsty", "ModifyHpLostBeforeOstyLate", "ModifyHpLostAfterOsty", "ModifyHpLostAfterOstyLate" };

    /// <summary>
    /// A relic or power that reacts to which card is drawn (its class overrides AfterCardDrawn or AfterCardDrawnEarly: Pagestorm, Iteration, Hellraiser,
    /// Chains of Binding, Automation, Speedster...): the draw order is hidden, so its firing on a play that drew is held to the simulation's outcomes
    /// where it can tell (some outcome set it off), noted where it can't. Read from its code (CodeIndex), where it was a list of names (decision #720).
    /// </summary>
    internal static bool DrawReactive(Type type) => CodeIndex.Does(type, Array.Empty<string>(), DrawHooks);

    private static readonly string[] DrawHooks = { nameof(Sim.HookName.AfterCardDrawn), nameof(Sim.HookName.AfterCardDrawnEarly) };

    /// <summary>
    /// A draw reaction the simulator doesn't follow (DrawReactive, and no model of its class: read from its code or hand-written): what it draws or plays
    /// isn't in the play's predicted draws, so a shuffle it may have caused excuses the shuffle check (decision #720). One the simulator follows (Pagestorm's
    /// and Iteration's draws, Hellraiser's auto-play: read from their code) is in the prediction's draws and shuffles, every outcome of the draw order a branch,
    /// so the shuffle check holds it, unless something in the play's simulation went unmodelled (an auto-play it couldn't build, a draw it couldn't read).
    /// </summary>
    internal static bool DrawReactiveUnfollowed(Type type) => DrawReactive(type) && Sim.SimModels.Get(type.Name) == null;

    /// <summary>An issue about the tabs the card's simulations gave (procs that fired or didn't, their block and damage).</summary>
    internal static bool SimDependent(string issue) =>
        issue.StartsWith("no tab:", StringComparison.Ordinal) || issue.StartsWith("didn't fire:", StringComparison.Ordinal)
        || issue.StartsWith("block:", StringComparison.Ordinal) || issue.StartsWith("damage to enemies:", StringComparison.Ordinal)
        || issue.StartsWith("damage to you:", StringComparison.Ordinal) || issue.StartsWith("lethal:", StringComparison.Ordinal)
        || SimTabSources.Value.Any(issue.Contains);

    /// <summary>The aim the play took (its simulation key), when its simulations were complete and fully modelled; null otherwise.</summary>
    private static int? CheckedAim(Window window)
    {
        if (window.Prediction is not { Sim: { } sim } prediction || prediction.SimIncomplete || prediction.SimPending || prediction.Unmodelled.Count > 0) return null;
        return sim.AimFor(window.Target);
    }

    /// <summary>
    /// Whether some outcome of the play set this source off (a roll decided it): true or false when the simulator models
    /// it with a tab and the play's simulations were complete; null when that can't be told (then the old excuses stand).
    /// </summary>
    private static bool? SimHadIt(Window window, AbstractModel model)
    {
        if (CheckedAim(window) is not { } aim || window.Prediction?.FiresAnyByAim?.TryGetValue(aim, out var any) != true) return null;
        if (SimModels.Get(SimReaders.ModelName(model))?.Tab == null) return null;
        return any!.Contains(model.GetType());
    }

    /// <summary>
    /// A damage source's firing with no tab that needs none (decision #640): no damage of no card landed on an enemy (none left to hit: the last one dead
    /// and kept in the fight), and the play's simulation flashed it too, so it had nothing to deal there either.
    /// </summary>
    internal static bool FiredWithNothingToHit(TabKind? tab, bool damageLanded, bool? simulationFlashed) =>
        tab == TabKind.Damage && !damageLanded && simulationFlashed == true;

    /// <summary>What the play check makes of a source that fired with no tab in a play held to the cards it auto-played (decision #738).</summary>
    internal enum HeldFiring
    {
        /// <summary>No outcome of the simulation held to them set it off: a missing tab, reported.</summary>
        Reported,
        /// <summary>Some outcomes did, not every one: a roll inside their plays (a random target, a draw) decided it, excused.</summary>
        RollDecided,
        /// <summary>Whether any did can't be told (no tab the simulator gives, or no outcome at the target played at): not checked, counted.</summary>
        Unchecked,
    }

    /// <summary>
    /// A source that fired with no tab where the play's prediction was held to the cards it auto-played (decision #738): which cards played is no roll
    /// there, so it's excused only where some outcome left set it off (<paramref name="someOutcomeSetItOff"/>, SimHadIt), and reported where none did.
    /// </summary>
    internal static HeldFiring FiredWithAutoPlaysHeld(bool? someOutcomeSetItOff) => someOutcomeSetItOff switch
    {
        false => HeldFiring.Reported,
        true => HeldFiring.RollDecided,
        null => HeldFiring.Unchecked,
    };

    /// <summary>
    /// A draw stopper's firing with no tab that needs none (No Draw: decision #710): its simulation at the target played at stopped a draw in some outcomes
    /// but not every one (<paramref name="stoppedAtTarget"/>: the least and most it logged there), so its plain tab rightly didn't show. One every outcome
    /// stopped had a tab due; one none stopped is a draw the simulation missed.
    /// </summary>
    internal static bool StoppedADrawByARoll((int Least, int Most)? stoppedAtTarget) => stoppedAtTarget is { Least: 0, Most: > 0 };

    /// <summary>
    /// StoppedADrawByARoll held to each part of the play the source flashed in (decision #721): a play with a hand choice's pick auto-played after it
    /// (Decisions, Decisions: CardPrediction.Then) is two predictions, the card's own before the pick (<paramref name="before"/>) and the pick's
    /// (<paramref name="own"/>, worked out from the board the choice left). A flash once the pick's play began (<paramref name="flashesAt"/> past
    /// <paramref name="pickFrom"/>, the history index of its first play) is held to the pick's outcome alone, one before it to the card's own, so a draw
    /// a roll stopped in one part never excuses a stop the other part's simulation didn't have. With no pick, every flash is the play's own.
    /// </summary>
    internal static bool StoppedADrawByARoll(IReadOnlyCollection<int> flashesAt, int? pickFrom, (int Least, int Most)? own, (int Least, int Most)? before)
    {
        if (flashesAt.Count == 0) return false;
        if (pickFrom is not { } from) return StoppedADrawByARoll(own);
        var inThePick = flashesAt.Any(flashedAt => flashedAt > from);
        var beforeThePick = flashesAt.Any(flashedAt => flashedAt <= from);
        return (!inThePick || StoppedADrawByARoll(own)) && (!beforeThePick || StoppedADrawByARoll(before));
    }

    /// <summary>
    /// Sources whose tabs come from the outcome simulator (missing while its run was pending): asked the first time a play is checked, never as
    /// the class starts. A static initializer runs on the play check's first frame, on the main menu as the game starts, and asking the models
    /// there waits for their read on the game's thread (a dev review: 1.4 s on one frame at launch).
    /// </summary>
    private static readonly Lazy<HashSet<string>> SimTabSources = new(() =>
        SimModels.Names.Where(name => SimModels.Get(name) is { } model && (model.Tab != null || model.JudgedOnOutcome)).ToHashSet());


    /// <summary>
    /// A relic or power that reacts to a death or a hit dealt (its class overrides AfterDeath or AfterDamageGiven: Gremlin Horn, Compost, Mighty Wings), which
    /// a random kill can set off; read from its code (CodeIndex), where it was a list of names (decision #717).
    /// </summary>
    internal static bool KillReactive(Type type) => CodeIndex.Does(type, Array.Empty<string>(), KillHooks);

    private static readonly string[] KillHooks = { nameof(HookName.AfterDeath), nameof(HookName.AfterDamageGiven) };

    /// <summary>
    /// A relic or power that reacts to damage its owner takes or HP they lose (its class overrides AfterDamageReceived, AfterCurrentHpChanged or an
    /// AfterModifyingHpLost hook: Tungsten Rod, Self-Forming Clay, Red Skull, Rupture...), which an enemy's Thorns hitting you back after a random hit can
    /// set off; read from its code (CodeIndex), where it was a list of names (decision #717).
    /// </summary>
    internal static bool HpLossReactive(Type type) => CodeIndex.Does(type, Array.Empty<string>(), HpLossHooks);

    private static readonly string[] HpLossHooks =
    {
        nameof(HookName.AfterDamageReceived), nameof(HookName.AfterCurrentHpChanged), nameof(HookName.AfterModifyingHpLostBeforeOsty),
        nameof(HookName.AfterModifyingHpLostAfterOsty),
    };

    /// <summary>
    /// Your powers that act only on teammates when you play (Covering Fire: their block on your shots): simulated, with no
    /// tab by design (a teammate-only effect: what they get shows on their Incoming Damage), so their flash isn't a missing rule.
    /// </summary>
    private static readonly HashSet<string> TeammateOnly = new() { nameof(CoveringFirePower) };

    /// <summary>
    /// Your powers whose flash only changes a card for a later play, so nothing happens in this one (no tab by design: the coverage
    /// ledger's "ignore"). Show Off: an enemy's death raises the Show Off card's Aim and the power goes (ShowOffPower.AfterDeath →
    /// ShowOff.IncreaseAim).
    /// </summary>
    private static readonly HashSet<string> LaterPlayOnly = new() { nameof(ShowOffPower) };

    /// <summary>
    /// Your powers a card play uses up whatever the card costs (BeforeCardPlayed): Free Attack, Free Skill and Free Power make
    /// your next card (Attack, Skill, Power) from hand free and go, and the costs they lowered go back up. The free-card check
    /// compares their charges with the "free:" tabs.
    /// </summary>
    private static readonly HashSet<string> SpentByAnyPlay = new(SpireQoL.Procs.FreeCards.Powers);

    /// <summary>
    /// Your powers an attack uses up (BeforeAttack marks the command, AfterAttack spends it: Vigor, Gigantification), read from their code (their
    /// AfterAttack takes their own stacks: ModelSpec.SpentByAnAttack). One a card's play count spends (One-Two Punch) is the play-count check's.
    /// </summary>
    internal static bool SpentByAttack(string type) => SimModels.Get(type) is ReadModel { Spec: var spec } && spec.SpentByAnAttack();

    /// <summary>Your stats a source that changes powers can take away (Tender: 1 Strength and Dexterity per card).</summary>
    private static readonly HashSet<string> Stats = new() { nameof(StrengthPower), nameof(DexterityPower), nameof(FocusPower) };

    /// <summary>
    /// What a trigger tab's source can add beyond the card itself (for the budget check), from its class's own code (CodeIndex: the commands it
    /// calls, the hooks it overrides). A source the simulator models has every card event and channel it makes in the play's own counts (its
    /// simulation's log: SimKeys.PlayEvent, PlayOrbChanneled), so it explains none of those; it explains the powers it applies or changes (the
    /// power check holds a play to the card's own powers) and the summons it makes (the summon check to the card's own Summon). A source the
    /// simulator doesn't model explains everything its code does; one whose code plays cards (CardCmd.AutoPlay, CardPileCmd.AutoPlayFromDrawPile:
    /// Lost Lute, Imitation Learning) explains whatever they do.
    /// </summary>
    internal static IReadOnlyCollection<Effect> EffectsOf(string source) => SourceEffects.GetOrAdd(source, name =>
    {
        if (ModelTypeNamed(name) is not { } type) return Array.Empty<Effect>();
        if (CodeIndex.Does(type, AutoPlays, Array.Empty<string>())) return Enum.GetValues<Effect>();
        var coded = EffectCode.Where(effect => CodeIndex.Does(type, effect.Calls, effect.Hooks)).Select(effect => effect.Effect);
        if (SimModels.Has(name)) coded = coded.Where(effect => effect is Effect.Power or Effect.Summon);
        return coded.ToArray();
    });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyCollection<Effect>> SourceEffects = new(StringComparer.Ordinal);

    /// <summary>The game's commands that play cards: a source calling one does what the cards it plays do.</summary>
    private static readonly string[] AutoPlays = { "CardCmd.AutoPlay", "CardPileCmd.AutoPlayFromDrawPile" };

    /// <summary>The game's commands (and hooks) each effect comes from.</summary>
    private static readonly (Effect Effect, string[] Calls, string[] Hooks)[] EffectCode =
    {
        (Effect.Draw, new[] { "CardPileCmd.Draw" }, Array.Empty<string>()),
        (Effect.Exhaust, new[] { "CardCmd.Exhaust" }, Array.Empty<string>()),
        (Effect.Discard, new[] { "CardCmd.Discard*" }, Array.Empty<string>()),
        (Effect.Generate, new[] { "CardPileCmd.AddGenerated*", "CardPileCmd.AddToCombat*" }, Array.Empty<string>()),
        (Effect.Orb, new[] { "OrbCmd.Channel*" }, Array.Empty<string>()),
        (Effect.Summon, new[] { "OstyCmd.Summon" }, Array.Empty<string>()),
        (Effect.Power, new[] { "PowerCmd.Apply*", "PowerCmd.ModifyAmount" }, new[] { "ModifyPowerAmountGiven", "ModifyPowerAmountGivenMultiplicative", "ModifyPowerAmountReceived" }),
    };

    /// <summary>The game's power or relic class with this name.</summary>
    private static Type? ModelTypeNamed(string name) => PowerTypeNamed(name) ?? typeof(Kunai).Assembly.GetType(typeof(Kunai).Namespace + "." + name);

    private CombatHistory? _history;
    private readonly HashSet<AbstractModel> _subscribed = new(ReferenceEqualityComparer.Instance);

    // Per-combat tallies for the summary line.
    private int _checked;
    private int _fromHand; // plays checked against the tabs last shown in hand (the prediction couldn't be rebuilt)
    private int _interleaved; // plays whose snapshot checks were logged only: another action ran during their choice
    private int _matched;
    private readonly Dictionary<string, int> _issueCounts = new();
    /// <summary>Decision #92: checks skipped, by reason (rule 1), and what the played card's simulations didn't model (rule 2).</summary>
    private readonly Dictionary<string, int> _skipCounts = new(), _gapCounts = new(), _boardCountCounts = new();

    // Every play this turn (card, its tabs, result), sent with each report: the turn is the unit
    // that explains most mismatches (counters, "first this turn" relics, queued plays).
    private readonly List<string> _turnPlays = new();
    private int _turnPlaysTurn = -1;

    private static string Range(int min, int max) => min == max ? $"{min}" : $"{min}–{max}";

    private static readonly Dictionary<Type, HashSet<Type>> AppliedInCode = new();

    /// <summary>
    /// Power types a card class applies in its own code: the T of every PowerCmd.Apply&lt;T&gt; call
    /// in its methods, including async ones (their state machines' MoveNext). Read once per class
    /// from the compiled code, so new and changed cards are covered without a table.
    /// </summary>
    internal static HashSet<Type> PowersAppliedInCode(Type cardType)
    {
        if (AppliedInCode.TryGetValue(cardType, out var cached)) return cached;
        var set = new HashSet<Type>();
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        // Every nested type, at any depth: a local async function (Blossom Shot's ActionToPerform) lives in a
        // closure class with its own state machine inside it.
        var methods = cardType.GetMethods(all).Cast<MethodBase>()
            .Concat(CardCoverage.NestedTypes(cardType).SelectMany(type => type.GetMethods(all)));
        foreach (var method in methods)
        {
            try
            {
                foreach (var ins in SpireQoL.Diagnostics.GameCode.Instructions(method))
                {
                    if (ins.operand is MethodInfo { IsGenericMethod: true, Name: "Apply" } otherMethod && otherMethod.DeclaringType?.Name == "PowerCmd")
                        set.Add(otherMethod.GetGenericArguments()[0]);
                }
            }
            catch
            {
                // a method we can't read: its powers stay "foreign"
            }
        }
        AppliedInCode[cardType] = set;
        return set;
    }

    /// <summary>
    /// The powers the play's simulation changed at the target it was played at (SimOutcome.PlayPowersChanged, decision #479), the card's own play before
    /// it added (Then): what explains a power's change in the game beside the card's code. Null where it has no finished outcome there.
    /// </summary>
    private static IReadOnlyCollection<string>? SimulatedPowerChanges(CardPrediction? prediction, Creature? target)
    {
        if (prediction?.OutcomeAt(target) is not { } outcome) return null;
        if (prediction.Before is not { } before) return outcome.PlayPowersChanged;
        return SimulatedPowerChanges(before, target: null) is { } earlier ? outcome.PlayPowersChanged.Union(earlier).ToList() : null;
    }

    private static HashSet<Type> OwnPowerTypes(CardModel card)
    {
        var set = new HashSet<Type>(PowersAppliedInCode(card.GetType()));
        foreach (var dynamicVar in card.DynamicVars.Values)
        {
            var type = dynamicVar.GetType();
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(MegaCrit.Sts2.Core.Localization.DynamicVars.PowerVar<>))
                set.Add(type.GetGenericArguments()[0]);
        }
        // The powers a play changes outside PowerCmd.Apply in its code (a shot Impales its target and spends Aim, attacks count Impaled down, block
        // cards spend Stretch) are its simulation's (SimulatedPowerChanges, decision #479), not its code's.
        // A temporary stat power applies the stat itself (its BeforeApplied's PowerCmd.Apply<StrengthPower>, read from its code: decision #620):
        // Dark Shackles' -9 Strength, Hotfix's Focus, Cho Barbs' Thorns.
        foreach (var type in set.ToList())
            if (Sim.SimAdapter.TemporaryStatTypeOf(type) is { } stat) set.Add(stat);
        return set;
    }

    private static string SafePotion(PotionUsedEntry potionUsedEntry)
    {
        try { return potionUsedEntry.Potion.GetType().Name; } catch { return "a potion"; }
    }

    private static string SafeTitle(CardModel card)
    {
        try { return card.Title; } catch { return card.GetType().Name; }
    }
}
