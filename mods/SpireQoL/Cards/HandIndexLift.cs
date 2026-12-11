using Godot;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using Sts2Mods.Core.Ui;

namespace SpireQoL.Cards;

/// <summary>
/// The game's hand card numbers (its "hand card count" option, PrefsSave.ShowCardIndices: NHandCardHolder's "%HandIndex" label,
/// centred just above each card in your hand) raised above the row of tabs, which hang off the same stretch of the card's top
/// edge and would cover them. Every hand card's number moves by the same amount, whether or not that card has a tab, so the
/// numbers stay in one even row you can count along. Only the label's own place changes (no patch); a holder is made for a card
/// entering your hand and freed when it leaves (NHandCardHolder.Create), and the number goes back to the game's place when
/// everything is hidden.
/// </summary>
internal sealed class HandIndexLift
{
    /// <summary>Clear space between the top of the tabs and the bottom of the number.</summary>
    private const float Gap = 4f;

    private sealed class Lifted
    {
        public required Control Label;
        public float OffsetTop, OffsetBottom;
        public float Lift;
    }

    /// <summary>Each lifted label by its instance id, with the game's own offsets to put back: kept, not made every frame (decision #177).</summary>
    private readonly Dictionary<ulong, Lifted> _lifted = new();
    private readonly List<ulong> _gone = new();

    /// <summary>
    /// Every hand card's number raised so it clears a row of tabs that sticks <paramref name="tabRise"/> above the card's top edge
    /// (<paramref name="cardHalfHeight"/> above the holder's centre, where the game puts the card).
    /// </summary>
    public void Apply(List<(NCard Node, MegaCrit.Sts2.Core.Models.CardModel Card)> hand, float tabRise, float cardHalfHeight)
    {
        foreach (var (node, _) in hand)
        {
            if (node.GetParent() is not NHandCardHolder holder) continue;
            var id = holder.GetInstanceId();
            if (!_lifted.TryGetValue(id, out var lifted))
            {
                if (holder.GetNodeOrNull<Control>(GodotNames.Path("%HandIndex")) is not { } label) continue;
                lifted = new Lifted { Label = label, OffsetTop = label.OffsetTop, OffsetBottom = label.OffsetBottom };
                _lifted[id] = lifted;
            }
            if (!GodotObject.IsInstanceValid(lifted.Label)) continue;
            // The number's bottom (its text sits on it) put just above the tabs' top; never lowered below the game's own place.
            var lift = Math.Max(0f, lifted.OffsetBottom - (-cardHalfHeight - tabRise - Gap));
            if (lift == lifted.Lift) continue;
            lifted.Lift = lift;
            lifted.Label.OffsetTop = lifted.OffsetTop - lift;
            lifted.Label.OffsetBottom = lifted.OffsetBottom - lift;
        }
        Prune();
    }

    /// <summary>Every number back in the game's place (everything hidden).</summary>
    public void Restore()
    {
        foreach (var lifted in _lifted.Values)
        {
            if (!GodotObject.IsInstanceValid(lifted.Label) || lifted.Lift == 0f) continue;
            lifted.Label.OffsetTop = lifted.OffsetTop;
            lifted.Label.OffsetBottom = lifted.OffsetBottom;
            lifted.Lift = 0f;
        }
        Prune();
    }

    /// <summary>Labels whose holder the game has freed (the card left your hand).</summary>
    private void Prune()
    {
        _gone.Clear();
        foreach (var (id, lifted) in _lifted)
        {
            if (!GodotObject.IsInstanceValid(lifted.Label)) _gone.Add(id);
        }
        foreach (var id in _gone) _lifted.Remove(id);
    }
}
