namespace SpireQoL.Sim;

/// <summary>Conditions apart from effects (decision #190): a condition asked of each branch's own state when the action it guards runs.</summary>
public static partial class SimEngine
{
    /// <summary>Where a play's shot keeps whether it had an arrow (SimState.PlayTests: 1 it had, 2 it didn't): ShotHadArrowCondition.</summary>
    internal const string ShotKey = "shot";

    /// <summary>Why a branch's condition couldn't be told (it runs as if it held, and the play is unknown).</summary>
    internal const string HandMatchingUnknown = "a condition on the kind of cards in your hand, after cards joined it whose kind wasn't read";

    /// <summary>Why a count of the fight's log couldn't be told (decision #191): an event it may count had a card whose kind wasn't read.</summary>
    internal const string HistoryUnknown = "a count of the fight's log, after an event whose card's kind wasn't read";

    /// <summary>
    /// A WhenAction: its actions on the branches where its condition holds; the others go on untouched. A branch whose condition can't be
    /// told runs them, and is unknown (SimState.Unmodelled).
    /// </summary>
    private static void RunWhen(BranchSet branches, WhenAction whenAction)
    {
        var holding = new List<SimState>();
        var others = new List<SimState>();
        foreach (var branch in branches.States)
        {
            var holds = Holds(branch, whenAction.Condition);
            if (holds == null) branch.Unmodelled ??= HandMatchingUnknown;
            (holds != false ? holding : others).Add(branch);
        }
        if (holding.Count == 0 || whenAction.Then.Count == 0) return;
        if (others.Count == 0)
        {
            foreach (var action in whenAction.Then) Run(branches, action);
            return;
        }
        branches.States = holding;
        branches.Aside += others.Count;
        try
        {
            foreach (var action in whenAction.Then) Run(branches, action);
        }
        finally
        {
            // Stopped at a cap or not, the branches set aside are kept (as they are), after the ones the actions ran on.
            branches.Aside -= others.Count;
            branches.States.AddRange(others);
        }
    }

    /// <summary>An AskAction: the condition asked now on each branch, its tests' answers kept for the rest of the play.</summary>
    private static void RunAsk(BranchSet branches, AskAction askAction) =>
        branches.Do(branch => { if (Holds(branch, askAction.Condition) == null) branch.Unmodelled ??= HandMatchingUnknown; });

    /// <summary>
    /// Whether the condition holds on the state now: null when it can't be told. A test of the card's code (one with an At) is asked once a
    /// play: its first answer is kept (SimState.PlayTests) and given again.
    /// </summary>
    internal static bool? Holds(SimState state, SimCondition condition, int monster = Who.None)
    {
        if (condition.At is { } at && state.PlayTests.Has(at)) return state.PlayTests[at] switch { 1 => true, 2 => false, _ => null };
        var holds = HoldsNow(state, condition, monster);
        // In a projection, an enemy's HP is a range where it lost HP the projection didn't follow (decision #855): asked again at the least it may hold
        // (a creature those losses may have killed not alive there), and where the two answers differ, not known.
        if (holds != null && state.Forecasting && !state.EnemyHpLessUnfollowed && AsksTheHpRange(condition) && state.AnyEnemyLossNotFollowed()
            && HoldsAtTheLeastHp(state, condition, monster) != holds)
        {
            state.Unmodelled ??= HpRangeSplitsATest;
            holds = null;
        }
        if (condition.At is { } asked) state.PlayTests = state.PlayTests.With(asked, holds switch { true => 1, false => 2, _ => 3 });
        return holds;
    }

    /// <summary>The condition asked at the least HP each enemy may hold by now (decision #855: SimState.EnemyHpLessUnfollowed), set for that question only.</summary>
    private static bool? HoldsAtTheLeastHp(SimState state, SimCondition condition, int monster) =>
        state.AskedLessUnfollowed(HoldsNowAsked, (condition, monster));

    /// <summary>HoldsNow as a scoped question (SimState.AskedLessUnfollowed), kept once so asking it allocates nothing.</summary>
    private static readonly SimState.ScopedQuestion<(SimCondition Condition, int Monster), bool?> HoldsNowAsked =
        static (SimState state, in (SimCondition Condition, int Monster) asked) => HoldsNow(state, asked.Condition, asked.Monster);

    /// <summary>Why a projection's test of an enemy's HP isn't known (decision #855): its answer differs across the HP its losses not followed leave.</summary>
    internal const string HpRangeSplitsATest = "a test of an enemy's HP or life, which an HP loss the forecast doesn't follow may have lowered by then";

    /// <summary>Why a test of an enemy's HP that's a roll isn't known (decision #933): its answer differs across the values it may be.</summary>
    internal const string HpRollSplitsATest = "a test of an enemy's HP, which was rolled as it joined or hatched";

    /// <summary>
    /// Why a projection's test its two ends don't decide isn't known (decision #858: ReadModel.EndsDontDecide): two creatures' HP compared, a list of the
    /// living filtered by HP.
    /// </summary>
    internal const string HpRangeCantTellATest = "a test of two creatures' HP, or of the living by their HP, which HP losses the forecast doesn't follow may change by then";

    /// <summary>
    /// The condition asks an enemy's HP or whether one is alive (decision #855): the play's target's HP, the asking monster's HP, its side's living
    /// creatures, the encounter's free slots; what a loss the projection didn't follow can change. Not the asking monster's own life (decision #860): its
    /// move runs only while it lives, so it reads alive (SimCounted.MonsterAlive).
    /// </summary>
    internal static bool AsksTheHpRange(SimCondition condition) => condition switch
    {
        CountCondition counted => counted.Counted is SimCounted.TargetHp or SimCounted.MonsterHp or SimCounted.MonsterSideAlive or SimCounted.FreeSlots,
        NotCondition not => AsksTheHpRange(not.Inner),
        AllCondition all => all.Parts.Any(AsksTheHpRange),
        AnyCondition any => any.Parts.Any(AsksTheHpRange),
        _ => false,
    };

    /// <summary>
    /// A condition asked of a projection's state that asks an enemy's HP or life where some living enemy lost HP the projection didn't follow (decision
    /// #855): its answer may differ across that range, so where it can't be told (Holds' null) it's not answered as the game's lambda answers now either.
    /// </summary>
    internal static bool AsksAnHpRange(SimState state, SimCondition condition) =>
        state.Forecasting && AsksTheHpRange(condition) && state.AnyEnemyLossNotFollowed();

    private static bool? HoldsNow(SimState state, SimCondition condition, int monster)
    {
        var owner = state.CurrentPlay?.Owner ?? Who.You;
        var target = state.CurrentPlay?.Target ?? Who.None;
        switch (condition)
        {
            case AttackKilledCondition:
                return state.AttackKilled;
            case OstyMissingCondition:
                return state.Player(owner) is not { OstyHp: > 0 };
            case TargetImpaledCondition impaled:
                if (state.Enemy(target) is null) return false;
                return impaled.ByOwner ? IsImpaledBy(state, target, owner) : IsImpaled(state, target);
            case ShotHadArrowCondition:
                return state.PlayTests.Has(ShotKey) && state.PlayTests[ShotKey] == 1;
            case TargetIntendsToAttackCondition:
                return state.Enemy(target) is { Alive: true, IntendsToAttack: true, Stunned: false };
            case TargetDeathSetsOffFatalCondition:
                // Every power on it answers ShouldOwnerDeathTriggerFatal true, read from its powers' code (DeathSetsOffFatal: asked as the test runs where one
                // isn't a constant, decision #622); one that can't say makes it unknown.
                var fated = state.Enemy(target);
                if (fated == null) return false;
                if (DeathSetsOffFatal(state, fated) is { } fatal) return fatal;
                state.Unmodelled ??= $"whether {fated.Name}'s death sets off Fatal, which its powers' code doesn't say as the fight stands";
                return null;
            case KnownCondition known:
                return known.Holds;
            case AimedCopyCondition aimed:
            {
                // FirstOrDefault(OfType<T>(holder.Powers), s => s.Target == player) != null (decision #322): no holder, no player, no copy.
                var holder = AimHolderOf(state, aimed.Holder, aimed.HolderPower);
                var player = AimedPlayerOf(state, aimed.Aim);
                return holder != Who.None && player != Who.None && AimedAmount(state, holder, aimed.Power, player) != 0;
            }
            case CountCondition counted:
                return CountOf(state, counted, owner, monster) is { } count ? Compares(count, counted.Compare, counted.Than) : null;
            case NotCondition not:
                return Holds(state, not.Inner, monster) is { } inner ? !inner : null;
            case AllCondition all:
            {
                // Asked in order, as the code's && does: a part after one that fails isn't asked.
                foreach (var part in all.Parts)
                    switch (Holds(state, part, monster))
                    {
                        case false: return false;
                        case null: return null;
                    }
                return true;
            }
            case AnyCondition any:
            {
                foreach (var part in any.Parts)
                    switch (Holds(state, part, monster))
                    {
                        case true: return true;
                        case null: return null;
                    }
                return false;
            }
            default:
                throw new NotSupportedException($"No test for {condition.GetType().Name}");
        }
    }

    /// <summary>A counted condition's count on the state; null when it can't be told (a filter's cards after one joined unread).</summary>
    private static int? CountOf(SimState state, CountCondition counted, int owner, int monster)
    {
        switch (counted.Counted)
        {
            case SimCounted.HandCards:
                return state.Player(owner) is { } player ? Math.Max(0, ReadsHandSize(state, player).HandCount - player.PlayingFromHand) : 0;
            case SimCounted.HandMatching:
                if (counted.Filter == null) return null;
                if (!state.TakeMatching.Has(counted.Filter)) return counted.Matching; // outside a card play: as the adapter counted it
                return state.TakeMatching.DataOf(counted.Filter) != 0 ? null : state.TakeMatching[counted.Filter];
            case SimCounted.PlaysFinishedThisTurn:
                return state.Player(owner)?.Turn[SimKeys.Plays(PlayStage.Finished)] ?? 0;
            case SimCounted.CardPlaysFinished:
                return counted.Before + (state.CurrentPlay?.PlayIndex ?? 0);
            case SimCounted.ArrowsAvailable:
                return state.Player(owner)?.Arrows ?? 0;
            case SimCounted.ExhaustPile:
                return state.Player(owner)?.ExhaustPile ?? 0;
            // Followed by card (yours), else by count (a teammate's, decision #730).
            case SimCounted.DrawPile:
                return state.Player(owner) is { } drawer ? drawer.Draw?.Count ?? drawer.DrawPileCount : null;
            case SimCounted.DiscardPile:
                return state.Player(owner) is { } discarder ? discarder.Draw?.DiscardCount ?? discarder.DiscardPileCount : null;
            case SimCounted.OwnerBlock:
                return state.Player(owner)?.Block ?? 0;
            case SimCounted.Orbs:
                return state.Player(owner)?.Orbs.Count ?? 0;
            // Alive: his HP above 0 (OstyMissingCondition's test, Player.IsOstyAlive).
            case SimCounted.OstyMaxHp:
                return state.Player(owner) is not { OstyHp: > 0 } summoner ? 0 : summoner.OstyMaxHp == int.MaxValue ? null : summoner.OstyMaxHp;
            case SimCounted.OstyHp:
                return state.Player(owner) is { OstyHp: > 0 } living ? living.OstyHp : 0;
            case SimCounted.TargetPower:
            {
                var aimedAt = state.Enemy(state.CurrentPlay?.Target ?? Who.None);
                if (counted.Power == null || aimedAt is not { Alive: true }) return 0;
                return aimedAt.Powers[counted.Power.Value];
            }
            case SimCounted.TargetDebuffs:
                return state.Enemy(state.CurrentPlay?.Target ?? Who.None) is { Alive: true } debuffed ? LastingDebuffs(state, debuffed) : 0;
            case SimCounted.OwnerPower:
                return counted.Power is { } owned ? PowerOn(state, owner, owned) : 0;
            case SimCounted.OwnerMelodies:
            {
                var singer = state.Player(owner);
                if (singer == null) return 0;
                return counted.Melody is { } melody ? SimKeys.HoldsMelody(singer.Turn, melody) ? 1 : 0 : SimKeys.MelodyCount(singer.Turn);
            }
            case SimCounted.TargetHp:
            {
                var hpOf = state.CurrentPlay?.Target ?? Who.None;
                // An HP that's a roll (decision #593) can't be told.
                if (state.Enemy(hpOf) is { } enemy) return HpRollRead(state, enemy, "a test reads it") ? null : enemy.Alive ? Math.Max(0, state.HpAsAsked(enemy)) : 0;
                return state.Player(hpOf) is { } aimedPlayer ? Math.Max(0, aimedPlayer.Hp) : 0;
            }
            case SimCounted.MonsterHp:
                return state.Enemy(monster) is not { Alive: true } asking ? 0 : HpRollRead(state, asking, "its move tests it") ? null : state.HpAsAsked(asking);
            // Its own life reads alive across a projection's HP range (decision #860, as a read model's owner does: decision #857): its move is made only
            // while it lives, and the projection shows what it does while it lives (decision #308). A death the simulation follows (its own attack's
            // Thorns) still reads dead.
            case SimCounted.MonsterAlive:
                return state.Enemy(monster) is { Alive: true } ? 1 : 0;
            // A dead one kept in the fight holds the powers that stay on it (decision #607: Adaptable on the Test Subject, its Respawn's GetPower<T>()).
            case SimCounted.MonsterPower:
                return counted.Power is { } its && state.Enemy(monster) is { } holder && (holder.Alive || holder.KeptDead) ? holder.Powers[its] : 0;
            case SimCounted.MonsterState:
                return counted.Field is { } field && state.Enemy(monster) is { Alive: true } stateful && stateful.Fields.Has(field) ? stateful.Fields[field] : 0;
            case SimCounted.MonsterSideAlive:
                // Only those holding a power, where it names one (decision #431: Reattach's other segments).
                return state.Enemies.Count(enemy => state.AliveAsAsked(enemy) && !(counted.ExcludingItself && enemy.Id == monster) && (counted.Power is not { } held || enemy.Powers.Has(held)));
            case SimCounted.MonsterCounter:
                return counted.Field is { } counter && state.Enemy(monster) is { } counting && counting.Fields.Has(counter) ? counting.Fields[counter] : null;
            case SimCounted.FreeSlots:
            {
                var slots = state.EncounterSlots;
                if (slots == null) return null;
                var standing = 0;
                foreach (var enemy in state.Enemies) if (state.AliveAsAsked(enemy) && enemy.InSlot) standing++;
                return Math.Max(0, slots.Value - standing);
            }
            case SimCounted.SideNextMove:
            {
                var making = 0;
                foreach (var enemy in state.Enemies)
                {
                    if (!enemy.Alive || counted.ExcludingItself && enemy.Id == monster) continue;
                    if (enemy.NextMoveId == null) return null;
                    if (enemy.NextMoveId == counted.Move) making++;
                }
                return making;
            }
            case SimCounted.History:
                if (counted.Query == null) return null;
                var logged = HistoryCount(state, owner, counted.Query);
                if (logged == null) state.Unmodelled ??= HistoryUnknown;
                return logged;
            default:
                throw new NotSupportedException($"No count for {counted.Counted}");
        }
    }

    /// <summary>
    /// The enemy's powers that are debuffs at their amount and aren't temporary (SimCounted.TargetDebuffs, decision #668: Rend's power.TypeForCurrentAmount
    /// == PowerType.Debuff &amp;&amp; !(power is ITemporaryPower)), each instance the game holds (a power kept in copies, ReadModel.Instances: each
    /// application of an instanced one, each applier's of one per applier).
    /// </summary>
    internal static int LastingDebuffs(SimState state, SimEnemy enemy)
    {
        var count = 0;
        foreach (var entry in enemy.Powers.Items)
            if (entry.Amount != 0 && SimModels.IsDebuffAt(entry.Name, entry.Amount) && !SimModels.IsTemporary(entry.Name))
                count += SimModels.Get(entry.Name.Name) is ReadModel read ? read.Instances(state, enemy.Id) : 1;
        return count;
    }

    private static bool Compares(int count, SimCompare compare, int than) => compare switch
    {
        SimCompare.Equal => count == than,
        SimCompare.NotEqual => count != than,
        SimCompare.Less => count < than,
        SimCompare.LessOrEqual => count <= than,
        SimCompare.Greater => count > than,
        _ => count >= than,
    };

    /// <summary>What a condition's filter's name starts with (CountCondition.Filter): a filtered take's has none.</summary>
    public const string ConditionFilterPrefix = "if:";

    /// <summary>The name is a condition's filter's (its count is exact or not known), not a take's.</summary>
    internal static bool IsConditionFilter(string name) => name.StartsWith(ConditionFilterPrefix, StringComparison.Ordinal);

    /// <summary>The filters of the counted conditions in a play's actions (their cards in the hand as the card play starts), WhenActions' included.</summary>
    internal static IEnumerable<CountCondition> HandFilters(IEnumerable<SimAction> actions)
    {
        foreach (var action in Flattened(actions))
        {
            var condition = action switch { WhenAction guarded => guarded.Condition, AskAction ask => ask.Condition, _ => null };
            if (condition != null)
                foreach (var counted in ConditionParts(condition).OfType<CountCondition>())
                    if (counted is { Counted: SimCounted.HandMatching, Filter: not null })
                        yield return counted;
        }
    }

    /// <summary>The actions and every action a WhenAction among them guards, in order.</summary>
    internal static IEnumerable<SimAction> Flattened(IEnumerable<SimAction> actions)
    {
        foreach (var action in actions)
        {
            yield return action;
            if (action is WhenAction whenAction)
                foreach (var inner in Flattened(whenAction.Then))
                    yield return inner;
        }
    }

    /// <summary>The condition and every condition inside it.</summary>
    internal static IEnumerable<SimCondition> ConditionParts(SimCondition condition)
    {
        yield return condition;
        var inner = condition switch
        {
            NotCondition not => new[] { not.Inner },
            AllCondition all => all.Parts,
            AnyCondition any => any.Parts,
            _ => Array.Empty<SimCondition>(),
        };
        foreach (var part in inner)
            foreach (var nested in ConditionParts(part))
                yield return nested;
    }
}
