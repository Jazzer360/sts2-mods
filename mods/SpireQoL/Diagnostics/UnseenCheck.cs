using SpireQoL.Sim;

namespace SpireQoL.Diagnostics;

/// <summary>
/// The forecast check's hold of what's shown where a teammate's Stampede or Simpleton picks from a hand you can't see (decision #892): pure, so its rules can be
/// tested outside the game. The check's own forecast reads their hand (decision #25), so on its own it would never notice a card that what's shown left out.
/// Two things are held: every card their hand really holds that the pick could take is among the cards it could hold (SimPlayer.Unseen), and what happened is
/// within what was shown.
/// </summary>
public static class UnseenCheck
{
    /// <summary>A teammate's pick from their hand is due as the turn ends (their Stampede or Simpleton).</summary>
    public static bool Due(SimPlayer mate) => mate.Stampede > 0 || mate.Simpleton > 0;

    /// <summary>
    /// A card their hand holds (as the check's state reads it) that a pick could take and none of the cards it could hold is: what's shown never followed it.
    /// Null: every one is among them, or either side isn't read.
    /// </summary>
    public static SimHandCard? Missing(SimPlayer mate)
    {
        if (mate.AutoHand == null || mate.Unseen is not { Unknown: null } unseen) return null;
        return mate.AutoHand.FirstOrDefault(held => (mate.Simpleton > 0 || held.IsAttack)
            && !unseen.Cards.Any(card => card.Place == SimUnseenPlace.MaybeInHand && Same(held, card.Card)));
    }

    /// <summary>The same card as another player knows it: its class, its upgrade, its enchantment and its numbers (those of one whose play is unknown aren't followed).</summary>
    private static bool Same(SimHandCard held, SimHandCard card)
    {
        if (held.Name != card.Name) return false;
        if (held.Card is not { } own || card.Card is not { } other) return held.Card == null && card.Card == null;
        if (own.Upgraded != other.Upgraded || own.Enchantment?.Name != other.Enchantment?.Name) return false;
        return card.Plays.Any(play => play.Body.OfType<NotModelledAction>().Any())
            || own.Vars.Count == other.Vars.Count && own.Vars.All(value => other.Vars.TryGetValue(value.Key, out var amount) && amount == value.Value);
    }

    /// <summary>
    /// Their picks are all what's shown leaves out of <paramref name="full"/>: with nothing else of teammates' hands acting as the turn ends (an Ethereal card's
    /// exhaust, a Burn), which what's shown leaves out by design (decision #25), what happens is one of the outcomes shown.
    /// </summary>
    public static bool OnlyPicksLeftOut(SimState full)
    {
        var picksLeftOut = full.Clone();
        for (var teammateIndex = 0; teammateIndex < picksLeftOut.Teammates.Count; teammateIndex++)
        {
            var mate = picksLeftOut.MutableTeammate(teammateIndex);
            mate.AutoHand = mate.UnplayableHand = null;
            mate.HandListsStale = false;
            mate.MayRetain = mate.HandCount;
            mate.RetainIfUpgraded = 0;
            mate.ExhaustingInHand = new(); // their own energy, once exhausted
        }
        return picksLeftOut.FullKey() == full.WithoutTeammateHands().FullKey();
    }

    /// <summary>
    /// What happened that <paramref name="shown"/> said couldn't (the chances and ranges on screen as you ended your turn), in words; null: all of it was
    /// among the outcomes shown. <paramref name="teammatesTaken"/>: each teammate's HP lost; <paramref name="enemies"/>: each enemy that was alive, and
    /// whether it died before its move.
    /// </summary>
    public static string? Outside(SimOutcome shown, int taken, bool youDied, IReadOnlyList<int> teammatesTaken, IReadOnlyList<(int Id, string Name, bool DiedBeforeItsMove)> enemies)
    {
        if (shown.Branches.Count == 0) return null;
        if (youDied)
        {
            // Your death ends the enemy turn: hits after it never came, so the death is what's held.
            return shown.YouDieChance().Possible ? null : "you died, and no outcome shown had it";
        }
        if (taken < shown.TakenMin || taken > shown.TakenMax) return $"HP lost {taken}, shown {Range(shown.TakenMin, shown.TakenMax)}";
        for (var teammateIndex = 0; teammateIndex < teammatesTaken.Count && teammateIndex < shown.Branches[0].Teammates.Count; teammateIndex++)
        {
            var (least, most) = (shown.TeammateTakenMin(teammateIndex), shown.TeammateTakenMax(teammateIndex));
            if (teammatesTaken[teammateIndex] < least || teammatesTaken[teammateIndex] > most) return $"a teammate's HP lost {teammatesTaken[teammateIndex]}, shown {Range(least, most)}";
        }
        foreach (var enemy in enemies)
        {
            var chance = shown.DeathSkullChance(enemy.Id);
            if (enemy.DiedBeforeItsMove ? !chance.Possible : chance.Certain) return $"{enemy.Name} {(enemy.DiedBeforeItsMove ? "died" : "didn't die")} before its move, shown {chance.Text()}";
        }
        return null;
    }

    private static string Range(int least, int most) => least == most ? $"{most}" : $"{least}-{most}";
}
