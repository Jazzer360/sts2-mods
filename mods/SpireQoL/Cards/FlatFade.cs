using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Cards;
using Sts2Mods.Core.Game;
using Sts2Mods.Core.Ui;

namespace SpireQoL.Cards;

/// <summary>
/// Ethereal translucency of a card as one picture (decision #113): a copy of the card (the game's card scene, the same model) is
/// drawn at full opacity into an image of its own (a SubViewport), once, and again only when the card shows something new; the
/// image is drawn in the card's container at the Ethereal opacity, where the card's own layers were, and those layers are made
/// invisible (alpha 0: the card stays where it is, so hovering, dragging and playing it are the game's own). The card's glow and
/// the mod's tab layers stay drawn. Fading the card's layers one by one let the art show through the frame; fading them as a
/// group in a CanvasGroup drew wrong in Godot (decisions #110 to #112). Nothing of the game's is moved or changed but the
/// alpha of the container's layers, put back on <see cref="Dispose"/>.
/// </summary>
internal sealed class FlatFade
{
    /// <summary>The image's resolution over the card's own size, so it stays sharp when the card is hovered and grows.</summary>
    private const float Res = 1.5f;
    /// <summary>Room around the card in the image (card units), for its shadow.</summary>
    private const float Margin = 40f;

    private static readonly FieldInfo? PreviewTarget = AccessTools.Field(typeof(NCard), "_previewTarget");
    private static PackedScene? _scene;
    private static readonly HashSet<string> LoggedMismatch = new();
    /// <summary>Images drawn this launch (each one a copy updated and drawn once): the dev log reports the count with each draw.</summary>
    private static int Redraws;

    private readonly NCard _live;
    private readonly Control _container;
    private readonly NCard _copy;
    private readonly SubViewport _view;
    private readonly TextureRect _image;
    private readonly List<(CanvasItem Node, float Alpha)> _hidden = new();
    private bool _placed;
    private int _signature;
    /// <summary>Dev mode looks anyway once a second when nothing it watches changed, and logs it if the card showed something new.</summary>
    private readonly SpireQoL.Combat.ReuseCheck _reuse = new("the Ethereal fade");
    /// <summary>When what it watches last changed, and the next look after it (0: none; Godot's ms clock).</summary>
    private ulong _changedAtMs, _nextLookMs;
    /// <summary>Looks after a change stop once they'd be this long after it (ms): the dev dashboard's steady watch settles in a second.</summary>
    private const ulong LookAfterChangeMs = 1000;
    private int _renderedFrames = -1; // frames since the last render was asked for (-1: none yet)
    private bool _verify;
    /// <summary>The glow left out where the card covers it (decision #127), once the image is drawn; null when its shader can't take it.</summary>
    private GlowMask? _glowMask;
    private bool _glowTried;

    private FlatFade(NCard live, Control container)
    {
        _live = live;
        _container = container;
        _scene ??= ResourceLoader.Load<PackedScene>("res://scenes/cards/card.tscn");
        _copy = _scene.Instantiate<NCard>();
        _copy.Model = live.Model;
        _copy.Scale = new Vector2(Res, Res);
        var size = (NCard.defaultSize + new Vector2(Margin, Margin) * 2) * Res;
        _view = new SubViewport
        {
            Name = GodotNames.Name("SpireQoL_FlatFadeView"),
            TransparentBg = true,
            Disable3D = true,
            Size = new Vector2I(Mathf.CeilToInt(size.X), Mathf.CeilToInt(size.Y)),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        _view.AddChild(_copy);
        _image = new TextureRect
        {
            Name = GodotNames.Name("SpireQoL_FlatFade"),
            Texture = _view.GetTexture(),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            Visible = false,
        };
        _image.AddChild(_view);
        container.AddChild(_image);
    }

    /// <summary>The flattened fade for this card, or null when it can't be made (the card then fades layer by layer).</summary>
    public static FlatFade? Create(NCard live, Control container)
    {
        if (live.Model == null) return null;
        try { return new FlatFade(live, container); }
        catch (Exception ex)
        {
            ModEntry.Log.Warn($"Ethereal: couldn't make a flattened copy of the card ({ex.Message}); fading its layers instead");
            return null;
        }
    }

    private int _probeLooked;

    public bool Valid => GodotObject.IsInstanceValid(_image) && GodotObject.IsInstanceValid(_copy);

    /// <summary>
    /// Every frame while the card is faded. <paramref name="keep"/>: the container's layers that stay drawn (the glow, the mod's);
    /// <paramref name="under"/>: those of them the image is drawn over (the glow, the tabs' layer).
    /// </summary>
    public void Update(float alpha, IReadOnlyList<Node?> keep, IReadOnlyList<Node?> under, CanvasItem? glow = null)
    {
        if (!_copy.IsNodeReady()) { HideLayers(alpha, keep, ready: false); return; }
        if (!_placed)
        {
            _placed = true;
            Quiet(_copy);
            _copy.CardHighlight.Visible = false; // the live card's own glow stays drawn
            if (_copy.GetNodeOrNull<CanvasItem>(GodotNames.Path("CardContainer/CardSparkles")) is { } sparkles) sparkles.Visible = false;
            // The card frame's top-left corner at the margin, wherever the scene puts its origin.
            if (_copy.GetNodeOrNull<Control>(GodotNames.Path("%Frame")) is { } frame)
                _copy.Position += new Vector2(Margin, Margin) * Res - frame.GetGlobalTransform().Origin;
            _signature = 0;
        }

        // Drawn again only when the card shows something new (cost, text, an upgrade, a target's numbers). Looked at only when what the
        // card's text is worked out from changes: the board (the probe), the creature it's aimed at and the pile it's shown in (the game
        // redraws the card's text on those). Each look reads every label's text from Godot, a new string each: a look every 15th frame
        // was the mod's largest garbage on a steady board (decision #177). Dev mode looks anyway once a second and logs a difference.
        var probe = Sts2State.Me is { } me && Sts2State.Combat is { } combat ? SpireQoL.Combat.BoardProbe.Hash(me, combat) : 0;
        var target = PreviewTarget?.GetValue(_live);
        var watched = HashCode.Combine(probe, target == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(target), _live.DisplayingPile);
        // The game can update a label a frame or two after the change that set it off: looked at again after about 50, 100, 200,
        // 400 and 800 ms, then left.
        var nowMs = Time.GetTicksMsec();
        var changed = _signature == 0 || watched != _probeLooked;
        var lookAgain = !changed && _nextLookMs != 0 && nowMs >= _nextLookMs;
        if (changed) (_changedAtMs, _nextLookMs) = (nowMs, nowMs + 50);
        else if (lookAgain) _nextLookMs = 2 * (nowMs - _changedAtMs) <= LookAfterChangeMs ? _changedAtMs + 2 * (nowMs - _changedAtMs) : 0;
        var reuse = changed || lookAgain ? SpireQoL.Combat.FrameReuse.WorkOut : _reuse.Decide(unchanged: true);
        if (reuse != SpireQoL.Combat.FrameReuse.Reuse)
        {
            _probeLooked = watched;
            var now = Signature(_container, keep);
            if (reuse == SpireQoL.Combat.FrameReuse.WorkOutAndCheck) _reuse.Compare(now == _signature, "the card showed something new while its board, target and pile didn't change");
            if (now != _signature)
            {
                var start = Time.GetTicksUsec();
                Sync();
                Redraws++;
                if (ModEntry.DevMode)
                    ModEntry.Log.Detail($"[perf] ethereal fade: drew {_live.Model?.GetType().Name ?? "?"} " +
                        $"({(Time.GetTicksUsec() - start) / 1000.0:0.00} ms to update the copy; {Redraws} drawn this launch)");
                _signature = now;
                _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
                _renderedFrames = 0;
                _verify = ModEntry.DevMode;
            }
        }
        if (_renderedFrames >= 0 && _renderedFrames < 2) _renderedFrames++;
        var ready = _renderedFrames >= 2; // asked for last frame, drawn at its end

        if (ready && _verify)
        {
            _verify = false;
            Verify(keep);
        }

        // The image in the container's own coordinates: the copy's container drawn into the image, mapped back.
        if (_copy.Body is { } body)
        {
            var back = body.GetGlobalTransform().AffineInverse();
            _image.Position = back.Origin;
            _image.Rotation = back.Rotation;
            _image.Scale = back.Scale;
            _image.Size = _view.Size;
        }
        var over = -1;
        for (var i = 0; i < under.Count; i++)
            if (under[i] is { } node && GodotObject.IsInstanceValid(node) && node.GetParent() == _container) over = Math.Max(over, node.GetIndex());
        if (_image.GetIndex() != over + 1) _container.MoveChild(_image, Math.Min(over + 1, _container.GetChildCount() - 1));
        var color = _image.Modulate;
        color.A = alpha;
        _image.Modulate = color;
        _image.Visible = ready;
        HideLayers(alpha, keep, ready);
        if (ready && glow != null)
        {
            if (!_glowTried) { _glowTried = true; _glowMask = GlowMask.Create(glow); }
            _glowMask?.Update(_image, _image.Texture);
        }
    }

    /// <summary>The card's own layers: invisible once the image is drawn, faded layer by layer until then.</summary>
    private void HideLayers(float alpha, IReadOnlyList<Node?> keep, bool ready)
    {
        for (var i = 0; i < _container.GetChildCount(); i++)
        {
            var child = _container.GetChild(i);
            if (child is not CanvasItem canvasItem || child == _image || Kept(keep, child)) continue;
            var hiddenIndex = -1;
            for (var j = 0; j < _hidden.Count && hiddenIndex < 0; j++)
                if (_hidden[j].Node == canvasItem) hiddenIndex = j;
            if (hiddenIndex < 0)
            {
                _hidden.Add((canvasItem, canvasItem.Modulate.A));
                hiddenIndex = _hidden.Count - 1;
            }
            var color = canvasItem.Modulate;
            color.A = ready ? 0f : _hidden[hiddenIndex].Alpha * alpha;
            canvasItem.Modulate = color;
        }
    }

    /// <summary>The copy shows what the card shows: the same model, pile and target, through the game's own UpdateVisuals.</summary>
    private void Sync()
    {
        if (_copy.Model != _live.Model) _copy.Model = _live.Model;
        if (PreviewTarget?.GetValue(_live) is Creature target) _copy.SetPreviewTarget(target);
        else _copy.SetPreviewTarget(null);
        _copy.UpdateVisuals(_live.DisplayingPile, CardPreviewMode.Normal);
    }

    /// <summary>Dev mode: the copy's visible text, textures and colours against the card's, once per render; a difference is logged once per card and node.</summary>
    private void Verify(IReadOnlyList<Node?> keep)
    {
        var live = new List<string>();
        var copy = new List<string>();
        Describe(_container, keep, depth: 0, "", live);
        Describe(_copy.Body, new Node?[] { _copy.CardHighlight }, depth: 0, "", copy);
        var lineCount = Math.Max(live.Count, copy.Count);
        for (var i = 0; i < lineCount; i++)
        {
            var liveLine = i < live.Count ? live[i] : "(nothing)";
            var copyLine = i < copy.Count ? copy[i] : "(nothing)";
            if (liveLine == copyLine) continue;
            var card = _live.Model?.GetType().Name ?? "?";
            if (LoggedMismatch.Add(card + "|" + liveLine))
                ModEntry.Log.Warn($"Ethereal: the faded copy of {card} differs from the card: the card has {liveLine}, the copy {copyLine}");
            return;
        }
    }

    /// <summary>
    /// What the card shows, as one number: each visible node, its colours, label text and texture (what Describe says, without building
    /// it as text). Every few frames per faded card: the text was garbage every time (a dev review: Dazed in hand).
    /// </summary>
    private int Signature(Control root, IReadOnlyList<Node?> keep)
    {
        var hashCode = new HashCode();
        AddShown(root, keep, depth: 0, ref hashCode);
        var hash = hashCode.ToHashCode();
        return hash == 0 ? 1 : hash;
    }

    private void AddShown(Node node, IReadOnlyList<Node?> keep, int depth, ref HashCode hashCode)
    {
        for (var i = 0; i < node.GetChildCount(); i++)
        {
            var child = node.GetChild(i);
            if (child == _image || Kept(keep, child) || child is GpuParticles2D or SubViewport) continue;
            if (child is not CanvasItem canvasItem) continue;
            hashCode.Add(child.GetInstanceId());
            if (!canvasItem.Visible) { hashCode.Add(-1); continue; }
            if (depth > 0) hashCode.Add(canvasItem.Modulate);
            hashCode.Add(canvasItem.SelfModulate);
            switch (child)
            {
                case Label label: hashCode.Add(label.Text); hashCode.Add(label.GetThemeColor(GodotNames.Name("font_color"))); break;
                case RichTextLabel richTextLabel: hashCode.Add(richTextLabel.Text); break;
                case TextureRect icon: hashCode.Add(icon.Texture?.GetInstanceId() ?? 0); break;
            }
            AddShown(child, keep, depth + 1, ref hashCode);
        }
    }

    /// <summary>Whether the node is one of the layers that stay drawn (by index: no enumerator).</summary>
    private static bool Kept(IReadOnlyList<Node?> keep, Node node)
    {
        for (var i = 0; i < keep.Count; i++)
            if (keep[i] == node) return true;
        return false;
    }

    /// <summary>What a node tree shows: each visible node's text, texture and colours (not the top layers' alpha, which this sets).</summary>
    private void Describe(Node node, IReadOnlyList<Node?> keep, int depth, string path, List<string> into)
    {
        foreach (var child in node.GetChildren())
        {
            if (child == _image || keep.Contains(child) || child is GpuParticles2D or SubViewport) continue;
            if (child is not CanvasItem canvasItem) continue;
            var childPath = path + "/" + child.Name;
            if (!canvasItem.Visible) { into.Add(childPath + " hidden"); continue; }
            var line = childPath;
            if (depth > 0 && canvasItem.Modulate != Colors.White) line += " modulate " + canvasItem.Modulate.ToHtml();
            if (canvasItem.SelfModulate != Colors.White) line += " self " + canvasItem.SelfModulate.ToHtml();
            switch (child)
            {
                case Label label: line += $" \"{label.Text}\" {label.GetThemeColor(GodotNames.Name("font_color")).ToHtml()}"; break;
                case RichTextLabel richTextLabel: line += $" \"{richTextLabel.Text}\""; break;
                case TextureRect icon: line += " tex " + (icon.Texture?.ResourcePath is { Length: > 0 } resourcePath ? resourcePath : icon.Texture?.GetInstanceId().ToString() ?? "none"); break;
            }
            into.Add(line);
            Describe(child, keep, depth + 1, childPath, into);
        }
    }

    private static void Quiet(Node node)
    {
        if (node is Control control)
        {
            control.MouseFilter = Control.MouseFilterEnum.Ignore;
            control.FocusMode = Control.FocusModeEnum.None;
        }
        foreach (var child in node.GetChildren()) Quiet(child);
    }

    /// <summary>The card's layers back as they were; the image, its view and the copy freed.</summary>
    public void Dispose()
    {
        _glowMask?.Dispose();
        _glowMask = null;
        foreach (var (node, alpha) in _hidden)
        {
            if (!GodotObject.IsInstanceValid(node)) continue;
            var color = node.Modulate;
            color.A = alpha;
            node.Modulate = color;
        }
        _hidden.Clear();
        if (GodotObject.IsInstanceValid(_image))
        {
            _image.GetParent()?.RemoveChild(_image);
            _image.QueueFree();
        }
    }
}
