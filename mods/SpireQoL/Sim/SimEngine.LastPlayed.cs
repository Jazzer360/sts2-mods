using System.Text.Json.Serialization;

namespace SpireQoL.Sim;

/// <summary>
/// A card a relic or power replays as your next turn starts (decision #910): its play then, or why it isn't known; neither: there's no such card, and
/// nothing is replayed.
/// </summary>
public sealed record SimReplay(SimHandCard? Card, string? Unknown)
{
    public static readonly SimReplay None = new(Card: null, Unknown: null);

    /// <summary>What tells two branches' apart: a query's card is one object in every branch of a run.</summary>
    [JsonIgnore] internal int Key => Unknown?.GetHashCode() ?? (Card == null ? 0 : 1);
}

/// <summary>
/// The last play a question to the fight's log finds in a player's turn (decision #910: History Course's CardPlaysFinished.LastOrDefault of their last
/// turn's Attacks), as its card would be replayed: of the turn going on (<paramref name="ThisTurn"/>) and of the one before it (<paramref name="LastTurn"/>).
/// </summary>
public sealed record SimLastPlay(HistoryQuery Query, SimReplay ThisTurn, SimReplay LastTurn);

/// <summary>
/// A copy of the last card a player played on their last turn, replayed as their next one starts (decision #910: AutoPlayLastPlayedStep, History Course's
/// AfterAutoPrePlayPhaseEntered). Only a projection reaches it (YourTurnStart).
/// </summary>
public static partial class SimEngine
{
    internal const string ReplayNotRead = "a card replayed as your next turn starts, which the board wasn't read for";
    internal const string ReplaysAnAutoPlay = "a card auto-played as your turn ended is the one replayed as your next turn starts";
    internal const string ReplayApart = "a roll decides which card is replayed as your next turn starts";
    internal const string ReplayTargetUnbuilt = "a card replayed as your next turn starts may hit an enemy that joined since";

    /// <summary>
    /// A card play that finished may be the last one a replay finds (the entries it asks of: its owner's Attacks that aren't a copy): from here the card
    /// replayed is that one, whose play as a turn starts wasn't read.
    /// </summary>
    private static void NoteLastPlay(SimState state, HistoryEvent entry)
    {
        foreach (var id in state.PlayerIds)
        {
            var kept = state.Player(id)?.LastPlays;
            if (kept == null || !kept.Any(last => last.ThisTurn.Unknown == null && Finds(last, entry, id))) continue;
            state.MutablePlayer(id).LastPlays = kept.Select(last => Finds(last, entry, id) ? last with { ThisTurn = new SimReplay(Card: null, ReplaysAnAutoPlay) } : last).ToArray();
        }

        static bool Finds(SimLastPlay last, HistoryEvent entry, int player) => entry.CountsFor(last.Query, player);
    }

    /// <summary>A player's next turn starts: what they played on the turn that ended is their last turn's, with nothing played on the new one yet.</summary>
    private static void LastPlaysMoveOn(SimPlayer player)
    {
        if (player.LastPlays is { } kept) player.LastPlays = kept.Select(last => new SimLastPlay(last.Query, ThisTurn: SimReplay.None, LastTurn: last.ThisTurn)).ToArray();
    }

    /// <summary>What the branches of a phase share of the plays a replay finds (Certain): one they don't agree on isn't known.</summary>
    private static IReadOnlyList<SimLastPlay>? SharedLastPlays(IReadOnlyList<SimLastPlay>? first, IEnumerable<IReadOnlyList<SimLastPlay>?> others)
    {
        if (first == null) return null;
        var shared = first;
        foreach (var other in others)
        {
            if (other == null || ReferenceEquals(other, shared)) continue;
            shared = shared.Zip(other, (one, two) => new SimLastPlay(one.Query, Shared(one.ThisTurn, two.ThisTurn), Shared(one.LastTurn, two.LastTurn))).ToArray();
        }
        return shared;

        static SimReplay Shared(SimReplay one, SimReplay two) => one.Key == two.Key ? one : new SimReplay(Card: null, ReplayApart);
    }

    /// <summary>
    /// CardCmd.AutoPlay(choiceContext, card.CreateDupe(player), null) of the last card <paramref name="query"/> finds in the owner's last turn (both
    /// branches): nothing where there's none, the owner is out of the fight, the card is Unplayable or a listener refuses it, or it finds no enemy to aim
    /// at (the copy leaves the fight: MoveToResultPileWithoutPlaying of a copy). Aimed at an enemy, it's at a random hittable one, a branch each. It
    /// costs nothing, and once played it's nowhere (SimCard.Dupe). A play that asks what a turn's start leaves out is unknown (AsksWhatIsLeftOut).
    /// </summary>
    internal static IEnumerable<SimState> AutoPlayLastPlayed(SimState state, int owner, HistoryQuery query)
    {
        if (!state.TakesPart(owner)) return new[] { state };
        var replay = state.Player(owner)!.LastPlays?.FirstOrDefault(last => last.Query == query)?.LastTurn ?? new SimReplay(Card: null, ReplayNotRead);
        if (replay.Unknown != null) return Unknown(replay.Unknown);
        var plays = replay.Card?.Plays;
        if (plays is not { Count: > 0 } || RefusesToPlay(state, plays)) return new[] { state };
        foreach (var play in plays)
            if (AsksWhatIsLeftOut(play) is { } asked) return Unknown($"{replay.Card!.Name}, replayed as your next turn starts, {asked}");
        IReadOnlyList<SimPlay> aimed = plays;
        if (Who.IsEnemy(plays[0].TargetId))
        {
            var hittable = state.Enemies.Where(enemy => enemy is { Alive: true, Hittable: true }).Select(enemy => enemy.Id).ToList();
            if (hittable.Exists(id => !plays.Any(play => play.TargetId == id))) return Unknown(ReplayTargetUnbuilt);
            aimed = plays.Where(play => hittable.Contains(play.TargetId)).ToList();
        }
        if (aimed.Count == 0) return new[] { state };
        var frame = state.SaveFrame();
        var result = new List<SimState>();
        var weight = state.Weight / aimed.Count;
        for (var i = 0; i < aimed.Count; i++)
        {
            var branch = state.Branch(last: i == aimed.Count - 1);
            branch.Weight = weight;
            var sub = new BranchSet(branch, nested: true);
            RunScript(sub, SimScript.Of(aimed[i], fromPile: true));
            foreach (var played in sub.States)
            {
                played.RestoreFrame(frame);
                result.Add(played);
            }
        }
        return result;

        SimState[] Unknown(string why)
        {
            state.Unmodelled ??= why;
            return new[] { state };
        }
    }

    /// <summary>
    /// What a play asks that a turn's start leaves out (decisions #304, #308: your hand and piles, orbs, arrows and Osty), or that was worked out as the
    /// board was read, a turn earlier; null: it runs there as it would from your hand. Only actions known to ask none of it pass, so a new one is unknown
    /// until it's looked at.
    /// </summary>
    internal static string? AsksWhatIsLeftOut(SimPlay play) =>
        play.ByOsty ? "is made by Osty, who isn't followed there" : AskedIn(play.Before) ?? AskedIn(play.Body) ?? AskedIn(play.After);

    private static string? AskedIn(IEnumerable<SimAction>? actions) => actions?.Select(Asked).FirstOrDefault(asked => asked != null);

    private static string? Asked(SimAction action)
    {
        const string cards = "asks the cards in your hand or piles, which aren't followed there", board = "asks numbers worked out as the board was read";
        switch (action)
        {
            case FirstPlayOnly firstPlay: return AskedIn(firstPlay.Actions) ?? AskedIn(firstPlay.LaterPlays);
            case WhenAction tested: return Asked(tested.Condition) ? board : AskedIn(tested.Then);
            case AttackAction attack:
                return attack.HitsFrom != SimCount.Given ? cards : attack.ByOsty ? "is made by Osty, who isn't followed there" : attack.HitsKept != null || attack.NeedsArrow ? board : Asked(attack.Damage) ? board : null;
            case DamageAction damage: return Asked(damage.Damage) ? board : null;
            case CardEventAction made: return made.CountFrom != SimCount.Given ? cards : null;
            case GainBlockAction or ApplyPowerAction or LoseHpAction or HealAction or GainMaxHpAction or LoseMaxHpAction or StunTargetAction or BeginAttackContextAction
                or EndAttackContextAction or KeepTargetDebuffsAction or SpreadKeptDebuffsAction or StripBlockAction or RemoveTargetPowerAction or RemoveOwnPowerAction
                or TriggerPoisonAction or GainGoldAction or ProcurePotionAction or NotModelledAction or UnreadAction or CardResolvedAction:
                return null;
            default: return cards;
        }
    }

    /// <summary>A damage whose number was worked out on each enemy as the board was read (a calculated value whose count the simulator doesn't keep).</summary>
    private static bool Asked(DamageSpec damage) => damage.Multiplied is { } multiplied ? !FollowedThere(multiplied.Count) : damage is { Base: 0m, Logged: null };

    private static bool Asked(SimCondition condition) => condition switch
    {
        NotCondition negated => Asked(negated.Inner),
        AllCondition all => all.Parts.Any(Asked),
        AnyCondition any => any.Parts.Any(Asked),
        CountCondition count => !FollowedThere(count),
        _ => true,
    };

    private static bool FollowedThere(CountCondition count) => count.Counted is SimCounted.History or SimCounted.PlaysFinishedThisTurn or SimCounted.TargetPower
        or SimCounted.TargetDebuffs or SimCounted.TargetHp or SimCounted.OwnerPower or SimCounted.OwnerBlock;
}
