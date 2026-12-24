using System.Collections;
using System.Reflection;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What's shown leaves out the cards in teammates' hands (decisions #25, #38: SimState.WithoutTeammateHands).
/// Every SimPlayer field is reviewed here as one or the other: read from the cards in their hand (cleared in what's
/// shown), or something you can see (kept). A new field fails until it's sorted, so a hand-dependent effect can't
/// reach what's shown by being forgotten (as their Ethereal cards nearly did).
/// </summary>
public class SimTeammateHandFieldsTests
{
    /// <summary>From the cards in their hand: you see how many they hold, not which.</summary>
    private static readonly HashSet<string> FromTheirHand = new()
    {
        nameof(SimPlayer.Fading),          // Ethereal cards that exhaust (Feel No Pain, Charon's Ashes, Forgotten Soul)
        nameof(SimPlayer.KeywordFading),   // of those, Ethereal only through a keyword pass (Hex's), by their facts (decision #481)
        nameof(SimPlayer.FadingTypes),     // of those, their types (decision #445)
        nameof(SimPlayer.UpgradableAtTurnEnd), // of their cards, the upgradable ones that act as the turn ends
        nameof(SimPlayer.GiveBackRead), // of those, the ones read for the upgrades Dampen gives back (decision #924)
        nameof(SimPlayer.RetainIfUpgraded), // of their cards, the ones an upgrade gives Retain (decision #709): MayRetain counts their whole hand then
        nameof(SimPlayer.Draw),            // their draw pile: never filled for a teammate (decision #90), cleared all the same
        nameof(SimPlayer.MadeCards),       // what goes into their draw pile: only with it (never filled for a teammate), cleared all the same
        nameof(SimPlayer.Copies),          // the copies of their cards followed through their piles, their hand's among them (decision #549): only with their draw pile (never filled for a teammate), cleared all the same
        nameof(SimPlayer.TurnEndCards),    // Burn, Decay, Bad Luck, Regret...
        nameof(SimPlayer.ExhaustingInHand), // Drum of Battle: which of their cards a play could exhaust
        nameof(SimPlayer.Cards),           // the cards in their piles that listen for hooks (their hand's among them: a Regret)
        // End-of-turn auto-plays picked from the hand (Stampede and Simpleton, kept as their powers, which stay: on screen; their pick unknown without
        // these, decision #729).
        nameof(SimPlayer.AutoHand), nameof(SimPlayer.UnplayableHand),
        nameof(SimPlayer.HandListsStale), // whether those lists may hold a card gone from their hand (decision #615), cleared with them
        nameof(SimPlayer.PileAutoPlays), // the auto-plays of cards in their piles their hand's cards make (decision #360; never filled for a teammate today)
        nameof(SimPlayer.ReplaysAhead), // how each Attack in their hand would be replayed (decision #928; never filled for a teammate), cleared all the same
        nameof(SimPlayer.TakenFromDraw), // the cards an auto-play under way took off their draw pile: only with their draw pile (never filled for a teammate), cleared all the same
        nameof(SimPlayer.ExhaustCards), // their exhaust pile card by card: only with their draw pile (never filled for a teammate: the copies there are in Copies), cleared all the same
    };

    /// <summary>From the cards in their hand, made the most it could be in what's shown rather than cleared: their hand's size.</summary>
    private static readonly HashSet<string> MostFromTheirHand = new()
    {
        nameof(SimPlayer.MayRetain), // the cards that may keep Retain through the flush (decision #707): any of theirs may, so their hand after it is a range
    };

    /// <summary>On screen (their powers, relics, orbs, block, HP, hand size, cards they played) or the simulation's own bookkeeping.</summary>
    private static readonly HashSet<string> Known = new()
    {
        nameof(SimPlayer.Block),
        nameof(SimPlayer.MadeAfflicted), // what a card made into the fight takes as it enters (decision #740): their powers' (Hex), on screen
        nameof(SimPlayer.Character),       // their character: on screen
        nameof(SimPlayer.Fields),          // what their powers and relics read from code keep (a count, a flag): theirs, not their hand's
        nameof(SimPlayer.Drawn),           // cards drawn: you watch them draw (the simulation's own count)
        nameof(SimPlayer.TakenToHand),     // cards taken from their piles into their hand in the simulation: its own count
        nameof(SimPlayer.HandCount),       // the size is on screen (Cloak Clasp, Screaming Flagon, Obsidian Vice, Regret's amount)
        nameof(SimPlayer.PlayingFromHand), // their cards being played: on screen as they play (the simulation's own count)
        nameof(SimPlayer.MaybeSkipped), // a card you may have skipped taking (decision #408): the simulation's own count of what a play of yours offered
        nameof(SimPlayer.MaybeFlushed), // the cards the turn's end flush may have taken (decision #707): the simulation's own count, from their hand's size
        nameof(SimPlayer.Energy),          // on screen for every player (Pael's Tears, Orbit)
        nameof(SimPlayer.Arrows),          // on screen (the Fool's arrows)
        // Auto-plays from their piles: I Am Invincible when every card in their draw pile is one (its count and contents are viewable; the order doesn't
        // matter then). Howl from Beyond in their exhaust pile (you can view it) is one of their copies (SimPlayer.Copies).
        nameof(SimPlayer.InvincibleTop), nameof(SimPlayer.InvincibleDrawPile),
        nameof(SimPlayer.Orbs), nameof(SimPlayer.OrbCapacity), nameof(SimPlayer.SlotOnFirstChannel),
        nameof(SimPlayer.BlockGains), 
        nameof(SimPlayer.OstyHp), nameof(SimPlayer.OstyMaxHp), nameof(SimPlayer.OstyShields), nameof(SimPlayer.WuppyHp), nameof(SimPlayer.Hp), nameof(SimPlayer.MaxHp),
        nameof(SimPlayer.Fairies), nameof(SimPlayer.FairyHeal), nameof(SimPlayer.Potions), nameof(SimPlayer.PotionSlots), // their potions and relics are on screen
        nameof(SimPlayer.Taken), nameof(SimPlayer.Through), nameof(SimPlayer.OstyTaken), nameof(SimPlayer.Incoming),
        nameof(SimPlayer.UnblockableTaken), nameof(SimPlayer.WuppyTaken), nameof(SimPlayer.Died), nameof(SimPlayer.DeathTold), nameof(SimPlayer.HeldBackDeathsToTell), nameof(SimPlayer.HeldBackHeal), nameof(SimPlayer.HooksDeactivated), nameof(SimPlayer.RevivedBy), nameof(SimPlayer.HeldBackBy), nameof(SimPlayer.HeldBackByOwner), nameof(SimPlayer.FairiesUsed), // results
        nameof(SimPlayer.BlockGained),
        nameof(SimPlayer.ExtraTurnFrom), // a result: what gives them an extra turn (their powers and relics, on screen; decision #319)
        nameof(SimPlayer.Powers), nameof(SimPlayer.Relics), nameof(SimPlayer.OstyPowers), nameof(SimPlayer.WuppyPowers), // their powers and relics, and their pets', are on screen
        nameof(SimPlayer.Turn), // the cards they played this turn: you watch them play
        nameof(SimPlayer.Fight), // the fight's log (decision #191): what happened, on screen
        nameof(SimPlayer.ExhaustPile), // their exhaust pile's count: you can look at it
        nameof(SimPlayer.DrawPileCount), nameof(SimPlayer.DiscardPileCount), // their draw and discard piles' counts: you can look at both (decision #730)
        nameof(SimPlayer.Unseen), // the cards their hand could hold as another player knows them (decision #892): the same whatever it holds (UnseenCardsTests)
        nameof(SimPlayer.LastPlays), // the last card they played this turn, which a relic of theirs replays (decision #910): you watch them play it
        nameof(SimPlayer.OrbsOrArrowsApart), // their orbs or arrows, on screen, a roll in the projection left apart (decision #928)
        nameof(SimPlayer.PilesUpgraded), // their draw or discard pile upgraded by a card played in the simulation: a play everyone sees
        "_orbsShared",
        "_frozenKey", // its key kept while shared in a run (decision #498): no card of theirs
        nameof(SimPlayer.ListenerStamp), // what the listener cache checks them by (ListenerStamps): bookkeeping, a new one as their sets change
    };

    /// <summary>The simulation's own bookkeeping, neither filled nor compared.</summary>
    private static bool Bookkeeping(FieldInfo field) => field.Name is "_orbsShared" or "_frozenKey" or nameof(SimPlayer.ListenerStamp);

    /// <summary>A field by the name it's listed under: its property's, for one that holds a property (`_powers` for Powers).</summary>
    private static string NameOf(FieldInfo field) =>
        field.Name.Length > 1 && field.Name[0] == '_' && typeof(SimPlayer).GetProperty(char.ToUpperInvariant(field.Name[1]) + field.Name[2..]) is { } property ? property.Name : field.Name;

    private static FieldInfo[] Fields() =>
        typeof(SimPlayer).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    [Fact]
    public void EverySimPlayerFieldIsReviewedAsFromTheirHandOrKnown()
    {
        var unreviewed = Fields().Select(NameOf).Where(name => !FromTheirHand.Contains(name) && !MostFromTheirHand.Contains(name) && !Known.Contains(name)).ToList();
        Assert.True(unreviewed.Count == 0,
            $"New SimPlayer field(s) {string.Join(", ", unreviewed)}: add each to FromTheirHand (and clear it in " +
            "SimState.WithoutTeammateHands), to MostFromTheirHand (and set it to their hand's size there) or to Known, with why.");
        Assert.Empty(FromTheirHand.Intersect(Known));
        Assert.Empty(MostFromTheirHand.Intersect(Known.Concat(FromTheirHand)));
        var stale = FromTheirHand.Concat(MostFromTheirHand).Concat(Known).Except(Fields().Select(NameOf)).ToList();
        Assert.True(stale.Count == 0, $"No longer on SimPlayer: {string.Join(", ", stale)}");
    }

    [Fact]
    public void WhatsShownClearsEveryFieldFromTheirHandAndKeepsTheRest()
    {
        var mate = new SimPlayer();
        foreach (var field in Fields().Where(field => !Bookkeeping(field))) Fill(field, mate);
        mate.MayRetain = 1; // fewer than their hand holds, so the most it's made is seen
        var state = new SimState();
        state.Teammates.Add(mate);

        var shown = state.WithoutTeammateHands().Teammates[0];
        var fresh = new SimPlayer();
        foreach (var field in Fields().Where(field => !Bookkeeping(field)))
        {
            if (FromTheirHand.Contains(NameOf(field)))
                Assert.True(Describe(field.GetValue(shown)) == Describe(field.GetValue(fresh)), $"{field.Name} isn't cleared in what's shown");
            else if (MostFromTheirHand.Contains(NameOf(field)))
                Assert.True(Describe(field.GetValue(shown)) == Describe(shown.HandCount), $"{field.Name} isn't their hand's size in what's shown");
            else
                Assert.True(Describe(field.GetValue(shown)) == Describe(field.GetValue(mate)), $"{field.Name} changed in what's shown");
        }
        Assert.NotEqual(Describe(new SimPlayer().Fading), Describe(mate.Fading)); // the original is untouched
    }

    /// <summary>Sets a field to a value unlike its default (lists get one entry).</summary>
    private static void Fill(FieldInfo field, SimPlayer player)
    {
        var type = field.FieldType;
        if (type == typeof(int) || type == typeof(int?)) field.SetValue(player, 7);
        else if (type == typeof(string)) field.SetValue(player, "X");
        else if (type == typeof(bool)) field.SetValue(player, true);
        else if (type == typeof(SimAffliction)) field.SetValue(player, SimAffliction.Hexed);
        else if (type == typeof(List<(string, int)>)) field.SetValue(player, new List<(string, int)> { ("X", 3) });
        else if (type == typeof(List<TurnEndCard>)) field.SetValue(player, new List<TurnEndCard> { new("Burn", "Burn", Amount: 2) });
        else if (type == typeof(List<ExhaustingCard>)) field.SetValue(player, new List<ExhaustingCard> { new(HandCard: 7, Energy: 2, SimCardType.Skill, SimExhaustTimes.PlayCount) });
        else if (type == typeof(List<SimHandCard>)) field.SetValue(player, new List<SimHandCard> { new() { Id = 3, Name = "Strike", IsAttack = true } });
        // Stampede among them: a power on screen, kept in what's shown though it picks from their hand (decision #729).
        else if (type == typeof(PowerSet)) field.SetValue(player, PowerSet.Empty.With(PowerId.Strength, amount: 2).With(PowerId.Stampede, amount: 1));
        else if (type == typeof(RelicSet)) field.SetValue(player, RelicSet.Empty.With(RelicId.PenNib, amount: 2));
        else if (type == typeof(CardSet)) field.SetValue(player, CardSet.Empty.With(CardId.Regret, amount: 1));
        else if (type == typeof(NamedCounts)) field.SetValue(player, NamedCounts.Empty.Add(SimKeys.Plays(PlayStage.Started), delta: 2));
        else if (type == typeof(List<SimOrb>)) field.SetValue(player, new List<SimOrb> { new() { Kind = OrbKind.Frost, Passive = 2, Evoke = 5 } });
        else if (type == typeof(IReadOnlyList<SimCardType>)) field.SetValue(player, new[] { SimCardType.Skill });
        else if (type == typeof(IReadOnlyList<SimCard>)) field.SetValue(player, new[] { new SimCard("", SimCardType.Skill) { Affliction = SimAffliction.Hexed } });
        else if (type == typeof(SimDrawPile)) field.SetValue(player, new SimDrawPile { Rest = { new SimDrawGroup(new SimDrawCard("burn"), Count: 2) } });
        else if (type == typeof(SimCard)) field.SetValue(player, new SimCard("IAmInvincible", SimCardType.Skill));
        else if (type == typeof(SimDrawCard)) field.SetValue(player, ScriptBuilder.Invincible(block: 10));
        else if (type == typeof(SimPileAutoPlays)) field.SetValue(player, new SimPileAutoPlays(new[] { "TheFool#0" }) { FromHand = true });
        else if (type == typeof(SimTakenCards)) field.SetValue(player, new SimTakenCards(new[] { new[] { new SimDrawGroup(new SimDrawCard("burn"), Count: 1) } }, Around: null));
        else if (type == typeof(SimExhaustList)) field.SetValue(player, ScriptBuilder.ExhaustList(new SimDrawCard("shiv")));
        else if (type == typeof(IReadOnlyDictionary<string, SimDrawCard>)) field.SetValue(player, new Dictionary<string, SimDrawCard> { ["Dazed"] = new("dazed") });
        else if (type == typeof(SimUnseenCards)) field.SetValue(player, new SimUnseenCards(new[] { new SimUnseenCard(Kind: 0, new SimHandCard { Name = "Strike" }, Count: 2, SimUnseenPlace.MaybeInHand) }));
        else if (type == typeof(IReadOnlyList<SimLastPlay>))
            field.SetValue(player, new[] { new SimLastPlay(new HistoryQuery(HistoryKind.CardPlayFinished, HistoryScope.LastPlayerTurn, HistoryWhose.Owner), new SimReplay(new SimHandCard { Name = "Strike" }, Unknown: null), SimReplay.None) });
        else if (type == typeof(IReadOnlyList<SimReplayAhead>)) field.SetValue(player, new[] { new SimReplayAhead(new SimHandCard { Id = 3, Name = "Strike" }, SimReplay.None) });
        else if (type == typeof(IReadOnlyList<SimFollowedCopy>)) field.SetValue(player, new[] { new SimFollowedCopy(new SimDrawCard("MakeItSo") { Listens = "MakeItSo" }, SimCopyPile.Hand) });
        else Assert.Fail($"SimPlayer.{field.Name}: type {type.Name} isn't handled by this test's Fill: add it");
    }

    private static string Describe(object? value) => value switch
    {
        null => "null",
        IEnumerable items and not string => $"[{items.Cast<object>().Count()}]",
        _ => value.ToString() ?? "",
    };
}
