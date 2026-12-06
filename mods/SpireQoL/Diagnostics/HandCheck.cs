using SpireQoL.Sim;

namespace SpireQoL.Diagnostics;

/// <summary>
/// The hand check (decision #615): the cards a simulation holds for your hand's end-of-turn picks (SimPlayer.AutoHand: Stampede's, Simpleton's, a hand
/// card's auto-plays; SimPlayer.UnplayableHand: Mummified Hand's pick with Simpleton), run from the play's or the potion's start state to its end, held
/// to the game's hand there as the adapter reads it (the same lists, built from the cards in your hand). Pure, so its rule can be tested outside the game.
/// Each card is compared by its class, upgrade, type and Ethereal (SimHandCard.Name and its SimCard facts). The cards compared are the ones the
/// predicted lists follow: every playable card with Simpleton or a hand card's auto-play, else your Attacks (what Stampede picks; a drawn Skill doesn't
/// join); your Unplayable cards with Simpleton, where both read them. A card the lists hold that has left your hand is a mismatch, unless the simulation
/// said its lists may hold one (SimPlayer.HandListsStale: what reads them as your whole hand doesn't then); a card in your hand they lack is one,
/// except an Unplayable card (one drawn or made with Simpleton isn't listed: what reads them as your whole hand counts your hand first).
/// Not checked where the simulation already said its picks aren't known (SimState.AutoPlaysUnknown) or either side reads no lists.
/// </summary>
public static class HandCheck
{
    /// <summary>
    /// Why the hand isn't checked between <paramref name="predicted"/> (the simulation's state at the end) and <paramref name="game"/> (the game's, read
    /// by the adapter), or null when it is.
    /// </summary>
    public static string? NotChecked(SimState predicted, SimState game) =>
        predicted.You.AutoHand == null ? "no hand lists in the simulation"
        : game.You.AutoHand == null ? "no hand lists read from the game"
        : predicted.AutoPlaysUnknown ? "the simulation's end-of-turn picks are unknown"
        : null;

    /// <summary>
    /// The differences between <paramref name="predicted"/>'s hand lists and <paramref name="game"/>'s, each a line beginning '<paramref name="what"/> hand':
    /// none where they agree or the hand isn't checked (NotChecked).
    /// </summary>
    public static List<string> Differences(SimState predicted, SimState game, string what)
    {
        var differences = new List<string>();
        if (NotChecked(predicted, game) != null) return differences;
        var player = predicted.You;
        var every = player.Simpleton > 0 || player.PileAutoPlays?.FromHand == true;
        bool Followed(SimHandCard card) => every || card.IsAttack;
        var listed = player.AutoHand!.Where(Followed).Select(Facts).ToList();
        var held = game.You.AutoHand!.Where(Followed).Select(Facts).ToList();
        var unplayableFollowed = player.Simpleton > 0 && game.You.Simpleton > 0;
        if (unplayableFollowed)
        {
            listed.AddRange((player.UnplayableHand ?? new List<SimHandCard>()).Select(card => Facts(card) with { Unplayable = true }));
            held.AddRange((game.You.UnplayableHand ?? new List<SimHandCard>()).Select(card => Facts(card) with { Unplayable = true }));
        }
        // Each of the game's cards takes a listed card with the same facts; what's left on either side differs.
        var extra = new List<CardFacts>(listed);
        var missing = new List<CardFacts>();
        foreach (var card in held)
        {
            var at = extra.IndexOf(card);
            if (at >= 0) extra.RemoveAt(at);
            else missing.Add(card);
        }
        // A card in your hand the lists lack only by what's known of it (its class listed with other facts): one line for the pair.
        foreach (var card in missing.ToList())
            if (extra.FindIndex(other => other.Name == card.Name && other.Unplayable == card.Unplayable) is var at and >= 0)
            {
                differences.Add($"{what} hand: {card.Name} predicted {extra[at]}, actual {card}");
                extra.RemoveAt(at);
                missing.Remove(card);
            }
        foreach (var card in missing)
            if (!card.Unplayable) differences.Add($"{what} hand: {card.Name} ({card}) is in your hand, the simulation doesn't list it");
        if (!player.HandListsStale)
            foreach (var card in extra) differences.Add($"{what} hand: {card.Name} ({card}) is listed, not in your hand");
        return differences;
    }

    /// <summary>What the check compares of a hand card: its class, upgrade, type and Ethereal, and which list holds it.</summary>
    private sealed record CardFacts(string Name, bool Upgraded, SimCardType Type, bool Ethereal, bool Unplayable = false)
    {
        public override string ToString() =>
            $"{(Upgraded ? "upgraded" : "not upgraded")} {Type}{(Ethereal ? " Ethereal" : "")}{(Unplayable ? " Unplayable" : "")}";
    }

    private static CardFacts Facts(SimHandCard card) =>
        new(card.Name, card.Card?.Upgraded ?? false, card.Card?.Type ?? (card.IsAttack ? SimCardType.Attack : SimCardType.None), card.Card?.Ethereal ?? false);
}
