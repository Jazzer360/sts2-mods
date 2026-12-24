using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Combat.History.Entries;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Combat;
using SpireQoL.Sim;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Potions;
using SpireQoL.Cards;
using Sts2Mods.Core.Features;
using Sts2Mods.Core.Game;
using Sts2Mods.Core.Ui;

namespace SpireQoL.Features;

/// <summary>
/// Potion Tags (docs/FEATURES.md "Potion Tags"): in fights, the on-card tag's design hanging under each potion in the top
/// bar, point down like a banner, with the icon of a relic that drinking that potion sets off. Keys "potion:&lt;Relic&gt;".
///  - A relic of yours whose code listens to a potion's use (Hook.BeforePotionUsed, AfterPotionUsed: Reptile Trinket, Belt Buckle), where the
///    potion's simulated use shows it acting (decision #318: Sim/PotionTabs, from the use's log as a card's proc tabs are): the use alone searched
///    on a worker (SimSearch.PlayOnly, decision #107) once per potion, aim and board, never per frame.
///  - A relic whose bonus the use can give up (PotionTabs.JudgedOnTheUse: Red Skull, a heal past its threshold taking its Strength back, decision
///    #432): crossed where some outcome of the same use gives it up.
///  - White Beast Statue: every potion while your slots are full (a potion reward comes after every fight:
///    ShouldForcePotionReward; with no room it's lost): outside the fight, so not the use's.
///  - Hand full (decision #584, the owner's request): crossed, the discard pile's icon, on a potion whose code gives cards to a hand
///    (SimAdapter.GivesCardsToAHand) where some outcome of its use turns one away to your discard pile (CardPileCmd.Add into a full hand:
///    PotionTabs.HandFull), with how many you don't get as a negative number where some fit (the most likely count), the cross alone where none do.
/// The tabs are copies of a hand card's enchantment tab (the same art as the card tabs). Check: after you drink a potion, which of those
/// relics flashed (the game showing it acted) against the tabs it had; a relic judged on the use against the flashes its simulated use makes; the
/// cards that went to your discard pile from a full hand during its use (CardPile.CardAdded while the hand holds CardPile.MaxCardsInHand) against
/// the counts its outcomes give.
/// </summary>
public sealed class PotionTabsFeature : IFeature, IFrameFeature
{
    private const string TabName = "SpireQoL_PotionTab";
    private const float TabOverlap = 0.2f; // fraction of the tag length tucked under the potion
    private const float IconScale = 0.85f;
    private static readonly Color SlashColor = new(1f, 0.15f, 0.1f, 0.95f);

    private readonly QolContext _ctx;
    /// <summary>A copy of a card's enchantment tab, kept to make potion tabs from (null until a card is seen).</summary>
    private Control? _proto;
    private readonly Dictionary<ulong, List<Control>> _tabs = new();
    /// <summary>
    /// Each potion's tabs on the last frame it was on the belt (the check reads them once it's drunk). Kept after it leaves the
    /// belt: it does before the game logs it as used. Cleared out of combat.
    /// </summary>
    private readonly Dictionary<PotionModel, List<string>> _last = new(ReferenceEqualityComparer.Instance);
    private int _historySeen = -1;
    /// <summary>The potions drunk whose tags wait to be compared.</summary>
    private readonly PotionChecks _checks = new();

    /// <summary>The crossed tag's key (decision #584): cards its use gives that a full hand turns away to your discard pile.</summary>
    internal const string HandFullKey = "potion:HandFull";

    /// <summary>A tag under a potion: its key, its icon, crossed or not, and its number (null: none).</summary>
    private readonly record struct PotionTab(string Key, Godot.Texture2D? Icon, bool Crossed, int? Number = null);

    /// <summary>
    /// Each potion's hand-full outcome on the last frame it was on the belt (PotionTabs.HandFull, its finished use's), for the check once it's drunk.
    /// Cleared out of combat.
    /// </summary>
    private readonly Dictionary<PotionModel, HandFullOutcome> _lastHandFull = new(ReferenceEqualityComparer.Instance);

    // The check's count of cards a full hand turned away (decision #584): each card that entered your discard pile while your hand held its most
    // (CardPile.MaxCardsInHand: CardPileCmd.Add's isFullHandAdd), but for one leaving your play pile (a played card going to its pile). The count
    // as each potion of yours left the belt to be used (Player.UsedPotionRemoved: PotionModel.RemoveBeforeUse), and the game's log's length then.
    private int _turnedAway;
    private MegaCrit.Sts2.Core.Models.CardModel? _fromPlay;
    // With it, the use searched for its tags then (null where none was), for a potion drunk before that search was done: the check works it out then; and
    // your relics' flashes, where the potion before it ends (PotionChecks).
    private readonly Dictionary<PotionModel, (int TurnedAway, int History, Use? Use, Dictionary<RelicModel, int> Flashes)> _useStarts = new(ReferenceEqualityComparer.Instance);
    private MegaCrit.Sts2.Core.Entities.Players.Player? _watched;
    private MegaCrit.Sts2.Core.Entities.Players.PlayerCombatState? _watchedFight;
    private MegaCrit.Sts2.Core.Entities.Cards.CardPile? _handPile, _discardPile, _playPile;

    /// <summary>
    /// Each potion's simulated use's flashes of the relics judged on it, on the last frame it was on the belt (PotionTabs.Flashes): what the check holds
    /// those relics to once it's drunk. Cleared out of combat.
    /// </summary>
    private readonly Dictionary<PotionModel, Dictionary<string, (bool Every, bool Any)>> _lastExpected = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// A relic's flashes this fight (RelicModel.Flashed), and as of last frame: the baseline for a potion drunk since (its relic may already have
    /// flashed by the frame the game's log shows the potion used). A class, so a frame updates it in place.
    /// </summary>
    private sealed class FlashCount
    {
        public int Now;
        public int LastFrame;
    }

    /// <summary>Your relics that listen to a potion's use (PotionTabs.ListensToPotions), each with its flashes, subscribed while in a fight.</summary>
    private readonly Dictionary<RelicModel, FlashCount> _flashes = new(ReferenceEqualityComparer.Instance);

    /// <summary>A potion's use searched for its tags: the board's key and the aim it was built for, its search, and the start and use it searches.</summary>
    private sealed record Use(long StateKey, int Aim, SimJob Job, SimState Start, SimPlay Play);

    private readonly Dictionary<PotionModel, Use> _uses = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The tags the feature decides on the board, not from a potion's use (outside the fight: White Beast Statue's potion reward with your slots
    /// full): the catalog check holds the potion rows to these and to the relics listening to a potion's use (decision #318).
    /// </summary>
    internal static readonly IReadOnlySet<string> BoardRules = new HashSet<string>(StringComparer.Ordinal) { nameof(WhiteBeastStatue) };

    public PotionTabsFeature(QolContext ctx) => _ctx = ctx;

    public string Id => "potion-tabs";
    public string DisplayName => "Potion Tags";
    public bool EnabledByDefault => true;

    public void Apply(Harmony harmony)
    {
        // Frame-driven; no patches.
    }

    public void Attach(OverlayHost host)
    {
    }

    /// <summary>The potion slots (NPotionContainer.Holders): beta only (decision #163).</summary>
    [BetaOnly, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static IReadOnlyList<NPotionHolder> HoldersOf(NPotionContainer container) => container.Holders;

    private static readonly Func<NPotionContainer, IReadOnlyList<NPotionHolder>>? Holders = BetaOnly.Gate<Func<NPotionContainer, IReadOnlyList<NPotionHolder>>>(HoldersOf);

    /// <summary>Main's potion slots: its private list (main has no Holders).</summary>
    private static readonly System.Reflection.FieldInfo? MainHoldersField = ReflectedMembers.PotionHolders.Field();

    /// <summary>What the tabs were last drawn for (OnFrame): drawn again only when it changes.</summary>
    private int _drawnFor;

    public void OnFrame(OverlayHost host)
    {
        var me = Sts2State.Me;
        // Only in a fight, where there's a hand to copy from: looking every frame before the first fight made garbage on the menu.
        if (_proto == null && Sts2State.InCombat) TakeProto();
        Check(me);
        // The same potions in the same slots, the same board (settings among it) and container as last frame: the tabs stand as drawn.
        var drawnFor = new HashCode();
        drawnFor.Add(host.HideAll);
        drawnFor.Add(Sts2State.InCombat);
        drawnFor.Add(NRun.Instance?.GlobalUi?.TopBar?.PotionContainer is { } shownContainer && GodotObject.IsInstanceValid(shownContainer) ? shownContainer.GetInstanceId() : 0);
        if (me != null)
        {
            if (Sts2State.Combat is { } combat) drawnFor.Add(SpireQoL.Combat.BoardProbe.Hash(me, combat));
            var slots = me.PotionSlots;
            for (var i = 0; i < slots.Count; i++) drawnFor.Add(slots[i] == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(slots[i]));
        }
        // A use's search finishing draws its tags (each is started on a board change, never per frame).
        foreach (var use in _uses.Values) drawnFor.Add(use.Job.Finished);
        if (drawnFor.ToHashCode() == _drawnFor) return;
        _drawnFor = drawnFor.ToHashCode();
        Draw(me, host);
    }

    /// <summary>Every holder's tabs, drawn again: only when the potions, the slots or the board changed (its own method: decision #177).</summary>
    private void Draw(MegaCrit.Sts2.Core.Entities.Players.Player? me, OverlayHost host)
    {
        // Read only when drawing: the holders' list is made fresh on each read.
        var holders = NRun.Instance?.GlobalUi?.TopBar?.PotionContainer is { } container
            ? Holders?.Invoke(container) ?? MainHoldersField?.GetValue(container) as IReadOnlyList<NPotionHolder>
            : null;
        var seen = new HashSet<ulong>();
        var onBelt = new HashSet<PotionModel>(ReferenceEqualityComparer.Instance);
        // The board the uses are searched for (the forecast's StateKey), or null where none is (no relic listening, out of a fight).
        long? board = null;
        if (me != null && holders != null && Sts2State.InCombat && Sts2State.Combat is { } combat && !host.HideAll)
        {
            var full = !me.HasOpenPotionSlots;
            // Your relics whose code listens to a potion's use: what its simulated use's log can show acting (decision #318).
            var listening = new List<string>();
            foreach (var relic in me.Relics)
                if (SimModels.Loaded && SimModels.Get(SimReaders.ModelName(relic)) is { } model && PotionTabs.Tags(model))
                {
                    listening.Add(SimReaders.ModelName(relic));
                    if (!_flashes.ContainsKey(relic))
                    {
                        _flashes[relic] = new FlashCount();
                        relic.Flashed += OnRelicFlashed;
                    }
                }
            // The board the uses are searched from, read once, by the first potion whose use is searched (a relic listening, or its cards for your hand).
            TurnEndModel.ForecastStart? start = null;
            var begun = false;
            foreach (var holder in holders)
            {
                if (!GodotObject.IsInstanceValid(holder) || holder.Potion is not { } node || !GodotObject.IsInstanceValid(node)) continue;
                PotionModel? potion;
                try { potion = node.Model; } catch { continue; }
                onBelt.Add(potion);
                var givesCards = SimAdapter.GivesCardsToAHand(potion);
                if ((listening.Count > 0 || givesCards) && !begun)
                {
                    begun = true;
                    start = TurnEndModel.Begin();
                }
                var used = start != null && (listening.Count > 0 || givesCards) ? UseOf(potion, me, combat, start) : null;
                var setOff = used is { } relicsUse && listening.Count > 0 ? PotionTabs.SetOff(relicsUse.Start, relicsUse.Outcome, listening) : null;
                var specs = new List<PotionTab>();
                foreach (var relic in me.Relics)
                {
                    if (relic is WhiteBeastStatue)
                    {
                        if (full) specs.Add(new PotionTab("potion:" + relic.GetType().Name, IconOf(relic), Crossed: false));
                        continue;
                    }
                    if (setOff == null) continue;
                    var name = SimReaders.ModelName(relic);
                    foreach (var (model, crossed) in setOff)
                        if (model == name) specs.Add(new PotionTab("potion:" + relic.GetType().Name, IconOf(relic), crossed));
                }
                // Its cards a full hand turns away (decision #584): the hand its use gives them to (the player it's aimed at: you, unaimed).
                if (givesCards && used is { } handUse && PotionTabs.HandFull(handUse.Outcome, Who.IsPlayer(handUse.Aim) ? handUse.Aim : Who.You) is var handFull)
                {
                    _lastHandFull[potion] = handFull;
                    if (handFull.Shown != null) specs.Add(new PotionTab(HandFullKey, GameIcons.DiscardPile(), Crossed: true, handFull.Number));
                }
                else _lastHandFull.Remove(potion);
                _last[potion] = specs.Select(spec => spec.Key).ToList();
                if (_uses.TryGetValue(potion, out var searched) && searched.Job.Latest is { } use)
                    _lastExpected[potion] = listening.Where(name => SimModels.Get(name) is { } judged && PotionTabs.JudgedOnTheUse(judged))
                        .ToDictionary(name => name, name => PotionTabs.Flashes(use, name), StringComparer.Ordinal);
                var shown = specs.Where(spec => _ctx.Settings.TabEnabled(spec.Key) && (spec.Crossed ? _ctx.Settings.CrossedTabs : _ctx.Settings.PlainTabs)).ToList();
                seen.Add(holder.GetInstanceId());
                Show(holder, shown);
            }
            board = start?.StateKey;
        }
        // Holders no longer showing a potion (or out of combat): hide their tabs.
        foreach (var (id, tabs) in _tabs)
        {
            if (seen.Contains(id)) continue;
            foreach (var control in tabs) if (GodotObject.IsInstanceValid(control)) control.Visible = false;
        }
        // A potion no longer on your belt, or a use searched for another board (decision #532: kept for the board, never past it): its search isn't wanted.
        foreach (var potion in _uses.Keys.Where(potion => !onBelt.Contains(potion) || _uses[potion].StateKey != board).ToList())
        {
            _uses[potion].Job.Cancel();
            _uses.Remove(potion);
        }
    }

    /// <summary>
    /// The potion's use alone searched on a worker (SimJob, decisions #318, #584): started once for the potion, its aim and the board (a board change,
    /// never a frame), waited for out of the frame's shared budget on the first frame only; its start, its outcome and its aim, null until it's done.
    /// </summary>
    private (SimState Start, SimOutcome Outcome, int Aim)? UseOf(PotionModel potion, MegaCrit.Sts2.Core.Entities.Players.Player me, ICombatState combat,
        TurnEndModel.ForecastStart start)
    {
        // Its aim as the game would take it unaimed: an enemy you can hit for one aimed at an enemy (what sets these relics off doesn't depend on
        // which), else you when you're a valid target, else none.
        var target = potion.TargetType is MegaCrit.Sts2.Core.Entities.Cards.TargetType.AnyEnemy ? (combat.HittableEnemies.Count > 0 ? combat.HittableEnemies[0] : null)
            : potion.IsValidTarget(me.Creature) ? me.Creature : null;
        var aim = SimAdapter.AimOf(target, me, combat, start.Ids);
        if (!_uses.TryGetValue(potion, out var use) || use.StateKey != start.StateKey || use.Aim != aim)
        {
            use?.Job.Cancel();
            // A use that auto-plays your draw pile's top (Distilled Chaos) from its own read of the board, as its preview (decision #338).
            var own = SimAdapter.PlaysFromDrawPile(potion, aim) ? TurnEndModel.WithPileAutoPlays(start) ?? start : start;
            var play = SimAdapter.Potion(potion, me, combat, own.Ids, aim);
            _uses[potion] = use = new Use(start.StateKey, aim, SimJob.Start(SimSearch.PlayOnly(own.State, play), $"{potion.GetType().Name} (potion tags)"), own.State, play);
        }
        if (!use.Job.Waited) SimWait.Ready(use.Job);
        return use.Job.Latest is { } outcome ? (use.Start, outcome, use.Aim) : null;
    }

    /// <summary>A relic's icon (null where its art is missing).</summary>
    private static Godot.Texture2D? IconOf(RelicModel relic)
    {
        try { return relic.Icon; } catch { return null; }
    }

    private void OnRelicFlashed(RelicModel relic, IEnumerable<MegaCrit.Sts2.Core.Entities.Creatures.Creature> _)
    {
        if (_flashes.TryGetValue(relic, out var count)) count.Now++;
    }

    /// <summary>A copy of a hand card's enchantment tab (the card tabs' art), once.</summary>
    private readonly List<(MegaCrit.Sts2.Core.Nodes.Cards.NCard Node, MegaCrit.Sts2.Core.Models.CardModel Card)> _hand = new();

    private void TakeProto()
    {
        Sts2State.HandNodes(_hand);
        foreach (var (node, _) in _hand)
        {
            if (node.EnchantmentTab is { } control && GodotObject.IsInstanceValid(control))
            {
                _proto = (Control)control.Duplicate();
                return;
            }
        }
    }

    private void Show(NPotionHolder holder, List<PotionTab> specs)
    {
        var id = holder.GetInstanceId();
        if (!_tabs.TryGetValue(id, out var tabs)) _tabs[id] = tabs = new List<Control>();
        tabs.RemoveAll(control => !GodotObject.IsInstanceValid(control));
        while (tabs.Count < specs.Count && _proto != null) tabs.Add(MakeTab(holder));
        if (_proto == null) return;

        // The tab art is long along x and thin along y; turned a quarter turn counter-clockwise, its outer end (x = 0, the
        // point) hangs down and its inner end tucks under the potion. Sized to the potion slot.
        var size = _proto.Size;
        var natural = size.Y * _proto.Scale.Y;
        var fit = Math.Min(1f, holder.Size.X * 0.55f / Math.Max(1f, natural));
        var scale = _proto.Scale * fit;
        var tagW = size.Y * scale.Y;
        var tagH = size.X * scale.X;
        const float gap = 2f;
        var step = tagW + gap;
        var width = specs.Count * tagW + Math.Max(0, specs.Count - 1) * gap;
        if (width > holder.Size.X && specs.Count > 1)
        {
            step = Math.Max(0f, (holder.Size.X - tagW) / (specs.Count - 1));
            width = step * (specs.Count - 1) + tagW;
        }
        var left = (holder.Size.X - width) / 2f;
        var top = holder.Size.Y - tagH * TabOverlap; // the tucked end starts just above the slot's bottom edge

        for (var i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            tab.Visible = i < specs.Count;
            if (!tab.Visible) continue;
            var (_, tex, crossed, number) = specs[i];
            // Turning -90° about the top-left puts the visual box at y ∈ [-length, 0]: shift down by the length.
            tab.PivotOffset = Vector2.Zero;
            tab.Rotation = -Mathf.Pi / 2f;
            tab.Scale = scale;
            tab.Position = new Vector2(left + i * step, top + tagH);
            tab.Modulate = Colors.White;
            tab.SelfModulate = Colors.White;
            var label = tab.GetNodeOrNull<Label>(GodotNames.Path("Label"));
            if (label != null) label.Visible = false;
            if (tab.GetNodeOrNull<TextureRect>(GodotNames.Path("Icon")) is { } icon)
            {
                // Upright and centered in the part that hangs below the potion (x ∈ [0, length × (1 − overlap)]).
                var center = new Vector2(tab.Size.X * (1f - TabOverlap) / 2f, tab.Size.Y / 2f);
                icon.PivotOffset = icon.Size / 2f;
                icon.Rotation = Mathf.Pi / 2f;
                icon.Scale = new Vector2(IconScale, IconScale);
                icon.Position = center - icon.Size / 2f;
                icon.Texture = GameIcons.Valid(tex) ? tex : null;
                // A number (the hand-full tag's: decision #584) on the icon's lower-right corner, upright, as the card tags place theirs.
                if (label != null && number is { } shownNumber)
                {
                    label.Visible = true;
                    label.Text = shownNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    label.HorizontalAlignment = HorizontalAlignment.Center;
                    label.VerticalAlignment = VerticalAlignment.Center;
                    label.PivotOffset = label.Size / 2f;
                    label.Rotation = Mathf.Pi / 2f;
                    // In the tab's unrotated coordinates (turned -90°), screen-down is -x and screen-right is +y.
                    var half = icon.Size * IconScale / 2f;
                    label.Position = center + new Vector2(-half.Y * 0.8f, half.X * 0.8f) - label.Size / 2f;
                }
                icon.UseParentMaterial = false;
                icon.Modulate = crossed ? new Color(1, 1, 1, 0.8f) : Colors.White;
                if (icon.GetNodeOrNull<ColorRect>(GodotNames.Path("SpireQoL_Slash")) is { } slash)
                {
                    slash.Visible = crossed;
                    if (crossed) CardOverlayRenderer.LayoutSlash(slash, icon.Size);
                }
            }
        }
    }

    private Control MakeTab(NPotionHolder holder)
    {
        var tab = (Control)_proto!.Duplicate();
        tab.Name = GodotNames.Name(TabName);
        ClearUniqueNames(tab);
        tab.MouseFilter = Control.MouseFilterEnum.Ignore;
        if (tab.Material is ShaderMaterial shaderMaterial)
        {
            var own = (ShaderMaterial)shaderMaterial.Duplicate();
            own.SetShaderParameter(GodotNames.Name("h"), 0.25);
            own.SetShaderParameter(GodotNames.Name("s"), 0.4);
            own.SetShaderParameter(GodotNames.Name("v"), 0.6);
            tab.Material = own;
        }
        if (tab.GetNodeOrNull<TextureRect>(GodotNames.Path("Icon")) is { } icon)
        {
            icon.AddChild(new ColorRect { Name = GodotNames.Name("SpireQoL_Slash"), Color = SlashColor, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false });
        }
        holder.AddChild(tab);
        holder.MoveChild(tab, 0); // drawn first: the potion covers the tucked end
        return tab;
    }

    private static void ClearUniqueNames(Node node)
    {
        node.UniqueNameInOwner = false;
        foreach (var child in node.GetChildren()) ClearUniqueNames(child);
    }

    // ------------------------------------------------------------------ check

    /// <summary>
    /// A potion you drank (a new PotionUsedEntry of yours): a second later, which of your potion-listening relics flashed since the frame
    /// before (the game showing it acted) against the tabs it had on its last frame.
    /// </summary>
    private void Check(MegaCrit.Sts2.Core.Entities.Players.Player? me)
    {
        while (_checks.Due() is { } due) Compare(WithItsSearch(due));
        _checks.Wait();
        var entries = CombatManager.Instance?.History?.Entries;
        if (me == null || entries == null || !Sts2State.InCombat)
        {
            _historySeen = -1;
            _last.Clear();
            _lastExpected.Clear();
            _lastHandFull.Clear();
            _useStarts.Clear();
            if (_flashes.Count > 0)
            {
                foreach (var relic in _flashes.Keys) relic.Flashed -= OnRelicFlashed;
                _flashes.Clear();
            }
            Watch(null);
            return;
        }
        if (!ReferenceEquals(me, _watched) || !ReferenceEquals(me.PlayerCombatState, _watchedFight)) Watch(me);
        // The game's own list when it is one (it is): copying the whole fight's history every frame was garbage that grew all fight.
        var list = entries as IReadOnlyList<MegaCrit.Sts2.Core.Combat.History.CombatHistoryEntry> ?? entries.ToList();
        if (_historySeen < 0 || _historySeen > list.Count) _historySeen = list.Count;
        for (var i = _historySeen; i < list.Count; i++)
        {
            if (list[i] is not PotionUsedEntry used || used.Actor != me.Creature) continue;
            var tabs = _last.Remove(used.Potion, out var previous) ? previous : new List<string>();
            var expected = _lastExpected.Remove(used.Potion, out var simulated) ? simulated : null;
            var flashes = new Dictionary<RelicModel, int>(ReferenceEqualityComparer.Instance);
            foreach (var (relic, count) in _flashes) flashes[relic] = count.LastFrame;
            var handFull = _lastHandFull.Remove(used.Potion, out var predicted) ? predicted : null;
            int? turnedAway = null;
            string? handUnchecked = null;
            var skipped = false;
            SimJob? search = null;
            var searchAim = Who.You;
            if (_useStarts.Remove(used.Potion, out var began))
            {
                turnedAway = _turnedAway - began.TurnedAway;
                if (used.Target is { IsPlayer: true } target && target != me.Creature) handUnchecked = TeammateUnchecked;
                else
                {
                    skipped = SkippedItsCard(used.Potion, me, list, began.History, i);
                    if (handFull == null && began.Use is { } use && SimAdapter.GivesCardsToAHand(used.Potion))
                    {
                        // The use that search was given, its own finished search or it searched again on a worker: cancelled as the board changed.
                        search = use.Job.Finished ? use.Job : SimJob.Start(SimSearch.PlayOnly(use.Start, use.Play), $"{used.Potion.GetType().Name} (potion tags' check)");
                        searchAim = Who.IsPlayer(use.Aim) ? use.Aim : Who.You;
                    }
                }
            }
            else handUnchecked = "its use's start wasn't seen";
            // A potion whose use began since this one was logged, before this frame saw either: this one's flashes end there.
            Dictionary<RelicModel, int>? byTheNext = null;
            var nextBegan = int.MaxValue;
            foreach (var begun in _useStarts.Values)
                if (begun.History > i && begun.History < nextBegan) (nextBegan, byTheNext) = (begun.History, begun.Flashes);
            _checks.Add(new PotionChecks.Check(used.Potion, tabs, flashes, expected, turnedAway, handFull, handUnchecked, skipped, search, searchAim) { FlashesByTheNext = byTheNext });
        }
        _historySeen = list.Count;
        foreach (var count in _flashes.Values) count.LastFrame = count.Now;
    }

    /// <summary>
    /// Why a potion thrown at a teammate isn't compared: the cards it gives go to their hand, and a potion's cards for a teammate's hand aren't followed
    /// (SimAdapter.ActsOnCards: that use is `?`), so no outcome holds their discard pile; its tag is your own hand's (its use on you).
    /// </summary>
    internal const string TeammateUnchecked = "thrown at a teammate (a potion's cards for their hand aren't followed; its tag is your own hand's)";

    /// <summary>
    /// The hand-full outcome of a potion drunk before its tag's search was done (decision #584), from the search started as it was drunk (decision #901:
    /// on a worker): the tag's own board and aim, so the check holds the game to what the tag would have shown. Still running a second later, it's
    /// stopped and the count isn't checked.
    /// </summary>
    private static PotionChecks.Check WithItsSearch(PotionChecks.Check pending)
    {
        if (pending.HandFullSearch is not { } search) return pending;
        if (search.Ready.Exception?.GetBaseException() is { } failure)
        {
            Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Exception(failure, "potion-tabs");
            return pending with { HandFullUnchecked = "its use's search failed" };
        }
        if (search.Latest is { } outcome) return pending with { HandFull = PotionTabs.HandFull(outcome, pending.HandFullAim) };
        search.Cancel();
        return pending with { HandFullUnchecked = "its use was still being searched" };
    }

    /// <summary>
    /// A potion whose card you pick from cards offered and may skip (MadeCards.YouMaySkip, decision #408: Colorless, Attack, Skill, Power Potion) made no
    /// card during its use (no CardGeneratedEntry between the game's log as it left the belt and its PotionUsedEntry): you skipped it, your pick. Each such
    /// potion has one such pick, of one card, so no card made is every pick skipped.
    /// </summary>
    private static bool SkippedItsCard(PotionModel potion, MegaCrit.Sts2.Core.Entities.Players.Player me,
        IReadOnlyList<MegaCrit.Sts2.Core.Combat.History.CombatHistoryEntry> list, int from, int to)
    {
        if (!SpireQoL.Procs.Programs.MadeCards.Of(potion.GetType()).Any(SpireQoL.Procs.Programs.MadeCards.YouMaySkip)) return false;
        for (var i = Math.Max(0, from); i < to && i < list.Count; i++)
            if (list[i] is CardGeneratedEntry generated && (generated.Creator == me || generated.Card.Owner == me)) return false;
        return true;
    }

    /// <summary>
    /// Watches <paramref name="me"/>'s piles in this fight for the check's count of cards a full hand turns away, and their potions leaving the belt to be used;
    /// none for null (out of a fight). Again when the fight's piles change (a new PlayerCombatState each fight).
    /// </summary>
    private void Watch(MegaCrit.Sts2.Core.Entities.Players.Player? me)
    {
        if (_watched != null) _watched.UsedPotionRemoved -= OnPotionLeavesTheBelt;
        if (_discardPile != null) _discardPile.CardAdded -= OnDiscardAdded;
        if (_playPile != null) _playPile.CardRemoved -= OnPlayRemoved;
        _watched = null;
        _watchedFight = null;
        _handPile = _discardPile = _playPile = null;
        _fromPlay = null;
        if (me?.PlayerCombatState is not { } fight) return;
        _watched = me;
        _watchedFight = fight;
        _handPile = fight.Hand;
        _discardPile = fight.DiscardPile;
        _playPile = fight.PlayPile;
        me.UsedPotionRemoved += OnPotionLeavesTheBelt;
        _discardPile.CardAdded += OnDiscardAdded;
        _playPile.CardRemoved += OnPlayRemoved;
    }

    private void OnPotionLeavesTheBelt(PotionModel potion)
    {
        var flashes = new Dictionary<RelicModel, int>(ReferenceEqualityComparer.Instance);
        foreach (var (relic, count) in _flashes) flashes[relic] = count.Now;
        _checks.NextBegins(flashes);
        _useStarts[potion] = (_turnedAway, CombatManager.Instance?.History?.Entries is IReadOnlyCollection<MegaCrit.Sts2.Core.Combat.History.CombatHistoryEntry> entries ? entries.Count : 0,
            _uses.GetValueOrDefault(potion), flashes);
    }

    /// <summary>A card into your discard pile while your hand holds its most: CardPileCmd.Add turned it away from your hand (not a played card going to its pile).</summary>
    private void OnDiscardAdded(MegaCrit.Sts2.Core.Models.CardModel card)
    {
        if (ReferenceEquals(card, _fromPlay))
        {
            _fromPlay = null;
            return;
        }
        if (_handPile != null && _handPile.Cards.Count >= MegaCrit.Sts2.Core.Entities.Cards.CardPile.MaxCardsInHand) _turnedAway++;
    }

    private void OnPlayRemoved(MegaCrit.Sts2.Core.Models.CardModel card) => _fromPlay = card;

    private void Compare(PotionChecks.Check pending)
    {
        // The fight's state went back (decision #852): the tabs were shown on a board the restored fight doesn't continue.
        if (Diagnostics.FightRestore.WentBack)
        {
            Telemetry.Audits.Skipped(Telemetry.Audits.Potion, Diagnostics.FightRestore.Reason, pending.Potion.GetType().Name);
            return;
        }
        var problems = new List<(string Key, string Text)>();
        foreach (var relic in pending.Flashes.Keys)
        {
            if (!_flashes.TryGetValue(relic, out var count)) continue;
            var name = relic.GetType().Name;
            var flashed = pending.Flashed(relic, count.Now);
            // A relic judged on the use (Red Skull, decision #432): held to the flashes its simulated use makes, either way (its Strength given or taken back).
            if (pending.Expected?.TryGetValue(SimReaders.ModelName(relic), out var simulated) == true)
            {
                if (flashed && !simulated.Any) problems.Add((name, $"{name}: flashed, no outcome of its use makes it (tab {(pending.Tabs.Contains("potion:" + name) ? "shown" : "not shown")})"));
                else if (!flashed && simulated.Every) problems.Add((name, $"{name}: didn't flash, every outcome of its use makes it (tab {(pending.Tabs.Contains("potion:" + name) ? "shown" : "not shown")})"));
                continue;
            }
            // One with no simulated use to hold it to (drunk before its search was done): nothing to tell.
            if (SimModels.Get(SimReaders.ModelName(relic)) is { } judged && PotionTabs.JudgedOnTheUse(judged)) continue;
            var predicted = pending.Tabs.Contains("potion:" + name);
            if (flashed != predicted) problems.Add((name, $"{name}: {(flashed ? "flashed" : "didn't flash")}, tab {(predicted ? "shown" : "not shown")}"));
        }
        var handNote = HandFullProblem(pending, problems);
        var what = $"potion {pending.Potion.GetType().Name}: tabs [{string.Join(", ", pending.Tabs)}]{handNote}";
        ModEntry.Log.Detail($"[audit] [potion] {what}{(problems.Count == 0 ? ", matched" : "; " + string.Join("; ", problems.Select(problem => problem.Text)))}");
        Telemetry.Audits.Done(Telemetry.Audits.Potion, problems.Count == 0, problems.Count == 0 ? pending.Potion.GetType().Name : problems[0].Key);
        if (problems.Count > 0)
        {
            Sts2Mods.Core.Diagnostics.ErrorReporter.Instance?.Mismatch("potion", $"Potion tabs were wrong: {string.Join(", ", problems.Select(problem => problem.Key))}",
                new[] { "potion-tabs" }.Concat(problems.Select(problem => problem.Key)), what + "\n" + string.Join("\n", problems.Select(problem => problem.Text)));
        }
    }

    /// <summary>
    /// The hand-full tag's check (decision #584): the cards a full hand turned away to your discard pile during the use against the counts its outcomes give
    /// (HandFullOutcome.Allows), a difference added to <paramref name="problems"/>; for a potion whose code gives no cards to a hand, any card turned away
    /// (a tag it couldn't have). What the log line adds about it.
    /// </summary>
    private static string HandFullProblem(PotionChecks.Check pending, List<(string Key, string Text)> problems)
    {
        const string key = "HandFull";
        var gives = SimAdapter.GivesCardsToAHand(pending.Potion);
        if (pending.HandFullUnchecked is { } why) return gives ? $", hand full not checked: {why}" : "";
        if (pending.TurnedAway is not { } turnedAway) return "";
        var shown = pending.Tabs.Contains(HandFullKey) ? "shown" : "not shown";
        if (pending.HandFull is { } predicted)
        {
            // You skipped the card it offered (decision #408, your pick): held to its outcome where you skip, the cards those picks make left out.
            if (pending.SkippedItsPick)
            {
                if (predicted.SkipNotFollowed) return $", hand full not checked: you skipped its pick, and what followed it read your hand's room ({turnedAway} turned away)";
                if (!predicted.AllowsSkipped(turnedAway))
                    problems.Add((key, $"hand full: {turnedAway} of its cards went to your discard pile with its pick skipped, its outcomes give {predicted.SkippedLeast}-{predicted.SkippedMost}{(predicted.Unknown ? " or more" : "")} (tab {shown})"));
                return $", hand full: {turnedAway} turned away, its pick skipped";
            }
            if (!predicted.Allows(turnedAway))
                problems.Add((key, $"hand full: {turnedAway} of its cards went to your discard pile, its outcomes give {predicted.Least}-{predicted.Most}{(predicted.Unknown ? " or more" : "")} (tab {shown})"));
            return $", hand full: {turnedAway} turned away";
        }
        if (!gives)
        {
            if (turnedAway > 0) problems.Add((key, $"hand full: {turnedAway} card(s) went to your discard pile from a full hand, and its code gives none to a hand (no tab)"));
            return "";
        }
        return $", hand full not checked: its use was never searched ({turnedAway} turned away)";
    }
}
