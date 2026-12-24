using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Procs;
using SpireQoL.Sim;
using Sts2Mods.Core.Game;

namespace SpireQoL.Combat;

/// <summary>
/// One card's prediction on one frame (decision #194): the card play the simulator was given (how many times it plays, what it costs,
/// the cards its hooks bring back), its simulations' inputs (SimInputs: the start state and each aim's play) and their results per aim
/// (each outcome, each enemy's death chance, the tabbed sources it sets off, its Frost block and evoke damage). Proc Indicators draws its
/// tabs from it, Play Preview shows its outcome, and the play check holds what happened to it: every count the check compares is its
/// simulation's (the play log: SimKeys.PlayEvent, PlayOrbChanneled, OrbEvokeBlock, OrbEvokeDamage), never a count decided on the
/// board before the play.
/// </summary>
public sealed class CardPrediction
{
    public required CardModel Card { get; init; }

    /// <summary>Times the card plays (CardPlays.Count: Echo Form, Burst, Throwing Axe...), as the simulator was given it.</summary>
    public int Plays { get; init; } = 1;

    /// <summary>Energy it costs (X-cost: all your energy) and stars (CardPlays.EnergyOf, StarsOf).</summary>
    public int Energy { get; init; }
    public int Stars { get; init; }

    /// <summary>Auto-played by an open hand choice (Decisions, Decisions): no energy is spent.</summary>
    public bool AutoPlayed { get; init; }

    /// <summary>
    /// The most cards it can transform when you choose how many (Guards: 0 or more, its pick's selector): not simulated (how many is your
    /// later decision), so the play check's created-card budget allows up to this many more. 0 for any other card.
    /// </summary>
    public int ChosenTransformsAtMost { get; init; }

    /// <summary>What the outcome simulator was given for this card on that frame (set by Proc Indicators).</summary>
    public SimInputs? Sim { get; set; }

    /// <summary>
    /// A card that acts on what it draws (decision #119): each tally its draw can give and its share of the outcomes, from the simulation its
    /// chance tab came from; null otherwise.
    /// </summary>
    public SortedDictionary<int, double>? Drawn { get; set; }

    /// <summary>
    /// The play's outcome depends on a roll: its simulation has more than one outcome or stopped at a cap, or it's aimed at a random enemy
    /// among several. The play check doesn't report what a random kill or hit could have set off.
    /// </summary>
    public bool RandomOutcome { get; set; }

    /// <summary>Its simulation was still running when the frame stopped waiting: its simulator tabs may be missing.</summary>
    public bool SimPending { get; set; }

    /// <summary>
    /// For the play check's prediction whose simulation was still running as the play began (decision #298): reads it once its background run is
    /// done, from the start state it was given and the board it was made on, into this prediction (SimPending then false), and gives its tabs;
    /// null while it's still running, never waiting for it (given true, the last ask: stops it: decision #677). Null when nothing was left running.
    /// </summary>
    public Func<bool, List<SpireQoL.Cards.TabSpec>?>? FinishLater { get; set; }

    /// <summary>
    /// For the play check's prediction (decision #438): the same prediction made again as you picked inside the play, from the start state it was
    /// given with the picks the game shows (SimState.WithMadePicks: each pick follows only the options they match) and the cards it shows auto-played
    /// inside the play (SimState.WithMadeAutoPlays, decision #738: each auto-play follows only the card the game played), on the board it was made on;
    /// its tabs and the prediction, or null where it can't be (no simulation). Null outside the play check.
    /// </summary>
    public Func<IReadOnlyList<IReadOnlyList<SimPickedCard>>, IReadOnlyList<SimMadeAutoPlay>, (List<SpireQoL.Cards.TabSpec> Tabs, CardPrediction Prediction)?>? AsPicked { get; set; }

    /// <summary>Some outcome of its simulations has a pick of yours among its branches (SimState.Choices: decision #437).</summary>
    public bool HasPicks => OutcomeByAim?.Values.Any(outcome => SimOutcome.AnyChoices(outcome.Branches)) == true;

    /// <summary>A copy to finish again (AsPicked): everything it holds, nothing left to finish later.</summary>
    internal CardPrediction Copy()
    {
        var copy = (CardPrediction)MemberwiseClone();
        copy.FinishLater = null;
        copy.AsPicked = null;
        return copy;
    }

    /// <summary>Its tabs came from a simulation stopped at a cap (decision #107): what's shown carries the ?.</summary>
    public bool SimIncomplete { get; set; }

    /// <summary>Per aim (SimInputs.PlayByTarget's key): each enemy's chance of dying before it acts after this play and the end of turn (decision #87).</summary>
    public IReadOnlyDictionary<int, IReadOnlyDictionary<int, SimChance>>? DeathByAim { get; set; }

    /// <summary>Per aim: the whole outcome of playing it there and ending the turn (Play Preview, the play check's counts).</summary>
    public IReadOnlyDictionary<int, SimOutcome>? OutcomeByAim { get; set; }

    /// <summary>Per aim: the tabbed sources the play sets off in every outcome, and in some.</summary>
    public IReadOnlyDictionary<int, IReadOnlyCollection<Type>>? FiresEveryByAim { get; set; }
    public IReadOnlyDictionary<int, IReadOnlyCollection<Type>>? FiresAnyByAim { get; set; }
    /// <summary>
    /// Per aim: the sources judged on how the turn ends that every outcome sets off, but not by the time the play ends in every one (decision #570:
    /// a stun at the enemy's own turn start): the play check doesn't hold the play to their flash, and counts why.
    /// </summary>
    public IReadOnlyDictionary<int, IReadOnlyCollection<Type>>? AfterThePlayByAim { get; set; }
    /// <summary>
    /// The sources whose code flashes on a condition the reader doesn't read, which some outcome of the play reached (an unknown flash: may or may
    /// not): the play check doesn't hold them to a flash or its absence, and counts why.
    /// </summary>
    public IReadOnlyCollection<string> FlashUnknown { get; set; } = Array.Empty<string>();

    /// <summary>What its simulations didn't model (decision #92, rule 2): gaps the play audit counts.</summary>
    public IReadOnlyList<string> Unmodelled { get; set; } = Array.Empty<string>();

    /// <summary>The counts of the fight's log its simulations took at the board's number (decision #675): the play audit counts them; nothing shows them.</summary>
    public IReadOnlyList<string> BoardCountsUsed { get; set; } = Array.Empty<string>();

    /// <summary>
    /// The card's own prediction when this one is the play of a card it auto-played after (Decisions, Decisions' pick: Then): the play
    /// check's counts add the two.
    /// </summary>
    public CardPrediction? Before { get; private init; }

    /// <summary>The card's prediction before its simulation: the card play as the simulator is given it.</summary>
    public static CardPrediction For(CardModel card, Player me, int plays) => new()
    {
        Card = card,
        Plays = Math.Max(1, plays),
        Energy = CardPlays.EnergyOf(card),
        Stars = CardPlays.StarsOf(card),
        AutoPlayed = CardPlays.ChoiceAutoPlayed(card),
        ChosenTransformsAtMost = Procs.Programs.BoardCounts.TransformsChosen(card)
            ? Procs.Programs.BoardCounts.TransformCount(card, Sts2State.Hand(me).Where(other => !ReferenceEquals(other, card)).ToList(), Sts2State.DrawPileCount(me)) : 0,
        // A card aimed at a random enemy whose every attack its code aims itself at the least-HP enemy (Memento Mori: decision #320) rolls nothing.
        RandomOutcome = card.TargetType == MegaCrit.Sts2.Core.Entities.Cards.TargetType.RandomEnemy
                        && card.CombatState?.HittableEnemies.Count(creature => creature.IsAlive) > 1
                        && !AimsItselfAtTheLeastHp(card),
    };

    /// <summary>
    /// The card's code attacks, and every attack is aimed at the enemy you can hit with the least HP (StepValues.IsLeastHpEnemy: Memento Mori's
    /// MinBy): whom it hits is the rules', not a roll (its other randomness, if any, shows as its outcome's branches: CardPredictions).
    /// </summary>
    private static bool AimsItselfAtTheLeastHp(CardModel card)
    {
        var attacks = Procs.Programs.CardPrograms.Of(card.GetType()).Commands.Where(command => command.Command.FullName == "DamageCmd.Attack").ToList();
        return attacks.Count > 0 && attacks.All(attack => Procs.Programs.StepValues.IsLeastHpEnemy(attack.TargetValue));
    }

    /// <summary>The play's outcome at the target it was played at (its aim's simulation), when it finished without a cap; null otherwise.</summary>
    public SimOutcome? OutcomeAt(Creature? target) =>
        Sim?.AimFor(target) is { } aim && OutcomeByAim?.TryGetValue(aim, out var outcome) == true && !outcome.Truncated ? outcome : null;

    /// <summary>
    /// Why the play's outcome at the target it was played at isn't followed to its end (a branch that met something not modelled stops there: its
    /// first reason), the card's own play before it too (Then); null when every branch was followed.
    /// </summary>
    public string? UnmodelledAt(Creature? target) => OutcomeAt(target)?.UnmodelledReasons is { Count: > 0 } reasons ? reasons[0] : Before?.UnmodelledAt(target: null);

    /// <summary>
    /// How many times an entry of the play log fired over the play's outcomes at the target it was played at, the fewest and the most, the
    /// card's own play before it added (Then); null when there's no finished outcome to read.
    /// </summary>
    public (int Least, int Most)? Logged(string key, Creature? target)
    {
        if (OutcomeAt(target) is not { } outcome) return null;
        var own = (outcome.PlayFiredEvery[key], outcome.PlayFiredAny[key]);
        if (Before == null) return own;
        return Before.Logged(key, target: null) is { } earlier ? (earlier.Least + own.Item1, earlier.Most + own.Item2) : null;
    }

    /// <summary>
    /// Logged for this prediction's own outcomes alone, without the card's own play before it (Then): the pick's where it's one (decision #721).
    /// </summary>
    public (int Least, int Most)? OwnLogged(string key, Creature? target) =>
        OutcomeAt(target) is { } outcome ? (outcome.PlayFiredEvery[key], outcome.PlayFiredAny[key]) : null;

    /// <summary>The amount a play-log entry gave over the play's outcomes at the target it was played at (Frost block, evoke damage), as Logged.</summary>
    public (int Least, int Most)? LoggedAmount(string key, Creature? target)
    {
        if (OutcomeAt(target) is not { } outcome) return null;
        var own = (outcome.PlayFiredEvery.DataOf(key), outcome.PlayFiredAny.DataOf(key));
        if (Before == null) return own;
        return Before.LoggedAmount(key, target: null) is { } earlier ? (earlier.Least + own.Item1, earlier.Most + own.Item2) : null;
    }

    /// <summary>
    /// This play followed by the plays of a card it auto-plays (Decisions, Decisions' pick, whose prediction was made during the choice): the
    /// pick's simulation (its start state already holds everything this play did before the choice), with this one's counts before it.
    /// </summary>
    internal CardPrediction Then(CardPrediction next) => new()
    {
        Card = Card, Plays = Plays, Energy = Energy, Stars = Stars, AutoPlayed = AutoPlayed,
        ChosenTransformsAtMost = ChosenTransformsAtMost + next.ChosenTransformsAtMost,
        Sim = next.Sim, Drawn = next.Drawn, OutcomeByAim = next.OutcomeByAim, DeathByAim = next.DeathByAim,
        FiresEveryByAim = next.FiresEveryByAim, FiresAnyByAim = next.FiresAnyByAim, AfterThePlayByAim = next.AfterThePlayByAim, FlashUnknown = next.FlashUnknown.Count == 0 ? FlashUnknown : FlashUnknown.Count == 0 ? next.FlashUnknown : FlashUnknown.Union(next.FlashUnknown).ToList(),
        RandomOutcome = RandomOutcome || next.RandomOutcome, SimPending = SimPending || next.SimPending, SimIncomplete = SimIncomplete || next.SimIncomplete,
        Unmodelled = Unmodelled.Concat(next.Unmodelled).Distinct().ToList(),
        BoardCountsUsed = BoardCountsUsed.Concat(next.BoardCountsUsed).Distinct().ToList(),
        Before = this,
    };
}

/// <summary>The outcome simulator's inputs for one card on one frame (see CardPrediction.Sim).</summary>
public sealed class SimInputs
{
    public required SimState Start { get; init; }
    /// <summary>
    /// The board's key Start was read at (TurnEndModel.ForecastStart.StateKey): the same board read again later (dev mode's check, a
    /// probe change that didn't change the board) is a new state object with the same key, so "is this for the board now" compares keys.
    /// </summary>
    public long StartKey { get; init; }
    /// <summary>
    /// The same board with teammates' hands (decision #25: the checks use everything that isn't a roll), when Start leaves them
    /// out (Count teammates' hands off); null when they're the same.
    /// </summary>
    public SimState? FullStart { get; init; }

    /// <summary>
    /// Whether a teammate's hand changes the play itself (its branches, before your end of turn): then the tabs, worked out
    /// without it, can't be held to what happened, and the play's checks that rest on them aren't reported (counted instead).
    /// The play alone (SimSearch.PlayOnly) from Start (<paramref name="shown"/>) and from FullStart (<paramref name="full"/>), each searched on a
    /// worker (decision #901); one stopped at a cap counts as changed.
    /// </summary>
    public static bool HandChangesThePlay(SimOutcome shown, SimOutcome full)
    {
        if (shown.Truncated || full.Truncated) return true;
        // The shown run's teammates have their hand cleared: compare everything else.
        static IEnumerable<long> Keys(IEnumerable<SimState> states) => states.Select(branch => branch.WithoutTeammateHands().Key()).Distinct().OrderBy(key => key);
        return !Keys(shown.Branches).SequenceEqual(Keys(full.Branches));
    }
    public required IReadOnlyDictionary<Creature, int> Ids { get; init; }
    /// <summary>The teammates behind Start.Teammates, in order: a play aimed at one is keyed Who.Teammate(index).</summary>
    public IReadOnlyList<Creature> Allies { get; init; } = Array.Empty<Creature>();

    /// <summary>The simulation key for a play aimed at this creature: an enemy id, a teammate (Who.Teammate), or no one (Who.None).</summary>
    private int KeyFor(Creature? target) =>
        target == null ? Who.None
        : Ids.TryGetValue(target, out var id) ? id
        : Allies.ToList().IndexOf(target) is var teammateIndex and >= 0 ? Who.Teammate(teammateIndex) : Who.None;
    /// <summary>Each aim's play (an enemy id, a teammate, or Who.None for a card simulated once): looked up through AimFor.</summary>
    public Dictionary<int, SimPlay> PlayByTarget { get; } = new();

    /// <summary>
    /// The aim a play at this target was simulated under: its own, or no one's (a card simulated once, aimed at no one); null when
    /// neither was simulated. The one lookup of a played card's aim (decision #142): every check reads its play and outcomes by it.
    /// </summary>
    public int? AimFor(Creature? target) =>
        KeyFor(target) is var key && PlayByTarget.ContainsKey(key) ? key : PlayByTarget.ContainsKey(Who.None) ? Who.None : null;
}
