using Godot;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using Sts2Mods.Core.Ui;

namespace SpireQoL.Cards;

/// <summary>
/// The game's hand card numbers (its "hand card count" option, PrefsSave.ShowCardIndices: NHandCardHolder's "%HandIndex" label,
/// centred just above each card in your hand) raised above the row of tabs, which hang off the same stretch of the card's top
/// edge and would cover them. Only a card showing a tab has its number raised (decision #792, replacing #771's even row): a card
/// with none keeps the game's own place, and a number goes back there as its card's last tab goes. Only the label's own place
/// changes (no patch); a holder is made for a card entering your hand and freed when it leaves (NHandCardHolder.Create), and every
/// number goes back to the game's place when everything is hidden.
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
    /// The number of each hand card showing a tab (<paramref name="withTabs"/>, by the hand's order) raised so it clears a row of tabs
    /// that sticks <paramref name="tabRise"/> above the card's top edge (<paramref name="cardHalfHeight"/> above the holder's centre,
    /// where the game puts the card); every other card's number in the game's own place.
    /// </summary>
    public void Apply(List<(NCard Node, MegaCrit.Sts2.Core.Models.CardModel Card)> hand, List<bool> withTabs, float tabRise, float cardHalfHeight)
    {
        for (var i = 0; i < hand.Count; i++)
        {
            if (hand[i].Node.GetParent() is not NHandCardHolder holder) continue;
            var id = holder.GetInstanceId();
            if (!_lifted.TryGetValue(id, out var lifted))
            {
                if (holder.GetNodeOrNull<Control>(GodotNames.Path("%HandIndex")) is not { } label) continue;
                lifted = new Lifted { Label = label, OffsetTop = label.OffsetTop, OffsetBottom = label.OffsetBottom };
                _lifted[id] = lifted;
            }
            if (!GodotObject.IsInstanceValid(lifted.Label)) continue;
            // The number's bottom (its text sits on it) put just above the tabs' top; never lowered below the game's own place, and
            // left there on a card with no tab.
            var lift = i < withTabs.Count && withTabs[i] ? Math.Max(0f, lifted.OffsetBottom - (-cardHalfHeight - tabRise - Gap)) : 0f;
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
