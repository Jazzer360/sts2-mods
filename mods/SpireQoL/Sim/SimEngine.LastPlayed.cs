using System.Text.Json.Serialization;

namespace SpireQoL.Sim;

/// <summary>
/// A card a relic or power replays as your next turn starts (decision #910): its play then, or why it isn't known; neither: there's no such card, and
/// nothing is replayed.
/// </summary>
public sealed record SimReplay(SimHandCard? Card, string? Unknown)
{
    public static readonly SimReplay None = new(Card: null, Unknown: null);

    /// <summary>
    /// The listeners' hooks set off by the commands of its play that change only what a projection doesn't follow (your cards and piles, your energy:
    /// ReadModels.LeftOutTells, read from the card's code), where its play leaves some out (SimEngine.WaysItMayGo); null: not read.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? LeftOutTells { get; init; }

    /// <summary>Those commands move no card into a run's deck (SkipListener.OnlyIntoTheDeck hears none of them).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NotIntoTheDeck { get; init; }

    /// <summary>
    /// How often each of its attacks hits, and for how much, was worked out as the board was read from what isn't followed until then (its X, the cards in
    /// your hand, a calculated hit count): its play is followed only where that changes nothing the projection follows.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NumbersUnknown { get; init; }

    /// <summary>The least its calculated damage can be (its CalculationBase), where its count isn't one the simulator keeps.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public decimal LeastDamage { get; init; }

    /// <summary>
    /// What tells two branches' apart: a query's card played before the run is one object in every branch of it; one auto-played in it (SimReplayAhead) is what
    /// its copy is, whichever of two alike in your hand was picked.
    /// </summary>
    [JsonIgnore] internal int Key => Unknown?.GetHashCode() ?? (Card == null ? 0 : !PlayedInTheRun ? 1 : Card.Key.GetHashCode());
    /// <summary>Its card was auto-played in the run, as your turn ended (SimReplayAhead).</summary>
    [JsonIgnore] internal bool PlayedInTheRun { get; init; }
}

/// <summary>
/// How a copy of an Attack in your hand would be replayed as your next turn starts, were it auto-played as this one ends (Stampede's pick, decision #928): the
/// card as the board read it, and the replay.
/// </summary>
public sealed record SimReplayAhead(SimHandCard Card, SimReplay Replay);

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
    /// replayed is that one, as the board read it in your hand (SimPlayer.ReplaysAhead), or unknown where it wasn't read: from a pile, or changed since.
    /// </summary>
    private static void NoteLastPlay(SimState state, HistoryEvent entry, SimCard played)
    {
        foreach (var id in state.PlayerIds)
        {
            var kept = state.Player(id)?.LastPlays;
            if (kept == null || !kept.Any(last => last.ThisTurn.Unknown == null && Finds(last, entry, id))) continue;
            var ahead = played.HandId == 0 ? null : state.Player(id)!.ReplaysAhead?.FirstOrDefault(other => other.Card.Id == played.HandId);
            // Its play changed the card itself (Rampage's damage): the copy is of what it is after.
            if (ahead != null && (played.Grows != 0 || played.GrowthUnread)) ahead = null;
            var replay = ahead != null ? ahead.Replay with { PlayedInTheRun = true } : new SimReplay(Card: null, ReplaysAnAutoPlay);
            state.MutablePlayer(id).LastPlays = kept.Select(last => Finds(last, entry, id) ? last with { ThisTurn = replay } : last).ToArray();
        }

        static bool Finds(SimLastPlay last, HistoryEvent entry, int player) => entry.CountsFor(last.Query, player);
    }

    /// <summary>
    /// A card of the hand is auto-played: one that isn't as the board read it (replays, an upgrade or an affliction it got since) isn't the card its replay was
    /// read for (SimPlayer.ReplaysAhead).
    /// </summary>
    private static void KeepReplayAhead(SimPlayer player, SimHandCard card)
    {
        if (player.ReplaysAhead is { } ahead && ahead.Any(other => other.Card.Id == card.Id && other.Card.Key != card.Key))
            player.ReplaysAhead = ahead.Where(other => other.Card.Id != card.Id).ToArray();
    }

    /// <summary>A player's next turn starts: what they played on the turn that ended is their last turn's, with nothing played on the new one yet.</summary>
    private static void LastPlaysMoveOn(SimPlayer player)
    {
        player.ReplaysAhead = null;
        if (player.LastPlays is { } kept) player.LastPlays = kept.Select(last => new SimLastPlay(last.Query, ThisTurn: SimReplay.None, LastTurn: last.ThisTurn)).ToArray();
    }

    /// <summary>
    /// What the branches a phase left disagree on about a player's orbs and arrows (Certain keeps the first branch's of each): a card replayed after it that asks
    /// them isn't known (decision #928). Nothing else moves them in a projection but what it follows.
    /// </summary>
    private static bool OrbsOrArrowsApart(List<SimState> states, int id)
    {
        var first = states[0];
        var one = first.Player(id)!;
        for (var i = 1; i < states.Count; i++)
        {
            var other = states[i].Player(id)!;
            if (one.Arrows != other.Arrows || one.OrbCapacity != other.OrbCapacity || !SameOrbs(one, other)) return true;
            foreach (var enemy in first.Enemies)
            {
                var its = states[i].Enemy(enemy.Id);
                if (its == null || its.Alive != enemy.Alive || its.Powers[Impaled] != enemy.Powers[Impaled]) return true;
            }
        }
        return false;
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
    /// costs nothing, and once played it's nowhere (SimCard.Dupe). A play that asks what a turn's start leaves out is unknown (WaysItMayGo), unless every way
    /// it may go leaves what a projection follows the same (decision #928).
    /// </summary>
    internal static IEnumerable<SimState> AutoPlayLastPlayed(SimState state, int owner, HistoryQuery query)
    {
        if (!state.TakesPart(owner)) return new[] { state };
        var replay = state.Player(owner)!.LastPlays?.FirstOrDefault(last => last.Query == query)?.LastTurn ?? new SimReplay(Card: null, ReplayNotRead);
        if (replay.Unknown != null) return Unknown(replay.Unknown);
        var plays = replay.Card?.Plays;
        if (plays is not { Count: > 0 } || RefusesToPlay(state, plays)) return new[] { state };
        foreach (var play in plays)
            if (WaysItMayGo(play, replay, out _).Asked is { } asked) return Unknown($"{replay.Card!.Name}, replayed as your next turn starts, {asked}");
        if (state.Player(owner)!.OrbsOrArrowsApart && plays.Any(AsksOrbsOrArrows)) return Unknown($"{replay.Card!.Name}, replayed as your next turn starts, asks orbs or arrows a roll decided");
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
            var ways = WaysItMayGo(aimed[i], replay, out var leavesOut).Ways;
            if (leavesOut)
                SkipHeard(branch, replay.LeftOutTells ?? new[] { SkipListening.NotRead }, owner, $"{replay.Card!.Name}, replayed as your next turn starts,", powerTold: SkipListening.AnyPower,
                    notIntoTheDeck: replay.NotIntoTheDeck, always: true);
            // Each other way it may go, from the same state: what a projection follows must come out the same, or it isn't known.
            var others = new List<SimState>();
            for (var way = 1; way < ways.Count; way++) others.AddRange(Played(ways[way], branch.Branch(last: false)));
            var first = Played(ways[0], branch);
            if (others.Count > 0 && (others.Exists(other => !FollowedAlike(first[0], other)) || first.Exists(other => !FollowedAlike(first[0], other))))
                foreach (var played in first) played.Unmodelled ??= $"{replay.Card!.Name}, replayed as your next turn starts, {AsksTheBoard}";
            result.AddRange(first);
        }
        return result;

        List<SimState> Played(SimPlay play, SimState from)
        {
            // A count of the fight's log that has none there falls back to the board's, a turn old: not known (SimState.BoardCountUsed).
            var used = from.BoardCountUsed;
            from.BoardCountUsed = null;
            var sub = new BranchSet(from, nested: true);
            RunScript(sub, SimScript.Of(play, fromPile: true));
            foreach (var played in sub.States)
            {
                played.RestoreFrame(frame);
                if (played.BoardCountUsed != null) played.Unmodelled ??= $"{replay.Card!.Name}, replayed as your next turn starts, asks {played.BoardCountUsed}";
                played.BoardCountUsed ??= used;
            }
            return sub.States;
        }

        SimState[] Unknown(string why)
        {
            state.Unmodelled ??= why;
            return new[] { state };
        }
    }

    /// <summary>
    /// Two outcomes of a replayed card are the same in all a projection follows (Certain, HitsOnYou), and in what its later turns ask that the replay may
    /// have changed: each creature's powers, fields, stun and block, each player's relics, orbs and arrows, and the counts of the fight's log the board asks.
    /// Not anyone's HP, which no later turn of a projection follows (decision #308).
    /// </summary>
    private static bool FollowedAlike(SimState one, SimState other)
    {
        if (one.Unmodelled != null || other.Unmodelled != null || one.Enemies.Count != other.Enemies.Count) return false;
        foreach (var enemy in one.Enemies)
        {
            var its = other.Enemy(enemy.Id);
            if (its == null || its.Alive != enemy.Alive || its.Block != enemy.Block || its.Stunned != enemy.Stunned || its.NextAfterStun != enemy.NextAfterStun
                || its.StunnedMove != enemy.StunnedMove || its.OffItsForecast != enemy.OffItsForecast || !SameSet(its.Powers, enemy.Powers) || !SameSet(its.Fields, enemy.Fields)) return false;
        }
        foreach (var id in one.PlayerIds)
        {
            var (mine, its) = (one.Player(id)!, other.Player(id)!);
            if (mine.Block != its.Block || mine.Arrows != its.Arrows || mine.OrbCapacity != its.OrbCapacity || !SameOrbs(mine, its)
                || !SameSet(mine.Powers, its.Powers) || !SameSet(mine.Relics, its.Relics) || !SameSet(mine.Fields, its.Fields) || !SameSet(mine.Turn, its.Turn) || !SameSet(mine.Fight, its.Fight)) return false;
        }
        return true;
    }

    private static bool SameOrbs(SimPlayer one, SimPlayer other)
    {
        if (one.Orbs.Count != other.Orbs.Count) return false;
        for (var i = 0; i < one.Orbs.Count; i++)
        {
            var (mine, its) = (one.Orbs[i], other.Orbs[i]);
            if (mine.Kind != its.Kind || mine.Passive != its.Passive || mine.Evoke != its.Evoke || !SameSet(mine.Fields, its.Fields)) return false;
        }
        return true;
    }

    private static bool SameSet<TName>(NamedSet<TName> one, NamedSet<TName> other) where TName : IEquatable<TName>
    {
        if (ReferenceEquals(one, other)) return true;
        foreach (var entry in one.Items)
            if (!other.Has(entry.Name) || other[entry.Name] != entry.Amount || other.DataOf(entry.Name) != entry.Data) return false;
        foreach (var entry in other.Items)
            if (!one.Has(entry.Name)) return false;
        return true;
    }

    private const string AsksTheCards = "asks the cards in your hand or piles, which aren't followed there", AsksTheBoard = "asks numbers worked out as the board was read", AsksOsty = "is made by Osty, who isn't followed there";

    /// <summary>A play with this many tests that aren't known there goes too many ways to try them all.</summary>
    private const int MostUnknownTests = 3;

    /// <summary>
    /// The ways a replayed card's play may go as your next turn starts (decision #928), the first as the board has it; or what it asks that can't be told
    /// (Asked). A turn's start leaves out your hand and piles (decisions #304, #308) and follows no one's HP, and what the board's read worked out is a turn
    /// old:
    ///  - A step that only moves cards between your hand and piles, or changes them there, is left out as a draw is (<paramref name="leavesOut"/>: the
    ///    listeners its commands tell are asked, SimReplay.LeftOutTells).
    ///  - A test that isn't known goes both ways.
    ///  - An attack whose damage or hits aren't known is tried at its least and at more than it can be: what counts its hits or its damage keeps the count in
    ///    what FollowedAlike compares.
    /// What's played is known where every way leaves the same (AutoPlayLastPlayed). Only actions known to ask nothing else pass, so a new one is unknown until
    /// it's looked at.
    /// </summary>
    internal static (IReadOnlyList<SimPlay> Ways, string? Asked) WaysItMayGo(SimPlay play, SimReplay replay, out bool leavesOut)
    {
        leavesOut = false;
        var body = WithoutLeftOut(play.Body, ref leavesOut);
        var before = WithoutLeftOut(play.Before, ref leavesOut);
        var after = WithoutLeftOut(play.After, ref leavesOut);
        if (play.ByOsty) return (Array.Empty<SimPlay>(), AsksOsty);
        if ((AskedIn(before) ?? AskedIn(body) ?? AskedIn(after)) is { } asked) return (Array.Empty<SimPlay>(), asked);
        var tests = body.OfType<WhenAction>().Where(tested => Asked(tested.Condition)).ToList();
        var attacks = Attacks(body).Where(attack => replay.NumbersUnknown || AsksItsNumbers(attack)).ToList();
        if (Attacks(before.Concat(after)).Any() || before.Concat(after).OfType<WhenAction>().Any(tested => Asked(tested.Condition)) || tests.Count > MostUnknownTests || attacks.Count > 1
            || body.OfType<WhenAction>().Any(tested => Nested(tested.Then).Any(inner => Asked(inner.Condition)))
            || replay.NumbersUnknown && (attacks.Count == 0 || !OnlyAttacks(body))) return (Array.Empty<SimPlay>(), AsksTheBoard);
        // An unknown test's step is there or it isn't; an unknown attack is as the board has it, at its least, and at more than it can be.
        var ways = new List<IReadOnlyList<SimAction>> { body };
        foreach (var tested in tests)
            ways = ways.SelectMany(way => new[] { Replaced(way, tested, tested.Then), Replaced(way, tested, Array.Empty<SimAction>()) }).ToList();
        foreach (var attack in attacks)
            ways = ways.SelectMany(way => Bounds(attack, replay).Select(bound => (IReadOnlyList<SimAction>)way.Select(action => WithAttack(action, attack, bound)).ToList()).Prepend(way)).ToList();
        return (ways.Select(way => play.Doing(before, way, after)).ToList(), null);
    }

    private static IReadOnlyList<SimAction> Replaced(IReadOnlyList<SimAction> way, WhenAction tested, IReadOnlyList<SimAction> then) =>
        way.SelectMany(action => ReferenceEquals(action, tested) ? then : new[] { action }).ToList();

    /// <summary>An action with <paramref name="attack"/> in it, itself or under a known test, as <paramref name="bound"/>.</summary>
    private static SimAction WithAttack(SimAction action, AttackAction attack, AttackAction bound) => ReferenceEquals(action, attack) ? bound
        : action is WhenAction tested ? tested with { Then = tested.Then.Select(then => WithAttack(then, attack, bound)).ToList() } : action;

    /// <summary>More damage than a card deals, and more hits: past whatever a listener on the board counts to.</summary>
    private const int MoreDamage = 999, MoreHits = 12;

    /// <summary>An attack whose numbers aren't known, at the least and past the most they can be: its damage, its hits (none, one, many), or both.</summary>
    private static IEnumerable<AttackAction> Bounds(AttackAction attack, SimReplay replay)
    {
        var hitsUnknown = replay.NumbersUnknown || AsksItsHits(attack);
        var least = attack.Damage.Multiplied is { Per: >= 0m } ? attack.Damage.Base : replay.LeastDamage;
        var damages = Asked(attack.Damage) ? new[] { attack.Damage with { Base = least, BaseOn = null, Multiplied = null, Logged = null }, attack.Damage with { Base = MoreDamage, BaseOn = null, Multiplied = null, Logged = null } }
            : new[] { attack.Damage };
        foreach (var damage in damages)
            if (!hitsUnknown) yield return attack with { Damage = damage };
            else
                foreach (var hits in new[] { 0, 1, MoreHits })
                    yield return attack with { Damage = damage, Hits = hits, HitsFrom = SimCount.Given, HitsLogged = null, HitsKept = null, HitsBase = 0, HitsWithHooks = null };
    }

    /// <summary>The attacks of <paramref name="actions"/>, those under a test included.</summary>
    private static IEnumerable<AttackAction> Attacks(IEnumerable<SimAction> actions) =>
        actions.SelectMany(action => action is WhenAction tested ? Attacks(tested.Then) : action is AttackAction attack ? new[] { attack } : Array.Empty<AttackAction>());

    private static IEnumerable<WhenAction> Nested(IEnumerable<SimAction> actions) => actions.OfType<WhenAction>().SelectMany(tested => Nested(tested.Then).Prepend(tested));

    /// <summary>What it does besides its attacks, and draws, is nothing a number could change: a power or a block of an unknown amount isn't an attack's.</summary>
    private static bool OnlyAttacks(IEnumerable<SimAction> actions) => actions.All(action => action switch
    {
        WhenAction tested => OnlyAttacks(tested.Then),
        AttackAction { StretchFromDamage: false } or AskAction or KeepAmountAction or BeginAttackContextAction or EndAttackContextAction or CardEventAction { Event: CardEvent.Drawn } => true,
        _ => false,
    });

    /// <summary>The actions but those a turn's start leaves out (LeavesOut), a test of nothing else gone with them.</summary>
    private static IReadOnlyList<SimAction> WithoutLeftOut(IReadOnlyList<SimAction> actions, ref bool leavesOut)
    {
        var kept = new List<SimAction>(actions.Count);
        foreach (var action in actions)
        {
            if (LeavesOut(action)) { leavesOut = true; continue; }
            if (action is WhenAction tested)
            {
                var then = WithoutLeftOut(tested.Then, ref leavesOut);
                if (then.Count == tested.Then.Count) kept.Add(tested);
                else if (then.Count > 0) kept.Add(tested with { Then = then });
            }
            else kept.Add(action);
        }
        return kept;
    }

    /// <summary>
    /// An action that only moves cards between your hand and piles, or changes them there: nothing a projection follows (decision #928). Not one that plays a
    /// card or sets off a card's own reaction (a discard may play a Sly card, an exhaust the exhausted card's own effect).
    /// </summary>
    private static bool LeavesOut(SimAction action) => action switch
    {
        PickDiscardOntoDrawTopAction or TakeToHandAction or UpgradeCardsAction or EtherealInHandAction or RetainInHandAction or ChangeCostsAction => true,
        TakeFromHandAction { Event: null, EventIfNot: null, Made: null, EachCard.Count: 0, ActingWhenExhausted: null, ThenDraws: null } => true,
        CardEventAction { Event: CardEvent.Generated, CountFrom: not SimCount.Given } => true,
        _ => false,
    };

    /// <summary>A play that asks the orbs or arrows a projection carries, which a roll may have left apart (OrbsOrArrowsApart).</summary>
    private static bool AsksOrbsOrArrows(SimPlay play) => play.Before.Concat(play.Body).Concat(play.After).Any(AsksThem);

    private static bool AsksThem(SimAction action) => action switch
    {
        OrbAction or OrbPassiveAction or ShootAction or ImpaleAction or DislodgeAllAction or AskAction { Condition: TargetImpaledCondition } => true,
        AttackAction { NeedsArrow: true } => true,
        WhenAction tested => AsksThemIn(tested.Condition) || tested.Then.Any(AsksThem),
        _ => false,
    };

    private static bool AsksThemIn(SimCondition condition) => condition switch
    {
        NotCondition negated => AsksThemIn(negated.Inner),
        AllCondition all => all.Parts.Any(AsksThemIn),
        AnyCondition any => any.Parts.Any(AsksThemIn),
        TargetImpaledCondition or ShotHadArrowCondition => true,
        _ => false,
    };

    private static string? AskedIn(IEnumerable<SimAction>? actions) => actions?.Select(Asked).FirstOrDefault(asked => asked != null);

    /// <summary>What an action asks that a turn's start leaves out, whatever its numbers (null: nothing): an unknown number or test is WaysItMayGo's.</summary>
    private static string? Asked(SimAction action)
    {
        switch (action)
        {
            // With what a replay's later plays do instead, its test was read on the board before the play: a turn old.
            case FirstPlayOnly firstPlay: return firstPlay.LaterPlays != null ? AsksTheBoard : AskedIn(firstPlay.Actions);
            case WhenAction tested: return AsksOstyIn(tested.Condition) ? AsksOsty : AskedIn(tested.Then);
            case AttackAction attack: return attack.ByOsty ? AsksOsty : null;
            case DamageAction damage: return Asked(damage.Damage) ? AsksTheBoard : null;
            case CardEventAction made: return made.CountFrom != SimCount.Given && made.Event != CardEvent.Drawn ? AsksTheCards : null;
            case KeepAmountAction or AskAction or GainBlockAction or ApplyPowerAction or LoseHpAction or HealAction or GainMaxHpAction or LoseMaxHpAction or StunTargetAction or BeginAttackContextAction
                or EndAttackContextAction or KeepTargetDebuffsAction or SpreadKeptDebuffsAction or StripBlockAction or RemoveTargetPowerAction or RemoveOwnPowerAction
                or TriggerPoisonAction or GainGoldAction or ProcurePotionAction or NotModelledAction or UnreadAction or CardResolvedAction
                or OrbAction or OrbPassiveAction or ShootAction or ImpaleAction or DislodgeAllAction:
                return null;
            default: return AsksTheCards;
        }
    }

    private static bool AsksOstyIn(SimCondition condition) => condition switch
    {
        NotCondition negated => AsksOstyIn(negated.Inner),
        AllCondition all => all.Parts.Any(AsksOstyIn),
        AnyCondition any => any.Parts.Any(AsksOstyIn),
        OstyMissingCondition => true,
        _ => false,
    };

    private static bool AsksItsNumbers(AttackAction attack) => AsksItsHits(attack) || Asked(attack.Damage);

    private static bool AsksItsHits(AttackAction attack) => attack.HitsFrom != SimCount.Given || attack.HitsKept != null;

    /// <summary>A damage whose number was worked out on each enemy as the board was read (a calculated value whose count the simulator doesn't keep).</summary>
    private static bool Asked(DamageSpec damage) => damage.Multiplied is { } multiplied ? !FollowedThere(multiplied.Count) : damage is { Base: 0m, Logged: null };

    private static bool Asked(SimCondition condition) => condition switch
    {
        NotCondition negated => Asked(negated.Inner),
        AllCondition all => all.Parts.Any(Asked),
        AnyCondition any => any.Parts.Any(Asked),
        CountCondition count => !FollowedThere(count),
        TargetImpaledCondition or ShotHadArrowCondition or KnownCondition => false,
        _ => true,
    };

    /// <summary>A count known as your next turn starts. Not anyone's HP (decision #308), nor a pile's cards, which a turn's start may move.</summary>
    private static bool FollowedThere(CountCondition count) => count.Counted is SimCounted.History or SimCounted.PlaysFinishedThisTurn or SimCounted.TargetPower
        or SimCounted.TargetDebuffs or SimCounted.OwnerPower or SimCounted.OwnerBlock;
}
