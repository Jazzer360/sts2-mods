namespace SpireQoL.Sim;

/// <summary>
/// An auto-play of an unordered pile's cards whose plays commute, one branch per set of cards (decision #679). The Devil playing ten cards off a pile of
/// thirteen follows every order of them (AutoPlayTop: a branch per profile for each card), and orders that reach the same state merge only after each
/// card, so the search still steps every set of cards in every order it was reached by. Where no card's play can tell in which order the cards were
/// played, every order of one set of cards reaches the same state: the set's plays are followed once, in one order (the pile's), the set's weight the
/// chance of drawing those cards off the pile (each card as likely as another: the multivariate hypergeometric chance of each profile's count).
/// <para>
/// Whether a play can tell is read from what it runs, not from a list of cards: its script (<see cref="PlaysInAnyOrder"/>: block for its player and
/// attacks at its target, each with the numbers its card was read with, nothing on a condition, nothing a count or the board decides), and the hooks
/// its card play, its attacks and its block run for every listener on the board (<see cref="ListenersBlindToOrder"/>: none may override one that acts
/// on a play, an attack, a hit or a block gain; a damage or block term only where what it reads can't change during the plays). A kill changes later
/// plays' targets: a set whose plays kill an enemy in some branch is followed in every order again from the start (<see cref="AutoPlayInAnyOrder"/>).
/// </para>
/// </summary>
public static partial class SimEngine
{
    /// <summary>
    /// The hooks a card play, an attack on an enemy or a block gain runs for the board's listeners (CardModel.OnPlayWrapper, AttackCommand, CreatureCmd.Damage,
    /// CreatureCmd.GainBlock: SimPipelines), apart from the damage and block terms: a listener overriding one of them may act on each play, so the
    /// order of the plays can change what it does.
    /// </summary>
    internal static readonly IReadOnlySet<string> HooksInAPlay = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(SimModel.BeforeCardPlayed), nameof(SimModel.AfterCardPlayed), nameof(SimModel.AfterCardPlayedLate), nameof(SimModel.AfterPlayResolved),
        nameof(SimModel.ModifyCardPlayCount), nameof(SimModel.AfterModifyingCardPlayCount), nameof(SimModel.ModifyCardPlayResultLocation),
        nameof(SimModel.AfterModifyingCardPlayResultLocation), nameof(SimModel.ShouldPlay), nameof(SimModel.TryModifyKeywordsInCombat), nameof(SimModel.ModifyXValue),
        nameof(SimModel.BeforeAttack), nameof(SimModel.AfterAttack), nameof(SimModel.ShouldAllowHitting), nameof(SimModel.BeforeDamageReceived),
        nameof(SimModel.AfterModifyingDamageAmount), nameof(SimModel.AfterModifyingHpLost), nameof(SimModel.AfterBlockBroken), nameof(SimModel.AfterCurrentHpChanged),
        nameof(SimModel.AfterDamageGiven), nameof(SimModel.AfterDamageReceived), nameof(SimModel.AfterDeath), nameof(SimModel.ShouldCreatureBeRemovedFromCombatAfterDeath), nameof(SimModel.ShouldPowerBeRemovedOnDeath),
        nameof(SimModel.ShouldStopCombatFromEnding), nameof(SimModel.AfterRemoved), nameof(SimModel.AfterBlockGained), nameof(SimModel.AfterModifyingBlockAmount),
        nameof(SimModel.AfterCardEvent), nameof(SimModel.AfterCardDrawnEarly),
    };

    /// <summary>
    /// The damage and block terms (Hook.ModifyDamage, Hook.ModifyBlock, Hook.ModifyHpLost): pure, but a term reading what the plays change (a count of
    /// the turn's plays, a creature's HP or block) gives each play its own number by its place: one only where what it reads can't change
    /// (<see cref="SimModel.TermsReadOnlyWhatPlaysKeep"/>).
    /// </summary>
    internal static readonly IReadOnlySet<string> TermHooks = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(SimModel.ModifyDamageAdditive), nameof(SimModel.ModifyDamageMultiplicative), nameof(SimModel.ModifyDamageMultiplicativeLate), nameof(SimModel.ModifyDamageCap),
        nameof(SimModel.ModifyBlockAdditive), nameof(SimModel.ModifyBlockMultiplicative), nameof(SimModel.ModifyHpLostBeforeOsty), nameof(SimModel.ModifyHpLostBeforeOstyLate),
        nameof(SimModel.ModifyHpLostAfterOsty), nameof(SimModel.ModifyHpLostAfterOstyLate),
    };

    /// <summary>
    /// The hooks such a set of plays never runs: the turn's start and end, potions, orbs, powers applied (no play of the set applies one), damage to a
    /// player (none is dealt), summons, arrows, costs, the hand's flush (the turn's end); and a draw's ShouldDraw and AfterPreventingDraw (decision #702: no play of the set draws, and a
    /// listener's draw at its counter's threshold asks them the same in any order: they read their owner, the player drawing and the side, which no play
    /// changes). <c>AnyOrderAutoPlayTests.EveryHookIsPlacedForAPlayInAnyOrder</c> holds every hook of <see cref="SimModel"/> to one of the three lists, so a
    /// new hook is placed before it's trusted.
    /// </summary>
    internal static readonly IReadOnlySet<string> HooksOutsideAnyOrderPlays = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(SimModel.AfterAimedCopyRemoved), nameof(SimModel.AfterApplied), nameof(SimModel.AfterArrowImpaled), nameof(SimModel.AfterArrowShot),
        nameof(SimModel.AfterAutoPostPlayPhaseEntered), nameof(SimModel.AfterAutoPrePlayPhaseEntered), nameof(SimModel.AfterBlockCleared),
        nameof(SimModel.AfterCreatureAddedToCombat), nameof(SimModel.AfterDiedToDoom), nameof(SimModel.AfterEnergyReset), nameof(SimModel.AfterEnergyResetLate),
        nameof(SimModel.AfterGoldGained), nameof(SimModel.AfterHandEmptied), nameof(SimModel.AfterModifyingOrbPassiveTriggerCount),
        nameof(SimModel.AfterModifyingPowerAmountGiven), nameof(SimModel.AfterModifyingPowerAmountReceived), nameof(SimModel.AfterOrbChanneled),
        nameof(SimModel.AfterOrbEvoked), nameof(SimModel.AfterOstyRevived), nameof(SimModel.AfterPlayerTurnStart), nameof(SimModel.AfterPlayerTurnStartEarly),
        nameof(SimModel.AfterPlayerTurnStartLate), nameof(SimModel.AfterPotionProcured), nameof(SimModel.AfterPotionUsed), nameof(SimModel.AfterPowerApplied),
        nameof(SimModel.AfterSideTurnEnd), nameof(SimModel.AfterSideTurnEndLate), nameof(SimModel.AfterSideTurnStart), nameof(SimModel.AfterSideTurnStartLate),
        nameof(SimModel.AfterSummon), nameof(SimModel.BeforeApplied), nameof(SimModel.BeforeHandDraw), nameof(SimModel.BeforeHandDrawLate),
        nameof(SimModel.BeforePotionUsed), nameof(SimModel.BeforePowerAmountChanged), nameof(SimModel.BeforeSideTurnEnd), nameof(SimModel.BeforeSideTurnEndEarly),
        nameof(SimModel.BeforeSideTurnEndVeryEarly), nameof(SimModel.BeforeSideTurnStart), nameof(SimModel.ModifyOrbPassiveTriggerCounts), nameof(SimModel.ModifyOrbValue),
        nameof(SimModel.ModifyPowerAmountGiven), nameof(SimModel.ModifyPowerAmountGivenAdditive), nameof(SimModel.ModifyPowerAmountGivenMultiplicative),
        nameof(SimModel.ModifyPreBlockDamageTarget), nameof(SimModel.ModifySummonAmount), nameof(SimModel.ModifyUnblockedDamageTarget), nameof(SimModel.ShouldClearBlock),
        nameof(SimModel.ShouldDraw), nameof(SimModel.AfterPreventingDraw), nameof(SimModel.AfterPreventingBlockClear), nameof(SimModel.ShouldFlush),
        nameof(SimModel.ShouldDieLate), nameof(SimModel.AfterPreventingDeath), // a player's death (decision #715): no play of the set damages a player
        nameof(SimModel.ShouldTakeExtraTurn), nameof(SimModel.ShouldTakeExtraTurnEarly), nameof(SimModel.AfterTakingExtraTurn), nameof(SimModel.TryModifyEnergyCostInCombat),
        nameof(SimModel.TryModifyEnergyCostInCombatLate), nameof(SimModel.TryModifyPowerAmountReceived), nameof(SimModel.TryModifyStarCost),
    };

    /// <summary>
    /// No listener on the board can tell the order of a set of at most <paramref name="cards"/> of the <paramref name="candidates"/>' plays, which
    /// <see cref="PlaysInAnyOrder"/> lets through: one that overrides no hook such a play runs (<see cref="HooksInAPlay"/>) and whose damage and block
    /// terms read only what the plays keep can't; any other only where it's a read model whose footprint on those plays says so (decision #681:
    /// <see cref="PlayFootprint.BlindToOrder"/>: counters, effects that commute run at a counter's threshold, steps that never run in the set).
    /// </summary>
    internal static bool ListenersBlindToOrder(SimState state, IReadOnlyList<PlayFootprint.Candidate> candidates, int cards)
    {
        var enemiesHaveBlock = state.Enemies.Any(enemy => enemy.Alive && enemy.Block > 0);
        foreach (var (model, owner) in Listeners(state))
        {
            if (!ActsInAPlay(model)) continue;
            if (model is not ReadModel read || !PlayFootprint.BlindToOrder(read, state, owner, candidates, cards, enemiesHaveBlock)) return false;
        }
        return true;
    }

    /// <summary>It overrides a hook a play runs, or a damage or block term reading what the plays may change.</summary>
    private static bool ActsInAPlay(SimModel model)
    {
        foreach (var hook in HooksInAPlay)
            if (model.Overrides(hook)) return true;
        foreach (var hook in TermHooks)
            if (model.Overrides(hook) && !model.TermsReadOnlyWhatPlaysKeep) return true;
        return false;
    }

    /// <summary>
    /// The pile's profiles a set of <paramref name="cards"/> cards may hold, each with a play of its card (its owner the auto-play's player) and the most
    /// copies of it the set can hold; a profile with no play (unplayable) is played by no one.
    /// </summary>
    internal static List<PlayFootprint.Candidate> CandidatesOf(IEnumerable<SimDrawGroup> groups, int player, int cards, bool upgrade)
    {
        var candidates = new List<PlayFootprint.Candidate>();
        foreach (var group in groups)
            if ((upgrade ? group.Card.FromPileUpgraded : group.Card.FromPile) is { Plays: [{ Card: { } card }, ..] })
                candidates.Add(new PlayFootprint.Candidate(card with { Owner = player }, Math.Min(group.Count, cards)));
        return candidates;
    }

    /// <summary>
    /// The card's play off its owner's draw pile can't tell in which order it was played among others like it: it isn't a listener itself (no copy of
    /// its class followed through the piles), and each of its plays (one per enemy it can be aimed at) is a card play of an Attack or a Skill, once, with
    /// nothing changing its card (no enchantment, affliction, growth, exhaust, X cost or copy), whose body is block for its player and attacks at its
    /// target, each with the numbers it was read with (no count, kept value, condition, growth or splash: the actions' plain shapes), and nothing
    /// around its card play. A card with no play (unplayable, or no enemy to aim at) goes to the discard pile unplayed, which no play of the set reads.
    /// </summary>
    internal static bool PlaysInAnyOrder(SimDrawCard card, bool forceExhaust, bool upgrade)
    {
        if (card.Listens != null || card.Unread != null || forceExhaust) return false;
        var built = upgrade ? card.FromPileUpgraded : card.FromPile;
        if (built == null) return false;
        foreach (var play in built.Plays)
            if (!PlainScript(SimScript.Of(play, fromPile: true))) return false;
        return true;
    }

    private static bool PlainScript(SimScript script)
    {
        var actions = script.Actions;
        var cardPlay = actions is { Count: 2 } ? actions[0] as CardPlayAction : null;
        var resolved = actions is { Count: 2 } ? actions[1] as CardResolvedAction : null;
        if (cardPlay == null || resolved == null) return false;
        if (cardPlay != new CardPlayAction(cardPlay.Play, cardPlay.Body) { CountByModels = true, FromPile = true, PileProfile = cardPlay.PileProfile, ExhaustProfile = cardPlay.ExhaustProfile })
            return false;
        if (resolved != new CardResolvedAction(HandDelta: 0, resolved.HandCard, resolved.AutoPlay, Draws: 0, FadingDelta: 0, resolved.IsAttack) { Owner = resolved.Owner, FadingType = resolved.FadingType })
            return false;
        var cardPlayed = cardPlay.Play;
        if (cardPlayed is not { PlayCount: <= 1, Card.Type: SimCardType.Attack or SimCardType.Skill }) return false;
        var card = cardPlayed.Card;
        if (card.Enchantment != null || card.Enchanted || card.Affliction != SimAffliction.None || card.Grows != 0m || card.GrowthUnread || card.CostsX || card.StarCostX
            || card.ExhaustsSelf || card.ExhaustEnergy != 0 || card.Dupe)
            return false;
        foreach (var action in cardPlay.Body)
            if (!PlainAction(action)) return false;
        return true;
    }

    /// <summary>Block for its player, or an attack at its target, as its plain shape: nothing on it but its numbers (a field set past them is something else).</summary>
    private static bool PlainAction(SimAction action) => action switch
    {
        GainBlockAction block => block == new GainBlockAction(block.Times, block.Base, block.Props) { Captured = block.Captured, Fixed = block.Fixed },
        AttackAction { Mode: SimPlay.Target.Single } attack => attack == new AttackAction(attack.Hits, attack.Mode, attack.Damage) { TargetId = attack.TargetId }
            && attack.Damage == new DamageSpec(attack.Damage.Base, attack.Damage.Props) { BaseOn = attack.Damage.BaseOn, Captured = attack.Damage.Captured, Fixed = attack.Damage.Fixed },
        _ => false,
    };

    /// <summary>
    /// The <paramref name="count"/> cards an auto-play takes off <paramref name="player"/>'s draw pile, played as one branch per set of cards where the
    /// order can't change what they do; null where it can, there's nothing to gain (a known top card first, fewer than two cards, a pile not read, a
    /// projection that left the hand's draw out) or it shuffles the discard pile in on the way: AutoPlayFromDraw then follows each card in turn.
    /// </summary>
    private static List<SimState>? AutoPlayInAnyOrder(ref SimState state, int player, int count, bool forceExhaust, bool upgrade)
    {
        // Held to the game's auto-plays (decision #738), each card is followed in the order the game played them: one branch a card.
        var simPlayer = state.Player(player);
        var pile = simPlayer?.Draw;
        if (count < 2 || state.Work is { EveryOrder: true } || HoldsAutoPlays(state, player) || state.HandLeftOut || !state.TakesPart(player) || simPlayer == null || pile == null) return null;
        // One that takes more than the pile holds, with a discard pile, shuffles the discard pile in before it plays any: which cards those are is AutoPlayFromDraw's to follow.
        if (pile.Top.Count > 0 || pile.Reserved != null || pile.RestCount < 2 || pile.RestCount < count && pile.DiscardCount > 0) return null;
        var cards = Math.Min(count, pile.RestCount);
        if (!Commute(state, player, pile.Rest, cards, forceExhaust, upgrade)) return null;
        // A kill changes which enemies the later plays can hit: followed in every order again, from the board as it was (a copy kept for it).
        var before = state.Clone();
        var groups = pile.Rest.ToList();
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < groups.Count; i++)
        {
            var index = i;
            states = Then(states, branch => TakeInAnyOrder(branch, player, groups, index, cards, forceExhaust, upgrade));
        }
        var result = (List<SimState>)states;
        if (result.Any(branch => Killed(before, branch)))
        {
            state = before;
            return null;
        }
        return result;
    }

    /// <summary>
    /// The cards of a group an auto-play took whole (SimTakenCards: an unordered rest it emptied before it shuffled the discard pile in) played in one order
    /// where no order of them changes what they do, as AutoPlayInAnyOrder's sets are; null where it can, or a play kills: PlayNextTaken then plays one of
    /// them, a branch for each it could be. <paramref name="taken"/> is what the auto-play has taken, the group its first.
    /// </summary>
    private static List<SimState>? PlayGroupInAnyOrder(SimState state, int player, SimTakenCards taken, bool forceExhaust, bool upgrade)
    {
        var group = taken.Groups[0];
        if (group.Count < 2 || state.Work is { EveryOrder: true } || HoldsAutoPlays(state, player)) return null;
        if (!Commute(state, player, group, group.Sum(cards => cards.Count), forceExhaust, upgrade)) return null;
        var branch = state.Clone();
        branch.MutablePlayer(player).TakenFromDraw = taken with { Groups = taken.Groups.Skip(1).ToList() };
        IEnumerable<SimState> states = new[] { branch };
        foreach (var cards in group)
            for (var i = 0; i < cards.Count; i++) states = Then(states, played => PlayFromPile(played, player, cards.Card, forceExhaust, upgrade));
        var result = (List<SimState>)states;
        return result.Any(played => Killed(state, played)) ? null : result;
    }

    /// <summary>No order of <paramref name="cards"/> cards out of <paramref name="groups"/> changes what they do, played off the draw pile one after another.</summary>
    private static bool Commute(SimState state, int player, IReadOnlyList<SimDrawGroup> groups, int cards, bool forceExhaust, bool upgrade)
    {
        if (state.Player(player)!.PilesUpgraded && groups.Any(group => group.Card.Upgradable)) return false;
        foreach (var group in groups)
            if (!PlaysInAnyOrder(group.Card, forceExhaust, upgrade)) return false;
        // A hit an enemy's block takes whole isn't one that got through (SimEnemy.UnblockedInstances, what waking rules count): which hits those are
        // depends on the order. With no block on any enemy every hit that deals damage gets through, in any order.
        if (state.Enemies.Any(enemy => enemy.Alive && enemy.Block > 0) && groups.Any(group => Attacks(group.Card, upgrade))) return false;
        return ListenersBlindToOrder(state, CandidatesOf(groups, player, cards, upgrade), cards);
    }

    /// <summary>Some play of the card attacks.</summary>
    private static bool Attacks(SimDrawCard card, bool upgrade) =>
        (upgrade ? card.FromPileUpgraded : card.FromPile) is { } built && built.Plays.Any(play => play.Body.Any(action => action is AttackAction));

    /// <summary>An enemy living before the plays is dead in this branch, or the fight is ending.</summary>
    private static bool Killed(SimState before, SimState after)
    {
        if (FightOver(after)) return true;
        foreach (var enemy in before.Enemies)
            if (enemy.Alive && after.Enemy(enemy.Id) is not { Alive: true }) return true;
        return false;
    }

    /// <summary>
    /// How many of the pile's <paramref name="index"/>th profile the set holds, a branch for each count it can hold (with the cards still to take, the
    /// profiles after it), weighted by the chance the hypergeometric draw gives it given the profiles before; then those cards played off the pile.
    /// </summary>
    private static IEnumerable<SimState> TakeInAnyOrder(SimState state, int player, IReadOnlyList<SimDrawGroup> groups, int index, int cards, bool forceExhaust, bool upgrade)
    {
        var copies = groups[index].Count;
        var fromHere = 0;
        for (var i = index; i < groups.Count; i++) fromHere += groups[i].Count;
        var takenSoFar = 0;
        for (var i = 0; i < index; i++) takenSoFar += groups[i].Count;
        // The cards the profiles before this one left in the pile: every profile's cards are in the pile until the set takes them.
        var pile = state.Player(player)!.Draw!;
        takenSoFar -= pile.Rest.Where(group => ComesBefore(groups, index, group.Card.Key)).Sum(group => group.Count);
        var left = cards - takenSoFar;
        var least = Math.Max(0, left - (fromHere - copies));
        var most = Math.Min(copies, left);
        if (least == most) return PlayCopies(state, player, groups[index].Card, least, forceExhaust, upgrade);
        var weight = state.Weight;
        var ways = Choose(fromHere, left);
        var result = new List<SimState>();
        for (var take = least; take <= most; take++)
        {
            var branch = state.Branch(last: take == most);
            branch.Weight = weight * (Choose(copies, take) * Choose(fromHere - copies, left - take) / ways);
            result.AddRange(PlayCopies(branch, player, groups[index].Card, take, forceExhaust, upgrade));
        }
        return result;
    }

    private static bool ComesBefore(IReadOnlyList<SimDrawGroup> groups, int index, string key)
    {
        for (var i = 0; i < index; i++)
            if (groups[i].Card.Key == key) return true;
        return false;
    }

    /// <summary>Takes <paramref name="take"/> cards of this profile off the pile's unordered rest and plays them one after another (PlayFromPile).</summary>
    private static IEnumerable<SimState> PlayCopies(SimState state, int player, SimDrawCard card, int take, bool forceExhaust, bool upgrade)
    {
        if (take == 0) return new[] { state };
        var simPlayer = state.MutablePlayer(player);
        for (var i = 0; i < take; i++)
        {
            var pile = simPlayer.Draw!;
            simPlayer.Draw = pile.WithoutOneOf(pile.Rest.FindIndex(group => group.Card.Key == card.Key));
        }
        IEnumerable<SimState> states = new[] { state };
        for (var i = 0; i < take; i++) states = Then(states, branch => PlayFromPile(branch, player, card, forceExhaust, upgrade));
        return states;
    }

    /// <summary>The ways of choosing <paramref name="chosen"/> things out of <paramref name="total"/> (0 where there are none).</summary>
    private static double Choose(int total, int chosen)
    {
        if (chosen < 0 || chosen > total) return 0;
        var ways = 1.0;
        for (var i = 1; i <= chosen; i++) ways = ways * (total - chosen + i) / i;
        return ways;
    }
}
